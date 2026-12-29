#Requires -Version 7.4
# Use trusted local builds. This exercises the original watcher without changing the live store.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$NativeExe,
    [switch]$OpenProbe,
    [string]$Glide162 = (Join-Path $PSScriptRoot '..\bin\rfglide.exe')
)
$ErrorActionPreference = 'Stop'
$legacy = [Reflection.AssemblyName]::GetAssemblyName((Resolve-Path -LiteralPath $Glide162).ProviderPath)
if ($legacy.Name -cne 'rfglide' -or $legacy.Version -ne [version]'1.6.2.0') {
    throw 'Expected the Glide 1.6.2 store executable.'
}
$NativeExe = (Resolve-Path -LiteralPath $NativeExe).ProviderPath
if ($OpenProbe -and (Split-Path $NativeExe -Leaf) -notmatch '^upgrade_162-[0-9a-f]+\.exe$') {
    throw 'OpenProbe is reserved for the Rust integration test.'
}
try {
    [void][Reflection.AssemblyName]::GetAssemblyName($NativeExe)
    throw 'The candidate must be a native executable.'
} catch [BadImageFormatException] {}

$profileDir = Join-Path ([IO.Path]::GetTempPath()) ('Glide-upgrade-Тест ' + [guid]::NewGuid().ToString('N'))
$store = Join-Path $profileDir 'addons\rfglide'
$manifest = Join-Path $store 'installed.json'
$settings = Join-Path $profileDir 'rfglide\settings.json'
$envForTest = @{
    RUSTYFILES_CONFIG_DIR = $profileDir
    RUSTYFILES_LOOK = Join-Path $profileDir 'look.json'
    APPDATA = Join-Path $profileDir 'Roaming'
    LOCALAPPDATA = Join-Path $profileDir 'Local'
}
# The namespace must match Program.Main in the released C# app, including the trailing dot.
$bytes = [Text.Encoding]::UTF8.GetBytes([IO.Path]::GetFullPath($profileDir).ToUpperInvariant())
$hash = [BitConverter]::ToString([Security.Cryptography.SHA256]::HashData($bytes))
$exitName = "Local\RfGlide.65ab38b4-afa3-4150-86ae-d4543f3487cd.$hash.exit"

function Set-TestVersion([string]$Version) {
    $json = @{exe='rfglide.exe'; version=$Version} | ConvertTo-Json -Compress
    [IO.File]::WriteAllText("$manifest.tmp", $json)
    [IO.File]::Move("$manifest.tmp", $manifest, $true)
}

function Wait-ForTest([scriptblock]$Condition, [string]$Failure) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (!(& $Condition)) {
        if ($old.HasExited) { throw "Glide 1.6.2 exited early ($($old.ExitCode))." }
        if ($clock.ElapsedMilliseconds -gt 10000) { throw $Failure }
        Start-Sleep -Milliseconds 50
    }
}

