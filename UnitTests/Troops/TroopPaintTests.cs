using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Data;
using Color = Microsoft.Xna.Framework.Color;

namespace UnitTests.Troops;

/// <summary>
/// A team wears its color on its troop type's paint (3040 A, 3045 A, 3110, 3119): the troop XML names the paint as one hue
/// of its art with a range around it, or as the art's gray parts, or as a mask picture beside each picture, and may cap
/// the brightness so flashes in the paint's hue stay as drawn. The game finds the paint in each picture, keeps its
/// shading up to the paint's brightest part, and draws it again over the picture in the team's color, a picture of the
/// whole squad in team 1's (3121). Only a player squad of a player design with a color is painted, and it follows its
/// design's current colors: the empire's color or one of the swatches. Every other squad, and one whose design is gone
/// or left on Original, keeps the art's own colors (3111, 3112). Creatures have no paint.
/// </summary>
[TestClass]
public class TroopPaintTests : StarDriveTest
{
    const string Mine = "Painted Marines";
    static readonly Color Teal = new(40, 170, 160);

    public TroopPaintTests()
    {
        CreateUniverseAndPlayerEmpire();
    }

    [TestCleanup]
    public void RemoveMyDesign() => ResourceManager.RemoveTroopDesignForTesting(Mine);

    static PaintRule Hue(float hue, float range, float maxBrightness = 1f) => new(hue, range, false, maxBrightness, false);
    static readonly PaintRule Gray = new(-1f, 20f, true, 1f, false);
    static readonly PaintRule Mask = new(-1f, 20f, false, 1f, true);

    [TestMethod]
    public void APixelInThePaintsHueIsPaintAndOthersAreNot()
    {
        PaintRule redArmor = Hue(340f, 30f);
        AssertEqual(1f, TroopPaint.Weight(new Color(170, 40, 70), redArmor), "red armor at 346 degrees is paint");
        AssertEqual(0f, TroopPaint.Weight(new Color(60, 100, 220), redArmor), "a blue visor is not");
        AssertEqual(0f, TroopPaint.Weight(new Color(120, 120, 120), redArmor), "nor a gray part, which has no hue");
        AssertEqual(0f, TroopPaint.Weight(new Color(12, 2, 5), redArmor), "nor a red too dark to see");
        float edge = TroopPaint.Weight(new Color(200, 83, 40), redArmor);
        Assert.IsTrue(edge > 0.1f && edge < 0.9f, $"a hue 36 degrees off, just past the range, is paint in part: {edge}");
    }

    [TestMethod]
    public void GrayPaintIsTheArtsUnsaturatedPartsBrighterThanItsShadows()
    {
        AssertEqual(1f, TroopPaint.Weight(new Color(150, 150, 155), Gray), "a gray plate is paint");
        AssertEqual(0f, TroopPaint.Weight(new Color(30, 30, 32), Gray), "a dark joint is not");
        AssertEqual(0f, TroopPaint.Weight(new Color(230, 120, 30), Gray), "nor an orange light");
    }

    [TestMethod]
    public void ABrightnessCapLeavesFlashesInThePaintsHueUnpainted()
    {
        var armor = new Color(150, 90, 36);
        var slash = new Color(255, 160, 70);
        AssertEqual(1f, TroopPaint.Weight(armor, Hue(22f, 12f, 0.9f)), "brown armor is paint");
        AssertEqual(0f, TroopPaint.Weight(slash, Hue(22f, 12f, 0.9f)), "a full-bright slash of the same hue is not");
        AssertEqual(1f, TroopPaint.Weight(slash, Hue(22f, 12f)), "without the cap it would be");
    }

    [TestMethod]
    public void HueDistanceWrapsAroundRed()
    {
        AssertEqual(20f, TroopPaint.HueDistance(350f, 10f));
        AssertEqual(20f, TroopPaint.HueDistance(10f, 350f));
        AssertEqual(180f, TroopPaint.HueDistance(0f, 180f));
    }

    [TestMethod]
    public void ThePaintLayerKeepsTheArtsShadingUpToItsBrightestPaint()
    {
        Color[] art =
        {
            new(200, 40, 70, 255), new(100, 20, 35, 255), new(60, 100, 220, 255), new(200, 40, 70, 128),
        };
        Color[] layer = TroopPaint.Layer(art, null, Hue(340f, 30f), TroopPaint.Brightness(art[0]));
        Assert.AreEqual(new Color(255, 255, 255, 255), layer[0], "the brightest paint takes the full color");
        Assert.AreEqual(new Color(128, 128, 128, 255), layer[1], "paint half as bright takes the color at half");
        Assert.AreEqual(new Color(0, 0, 0, 0), layer[2], "the rest of the picture is left clear");
        Assert.AreEqual(new Color(128, 128, 128, 128), layer[3], "a half-transparent edge is painted half, premultiplied");
    }

