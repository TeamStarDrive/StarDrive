;!include FileFunc.nsh

; This script is intended to be run with WorkingDir=C:\Projects\BlackBox
; Written by RedFox

;--------------------------------
; Project related helper defines
!define PRODUCT_PUBLISHER   "Mod by The BlackBox Team"
!define LAUNCHER            "StarDrive.exe"
; Saturn records its install under its own key, apart from Jupiter's (4043); "Version" tells a patch the install's line
!define REGPATH             "Software\BlackBoxSaturn"
!define JUPITER_REGPATH     "Software\StarDrivePlus64"
!define MARS_REGPATH        "Software\StarDrive"
Name "${PRODUCT_NAME} ${PRODUCT_VERSION}"
OutFile "upload/${INSTALLER_NAME}_${PRODUCT_VERSION}.exe"

; UAC up-front. The script writes HKLM keys (Section -Prerequisites) which
; require admin regardless of install location, and Windows installer-detection
; heuristics (filename contains "install"/"patch") would prompt anyway. Setting
; this explicitly elevates via the embedded manifest so the prompt is
; predictable instead of triggered by EXE-name pattern matching.
RequestExecutionLevel admin

;Include Modern UI
!include "MUI2.nsh"
!include "Sections.nsh"
!include "LogicLib.nsh"
!addplugindir Installer
!ifndef IS_PATCH
    !include "SteamCheck.nsh"
!endif

!define MUI_ABORTWARNING
!define MUI_ICON "blackbox.ico"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_BITMAP           "top.bmp" ; "Installer\upper_header.bmp" ; optional
!define MUI_WELCOMEFINISHPAGE_BITMAP     "left.bmp" ; "Installer\leftside_image.bmp"
!define MUI_COMPONENTSPAGE_SMALLDESC

;Pages
!define MUI_WELCOMEPAGE_TITLE        "BlackBox Installation Wizard"
!define MUI_WELCOMEPAGE_TEXT         "The wizard will guide you through the installation of $\r$\n${PRODUCT_NAME} ${PRODUCT_VERSION} onto your computer.$\r$\n$\r$\nClick Next to Continue"
!define MUI_DIRECTORYPAGE_TEXT_TOP   "Choose Steam's StarDrive folder, steamapps\common\StarDrive in your Steam library. ${LINE_NAME} runs only from there."
!define MUI_FINISHPAGE_NOAUTOCLOSE
; no Run checkbox: players start BlackBox from Steam (4046)
!define MUI_FINISHPAGE_LINK             "Visit our Discord for Announcements and Help"
!define MUI_FINISHPAGE_LINK_LOCATION    "https://discord.gg/dfvnfH4"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE         "LICENSE" ; Deploy/LICENSE text file
!insertmacro MUI_PAGE_COMPONENTS
!define MUI_PAGE_CUSTOMFUNCTION_PRE   FolderPagePre
!define MUI_PAGE_CUSTOMFUNCTION_LEAVE FolderPageLeave
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_WELCOME
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

;Languages
!insertmacro MUI_LANGUAGE "English"

; Installer file INFO
VIProductVersion "${PRODUCT_VERSION}.0"
VIAddVersionKey /LANG=${LANG_ENGLISH} "ProductName" "StarDrive BlackBox"
VIAddVersionKey /LANG=${LANG_ENGLISH} "CompanyName" "Codegremlins"
VIAddVersionKey /LANG=${LANG_ENGLISH} "LegalCopyright" "Copyright ZeroSum Games and Codegremlins"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileDescription" "StarDrive BlackBox Installer"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileVersion" "${PRODUCT_VERSION}"

!ifdef IS_PATCH
    Var PREVDIR   ; the install this line's major installer recorded
    Var PREVVER   ; the version that install last recorded
!else
    Var ASKFOLDER ; 1 when Steam's StarDrive folder was not found, under Wine
