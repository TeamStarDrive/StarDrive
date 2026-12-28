using Ship_Game.Data.Serialization;
using System;
using System.Configuration;

namespace Ship_Game;

[StarDataType]
public sealed class RaceSave
{
    public const int OldestListedVersion = 21; // Jupiter's

    [StarData] public string Name;
    [StarData] public string ModName = "";
    [StarData] public string ModPath = "";
    [StarData] public int Version;
    [StarData] public RacialTrait Traits;

    [StarDataConstructor] public RaceSave() { }

    public RaceSave(RacialTrait traits)
    {
        Name = traits.Name;
        if (GlobalStats.HasMod)
        {
            ModName = GlobalStats.ModName;
            ModPath = GlobalStats.ModPath;
        }
        Version = SavedGame.SaveGameVersion;
        Traits = traits;
    }
}
