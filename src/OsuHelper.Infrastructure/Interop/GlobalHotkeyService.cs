using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace OsuHelper.Infrastructure.Interop;

public sealed class GlobalHotkeyService : IDisposable
{
    private NativeMethods.LowLevelKeyboardProc? _hookCallback;
    private IntPtr _hookHandle = IntPtr.Zero;

    private int _targetVirtualKey = KeyInterop.VirtualKeyFromKey(Key.F9);
    private bool _requireShift;
    private bool _requireCtrl;
    private bool _requireAlt;
    private DateTime _lastTriggerUtc = DateTime.MinValue;

    public event Action? HotkeyPressed;
    public string CurrentHotkeyDisplay { get; private set; } = "F9";

    public void Start(string hotkeyExpression)
    {
        UpdateHotkey(hotkeyExpression);
        if (_hookHandle != IntPtr.Zero) return;

        _hookCallback = HookCallback;
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        _hookHandle = NativeMethods.SetWindowsHookEx(
            NativeMethods.WH_KEYBOARD_LL,
            _hookCallback,
            NativeMethods.GetModuleHandle(curModule?.ModuleName),
            0);
    }

    public void UpdateHotkey(string hotkeyExpression)
    {
        if (string.IsNullOrWhiteSpace(hotkeyExpression))
            hotkeyExpression = "F9";

        var parts = hotkeyExpression.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        _requireShift = parts.Any(p => p.Equals("Shift", StringComparison.OrdinalIgnoreCase));
        _requireCtrl = parts.Any(p => p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase));
        _requireAlt = parts.Any(p => p.Equals("Alt", StringComparison.OrdinalIgnoreCase));

        var keyToken = parts.LastOrDefault(p =>
            !p.Equals("Shift", StringComparison.OrdinalIgnoreCase) &&
            !p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) &&
            !p.Equals("Control", StringComparison.OrdinalIgnoreCase) &&
            !p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) ?? "F9";

        if (Enum.TryParse<Key>(keyToken, ignoreCase: true, out var parsedKey) && parsedKey != Key.None)
        {
            _targetVirtualKey = KeyInterop.VirtualKeyFromKey(parsedKey);
            CurrentHotkeyDisplay = hotkeyExpression;
        }
        else
        {
            _targetVirtualKey = KeyInterop.VirtualKeyFromKey(Key.F9);
            _requireShift = false;
            _requireCtrl = false;
            _requireAlt = false;
            CurrentHotkeyDisplay = "F9";
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (wParam == (IntPtr)NativeMethods.WM_KEYDOWN || wParam == (IntPtr)NativeMethods.WM_SYSKEYDOWN))
        {
            var kb = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
            if ((int)kb.vkCode == _targetVirtualKey)
            {
                bool shiftDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0;
                bool ctrlDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_CONTROL) & 0x8000) != 0;
                bool altDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0;

                if (shiftDown == _requireShift && ctrlDown == _requireCtrl && altDown == _requireAlt)
                {
                    var now = DateTime.UtcNow;
                    if ((now - _lastTriggerUtc).TotalMilliseconds > 220)
                    {
                        _lastTriggerUtc = now;
                        HotkeyPressed?.Invoke();
                    }
                }
            }
        }

        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
        _hookCallback = null;
    }
}
