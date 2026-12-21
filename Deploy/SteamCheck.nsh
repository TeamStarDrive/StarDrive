!ifndef STEAM_APP_ID
  !define STEAM_APP_ID 220660
!endif
!include "WordFunc.nsh"

Function SteamFolderHasStarDrive
    Exch $0
    Push $1
    Push $2
    Push $3
    ${If} $0 == ""
        StrCpy $0 0
        Goto done
    ${EndIf}
    ${If} ${FileExists} "$0\steamapps\appmanifest_${STEAM_APP_ID}.acf"
        StrCpy $0 1
        Goto done
    ${EndIf}
    ClearErrors
    FileOpen $1 "$0\steamapps\libraryfolders.vdf" r
    StrCpy $0 0
    ${IfNot} ${Errors}
        ${Do}
            ClearErrors
            FileRead $1 $2
            ${If} ${Errors}
                ${ExitDo}
            ${EndIf}
            ${WordFind} $2 '"' "+2" $3
            ${If} $3 == "path"
                ${WordFind} $2 '"' "+4" $3
                ${WordReplace} $3 "\\" "\" "+" $3
                ${If} ${FileExists} "$3\steamapps\appmanifest_${STEAM_APP_ID}.acf"
                    StrCpy $0 1
                    ${ExitDo}
                ${EndIf}
            ${EndIf}
        ${Loop}
        FileClose $1
    ${EndIf}
  done:
    Pop $3
    Pop $2
    Pop $1
    Exch $0
FunctionEnd

Function RequireStarDriveFromSteam
    System::Call 'kernel32::GetModuleHandle(t "ntdll.dll") p .r1'
    System::Call 'kernel32::GetProcAddress(p r1, m "wine_get_version") p .r0'
    ${If} $0 != 0
        Return
    ${EndIf}

    SetRegView 64
    ReadRegStr $0 HKLM "SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App ${STEAM_APP_ID}" "InstallLocation"
    SetRegView 32
    ${If} $0 != ""
    ${AndIf} ${FileExists} "$0\..\..\appmanifest_${STEAM_APP_ID}.acf"
        Return
    ${EndIf}

    ReadRegStr $0 HKCU "Software\Valve\Steam" "SteamPath"
    Push $0
    Call SteamFolderHasStarDrive
    Pop $0
    ${If} $0 == 1
        Return
    ${EndIf}

    ReadRegStr $0 HKLM "SOFTWARE\Valve\Steam" "InstallPath"
    Push $0
    Call SteamFolderHasStarDrive
    Pop $0
    ${If} $0 == 1
        Return
    ${EndIf}

    MessageBox MB_YESNO|MB_ICONEXCLAMATION "StarDrive BlackBox needs StarDrive (2013) installed through Steam on this computer.$\r$\n$\r$\nInstall StarDrive from your Steam library, then run this installer again.$\r$\n$\r$\nOpen StarDrive's Steam store page?" /SD IDNO IDNO quit
    ExecShell "open" "https://store.steampowered.com/app/220660/StarDrive/"
  quit:
    Abort
FunctionEnd