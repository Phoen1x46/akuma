# Measures what a running Akuma costs: Akuma.exe plus its own WebView2 processes.
# CPU = average over the window as % of the whole machine (like Task Manager);
# memory at the end, both as private bytes (commit) and private working set (Task Manager "Memory").
param([int]$Seconds = 60, [string]$Label = 'Akuma')

function Get-AkumaProcessIds {
    $ids = @(Get-Process Akuma -ErrorAction SilentlyContinue | ForEach-Object Id)
    $ids += @(Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" |
        Where-Object { $_.CommandLine -like '*Akuma\WebView2*' } | ForEach-Object { [int]$_.ProcessId })
    $ids
}

function Get-CpuTimes([int[]]$Ids) {
    $t = @{}
    foreach ($id in $Ids) {
        $p = Get-Process -Id $id -ErrorAction SilentlyContinue
        if ($p) { $t[$id] = $p.TotalProcessorTime.TotalMilliseconds }
    }
    $t
}

$start = Get-CpuTimes (Get-AkumaProcessIds)
$clock = [Diagnostics.Stopwatch]::StartNew()
Start-Sleep -Seconds $Seconds
$ids = Get-AkumaProcessIds
$end = Get-CpuTimes $ids
$elapsed = $clock.Elapsed.TotalMilliseconds

$cpuMs = 0
foreach ($id in $end.Keys) { $cpuMs += $end[$id] - ($(if ($start.ContainsKey($id)) { $start[$id] } else { 0 })) }
$cpuPct = $cpuMs / ($elapsed * [Environment]::ProcessorCount) * 100

$private = 0
foreach ($id in $ids) { $p = Get-Process -Id $id -ErrorAction SilentlyContinue; if ($p) { $private += $p.PrivateMemorySize64 } }
$ws = (Get-CimInstance Win32_PerfFormattedData_PerfProc_Process | Where-Object { $ids -contains $_.IDProcess } |
    Measure-Object WorkingSetPrivate -Sum).Sum

[pscustomobject]@{
    Scenario        = $Label
    Processes       = $ids.Count
    'CPU %'         = [math]::Round($cpuPct, 2)
    'Private WS MB' = [math]::Round($ws / 1MB)
    'Private MB'    = [math]::Round($private / 1MB)
}
