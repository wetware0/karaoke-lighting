param(
    [string[]]$Artists = @(),
    [switch]$AllArtists,
    [Parameter(Mandatory)][string]$MusicRoot,
    [Parameter(Mandatory)][string]$ShowRoot,
    [string]$BuilderPath = '',
    [switch]$Compact,
    [string]$ReportPath = ''
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($BuilderPath)) {
    $BuilderPath = Join-Path $PSScriptRoot '..\KaraokeLightingShowBuilder\bin\Release\net8.0-windows\KaraokeLightingShowBuilder.exe'
}

$BuilderPath = [System.IO.Path]::GetFullPath($BuilderPath)
if (-not (Test-Path -LiteralPath $BuilderPath -PathType Leaf)) {
    throw "Show builder not found: $BuilderPath"
}
if (-not (Test-Path -LiteralPath $MusicRoot -PathType Container)) {
    throw "Music root not found: $MusicRoot"
}

if ($AllArtists) {
    $Artists = @(
        Get-ChildItem -LiteralPath $MusicRoot -Directory |
            Sort-Object Name |
            Select-Object -ExpandProperty Name
    )
}
if ($Artists.Count -eq 0) {
    throw 'No artist folders were selected.'
}

$tagLibPath = Join-Path (Split-Path -Parent $BuilderPath) 'TagLibSharp.dll'
if (Test-Path -LiteralPath $tagLibPath -PathType Leaf) {
    Add-Type -Path $tagLibPath
}

$audioExtensions = [System.Collections.Generic.HashSet[string]]::new(
    [string[]]@('.flac', '.mp3', '.wav', '.m4a', '.aac', '.ogg'),
    [System.StringComparer]::OrdinalIgnoreCase)
$results = [System.Collections.Generic.List[object]]::new()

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
    if ([string]::IsNullOrWhiteSpace($cleaned)) {
        return 'Unknown'
    }
    return $cleaned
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
            Source = 'filename'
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
                    Source = 'tags'
                }
            }
        }
        catch {
            # Fall through to the filename rules for damaged or untagged files.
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
        Source = 'fallback'
    }
}

$artistNumber = 0
foreach ($artist in $Artists) {
    $artistNumber++
    $artistFolder = Join-Path $MusicRoot $artist
    if (-not (Test-Path -LiteralPath $artistFolder -PathType Container)) {
        $results.Add([pscustomobject]@{
            Artist = $artist
            Found = 0
            Created = 0
            Existing = 0
            Failed = 0
            Seconds = 0
        })
        if (-not $Compact) {
            Write-Output "${artist}: source folder not found"
        }
        continue
    }

    $files = @(
        Get-ChildItem -LiteralPath $artistFolder -File -Recurse |
            Where-Object { $audioExtensions.Contains($_.Extension) } |
            Sort-Object FullName
    )
    $created = 0
    $existing = 0
    $failed = 0
    $startedAt = [System.Diagnostics.Stopwatch]::StartNew()

    if (-not $Compact) {
        Write-Output "${artist}: checking $($files.Count) tracks"
    }
    for ($index = 0; $index -lt $files.Count; $index++) {
        $file = $files[$index]
        $identity = Get-TrackIdentity $file $artist
        $trackArtist = $identity.Artist
        $title = $identity.Title
        $portableArtist = ConvertTo-PortableFilePart $trackArtist
        $portableTitle = ConvertTo-PortableFilePart $title
        $relativeSource = [System.IO.Path]::GetRelativePath($MusicRoot, $file.FullName)
        $relativeFolder = [System.IO.Path]::GetDirectoryName($relativeSource)
        $showFolder = Join-Path $ShowRoot $relativeFolder
        $showPath = Join-Path $showFolder "$portableArtist - $portableTitle.klshow.json"
        if (Test-Path -LiteralPath $showPath -PathType Leaf) {
            $existing++
            continue
        }

        $builderOutput = & $BuilderPath music $trackArtist $title $file.FullName --output $ShowRoot 2>&1
        if ($LASTEXITCODE -eq 0) {
            $created++
        }
        else {
            $failed++
            Write-Error "${artist}: failed '$title'`n$($builderOutput -join [Environment]::NewLine)" -ErrorAction Continue
        }

        if (-not $Compact -and ((($index + 1) % 10) -eq 0 -or ($index + 1) -eq $files.Count)) {
            Write-Output "${artist}: $($index + 1)/$($files.Count), created $created, existing $existing, failed $failed"
        }
    }

    $startedAt.Stop()
    $results.Add([pscustomobject]@{
        Artist = $artist
        Found = $files.Count
        Created = $created
        Existing = $existing
        Failed = $failed
        Seconds = [math]::Round($startedAt.Elapsed.TotalSeconds, 1)
    })

    if ($Compact -and (($artistNumber % 100) -eq 0 -or $artistNumber -eq $Artists.Count)) {
        $foundTotal = ($results | Measure-Object -Property Found -Sum).Sum
        $createdTotal = ($results | Measure-Object -Property Created -Sum).Sum
        $existingTotal = ($results | Measure-Object -Property Existing -Sum).Sum
        $failedTotal = ($results | Measure-Object -Property Failed -Sum).Sum
        Write-Output "Artists $artistNumber/$($Artists.Count), tracks $foundTotal, created $createdTotal, existing $existingTotal, failed $failedTotal"
    }
}

Write-Output 'Batch complete'
if ($Compact) {
    $results | Measure-Object -Property Found, Created, Existing, Failed -Sum |
        Select-Object Property, Sum |
        Format-Table -AutoSize
}
else {
    $results | Format-Table -AutoSize
}

if (-not [string]::IsNullOrWhiteSpace($ReportPath)) {
    $fullReportPath = [System.IO.Path]::GetFullPath($ReportPath)
    $reportFolder = Split-Path -Parent $fullReportPath
    if (-not (Test-Path -LiteralPath $reportFolder -PathType Container)) {
        New-Item -ItemType Directory -Path $reportFolder -Force | Out-Null
    }
    $results | Export-Csv -LiteralPath $fullReportPath -NoTypeInformation -Encoding UTF8
    Write-Output "Report: $fullReportPath"
}

if (($results | Measure-Object -Property Failed -Sum).Sum -gt 0) {
    exit 1
}
