using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.Ships;

[TestClass]
public class WeaponStatDisplayTests : StarDriveTest
{
    public WeaponStatDisplayTests()
    {
        LoadStarterShips("Rocket Scout");
        CreateUniverseAndPlayerEmpire();
    }

    [TestMethod]
    public void TheDesignScreenShowsTheRangeAndSpeedCombatUses()
    {
        Ship launcher = SpawnShip("Rocket Scout", Player, Vector2.Zero);
        Weapon rocket = launcher.Weapons.Find(w => w.Tag_Missile && w.Tag_Guided);
        Assert.IsNotNull(rocket, "setup: Rocket Scout must carry a weapon with both tags given a bonus");

        Player.data.WeaponTags[WeaponTag.Missile].Range = 0.5f;
        Player.data.WeaponTags[WeaponTag.Guided].Range = 0.25f;
        Player.data.WeaponTags[WeaponTag.Missile].Speed = 0.5f;
        Player.data.WeaponTags[WeaponTag.Guided].Speed = 0.25f;

        Projectile missile = Projectile.Create(rocket, launcher, launcher.Position, Vectors.Up, null, playSound: false);
        missile.Die(null, cleanupOnly: true);

        AssertEqual(0.01f, rocket.ProjectileSpeed * 1.75f, missile.Speed, "combat adds each tag's speed bonus against the base speed");
        AssertEqual(0.01f, missile.Speed, ModuleSelection.ModifiedWeaponStat(rocket, WeaponStat.Speed, Player.data),
                    "the design screen must show the speed the missile flies at");

        float range = WeaponTemplate.GetActualRange(Player, rocket);
        AssertEqual(0.01f, rocket.BaseRange * 1.75f, range, "range checks add each tag's range bonus against the base range");
        AssertEqual(0.01f, range, ModuleSelection.ModifiedWeaponStat(rocket, WeaponStat.Range, Player.data),
                    "the design screen must show the range the weapon fights at");
    }
}
