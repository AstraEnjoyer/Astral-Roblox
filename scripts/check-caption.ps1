# Run on a clean Windows test desktop after building Lumio in Release.
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class CaptionCheck {
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")]
    public static extern uint GetStyle(IntPtr window, int index);
    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr window, int command);

    private struct Rect { public int Left, Top, Right, Bottom; }
    private struct Point { public int X, Y; }
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr window, ref Point point);
    [DllImport("user32.dll", EntryPoint="SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    public static void CheckFrame(IntPtr window, bool restored) {
        var origin = new Point();
        if (!GetWindowRect(window, out var rect) || !ClientToScreen(window, ref origin))
            throw new Exception("Cannot measure window frame.");
        Console.WriteLine("Top inset: {0}px", origin.Y - rect.Top);
        if (origin.Y != rect.Top) throw new Exception("Window frame reserves space above the client.");
        if (!restored) return;

        // WM_NCHITTEST at the top centre must still return HTTOP for resizing.
        int position = ((rect.Top + 1) << 16) | (((rect.Left + rect.Right) / 2) & 0xffff);
        var hit = SendMessage(window, 0x84, IntPtr.Zero, new IntPtr(position));
        if (hit.ToInt64() != 12) throw new Exception("Expected HTTOP, got " + hit);
    }
}
'@
$app = Start-Process -FilePath "$PSScriptRoot/../src/Lumio.Desktop/bin/Release/net10.0/Lumio.exe" -PassThru
try {
    for ($i = 0; $i -lt 100; $i++) {
        $app.Refresh()
        if ($app.HasExited) { throw "Lumio exited before opening a window." }
        if ($app.MainWindowHandle -ne 0) { break }
        Start-Sleep -Milliseconds 200
    }
    $window = $app.MainWindowHandle
    if ($window -eq 0) { throw "No Lumio window found." }
    # Check the real HWND on startup, maximize, restore, minimize and restore.
    foreach ($command in 0, 3, 9, 6, 9) {
        if ($command) { [void][CaptionCheck]::ShowWindow($window, $command) }
        Start-Sleep -Milliseconds 750
        $style = [CaptionCheck]::GetStyle($window, -16)
        Write-Host ('ShowWindow {0} style 0x{1:X8}' -f $command, $style)
        if ($command -ne 6) { [CaptionCheck]::CheckFrame($window, ($command -ne 3)) }
        if (!$style -or ($style -band 0x00CB0000)) { throw "Unexpected native caption or buttons." }
        if ($command -in 0, 9 -and !($style -band 0x00040000)) { throw "Missing resize frame." }
        if ($command -eq 3 -and !($style -band 0x01000000)) { throw "Maximize failed." }
        if ($command -eq 6 -and !($style -band 0x20000000)) { throw "Minimize failed." }
        if ($command -eq 9 -and ($style -band 0x21000000)) { throw "Restore failed." }
    }
    # A second launch must restore this HWND and exit without starting another UI.
    [void][CaptionCheck]::ShowWindow($window, 6)
    Start-Sleep -Milliseconds 500
    if (!([CaptionCheck]::GetStyle($window, -16) -band 0x20000000)) { throw "Expected minimized window." }
    $second = Start-Process -FilePath $app.Path -PassThru
    try {
        if (!$second.WaitForExit(10000) -or $second.ExitCode -ne 0) { throw "Second launch failed to exit cleanly." }
        for ($i = 0; $i -lt 50; $i++) {
            if (!([CaptionCheck]::GetStyle($window, -16) -band 0x20000000)) { break }
            Start-Sleep -Milliseconds 100
        }
        $app.Refresh()
        if ($app.HasExited -or $app.MainWindowHandle -ne $window -or
            ([CaptionCheck]::GetStyle($window, -16) -band 0x20000000)) { throw "Original window was not restored." }
    } finally {
        if (!$second.HasExited) { $second.Kill() }
    }
} finally {
    if (!$app.HasExited) {
        [void]$app.CloseMainWindow()
        if (!$app.WaitForExit(5000)) { $app.Kill() }
    }
}
