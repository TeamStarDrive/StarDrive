using System.Xml.Serialization;
using SDGraphics;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.Data.Serialization;
using Ship_Game.ExtensionMethods;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Ship_Game.Universe;
using Ship_Game.Universe.SolarBodies;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game
{
    [StarDataType]
    public sealed class Building
    {
        [StarData] public string Name;
        [StarData] public bool NoRandomSpawn; // this is for specific events which are added in game and not at start
        [StarData] public bool AllowShipBuilding;
        [StarData] public int NameTranslationIndex;
        [StarData] public int DescriptionIndex;
        [StarData] public int ShortDescriptionIndex;
        [StarData] public string ResourceCreated;
        [StarData] public string ResourceConsumed;
        [StarData] public float ConsumptionPerTurn;
        [StarData] public float OutputPerTurn;
        [StarData] public string CommodityRequired;
        [StarData] public bool IsCommodity;
        [StarData] public bool ShowOnPlanetList;
        [StarData] public bool WinsGame;
        [StarData] public bool BuildOnlyOnce;
        [StarData] public string EventOnBuild;
        [StarData(DefaultValue="")] public string EventTriggerUID = "";
        [StarData(DefaultValue=15)] public byte EventSpawnChance = 15;
        [StarData] public bool CanBuildAnywhere;
        [StarData] public float PlusTerraformPoints;
        [StarData] public float PlusProdPerRichness;
        [StarData] public float PlanetaryShieldStrengthAdded;
        [StarData] public float PlusFlatPopulation;
        [StarData] public float MaxFertilityOnBuild;
        [StarData] public string Icon;
        [StarData(DefaultValue=400f)] public float GroundHP = 400f;
        public const float BaseGroundHPPerStrength = 80f;
        public static float GroundHPPerStrength => BaseGroundHPPerStrength * Troop.HPScale;
        public bool IsAlive => GroundHP > 0f;
        public bool IsDestroyed => GroundHP <= 0f;
        [StarData(DefaultValue=true)] public bool Scrappable = true;
        [StarData(DefaultValue=true)] public bool Unique = true;
        [StarData] public string Weapon = "";
        [StarData] public float WeaponTimer;
        public bool Attackable;
        [StarData] public int SoftAttack;
        [StarData] public int HardAttack;
        [StarData] public int Defense; // Defense vs bombardment
        [StarData] public float PlusTaxPercentage;
        [StarData] public bool AllowInfantry;
        [StarData] public float Maintenance;
        [StarData] public float Income;
        [StarData] public float Cost;
        [StarData] public int StorageAdded;
        [StarData] public float PlusResearchPerColonist;
        [StarData] public string ExcludesPlanetType = "";
        [StarData] public float PlusFlatResearchAmount;
        [StarData] public float CreditsPerColonist;
        [StarData] public float PlusFlatFoodAmount;
        [StarData] public float PlusFoodPerColonist;
        [StarData] public float MaxPopIncrease;
        [StarData] public float PlusProdPerColonist;
        [StarData] public float PlusFlatProductionAmount;
        [StarData] public float SensorRange;
        [StarData] public float ShipRepair; // Note that thee is a multiplier in globals.yamls for this
        [StarData] public BuildingCategory Category;
        [StarData] public bool IsPlayerAdded;
        [StarData] public int DefenseShipsCapacity;
        [StarData] public RoleName DefenseShipsRole;
        [StarData] public float Infrastructure;
        [StarData] public bool DetectsRemnantFleet;
        [StarData] public bool CannotBeBombed;
        [StarData] public float IncreaseRichness;
        [StarData] public float FoodCache;
        [StarData] public float ProdCache;
        [StarData] public bool CanBeCreatedFromLava; // Can be created when lava is solidified
        [StarData] public bool ImmueToLava; // Cannot be destroyed by volcanic eruption lava
        [StarData] public bool CanBeTerraformed; // By level 1

        // XML Ignore because we load these from XML templates
        [XmlIgnore] public Weapon TheWeapon { get; private set; }
        [XmlIgnore] [StarData] public float Offense { get; private set; }
        [XmlIgnore] [StarData] public int CurrentNumDefenseShips { get; private set; }
        [XmlIgnore] public bool IsBadCacheResourceBuilding => 
            FoodCache > 0 && PlusFlatFoodAmount == 0 && PlusFoodPerColonist == 0 
            || ProdCache > 0 && PlusProdPerColonist == 0 && PlusFlatProductionAmount == 0 && PlusProdPerRichness == 0;

        public override string ToString()
            => $"BID:{BID} Name:{Name} Gross Cost:{Cost} +Tax:{PlusTaxPercentage}  Short:{GetShortDescrText()}";

        public float ActualCost(Empire e) => Cost * e.Universe.ProductionPace;

        [XmlIgnore] public LocalizedText TranslatedName  => new(NameTranslationIndex);
        [XmlIgnore] public LocalizedText DescriptionText => new(DescriptionIndex);

        // Each Building templates has a unique ID:
        [XmlIgnore] public int BID { get; private set; }
        public void AssignBuildingId(int bid) => BID = bid;

        public static int CapitalId, OutpostId, BiospheresId, SpacePortId, TerraformerId;
        public static int VolcanoId, ActiveVolcanoId, EruptingVolcanoId, Lava1Id, Lava2Id, Lava3Id;
        public static int Crater1Id, Crater2Id, Crater3Id, Crater4Id;

        [XmlIgnore] public bool IsSensor => SensorRange > 0;
        [XmlIgnore] public bool IsWeapon => Weapon.NotEmpty();
        [XmlIgnore] public bool IsCapital          => BID == CapitalId;
        [XmlIgnore] public bool IsOutpost          => BID == OutpostId;
        [XmlIgnore] public bool IsCapitalOrOutpost => BID == CapitalId || BID == OutpostId;
        [XmlIgnore] public bool IsBiospheres       => BID == BiospheresId;
        [XmlIgnore] public bool IsSpacePort        => BID == SpacePortId;
        [XmlIgnore] public bool IsTerraformer      => BID == TerraformerId;
        [XmlIgnore] public bool IsVolcano          => BID == VolcanoId || BID == ActiveVolcanoId || BID == EruptingVolcanoId;
        [XmlIgnore] public bool IsLava             => BID == Lava1Id || BID == Lava2Id || BID == Lava3Id;
        [XmlIgnore] public bool IsCrater           => BID == Crater1Id || BID == Crater2Id || BID == Crater3Id || BID == Crater4Id;
        [XmlIgnore] public bool IsDynamicUpdate    => IsLava | IsVolcano || IsCrater;
        [XmlIgnore] public SubTexture IconTex      => ResourceManager.Texture($"Buildings/icon_{Icon}_48x48");
        [XmlIgnore] public SubTexture IconTex64    => ResourceManager.Texture($"Buildings/icon_{Icon}_64x64");
        [XmlIgnore] public string IconPath64       => $"Buildings/icon_{Icon}_64x64";
        public float CostEffectivenessAt(Planet p) => MilitaryStrengthAt(p) / Cost.LowerBound(0.1f);
        [XmlIgnore] public bool HasLaunchedAllDefenseShips => CurrentNumDefenseShips <= 0;
        [XmlIgnore] private float DefenseShipStrength;
        [XmlIgnore] public float SpaceRange = 20000f;

        // the rest of a salvo weapon's shots, fired SalvoTimer / SalvoCount apart as ships do
        int SalvoShotsLeft;
        float SalvoShotTimer;
        Ship SalvoTarget;

        // a one-per-empire building can be planned, but a blueprint never scraps one
        [XmlIgnore] public bool CanBePlanned => !IsCapitalOrOutpost
            && !IsBiospheres
            && !IsDynamicUpdate
            && !IsTerraformer
            && !IsCommodity
            && Scrappable;

        [XmlIgnore] public bool IsSuitableForBlueprints => CanBePlanned && !BuildOnlyOnce;

        // these appear in Hardcore Ruleset
        public static int FissionablesId, MineFissionablesId, FuelRefineryId;

        [XmlIgnore] public float GroundHPMax => ResourceManager.GetBuildingTemplate(BID).GroundHP;
        [XmlIgnore] float GroundHPShare
        {
            get
            {
                float max = GroundHPMax;
                return max > 0f ? GroundHP / max : 1f;
            }
        }

        public const float GroundFireJitterShare = 0.1f;

        public static float GroundFireJitterMax(IWeaponTemplate weapon, float delayFactor)
            => weapon.FireDelay * delayFactor * GroundFireJitterShare;

        public float GroundFireDelayFactor(int planetLevel) => FireDelayFactorAt(planetLevel, GroundHPShare);

        public static float FullHealthFireDelayFactor(int planetLevel) => FireDelayFactorAt(planetLevel, 1f);

        static float FireDelayFactorAt(int planetLevel, float hpShare)
        {
            float speedUp = planetLevel * hpShare;
            return speedUp > 1f ? 1f / speedUp : 1f;
        }

        [StarDataDeserialized]
        public void OnDeserialized()
        {
            Building template = ResourceManager.GetBuildingTemplate(Name);

            BID = template.BID;

            // Patching: because of some game data changes, these values need to be patched
            //           from latest building templates
            ShipRepair = template.ShipRepair;
            NameTranslationIndex = template.NameTranslationIndex;
            DescriptionIndex = template.DescriptionIndex;
            ShortDescriptionIndex = template.ShortDescriptionIndex;
            Attackable = template.Attackable;
        }

        public Building Clone()
        {
            var b = (Building)MemberwiseClone();
            b.TheWeapon = null;
            return b;
        }

        void CreateWeapon(UniverseState us, int planetLevel)
        {
            if (IsWeapon && ResourceManager.GetWeaponTemplate(Weapon, out IWeaponTemplate t))
            {
                TheWeapon = new(us, t, null, null);
                SpaceRange = TheWeapon.BaseRange;
                UpdateOffense(planetLevel, us);
            }
        }

        // its weapon's range with the owner's range bonuses
        public float ActualSpaceRange(Empire owner)
        {
            if (TheWeapon == null || owner == null)
                return SpaceRange;
            float range = SpaceRange;
            foreach (WeaponTag tag in TheWeapon.ActiveWeaponTags)
                range += owner.data.WeaponTags[tag].Range * SpaceRange;
            return range;
        }

        public int GroundWeaponSlots;
        public string DefaultGroundWeapon;
        public string ZoomedPicture;
        public int GroundArmor = 5;
        public int APResist;
        public float InterceptChance;
        [XmlIgnore] [StarData] public float[] GroundSlotCooldowns;
        [XmlIgnore] [StarData] public int[] GroundSlotSalvoLeft;
        [XmlIgnore] [StarData] public TroopUnit[] GroundSlotTargets;
        [XmlIgnore] [StarData] public string[] GroundSlotWeapons;
        [XmlIgnore] [StarData] public Array<int> MetByEmpires;
        [XmlIgnore] [StarData] public float FieldX;
        [XmlIgnore] [StarData] public float FieldY;

        [XmlIgnore] public int ActualGroundArmor => ResourceManager.GetBuildingTemplate(BID).GroundArmor;
        [XmlIgnore] public int ActualAPResist => ResourceManager.GetBuildingTemplate(BID).APResist;

        [XmlIgnore] public int GroundSlots => GroundSlotsOf(ResourceManager.GetBuildingTemplate(BID));

        [XmlIgnore] public float ActualInterceptChance => InterceptChanceOf(ResourceManager.GetBuildingTemplate(BID));

        public static float InterceptChanceOf(Building template) => GroundSlotsOf(template) > 0 ? template.InterceptChance : 0f;

        public static int GroundSlotsOf(Building template)
        {
            if (!template.Attackable)
                return 0;
            if (template.GroundWeaponSlots > 0)
                return template.GroundWeaponSlots;
            return template.SoftAttack > 0 || template.HardAttack > 0 ? 1 : 0;
        }

        public IWeaponTemplate GroundWeapon(int slot, Empire owner)
        {
            if (slot < 0 || slot >= GroundSlots)
                return null;
            string[] locked = GroundSlotWeapons;
            if (locked != null && slot < locked.Length)
                return ResourceManager.GetGroundWeaponOrNull(locked[slot]);
            return owner?.GroundWeaponForSlot(slot)
                ?? ResourceManager.GetGroundWeaponOrNull(ResourceManager.GetBuildingTemplate(BID).DefaultGroundWeapon);
        }

        public void LockGroundWeapons(Empire owner)
        {
            GroundSlotWeapons = null;
            var locked = new string[GroundSlots];
            for (int slot = 0; slot < locked.Length; ++slot)
                locked[slot] = GroundWeapon(slot, owner)?.UID;
            GroundSlotWeapons = locked;
        }

        public float GroundDamagePerSecond(Empire owner, bool hard, int planetLevel, bool rated = false, bool fullHealth = false)
        {
            float factor = fullHealth ? FullHealthFireDelayFactor(planetLevel) : GroundFireDelayFactor(planetLevel);
            float dps = 0f;
            for (int slot = 0; slot < GroundSlots; ++slot)
            {
                IWeaponTemplate w = GroundWeapon(slot, owner);
                if (w == null)
                    continue;
                float slotDps = WeaponTemplate.GroundDamagePerSecond(w, owner?.data, hard);
                if (rated)
                    slotDps *= RatedShare(w, hard);
                float cycle = WeaponTemplate.GroundFiringCycle(w);
                float actual = WeaponTemplate.GroundFiringCycle(w, factor) + GroundFireJitterMax(w, factor) / 2f;
                dps += cycle > 0f ? slotDps * cycle / actual : slotDps;
            }
            return dps;
        }

        static float RatedShare(IWeaponTemplate w, bool hard)
            => GroundFight.HitChanceFactor(w, 0f, hard ? GroundFight.ReferenceVehicleSpeed : GroundFight.ReferenceSoldierSpeed)
             * GroundFight.AimFactor(w, lead: null, keepsRange: false, speed: 0f, level: 0, stabilized: true)
             * (hard ? GroundFight.VehicleHitShare(w, airborneShooter: false, airShare: 0f) : GroundFight.SoldierHitShare(w));

        public float GroundStrength(Planet planet)
        {
            Empire owner = planet.Owner;
            if (owner == null || owner.IsFaction)
                return FormulaGroundStrength(owner, planet.Level, fullHealth: false);
            float full = FormulaGroundStrength(owner, planet.Level, fullHealth: true);
            return full > 0f ? owner.StrengthOf(owner.RateBuilding(this, planet.Level)) * FormulaGroundStrength(owner, planet.Level, fullHealth: false) / full : 0f;
        }

        internal float FormulaGroundStrength(Empire owner, int planetLevel, bool fullHealth)
        {
            float hp = fullHealth ? ResourceManager.GetBuildingTemplate(BID).GroundHP : GroundHP;
            float soft = GroundDamagePerSecond(owner, hard: false, planetLevel, rated: true, fullHealth);
            float hard = GroundDamagePerSecond(owner, hard: true, planetLevel, rated: true, fullHealth);
            return Troop.StrengthOf(hp, (soft + hard) / 2f, ActualGroundArmor, vehicle: true);
        }

        internal ulong LoadoutKey(Empire owner, int planetLevel)
        {
            ulong key = Troop.Mix(Troop.Mix(9UL, (ulong)BID), (ulong)planetLevel + 1000UL);
            for (int slot = 0; slot < GroundSlots; ++slot)
                key = Troop.Mix(key, GroundWeapon(slot, owner)?.UID);
            return key;
        }

        sealed record GroundWeaponNamesCache(IWeaponTemplate[] From, Language Language, string Names);

        GroundWeaponNamesCache WeaponNamesCache;

        public string GroundWeaponNames(Empire owner)
        {
            int slots = GroundSlots;
            GroundWeaponNamesCache cache = WeaponNamesCache;
            if (cache != null && cache.From.Length == slots && cache.Language == GlobalStats.Language)
            {
                bool same = true;
                for (int slot = 0; same && slot < slots; ++slot)
                    same = cache.From[slot] == GroundWeapon(slot, owner);
                if (same)
                    return cache.Names;
            }

            var from = new IWeaponTemplate[slots];
            var names = new Array<string>();
            for (int slot = 0; slot < slots; ++slot)
            {
                IWeaponTemplate w = GroundWeapon(slot, owner);
                from[slot] = w;
                if (w != null)
                    names.AddUnique(WeaponTemplate.GroundDisplayName(w));
            }
            string joined = string.Join(", ", names);
            WeaponNamesCache = new(from, GlobalStats.Language, joined);
            return joined;
        }

        public void EnsureGroundSlotState(int slots)
        {
            if (GroundSlotCooldowns?.Length == slots && GroundSlotSalvoLeft?.Length == slots
                && GroundSlotTargets?.Length == slots)
                return;
            GroundSlotCooldowns = new float[slots];
            GroundSlotSalvoLeft = new int[slots];
            GroundSlotTargets = new TroopUnit[slots];
        }

        public void ApplyGroundDamage(Planet p, float damage) => ApplyDamageAndRemoveIfDestroyed(p, damage);

        public float ActualFireDelay(int planetLevel)
        {
            if (TheWeapon == null || !(GroundHP > 0f))
                return 1;

            float fireDelay = (TheWeapon.FireDelay / planetLevel / GroundHPShare).UpperBound(TheWeapon.FireDelay);
            return fireDelay;
        }

        // after a launch that launches nothing, the hangar waits this long before it looks for a target again
        const float DefenseShipRetrySeconds = 5f;
        float DefenseShipRetryTimer;

        // a new fight or a new owner does not wait out a failed launch from before
        public void EndLaunchWait() => DefenseShipRetryTimer = 0f;

        bool CanLaunchDefenseShips(Empire empire) => !HasLaunchedAllDefenseShips && empire.Money > 100 && DefenseShipRetryTimer <= 0f;

        static IShipDesign GetDefenseShipName(RoleName roleName, Empire empire) 
                    => ShipBuilder.PickCostEffectiveShipToBuild(roleName, empire, 
                        empire.Money - 90, empire.Money/10);

        // whether a defense ship launched at the target
        bool LaunchDefenseShips(Planet p, Ship target, Empire empire)
        {
            if (CurrentNumDefenseShips <= 0 || target == null)
                return false;

            IShipDesign selectedShip = GetDefenseShipName(DefenseShipsRole, empire);
            if (selectedShip == null) // the empire does not have any ship of this role to launch
            {
                DefenseShipRetryTimer = DefenseShipRetrySeconds;
                return false;
            }

            Vector2 launchVector = NewMathExt.RandomOffsetAndDistance(p.Position, 1000, p.Random);
            Ship defenseShip = Ship.CreateDefenseShip(p.Universe, selectedShip.Name, empire, launchVector, p);
            if (defenseShip == null)
            {
                Log.Warning($"Could not create defense ship, ship name = {selectedShip}");
                DefenseShipRetryTimer = DefenseShipRetrySeconds;
                return false;
            }

            defenseShip.Level = empire.data.BonusFighterLevels.LowerBound(3);
            UpdateCurrentDefenseShips(-1);
            empire.ChargeCreditsHomeDefense(defenseShip);
            return true;
        }

        public void UpdateOffense(Planet p) => UpdateOffense(p.Level, p.Universe);

        public void UpdateOffense(int planetLevel, UniverseState us)
        {
            if (IsWeapon)
            {
                if (TheWeapon == null)
                    CreateWeapon(us, planetLevel);

                if (TheWeapon != null)
                    Offense = TheWeapon.CalculateOffense(null) * planetLevel; // fire delay is shorter when planet level is higher
            }
        }

        public void UpdateDefenseShipBuildingOffense(Empire empire, Planet p)
        {
            if (DefenseShipsCapacity <= 0)
                return;

            Offense = 0;
            UpdateOffense(p);
            IShipDesign pickedShip = ShipBuilder.PickFromCandidates(DefenseShipsRole, empire);

            if (pickedShip != null)
                DefenseShipStrength = pickedShip.GetStrength(empire) * DefenseShipsCapacity;

            Offense += DefenseShipStrength;
        }

        public void UpdateCurrentDefenseShips(int num)
        {
            if (DefenseShipsCapacity > 0)
                CurrentNumDefenseShips = (CurrentNumDefenseShips + num).Clamped(0, DefenseShipsCapacity);
        }

        public bool UpdateSpaceCombatActions(FixedSimTime timeStep, Planet p)
        {
            if (!IsWeapon && DefenseShipsCapacity == 0)
                return false;

            bool canFireWeapon = false;
            if (TheWeapon != null)
            {
                WeaponTimer -= timeStep.FixedTime;
                canFireWeapon = WeaponTimer <= 0f;
                ContinueSalvo(timeStep, p);
            }

            if (DefenseShipRetryTimer > 0f)
                DefenseShipRetryTimer -= timeStep.FixedTime;
            bool canLaunchShips = CanLaunchDefenseShips(p.Owner);

            if (canFireWeapon || canLaunchShips)
            {
                // this scan is pretty expensive
                float spaceRange = ActualSpaceRange(p.Owner);
                float range = canFireWeapon && canLaunchShips ? spaceRange.LowerBound(20000) : spaceRange;
                Ship target = p.ScanForSpaceCombatTargets(TheWeapon, range, canLaunchShips);
                if (target != null)
                {
                    bool acted = canFireWeapon;
                    if (canFireWeapon)
                    {
                        TheWeapon.FireFromPlanet(p, target);
                        // time past the delay carries over, up to one step, so a slow sim keeps the rate
                        WeaponTimer = ActualFireDelay(p.Level) + WeaponTimer.LowerBound(-timeStep.FixedTime);
                        if (TheWeapon.SalvoCount > 1 && !TheWeapon.IsBeam)
                        {
                            SalvoShotsLeft = TheWeapon.SalvoCount - 1;
                            SalvoShotTimer = 0f;
                            SalvoTarget = target;
                        }
                    }
                    if (canLaunchShips)
                        acted |= LaunchDefenseShips(p, target, p.Owner);
                    return acted; // a target counts as a fight near the colony only when the building fires or launches at it
                }
            }
            return false;
        }

        public void EndSalvo()
        {
            SalvoShotsLeft = 0;
            SalvoTarget = null;
        }

        void ContinueSalvo(FixedSimTime timeStep, Planet p)
        {
            if (SalvoShotsLeft <= 0)
                return;

            if (SalvoTarget is not { Active: true, Dying: false } || !p.Owner.IsEmpireAttackable(SalvoTarget.Loyalty)
                || !SalvoTarget.Position.InRadius(p.Position, ActualSpaceRange(p.Owner)))
            {
                EndSalvo();
                return;
            }

            SalvoShotTimer += timeStep.FixedTime;
            float timeBetweenShots = TheWeapon.SalvoDuration / TheWeapon.SalvoCount;
            if (SalvoShotTimer < timeBetweenShots)
                return;

            SalvoShotTimer -= timeBetweenShots;
            TheWeapon.FireFromPlanet(p, SalvoTarget);
            if (--SalvoShotsLeft == 0)
                SalvoTarget = null;
        }

        public bool TryLandOnBuilding(Ship ship)
        {
            RoleName roleName = ship.DesignRole;
            if (DefenseShipsRole == roleName && CurrentNumDefenseShips < DefenseShipsCapacity)
            {
                UpdateCurrentDefenseShips(1);
                return true;
            }

            return false;
        }

        public float MaxFertilityOnBuildFor(Empire empire, PlanetCategory category) 
            => Empire.RacialEnvModifer(category, empire) * MaxFertilityOnBuild;

        public float ActualMaintenance(Planet p) => Maintenance * p.Owner.data.Traits.MaintMultiplier;
        public float ActualMaintenance(Empire e) => Maintenance * e.data.Traits.MaintMultiplier;

        [XmlIgnore]
        public bool EventHere => !string.IsNullOrEmpty(EventTriggerUID) || Name == "Dynamic Crash Site";
        [XmlIgnore]
        public bool IsAttackable => Attackable;
        [XmlIgnore]
        public bool IsMoneyBuilding => CreditsPerColonist > 0 || PlusTaxPercentage > 0 || Income > 0;
        [XmlIgnore]
        public bool ProducesProduction => PlusFlatProductionAmount > 0 || PlusProdPerColonist > 0 || PlusProdPerRichness > 0;
        [XmlIgnore]
        public bool ProducesResearch   => PlusResearchPerColonist > 0 || PlusFlatResearchAmount > 0;
        [XmlIgnore]
        public bool ProducesFood       => PlusFlatFoodAmount > 0 || PlusFoodPerColonist > 0;
        [XmlIgnore]
        public bool ProducesPopulation => PlusFlatPopulation > 0;
        [XmlIgnore]
        public bool IsHarmfulToEnv => MaxFertilityOnBuild < 0;
        [XmlIgnore]
        public bool IsMilitary => Attackable
                               && !IsCapitalOrOutpost
                               && MaxPopIncrease.AlmostZero(); // FB - pop relevant because of CA

        [XmlIgnore] 
        public bool IsEventTerraformer => IsCommodity && PlusTerraformPoints > 0;

        public bool GoodFlatProduction(Planet p) =>
            PlusFlatProductionAmount > 0 || PlusProdPerRichness > 0 && p.MineralRichness > 0.2f;

        public bool GoodFlatFood() => PlusFlatFoodAmount > 0;

        public bool AssignBuildingToTilePlanetCreation(Planet p, out PlanetGridSquare tile)
        {
            tile = AssignBuildingToRandomTile(p);
            if (tile != null)
                return true;

            if (EventHere && !CanBuildAnywhere) // set a random tile habitable for the event
            {
                PlanetGridSquare targetTile = p.Random.Item(p.TilesList);
                targetTile.SetHabitable(true);
                tile = AssignBuildingToRandomTile(p);
                return tile != null;
            }
            return false;
        }

        public PlanetGridSquare AssignBuildingToRandomTile(Planet planet)
        {
            var list = planet.TilesList.Filter(pgs => pgs.NoBuildingOnTile && (CanBuildAnywhere 
                                                                                ? !pgs.Habitable 
                                                                                : pgs.Habitable));

            if (list.Length == 0 && CanBuildAnywhere && !IsBiospheres) // try any tile available
                list = planet.TilesList.Filter(pgs => pgs.Building == null);

            if (list.Length == 0)
                return null;

            PlanetGridSquare target = planet.Random.Item(list);
            target.PlaceBuilding(this, planet);
            return target;
        }

        public bool AssignBuildingToTileOnColonize(Planet planet)
        {
            return AssignBuildingToRandomTile(planet) != null;
        }

        public bool AssignBuildingToTile(Building b, ref PlanetGridSquare where, Planet planet)
        {
            // only validate the location
            if (where != null)
                return where.CanEnqueueBuildingHere(b);

            if (b.IsBiospheres)
            {
                where = planet.PreferredBiosphereTile(b);
                return where != null;
            }

            PlanetGridSquare[] freeSpots = planet.TilesList.Filter(pgs => pgs.CanEnqueueBuildingHere(b));
            if (freeSpots.Length > 0)
                where = planet.Random.Item(freeSpots);
            return where != null;
        }

        public float MilitaryStrengthAt(Planet p)
        {
            float score = 0f;
            if (IsMilitary)
            {
                score += FormulaGroundStrength(p?.Owner, p?.Level ?? 0, fullHealth: true);
                score += PlanetaryShieldStrengthAdded;
                score += ActualInterceptChance * 20f;
                if (AllowInfantry)
                    score += 50f;
                score += DefenseShipScore();
            }

            if (IsWeapon && ResourceManager.GetWeaponTemplate(Weapon, out IWeaponTemplate t))
                score += t.CalculateOffense(null) * (p?.Level ?? 0) * 0.1f;
            return score;
        }

        float DefenseShipScore()
        {
            if (DefenseShipsCapacity <= 0 || DefenseShipsRole == RoleName.disabled)
                return 0f;
            float perShip = DefenseShipsRole switch
            {
                RoleName.drone    => 3f,
                RoleName.fighter  => 5f,
                RoleName.corvette => 10f,
                RoleName.frigate  => 20f,
                _                 => 50f,
            };
            return perShip * DefenseShipsCapacity;
        }
        
        // Calculate the actual ShipRepair of this building after applying bonuses
        public float ActualShipRepair(Planet p)
        {
            int level = (p?.Owner != null ? p.Level : 0);
            return ActualShipRepair(level);
        }

        public float ActualShipRepair(int planetLevel)
        {
            float baseRepairRate = ShipRepair * GlobalStats.Defaults.BaseShipyardRepair;
            float levelBonus = planetLevel * GlobalStats.Defaults.BonusRepairPerColonyLevel;
            return baseRepairRate * levelBonus;
        }

        public string GetShortDescrText(Planet p = null)
        {
            if (ShortDescriptionIndex > 0)
                return new LocalizedText(ShortDescriptionIndex).Text;

            bool comma = false;
            string text = "";
            if (MaxFertilityOnBuild.NotZero())
            {
                text += p?.Owner == null 
                    ? $"{BuildShortDescString(MaxFertilityOnBuild, GameText.MaxFerfilityOnBuild, ref comma)}" 
                    : $"{BuildShortDescString(MaxFertilityOnBuildFor(p.Owner, p.Category), GameText.MaxFerfilityOnBuild, ref comma)}";
            }

            if (PlusFoodPerColonist.NotZero())
            {
                text += p?.Owner == null 
                    ? $"{BuildShortDescString(PlusFoodPerColonist, GameText.FoodPerColonist, ref comma, timesStat: GameText.Fertility)}"
                    : $"{BuildShortDescString(ColonyResource.FoodYieldFormula(p.Fertility, PlusFoodPerColonist-1), GameText.FoodPerColonist, ref comma)}";
            }

            if (PlusFlatFoodAmount.NotZero())
                text += $"{BuildShortDescString(PlusFlatFoodAmount, GameText.FoodPerTurn, ref comma)}";

            if (IncreaseRichness.NotZero())
                text += $"{BuildShortDescString(IncreaseRichness, GameText.MineralRichness, ref comma)}";

            if (PlusProdPerColonist.NotZero())
            {
                text += p?.Owner == null
                    ? $"{BuildShortDescString(PlusProdPerColonist, GameText.ProdPerColonist, ref comma, timesStat: GameText.Richness)}"
                    : $"{BuildShortDescString(ColonyResource.ProdYieldFormula(p.MineralRichness, PlusProdPerColonist - 1, p.Owner), GameText.ProdPerColonist, ref comma)}";
            }

            if (PlusFlatProductionAmount.NotZero())
                text += $"{BuildShortDescString(PlusFlatProductionAmount, GameText.ProdPerTurn, ref comma)}";

            if (PlusProdPerRichness.NotZero())
                text += $"{BuildShortDescString(PlusProdPerRichness, GameText.ProductionPerRichness, ref comma)}";

            if (PlusResearchPerColonist.NotZero())
                text += $"{BuildShortDescString(PlusResearchPerColonist, GameText.ResearchPerTurnPerAssigned, ref comma)}";

            if (PlusFlatResearchAmount.NotZero())
                text += $"{BuildShortDescString(PlusFlatResearchAmount, GameText.ResearchPerTurn, ref comma)}";

            if (CreditsPerColonist.NotZero())
                text += $"{BuildShortDescString(CreditsPerColonist, GameText.CreditsAddedPerColonist, ref comma)}";

            if (PlusTaxPercentage.NotZero())
                text += $"{BuildShortDescString(PlusTaxPercentage*100, GameText.IncreaseToTaxIncomes, ref comma, percent: true)}";

            if (MaxPopIncrease.NotZero())
                text += $"{BuildShortDescString(MaxPopIncrease/1000, GameText.PopMax, ref comma)}";

            if (PlusFlatPopulation.NotZero())
                text += $"{BuildShortDescString(PlusFlatPopulation, GameText.PlusFlatPop, ref comma)}";

            if (Infrastructure.NotZero())
                text += $"{BuildShortDescString(Infrastructure, GameText.Infrastructure, ref comma)}";

            if (ShipRepair.NotZero())
            {
                text += p?.Owner == null
                    ? $"{BuildShortDescString(ActualShipRepair(planetLevel: 1), GameText.ShipRepair, ref comma, timesStat: GameText.ColonyLevel)}"
                    : $"{BuildShortDescString(ActualShipRepair(p), GameText.ShipRepair, ref comma)}";
            }

            if (StorageAdded != 0)
                text += $"{BuildShortDescString(StorageAdded, GameText.MaxStorage, ref comma)}";

            if (PlanetaryShieldStrengthAdded.NotZero())
                text += $"{BuildShortDescString(PlanetaryShieldStrengthAdded, GameText.PlanetaryShieldStrengthAdded, ref comma)}";

            if (Income > 0 )
                text += $"{BuildShortDescString(Income, GameText.CreditsPerTurn, ref comma)}";

            return text;
        }

        string BuildShortDescString(float value, GameText text, ref bool comma, bool percent = false, GameText? timesStat = null)
        {
            string shortDesc = "";
            if (comma)
                shortDesc = ", ";

            shortDesc = value > 0 ? $"{shortDesc}+" : $"{shortDesc}";
            string percentage = percent ? "%" : "";
            string times = timesStat != null ? $" (x {new LocalizedText(timesStat.Value).Text})" : "";
            shortDesc = $"{shortDesc}{value.RoundToFractionOf100()}{percentage}{times} {new LocalizedText(text).Text}";
            comma = true;
            return shortDesc;
        }

        public void ApplyDamageAndRemoveIfDestroyed(Planet p, float damage)
        {
            if (IsDestroyed) // only allow destroying once
                return;

            GroundHP -= damage;
            if (GroundHP <= 0f)
            {
                p.DestroyBuilding(this);
            }
        }

        public void ApplyRepair(float hp)
        {
            Building t = ResourceManager.GetBuildingTemplate(BID);
            GroundHP = (GroundHP + hp).Clamped(0f, t.GroundHP);
        }
    }
}
