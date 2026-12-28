#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Tag,
    [Parameter(Mandatory)][string] $Repository
)

# Build and package only. The separate GitHub Actions release job owns publication.
$ErrorActionPreference = 'Stop'
if ($Tag -cnotmatch '\Av(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z') {
    throw 'Expected a vX.Y.Z release tag.'
}
if ($Repository -cnotmatch '\A[A-Za-z0-9][A-Za-z0-9-]*/(?!\.\.?\z)[A-Za-z0-9_.-]+\z') {
    throw 'Expected a GitHub owner/repository name.'
}
$version = $Tag.Substring(1)
$source = "https://github.com/$Repository"
$download = "$source/releases/download/$Tag"
$zipName = "rfglide-$version-x64.zip"
$dist = Join-Path $PSScriptRoot 'dist'
$zipPath = Join-Path $dist $zipName
if (Test-Path -LiteralPath $dist) { throw "Use a clean checkout. $dist already exists." }

Push-Location -LiteralPath $PSScriptRoot
try {
    $program = Get-Content -LiteralPath 'src/Program.cs' -Raw -Encoding UTF8
    foreach ($field in 'AssemblyVersion', 'AssemblyFileVersion') {
        if (!$program.Contains(('{0}("{1}.0")' -f $field, $version))) {
            throw "$field in src/Program.cs does not match $Tag."
        }
    }

    $package = @('bin/rfglide.exe', 'LICENSE.txt', 'src/TOUCH-LICENSE.txt',
        'src/RUSTYFILES-LICENSE.txt', 'README.md', 'docs/TESTING.md', 'catalog/README.md')
    $images = @('gestures.png', 'desktops.png', 'sensitivity.png', 'general.png')
    $package += @($images | ForEach-Object { "docs/images/$_" })
    if (!(Test-Path -LiteralPath 'glass/Cargo.lock' -PathType Leaf)) { throw 'Missing glass/Cargo.lock' }
    cargo build --manifest-path glass/Cargo.toml --release --locked
    if ($LASTEXITCODE -ne 0) { throw 'HyperGlass build failed.' }
    New-Item -ItemType Directory -Path 'bin' -Force | Out-Null
    $target = if ($env:CARGO_TARGET_DIR) { $env:CARGO_TARGET_DIR } else { 'glass/target' }
    Copy-Item -LiteralPath (Join-Path $target 'release/rfglide_glass.dll') -Destination 'bin/rfglide_glass.dll'
    $package += 'bin/rfglide_glass.dll','glass/THIRD-PARTY.txt'
    .\build.ps1 -Test
    if ($LASTEXITCODE -ne 0) { throw 'Build or tests failed.' }
    $exe = Get-Item -LiteralPath 'bin/rfglide.exe'
    if ($exe.VersionInfo.FileVersion -ne "$version.0") { throw "EXE version does not match $Tag." }

    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    New-Item -ItemType Directory -Path $dist | Out-Null
    $archive = [IO.Compression.ZipFile]::Open($zipPath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $package) {
            $item = Get-Item -LiteralPath $file
            if (!$item.Length) { throw "Empty package file: $file" }
            $name = if ($file.StartsWith('docs/') -or $file.StartsWith('catalog/')) { $file } else { $item.Name }
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $item.FullName, $name) | Out-Null
        }
    }
    finally { $archive.Dispose() }
    Copy-Item -LiteralPath 'src/Glide.ico' -Destination $dist
    foreach ($image in $images) { Copy-Item -LiteralPath "docs/images/$image" -Destination $dist }

    $sha = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $size = (Get-Item -LiteralPath $zipPath).Length
    $entry = [ordered]@{
        id = 'rfglide'
        name = 'Glide'
        version = $version
        license = 'MIT'
        by = 'community'
        author = $Repository.Split('/')[0]
        experimental = $true
        source = $source
        files = @{ x64 = [ordered]@{ url = "$download/$zipName"; sha256 = $sha; size = $size } }
        uninstall = '--uninstall'
        icon = "$download/Glide.ico"
        screenshots = @($images | ForEach-Object { "$download/$_" })
        summary = 'Three- and four-finger gestures for Windows Precision Touchpads.'
        description = 'Show the desktop, restore windows and switch apps when rustyfiles replaces Explorer. Glide processes touchpad input locally and sends no data over the network.'
        usage = 'Choose Open to configure gestures. Updating from 1.6.1? Choose Update, then Open once. Glide switches versions automatically after future store updates. Test mode pauses Glide actions. Windows gestures stay active.'
        locales = [ordered]@{
            'ru-RU' = [ordered]@{
                summary = 'Жесты тремя и четырьмя пальцами на сенсорной панели Windows Precision Touchpad.'
                description = 'Показывайте рабочий стол, возвращайте окна и переключайте приложения, когда rustyfiles заменяет Проводник. Glide обрабатывает жесты локально и не отправляет данные по сети.'
                usage = 'Для настройки жестов нажмите «Открыть». При переходе с 1.6.1 нажмите «Обновить», затем один раз «Открыть». При следующих обновлениях запущенный Glide переключится сам. В режиме проверки системные жесты остаются активными.'
            }
            tr = [ordered]@{
                summary = 'Windows Precision Touchpad için üç ve dört parmak hareketleri.'
                description = 'Dosya Gezgini yerine rustyfiles kullanırken masaüstünü gösterin, pencereleri geri getirin ve uygulamalar arasında geçiş yapın. Glide hareketleri bilgisayarınızda işler ve ağ üzerinden veri göndermez.'
                usage = 'Hareketleri ayarlamak için Aç düğmesine basın. 1.6.1 sürümünden geçerken Güncelle ve ardından bir kez Aç düğmesine basın. Sonraki güncellemelerde çalışan Glide yeni sürüme kendiliğinden geçer. Test modunda Windows hareketleri etkin kalır.'
            }
        }
    }
    $utf8 = [Text.UTF8Encoding]::new($false)
    $json = $entry | ConvertTo-Json -Depth 8
    [IO.File]::WriteAllText((Join-Path $dist 'addons-entry.json'), $json + [char]10, $utf8)
    [IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), "$sha  $zipName" + [char]10, $utf8)
    Write-Output $json
}
finally { Pop-Location }
