using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    // Deterministic utility-based battle AI issuing formation orders for ONE team.
    // Pure C#; the caller ticks it only while the battle is active.
    public class CommanderAI
    {
        public int Team;
        public float ThinkInterval = 0.75f;

        private BattleSimulation _sim;
        private float _thinkAccumulator;

        public void Setup(BattleSimulation sim, int team, ulong seed)
        {
            _sim = sim;
            Team = team;
            // First decision happens on the first tick, then every ThinkInterval.
            _thinkAccumulator = ThinkInterval;
        }

        public void Tick(float dt)
        {
            if (_sim == null) return;
            _thinkAccumulator += dt;
            if (_thinkAccumulator < ThinkInterval) return;
            _thinkAccumulator = 0f;
            Think();
        }

        private void Think()
        {
            var formations = _sim.FormationSystem.Formations;
            int count = formations.Count;

            for (int i = 0; i < count; i++)
            {
                FormationData form = formations[i];
                if (form.Team != Team || _sim.AliveCount(i) <= 0) continue;
                if (i >= _sim.FormationDefs.Count || _sim.FormationDefs[i] == null) continue;
                UnitDefinition def = _sim.FormationDefs[i];
                Vector3 own = _sim.FormationCenter(i);

                if (_sim.Morale != null && _sim.Morale.IsRouting(i))
                {
                    if (!_sim.Morale.hasRally[i]) _sim.EnqueueRally(i, RallyPoint(own));
                    continue;
                }

                int nearest = NearestEnemy(own);

                if (def.IsGeneral)
                {
                    float d = nearest >= 0 ? Vector3.Distance(own, _sim.FormationCenter(nearest)) : float.MaxValue;
                    if (d <= 10f)
                    {
                        Vector3 toBack = BackEdge() - own;
                        if (toBack.sqrMagnitude > 0.0001f) _sim.EnqueueMove(i, own + toBack.normalized * 8f);
                    }
                    else if (form.HasOrder) _sim.EnqueueHalt(i);
                    continue;
                }

                if (def.WeaponType == WeaponType.Missile && def.MissileAmmo > 0)
                {
                    if (nearest < 0) continue;
                    Vector3 enemy = _sim.FormationCenter(nearest);
                    float d = Vector3.Distance(own, enemy);
                    if (d <= def.WeaponRange * 0.95f)
                    {
                        if (form.HasOrder) _sim.EnqueueHalt(i);
                    }
                    else
                    {
                        Vector3 dir = enemy - own;
                        _sim.EnqueueMove(i, enemy - dir.normalized * (def.WeaponRange * 0.9f));
                    }
                    continue;
                }

                int best = -1;
                float bestScore = float.MinValue;
                for (int j = 0; j < count; j++)
                {
                    FormationData e = formations[j];
                    if (e.Team == Team || e.Team < 0) continue;
                    int alive = _sim.AliveCount(j);
                    if (alive <= 0) continue;
                    float dist = Vector3.Distance(own, _sim.FormationCenter(j));
                    float weakness = e.MemberCount > 0 ? 1f - alive / (float)e.MemberCount : 0f;
                    float score = 2f / (1f + dist) + 1.5f * weakness;
                    if (score > bestScore) { bestScore = score; best = j; }
                }

                if (best < 0)
                {
                    if (form.HasOrder) _sim.EnqueueHalt(i);
                    continue;
                }
                if (form.AttackTargetId == best) continue;
                Vector3 target = _sim.FormationCenter(best);
                Vector3 to = target - own;
                _sim.EnqueueAttack(i, best, target, Mathf.Atan2(to.x, to.z));
            }
        }

        private int NearestEnemy(Vector3 own)
        {
            var formations = _sim.FormationSystem.Formations;
            int best = -1;
            float bestD = float.MaxValue;
            for (int j = 0; j < formations.Count; j++)
            {
                if (formations[j].Team == Team || formations[j].Team < 0) continue;
                if (_sim.AliveCount(j) <= 0) continue;
                float d = Vector3.Distance(own, _sim.FormationCenter(j));
                if (d < bestD) { bestD = d; best = j; }
            }
            return best;
        }

        private Vector3 BackEdge()
        {
            float half = _sim.Services.Terrain.HalfExtent;
            return new Vector3(Team == 0 ? -half + 5f : half - 5f, 0f, 0f);
        }

        private Vector3 RallyPoint(Vector3 own)
        {
            Vector3 p = BackEdge();
            p.z = own.z;
            int enemy = NearestEnemy(own);
            if (enemy >= 0)
            {
                Vector3 away = own - _sim.FormationCenter(enemy);
                away.y = 0f;
                if (away.sqrMagnitude > 0.0001f) p += away.normalized * 6f;
            }
            Vector2 c = _sim.Services.Terrain.ClampToBounds(new Vector2(p.x, p.z), 3f);
            return new Vector3(c.x, 0f, c.y);
        }
    }
}
