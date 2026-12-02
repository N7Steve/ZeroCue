<#
.SYNOPSIS
    Builds ZeroCue from this repository and installs or updates the permanent per-user
    installation, then relaunches it.

.DESCRIPTION
    Installation folder: %LOCALAPPDATA%\Programs\ZeroCue (no administrator rights needed).
    Profiles, settings and driver manifests stay in %APPDATA%\ZeroCue and are never touched.

    Steps:
      1. Publishes the self-contained build with scripts/publish-portable.ps1.
      2. Closes the running ZeroCue with "zerocue.exe --exit" (clean shutdown: every held key
         is released). Only if it does not exit in time is the process terminated.
         Never touches an elevated driver-helper process: the update aborts instead.
      3. Replaces zerocue.exe and resources\ (keeps logs\).
      4. Creates Start Menu and Desktop shortcuts, the "Installed apps" entry, and repoints
         the autostart entry when it exists.
      5. Starts the installed ZeroCue again (unless -NoLaunch).

    This script never runs driver operations and never needs elevation.
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\ZeroCue"),
    [string]$Version,
    [switch]$NoLaunch,
    [switch]$NoDesktopShortcut,
    [int]$ExitTimeoutSeconds = 20
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$publishScript = Join-Path $PSScriptRoot "publish-portable.ps1"
$uninstallTemplate = Join-Path $PSScriptRoot "uninstall-local.ps1"
$InstallDir = [System.IO.Path]::GetFullPath($InstallDir)
$installedExe = Join-Path $InstallDir "zerocue.exe"
$uninstallKeyPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ZeroCue"
$runKeyPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$startMenuShortcut = Join-Path ([Environment]::GetFolderPath("Programs")) "ZeroCue.lnk"
$desktopShortcut = Join-Path ([Environment]::GetFolderPath("Desktop")) "ZeroCue.lnk"

