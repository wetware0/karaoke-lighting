param(
    [Parameter(Mandatory)][string]$MusicRoot,
    [Parameter(Mandatory)][string]$ShowRoot,
    [string]$BuilderPath = '',
    [string[]]$Artists = @(),
    [ValidateRange(1, 12)][int]$ThrottleLimit = 4,
    [string]$ReportRoot = (Join-Path $PSScriptRoot '..\artifacts\BuildReports'),
    [string]$PlanReportPath = '',
    [switch]$AuditOnly
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($BuilderPath)) {
    $BuilderPath = Join-Path $PSScriptRoot '..\KaraokeLightingShowBuilder\bin\Release\net8.0-windows\KaraokeLightingShowBuilder.exe'
}

$MusicRoot = [System.IO.Path]::GetFullPath($MusicRoot)
$ShowRoot = [System.IO.Path]::GetFullPath($ShowRoot)
$BuilderPath = [System.IO.Path]::GetFullPath($BuilderPath)
$ReportRoot = [System.IO.Path]::GetFullPath($ReportRoot)

if (-not (Test-Path -LiteralPath $BuilderPath -PathType Leaf)) {
    throw "Show builder not found: $BuilderPath"
}
if (-not (Test-Path -LiteralPath $MusicRoot -PathType Container)) {
    throw "Music root not found: $MusicRoot"
}

$tagLibPath = Join-Path (Split-Path -Parent $BuilderPath) 'TagLibSharp.dll'
if (Test-Path -LiteralPath $tagLibPath -PathType Leaf) {
    Add-Type -Path $tagLibPath
}

function ConvertTo-PortableFilePart {
    param([Parameter(Mandatory)][string]$Value)

    $invalid = [System.Collections.Generic.HashSet[char]]::new([System.IO.Path]::GetInvalidFileNameChars())
    $builder = [System.Text.StringBuilder]::new()
    foreach ($character in $Value.Trim().Normalize([System.Text.NormalizationForm]::FormKC).ToCharArray()) {
        $portable = switch ([int]$character) {
            { $_ -in 0x2010, 0x2011, 0x2012, 0x2013, 0x2014, 0x2015, 0x2212 } { '-'; break }
            { $_ -in 0x2018, 0x2019, 0x201A, 0x201B, 0x02B9, 0x02BA, 0x02BC, 0xFF07 } { "'"; break }
            { $_ -in 0x201C, 0x201D, 0x201E, 0x201F, 0x2032, 0x2033, 0x2035, 0x2036 } { "'"; break }
            0x00A0 { ' '; break }
            default { $character }
        }
        if ($invalid.Contains([char]$portable)) {
            [void]$builder.Append('_')
        }
        else {
            [void]$builder.Append($portable)
        }
    }
    $cleaned = $builder.ToString().TrimEnd(' ', '.')
    return $(if ([string]::IsNullOrWhiteSpace($cleaned)) { 'Unknown' } else { $cleaned })
}

