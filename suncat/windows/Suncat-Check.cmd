@echo off
setlocal
title Suncat - PC check
echo.
echo   SUNCAT   /   Before you leave
echo.
echo   This read-only check runs on the gaming PC. No export or upload.
echo   It does not install a driver or change sleep and firewall settings.
echo.
set "PS=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
"%PS%" -NoLogo -NoProfile -NonInteractive -Command "$ErrorActionPreference='SilentlyContinue'; $os=Get-CimInstance Win32_OperatingSystem; Write-Host '  Windows build         ' $os.BuildNumber; foreach ($gpu in @(Get-CimInstance Win32_VideoController)) { Write-Host '  Graphics              ' $gpu.Name $gpu.DriverVersion; if ($gpu.CurrentHorizontalResolution) { Write-Host '  Current display       ' $gpu.CurrentHorizontalResolution 'x' $gpu.CurrentVerticalResolution 'at' $gpu.CurrentRefreshRate 'Hz' } }; $dev=@(Get-CimInstance Win32_PnPEntity | Where-Object { $_.ConfigManagerErrorCode -eq 0 }); if ($dev.PNPDeviceID -match 'SUDOVDA') {Write-Host '  Headless driver        SudoVDA detected. Check compatibility in Suncat.'} else {Write-Host '  Headless driver        SudoVDA not reported. Use an active display.'}; if ($dev.PNPDeviceID -match 'VIGEMBUS|VIRTUALHID') {Write-Host '  Controller driver      Detected. Test a real gamepad in Moonlight.'} else {Write-Host '  Controller driver      Not confirmed. Check Suncat Settings.'}; $armed=@(& ($env:SystemRoot+'\System32\powercfg.exe') /devicequery wake_armed); $net=@(Get-NetAdapter -Physical | Where-Object Status -eq Up); if (!$net.Count) {Write-Host '  Network                No active physical adapter reported.'}; foreach ($n in $net) { $p=Get-NetAdapterPowerManagement -Name $n.Name; $profile=Get-NetConnectionProfile -InterfaceIndex $n.ifIndex; Write-Host '  Network               ' $n.MediaType $n.LinkSpeed $profile.NetworkCategory; Write-Host '  Wake on magic packet  ' $p.WakeOnMagicPacket; Write-Host '  In Windows wake list  ' ($armed -contains $n.InterfaceDescription) }; $t=@(Get-NetIPInterface -InterfaceAlias 'Tailscale' -AddressFamily IPv4 -ConnectionState Connected); $w=@(Get-NetAdapter | Where-Object { $_.Status -eq 'Up' -and $_.InterfaceDescription -cmatch '\AWireGuard Tunnel(?: #[0-9]+)?\z' }); Write-Host '  Tailscale adapter up  ' ($t.Count -gt 0); Write-Host '  WireGuard tunnels up  ' $w.Count; $listeners=@(Get-NetTCPConnection -State Listen); foreach ($port in 48189,48190,47989) { $owners=@($listeners | Where-Object LocalPort -eq $port); $label=if ($port -eq 47989) {'Default host'} elseif ($port -eq 48189) {'Suncat host'} else {'Suncat setup'}; if ($owners.Count) { foreach ($o in $owners) { Write-Host ' ' $label $port '  ' (Get-Process -Id $o.OwningProcess).Name } } else {Write-Host ' ' $label $port '   No listener reported.'} }"
echo.
echo   A driver or listener alone cannot prove a stream works.
echo   Pair in Moonlight. Test video, sound and controls on your LAN.
echo   Test again through your VPN on another network. Do not forward ports.
echo   Start Suncat before sleep. Test wake and reconnect before traveling.
echo   A restart may require signing in locally.
echo.
pause
endlocal
