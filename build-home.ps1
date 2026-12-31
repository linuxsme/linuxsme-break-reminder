#requires -Version 5.1
<#
.SYNOPSIS
    Builds and tests LinuxSME Break Reminder on the HOME Windows VM.
.DESCRIPTION
    Uses only the C# compiler that ships with .NET Framework 4.8 and
    System.Windows.Forms/System.Drawing. No NuGet packages, no network access,
    no installer and no administrator rights are required.

    Run from the copied project root on the HOME VM:
        powershell -NoProfile -ExecutionPolicy Bypass -File .\build-home.ps1
#>
[CmdletBinding()]
param(
    [string]$Root = "",
    [string]$OutputDirectory = ""
)

$ErrorActionPreference = "Stop"
if (-not $Root) {
    $Root = Split-Path -Parent $MyInvocation.MyCommand.Definition
}
$Root = [System.IO.Path]::GetFullPath($Root)
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $Root "release"
}
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)

$src = Join-Path $Root "src"
$assetDir = Join-Path $Root "assets"
$testsDir = Join-Path $Root "tests"
$buildDir = Join-Path $Root "build"
$resultsDir = Join-Path $Root "test-results"

foreach ($d in @($OutputDirectory, $buildDir, $resultsDir)) {
    if (-not (Test-Path -LiteralPath $d)) {
        New-Item -ItemType Directory -Path $d -Force | Out-Null
    }
}

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path -LiteralPath $csc)) {
    throw "The .NET Framework C# compiler (csc.exe) was not found."
}

$manifest = Join-Path $src "app.manifest"
$icon = Join-Path $assetDir "app.ico"
$exeName = "LinuxSME-BreakReminder-v1.0.0.exe"
$exePath = Join-Path $OutputDirectory $exeName
$testExe = Join-Path $buildDir "BreakCoreTests.exe"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
$isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

$report = [ordered]@{
    timestampUtc = [DateTime]::UtcNow.ToString("o")
    root = $Root
    outputDirectory = $OutputDirectory
    isAdministratorToken = $isAdmin
    csc = $csc
    cscVersion = (& $csc /help 2>&1 | Select-Object -First 1)
    os = [System.Environment]::OSVersion.VersionString
    steps = @()
    success = $false
}

Write-Host "== Break Reminder build on HOME VM =="
Write-Host ("OS: " + [System.Environment]::OSVersion.VersionString)
Write-Host ("Compiler: " + $report.cscVersion)
Write-Host ("Elevated administrator token: " + $isAdmin)
Write-Host ""

# 1) Core unit tests (console harness).
Write-Host "== Compiling core unit tests =="
$testArgs = @(
    "/nologo", "/target:exe", "/optimize+", "/platform:anycpu", "/utf8output",
    "/out:$testExe",
    (Join-Path $src "BreakCore.cs"),
    (Join-Path $testsDir "BreakCoreTests.cs")
)
& $csc @testArgs
if ($LASTEXITCODE -ne 0) { throw "Core test compile failed with exit code $LASTEXITCODE" }

Write-Host "== Running core unit tests =="
$coreLog = Join-Path $resultsDir "core-tests.txt"
& $testExe 2>&1 | Tee-Object -FilePath $coreLog
$coreExit = $LASTEXITCODE
$report.steps += [ordered]@{ name = "core-unit-tests"; exitCode = $coreExit; output = "test-results/core-tests.txt" }
if ($coreExit -ne 0) { throw "Core unit tests failed with exit code $coreExit" }

# 2) Application build.
Write-Host ""
Write-Host "== Compiling application =="
$appSources = @(
    (Join-Path $src "AssemblyInfo.cs"),
    (Join-Path $src "BreakCore.cs"),
    (Join-Path $src "BreakUI.cs"),
    (Join-Path $src "Program.cs"),
    (Join-Path $src "SelfTest.cs")
)
$appArgs = @(
    "/nologo", "/target:winexe", "/optimize+", "/platform:anycpu", "/utf8output",
    "/win32manifest:$manifest", "/win32icon:$icon",
    "/out:$exePath",
    "/r:System.dll", "/r:System.Core.dll", "/r:System.Drawing.dll", "/r:System.Windows.Forms.dll"
) + $appSources
& $csc @appArgs
if ($LASTEXITCODE -ne 0) { throw "Application compile failed with exit code $LASTEXITCODE" }
if (-not (Test-Path -LiteralPath $exePath)) { throw "Expected output was not created: $exePath" }
$report.steps += [ordered]@{ name = "compile-application"; exitCode = 0; output = $exePath }

$fi = Get-Item -LiteralPath $exePath
$sha = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
$sig = Get-AuthenticodeSignature -LiteralPath $exePath
$version = $fi.VersionInfo
Write-Host ("Built: " + $exePath)
Write-Host ("Bytes: " + $fi.Length)
Write-Host ("SHA256: " + $sha)
Write-Host ("FileVersion: " + $version.FileVersion + " | Product: " + $version.ProductName)
Write-Host ("Authenticode: " + $sig.Status + " | Signer: " + $(if ($sig.SignerCertificate) { $sig.SignerCertificate.Subject } else { "(none)" }))

$report.exe = [ordered]@{
    path = $exePath
    bytes = $fi.Length
    sha256 = $sha
    fileVersion = $version.FileVersion
    productName = $version.ProductName
    authenticodeStatus = $sig.Status.ToString()
    signer = $(if ($sig.SignerCertificate) { $sig.SignerCertificate.Subject } else { $null })
}
$report.success = $true
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $resultsDir "build-result.json") -Encoding UTF8
Write-Host ""
Write-Host "BUILD OK"
