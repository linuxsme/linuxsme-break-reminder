#requires -Version 5.1
<#
.SYNOPSIS
    Runs the built Break Reminder EXE self-test inside the logged-on user's
    interactive desktop session, as a non-elevated (Limited) token, then
    removes the temporary scheduled task.

.DESCRIPTION
    Intended for a Windows test VM where the logged-on user has an active RDP
    session. The temporary task is registered, started once, and always
    unregistered afterwards. No task remains after the script finishes.
#>
[CmdletBinding()]
param(
    [string]$Root = "",
    [string]$TaskName = "LinuxSME-BreakReminder-Test-20261231",
    [double]$WorkSeconds = 2,
    [double]$BreakSeconds = 3,
    [double]$SnoozeSeconds = 1,
    [string]$UserId = ""
)

$ErrorActionPreference = "Stop"
if (-not $Root) {
    $Root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Definition)
}
if (-not $UserId) {
    $UserId = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
}

$exe = Join-Path $Root "release\LinuxSME-BreakReminder-v1.0.0.exe"
$out = Join-Path $Root "test-results\selftest-interactive"
$resultPath = Join-Path $out "result.json"

if (-not (Test-Path -LiteralPath $exe)) {
    throw "Built EXE not found: $exe"
}
if (Test-Path -LiteralPath $out) {
    Remove-Item -LiteralPath $out -Recurse -Force
}
New-Item -ItemType Directory -Path $out -Force | Out-Null

$exitCode = 1
$registered = $false
try {
    $arguments = "--test-run $out --work-seconds $WorkSeconds --break-seconds $BreakSeconds --snooze-seconds $SnoozeSeconds"
    $action = New-ScheduledTaskAction -Execute $exe -Argument $arguments
    $principal = New-ScheduledTaskPrincipal -UserId $UserId -LogonType Interactive -RunLevel Limited
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
        -ExecutionTimeLimit (New-TimeSpan -Minutes 2) -MultipleInstances IgnoreNew
    Register-ScheduledTask -TaskName $TaskName -Action $action -Principal $principal -Settings $settings -Force | Out-Null
    $registered = $true
    Write-Output ("Started temporary interactive task: " + $TaskName)
    Start-ScheduledTask -TaskName $TaskName

    $deadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $deadline -and -not (Test-Path -LiteralPath $resultPath)) {
        Start-Sleep -Milliseconds 400
    }
    Start-Sleep -Milliseconds 900

    if (Test-Path -LiteralPath $resultPath) {
        $raw = Get-Content -LiteralPath $resultPath -Raw
        Write-Output $raw
        try {
            $parsed = $raw | ConvertFrom-Json
            if ($parsed.success -eq $true) { $exitCode = 0 }
        } catch {
            $exitCode = 1
        }
    } else {
        Write-Output "NO_RESULT"
        Get-ScheduledTaskInfo -TaskName $TaskName | Format-List | Out-String | Write-Output
    }
} catch {
    Write-Output ("ERROR: " + $_.Exception.Message)
    $exitCode = 1
} finally {
    if ($registered) {
        try {
            Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue
            Write-Output ("Removed temporary task: " + $TaskName)
        } catch {
            Write-Output ("WARNING: could not remove task " + $TaskName + ": " + $_.Exception.Message)
        }
    }
}
exit $exitCode
