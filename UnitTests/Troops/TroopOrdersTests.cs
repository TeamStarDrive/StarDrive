using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Ship_Game.GameScreens.LoadGame;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A troop design sets for each team whether it backs away from a nearer enemy that can walk: a team whose Back away box
/// is unchecked holds its ground and fires standing until its squad falls back (4107). Keep formation, for the whole
/// design, has its teams walk at the speed of the slowest team that can walk, and keeps any team from going more than
/// 10 farther toward the enemy than its rearmost team (4106). Its Resolve is the Troop Doctrine's, or its own share of
/// its full HP below which the squad falls back, attacking and defending alike, in place of the doctrine's or the AI's
/// personality's share; a faction's squad still never falls back (4108). The design file keeps the three, a squad built
/// to the design carries them and a save keeps them, a squad that differs from its design in one of them can be refit
/// to it and is rated apart, the reference fight plays them, and the Armory shows a Back away box beside each team's
/// Close in box and an Orders box under Squad stats with Keep formation and a Resolve slider whose least step is Doctrine.
/// </summary>
[TestClass]
public class TroopOrdersTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Gun = "TEST_OrdersGun";
    const string Rifle = "TEST_OrdersRifle";
    const string SlowGun = "TEST_OrdersSlowGun";
    readonly Planet Homeworld;

    public TroopOrdersTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        DisarmBuildings(Homeworld);
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        foreach (string uid in new[] { Gun, Rifle, SlowGun })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
    }

    static void AddWeapon(string uid, float effective, float max, float speed = 0f)
        => ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = 0.001f, GroundDamageHard = 0.001f, HitChance = 0f, FireDelay = 1f,
            GroundEffectiveRange = effective, GroundMaxRange = max, GroundSpeed = speed, GroundMount = GroundMount.Any,
        });

    Troop Place(Empire owner, float x)
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", owner);
        foreach (TroopUnit unit in troop.Units)
        {
            TakeOffPieces(unit);
            unit.Weapon = null;
            unit.KeepsRange = false;
        }
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: a squad of {owner.Name} on the planet");
        Deploy(troop, x, 60f);
        return troop;
    }

    static void Arm(Troop troop, string weapon, int figure = -1)
    {
        foreach (TroopUnit unit in troop.Units)
            if (figure < 0 || unit.Figure == figure)
                unit.Weapon = weapon;
    }

    void Tick(float dt) => GroundFight.Update(Homeworld, dt);

    static float Between(TroopUnit a, TroopUnit b) => new Vector2(a.X, a.Y).Distance(new Vector2(b.X, b.Y));

    static TroopDesign Design(string orders)
        => TroopDesign.Parse("x", $"Version=5\nName=TEST_Orders\nTroop=Space Marine\nWeapons=Basic Rifle\n{orders}");

    [TestMethod]
    public void ATeamThatDoesNotBackAwayHoldsItsGroundAndFiresStandingWhileItsSquadmatesBackAway()
    {
        AddWeapon(Gun, effective: 20f, max: 40f);
        Troop targets = Place(Enemy, 162f);
        Troop walkers = Place(Player, 150f);
        Arm(targets, Gun);
        Arm(walkers, Gun);
        foreach (TroopUnit unit in walkers.Units)
            unit.HoldsGround = unit.Figure == 0;

        Tick(dt: 0.2f);
        foreach (TroopUnit unit in walkers.Units)
        {
            if (unit.Figure == 0)
            {
                AssertEqual(0.001f, 150f, unit.X, "the team that does not back away holds its ground (4107)");
                Assert.IsFalse(unit.Moving, "and fires standing");
            }
            else
            {
                AssertEqual(0.001f, 150f - walkers.SpeedOf(unit) * GroundFight.BackOffSpeedShare * 0.2f, unit.X,
                            "while its squadmates back away from the enemy nearer than their effective range");
                Assert.IsTrue(unit.Moving, "firing on the move");
            }
        }

        for (int i = 0; i < 30; ++i)
            Tick(dt: 1f);
        foreach (TroopUnit unit in walkers.Units.Where(u => u.Figure == 0))
        {
            Assert.IsNotNull(unit.Target, "setup: it still has a target");
            AssertEqual(0.001f, 150f, unit.X, "it stands there as long as its squad fights on");
        }
    }

    [TestMethod]
    public void ASquadThatKeepsFormationWalksAtItsSlowestTeamsSpeed()
    {
        AddWeapon(Gun, effective: 2f, max: 4f);
        AddWeapon(SlowGun, effective: 2f, max: 4f, speed: -2f);
        Place(Player, 230f);
        Troop walkers = Place(Enemy, 100f);
        Arm(walkers, Gun);
        Arm(walkers, SlowGun, figure: 0);
        TroopUnit slow = walkers.Units.First(u => u.Figure == 0);
        TroopUnit fast = walkers.Units.First(u => u.Figure == 1);
        float slowSpeed = walkers.SpeedOf(slow);
        float fastSpeed = walkers.SpeedOf(fast);
        Assert.IsTrue(slowSpeed > 0f && slowSpeed < fastSpeed, $"setup: one team walks slower, {slowSpeed} against {fastSpeed}");
        walkers.KeepsFormation = true;

        Tick(dt: 0.5f);
        foreach (TroopUnit unit in walkers.Units)
        {
            AssertEqual(0.001f, 100f + slowSpeed * 0.5f, unit.X, "every team walks at the slowest team's speed (4106)");
            Assert.IsTrue(unit.Moving, "on the move");
        }

        walkers.KeepsFormation = false;
        float x = fast.X;
        Tick(dt: 0.5f);
        AssertEqual(0.001f, x + fastSpeed * 0.5f, fast.X, "breaking formation, a team walks at its own speed");
    }

    [TestMethod]
    public void NoTeamOfASquadThatKeepsFormationGoesMoreThan10PastItsRearmostTeam()
    {
        AddWeapon(Gun, effective: 100f, max: 100f);
        AddWeapon(Rifle, effective: 2f, max: 4f);
        Deploy(Place(Player, 230f), 230f, 100f);
        Troop walkers = Place(Enemy, 100f);
        Arm(walkers, Rifle);
        Arm(walkers, Gun, figure: 0);
        walkers.KeepsFormation = true;

        for (int i = 0; i < 60; ++i)
            Tick(dt: 1f);
        float rear = walkers.Units.First(u => u.Figure == 0).X;
        foreach (TroopUnit unit in walkers.Units)
        {
            if (unit.Figure == 0)
            {
                AssertEqual(0.05f, 100f, Between(unit, unit.Target), "setup: the long-range team stops 100 from its targets");
            }
            else
            {
                AssertEqual(0.05f, rear + GroundFight.FormationLeash, unit.X, "the short-range teams stop 10 past it (4106)");
                Assert.IsFalse(unit.Moving, "and wait there standing, not sliding sideways toward targets off their line");
            }
        }

        walkers.KeepsFormation = false;
        for (int i = 0; i < 60; ++i)
            Tick(dt: 1f);
        foreach (TroopUnit unit in walkers.Units.Where(u => u.Figure != 0))
            Assert.IsTrue(unit.X > 200f, $"breaking formation, they walk on to their own range: {unit.X}");
    }

    [TestMethod]
    public void ASquadsOwnResolveTakesThePlaceOfTheDoctrinesAndThePersonalitysShareAttackingAndDefending()
    {
        Player.SetDoctrine(new TroopDoctrine { AttackInfantryPercent = 25, DefendInfantryPercent = 10 });
        Troop ours = ResourceManager.CreateTroop("Space Marine", Player);
        AssertEqual(TroopDesign.DoctrineResolve, ours.OwnResolve, "setup: a squad follows the doctrine unless its design says");
        AssertEqual(0.0001f, 0.25f, Player.FallBackShare(ours, defending: false), "setup: the doctrine's share attacking");
        AssertEqual(0.0001f, 0.1f, Player.FallBackShare(ours, defending: true), "setup: and defending");
        ours.OwnResolve = 40;
        AssertEqual(0.0001f, 0.4f, Player.FallBackShare(ours, defending: false), "its design's own share attacking (4108)");
        AssertEqual(0.0001f, 0.4f, Player.FallBackShare(ours, defending: true), "and the same share defending");
        ours.OwnResolve = 0;
        AssertEqual(0f, Player.FallBackShare(ours, defending: false), "Never: it fights to the end");

        Troop theirs = ResourceManager.CreateTroop("Space Marine", Enemy);
        theirs.OwnResolve = 45;
        AssertEqual(0.0001f, 0.45f, Enemy.FallBackShare(theirs, defending: false), "an AI squad's own share, in place of its personality's");
        AssertEqual(0.0001f, 0.45f, Enemy.FallBackShare(theirs, defending: true), "defending too");

        CreateAMinorFaction("Corsairs");
        Troop pirates = ResourceManager.CreateTroop("Space Marine", Faction);
        pirates.OwnResolve = 45;
        AssertEqual(0f, Faction.FallBackShare(pirates, defending: false), "a faction's squad still never falls back");

        AddWeapon(Gun, effective: 20f, max: 40f);
        Arm(Place(Enemy, 60f), Gun);
        Troop guards = Place(Player, 150f);
        foreach (TroopUnit unit in guards.Units)
            unit.HP = guards.UnitMaxHP * 0.3f;
        guards.OwnResolve = 40;
        Tick(dt: 0.1f);
        Assert.IsTrue(guards.FallingBack, "a defending squad at 30% falls back with its own share of 40%, where the doctrine's 10% would hold");
    }

    [TestMethod]
    public void TheDesignFileKeepsEachTeamsBackAwayAndTheDesignsKeepFormationAndResolve()
    {
        TroopDesign design = Design("BackAway=No; Yes; No\nKeepFormation=true\nResolve=35\n");
        Assert.IsTrue(!design.BacksAway(0) && design.BacksAway(1) && !design.BacksAway(2), "each team's Back away box");
        Assert.IsTrue(design.KeepFormation, "Keep formation");
        AssertEqual(35, design.Resolve, "its own Resolve");
        string text = design.ToText();
        StringAssert.Contains(text, "BackAway=No; Yes; No\n");
        StringAssert.Contains(text, "KeepFormation=true\n");
        StringAssert.Contains(text, "Resolve=35\n");
        Assert.IsTrue(design.SurvivesSave(), "the three survive a save");

        TroopDesign plain = Design("");
        Assert.IsTrue(plain.BacksAway(0) && plain.BacksAway(1) && plain.BacksAway(2), "a design that names none backs away with every team");
        Assert.IsFalse(plain.KeepFormation, "keeps no formation");
        AssertEqual(TroopDesign.DoctrineResolve, plain.Resolve, "and follows the doctrine");
        string plainText = plain.ToText();
        Assert.IsFalse(plainText.Contains("BackAway") || plainText.Contains("KeepFormation") || plainText.Contains("Resolve"),
                       $"and writes none of them: {plainText}");

        foreach (string value in new[] { "70", "-5", "most" })
            AssertEqual(TroopDesign.DoctrineResolve, Design($"Resolve={value}\n").Resolve,
                        $"Resolve={value} is no share from 0 to 50, so the squad follows the doctrine");

        Assert.IsTrue(ResourceManager.IsValidTroopDesign(design, "x"), "setup: the design is valid");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Design("BackAway=No; Maybe\n"), "x"),
                       "a Back away entry other than Yes or No leaves the design out, as a bad range does");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Design("BackAway=No; No; No; No\n"), "x"),
                       "and so does one for more teams than its body has");
    }

    [TestMethod]
    public void ASquadCarriesItsDesignsOrdersAndOneThatDiffersCanBeRefitAndIsRatedApart()
    {
        TroopDesign design = Design("BackAway=No; Yes; Yes\nKeepFormation=true\nResolve=35\n");
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, Player, out Troop squad), "setup: a squad of the design");
        foreach (TroopUnit unit in squad.Units)
            AssertEqual(unit.Figure == 0, unit.HoldsGround, "each team holds its ground or backs away as its design says");
        Assert.IsTrue(squad.KeepsFormation, "it keeps formation");
        AssertEqual(35, squad.OwnResolve, "with its design's own share");
        Assert.IsTrue(squad.WearsLoadoutOf(design), "it wears its design");

        design.Resolve = 20;
        Assert.IsFalse(squad.WearsLoadoutOf(design), "a squad whose Resolve differs from its design's can be refit to it, as with a Close in box");
        design.Resolve = 35;
        design.KeepFormation = false;
        Assert.IsFalse(squad.WearsLoadoutOf(design), "and one whose Keep formation box differs");
        design.KeepFormation = true;
        design.BackAway = new[] { "", "", "" };
        Assert.IsFalse(squad.WearsLoadoutOf(design), "and one whose Back away box differs");

        ulong key = squad.LoadoutKey();
        squad.KeepsFormation = false;
        Assert.AreNotEqual(key, squad.LoadoutKey(), "a squad that breaks formation is rated apart from one that keeps it");
        squad.KeepsFormation = true;
        squad.Units[0].HoldsGround = false;
        Assert.AreNotEqual(key, squad.LoadoutKey(), "and one whose team backs away from one whose team holds its ground");
    }

    static WeaponTemplate ReferenceGun(float effective, float max, float damage = 0f) => new()
    {
        UID = "TEST_OrdersReferenceGun", Name = "TEST_OrdersReferenceGun", GroundDamageSoft = damage, GroundDamageHard = damage,
        HitChance = 50f, FireDelay = 1f, GroundEffectiveRange = effective, GroundMaxRange = max,
    };

    static FightTeam ReferenceTeam(WeaponTemplate weapon, float speed, float hp = 20f) => new()
    {
        Units = 4, UnitHP = hp, Speed = speed, Kind = GroundMount.Infantry,
        Weapons = weapon != null ? new IWeaponTemplate[] { weapon } : Empty<IWeaponTemplate>.Array,
    };

    static FightSide ReferenceSide(bool keepsFormation, params FightTeam[] teams)
    {
        var side = new FightSide { Teams = teams, KeepsFormation = keepsFormation };
        ReferenceFight.Prepare(side);
        return side;
    }

    [TestMethod]
    public void TheReferenceFightPlaysBackAwayAndKeepFormation()
    {
        FightSide Closers() => ReferenceSide(false, ReferenceTeam(ReferenceGun(5f, 10f), speed: 5f, hp: 1_000_000f));
        FightTeam riflemen = ReferenceTeam(ReferenceGun(30f, 60f, damage: 4f), speed: 5f);
        ReferenceFight.Run(Closers(), ReferenceSide(false, riflemen), out _, out _);
        AssertEqual(0.001f, GroundFight.ReferenceFightDistance + ReferenceFight.Room, riflemen.X,
                    "setup: riflemen back away from a closing enemy to the end of their room");
        riflemen.HoldsGround = true;
        ReferenceFight.Run(Closers(), ReferenceSide(false, riflemen), out _, out _);
        Assert.IsTrue(riflemen.X < GroundFight.ReferenceFightDistance, $"holding their ground, they stand where they stopped: {riflemen.X} (4107)");

        FightSide Target() => ReferenceSide(false, ReferenceTeam(null, speed: 0f, hp: 1_000_000f));
        FightTeam gunners = ReferenceTeam(ReferenceGun(100f, 100f), speed: 5f);
        FightTeam shortRange = ReferenceTeam(ReferenceGun(2f, 4f), speed: 5f);
        ReferenceFight.Run(ReferenceSide(true, gunners, shortRange), Target(), out _, out _);
        AssertEqual(0.001f, 0f, gunners.X, "setup: the gunners have their target in range where they start");
        AssertEqual(0.001f, GroundFight.FormationLeash, shortRange.X, "keeping formation, the short-range team stops 10 past them (4106)");
        ReferenceFight.Run(ReferenceSide(false, gunners, shortRange), Target(), out _, out _);
        Assert.IsTrue(shortRange.X > 90f, $"breaking formation, it walks on to its own range: {shortRange.X}");
    }

    [TestMethod]
    public void ASquadsOrdersAreSaved()
    {
        Troop squad = Place(Player, 150f);
        squad.Units[0].HoldsGround = true;
        squad.KeepsFormation = true;
        squad.OwnResolve = 35;

        UState.StarDate = 1001f;
        SavedGame save = Universe.Save("UnitTest.TroopOrders", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Planet planet = loaded.UState.GetPlanet(Homeworld.Id);
        Troop[] squads = planet.Troops.GetTroopsOf(loaded.UState.Player).ToArray();
        Troop back = squads.Single(t => t.KeepsFormation);
        Assert.IsTrue(back.Units[0].HoldsGround && !back.Units[back.Units.Count - 1].HoldsGround, "each team's Back away box");
        AssertEqual(35, back.OwnResolve, "and its own Resolve");
        foreach (Troop other in squads.Where(t => t != back))
            AssertEqual(TroopDesign.DoctrineResolve, other.OwnResolve, "a squad that follows the doctrine still does");
    }

    void UpdateInput() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void Press(Vector2 at, ArmoryScreen screen)
    {
        try
        {
            MockInput.MousePos = at;
            UpdateInput();
            MockInput.LeftMouse = ButtonState.Pressed;
            UpdateInput();
            screen.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = ButtonState.Released;
            UpdateInput();
            screen.HandleInput(Universe.Input);
        }
    }

    [TestMethod]
    public void EachTeamCardHasABackAwayBoxAndTheOrdersBoxKeepFormationAndAResolveSliderWhoseLeastStepIsDoctrine()
    {
        bool paused = UState.Paused;
        Player.UnlockEmpireTroop("Space Marine");
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
            Assert.IsTrue(screen.Editor.NewDesign(marine), "setup: a marine design");
            screen.OnDesignChanged();
            TroopDesignEditor editor = screen.Editor;

            AssertEqual(3, screen.AwayChecksForTesting.Count, "each of the three teams has a Back away box (4107)");
            RectF area = screen.CardsAreaForTesting;
            screen.SetCardsAreaForTesting(new RectF(area.X, area.Y, 1010f, area.H));
            for (int f = 0; f < 3; ++f)
            {
                UICheckBox away = screen.AwayChecksForTesting[f];
                UICheckBox closeIn = screen.TeamChecksForTesting[f];
                Assert.IsTrue(away.Checked, "checked, as every team backs away at first");
                Assert.IsTrue(away.Y == closeIn.Y && away.X > closeIn.Right + 8f && away.Right < screen.CardRectForTesting(f).Right,
                              "beside its Close in box, on cards as wide as a 1680 screen gives them");
            }
            screen.SetCardsAreaForTesting(new RectF(area.X, area.Y, 330f, area.H));
            for (int f = 0; f < 3; ++f)
            {
                UICheckBox away = screen.AwayChecksForTesting[f];
                UICheckBox closeIn = screen.TeamChecksForTesting[f];
                Assert.IsTrue(away.X == closeIn.X && away.Y > closeIn.Bottom, "under it on a card too narrow for both");
                Assert.IsTrue(screen.TeamButtonsForTesting[2 * f].Y > away.Bottom, "above the card's buttons");
            }
            Press(screen.AwayChecksForTesting[1].Center, screen);
            Assert.IsFalse(editor.BacksAway(1), "unchecking it has that team hold its ground");
            Assert.IsTrue(editor.BacksAway(0) && editor.BacksAway(2), "only that team");
            UIButton copySecond = screen.TeamButtonsForTesting[2];
            copySecond.OnClick(copySecond);
            Assert.IsTrue(!editor.BacksAway(0) && !editor.BacksAway(2), "the second team's Copy to all gives every team its box");
            UIButton clearFirst = screen.TeamButtonsForTesting[1];
            clearFirst.OnClick(clearFirst);
            Assert.IsTrue(editor.BacksAway(0), "and Clear gives a team its basic design's box back");

            RectF orders = screen.OrdersRectForTesting;
            Assert.IsTrue(orders.Y >= screen.StatsRectForTesting.Bottom && orders.Bottom <= ArmoryFrame.Bottom(screen),
                          "the Orders box stands under Squad stats, on the screen");
            Assert.IsFalse(screen.FormationCheckForTesting.Checked, "Keep formation starts unchecked");
            Press(screen.FormationCheckForTesting.Center, screen);
            Assert.IsTrue(editor.KeepsFormation, "checking it keeps the design's teams together (4106)");

            FloatSlider resolve = screen.ResolveSliderForTesting;
            AssertEqual(TroopDesign.DoctrineResolve, editor.Resolve, "a new design follows the doctrine");
            AssertEqual(Localizer.Token(GameText.ResolveByDoctrine), resolve.StyledValue, "which the slider's least step shows (4108)");
            resolve.AbsoluteValue = 0f;
            AssertEqual(0, editor.Resolve, "the next step is Never");
            AssertEqual(Localizer.Token(GameText.ResolveNever), resolve.StyledValue, "and says so");
            resolve.AbsoluteValue = 0.35f;
            AssertEqual(35, editor.Resolve, "then the design's own share");
            AssertEqual("35%", resolve.StyledValue, "in percent");
            resolve.AbsoluteValue = -1f;
            AssertEqual(TroopDesign.DoctrineResolve, editor.Resolve, "and back to the doctrine at the least step");

            TroopDesign saved = editor.Design.Clone();
            saved.Resolve = 20;
            Assert.IsTrue(editor.Edit(saved), "setup: a design with its own share in the Armory");
            screen.OnDesignChanged();
            AssertEqual(0.001f, 0.2f, resolve.AbsoluteValue, "the slider shows the share of the design it loads");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }
}
