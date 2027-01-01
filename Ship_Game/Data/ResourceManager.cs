using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Microsoft.Xna.Framework.Media;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Xml.Serialization;
using SDGraphics;
using SDUtils;
using Ship_Game.Data;
using Ship_Game.Data.Yaml;
using Ship_Game.GameScreens.DiplomacyScreen;
using Ship_Game.SpriteSystem;
using Ship_Game.Universe.SolarBodies;
using Ship_Game.AI;
using Ship_Game.Data.Mesh;
using Ship_Game.Ships.Legacy;
using Ship_Game.Universe;
using Ship_Game.Utils;
using Ship_Game.AI.Research;

#pragma warning disable CA2237, RCS1194 // Mark ISerializable types with serializable

namespace Ship_Game
{
    public class ResourceManagerFailure : Exception
    {
        public ResourceManagerFailure(string what) : base(what) {}
    }

    /**
     * Oh boy, so this is a monster class.
     * The whole content pipeline is divided into ~3 layers and ~2 steps. There are some oddballs though.
     *
     * Layer 1: ResourceManager -- Explores [Vanilla]+[Mod] files and prepares them.
     *                             Most game XML data files are loaded here.
     *                             Mesh & Texture access is cached here.
     *
     *     @todo ResourceManager should be split into: 1. MeshCache 2. TextureCache 3. DataCache
     *
     * Layer 2: GameContentManager -- This will [Vanilla]/[Mod] reroute any resource access and ensures there
     *                                is no content duplication.
     *                                Some special resource cases like TextureAtlas are also handled there.
     *                                Caching is also done at this level. All Disposable objects are recorded.
     *
     * Layer 3: XNA ContentManager & RawContentLoader -- Loads XNB files and also provides .png / .fbx / .obj support.
     *
     */
    public sealed class ResourceManager // Refactored by RedFox
    {
        // Dictionaries set to ignore case actively replace the xml UID settings, if there, to the filename.
        // the dictionary uses the file name as the key for the item. Case in these cases is not useful
        static readonly Map<string, SubTexture> Textures = new();
        static readonly Map<string, SubTexture[]> OrientedModuleTextures = new();

        public static Map<string, Technology> TechTree = new();
        static readonly Map<string, ShipModule> ModuleTemplates = new();
        public static Array<Encounter> Encounters = new();
        public static Map<string, Building> BuildingsDict = new();
        public static Map<string, BlueprintsTemplate> BlueprintsTemplatesDict = new();
        public static Array<Good> TransportableGoods = new();
        public static Map<string, Texture2D> ProjTextDict = new();

        public static RandomItem[] RandomItemsList = Empty<RandomItem>.Array;

        public static Map<string, Artifact> ArtifactsDict = new();
        public static Map<string, ExplorationEvent> EventsDict = new();

        public static ShipNames ShipNames = new();
        public static AgentMissionData AgentMissionData = new();
        public static Map<RoleName, ShipRole> ShipRoles = new();

        static RacialTraits RacialTraits;
        static DiplomaticTraits DiplomacyTraits;

        /// <summary>
        /// Holds all metadata about Planets and how to Render them
        /// </summary>
        public static PlanetTypes Planets;

        public static SubTexture Blank;

        // This 1x1 White pixel texture is used for drawing Lines and other primitives
        public static Texture2D WhitePixel;

        /// <summary>
        /// Whether to print out verbose loading information. This is disabled in unit tests.
        /// </summary>
        public static bool Verbose { get; private set; } = true;

        /// <summary>
        /// This is where core game content is found. NOT Mod content.
        /// Ex: "C:/Projects/BlackBox/stardrive/Content/"
        /// </summary>
        static string ContentDirectory;

        /// <summary>
        /// This is where mod game content can be found.
        /// Ex: "C:/Projects/BlackBox/stardrive/Mods/Combined Arms/"
        /// (mods don't have a /Content/ dir, they _are_ the content dir)
        /// </summary>
        static string ModContentDirectory;

        /// <summary>
        /// Mod content directory currently in effect. Set by InitContentDir, so it lags
        /// GlobalStats.ModPath until the newly selected mod's content has been loaded.
        /// </summary>
        public static string ModContentDir => ModContentDirectory;

        // All references to Game1.Instance.Content were replaced by this property
        public static GameContentManager RootContent => GameBase.Base.Content;

        public static void InitContentDir()
        {
            ContentDirectory = Path.Combine(Directory.GetCurrentDirectory(), "Content/").Replace('\\', '/');
            ModContentDirectory = GlobalStats.ModPath;
            if (GlobalStats.HasMod && Directory.Exists(ModContentDirectory + "Content"))
            {
                throw new InvalidDataException($"Invalid Mod file tree: {ModContentDirectory+"Content"} must not exist, because the {ModContentDirectory} already is the Content directory!");
            }
        }

        public static Technology Tech(string techUid) => TechTree[techUid];
        public static bool TryGetTech(string techUid, out Technology t) => TechTree.TryGetValue(techUid, out t);
        public static IReadOnlyCollection<Technology> TechsList => TechTree.Values;

        public static ExplorationEvent Event(string eventName)
        {
            if (EventsDict.TryGetValue(eventName, out ExplorationEvent events))
                return events;
            Log.WarningWithCallStack($"Event '{eventName}' not found. Contact mod creator.");
            return EventsDict["Default"];
        }

        /// <summary>
        /// No Error logging on eventDates. returns an event named for the dateString passed.
        /// Else returns null.
        /// </summary>
        public static ExplorationEvent EventByDate(float starDate) =>
            EventsDict.TryGetValue(starDate.ToString(CultureInfo.InvariantCulture), out ExplorationEvent events) ? events : null;

        // This is used for lazy-loading content triggers
        public static int ContentId { get; private set; }

        static TaskResult BackgroundLoad; // non-critical background load task
        public static bool IsLoadCancelRequested => BackgroundLoad != null && BackgroundLoad.IsCancelRequested;

        public static void WaitForExit()
        {
            if (BackgroundLoad != null && !BackgroundLoad.IsComplete)
            {
                Log.Write("Cannot exit immediately. CancelAndWait.");
                BackgroundLoad.CancelAndWait();
            }
        }

        public static void LoadItAll(ScreenManager manager, ModEntry mod)
        {
            Stopwatch s = Stopwatch.StartNew();
            try
            {
                WaitForExit();
                LoadAllResources(manager, mod);
                if (mod != null) // if Mod load succeeded, then:
                    GlobalStats.SaveActiveMod();
            }
            catch (Exception ex)
            {
                if (mod == null)
                    throw; // vanilla load failed, fatally
                Log.ErrorDialog(ex, $"Mod {GlobalStats.ModName} load failed. Disabling mod and loading vanilla, " +
                    $"make sure you have the latest Blackbox release installed and updated to the latest patch.", 0);
                WaitForExit();
                GlobalStats.ClearActiveMod();
                UnloadAllData(manager);
                LoadAllResources(manager, null);
            }
            if (Verbose) Log.Write($"LoadItAll elapsed: {s.Elapsed.TotalSeconds}s");
        }

        static readonly Array<KeyValuePair<string, double>> PerfProfile = new();
        static readonly Stopwatch PerfStopwatch = new();

        static void BeginPerfProfile()
        {
            PerfProfile.Clear();
            PerfStopwatch.Start();
        }
        static void Profiled(string uniqueName, Action body)
        {
            if (Verbose)
            {
                var sw = Stopwatch.StartNew();
                body();
                double elapsed = sw.Elapsed.TotalSeconds;
                PerfProfile.Add(new(uniqueName, elapsed));
            }
            else
            {
                body();
            }
        }
        static void Profiled(Action body) => Profiled(body.Method.Name, body);
        static void EndPerfProfile()
        {
            if (!Verbose)
                return;

            PerfStopwatch.Stop();
            double elapsed = PerfStopwatch.Elapsed.TotalSeconds;
            PerfProfile.Sort(kv => kv.Value);
            PerfProfile.Reverse();

            Log.Write(ConsoleColor.Cyan, $"Load Total Elapsed: {elapsed*1000:0.0}ms");
            foreach (var kv in PerfProfile)
            {
                double percent = (kv.Value / elapsed) * 100.0;
                Log.Write(ConsoleColor.Cyan, $"{kv.Key,-20} {kv.Value*1000:0.0}ms  {percent:0.00}%");
            }

            PerfProfile.Clear();
        }

        static void LoadAllResources(ScreenManager manager, ModEntry mod)
        {
            if (mod != null)
                GlobalStats.SetActiveModNoSave(mod);
            else
                GlobalStats.ClearActiveMod();

            // Must run after mod state is set (cache root depends on mod name)
            // and before any atlas load reads from the cache folder.
            TextureAtlas.PurgeCacheIfVersionChanged();

            Log.ConfigureStatsReporter();
            LoadContent();

            LoadGraphicsResources(manager);
            HelperFunctions.CollectMemory();
        }

        static void LoadContent(bool loadShips = true)
        {
            InitContentDir();
            CreateCoreGfxResources();
            if (Verbose)
            {
                if (GlobalStats.HasMod)
                    Log.Write($"Load ModPath:{ModContentDirectory}  Mod:{GlobalStats.ModName}  ModVersion:{GlobalStats.ActiveMod.Mod.Version}  GameVersion:{GlobalStats.ExtendedVersion}");
                else
                    Log.Write($"Load Vanilla GameVersion:{GlobalStats.ExtendedVersion}");
            }

            BeginPerfProfile();
            Profiled("LoadLanguage", () => LoadLanguage(GlobalStats.Language)); // must be before LoadFonts
            Profiled(LoadHulls); // we need Hull Data for main menu ship
            Profiled(LoadEmpires); // Hotspot #2 187.4ms  8.48%

            Profiled(LoadTroops);
            Profiled(LoadWeapons);
            Profiled(LoadGroundWeapons);
            Profiled(LoadGroundGear);
            Profiled(LoadTroopDesigns);
            Profiled(LoadShipModules); // Hotspot #4 124.9ms  5.65%
            Profiled(LoadGoods);
            Profiled(LoadShipRoles);
            if (loadShips)
            {
                Profiled(LoadAllShipDesigns); // Hotspot #1  502.9ms  22.75%
                Profiled(CheckModSalvageContent);
                Profiled(CheckForRequiredShipDesigns);
            }
            Profiled(LoadBuildings);
            Profiled(LoadRandomItems);
            Profiled(LoadDialogs);
            Profiled(LoadTechTree);
            if (loadShips)
                Profiled(CheckRacesCanBuildFreightersAndConstructors);
            Profiled(LoadEncounters);
            Profiled(LoadExpEvents);

            Profiled(LoadArtifacts);
            Profiled("PlanetTypes", () => PlanetTypes.LoadPlanetTypes(RootContent));
            Profiled(LoadSunZoneData);
            Profiled(LoadBuildRatios);
            Profiled(LoadEcoResearchStrats);
            Profiled(LoadResearchOptionSettings);
            Profiled(LoadBlackboxSpecific);
            Profiled(LoadBlueprintsTemplates);
        }

        public static void LoadGraphicsResources(ScreenManager manager)
        {
            manager.UpdateGraphicsDevice();

            ++ContentId; // LoadContent will see a new content id

            Profiled(LoadTextureAtlases);
            Profiled(LoadNebulae);
            Profiled(LoadStars);
            Profiled(LoadFlagTextures);

            Profiled(LoadJunk);
            Profiled(LoadAsteroids);
            Profiled(LoadProjectileTextures);
            Profiled(LoadProjectileMeshes);
            // Hotspot #3 174.8ms  7.91%
            Profiled("LoadSunTypes", () => SunType.LoadSunTypes(loadIcons: !GlobalStats.IsUnitTest));
            Profiled("LoadDysonRings", DysonRings.LoadDysonRings);
            Profiled("LoadBeamFX", () =>
            {
                Beam.BeamEffect = RootContent.Load<Effect>("Effects/BeamFX");
                Blank = Texture("blank");
            });
            Profiled("LoadFonts", () => Fonts.LoadFonts(RootContent, Localizer.Language));

            // Load non-critical resources:
            void LoadNonCritical()
            {
                Log.Write("Load non-critical resources");
                Profiled("LoadExplosions", () => ExplosionManager.LoadExplosions(RootContent));
                Profiled("LoadNonEssential", () => LoadNonEssentialAtlases(BackgroundLoad));
                Log.Write("Finished loading non-critical resources");
                EndPerfProfile();
            }
            
            GameLoadingScreen.SetStatus("LoadNonCritical");
            //LoadNonCritical();
            BackgroundLoad = Parallel.Run(LoadNonCritical);
        }

        public static void UnloadGraphicsResources(ScreenManager manager)
        {
            WaitForExit();
            manager.ResetHotLoadTargets();

            Mem.Dispose(ref Nebulae);
            // TextureBindings were disposed by Nebulae.Dispose()
            SmallNebulae.Clear();
            MedNebulae.Clear();
            BigNebulae.Clear();

            Mem.Dispose(ref SmallStars);
            Mem.Dispose(ref MediumStars);
            Mem.Dispose(ref LargeStars);
            Mem.Dispose(ref FlagTextures);

            Arcs.Clear();
            ProjTextDict.ClearAndDispose();
            
            // StaticMeshes are loaded through GameContent, so they WILL be auto-disposed
            JunkModels.Clear();
            AsteroidModels.Clear();
            ClearProjectileMeshPictures();
            ProjectileMeshes.Clear();

            SunType.Unload();
            Beam.BeamEffect = null;
            Mem.Dispose(ref WhitePixel);

            // Texture caches MUST be cleared before triggering content reload!
            Textures.Clear();
            OrientedModuleTextures.Clear();

            // This is a destructive operation that invalidates ALL game resources!
            // @note It HAS to be done after clearing all ResourceManager texture caches!
            manager.UnsafeUnloadAllGameContent();
        }

        public static void UnloadAllData(ScreenManager manager)
        {
            WaitForExit();

            TroopsDict.Clear();
            TroopsList.Clear();
            TroopsDictKeys = Empty<string>.Array;

            BuildingsDict.Clear();
            BuildingsById.Clear();

            BlueprintsTemplatesDict.Clear();

            UnloadShipDesigns();

            foreach (var m in ModuleTemplates)
                m.Value.Dispose();
            ModuleTemplates.Clear();

            HullsDict.Clear();
            HullsList.Clear();

            TechTree.Clear();
            ArtifactsDict.Clear();
            TransportableGoods.Clear();
            Encounters.Clear();
            EventsDict.Clear();
            RandomItemsList = Empty<RandomItem>.Array;
            WeaponsDict.Clear();
            GroundWeaponsDict.Clear();
            GroundGearDict.Clear();
            TroopDesignsDict = new();
            FactionTroopDesignsDict = new();

            ShipNames.Clear();

            EconStrategies.Clear();
            ResearchOptionSettings = Empty<ResearchOptions.ResearchSettings>.Array;
            ZoneDistribution.Clear();
            BuildRatios.Clear();

            Mem.Dispose(ref Planets);

            DiplomacyDialogs.Clear();
            Empires.Clear();
            MajorEmpires.Clear();
            MinorEmpires.Clear();

            RacialTraits = null;
            DiplomacyTraits = null;
            AgentMissionData = new();
            EmpireHullBonuses.Clear();

            UnloadGraphicsResources(manager);
        }

        static FileInfo ModInfo(string file) => new FileInfo( ModContentDirectory + file );
        public static FileInfo ContentInfo(string file) => new FileInfo( ContentDirectory + file );

        /// <summary>Gets FileInfo for Mod or Vanilla file. Mod file is checked first.</summary>
        /// <param name="relativePath">Example relativePath: "Audio/AudioConfig.yaml"</param>
        /// <returns>FileInfo or null if file does not exist</returns>
        public static FileInfo GetModOrVanillaFile(string relativePath)
        {
            FileInfo info;
            if (GlobalStats.HasMod)
            {
                info = ModInfo(relativePath);
                if (info.Exists)
                    return info;
            }
            info = ContentInfo(relativePath);
            return info.Exists ? info : null;
        }

        /// <summary>Gets FileInfo from Mod content directory only.</summary>
        /// <param name="relativePath">Example relativePath: "Audio/AudioConfig.yaml"</param>
        /// <returns>FileInfo or null if file does not exist</returns>
        public static FileInfo GetModFile(string relativePath)
        {
            if (GlobalStats.HasMod)
            {
                FileInfo info = ModInfo(relativePath);
                if (info.Exists)
                    return info;
            }
            return null;
        }

        /// <summary>Gets FileInfo from Vanilla content directory only.</summary>
        /// <param name="relativePath">Example relativePath: "Audio/AudioConfig.yaml"</param>
        /// <returns>FileInfo or null if file does not exist</returns>
        public static FileInfo GetVanillaFile(string relativePath)
        {
            FileInfo info = ContentInfo(relativePath);
            return info.Exists ? info : null;
        }

        // This first tries to deserialize from Mod folder and then from Content folder
        static T TryDeserialize<T>(string file) where T : class
        {
            FileInfo info = null;
            if (GlobalStats.HasMod)
            {
                info = ModInfo(file);
            }
            if (info == null || !info.Exists)
            {
                info = ContentInfo(file);
                if (!info.Exists)
                    return null;
            }

            try
            {
                using Stream stream = info.OpenRead();
                return (T)new XmlSerializer(typeof(T)).Deserialize(stream);
            }
            catch (Exception e)
            {
                throw new($"Failed to parse XML: {info.RelPath()}", e);
            }
        }

        // The entity value is assigned only IF file exists and Deserialize succeeds
        static void TryDeserialize<T>(string file, ref T entity) where T : class
        {
            var result = TryDeserialize<T>(file);
            if (result != null) entity = result;
        }

