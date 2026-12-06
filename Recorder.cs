using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace SoundReplay;

/// <summary>Кольцевой буфер сырых аудиоданных одного источника (режим "последние N секунд").</summary>
sealed class Ring
{
    readonly object _lock = new();
    byte[] _buf = Array.Empty<byte>();
    int _pos;
    bool _full;
    WaveFormat? _format;

    public void Allocate(WaveFormat format, int seconds)
    {
        lock (_lock)
        {
            _format = format;
            int len = seconds * format.AverageBytesPerSecond;
            len -= len % format.BlockAlign;
            _buf = new byte[len];
            _pos = 0;
            _full = false;
        }
    }

    public void Clear()
    {
        lock (_lock) { _format = null; _buf = Array.Empty<byte>(); _pos = 0; _full = false; }
    }

    public void Write(byte[] src, int n)
    {
        if (n <= 0) return;
        lock (_lock)
        {
            int len = _buf.Length;
            if (len == 0) return;
            if (n >= len)
            {
                Buffer.BlockCopy(src, n - len, _buf, 0, len);
                _pos = 0; _full = true;
                return;
            }
            int first = Math.Min(n, len - _pos);
            Buffer.BlockCopy(src, 0, _buf, _pos, first);
            if (n > first) Buffer.BlockCopy(src, first, _buf, 0, n - first);
            if (_pos + n >= len) _full = true;
            _pos = (_pos + n) % len;
        }
    }

    public byte[] Snapshot(out WaveFormat? format)
    {
        lock (_lock)
        {
            format = _format;
            if (_format == null || _buf.Length == 0) return Array.Empty<byte>();
            if (_full)
            {
                var data = new byte[_buf.Length];
                Buffer.BlockCopy(_buf, _pos, data, 0, _buf.Length - _pos);
                Buffer.BlockCopy(_buf, 0, data, _buf.Length - _pos, _pos);
                return data;
            }
            var part = new byte[_pos];
            Buffer.BlockCopy(_buf, 0, part, 0, _pos);
            return part;
        }
    }
}

/// <summary>Запись "от старта до стопа": сырые данные пишутся во временный файл на диске.</summary>
sealed class Sink
{
    public static readonly string TempDir = Path.Combine(Path.GetTempPath(), "SoundReplay");

    readonly object _l = new();
    readonly List<(string Path, WaveFormat Fmt)> _segs = new();
    FileStream? _fs;

    public void NewSegment(WaveFormat fmt)
    {
        lock (_l)
        {
            _fs?.Dispose();
            Directory.CreateDirectory(TempDir);
            string p = Path.Combine(TempDir, Guid.NewGuid().ToString("N") + ".raw");
            _fs = new FileStream(p, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
            _segs.Add((p, fmt));
        }
    }

    public void Write(byte[] b, int n)
    {
        lock (_l)
        {
            try { _fs?.Write(b, 0, n); } catch { }
        }
    }

    public List<(string Path, WaveFormat Fmt)> Finish()
    {
        lock (_l)
        {
            _fs?.Dispose();
            _fs = null;
            return _segs.ToList();
        }
    }

    public void Cleanup()
    {
        lock (_l)
        {
            _fs?.Dispose();
            _fs = null;
            foreach (var s in _segs) { try { File.Delete(s.Path); } catch { } }
            _segs.Clear();
        }
    }
}

/// <summary>Складывает до двух стерео-48кГц источников и отдаёт 16-бит PCM для MP3-кодера.</summary>
sealed class MixProvider : IWaveProvider
{
    readonly ISampleProvider?[] _src;
    float[] _acc = Array.Empty<float>();
    float[] _tmp = Array.Empty<float>();

    public MixProvider(ISampleProvider? a, ISampleProvider? b) => _src = new[] { a, b };
    public WaveFormat WaveFormat { get; } = new WaveFormat(48000, 16, 2);

    public int Read(byte[] buffer, int offset, int count)
    {
        int samples = count / 2;
        if (_acc.Length < samples) { _acc = new float[samples]; _tmp = new float[samples]; }
        Array.Clear(_acc, 0, samples);

        int max = 0;
        foreach (var s in _src)
        {
            if (s == null) continue;
            int got = 0;
            while (got < samples)
            {
                int n = s.Read(_tmp, got, samples - got);
                if (n <= 0) break;
                got += n;
            }
            for (int i = 0; i < got; i++) _acc[i] += _tmp[i];
            if (got > max) max = got;
        }

        for (int i = 0; i < max; i++)
        {
            short v = (short)(Math.Clamp(_acc[i], -1f, 1f) * 32767f);
            buffer[offset + 2 * i] = (byte)(v & 0xFF);
            buffer[offset + 2 * i + 1] = (byte)((v >> 8) & 0xFF);
        }
        return max * 2;
    }
}

/// <summary>Постоянно слушает системный звук (loopback) и микрофон.</summary>
sealed class Recorder : IDisposable
{
    readonly MMDeviceEnumerator _enum = new();
    readonly Watcher _watcher;
    readonly SynchronizationContext _ui;
    readonly Ring _loop = new();
    readonly Ring _mic = new();

