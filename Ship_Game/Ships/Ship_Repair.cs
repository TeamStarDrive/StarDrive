using System;
using SDGraphics;
using Ship_Game.AI;

namespace Ship_Game.Ships;

public partial class Ship
{
    public float RepairRate = 1f;
    public bool HasRegeneratingModules; // module.Regenerate > 0
    public bool HasRepairModule; // module.IsRepairModule

    public float HealPerTurn; // Troops Healing

    public GameObject LastDamagedBy { get; private set; }
    // the universe's game seconds at the last hit; never hit, it was long ago
    double LastDamagedTime = double.NegativeInfinity;

    public float CurrentRepairPerSecond { get; private set; }

    // game seconds since it was last hit, by a projectile, a blast or a star's radiation; a pause or the game speed does not count
    public float TimeSinceLastDamage => Universe == null ? float.PositiveInfinity : (float)(Universe.SimSeconds - LastDamagedTime);
    
    // a ship fighting or just hit gets no repair, its own or a colony's; regenerating modules still heal
    public bool CanRepair => !IsInRecentCombat;

    const float RecentlyDamagedSeconds = 5f;

    /// <summary>
    /// Not the same as InCombat, it checks whether this ship has been in conflict,
    /// which means it might be InCombat, or it might have been recently damaged by an enemy
    /// </summary>
    public bool IsInRecentCombat => InCombat || TimeSinceLastDamage < RecentlyDamagedSeconds;

    /// <summary>
    /// Our or an ally's planet this ship is tethered to, orbiting, or stopped close to while damaged, which adds its repair to the ship's own
    /// </summary>
    public Planet RepairPlanet
    {
        get
        {
            Planet p = GetTether() ?? (AI.IsInOrbit ? AI.OrbitTarget : null) ?? StoppedNearPlanet();
            return p != null && (p.Owner == Loyalty || Loyalty.IsAlliedWith(p.Owner)) ? p : null;
        }
    }

    const float NearPlanetRepairRange = 5000f;
    const float StoppedSpeed = 10f;

    // a damaged ship standing still out of combat close to our or an ally's planet is repaired by it as if in orbit; only such a ship looks for one
    Planet StoppedNearPlanet()
    {
        SolarSystem system = System; // the ship panel reads this on the UI thread while the sim may clear it
        if (system == null || HealthPercent >= 1f || CurrentVelocity > StoppedSpeed || IsInRecentCombat)
            return null;

        return system.PlanetList.FindClosestTo(Position, p => p.Owner != null && (p.Owner == Loyalty || Loyalty.IsAlliedWith(p.Owner))
                                                             && p.Position.InRadius(Position, NearPlanetRepairRange));
    }

    void Repair(FixedSimTime timeSinceLastUpdate)
    {
        if (CanRepair)
        {
            int repairLevel = Level;
            float repair = RepairRate;

            float planetRepair = 0f;
            Planet p = RepairPlanet;
            if (p != null)
            {
                planetRepair = p.GeodeticManager.RepairRatePerSecond;
                repairLevel = Math.Max(repairLevel, p.Level + p.NumShipyards);

                float empRemovalRate = -planetRepair * GlobalStats.Defaults.BonusColonyEMPRecovery;
                CauseEmpDamage(empRemovalRate); // Reduce EMP damage status from planet repair
            }

            float totalRepair = repair + planetRepair;
            if (float.IsNaN(totalRepair))
            {
                Log.Error($"totalRepair was nan for {Name}, {Loyalty.Name}!");
                totalRepair = 0;
            }

            Loyalty.AddExoticConsumption(ExoticBonusType.RepairRate, totalRepair);
            float exoticBonusMultiplier = Loyalty.GetDynamicExoticBonusMuliplier(ExoticBonusType.RepairRate);
            ApplyAllRepair(totalRepair * exoticBonusMultiplier, repairInterval: timeSinceLastUpdate.FixedTime, repairLevel);

            if (AI.State == AIState.Flee && HealthPercent > ShipResupply.DamageThreshold(ShipData.ShipCategory))
                AI.OrderAwaitOrders(); // Stop fleeing and get back into combat if needed
        }

        if (!EMPDisabled)
            PerformRegeneration();
    }

    void RepairMechanicalBoardingDefense()
    {
        float max = BoardingDefenseMax;
        if (!InCombat && !TroopsAreBoardingShip)
            CurrentMechanicalBoardingDefense = (CurrentMechanicalBoardingDefense 
                + (max*0.02f).LowerBound(10)).UpperBound(max);
    }

    void PerformRegeneration()
    {
        if (!HasRegeneratingModules)
            return;

        for (int i = 0; i < ModuleSlotList.Length; i++)
        {
            ShipModule module = ModuleSlotList[i];
            module.RegenerateSelf();
        }
    }
    
    /// <summary>
    /// Sets the latest damage causer for this Ship
    /// </summary>
    public void SetLastDamagedBy(GameObject damagedBy)
    {
        LastDamagedBy = damagedBy;
        LastDamagedTime = Universe?.SimSeconds ?? 0.0;
    }

    /// <param name="repairAmount">How many HP-s to repair</param>
    /// <param name="repairInterval">This repair event interval in seconds, important for correct UI estimation</param>
    /// <param name="repairLevel">Level which improves repair decisions</param>
    void ApplyAllRepair(float repairAmount, float repairInterval, int repairLevel)
    {
        if (HealthPercent >= 1)
        {
            CurrentRepairPerSecond = 0;
            return;
        }

        CurrentRepairPerSecond = repairAmount / repairInterval;
        int damagedModules = ModuleSlotList.Count(module => !module.Health.AlmostEqual(module.ActualMaxHealth));
        if (damagedModules == 0)
            Health = HealthMax; // Align small diffs.

        for (int i = 0; repairAmount > 0 && i < damagedModules; ++i)
        {
            ShipModule moduleToRepair = GetModuleToRepair(repairLevel);
            repairAmount = moduleToRepair.Repair(repairAmount);
        }
    }

    public ShipModule GetModuleToRepair(int repairLevel)
    {
        // Critical module percent allows skilled crews to get modules barely functional
        // before moving on to repairing next critical modules.
        // Above skill 5 there is no more benefit.
        // The default value is 50%, and lowest threshold is 5%
        float criticalModulePercent = (0.5f - (repairLevel * 0.1f)).Clamped(0.05f, 0.5f);
        return ModuleSlotList.FindMax(module => module.GetRepairPriority(criticalModulePercent));
    }

    public Status HealthStatus
    {
        get
        {
            if (engineState == MoveState.Warp
                || AI.State == AIState.Refit
                || AI.State == AIState.Resupply)
            {
                return Status.NotApplicable;
            }

            Health = Health.Clamped(0, HealthMax);
            return ToShipStatus(Health, HealthMax);
        }
    }
}
