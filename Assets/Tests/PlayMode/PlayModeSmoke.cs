using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using AncientWarfare.Sim;
using AncientWarfare.Presentation;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    // Runtime verification: the battle actually boots, ticks and renders in play mode, and a
    // 480-soldier battle fits the 60 FPS frame budget. Run with -testPlatform PlayMode.
    public class PlayModeSmoke
    {
        [UnityTest]
        public IEnumerator Battle_Boots_Ticks_AndRenders()
        {
            var boot = Object.FindObjectOfType<BattleBootstrap>();
            if (boot == null)
            {
                var go = new GameObject("Battle");
                boot = go.AddComponent<BattleBootstrap>();
            }
            yield return null;

            Assert.IsNotNull(boot.Sim, "sim should be built");
            Assert.Greater(boot.Sim.Soldiers.Count, 0, "soldiers should spawn");
            Assert.IsNotNull(boot.Terrain, "terrain view");
            Assert.IsNotNull(boot.Terrain.Collider, "terrain collider for raycasts");
            Assert.IsNotNull(boot.Camera, "RTS camera");

            boot.BeginBattle();
            Assert.IsTrue(boot.Flow.IsBattle(), "should enter battle state");

            int t0 = boot.Clock.TickCount;
            float start = Time.realtimeSinceStartup;
            int frames = 0;
            while (Time.realtimeSinceStartup - start < 1.5f)
            {
                yield return null;
                frames++;
            }
            float elapsed = Time.realtimeSinceStartup - start;
            Assert.Greater(boot.Clock.TickCount, t0, "clock should advance during battle");
            Debug.Log($"[Smoke] soldiers={boot.Sim.Soldiers.Count} fps~{frames / elapsed:F1} " +
                      $"ticks={boot.Clock.TickCount - t0} alive0={boot.Sim.AliveCount(0)}");

            Object.Destroy(boot.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator LargeBattle_TickAndRender_Perf()
        {
            // Remove any auto-created bootstrap so its ticker doesn't pollute the measurement.
            var existing = Object.FindObjectOfType<BattleBootstrap>();
            if (existing != null) Object.Destroy(existing.gameObject);
            yield return null;

            var camGo = new GameObject("PerfCam");
            camGo.AddComponent<Camera>();

            var sim = new BattleSimulation();
            var specs = new FormationSpec[24];
            for (int i = 0; i < 24; i++)
            {
                int team = i < 12 ? 0 : 1;
                float x = (i % 12 - 5.5f) * 3f;
                float z = team == 0 ? -12f : 12f;
                specs[i] = new FormationSpec
                {
                    Anchor = new Vector3(x, 0f, z),
                    Team = team,
                    Color = team == 0 ? Color.red : Color.blue,
                    Def = new UnitDefinition(),
                };
            }
            sim.Setup(new UnitDefinition(), specs);
            sim.Services.Terrain.SetFlat();
            Assert.GreaterOrEqual(sim.Soldiers.Count, 436, "should field 436+ soldiers");

            var rendGo = new GameObject("R");
            var rend = rendGo.AddComponent<SoldierRenderer>();
            rend.Initialize();

            for (int i = 0; i < 20; i++) { sim.Tick(GameClock.FIXED_DT); rend.RenderSim(sim, 0.5f); }
            yield return null;

            const int N = 200;
            float t0 = Time.realtimeSinceStartup;
            for (int i = 0; i < N; i++)
            {
                sim.Tick(GameClock.FIXED_DT);
                rend.RenderSim(sim, 0.5f);
            }
            float ms = (Time.realtimeSinceStartup - t0) * 1000f / N;
            Debug.Log($"[Perf] soldiers={sim.Soldiers.Count} avg tick+render={ms:F3} ms " +
                      $"(60fps budget=16.6ms, 20Hz tick budget=50ms)");
            Assert.Less(ms, 16f, "tick+render must fit a 60 FPS frame budget");

            Object.Destroy(rendGo);
            Object.Destroy(camGo);
            yield return null;
        }
    }
}