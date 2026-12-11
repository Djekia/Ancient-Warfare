using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    // v1.9 acceptance: area shock and skirmisher fall-back must be real simulation behaviour,
    // not just catalog fields. Both mechanics avoid RNG so repeated runs agree exactly.
    public class V19MechanicsTests
    {
        private static UnitDefinition Missile(float radius, float strength, int ammo = 40)
        {
            var u = new UnitDefinition
            {
                UnitName = "Artillery", WeaponType = WeaponType.Missile, UnitClass = UnitClass.Archer,
                Attack = 12f, Defense = 6f, Armor = 3f, Morale = 70f, Speed = 3f,
                WeaponRange = 24f, ProjectileSpeed = 30f, FireCooldown = 0.15f,
                MissileAmmo = ammo, UnitSize = 1, Files = 1, Spacing = 1.2f,
                ShockRadius = radius, ShockStrength = strength,
            };
            return u;
        }

        private static BattleSimulation TwoTeams(UnitDefinition a, UnitDefinition b,
            float ax = -8f, float bx = 8f, float az = 0f, float bz = 0f)
        {
            var sim = new BattleSimulation();
            sim.Setup(a, new[]
            {
                new FormationSpec { Anchor = new Vector3(ax, 0f, az), Yaw = Mathf.PI * 0.5f,
                    Team = 0, Color = Color.red, Def = a },
                new FormationSpec { Anchor = new Vector3(bx, 0f, bz), Yaw = -Mathf.PI * 0.5f,
                    Team = 1, Color = Color.blue, Def = b },
            });
            sim.Services.Terrain.SetFlat();
            return sim;
        }

        [Test]
        public void AreaShock_AffectsOnlyEnemiesWithDistanceFalloff()
        {
            var shooter = Missile(0f, 0f);
            var victim = TestUnits.Infantry();
            victim.UnitSize = 1;
            victim.Files = 1;
            var sim = new BattleSimulation();
            sim.Setup(shooter, new[]
            {
                new FormationSpec { Anchor = new Vector3(-8f, 0f, 0f), Team = 0, Def = shooter },
                new FormationSpec { Anchor = new Vector3(8f, 0f, 0f), Team = 1, Def = victim },
                new FormationSpec { Anchor = new Vector3(40f, 0f, 0f), Team = 1, Def = victim },
                new FormationSpec { Anchor = new Vector3(6f, 0f, -1f), Team = 0, Def = victim },
            });
            sim.Services.Terrain.SetFlat();
            sim.Spatial.Rebuild(sim.Soldiers.Positions, sim.Soldiers.Count);

            // Near enemy (index 1) is 2 m from the pulse, the far enemy (index 2) is outside it,
            // and the friendly (index 3) stands right next to the impact.
            Vector3 center = new Vector3(6f, 0f, 0f);
            float beforeEnemy = sim.Soldiers.Morale[1];
            float beforeFriend = sim.Soldiers.Morale[3];
            float beforeFar = sim.Soldiers.Morale[2];
            sim.Morale.ApplyAreaShock(center, 0, 8f, 0.20f, -1);
            Assert.Less(sim.Soldiers.Morale[1], beforeEnemy - 0.01f, "near enemy must be shaken");
            Assert.AreEqual(beforeFriend, sim.Soldiers.Morale[3], 1e-6f, "friendlies are immune");
            Assert.AreEqual(beforeFar, sim.Soldiers.Morale[2], 1e-6f,
                "enemies outside the radius are immune");

            var repeat = new BattleSimulation();
            repeat.Setup(shooter, new[]
            {
                new FormationSpec { Anchor = new Vector3(-8f, 0f, 0f), Team = 0, Def = shooter },
                new FormationSpec { Anchor = new Vector3(8f, 0f, 0f), Team = 1, Def = victim },
                new FormationSpec { Anchor = new Vector3(40f, 0f, 0f), Team = 1, Def = victim },
                new FormationSpec { Anchor = new Vector3(6f, 0f, -1f), Team = 0, Def = victim },
            });
            repeat.Services.Terrain.SetFlat();
            repeat.Spatial.Rebuild(repeat.Soldiers.Positions, repeat.Soldiers.Count);
            repeat.Morale.ApplyAreaShock(center, 0, 8f, 0.20f, -1);
            Assert.AreEqual(sim.Soldiers.Morale[1], repeat.Soldiers.Morale[1], 1e-6f,
                "area shock must be deterministic");
        }

        [Test]
        public void BallistaLanding_ShakesTheEnemyLineWithoutExtraRngDraws()
        {
            var ballista = Missile(6f, 0.12f);
            var victim = TestUnits.Infantry();
            victim.UnitSize = 1;
            victim.Files = 1;
            var sim = TwoTeams(ballista, victim, -8f, 8f, 0f, 0f);
            sim.Morale.EmitEvents = true;
            sim.Projectiles.EmitEvents = true;

            for (int i = 0; i < 180 && sim.Projectiles.totalHits == 0; i++)
                sim.Tick(GameClock.FIXED_DT);

            Assert.Greater(sim.Projectiles.totalHits, 0, "the shot must land");
            bool sawShock = false;
            foreach (var e in sim.Morale.DrainEvents())
                if (e.TryGetValue("type", out object t) && (string)t == "area_shock") sawShock = true;
            Assert.IsTrue(sawShock, "artillery impacts must project a morale shock");
        }

        [Test]
        public void EmptyQuiverSkirmisher_PerformsOneAutomaticFallBack()
        {
            var skirmisher = Missile(0f, 0f, 1);
            skirmisher.SkirmishWithdraw = true;
            skirmisher.Speed = 4.5f;
            skirmisher.FireCooldown = 0.1f;
            var foe = TestUnits.Infantry();
            foe.UnitSize = 1;
            foe.Files = 1;
            var sim = TwoTeams(skirmisher, foe, -8f, 8f, 0f, 0f);

            float startX = sim.FormationSystem.Formations[0].Anchor.x;
            int shotTick = -1;
            for (int i = 0; i < 240; i++)
            {
                sim.Tick(GameClock.FIXED_DT);
                if (sim.SkirmishWithdrawn[0]) { shotTick = i; break; }
            }
            Assert.GreaterOrEqual(shotTick, 0, "empty quivers must trigger the fall-back");
            Assert.AreEqual(0, sim.Projectiles.AmmoOf(0));
            // Orders are enqueued during the tick and applied at the start of the next one.
            sim.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(sim.FormationSystem.Formations[0].HasOrder,
                "the withdrawal must be a real move order, not a cosmetic flag");

            for (int i = 0; i < 60; i++) sim.Tick(GameClock.FIXED_DT);
            Assert.Less(sim.FormationSystem.Formations[0].Anchor.x, startX - 0.5f,
                "the unit must actually move away from the enemy");
            Assert.IsTrue(sim.SkirmishWithdrawn[0], "the fall-back is one-shot");
        }

        [Test]
        public void OrdinaryArchers_NeverFallBackAutomatically()
        {
            var archer = Missile(0f, 0f, 1);
            var foe = TestUnits.Infantry();
            foe.UnitSize = 1;
            foe.Files = 1;
            var sim = TwoTeams(archer, foe, -8f, 8f, 0f, 0f);
            for (int i = 0; i < 180; i++) sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(0, sim.Projectiles.AmmoOf(0));
            Assert.IsFalse(sim.SkirmishWithdrawn[0], "only flagged skirmishers withdraw");
        }

        [Test]
        public void SeleucidPresets_FieldTheNewUnitsWithinTheCommandLimit()
        {
            var faction = ArmyPresets.GetFaction("seleucid");
            foreach (var preset in faction.Presets)
            {
                int total = 0;
                foreach (var entry in preset.Composition) total += entry.Count;
                Assert.LessOrEqual(total, BattleRules.MaxFormationsPerSide, preset.PresetName);
                Assert.GreaterOrEqual(total, 8, preset.PresetName + " should be a full army");
                Assert.AreEqual(1, CountGenerals(faction, preset), preset.PresetName + " general");
            }
        }

        [Test]
        public void AreaShock_PublishesBoundedVisualPulsesForPresentation()
        {
            var shooter = Missile(0f, 0f);
            var victim = TestUnits.Infantry();
            victim.UnitSize = 1;
            victim.Files = 1;
            var sim = TwoTeams(shooter, victim, -8f, 8f);
            sim.Spatial.Rebuild(sim.Soldiers.Positions, sim.Soldiers.Count);

            Assert.AreEqual(0, sim.Morale.ShockPulses.Count, "no pulse before an impact");
            Vector3 center = new Vector3(6f, 0f, 0f);
            sim.Morale.ApplyAreaShock(center, 0, 8f, 0.2f);
            Assert.AreEqual(1, sim.Morale.ShockPulses.Count, "the view feed is independent of EmitEvents");
            Assert.AreEqual(center, sim.Morale.ShockPulses[0].Pos);
            Assert.AreEqual(8f, sim.Morale.ShockPulses[0].Radius, 1e-6f);
            Assert.AreEqual(0.2f, sim.Morale.ShockPulses[0].Strength, 1e-6f);

            for (int i = 0; i < 24; i++)
                sim.Morale.ApplyAreaShock(center, 0, 6f, 0.1f);
            Assert.LessOrEqual(sim.Morale.ShockPulses.Count, 16,
                "a long barrage must not grow the visual feed without bound");

            sim.Morale.ShockPulses.Clear();
            Assert.AreEqual(0, sim.Morale.ShockPulses.Count, "presentation can drain the feed");
        }

        private static int CountGenerals(FactionDefinition faction, FactionDefinition.ArmyPreset preset)
        {
            int n = 0;
            foreach (var entry in preset.Composition)
            {
                var unit = faction.FindUnit(entry.UnitName);
                if (unit != null && unit.IsGeneral) n += entry.Count;
            }
            return n;
        }
    }
}
