# Creates the ECDSA P-256 key that signs releases for the in-app update (see src/Optimizer.Core/Updates/UpdateSignature.cs).
#
#   pwsh scripts/new-update-key.ps1 [-PrivateKeyFile <path>]
#   pwsh scripts/new-update-key.ps1 -Backup -PrivateKeyFile E:\tunero-update-backup-key.pem
#   pwsh scripts/new-update-key.ps1 -PromoteBackup -PrivateKeyFile E:\tunero-update-backup-key-2.pem
#
# -Backup creates the offline backup key instead: its public half goes to update-key-backup.pem (commit it; every
# version then accepts releases signed with either key), its private half only to the path you give, for example a USB
# stick you keep somewhere safe. It is never used while the release key works, never stored as a secret and never
# copied to this PC: write it straight to the offline place.
#
# If the release key is ever lost or leaked, the backup key takes its place BEFORE the next release (a release that still
# carries the old update-key.pem keeps trusting a leaked key):
#   1. Run with -PromoteBackup: update-key-backup.pem becomes update-key.pem, and a new backup key is created like with
#      -Backup, its private half at the new path you give. The old backup key's private half stays where it is.
#   2. Commit both .pem files, and replace both pinned copies in the Scoop bucket (keys/tunero-update-key.pem and
#      keys/tunero-update-key-backup.pem).
#   3. Store the OLD backup key's private half as UPDATE_SIGNING_KEY (below), then release. Installed copies accept that
#      release because they already carry the key as their backup key.
# -Backup never replaces an existing backup key, which may be the key in use: only -ReplaceUnusedBackup says that its
# private half was never stored as UPDATE_SIGNING_KEY.
#
# Writes the public key to src/Optimizer.Core/Updates/update-key.pem (commit it) and the private key to a file
# outside the repository (default: %USERPROFILE%\.pcoptimizer\update-signing-key.pem). Then store the private key as
# a secret of the "release" environment (Settings > Environments > release: deployment tags v*.*.*, required reviewer),
# not as a repository secret, and keep an offline copy:
#
#   gh secret set UPDATE_SIGNING_KEY --env release < "$env:USERPROFILE\.pcoptimizer\update-signing-key.pem"
#
# A new key makes releases signed with the old key fail the check in versions that carry the new public key, and
# versions with the old public key reject releases signed with the new one: create a new release key this way (-Force)
# only when the release key and the backup key are both lost or leaked, and then tell users to download the next version
# by hand.
param(
    [string]$PrivateKeyFile = (Join-Path $env:USERPROFILE ".pcoptimizer\update-signing-key.pem"),
    [switch]$Backup,
    [switch]$PromoteBackup,
    [switch]$ReplaceUnusedBackup,
    [switch]$Force
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$keys = Join-Path $repo "src\Optimizer.Core\Updates"
$releaseFile = Join-Path $keys "update-key.pem"
$backupFile = Join-Path $keys "update-key-backup.pem"
if ($PromoteBackup) {
    if (-not (Test-Path $backupFile)) { throw "$backupFile is missing: there is no backup key to promote." }
    $Backup = $true
}
$publicFile = if ($Backup) { $backupFile } else { $releaseFile }
if ($Backup -and -not $PSBoundParameters.ContainsKey('PrivateKeyFile')) {
    throw "Give -PrivateKeyFile on the offline drive (for example E:\tunero-update-backup-key.pem): the backup key must not stay on this PC."
}

# The old backup key's private half is about to sign releases: a promotion never writes over a private key.
if ($PromoteBackup -and (Test-Path $PrivateKeyFile)) { throw "$PrivateKeyFile exists. Give a new path: the old backup key's private half is the release key now." }
if ((Test-Path $PrivateKeyFile) -and -not $Force) { throw "$PrivateKeyFile exists. Use -Force to replace the key." }
# Another -PrivateKeyFile would otherwise replace the committed public key silently, and installed versions would then
# reject every release signed with the old key.
if ($Backup -and -not $PromoteBackup -and (Test-Path $publicFile) -and -not $ReplaceUnusedBackup) {
    throw "$publicFile exists. If the release key is lost or leaked, use -PromoteBackup. Use -ReplaceUnusedBackup only when the backup key was never stored as UPDATE_SIGNING_KEY."
}
if (-not $Backup -and (Test-Path $publicFile) -and -not $Force) { throw "$publicFile exists. Use -Force to replace the app's update key." }
$ecdsa = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve+NamedCurves]::nistP256)
try {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $PrivateKeyFile) | Out-Null
    Set-Content -Path $PrivateKeyFile -Value $ecdsa.ExportPkcs8PrivateKeyPem() -Encoding ascii -NoNewline
    # Only the current user may read the private key (a USB stick with FAT32 or exFAT has no permissions to set).
    try {
        $acl = Get-Acl $PrivateKeyFile
        $acl.SetAccessRuleProtection($true, $false)
        $acl.Access | ForEach-Object { [void]$acl.RemoveAccessRule($_) }
        $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().User
        $acl.AddAccessRule([System.Security.AccessControl.FileSystemAccessRule]::new($me, "FullControl", "Allow"))
        Set-Acl $PrivateKeyFile $acl
    } catch {
        Write-Warning "Permissions not set on $PrivateKeyFile ($($_.Exception.Message)); keep the drive itself safe."
    }
    # Only now that the new private key is written: a failed run leaves both public keys as they were.
    if ($PromoteBackup) { Copy-Item $backupFile $releaseFile -Force }
    Set-Content -Path $publicFile -Value $ecdsa.ExportSubjectPublicKeyInfoPem() -Encoding ascii -NoNewline
} finally {
    $ecdsa.Dispose()
}
if ($PromoteBackup) { "Release key: $releaseFile now holds the former backup key (commit it and store that key's private half as UPDATE_SIGNING_KEY)" }
"Public key:  $publicFile (commit it)"
if ($Backup) {
    "Private key: $PrivateKeyFile (the offline backup key: keep it only there, never as a secret, never on this PC, never commit it)"
} else {
    "Private key: $PrivateKeyFile (store it as the UPDATE_SIGNING_KEY secret, keep an offline copy, never commit it)"
}
