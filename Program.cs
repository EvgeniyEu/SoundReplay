namespace SoundReplay;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, "SoundReplay_SingleInstance", out bool isNew);
        if (!isNew) return;
        Loc.Init();
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}
