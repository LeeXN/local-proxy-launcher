#Requires -Version 7.2

$ErrorActionPreference = 'Stop'

if ($args.Count -eq 0 -or $args[0] -in '-h', '--help') {
    Write-Output 'Usage: .\Run-WithProxy.ps1 <agy|codex> [client arguments...]'
    Write-Output 'Uses the loopback HTTP/mixed proxy on port 7897. Override with MY_PROXYER_PORT.'
    return
}

$client = [string]$args[0]
if ($client -notin 'agy', 'codex') {
    throw 'Choose agy or codex as the first argument.'
}

$port = 7897
if ($env:MY_PROXYER_PORT) {
    if (-not [int]::TryParse($env:MY_PROXYER_PORT, [ref]$port) -or $port -lt 1 -or $port -gt 65535) {
        throw 'MY_PROXYER_PORT must be an integer from 1 to 65535.'
    }
}

$executable = Get-Command "$client.exe" -CommandType Application
$startInfo = [System.Diagnostics.ProcessStartInfo]::new($executable.Source)
$startInfo.UseShellExecute = $false
$startInfo.WorkingDirectory = (Get-Location -PSProvider FileSystem).ProviderPath

$proxyUrl = "http://127.0.0.1:$port"
foreach ($name in 'HTTP_PROXY', 'HTTPS_PROXY', 'ALL_PROXY') {
    $startInfo.Environment[$name] = $proxyUrl
}
$startInfo.Environment['NO_PROXY'] = 'localhost,127.0.0.1,::1'

if ($client -eq 'codex') {
    # A running shared server would retain its original environment.
    $startInfo.ArgumentList.Add('--no-daemon')
}
for ($index = 1; $index -lt $args.Count; $index++) {
    $startInfo.ArgumentList.Add([string]$args[$index])
}

$process = [System.Diagnostics.Process]::Start($startInfo)
try {
    $process.WaitForExit()
    exit $process.ExitCode
} finally {
    $process.Dispose()
}
