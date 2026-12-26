using System;
using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    public struct BattleEventInfo
    {
        public float Time;        // Time.unscaledTime at detection
        public string TextKey;    // English key resolved by Localization.T in the HUD
        public string Subject;    // Optional unit/subject name (empty when not unit-specific)
        public Vector3 Position;  // world focus point for the intelligent-zoom camera
        public int Severity;      // 0 info, 1 warning, 2 major
    }

    // Rome II-style battle notifications. Gate breaches, routs, general deaths and army
    // breaks are detected from simulation state once per frame (snapshot pattern, like
    // FormationBannerView) and kept for the HUD notifier and the intelligent-zoom camera.
    // Presentation only: the simulation keeps its event lists exactly as they are.
    public class BattleEventFeed : MonoBehaviour
    {
        private const int MaxEvents = 8;

        private BattleBootstrap _boot;
        private readonly List<BattleEventInfo> _events = new List<BattleEventInfo>(MaxEvents);
        private readonly HashSet<int> _seenBreaches = new HashSet<int>();
        private bool[] _routedPrev = new bool[0];
        private readonly bool[] _armyBrokenPrev = new bool[2];
        private readonly bool[] _generalAlive = new bool[2];
        private readonly bool[] _generalNotified = new bool[2];
        private readonly Vector3[] _generalLastPos = new Vector3[2];

        public IReadOnlyList<BattleEventInfo> Events => _events;
        public Vector3? LatestPosition => _events.Count > 0 ? _events[_events.Count - 1].Position : (Vector3?)null;

        private void Awake()
        {
            _boot = GetComponentInParent<BattleBootstrap>();
            if (_boot != null) _boot.OnBattleChanged += Reset;
        }

        private void OnDestroy()
        {
            if (_boot != null) _boot.OnBattleChanged -= Reset;
        }

        private void Update()
        {
            if (_boot == null || _boot.Sim == null || _boot.MenuVisible || _boot.Flow == null) return;
            Tick(_boot.Sim);
        }

        public void Reset()
        {
            _events.Clear();
            _seenBreaches.Clear();
            Array.Clear(_routedPrev, 0, _routedPrev.Length);
            Array.Clear(_armyBrokenPrev, 0, _armyBrokenPrev.Length);
            Array.Clear(_generalAlive, 0, _generalAlive.Length);
            Array.Clear(_generalNotified, 0, _generalNotified.Length);
        }

        // Detection is transition-based and allocation-free per frame; safe to call manually
        // from tests with a standalone simulation (no bootstrap => every team counts as "yours").
        public void Tick(BattleSimulation sim)
        {
            if (sim == null) return;
            DetectBreaches(sim);
            // Detect army breaks BEFORE individual routs so a whole-army collapse emits one
            // crisp "Your army is breaking!" banner instead of flooding all slots with rout spam.
            bool playerBrokeThisTick = DetectArmyBreaks(sim);
            DetectRouts(sim, playerBrokeThisTick);
            DetectGeneralDeaths(sim);
        }

        private void DetectBreaches(BattleSimulation sim)
        {
            SiegeSystem siege = sim.Siege;
            StructureStore structures = sim.Services != null ? sim.Services.Structures : null;
            if (siege == null || structures == null) return;
            // BreachEvents accumulates since Setup, so the seen-set is what deduplicates.
            for (int i = 0; i < siege.BreachEvents.Count; i++)
            {
                int gate = siege.BreachEvents[i];
                if (!_seenBreaches.Add(gate)) continue;
                Vector2 gp = structures.GatePosition(gate);
                Push("The gate has been breached!", null, Ground(sim, gp), 0);
            }
        }

        private void DetectRouts(BattleSimulation sim, bool suppressPlayerRoutSpam)
        {
            MoraleSystem morale = sim.Morale;
            if (morale == null || morale.routed == null) return;
            var forms = sim.FormationSystem.Formations;
            if (_routedPrev.Length != forms.Count) Array.Resize(ref _routedPrev, forms.Count);
            for (int fid = 0; fid < forms.Count && fid < morale.routed.Length; fid++)
            {
                bool routed = morale.routed[fid];
                // Rome II warns about your own troops; enemy routs stay silent.
                if (routed && !_routedPrev[fid] && !suppressPlayerRoutSpam
                    && IsPlayerFormation(forms[fid]) && sim.AliveCount(fid) > 0)
                {
                    string unitName = sim.FormationDefs != null && fid < sim.FormationDefs.Count && sim.FormationDefs[fid] != null
                        ? sim.FormationDefs[fid].UnitName : null;
                    Push("A formation has routed!", unitName, sim.FormationCenter(fid), 1);
                }
                _routedPrev[fid] = routed;
            }
        }

        private void DetectGeneralDeaths(BattleSimulation sim)
        {
            MoraleSystem morale = sim.Morale;
            if (morale == null) return;
            for (int team = 0; team < 2; team++)
            {
                int gfid = morale.GeneralFormation(team);
                if (gfid >= 0)
                {
                    _generalAlive[team] = true;
                    _generalLastPos[team] = sim.FormationCenter(gfid);
                }
                else if (_generalAlive[team] && !_generalNotified[team])
                {
                    _generalNotified[team] = true;
                    bool mine = IsPlayerTeam(team);
                    Push(mine ? "Your general has fallen!" : "The enemy general has fallen!",
                        null, _generalLastPos[team], 2);
                }
            }
        }

        private bool DetectArmyBreaks(BattleSimulation sim)
        {
            MoraleSystem morale = sim.Morale;
            if (morale == null) return false;
            bool playerBroke = false;
            for (int team = 0; team < 2; team++)
            {
                bool broken = morale.ArmyBroken(team);
                if (broken && !_armyBrokenPrev[team])
                {
                    bool mine = IsPlayerTeam(team);
                    if (mine) playerBroke = true;
                    Push(mine ? "Your army is breaking!" : "The enemy army is breaking!",
                        null, ArmyCentroid(sim, team), 2);
                }
                _armyBrokenPrev[team] = broken;
            }
            return playerBroke;
        }

        private bool IsPlayerTeam(int team)
            => _boot == null || _boot.IsPlayerTeam(team);

        private bool IsPlayerFormation(FormationData f)
            => IsPlayerTeam(f.Team);

        private static Vector3 ArmyCentroid(BattleSimulation sim, int team)
        {
            var forms = sim.FormationSystem.Formations;
            Vector3 sum = Vector3.zero;
            int n = 0;
            for (int fid = 0; fid < forms.Count; fid++)
            {
                if (forms[fid].Team != team || sim.AliveCount(fid) <= 0) continue;
                sum += sim.FormationCenter(fid);
                n++;
            }
            return n > 0 ? sum / n : Vector3.zero;
        }

        private static Vector3 Ground(BattleSimulation sim, Vector2 xz)
        {
            float y = sim.Services != null && sim.Services.Terrain != null
                ? sim.Services.Terrain.SampleHeight(xz) : 0f;
            return new Vector3(xz.x, y, xz.y);
        }

        private void Push(string textKey, string subject, Vector3 position, int severity)
        {
            _events.Add(new BattleEventInfo
            {
                Time = Time.unscaledTime,
                TextKey = textKey,
                Subject = subject,
                Position = position,
                Severity = severity,
            });
            while (_events.Count > MaxEvents) _events.RemoveAt(0);
        }
    }
}