!endif
Function .onInit
    !ifdef IS_PATCH
        ReadRegStr $PREVDIR HKLM ${REGPATH} InstallPath
        IfFileExists "$PREVDIR\${LAUNCHER}" 0 NoPrevInstall
        StrCpy $INSTDIR $PREVDIR
        ; a patch is a delta against its own major (3982): the major.minor the install recorded must match the patch's
        ReadRegStr $PREVVER HKLM ${REGPATH} Version
        StrCpy $0 $PREVVER 5
        StrCpy $1 "${PRODUCT_VERSION}" 5
        StrCmp $0 $1 0 WrongLine
        ; and so must the installed StarDrive.exe's, which Steam's file check or another installer can replace (4045)
        ClearErrors
        GetDLLVersion "$INSTDIR\${LAUNCHER}" $2 $3
        ${If} ${Errors}
            StrCpy $4 "unknown"
        ${Else}
            IntOp $5 $2 >> 16
            IntOp $6 $2 & 0xFFFF
            StrCpy $4 "$5.$6"
        ${EndIf}
        StrCmp "$4." $1 Done 0
        MessageBox MB_OK|MB_ICONSTOP \
            "This is a patch installer for ${LINE_NAME} ${PRODUCT_VERSION}, but the ${LAUNCHER} in$\r$\n$PREVDIR$\r$\nis version $4, not ${LINE_NAME}'s. A Steam update or file check, or another installer, may have replaced it.$\r$\n$\r$\nPlease install the ${LINE_NAME} major release again; the game then downloads its patches itself."
        Abort
      WrongLine:
        MessageBox MB_OK|MB_ICONSTOP \
            "This is a patch installer for ${LINE_NAME} ${PRODUCT_VERSION}, but the BlackBox install found at$\r$\n$PREVDIR$\r$\nis version $PREVVER.$\r$\n$\r$\nPlease install the ${LINE_NAME} major release first; the game then downloads its patches itself."
        Abort
      NoPrevInstall:
        ; a patch ships only the files changed since its major, so it needs the major's install
        MessageBox MB_OK|MB_ICONSTOP \
            "This is a patch installer for an existing ${LINE_NAME} install, but no BlackBox install was found.$\r$\n$\r$\nPlease install the ${LINE_NAME} major release first; the game then downloads its patches itself."
        Abort
      Done:
    !else
        ; Saturn goes into Steam's StarDrive folder, the only one Steam starts StarDrive from (4041)
        Call RequireStarDriveFromSteam
        Pop $0
        ${If} $0 == ""
            ; under Wine the player gives the folder, on the folder page or with /D= for a silent install
            ${If} ${Silent}
            ${AndIf} $INSTDIR == ""
                Abort
            ${EndIf}
            StrCpy $ASKFOLDER 1
            Return
        ${EndIf}
        StrCpy $INSTDIR $0
        ; a Jupiter install in another folder is left as it is (4042)
        StrCpy $0 ""
        ReadRegStr $1 HKLM ${JUPITER_REGPATH} InstallPath
        ${If} $1 != ""
        ${AndIf} ${FileExists} "$1\${LAUNCHER}"
            GetFullPathName $1 $1
            ${If} $1 != $INSTDIR
                StrCpy $0 "$\r$\n$\r$\nBlackBox Jupiter in $1 is left as it is."
            ${EndIf}
        ${EndIf}
        MessageBox MB_OKCANCEL|MB_ICONINFORMATION \
            "${LINE_NAME} ${PRODUCT_VERSION} will be installed into Steam's StarDrive folder:$\r$\n$INSTDIR$\r$\n$\r$\nSteam starts StarDrive only from this folder. If Steam updates StarDrive, or you choose 'Verify integrity of game files', Steam puts the original game back: run this installer again to get BlackBox back.$0" \
            /SD IDOK IDOK InstallHere
        Abort
      InstallHere:
    !endif
FunctionEnd

; the folder page shows only when Steam's StarDrive folder was not found
Function FolderPagePre
    !ifdef IS_PATCH
        Abort
    !else
        ${If} $ASKFOLDER != 1
            Abort
        ${EndIf}
    !endif
FunctionEnd

Function FolderPageLeave
    !ifndef IS_PATCH
        ${IfNot} ${FileExists} "$INSTDIR\${LAUNCHER}"
            MessageBox MB_YESNO|MB_ICONEXCLAMATION \
                "This folder has no ${LAUNCHER}, which Steam's StarDrive folder has.$\r$\n$\r$\nInstall ${LINE_NAME} here anyway?" \
                IDYES InstallAnyway
            Abort
          InstallAnyway:
        ${EndIf}
    !endif
FunctionEnd

; deletes another line's install record when it points at the folder Saturn was installed into
!macro ForgetReplacedInstall regpath
    ReadRegStr $0 HKLM "${regpath}" InstallPath
    ${If} $0 != ""
        GetFullPathName $0 $0
        ${If} $0 == $INSTDIR
            DeleteRegKey HKLM "${regpath}"
        ${EndIf}
    ${EndIf}
!macroend

