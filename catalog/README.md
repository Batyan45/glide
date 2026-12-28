# Test the Glide catalog entry locally

Use a Windows copy of the release assets on a local drive. The local script writes an absolute ZIP path that only works on that PC. Keep this manifest out of Git.

1. Copy `LocalCatalog.ps1` and `rfglide-1.6.2-x64.zip` into an empty folder.
2. Run `.\LocalCatalog.ps1` in that folder, or add `-Language ru` for a Russian card on rustyfiles 1.3.4.
3. Start a test copy of rustyfiles with a separate data directory. In the same PowerShell window run the following.

```powershell
$exe = Read-Host 'Full path to a test copy of rustyfiles.exe'
$start = [System.Diagnostics.ProcessStartInfo]::new($exe)
$start.UseShellExecute = $false
$profileDir = Join-Path $env:TEMP ('Glide-test-' + [Guid]::NewGuid().ToString('N'))
$start.EnvironmentVariables['RUSTYFILES_ADDONS_MANIFEST'] = (Resolve-Path .\addons.json).Path
$start.EnvironmentVariables['RUSTYFILES_CONFIG_DIR'] = $profileDir
$start.EnvironmentVariables['RUSTYFILES_MULTI_INSTANCE'] = '1'
$start.EnvironmentVariables['RUSTYFILES_NO_DOCK'] = '1'
Write-Output $profileDir
[void][System.Diagnostics.Process]::Start($start)
```

4. In that test instance, open **Settings → Add-ons**. Find **Glide** by **Local build**. Choose **Install** and **Open**. Check `addons\rfglide\1.6.2\rfglide.exe` under the printed profile directory.
5. Glide starts in test mode. The isolated profile has its own settings and cannot change the sign-in entry. Other running gesture handlers and Windows can still respond.
6. Choose **Remove** in the same rustyfiles window. Verify that Glide exits and its installed version folder disappears. Close the test instance.

The local script calculates SHA-256 and size for a ZIP you already trust. The public catalog uses the HTTPS URLs and hashes produced by the release workflow.
