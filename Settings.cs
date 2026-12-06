using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoundReplay;

public class Settings
{
    // Горячая клавиша "сохранить последние N секунд"
    public Keys Key { get; set; } = Keys.F3;
    public bool Ctrl { get; set; }
    public bool Alt { get; set; }
    public bool Shift { get; set; }

    // Горячая клавиша "начать / остановить запись"
    public Keys RecKey { get; set; } = Keys.F4;
    public bool RecCtrl { get; set; }
    public bool RecAlt { get; set; }
    public bool RecShift { get; set; }

    public string SavePath { get; set; } = DefaultSavePath();
    public int DurationSeconds { get; set; } = 30;
    public bool RecordMic { get; set; } = true;
    public bool ShowToast { get; set; } = true;

    [JsonIgnore] public string HotkeyText => Fmt(Key, Ctrl, Alt, Shift);
    [JsonIgnore] public string RecHotkeyText => Fmt(RecKey, RecCtrl, RecAlt, RecShift);

    static string Fmt(Keys k, bool c, bool a, bool s) =>
        (c ? "Ctrl + " : "") + (a ? "Alt + " : "") + (s ? "Shift + " : "") + k;

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(
        [MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    static string DownloadsPath()
    {
        try
        {
            // FOLDERID_Downloads
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0)
            {
                var s = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
                if (!string.IsNullOrEmpty(s)) return s;
            }
        }
        catch { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    public static string DefaultSavePath() => Path.Combine(DownloadsPath(), "SR30");

    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SoundReplay", "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
                // папки по умолчанию из прошлых версий -> новая
                var old1 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "SoundReplay");
                var old2 = Path.Combine(DownloadsPath(), "Запись30сек");
                if (string.Equals(s.SavePath, old1, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(s.SavePath, old2, StringComparison.OrdinalIgnoreCase))
                    s.SavePath = DefaultSavePath();
                return s;
            }
        }
        catch { }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
