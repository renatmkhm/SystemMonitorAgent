[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$ServiceName = "SystemMonitorAgent",
    [string]$DisplayName = "System Monitor Agent",
    [string]$BinaryPath = (Join-Path $PSScriptRoot "..\publish\SystemMonitorAgent.exe"),
    [switch]$Start
)

function Test-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]::new($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-Administrator) -and -not $WhatIfPreference) {
    throw "Run this script from an elevated PowerShell session."
}

$resolvedBinary = (Resolve-Path -LiteralPath $BinaryPath -ErrorAction Stop).Path
$existingService = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue

if ($existingService) {
    throw "Service '$ServiceName' already exists. Remove it first or choose another -ServiceName."
}

if ($PSCmdlet.ShouldProcess($ServiceName, "Create Windows Event Log source")) {
    if (-not [System.Diagnostics.EventLog]::SourceExists($ServiceName)) {
        New-EventLog -LogName Application -Source $ServiceName
    }
}

if ($PSCmdlet.ShouldProcess($ServiceName, "Create Windows service")) {
    New-Service `
        -Name $ServiceName `
        -DisplayName $DisplayName `
        -BinaryPathName "`"$resolvedBinary`"" `
        -StartupType Automatic `
        -Description "Collects Windows machine metrics and sends them to a configured HTTP API."
}

if ($Start -and $PSCmdlet.ShouldProcess($ServiceName, "Start Windows service")) {
    Start-Service -Name $ServiceName
}
