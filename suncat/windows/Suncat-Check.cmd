@echo off
setlocal
title Suncat - Before you leave
echo.
echo   SUNCAT   /   Host check
echo   No installation. No upload. No changes to your power plan or firewall.
echo.
set "PS=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
"%PS%" -NoLogo -NoProfile -Command "$ErrorActionPreference='SilentlyContinue'; $os=Get-CimInstance Win32_OperatingSystem; Write-Host 'Windows build:' $os.BuildNumber; Get-CimInstance Win32_VideoController | ForEach-Object {Write-Host 'Display:' $_.Name $_.DriverVersion}; $net=Get-NetAdapter -Physical | Where-Object Status -eq Up; foreach ($n in $net) { $p=Get-NetAdapterPowerManagement -Name $n.Name; Write-Host 'Network:' $n.MediaType $n.LinkSpeed ' / Wake on magic packet:' $p.WakeOnMagicPacket }; $ts=Join-Path $env:ProgramFiles 'Tailscale\tailscale.exe'; if (Test-Path $ts) { $s=(& $ts status --json 2>$null | ConvertFrom-Json); Write-Host 'Tailscale:' $s.BackendState ' / Online:' $s.Self.Online } else {Write-Host 'Tailscale: app not found at default path'}; $owners=Get-NetTCPConnection -LocalPort 47989 -State Listen; if ($owners) { foreach ($o in $owners) { Write-Host 'Moonlight host on default port:' (Get-Process -Id $o.OwningProcess).Name } } else {Write-Host 'Moonlight host: no listener on default port'}; Write-Host 'Windows reports these devices armed for wake:'; powercfg.exe /devicequery wake_armed"
echo.
echo   Keep Apollo running. Test Moonlight over a hotspot with Tailscale on.
echo   A wake setting here cannot prove your PC will wake from sleep.
echo.
echo   Optional: keep this PC awake until you close this window or press Enter.
echo   This does not prevent manual sleep, restarts or Windows updates.
choice /C YN /N /M "  Keep awake now? [Y/N] "
if errorlevel 2 exit /b
"%PS%" -NoLogo -NoProfile -Command "$ErrorActionPreference='Stop'; try { $api=Add-Type -Namespace Suncat -Name Awake -MemberDefinition '[System.Runtime.InteropServices.DllImport(\"kernel32.dll\")] public static extern uint SetThreadExecutionState(uint flags);' -PassThru; if ($api::SetThreadExecutionState([uint32]2147483649) -eq 0) {throw 'Windows rejected the request.'}; Write-Host '  Keeping this PC awake. You can lock it with Win+L.' -ForegroundColor Green; [void](Read-Host '  Press Enter to restore normal sleep'); [void]$api::SetThreadExecutionState([uint32]2147483648) } catch {Write-Host '  Could not keep awake. Use Windows Power settings instead.' -ForegroundColor Yellow; [void](Read-Host '  Press Enter to close'); exit 1}"
endlocal
