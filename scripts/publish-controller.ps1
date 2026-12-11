param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$workspace = Split-Path -Parent $PSScriptRoot
$project = Join-Path $workspace "KaraokeLightingController\KaraokeLightingController.csproj"
$artifactFolder = Join-Path $workspace "artifacts\controller\win-x64"

dotnet publish $project `
    --configuration $Configuration `
    --runtime win-x64 `
    --self-contained true `
    -p:PublishProfile=Controller-win-x64 `
    -p:PublishDir=$artifactFolder

if ($LASTEXITCODE -ne 0)
{
    throw "Controller publish failed with exit code $LASTEXITCODE."
}

$executable = Join-Path $artifactFolder "KaraokeLightingController.exe"
$settings = Join-Path $artifactFolder "lighting-settings.json"
if (-not (Test-Path -LiteralPath $executable) -or -not (Test-Path -LiteralPath $settings))
{
    throw "The published controller is missing its executable or settings file."
}

Write-Output $artifactFolder
