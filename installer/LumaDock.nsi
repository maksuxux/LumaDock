; Luma Dock — offline, per-user installation. Compile with NSIS 3.11.
Target amd64-unicode
Unicode true
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
SetDatablockOptimize on
SetOverwrite on
AllowSkipFiles off
CRCCheck force
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "Sections.nsh"
!define VERSION "1.2.1"
!define GUID "4beb4483-83ae-4732-89bc-2668eebc10ab"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\LumaDock.${GUID}"
!define RUN "Software\Microsoft\Windows\CurrentVersion\Run"
!define DEST "$LOCALAPPDATA\Programs\LumaDock"
!define APP "$INSTDIR\LumaDock.exe"
!define REMOVE "$INSTDIR\Uninstall-LumaDock.exe"
!define README "$INSTDIR\README.txt"
!define MENU "$SMPROGRAMS\Luma Dock.lnk"
!define DESKTOP "$DESKTOP\Luma Dock.lnk"
Name "Luma Dock"
OutFile "..\out\LumaDock-${VERSION}-Setup-x64.exe"
InstallDir "${DEST}"
BrandingText "Luma Dock   ${VERSION}   •   x64"
VIProductVersion "1.2.1.0"
VIAddVersionKey /LANG=1049 "ProductName" "Luma Dock"
VIAddVersionKey /LANG=1049 "FileDescription" "Установка Luma Dock"
VIAddVersionKey /LANG=1049 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1049 "FileVersion" "${VERSION}.0"
VIAddVersionKey /LANG=1049 "LegalCopyright" "Luma Dock"
!define MUI_ICON "..\src\LumaDock.ico"
!define MUI_UNICON "..\src\LumaDock.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Установка Luma Dock ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "Панель быстрого доступа для Windows x64.$\r$\n$\r$\nПрограмма установится только для вашей учётной записи в папку$\r$\n${DEST}$\r$\n$\r$\nСуществующие настройки и заметки сохранятся. Чтобы перенести автозапуск, оставьте портативную версию на месте до конца установки."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "${APP}"
!define MUI_FINISHPAGE_RUN_TEXT "Запустить Luma Dock"
!define MUI_FINISHPAGE_SHOWREADME "${README}"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Открыть инструкцию"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!insertmacro MUI_PAGE_FINISH
!define MUI_UNCONFIRMPAGE_TEXT_TOP "Удалить установленную версию Luma Dock и её ярлыки? Настройки и заметки останутся на компьютере."
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH
!insertmacro MUI_LANGUAGE "Russian"

Var DockGate
Var ProbePath
Var Stamp
Var FolderOwned

!macro SetupEnvironment
  SetShellVarContext current
  SetRegView 64
  StrCpy $INSTDIR "${DEST}"
!macroend

; The app owns this named mutex until it exits. Hold it only during file changes.
!macro TakeGate
retry_gate:
  System::Call 'kernel32::CreateMutexW(p 0, i 1, w "Local\LumaDock.${GUID}") p.r0 ?e'
  Pop $1
  ${If} $0 == 0
  ${OrIf} $1 == 183
    ${If} $0 != 0
      System::Call 'kernel32::CloseHandle(p r0)'
    ${EndIf}
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Закройте Luma Dock через меню значка в трее → «Выйти из Luma Dock». Если запущен другой установщик, дождитесь его завершения. Затем нажмите «Повторить»." /SD IDCANCEL IDRETRY retry_gate
    SetErrorLevel 2
    Abort
  ${EndIf}
  StrCpy $DockGate $0
!macroend
!macro ReleaseGate
  System::Call 'kernel32::ReleaseMutex(p $DockGate)'
  System::Call 'kernel32::CloseHandle(p $DockGate)'
!macroend

; Identify files created by this installation by volume, file ID, creation
; and modification time and size. Refuse aliases, reparse points and folders.
!macro FileIdentity Prefix
Function ${Prefix}Identity
  StrCpy $Stamp ""
  StrCpy $0 "$ProbePath"
  System::Call 'kernel32::CreateFileW(w r0, i 0, i 7, p 0, i 3, i 0x00200000, p 0) p.R0'
  StrCmp $R0 -1 done
  System::Alloc 52
  Pop $R1
  StrCmp $R1 0 close
  System::Call 'kernel32::GetFileInformationByHandle(p R0, p R1) i.R2'
  ${If} $R2 != 0
    System::Call '*$R1(i .r0, i .r1, i .r2, i, i, i .r3, i .r4, i .r5, i .R3, i .r6, i .r7, i .r8, i .r9)'
    IntOp $0 $0 & 0x410
    ${If} $0 == 0
    ${AndIf} $7 == 1
      StrCpy $Stamp "$5/$8/$9/$1/$2/$3/$4/$R3/$6"
    ${EndIf}
  ${EndIf}
  System::Free $R1
