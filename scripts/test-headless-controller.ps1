param(
    [Parameter(Mandatory)][string]$Track,
    [string]$Controller = "",
    [string]$Configuration = ""
)

$ErrorActionPreference = "Stop"
$workspace = Split-Path -Parent $PSScriptRoot
$controllerPath = if ([string]::IsNullOrWhiteSpace($Controller)) {
    Join-Path $workspace "KaraokeLightingController\bin\Release\net8.0-windows\KaraokeLightingController.exe"
} else {
    $Controller
}
$configurationPath = if ([string]::IsNullOrWhiteSpace($Configuration)) {
    Join-Path $workspace "KaraokeLightingController.Tests\headless-test-settings.json"
} else {
    $Configuration
}
$statusPath = Join-Path $env:LOCALAPPDATA "KaraokeLighting\Controller\status.json"

if (-not (Test-Path -LiteralPath $controllerPath))
{
    throw "Build the Release controller before running this test."
}
if (-not (Test-Path -LiteralPath $Track))
{
    throw "Test track not found: $Track"
}
if (Get-Process -Name "KaraokeLightingController" -ErrorAction SilentlyContinue)
{
    throw "A controller process is already running. Stop it before the isolated headless test."
}

function Invoke-Controller
{
    param([string[]]$ControllerArguments)

    $quoted = $ControllerArguments | ForEach-Object {
        if ($_ -match '[\s"]')
        {
            '"' + $_.Replace('"', '\"') + '"'
        }
        else
        {
            $_
        }
    }
    $process = Start-Process `
        -FilePath $controllerPath `
        -ArgumentList $quoted `
        -PassThru `
        -Wait `
        -WindowStyle Hidden
    if ($process.ExitCode -ne 0)
    {
        throw "Controller command exited with code $($process.ExitCode): $($ControllerArguments -join ' ')"
    }
}

function Wait-ControllerStatus
{
    param(
        [string]$Command,
        [string]$Title = "",
        [int]$TimeoutSeconds = 5
    )

    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([DateTime]::UtcNow -lt $deadline)
    {
        if (Test-Path -LiteralPath $statusPath)
        {
            try
            {
                $status = Get-Content -LiteralPath $statusPath -Raw | ConvertFrom-Json
                if ($status.command -eq $Command -and
                    ([string]::IsNullOrEmpty($Title) -or $status.title -eq $Title))
                {
                    return $status
                }
            }
            catch
            {
            }
        }
        Start-Sleep -Milliseconds 100
    }
    throw "Timed out waiting for controller status '$Command' '$Title'."
}

$previousConfiguration = $env:KARAOKE_LIGHTING_CONFIG
$resident = $null
try
{
    $env:KARAOKE_LIGHTING_CONFIG = $configurationPath
    $residentArguments = @("karaoke", "ABBA", "Chiquitita", ('"' + $Track + '"'))
    $resident = Start-Process `
        -FilePath $controllerPath `
        -ArgumentList $residentArguments `
        -PassThru `
        -WindowStyle Hidden
    Wait-ControllerStatus -Command "karaoke" -Title "Chiquitita" | Out-Null

    for ($cycle = 1; $cycle -le 10; $cycle++)
    {
        Invoke-Controller -ControllerArguments @("karaoke", "ABBA", "Chiquitita", $Track)
        Wait-ControllerStatus -Command "karaoke" -Title "Chiquitita" | Out-Null
        Invoke-Controller -ControllerArguments @("blackout")
        Wait-ControllerStatus -Command "blackout" | Out-Null
    }

    for ($rapid = 1; $rapid -le 5; $rapid++)
    {
        Invoke-Controller -ControllerArguments @("music", "ABBA", "Rapid $rapid", $Track)
    }
    $finalStatus = Wait-ControllerStatus -Command "music" -Title "Rapid 5"
    Invoke-Controller -ControllerArguments @("blackout")
    Wait-ControllerStatus -Command "blackout" | Out-Null

    $resident.Refresh()
    if ($resident.HasExited)
    {
        throw "The resident controller exited during the soak test."
    }
    if ($resident.MainWindowHandle -ne 0)
    {
        throw "The headless controller created a visible window."
    }
    if (@(Get-Process -Name "KaraokeLightingController").Count -ne 1)
    {
        throw "More than one controller process remained after command forwarding."
    }

    [pscustomobject]@{
        TrackCycles = 10
        FinalRapidTitle = $finalStatus.title
        VisibleWindow = ($resident.MainWindowHandle -ne 0)
        ResidentAfterBlackout = (-not $resident.HasExited)
        RemainingControllerProcesses = @(Get-Process -Name "KaraokeLightingController").Count
    }
}
finally
{
    if ($resident -and -not $resident.HasExited)
    {
        Stop-Process -Id $resident.Id -Force
    }
    $env:KARAOKE_LIGHTING_CONFIG = $previousConfiguration
}
