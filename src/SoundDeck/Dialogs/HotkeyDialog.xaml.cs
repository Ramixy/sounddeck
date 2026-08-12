using System.Windows;
using System.Windows.Input;

namespace SoundDeck.Dialogs;

public partial class HotkeyDialog : Window
{
    public HotkeyDialog(string currentHotkey, bool isGlobal)
    {
        InitializeComponent();
        Hotkey = currentHotkey;
        GlobalCheckBox.IsChecked = isGlobal;
        HotkeyText.Text = string.IsNullOrWhiteSpace(currentHotkey) ? "Не назначено" : currentHotkey;
    }

    public string Hotkey { get; private set; }
    public bool IsGlobal => GlobalCheckBox.IsChecked == true;

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            DialogResult = false;
            return;
        }

        if (key is Key.Back or Key.Delete)
        {
            Hotkey = string.Empty;
            HotkeyText.Text = "Не назначено";
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        var modifiers = Keyboard.Modifiers;
        if (modifiers == ModifierKeys.None)
        {
            HotkeyText.Text = "Добавьте Ctrl, Alt, Shift или Win";
            return;
        }

        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(key.ToString());
        Hotkey = string.Join("+", parts);
        HotkeyText.Text = Hotkey;
    }

    private void Save_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
