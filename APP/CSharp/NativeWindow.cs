using System;
using System.Runtime.InteropServices;

namespace Chomik;

internal static class NativeWindow
{
    private const int ExStyle = -20;
    private const int ToolWindow = 0x00000080;
    private const int AppWindow = 0x00040000;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLongW(IntPtr window, int index, int value);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(IntPtr window, out Rect rectangle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);

    public static void HideFromAltTab(IntPtr window)
    {
        int style = GetWindowLongW(window, ExStyle);
        SetWindowLongW(window, ExStyle, (style | ToolWindow) & ~AppWindow);
        SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0,
            0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
    }

    public static bool IsPrimaryButtonDown()
    {
        int key = GetSystemMetrics(23) == 0 ? 0x01 : 0x02;
        return (GetAsyncKeyState(key) & 0x8000) != 0;
    }

    public static void Move(IntPtr window, int x, int y) =>
        SetWindowPos(window, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);

    public static void BringToFront(IntPtr window)
    {
        const uint flags = 0x0001 | 0x0002 | 0x0010; // No resize, move or activation.
        // Reinsert even an already-topmost window at the top of the stack.
        SetWindowPos(window, new IntPtr(-2), 0, 0, 0, 0, flags);
        SetWindowPos(window, new IntPtr(-1), 0, 0, 0, 0, flags);
    }
}