    [TestMethod]
    public void TheBrightnessReferenceIsNearTheTopOfThePaint()
    {
        var art = new Color[120];
        for (int i = 0; i < 100; ++i)
            art[i] = new Color(100 + i, 20, 35);
        for (int i = 100; i < art.Length; ++i)
            art[i] = new Color(40, 60, 255);
        AssertEqual(195f / 255f, TroopPaint.BrightnessReference(art, null, Hue(340f, 30f)),
                    "the 95th of 100 red pixels by brightness; the brighter blue ones are not paint");
        AssertEqual(1f, TroopPaint.BrightnessReference(art, null, Hue(100f, 10f)), "a picture without paint keeps full brightness");
    }

    [TestMethod]
    public void AMaskPictureSetsWhereThePaintIs()
    {
        Color[] art = { new(60, 100, 220, 255), new(200, 40, 70, 255) };
        Color[] mask = { new(255, 255, 255, 255), new(0, 0, 0, 0) };
        Color[] layer = TroopPaint.Layer(art, mask, Mask, TroopPaint.Brightness(art[0]));
        Assert.AreEqual(new Color(255, 255, 255, 255), layer[0], "white in the mask is paint, whatever the hue");
        Assert.AreEqual(new Color(0, 0, 0, 0), layer[1], "clear in the mask is not");
        Assert.AreEqual("Textures/Troops/Human/Paint/marine_idle0000", TroopPaint.MaskOf("Textures/Troops/Human/marine_idle0000"),
                        "a picture's mask has its name, in a Paint folder beside it");
    }

    [TestMethod]
    public void EachBodyHasItsChosenPaintAndTheCreaturesNone()
    {
        void Painted(string body, float hue, float range, bool gray = false, float cap = 1f)
        {
            Assert.IsTrue(PaintRule.Of(ResourceManager.GetTroopTemplate(body), out PaintRule rule), $"{body} has paint");
            AssertEqual(hue, rule.Hue, $"{body} hue");
            AssertEqual(range, rule.HueRange, $"{body} range");
            Assert.AreEqual(gray, rule.Gray, $"{body} gray");
            AssertEqual(cap, rule.MaxBrightness, $"{body} brightness cap");
        }
        Painted("Space Marine", 340f, 30f);
        Painted("Spider Tank", -1f, 20f, gray: true);
        Painted("Kulrathi Swordsbear", 45f, 20f);
        Painted("Opteris Warrior", 340f, 15f);
        Painted("Owlwok Infantry", 220f, 20f);
        Painted("Pollop Skroderiders", 205f, 12f);
        Painted("Ralyeh Cleric", 185f, 10f);
        Painted("Draylok Infiltrator", 22f, 12f, cap: 0.9f);
        Painted("Vulfar Grunt", 220f, 20f);
        Painted("Ancient Assault Drone", 35f, 12f, cap: 0.85f);
        Painted("Federation Gunship", 355f, 20f, cap: 0.85f);
        Painted("Federation Battle Tank", 355f, 20f, cap: 0.85f);
        Painted("Cordrazine War Orb", 30f, 15f);
        Painted("Owlwok Stomper", 220f, 20f);
        Painted("Draylok Crescent Skimmer", 310f, 20f);
        Painted("Draylok Skitter", 12f, 6f, cap: 0.75f);
        Painted("Kulrathi Kite Gunship", 45f, 20f);
        Painted("Kulrathi Battle Sledge", 45f, 20f, cap: 0.9f);
        Painted("Opteris Beetle Gunship", 355f, 15f);
        Painted("Pollop Sky Skrode", 205f, 12f);
        Painted("Pollop Root Crawler", 205f, 12f);
        Painted("Ralyeh Jellyship", 352f, 5f);
        Painted("Ralyeh Shrine Crawler", 352f, 5f);
        Painted("Vulfar Howler", 220f, 20f);
        Painted("Vulfar War Wagon", -1f, 20f, gray: true);
        foreach (string creature in new[] { "Antlion", "Wyvern", "Skeleton" })
            Assert.IsFalse(PaintRule.Of(ResourceManager.GetTroopTemplate(creature), out _), $"{creature} keeps its own colors");
    }