        class UniqueFileSet
        {
            readonly string RootPath;
            public readonly Map<string, FileInfo> Files = new(StringComparer.OrdinalIgnoreCase); // must be case insensitive!
            public UniqueFileSet(string rootDirName, string subDir, string pattern, SearchOption search, bool byFileName)
            {
                RootPath = Path.GetFullPath(rootDirName);
                FileInfo[] files = Dir.GetFiles(Path.Combine(RootPath, subDir), pattern, search);
                foreach (FileInfo file in files) TryAddOrReplaceFile(file, byFileName);
            }
            // if `byFileName` is true, then always prefer the newer file: this ensures we discard any stale files
            void TryAddOrReplaceFile(FileInfo file, bool byFileName)
            {
                string name = byFileName ? file.Name : file.FullName.Substring(RootPath.Length);
                if (!byFileName || // if fullPath, then always set the value
                    !Files.TryGetValue(name, out FileInfo existing)) // or if it doesn't exist already
                {
                    Files[name] = file;
                }
                else if (file.LastWriteTimeUtc > existing.LastWriteTimeUtc) // or if it exists, then file must be newer)
                {
                    Log.Warning($"Using newer source '{file.RelPath()}' instead of '{existing.RelPath()}'");
                    Files[name] = file;
                }
                // else: file is older
            }
        }

        /// <summary>
        /// This gathers an union of Mod and Vanilla files. Any vanilla file is replaced by mod files.
        /// It also performs basic duplicate elimination by file.Name, if `alwaysUnify` is set or if ext==xml|hull|design
        /// </summary>
        /// <param name="dir">Directory of the search</param>
        /// <param name="ext">Extension of files to gather</param>
        /// <param name="recursive">Find files recursively</param>
        /// <param name="alwaysUnify">Force file unification by filename, ignore extension restrictions xml|hull|design</param>
        /// <param name="modOnly"></param>
        /// <returns></returns>
        public static FileInfo[] GatherFilesUnified(string dir, string ext,
                                                    bool recursive = true,
                                                    bool alwaysUnify = false,
                                                    bool modOnly = false)
        {
            string pattern = "*." + ext;
            SearchOption search = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;

            // For XML/hull/design files we allow subfolders such as Buildings/Colonization/Aeroponics.xml
            // Which means the unification has to be done via `file.Name` such as: "Aeroponics.xml"
            // For other files such as XNB textures, we use the full path normalized to relative content path
            // such as: "Mods/MyMod/Textures/TechIcons/Aeroponics.xnb" --> "Textures/TechIcons/Aeroponics.xnb"
            bool byFileName = alwaysUnify || ext is "xml" or "hull" or "design";

            if (!GlobalStats.HasMod) // only gather vanilla files
            {
                UniqueFileSet vanilla = new("Content/", dir, pattern, search, byFileName);
                return vanilla.Files.Values.ToArr();
            }
            else if (modOnly) // only mod files
            {
                UniqueFileSet mod = new(ModContentDirectory, dir, pattern, search, byFileName);
                return mod.Files.Values.ToArr();
            }
            else // gather unified, where mod files overwrite vanilla files
            {
                UniqueFileSet vanilla = new("Content/", dir, pattern, search, byFileName);
                UniqueFileSet mod = new(ModContentDirectory, dir, pattern, search, byFileName);

                // base files are always vanilla, and mod files overwrite any conflicting values
                Map<string, FileInfo> uniqueFiles = vanilla.Files;
                foreach (KeyValuePair<string, FileInfo> kv in mod.Files)
                    uniqueFiles[kv.Key] = kv.Value;
                return uniqueFiles.Values.ToArr();
            }
        }

        // This tries to gather only mod files, or only vanilla files
        // No union/mix is made
        public static FileInfo[] GatherFilesModOrVanilla(string dir, string ext)
        {
            if (!GlobalStats.HasMod) return Dir.GetFiles("Content/" + dir, ext);
            FileInfo[] files = Dir.GetFiles(ModContentDirectory + dir, ext);
            return files.Length != 0 ? files : Dir.GetFiles("Content/" + dir, ext);
        }

        static void DebugResourceLoading(string name, FileInfo[] files)
        {
            if (GlobalStats.DebugResourceLoading)
            {
                foreach (FileInfo file in files)
                    Log.Write($"{name}: {file.FullName}");
            }
        }
        
        // Added by RedFox - Generic entity loading, less typing == more fun
        static T LoadEntity<T>(XmlSerializer s, FileInfo info, string id) where T : class
        {
            GameLoadingScreen.SetStatus(id, info.RelPath());
            using FileStream stream = info.OpenRead();
            return (T)s.Deserialize(stream);
        }

        // Loads a list of entities in a folder
        static T[] LoadEntities<T>(FileInfo[] files, string id) where T : class
        {
            DebugResourceLoading(id, files);
            var s = new XmlSerializer(typeof(T));
            return Parallel.Select(files, file => LoadEntity<T>(s, file, id));
        }

        static T[] LoadEntities<T>(string dir, string id, bool modOnly = false) where T : class
        {
            return LoadEntities<T>(GatherFilesUnified(dir, "xml", modOnly: modOnly), id);
        }

        class InfoPair<T> where T : class
        {
            public readonly FileInfo Info;
            public readonly T Entity;
            public InfoPair(FileInfo info, T entity) { Info = info; Entity = entity; }
            public void Deconstruct(out FileInfo file, out T entity)
            {
                file = Info; entity = Entity;
            }
        }

        // special `modOnly` flag to only retrieve mod files
        static InfoPair<T>[] LoadEntitiesWithInfo<T>(string dir, string id, bool modOnly = false) where T : class
        {
            var files = modOnly ? Dir.GetFiles(ModContentDirectory + dir, "xml") : GatherFilesUnified(dir, "xml");
            DebugResourceLoading(id, files);
            var s = new XmlSerializer(typeof(T));
            return Parallel.Select(files, file => new InfoPair<T>(file, LoadEntity<T>(s, file, id)));
        }
        
        class UIDEntityInfo<T> : InfoPair<T> where T : class
        {
            public readonly string UID;
            public UIDEntityInfo(FileInfo info, T entity, string uid) : base(info, entity)
            {
                UID = uid;
            }
            public void Deconstruct(out FileInfo file, out T entity, out string uid)
            {
                file = Info; entity = Entity; uid = UID;
            }
        }

        /// <summary>
        /// Removes any older duplicate entities by using the FileName as an Unique Identifier
        /// </summary>
        /// <param name="dir">Game directory where to search for items</param>
        /// <param name="id">Debug ID of the LoadEntities</param>
        /// <param name="getUid">Lambda expression for getting the default deserialized UID</param>
        /// <param name="modOnly">If true, only files from ModPath will be loaded</param>
        /// <param name="overwriteUid">if true, then UID will be overwritten by file UID</param>
        static UIDEntityInfo<T>[] LoadUniqueEntitiesByFileUID<T>(
            string dir, string id,
            Func<T, string> getUid,
            bool modOnly = false,
            bool overwriteUid = true) where T : class
        {
            InfoPair<T>[] entities = LoadEntitiesWithInfo<T>(dir, id, modOnly:modOnly);
            Map<string, UIDEntityInfo<T>> unique = new(StringComparer.OrdinalIgnoreCase);

            foreach ((FileInfo file, T entity) in entities)
            {
                string uid = string.Intern(getUid(entity));

                // check if UID matches filename
                string fileUid = string.Intern(file.NameNoExt());
                if (uid != fileUid)
                {
                    string overwriting = overwriteUid ? $", overwriting with UID='{fileUid}'" : "";
                    Log.Warning($"{id} UID='{uid}' mismatches FileName='{file.Name}' at {file.RelPath()}{overwriting}");

                    if (overwriteUid) // forcefully fix the UID if allowed, this is a requirement for a lot of templates and prevents duplicate UID-s
                        uid = fileUid;
                }
                
                if (unique.TryGetValue(uid, out UIDEntityInfo<T> previous))
                {
                    Log.Warning($"{id} duplicate UID='{uid}'\n  first: '{previous.Info.RelPath()}'\n  second: '{file.RelPath()}'");
                    // new file is older than previous file? then we discard it completely
                    if (file.LastWriteTimeUtc < previous.Info.LastWriteTimeUtc)
                    {
                        Log.Warning($"{id} discarded old UID='{uid}' '{file}'");
                        continue;
                    }
                }
                
                unique[uid] = new(file, entity, uid); // add new or replace existing older one
            }

            return unique.Values.ToArr();
        }

        static readonly Map<string, Troop> TroopsDict = new();
        static readonly Array<Troop> TroopsList = new();
        static string[] TroopsDictKeys = Empty<string>.Array;

        public static IReadOnlyList<string> TroopTypes => TroopsDictKeys;

        public static Troop[] GetTroopTemplatesFor(Empire e)
            => TroopsList.Filter(t => e.WeCanBuildTroop(t.Name)).Sorted(t => t.ActualCost(e));
        
        public static bool GetTroopTemplate(string troopType, out Troop troop)
        {
            return TroopsDict.TryGetValue(troopType, out troop);
        }

        public static Troop GetTroopTemplate(string troopType)
        {
            if (GetTroopTemplate(troopType, out Troop troop))
                return troop;

            Log.WarningWithCallStack($"Troop {troopType} Template Not found");
            return TroopsList.First;
        }

        public static Troop CreateTroop(string troopType, Empire forOwner)
        {
            TryCreateTroop(troopType, forOwner, out Troop troop);
            return troop;
        }

        public static bool TryCreateTroop(string troopType, Empire forOwner, out Troop troop)
            => TryCreateTroop(troopType, forOwner, DesignFor(troopType, forOwner), out troop);

        static TroopDesign DesignFor(string troopType, Empire owner)
            => owner != null && !owner.IsFaction ? owner.TroopDesignFor(troopType) : PremadeTroopDesign(troopType);

        public static bool TryCreateTroop(TroopDesign design, Empire forOwner, out Troop troop)
        {
            if (design?.Troop == null)
            {
                troop = null;
                return false;
            }
            return TryCreateTroop(design.Troop, forOwner, design, out troop);
        }

        static bool TryCreateTroop(string troopType, Empire forOwner, TroopDesign design, out Troop troop)
        {
            if (!GetTroopTemplate(troopType, out Troop template))
            {
                Log.WarningWithCallStack($"Troop {troopType} Template Not found");
                troop = null;
                return false;
            }

            troop = template.Clone();

            if (forOwner != null)
            {
                troop.WhichFrame = forOwner.Random.Int(1, troop.num_idle_frames - 1);
                troop.SetOwner(forOwner);
                troop.Level = forOwner.data.MinimumTroopLevel;
            }
            troop.FillUnits(design);
            troop.Design = design?.Name;
            return true;
        }

        static Map<string, TroopDesign> TroopDesignsDict = new();
        static Map<string, TroopDesign> FactionTroopDesignsDict = new();

        public static bool GetTroopDesign(string name, out TroopDesign design)
        {
            design = null;
            return name != null && (TroopDesignsDict.TryGetValue(name, out design) || FactionTroopDesignsDict.TryGetValue(name, out design));
        }

        public static TroopDesign PremadeTroopDesign(string troopType)
            => troopType != null && GetTroopTemplate(troopType, out Troop body) ? BasicDesignOf(body) : null;

        // the TroopDesigns design the body names as its BasicDesign (4105)
        static TroopDesign BasicDesignOf(Troop body)
            => GetTroopDesign(body.BasicDesign, out TroopDesign design) && design.Troop == body.Name ? design : null;

        static void LoadTroopDesigns()
        {
            TroopDesignsDict = new();
            FactionTroopDesignsDict = new();
            FileInfo[] files = GatherFilesUnified("TroopDesigns", "troop", alwaysUnify: true, modOnly: ModGroundOnly);
            DebugResourceLoading("LoadTroopDesigns", files);
            for (int i = 0; i < files.Length; ++i)
            {
                string source = files[i].RelPath();
                TroopDesign design = ReadTroopDesign(files[i], source);
                if (design == null || !IsValidTroopDesign(design, source))
                    continue;
                // a body's basic design, the one its BasicDesign names (4105)
                if (TroopsDict[design.Troop].BasicDesign != design.Name)
                {
                    Log.Warning($"Troop design '{design.Name}' at {source} is left out: it is not the BasicDesign of {design.Troop}");
                    continue;
                }
                if (TroopDesignsDict.ContainsKey(design.Name))
                    Log.Warning($"Troop design '{design.Name}' at {source} replaces another design of the same name");
                design.IsPremade = true;
                TroopDesignsDict[design.Name] = design;
            }

            LeaveOutTroopsWithoutADesign(TroopsList, TroopsDict);
            TroopsDictKeys = TroopsDict.Keys.ToArr();
            SetTroopBodyCosts();
            LoadAITroopDesigns(
                GatherFilesUnified(AITroopDesignsFolder, "troop", alwaysUnify: true, modOnly: ModGroundOnly));
            LoadFactionTroopDesigns(
                GatherFilesUnified(FactionTroopDesignsFolder, "troop", alwaysUnify: true, modOnly: ModGroundOnly));
            for (int i = 0; i < MinorEmpires.Count; ++i)
                WarnOfFactionTroopDesigns((EmpireData)MinorEmpires[i]);
            LoadPlayerTroopDesigns();
        }

        public const string AITroopDesignsFolder = "GroundUnitsDesigns";
        public const string FactionTroopDesignsFolder = "FactionTroopDesigns";

        // a mod that turns vanilla's ground content off loads only its own (4088)
        static bool ModGroundOnly => GlobalStats.HasMod && !GlobalStats.Defaults.Mod.UseVanillaGround;

        internal static void LoadFactionTroopDesigns(FileInfo[] files)
        {
            DebugResourceLoading("LoadFactionTroopDesigns", files);
            for (int i = 0; i < files.Length; ++i)
            {
                string source = files[i].RelPath();
                TroopDesign design = ReadTroopDesign(files[i], source);
                if (design == null || !IsValidTroopDesign(design, source))
                    continue;
                if (FindTroopDesignIgnoringCase(design.Name) != null)
                {
                    Log.Warning($"Troop design '{design.Name}' at {source} is left out: another design has that name");
                    continue;
                }
                design.IsFactionDesign = true;
                design.Obsolete = false;
                design.IsDefault = false;
                FactionTroopDesignsDict[design.Name] = design;
            }
        }

        internal static int WarnOfFactionTroopDesigns(EmpireData empire)
        {
            int warnings = 0;
            if ((empire.IsPirateFaction || empire.IsRemnantFaction) && empire.FactionInfantryDesigns.IsEmpty)
            {
                Log.Warning($"Faction '{empire.Name}' lists no FactionInfantryDesigns, so its ships carry the squads of its best troop");
                ++warnings;
            }
            warnings += WarnOfMissingDesigns(empire, empire.FactionInfantryDesigns, vehicles: false);
            warnings += WarnOfMissingDesigns(empire, empire.FactionVehicleDesigns, vehicles: true);
            return warnings;
        }

        static int WarnOfMissingDesigns(EmpireData empire, Array<string> names, bool vehicles)
        {
            int warnings = 0;
            for (int i = 0; i < names.Count; ++i)
            {
                if (!GetTroopDesign(names[i], out TroopDesign design))
                {
                    Log.Warning($"Faction '{empire.Name}' lists the troop design '{names[i]}', which does not exist");
                    ++warnings;
                }
                else if (GetTroopTemplate(design.Troop, out Troop body) && body.IsVehicle != vehicles)
                {
                    Log.Warning($"Faction '{empire.Name}' lists the troop design '{names[i]}' among its {(vehicles ? "vehicles" : "infantry")}, but it is not one");
                    ++warnings;
                }
            }
            return warnings;
        }

        internal static void LoadAITroopDesigns(FileInfo[] files)
        {
            DebugResourceLoading("LoadAITroopDesigns", files);
            for (int i = 0; i < files.Length; ++i)
            {
                string source = files[i].RelPath();
                TroopDesign design = ReadTroopDesign(files[i], source);
                if (design == null || !IsValidTroopDesign(design, source))
                    continue;
                TroopDesign existing = FindTroopDesignIgnoringCase(design.Name);
                if (existing is { IsAIDesign: false })
                {
                    Log.Warning($"Troop design '{design.Name}' at {source} is left out: a premade design has that name");
                    continue;
                }
                if (existing != null)
                {
                    Log.Warning($"Troop design '{design.Name}' at {source} replaces another design of the same name");
                    TroopDesignsDict.Remove(existing.Name);
                }
                design.IsAIDesign = true;
                design.Obsolete = false;
                design.IsDefault = false;
                TroopDesignsDict[design.Name] = design;
            }
        }

        internal static string PlayerTroopDesignsFolderForTesting;

        internal static string PlayerTroopDesignsFolder
            => PlayerTroopDesignsFolderForTesting ?? (GlobalStats.IsUnitTest ? null : Dir.StarDriveAppData + "/Saved Troop Designs");

        internal static void LoadPlayerTroopDesigns()
        {
            string folder = PlayerTroopDesignsFolder;
            if (folder == null)
                return;
            FileInfo[] files = Dir.GetFilesNoSub(folder, "troop");
            for (int i = 0; i < files.Length; ++i)
            {
                string source = files[i].FullName;
                TroopDesign design = ReadTroopDesign(files[i], source);
                if (design == null)
                    continue;
                if (!design.IsValidForCurrentMod)
                {
                    Log.Info($"Troop design '{design.Name}' at {source} [Mod:{design.ModName}] is left out of {GlobalStats.ModOrVanillaName}");
                    continue;
                }
                if (!IsValidTroopDesign(design, source))
                    continue;
                if (FindTroopDesignIgnoringCase(design.Name) is TroopDesign existing)
                {
                    Log.Warning(existing.IsPlayerDesign
                        ? $"Troop design '{design.Name}' at {source} is left out: {existing.Source?.FullName} has that name"
                        : $"Troop design '{design.Name}' at {source} is left out: a design of the game has that name");
                    continue;
                }
                design.IsPlayerDesign = true;
                design.Source = files[i];
                if (design.Obsolete)
                    design.IsDefault = false;
                if (design.IsDefault && HasPlayerDefault(design.Troop))
                {
                    Log.Warning($"Troop design '{design.Name}' at {source} is not a default: another {design.Troop} design is");
                    design.IsDefault = false;
                }
                TroopDesignsDict[design.Name] = design;
            }
        }

