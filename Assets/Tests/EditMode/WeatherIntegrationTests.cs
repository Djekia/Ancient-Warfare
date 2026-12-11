using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    // Proves the combat systems actually CONSUME weather (not just that WeatherSystem queries
    // return the right numbers). Morale regen is deterministic (no RNG), so a far-apart,
    // no-pressure scenario isolates the weather morale-drain term.
    public class WeatherIntegrationTests
    {
        private static BattleSimulation FarSides()
        {
            var sim = new BattleSimulation();
            var d = TestUnits.Infantry();
            d.UnitSize = 6;
            sim.Setup(d, new[]
            {
                new FormationSpec { Anchor = new Vector3(-30f, 0f, 0f), Team = 0, Color = Color.red, Def = d },
                new FormationSpec { Anchor = new Vector3(30f, 0f, 0f), Team = 1, Color = Color.blue, Def = d },
            });
            sim.Services.Terrain.SetFlat();
            return sim;
        }

        private static void SetMorale(BattleSimulation sim, float m)
        {
            for (int i = 0; i < sim.Soldiers.Count; i++) sim.Soldiers.Morale[i] = m;
        }

        private static float AvgMorale(BattleSimulation sim, int team)
        {
            float sum = 0f; int n = 0;
            for (int i = 0; i < sim.Soldiers.Count; i++)
            {
                if (sim.Soldiers.States[i] == (int)SoldierState.Dead) continue;
                int fid = sim.Soldiers.FormationIds[i];
                if (fid < 0 || fid >= sim.FormationSystem.Formations.Count) continue;
                if (sim.FormationSystem.Formations[fid].Team != team) continue;
                sum += sim.Soldiers.Morale[i]; n++;
            }
            return n > 0 ? sum / n : 0f;
        }

        [Test]
        public void Morale_RainDrainsMoreThanClear()
        {
            var clear = FarSides();
            var rain = FarSides();
            var wc = new WeatherSystem(); wc.Setup(WeatherState.Preset.Clear);
            var wr = new WeatherSystem(); wr.Setup(WeatherState.Preset.Rain);
            clear.Morale.servicesWeather = wc;
            rain.Morale.servicesWeather = wr;
            SetMorale(clear, 0.5f);
            SetMorale(rain, 0.5f);

            for (int i = 0; i < 20; i++)
            {
                clear.Tick(GameClock.FIXED_DT);
                rain.Tick(GameClock.FIXED_DT);
            }

            Assert.Less(AvgMorale(rain, 0), AvgMorale(clear, 0),
                "Rain morale drain must reduce morale relative to Clear (weather is consumed by MoraleSystem)");
        }

        [Test]
        public void Projectiles_ZeroWeatherAccuracyPreventsHits()
        {
            BattleSimulation Make(float accuracy)
            {
                var sim = new BattleSimulation();
                var archer = TestUnits.Infantry();
                archer.UnitSize = 1;
                archer.Files = 1;
                archer.WeaponType = WeaponType.Missile;
                archer.MissileAmmo = 100;
                archer.WeaponRange = 20f;
                archer.FireCooldown = 0.2f;
                var target = TestUnits.Infantry();
                target.UnitSize = 1;
                target.Files = 1;
                target.Health = 100000f;
                target.Shield = ShieldType.None;
                sim.Setup(archer, new[]
                {
                    new FormationSpec { Anchor = Vector3.zero, Team = 0, Def = archer },
                    new FormationSpec { Anchor = new Vector3(0f, 0f, 10f), Team = 1, Def = target },
                });
                var weather = new WeatherSystem();
                weather.SetupFromState(new WeatherState { MissileAccuracyMult = accuracy });
                sim.Projectiles.servicesWeather = weather;
                return sim;
            }
            var clear = Make(1f);
            var zeroAccuracy = Make(0f);
            for (int i = 0; i < 200; i++)
            {
                clear.Tick(GameClock.FIXED_DT);
                zeroAccuracy.Tick(GameClock.FIXED_DT);
            }
            Assert.Greater(clear.Projectiles.totalFired, 0);
            Assert.Greater(clear.Projectiles.totalHits, 0);
            Assert.Greater(zeroAccuracy.Projectiles.totalFired, 0);
            Assert.AreEqual(0, zeroAccuracy.Projectiles.totalHits,
                "weather must affect real impact resolution, not only its modifier query");
        }

        [Test]
        public void Morale_NullWeather_IsSafe()
        {
            var sim = FarSides();
            sim.Morale.servicesWeather = null;
            SetMorale(sim, 0.5f);
            for (int i = 0; i < 10; i++) sim.Tick(GameClock.FIXED_DT);
            Assert.Greater(AvgMorale(sim, 0), 0.5f, "no weather -> base recovery still raises morale");
        }

        // ---- wind / mud / hour --------------------------------------------

        [Test]
        public void WindMudAndHourFeedTheModifiers()
        {
            var w = new WeatherSystem();
            w.Setup(WeatherState.Preset.Clear);
            w.SetTimeOfDay(12f);
            float noon = w.PerceptionMult();
            w.SetTimeOfDay(0f);
            Assert.Less(w.PerceptionMult(), noon, "night shortens sight");

            float dry = w.MudSpeedMult();
            w.State.Mud = 1f;
            Assert.Less(w.MudSpeedMult(), dry, "mud slows the march");

            w.State.WindSpeed = 0f;
            float calm = w.WindAccuracyMult();
            w.State.WindSpeed = 20f;
            Assert.Less(w.WindAccuracyMult(), calm, "wind throws missiles off line");
        }

        [Test]
        public void DriftingRainChurnsMud()
        {
            var w = new WeatherSystem();
            w.Setup(WeatherState.Preset.Rain);
            w.EnableDrift(new[] { (int)WeatherState.Preset.Rain });
            float mud = w.Mud;
            for (int i = 0; i < 100; i++) w.Tick(GameClock.FIXED_DT);
            Assert.Greater(w.Mud, mud, "rain soaks the ground while drifting");
        }
    }
}