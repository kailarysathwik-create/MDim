using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MDim.App.Services;

public enum HotkeyAction
{
    ToggleNightMode = 1, // Alt+D+M
    ToggleFocusDim = 2,  // Alt+D+F
    ToggleLyrics = 3,    // Alt+D+L
    ToggleGlow = 4,      // Alt+D+G
    OffsetEarlier = 5,   // Alt+D+Left
    OffsetLater = 6,     // Alt+D+Right
    ToggleFisheye = 7    // Alt+D+E
}

/// <summary>
/// Ultra-fast low-level keyboard hook (WH_KEYBOARD_LL) for 3-key chords (Alt+D+Key).
/// Fires once per chord press, ignores key repeat, lets media/volume keys pass untouched,
/// and never logs or stores keystrokes.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;

    private const uint VK_LEFT = 0x25;
    private const uint VK_RIGHT = 0x27;
    private const uint VK_D = 0x44;
    private const uint VK_E = 0x45;
    private const uint VK_F = 0x46;
    private const uint VK_G = 0x47;
    private const uint VK_L = 0x4C;
    private const uint VK_M = 0x4D;
    private const uint VK_MENU = 0x12;
    private const uint VK_LMENU = 0xA4;
    private const uint VK_RMENU = 0xA5;

    private const int BIT_ALT = 1 << 0;
    private const int BIT_D = 1 << 1;
    private const int BIT_M = 1 << 2;
    private const int BIT_F = 1 << 3;
    private const int BIT_L = 1 << 4;
    private const int BIT_G = 1 << 5;
    private const int BIT_LEFT = 1 << 6;
    private const int BIT_RIGHT = 1 << 7;
    private const int BIT_E = 1 << 8;

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public nuint dwExtraInfo;
    }

    private delegate nint LowLevelKeyboardProc(int nCode, nint wParam, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint SetWindowsHookExW(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? lpModuleName);

    private readonly LowLevelKeyboardProc _hookProc;
    private nint _hookHandle;
    private int _held;
    private int _fired;
    private bool _disposed;

    public event EventHandler<HotkeyAction>? HotkeyPressed;

    public GlobalHotkeyService()
    {
        _hookProc = HookCallback;
        using var proc = Process.GetCurrentProcess();
        using var mod = proc.MainModule;
        nint hMod = GetModuleHandleW(mod?.ModuleName);
        _hookHandle = SetWindowsHookExW(WH_KEYBOARD_LL, _hookProc, hMod, 0);
    }

    private nint HookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            int msg = (int)wParam;
            bool isDown = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
            bool isUp = msg == WM_KEYUP || msg == WM_SYSKEYUP;

            if (isDown || isUp)
            {
                uint vk = (uint)Marshal.ReadInt32(lParam);
                int bit = MapBit(vk);

                if (bit != 0)
                {
                    if (isUp)
                    {
                        _held &= ~bit;
                        if (bit == BIT_ALT || bit == BIT_D)
                            _fired = 0;
                        else
                            _fired &= ~bit;
                    }
                    else
                    {
                        _held |= bit;

                        if ((_held & (BIT_ALT | BIT_D)) == (BIT_ALT | BIT_D) && bit is not (BIT_ALT or BIT_D))
                        {
                            if ((_fired & bit) == 0)
                            {
                                _fired |= bit;
                                var action = MapAction(bit);
                                if (action != 0)
                                {
                                    // Dispatch off the hook thread immediately so Windows never stalls input.
                                    ThreadPool.UnsafeQueueUserWorkItem(static state =>
                                    {
                                        var (svc, act) = ((GlobalHotkeyService, HotkeyAction))state!;
                                        svc.HotkeyPressed?.Invoke(svc, act);
                                    }, (this, action));
                                    return (nint)1;
                                }
                            }
                            else
                            {
                                // Swallow auto-repeat while chord is held.
                                return (nint)1;
                            }
                        }
                    }
                }
            }
        }

        return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private static int MapBit(uint vk) => vk switch
    {
        VK_MENU or VK_LMENU or VK_RMENU => BIT_ALT,
        VK_D => BIT_D,
        VK_M => BIT_M,
        VK_E => BIT_E,
        VK_F => BIT_F,
        VK_L => BIT_L,
        VK_G => BIT_G,
        VK_LEFT => BIT_LEFT,
        VK_RIGHT => BIT_RIGHT,
        _ => 0
    };

    private static HotkeyAction MapAction(int bit) => bit switch
    {
        BIT_M => HotkeyAction.ToggleNightMode,
        BIT_E => HotkeyAction.ToggleFisheye,
        BIT_F => HotkeyAction.ToggleFocusDim,
        BIT_L => HotkeyAction.ToggleLyrics,
        BIT_G => HotkeyAction.ToggleGlow,
        BIT_LEFT => HotkeyAction.OffsetEarlier,
        BIT_RIGHT => HotkeyAction.OffsetLater,
        _ => 0
    };

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_hookHandle != nint.Zero)
        {
            UnhookWindowsHookEx(_hookHandle);
            _hookHandle = nint.Zero;
        }
    }
}