        static bool HasPlayerDefault(string body)
        {
            foreach (TroopDesign design in TroopDesignsDict.Values)
                if (design.IsPlayerDesign && design.IsDefault && design.Troop == body)
                    return true;
            return false;
        }

        static TroopDesign FindTroopDesignIgnoringCase(string name)
        {
            foreach (TroopDesign design in TroopDesignsDict.Values)
                if (string.Equals(design.Name, name, StringComparison.OrdinalIgnoreCase))
                    return design;
            foreach (TroopDesign design in FactionTroopDesignsDict.Values)
                if (string.Equals(design.Name, name, StringComparison.OrdinalIgnoreCase))
                    return design;
            return null;
        }

        static readonly string[] DeviceNames =
        {
            "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        static bool IsDeviceName(string name)
        {
            int dot = name.IndexOf('.');
            string stem = (dot >= 0 ? name.Substring(0, dot) : name).TrimEnd();
            for (int i = 0; i < DeviceNames.Length; ++i)
                if (string.Equals(stem, DeviceNames[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public static bool IsUsableTroopDesignName(string name)
        {
            if (name.IsEmpty() || name.Trim().Length != name.Length || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return false;
            for (int i = 0; i < name.Length; ++i)
                if (name[i] < ' ' || name[i] > '~')
                    return false;
            if (IsDeviceName(name))
                return false;
            TroopDesign existing = FindTroopDesignIgnoringCase(name);
            return existing == null || existing.IsPlayerDesign && existing.Name == name;
        }

        public static IReadOnlyCollection<TroopDesign> TroopDesigns => TroopDesignsDict.Values;

        internal static object TroopDesignsVersion => TroopDesignsDict;

        public static bool SaveTroopDesign(TroopDesign design)
        {
            string folder = PlayerTroopDesignsFolder;
            if (folder == null || design == null || !IsUsableTroopDesignName(design.Name) || !IsValidTroopDesign(design, design.Name))
                return false;

            TroopDesign saved = design.Clone();
            saved.ModName = TroopDesign.FileText(GlobalStats.ModName);
            saved.IsPlayerDesign = true;
            saved.IsPremade = false;
            saved.IsAIDesign = false;
            TroopDesignsDict.TryGetValue(saved.Name, out TroopDesign old);
            saved.Obsolete = saved.Obsolete && !saved.IsDefault && old is { IsPlayerDesign: true, Obsolete: true };
            if (!saved.SurvivesSave())
            {
                Log.Warning($"Troop design '{saved.Name}' is not saved: its file would not read back the same");
                return false;
            }
            FileInfo file = old?.Source != null
                ? old.Source
                : FreeTroopDesignFile(folder, saved.Name);
            if (file == null)
            {
                Log.Warning($"Troop design '{saved.Name}' is not saved: no free file name in {folder}");
                return false;
            }
            try
            {
                saved.Save(file);
            }
            catch (Exception e)
            {
                Log.Error(e, $"Failed to save troop design '{saved.Name}' to {file.FullName}");
                return false;
            }
            saved.Source = file;
            SetTroopDesign(saved);
            if (saved.IsDefault)
                ClearOtherDefaults(saved);
            return true;
        }

        public static bool SetTroopDesignObsolete(TroopDesign design, bool obsolete)
        {
            if (design?.Name == null || !TroopDesignsDict.TryGetValue(design.Name, out TroopDesign current)
                || !current.IsPlayerDesign || current.Source == null)
                return false;
            if (current.Obsolete == obsolete)
                return true;
            TroopDesign changed = current.Clone();
            changed.Obsolete = obsolete;
            if (obsolete)
                changed.IsDefault = false;
            try
            {
                changed.Save(changed.Source);
            }
            catch (Exception e)
            {
                Log.Error(e, $"Failed to save troop design '{changed.Name}' to {changed.Source.FullName}");
                return false;
            }
            SetTroopDesign(changed);
            return true;
        }

        static void ClearOtherDefaults(TroopDesign kept)
        {
            foreach (TroopDesign design in TroopDesignsDict.Values)
            {
                if (design == kept || !design.IsPlayerDesign || !design.IsDefault || design.Troop != kept.Troop)
                    continue;
                TroopDesign cleared = design.Clone();
                cleared.IsDefault = false;
                try
                {
                    cleared.Save(cleared.Source);
                }
                catch (Exception e)
                {
                    Log.Error(e, $"Failed to clear the default of troop design '{design.Name}' at {design.Source?.FullName}");
                }
                SetTroopDesign(cleared);
            }
        }

        static void SetTroopDesign(TroopDesign design)
        {
            var designs = new Map<string, TroopDesign>(TroopDesignsDict);
            designs[design.Name] = design;
            TroopDesignsDict = designs;
        }

        static void RemoveTroopDesign(string name)
        {
            var designs = new Map<string, TroopDesign>(TroopDesignsDict);
            designs.Remove(name);
            TroopDesignsDict = designs;
        }

        static FileInfo FreeTroopDesignFile(string folder, string name)
        {
            for (int n = 1; n <= 1000; ++n)
            {
                var file = new FileInfo(n == 1 ? $"{folder}/{name}.troop" : $"{folder}/{name} ({n}).troop");
                if (!file.Exists && !IsTroopDesignSource(file))
                    return file;
            }
            return null;
        }

        static bool IsTroopDesignSource(FileInfo file)
        {
            foreach (TroopDesign design in TroopDesignsDict.Values)
                if (design.Source != null && string.Equals(design.Source.FullName, file.FullName, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public static bool DeleteTroopDesign(string name)
        {
            if (name == null || !TroopDesignsDict.TryGetValue(name, out TroopDesign design) || !design.IsPlayerDesign)
                return false;
            if (design.Source != null)
            {
                try
                {
                    design.Source.Refresh();
                    if (design.Source.Exists)
                        design.Source.Delete();
                }
                catch (Exception e)
                {
                    Log.Error(e, $"Failed to delete troop design '{name}' at {design.Source.FullName}");
                    return false;
                }
            }
            RemoveTroopDesign(name);
            return true;
        }

        static readonly Map<string, float> TroopBodyCosts = new();

        internal static void SetTroopBodyCosts()
        {
            TroopBodyCosts.Clear();
            for (int i = 0; i < TroopsList.Count; ++i)
            {
                Troop troop = TroopsList[i];
                float body = BodyCostOf(troop);
                if (body <= 0f && troop.Cost > 0f)
                    Log.Warning($"Troop '{troop.Name}' costs {troop.Cost}, no more than its premade design's gear: its body costs 0");
                TroopBodyCosts[troop.Name] = body;
            }
        }

        static float BodyCostOf(Troop template)
            => Math.Max(template.Cost - DesignGearCost(BasicDesignOf(template), template), 0f);

        public static float TroopBodyCost(string troopType)
        {
            if (troopType == null)
                return 0f;
            if (TroopBodyCosts.TryGetValue(troopType, out float cost))
                return cost;
            return GetTroopTemplate(troopType, out Troop template) ? BodyCostOf(template) : 0f;
        }

        public static float GearCost(string weapon)
            => GetGroundWeapon(weapon, out IWeaponTemplate w) ? w.GroundCost : 0f;

        public static float PieceCost(string piece)
            => GetGroundGear(piece, out GroundGear g) ? g.GroundCost : 0f;

        static bool CarriedBefore(TroopDesign design, string weapon, int figure)
        {
            for (int i = 0; i < figure; ++i)
                if (design.WeaponOf(i) == weapon)
                    return true;
            return false;
        }

        static float DesignGearCost(TroopDesign design, Troop body)
        {
            if (design == null)
                return 0f;
            float items = 0f;
            for (int i = 0; i < body.SquadSize; ++i)
            {
                int figure = body.FigureOf(i);
                for (int s = 0; s < body.WeaponSlotCount; ++s)
                    items += GearCost(design.WeaponAt(figure, s));
                for (int s = 0; s < body.GearSlotCount; ++s)
                    items += PieceCost(design.GearAt(figure, s));
            }
            return items;
        }

        public static bool TroopDesignCannotMove(TroopDesign design)
        {
            if (design?.Troop == null || !GetTroopTemplate(design.Troop, out Troop body) || !(body.UnitSpeed > 0f))
                return false;
            for (int figure = 0; figure < body.Figures; ++figure)
                if (!(TeamSpeed(design, body, figure) > 0f))
                    return true;
            return false;
        }

        public static bool TroopDesignSlowerThan(TroopDesign design, float least)
        {
            if (design?.Troop == null || !GetTroopTemplate(design.Troop, out Troop body))
                return false;
            for (int figure = 0; figure < body.Figures; ++figure)
                if (TeamSpeed(design, body, figure) < least)
                    return true;
            return false;
        }

        static float TeamSpeed(TroopDesign design, Troop body, int figure)
        {
            bool airborne = body.IsAirborne;
            float speed = body.UnitSpeed;
            for (int s = 0; s < body.WeaponSlotCount; ++s)
                if (GetGroundWeapon(design.WeaponAt(figure, s), out IWeaponTemplate weapon))
                    speed += WeaponTemplate.GroundSpeedOn(weapon, airborne);
            for (int s = 0; s < body.GearSlotCount; ++s)
                if (GetGroundGear(design.GearAt(figure, s), out GroundGear piece))
                    speed += piece.SpeedOn(airborne);
            return speed;
        }

        public static float TroopDesignCost(TroopDesign design)
        {
            if (design?.Troop == null || !GetTroopTemplate(design.Troop, out Troop body))
                return 0f;
            return TroopBodyCost(design.Troop) + DesignGearCost(design, body);
        }

        internal static TroopDesign ReadTroopDesign(FileInfo file, string source)
        {
            try
            {
                return TroopDesign.Parse(file);
            }
            catch (Exception e)
            {
                Log.Warning($"Failed to parse troop design '{source}': {e.Message}");
                return null;
            }
        }

        internal static void LeaveOutTroopsWithoutADesign(Array<Troop> troops, Map<string, Troop> byName)
        {
            for (int i = troops.Count - 1; i >= 0; --i)
            {
                Troop troop = troops[i];
                if (BasicDesignOf(troop) != null)
                    continue;

                Log.Warning(troop.BasicDesign.IsEmpty()
                    ? $"Troop '{troop.Name}' is left out: it names no BasicDesign"
                    : $"Troop '{troop.Name}' is left out: TroopDesigns has no design named '{troop.BasicDesign}' with Troop={troop.Name}");
                byName.Remove(troop.Name);
                troops.RemoveAt(i);
            }
        }

        internal static bool IsValidTroopDesign(TroopDesign design, string source)
        {
            if (design.Troop.IsEmpty() || !TroopsDict.ContainsKey(design.Troop))
            {
                Log.Warning($"Troop design '{design.Name}' at {source}: troop type '{design.Troop}' does not exist");
                return false;
            }
            Troop body = TroopsDict[design.Troop];
            if (design.Weapons.Length > body.Figures || design.Gear.Length > body.Figures
                || design.Ranges.Length > body.Figures || design.BackAway.Length > body.Figures)
            {
                Log.Warning($"Troop design '{design.Name}' at {source} lists more figures than a {design.Troop} squad's {body.Figures}");
                return false;
            }
            bool anyDamage = false;
            for (int i = 0; i < body.Figures; ++i)
            {
                string uid = design.WeaponOf(i);
                if (uid == null)
                {
                    Log.Warning($"Troop design '{design.Name}' at {source}: figure {i + 1} carries no weapon");
                    return false;
                }
                if (!GroundWeaponsDict.TryGetValue(uid, out IWeaponTemplate w))
                {
                    Log.Warning($"Troop design '{design.Name}' at {source}: ground weapon '{uid}' does not exist");
                    return false;
                }
                if (!GroundWeaponFits(body, w))
                {
                    Log.Warning($"Troop design '{design.Name}' at {source}: a {design.Troop} cannot carry '{uid}' ({GroundFight.GroundKindLetters(w.GroundMount)})");
                    return false;
                }
                if (!TroopDesign.IsRange(design.Ranges.Length > i ? design.Ranges[i] : null))
                {
                    Log.Warning($"Troop design '{design.Name}' at {source}: figure {i + 1} has range '{design.Ranges[i]}', expected Close or {TroopDesign.MaxRange}");
                    return false;
                }
                if (!TroopDesign.IsBackAway(design.BackAway.Length > i ? design.BackAway[i] : null))
                {
                    Log.Warning($"Troop design '{design.Name}' at {source}: figure {i + 1} has BackAway '{design.BackAway[i]}', expected Yes or {TroopDesign.HoldsGroundText}");
                    return false;
                }
                if (w.HitChance <= 0f || !WeaponTemplate.DealsGroundDamage(w))
                {
                    if (!CarriedBefore(design, uid, i))
                        Log.Warning($"Troop design '{design.Name}' at {source}: ground weapon '{uid}' does no damage, so its units rate 0 and the AI never lands them");
                }
                else
                {
                    anyDamage = true;
                }
            }
            for (int i = 0; i < body.Figures; ++i)
            {
                if (!IsValidPiece(design, source, body, design.GearOf(i)))
                    return false;
            }
            if (!HasValidMoreSlots(design, source, body, ref anyDamage))
                return false;
            if (!anyDamage)
            {
                Log.Warning($"Troop design '{design.Name}' at {source}: none of its weapons does damage, so its squads could never win a fight");
                return false;
            }
            return true;
        }

        static int MostSlotsListed(string[][] slots)
        {
            int most = 0;
            for (int i = 0; i < slots.Length; ++i)
            {
                string[] items = slots[i];
                if (items == null)
                    continue;
                for (int s = items.Length - 1; s >= 0; --s)
                {
                    if (items[s].NotEmpty())
                    {
                        most = Math.Max(most, s + 1);
                        break;
                    }
                }
            }
            return most;
        }

        static bool HasValidMoreSlots(TroopDesign design, string source, Troop body, ref bool anyDamage)
        {
            if (design.MoreWeapons.Length > body.Figures || design.MoreGear.Length > body.Figures)
            {
                Log.Warning($"Troop design '{design.Name}' at {source} lists more figures than a {design.Troop} squad's {body.Figures}");
                return false;
            }
            if (1 + MostSlotsListed(design.MoreWeapons) > body.WeaponSlotCount)
            {
                Log.Warning($"Troop design '{design.Name}' at {source} lists more weapons per team than a {design.Troop}'s {body.WeaponSlotCount} weapon slots");
                return false;
            }
            if (1 + MostSlotsListed(design.MoreGear) > body.GearSlotCount)
            {
                Log.Warning($"Troop design '{design.Name}' at {source} lists more gear per team than a {design.Troop}'s {body.GearSlotCount} gear slots");
                return false;
            }
            for (int i = 0; i < body.Figures; ++i)
            {
                for (int s = 1; s < body.WeaponSlotCount; ++s)
                {
                    string uid = design.WeaponAt(i, s);
                    if (uid == null)
                        continue;
                    if (!GroundWeaponsDict.TryGetValue(uid, out IWeaponTemplate w))
                    {
                        Log.Warning($"Troop design '{design.Name}' at {source}: ground weapon '{uid}' does not exist");
                        return false;
                    }
                    if (!GroundWeaponFits(body, w))
                    {
                        Log.Warning($"Troop design '{design.Name}' at {source}: a {design.Troop} cannot carry '{uid}' ({GroundFight.GroundKindLetters(w.GroundMount)})");
                        return false;
                    }
                    if (w.HitChance > 0f && WeaponTemplate.DealsGroundDamage(w))
                        anyDamage = true;
                    else if (i == 0 || design.WeaponAt(i - 1, s) != uid)
                        Log.Warning($"Troop design '{design.Name}' at {source}: ground weapon '{uid}' does no damage, so the slot it fills adds nothing");
                }
                for (int s = 1; s < body.GearSlotCount; ++s)
                {
                    string uid = design.GearAt(i, s);
                    if (!IsValidPiece(design, source, body, uid))
                        return false;
                    for (int before = 0; uid != null && before < s; ++before)
                    {
                        string other = design.GearAt(i, before);
                        if (other == uid)
                        {
                            Log.Warning($"Troop design '{design.Name}' at {source}: figure {i + 1} carries '{uid}' twice; each gear piece goes on once");
                            return false;
                        }
                        if (other != null && GroundGearDict.TryGetValue(uid, out GroundGear piece) && GroundGearDict.TryGetValue(other, out GroundGear worn)
                            && piece.SameGroup(worn))
                        {
                            Log.Warning($"Troop design '{design.Name}' at {source}: figure {i + 1} carries '{other}' and '{uid}', both {piece.Group}; a unit wears one piece of each group");
                            return false;
                        }
                    }
                }
            }
            return true;
        }

        static void CheckJets(Troop troop, string source)
        {
            if (troop.JetColor.NotEmpty())
            {
                if (Troop.TryParseRgb(troop.JetColor, out var tint))
                    troop.JetTint = tint;
                else
                    Log.Warning($"Troop type '{troop.Name}' at {source} sets JetColor '{troop.JetColor}', which is not R,G,B with each from 0 to 255; its jets are orange");
            }
            if ((troop.JetPoints != null || troop.JetColor.NotEmpty()) && !troop.IsAirborne)
                Log.Warning($"Troop type '{troop.Name}' at {source} sets its jets, but only an airborne vehicle has them");
        }

        static void CheckUnitSpeed(Troop troop, string source)
        {
            if (float.IsFinite(troop.UnitSpeed) && troop.UnitSpeed >= 0f)
                return;
            Log.Warning($"Troop type '{troop.Name}' at {source} sets UnitSpeed {troop.UnitSpeed.ToString(CultureInfo.InvariantCulture)}, below 0, endless or not a number; its units move at {Troop.DefaultUnitSpeed}");
            troop.UnitSpeed = Troop.DefaultUnitSpeed;
        }

        static void WarnAboutSlots(Troop troop, string source)
        {
            if (troop.Airborne && !troop.IsVehicle)
                Log.Warning($"Troop type '{troop.Name}' at {source} is Airborne, but only a vehicle can be; it fights on the ground");
            if (!troop.IsVehicle && troop.WeaponSlots > 1)
                Log.Warning($"Troop type '{troop.Name}' at {source} sets WeaponSlots, but a soldier carries one weapon; it keeps one");
            else if (troop.WeaponSlots > troop.WeaponSlotLimit)
                Log.Warning($"Troop type '{troop.Name}' at {source} sets more than {troop.WeaponSlotLimit} weapon slots; it gets that many");
            if (troop.GearSlots > troop.GearSlotLimit)
                Log.Warning($"Troop type '{troop.Name}' at {source} sets more than {troop.GearSlotLimit} equipment slots; it gets that many");
        }

        static bool IsValidPiece(TroopDesign design, string source, Troop body, string uid)
        {
            if (uid == null)
                return true;
            if (!GroundGearDict.TryGetValue(uid, out GroundGear piece))
            {
                Log.Warning($"Troop design '{design.Name}' at {source}: piece '{uid}' does not exist");
                return false;
            }
            if (!piece.Fits(body))
            {
                Log.Warning($"Troop design '{design.Name}' at {source}: a {design.Troop} cannot wear '{uid}' ({GroundFight.GroundKindLetters(piece.GroundMount)})");
                return false;
            }
            return true;
        }

        public static bool GroundWeaponFits(Troop body, IWeaponTemplate weapon) => (weapon.GroundMount & body.MountKind) != 0;

        static HashSet<string> TroopsTechsUnlock;

        public static bool AnyTechUnlocksTroop(string troop) => TroopsTechsUnlock?.Contains(troop) != false;

        static HashSet<string> TroopsUnlockedByTechs()
        {
            var troops = new HashSet<string>();
            foreach (Technology tech in TechTree.Values)
                for (int i = 0; i < tech.TroopsUnlocked.Count; ++i)
                    troops.Add(tech.TroopsUnlocked[i].Name);
            return troops;
        }

        internal static void AddTroopDesignForTesting(TroopDesign design) => SetTroopDesign(design);
        internal static void RemoveTroopDesignForTesting(string name) => RemoveTroopDesign(name);

        static void LoadTroops()
        {
            TroopsDict.Clear();
            TroopsList.Clear();
            foreach (var pair in LoadEntitiesWithInfo<Troop>("Troops", "LoadTroops", modOnly: ModGroundOnly))
            {
                Troop troop = pair.Entity;
                troop.Name = pair.Info.NameNoExt();
                troop.Type = pair.Info.NameNoExt();
                WarnAboutSlots(troop, pair.Info.RelPath());
                CheckJets(troop, pair.Info.RelPath());
                CheckUnitSpeed(troop, pair.Info.RelPath());
                TroopsDict[troop.Name] = troop;
                TroopsList.Add(troop);

                SetGroundHP(troop);
            }
            TroopsDictKeys = TroopsDict.Keys.ToArr();
        }

        internal static void SetGroundHP(Troop body)
        {
            if (body.UnitHP <= 0f)
                body.UnitHP = !body.IsVehicle ? Troop.DefaultSoldierHP : body.Airborne ? Troop.DefaultAirborneHP : Troop.DefaultVehicleHP;
            body.UnitHP *= Troop.HPScale;
        }

        internal static void ScaleGroundHP(GroundGear piece)
        {
            piece.ShieldPowerMax *= Troop.HPScale;
            piece.ShieldRechargeRate *= Troop.HPScale;
            piece.ShieldRechargeCombatRate *= Troop.HPScale;
            piece.HealPerSecond *= Troop.HPScale;
        }

        internal static void ScaleGroundHP(Building b) => b.GroundHP *= Troop.HPScale;

        public static MarkovNameGenerator GetRandomNames(Empire empire)
        {
            return GetNameGenerator($"NameGenerators/spynames_{empire?.PortraitName}.txt");
        }

        public static MarkovNameGenerator GetNameGenerator(string relativePath)
        {
            var nameFile = GetModOrVanillaFile(relativePath);
            if (nameFile == null) return null;
            return new MarkovNameGenerator(nameFile.OpenText().ReadToEnd());
        }

        static void DeleteShipFromDir(string dir, string shipName)
        {
            var info = new FileInfo(Path.Combine(dir, shipName + ".design"));
            if (info.Exists)
            {
                info.Delete();
                Log.Info($"Deleted {info.FullName}");
            }
        }

        // Refactored by RedFox
        public static void DeleteShip(UniverseState us, string shipName)
        {
            string appData = Dir.StarDriveAppData;
            DeleteShipFromDir(appData + "/Saved Designs", shipName);
            DeleteShipFromDir(appData + "/WIP", shipName);

            IShipDesign design = Ships.GetDesign(shipName, throwIfError: false);
            Ships.Delete(shipName);

            if (design != null)
            {
                foreach (Empire e in us.Empires)
                    if (e.RemoveBuildableShip(design))
                        e.UpdateShipsWeCanBuild();
                us.Player?.ShipDesignsChanged();
            }
        }

        //////////////////////////////////////////////////////////////////////////////////////////

        public static Array<FileInfo> GetAllXnbModelFiles(string folder)
        {
            return RootContent.RawContent.GetAllXnbModelFiles(folder);
        }

        //////////////////////////////////////////////////////////////////////////////////////////

        public static void CreateCoreGfxResources()
        {
            WhitePixel = new Texture2D(RootContent.Device, 1, 1, false, SurfaceFormat.Color);
            WhitePixel.SetData(new []{ Color.White });

            // Phase 3.7 step 4 (Phase A): pre-load the MeshLighting MGFX bytes
            // before the first LightingEffect ctor fires. Path resolution goes
            // through RawContentLoader to honor the standard mods / vanilla
            // search order.
            string meshLightingPath = RawContentLoader.GetContentPath("Effects/MeshLighting.mgfxo");
            if (!Ship_Game.Graphics.Scene.LightingEffect.TryLoadShared(meshLightingPath))
            {
                Log.Warning($"LightingEffect: MeshLighting.mgfxo not found at '{meshLightingPath}'. Mesh rendering will fail until the .mgfxo ships.");
            }

            // Phase 3.10.B.5: skinned variant. Optional — static-only scenes
            // never construct SkinnedEffect, so a missing .mgfxo is logged but
            // not fatal. Skinned ships will silently fall back to the static
            // path (no animation) until the file ships.
            string skinnedPath = RawContentLoader.GetContentPath("Effects/SkinnedEffect.mgfxo");
            if (!Ship_Game.Graphics.Scene.SkinnedLightingEffect.TryLoadShared(skinnedPath))
            {
                Log.Warning($"SkinnedEffect: SkinnedEffect.mgfxo not found at '{skinnedPath}'. Skinned mesh animation will be disabled.");
            }
        }

        public static SubTexture ErrorTexture   => TextureOrNull("NewUI/x_red");
        public static SubTexture InvalidTexture => TextureOrNull("NewUI/invalid");

        // Load texture with its abstract path such as
        // "Explosions/smaller/shipExplosion"
        public static SubTexture TextureOrNull(string textureName)
        {
            if (Textures.TryGetValue(textureName, out SubTexture loaded))
                return loaded;
            loaded = RootContent.LoadSubTexture("Textures/" + textureName);
            Textures[textureName] = loaded; // save even if null
            return loaded;
        }

        // a module icon's sideways (_90) or rear (_180) art, null where it has none; the names are built once per icon
        public static SubTexture OrientedModuleTexture(string iconPath, bool rear)
        {
            if (iconPath == null)
                return null;
            if (!OrientedModuleTextures.TryGetValue(iconPath, out SubTexture[] oriented))
            {
                oriented = [TextureOrNull(iconPath + "_90"), TextureOrNull(iconPath + "_180")];
                OrientedModuleTextures[iconPath] = oriented;
            }
            return oriented[rear ? 1 : 0];
        }

        public static SubTexture TextureOrDefault(string textureName, string defaultTex)
        {
            SubTexture loaded = TextureOrNull(textureName);
            return loaded ?? Texture(defaultTex);
        }

        public static SubTexture Texture(string textureName)
        {
            SubTexture loaded = TextureOrNull(textureName);
            if (loaded != null)
                return loaded;

            Log.WarningWithCallStack($"Texture path not found: '{textureName}' replacing with 'NewUI/x_red'");

            SubTexture errorTexture = ErrorTexture;
            Textures[textureName] = errorTexture; // so we don't get this error again
            return errorTexture;
        }

        public static Texture2D Texture2D(string textureNamePath)
        {
            return RootContent.Load<Texture2D>("Textures/" + textureNamePath);
        }

        public static bool TextureLoaded(string texturePath)
        {
            return Textures.ContainsKey(texturePath);
        }

        public static SubTexture ProjTexture(string texturePath)
        {
            if (ProjTextDict.TryGetValue(texturePath, out Texture2D proj))
                return new SubTexture(texturePath, proj, texturePath);
            return RootContent.DefaultTexture();
        }

        public static FileInfo[] GatherTextureFiles(string dir, bool recursive)
        {
            string[] extensions = { "png", "gif", "jpg", "xnb", "dds" };
            var allFiles = new Array<FileInfo>();
            foreach (string ext in extensions)
            {
                allFiles.AddRange(GatherFilesUnified(dir, ext, recursive: recursive));
            }
            return allFiles.ToArray();
        }

        // Any non-trivial 3D-models can't handle texture atlases
        // It's a significant limitation :(
        // This is a HACK to circumvent the issue
        public static readonly HashSet<string> AtlasExcludeTextures = new HashSet<string>(new[]
        {
            "Atmos", "clouds"
        });
        public static readonly HashSet<string> AtlasExcludeFolder = new HashSet<string>(new[]
        {
            "Beams", "Ships", "Model/Projectiles/textures"
        });
        // For these Atlases, quality suffers too much, so compression is forbidden
        public static readonly HashSet<string> AtlasNoCompressFolders = new HashSet<string>(new []
        {
            "NewUI", "EmpireTopBar", "Popup", "ResearchMenu", "ExtensionIcons"
        });

        // Atlases whose nopack Color+alpha textures need lossless alpha (PNG cache).
        // DXT5 alpha is 8-level-per-4x4-block — fine for noisy game art (planet
        // surfaces, suns, nebulas) but produces visible banding on smooth UI alpha
        // gradients. UI/node (FOW sensor-circle outer ring) was the original §4.6 #7
        // trigger. Other atlases default to DXT5 (much faster encoding, matches
        // pre-migration cache size). Add new folders here only if alpha banding
        // shows up elsewhere.
        public static readonly HashSet<string> AtlasLosslessAlphaFolders = new HashSet<string>(new []
        {
            "UI"
        });

        static TextureAtlas LoadAtlas(string folder)
        {
            var atlas = RootContent.LoadTextureAtlas(folder, useAssetCache: true);
            if (atlas == null) Log.Error($"LoadAtlas {folder} failed");
            return atlas;
        }

        // This is just to speed up initial atlas generation and avoid noticeable framerate hiccups
        static void LoadTextureAtlases()
        {
            // these are essential for main menu, so we load them as blocking
            string[] atlases =
            {
                "Textures",
                "Textures/GameScreens", "Textures/MMenu",
                "Textures/EmpireTopBar", "Textures/NewUI"
            };
            Parallel.ForEach(atlases, atlas => LoadAtlas(atlas));
        }

        static void LoadNonEssentialAtlases(TaskResult task)
        {
            Stopwatch s = Stopwatch.StartNew();
            // these are non-critical and can be loaded in background
            var atlases = new[]
            {
                // Main Menu
                "Textures/Races",     // NewGame screen
                "Textures/UI",        // NewGame screen
                "Textures/ShipIcons", // LoadGame screen
                "Textures/Popup",     // Options screen

                // UniverseScreen
                "Textures/Arcs",
                "Textures/SelectionBox",
                "Textures/Minimap",
                "Textures/Ships",
                "Textures/hqspace",
                "Textures/Suns",
                "Textures/TacticalIcons",
                "Textures/Planets",
                "Textures/PlanetTiles",
                "Textures/Buildings",
                "Textures/ResearchMenu",
                "Textures/TechIcons",
                "Textures/Modules",
                "Textures/TroopIcons",
                "Textures/Portraits",
                "Textures/Ground_UI",
                "Textures/OrderButtons",
            };

            Parallel.ForEach(atlases, atlas =>
            {
                if (task?.IsCancelRequested != true)
                    LoadAtlas(atlas);
            });
            GameLoadingScreen.SetStatus("Click to Continue");
            Log.Write($"LoadAtlases (background) elapsed:{s.Elapsed.TotalMilliseconds}ms  Total Parallel Tasks: {Parallel.PoolSize}");
        }

        public static ShipModule GetModuleTemplate(string uid) => ModuleTemplates[uid];
        public static bool GetModuleTemplate(string uid, out ShipModule module) => ModuleTemplates.Get(uid, out module);
        public static bool ModuleExists(string uid) => ModuleTemplates.ContainsKey(uid);
        public static IReadOnlyDictionary<string, ShipModule> ShipModules => ModuleTemplates;
        public static ICollection<ShipModule> ShipModuleTemplates => ModuleTemplates.Values;

        public static RacialTraits RaceTraits
            => RacialTraits ??= TryDeserialize<RacialTraits>("RacialTraits/RacialTraits.xml");

        public static DiplomaticTraits DiplomaticTraits
            => DiplomacyTraits ??= TryDeserialize<DiplomaticTraits>("Diplomacy/DiplomaticTraits.xml");

        public static SolarSystemData LoadSolarSystemData(string homeSystemName)
            => TryDeserialize<SolarSystemData>("SolarSystems/" + homeSystemName + ".xml");

        public static SolarSystemData[] LoadRandomSolarSystems()
        {
            return LoadEntities<SolarSystemData>(GatherFilesModOrVanilla("SolarSystems/Random", "xml"), "LoadSolarSystems");
        }

        public static Texture2D LoadRandomLoadingScreen(RandomBase random, GameContentManager transientContent)
        {
            FileInfo[] files = GatherFilesModOrVanilla("LoadingScreen", "xnb");

            FileInfo file = random.Item(files);
            return transientContent.LoadTexture(file);
        }

        // advice is temporary and only sticks around while loading
        public static string LoadRandomAdvice(RandomBase random)
        {
            // Fall back to English when the active language has no (or an empty) Advice.xml,
            // so loading screens never show the raw "Advice.xml missing" placeholder.
            Array<string> adviceList = LoadAdviceFor(GlobalStats.Language.ToString());
            if (adviceList == null && !GlobalStats.IsEnglish)
                adviceList = LoadAdviceFor(Language.English.ToString());

            return adviceList != null ? adviceList[random.InRange(adviceList.Count)] : "Advice.xml missing";

            static Array<string> LoadAdviceFor(string language)
            {
                var list = TryDeserialize<Array<string>>($"Advice/{language}/Advice.xml");
                return list is { Count: > 0 } ? list : null;
            }
        }

        static void LoadArtifacts() // Refactored by RedFox
        {
            foreach (var arts in LoadEntities<Array<Artifact>>("Artifacts", "LoadArtifacts"))
            {
                foreach (Artifact art in arts)
                {
                    art.Name = string.Intern(art.Name);
                    ArtifactsDict[art.Name] = art;
                }
            }
        }

        static readonly Array<Building> BuildingsById = new();

        static bool BuildingExists(int buildingId) => 0 < buildingId && buildingId < BuildingsById.Count;

        static bool BuildingExists(string buildingName) => BuildingsDict.TryGetValue(buildingName, out Building _);

        public static Building GetBuildingTemplate(string whichBuilding)
        {
            if (BuildingsDict.TryGetValue(whichBuilding, out Building template))
                return template;
            throw new($"No building template with UID='{whichBuilding}'");
        }

        public static Building GetBuildingTemplate(int buildingId)
        {
            if (!BuildingExists(buildingId))
                throw new($"No building template with BID={buildingId}");
            return BuildingsById[buildingId];
        }

        public static Building CreateBuilding(Planet p, string whichBuilding) => CreateBuilding(p, GetBuildingTemplate(whichBuilding));
        public static Building CreateBuilding(Planet p, int buildingId) => CreateBuilding(p, GetBuildingTemplate(buildingId));
        public static bool GetBuilding(string whichBuilding, out Building b) => BuildingsDict.Get(whichBuilding, out b);
        public static bool GetBuilding(int buildingId, out Building b)
        {
            if (!BuildingExists(buildingId)) { b = null; return false; }
            else { b = BuildingsById[buildingId]; return true; }
        }

        public static bool TryGetBlueprints(string BlueprintsName, out BlueprintsTemplate blueprintsTemplate) 
            => BlueprintsTemplatesDict.TryGetValue(BlueprintsName, out blueprintsTemplate);

        static void LoadBlueprintsTemplates()
        {
            foreach (FileInfo info in Dir.GetFiles(Dir.StarDriveAppData + "/Colony Blueprints/" + BlueprintsTemplate.CurrentModName, "yaml"))
            {
                BlueprintsTemplate newBlueprintsTemplate = YamlParser.DeserializeOne<BlueprintsTemplate>(info);
                if (newBlueprintsTemplate.ModName == BlueprintsTemplate.CurrentModName)
                {
                    if (BlueprintsValid(newBlueprintsTemplate, out string noBuilding))
                        BlueprintsTemplatesDict.Add(newBlueprintsTemplate.Name, newBlueprintsTemplate);
                    else
                        Log.Warning($"Building name {noBuilding} was not found. Blueprints '{newBlueprintsTemplate.Name}' are not valid.");
                }
            }
        }

        static public bool BlueprintsValid(BlueprintsTemplate template, out string invalidated)
        {
            invalidated = null;
            foreach (string name in template.PlannedBuildings)
            {
                if (!BuildingExists(name))
                {
                    invalidated += name;
                    break;
                }
            }

            return invalidated == null;
        }

        public static void AddBlueprintsTemplate(BlueprintsTemplate template)
        {
            if (TryGetBlueprints(template.Name, out _))
                BlueprintsTemplatesDict[template.Name] = template;
            else
                BlueprintsTemplatesDict.Add(template.Name, template);
        }

        public static BlueprintsTemplate[] GetAllBlueprints()
        {
            return BlueprintsTemplatesDict.Values.Sorted(bp => bp.Name);
        }

        static void LoadBuildings() // Refactored by RedFox
        {
            bool modOnly = GlobalStats.HasMod && !GlobalStats.Defaults.Mod.UseVanillaBuildings;

            UIDEntityInfo<Building>[] buildings = LoadUniqueEntitiesByFileUID<Building>(
                "Buildings", "LoadBuildings", b => b.Name, modOnly:modOnly, overwriteUid:false
            );

            BuildingsById.Resize(buildings.Length + 1);

            int buildingId = 0;
            foreach ((FileInfo _, Building b, string uid) in buildings)
            {
                b.AssignBuildingId(++buildingId);
                ScaleGroundHP(b);
                BuildingsById[b.BID] = b;
                BuildingsDict[uid] = b;
                switch (uid)
                {
                    case "Capital City":      Building.CapitalId          = b.BID; break;
                    case "Outpost":           Building.OutpostId          = b.BID; break;
                    case "Biospheres":        Building.BiospheresId       = b.BID; break;
                    case "Space Port":        Building.SpacePortId        = b.BID; break;
                    case "Terraformer":       Building.TerraformerId      = b.BID; break;
                    case "Fissionables":      Building.FissionablesId     = b.BID; break;
                    case "Mine Fissionables": Building.MineFissionablesId = b.BID; break;
                    case "Fuel Refinery":     Building.FuelRefineryId     = b.BID; break;
                    case "Dormant Volcano":   Building.VolcanoId          = b.BID; break;
                    case "Active Volcano":    Building.ActiveVolcanoId    = b.BID; break;
                    case "Erupting Volcano":  Building.EruptingVolcanoId  = b.BID; break;
                    case "Lava1":             Building.Lava1Id            = b.BID; break;
                    case "Lava2":             Building.Lava2Id            = b.BID; break;
                    case "Lava3":             Building.Lava3Id            = b.BID; break;
                    case "Crater1":           Building.Crater1Id          = b.BID; break;
                    case "Crater2":           Building.Crater2Id          = b.BID; break;
                    case "Crater3":           Building.Crater3Id          = b.BID; break;
                    case "Crater4":           Building.Crater4Id          = b.BID; break;
                }

                if (Building.GroundSlotsOf(b) > 0 && !GroundWeaponsDict.ContainsKey(b.DefaultGroundWeapon ?? ""))
                    Log.Warning($"Building '{b.Name}' has ground weapon slots but its DefaultGroundWeapon '{b.DefaultGroundWeapon}' does not exist");
                if (b.InterceptChance > 0f && Building.GroundSlotsOf(b) == 0)
                    Log.Warning($"Building '{b.Name}' has an InterceptChance but no ground weapons, so it intercepts nothing");
            }
        }

        public static Building CreateBuilding(Planet p, Building template)
        {
            if (template == null)
                throw new NullReferenceException(nameof(template));
            Building newB = template.Clone();
            if (p != null)
                newB.UpdateOffense(p);
            return newB;
        }

        static readonly Map<string, DiplomacyDialog> DiplomacyDialogs = new(StringComparer.OrdinalIgnoreCase);

        public static DiplomacyDialog GetDiplomacyDialog(string dialogName)
        {
            return DiplomacyDialogs[dialogName];
        }

        internal static void LoadDialogs() // Refactored by RedFox
        {
            DiplomacyDialogs.Clear();
            LoadDialogsFor(Language.English);
            if (GlobalStats.HasMod)
                AddVanillaLinesToModDialogs();
            if (!GlobalStats.IsEnglish)
                LoadDialogsFor(GlobalStats.Language);

            static void LoadDialogsFor(Language language)
            {
                string dir = "DiplomacyDialogs/" + language + "/";
                foreach (var pair in LoadEntitiesWithInfo<DiplomacyDialog>(dir, "LoadDialogs"))
                {
                    string nameNoExt = pair.Info.NameNoExt();
                    if (DiplomacyDialogs.TryGetValue(nameNoExt, out DiplomacyDialog english))
                        AddMissingDialogLines(pair.Entity, english);
                    DiplomacyDialogs[nameNoExt] = pair.Entity;
                }
            }
        }

        // a mod's English race dialog takes the lines it lacks from the vanilla file of the same name
        static void AddVanillaLinesToModDialogs()
        {
            const string dir = "DiplomacyDialogs/English/";
            var s = new XmlSerializer(typeof(DiplomacyDialog));
            foreach (FileInfo modFile in Dir.GetFiles(ModContentDirectory + dir, "xml"))
            {
                var vanillaFile = new FileInfo("Content/" + dir + modFile.Name);
                if (!vanillaFile.Exists || !DiplomacyDialogs.TryGetValue(modFile.NameNoExt(), out DiplomacyDialog modDialog))
                    continue;

                Array<string> added = AddMissingDialogLines(modDialog, LoadEntity<DiplomacyDialog>(s, vanillaFile, "LoadDialogs"));
                if (added.NotEmpty)
                    Log.Warning($"{modFile.RelPath()} lacks {added.Count} dialog lines that vanilla has, so they show the vanilla English text: {string.Join(", ", added)}");
            }
        }

        // returns the dialog types added
        static Array<string> AddMissingDialogLines(DiplomacyDialog dialog, DiplomacyDialog fallback)
        {
            var added = new Array<string>();
            if (fallback.Dialogs == null)
                return added;

            dialog.Dialogs ??= new();
            var present = new HashSet<string>();
            foreach (DialogLine line in dialog.Dialogs)
                present.Add(line.DialogType);
            foreach (DialogLine line in fallback.Dialogs)
            {
                if (!present.Contains(line.DialogType))
                {
                    dialog.Dialogs.Add(line);
                    added.AddUnique(line.DialogType);
                }
            }
            return added;
        }

        static readonly Array<IEmpireData> Empires      = new Array<IEmpireData>();
        static readonly Array<IEmpireData> MajorEmpires = new Array<IEmpireData>();
        static readonly Array<IEmpireData> MinorEmpires = new Array<IEmpireData>(); // IsFactionOrMinorRace

        public static IReadOnlyList<IEmpireData> AllRaces   => Empires;
        public static IReadOnlyList<IEmpireData> MajorRaces => MajorEmpires;
        public static IReadOnlyList<IEmpireData> MinorRaces => MinorEmpires;

        public static IEmpireData FindEmpire(string nameOrArchetype)
        {
            return Empires.Find(e => e.ArchetypeName.Contains(nameOrArchetype)
                                  || e.Name.Contains(nameOrArchetype));
        }

        // Humans first, factions last, the rest alphabetically; ties keep the load order
        internal static void SortRaces(Array<IEmpireData> races)
        {
            static int Group(IEmpireData e) => e.ArchetypeName == "Human" ? 0 : e.IsFactionOrMinorRace ? 2 : 1;

            IEmpireData[] loadOrder = races.ToArray();
            races.Sort((a, b) =>
            {
                int byGroup = Group(a).CompareTo(Group(b));
                if (byGroup != 0)
                    return byGroup;
                int byArchetype = string.Compare(a.ArchetypeName, b.ArchetypeName, StringComparison.OrdinalIgnoreCase);
                return byArchetype != 0 ? byArchetype : System.Array.IndexOf(loadOrder, a).CompareTo(System.Array.IndexOf(loadOrder, b));
            });
        }

        internal static void LoadEmpires() // Refactored by RedFox
        {
            Empires.Clear();
            MajorEmpires.Clear();
            MinorEmpires.Clear();
            
            bool modOnly = GlobalStats.HasMod
                && (GlobalStats.Defaults.Mod.DisableDefaultRaces || !GlobalStats.Defaults.Mod.UseVanillaRaces);

            Empires.AddRange(LoadEntities<EmpireData>("Races", "LoadEmpires", modOnly: modOnly));
            SortRaces(Empires);

            foreach (IEmpireData e in Empires)
            {
                if (e.IsFactionOrMinorRace)
                    MinorEmpires.Add(e);
                else
                    MajorEmpires.Add(e);

                // HACK: Fix empires with invalid ShipType
                RacialTrait t = ((EmpireData)e).Traits;
                if (t.ShipType.IsEmpty())
                {
                    t.ShipType = e.Singular;
                    Log.Warning($"Empire '{e.Name}' invalid ShipType ''. Using '{e.Singular}' instead.");
                }
                FixSpacePortScale((EmpireData)e);
            }
        }

        internal static void FixSpacePortScale(EmpireData data)
        {
            if (float.IsFinite(data.SpacePortScale) && data.SpacePortScale > 0f)
                return;
            Log.Warning($"Empire '{data.Name}' invalid SpacePortScale '{data.SpacePortScale}'. Using 1 instead.");
            data.SpacePortScale = 1f;
        }

        public static void LoadEncounters()
        {
            Encounters.Clear();
            foreach ((FileInfo file, Encounter e) in LoadEntitiesWithInfo<Encounter>("Encounter Dialogs", "LoadEncounters"))
            {
                e.FileName = file.NameNoExt();
                Encounters.Add(e);

                foreach (Message message in e.MessageList)
                    foreach (Response r in message.ResponseOptions)
                    {
                        if (r.UnlockTech.NotEmpty())
                        {
                            if (TryGetTech(r.UnlockTech, out Technology tech))
                            {
                                tech.Unlockable = true;
                            }
                            else
                            {
                                Log.Error($"Encounter={e.Name} missing UnlockTech='{r.UnlockTech}' Response={r.Text}");
                                r.UnlockTech = null;
                            }
                        }
                    }
            }
        }

        static void LoadExpEvents() // Refactored by RedFox
        {
            EventsDict.Clear();
            foreach ((FileInfo file, ExplorationEvent e) in LoadEntitiesWithInfo<ExplorationEvent>("Exploration Events", "LoadExpEvents"))
            {
                e.FileName = file.NameNoExt();
                EventsDict[e.FileName] = e;
                foreach (Outcome o in e.PotentialOutcomes)
                {
                    if (o.UnlockTech.NotEmpty())
                    {
                        if (TryGetTech(o.UnlockTech, out Technology tech))
                            tech.Unlockable = true;
                        else
                        {
                            Log.Error($"ExplorationEvent={e.Name} missing UnlockTech='{o.UnlockTech}' Outcome={o.TitleText}");
                            o.UnlockTech = null;
                        }
                    }
                    if (o.SecretTechDiscovered.NotEmpty())
                    {
                        if (TryGetTech(o.SecretTechDiscovered, out Technology tech))
                            tech.Unlockable = true;
                        else
                        {
                            Log.Error($"ExplorationEvent missing SecretTechDiscovered='{o.SecretTechDiscovered}' Evt={e.Name} Outcome={o.TitleText}");
                            o.SecretTechDiscovered = null;
                        }
                    }
                }
            }
        }

        static readonly Array<TextureBinding> Arcs = new Array<TextureBinding>();

        public static SubTexture GetArcTexture(float weaponArc)
        {
            if (Arcs.IsEmpty)
            {
                var arcs = TextureAtlas.FromFolder("Textures/Arcs");
                Arcs.Add(arcs.GetBinding("Arc15"));
                Arcs.Add(arcs.GetBinding("Arc20"));
                Arcs.Add(arcs.GetBinding("Arc45"));
                Arcs.Add(arcs.GetBinding("Arc60"));
                Arcs.Add(arcs.GetBinding("Arc90"));
                Arcs.Add(arcs.GetBinding("Arc120"));
                Arcs.Add(arcs.GetBinding("Arc180"));
                Arcs.Add(arcs.GetBinding("Arc360"));
            }

            // @note We're doing loose ARC matching to catch freak angles
            // TODO: maybe there's an easier way to bucket these
            int arcIdx;
            if      (weaponArc >= 240f)  arcIdx = 7; // Arc360
            else if (weaponArc >= 150f)  arcIdx = 6; // Arc180
            else if (weaponArc >= 105f)  arcIdx = 5; // Arc120
            else if (weaponArc >= 75f)   arcIdx = 4; // Arc90
            else if (weaponArc >= 52.5f) arcIdx = 3; // Arc60
            else if (weaponArc >= 32.5f) arcIdx = 2; // Arc45
            else if (weaponArc >= 17.5f) arcIdx = 1; // Arc20
            else                         arcIdx = 0; // Arc15

            return Arcs[arcIdx].GetOrLoadTexture();
        }

        static TextureAtlas FlagTextures;
        
        public static SubTexture Flag(int index) =>
            FlagTextures != null && FlagTextures.TryGetTexture(index, out SubTexture t) ? t : null;
        
        public static SubTexture Flag(Empire e) => Flag(e.data.Traits.FlagIndex);
        
        public static int NumFlags => FlagTextures?.Count ?? 0;
        
        static void LoadFlagTextures() // Refactored by RedFox
        {
            FlagTextures = LoadAtlas("Flags");
        }

        public static SubTexture FleetIcon(int index)
        {
            return Texture("FleetIcons/"+index);
        }

        static void LoadGoods()
        {
            GameLoadingScreen.SetStatus("Goods");
            TransportableGoods = YamlParser.DeserializeArray<Good>("/Goods/Goods.yaml");
        }

        // Gather mesh files for a folder, preferring .fbx (the canonical format post-Phase B),
        // falling back to .obj, and finally .xnb if any are still on disk (e.g. unreleased mods).
        // Mirrors what GameContentManager.LoadStaticMesh resolves at the per-asset level.
        static FileInfo[] GatherMeshFilesModOrVanilla(string dir)
        {
            var files = GatherFilesModOrVanilla(dir, "fbx");
            if (files.Length == 0) files = GatherFilesModOrVanilla(dir, "obj");
            if (files.Length == 0) files = GatherFilesModOrVanilla(dir, "xnb");
            return files;
        }

        // loads models from a model folder that match "modelPrefixNNN.{fbx,obj,xnb}" format, where N is an integer
        static void LoadNumberedModels(Array<StaticMesh> models, string modelFolder, string modelPrefix)
        {
            models.Clear();
            var files = GatherMeshFilesModOrVanilla(modelFolder);
            DebugResourceLoading(modelPrefix, files);
            foreach (FileInfo info in files)
            {
                string nameNoExt = info.NameNoExt();
                try
                {
                    // only accept "prefixNN" format, because there are a bunch of textures in the asteroids folder
                    if (nameNoExt.StartsWith(modelPrefix) &&
                        int.TryParse(nameNoExt.Substring(modelPrefix.Length), out int _))
                    {
                        var model = RootContent.LoadStaticMesh(info.RelPath());
                        models.Add(model);
                    }
                }
                catch (Exception e)
                {
                    Log.Error(e, $"LoadNumberedModels {modelFolder} {nameNoExt} failed");
                }
            }
        }

        static readonly Array<StaticMesh> JunkModels = new();
        public static int NumJunkModels => JunkModels.Count;
        public static StaticMesh GetJunkModel(int idx) => JunkModels[idx];
        public static float GetJunkModelRadius(int idx) => JunkModels[idx].Radius;

        static void LoadJunk() // Refactored by RedFox
        {
            LoadNumberedModels(JunkModels, "Model/SpaceJunk/", "spacejunk");
        }

        static readonly Array<StaticMesh> AsteroidModels = new();
        public static int NumAsteroidModels => AsteroidModels.Count;
        public static StaticMesh GetAsteroidModel(int asteroidId) => AsteroidModels[asteroidId];
        public static float GetAsteroidModelRadius(int asteroidId) => AsteroidModels[asteroidId].Radius;

        static void LoadAsteroids()
        {
            LoadNumberedModels(AsteroidModels, "Model/Asteroids/", "asteroid");
        }
        
        // Refactored by RedFox
        // Can be called after game init, to reset `Localizer` with new language tokens
        public static void LoadLanguage(Language language)
        {
            var gameText = new FileInfo(ContentDirectory + "GameText.yaml");
            var modText = new FileInfo(ModContentDirectory + "GameText.yaml");
            Localizer.LoadFromYaml(gameText, modText, language);
            Codex.CodexHooks.Invalidate();
        }

        public static TextureAtlas SmallStars, MediumStars, LargeStars;

        static void LoadStars()
        {
            SmallStars  = LoadAtlas("Textures/Stars/SmallStars");
            MediumStars = LoadAtlas("Textures/Stars/MediumStars");
            LargeStars  = LoadAtlas("Textures/Stars/LargeStars");
        }

        static TextureAtlas Nebulae;
        static Array<TextureBinding> BigNebulae = new Array<TextureBinding>();
        static Array<TextureBinding> MedNebulae = new Array<TextureBinding>();
        static Array<TextureBinding> SmallNebulae = new Array<TextureBinding>();

        public static bool HasLoadedNebulae => Nebulae != null && Nebulae.Count > 0;
        public static int NumBigNebulae => BigNebulae.Count;

        // Refactored by RedFox
        static void LoadNebulae()
        {
            BigNebulae.Clear();
            MedNebulae.Clear();
            SmallNebulae.Clear();
            Nebulae?.Dispose();
            Nebulae = RootContent.LoadTextureAtlas("Textures/Nebulas", useAssetCache: false);

            for (int i = 0; i < Nebulae.Count; ++i)
            {
                TextureBinding tex = Nebulae.GetBinding(i);
                if      (tex.Width >= 2048) { BigNebulae.Add(tex); }
                else if (tex.Width >= 1024) { MedNebulae.Add(tex); }
                else                        { SmallNebulae.Add(tex); }
            }
        }

        public static SubTexture SmallNebulaRandom(RandomBase random)
        {
            return random.Item(SmallNebulae).GetOrLoadTexture();
        }
        public static SubTexture NebulaMedRandom(RandomBase random)
        {
            return random.Item(MedNebulae).GetOrLoadTexture(); 
        }
        public static SubTexture NebulaBigRandom(RandomBase random)
        {
            return random.Item(BigNebulae).GetOrLoadTexture();
        }
        public static SubTexture BigNebula(int index)
        {
            return BigNebulae[index].GetOrLoadTexture();
        }

        // Refactored by RedFox
        static readonly Map<string, StaticMesh> ProjectileMeshes = new();

        public static bool ProjectileMesh(string name, out StaticMesh mesh)
            => ProjectileMeshes.TryGetValue(name, out mesh);

        static readonly Map<string, SubTexture> ProjectileMeshPictures = new();

        // a projectile mesh drawn from above, made when first asked for, outside any Draw, and kept (4048)
        public static SubTexture ProjectileMeshPicture(string modelPath)
        {
            if (modelPath.IsEmpty())
                return null;
            if (ProjectileMeshPictures.TryGetValue(modelPath, out SubTexture picture))
                return picture;
            picture = null;
            try
            {
                if (ProjectileMesh(modelPath, out StaticMesh mesh) && Ship_Game.Graphics.MeshPicture.Draw(mesh, modelPath) is { } texture)
                    picture = new SubTexture(modelPath, texture, modelPath);
            }
            catch (Exception e)
            {
                Log.Error(e, $"Projectile mesh '{modelPath}' could not be drawn into a picture");
            }
            ProjectileMeshPictures[modelPath] = picture; // a mesh that fails is not tried again
            return picture;
        }

        // the picture if it was made, for a screen's Draw
        public static SubTexture MadeProjectileMeshPicture(string modelPath)
            => modelPath.NotEmpty() && ProjectileMeshPictures.TryGetValue(modelPath, out SubTexture picture) ? picture : null;

        static void ClearProjectileMeshPictures()
        {
            foreach (SubTexture picture in ProjectileMeshPictures.Values)
                picture?.Texture?.Dispose();
            ProjectileMeshPictures.Clear();
        }

        public static void LoadProjectileMeshes()
        {
            GameLoadingScreen.SetStatus("LoadProjectileMeshes");
            ClearProjectileMeshPictures();
            ProjectileMeshes.Clear();
            LoadProjectileMesh("Model/Projectiles/", "projLong");
            LoadProjectileMesh("Model/Projectiles/", "projTear");
            LoadProjectileMesh("Model/Projectiles/", "projBall");
            LoadProjectileMesh("Model/Projectiles/", "torpedo");
            LoadProjectileMesh("Model/Projectiles/", "missile");
            LoadProjectileMesh("Model/Projectiles/", "spacemine");
            LoadCustomProjectileMeshes("Model/Projectiles/custom");
        }

        static void LoadProjectileMesh(string projectileDir, string nameNoExt)
        {
            string path = projectileDir + nameNoExt;
            try
            {
                var projectileMesh = RootContent.LoadStaticMesh(path);
                ProjectileMeshes[nameNoExt] = projectileMesh;
            }
            catch (Exception e)
            {
                if (e.HResult == -2146233088)
                    return;
                Log.Error(e, $"LoadProjectile {path} failed");
            }
        }

        static void LoadCustomProjectileMeshes(string modelFolder)
        {
            var files = GatherMeshFilesModOrVanilla(modelFolder);
            DebugResourceLoading(modelFolder, files);

            foreach (FileInfo info in files)
            {
                if (info.Name.Contains("_")) continue;
                string nameNoExt = info.NameNoExt();
                try
                {
                    var projectileMesh = RootContent.LoadStaticMesh(info.RelPath());
                    ProjectileMeshes[nameNoExt] = projectileMesh;
                }
                catch (Exception e)
                {
                    Log.Error(e, $"LoadCustomProjectileMeshes {modelFolder} {nameNoExt} failed");
                }
            }
        }

        // TODO: would be nice to only load these on-demand, this would greatly reduce memory usage
        static void LoadProjectileTextures()
        {
            ProjTextDict.ClearAndDispose();
            var files = GatherFilesUnified("Model/Projectiles/textures", "*", recursive: false);

            static (string shortName, Texture2D tex) LoadProjectileTexture(FileInfo file)
            {
                GameLoadingScreen.SetStatus("LoadProjectileTex", file.Name);
                string shortName = file.NameNoExt();
                Texture2D tex = RootContent.LoadTexture(file);
                return (shortName, tex);
            }

            //var nameTexPairs = files.Select(LoadProjectileTexture);
            var nameTexPairs = Parallel.Select(files, LoadProjectileTexture);

            foreach ((string shortName, Texture2D tex) in nameTexPairs)
            {
                if (ProjTextDict.TryGetValue(shortName, out Texture2D existing))
                    Log.Warning($"Projectile Overwrite: {shortName} {existing.Name} -> {tex.Name}");
                ProjTextDict[shortName] = tex;
            }
        }

        static void LoadRandomItems()
        {
            bool modOnly = GlobalStats.HasMod && !GlobalStats.Defaults.Mod.UseVanillaBuildings;
            RandomItemsList = LoadEntities<RandomItem>("RandomStuff", "LoadRandomItems", modOnly: modOnly);
        }

        static void LoadShipModules()
        {
            bool modOnly = GlobalStats.HasMod && !GlobalStats.Defaults.Mod.UseVanillaModules;

            UIDEntityInfo<ShipModule_XMLTemplate>[] modules = LoadUniqueEntitiesByFileUID<ShipModule_XMLTemplate>(
                "ShipModules", "LoadShipModules", m => m.UID, modOnly: modOnly
            );

            foreach ((FileInfo file, ShipModule_XMLTemplate data, string uid) in modules)
            {
                // Added by gremlin support tech level disabled folder.
                if (file.DirectoryName?.IndexOf("disabled", StringComparison.OrdinalIgnoreCase) > 0)
                    continue;

                data.UID = uid;
                data.IconTexturePath = string.Intern(data.IconTexturePath);
                if (data.WeaponType != null)
                {
                    data.WeaponType = string.Intern(data.WeaponType);
                    if (!WeaponsDict.ContainsKey(data.WeaponType))
                        Log.Warning($"ShipModule UID='{uid}' missing WeaponType='{data.WeaponType}'");
                }

                if (!Localizer.Contains(data.NameIndex))
                    Log.Warning($"ShipModule UID='{uid}' missing NameIndex: {data.NameIndex}");
                if (!Localizer.Contains(data.DescriptionIndex))
                    Log.Warning($"ShipModule UID='{uid}' missing DescriptionIndex: {data.DescriptionIndex}");
                if (data.HealthMax < 1f)
                    Log.Warning($"ShipModule UID='{uid}' HealthMax={data.HealthMax} is under 1, and a module below 1 health is destroyed");

                if (data.IsCommandModule && data.TargetTracking == 0) data.TargetTracking = (sbyte) (int)(data.XSize * data.YSize * 1.25f );
                if (data.IsCommandModule && data.TargetAccuracy == 0) data.TargetAccuracy = data.TargetTracking;

                // disable Rotation change for 2x2, 3x3, 4x4, ... modules
                // but not for 1x1 weapons
                bool mustRotate = data.WeaponType != null && data.XSize == 1 && data.YSize == 1;
                if (data.XSize == data.YSize && !mustRotate)
                    data.DisableRotation = true;

                ShipModule template = ShipModule.CreateTemplate(null, data);
                ModuleTemplates[uid] = template;
            }
        }

        static readonly Map<string, ShipHull> HullsDict = new Map<string, ShipHull>();
        static readonly Array<ShipHull> HullsList = new Array<ShipHull>();

        public static bool Hull(string shipHull, out ShipHull hull) => HullsDict.Get(shipHull, out hull);
        public static IReadOnlyList<ShipHull> Hulls => HullsList;

        public static ShipHull AddHull(ShipHull hull)
        {
            if (hull != null) // will be null if ShipData.Parse failed
            {
                if (HullsDict.TryGetValue(hull.HullName, out ShipHull existing))
                {
                    HullsList.Remove(existing);
                }
                HullsDict[hull.HullName] = hull;
                HullsList.Add(hull);
                if (GlobalStats.DebugResourceLoading)
                    Log.Write($"Added Hull='{hull.HullName}' From='{hull.Source?.FullName}'");
            }
            return hull;
        }

        public static Map<string, LegacyShipData> LoadLegacyShipHulls()
        {
            LegacyShipData LoadLegacyShipHull(FileInfo info)
            {
                try
                {
                    GameLoadingScreen.SetStatus("LoadLegacyShipHull", info.RelPath());
                    return LegacyShipData.Parse(info, isHullDefinition:true);
                }
                catch (Exception e)
                {
                    Log.Error(e, $"LoadLegacyShipHull {info.Name} failed");
                    return null;
                }
            }
            
            FileInfo[] hullFiles = GatherFilesUnified("Hulls", "xml");
            LegacyShipData[] hulls = Parallel.Select(hullFiles, LoadLegacyShipHull);

            var map = new Map<string, LegacyShipData>();
            foreach (var hull in hulls)
                if (hull != null) map[hull.Hull] = hull;
            return map;
        }

        public static void LoadHulls() // Refactored by RedFox
        {
            HullsDict.Clear();
            HullsList.Clear();

            ShipHull LoadShipHull(FileInfo info)
            {
                try
                {
                    GameLoadingScreen.SetStatus("LoadShipHull", info.RelPath());
                    return new ShipHull(info);
                }
                catch (Exception e)
                {
                    Log.Error(e, $"LoadShipHull {info.Name} failed");
                    return null;
                }
            }

            FileInfo[] hullFiles = GatherFilesUnified("Hulls", "hull");
            Log.Write($"Loading {hullFiles.Length} Hulls");

            ShipHull[] newHulls = Parallel.Select(hullFiles, LoadShipHull);
            foreach (ShipHull hull in newHulls)
            {
                // error check that all models exist, otherwise the game could crash when this hull is spawned.
                // Mirror the GameContentManager.LoadStaticMesh sibling-fallback: accept .xnb (legacy bake)
                // OR .fbx / .obj (raw mesh) — Phase B archived obsolete .xnb under game/LegacyMesh/, so
                // the on-disk presence of an .xnb is no longer required for hulls that ship with FBX/OBJ.
                if (GetModOrVanillaFile(hull.ModelPath) == null &&
                    GetModOrVanillaFile(hull.ModelPath + ".xnb") == null &&
                    GetModOrVanillaFile(hull.ModelPath + ".fbx") == null &&
                    GetModOrVanillaFile(hull.ModelPath + ".obj") == null)
                {
                    throw new FileNotFoundException(
                        $"Could not find ModelPath={hull.ModelPath} for hull {hull.Source.Name} in {ContentDirectory}"
                        + (GlobalStats.HasMod ? $" or {ModContentDirectory}" : ""));
                }
                AddHull(hull);
            }
        }

        public static int GetNumExoticGoods() => TransportableGoods.Filter(g => g.IsGasGiantMineable).Length;

        public static readonly ShipsManager Ships = new();

        public static bool AddShipTemplate(ShipDesign shipDesign, bool playerDesign, bool readOnly = false)
        {
            return Ships.Add(shipDesign, playerDesign, readOnly);
        }

        public static bool ShipTemplateExists(string shipName) => Ships.Exists(shipName);
        public static bool GetShipTemplate(string shipName, out Ship template) => Ships.Get(shipName, out template);
        public static Ship GetShipTemplate(string shipName, bool throwIfError = true)
        {
            return Ships.Get(shipName, throwIfError);
        }

        static void UnloadShipDesigns()
        {
            Ships.Clear();
        }

        // Refactored by RedFox
        public static void LoadAllShipDesigns()
        {
            UnloadShipDesigns();

            if (GlobalStats.GenerateNewShipDesignFiles)
            {
                var oldDesigns = GetLegacyShipDesigns();
                ConvertOldDesigns(oldDesigns.Values.ToArr());
            }

            var designs = GetAllShipDesigns();
            LoadShipDesigns(designs.Values.ToArr());
        }

        struct ShipDesignInfo
        {
            public FileInfo File;
            public bool IsPlayerDesign;
            public bool IsReadonlyDesign;
        }

        static void LoadShipDesigns(ShipDesignInfo[] descriptors)
        {
            Log.Write($"Loading {descriptors.Length} Ship Templates");

            void LoadShips(int start, int end)
            {
                for (int i = start; i < end; ++i)
                {
                    FileInfo info = descriptors[i].File;
                    if (info.DirectoryName?.IndexOf("disabled", StringComparison.OrdinalIgnoreCase) != -1)
                        continue;
                    try
                    {
                        GameLoadingScreen.SetStatus("LoadShipTemplate", info.RelPath());
                        ShipDesign shipDesign = ShipDesign.Parse(info);
                        if (shipDesign == null)
                            continue;

                        if (shipDesign.InvalidModules != null)
                        {
                            bool incompatibleMod = GlobalStats.HasMod && shipDesign.ModName.IsEmpty();
                            if (incompatibleMod) // this is most likely an incompatibility between current mod and Vanilla design
                            {
                                Log.Warning($"Ignoring Vanilla ShipDesign={shipDesign.Name} due to invalid modules: {shipDesign.InvalidModules}");
                                continue;
                            }

                            // special conditions for debugging completely broken designs
                            bool allowDebuggingBrokenDesigns = Log.HasDebugger;
                            if (!allowDebuggingBrokenDesigns)
                            {
                                Log.Warning($"Ignoring ShipDesign={shipDesign.Name} due to invalid modules: {shipDesign.InvalidModules}");
                                continue;
                            }
                        }

                        string nameNoExt = info.NameNoExt();
                        if (nameNoExt != shipDesign.Name)
                        {
                            Log.Warning($"File name '{nameNoExt}' does not match ship name '{shipDesign.Name}'." +
                                         "\n This can prevent loading of ships that have this filename in the XML :" +
                                        $"\n path '{info.FullName}'. Overwriting ship name to '{nameNoExt}'. ");
                            shipDesign.Name = nameNoExt;
                        }

                        if (GlobalStats.FixDesignRoleAndCategory)
                        {
                            // the appropriate fixes are already made to Role and Category
                            // during ShipDesign.InitializeCommonStats()
                            shipDesign.Save(info);
                        }

                        AddShipTemplate(shipDesign, playerDesign: descriptors[i].IsPlayerDesign,
                                                    readOnly:     descriptors[i].IsReadonlyDesign);
                    }
                    catch (Exception e)
                    {
                        Log.Error(e, $"Load.Ship '{info.Name}' failed");
                    }
                }
            }

            Parallel.For(descriptors.Length, LoadShips);
            //LoadShips(0, descriptors.Length); // test without parallel for
        }

        static void ConvertOldDesigns(ShipDesignInfo[] shipDescriptors)
        {
            void ConvertOldDesign(ShipDesignInfo designInfo)
            {
                FileInfo info = designInfo.File;
                try
                {
                    GameLoadingScreen.SetStatus("ConvertOldDesign", info.RelPath());
                    LegacyShipData shipData = LegacyShipData.Parse(info, isHullDefinition: false);
                    if (shipData != null && shipData.Role != LegacyShipData.RoleName.disabled)
                    {
                        shipData.SaveDesign(new FileInfo(Path.ChangeExtension(info.FullName, "design")));
                    }
                }
                catch (Exception e)
                {
                    Log.Error(e, $"Load.Ship '{info.Name}' failed");
                }
            }
            Parallel.ForEach(shipDescriptors, ConvertOldDesign);
        }

        static Map<string, ShipDesignInfo> GetAllShipDesigns()
        {
            var designs = new Map<string, ShipDesignInfo>();
            // saved designs are loaded first, to ensure they don't overwrite mod ShipDesigns
            CombineOverwrite(designs, Dir.GetFiles(Dir.StarDriveAppData + "/Saved Designs", "design"), readOnly: false, playerDesign: true);
            if (GlobalStats.HasMod && !GlobalStats.Defaults.Mod.UseVanillaShips) // only get mod files
                CombineOverwrite(designs, Dir.GetFiles(ModContentDirectory + "ShipDesigns", "design"), readOnly: true, playerDesign: false);
            else // first get Vanilla files, then override with ShipDesigns from the mod
                CombineOverwrite(designs, GatherFilesUnified("ShipDesigns", "design"), readOnly: true, playerDesign: false);
            return designs;
        }

        static Map<string, ShipDesignInfo> GetLegacyShipDesigns()
        {
            var designs = new Map<string, ShipDesignInfo>();
            CombineOverwrite(designs, Dir.GetFiles(Dir.StarDriveAppData + "/Saved Designs", "xml"), readOnly: false, playerDesign: true);
            if (GlobalStats.HasMod && !GlobalStats.Defaults.Mod.UseVanillaShips)
            {
                CombineOverwrite(designs, Dir.GetFiles(ModContentDirectory + "StarterShips", "xml"), readOnly: true, playerDesign: false);
                CombineOverwrite(designs, Dir.GetFiles(ModContentDirectory + "SavedDesigns", "xml"), readOnly: true, playerDesign: false);
                CombineOverwrite(designs, Dir.GetFiles(ModContentDirectory + "ShipDesigns", "xml"), readOnly: true, playerDesign: false);
                CombineOverwrite(designs, Dir.GetFiles(ModContentDirectory + "ShipDesignsXML", "xml"), readOnly: true, playerDesign: false);
            }
            else
            {
                CombineOverwrite(designs, GatherFilesUnified("StarterShips", "xml"), readOnly: true, playerDesign: false);
                CombineOverwrite(designs, GatherFilesUnified("SavedDesigns", "xml"), readOnly: true, playerDesign: false);
                CombineOverwrite(designs, GatherFilesUnified("ShipDesigns", "xml"), readOnly: true, playerDesign: false);
                CombineOverwrite(designs, GatherFilesUnified("ShipDesignsXML", "xml"), readOnly: true, playerDesign: false);
            }
            return designs;
        }

        static void CombineOverwrite(Map<string, ShipDesignInfo> designs, FileInfo[] filesToAdd, bool readOnly, bool playerDesign)
        {
            foreach (FileInfo info in filesToAdd)
            {
                string commonIdentifier = info.NameNoExt();
                designs[commonIdentifier] = new ShipDesignInfo
                {
                    File             = info,
                    IsPlayerDesign   = playerDesign,
                    IsReadonlyDesign = readOnly
                };
            }
        }

        static Map<string, FileInfo> TestShipPathCache = new Map<string, FileInfo>();

        // @note This is used for Unit Tests and is not part of the core game
        // @param shipsList Only load these ships to make loading faster.
        //                  Example:  shipsList: new [] { "Vulcan Scout" }
        public static void LoadStarterShipsForTesting(string[] shipsList = null, bool clearAll = false)
        {
            if (clearAll)
                UnloadShipDesigns();

            var ships = new Array<FileInfo>();

            if (shipsList != null)
            {
                if (TestShipPathCache.Count == 0)
                {
                    foreach (FileInfo info in GatherFilesUnified("ShipDesigns", "design"))
                        TestShipPathCache[info.NameNoExt()] = info;
                }

                string[] newShips = shipsList.Filter(name => !ShipTemplateExists(name));
                ships.AddRange(newShips.Select(shipName =>
                {
                    if (TestShipPathCache.TryGetValue(shipName, out FileInfo file))
                        return file;
                    throw new FileNotFoundException($"Could not find ship '{shipName}.design' in any subfolder of Content/ShipDesigns/**");
                }));
            }

            if (ships.Count > 0)
            {
                var designs = new Map<string, ShipDesignInfo>();
                CombineOverwrite(designs, ships.ToArray(), readOnly: true, playerDesign: false);
                LoadShipDesigns(designs.Values.ToArr());
            }
        }

        public static void LoadContentForTesting()
        {
            Verbose = false;
            ++ContentId;
            LoadContent(loadShips:false);

            // essential graphics:
            SunType.LoadSunTypes(loadIcons: false);
            Fonts.LoadFonts(RootContent, Localizer.Language);
            LoadProjectileMeshes();
        }

        static void TechValidator()
        {
            GameLoadingScreen.SetStatus("TechValidator");
            Array<Technology> techs = TechsList.ToArrayList();
            var rootTechs = new Array<Technology>();
            foreach (Technology rootTech in techs)
            {
                if (rootTech.IsRootNode)
                {
                    if (rootTechs.Contains(rootTech))
                        Log.Warning($"Duplicate root tech : '{rootTech}'");
                    rootTechs.Add(rootTech);
                }
            }

            void WalkTechTree(Technology technology)
            {
                technology.Unlockable = true;

                foreach (Technology.LeadsToTech leadsTo in technology.LeadsTo)
                {
                    Technology tech = techs.Find(lead => lead.UID == leadsTo.UID);
                    if (tech == null)
                    {
                        Log.Warning($"Technology : '{technology.UID}' can not locate lead to tech : '{leadsTo.UID}'");
                        continue;
                    }

                    tech.ComesFrom.Add(new Technology.LeadsToTech(technology.UID));
                    WalkTechTree(tech);
                }
            }

            foreach (Technology rootTech in rootTechs)
            {
                WalkTechTree(rootTech);
            }
            foreach (Technology notInTree in techs)
            {
                if (!notInTree.IsRootNode && notInTree.ComesFrom.Count == 0)
                    notInTree.Discovered = false;
            }

            foreach (Technology tech in techs)
            {
                if (!tech.Unlockable)
                    Log.WarningVerbose($"Tech {tech.UID} has no way to unlock! Source: '{tech.DebugSourceFile}'");
            }

            foreach (Technology tech in TechsList)
                tech.ResolveLeadsToTechs();
        }

        public static void LoadTechTree()
        {
            TechTree.Clear();

            bool modOnly = GlobalStats.HasMod
                && (GlobalStats.Defaults.Mod.ClearVanillaTechs || !GlobalStats.Defaults.Mod.UseVanillaTechs);

            UIDEntityInfo<Technology>[] techs = LoadUniqueEntitiesByFileUID<Technology>(
                "Technology", "LoadTechTree", tech => tech.UID, modOnly: modOnly
            );

            foreach ((FileInfo file, Technology tech, string uid) in techs)
            {
                tech.DebugSourceFile = file.RelPath();
                TechTree[uid] = tech;

                // categorize extra techs
                tech.UpdateTechnologyTypesFromUnlocks();
            }
            
            TechValidator();
            TroopsTechsUnlock = TroopsUnlockedByTechs();
        }

        static readonly Map<string, IWeaponTemplate> WeaponsDict = new();

        // Creates a weapon used by a Ship
        // `module` can be null if the weapon does not belong to a specific module
        public static Weapon CreateWeapon(UniverseState us, string uid, Ship owner, ShipModule module)
        {
            IWeaponTemplate template = WeaponsDict[uid];
            return new Weapon(us, template, owner, module);
        }

        // Gets an immutable IWeaponTemplate
        public static IWeaponTemplate GetWeaponTemplate(string uid)
        {
            if (GetWeaponTemplate(uid, out IWeaponTemplate t))
                return t;
            Log.Error($"WeaponTemplate not found: '{uid}', using default VulcanCannon");
            return WeaponsDict["VulcanCannon"];
        }

        public static IWeaponTemplate GetWeaponTemplateOrNull(string uid)
        {
            return GetWeaponTemplate(uid, out IWeaponTemplate t) ? t : null;
        }

        public static bool GetWeaponTemplate(string uid, out IWeaponTemplate template)
        {
            return WeaponsDict.TryGetValue(uid, out template);
        }

        static void LoadWeapons() // Refactored by RedFox
        {
            WeaponsDict.Clear();

            bool modOnly = GlobalStats.HasMod
                && (GlobalStats.Defaults.Mod.ClearVanillaWeapons || !GlobalStats.Defaults.Mod.UseVanillaWeapons);

            UIDEntityInfo<WeaponTemplate>[] weapons = LoadUniqueEntitiesByFileUID<WeaponTemplate>(
                "Weapons", "LoadWeapons", w => w.UID, modOnly: modOnly
            );

            foreach ((FileInfo file, WeaponTemplate w, string uid) in weapons)
            {
                w.DebugSourceFile = file.RelPath();
                w.UID = uid;
                WeaponsDict[uid] = w;
            }

            // some weapons have sub-weapons, which requires two-step initialization
            foreach (WeaponTemplate w in WeaponsDict.Values)
            {
                w.InitializeTemplate();
            }
        }

        static readonly Map<string, IWeaponTemplate> GroundWeaponsDict = new();

        public static bool GetGroundWeapon(string uid, out IWeaponTemplate template)
        {
            template = null;
            return uid != null && GroundWeaponsDict.TryGetValue(uid, out template);
        }

        public static IReadOnlyCollection<IWeaponTemplate> GroundWeapons => GroundWeaponsDict.Values;

        public static IWeaponTemplate GetGroundWeaponOrNull(string uid)
        {
            return GetGroundWeapon(uid, out IWeaponTemplate t) ? t : null;
        }

        static void LoadGroundWeapons()
        {
            ++GroundContentVersion;
            GroundWeaponsDict.Clear();

            UIDEntityInfo<WeaponTemplate>[] weapons = LoadUniqueEntitiesByFileUID<WeaponTemplate>(
                "GroundWeapons", "LoadGroundWeapons", w => w.UID, modOnly: ModGroundOnly
            );

            foreach ((FileInfo file, WeaponTemplate w, string uid) in weapons)
            {
                w.DebugSourceFile = file.RelPath();
                w.UID = uid;
                AddLoadedGroundWeapon(w);
            }
        }

        internal static bool AddLoadedGroundWeapon(WeaponTemplate w)
        {
            string uid = w.UID;
            if (w.GroundMountLetters != null)
                w.GroundMount = GroundFight.TryParseGroundKinds(w.GroundMountLetters, out GroundMount mount) ? mount : GroundMount.None;
            if (w.GroundMount == GroundMount.None)
            {
                Log.Warning($"Ground weapon '{uid}' at {w.DebugSourceFile} " + (w.GroundMountLetters == null ? "names no GroundMount" : $"has GroundMount '{w.GroundMountLetters}'")
                            + ": it needs one or more of the letters I, V, A or x. It is left out");
                return false;
            }
            if (w.HitsLetters != null)
            {
                if (GroundFight.TryParseGroundKinds(w.HitsLetters, out GroundMount hits))
                {
                    w.Hits = hits;
                }
                else
                {
                    Log.Warning($"Ground weapon '{uid}' at {w.DebugSourceFile} has Hits '{w.HitsLetters}': it needs one or more of the letters I, V, A or x. It hits everything");
                    w.Hits = GroundMount.Any;
                }
            }
            ValidateGroundWeaponStats(w);
            if (!WeaponTemplate.DealsGroundDamage(w))
                Log.Warning($"Ground weapon '{uid}' at {w.DebugSourceFile} has no GroundDamageSoft or GroundDamageHard, so it does no damage: ground weapons do not read DamageAmount");
            if (w.HitChance <= 0f)
                Log.Warning($"Ground weapon '{uid}' at {w.DebugSourceFile} has no HitChance, so it hits only 1% of the time");
            if (TakesTooLongToCrossTheBattlefield(w))
                Log.Warning($"Ground weapon '{uid}' at {w.DebugSourceFile} takes over {GroundFight.SlowestFieldCrossing} s to cross the battlefield: raise its ProjectileSpeed");
            if (w.BaseRange > 0f && w.GroundEffectiveRange <= 0f)
                Log.Warning($"Ground weapon '{uid}' at {w.DebugSourceFile} has a Range but no GroundEffectiveRange: ground weapons reach by GroundEffectiveRange and GroundMaxRange");
            if (w.GroundPicture.NotEmpty() && !TextureFileExists(w.GroundPicture))
            {
                Log.Warning($"Ground weapon '{uid}' at {w.DebugSourceFile} names a GroundPicture 'Textures/{w.GroundPicture}' that does not exist, so its picture stays empty");
                w.GroundPicture = null;
            }
            if (w.IsBeam && w.BeamTexture.NotEmpty() && !TextureFileExists("Beams/" + w.BeamTexture))
            {
                Log.Warning($"Ground weapon '{uid}' at {w.DebugSourceFile} names a BeamTexture 'Textures/Beams/{w.BeamTexture}' that does not exist, so its beam is drawn with its ProjectileTexturePath");
                w.BeamTexture = null;
            }
            AddGroundWeapon(w);
            return true;
        }

        static bool TextureFileExists(string path)
            => GetModOrVanillaFile($"Textures/{path}.png") != null || GetModOrVanillaFile($"Textures/{path}.dds") != null
            || GetModOrVanillaFile($"Textures/{path}.xnb") != null;

        internal const float FallbackGroundFireDelay = 1f;

        internal static void ValidateGroundWeaponStats(WeaponTemplate w)
        {
            w.GroundDamageSoft = ValidGroundStat(w, "GroundDamageSoft", w.GroundDamageSoft, 0f, float.MaxValue, 0f);
            w.GroundDamageHard = ValidGroundStat(w, "GroundDamageHard", w.GroundDamageHard, 0f, float.MaxValue, 0f);
            w.HitChance = ValidGroundStat(w, "HitChance", w.HitChance, 0f, 100f, 0f);
            w.CritChance = ValidGroundStat(w, "CritChance", w.CritChance, 0f, 100f, 0f);
            w.GroundEffectiveRange = ValidGroundStat(w, "GroundEffectiveRange", w.GroundEffectiveRange, 0f, float.MaxValue, 0f);
            w.GroundMaxRange = ValidGroundStat(w, "GroundMaxRange", w.GroundMaxRange, 0f, float.MaxValue, 0f);
            if (w.GroundMaxRange > 0f && w.GroundMaxRange < w.GroundEffectiveRange)
                Log.Warning($"Ground weapon '{w.UID}' at {w.DebugSourceFile} has GroundMaxRange {w.GroundMaxRange} below its GroundEffectiveRange {w.GroundEffectiveRange}: using {w.GroundEffectiveRange}");
            else if (w.GroundMaxRange > 0f && w.GroundEffectiveRange <= 0f)
                Log.Warning($"Ground weapon '{w.UID}' at {w.DebugSourceFile} has a GroundMaxRange but no GroundEffectiveRange, so its shots fall off from point blank");
            w.GroundMaxRange = Math.Max(w.GroundMaxRange, w.GroundEffectiveRange);
            w.GroundArmorPiercing = ValidGroundLevel(w, "GroundArmorPiercing", w.GroundArmorPiercing);
            w.ProjectileSpeed = ValidGroundStat(w, "ProjectileSpeed", w.ProjectileSpeed, 0f, float.MaxValue, 0f);
            w.SalvoDuration = ValidGroundStat(w, "SalvoTimer", w.SalvoDuration, 0f, float.MaxValue, 0f);
            w.GroundCost = ValidGroundStat(w, "GroundCost", w.GroundCost, 0f, float.MaxValue, 0f);
            w.GroundSpeed = ValidGroundStat(w, "GroundSpeed", w.GroundSpeed, -MostGroundSpeed, MostGroundSpeed, 0f);
            if (!float.IsNaN(w.AirborneSpeed))
                w.AirborneSpeed = ValidGroundStat(w, "AirborneSpeed", w.AirborneSpeed, -MostGroundSpeed, MostGroundSpeed, w.GroundSpeed);
            w.SalvoCount = ValidGroundCount(w, "SalvoCount", w.SalvoCount);
            w.ProjectileCount = ValidGroundCount(w, "ProjectileCount", w.ProjectileCount);
            if (!float.IsFinite(w.FireDelay) || w.FireDelay <= 0f)
            {
                Log.Warning($"Ground weapon '{w.UID}' at {w.DebugSourceFile} has FireDelay {w.FireDelay}: using {FallbackGroundFireDelay}");
                w.FireDelay = FallbackGroundFireDelay;
            }
            if (w.IsBeam && !(w.BeamDuration > 0f && float.IsFinite(w.BeamDuration)))
            {
                Log.Warning($"Ground weapon '{w.UID}' at {w.DebugSourceFile} is a beam with BeamDuration {w.BeamDuration}: it fires single shots instead");
                w.IsBeam = false;
            }
        }

        static int ValidGroundLevel(WeaponTemplate w, string field, int value)
        {
            if (value >= 0)
                return value;
            Log.Warning($"Ground weapon '{w.UID}' at {w.DebugSourceFile} has {field} {value}: using 0");
            return 0;
        }

        static int ValidGroundCount(WeaponTemplate w, string field, int value)
        {
            if (value >= 1)
                return value;
            Log.Warning($"Ground weapon '{w.UID}' at {w.DebugSourceFile} has {field} {value}: using 1");
            return 1;
        }

        static float ValidGroundStat(WeaponTemplate w, string field, float value, float min, float max, float fallback)
        {
            float valid = float.IsFinite(value) ? value.Clamped(min, max) : fallback;
            if (!valid.Equals(value))
                Log.Warning($"Ground weapon '{w.UID}' at {w.DebugSourceFile} has {field} {value}: using {valid}");
            return valid;
        }

        internal static bool TakesTooLongToCrossTheBattlefield(IWeaponTemplate w)
            => w.ProjectileSpeed > 0f && GroundFight.BattleWidth / w.ProjectileSpeed > GroundFight.SlowestFieldCrossing;

        static void AddGroundWeapon(WeaponTemplate w)
        {
            w.Tag_Ground = true;
            w.InitializeTemplate();
            GroundWeaponsDict[w.UID] = w;
        }

        internal static void AddWeaponForTesting(WeaponTemplate w) => WeaponsDict[w.UID] = w;
        internal static void RemoveWeaponForTesting(string uid) => WeaponsDict.Remove(uid);
        internal static Building AddBuildingForTesting(Building template)
        {
            template.AssignBuildingId(BuildingsById.Count);
            BuildingsById.Add(template);
            BuildingsDict[template.Name] = template;
            return template;
        }

        internal static void RemoveBuildingForTesting(Building template)
        {
            BuildingsDict.Remove(template.Name);
            if (BuildingsById.Count > 0 && BuildingsById[BuildingsById.Count - 1] == template)
                BuildingsById.RemoveAt(BuildingsById.Count - 1);
        }

        internal static void AddGroundWeaponForTesting(WeaponTemplate w)
        {
            AddGroundWeapon(w);
            ++GroundContentVersion;
        }

        internal static void RemoveGroundWeaponForTesting(string uid)
        {
            GroundWeaponsDict.Remove(uid);
            ++GroundContentVersion;
        }

        public static int GroundContentVersion { get; private set; }

        static readonly Map<string, GroundGear> GroundGearDict = new();

        public static IReadOnlyCollection<GroundGear> AllGroundGear => GroundGearDict.Values;

        public static bool GetGroundGear(string uid, out GroundGear gear)
        {
            gear = null;
            return uid != null && GroundGearDict.TryGetValue(uid, out gear);
        }

        public static GroundGear GetGroundGearOrNull(string uid) => GetGroundGear(uid, out GroundGear gear) ? gear : null;

        static void LoadGroundGear()
        {
            GroundGearDict.Clear();
            UIDEntityInfo<GroundGear>[] pieces = LoadUniqueEntitiesByFileUID<GroundGear>(
                "GroundGear", "LoadGroundGear", g => g.UID, modOnly: ModGroundOnly
            );
            foreach ((FileInfo file, GroundGear g, string uid) in pieces)
            {
                g.DebugSourceFile = file.RelPath();
                g.UID = uid;
                if (AddLoadedGroundGear(g))
                    ScaleGroundHP(g);
            }
        }

        internal static bool AddLoadedGroundGear(GroundGear g)
        {
            if (g.GroundMountLetters != null)
                g.GroundMount = GroundFight.TryParseGroundKinds(g.GroundMountLetters, out GroundMount mount) ? mount : GroundMount.None;
            if (g.GroundMount == GroundMount.None)
            {
                Log.Warning($"Ground gear '{g.UID}' at {g.DebugSourceFile} " + (g.GroundMountLetters == null ? "names no GroundMount" : $"has GroundMount '{g.GroundMountLetters}'")
                            + ": it needs one or more of the letters I, V, A or x. It is left out");
                return false;
            }
            g.Armor = ValidGearLevel(g, "Armor", g.Armor);
            g.APResist = ValidGearLevel(g, "APResist", g.APResist);
            g.GroundSpeed = ValidGearStat(g, "GroundSpeed", g.GroundSpeed, -MostGroundSpeed, MostGroundSpeed);
            if (!float.IsNaN(g.AirborneSpeed))
                g.AirborneSpeed = ValidGearStat(g, "AirborneSpeed", g.AirborneSpeed, -MostGroundSpeed, MostGroundSpeed, g.GroundSpeed);
            g.ShieldPowerMax = ValidGearStat(g, "ShieldPowerMax", g.ShieldPowerMax, 0f, MostShieldStat);
            g.ShieldRechargeRate = ValidGearStat(g, "ShieldRechargeRate", g.ShieldRechargeRate, 0f, MostShieldStat);
            g.ShieldRechargeCombatRate = ValidGearStat(g, "ShieldRechargeCombatRate", g.ShieldRechargeCombatRate, 0f, MostShieldStat);
            g.ShieldRechargeDelay = ValidGearStat(g, "ShieldRechargeDelay", g.ShieldRechargeDelay, 0f, MostShieldStat);
            g.HealPerSecond = ValidGearStat(g, "HealPerSecond", g.HealPerSecond, 0f, MostShieldStat);
            g.HitChanceBonus = ValidGearStat(g, "HitChanceBonus", g.HitChanceBonus, 0f, MostHitChanceBonus);
            g.GroundCost = ValidGearStat(g, "GroundCost", g.GroundCost, 0f, float.MaxValue);
            if (g.Picture.NotEmpty() && !TextureFileExists(g.Picture))
            {
                Log.Warning($"Ground gear '{g.UID}' at {g.DebugSourceFile} names a Picture 'Textures/{g.Picture}' that does not exist, so its picture stays empty");
                g.Picture = null;
            }
            GroundGearDict[g.UID] = g;
            return true;
        }

        public const float MostGroundSpeed = 1000f;
        public const float MostShieldStat = 1_000_000f;
        public const float MostHitChanceBonus = 10f;

        static int ValidGearLevel(GroundGear g, string field, int value)
        {
            if (value >= 0)
                return value;
            Log.Warning($"Ground gear '{g.UID}' at {g.DebugSourceFile} has {field} {value}: using 0");
            return 0;
        }

        static float ValidGearStat(GroundGear g, string field, float value, float min, float max, float fallback = 0f)
        {
            if (float.IsFinite(value) && value >= min && value <= max)
                return value;
            float valid = Math.Clamp(float.IsFinite(value) ? value : fallback, min, max);
            Log.Warning($"Ground gear '{g.UID}' at {g.DebugSourceFile} has {field} {value}: using {valid}");
            return valid;
        }

        internal static void AddGroundGearForTesting(GroundGear g)
        {
            GroundGearDict[g.UID] = g;
            ++GroundContentVersion;
        }

        internal static void RemoveGroundGearForTesting(string uid)
        {
            GroundGearDict.Remove(uid);
            ++GroundContentVersion;
        }

        static void LoadShipRoles()
        {
            ShipRoles.Clear();
            foreach (ShipRole shipRole in LoadEntities<ShipRole>("ShipRoles", "LoadShipRoles"))
            {
                if (Enum.TryParse(shipRole.Name, out RoleName key))
                    ShipRoles[key] = shipRole;
            }
            if (ShipRoles.Count == 0)
                Log.Error("Failed to load any ShipRoles! Make sure Content/ShipRoles/*.xml exist!");
        }

        static readonly Map<string, EconomicResearchStrategy> EconStrategies = new();

        public static EconomicResearchStrategy GetEconomicStrategy(string name) => EconStrategies[name];

        static void LoadEcoResearchStrats()
        {
            EconStrategies.Clear();
            foreach (var s in YamlParser.DeserializeArray<EconomicResearchStrategy>("EconomicResearchStrategies.yaml"))
                EconStrategies[s.Name] = s;
        }

        // Parsed Research.yaml (ResearchOptions modifiers). Loaded once per content load so
        // ResearchOptions doesn't re-read+parse the file for every empire.
        static IReadOnlyList<ResearchOptions.ResearchSettings> ResearchOptionSettings = Empty<ResearchOptions.ResearchSettings>.Array;

        public static IReadOnlyList<ResearchOptions.ResearchSettings> GetResearchOptionSettings() => ResearchOptionSettings;

        static void LoadResearchOptionSettings()
        {
            ResearchOptionSettings = ResearchOptions.ResearchSettings.LoadYaml();
        }

        static readonly Map<SunZone, Array<PlanetCategory>> ZoneDistribution = new();

        public static PlanetCategory RandomPlanetCategoryFor(SunZone sunZone, RandomBase random)
        {
            return random.Item(ZoneDistribution[sunZone]);
        }

        static void LoadSunZoneData()
        {
            GameLoadingScreen.SetStatus("SunZoneData");
            var zones = YamlParser.DeserializeArray<SunZoneData>("SunZoneData.yaml");
            ZoneDistribution.Clear();
            ZoneDistribution[SunZone.Near]    = SunZoneData.CreateDistribution(zones, SunZone.Near);
            ZoneDistribution[SunZone.Habital] = SunZoneData.CreateDistribution(zones, SunZone.Habital);
            ZoneDistribution[SunZone.Far]     = SunZoneData.CreateDistribution(zones, SunZone.Far);
            ZoneDistribution[SunZone.VeryFar] = SunZoneData.CreateDistribution(zones, SunZone.VeryFar);
        }

        static readonly Map<BuildRatio, Range[]> BuildRatios = new Map<BuildRatio, Range[]>();
        static readonly Random random = new Random();

        public static Range[] GetFleetRatios(BuildRatio canBuild)
        {
            return BuildRatios[canBuild];
        }

        static void LoadBuildRatios()
        {
            GameLoadingScreen.SetStatus("FleetBuildRatios");
            BuildRatios.Clear();
            var ratios = YamlParser.DeserializeArray<FleetBuildRatios>("FleetBuildRatios.yaml");
            foreach (BuildRatio canBuild in Enum.GetValues(typeof(BuildRatio)))
            {
                BuildRatios[canBuild] = FleetBuildRatios.GetRatiosFor(ratios, canBuild);
            }
        }

        // Added by RedFox
        static void LoadBlackboxSpecific()
        {
            TryDeserialize("ShipNames/ShipNames.xml", ref ShipNames);
            TryDeserialize("AgentMissions/AgentMissionData.xml", ref AgentMissionData);
        }

        public static Video LoadVideo(GameContentManager content, string videoPath)
        {
            string path = "Video/" + videoPath;
            if (GlobalStats.HasMod)
            {
                // Mod videos currently use .xnb pointer which references .wmv
                // but the internal XNA asset system can't handle relative paths correctly
                // for mods, so we need an extra "../" in front of the path
                string modVideo = "Content/../" + GlobalStats.ModPath + path + ".xnb";
                var info = new FileInfo(modVideo);
                if (info.Exists)
                    path = "../" + GlobalStats.ModPath + path + ".xnb";
            }

            Log.Write(ConsoleColor.Green, $"LoadVideo: {path}");
            var video = content.Load<Video>(path);
            if (video != null)
                return video;

            Log.Error($"LoadVideo failed: {path}");
            return content.Load<Video>("Video/Loading 2");
        }

        public static bool GetEncounter(Empire empire, string name, out Encounter encounter)
        {
            encounter = null;
            foreach (Encounter e in Encounters)
            {
                if (e.Faction == empire.data.Traits.Name && e.Name == name)
                {
                    encounter = e;
                    break;
                }
            }

            return encounter != null;
        }

        static IShipDesign Assert(IEmpireData e, string shipName, string usage)
        {
            if (shipName == null) // the ship is not defined
                return null;
            if (Ships.GetDesign(shipName, out IShipDesign design))
                return design;
            string empire = e == null ? "" : $" empire={e.Name,-20}";
            Log.Error($"Assert Ship Exists failed! {usage,-20}  ship={shipName,-20} {empire}");
            return null;
        }

        static void Assert(IEmpireData e, string shipName, string usage, Func<IShipDesign, bool> flag, string flagName)
        {
            IShipDesign design = Assert(e, shipName, usage);
            if (design == null && !e.IsFactionOrMinorRace)
                Log.Error($"Assert ship={usage} not defined for empire={e.Name,-20}");
            if (design != null && !flag(design))
                Log.Error($"Assert Ship.{flagName} failed! {usage,-20}  ship={design.Name,-20}  role={design.Role,-12}  empire={e.Name,-20}");
        }

        // a mod that turns salvage ops on without the content for them has them off, with a warning
        internal static void CheckModSalvageContent()
        {
            if (GlobalStats.HasMod && GlobalStats.Defaults.EnableSalvageOps && MissingSalvageContent() is { } missing)
            {
                Log.Warning($"Mod {GlobalStats.ModName} turns salvage ops on but has {missing}, so they are off");
                GlobalStats.Defaults.EnableSalvageOps = false;
            }
        }

        // what salvage ops need that the loaded content lacks, or null: a whole Salvage Platform and a salvage module
        static string MissingSalvageContent()
        {
            if (!Ships.GetDesign(ShipDesign.SalvagePlatformName, out IShipDesign platform))
                return $"no {ShipDesign.SalvagePlatformName} design";
            if (platform.InvalidModules != null) // redundant, as a design missing modules is dropped at load, but kept as a guard
                return $"no {platform.InvalidModules} for its {ShipDesign.SalvagePlatformName}";
            foreach (ShipModule module in ModuleTemplates.Values)
                if (module.Salvage)
                    return null;
            return "no salvage module";
        }

        // the race's salvage ship design, or null when it names none, or names a design that is not one
        public static IShipDesign SalvageShipDesignOf(EmpireData race)
            => Ships.GetDesign(race.DefaultSalvageShip, out IShipDesign ship) && ship.IsSalvageShip ? ship : null;

        // a major race whose techs unlock no hull of a freighter or of a constructor for it is reported at load
        static void CheckRacesCanBuildFreightersAndConstructors()
        {
            var freighterHulls = new HashSet<string>();
            var constructorHulls = new HashSet<string>();
            foreach (IShipDesign design in Ships.Designs)
            {
                if (!design.IsValidDesign || design.IsPlayerDesign)
                    continue;
                if (design.IsCandidateForTradingBuild)
                    freighterHulls.Add(design.Hull);
                if (design.IsConstructor)
                    constructorHulls.Add(design.Hull);
            }

            foreach (EmpireData e in Empires)
            {
                if (e.IsFactionOrMinorRace)
                    continue;

                if (!CanUnlockAnyHull(e.Traits.ShipType, TechsList, freighterHulls))
                    Log.Error($"Race {e.Name}: no tech unlocks a freighter's hull for ShipType {e.Traits.ShipType}, so its AI crashes the first time it builds a freighter");
                if (!CanUnlockAnyHull(e.Traits.ShipType, TechsList, constructorHulls))
                    Log.Error($"Race {e.Name}: no tech unlocks a constructor's hull for ShipType {e.Traits.ShipType}, so its AI crashes the first time it needs a constructor");
            }
        }

        // a hull taken from another race by trade, theft or conquest does not count
        internal static bool CanUnlockAnyHull(string shipType, IEnumerable<Technology> techs, HashSet<string> hulls)
        {
            foreach (Technology tech in techs)
            {
                for (int i = 0; i < tech.HullsUnlocked.Count; ++i)
                {
                    Technology.UnlockedHull hull = tech.HullsUnlocked[i];
                    if (hulls.Contains(hull.Name) && Technology.IsTypeUnlockableBy(hull.ShipType, shipType))
                        return true;
                }
            }
            return false;
        }

        // Added by RedFox: makes sure all required ship designs are present
        static void CheckForRequiredShipDesigns()
        {
            foreach (EmpireData e in Empires)
            {
                Assert(e, e.StartingShip,  "StartingShip");
                Assert(e, e.StartingScout, "StartingScout");
                Assert(e, e.ScoutShip,     "ScoutShip");
                Assert(e, e.PrototypeShip, "PrototypeShip");

                Assert(e, e.DefaultSmallTransport, "DefaultSmallTransport", s => s.IsFreighter, "IsFreighter");
                Assert(e, e.DefaultSmallTransport, "DefaultSmallTransport", s => s.IsCandidateForTradingBuild, "IsCandidateForTradingBuild");
                Assert(e, e.FreighterShip, "FreighterShip", s => s.IsFreighter, "IsFreighter");
                Assert(e, e.FreighterShip, "FreighterShip", s => s.IsCandidateForTradingBuild, "IsCandidateForTradingBuild");

                Assert(e, e.DefaultTroopShip,  "DefaultTroopShip",  s => s.IsSingleTroopShip, "IsSingleTroopShip");
                Assert(e, e.DefaultColonyShip, "DefaultColonyShip", s => s.IsColonyShip, "IsColonyShip");
                Assert(e, e.ColonyShip,        "ColonyShip",        s => s.IsColonyShip, "IsColonyShip");
                Assert(e, e.DefaultConstructor, "DefaultConstructor", s => s.IsConstructor, "IsConstructor");
                Assert(e, e.ConstructorShip,    "ConstructorShip",    s => s.IsConstructor, "IsConstructor");
                Assert(e, e.DefaultShipyard,    "DefaultShipyard",    s => s.IsShipyard,    "IsShipyard");

                Assert(e, e.DefaultAssaultShuttle, "DefaultAssaultShuttle");
                Assert(e, e.DefaultSupplyShuttle,  "DefaultSupplyShuttle", s => s.IsSupplyShuttle, "IsSupplyShuttle");
                Assert(e, e.DefaultResearchStation, "DefaultResearchStation", s => s.IsResearchStation, "IsResearchStation");
                Assert(e, e.DefaultMiningShip, "DefaultMiningShip", s => s.BaseCargoSpace > 0, "BaseCargoSpace");
                Assert(e, e.DefaultMiningStation, "DefaultMiningStation", s => s.IsMiningStation, "IsMiningStation");
                if (GlobalStats.Defaults.EnableSalvageOps)
                {
                    if (!e.IsFactionOrMinorRace && SalvageShipDesignOf(e) == null)
                        Log.Warning($"Race {e.Name} has no salvage ship design in DefaultSalvageShip ('{e.DefaultSalvageShip}')");
                }
            }

            string[] requiredShips =
            {
                /*meteors*/"Meteor A", "Meteor B", "Meteor C", "Meteor D", "Meteor E", "Meteor F", "Meteor G",
                /*debug*/"Bondage-Class Mk IIIa Cruiser", "Target Dummy",
                /*hangarhack*/"DynamicAntiShip", "DynamicInterceptor", "DynamicLaunch",
                /*defaults*/"Subspace Projector", "Supply Shuttle", "Assault Shuttle", "Terran Constructor", "Basic Research Station", "Basic Mining Station", "Dyson Swarm Controller"
            };

            foreach (string requiredShip in requiredShips)
            {
                Assert(null, requiredShip, "RequiredShip");
            }

            // with salvage ops off, as in a mod with no salvage designs, neither salvage check runs
            if (GlobalStats.Defaults.EnableSalvageOps)
                Assert(null, ShipDesign.SalvagePlatformName, "RequiredShip");

            GetWeaponTemplate(DysonSwarm.DysonSwarmLauncherTemplate, out IWeaponTemplate t);
            if (t == null)
                Log.Error($"Assert Weapon Template Exists failed! {DysonSwarm.DysonSwarmLauncherTemplate}.xml. " +
                    "Check BB+ Weapons/Mandatory directory for that file and copy it to your mod.");
        }
    }
}
