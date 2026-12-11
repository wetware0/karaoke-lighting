param(
    [Parameter(Mandatory)][string[]]$Roots,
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

    $directories = @(
        Get-ChildItem -LiteralPath $fullRoot -Recurse -Directory |
            Where-Object { (ConvertTo-AsciiPunctuation $_.Name) -cne $_.Name } |
            Sort-Object { $_.FullName.Split([System.IO.Path]::DirectorySeparatorChar).Length } -Descending
    )

    foreach ($directory in $directories) {
        if (-not (Test-Path -LiteralPath $directory.FullName -PathType Container)) {
            continue
        }

        $portableName = ConvertTo-AsciiPunctuation $directory.Name
        $targetPath = Join-Path $directory.Parent.FullName $portableName
        if (-not (Test-IsSameOrChildPath $directory.FullName $fullRoot) -or
            -not (Test-IsSameOrChildPath $targetPath $fullRoot)) {
            throw "Refusing directory move outside source root: $($directory.FullName)"
        }

        if (-not (Test-Path -LiteralPath $targetPath -PathType Container)) {
            $actions.Add([pscustomobject]@{
                Action = 'RenameDirectory'
                Source = $directory.FullName
                Destination = $targetPath
                Error = ''
            })
            if ($Apply) {
                try {
                    Move-Item -LiteralPath $directory.FullName -Destination $targetPath
                }
                catch {
                    $actions.Add([pscustomobject]@{
                        Action = 'LockedDirectory'
                        Source = $directory.FullName
                        Destination = $targetPath
                        Error = $_.Exception.Message
                    })
                }
            }
            continue
        }

        $sourceFiles = @(Get-ChildItem -LiteralPath $directory.FullName -Recurse -File | Sort-Object FullName)
        foreach ($file in $sourceFiles) {
            $relativePath = [System.IO.Path]::GetRelativePath($directory.FullName, $file.FullName)
            $destinationPath = Join-Path $targetPath $relativePath
            if (-not (Test-IsSameOrChildPath $destinationPath $fullRoot)) {
                throw "Refusing merged file target outside source root: $destinationPath"
            }

            $action = 'MergeFile'
            $finalPath = $destinationPath
            if (Test-Path -LiteralPath $destinationPath -PathType Leaf) {
                $rootRelativePath = [System.IO.Path]::GetRelativePath($fullRoot, $file.FullName)
                $rootLabel = Split-Path -Leaf $fullRoot
                $requestedRecyclePath = Join-Path (Join-Path $runFolder $rootLabel) $rootRelativePath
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
                Error = ''
            })
            if ($Apply) {
                try {
                    $destinationFolder = Split-Path -Parent $finalPath
                    if (-not (Test-Path -LiteralPath $destinationFolder -PathType Container)) {
                        New-Item -ItemType Directory -Path $destinationFolder -Force | Out-Null
                    }
                    Move-Item -LiteralPath $file.FullName -Destination $finalPath
                }
                catch {
                    $actions.Add([pscustomobject]@{
                        Action = 'LockedFile'
                        Source = $file.FullName
                        Destination = $finalPath
                        Error = $_.Exception.Message
                    })
                }
            }
        }

        $actions.Add([pscustomobject]@{
            Action = 'MergeDirectory'
            Source = $directory.FullName
            Destination = $targetPath
            Error = ''
        })
        if ($Apply) {
            $remainingDirectories = @(
                Get-ChildItem -LiteralPath $directory.FullName -Recurse -Directory |
                    Sort-Object { $_.FullName.Split([System.IO.Path]::DirectorySeparatorChar).Length } -Descending
            )
            foreach ($remainingDirectory in $remainingDirectories) {
                if (@(Get-ChildItem -LiteralPath $remainingDirectory.FullName -Force).Count -eq 0) {
                    try {
                        Remove-Item -LiteralPath $remainingDirectory.FullName
                    }
                    catch {
                        $actions.Add([pscustomobject]@{
                            Action = 'LockedDirectory'
                            Source = $remainingDirectory.FullName
                            Destination = ''
                            Error = $_.Exception.Message
                        })
                    }
                }
            }
            if (@(Get-ChildItem -LiteralPath $directory.FullName -Force).Count -eq 0) {
                try {
                    Remove-Item -LiteralPath $directory.FullName
                }
                catch {
                    $actions.Add([pscustomobject]@{
                        Action = 'LockedDirectory'
                        Source = $directory.FullName
                        Destination = ''
                        Error = $_.Exception.Message
                    })
                }
            }
        }
    }
}

if ($actions.Count -eq 0) {
    Write-Output 'No directory names require normalization.'
    exit 0
}

$mode = if ($Apply) { 'Applied' } else { 'Preview' }
Write-Output "$mode $($actions.Count) directory actions."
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
    exit 0
}

New-Item -ItemType Directory -Path $runFolder -Force | Out-Null
$reportPath = Join-Path $runFolder 'directory-rename-report.csv'
$actions | Export-Csv -LiteralPath $reportPath -NoTypeInformation -Encoding UTF8
Write-Output "Directory report: $reportPath"
if ($actions.Action -contains 'RecycleCollision') {
    Write-Output "Directory-merge collisions were moved to: $runFolder"
}
