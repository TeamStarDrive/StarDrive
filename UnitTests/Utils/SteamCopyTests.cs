using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game.Utils;

namespace UnitTests.Utils;

[TestClass]
public class SteamCopyTests
{
    string Root;

    [TestInitialize]
    public void MakeRoot()
    {
        Root = Path.Combine(Path.GetTempPath(), "SteamCopyTests_" + Path.GetRandomFileName());
        Directory.CreateDirectory(Root);
    }

    [TestCleanup]
    public void RemoveRoot() => Directory.Delete(Root, recursive: true);

    string Library(string name, bool withStarDrive)
    {
        string library = Path.Combine(Root, name);
        Directory.CreateDirectory(Path.Combine(library, "steamapps", "common", "StarDrive"));
        if (withStarDrive)
            File.WriteAllText(Path.Combine(library, "steamapps", "appmanifest_220660.acf"), "\"AppState\" { \"appid\" \"220660\" }");
        return library;
    }

    static string GameFolder(string library) => Path.Combine(library, "steamapps", "common", "StarDrive");

    [TestMethod]
    public void TheWindowsSteamEntryCountsWhenSteamsInstallRecordIsInItsLibrary()
    {
        string game = GameFolder(Library("Steam", withStarDrive: true));
        Assert.IsTrue(SteamCopy.IsStarDriveInstalled(game, new()));
        Assert.IsTrue(SteamCopy.IsStarDriveInstalled(game + @"\", new()), "with a trailing backslash");
    }

    [TestMethod]
    public void AGameFolderWithoutSteamsInstallRecordDoesNotCount()
    {
        string game = GameFolder(Library("Steam", withStarDrive: false));
        Assert.IsFalse(SteamCopy.IsStarDriveInstalled(game, new()));
        Assert.IsFalse(SteamCopy.IsStarDriveInstalled(null, new()));
        Assert.IsFalse(SteamCopy.IsStarDriveInstalled("", new()));
    }

    [TestMethod]
    public void ALinuxSteamFolderCountsWhenStarDriveIsInItsOwnLibraryOrOneItLists()
    {
        string steam = Library("Steam", withStarDrive: false);
        var folders = new Array<string> { Path.Combine(Root, "NoSteamHere"), steam };
        Assert.IsFalse(SteamCopy.IsStarDriveInstalled(null, folders), "setup: StarDrive in no library yet");

        string sdCard = Library("SdCard", withStarDrive: true);
        string libraries = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        File.WriteAllText(libraries, "\"libraryfolders\"\n{\n" +
            "\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + steam.Replace(@"\", @"\\") + "\"\n\t}\n" +
            "\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + sdCard.Replace(@"\", @"\\") + "\"\n\t}\n}\n");
        Assert.IsTrue(SteamCopy.IsStarDriveInstalled(null, folders), "in a library that libraryfolders.vdf lists");

        File.Delete(libraries);
        File.WriteAllText(Path.Combine(steam, "steamapps", "appmanifest_220660.acf"), "");
        Assert.IsTrue(SteamCopy.IsStarDriveInstalled(null, folders), "in the Steam folder's own library");
    }

    [TestMethod]
    public void TheLibraryListInSteamsConfigFolderCountsToo()
    {
        string steam = Library("Steam", withStarDrive: false);
        string other = Library("Other", withStarDrive: true);
        Directory.CreateDirectory(Path.Combine(steam, "config"));
        File.WriteAllText(Path.Combine(steam, "config", "libraryfolders.vdf"),
            "\"libraryfolders\"\n{\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + other.Replace(@"\", @"\\") + "\"\n\t}\n}\n");
        Assert.IsTrue(SteamCopy.IsStarDriveInstalled(null, new Array<string> { steam }));
    }

    [TestMethod]
    public void UnderWineSteamIsLookedForWhereProtonSaysAndUnderEachHome()
    {
        Array<string> folders = SteamCopy.LinuxSteamFolders("/opt/steam", new Array<string> { "/home/deck", @"Z:\home\guest" });
        Assert.IsTrue(folders.Contains(@"Z:\opt\steam"), "where Proton says Steam is");
        Assert.IsTrue(folders.Contains(@"Z:\home\deck\.local\share\Steam"), "a Linux home from the environment");
        Assert.IsTrue(folders.Contains(@"Z:\home\deck\.steam\steam"));
        Assert.IsTrue(folders.Contains(@"Z:\home\deck\.var\app\com.valvesoftware.Steam\.local\share\Steam"), "Flatpak Steam");
        Assert.IsTrue(folders.Contains(@"Z:\home\deck\snap\steam\common\.local\share\Steam"), "Snap Steam");
        Assert.IsTrue(folders.Contains(@"Z:\home\guest\.local\share\Steam"), "a home found on drive Z:");
        Assert.AreEqual(0, SteamCopy.LinuxSteamFolders(null, new()).Count);
    }

    [TestMethod]
    public void LinuxPathsAreReadThroughWinesZDrive()
    {
        Assert.AreEqual(@"Z:\home\deck\.local\share\Steam", SteamCopy.ToWinePath("/home/deck/.local/share/Steam"));
        Assert.AreEqual(@"Z:\run\media\mmcblk0p1", SteamCopy.LibraryPath("/run/media/mmcblk0p1"));
        Assert.AreEqual(@"D:\SteamLibrary", SteamCopy.LibraryPath(@"D:\\SteamLibrary"));
    }
}
