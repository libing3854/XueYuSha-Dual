# Read-only console inventory. Never print instance suffixes, serial numbers or input data.
$ErrorActionPreference = 'Stop'
$os = Get-CimInstance Win32_OperatingSystem
$release = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
[PSCustomObject]@{System=$os.Caption; Version=$release.DisplayVersion; Build="$($os.BuildNumber).$($release.UBR)"; Arch=$os.OSArchitecture} | Format-List
Get-CimInstance Win32_PnPSignedDriver | Where-Object {
    $_.DeviceClass -in 'MOUSE','MONITOR' -or $_.DeviceName -match 'HUION|LIGHTSPEED|G HUB' -or
    $_.DeviceID -match 'VID_256C' -and $_.DeviceName -match 'pen|Composite'
} | Select-Object DeviceName,@{N='ID';E={($_.DeviceID -split '\\' | Select-Object -First 2) -join '\'}},DriverProviderName,DriverVersion |
    Sort-Object ID -Unique | Format-Table -AutoSize | Out-String -Width 200
Get-CimInstance -Namespace root\wmi WmiMonitorID | ForEach-Object {
    if ($_.UserFriendlyName) { [Text.Encoding]::ASCII.GetString($_.UserFriendlyName).Trim([char]0) }
}
Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*','HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*','HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
    Where-Object DisplayName -Match 'Huion|Krita|G HUB|Wacom|MouseMux' | Select-Object DisplayName,DisplayVersion | Format-Table
if (Test-Path "$env:windir\System32\wintab32.dll") { (Get-Item "$env:windir\System32\wintab32.dll").VersionInfo.FileVersion }
