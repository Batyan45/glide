#requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet('ru', 'en')]
    [string] $Language = 'en'
)

$ErrorActionPreference = 'Stop'
$zipPath = [IO.Path]::Combine($PSScriptRoot, 'rfglide-1.6.2-x64.zip')
$manifest = [IO.Path]::Combine($PSScriptRoot, 'addons.json')
if ($PSScriptRoot.StartsWith('\\') -or
    [IO.DriveInfo]::new([IO.Path]::GetPathRoot($zipPath)).DriveType -eq [IO.DriveType]::Network) {
    throw 'Use a local folder for the script and archive.'
}
if (![IO.File]::Exists($zipPath)) {
    throw "Archive missing: $zipPath"
}


if ([IO.File]::Exists($manifest)) {
    $previous = [IO.File]::ReadAllText($manifest) | ConvertFrom-Json
    if (@($previous.addons).Count -ne 1 -or $previous.addons[0].id -ne 'rfglide' -or
        $previous.addons[0].author -ne 'Local build') {
        throw 'This directory already contains a different addons.json. Use an empty directory.'
    }
}


Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    $program = $archive.GetEntry('rfglide.exe')
    if ($null -eq $program -or $program.Length -eq 0) {
        throw 'Expected rfglide.exe at the archive root.'
    }
    $checksum = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $size = (Get-Item -LiteralPath $zipPath).Length
}
finally {
    $archive.Dispose()
}

# Version 1.3.4 displays the top-level text. Newer builds also understand locales.
$texts = [ordered]@{
    ru = [ordered]@{
        summary = 'Жесты тремя и четырьмя пальцами на сенсорной панели Windows Precision Touchpad.'
        description = 'Glide показывает рабочий стол, возвращает свёрнутые окна и переключает приложения, когда rustyfiles работает вместо Проводника. Обработка жестов выполняется локально.'
        usage = 'Нажмите «Открыть» и смахните тремя пальцами вниз, затем вверх. В тестовом режиме Glide покажет распознанные жесты. Системные жесты Windows продолжат работать.'
    }
    en = [ordered]@{
        summary = 'Three- and four-finger gestures for Windows Precision Touchpads.'
        description = 'Glide shows the desktop, restores minimized windows and switches apps when rustyfiles replaces Explorer. Gesture processing stays on your PC.'
        usage = 'Choose Open, then swipe down and up with three fingers. In test mode, Glide shows each recognized gesture without triggering Glide actions. Native Windows gestures stay active.'
    }
}
$card = $texts[$Language]
$entry = [ordered]@{
    id = 'rfglide'
    name = 'Glide'
    version = '1.6.2'
    license = 'MIT'
    by = 'community'
    author = 'Local build'
    experimental = $true
    source = 'src'
    uninstall = '--uninstall'
    summary = $card.summary
    description = $card.description
    usage = $card.usage
    locales = [ordered]@{ 'ru-RU' = $texts.ru }
    files = [ordered]@{
        x64 = [ordered]@{
            # rustyfiles opens local paths as files. A file:// URL would not work.
            url = $zipPath
            sha256 = $checksum
            size = $size
        }
    }
}
$json = [ordered]@{ addons = @($entry) } | ConvertTo-Json -Depth 8
[IO.File]::WriteAllText($manifest, $json + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
Write-Output $manifest
