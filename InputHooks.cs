using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace ShowMeHow;

public enum MouseBtn { Left, Right, Middle }

/// <summary>
/// System-wide keyboard and mouse hooks. They only watch: every event is passed on untouched.
/// Detects a double-tap of Shift (two quick Shift taps with no other key between) and reports
/// clicks and key activity so the tutor can tell when the user has done a step.
/// </summary>
public sealed class InputHooks : IDisposable
{
    public event Action? DoubleShift;
    public event Action<int, int, MouseBtn>? MouseDown;   // physical screen pixels
    public event Action<int, int, MouseBtn>? MouseUp;
    public event Action? KeyActivity;
    public event Action? WheelActivity;

    private const int TapMaxMs = 300;     // a tap is a short press
    private const int GapMaxMs = 350;     // the second tap must start this soon after the first ends

    private readonly Dispatcher _ui;
    private readonly Native.LowLevelProc _kbProc, _msProc; // keep the delegates alive
    private IntPtr _kbHook, _msHook;

    private bool _shiftDown, _cleanTap, _armed, _swallowNextUp;
    private long _tapStart, _lastTapUp;

    public InputHooks()
    {
        _ui = Dispatcher.CurrentDispatcher;
        _kbProc = KeyboardProc;
        _msProc = MouseProc;
        var mod = Native.GetModuleHandle(null);
        _kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _kbProc, mod, 0);
        _msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _msProc, mod, 0);
        if (_kbHook == IntPtr.Zero || _msHook == IntPtr.Zero)
            throw new InvalidOperationException($"Couldn't install input hooks (error {Marshal.GetLastWin32Error()}).");
    }

    private static bool IsShift(uint vk) => vk is 0x10 or 0xA0 or 0xA1;

    private IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            int msg = (int)wParam;
            bool down = msg is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN;
            bool up = msg is Native.WM_KEYUP or Native.WM_SYSKEYUP;
            bool injected = (k.flags & Native.LLKHF_INJECTED) != 0;

            if (!injected)
            {
                long now = Environment.TickCount64;
                if (IsShift(k.vkCode))
                {
                    if (down && !_shiftDown)
                    {
                        _shiftDown = true;
                        if (_armed && now - _lastTapUp <= GapMaxMs)
                        {
                            _armed = false;
                            _swallowNextUp = true;
                            _ui.BeginInvoke(() => DoubleShift?.Invoke());
                        }
                        else
                        {
                            _tapStart = now;
                            _cleanTap = true;
                        }
                    }
                    else if (up)
                    {
                        _shiftDown = false;
                        if (_swallowNextUp) _swallowNextUp = false;
                        else if (_cleanTap && now - _tapStart <= TapMaxMs) { _armed = true; _lastTapUp = now; }
                        else _armed = false;
                    }
                }
                else if (down)
                {
                    // Shift used as a modifier (Shift+A etc.) is not a tap.
                    _cleanTap = false;
                    _armed = false;
                    _ui.BeginInvoke(() => KeyActivity?.Invoke());
                }
            }
        }
        return Native.CallNextHookEx(_kbHook, nCode, wParam, lParam);
    }

    private IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var m = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
            if ((m.flags & Native.LLMHF_INJECTED) == 0)
            {
                int x = m.pt.X, y = m.pt.Y;
                switch ((int)wParam)
                {
                    case Native.WM_LBUTTONDOWN: Down(x, y, MouseBtn.Left); break;
                    case Native.WM_RBUTTONDOWN: Down(x, y, MouseBtn.Right); break;
                    case Native.WM_MBUTTONDOWN: Down(x, y, MouseBtn.Middle); break;
                    case Native.WM_LBUTTONUP: _ui.BeginInvoke(() => MouseUp?.Invoke(x, y, MouseBtn.Left)); break;
                    case Native.WM_RBUTTONUP: _ui.BeginInvoke(() => MouseUp?.Invoke(x, y, MouseBtn.Right)); break;
                    case Native.WM_MOUSEWHEEL: _ui.BeginInvoke(() => WheelActivity?.Invoke()); break;
                }
            }
        }
        return Native.CallNextHookEx(_msHook, nCode, wParam, lParam);
    }

    private void Down(int x, int y, MouseBtn b)
    {
        _armed = false; // Shift+click is not a double-tap
        _cleanTap = false;
        _ui.BeginInvoke(() => MouseDown?.Invoke(x, y, b));
    }

    public void Dispose()
    {
        if (_kbHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(_kbHook); _kbHook = IntPtr.Zero; }
        if (_msHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(_msHook); _msHook = IntPtr.Zero; }
    }
}
