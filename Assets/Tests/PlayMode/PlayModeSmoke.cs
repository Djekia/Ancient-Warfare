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

            boot.StartNewBattle();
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
        public IEnumerator Battle_DeploymentStaysFrozen_AndEnemyStartsAfterBegin()
        {
            var boot = Object.FindAnyObjectByType<BattleBootstrap>();
            if (boot == null) boot = new GameObject("Battle").AddComponent<BattleBootstrap>();
            boot.StartNewBattle();
            int before = boot.Clock.TickCount;
            yield return new WaitForSecondsRealtime(0.25f);
            Assert.AreEqual(before, boot.Clock.TickCount, "deployment must not advance combat");
            Assert.AreEqual(0, boot.Sim.Projectiles.totalFired);

            boot.BeginBattle();
            yield return new WaitForSecondsRealtime(0.2f);
            bool enemyAttacks = false;
            foreach (var formation in boot.Sim.FormationSystem.Formations)
                if (formation.Team == 1 && formation.AttackTargetId >= 0) enemyAttacks = true;
            Assert.IsTrue(enemyAttacks, "enemy commander must issue orders after Begin Battle");
            Object.Destroy(boot.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Battle_AttachesHudAndUnitCards()
        {
            var boot = Object.FindAnyObjectByType<BattleBootstrap>();
            if (boot == null) boot = new GameObject("Battle").AddComponent<BattleBootstrap>();
            yield return null;
            bool hud = false, cards = false, result = false;
            foreach (var component in boot.GetComponentsInChildren<MonoBehaviour>())
            {
                hud |= component.GetType().Name == "BattleHudView";
                cards |= component.GetType().Name == "UnitCardsView";
                result |= component.GetType().Name == "ResultScreenView";
            }
            Assert.IsTrue(hud && cards && result, "every battle root needs attached UI");
            Object.Destroy(boot.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Battle_DeploymentMoveIsImmediate_AndOrdersArePlayerOnly()
        {
            var boot = Object.FindAnyObjectByType<BattleBootstrap>();
            if (boot == null) boot = new GameObject("Battle").AddComponent<BattleBootstrap>();
            boot.StartNewBattle();
            int own = -1, enemy = -1;
            foreach (var f in boot.Sim.FormationSystem.Formations)
            {
                if (f.Team == 0 && own < 0) own = f.Id;
                if (f.Team == 1 && enemy < 0) enemy = f.Id;
            }
            boot.SelectFormation(own);
            Vector2 zone = boot.MapDef.DeploymentZoneA;
            Vector3 destination = new Vector3(zone.x, 0f, zone.y + 3f);
            boot.OrderMoveTo(destination);
            yield return null;
            Assert.AreEqual(destination.x, boot.Sim.FormationSystem.Formations[own].Anchor.x, 0.1f);
            Assert.AreEqual(destination.z, boot.Sim.FormationSystem.Formations[own].Anchor.z, 0.1f);
            Assert.AreEqual(0, boot.Clock.TickCount);
            boot.BeginBattle();
            Assert.IsFalse(boot.CanOrder(enemy, "move"), "player must not control enemy formations");
            Object.Destroy(boot.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Battle_EndCannotBeResumedWithPauseOrSpeed()
        {
            var boot = Object.FindAnyObjectByType<BattleBootstrap>();
            if (boot == null) boot = new GameObject("Battle").AddComponent<BattleBootstrap>();
            boot.StartNewBattle();
            boot.BeginBattle();
            var store = boot.Sim.Soldiers;
            for (int i = 0; i < store.Count; i++)
                if (boot.Sim.FormationSystem.Formations[store.FormationIds[i]].Team == 1) store.Kill(i);
            boot.Flow.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(boot.Flow.IsEnd());
            boot.TogglePause();
            boot.SpeedUp();
            boot.SpeedDown();
            Assert.AreEqual(0f, boot.Clock.GameSpeed, "finished battles stay frozen until restart");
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
            Debug.Log($"[Perf] soldiers={sim.Soldiers.Count} avg CPU tick+draw submission={ms:F3} ms " +
                      $"(60fps budget=16.6ms, 20Hz tick budget=50ms)");
            Assert.Less(ms, 16f, "tick+render must fit a 60 FPS frame budget");

            Object.Destroy(rendGo);
            Object.Destroy(camGo);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Battle_HasPlayableBorderWithoutControlHints()
        {
            var boot = Object.FindAnyObjectByType<BattleBootstrap>();
            if (boot == null) boot = new GameObject("Battle").AddComponent<BattleBootstrap>();
            boot.StartNewBattle();
            boot.BeginBattle();
            yield return null;

            var boundary = boot.GetComponentInChildren<DeploymentBoundaryView>();
            Assert.IsNotNull(boundary, "battle root must host the battlefield boundary view");
            LineRenderer border = null;
            foreach (var line in boundary.GetComponentsInChildren<LineRenderer>())
                if (line.gameObject.name == "Playable area border") border = line;
            Assert.IsNotNull(border, "the red playable-area border must exist");
            Assert.IsTrue(border.enabled, "the border must be visible during battle");
            Assert.AreEqual(96, border.positionCount, "border traces four sides of the field");
            Assert.IsFalse(GameSettings.ShowControls, "on-screen control hints must stay off");

            Object.Destroy(boot.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AreaShockView_DrawsRingFromSimPulse()
        {
            var boot = Object.FindAnyObjectByType<BattleBootstrap>();
            if (boot == null) boot = new GameObject("Battle").AddComponent<BattleBootstrap>();
            boot.StartNewBattle();
            boot.BeginBattle();
            yield return null;

            var view = boot.GetComponentInChildren<AreaShockView>();
            Assert.IsNotNull(view, "battle root must host the shock view");
            Assert.IsNull(view.GetComponentInChildren<LineRenderer>(),
                "rings are pooled on demand, not created up front");

            boot.Sim.Morale.ShockPulses.Add(new MoraleSystem.ShockPulse
            {
                Pos = Vector3.zero, Radius = 8f, Strength = 0.2f
            });
            yield return null;

            var ring = view.GetComponentInChildren<LineRenderer>();
            Assert.IsNotNull(ring, "a pulse must create a ring renderer");
            Assert.IsTrue(ring.enabled, "the ring must be visible");
            Assert.AreEqual(40, ring.positionCount, "ring geometry must be filled");
            Assert.AreEqual(0, boot.Sim.Morale.ShockPulses.Count,
                "presentation must drain the visual feed");

            Object.Destroy(boot.gameObject);
            yield return null;
        }
    }
}