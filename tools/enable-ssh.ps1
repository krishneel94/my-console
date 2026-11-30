# Optional: manage the PC over SSH from another computer. Run once in an admin PowerShell:
#   powershell -ExecutionPolicy Bypass -File tools\enable-ssh.ps1 -PublicKey (Get-Content id_ed25519.pub) [-SshUser admin]
# - turns on the built-in OpenSSH server (Private/Domain networks only)
# - creates a dedicated local admin account for SSH (key login only; its password is random and never shown)
# - authorizes your SSH public key for admin accounts
param([Parameter(Mandatory)][string]$PublicKey, [string]$SshUser = 'sshadmin')
$ErrorActionPreference = 'Stop'
$key = $PublicKey.Trim()

if ((Get-WindowsCapability -Online -Name 'OpenSSH.Server*').State -ne 'Installed') {
    Add-WindowsCapability -Online -Name 'OpenSSH.Server~~~~0.0.1.0' | Out-Null
}
Set-Service sshd -StartupType Automatic
Start-Service sshd

if (-not (Get-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -DisplayName 'OpenSSH Server (sshd)' -Enabled True `
        -Direction Inbound -Protocol TCP -Action Allow -LocalPort 22 -Profile Private, Domain | Out-Null
}

# Dedicated SSH admin. Nobody needs its password: SSH uses the key below.
if (-not (Get-LocalUser -Name $SshUser -ErrorAction SilentlyContinue)) {
    $bytes = New-Object byte[] 24; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $pw = ConvertTo-SecureString ([Convert]::ToBase64String($bytes) + 'aA1!') -AsPlainText -Force
    New-LocalUser -Name $SshUser -Password $pw -PasswordNeverExpires -AccountNeverExpires -Description 'SSH admin (key login only)' | Out-Null
    Write-Host "Created local admin '$SshUser' for SSH."
}
$admins = (Get-LocalGroupMember -SID 'S-1-5-32-544').Name
if (-not ($admins -match "\\$([regex]::Escape($SshUser))$")) { Add-LocalGroupMember -SID 'S-1-5-32-544' -Member $SshUser }
# keep the SSH account off the sign-in screen
$hide = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList'
$null = New-Item $hide -Force; Set-ItemProperty $hide -Name $SshUser -Value 0 -Type DWord

$f = "$env:ProgramData\ssh\administrators_authorized_keys"
if (-not (Test-Path $f) -or -not (Select-String -Path $f -SimpleMatch $key -Quiet)) {
    Add-Content -Path $f -Value $key -Encoding ascii
}
icacls $f /inheritance:r /grant 'Administrators:F' /grant 'SYSTEM:F' | Out-Null

$ip = Get-NetIPAddress -AddressFamily IPv4 |
      Where-Object { $_.InterfaceAlias -notmatch 'Loopback|vEthernet|WSL' -and $_.PrefixOrigin -ne 'WellKnown' } |
      Select-Object -First 1 -ExpandProperty IPAddress
$net = (Get-NetConnectionProfile | Select-Object -First 1).NetworkCategory
Write-Host "`nSSH is ready on $ip (network profile: $net)."
if ($net -eq 'Public') { Write-Host "Network is set to Public - switch it to Private or SSH will be blocked by the firewall." -ForegroundColor Yellow }
Write-Host "Connect with:  ssh $SshUser@$ip"
