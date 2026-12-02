<#
.SYNOPSIS
    Removes the per-user ZeroCue installation created by scripts/install-local.ps1.

.DESCRIPTION
    Copied into the installation folder as uninstall.ps1 and registered as the
    "Installed apps" uninstall command. Removes the program files, shortcuts, the
    uninstall entry and an autostart entry that points to this installation.
    Profiles and settings in %APPDATA%\ZeroCue are kept. WinUSB drivers are not
    touched: restore them from ZeroCue before uninstalling if iCUE should see the
    controller again.
#>
[CmdletBinding()]
param([int]$ExitTimeoutSeconds = 20)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$installDir = [System.IO.Path]::GetFullPath($PSScriptRoot)
$installedExe = Join-Path $installDir "zerocue.exe"
$expectedRoot = [System.IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA "Programs\ZeroCue"))
if (-not [string]::Equals($installDir.TrimEnd('\'), $expectedRoot.TrimEnd('\'), [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to uninstall from an unexpected folder: $installDir"
}

$processes = @(Get-CimInstance Win32_Process -Filter "Name = 'zerocue.exe'" |
    Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($installDir, [System.StringComparison]::OrdinalIgnoreCase) })
if ($processes.Count -gt 0) {
    if (Test-Path -LiteralPath $installedExe) {
        & $installedExe --exit | Out-Null
    }
    $deadline = [DateTime]::UtcNow.AddSeconds($ExitTimeoutSeconds)
    while ([DateTime]::UtcNow -lt $deadline -and @($processes | Where-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue }).Count -gt 0) {
        Start-Sleep -Milliseconds 250
    }
    foreach ($process in $processes) {
        Stop-Process -Id $process.ProcessId -Force -ErrorAction SilentlyContinue
    }
}

$runKeyPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$runValue = Get-ItemProperty -Path $runKeyPath -Name ZeroCue -ErrorAction SilentlyContinue
if ($null -ne $runValue -and $runValue.ZeroCue -like "*$installedExe*") {
    Remove-ItemProperty -Path $runKeyPath -Name ZeroCue
}

foreach ($shortcut in @(
        (Join-Path ([Environment]::GetFolderPath("Programs")) "ZeroCue.lnk"),
        (Join-Path ([Environment]::GetFolderPath("Desktop")) "ZeroCue.lnk"))) {
    if (Test-Path -LiteralPath $shortcut) {
        Remove-Item -LiteralPath $shortcut -Force
    }
}

Remove-Item -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ZeroCue" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $installDir -Recurse -Force
Write-Host "ZeroCue uninstalled. Profiles and settings remain in $env:APPDATA\ZeroCue."
