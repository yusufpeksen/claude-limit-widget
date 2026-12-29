<#
Starts the real widget on a real desktop and checks that it embeds itself in the taskbar.
With -Vertical it first moves the taskbar to the left edge, which restarts Explorer: meant for CI machines.
#>
param([switch]$Vertical, [string]$Screenshot = 'smoke.png')
$ErrorActionPreference = 'Stop'

Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Collections.Generic; using System.Drawing; using System.Runtime.InteropServices; using System.Text;
public static class Desk {
    [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rr, B; }
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, IntPtr t);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, IntPtr c, string t);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int c);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    static Desk() { SetProcessDPIAware(); }
    public static IntPtr Bar() { return FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", IntPtr.Zero); }
    public static IntPtr Widget() { return Bar() == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(Bar(), IntPtr.Zero, IntPtr.Zero, "ClaudeLimitWidget"); }
    public static Rectangle Rect(IntPtr h) { R r; GetWindowRect(h, out r); return Rectangle.FromLTRB(r.L, r.T, r.Rr, r.B); }
    public static bool TrayReady() { var t = Bar() == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(Bar(), IntPtr.Zero, "TrayNotifyWnd", IntPtr.Zero); return t != IntPtr.Zero && Rect(t).Width > 0; }
    public static bool Visible(IntPtr h) { return IsWindowVisible(h); }
    public static string Children() {
        var o = new StringBuilder();
        for (var h = GetWindow(Bar(), 5); h != IntPtr.Zero; h = GetWindow(h, 2)) { var s = new StringBuilder(200); GetClassName(h, s, 200); o.AppendLine("  " + s + " " + Rect(h) + " visible=" + IsWindowVisible(h)); }
        return o.ToString();
    }
    public static void Shot(string f, int w, int h) { using (var b = new Bitmap(w, h)) using (var g = Graphics.FromImage(b)) { g.CopyFromScreen(0, 0, 0, 0, b.Size); b.Save(f); } }
}
'@
Add-Type -AssemblyName System.Windows.Forms

function Wait-Until([scriptblock]$Condition, [int]$Seconds) {
    for ($i = 0; $i -lt $Seconds * 4; $i++) { if (& $Condition) { return $true }; Start-Sleep -Milliseconds 250 }
    return $false
}

$os = Get-CimInstance Win32_OperatingSystem
"$($os.Caption) $($os.Version) $env:PROCESSOR_ARCHITECTURE"

if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer }
if ($Vertical) {
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3'
    if (-not (Wait-Until { Test-Path $key } 20)) { throw 'No taskbar settings to change' }
    $settings = (Get-ItemProperty $key).Settings
    $settings[12] = 0
    Set-ItemProperty $key Settings $settings
    Stop-Process -Name explorer -Force
    Start-Sleep 2
    if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer }
}
if (-not (Wait-Until { [Desk]::TrayReady() } 20) -and $env:CI) {
    # Fresh CI images can be stuck on the first-run privacy page, which keeps the taskbar from loading.
    'Skipping the first-run page'
    $policy = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\OOBE'
    New-Item $policy -Force | Out-Null
    Set-ItemProperty $policy DisablePrivacyExperience 1 -Type DWord
    Get-Process WWAHost, UserOOBEBroker, explorer -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep 3
    if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer }
}
$ready = Wait-Until { [Desk]::TrayReady() } 60

# Sample limits, so there is something to draw without an account.
$data = Join-Path $env:LOCALAPPDATA 'ClaudeLimitWidget'
if (Test-Path "$data\last-usage.json") { throw 'The widget is already in use on this PC; not touching its data' }
New-Item -ItemType Directory -Force $data | Out-Null
$now = [DateTime]::UtcNow
@{ five_hour = @{ utilization = 42; resets_at = $now.AddHours(2.2).ToString('o') }; seven_day = @{ utilization = 81; resets_at = $now.AddDays(4.5).ToString('o') } } |
    ConvertTo-Json | Out-File "$data\last-usage.json" -Encoding ascii

$widget = Start-Process (Join-Path $PSScriptRoot '..\ClaudeLimitWidget.exe') -PassThru
try {
    $embedded = Wait-Until { [Desk]::Widget() -ne [IntPtr]::Zero } 20
    Start-Sleep 2
    $screen = [Windows.Forms.SystemInformation]::VirtualScreen
    [Desk]::Shot($Screenshot, $screen.Width, $screen.Height)
    "Taskbar $([Desk]::Rect([Desk]::Bar()))"; [Desk]::Children()
    if (Test-Path "$data\error.log") { throw (Get-Content "$data\error.log" -Raw) }
    if ($widget.HasExited) { throw "Widget exited with code $($widget.ExitCode)" }
    if (-not $ready) { throw 'This machine never finished loading its taskbar' }
    if (-not $embedded) { throw 'Widget did not embed itself in the taskbar' }

    $bar = [Desk]::Rect([Desk]::Bar()); $rect = [Desk]::Rect([Desk]::Widget())
    if (-not [Desk]::Visible([Desk]::Widget())) { throw 'Widget is hidden' }
    if (-not $bar.Contains($rect)) { throw "Widget $rect is outside the taskbar $bar" }
    if ($Vertical -and $bar.Height -le $bar.Width) { throw 'Taskbar did not become vertical' }
    "PASSED: widget at $rect"
}
finally { if (-not $widget.HasExited) { $widget.Kill() } }
