param(
    [Parameter(Mandatory)][string] $Run,
    [ValidateRange(10,600)][int] $Seconds = 30
)
$ErrorActionPreference = 'Stop'
$summary = Get-Content -Raw -LiteralPath (Join-Path $Run 'summary.json') | ConvertFrom-Json
$samples = Import-Csv -LiteralPath (Join-Path $Run 'samples.csv')
$quiet = 0
$longest = 0
# First complete quiet interval, never chosen by its CPU or memory readings.
for ($j=1; $j -lt $samples.Length; $j++) {
    if ([int]$samples[$j].SessionInputChanged -eq 0) { $quiet++ } else { $quiet = 0 }
    $longest = [math]::Max($quiet,$longest)
    if ($quiet -ge $Seconds) { break }
}
if ($quiet -lt $Seconds) {
    Write-Warning "No complete quiet window. Longest idle period: $longest s."
    return
}
$interval = @($samples[($j-$Seconds)..$j])
$start = [double]::Parse($interval[0].ElapsedMs)
$duration = [double]::Parse($interval[-1].ElapsedMs) - $start
$cpu = [double]::Parse($interval[-1].CpuMs) - [double]::Parse($interval[0].CpuMs)
$result = [ordered]@{
    Version = $summary.Version; StartMs = $start; ElapsedMs = [math]::Round($duration,2)
    CpuMs = $cpu; CpuPercentOneCore = [math]::Round(100*$cpu/$duration,4)
    CpuPercentHost = [math]::Round(100*$cpu/$duration/$summary.LogicalProcessors,5)
    Cycles = [long]$interval[-1].Cycles - [long]$interval[0].Cycles
}
foreach ($name in 'PrivateWorkingSet','WorkingSet','PrivateBytes','Handles','Gdi','User','Threads') {
    $units = if ($name -in 'PrivateWorkingSet','WorkingSet','PrivateBytes') { 1MB } else { 1 }
    $key = if ($units -eq 1MB) { $name + 'MiB' } else { $name }
    $data = @($interval.$name | ForEach-Object { [math]::Round([double]$_/$units,3) })
    $sorted = @($data | Sort-Object)
    $result[$key] = [ordered]@{
        First = $data[0]; Median = $sorted[[math]::Floor($sorted.Length/2)]
        Last = $data[-1]; Min = $sorted[0]; Max = $sorted[-1]
    }
}
$json = $result | ConvertTo-Json -Depth 4
$json | Set-Content -LiteralPath (Join-Path $Run "quiet-$Seconds.json")
$json
