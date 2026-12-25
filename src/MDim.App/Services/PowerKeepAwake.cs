using System.Runtime.InteropServices;

namespace MDim.App.Services;

/// <summary>
/// Manages Windows display/system keep-awake state and workstation locking for Night Mode.
/// Always releases the execution state on exit or crash.
/// </summary>
public static class PowerKeepAwake
{
    private const uint ES_SYSTEM_REQUIRED = 0x00000001;
    private const uint ES_DISPLAY_REQUIRED = 0x00000002;
    private const uint ES_CONTINUOUS = 0x80000000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SetThreadExecutionState(uint esFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool LockWorkStation();

    private static volatile bool _isHeld;

    public static void Acquire()
    {
        try
        {
            SetThreadExecutionState(ES_CONTINUOUS | ES_DISPLAY_REQUIRED | ES_SYSTEM_REQUIRED);
            _isHeld = true;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to acquire keep-awake state", ex);
        }
    }

    public static void Release()
    {
        if (!_isHeld)
            return;

        try
        {
            SetThreadExecutionState(ES_CONTINUOUS);
            _isHeld = false;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to release keep-awake state", ex);
        }
    }

    public static void LockSession()
    {
        try
        {
            if (!LockWorkStation())
                AppLogger.Error("LockWorkStation returned false");
        }
        catch (Exception ex)
        {
            AppLogger.Error("LockWorkStation threw exception", ex);
        }
    }
}