    WasapiCapture? _loopCap;
    WasapiOut? _silence;
    WasapiCapture? _micCap;
    volatile bool _micEnabled;
    volatile Sink? _manLoop;
    volatile Sink? _manMic;
    int _seconds;

    public bool IsManual => _manLoop != null || _manMic != null;

    public Recorder(int seconds, bool micEnabled)
    {
        _seconds = seconds;
        _micEnabled = micEnabled;
        _ui = SynchronizationContext.Current ?? new SynchronizationContext();

        try
        {
            if (Directory.Exists(Sink.TempDir))
                foreach (var f in Directory.GetFiles(Sink.TempDir, "*.raw")) File.Delete(f);
        }
        catch { }

        _watcher = new Watcher(flow => _ui.Post(_ =>
        {
            if (flow == DataFlow.Render) TryStartLoopback();
            else if (_micEnabled) TryStartMic();
        }, null));
        _enum.RegisterEndpointNotificationCallback(_watcher);
    }

    // ---------- системный звук ----------
    public bool TryStartLoopback()
    {
        try { StartLoopback(); return true; } catch { return false; }
    }

    void StartLoopback()
    {
        StopLoopback();
        var dev = _enum.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        _loopCap = new WasapiLoopbackCapture(dev);
        _loop.Allocate(_loopCap.WaveFormat, _seconds);
        _manLoop?.NewSegment(_loopCap.WaveFormat);
        _loopCap.DataAvailable += OnLoopData;
        _loopCap.StartRecording();

        // Тихий "проигрыватель": без него loopback не выдаёт данные, пока в системе тишина.
        try
        {
            _silence = new WasapiOut(dev, AudioClientShareMode.Shared, false, 100);
            _silence.Init(new SilenceProvider(_loopCap.WaveFormat));
            _silence.Play();
        }
        catch { _silence = null; }
    }

    void StopLoopback()
    {
        try { _silence?.Stop(); } catch { }
        try { _silence?.Dispose(); } catch { }
        _silence = null;
        if (_loopCap != null)
        {
            _loopCap.DataAvailable -= OnLoopData;
            try { _loopCap.StopRecording(); } catch { }
            try { _loopCap.Dispose(); } catch { }
            _loopCap = null;
        }
    }

    void OnLoopData(object? s, WaveInEventArgs e)
    {
        _loop.Write(e.Buffer, e.BytesRecorded);
        _manLoop?.Write(e.Buffer, e.BytesRecorded);
    }

    // ---------- микрофон ----------
    public bool TryStartMic()
    {
        try { StartMic(); return true; } catch { StopMic(); return false; }
    }

    void StartMic()
    {
        StopMic();
        var dev = _enum.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
        _micCap = new WasapiCapture(dev);
        _mic.Allocate(_micCap.WaveFormat, _seconds);
        _manMic?.NewSegment(_micCap.WaveFormat);
        _micCap.DataAvailable += OnMicData;
        _micCap.StartRecording();
    }

    void StopMic()
    {
        if (_micCap != null)
        {
            _micCap.DataAvailable -= OnMicData;
            try { _micCap.StopRecording(); } catch { }
            try { _micCap.Dispose(); } catch { }
            _micCap = null;
        }
        _mic.Clear();
    }

    void OnMicData(object? s, WaveInEventArgs e)
    {
        _mic.Write(e.Buffer, e.BytesRecorded);
        _manMic?.Write(e.Buffer, e.BytesRecorded);
    }

    public bool SetMicEnabled(bool on)
    {
        _micEnabled = on;
        if (!on) { StopMic(); return true; }
        return TryStartMic();
    }

    public void SetSeconds(int seconds)
    {
        _seconds = seconds;
        if (_loopCap != null) _loop.Allocate(_loopCap.WaveFormat, seconds);
        if (_micCap != null) _mic.Allocate(_micCap.WaveFormat, seconds);
    }

    // ---------- конвертация / кодирование ----------
    /// <summary>Любой формат -> float, стерео, 48 кГц (потоково).</summary>
    static ISampleProvider ToStereo48(Stream data, WaveFormat fmt)
    {
        var std = fmt is WaveFormatExtensible ext ? ext.ToStandardWaveFormat() : fmt;
        ISampleProvider sp = new RawSourceWaveStream(data, std).ToSampleProvider();

        if (sp.WaveFormat.Channels == 1)
            sp = new MonoToStereoSampleProvider(sp);
        else if (sp.WaveFormat.Channels > 2)
        {
            var mux = new MultiplexingSampleProvider(new[] { sp }, 2);
            mux.ConnectInputToOutput(0, 0);
            mux.ConnectInputToOutput(1, 1);
            sp = mux;
        }
        if (sp.WaveFormat.SampleRate != 48000)
            sp = new WdlResamplingSampleProvider(sp, 48000);
        return sp;
    }

