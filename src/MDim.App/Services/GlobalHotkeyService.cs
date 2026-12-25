using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace MDim.App.Services;

public enum HotkeyAction
{
    OffsetEarlier = 1,   // Ctrl+Alt+Left
    OffsetLater = 2,     // Ctrl+Alt+Right
    OffsetReset = 3,     // Ctrl+Alt+0
    ToggleGlow = 4,      // Ctrl+Alt+G
    ToggleLyrics = 5     // Ctrl+Alt+L
}

/// <summary>
/// Registers system-wide global hotkeys using Win32 RegisterHotKey on a hidden message-only HwndSource.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_NOREPEAT = 0x4000;

    private const uint VK_LEFT = 0x25;
    private const uint VK_RIGHT = 0x27;
    private const uint VK_0 = 0x30;
    private const uint VK_G = 0x47;
    private const uint VK_L = 0x4C;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    private readonly HwndSource _source;
    private readonly List<int> _registeredIds = [];
    private bool _disposed;

    public event EventHandler<HotkeyAction>? HotkeyPressed;

    public GlobalHotkeyService()
    {
        var p = new HwndSourceParameters("MDimHotkeyWindow")
        {
            Width = 0,
            Height = 0,
            ParentWindow = new nint(-3) // HWND_MESSAGE
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);

        TryRegister(HotkeyAction.OffsetEarlier, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_LEFT);
        TryRegister(HotkeyAction.OffsetLater, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_RIGHT);
        TryRegister(HotkeyAction.OffsetReset, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_0);
        TryRegister(HotkeyAction.ToggleGlow, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_G);
        TryRegister(HotkeyAction.ToggleLyrics, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_L);
    }

    private void TryRegister(HotkeyAction action, uint mods, uint vk)
    {
        int id = (int)action;
        if (RegisterHotKey(_source.Handle, id, mods, vk))
            _registeredIds.Add(id);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (Enum.IsDefined(typeof(HotkeyAction), id))
            {
                HotkeyPressed?.Invoke(this, (HotkeyAction)id);
                handled = true;
            }
        }
        return nint.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        foreach (int id in _registeredIds)
            UnregisterHotKey(_source.Handle, id);
        _registeredIds.Clear();

        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
