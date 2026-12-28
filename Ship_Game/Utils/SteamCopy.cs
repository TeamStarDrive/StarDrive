using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SDUtils;

namespace Ship_Game.Utils;

public static class SteamCopy
{
    public const string StarDriveAppId = "220660";
    public const string StorePage = "https://store.steampowered.com/app/220660/StarDrive/";
    const string Manifest = "appmanifest_" + StarDriveAppId + ".acf";

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string moduleName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr module, string procName);

    public static bool IsStarDriveInstalled()
    {
        var steamFolders = new Array<string>();
        string windowsSteam = WindowsSteamFolder();
        if (windowsSteam.NotEmpty())
            steamFolders.Add(windowsSteam);
        if (IsWine())
            steamFolders.AddRange(LinuxSteamFolders(Environment.GetEnvironmentVariable("STEAM_COMPAT_CLIENT_INSTALL_PATH"), LinuxHomes()));
        return IsStarDriveInstalled(WindowsInstallLocation(), steamFolders);
    }

    public static bool IsStarDriveInstalled(string windowsInstallLocation, Array<string> steamFolders)
    {
        if (HasInstallRecord(windowsInstallLocation))
            return true;
        foreach (string steam in steamFolders)
            if (SteamHasStarDrive(steam))
                return true;
        return false;
    }

    public static bool HasInstallRecord(string installLocation)
    {
        if (installLocation.IsEmpty())
            return false;
        string common = Path.GetDirectoryName(installLocation.TrimEnd('\\', '/'));
        string steamApps = common != null ? Path.GetDirectoryName(common) : null;
        return steamApps != null && File.Exists(Path.Combine(steamApps, Manifest));
    }

    public static bool SteamHasStarDrive(string steamFolder)
    {
        if (steamFolder.IsEmpty())
            return false;
        string steamApps = Path.Combine(steamFolder, "steamapps");
        if (File.Exists(Path.Combine(steamApps, Manifest)))
            return true;
        string[] libraryLists = { Path.Combine(steamApps, "libraryfolders.vdf"), Path.Combine(steamFolder, "config", "libraryfolders.vdf") };
        foreach (string list in libraryLists)
        {
            string text;
            try { text = File.Exists(list) ? File.ReadAllText(list) : null; }
            catch (IOException) { text = null; }
            catch (UnauthorizedAccessException) { text = null; }
            if (text == null)
                continue;
            foreach (Match m in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
            {
                string library = LibraryPath(m.Groups[1].Value);
                if (File.Exists(Path.Combine(library, "steamapps", Manifest)))
                    return true;
            }
        }
        return false;
    }

    public static string LibraryPath(string vdfPath)
        => vdfPath.StartsWith('/') ? ToWinePath(vdfPath) : vdfPath.Replace(@"\\", @"\");

    public static string ToWinePath(string unixPath) => "Z:" + unixPath.Replace('/', '\\');

    static string WindowsInstallLocation()
    {
        try
        {
            using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using RegistryKey app = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App " + StarDriveAppId);
            return app?.GetValue("InstallLocation") as string;
        }
        catch (Exception e)
        {
            Log.Write($"SteamCopy: the Steam registry entry could not be read: {e.Message}");
            return null;
        }
    }

    static string WindowsSteamFolder()
    {
        try
        {
            using RegistryKey steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            return (steam?.GetValue("SteamPath") as string)?.Replace('/', '\\');
        }
        catch (Exception e)
        {
            Log.Write($"SteamCopy: the Steam folder could not be read: {e.Message}");
            return null;
        }
    }

    static bool IsWine()
    {
        IntPtr ntdll = GetModuleHandle("ntdll.dll");
        return ntdll != IntPtr.Zero && GetProcAddress(ntdll, "wine_get_version") != IntPtr.Zero;
    }

    static Array<string> LinuxHomes()
    {
        var homes = new Array<string>();
        string[] variables = { "WINE_HOST_HOME", "HOME" };
        foreach (string variable in variables)
        {
            string home = Environment.GetEnvironmentVariable(variable);
            if (home.NotEmpty() && home.StartsWith('/'))
                homes.Add(home);
        }
        try
        {
            foreach (string dir in Directory.GetDirectories(@"Z:\home"))
                homes.Add(dir);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return homes;
    }

    public static Array<string> LinuxSteamFolders(string steamClient, Array<string> homes)
    {
        var folders = new Array<string>();
        if (steamClient.NotEmpty() && steamClient.StartsWith('/'))
            folders.Add(ToWinePath(steamClient));

        foreach (string home in homes)
        {
            string h = home.StartsWith('/') ? ToWinePath(home) : home;
            folders.Add(Path.Combine(h, ".local", "share", "Steam"));
            folders.Add(Path.Combine(h, ".steam", "steam"));
            folders.Add(Path.Combine(h, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"));
            folders.Add(Path.Combine(h, "snap", "steam", "common", ".local", "share", "Steam"));
        }
        return folders;
    }
}