function Get-TrackIdentity {
    param(
        [Parameter(Mandatory)][System.IO.FileInfo]$File,
        [Parameter(Mandatory)][string]$FolderArtist
    )

    $standardPrefix = "$FolderArtist - $FolderArtist - "
    if ($File.BaseName.StartsWith($standardPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        return [pscustomobject]@{
            Artist = $FolderArtist
            Title = $File.BaseName.Substring($standardPrefix.Length)
            MetadataSource = 'filename'
        }
    }

    if (Test-Path -LiteralPath $tagLibPath -PathType Leaf) {
        $tagFile = $null
        try {
            $tagFile = [TagLib.File]::Create($File.FullName)
            $tagArtist = @($tagFile.Tag.Performers | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) |
                Select-Object -First 1
            $tagTitle = $tagFile.Tag.Title
            if (-not [string]::IsNullOrWhiteSpace($tagArtist) -and
                -not [string]::IsNullOrWhiteSpace($tagTitle)) {
                return [pscustomobject]@{
                    Artist = $tagArtist.Trim()
                    Title = $tagTitle.Trim()
                    MetadataSource = 'tags'
                }
            }
        }
        catch {
            # The filename fallback below keeps damaged or untagged files in the batch.
        }
        finally {
            if ($null -ne $tagFile) {
                $tagFile.Dispose()
            }
        }
    }

    $folderPrefix = "$FolderArtist - "
    $fallbackTitle = $File.BaseName
    if ($fallbackTitle.StartsWith($folderPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        $fallbackTitle = $fallbackTitle.Substring($folderPrefix.Length).Trim()
    }
    return [pscustomobject]@{
        Artist = $FolderArtist
        Title = $fallbackTitle
        MetadataSource = 'fallback'
    }
}

$artistFolders = @(Get-ChildItem -LiteralPath $MusicRoot -Directory | Sort-Object Name)
if ($Artists.Count -gt 0) {
    $artistSet = [System.Collections.Generic.HashSet[string]]::new($Artists, [System.StringComparer]::OrdinalIgnoreCase)
    $artistFolders = @($artistFolders | Where-Object { $artistSet.Contains($_.Name) })
}

$audioExtensions = [System.Collections.Generic.HashSet[string]]::new(
    [string[]]@('.flac', '.mp3', '.wav', '.m4a', '.aac', '.ogg'),
    [System.StringComparer]::OrdinalIgnoreCase)
$planned = [System.Collections.Generic.List[object]]::new()

Write-Output "Auditing $($artistFolders.Count) artist folders"
foreach ($artistFolder in $artistFolders) {
    $files = @(
        Get-ChildItem -LiteralPath $artistFolder.FullName -Recurse -File |
            Where-Object { $audioExtensions.Contains($_.Extension) } |
            Sort-Object FullName
    )
    foreach ($file in $files) {
        $identity = Get-TrackIdentity $file $artistFolder.Name
        $relativeSource = [System.IO.Path]::GetRelativePath($MusicRoot, $file.FullName)
        $relativeFolder = [System.IO.Path]::GetDirectoryName($relativeSource)
        $portableArtist = ConvertTo-PortableFilePart $identity.Artist
        $portableTitle = ConvertTo-PortableFilePart $identity.Title
        $showPath = Join-Path (Join-Path $ShowRoot $relativeFolder) "$portableArtist - $portableTitle.klshow.json"
        $planned.Add([pscustomobject]@{
            Artist = $identity.Artist
            Title = $identity.Title
            AudioPath = $file.FullName
            ShowPath = $showPath
            MetadataSource = $identity.MetadataSource
        })
    }
}

$uniqueByShowPath = [System.Collections.Generic.Dictionary[string, object]]::new(
    [System.StringComparer]::OrdinalIgnoreCase)
$duplicates = [System.Collections.Generic.List[object]]::new()
foreach ($item in $planned) {
    if ($uniqueByShowPath.ContainsKey($item.ShowPath)) {
        $kept = $uniqueByShowPath[$item.ShowPath]
        $duplicates.Add([pscustomobject]@{
            ShowPath = $item.ShowPath
            KeptAudioPath = $kept.AudioPath
            SkippedAudioPath = $item.AudioPath
            Artist = $item.Artist
            Title = $item.Title
        })
    }
    else {
        $uniqueByShowPath.Add($item.ShowPath, $item)
    }
}

$uniqueItems = @($uniqueByShowPath.Values | Sort-Object ShowPath)
$existing = @($uniqueItems | Where-Object { Test-Path -LiteralPath $_.ShowPath -PathType Leaf })
$missing = @($uniqueItems | Where-Object { -not (Test-Path -LiteralPath $_.ShowPath -PathType Leaf) })
$tagCount = @($planned | Where-Object { $_.MetadataSource -eq 'tags' }).Count
$fallbackCount = @($planned | Where-Object { $_.MetadataSource -eq 'fallback' }).Count

if (-not [string]::IsNullOrWhiteSpace($PlanReportPath)) {
    $fullPlanReportPath = [System.IO.Path]::GetFullPath($PlanReportPath)
    $planReportFolder = Split-Path -Parent $fullPlanReportPath
    if (-not (Test-Path -LiteralPath $planReportFolder -PathType Container)) {
        New-Item -ItemType Directory -Path $planReportFolder -Force | Out-Null
    }
    $uniqueItems | Export-Csv -LiteralPath $fullPlanReportPath -NoTypeInformation -Encoding UTF8
    Write-Output "Plan report: $fullPlanReportPath"
}

Write-Output "Tracks=$($planned.Count), unique shows=$($uniqueItems.Count), existing=$($existing.Count), missing=$($missing.Count)"
Write-Output "Metadata from tags=$tagCount, filename fallbacks=$fallbackCount, duplicate show targets=$($duplicates.Count)"

$runStamp = Get-Date -Format 'yyyyMMdd-HHmmss'
New-Item -ItemType Directory -Path $ReportRoot -Force | Out-Null
$duplicateReport = Join-Path $ReportRoot "full-library-duplicates-$runStamp.csv"
$duplicates | Export-Csv -LiteralPath $duplicateReport -NoTypeInformation -Encoding UTF8
Write-Output "Duplicate report: $duplicateReport"

if ($AuditOnly -or $missing.Count -eq 0) {
    if ($AuditOnly) {
        Write-Output 'Audit only. No shows were built.'
    }
    else {
        Write-Output 'Every unique track already has a prepared show.'
    }
    exit 0
}

$completed = 0
$failedCompleted = 0
$buildResults = @(
    $missing |
        ForEach-Object -Parallel {
            $item = $_
            $output = & $using:BuilderPath music $item.Artist $item.Title $item.AudioPath --output $using:ShowRoot 2>&1
            [pscustomobject]@{
                Artist = $item.Artist
                Title = $item.Title
                AudioPath = $item.AudioPath
                ShowPath = $item.ShowPath
                ExitCode = $LASTEXITCODE
                Output = $output -join [Environment]::NewLine
            }
        } -ThrottleLimit $ThrottleLimit |
        ForEach-Object {
            $completed++
            if ($_.ExitCode -ne 0) {
                $failedCompleted++
            }
            if (($completed % 100) -eq 0 -or $completed -eq $missing.Count) {
                Write-Host "Built $completed/$($missing.Count), failures so far $failedCompleted"
            }
            $_
        }
)

$buildReport = Join-Path $ReportRoot "full-library-build-$runStamp.csv"
$buildResults | Export-Csv -LiteralPath $buildReport -NoTypeInformation -Encoding UTF8
$failed = @($buildResults | Where-Object { $_.ExitCode -ne 0 })
Write-Output "Build report: $buildReport"
Write-Output "Created=$($buildResults.Count - $failed.Count), failed=$($failed.Count)"

if ($failed.Count -gt 0) {
    $failed | Select-Object Artist, Title, AudioPath, Output | Format-List
    exit 1
}
