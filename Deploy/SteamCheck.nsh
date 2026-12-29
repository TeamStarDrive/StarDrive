!ifndef STEAM_APP_ID
  !define STEAM_APP_ID 220660
!endif
!include "WordFunc.nsh"

; in: a Steam library folder; out: StarDrive's folder in it, from its app manifest, or "" when it is not there
Function SteamLibraryGameFolder
    Exch $0
    Push $1
    Push $2
    Push $3
    StrCpy $3 ""
    ClearErrors
    FileOpen $1 "$0\steamapps\appmanifest_${STEAM_APP_ID}.acf" r
    ${IfNot} ${Errors}
        ${Do}
            ClearErrors
            FileRead $1 $2
            ${If} ${Errors}
                StrCpy $3 ""
                ${ExitDo}
            ${EndIf}
            ${WordFind} $2 '"' "+2" $3
            ${If} $3 == "installdir"
                ${WordFind} $2 '"' "+4" $3
                ${ExitDo}
            ${EndIf}
            StrCpy $3 ""
        ${Loop}
        FileClose $1
    ${EndIf}
    ${If} $3 != ""
        StrCpy $3 "$0\steamapps\common\$3"
        ${IfNot} ${FileExists} "$3\*.*"
            StrCpy $3 ""
        ${EndIf}
    ${EndIf}
    StrCpy $0 $3
    Pop $3
    Pop $2
    Pop $1
    Exch $0
FunctionEnd

; in: Steam's own folder; out: StarDrive's folder in one of its libraries, or ""
Function SteamGameFolder
    Exch $0
    Push $1
    Push $2
    Push $3
    Push $4
    StrCpy $4 ""
    ${If} $0 != ""
        Push $0
        Call SteamLibraryGameFolder
        Pop $4
    ${EndIf}
    ${If} $0 != ""
    ${AndIf} $4 == ""
        ClearErrors
        FileOpen $1 "$0\steamapps\libraryfolders.vdf" r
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
                    Push $3
                    Call SteamLibraryGameFolder
                    Pop $4
                    ${If} $4 != ""
                        ${ExitDo}
                    ${EndIf}
                ${EndIf}
            ${Loop}
            FileClose $1
        ${EndIf}
    ${EndIf}
    StrCpy $0 $4
    Pop $4
    Pop $3
    Pop $2
    Pop $1
    Exch $0
FunctionEnd

; out: Steam's StarDrive folder, or "" under Wine, where the player picks it (4041); without StarDrive installed
; through Steam it offers the store page and quits
Function RequireStarDriveFromSteam
    Push $0
    Push $1
    System::Call 'kernel32::GetModuleHandle(t "ntdll.dll") p .r1'
    System::Call 'kernel32::GetProcAddress(p r1, m "wine_get_version") p .r0'
    ${If} $0 != 0
        StrCpy $0 ""
        Goto done
    ${EndIf}

    SetRegView 64
    ReadRegStr $0 HKLM "SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App ${STEAM_APP_ID}" "InstallLocation"
    SetRegView 32
    ${If} $0 != ""
    ${AndIf} ${FileExists} "$0\..\..\appmanifest_${STEAM_APP_ID}.acf"
    ${AndIf} ${FileExists} "$0\*.*"
        Goto found
    ${EndIf}

    ReadRegStr $0 HKCU "Software\Valve\Steam" "SteamPath"
    Push $0
    Call SteamGameFolder
    Pop $0
    ${If} $0 != ""
        Goto found
    ${EndIf}

    ReadRegStr $0 HKLM "SOFTWARE\Valve\Steam" "InstallPath"
    Push $0
    Call SteamGameFolder
    Pop $0
    ${If} $0 != ""
        Goto found
    ${EndIf}

    MessageBox MB_YESNO|MB_ICONEXCLAMATION "StarDrive BlackBox needs StarDrive (2013) installed through Steam on this computer.$\r$\n$\r$\nInstall StarDrive from your Steam library, then run this installer again.$\r$\n$\r$\nOpen StarDrive's Steam store page?" /SD IDNO IDNO quit
    ExecShell "open" "https://store.steampowered.com/app/${STEAM_APP_ID}/"
  quit:
    Abort
  found:
    GetFullPathName $0 $0
  done:
    Pop $1
    Exch $0
FunctionEnd