function Invoke-OpenProbe([string]$Expected) {
    $envForTest.GLIDE_TEST_EXPECT = $Expected
    $probe = Start-Process -FilePath $candidate -WorkingDirectory (Split-Path $candidate) -Environment $envForTest `
        -ArgumentList '--ignored','--exact','upgrade_from_162' -PassThru -WindowStyle Hidden
    try {
        if (!$probe.WaitForExit(15000)) { throw 'Native probe did not exit.' }
        if ($probe.ExitCode) { throw "Native handoff probe failed ($($probe.ExitCode))." }
    } finally {
        if (!$probe.HasExited -and $probe.Path -eq $candidate) { $probe.Kill(); $probe.WaitForExit() }
        $probe.Dispose()
    }
}

$old = $null
$exitEvent = $null
try {
    foreach ($version in '1.6.2','1.6.3','2.0.0') {
        [void][IO.Directory]::CreateDirectory((Join-Path $store $version))
    }
    [void][IO.Directory]::CreateDirectory((Split-Path $settings))
    [IO.File]::WriteAllText($settings, '{"Enabled":false,"ShowTrayIcon":false,"Step":13}')
    $before = (Get-FileHash -LiteralPath $settings).Hash
    $original = Join-Path $store '1.6.2\rfglide.exe'
    $control = Join-Path $store '1.6.3\rfglide.exe'
    $candidate = Join-Path $store '2.0.0\rfglide.exe'
    Copy-Item -LiteralPath $Glide162 -Destination $original
    Copy-Item -LiteralPath $NativeExe -Destination $candidate
    $source = Join-Path $profileDir 'Control.cs'
    [IO.File]::WriteAllText($source, @'
using System;
using System.IO;
[assembly: System.Reflection.AssemblyVersion("1.6.3.0")]
static class Control {
    static void Main(string[] args) {
        string marker = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "started");
        File.WriteAllText(marker + ".tmp", string.Join(" ", args));
        File.Move(marker + ".tmp", marker);
    }
}
'@)
    & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe "/out:$control" $source
    if ($LASTEXITCODE) { throw 'Managed control build failed.' }
    Set-TestVersion '1.6.2'
    $old = Start-Process -FilePath $original -WorkingDirectory (Split-Path $original) -ArgumentList '--background' -Environment $envForTest -WindowStyle Hidden -PassThru
    Wait-ForTest { [Threading.EventWaitHandle]::TryOpenExisting($exitName, [ref]$script:exitEvent) } 'Missing isolated exit event.'
    if (!$old.WaitForInputIdle(10000)) { throw 'Glide did not become idle.' }

    Set-TestVersion '1.6.3'
    $marker = Join-Path (Split-Path $control) 'started'
    Wait-ForTest { Test-Path -LiteralPath $marker } 'The watcher did not launch the managed update.'
    if ([IO.File]::ReadAllText($marker) -ne '--background') { throw 'Background mode was lost.' }
    'PASS 1.6.2 started the managed control in the background'

    if ($OpenProbe) {
        Invoke-OpenProbe 'blocked'
        foreach ($bad in '{', (' ' * 4097), '{"version":"2.0.0","exe":"other.exe"}') {
            [IO.File]::WriteAllText($manifest, $bad)
            Invoke-OpenProbe 'blocked'
        }
        if ($old.HasExited) { throw 'A stale candidate stopped the current version.' }
        'PASS stale build, invalid store data and wrong executable left 1.6.2 running'
    }
    Set-TestVersion '2.0.0'
    # Let the two-second idle check run twice. The legacy loader cannot inspect native assembly metadata.
    if ($old.WaitForExit(4500)) { throw 'Old version exited without a valid handoff.' }
    if (Get-Process -Name rfglide -ErrorAction SilentlyContinue | Where-Object Path -eq $candidate) {
        throw 'Unexpected native launch by the legacy watcher.'
    }
    'PASS 1.6.2 stayed alive after rejecting the native binary'
    if ($OpenProbe) {
        Invoke-OpenProbe 'ready'
    } elseif ($old.Path -eq $original) {
        [void]$exitEvent.Set()
    }
    if (!$old.WaitForExit(5000) -or $old.ExitCode -ne 0) { throw 'Profile-specific exit failed.' }
    if ((Get-FileHash -LiteralPath $settings).Hash -ne $before) { throw 'Glide settings changed.' }
    'PASS graceful exit preserved the original settings'
    if ($OpenProbe) {
        Invoke-OpenProbe 'ready'
        'PASS clean start and duplicate instance guard'
        $manual = Join-Path $profileDir 'rfglide.exe'
        Copy-Item -LiteralPath $Glide162 -Destination $manual
        $old.Dispose()
        $exitEvent.Dispose()
        $exitEvent = $null
        $old = Start-Process -FilePath $manual -WorkingDirectory $profileDir -ArgumentList '--background' -Environment $envForTest -WindowStyle Hidden -PassThru
        Wait-ForTest { [Threading.EventWaitHandle]::TryOpenExisting($exitName, [ref]$script:exitEvent) } 'Missing manual exit event.'
        if (!$old.WaitForInputIdle(10000)) { throw 'Manual copy did not become idle.' }
        Invoke-OpenProbe 'blocked'
        if ($old.WaitForExit(500)) { throw 'Manual Glide was stopped.' }
        'PASS manual copy kept running and blocked the second handler'
    }
} finally {
    if ($old -and !$old.HasExited) {
        if ($exitEvent) { [void]$exitEvent.Set() }
        if (!$old.WaitForExit(5000) -and $old.Path -in @($original, $manual)) {
            $old.Kill()
            $old.WaitForExit()
        }
    }
    if ($exitEvent) { $exitEvent.Dispose() }
    if ($old) { $old.Dispose() }
    if (Test-Path -LiteralPath $profileDir) {
        $actual = (Resolve-Path -LiteralPath $profileDir).Path
        if ($actual -ne $profileDir -or (Split-Path $actual -Parent) -ne [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -or
            (Split-Path $actual -Leaf) -notmatch '^Glide-upgrade-Тест [0-9a-f]{32}$') { throw 'Unexpected test directory.' }
        Remove-Item -LiteralPath $actual -Recurse -Force
    }
}
