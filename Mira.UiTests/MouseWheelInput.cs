using System.ComponentModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace Mira.UiTests;

/// <summary>Invokes wheel handling with temporary modifier state on the test UI thread, without sending global input.</summary>
internal static partial class MouseWheelInput
{
    public static void Send(Control control, MouseEventArgs args, Keys modifiers) => Send(control, args, modifiers, "OnMouseWheel");

    public static void Press(Control control, MouseEventArgs args, Keys modifiers) => Send(control, args, modifiers, "OnMouseDown");

    private static void Send(Control control, MouseEventArgs args, Keys modifiers, string method)
    {
        var original = new byte[256];
        if (!GetKeyboardState(original)) throw new Win32Exception(Marshal.GetLastWin32Error());
        var state = (byte[])original.Clone();
        foreach (var key in new[] { Keys.ShiftKey, Keys.LShiftKey, Keys.RShiftKey, Keys.ControlKey, Keys.LControlKey, Keys.RControlKey, Keys.Menu, Keys.LMenu, Keys.RMenu })
            state[(int)key] = 0;
        if ((modifiers & Keys.Control) != 0) state[(int)Keys.ControlKey] = state[(int)Keys.LControlKey] = 0x80;
        if ((modifiers & Keys.Shift) != 0) state[(int)Keys.ShiftKey] = state[(int)Keys.LShiftKey] = 0x80;
        if ((modifiers & Keys.Alt) != 0) state[(int)Keys.Menu] = state[(int)Keys.LMenu] = 0x80;
        ExceptionDispatchInfo? inputFailure = null;
        Win32Exception? restoreFailure = null;
        try
        {
            if (!SetKeyboardState(state)) throw new Win32Exception(Marshal.GetLastWin32Error());
            control.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [args]);
        }
        catch (Exception exception) { inputFailure = ExceptionDispatchInfo.Capture(exception); }
        finally
        {
            if (!SetKeyboardState(original)) restoreFailure = new Win32Exception(Marshal.GetLastWin32Error());
        }

        // Report cleanup failures without hiding an earlier input failure or losing its stack trace.
        if (restoreFailure is not null)
        {
            if (inputFailure is not null)
                throw new AggregateException("Wheel input and keyboard-state restoration failed.", inputFailure.SourceException, restoreFailure);
            throw restoreFailure;
        }
        inputFailure?.Throw();
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetKeyboardState([Out] byte[] state);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetKeyboardState([In] byte[] state);
}
