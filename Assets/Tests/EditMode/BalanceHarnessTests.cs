using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    // Balance harness: headless mirror-style matchups between faction presets, run for a
    // fixed slice of battle time, reporting per-side kills, damage and survivors. It is a
    // regression net for balance changes (and a determinism check), not a win-rate oracle:
    // with identical seeds the same matchup must produce byte-identical casualties.
    public class BalanceHarnessTests
    {
        private const int Ticks = 3000; // 150 s at 20 Hz: the two lines close ~100 s in, then fight

        private sealed class Report
        {
            public int KillsA, KillsB;
            public float DamageA, DamageB;
            public int AliveA, AliveB;
            public override string ToString()
                => $"kills {KillsA}:{KillsB}  damage {DamageA:F0}:{DamageB:F0}  alive {AliveA}:{AliveB}";
        }

        // A full army per side on the real deployment zones, every formation ordered onto the
        // enemy's mustering ground. Without orders the lines never meet inside a short window.
        private static BattleSimulation Build(string factionA, string presetA, string factionB, string presetB)
        {
            var def = BattlefieldCatalog.Get("grassland");
            var specs = new List<FormationSpec>();
            specs.AddRange(BattleFlow.PresetSpecs(factionA, presetA, 0,
                def.DeploymentZoneA, new Vector2(1f, 0f), def.DeploymentHalfExtent));
            specs.AddRange(BattleFlow.PresetSpecs(factionB, presetB, 1,
                def.DeploymentZoneB, new Vector2(-1f, 0f), def.DeploymentHalfExtent));
            var sim = new BattleSimulation();
            sim.SetupBattlefield(def);
            sim.Setup(new UnitDefinition(), specs.ToArray());
            sim.EnableNavigation();
            var forms = sim.FormationSystem.Formations;
            for (int f = 0; f < forms.Count; f++)
            {
                Vector2 target = forms[f].Team == 0 ? def.DeploymentZoneB : def.DeploymentZoneA;
                sim.EnqueueMove(f, new Vector3(target.x, 0f, target.y));
            }
            return sim;
        }

        private static Report Run(string factionA, string presetA, string factionB, string presetB)
        {
            var sim = Build(factionA, presetA, factionB, presetB);
            for (int i = 0; i < Ticks; i++) sim.Tick(GameClock.FIXED_DT);

            var report = new Report();
            var forms = sim.FormationSystem.Formations;
            for (int f = 0; f < forms.Count; f++)
            {
                var form = forms[f];
                int alive = 0;
                for (int s = 0; s < form.MemberCount; s++)
                    if (sim.Soldiers.IsAlive(form.MemberStart + s)) alive++;
                if (form.Team == 0) { report.AliveA += alive; report.DamageA += form.DamageDealt; }
                else if (form.Team == 1) { report.AliveB += alive; report.DamageB += form.DamageDealt; }
            }
            // Kills are credited to the killer, so sum by the formation's team.
            for (int f = 0; f < forms.Count; f++)
            {
                if (forms[f].Team == 0) report.KillsA += forms[f].Kills;
                else if (forms[f].Team == 1) report.KillsB += forms[f].Kills;
            }
            return report;
        }

        [Test]
        public void PresetMatchups_DealDamageAndStayDeterministic()
        {
            var factions = ArmyPresets.AllFactions();
            Assert.GreaterOrEqual(factions.Count, 3);
            for (int i = 0; i < 3; i++)
            {
                var a = factions[i];
                var b = factions[(i + 1) % factions.Count];
                string pa = a.Presets[0].PresetName;
                string pb = b.Presets[0].PresetName;
                var first = Run(a.FactionId, pa, b.FactionId, pb);
                var second = Run(a.FactionId, pa, b.FactionId, pb);
                Debug.Log($"[balance] {a.FactionId} ({pa}) vs {b.FactionId} ({pb}): {first}");
                Assert.AreEqual(first.KillsA, second.KillsA, "deterministic kills A");
                Assert.AreEqual(first.KillsB, second.KillsB, "deterministic kills B");
                Assert.AreEqual(first.DamageA, second.DamageA, 0.01f, "deterministic damage A");
                Assert.AreEqual(first.DamageB, second.DamageB, 0.01f, "deterministic damage B");
                Assert.Greater(first.DamageA + first.DamageB, 0f, "matchup dealt no damage at all");
            }
        }

        [Test]
        public void Veterancy_GrowsFromBattleWork()
        {
            var sim = Build("rome", ArmyPresets.GetFaction("rome").Presets[0].PresetName,
                "carthage", ArmyPresets.GetFaction("carthage").Presets[0].PresetName);
            float before = 0f;
            foreach (var f in sim.FormationSystem.Formations) before += f.Experience;
            for (int i = 0; i < Ticks; i++) sim.Tick(GameClock.FIXED_DT);
            float after = 0f;
            int ranked = 0;
            foreach (var f in sim.FormationSystem.Formations)
            {
                after += f.Experience;
                if (f.Rank > 0) ranked++;
                Assert.AreEqual(Veterancy.RankFor(f.Experience), f.Rank, "rank matches experience");
            }
            Assert.Greater(after, before, "experience must grow once blood is drawn");
            Assert.GreaterOrEqual(ranked, 1, "at least one formation should reach a rank in the harness window");
        }
    }
}
