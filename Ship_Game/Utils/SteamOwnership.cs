using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Ship_Game.Utils;

// asks Steam, through Valve's steam_api64.dll, whether the logged-in account owns StarDrive (4035, 4037)
public static class SteamOwnership
{
    public const uint StarDriveAppId = 220660;
    public const string StorePage = "https://store.steampowered.com/app/220660/StarDrive/";
    const string SteamApi = "steam_api64";

    public enum Verdict
    {
        Owned,
        Restarting,      // the game was not started by Steam: Steam starts it again, so this process exits
        SteamNotRunning,
        SteamOutOfDate,
        NotOwned,
        NoSteamApi,      // steam_api64.dll is missing, blocked or too old
    }

    [DllImport(SteamApi, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool SteamAPI_RestartAppIfNecessary(uint ownAppId);

    [DllImport(SteamApi, CallingConvention = CallingConvention.Cdecl)]
    static extern int SteamAPI_InitFlat([Out] byte[] errMsg);

    [DllImport(SteamApi, CallingConvention = CallingConvention.Cdecl)]
    static extern void SteamAPI_Shutdown();

    [DllImport(SteamApi, CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr SteamAPI_SteamApps_v009();

    [DllImport(SteamApi, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool SteamAPI_ISteamApps_BIsSubscribedApp(IntPtr apps, uint appId);

    // SteamAPI_InitFlat's results, from steam_api.h
    const int InitOK = 0;
    const int InitNoSteamClient = 2;
    const int InitVersionMismatch = 3;

    // steamMessage is Steam's own English reason, or the DLL error, when the verdict is not Owned
    public static Verdict Check(out string steamMessage)
    {
        steamMessage = "";
        try
        {
            if (SteamAPI_RestartAppIfNecessary(StarDriveAppId))
                return Verdict.Restarting;

            var errMsg = new byte[1024]; // SteamErrMsg
            int result = SteamAPI_InitFlat(errMsg);
            if (result != InitOK)
            {
                int length = Array.IndexOf(errMsg, (byte)0);
                steamMessage = Encoding.UTF8.GetString(errMsg, 0, length < 0 ? errMsg.Length : length);
                return result == InitNoSteamClient ? Verdict.SteamNotRunning
                     : result == InitVersionMismatch ? Verdict.SteamOutOfDate
                     : Verdict.NotOwned;
            }

            try
            {
                IntPtr apps = SteamAPI_SteamApps_v009();
                if (apps == IntPtr.Zero)
                    return Verdict.SteamOutOfDate;
                return SteamAPI_ISteamApps_BIsSubscribedApp(apps, StarDriveAppId) ? Verdict.Owned : Verdict.NotOwned;
            }
            finally
            {
                SteamAPI_Shutdown();
            }
        }
        catch (DllNotFoundException e)
        {
            steamMessage = e.Message;
            return Verdict.NoSteamApi;
        }
        catch (EntryPointNotFoundException e)
        {
            steamMessage = e.Message;
            return Verdict.NoSteamApi;
        }
        catch (BadImageFormatException e)
        {
            steamMessage = e.Message;
            return Verdict.NoSteamApi;
        }
    }
}
