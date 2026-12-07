param([string]$OutputPath = (Join-Path $PSScriptRoot 'dist\LocalProxyLauncher.exe'))

$ErrorActionPreference = 'Stop'

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)

New-Item -ItemType Directory -Force -Path (Split-Path $output) | Out-Null
& $compiler /nologo /target:winexe /optimize+ /codepage:65001 /out:$output `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
    (Join-Path $PSScriptRoot 'src\Launcher.cs') (Join-Path $PSScriptRoot 'src\LauncherForm.cs')
if ($LASTEXITCODE -ne 0) {
    throw 'Local Proxy Launcher compilation failed.'
}
