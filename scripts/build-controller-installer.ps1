param(
    [string]$Version = "0.3.17"
)

$ErrorActionPreference = "Stop"
$workspace = Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot "publish-controller.ps1")

$compilerCandidates = @(
    (Get-Command "iscc.exe" -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -ErrorAction SilentlyContinue),
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 7\ISCC.exe"),
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
    "C:\Program Files (x86)\Inno Setup 7\ISCC.exe",
    "C:\Program Files\Inno Setup 7\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path -LiteralPath $_) }

$compiler = $compilerCandidates | Select-Object -First 1
if (-not $compiler)
{
    throw "Inno Setup 7 or 6 is required to build the installer. Install it from https://jrsoftware.org/isdl.php."
}

$script = Join-Path $workspace "installer\ControllerSetup.iss"
& $compiler "/DAppVersion=$Version" $script
if ($LASTEXITCODE -ne 0)
{
    throw "Installer build failed with exit code $LASTEXITCODE."
}

$installer = Join-Path $workspace "artifacts\installer\KaraokeLightingController-$Version-win-x64-setup.exe"
if (-not (Test-Path -LiteralPath $installer))
{
    throw "Installer compiler completed but the expected setup file was not created."
}

Write-Output $installer
