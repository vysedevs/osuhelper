using System.Diagnostics;

namespace OsuHelper.Infrastructure.Interop;

public sealed class ForegroundZOrderWatcher : IDisposable
{
    private NativeMethods.WinEventDelegate? _winEventDelegate;
    private IntPtr _hookHandle = IntPtr.Zero;

    public event Action<bool>? ForegroundOsuChanged;

    public void Start()
    {
        if (_hookHandle != IntPtr.Zero) return;

        _winEventDelegate = OnWinEvent;
        _hookHandle = NativeMethods.SetWinEventHook(
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _winEventDelegate,
            0,
            0,
            NativeMethods.WINEVENT_OUTOFCONTEXT);
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (hwnd == IntPtr.Zero) return;

        bool isOsu = false;
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != 0)
            {
                using var proc = Process.GetProcessById((int)pid);
                isOsu = NativeMethods.IsOsuProcessName(proc.ProcessName);
            }
        }
        catch
        {
            // Ignore transient exiting processes.
        }

        ForegroundOsuChanged?.Invoke(isOsu);
    }

    public void Dispose()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
        _winEventDelegate = null;
    }
}
