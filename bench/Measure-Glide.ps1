#requires -Version 7.4
param(
    [Parameter(Mandatory)][string] $Executable,
    [ValidateRange(10, 3600)][int] $Seconds = 60,
    [ValidateRange(3, 60)][int] $Warmup = 5
)
$ErrorActionPreference = 'Stop'
if (-not [Environment]::Is64BitProcess) { throw 'Requires x64 PowerShell.' }
$app = Get-Item -LiteralPath $Executable
if ($app.Name -ne 'rfglide.exe' -or $app.VersionInfo.ProductName -notlike '*Glide*' -and $app.VersionInfo.FileDescription -notlike '*Glide*') {
    throw 'Pass the path to a local Glide test build.'
}
$version = $app.VersionInfo.FileVersion
$digest = (Get-FileHash -LiteralPath $app.FullName).Hash
$dir = Join-Path $PSScriptRoot ("run-" + [Guid]::NewGuid().ToString("N"))
$null = New-Item -ItemType Directory -Path (Join-Path $dir 'rfglide') -Force
$look = Join-Path $dir 'look.json'
Set-Content -LiteralPath $look -Value '{"theme":"dark","language":"ru","font":"Segoe UI","text_percent":100,"accent":"#6CE1C3"}' -Encoding utf8
Set-Content -LiteralPath (Join-Path $dir 'rfglide/settings.json') -Value '{"Enabled":true,"OnlyShell":true,"PauseForTouch":true,"RustySwitcher":true,"Swipe":10,"Step":13,"Tap":250}' -Encoding utf8
$envBlock = @{ RUSTYFILES_CONFIG_DIR=$dir; RUSTYFILES_LOOK=$look; RUSTYFILES_MULTI_INSTANCE='1'; RUSTYFILES_NO_DOCK='1' }
$profileKey = [BitConverter]::ToString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($dir.ToUpperInvariant())))
$quitName = 'Local\RfGlide.65ab38b4-afa3-4150-86ae-d4543f3487cd.' + $profileKey + '.exit'
if (-not ('GlideOsCounters' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
public static class GlideOsCounters {
    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryCountersEx2 {
        public uint Size, PageFaultCount;
        public ulong PeakWorkingSet, WorkingSet, PeakPaged, Paged, PeakNonPaged, NonPaged;
        public ulong Pagefile, PeakPagefile, PrivateBytes, PrivateWorkingSet, SharedCommit;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct InputInfo { public uint Size, Tick; }
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool K32GetProcessMemoryInfo(IntPtr h, ref MemoryCountersEx2 data, uint cb);
    [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr h, uint what);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref InputInfo info);
    [DllImport("kernel32.dll")] static extern bool QueryProcessCycleTime(IntPtr h, out ulong cycles);
    public static MemoryCountersEx2 Read(IntPtr h) {
        var data = new MemoryCountersEx2 { Size = (uint)Marshal.SizeOf<MemoryCountersEx2>() };
        if (!K32GetProcessMemoryInfo(h, ref data, data.Size)) throw new Win32Exception();
        return data;
    }
    public static uint LastInput() {
        var info = new InputInfo { Size = 8 };
        if (!GetLastInputInfo(ref info)) throw new Win32Exception();
        return info.Tick;
    }
    public static ulong Cycles(IntPtr h) {
        ulong result;
        if (!QueryProcessCycleTime(h, out result)) throw new Win32Exception();
        return result;
    }
}
'@
}
$null = [GlideOsCounters]::Read([Diagnostics.Process]::GetCurrentProcess().Handle)
$null = [GlideOsCounters]::LastInput()
$clock = [Diagnostics.Stopwatch]::StartNew()
$proc = Start-Process -FilePath $app.FullName -WorkingDirectory $dir -ArgumentList '--background','--test' -Environment $envBlock -WindowStyle Hidden -PassThru
$quit = $null
try {
    Start-Sleep -Seconds $Warmup
    if ($proc.HasExited) { throw 'Isolated process exited during warmup.' }
    $quit = [Threading.EventWaitHandle]::OpenExisting($quitName)
    $last = [GlideOsCounters]::LastInput()
    $started = $clock.Elapsed.TotalMilliseconds
    $rows = for ($i = 0; $i -le $Seconds; $i++) {
        $remaining = [math]::Ceiling($started + 1000 * $i - $clock.Elapsed.TotalMilliseconds)
        if ($remaining -gt 0) { [Threading.Thread]::Sleep([int]$remaining) }
        $proc.Refresh()
        if ($proc.HasExited -or $proc.MainWindowHandle -ne 0) { throw 'Test instance no longer in background.' }
        $os = [GlideOsCounters]::Read($proc.Handle)
        $current = [GlideOsCounters]::LastInput()
        [pscustomobject]@{
            ElapsedMs = [math]::Round($clock.Elapsed.TotalMilliseconds - $started, 3)
            CpuMs = $proc.TotalProcessorTime.TotalMilliseconds
            Cycles = [GlideOsCounters]::Cycles($proc.Handle)
            PrivateWorkingSet = $os.PrivateWorkingSet
            WorkingSet = $os.WorkingSet
            PrivateBytes = $os.PrivateBytes
            Handles = $proc.HandleCount
            Gdi = [GlideOsCounters]::GetGuiResources($proc.Handle, 0)
            User = [GlideOsCounters]::GetGuiResources($proc.Handle, 1)
            Threads = $proc.Threads.Count
            SessionInputChanged = [int]($last -ne $current)
        }
        $last = $current
    }
} finally {
    # Signal only our unique profile. Fallback termination is scoped to our own process handle.
    if ($null -ne $quit) { $null = $quit.Set(); $quit.Dispose() }
    if (-not $proc.WaitForExit(3500)) { $proc.Kill(); $proc.WaitForExit() }
    $exitCode = $proc.ExitCode
    $proc.Dispose()
}
$rows | Export-Csv -LiteralPath (Join-Path $dir 'samples.csv')
$ms = $rows[-1].ElapsedMs - $rows[0].ElapsedMs
$cpu = $rows[-1].CpuMs - $rows[0].CpuMs
$summary = [ordered]@{
    RunDirectory = $dir; Version = $version; SHA256 = $digest; Windows = [Environment]::OSVersion.Version.ToString()
    LogicalProcessors = [Environment]::ProcessorCount; Mode = '--background --test'; WarmupSeconds = $Warmup
    ElapsedMs = [math]::Round($ms, 2); ExitCode = $exitCode
    SessionInputChangeIntervals = ($rows.SessionInputChanged | Measure-Object -Sum).Sum
    CpuMs = $cpu; CpuPercentOneCore = [math]::Round(100*$cpu/$ms, 4)
    CpuPercentHost = [math]::Round(100*$cpu/$ms/[Environment]::ProcessorCount, 5)
    Cycles = $rows[-1].Cycles - $rows[0].Cycles
    StartupCpuMs = $rows[0].CpuMs
}
foreach ($name in 'PrivateWorkingSet','WorkingSet','PrivateBytes','Handles','Gdi','User','Threads') {
    $data = @($rows.$name)
    $units = if ($name -in 'PrivateWorkingSet','WorkingSet','PrivateBytes') { 1MB } else { 1 }
    $key = if ($units -eq 1MB) { $name + 'MiB' } else { $name }
    $sorted = @($data | Sort-Object)
    $summary[$key] = [ordered]@{
        First = [math]::Round($data[0]/$units, 3)
        Median = [math]::Round($sorted[[math]::Floor($sorted.Length/2)]/$units, 3)
        Last = [math]::Round($data[-1]/$units, 3)
        Min = [math]::Round($sorted[0]/$units, 3)
        Max = [math]::Round($sorted[-1]/$units, 3)
    }
}
$json = $summary | ConvertTo-Json -Depth 4
$json | Set-Content -LiteralPath (Join-Path $dir 'summary.json')
$json
