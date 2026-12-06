using Microsoft.Win32;

namespace SoundReplay;

/// <summary>Язык интерфейса. Выбирается в установщике (HKCU\Software\SoundReplay\Language = en | ru).</summary>
static class Loc
{
    public static bool Ru { get; private set; }

    public static void Init()
    {
        string? v = null;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\SoundReplay");
            v = k?.GetValue("Language") as string;
        }
        catch { }
        Ru = string.Equals(v, "ru", StringComparison.OrdinalIgnoreCase);
    }

    public static string T(string en, string ru) => Ru ? ru : en;
}