function Assert-PathInside {
    param([string]$Path, [string]$ParentPath)
    $full = [System.IO.Path]::GetFullPath($Path)
    $parent = [System.IO.Path]::GetFullPath($ParentPath).TrimEnd('\', '/')
    if ($full -ne $parent -and -not $full.StartsWith($parent + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to touch path outside expected directory. Path: $full Parent: $parent"
    }
    return $full
}

function Get-ZeroCueProcesses {
    # The app is published as zerocue.exe; dev runs use ZeroCue.DataProbe.exe.
    @(Get-CimInstance Win32_Process -Filter "Name = 'zerocue.exe' OR Name = 'ZeroCue.DataProbe.exe'")
}

function Get-LocalVersion {
    $baseTag = (& git -C $repoRoot describe --tags --abbrev=0 2>$null)
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($baseTag)) {
        $baseTag = "v0.1.0"
    }
    $base = $baseTag.Trim().TrimStart('v')
    $stamp = Get-Date -Format "yyyyMMddHHmm"
    return "$base.local.$stamp"
}

function Stop-ZeroCue {
    param([string]$SignalExe)

    $processes = @(Get-ZeroCueProcesses)
    if ($processes.Count -eq 0) {
        Write-Host "ZeroCue is not running."
        return
    }

    foreach ($process in $processes) {
        # An elevated helper's command line is not readable from an unelevated shell.
        if ($null -eq $process.CommandLine -or $process.CommandLine -match '--driver-helper') {
            throw "A ZeroCue driver operation (pid $($process.ProcessId)) is running or cannot be inspected. Wait for it to finish and run the update again."
        }
    }

    Write-Host "Asking ZeroCue to exit cleanly..."
    if (Test-Path -LiteralPath $SignalExe -PathType Leaf) {
        & $SignalExe --exit | Out-Null
    }

    $deadline = [DateTime]::UtcNow.AddSeconds($ExitTimeoutSeconds)
    while (@(Get-ZeroCueProcesses).Count -gt 0 -and [DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Milliseconds 250
    }

    $remaining = @(Get-ZeroCueProcesses)
    if ($remaining.Count -gt 0) {
        # Builds older than the --exit switch cannot be asked to close.
        Write-Warning "ZeroCue did not exit within $ExitTimeoutSeconds s; terminating it. If a mapped key was held, press it once to release it."
        foreach ($process in $remaining) {
            Stop-Process -Id $process.ProcessId -Force -ErrorAction SilentlyContinue
        }
        Start-Sleep -Milliseconds 500
    }

    Write-Host "ZeroCue closed."
}

function New-Shortcut {
    param([string]$Path, [string]$Target, [string]$WorkingDirectory)
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($Path)
    $shortcut.TargetPath = $Target
    $shortcut.WorkingDirectory = $WorkingDirectory
    $shortcut.IconLocation = "$Target,0"
    $shortcut.Description = "ZeroCue"
    $shortcut.Save()
}

function Copy-WithRetry {
    param([string]$Source, [string]$Destination)
    for ($attempt = 1; $attempt -le 10; $attempt++) {
        try {
            Copy-Item -LiteralPath $Source -Destination $Destination -Recurse -Force
            return
        }
        catch {
            if ($attempt -eq 10) { throw }
            Start-Sleep -Milliseconds 500
        }
    }
}

# 1. Build.
if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = Get-LocalVersion
}
Write-Host "Publishing ZeroCue $Version..."
& $publishScript -Version $Version
$portableDir = Join-Path $repoRoot "artifacts\publish\ZeroCue-v$Version-win-x64-portable"
$portableZip = Join-Path $repoRoot "artifacts\ZeroCue-v$Version-win-x64-portable.zip"
$newExe = Join-Path $portableDir "zerocue.exe"
if (-not (Test-Path -LiteralPath $newExe -PathType Leaf)) {
    throw "Publish did not produce $newExe"
}

# 2. Close the running instance.
Stop-ZeroCue -SignalExe $newExe

# 3. Install (logs\ is kept).
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
$installedResources = Assert-PathInside -Path (Join-Path $InstallDir "resources") -ParentPath $InstallDir
if (Test-Path -LiteralPath $installedResources) {
    Remove-Item -LiteralPath $installedResources -Recurse -Force
}
Copy-WithRetry -Source $newExe -Destination $installedExe
Copy-WithRetry -Source (Join-Path $portableDir "resources") -Destination $installedResources
Copy-Item -LiteralPath $uninstallTemplate -Destination (Join-Path $InstallDir "uninstall.ps1") -Force
Set-Content -LiteralPath (Join-Path $InstallDir "version.txt") -Value $Version -Encoding UTF8

# The staged copy of a local build is not a release artifact.
if ($Version -like "*.local.*") {
    Remove-Item -LiteralPath (Assert-PathInside -Path $portableDir -ParentPath (Join-Path $repoRoot "artifacts\publish")) -Recurse -Force
    $rawDir = Join-Path $repoRoot "artifacts\publish\.raw-ZeroCue-v$Version-win-x64-portable"
    if (Test-Path -LiteralPath $rawDir) {
        Remove-Item -LiteralPath (Assert-PathInside -Path $rawDir -ParentPath (Join-Path $repoRoot "artifacts\publish")) -Recurse -Force
    }
    if (Test-Path -LiteralPath $portableZip) {
        Remove-Item -LiteralPath (Assert-PathInside -Path $portableZip -ParentPath (Join-Path $repoRoot "artifacts")) -Force
    }
}

# 4. Shortcuts, Installed apps entry and autostart.
New-Shortcut -Path $startMenuShortcut -Target $installedExe -WorkingDirectory $InstallDir
if (-not $NoDesktopShortcut) {
    New-Shortcut -Path $desktopShortcut -Target $installedExe -WorkingDirectory $InstallDir
}

New-Item -Path $uninstallKeyPath -Force | Out-Null
$uninstallCommand = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $InstallDir 'uninstall.ps1')`""
$sizeKb = [int]((Get-ChildItem -LiteralPath $InstallDir -Recurse -File | Measure-Object -Property Length -Sum).Sum / 1KB)
Set-ItemProperty -Path $uninstallKeyPath -Name DisplayName -Value "ZeroCue"
Set-ItemProperty -Path $uninstallKeyPath -Name DisplayVersion -Value $Version
Set-ItemProperty -Path $uninstallKeyPath -Name Publisher -Value "ZeroCue"
Set-ItemProperty -Path $uninstallKeyPath -Name InstallLocation -Value $InstallDir
Set-ItemProperty -Path $uninstallKeyPath -Name DisplayIcon -Value "$installedExe,0"
Set-ItemProperty -Path $uninstallKeyPath -Name UninstallString -Value $uninstallCommand
Set-ItemProperty -Path $uninstallKeyPath -Name NoModify -Value 1 -Type DWord
Set-ItemProperty -Path $uninstallKeyPath -Name NoRepair -Value 1 -Type DWord
Set-ItemProperty -Path $uninstallKeyPath -Name EstimatedSize -Value $sizeKb -Type DWord

$runValue = (Get-ItemProperty -Path $runKeyPath -Name ZeroCue -ErrorAction SilentlyContinue)
if ($null -ne $runValue) {
    $command = "`"$installedExe`""
    if ($runValue.ZeroCue -match '--minimized') {
        $command += " --minimized"
    }
    if ($runValue.ZeroCue -ne $command) {
        Set-ItemProperty -Path $runKeyPath -Name ZeroCue -Value $command
        Write-Host "Autostart now points to $installedExe"
    }
}

Write-Host "ZeroCue $Version installed in $InstallDir"

# 5. Relaunch.
if (-not $NoLaunch) {
    Start-Process -FilePath $installedExe -WorkingDirectory $InstallDir
    Write-Host "ZeroCue started."
}
