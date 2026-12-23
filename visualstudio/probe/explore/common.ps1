# Windows PowerShell 5.1: the .NET Framework has the desktop and automation assemblies at hand.
$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class Native
{
    private delegate bool WindowCallback(IntPtr window, IntPtr state);

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields, PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
        public int ICMMethod, ICMIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr state);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string device, int index, ref DevMode mode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettings(ref DevMode mode, int flags);
    [DllImport("user32.dll")] private static extern IntPtr GetProcessWindowStation();
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDesktop(int thread);
    [DllImport("kernel32.dll")] private static extern int GetCurrentThreadId();
    [DllImport("kernel32.dll")] public static extern int WTSGetActiveConsoleSessionId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder text, int size, out int needed);

    public static string ObjectName(IntPtr handle)
    {
        var text = new StringBuilder(256);
        int needed;
        return GetUserObjectInformation(handle, 2, text, text.Capacity * 2, out needed) ? text.ToString() : "?";
    }

    public static string Station() { return ObjectName(GetProcessWindowStation()) + "\\" + ObjectName(GetThreadDesktop(GetCurrentThreadId())); }

    public static List<string> Windows(int process)
    {
        var found = new List<string>();
        var foreground = GetForegroundWindow();
        EnumWindows(delegate(IntPtr window, IntPtr state)
        {
            int owner;
            GetWindowThreadProcessId(window, out owner);
            if (IsWindowVisible(window) && (process == 0 || owner == process))
            {
                var title = new StringBuilder(256);
                var name = new StringBuilder(256);
                Rect rect;
                GetWindowText(window, title, title.Capacity);
                GetClassName(window, name, name.Capacity);
                GetWindowRect(window, out rect);
                string program;
                try { program = System.Diagnostics.Process.GetProcessById(owner).ProcessName; } catch (Exception) { program = "?"; }
                found.Add(string.Format("0x{0:x} {1}({2}) '{3}' [{4}] {5},{6} {7}x{8}{9}{10}", window.ToInt64(), program, owner, title, name,
                    rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top,
                    IsWindowEnabled(window) ? "" : " DISABLED", window == foreground ? " FOREGROUND" : ""));
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static List<string> Modes()
    {
        var modes = new List<string>();
        var mode = new DevMode();
        mode.Size = (short)Marshal.SizeOf(typeof(DevMode));
        for (var index = 0; EnumDisplaySettings(null, index, ref mode); index++)
        {
            var text = mode.PelsWidth + "x" + mode.PelsHeight + "x" + mode.BitsPerPel;
            if (!modes.Contains(text)) { modes.Add(text); }
        }
        return modes;
    }

    public static int Resize(int width, int height)
    {
        var mode = new DevMode();
        mode.Size = (short)Marshal.SizeOf(typeof(DevMode));
        EnumDisplaySettings(null, -1, ref mode);
        mode.PelsWidth = width;
        mode.PelsHeight = height;
        mode.Fields = 0x80000 | 0x100000;
        return ChangeDisplaySettings(ref mode, 0);
    }
}
'@

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$script:clock = [Diagnostics.Stopwatch]::StartNew()

function Say([string]$text) { [Console]::Out.WriteLine(('[{0,6:0.0}] {1}' -f $script:clock.Elapsed.TotalSeconds, $text)) }
function Section([string]$name) { [Console]::Out.WriteLine(''); Say "=== $name" }

function Photo([string]$path) {
    try {
        $bounds = [Windows.Forms.SystemInformation]::VirtualScreen
        $bitmap = New-Object Drawing.Bitmap $bounds.Width, $bounds.Height
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        $graphics.CopyFromScreen($bounds.Location, [Drawing.Point]::Empty, $bounds.Size)
        $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png)
        $graphics.Dispose(); $bitmap.Dispose()
        Say "photo $([IO.Path]::GetFileName($path)) $($bounds.Width)x$($bounds.Height) $((Get-Item $path).Length) bytes"
    } catch { Say "photo failed: $_" }
}

# The text of a window, as an assistive technology reads it.
function ReadWindow([string]$handle) {
    try {
        $root = [Windows.Automation.AutomationElement]::FromHandle([IntPtr][Convert]::ToInt64($handle.Substring(2), 16))
        $all = $root.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition)
        $count = 0
        foreach ($element in $all) {
            $current = $element.Current
            if ($current.Name -and $count -lt 60) { Say "    $($current.ControlType.ProgrammaticName) id='$($current.AutomationId)' '$($current.Name)'"; $count++ }
        }
    } catch { Say "    unreadable: $_" }
}

function Run([string]$file, [string[]]$arguments, [int]$seconds) {
    Say "run $file $($arguments -join ' ')"
    $started = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process -FilePath $file -ArgumentList $arguments -PassThru
    $null = $process.Handle
    if (-not $process.WaitForExit($seconds * 1000)) {
        Say "still running after $seconds s"
        [Native]::Windows(0) | ForEach-Object { Say "  $_" }
        return $process
    }
    Say ('exit code {0} (0x{0:x}) after {1:0.0} s' -f $process.ExitCode, $started.Elapsed.TotalSeconds)
    return $process
}

function KillTree([int]$id) { & taskkill /T /F /PID $id 2>&1 | ForEach-Object { Say "  $_" } }

# Watches a process: each change of its visible windows is written down and photographed.
function Watch([Diagnostics.Process]$process, [string]$prefix, [int]$seconds, [string]$until, [int]$settle) {
    $started = [Diagnostics.Stopwatch]::StartNew(); $last = ''; $photos = 0; $since = [Diagnostics.Stopwatch]::StartNew()
    while ($started.Elapsed.TotalSeconds -lt $seconds -and -not $process.HasExited) {
        $windows = [Native]::Windows($process.Id)
        $text = ($windows | ForEach-Object { $_ -replace '^0x\w+ ', '' -replace ' FOREGROUND', '' }) -join "`n"
        if ($text -ne $last) {
            $last = $text; $since.Restart()
            Say "windows of $($process.ProcessName) at $([int]$started.Elapsed.TotalSeconds) s:"
            $windows | ForEach-Object { Say "  $_" }
            Start-Sleep -Milliseconds 700
            if ($photos -lt 8) { $photos++; Photo (Join-Path $Results "$prefix-$photos-$([int]$started.Elapsed.TotalSeconds)s.png") }
        }
        if ($until -and $last -match $until -and $since.Elapsed.TotalSeconds -gt $settle) { Say "settled after $([int]$started.Elapsed.TotalSeconds) s"; break }
        Start-Sleep -Seconds 1
    }
    if ($process.HasExited) { Say "exited with $($process.ExitCode) after $([int]$started.Elapsed.TotalSeconds) s" }
    Photo (Join-Path $Results "$prefix-end.png")
    foreach ($window in [Native]::Windows($process.Id)) { Say "text of $window"; ReadWindow ($window -split ' ')[0] }
}

function Tail([string]$path, [int]$lines) {
    if (-not (Test-Path $path)) { Say "no file $path"; return }
    Say "--- $path ($((Get-Item $path).Length) bytes)"
    Get-Content $path -Tail $lines | ForEach-Object { [Console]::Out.WriteLine("    $_") }
}

function ActivityErrors([string]$path) {
    if (-not (Test-Path $path)) { Say "no activity log $path"; return }
    $text = [IO.File]::ReadAllText($path)
    Say "--- $path ($($text.Length) characters)"
    foreach ($entry in [regex]::Matches($text, '(?s)<entry>.*?</entry>')) {
        if ($entry.Value -match '<type>(Error|Warning)</type>' -or $entry.Value -match 'Probe') { [Console]::Out.WriteLine('    ' + ($entry.Value -replace '\s+', ' ')) }
    }
}
