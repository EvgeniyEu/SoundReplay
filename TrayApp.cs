using Microsoft.Win32;

namespace SoundReplay;

public sealed class TrayApp : ApplicationContext
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string AppName = "SoundReplay";
    const int IdReplay = 1, IdRec = 2;
    static readonly int[] Durations = { 10, 15, 30, 60, 120, 300 };

    readonly Settings _s = Settings.Load();
    readonly NotifyIcon _tray;
    readonly Recorder _rec;
    readonly HotkeyWindow _hk = new();
    readonly SynchronizationContext _ui = SynchronizationContext.Current ?? new SynchronizationContext();
    readonly Icon _iconIdle = MakeIcon(false), _iconRec = MakeIcon(true);
    readonly ToolStripMenuItem _miRec = new(), _miHotkey = new(), _miRecKey = new(), _miPath = new(),
        _miDuration = new(), _miMic = new(), _miAuto = new(), _miToast = new(), _miOpen = new(), _miExit = new();
    int _saving;

    public TrayApp()
    {
        _rec = new Recorder(_s.DurationSeconds, _s.RecordMic);

        _miRec.Click += (_, _) => ToggleRecording();
        _miHotkey.Click += (_, _) => ChangeHotkey(false);
        _miRecKey.Click += (_, _) => ChangeHotkey(true);
        _miPath.Click += (_, _) => ChangePath();

        foreach (var d in Durations)
        {
            string label = d >= 60 ? Loc.T($"{d / 60} min", $"{d / 60} мин") : Loc.T($"{d} sec", $"{d} сек");
            var item = new ToolStripMenuItem(label) { Tag = d };
            item.Click += (_, _) => SetDuration(d);
            _miDuration.DropDownItems.Add(item);
        }

        _miMic.CheckOnClick = true;
        _miMic.Checked = _s.RecordMic;
        _miMic.Click += (_, _) =>
        {
            _s.RecordMic = _miMic.Checked;
            _s.Save();
            if (!_rec.SetMicEnabled(_s.RecordMic)) Balloon(MicError, true);
        };

        _miAuto.CheckOnClick = true;
        _miAuto.Checked = IsAutostart();
        _miAuto.Click += (_, _) => SetAutostart(_miAuto.Checked);

        _miToast.CheckOnClick = true;
        _miToast.Checked = _s.ShowToast;
        _miToast.Click += (_, _) => { _s.ShowToast = _miToast.Checked; _s.Save(); };

        _miOpen.Click += (_, _) => OpenFolder();
        _miExit.Click += (_, _) => ExitThread();

        var menu = new ContextMenuStrip();
        menu.Items.AddRange(new ToolStripItem[]
        {
            _miRec, new ToolStripSeparator(),
            _miHotkey, _miRecKey, _miPath, _miDuration, _miMic, new ToolStripSeparator(),
            _miOpen, _miAuto, _miToast, new ToolStripSeparator(), _miExit
        });

        _tray = new NotifyIcon { Icon = _iconIdle, ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => OpenFolder();

        _hk.Pressed += OnHotkey;
        if (!_hk.Register(IdReplay, _s.Key, _s.Ctrl, _s.Alt, _s.Shift))
            Balloon(HotkeyBusy(_s.HotkeyText), true);
        if (!_hk.Register(IdRec, _s.RecKey, _s.RecCtrl, _s.RecAlt, _s.RecShift))
            Balloon(HotkeyBusy(_s.RecHotkeyText), true);

        try { Directory.CreateDirectory(_s.SavePath); } catch { }

        if (!_rec.TryStartLoopback())
            Balloon(Loc.T("Could not start audio capture: no output device.", "Не удалось начать запись звука: нет устройства вывода."), true);
        if (_s.RecordMic && !_rec.TryStartMic())
            Balloon(MicError, true);

        RefreshMenu();
    }

    static string MicError => Loc.T(
        "Could not start the microphone. Check the device and microphone access in Windows settings.",
        "Не удалось включить микрофон: проверьте устройство и доступ к микрофону в настройках Windows.");

    static string HotkeyBusy(string k) => Loc.T(
        $"Could not register {k}: it may be used by another program. Choose another key in the tray menu.",
        $"Не удалось занять клавишу {k} — возможно, она занята другой программой. Выберите другую в меню значка.");

    void RefreshMenu()
    {
        bool on = _rec.IsManual;
        _miRec.Text = on
            ? Loc.T($"Stop recording ({_s.RecHotkeyText})", $"Остановить запись ({_s.RecHotkeyText})")
            : Loc.T($"Start recording ({_s.RecHotkeyText})", $"Начать запись ({_s.RecHotkeyText})");
        _miHotkey.Text = Loc.T($"Save-last hotkey: {_s.HotkeyText}…", $"Горячая клавиша «последние секунды»: {_s.HotkeyText}…");
        _miRecKey.Text = Loc.T($"Start/stop hotkey: {_s.RecHotkeyText}…", $"Горячая клавиша записи: {_s.RecHotkeyText}…");
        _miPath.Text = Loc.T("Save folder…", "Папка сохранения…");
        _miPath.ToolTipText = _s.SavePath;
        _miDuration.Text = Loc.T("Length of saved fragment", "Длительность записи");
        _miMic.Text = Loc.T("Record microphone", "Записывать микрофон");
        _miOpen.Text = Loc.T("Open recordings folder", "Открыть папку с записями");
        _miAuto.Text = Loc.T("Start with Windows", "Запускать с Windows");
        _miToast.Text = Loc.T("Save notifications", "Уведомление о сохранении");
        _miExit.Text = Loc.T("Exit", "Выход");
        foreach (ToolStripMenuItem i in _miDuration.DropDownItems)
            i.Checked = (int)i.Tag! == _s.DurationSeconds;

        _tray.Icon = on ? _iconRec : _iconIdle;
        _tray.Text = Trim(on
            ? Loc.T($"● REC — {_s.RecHotkeyText} to stop", $"● ЗАПИСЬ — {_s.RecHotkeyText}: стоп")
            : $"SoundReplay — {_s.HotkeyText} / {_s.RecHotkeyText}");
    }

    static string Trim(string t) => t.Length > 62 ? t[..62] : t;

    void ChangeHotkey(bool rec)
    {
        string title = rec ? Loc.T("Start/stop recording hotkey", "Горячая клавиша записи")
                           : Loc.T("Save-last hotkey", "Горячая клавиша «последние секунды»");
        using var dlg = new HotkeyDialog(title, rec ? _s.RecHotkeyText : _s.HotkeyText);
        if (dlg.ShowDialog() != DialogResult.OK) return;

        int id = rec ? IdRec : IdReplay;
        if (_hk.Register(id, dlg.Key, dlg.Ctrl, dlg.Alt, dlg.Shift))
        {
            if (rec) { _s.RecKey = dlg.Key; _s.RecCtrl = dlg.Ctrl; _s.RecAlt = dlg.Alt; _s.RecShift = dlg.Shift; }
            else { _s.Key = dlg.Key; _s.Ctrl = dlg.Ctrl; _s.Alt = dlg.Alt; _s.Shift = dlg.Shift; }
            _s.Save();
        }
        else
        {
            if (rec) _hk.Register(id, _s.RecKey, _s.RecCtrl, _s.RecAlt, _s.RecShift);
            else _hk.Register(id, _s.Key, _s.Ctrl, _s.Alt, _s.Shift);
            MessageBox.Show(
                Loc.T("This combination is used by another program. Choose another one.",
                      "Эта комбинация занята другой программой. Выберите другую."),
                "SoundReplay", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        RefreshMenu();
    }

    void ChangePath()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = Loc.T("Folder for saved recordings", "Папка для сохранения записей"),
            SelectedPath = Directory.Exists(_s.SavePath) ? _s.SavePath : "",
            UseDescriptionForTitle = true
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        _s.SavePath = dlg.SelectedPath;
        _s.Save();
        RefreshMenu();
    }

    void SetDuration(int sec)
    {
        _s.DurationSeconds = sec;
        _s.Save();
        _rec.SetSeconds(sec); // буфер начинается заново
        RefreshMenu();
    }

    void OnHotkey(int id)
    {
        if (id == IdReplay) SaveReplay();
        else if (id == IdRec) ToggleRecording();
    }

    void SaveReplay()
    {
        if (Interlocked.Exchange(ref _saving, 1) == 1) return;
        string folder = _s.SavePath;
        Task.Run(() =>
        {
            try
            {
                var file = _rec.SaveMp3(folder);
                if (file != null && _s.ShowToast)
                    _ui.Post(_ => Balloon(Loc.T("Saved: ", "Сохранено: ") + Path.GetFileName(file), false), null);
            }
            catch (Exception ex)
            {
                _ui.Post(_ => Balloon(Loc.T("Save error: ", "Ошибка сохранения: ") + ex.Message, true), null);
            }
            finally { Interlocked.Exchange(ref _saving, 0); }
        });
    }

    void ToggleRecording()
    {
        if (!_rec.IsManual)
        {
            if (_rec.StartManual())
            {
                RefreshMenu();
                if (_s.ShowToast) Balloon(Loc.T("Recording started", "Запись начата"), false);
            }
            else Balloon(Loc.T("Nothing to record: no audio device.", "Нечего записывать: нет аудиоустройства."), true);
            return;
        }

        string folder = _s.SavePath;
        var (l, m) = _rec.DetachManual();   // остановка мгновенная
        RefreshMenu();
        Task.Run(() =>                      // кодирование в mp3 — в фоне
        {
            try
            {
                var file = _rec.SaveManual(l, m, folder);
                if (file != null && _s.ShowToast)
                    _ui.Post(_ => Balloon(Loc.T("Saved: ", "Сохранено: ") + Path.GetFileName(file), false), null);
            }
            catch (Exception ex)
            {
                _ui.Post(_ => Balloon(Loc.T("Save error: ", "Ошибка сохранения: ") + ex.Message, true), null);
            }
        });
    }

    void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(_s.SavePath);
            System.Diagnostics.Process.Start("explorer.exe", $"\"{_s.SavePath}\"");
        }
        catch { }
    }

    void Balloon(string text, bool error) =>
        _tray.ShowBalloonTip(3000, "SoundReplay", text, error ? ToolTipIcon.Warning : ToolTipIcon.Info);

    static bool IsAutostart()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(AppName) != null;
    }

    static void SetAutostart(bool on)
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
        if (k == null) return;
        if (on) k.SetValue(AppName, $"\"{Environment.ProcessPath}\"");
        else k.DeleteValue(AppName, false);
    }

    static Icon MakeIcon(bool recording)
    {
        if (!recording)
        {
            try
            {
                var exeIcon = Environment.ProcessPath is { } exe ? Icon.ExtractAssociatedIcon(exe) : null;
                if (exeIcon != null) return exeIcon;
            }
            catch { }
        }
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(Brushes.Crimson, 2, 2, 28, 28);
            if (recording) g.FillRectangle(Brushes.White, 10, 10, 12, 12);   // "стоп"
            else g.FillEllipse(Brushes.White, 11, 11, 10, 10);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    protected override void ExitThreadCore()
    {
        _tray.Visible = false;
        _tray.Dispose();
        _hk.Dispose();
        _rec.Dispose();
        _iconIdle.Dispose();
        _iconRec.Dispose();
        base.ExitThreadCore();
    }
}