    static string UniqueMp3Path(string folder, string suffix)
    {
        var now = DateTime.Now;
        // Двоеточие в именах файлов Windows запрещено, поэтому используется
        // внешне почти неотличимый символ U+A789 (MODIFIER LETTER COLON).
        string baseName = $"{now:HH}\uA789{now:mm}{suffix}";
        string path = Path.Combine(folder, baseName + ".mp3");
        for (int i = 2; File.Exists(path); i++)
            path = Path.Combine(folder, $"{baseName} ({i}).mp3");
        return path;
    }

    static string Encode(string folder, string suffix, IWaveProvider src)
    {
        Directory.CreateDirectory(folder);
        string file = UniqueMp3Path(folder, suffix);
        MediaFoundationApi.Startup(); // встроенный в Windows MP3-кодер
        try
        {
            MediaFoundationEncoder.EncodeToMp3(src, file, 192000);
        }
        catch
        {
            try { File.Delete(file); } catch { }
            throw;
        }
        return file;
    }

    // ---------- режим "последние N секунд" ----------
    public string? SaveMp3(string folder)
    {
        var res = new List<IDisposable>();
        try
        {
            ISampleProvider? a = null, b = null;
            double da = 0, db = 0;

            var d1 = _loop.Snapshot(out var f1);
            if (f1 != null && d1.Length >= f1.BlockAlign)
            {
                var ms = new MemoryStream(d1); res.Add(ms);
                a = ToStereo48(ms, f1);
                da = d1.Length / (double)f1.AverageBytesPerSecond;
            }
            if (_micEnabled)
            {
                var d2 = _mic.Snapshot(out var f2);
                if (f2 != null && d2.Length >= f2.BlockAlign)
                {
                    var ms = new MemoryStream(d2); res.Add(ms);
                    b = ToStereo48(ms, f2);
                    db = d2.Length / (double)f2.AverageBytesPerSecond;
                }
            }
            if (a == null && b == null) return null;

            // выравнивание по концу ("сейчас"): более короткий источник сдвигается тишиной
            if (a != null && b != null)
            {
                if (da > db) b = new OffsetSampleProvider(b) { DelayBy = TimeSpan.FromSeconds(da - db) };
                else if (db > da) a = new OffsetSampleProvider(a) { DelayBy = TimeSpan.FromSeconds(db - da) };
            }
            return Encode(folder, "", new MixProvider(a, b));
        }
        finally { foreach (var r in res) r.Dispose(); }
    }

    // ---------- режим "начать / остановить запись" ----------
    public bool StartManual()
    {
        if (IsManual) return false;
        Sink? l = null, m = null;
        if (_loopCap != null) { l = new Sink(); l.NewSegment(_loopCap.WaveFormat); }
        if (_micEnabled && _micCap != null) { m = new Sink(); m.NewSegment(_micCap.WaveFormat); }
        if (l == null && m == null) return false;
        _manLoop = l;
        _manMic = m;
        return true;
    }

    /// <summary>Мгновенно останавливает ручную запись; кодирование выполняется отдельно в SaveManual.</summary>
    public (Sink? L, Sink? M) DetachManual()
    {
        var l = _manLoop; var m = _manMic;
        _manLoop = null; _manMic = null;
        return (l, m);
    }

    public string? SaveManual(Sink? l, Sink? m, string folder)
    {
        var res = new List<IDisposable>();
        try
        {
            var a = l != null ? FromSegments(l.Finish(), res) : null;
            var b = m != null ? FromSegments(m.Finish(), res) : null;
            if (a == null && b == null) return null;
            return Encode(folder, " Rec", new MixProvider(a, b));
        }
        finally
        {
            foreach (var r in res) r.Dispose();
            l?.Cleanup();
            m?.Cleanup();
        }
    }

    static ISampleProvider? FromSegments(List<(string Path, WaveFormat Fmt)> segs, List<IDisposable> res)
    {
        var list = new List<ISampleProvider>();
        foreach (var (path, fmt) in segs)
        {
            var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            res.Add(fs);
            if (fs.Length < fmt.BlockAlign) continue;
            list.Add(ToStereo48(fs, fmt));
        }
        if (list.Count == 0) return null;
        return list.Count == 1 ? list[0] : new ConcatenatingSampleProvider(list);
    }

    public void Dispose()
    {
        try { _enum.UnregisterEndpointNotificationCallback(_watcher); } catch { }
        StopLoopback();
        StopMic();
        _manLoop?.Cleanup();
        _manMic?.Cleanup();
        _enum.Dispose();
    }

    sealed class Watcher : IMMNotificationClient
    {
        readonly Action<DataFlow> _changed;
        public Watcher(Action<DataFlow> changed) => _changed = changed;
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string id)
        {
            if (role == Role.Multimedia) _changed(flow);
        }
        public void OnDeviceStateChanged(string deviceId, DeviceState newState) { }
        public void OnDeviceAdded(string pwstrDeviceId) { }
        public void OnDeviceRemoved(string deviceId) { }
        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }
    }
}
