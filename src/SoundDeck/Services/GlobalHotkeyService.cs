using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using SoundDeck.Models;

namespace SoundDeck.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private readonly Dictionary<int, Guid> _registrations = [];
    private HwndSource? _source;
    private IntPtr _handle;

    public event Action<Guid>? HotkeyPressed;

    public void Attach(Window window)
    {
        _handle = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(_handle);
        _source.AddHook(WndProc);
    }

    public IReadOnlyList<string> Register(IEnumerable<SoundItem> sounds)
    {
        UnregisterAll();
        var errors = new List<string>();
        var id = 1200;

        foreach (var sound in sounds.Where(sound => sound.IsGlobalHotkey && !string.IsNullOrWhiteSpace(sound.Hotkey)))
        {
            if (!TryParse(sound.Hotkey, out var modifiers, out var key) ||
                !RegisterHotKey(_handle, id, modifiers | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(key)))
            {
                errors.Add(sound.Name);
                continue;
            }

            _registrations[id] = sound.Id;
            id++;
        }

        return errors;
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey && _registrations.TryGetValue(wParam.ToInt32(), out var soundId))
        {
            HotkeyPressed?.Invoke(soundId);
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static bool TryParse(string value, out uint modifiers, out Key key)
    {
        modifiers = 0;
        key = Key.None;
        foreach (var part in value.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL": modifiers |= 0x0002; break;
                case "ALT": modifiers |= 0x0001; break;
                case "SHIFT": modifiers |= 0x0004; break;
                case "WIN": modifiers |= 0x0008; break;
                default:
                    if (!Enum.TryParse(part, true, out key))
                        return false;
                    break;
            }
        }
        return key != Key.None;
    }

    private void UnregisterAll()
    {
        foreach (var id in _registrations.Keys)
            UnregisterHotKey(_handle, id);
        _registrations.Clear();
    }

    public void Dispose()
    {
        UnregisterAll();
        _source?.RemoveHook(WndProc);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr windowHandle, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr windowHandle, int id);
}