close:
  System::Call 'kernel32::CloseHandle(p R0)'
done:
FunctionEnd
!macroend
!insertmacro FileIdentity ""
!insertmacro FileIdentity "un."

!macro CheckPath Path Value
  ${If} ${FileExists} "${Path}"
    StrCpy $ProbePath "${Path}"
    Call Identity
    ReadRegStr $0 HKCU "${ARP}" "${Value}"
    ${If} $Stamp == ""
    ${OrIf} $Stamp != $0
      MessageBox MB_OK|MB_ICONSTOP "Установка остановлена. Этот файл уже существует и не принадлежит установщику либо был изменён.$\r$\n$\r$\n${Path}$\r$\n$\r$\nСохраните его в другом месте и повторите установку." /SD IDOK
      SetErrorLevel 3
      Abort
    ${EndIf}
  ${EndIf}
!macroend
!macro Mark Path Value
  StrCpy $ProbePath "${Path}"
  Call Identity
  ${If} $Stamp == ""
    Abort "Не удалось проверить файл ${Path}"
  ${EndIf}
  ClearErrors
  WriteRegStr HKCU "${ARP}" "${Value}" "$Stamp"
  IfErrors 0 +2
    Abort "Не удалось сохранить сведения об установке."
!macroend
!macro RemoveOwned Prefix Path Value
  StrCpy $ProbePath "${Path}"
  Call ${Prefix}Identity
  ReadRegStr $0 HKCU "${ARP}" "${Value}"
  ${If} $Stamp != ""
  ${AndIf} $Stamp == $0
    ClearErrors
    Delete "${Path}"
    IfErrors 0 +2
      Abort "Не удалось удалить ${Path}. Закройте программу и повторите попытку."
  ${EndIf}
!macroend
!macro RejectRedirect Dir
  StrCpy $0 "${Dir}"
  System::Call 'kernel32::GetFileAttributesW(w r0) i.r0'
  ${If} $0 != -1
    IntOp $0 $0 & 0x400
    ${If} $0 != 0
      Abort "Папка ${Dir} перенаправлена. Изменения отменены."
    ${EndIf}
  ${EndIf}
!macroend

; The portable build writes one quoted absolute path, with no arguments.
; Accept a renamed file only after checking BOTH identifiers in its VERSIONINFO.
; Never execute the file or a registry command during this check.
Function MigrateStartup
  ReadRegStr $0 HKCU "${RUN}" "LumaDock"
  StrCmp $0 '"${APP}"' done
  StrCpy $1 $0 1
  StrCmp $1 '"' 0 done
  StrCpy $1 $0 1 -1
  StrCmp $1 '"' 0 done
  StrCpy $1 $0 "" 1
  StrCpy $1 $1 -1
  StrCpy $2 $1 2 1
  StrCmp $2 ":\" 0 done
  StrCpy $2 $1 4 -4
  StrCmp $2 ".exe" 0 done
  StrCpy $2 $1 3
  System::Call 'kernel32::GetDriveTypeW(w r2) i.r3'
  StrCmp $3 3 local
  StrCmp $3 2 0 done
local:
  System::Call 'version::GetFileVersionInfoSizeW(w r1, p 0) i.r2'
  ${If} $2 <= 0
  ${OrIf} $2 > 1048576
    Return
  ${EndIf}
  System::Alloc $2
  Pop $3
  StrCmp $3 0 done
  System::Call 'version::GetFileVersionInfoW(w r1, i 0, i r2, p r3) i.r6'
  StrCmp $6 0 free
  System::Call 'version::VerQueryValueW(p r3, w "\StringFileInfo\040904b0\ProductName", *p .r4, *i .r5) i.r6'
  StrCmp $6 0 free
  System::Call 'kernel32::lstrcmpiW(p r4, w "Luma Dock") i.r6'
  StrCmp $6 0 0 free
  System::Call 'version::VerQueryValueW(p r3, w "\StringFileInfo\040904b0\OriginalFilename", *p .r4, *i .r5) i.r6'
  StrCmp $6 0 free
  System::Call 'kernel32::lstrcmpiW(p r4, w "LumaDock.exe") i.r6'
  StrCmp $6 0 0 free
  ReadRegStr $7 HKCU "${RUN}" "LumaDock"
  StrCmp $7 $0 0 free
  WriteRegStr HKCU "${RUN}" "LumaDock" '"${APP}"'
free:
  System::Free $3
done:
FunctionEnd