SectionGroup /e "BlackBox"

    Section -Prerequisites
        ;Registry entries to figure out patch versions
        WriteRegStr HKLM ${REGPATH} "Author"       "${PRODUCT_PUBLISHER}"
        WriteRegStr HKLM ${REGPATH} "Version"      "${PRODUCT_VERSION}"
        WriteRegStr HKLM ${REGPATH} "InstallPath"  $INSTDIR
        !ifndef IS_PATCH
            ; a Jupiter or Mars install that Saturn replaced is forgotten, so their patches cannot land on Saturn
            !insertmacro ForgetReplacedInstall ${JUPITER_REGPATH} ; 4043
            !insertmacro ForgetReplacedInstall ${MARS_REGPATH}    ; 4044
        !endif
        DetailPrint "*** Compiled by RedFox ***"
        DetailPrint "${PRODUCT_NAME} ${PRODUCT_VERSION}"
        DetailPrint "Initializing Installation"
        DetailPrint "*************************"

        ;-----------------------------------------------------------------
        ; .NET 8 Desktop Runtime check (Jupiter and Saturn are net8.0-windows;
        ; Mars 1.51 ran on net48 which ships with Windows, so this is new).
        ;
        ; Major release: bundles + runs the .NET 8 Desktop Runtime installer
        ; as a prerequisite (gated by BUNDLE_RUNTIME defined in
        ; BlackBox-Saturn.nsi — patch installers omit it since patch users
        ; came from a major install that already provisioned the runtime).
        ;
        ; Microsoft's apphost shows a "must install runtime" dialog when the
        ; runtime is missing — but as of .NET 8.0.26 + .NET 9 SDK build
        ; tooling, that dialog's Download link comes out broken (URL gets
        ; truncated to just "&gui=true"). Rather than fight Microsoft's
        ; broken UX, we bundle the runtime installer ourselves.
        ;
        ; Detection: probe the standard install location. .NET runtimes
        ; live at C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App\<ver>\.
        ; If a 8.x subdir exists, skip the prereq installer.
        ; The runtime installer is idempotent — if a current or newer
        ; version is already present, it exits immediately.
        ;-----------------------------------------------------------------
        !ifdef BUNDLE_RUNTIME
        DetailPrint "Checking for .NET 8 Desktop Runtime..."
        IfFileExists "$PROGRAMFILES64\dotnet\shared\Microsoft.WindowsDesktop.App\8.*\*" RuntimePresent RuntimeMissing

      RuntimeMissing:
        DetailPrint ".NET 8 Desktop Runtime not found — running bundled installer"
        SetOutPath "$PLUGINSDIR"
        File "prereq\windowsdesktop-runtime-8.0.26-win-x64.exe"
        ; /install /quiet shows a brief progress UI; /norestart prevents auto-reboot
        ; after install. /passive would show a full progress dialog; /quiet is the
        ; standard MS-recommended silent flag. UAC elevation prompt fires
        ; automatically because the runtime installer is admin-required.
        ExecWait '"$PLUGINSDIR\windowsdesktop-runtime-8.0.26-win-x64.exe" /install /quiet /norestart' $0
        Delete "$PLUGINSDIR\windowsdesktop-runtime-8.0.26-win-x64.exe"
        ${If} $0 = 0
            DetailPrint ".NET 8 Desktop Runtime installed successfully"
        ${ElseIf} $0 = 1602
            ; 1602 = User cancelled (clicked No on UAC or installer's prompt).
            ; Continue install — user can manually install runtime later.
            DetailPrint "WARNING: .NET 8 Desktop Runtime install cancelled by user"
            DetailPrint "BlackBox will not launch until the runtime is installed."
            DetailPrint "Get it from: https://dotnet.microsoft.com/download/dotnet/8.0"
            MessageBox MB_OK|MB_ICONEXCLAMATION \
                ".NET 8 Desktop Runtime install was cancelled.$\r$\n$\r$\nBlackBox needs this runtime to launch. You can install it later from:$\r$\n  https://dotnet.microsoft.com/download/dotnet/8.0$\r$\n  (pick: Windows Desktop Runtime x64)$\r$\n$\r$\nContinuing the BlackBox install — the game will not launch until the runtime is installed."
        ${Else}
            DetailPrint "WARNING: .NET 8 Desktop Runtime installer exited with code $0"
            DetailPrint "BlackBox may not launch — see https://dotnet.microsoft.com/download/dotnet/8.0"
        ${EndIf}
        Goto RuntimeDone

      RuntimePresent:
        DetailPrint ".NET 8 Desktop Runtime detected — skipping prerequisite installer"

      RuntimeDone:
        !endif ; BUNDLE_RUNTIME
    SectionEnd

    Section "-BlackBox" SecMain
        SectionIn RO
        DetailPrint "Unpacking ${PRODUCT_NAME} files"
        SetOutPath "$INSTDIR"
        ; the original game's steam_appid.txt (220680) would stop Steam starting BlackBox as StarDrive (4037)
        Delete "$INSTDIR\steam_appid.txt"
        !include "GeneratedFilesList.nsh"
    SectionEnd

    Section "-Finish Install" SECFinish
    SectionEnd

SectionGroupEnd

;--------------------------------
;Descriptions
LangString DESC_SecMain ${LANG_ENGLISH} "This installs the main contents of ${PRODUCT_NAME} ${PRODUCT_VERSION} on your computer."
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
!insertmacro MUI_DESCRIPTION_TEXT ${SecMain} $(DESC_SecMain)
!insertmacro MUI_FUNCTION_DESCRIPTION_END