    [TestMethod]
    public void EachPaintedBodyFindsThePaintTheSheetShowedInItsFirstFrame()
    {
        void Finds(string body, int sheetPixels)
        {
            Troop troop = ResourceManager.CreateTroop(body, Player);
            SubTexture frame = troop.UnitFrame(UState, 0f);
            SubTexture paint = troop.PaintOf(UState, frame);
            Assert.IsNotNull(paint, $"{body} has a paint picture for {frame.Name}");
            Assert.IsTrue(paint.Width == frame.Width && paint.Height == frame.Height, $"{body}: the paint covers its frame exactly");
            var pixels = new Color[paint.Width * paint.Height];
            paint.Texture.GetData(pixels);
            int painted = 0;
            for (int i = 0; i < pixels.Length; ++i)
                if (pixels[i].A > 127)
                    ++painted;
            Assert.IsTrue(painted > sheetPixels * 0.9f && painted < sheetPixels * 1.1f,
                          $"{body}: {painted} pixels painted, the sheet's math gave {sheetPixels}");
            Assert.AreSame(paint, troop.PaintOf(UState, frame), $"{body}: a picture's paint is made once");
            if (body == "Space Marine")
                Assert.IsTrue(pixels.Any(p => p.A > 127 && p.R == p.A), "its brightest paint, measured in its first frame, takes the full color");
        }
        Finds("Space Marine", 559);
        Finds("Spider Tank", 1273);
        Finds("Kulrathi Swordsbear", 816);
        Finds("Opteris Warrior", 207);
        Finds("Owlwok Infantry", 679);
        Finds("Pollop Skroderiders", 595);
        Finds("Ralyeh Cleric", 160);
        Finds("Draylok Infiltrator", 864);
        Finds("Vulfar Grunt", 534);
        Finds("Ancient Assault Drone", 615);
        Finds("Federation Gunship", 399);
        Finds("Federation Battle Tank", 946);
        Finds("Cordrazine War Orb", 945);
        Finds("Owlwok Stomper", 1137);
        Finds("Draylok Crescent Skimmer", 686);
        Finds("Draylok Skitter", 1457);
        Finds("Kulrathi Kite Gunship", 1147);
        Finds("Kulrathi Battle Sledge", 2304);
        Finds("Opteris Beetle Gunship", 276);
        Finds("Pollop Sky Skrode", 323);
        Finds("Pollop Root Crawler", 880);
        Finds("Ralyeh Jellyship", 138);
        Finds("Ralyeh Shrine Crawler", 195);
        Finds("Vulfar Howler", 234);
        Finds("Vulfar War Wagon", 1152);
    }

    [TestMethod]
    public void TheIconIsPaintedAndACreatureIsNot()
    {
        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        SubTexture icon = marine.IconPaint;
        Assert.IsNotNull(icon, "the colony screen's marine icon has paint");
        Assert.IsTrue(icon.Width == marine.IconTexture.Width && icon.Height == marine.IconTexture.Height, "the size of the icon");
        Troop antlion = ResourceManager.CreateTroop("Antlion", Player);
        Assert.IsNull(antlion.PaintOf(UState, antlion.UnitFrame(UState, 0f)), "an Antlion is drawn as it is");
        Assert.IsNull(antlion.IconPaint, "and so is its icon");
    }

    TroopDesign MyDesign(Color? color)
    {
        TroopDesign design = ResourceManager.PremadeTroopDesign("Space Marine").Clone();
        design.Name = Mine;
        design.IsPremade = false;
        design.IsPlayerDesign = true;
        design.Colors = new[] { color };
        ResourceManager.AddTroopDesignForTesting(design);
        return design;
    }

    static TroopDesign Resaved(TroopDesign design, Color? color)
    {
        TroopDesign saved = design.Clone();
        saved.Colors = new[] { color };
        ResourceManager.AddTroopDesignForTesting(saved);
        return saved;
    }

