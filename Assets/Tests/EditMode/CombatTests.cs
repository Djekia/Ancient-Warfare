using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    // Unit roster used by all combat tests. Enums are PascalCase (WeaponType.Sword, etc.).
    internal static class TestUnits
    {
        public static UnitDefinition Infantry(int exp = 0, ShieldType shield = ShieldType.Light) =>
            new UnitDefinition
            {
                UnitName = "Infantry", WeaponType = WeaponType.Sword, Shield = shield,
                UnitClass = UnitClass.Infantry, Attack = 10f, Defense = 8f, Armor = 5f,
                Morale = 60f, Speed = 3f, Mass = 1f, Discipline = 1f, Experience = exp,
                MissileAmmo = 0, ProjectileSpeed = 18f, FireCooldown = 1.5f, IsGeneral = false,
                ChargeStrength = 5f, WeaponRange = 1.2f, Files = 10, Spacing = 1.2f
            };

        public static UnitDefinition HeavyInfantry() =>
            new UnitDefinition { UnitName = "ShieldWall", WeaponType = WeaponType.Spear,
                Shield = ShieldType.Heavy, UnitClass = UnitClass.Infantry, Attack = 10f,
                Defense = 10f, Armor = 12f, Morale = 60f, Speed = 3f, Mass = 1f,
                Discipline = 1f, Experience = 1, MissileAmmo = 0, ProjectileSpeed = 18f,
                FireCooldown = 1.5f, IsGeneral = false, ChargeStrength = 5f,
                WeaponRange = 1.2f, Files = 10, Spacing = 1.2f };

        public static UnitDefinition AxeMen() =>
            new UnitDefinition { UnitName = "AxeMen", WeaponType = WeaponType.Axe,
                Shield = ShieldType.Light, UnitClass = UnitClass.Infantry, Attack = 11f,
                Defense = 8f, Armor = 5f, Morale = 60f, Speed = 3f, Mass = 1f,
                Discipline = 1f, Experience = 0, MissileAmmo = 0, ProjectileSpeed = 18f,
                FireCooldown = 1.5f, IsGeneral = false, ChargeStrength = 5f,
                WeaponRange = 1.2f, Files = 10, Spacing = 1.2f };

        public static UnitDefinition Cavalry(float chargeStrength = 10f) =>
            new UnitDefinition { UnitName = "Cavalry", WeaponType = WeaponType.Lance,
                Shield = ShieldType.Light, UnitClass = UnitClass.Cavalry, Attack = 12f,
                Defense = 8f, Armor = 5f, Morale = 60f, Speed = 6f, Mass = 1f,
                Discipline = 1f, Experience = 0, MissileAmmo = 0, ProjectileSpeed = 18f,
                FireCooldown = 1.5f, IsGeneral = false, ChargeStrength = chargeStrength,
                WeaponRange = 1.2f, Files = 10, Spacing = 1.2f };

        public static UnitDefinition Archer() =>
            new UnitDefinition { UnitName = "Archer", WeaponType = WeaponType.Missile,
                Shield = ShieldType.Light, UnitClass = UnitClass.Archer, Attack = 8f,
                Defense = 6f, Armor = 3f, Morale = 60f, Speed = 2.5f, Mass = 1f,
                Discipline = 1f, Experience = 0, MissileAmmo = 10, ProjectileSpeed = 18f,
                FireCooldown = 1.5f, IsGeneral = false, ChargeStrength = 0f,
                WeaponRange = 20f, Files = 10, Spacing = 1.2f };

        public static UnitDefinition General() =>
            new UnitDefinition { UnitName = "General", WeaponType = WeaponType.Sword,
                Shield = ShieldType.Heavy, UnitClass = UnitClass.Infantry, Attack = 12f,
                Defense = 10f, Armor = 8f, Morale = 60f, Speed = 3f, Mass = 1f,
                Discipline = 1f, Experience = 2, MissileAmmo = 0, ProjectileSpeed = 18f,
                FireCooldown = 1.5f, IsGeneral = true, ChargeStrength = 5f,
                WeaponRange = 1.2f, Files = 10, Spacing = 1.2f };
    }

    // Compact arena builder. Soldiers 0..half-1 are formation 0 (team A), the rest formation 1
    // (team B). One seed keeps RNG paths reproducible. Real FormationSystem (not a double).
    internal static class TestWorld
    {
        public static SoldierStore Store { get; private set; }
        public static FormationSystem FS { get; private set; }
        public static SpatialHashGrid Grid { get; private set; }
        public static UnitDefinition[] Defs { get; set; }
        public static BattleTerrain Terrain { get; private set; }

        public static void Setup(int count, int teamA, int teamB)
        {
            Store = new SoldierStore();
            FS = new FormationSystem();
            Grid = new SpatialHashGrid(2f);
            Defs = new[] { TestUnits.Infantry(), TestUnits.Infantry() };
            Terrain = new BattleTerrain();
            Terrain.SetFlat();

            int half = count / 2;
            var r = new SimRandom(7);
            for (int i = 0; i < count; i++)
            {
                int fid = i < half ? 0 : 1;
                int id = Store.Spawn(fid, i, Vector3.zero, 100f, 60f);
                Store.Positions[id] = new Vector3(r.Range(-10f, 10f), 0f, r.Range(-10f, 10f));
                Store.Velocities[id] = Vector3.zero;
                Store.States[id] = (int)SoldierState.Moving;
            }

            var formA = new FormationData { Id = 0, Team = teamA, MemberStart = 0, MemberCount = half,
                Anchor = Vector3.zero, Yaw = 0f, Offsets = FormationLayout.Line(half, 5, 1.2f),
                Cohesion = 1f, HasOrder = false, AttackTargetId = -1, Spacing = 1.2f, Speed = 3f };
            var formB = new FormationData { Id = 1, Team = teamB, MemberStart = half,
                MemberCount = count - half, Anchor = Vector3.zero, Yaw = 0f,
                Offsets = FormationLayout.Line(count - half, 5, 1.2f), Cohesion = 1f,
                HasOrder = false, AttackTargetId = -1, Spacing = 1.2f, Speed = 3f };
            FS.Formations.Clear();
            FS.Formations.Add(formA);
            FS.Formations.Add(formB);
            FS.Setup(Store, Terrain);
            Grid.Rebuild(Store.Positions, count);
        }

        public static void RebuildGrid() => Grid.Rebuild(Store.Positions, Store.Count);
    }

    // -------------------------------------------------------------------------------------
    // 1) DamageResolver — pure math, no dependencies
    // -------------------------------------------------------------------------------------

    [TestFixture]
    public class DamageResolverTests
    {
        [Test]
        public void ArcIndex_FrontSideRear()
        {
            Vector3 defPos = Vector3.zero;
            float defFacing = 0f; // faces +Z (forward = (sin0, cos0) = (0,1))
            Assert.AreEqual(0, DamageResolver.ArcIndex(defPos, defFacing, new Vector3(0f, 0f, 0.7f)));
            Assert.AreEqual(1, DamageResolver.ArcIndex(defPos, defFacing, new Vector3(1f, 0f, 0f)));
            Assert.AreEqual(1, DamageResolver.ArcIndex(defPos, defFacing, new Vector3(-1f, 0f, 0f)));
            Assert.AreEqual(2, DamageResolver.ArcIndex(defPos, defFacing, new Vector3(0f, 0f, -1f)));
            Assert.AreEqual(0, DamageResolver.ArcIndex(defPos, defFacing, defPos)); // zero dist -> front
        }

        [Test]
        public void ArcIndex_DefenderFacingRotation()
        {
            float f = Mathf.PI * 0.5f; // faces +X
            Assert.AreEqual(0, DamageResolver.ArcIndex(Vector3.zero, f, new Vector3(1f, 0f, 0f)));
            Assert.AreEqual(2, DamageResolver.ArcIndex(Vector3.zero, f, new Vector3(-1f, 0f, 0f)));
            Assert.AreEqual(1, DamageResolver.ArcIndex(Vector3.zero, f, new Vector3(0f, 0f, 1f)));
        }

        [Test]
        public void ArcFor()
        {
            Assert.AreEqual("front", DamageResolver.ArcFor(Vector3.zero, 0f, new Vector3(0f, 0f, 0.7f)));
            Assert.AreEqual("side", DamageResolver.ArcFor(Vector3.zero, 0f, new Vector3(1f, 0f, 0f)));
            Assert.AreEqual("rear", DamageResolver.ArcFor(Vector3.zero, 0f, new Vector3(0f, 0f, -1f)));
        }

        [Test]
        public void HitChance_HandComputed()
        {
            var a = TestUnits.Infantry();     // attack 10, exp 0
            var d = TestUnits.Infantry();     // defense 8
            // 0.55 + (10-8)*0.02 + (0.6-0.5)*0.1 + 0 = 0.60
            Assert.AreEqual(0.60f, DamageResolver.HitChance(a, d, 0.6f), 1e-5f);
            // cohesion 1.0, exp 0 -> 0.55 + 0.04 + 0.05 = 0.64
            Assert.AreEqual(0.64f, DamageResolver.HitChance(a, d, 1f), 1e-5f);
            // exp 2 adds 0.02 -> 0.66
            var vet = TestUnits.Infantry(2);
            Assert.AreEqual(0.66f, DamageResolver.HitChance(vet, d, 1f), 1e-5f);

            var weak = TestUnits.Infantry(); weak.Attack = 1f;
            var tank = TestUnits.Infantry(); tank.Defense = 50f;
            Assert.AreEqual(DamageResolver.HitMin, DamageResolver.HitChance(weak, tank, 0f), 1e-5f);

            var strong = TestUnits.Infantry(); strong.Attack = 50f;
            Assert.AreEqual(DamageResolver.HitMax, DamageResolver.HitChance(strong, d, 1f), 1e-5f);
        }

        [Test]
        public void BlockChance_HandComputed()
        {
            var light = new UnitDefinition { Shield = ShieldType.Light };
            var heavy = new UnitDefinition { Shield = ShieldType.Heavy };
            var none  = new UnitDefinition { Shield = ShieldType.None };

            Assert.AreEqual(0.25f, DamageResolver.BlockChance(light, 0), 1e-5f);
            Assert.AreEqual(0.10f, DamageResolver.BlockChance(light, 1), 1e-5f);
            Assert.AreEqual(0.0f, DamageResolver.BlockChance(light, 2), 1e-5f);
            Assert.AreEqual(0.45f, DamageResolver.BlockChance(heavy, 0), 1e-5f);
            Assert.AreEqual(0.18f, DamageResolver.BlockChance(heavy, 1), 1e-5f);
            Assert.AreEqual(0.0f, DamageResolver.BlockChance(heavy, 2), 1e-5f);
            Assert.AreEqual(0.0f, DamageResolver.BlockChance(none, 0), 1e-5f);
        }

        [Test]
        public void DamageFor_HandComputed()
        {
            var a = TestUnits.Infantry();   // attack 10
            var d = TestUnits.Infantry();   // armor 5 -> armor_factor = 1 - 5/25 = 0.8
            float baseDam = a.Attack * (1f - d.Armor / (d.Armor + DamageResolver.ArmorK));
            Assert.AreEqual(baseDam, DamageResolver.DamageFor(a, d, 0), 1e-5f);
            Assert.AreEqual(baseDam * 1.25f, DamageResolver.DamageFor(a, d, 1), 1e-5f);
            Assert.AreEqual(baseDam * 1.6f, DamageResolver.DamageFor(a, d, 2), 1e-5f);

            var axe = TestUnits.AxeMen(); // attack 11, axe: weapon x1.3, armor halved
            float axeEff = d.Armor * 0.5f;
            float axeDam = axe.Attack * 1.3f * (1f - axeEff / (axeEff + DamageResolver.ArmorK));
            Assert.AreEqual(axeDam, DamageResolver.DamageFor(axe, d, 0), 1e-4f);
            Assert.AreEqual(axeDam * 1.25f, DamageResolver.DamageFor(axe, d, 1), 1e-4f);
            Assert.AreEqual(axeDam * 1.6f, DamageResolver.DamageFor(axe, d, 2), 1e-4f);
        }

        [Test]
        public void Resolve_Deterministic()
        {
            var a = TestUnits.Infantry();
            var d = TestUnits.Infantry();
            var r1 = new SimRandom(999); var r2 = new SimRandom(999);
            for (int i = 0; i < 100; i++)
            {
                DamageResolver.Resolve(a, d, Vector3.zero, new Vector3(1f, 0f, 0.7f), 0f, 0.7f, ref r1,
                    out var h1, out var b1, out var dmg1, out var arc1);
                DamageResolver.Resolve(a, d, Vector3.zero, new Vector3(1f, 0f, 0.7f), 0f, 0.7f, ref r2,
                    out var h2, out var b2, out var dmg2, out var arc2);
                Assert.AreEqual(h1, h2);
                Assert.AreEqual(b1, b2);
                Assert.AreEqual(dmg1, dmg2, 1e-5f);
                Assert.AreEqual(arc1, arc2);
            }
        }

        [Test]
        public void Resolve_MissesAndBlocks()
        {
            var a = TestUnits.Infantry();
            var d = TestUnits.HeavyInfantry();
            var r = new SimRandom(1);
            int hits = 0, blocks = 0, misses = 0, lands = 0;
            for (int i = 0; i < 1000; i++)
            {
                // defender at origin facing +Z, attacker in front -> front arc, heavy block 0.45
                DamageResolver.Resolve(a, d, new Vector3(0f, 0f, 0.7f), Vector3.zero, 0f, 0.5f, ref r,
                    out var hit, out var blocked, out var dmg, out var arc);
                if (hit && !blocked) { lands++; hits++; }
                else if (hit && blocked) { blocks++; hits++; }
                else misses++;
            }
            Assert.Less(lands, hits);
            Assert.Greater(blocks, 0);
            Assert.Greater(misses, 0);
        }
    }

    // -------------------------------------------------------------------------------------
    // 2) CombatSystem — target acquisition, cooldowns, charge, casualties
    // -------------------------------------------------------------------------------------

    [TestFixture]
    public class CombatSystemTests
    {
        [Test]
        public void Setup_InitializesArrays()
        {
            TestWorld.Setup(8, 0, 1);
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            Assert.AreEqual(8, cs.cooldowns.Length);
            Assert.AreEqual(8, cs.targets.Length);
            Assert.AreEqual(8, cs.chargeReady.Length);
            Assert.AreEqual(2, cs.casualties.Length); // per-formation
            foreach (var cr in cs.chargeReady) Assert.AreEqual((byte)1, cr);
            Assert.AreEqual(0, cs.casualties[0]);
        }

        [Test]
        public void Melee_CooldownAndCasualtyTombstone()
        {
            TestWorld.Setup(4, 0, 1);
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);

            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero;                 // fid 0 attacker
            s.Positions[1] = new Vector3(0f, 0f, -5f);     // friendly, far
            s.Positions[2] = new Vector3(1.2f, 0f, 0f);    // enemy, at reach
            s.Positions[3] = new Vector3(0f, 0f, 5f);      // enemy, far
            s.Facings[0] = Mathf.Atan2(1.2f, 0f);          // face +X
            TestWorld.RebuildGrid();

            cs.Tick(0.05f);

            Assert.AreEqual((int)SoldierState.Fighting, s.States[0]);
            Assert.AreEqual(2, cs.targets[0]);
            Assert.AreEqual(1.0f, cs.cooldowns[0], 1e-4f); // sword cooldown set by the swing
            Assert.AreEqual(4, s.Count);                   // tombstone: index stays
        }

        [Test]
        public void Targeting_FriendlyExclusion()
        {
            TestWorld.Setup(4, 0, 1);
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero;
            s.Positions[1] = new Vector3(1f, 0f, 0f);    // friendly, in reach
            s.Positions[2] = new Vector3(1.1f, 0f, 0f);  // enemy, in reach
            s.Positions[3] = new Vector3(100f, 0f, 0f);  // enemy, out of reach
            s.Facings[0] = Mathf.Atan2(1f, 0f);
            TestWorld.RebuildGrid();

            cs.Tick(0.05f);
            Assert.AreEqual(2, cs.targets[0]);
        }

        [Test]
        public void Targeting_DeadExcluded()
        {
            TestWorld.Setup(4, 0, 1);
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero;
            s.Positions[1] = new Vector3(0f, 0f, -5f);
            s.Positions[2] = new Vector3(1.1f, 0f, 0f);   // enemy, alive
            s.Positions[3] = new Vector3(1.05f, 0f, 0f);  // enemy, closer but dead
            s.Facings[0] = Mathf.Atan2(1f, 0f);
            s.Kill(3);
            TestWorld.RebuildGrid();

            cs.Tick(0.05f);
            Assert.AreEqual(2, cs.targets[0]);
        }

        // --- charge helpers ---------------------------------------------------------------

        CombatSystem SetupCavalryCharge()
        {
            TestWorld.Setup(4, 0, 1);
            TestWorld.Defs = new[] { TestUnits.Cavalry(10f), TestUnits.Infantry() };
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero;                 // cavalry fid 0
            s.Positions[1] = new Vector3(0f, 0f, -5f);     // friendly far
            s.Positions[2] = new Vector3(1.2f, 0f, 0f);    // enemy infantry at reach
            s.Positions[3] = new Vector3(0f, 0f, 5f);      // enemy far
            s.Facings[0] = Mathf.Atan2(1.2f, 0f);          // face +X
            s.Velocities[0] = new Vector3(6f, 0f, 0f);     // speed 6 >= 0.7*6, aligned with facing
            s.States[0] = (int)SoldierState.Fighting;
            s.States[2] = (int)SoldierState.Moving;
            TestWorld.RebuildGrid();
            return cs;
        }

        // Repeat swings until a charged impact lands; return that tick's events (or null).
        List<Dictionary<string, object>> LandChargedImpact(CombatSystem cs)
        {
            for (int i = 0; i < 300; i++)
            {
                cs.targets[0] = 2;
                cs.cooldowns[0] = 0f;
                cs.Tick(0.05f);
                var ev = cs.DrainEvents();
                foreach (var e in ev)
                    if (e["type"].ToString() == "impact" && (bool)e["charge"])
                        return ev;
            }
            return null;
        }

        [Test]
        public void Charge_BonusDamage()
        {
            var cs = SetupCavalryCharge();
            var ev = LandChargedImpact(cs);
            Assert.IsNotNull(ev, "expected at least one landed charged impact");
            bool sawMult = false;
            foreach (var e in ev)
                if (e["type"].ToString() == "charge")
                {
                    Assert.AreEqual(1.25f, (float)e["multiplier"], 1e-4f); // 1 + 10*2.5/100
                    sawMult = true;
                }
            Assert.IsTrue(sawMult, "expected a charge event with multiplier");
        }

        [Test]
        public void Charge_KnockbackAndShock()
        {
            var cs = SetupCavalryCharge();
            // Defender faces the attacker -> front arc -> knockback multiplier 1.0.
            TestWorld.Store.Facings[2] = Mathf.Atan2(-1.2f, 0f);
            var ev = LandChargedImpact(cs);
            Assert.IsNotNull(ev);
            Assert.AreEqual(5f, cs.knockbackImpulse[2].magnitude, 1e-3f); // KnockbackBase * 1.0
            Assert.Greater(cs.knockbackControl[2], 0f);
            Assert.Greater(cs.chargeShocks.Count, 0);
        }

        [Test]
        public void Charge_SpentAfterLandedImpact()
        {
            var cs = SetupCavalryCharge();
            Assert.AreEqual((byte)1, cs.chargeReady[0]);
            var ev = LandChargedImpact(cs);
            Assert.IsNotNull(ev);
            Assert.AreEqual((byte)0, cs.chargeReady[0]);
        }

        [Test]
        public void IsCharger_GatesByClassOrLance()
        {
            Assert.IsTrue(CombatSystem.IsCharger(TestUnits.Cavalry()));
            var lance = TestUnits.Infantry(); lance.WeaponType = WeaponType.Lance;
            Assert.IsTrue(CombatSystem.IsCharger(lance));
            Assert.IsFalse(CombatSystem.IsCharger(TestUnits.Infantry()));
            Assert.IsFalse(CombatSystem.IsCharger(TestUnits.Archer()));
            Assert.IsFalse(CombatSystem.IsCharger(null));
        }

        [Test]
        public void ChargeDamageMultiplier_Formula()
        {
            Assert.AreEqual(1f, CombatSystem.ChargeDamageMultiplier(null), 1e-5f);
            Assert.AreEqual(1.25f, CombatSystem.ChargeDamageMultiplier(TestUnits.Cavalry(10f)), 1e-5f);
            Assert.AreEqual(1.5f, CombatSystem.ChargeDamageMultiplier(TestUnits.Cavalry(20f)), 1e-5f);
        }

        [Test]
        public void DrainEvents_ClearsBuffer()
        {
            TestWorld.Setup(4, 0, 1);
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            cs.events.Add(new Dictionary<string, object> { ["type"] = "test" });
            var drained = cs.DrainEvents();
            Assert.AreEqual(1, drained.Count);
            Assert.AreEqual(0, cs.events.Count);
        }
    }

    // -------------------------------------------------------------------------------------
    // 3) MoraleSystem — pressure, flank, rout, rally, general aura
    // -------------------------------------------------------------------------------------

    [TestFixture]
    public class MoraleSystemTests
    {
        // Append n enemies (formation 1) clustered near the origin; return first new index.
        int SpawnEnemyCluster(int n)
        {
            int first = TestWorld.Store.Count;
            for (int k = 0; k < n; k++)
            {
                int id = TestWorld.Store.Spawn(1, 100 + k, Vector3.zero, 100f, 60f);
                float ang = k * 0.5f;
                TestWorld.Store.Positions[id] = new Vector3(Mathf.Cos(ang) * 1.5f, 0f, Mathf.Sin(ang) * 1.5f);
                TestWorld.Store.States[id] = (int)SoldierState.Moving;
            }
            TestWorld.FS.Formations[1].MemberCount += n;
            return first;
        }

        [Test]
        public void Pressure_DrainsMoraleToFloor()
        {
            TestWorld.Setup(2, 0, 1);
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            SpawnEnemyCluster(24);
            var ms = new MoraleSystem();
            ms.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs);
            TestWorld.Store.Positions[0] = Vector3.zero;
            TestWorld.Store.Facings[0] = 0f;
            TestWorld.RebuildGrid();

            bool reached = false;
            for (int i = 0; i < 2000 && !reached; i++)
            {
                ms.Tick(0.05f);
                if (TestWorld.Store.Morale[0] <= 0.46f) reached = true;
            }
            Assert.IsTrue(reached, "pressure should drain morale toward the 0.45 floor");
            // Pressure floors morale at PressureFloor (0.45); it cannot rout on pressure alone.
            Assert.LessOrEqual(TestWorld.Store.Morale[0], 0.46f);
            Assert.GreaterOrEqual(TestWorld.Store.Morale[0], 0.44f);
        }

        float RunSingleEnemyMorale(Vector3 enemyPos)
        {
            TestWorld.Setup(2, 0, 1);
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var ms = new MoraleSystem();
            ms.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs);
            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero; s.Facings[0] = 0f; s.Morale[0] = 0.6f;
            s.Positions[1] = enemyPos; s.Facings[1] = 0f;
            TestWorld.RebuildGrid();
            ms.Tick(1f);
            return s.Morale[0];
        }

        [Test]
        public void RearAttacker_DrainsMoreThanFront()
        {
            float rear = RunSingleEnemyMorale(new Vector3(0f, 0f, -0.5f));
            float front = RunSingleEnemyMorale(new Vector3(0f, 0f, 0.5f));
            Assert.Less(rear, 0.6f, "rear pressure should drain morale");
            Assert.Greater(front, rear, "front attacker drains less than rear");
        }

        [Test]
        public void RoutBelowThreshold()
        {
            TestWorld.Setup(6, 0, 1); // 3 vs 3
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var ms = new MoraleSystem();
            ms.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs);
            var s = TestWorld.Store;
            for (int i = 0; i < 3; i++) { s.Morale[i] = 0.2f; s.Positions[i] = new Vector3(-20f, 0f, -20f + i); }
            for (int i = 3; i < 6; i++) s.Positions[i] = new Vector3(20f, 0f, 20f);
            TestWorld.RebuildGrid();

            ms.Tick(0.05f);
            Assert.IsTrue(ms.IsRouting(0));
            Assert.AreEqual((int)SoldierState.Routing, s.States[0]);
        }

        [Test]
        public void RallyAboveThreshold()
        {
            TestWorld.Setup(6, 0, 1);
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var ms = new MoraleSystem();
            ms.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs);
            var s = TestWorld.Store;
            for (int i = 0; i < 3; i++) { s.Morale[i] = 0.2f; s.Positions[i] = new Vector3(-20f, 0f, -20f + i); }
            for (int i = 3; i < 6; i++) s.Positions[i] = new Vector3(20f, 0f, 20f);
            TestWorld.RebuildGrid();
            ms.Tick(0.05f);
            Assert.IsTrue(ms.IsRouting(0));

            ms.SetRally(0, new Vector3(-20f, 0f, -20f));
            for (int i = 0; i < 3; i++) { s.Morale[i] = 0.7f; s.Positions[i] = new Vector3(-20f, 0f, -20f); }
            TestWorld.RebuildGrid();

            bool rallied = false;
            for (int i = 0; i < 200 && !rallied; i++)
            {
                ms.Tick(0.05f);
                if (!ms.IsRouting(0)) rallied = true;
            }
            Assert.IsTrue(rallied, "formation should rally at the rally point above threshold");
            Assert.IsFalse(ms.IsRouting(0));
        }

        [Test]
        public void GeneralAura_SuppressesRout()
        {
            TestWorld.Setup(6, 0, 1);
            TestWorld.Defs = new[] { TestUnits.Infantry(), TestUnits.Infantry(), TestUnits.General() };
            var s = TestWorld.Store;
            int genId = s.Spawn(2, 0, new Vector3(0f, 0f, 3f), 100f, 60f); // slot 0 -> general
            s.States[genId] = (int)SoldierState.Moving;
            var genForm = new FormationData { Id = 2, Team = 0, MemberStart = genId, MemberCount = 1,
                Anchor = new Vector3(0f, 0f, 3f), Yaw = 0f, Offsets = FormationLayout.Line(1, 1, 1.2f),
                Cohesion = 1f, HasOrder = false, AttackTargetId = -1, Spacing = 1.2f, Speed = 3f };
            TestWorld.FS.Formations.Add(genForm);
            TestWorld.FS.Setup(s, TestWorld.Terrain);

            var cs = new CombatSystem();
            cs.Setup(s, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var ms = new MoraleSystem();
            ms.Setup(s, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs);

            for (int i = 0; i < 3; i++) { s.Morale[i] = 0.2f; s.Positions[i] = new Vector3(0f, 0f, i * 0.5f); }
            for (int i = 3; i < 6; i++) s.Positions[i] = new Vector3(20f, 0f, 20f);
            s.Positions[genId] = new Vector3(0f, 0f, 3f);
            TestWorld.RebuildGrid();

            ms.Tick(0.05f);
            Assert.Less(s.Morale[0], 0.30f, "morale stays below the rout threshold");
            Assert.IsFalse(ms.IsRouting(0), "general aura should suppress the rout");

            s.Kill(genId);
            ms.Tick(0.05f);
            Assert.IsTrue(ms.IsRouting(0), "formation should rout once the general dies");
        }

        [Test]
        public void GeneralRally_BoostsNearbyFormationsOnceAndKeepsTheCharge()
        {
            TestWorld.Setup(6, 0, 1);
            TestWorld.Defs = new[] { TestUnits.Infantry(), TestUnits.Infantry(), TestUnits.General() };
            var s = TestWorld.Store;
            int genId = s.Spawn(2, 0, new Vector3(0f, 0f, 3f), 100f, 60f);
            s.States[genId] = (int)SoldierState.Moving;
            var genForm = new FormationData { Id = 2, Team = 0, MemberStart = genId, MemberCount = 1,
                Anchor = new Vector3(0f, 0f, 3f), Yaw = 0f, Offsets = FormationLayout.Line(1, 1, 1.2f),
                Cohesion = 1f, HasOrder = false, AttackTargetId = -1, Spacing = 1.2f, Speed = 3f };
            TestWorld.FS.Formations.Add(genForm);
            TestWorld.FS.Setup(s, TestWorld.Terrain);

            var cs = new CombatSystem();
            cs.Setup(s, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var ms = new MoraleSystem();
            ms.Setup(s, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs);
            TestWorld.RebuildGrid();

            Assert.AreEqual(2, ms.GeneralFormation(0), "the general formation should be found");
            ms.formationMorale[0] = 0.5f;
            Assert.IsTrue(ms.TryUseGeneralAbility(0));
            Assert.Greater(ms.formationMorale[0], 0.5f, "nearby formation morale should rise");
            Assert.IsTrue(ms.GeneralAbilityUsed(0));
            Assert.IsFalse(ms.TryUseGeneralAbility(0), "one rally per army per battle");

            s.Kill(genId);
            Assert.AreEqual(-1, ms.GeneralFormation(0), "a dead general cannot rally");
            Assert.IsFalse(ms.TryUseGeneralAbility(1), "team 1 has no general");
        }

        [Test]
        public void RoutingSetsFormationRoutingState()
        {
            TestWorld.Setup(4, 0, 1);
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var ms = new MoraleSystem();
            ms.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs);
            var s = TestWorld.Store;
            s.Morale[0] = 0.1f; s.Morale[1] = 0.1f;
            s.Positions[0] = new Vector3(-20f, 0f, -20f);
            s.Positions[1] = new Vector3(-20f, 0f, -19f);
            s.Positions[2] = new Vector3(20f, 0f, 20f);
            s.Positions[3] = new Vector3(20f, 0f, 21f);
            TestWorld.RebuildGrid();

            ms.Tick(0.05f);
            Assert.IsTrue(ms.IsRouting(0));
            Assert.AreEqual((int)SoldierState.Routing, s.States[0]);
            Assert.AreEqual((int)SoldierState.Routing, s.States[1]);
        }

        [Test]
        public void DrainEvents_ClearsBuffer()
        {
            TestWorld.Setup(4, 0, 1);
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var ms = new MoraleSystem();
            ms.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs);
            ms.events.Add(new Dictionary<string, object> { ["type"] = "test" });
            var drained = ms.DrainEvents();
            Assert.AreEqual(1, drained.Count);
            Assert.AreEqual(0, ms.events.Count);
        }
    }

    // -------------------------------------------------------------------------------------
    // 4) ProjectileSystem — ammo, friendly-fire guard, landing damage
    // -------------------------------------------------------------------------------------

    [TestFixture]
    public class ProjectileSystemTests
    {
        ProjectileSystem SetupArchers(out CombatSystem cs, out MoraleSystem ms)
        {
            TestWorld.Defs = new[] { TestUnits.Archer(), TestUnits.Infantry() };
            cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            ms = new MoraleSystem();
            ms.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs);
            var ps = new ProjectileSystem();
            ps.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs, ms, TestWorld.Terrain);
            return ps;
        }

        [Test]
        public void Fire_DecrementAmmo()
        {
            TestWorld.Setup(4, 0, 1);
            var ps = SetupArchers(out var cs, out var ms);
            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero; s.Facings[0] = Mathf.PI * 0.5f; // archer faces +X
            s.Positions[1] = new Vector3(0f, 0f, -5f);
            s.Positions[2] = new Vector3(5f, 0f, 0f);   // enemy in range, in front
            s.Positions[3] = new Vector3(0f, 0f, 5f);
            TestWorld.RebuildGrid();

            ps.targets[0] = 2;
            ps.Tick(0.05f);
            Assert.AreEqual(9, ps.AmmoOf(0));
            Assert.GreaterOrEqual(ps.totalFired, 1);
            Assert.IsTrue(ps.HasTarget(0));
        }

        [Test]
        public void LandingHit_DealsDamage()
        {
            TestWorld.Setup(4, 0, 1);
            var ps = SetupArchers(out var cs, out var ms);
            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero; s.Facings[0] = Mathf.PI * 0.5f;
            s.Positions[1] = new Vector3(0f, 0f, -5f);
            s.Positions[2] = new Vector3(1.5f, 0f, 0f);  // close enemy
            s.Positions[3] = new Vector3(0f, 0f, 5f);
            TestWorld.RebuildGrid();

            bool hit = false; float dmgSeen = 0f;
            for (int i = 0; i < 600 && !hit; i++)
            {
                ps.targets[0] = 2;
                ps.cooldowns[0] = 0f;
                ps.Tick(0.05f);
                cs.Tick(0.05f);
                var ev = ps.DrainEvents();
                foreach (var e in ev)
                    if (e["type"].ToString() == "projectile_landed")
                    {
                        hit = true; dmgSeen = (float)e["damage"];
                    }
            }
            Assert.IsTrue(hit, "expected a landed projectile hit");
            Assert.Greater(ps.totalHits, 0);
            Assert.Greater(dmgSeen, 5f);
        }

        [Test]
        public void FriendlyFireBlocked()
        {
            TestWorld.Setup(6, 0, 1); // fid0 = {0,1,2}, fid1 = {3,4,5}
            var ps = SetupArchers(out var cs, out var ms);
            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero; s.Facings[0] = Mathf.PI * 0.5f;
            s.Positions[1] = new Vector3(3f, 0f, 0f);   // friendly in the firing corridor
            s.Positions[2] = new Vector3(0f, 0f, -5f);
            s.Positions[3] = new Vector3(6f, 0f, 0f);   // enemy target
            s.Positions[4] = new Vector3(0f, 0f, 5f);
            s.Positions[5] = new Vector3(0f, 0f, 6f);
            // Other archers route so they hold fire (still alive -> still block the corridor).
            s.States[1] = (int)SoldierState.Routing;
            s.States[2] = (int)SoldierState.Routing;
            TestWorld.RebuildGrid();

            ps.targets[0] = 3;
            ps.Tick(0.05f);
            Assert.AreEqual(10, ps.AmmoOf(0));
            Assert.AreEqual(0, ps.totalFired);
        }

        [Test]
        public void ArcFrontBack_DamageScaling()
        {
            var a = TestUnits.Archer();
            var d = TestUnits.Infantry();
            Assert.AreEqual(0, DamageResolver.ArcIndex(Vector3.zero, 0f, new Vector3(0f, 0f, 0.7f)));
            Assert.AreEqual(2, DamageResolver.ArcIndex(Vector3.zero, 0f, new Vector3(0f, 0f, -1f)));
            Assert.Less(DamageResolver.DamageFor(a, d, 0), DamageResolver.DamageFor(a, d, 2));
        }
    }

    [TestFixture]
    public class SpearBraceAndDisorderTests
    {
        [Test]
        public void Spear_DealsBonusDamageAgainstCavalryOnly()
        {
            var spear = TestUnits.HeavyInfantry(); // WeaponType.Spear
            Assert.AreEqual(WeaponType.Spear, spear.WeaponType);
            var cav = TestUnits.Cavalry();
            var inf = TestUnits.Infantry();
            float vsCav = DamageResolver.DamageFor(spear, cav, 0);
            float vsInf = DamageResolver.DamageFor(spear, inf, 0);
            // Same attacker/defender stats except class: the 1.3x anti-cavalry
            // multiplier is the only difference.
            var cavAsInf = TestUnits.Cavalry();
            cavAsInf.UnitClass = UnitClass.Infantry;
            float vsCavAsInf = DamageResolver.DamageFor(spear, cavAsInf, 0);
            Assert.AreEqual(vsCavAsInf * 1.3f, vsCav, 1e-4f);
            Assert.AreEqual(vsInf, DamageResolver.DamageFor(spear, inf, 0), 1e-4f,
                "spear vs infantry must be unaffected");
        }

        [Test]
        public void BracedSpearLine_BluntsFrontalCharge()
        {
            // Defender: stationary spear line facing the charge (front arc).
            TestWorld.Setup(4, 0, 1);
            var spearDef = TestUnits.HeavyInfantry();
            TestWorld.Defs = new[] { TestUnits.Cavalry(10f), spearDef };
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero;
            s.Positions[2] = new Vector3(1.2f, 0f, 0f);
            s.Facings[0] = Mathf.Atan2(1.2f, 0f);
            s.Facings[2] = Mathf.Atan2(-1.2f, 0f); // defender faces the cavalryman
            s.Velocities[0] = new Vector3(6f, 0f, 0f);
            s.States[0] = (int)SoldierState.Fighting;
            s.States[2] = (int)SoldierState.Moving;
            var defForm = TestWorld.FS.Formations[1];
            defForm.Layout = Layout.Line;
            defForm.Velocity = Vector3.zero;
            TestWorld.RebuildGrid();

            float bracedMult = -1f;
            for (int i = 0; i < 300 && bracedMult < 0f; i++)
            {
                cs.targets[0] = 2;
                cs.cooldowns[0] = 0f;
                cs.Tick(0.05f);
                foreach (var e in cs.DrainEvents())
                    if (e["type"].ToString() == "charge") bracedMult = (float)e["multiplier"];
            }
            Assert.IsTrue(bracedMult > 0f, "expected a landed charge against the spear line");
            // 1.25 (charge) x 1.0 (Line front) x 0.3 (brace)
            Assert.AreEqual(1.25f * CombatSystem.BraceChargeMult, bracedMult, 1e-4f);
            Assert.Less(cs.knockbackImpulse[2].magnitude, 5f * 0.5f,
                "braced defenders must barely be knocked");
        }

        [Test]
        public void FormationUnderMissileFire_GainsThenShedsDisorder()
        {
            // Drive the proven ProjectileSystem harness: archer looses, arrow lands
            // on the enemy formation, disorder rises; formation ticks decay it.
            TestWorld.Setup(4, 0, 1);
            TestWorld.Defs = new[] { TestUnits.Archer(), TestUnits.Infantry() };
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var ms = new MoraleSystem();
            ms.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs);
            var ps = new ProjectileSystem();
            ps.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs, ms, TestWorld.Terrain);
            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero; s.Facings[0] = Mathf.PI * 0.5f;
            s.Positions[1] = new Vector3(0f, 0f, -5f);
            s.Positions[2] = new Vector3(5f, 0f, 0f);
            s.Positions[3] = new Vector3(0f, 0f, 5f);
            TestWorld.RebuildGrid();

            var target = TestWorld.FS.Formations[1];
            Assert.AreEqual(0f, target.MissileDisorder);

            ps.targets[0] = 2;
            bool landed = false;
            for (int i = 0; i < 200 && !landed; i++)
            {
                ps.Tick(GameClock.FIXED_DT);
                foreach (var e in ps.DrainEvents())
                    if (e["type"].ToString() == "projectile_landed") landed = true;
            }
            Assert.IsTrue(landed, "arrow must land on the enemy formation");
            Assert.Greater(target.MissileDisorder, 0f, "landed arrows must disorder the struck formation");

            float peak = target.MissileDisorder;
            for (int i = 0; i < 20 * 12; i++) TestWorld.FS.Tick(GameClock.FIXED_DT);
            Assert.Less(target.MissileDisorder, peak, "disorder must decay once the fire stops");
        }
    }
}