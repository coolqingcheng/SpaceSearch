namespace SpaceSearch.Core.Native;

/// <summary>Reliably brings a floating launcher window to the foreground on Windows.</summary>
public static class WindowActivation
{
    /// <summary>
    /// Raises <paramref name="hwnd"/> above other windows and transfers keyboard focus,
    /// working around the Windows foreground lock when triggered from a global hot key.
    /// </summary>
    public static void BringToFront(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var foreground = User32.GetForegroundWindow();
        var currentTid = Kernel32.GetCurrentThreadId();
        var foregroundTid = foreground != IntPtr.Zero ? User32.GetWindowThreadProcessId(foreground, out _) : 0u;
        var attached = foregroundTid != 0
            && foregroundTid != currentTid
            && User32.AttachThreadInput(foregroundTid, currentTid, true);

        try
        {
            User32.ShowWindow(hwnd, User32.SW_SHOW);
            User32.SetWindowPos(
                hwnd,
                User32.HWND_TOPMOST,
                0,
                0,
                0,
                0,
                User32.SWP_NOSIZE | User32.SWP_NOMOVE | User32.SWP_SHOWWINDOW);
            User32.BringWindowToTop(hwnd);
            User32.SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attached)
            {
                User32.AttachThreadInput(foregroundTid, currentTid, false);
            }
        }
    }
}
