; Extra NSIS steps for the Mirana installer (wired up via "nsis.include" in package.json).

; On a real uninstall (not the uninstall step of an auto-update), remove Mirana from the
; Windows full screen experience home apps, otherwise Windows would keep a registration
; pointing at a deleted folder. During updates the app re-registers itself on next launch.
!macro customUnInstall
  ${ifNot} ${isUpdated}
    nsExec::Exec 'powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "Get-AppxPackage -Name Mirana.Launcher | Remove-AppxPackage"'
  ${endIf}
!macroend
