namespace SoundReplay;

public sealed class HotkeyDialog : Form
{
    public Keys Key { get; private set; }
    public bool Ctrl { get; private set; }
    public bool Alt { get; private set; }
    public bool Shift { get; private set; }

    public HotkeyDialog(string title, string current)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; TopMost = true;
        ClientSize = new Size(360, 110);
        KeyPreview = true;

        Controls.Add(new Label
        {
            Text = Loc.T("Press the new key combination.\nEsc - cancel.", "Нажмите новую комбинацию клавиш.\nEsc — отмена."),
            AutoSize = false, Left = 12, Top = 10, Width = 336, Height = 40
        });
        Controls.Add(new Label
        {
            Text = Loc.T("Current: ", "Сейчас: ") + current,
            AutoSize = false, Left = 12, Top = 60, Width = 336, Height = 32,
            Font = new Font(Font.FontFamily, 14, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        });
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;
        var k = e.KeyCode;
        if (k is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin) return;
        if (k == Keys.Escape && e.Modifiers == Keys.None) { DialogResult = DialogResult.Cancel; Close(); return; }

        Key = k;
        Ctrl = e.Control; Alt = e.Alt; Shift = e.Shift;
        DialogResult = DialogResult.OK;
        Close();
    }
}
