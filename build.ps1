[CmdletBinding()]
param([switch]$Test,[switch]$WindowsTest,[switch]$Preview,[switch]$DeviceTest)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Path bin -Force | Out-Null
$common=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/warnaserror+','/r:System.Runtime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll',"/r:$env:windir\System32\WinMetadata\Windows.Foundation.winmd","/r:$env:windir\System32\WinMetadata\Windows.Data.winmd",'/win32icon:src\Glide.ico')
& $compiler @common /target:winexe /out:bin\rfglide.exe /res:src\Glide.ico,Glide.ico /res:src\TOUCH-LICENSE.txt,Touch.txt /res:src\RUSTYFILES-LICENSE.txt,RustyFiles.txt src\*.cs
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
if ($Test -or $WindowsTest -or $Preview) {
    & $compiler @common /target:exe /main:RustyGestures.Runner /out:bin\tests.exe src\*.cs tests\*.cs
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
    if ($Test -or $Preview) {
        & $compiler @common /target:exe /out:bin\quick-check.exe src\Gestures.cs src\Actions.cs bench\QuickCheck.cs
        if ($LASTEXITCODE -ne 0) { throw 'Quick check build failed' }
        & .\bin\quick-check.exe
        if ($LASTEXITCODE -ne 0) { throw 'Quick check failed' }
        if ($Preview) { & .\bin\tests.exe --preview } else { & .\bin\tests.exe }
        if ($LASTEXITCODE -ne 0) { throw 'Test failed' }
    }
    if ($WindowsTest) {
        & .\bin\tests.exe --windows
        if ($LASTEXITCODE -ne 0) { throw 'Window tests failed' }
    }
}
if ($DeviceTest) {
    & $compiler @common /target:exe /define:HID_TEST_MAIN /out:bin\hid-tests.exe src\Touchpad.cs tests\HidTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'HID test build failed' }
    & .\bin\hid-tests.exe
    if ($LASTEXITCODE -ne 0) { throw 'HID test failed' }
}
Get-FileHash -Algorithm SHA256 -LiteralPath bin\rfglide.exe
