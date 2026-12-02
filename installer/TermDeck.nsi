; TermDeck installer (NSIS 3). Build: makensis -DVERSION=0.5.0 -DEXE=path\to\TermDeck.exe TermDeck.nsi
Unicode true
ManifestDPIAware true
SetCompressor /SOLID lzma

!ifndef VERSION
  !define VERSION "0.5.0"
!endif
!ifndef EXE
  !define EXE "..\app\TermDeck.exe"
!endif

!define APP "TermDeck"
!define PUBLISHER "TermDeck"
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\TermDeck"

Name "${APP} ${VERSION}"
OutFile "TermDeck-Setup-${VERSION}.exe"
InstallDir "$PROGRAMFILES64\${APP}"
InstallDirRegKey HKLM "${UNINST_KEY}" "InstallLocation"
RequestExecutionLevel admin
BrandingText "${APP} ${VERSION}"

VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "FileDescription" "${APP} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "${PUBLISHER}"

!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"

!define MUI_ICON "TermDeck.ico"
!define MUI_UNICON "TermDeck.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TEXT "This installs ${APP} ${VERSION}, an SSH, SFTP, Remote Desktop and TeamViewer client, into Program Files.$\r$\n$\r$\nYour connections, keys and settings are kept in your user profile and are not changed by installing or updating.$\r$\n$\r$\nIf ${APP} is running, it will be closed."
!define MUI_FINISHPAGE_RUN "$INSTDIR\TermDeck.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Start ${APP}"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!define MUI_FINISHPAGE_RUN_FUNCTION RunAsUser

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "${APP} needs 64-bit Windows."
    Abort
  ${EndIf}
  SetRegView 64
FunctionEnd

Function un.onInit
  SetRegView 64
FunctionEnd

; Start the app without admin rights (the installer itself runs elevated).
Function RunAsUser
  Exec '"$WINDIR\explorer.exe" "$INSTDIR\TermDeck.exe"'
FunctionEnd

!macro CloseApp
  nsExec::Exec 'taskkill /IM TermDeck.exe /F'
  Pop $0
  Sleep 800
!macroend

Section "${APP} (required)" SecMain
  SectionIn RO
  !insertmacro CloseApp

  SetOutPath "$INSTDIR"
  File "/oname=TermDeck.exe" "${EXE}"
  File "TermDeck.ico"
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  ; Start menu shortcut for all users
  SetShellVarContext all
  CreateShortcut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\TermDeck.exe" "" "$INSTDIR\TermDeck.exe" 0 SW_SHOWNORMAL "" "SSH, SFTP, Remote Desktop and TeamViewer client"

  ; Apps & features entry
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayName" "${APP}"
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${UNINST_KEY}" "Publisher" "${PUBLISHER}"
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayIcon" "$INSTDIR\TermDeck.exe,0"
  WriteRegStr HKLM "${UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINST_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKLM "${UNINST_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKLM "${UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINST_KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  WriteRegDWORD HKLM "${UNINST_KEY}" "EstimatedSize" $0

  ; Remove the older per-user copy from install.ps1, if there is one.
  SetShellVarContext current
  ${If} ${FileExists} "$LOCALAPPDATA\Programs\TermDeck\TermDeck.exe"
    Delete "$LOCALAPPDATA\Programs\TermDeck\TermDeck.exe"
    RMDir "$LOCALAPPDATA\Programs\TermDeck"
    Delete "$SMPROGRAMS\TermDeck.lnk"
    Delete "$DESKTOP\TermDeck.lnk"
  ${EndIf}

  ; The terminal needs the Microsoft Edge WebView2 Runtime (built into Windows 11).
  ReadRegStr $0 HKLM "SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
  ${If} $0 == ""
    ReadRegStr $0 HKCU "Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
  ${EndIf}
  ${If} $0 == ""
  ${OrIf} $0 == "0.0.0.0"
    MessageBox MB_YESNO|MB_ICONINFORMATION "SSH terminals need the Microsoft Edge WebView2 Runtime, which wasn't found.$\r$\n$\r$\nOpen the download page now?" IDNO +2
    ExecShell "open" "https://developer.microsoft.com/microsoft-edge/webview2/"
  ${EndIf}
SectionEnd

Section "Desktop shortcut" SecDesktop
  SetShellVarContext all
  CreateShortcut "$DESKTOP\${APP}.lnk" "$INSTDIR\TermDeck.exe" "" "$INSTDIR\TermDeck.exe" 0
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} "The app, a Start menu shortcut and an entry in Apps & features."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "A shortcut on the desktop."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
  !insertmacro CloseApp
  SetShellVarContext all
  Delete "$SMPROGRAMS\${APP}.lnk"
  Delete "$DESKTOP\${APP}.lnk"
  Delete "$INSTDIR\TermDeck.exe"
  Delete "$INSTDIR\TermDeck.ico"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKLM "${UNINST_KEY}"

  SetShellVarContext current
  IfSilent done
  MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Also delete your connections, saved credentials, keys, settings and logs?$\r$\n$\r$\nChoose No to keep them for a later install." IDNO done
    RMDir /r "$APPDATA\TermDeck"
    RMDir /r "$LOCALAPPDATA\TermDeck"
  done:
SectionEnd
