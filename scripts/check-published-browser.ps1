<#
.SYNOPSIS
    Starts a published browser and waits until the scripts of a page have reported from it.

.DESCRIPTION
    A browser can be published without an error or a warning and still not start, or start and run no script: compiled by Native
    AOT with Broiler.JS in it, it ended before Main (docs/vm-javascript-profile.md). So this serves it a page. The page's scripts
    use a module, import(), a timer, the layout, Intl and a loop, and then ask for an address that says what came of each.

    Broiler.Browser.Linux can show a page without a window (--offscreen), and ends by itself. Broiler.Browser.Windows has only its
    window, after a safety notice. This confirms the notice, and closes the window at the end.

.EXAMPLE
    ./scripts/check-published-browser.ps1 native/browser/Broiler.Browser.Linux
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $Browser,

    [int] $TimeoutSeconds = 90
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$expected = '/result?42_8_120_500000_1.234'
$files = @{
    '/' = @('text/html', @'
<!DOCTYPE html>
<html><head><title>Published browser</title></head><body><p id="box" style="width: 120px">box</p>
<script type="module">
  import { twice } from './twice.js';
  import('./twice.js').then(again => setTimeout(() => {
    let odd = 0;
    for (let i = 0; i < 1e6; i++) odd += i % 2;
    const width = document.getElementById('box').getBoundingClientRect().width;
    fetch('/result?' + [twice(21), again.twice(4), width, odd, new Intl.NumberFormat('de-DE').format(1234)].join('_'));
  }, 20));
</script></body></html>
'@)
    '/twice.js' = @('text/javascript', 'export const twice = n => 2 * n;')
}

# Answers one request, and returns what it asked for.
function Receive-Request([System.Net.Sockets.TcpListener] $Listener) {
    $client = $Listener.AcceptTcpClient()
    try {
        $client.ReceiveTimeout = 5000
        $stream = $client.GetStream()
        $reader = [System.IO.StreamReader]::new($stream)
        $line = $reader.ReadLine()
        while ($reader.ReadLine()) { }

        $target = if ($line) { $line.Split(' ')[1] } else { '' }
        $status, $type, $body = if ($files.ContainsKey($target)) { @('200 OK') + $files[$target] } else { '404 Not Found', 'text/plain', '' }
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($body)
        $head = "HTTP/1.1 $status`r`nContent-Type: $type; charset=utf-8`r`nContent-Length: $($bytes.Length)`r`nConnection: close`r`n`r`n"
        $stream.Write([System.Text.Encoding]::ASCII.GetBytes($head))
        $stream.Write($bytes)
        $target
    }
    catch [System.IO.IOException] {
        # A connection that was opened in advance and not used.
    }
    finally {
        $client.Dispose()
    }
}

if ($IsWindows) {
    Add-Type -Namespace Broiler -Name User32 -MemberDefinition @'
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string type, string title);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint GetDlgItemTextW(IntPtr dialog, int item, System.Text.StringBuilder text, int length);
[DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr window, uint message, IntPtr first, IntPtr second);
'@
}

# The message box of the browser with this title, or zero.
function Find-MessageBox([string] $Title) {
    $window = [Broiler.User32]::FindWindowW('#32770', $Title)
    $owner = [uint32] 0
    if ($window -ne [IntPtr]::Zero) { [void] [Broiler.User32]::GetWindowThreadProcessId($window, [ref] $owner) }
    if ($owner -eq $process.Id) { $window } else { [IntPtr]::Zero }
}

$listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
$listener.Start()
$address = "http://127.0.0.1:$($listener.LocalEndpoint.Port)/"
$log = Join-Path ([System.IO.Path]::GetTempPath()) "published-browser-$([guid]::NewGuid().ToString('N')).log"
$arguments = if ($IsWindows) { @($address) } else { @('--offscreen', '--duration-ms', "$(1000 * $TimeoutSeconds)", '--url', $address) }
$process = Start-Process -FilePath (Resolve-Path $Browser) -ArgumentList $arguments -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err"
[void] $process.Handle # Without it, a process that has ended has no exit code here.

try {
    $asked = @()
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    while (-not ($asked -like '/result*')) {
        if ($clock.Elapsed.TotalSeconds -gt $TimeoutSeconds) { throw "No result after $TimeoutSeconds seconds. The browser asked for: $asked" }
        if ($process.HasExited -and -not $listener.Pending()) { throw "The browser ended with exit code $($process.ExitCode) before there was a result. It asked for: $asked" }
        if ($IsWindows) {
            $notice = Find-MessageBox 'Broiler Preview - Safety Notice'
            if ($notice -ne [IntPtr]::Zero) { [void] [Broiler.User32]::PostMessageW($notice, 0x0111, 1, 0) } # WM_COMMAND, IDOK
            $failure = Find-MessageBox 'Broiler'
            if ($failure -ne [IntPtr]::Zero) {
                $text = [System.Text.StringBuilder]::new(4096)
                [void] [Broiler.User32]::GetDlgItemTextW($failure, 0xFFFF, $text, $text.Capacity)
                throw "The browser says: $text"
            }
        }

        if ($listener.Pending()) { $asked += Receive-Request $listener } else { Start-Sleep -Milliseconds 50 }
    }

    if ($asked[-1] -ne $expected) { throw "The scripts reported $($asked[-1]) and not $expected." }
    Write-Host ("   ok  a page's scripts reported after {0:0.0} s" -f $clock.Elapsed.TotalSeconds)

    if ($IsWindows -and -not $process.CloseMainWindow()) { throw 'The browser has no window to close.' }
    if (-not $process.WaitForExit(30000)) { throw 'The browser did not end.' }
    if ($process.ExitCode -ne 0) { throw "The browser ended with exit code $($process.ExitCode)." }
    Write-Host '   ok  and the browser ended by itself'
}
catch {
    Get-Content $log, "$log.err" | Select-Object -Last 40 | Write-Host
    throw
}
finally {
    $listener.Stop()
    if (-not $process.HasExited) { $process.Kill() }
    Remove-Item $log, "$log.err" -ErrorAction SilentlyContinue
}