    [TestMethod]
    public void APlayerSquadWearsItsDesignsColorAndFollowsItWhenItChanges()
    {
        TroopDesign design = MyDesign(Teal);
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, Player, out Troop squad), "setup: a squad of my design");
        Assert.AreEqual(Teal, squad.SquadColor, "it wears the design's color");
        design = Resaved(design, Color.White);
        Assert.AreEqual(Color.White, squad.SquadColor, "and follows the design when it is saved with another color");
        design = Resaved(design, TroopDesign.OwnersColor);
        Assert.AreEqual(Player.EmpireColor, squad.SquadColor, "the empire's color swatch gives the empire's color");
        Resaved(design, null);
        Assert.IsNull(squad.SquadColor, "and Original keeps the art's own colors");
    }

    [TestMethod]
    public void EachTeamWearsItsOwnColorAndTheSquadsPictureTeamOnes()
    {
        TroopDesign design = MyDesign(Teal);
        design.Colors = new Color?[] { Teal, TroopDesign.OwnersColor };
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, Player, out Troop squad), "setup: a squad of my design");
        AssertEqual(4, squad.TeamSize, "setup: teams of 4");
        AssertEqual(3, squad.Figures, "setup: three teams");
        Assert.AreEqual(Teal, squad.UnitColor(squad.Units[3]), "the first team's soldiers in its color");
        Assert.AreEqual(Player.EmpireColor, squad.UnitColor(squad.Units[4]), "the second team's in the empire's color");
        Assert.AreEqual(Player.EmpireColor, squad.UnitColor(squad.Units[11]), "and the third team, past the list, repeats its last entry");
        design.Colors = new Color?[] { Teal, null };
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, Player, out Troop original), "setup: a squad whose second team is on Original");
        Assert.IsNull(original.UnitColor(original.Units[4]), "a team on Original is drawn as painted");
        Assert.IsNull(original.UnitColor(original.Units[11]), "and so is the team after it");
        Assert.AreEqual(Teal, squad.SquadColor, "a picture of the whole squad wears the first team's color");
    }

    [TestMethod]
    public void ASquadWhoseDesignIsGoneKeepsItsOwnColors()
    {
        TroopDesign design = MyDesign(Teal);
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, Player, out Troop squad), "setup: a squad of my design");
        Assert.IsNotNull(squad.SquadColor, "setup: painted while its design is there");
        ResourceManager.RemoveTroopDesignForTesting(Mine);
        Assert.IsNull(squad.SquadColor);
    }

    [TestMethod]
    public void OnlyAPlayerSquadOfAPlayerDesignOfItsBodyIsPainted()
    {
        MyDesign(Teal);
        Troop theirs = ResourceManager.CreateTroop("Space Marine", Enemy);
        theirs.Design = Mine;
        Assert.IsNull(theirs.SquadColor, "a squad of another empire under the same design name");
        Troop tank = ResourceManager.CreateTroop("Spider Tank", Player);
        tank.Design = Mine;
        Assert.IsNull(tank.SquadColor, "a squad of another body under that name");
        Assert.IsNull(ResourceManager.CreateTroop("Space Marine", Player).SquadColor, "a player squad of the automatic design");
        Assert.IsNull(ResourceManager.CreateTroop("Space Marine", Enemy).SquadColor, "an AI squad");
        Assert.IsNull(ResourceManager.GetTroopTemplate("Space Marine").SquadColor, "a troop of no empire");
        Assert.AreEqual(Teal, TroopDesign.TeamColor(Player, "Space Marine", Mine, 0), "a queued squad of my design, by its name");
    }

    [TestMethod]
    public void APaintIsMadeOncePerBodyAndContentAndAgainWhenDisposed()
    {
        GameContentManager content = UState.Screen.TransientContent;
        int made = 0;
        TroopPaint Make()
        {
            ++made;
            return new TroopPaint(Hue(340f, 30f), content.Device, "Textures/Troops/Human/marine_idle0000");
        }
        TroopPaint first = content.LoadOrCreate("TroopPaint/Test", Make);
        Assert.AreSame(first, content.LoadOrCreate("TroopPaint/Test", Make), "the content keeps it");
        first.Dispose();
        Assert.AreNotSame(first, content.LoadOrCreate("TroopPaint/Test", Make), "a disposed one is made again");
        AssertEqual(2, made);
    }

    [TestMethod]
    public void ThePaintGoesWithItsContentAndIsMadeAgainAfter()
    {
        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        SubTexture paint = marine.PaintOf(UState, marine.UnitFrame(UState, 0f));
        Assert.IsNotNull(paint, "setup: the marine's paint");
        UState.Screen.TransientContent.Unload();
        Assert.IsTrue(paint.Texture.IsDisposed, "unloading the universe's content disposes it");
        SubTexture again = marine.PaintOf(UState, marine.UnitFrame(UState, 0f));
        Assert.IsTrue(again != null && !again.Texture.IsDisposed, "and the next draw makes it again");
    }

    [TestMethod]
    public void APictureGetsNoPaintWhenItsFileIsAnotherSize()
    {
        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        SubTexture frame = marine.UnitFrame(UState, 0f);
        var paint = new TroopPaint(Hue(340f, 30f), UState.Screen.TransientContent.Device, "Textures/Troops/Human/marine_idle0000");
        var smaller = new SubTexture(frame.Name, frame.X, frame.Y, 64, 64, frame.Texture, null);
        Assert.IsNull(paint.Of(smaller, "Textures/Troops/Human"), "a picture drawn at another size than its file");
        Assert.IsNotNull(paint.Of(frame, "Textures/Troops/Human"), "setup: the frame itself has paint");
        paint.Dispose();
    }

    [TestMethod]
    public void AFallenUnitsPictureIsPaintedFromItsOwnFile()
    {
        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        SubTexture paint = marine.PicturePaint("Troops/Human/marine_idle0003.png");
        Assert.IsTrue(paint != null && paint.Width == 128 && paint.Height == 128, "a picture named with its folder and extension");
        Assert.IsNull(marine.PicturePaint("Troops/Human/no_such_picture"), "a picture that does not exist");
    }
}