Section "Luma Dock и ярлык в меню «Пуск»" Main
  SectionIn RO
  !insertmacro SetupEnvironment
  !insertmacro TakeGate
  !insertmacro RejectRedirect "$LOCALAPPDATA\Programs"
  !insertmacro RejectRedirect "$INSTDIR"
  !insertmacro CheckPath "${APP}" "AppFile"
  !insertmacro CheckPath "${README}" "ReadmeFile"
  !insertmacro CheckPath "${REMOVE}" "UninstallFile"
  !insertmacro CheckPath "${MENU}" "MenuLink"
  ${If} ${SectionIsSelected} 1
    !insertmacro CheckPath "${DESKTOP}" "DesktopLink"
  ${EndIf}
  ReadRegDWORD $FolderOwned HKCU "${ARP}" "CreatedFolder"
  StrCpy $0 "$INSTDIR"
  System::Call 'kernel32::GetFileAttributesW(w r0) i.r0'
  ${If} $0 == -1
    StrCpy $FolderOwned 1
  ${EndIf}
  SetOutPath "$INSTDIR"
  WriteRegDWORD HKCU "${ARP}" "CreatedFolder" $FolderOwned
  File "..\out\LumaDock.exe"
  !insertmacro Mark "${APP}" "AppFile"
  File "..\out\README.txt"
  !insertmacro Mark "${README}" "ReadmeFile"
  ClearErrors
  WriteUninstaller "${REMOVE}"
  IfErrors 0 +2
    Abort "Не удалось создать программу удаления."
  !insertmacro Mark "${REMOVE}" "UninstallFile"
  ClearErrors
  CreateShortcut "${MENU}" "${APP}"
  IfErrors 0 +2
    Abort "Не удалось создать ярлык в меню «Пуск»."
  !insertmacro Mark "${MENU}" "MenuLink"
  WriteRegStr HKCU "${ARP}" "DisplayName" "Luma Dock"
  WriteRegStr HKCU "${ARP}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${ARP}" "DisplayIcon" '"${APP}",0'
  WriteRegStr HKCU "${ARP}" "UninstallString" '"${REMOVE}"'
  WriteRegStr HKCU "${ARP}" "QuietUninstallString" '"${REMOVE}" /S'
  WriteRegDWORD HKCU "${ARP}" "NoModify" 1
  WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
  IfErrors 0 +2
    Abort "Не удалось зарегистрировать программу в Windows."
  Call MigrateStartup
SectionEnd

Section /o "Ярлык на рабочем столе" DesktopOption
  ClearErrors
  CreateShortcut "${DESKTOP}" "${APP}"
  IfErrors 0 +2
    Abort "Не удалось создать ярлык на рабочем столе."
  !insertmacro Mark "${DESKTOP}" "DesktopLink"
SectionEnd
Section -Finish
  ${IfNot} ${SectionIsSelected} ${DesktopOption}
    !insertmacro RemoveOwned "" "${DESKTOP}" "DesktopLink"
    DeleteRegValue HKCU "${ARP}" "DesktopLink"
  ${EndIf}
  !insertmacro ReleaseGate
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${Main} "Панель, инструкция и ярлык в меню «Пуск». Установка без прав администратора."
  !insertmacro MUI_DESCRIPTION_TEXT ${DesktopOption} "Открывайте Luma Dock с рабочего стола."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Function .onInit
  !insertmacro SetupEnvironment
  ReadRegStr $0 HKCU "${ARP}" "DesktopLink"
  ${If} $0 != ""
    !insertmacro SelectSection ${DesktopOption}
  ${EndIf}
FunctionEnd
Function un.onInit
  !insertmacro SetupEnvironment
FunctionEnd

Section "Uninstall"
  !insertmacro SetupEnvironment
  !insertmacro TakeGate
  !insertmacro RejectRedirect "$LOCALAPPDATA\Programs"
  !insertmacro RejectRedirect "$INSTDIR"
  ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
  ${If} $0 != "$INSTDIR"
    Abort "Не найдена установленная копия Luma Dock для текущего пользователя."
  ${EndIf}
  SetOutPath "$TEMP"
  !insertmacro RemoveOwned "un." "${APP}" "AppFile"
  ReadRegStr $0 HKCU "${RUN}" "LumaDock"
  ${If} $0 == '"${APP}"'
    ${IfNot} ${FileExists} "${APP}"
      DeleteRegValue HKCU "${RUN}" "LumaDock"
    ${EndIf}
  ${EndIf}
  !insertmacro RemoveOwned "un." "${MENU}" "MenuLink"
  !insertmacro RemoveOwned "un." "${DESKTOP}" "DesktopLink"
  !insertmacro RemoveOwned "un." "${README}" "ReadmeFile"
  !insertmacro RemoveOwned "un." "${REMOVE}" "UninstallFile"
  ReadRegDWORD $FolderOwned HKCU "${ARP}" "CreatedFolder"
  DeleteRegKey HKCU "${ARP}"
  ${If} $FolderOwned == 1
    RMDir "$INSTDIR"
  ${EndIf}
  !insertmacro ReleaseGate
SectionEnd
