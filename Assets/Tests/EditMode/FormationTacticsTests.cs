using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    // v1.8: layout is an order with mechanical consequences. These tests cover both the pure
    // multiplier curves and the real simulation seams (projectile impact, charge morale shock,
    // weather-gated acquisition) so a future refactor cannot leave the UI promising a drill that
    // the combat solver ignores.
    public class FormationTacticsTests
    {
        [Test]
        public void Drills_TradeProtectionMobilityAndShock()
        {
            Assert.Less(FormationTactics.MissileDamageMult(Layout.Testudo),
                FormationTactics.MissileDamageMult(Layout.Line));
            Assert.Greater(FormationTactics.BlockChanceMult(Layout.Testudo, 0),
                FormationTactics.BlockChanceMult(Layout.Line, 0));
            Assert.Less(FormationTactics.ChargeShockMult(Layout.Square),
                FormationTactics.ChargeShockMult(Layout.Line));
            Assert.Less(FormationTactics.MoralePressureMult(Layout.Square),
                FormationTactics.MoralePressureMult(Layout.Loose));

            Assert.Greater(FormationTactics.MoveSpeedMult(Layout.Wedge), 1f);
            Assert.Less(FormationTactics.MoveSpeedMult(Layout.Phalanx), 1f);

            float front = FormationTactics.MeleeDamageMult(Layout.Line, Layout.Phalanx,
                WeaponType.Spear, 0);
            float flank = FormationTactics.MeleeDamageMult(Layout.Line, Layout.Phalanx,
                WeaponType.Spear, 1);
            Assert.Less(front, flank, "phalanx must hold head-on and open up on the flank");
        }

        [Test]
        public void Resolve_FormationAwareOverloadScalesLandingDamage()
        {
            var attacker = TestUnits.HeavyInfantry();
            attacker.WeaponType = WeaponType.Spear;
            var defender = TestUnits.Infantry(0, ShieldType.None);
            var rngA = new SimRandom(77);
            var rngB = new SimRandom(77);
            Vector3 a = new Vector3(0f, 0f, 0.6f); // in the defender's front arc (yaw 0 faces +Z)
            Vector3 d = new Vector3(0f, 0f, 0f);

            DamageResolver.Resolve(attacker, defender, a, d, 0f, 1f,
                Layout.Line, Layout.Line, ref rngA,
                out bool hitA, out bool blockedA, out float damageA, out int arcA);
            DamageResolver.Resolve(attacker, defender, a, d, 0f, 1f,
                Layout.Line, Layout.Phalanx, ref rngB,
                out bool hitB, out bool blockedB, out float damageB, out int arcB);

            Assert.AreEqual(hitA, hitB, "same seed must consume the same hit roll");
            Assert.AreEqual(blockedA, blockedB, "same seed must consume the same block roll");
            Assert.AreEqual(arcA, arcB);
            if (hitA && !blockedA)
                Assert.Less(damageB, damageA, "front-on phalanx reduces landed damage");
        }

        private static BattleSimulation ArcherDuel(Layout defenderLayout, WeatherState.Preset weather, float distance)
        {
            var archer = TestUnits.Infantry();
            archer.UnitSize = 1;
            archer.Files = 1;
            archer.WeaponType = WeaponType.Missile;
            archer.MissileAmmo = 600;
            archer.WeaponRange = 20f;
            archer.FireCooldown = 0.1f;
            archer.ProjectileSpeed = 30f;

            var target = TestUnits.Infantry();
            target.UnitSize = 1;
            target.Files = 1;
            target.Health = 100000f;
            target.Shield = ShieldType.None;

            var sim = new BattleSimulation();
            sim.Setup(archer, new[]
            {
                new FormationSpec { Anchor = Vector3.zero, Team = 0, Color = Color.red, Def = archer },
                new FormationSpec { Anchor = new Vector3(0f, 0f, distance), Team = 1, Color = Color.blue, Def = target },
            });
            sim.Services.Terrain.SetFlat();
            sim.FormationSystem.Formations[1].Layout = defenderLayout;
            var w = new WeatherSystem();
            w.Setup(weather);
            sim.Projectiles.servicesWeather = w;
            sim.Combat.servicesWeather = w;
            return sim;
        }

        [Test]
        public void Testudo_ReducesRealMissileHits()
        {
            var line = ArcherDuel(Layout.Line, WeatherState.Preset.Clear, 10f);
            var testudo = ArcherDuel(Layout.Testudo, WeatherState.Preset.Clear, 10f);
            for (int i = 0; i < 300; i++)
            {
                line.Tick(GameClock.FIXED_DT);
                testudo.Tick(GameClock.FIXED_DT);
            }
            Assert.Greater(line.Projectiles.totalFired, 0);
            Assert.Greater(testudo.Projectiles.totalFired, 0);
            Assert.Greater(line.Projectiles.totalHits, testudo.Projectiles.totalHits,
                "testudo must reduce hits in live impact resolution, not just a helper query");
        }

        [Test]
        public void Loose_IsHarderToHitWithMissilesButFragileInMelee()
        {
            Assert.Less(FormationTactics.MissileHitMult(Layout.Loose),
                FormationTactics.MissileHitMult(Layout.Line),
                "open order must actually reduce missile target acquisition");
            Assert.Greater(FormationTactics.MeleeDamageMult(Layout.Line, Layout.Loose,
                WeaponType.Sword, 0), FormationTactics.MeleeDamageMult(Layout.Line, Layout.Line,
                WeaponType.Sword, 0), "the protection it gains against arrows is paid for in melee");

            var line = ArcherDuel(Layout.Line, WeatherState.Preset.Clear, 10f);
            var loose = ArcherDuel(Layout.Loose, WeatherState.Preset.Clear, 10f);
            for (int i = 0; i < 300; i++)
            {
                line.Tick(GameClock.FIXED_DT);
                loose.Tick(GameClock.FIXED_DT);
            }
            Assert.Greater(line.Projectiles.totalHits, loose.Projectiles.totalHits,
                "live impacts must follow the drill description, not just the helper curve");
        }

        [Test]
        public void Fog_ShortensMissileAcquisitionRange()
        {
            // 20 m bows x Fog visibility 0.45 = a 9 m perception bubble. The target at 12 m is
            // never acquired in fog, while the same duel in clear weather fires and lands shots.
            var clear = ArcherDuel(Layout.Line, WeatherState.Preset.Clear, 12f);
            var fog = ArcherDuel(Layout.Line, WeatherState.Preset.Fog, 12f);
            for (int i = 0; i < 200; i++)
            {
                clear.Tick(GameClock.FIXED_DT);
                fog.Tick(GameClock.FIXED_DT);
            }
            Assert.Greater(clear.Projectiles.totalFired, 0);
            Assert.Greater(clear.Projectiles.totalHits, 0);
            Assert.AreEqual(0, fog.Projectiles.totalFired,
                "fog must shorten the range at which archers notice a target");
        }

        [Test]
        public void Epirote_HasElephantArtilleryAndThreePresets()
        {
            var faction = ArmyPresets.GetFaction("epirote");
            Assert.IsNotNull(faction);
            var elephant = faction.FindUnit("War Elephant");
            var ballista = faction.FindUnit("Torsion Ballista");
            Assert.IsNotNull(elephant);
            Assert.IsNotNull(ballista);
            Assert.AreEqual(UnitClass.Cavalry, elephant.UnitClass);
            Assert.GreaterOrEqual(elephant.ChargeStrength, 16f);
            Assert.AreEqual(UnitClass.Archer, ballista.UnitClass);
            Assert.GreaterOrEqual(ballista.WeaponRange, 25f);
            Assert.AreEqual(3, faction.Presets.Count);
        }

        [Test]
        public void HistoricalMaps_ArePresentAndDistinct()
        {
            var cannae = BattlefieldCatalog.Get("cannae");
            var zama = BattlefieldCatalog.Get("zama");
            Assert.IsNotNull(cannae);
            Assert.IsNotNull(zama);
            Assert.AreEqual("Cannae", cannae.BattlefieldName);
            Assert.AreEqual("Zama", zama.BattlefieldName);
            Assert.AreNotEqual(cannae.TerrainSeed, zama.TerrainSeed);
            Assert.IsFalse(cannae.HasObjective);
            Assert.IsFalse(zama.HasObjective);
        }

        [Test]
        public void DrillTooltip_ReportsRealMultipliers()
        {
            string testudo = FormationTactics.DrillModifierLines(Layout.Testudo);
            StringAssert.Contains("missile hit", testudo);
            StringAssert.Contains("speed \u00d70.72", testudo);
            StringAssert.Contains("panic \u00d70.65", testudo);
            Assert.AreEqual("no melee modifiers", FormationTactics.DrillModifierLines(Layout.Line),
                "the balanced line has nothing to advertise");
        }
    }
}
