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
        if (!$style -or ($style -band 0x00CB0000)) { throw "Unexpected native caption or buttons." }
        if ($command -in 0, 9 -and !($style -band 0x00040000)) { throw "Missing resize frame." }
        if ($command -eq 3 -and !($style -band 0x01000000)) { throw "Maximize failed." }
        if ($command -eq 6 -and !($style -band 0x20000000)) { throw "Minimize failed." }
        if ($command -eq 9 -and ($style -band 0x21000000)) { throw "Restore failed." }
    }
} finally {
    if (!$app.HasExited) {
        [void]$app.CloseMainWindow()
        if (!$app.WaitForExit(5000)) { $app.Kill() }
    }
}
