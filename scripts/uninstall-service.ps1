[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$ServiceName = "SystemMonitorAgent",
    [switch]$RemoveEventSource
)

function Test-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]::new($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-Administrator) -and -not $WhatIfPreference) {
    throw "Run this script from an elevated PowerShell session."
}

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if (-not $service) {
    Write-Host "Service '$ServiceName' does not exist."
} else {
    if ($service.Status -ne "Stopped" -and $PSCmdlet.ShouldProcess($ServiceName, "Stop Windows service")) {
        Stop-Service -Name $ServiceName -Force -ErrorAction Stop
        $service.WaitForStatus("Stopped", [TimeSpan]::FromSeconds(30))
    }

    if ($PSCmdlet.ShouldProcess($ServiceName, "Delete Windows service")) {
        sc.exe delete $ServiceName | Out-Null
    }
}

if ($RemoveEventSource -and $PSCmdlet.ShouldProcess($ServiceName, "Remove Windows Event Log source")) {
    if ([System.Diagnostics.EventLog]::SourceExists($ServiceName)) {
        Remove-EventLog -Source $ServiceName
    }
}
