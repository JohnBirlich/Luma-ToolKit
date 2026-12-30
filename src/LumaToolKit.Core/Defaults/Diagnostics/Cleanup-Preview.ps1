# Luma-ToolKit: bounded estimate; never deletes files. A partial result is explicitly marked.
$roots = @($env:TEMP, (Join-Path $env:SystemRoot 'Temp')) | Select-Object -Unique
foreach ($root in $roots) {
    if ([string]::IsNullOrWhiteSpace($root)) { continue }
    $clock = [Diagnostics.Stopwatch]::StartNew(); $count = 0; $bytes = 0L; $scanned = 0; $partial = $false
    $queue = New-Object 'System.Collections.Generic.Queue[object]'
    try { $item = Get-Item -LiteralPath $root -Force -ErrorAction Stop; if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { continue } } catch { Write-Warning $_.Exception.Message; continue }
    $queue.Enqueue(@($root, 0))
    while ($queue.Count -gt 0) {
        if ($clock.Elapsed.TotalSeconds -ge 5 -or $scanned -ge 25000) { $partial = $true; break }
        $node = $queue.Dequeue()
        try {
            foreach ($child in [IO.Directory]::EnumerateFileSystemEntries([string]$node[0])) {
                if ($clock.Elapsed.TotalSeconds -ge 5 -or $scanned -ge 25000) { $partial = $true; break }
                $scanned++
                try {
                    $entry = Get-Item -LiteralPath $child -Force -ErrorAction Stop
                    if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { $partial = $true; continue }
                    if ($entry.PSIsContainer) { if ([int]$node[1] -lt 4) { $queue.Enqueue(@($entry.FullName, ([int]$node[1]+1))) } else { $partial = $true } }
                    else { $count++; $bytes += [long]$entry.Length }
                } catch { $partial = $true }
            }
        } catch { $partial = $true }
    }
    [pscustomobject]@{ Folder=$root; Files=$count; Bytes=$bytes; Partial=$partial; Deleted=0 }
}
