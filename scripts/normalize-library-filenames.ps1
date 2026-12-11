param(
    [Parameter(Mandatory)][string[]]$Roots,
    [Parameter(Mandatory)][string[]]$Artists,
    [Parameter(Mandatory)][string]$RecycleRoot,
    [switch]$Apply,
    [switch]$Detailed
)

$ErrorActionPreference = 'Stop'

function ConvertTo-AsciiPunctuation {
    param([Parameter(Mandatory)][string]$Value)

    $builder = [System.Text.StringBuilder]::new()
    foreach ($character in $Value.Normalize([System.Text.NormalizationForm]::FormKC).ToCharArray()) {
        $replacement = switch ([int]$character) {
            { $_ -in 0x2010, 0x2011, 0x2012, 0x2013, 0x2014, 0x2015, 0x2212 } { '-'; break }
            { $_ -in 0x2018, 0x2019, 0x201A, 0x201B, 0x02B9, 0x02BA, 0x02BC, 0xFF07 } { "'"; break }
            # Windows does not allow an ASCII double quote in a filename.
            { $_ -in 0x201C, 0x201D, 0x201E, 0x201F, 0x2032, 0x2033, 0x2035, 0x2036 } { "'"; break }
            0x00A0 { ' '; break }
            default { $character }
        }
        [void]$builder.Append($replacement)
    }
    return $builder.ToString()
}

function Test-IsSameOrChildPath {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$Root
    )

    $fullPath = [System.IO.Path]::GetFullPath($Path).TrimEnd('\', '/')
    $fullRoot = [System.IO.Path]::GetFullPath($Root).TrimEnd('\', '/')
    return $fullPath.Equals($fullRoot, [System.StringComparison]::OrdinalIgnoreCase) -or
        $fullPath.StartsWith($fullRoot + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)
}

function Get-AvailableRecyclePath {
    param([Parameter(Mandatory)][string]$RequestedPath)

    if (-not (Test-Path -LiteralPath $RequestedPath)) {
        return $RequestedPath
    }

    $directory = [System.IO.Path]::GetDirectoryName($RequestedPath)
    $fileName = [System.IO.Path]::GetFileNameWithoutExtension($RequestedPath)
    $extension = [System.IO.Path]::GetExtension($RequestedPath)
    $counter = 2
    do {
        $candidate = Join-Path $directory "$fileName ($counter)$extension"
        $counter++
    } while (Test-Path -LiteralPath $candidate)
    return $candidate
}

$fullRecycleRoot = [System.IO.Path]::GetFullPath($RecycleRoot)
$runFolder = Join-Path $fullRecycleRoot (Get-Date -Format 'yyyyMMdd-HHmmss')
$actions = [System.Collections.Generic.List[object]]::new()

foreach ($root in $Roots) {
    $fullRoot = [System.IO.Path]::GetFullPath($root)
    if (-not (Test-Path -LiteralPath $fullRoot -PathType Container)) {
        Write-Output "Root not found, skipped: $fullRoot"
        continue
    }

    foreach ($artist in $Artists) {
        $artistFolder = Join-Path $fullRoot $artist
        if (-not (Test-Path -LiteralPath $artistFolder -PathType Container)) {
            continue
        }

        $files = @(Get-ChildItem -LiteralPath $artistFolder -Recurse -File | Sort-Object FullName)
        foreach ($file in $files) {
            $portableName = ConvertTo-AsciiPunctuation $file.Name
            if ($portableName -ceq $file.Name) {
                continue
            }

            $targetPath = Join-Path $file.DirectoryName $portableName
            if (-not (Test-IsSameOrChildPath $targetPath $fullRoot)) {
                throw "Refusing target outside source root: $targetPath"
            }

            $action = 'Rename'
            $finalPath = $targetPath
            if (Test-Path -LiteralPath $targetPath -PathType Leaf) {
                $relativePath = [System.IO.Path]::GetRelativePath($fullRoot, $file.FullName)
                $rootLabel = Split-Path -Leaf $fullRoot
                $requestedRecyclePath = Join-Path (Join-Path $runFolder $rootLabel) $relativePath
                $finalPath = Get-AvailableRecyclePath $requestedRecyclePath
                if (-not (Test-IsSameOrChildPath $finalPath $fullRecycleRoot)) {
                    throw "Refusing recycle target outside recycle root: $finalPath"
                }
                $action = 'RecycleCollision'
            }

            $actions.Add([pscustomobject]@{
                Action = $action
                Source = $file.FullName
                Destination = $finalPath
            })

            if ($Apply) {
                $destinationFolder = Split-Path -Parent $finalPath
                if (-not (Test-Path -LiteralPath $destinationFolder -PathType Container)) {
                    New-Item -ItemType Directory -Path $destinationFolder -Force | Out-Null
                }
                Move-Item -LiteralPath $file.FullName -Destination $finalPath
            }
        }
    }
}

if ($actions.Count -eq 0) {
    Write-Output 'No filenames require normalization.'
    exit 0
}

$mode = if ($Apply) { 'Applied' } else { 'Preview' }
Write-Output "$mode $($actions.Count) filename actions."
$actions | Group-Object Action | Sort-Object Name | ForEach-Object {
    Write-Output "$($_.Name): $($_.Count)"
}
if ($Detailed) {
    $actions | ForEach-Object {
        Write-Output "$($_.Action)`t$($_.Source)`t$($_.Destination)"
    }
}

if (-not $Apply) {
    Write-Output 'Run again with -Apply to perform these moves.'
}
elseif ($actions.Action -contains 'RecycleCollision') {
    Write-Output "Collisions were moved to: $runFolder"
}

if ($Apply) {
    New-Item -ItemType Directory -Path $runFolder -Force | Out-Null
    $reportPath = Join-Path $runFolder 'rename-report.csv'
    $actions | Export-Csv -LiteralPath $reportPath -NoTypeInformation -Encoding UTF8
    Write-Output "Rename report: $reportPath"
}
