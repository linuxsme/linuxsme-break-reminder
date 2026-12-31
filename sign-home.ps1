#requires -Version 5.1
<#
.SYNOPSIS
    Signs the built Break Reminder EXE with an existing CA-issued
    code-signing certificate and verifies the result.

.DESCRIPTION
    This script does NOT create a certificate. A publicly trusted code-signing
    certificate from a Certificate Authority (OV or EV) is required for
    Windows SmartScreen to recognise the publisher; a self-signed certificate
    is not trusted on other PCs and will not stop the warning.

    Supply either:
      -PfxPath <file>       A PFX/P12 code-signing certificate. You are prompted
                            for its password as a SecureString.
      -Thumbprint <hex>     Thumbprint of a certificate already present in the
                            current user's Personal store (Cert:\CurrentUser\My).

    The EXE is signed in place with SHA-256 and an RFC 3161 timestamp from
    -TimestampServer. The script fails unless Get-AuthenticodeSignature reports
    Status = Valid afterwards.

    Requires PowerShell 5.1 (in-box on Windows 11) and internet access to the
    timestamp server. No administrator rights are needed for CurrentUser\My.
#>
[CmdletBinding()]
param(
    [string]$ExePath = "",
    [string]$PfxPath = "",
    [System.Security.SecureString]$PfxPassword,
    [string]$Thumbprint = "",
    [string]$TimestampServer = "http://timestamp.digicert.com"
)

$ErrorActionPreference = "Stop"
if (-not $ExePath) {
    $ExePath = Join-Path $PSScriptRoot "release\LinuxSME-BreakReminder-v1.0.0.exe"
}
if (-not (Test-Path -LiteralPath $ExePath)) {
    throw "EXE not found: $ExePath"
}
if (-not $PfxPath -and -not $Thumbprint) {
    throw "Provide either -PfxPath or -Thumbprint for your CA-issued code-signing certificate. No certificate was created or searched for."
}

$importedThumbprint = $null
$removeImported = $false
$cert = $null
try {
    if ($PfxPath) {
        if (-not (Test-Path -LiteralPath $PfxPath)) {
            throw "PFX file not found: $PfxPath"
        }
        if (-not $PfxPassword) {
            $PfxPassword = Read-Host -AsSecureString "PFX password"
        }
        $pfxData = Get-PfxData -FilePath $PfxPath -Password $PfxPassword
        $candidate = $pfxData.EndEntityCertificates | Select-Object -First 1
        if (-not $candidate) {
            throw "No end-entity certificate was found in the PFX."
        }
        $candidatePath = "Cert:\CurrentUser\My\" + $candidate.Thumbprint
        $alreadyPresent = Test-Path -LiteralPath $candidatePath
        Import-PfxCertificate -FilePath $PfxPath -CertStoreLocation "Cert:\CurrentUser\My" -Password $PfxPassword | Out-Null
        $cert = Get-Item -LiteralPath $candidatePath -ErrorAction Stop
        $importedThumbprint = $candidate.Thumbprint
        $removeImported = -not $alreadyPresent
    } else {
        $clean = ($Thumbprint -replace "[^0-9A-Fa-f]", "").ToUpperInvariant()
        if ($clean.Length -lt 40) {
            throw "Thumbprint does not look like a SHA-1 certificate thumbprint."
        }
        $cert = Get-Item -LiteralPath ("Cert:\CurrentUser\My\" + $clean) -ErrorAction Stop
    }

    $hasCodeSigningEku = $false
    foreach ($ext in $cert.Extensions) {
        if ($ext -is [System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]) {
            foreach ($oid in $ext.EnhancedKeyUsages) {
                if ($oid.Value -eq "1.3.6.1.5.5.7.3.3") { $hasCodeSigningEku = $true }
            }
        }
    }
    if (-not $hasCodeSigningEku) {
        throw "The selected certificate does not carry the Code Signing EKU (1.3.6.1.5.5.7.3.3)."
    }
    if (-not $cert.HasPrivateKey) {
        throw "The selected certificate has no private key available to this user."
    }

    Write-Output ("Signer subject: " + $cert.Subject)
    Write-Output ("Signer thumbprint: " + $cert.Thumbprint)
    Write-Output ("Signing: " + $ExePath)
    $result = Set-AuthenticodeSignature -FilePath $ExePath -Certificate $cert `
        -HashAlgorithm SHA256 -TimestampServer $TimestampServer
    Write-Output ("Status: " + $result.Status)
    if ($result.StatusMessage) {
        Write-Output ("Message: " + $result.StatusMessage)
    }
    if ($result.SignerCertificate) {
        Write-Output ("Signer: " + $result.SignerCertificate.Subject)
    }
    if ($result.TimeStamperCertificate) {
        Write-Output ("Timestamp signer: " + $result.TimeStamperCertificate.Subject)
    }
    if ($result.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
        throw ("Signature verification did not return Valid (got " + $result.Status + ").")
    }
    $hash = (Get-FileHash -LiteralPath $ExePath -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Output ("SHA256: " + $hash)
    exit 0
} finally {
    if ($removeImported -and $importedThumbprint) {
        # Remove only a certificate that this run added to CurrentUser\My.
        try {
            Remove-Item -LiteralPath ("Cert:\CurrentUser\My\" + $importedThumbprint) -Force -ErrorAction SilentlyContinue
        } catch {
        }
    }
}
