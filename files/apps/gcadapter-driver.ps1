# Binds Windows' own WinUSB driver to the official GameCube controller adapter (USB 057E:0337), as Zadig does for
# Dolphin: Windows' HID driver can't start it. The package is only an INF that pulls in winusb.inf (no driver binaries)
# and a catalog signed by a certificate made here; its private key is deleted straight after signing, so it can't
# sign anything else. Runs as admin; does nothing when the adapter already uses WinUSB or isn't plugged in.
$ErrorActionPreference = 'Stop'
$hwid = 'USB\VID_057E&PID_0337'
$dev = Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object InstanceId -like "$hwid\*" | Select-Object -First 1
if (-not $dev) { 'adapter not plugged in'; return }
$svc = (Get-PnpDeviceProperty -InstanceId $dev.InstanceId -KeyName DEVPKEY_Device_Service).Data
if ($svc -eq 'WinUSB' -and $dev.Status -eq 'OK') { 'already WinUSB'; return }

$dir = 'C:\ProgramData\GCAdapterDriver\package'
New-Item -ItemType Directory $dir -Force | Out-Null
Remove-Item "$dir\*" -Force -ErrorAction SilentlyContinue
@'
[Version]
Signature   = "$Windows NT$"
Class       = USBDevice
ClassGuid   = {88BAE032-5A81-49f0-BC3D-A4FF138216D6}
Provider    = %Prov%
CatalogFile = gcadapter.cat
DriverVer   = 12/31/2026,1.0.0.0

[Manufacturer]
%Prov% = Devices,NTamd64

[Devices.NTamd64]
%Desc% = Install, USB\VID_057E&PID_0337

[Install.NT]
Include = winusb.inf
Needs   = WINUSB.NT

[Install.NT.Services]
Include = winusb.inf
Needs   = WINUSB.NT.Services

[Install.NT.HW]
AddReg = Dev_AddReg

[Dev_AddReg]
HKR,,DeviceInterfaceGUIDs,0x10000,"{45ce2c31-fb22-4505-91e2-5bb2382dd9b2}"

[Strings]
Prov = "my-console"
Desc = "GameCube Controller Adapter (WinUSB)"
'@ | Set-Content "$dir\gcadapter.inf" -Encoding ASCII

# sign the catalog with a one-off certificate, trusted on this PC only, then throw its private key away
$subject = 'CN=my-console GameCube adapter driver'
foreach ($store in 'My', 'Root', 'TrustedPublisher') { Get-ChildItem "Cert:\LocalMachine\$store" | Where-Object Subject -eq $subject | ForEach-Object { Remove-Item "Cert:\LocalMachine\$store\$($_.Thumbprint)" } }   # an earlier run's
$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $subject -CertStoreLocation Cert:\LocalMachine\My -KeyExportPolicy NonExportable -NotAfter (Get-Date).AddYears(30)
$pub = "$dir\signer.cer"; Export-Certificate -Cert $cert -FilePath $pub | Out-Null
foreach ($store in 'Root', 'TrustedPublisher') { Import-Certificate -FilePath $pub -CertStoreLocation "Cert:\LocalMachine\$store" | Out-Null }
New-FileCatalog -Path "$dir\gcadapter.inf" -CatalogFilePath "$dir\gcadapter.cat" -CatalogVersion 2.0 | Out-Null
$sig = Set-AuthenticodeSignature "$dir\gcadapter.cat" -Certificate $cert -HashAlgorithm SHA256
Remove-Item "Cert:\LocalMachine\My\$($cert.Thumbprint)" -DeleteKey
if ($sig.Status -ne 'Valid') { throw "catalog signature: $($sig.Status) $($sig.StatusMessage)" }

# install it for this hardware ID even though Windows ranks its own HID driver higher (that one fails to start)
Add-Type -Namespace GC -Name NewDev -MemberDefinition '[DllImport("newdev.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool UpdateDriverForPlugAndPlayDevices(System.IntPtr hwnd, string hwid, string inf, uint flags, out bool reboot);'
$reboot = $false
if (-not [GC.NewDev]::UpdateDriverForPlugAndPlayDevices([IntPtr]::Zero, $hwid, "$dir\gcadapter.inf", 1, [ref]$reboot)) {   # 1 = INSTALLFLAG_FORCE
    throw "driver install failed: error $([Runtime.InteropServices.Marshal]::GetLastWin32Error())"
}
$dev = Get-PnpDevice -InstanceId $dev.InstanceId
"installed: $($dev.Status), service $((Get-PnpDeviceProperty -InstanceId $dev.InstanceId -KeyName DEVPKEY_Device_Service).Data)$(if ($reboot) { ', restart needed' })"
