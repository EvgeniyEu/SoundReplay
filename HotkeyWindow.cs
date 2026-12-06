using System.Runtime.InteropServices;

namespace SoundReplay;

public sealed class HotkeyWindow : NativeWindow, IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    const int WM_HOTKEY = 0x0312;
    public event Action<int>? Pressed;

    public HotkeyWindow() => CreateHandle(new CreateParams());

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY) Pressed?.Invoke(m.WParam.ToInt32());
        base.WndProc(ref m);
    }

    public bool Register(int id, Keys key, bool ctrl, bool alt, bool shift)
    {
        UnregisterHotKey(Handle, id);
        uint mod = 0x4000; // MOD_NOREPEAT
        if (alt) mod |= 1;
        if (ctrl) mod |= 2;
        if (shift) mod |= 4;
        return RegisterHotKey(Handle, id, mod, (uint)key);
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero)
        {
            UnregisterHotKey(Handle, 1);
            UnregisterHotKey(Handle, 2);
            DestroyHandle();
        }
    }
}
