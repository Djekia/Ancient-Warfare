using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("AncientWarfare.Tests.EditMode")]

namespace AncientWarfare.Sim
{
    // M04 melee: per-soldier target acquisition (spatial radius + front arc), cooldowns,
    // individual damage/death. Tombstone death (State.DEAD, append-only arrays) preserves
    // M01-M03 index contiguity. Dead are excluded from targeting/spatial/steering.
    public sealed class CombatSystem
    {
        public SoldierStore soldiers;
        public FormationSystem formationSystem;
        public SpatialHashGrid spatial;
        public UnitDefinition[] defs;
        public BattleTerrain terrain;
        public TerrainEffects servicesEffects = null;

        public float[] cooldowns;
        public int[] targets;
        public int[] casualties;
        public List<Dictionary<string, object>> events = new List<Dictionary<string, object>>();

        // --- M07 charge state (SoA parallel arrays, indexed by soldier id) -------------------
        // A cavalry/lance soldier gets ONE charge per commitment: charge_ready flips to 0 on a
        // landed charged impact and re-arms after disengaging (~2 s with no target) or moving
        // beyond CHARGE_REARM_DIST from where the charge was spent.
        public byte[] chargeReady;
        public float[] chargeDisengageTimer;
        public Vector3[] chargeRefPos;
        // Pending knockback effects, consumed by Steering next tick (never a position teleport).
        public Vector3[] knockbackImpulse;
        public float[] knockbackControl;
        // Pending one-shot morale shocks for charged impacts.
        public List<ChargeShock> chargeShocks = new List<ChargeShock>();

        SimRandom _rng = new SimRandom(1234);
        List<int> _neighborBuf = new List<int>();   // reused for spatial queries (no per-call alloc)
        int[] _teams;                             // per-tick team cache for the inline friendly fast path
        int[] _attackerCounts;
        bool[] _formationEngaged;
        bool[] _engagedLatch;
        bool[] _formationRouting;
        int[] _soldierOrder;

        // Perf: sticky whole-group target, refreshed at most every GROUP_REFRESH_INTERVAL.
        const float GroupRefreshInterval = 0.25f;
        float[] _groupRefresh;

        const float FrontArcDot = 0.3f;
        const float HoldFactor = 1.2f;
        const float ContactTriggerRadius = 1.4f;
        const float ContactTriggerRadiusSq = 1.96f;
        const float AttackEngageRadius = 8.0f;
        const float GroupSupportRadius = 22.0f;
        const float GroupEngageRadius = 35.0f;
        const float GroupEngageRadiusSq = 1225.0f;

        // --- M07 charge tuning ---------------------------------------------------------------
        const float ChargeMinSpeedFraction = 0.70f; // must be moving >= 70% of unit speed
        const float ChargeFacingDot = 0.80f;        // velocity must align with facing
        const float ChargeDamageScale = 2.5f;       // damage x (1 + charge_strength*scale/100)
        const float ChargeRearmTime = 2.0f;         // seconds disengaged before a new charge
        const float ChargeRearmDist = 6.0f;         // or this far from where the charge was spent
        const float KnockbackBase = 5.0f;           // base shove imparted to the struck soldier
        public const float KnockbackControlTime = 0.5f;    // seconds of dampened slot correction

        bool _groupFast;
        List<int>[] _listIdx;   // per team: soldier ids (ascending)
        float[][] _listX;       // per team: x, indexed by soldier id
        float[][] _listZ;       // per team: z, indexed by soldier id
        int[][] _listAcc;       // per team: attacker-count snapshot, indexed by soldier id
        byte[][] _listRout;     // per team: routing flags, indexed by soldier id

        /// <summary>
        /// M04 setup. Mirrors the Godot `setup` signature: store, formation system,
        /// spatial grid, unit definitions, and terrain.
        /// </summary>
        public void Setup(SoldierStore store, FormationSystem fs, SpatialHashGrid grid,
            UnitDefinition[] unitDefs, BattleTerrain ground)
        {
            soldiers = store;
            formationSystem = fs;
            spatial = grid;
            defs = unitDefs;
            terrain = ground;
            int n = store.Count;
            cooldowns = new float[n];
            targets = new int[n];
            _attackerCounts = new int[n];
            _soldierOrder = new int[n];
            chargeReady = new byte[n];
            chargeDisengageTimer = new float[n];
            chargeRefPos = new Vector3[n];
            knockbackImpulse = new Vector3[n];
            knockbackControl = new float[n];
            _groupRefresh = new float[n];
            for (int i = 0; i < n; i++)
            {
                cooldowns[i] = 0f;
                targets[i] = -1;
                _attackerCounts[i] = 0;
                _soldierOrder[i] = i;
                chargeReady[i] = 1;
                chargeDisengageTimer[i] = 0f;
                chargeRefPos[i] = store.Positions[i];
                knockbackImpulse[i] = Vector3.zero;
                knockbackControl[i] = 0f;
                _groupRefresh[i] = 0f;
            }
            int nf = fs.Formations.Count;
            casualties = new int[nf];
            _formationEngaged = new bool[nf];
            _engagedLatch = new bool[nf];
            _formationRouting = new bool[nf];
            for (int f = 0; f < nf; f++)
            {
                casualties[f] = 0;
                _formationEngaged[f] = false;
                _engagedLatch[f] = false;
                _formationRouting[f] = false;
            }
            _teams = new int[nf];

            // Perf gate: only use the per-team group lists when teams fully decide friendliness.
            bool allTeams = true;
            int maxTeam = -1;
            foreach (var f in fs.Formations)
            {
                if (f.Team < 0)
                {
                    allTeams = false;
                    break;
                }
                maxTeam = Mathf.Max(maxTeam, f.Team);
            }
            _groupFast = allTeams;
            if (_groupFast)
            {
                int nt = maxTeam + 1;
                _listIdx = new List<int>[nt];
                _listX = new float[nt][];
                _listZ = new float[nt][];
                _listAcc = new int[nt][];
                _listRout = new byte[nt][];
                for (int t = 0; t < nt; t++)
                {
                    _listIdx[t] = new List<int>();
                    _listX[t] = new float[n];
                    _listZ[t] = new float[n];
                    _listAcc[t] = new int[n];
                    _listRout[t] = new byte[n];
                }
            }
        }

        // --- helpers -----------------------------------------------------------------------

        /// <summary>M06: ranged units are owned by ProjectileSystem and never swing in melee.</summary>
        bool _isMissileFid(int fid) => fid >= 0 && fid < defs.Length && defs[fid] != null
            && defs[fid].WeaponType == WeaponType.Missile;

        bool _isFriendly(int aFid, int bFid) => formationSystem.IsFriendly(aFid, bFid);

        bool _isFormationRouting(int fid)
        {
            if (fid < 0 || fid >= _formationRouting.Length)
                return _computeIsFormationRouting(fid);
            return _formationRouting[fid];
        }

        bool _computeIsFormationRouting(int fid)
        {
            if (formationSystem == null || fid < 0 || fid >= formationSystem.Formations.Count)
                return false;
            var form = formationSystem.Formations[fid];
            for (int s = 0; s < form.MemberCount; s++)
            {
                int i = form.MemberStart + s;
                if (i >= 0 && i < soldiers.Count && soldiers.States[i] == (int)SoldierState.Routing)
                    return true;
            }
            return false;
        }

        float _xzDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        void _updateEngagedFormations()
        {
            int nf = formationSystem.Formations.Count;
            if (_formationEngaged.Length != nf) _formationEngaged = new bool[nf];
            if (_engagedLatch.Length != nf) _engagedLatch = new bool[nf];
            if (_formationRouting.Length != nf) _formationRouting = new bool[nf];
            for (int f = 0; f < nf; f++)
            {
                _engagedLatch[f] = false;
                _formationEngaged[f] = false;
                _formationRouting[f] = _computeIsFormationRouting(f);
            }
            if (_attackerCounts.Length != soldiers.Count) _attackerCounts = new int[soldiers.Count];
            for (int i = 0; i < soldiers.Count; i++) _attackerCounts[i] = 0;

            // 1) Direct melee contact wakes both formations when at least one was ordered to
            //    move/attack, already engaged, or has >= 3 soldiers in direct melee contact.
            //    Only applies when BOTH formations are hostile to each other.
            int[] contactCounts = new int[nf];
            int[] contactEnemy = new int[nf];
            for (int f = 0; f < nf; f++)
            {
                contactCounts[f] = 0;
                contactEnemy[f] = -1;
            }
            for (int i = 0; i < soldiers.Count; i++)
            {
                int st = soldiers.States[i];
                if (st == (int)SoldierState.Dead || st == (int)SoldierState.Routing) continue;
                int fid = soldiers.FormationIds[i];
                if (fid < 0 || fid >= defs.Length || defs[fid] == null || defs[fid].WeaponRange <= 0f)
                    continue;
                if (_isMissileFid(fid)) continue;
                var fSelf = formationSystem.Formations[fid];
                bool selfActive = fSelf.AttackTargetId >= 0 || _engagedLatch[fid];
                int fidTeam = (fid >= 0 && fid < _teams.Length) ? _teams[fid] : -2;
                var neighbors = spatial.QueryNeighbors(soldiers.Positions[i], ContactTriggerRadius, _neighborBuf);
                foreach (int j in neighbors)
                {
                    if (j == i || j < 0 || j >= soldiers.Count) continue;
                    if (soldiers.States[j] == (int)SoldierState.Dead) continue;
                    int jfid = soldiers.FormationIds[j];
                    if (jfid < 0 || jfid >= nf || jfid == fid) continue;
                    if (fidTeam >= 0 && jfid >= 0 && jfid < _teams.Length && _teams[jfid] >= 0)
                    {
                        if (_teams[jfid] == fidTeam) continue;
                    }
                    else if (_isFriendly(fid, jfid)) continue;
                    var fOther = formationSystem.Formations[jfid];
                    if (fOther.Id < 0 || fOther.Id >= defs.Length || defs[fOther.Id] == null
                        || defs[fOther.Id].WeaponRange <= 0f) continue;
                    float cDx = soldiers.Positions[i].x - soldiers.Positions[j].x;
                    float cDz = soldiers.Positions[i].z - soldiers.Positions[j].z;
                    if (cDx * cDx + cDz * cDz <= ContactTriggerRadiusSq)
                    {
                        contactCounts[fid]++;
                        contactEnemy[fid] = jfid;
                        bool otherActive = (fOther.AttackTargetId >= 0 || _engagedLatch[jfid])
                            && !_isFormationRouting(jfid);
                        if ((selfActive && contactCounts[fid] >= 1)
                            || (otherActive && contactCounts[fid] >= 1)
                            || contactCounts[fid] >= 3)
                        {
                            _engagedLatch[fid] = true;
                            _formationEngaged[fid] = true;
                            if (!_isFormationRouting(jfid))
                            {
                                _engagedLatch[jfid] = true;
                                _formationEngaged[jfid] = true;
                            }
                        }
                        break;
                    }
                }
            }

            // 2) Formations with an active attack order engage as soon as they close within
            //    ATTACK_ENGAGE_RADIUS.
            foreach (var form in formationSystem.Formations)
            {
                if (form.Id < 0 || form.Id >= defs.Length || defs[form.Id] == null
                    || defs[form.Id].WeaponRange <= 0f) continue;
                if (_isMissileFid(form.Id)) continue;
                if (_isFormationRouting(form.Id)) continue;
                int tid = form.AttackTargetId;
                if (tid >= 0 && tid < nf && !_isFriendly(form.Id, tid))
                {
                    var enemyF = formationSystem.Formations[tid];
                    if (enemyF.Id >= 0 && enemyF.Id < defs.Length && defs[enemyF.Id] != null)
                    {
                        // Inline equivalent of FormationSystem.LiveCentroidAndCounts (that method is
                        // private; this mirrors its exact live-soldier centroid logic).
                        float sx = 0f, sz = 0f; int alive = 0;
                        for (int s = 0; s < enemyF.MemberCount; s++)
                        {
                            int idx = enemyF.MemberStart + s;
                            if (idx < 0 || idx >= soldiers.Count) continue;
                            if (soldiers.States[idx] == (int)SoldierState.Dead) continue;
                            sx += soldiers.Positions[idx].x;
                            sz += soldiers.Positions[idx].z;
                            alive++;
                        }
                        Vector3 enemyCenter = alive > 0 ? new Vector3(sx / alive, 0f, sz / alive) : enemyF.Anchor;
                        if (_xzDist(form.Anchor, enemyCenter) <= AttackEngageRadius)
                        {
                            _engagedLatch[form.Id] = true;
                            _formationEngaged[form.Id] = true;
                            if (!_isFormationRouting(tid))
                            {
                                _engagedLatch[tid] = true;
                                _formationEngaged[tid] = true;
                            }
                        }
                    }
                }
            }

            // 3) Friendly group support: if an allied formation is fighting nearby, join the fight.
            bool[] baseEngaged = (bool[])_formationEngaged.Clone();
            foreach (var form in formationSystem.Formations)
            {
                if (_formationEngaged[form.Id] || _isFormationRouting(form.Id)) continue;
                if (form.Id < 0 || form.Id >= defs.Length || defs[form.Id] == null
                    || defs[form.Id].WeaponRange <= 0f) continue;
                if (_isMissileFid(form.Id)) continue;
                for (int allyId = 0; allyId < nf; allyId++)
                {
                    if (allyId == form.Id || !baseEngaged[allyId] || !_isFriendly(form.Id, allyId))
                        continue;
                    var allyAnchor = formationSystem.Formations[allyId].Anchor;
                    if (_xzDist(form.Anchor, allyAnchor) <= GroupSupportRadius)
                    {
                        if (!form.HasOrder || form.AttackTargetId >= 0
                            || _xzDist(form.OrderTarget, allyAnchor) <= GroupSupportRadius)
                        {
                            _engagedLatch[form.Id] = true;
                            _formationEngaged[form.Id] = true;
                            if (form.AttackTargetId < 0) form.HasOrder = false;
                            break;
                        }
                    }
                }
            }
        }

        // --- M07 — charges (closing-speed bonus, one per commitment, knockback, morale shock) ---

        /// <summary>Only mounted / lance units can charge. Infantry are explicitly gated out.</summary>
        public static bool IsCharger(UnitDefinition def)
        {
            if (def == null) return false;
            return def.UnitClass == UnitClass.Cavalry
                || def.WeaponType == WeaponType.Lance;
        }

        /// <summary>Documented charge damage multiplier: 1 + charge_strength * scale / 100.</summary>
        public static float ChargeDamageMultiplier(UnitDefinition def)
        {
            if (def == null) return 1f;
            return 1f + def.ChargeStrength * ChargeDamageScale / 100f;
        }

        static float KnockbackArcMult(int arc)
        {
            return arc switch
            {
                2 => 1.5f, // rear
                1 => 1.25f, // side
                _ => 1.0f // front
            };
        }

        /// <summary>True when soldier `i` may spend a charge THIS swing.</summary>
        bool _chargeAvailable(int i, UnitDefinition aDef)
        {
            if (!IsCharger(aDef)) return false;
            if (i < 0 || i >= chargeReady.Length || chargeReady[i] == 0) return false;
            Vector3 v = soldiers.Velocities[i];
            float speed = Mathf.Sqrt(v.x * v.x + v.z * v.z);
            float minSpeed = ChargeMinSpeedFraction * aDef.Speed;
            if (aDef.Speed <= 0f || speed < minSpeed) return false;
            float facing = soldiers.Facings[i];
            float fwdX = Mathf.Sin(facing);
            float fwdZ = Mathf.Cos(facing);
            float velX = v.x / speed;
            float velZ = v.z / speed;
            return (fwdX * velX + fwdZ * velZ) >= ChargeFacingDot;
        }

        void _spendCharge(int i)
        {
            chargeReady[i] = 0;
            chargeDisengageTimer[i] = 0f;
            chargeRefPos[i] = soldiers.Positions[i];
        }

        void _applyChargeImpact(int i, int t, int arc)
        {
            if (t < 0 || t >= soldiers.Count) return;
            Vector3 away = soldiers.Positions[t] - soldiers.Positions[i];
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f)
                away = new Vector3(Mathf.Sin(soldiers.Facings[i]), 0f, Mathf.Cos(soldiers.Facings[i]));
            away = away.normalized;
            knockbackImpulse[t] += away * KnockbackBase * KnockbackArcMult(arc);
            knockbackControl[t] = Mathf.Max(knockbackControl[t], KnockbackControlTime);
            int tFid = soldiers.FormationIds[t];
            chargeShocks.Add(new ChargeShock { Fid = tFid, Arc = arc });
        }

        /// <summary>Per-tick upkeep: decay knockback control lock, re-arm spent charges.</summary>
        void _updateCharges(float dt)
        {
            for (int i = 0; i < soldiers.Count; i++)
            {
                if (i < knockbackControl.Length && knockbackControl[i] > 0f)
                    knockbackControl[i] = Mathf.Max(0f, knockbackControl[i] - dt);
                if (i >= chargeReady.Length || chargeReady[i] == 1) continue;
                if (soldiers.States[i] == (int)SoldierState.Dead) continue;
                int t = i < targets.Length ? targets[i] : -1;
                bool hasTarget = t >= 0 && t < soldiers.Count
                    && soldiers.States[t] != (int)SoldierState.Dead;
                if (hasTarget)
                    chargeDisengageTimer[i] = 0f;
                else
                    chargeDisengageTimer[i] += dt;
                if (chargeDisengageTimer[i] >= ChargeRearmTime)
                {
                    chargeReady[i] = 1;
                    chargeDisengageTimer[i] = 0f;
                }
                if (chargeReady[i] == 0
                    && (soldiers.Positions[i] - chargeRefPos[i]).sqrMagnitude > ChargeRearmDist * ChargeRearmDist)
                {
                    chargeReady[i] = 1;
                    chargeDisengageTimer[i] = 0f;
                }
            }
        }

        // --- group lists (per-team living-enemy candidate lists) -----------------------------

        void _buildGroupLists()
        {
            bool allTeams = true;
            int maxTeam = -1;
            foreach (var f in formationSystem.Formations)
            {
                if (f.Team < 0) { allTeams = false; break; }
                maxTeam = Mathf.Max(maxTeam, f.Team);
            }
            _groupFast = allTeams;
            if (!_groupFast) return;
            int nt = maxTeam + 1;
            if (_listIdx == null || _listIdx.Length != nt)
            {
                _listIdx = new List<int>[nt];
                _listX = new float[nt][];
                _listZ = new float[nt][];
                _listAcc = new int[nt][];
                _listRout = new byte[nt][];
                for (int t = 0; t < nt; t++)
                {
                    _listIdx[t] = new List<int>();
                    _listX[t] = new float[soldiers.Count];
                    _listZ[t] = new float[soldiers.Count];
                    _listAcc[t] = new int[soldiers.Count];
                    _listRout[t] = new byte[soldiers.Count];
                }
            }
            for (int t = 0; t < _listIdx.Length; t++)
            {
                _listIdx[t].Clear();
            }
            for (int i = 0; i < soldiers.Count; i++)
            {
                if (soldiers.States[i] == (int)SoldierState.Dead) continue;
                int fid = soldiers.FormationIds[i];
                if (fid < 0 || fid >= _teams.Length) continue;
                int tm = _teams[fid];
                if (tm < 0 || tm >= _listIdx.Length) continue;
                Vector3 p = soldiers.Positions[i];
                _listIdx[tm].Add(i);
                _listX[tm][i] = p.x;
                _listZ[tm][i] = p.z;
                _listAcc[tm][i] = _attackerCounts[i];
                _listRout[tm][i] = (byte)(soldiers.States[i] == (int)SoldierState.Routing ? 1 : 0);
            }
        }

        // --- target acquisition --------------------------------------------------------------

        bool _validTarget(int i, int t, float reach, bool engaged = false)
        {
            if (t < 0 || t == i || t >= soldiers.Count) return false;
            if (soldiers.States[t] == (int)SoldierState.Dead) return false;
            int fid = soldiers.FormationIds[i];
            int tf = (fid >= 0 && fid < _teams.Length) ? _teams[fid] : -2;
            int tt = soldiers.FormationIds[t];
            if (tt == fid) return false;
            if (tf >= 0 && tt >= 0 && tt < _teams.Length && _teams[tt] >= 0)
            {
                if (_teams[tt] == tf) return false;
            }
            else if (_isFriendly(fid, tt)) return false;
            float d = _xzDist(soldiers.Positions[i], soldiers.Positions[t]);
            if (d <= reach * HoldFactor) return true;
            return false;
        }

        bool _validGroupTarget(int i, int t)
        {
            if (t < 0 || t == i || t >= soldiers.Count) return false;
            if (soldiers.States[t] == (int)SoldierState.Dead) return false;
            int fid = soldiers.FormationIds[i];
            int tt = soldiers.FormationIds[t];
            if (tt == fid) return false;
            int tf = (fid >= 0 && fid < _teams.Length) ? _teams[fid] : -2;
            if (tf >= 0 && tt >= 0 && tt < _teams.Length && _teams[tt] >= 0)
            {
                if (_teams[tt] == tf) return false;
            }
            else if (_isFriendly(fid, tt)) return false;
            float dx = soldiers.Positions[t].x - soldiers.Positions[i].x;
            float dz = soldiers.Positions[t].z - soldiers.Positions[i].z;
            return dx * dx + dz * dz <= GroupEngageRadiusSq;
        }

        int _acquire(int i, float reach, bool engaged = false)
        {
            int fid = soldiers.FormationIds[i];
            int fidTeam = (fid >= 0 && fid < _teams.Length) ? _teams[fid] : -2;
            Vector3 pos = soldiers.Positions[i];
            float fwdX = Mathf.Sin(soldiers.Facings[i]);
            float fwdZ = Mathf.Cos(soldiers.Facings[i]);

            int bestInReach = -1;
            float bestScore = 1e20f;
            int nearestInReach = -1;
            float nearestReachD = reach;
            float reachSq = reach * reach;
            var neighbors = spatial.QueryNeighbors(pos, reach, _neighborBuf);
            foreach (int j in neighbors)
            {
                if (j == i || j < 0 || j >= soldiers.Count) continue;
                if (soldiers.States[j] == (int)SoldierState.Dead) continue;
                int jfid = soldiers.FormationIds[j];
                if (jfid == fid) continue;
                if (fidTeam >= 0 && jfid >= 0 && jfid < _teams.Length && _teams[jfid] >= 0)
                {
                    if (_teams[jfid] == fidTeam) continue;
                }
                else if (_isFriendly(fid, jfid)) continue;
                float dx = soldiers.Positions[j].x - pos.x;
                float dz = soldiers.Positions[j].z - pos.z;
                float d2 = dx * dx + dz * dz;
                if (d2 > reachSq || d2 < 0.000001f) continue;
                float d = Mathf.Sqrt(d2);
                if (d < nearestReachD)
                {
                    nearestReachD = d;
                    nearestInReach = j;
                }
                float invD = 1f / d;
                float dot = (fwdX * dx + fwdZ * dz) * invD;
                if (dot >= FrontArcDot)
                {
                    float routingSC = soldiers.States[j] == (int)SoldierState.Routing ? 3f : 0f;
                    float sc = d + (float)_attackerCounts[j] * 0.4f + routingSC;
                    if (sc < bestScore)
                    {
                        bestScore = sc;
                        bestInReach = j;
                    }
                }
            }
            if (bestInReach >= 0) return bestInReach;
            if (nearestInReach >= 0)
            {
                float ndX = soldiers.Positions[nearestInReach].x - pos.x;
                float ndZ = soldiers.Positions[nearestInReach].z - pos.z;
                if (ndX * ndX + ndZ * ndZ > 0.0001f)
                    soldiers.Facings[i] = Mathf.Atan2(ndX, ndZ);
                return nearestInReach;
            }

            if (!engaged) return -1;

            // Whole-group engagement: find the best enemy across the battlefield within
            // GROUP_ENGAGE_RADIUS, penalising already-engaged enemies.
            int bestGroup = -1;
            float bestScoreGroup = 1e20f;
            if (_groupFast && fidTeam >= 0 && fidTeam < _listIdx.Length)
            {
                for (int tid = 0; tid < _listIdx.Length; tid++)
                {
                    if (tid == fidTeam) continue;
                    var idxs = _listIdx[tid];
                    if (idxs.Count == 0) continue;
                    var xs = _listX[tid];
                    var zs = _listZ[tid];
                    var accs = _listAcc[tid];
                    var routs = _listRout[tid];
                    for (int k = 0; k < idxs.Count; k++)
                    {
                        int j = idxs[k];
                        float dx = xs[j] - pos.x;
                        float dz = zs[j] - pos.z;
                        float d2 = dx * dx + dz * dz;
                        if (d2 > GroupEngageRadiusSq) continue;
                        float d = Mathf.Sqrt(d2);
                        float invD = d > 0.0001f ? 1f / d : 0f;
                        float dot = (fwdX * dx + fwdZ * dz) * invD;
                        float arcBonus = (d > 0.0001f && dot >= FrontArcDot) ? 0.35f : 0f;
                        float crowdPenalty = (float)accs[j] * 2.2f;
                        float routingPenalty = routs[j] != 0 ? 6f : 0f;
                        float jitter = (float)((i * 17 + j * 31) % 11) - 5f;
                        jitter *= 0.05f;
                        float score = d + crowdPenalty + routingPenalty - arcBonus + jitter;
                        if (score < bestScoreGroup)
                        {
                            bestScoreGroup = score;
                            bestGroup = j;
                        }
                    }
                }
            }
            else
            {
                for (int j = 0; j < soldiers.Count; j++)
                {
                    if (j == i || soldiers.States[j] == (int)SoldierState.Dead) continue;
                    if (_isFriendly(fid, soldiers.FormationIds[j])) continue;
                    float dx = soldiers.Positions[j].x - pos.x;
                    float dz = soldiers.Positions[j].z - pos.z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 > GroupEngageRadiusSq) continue;
                    float d = Mathf.Sqrt(d2);
                    float invD = d > 0.0001f ? 1f / d : 0f;
                    float dot = (fwdX * dx + fwdZ * dz) * invD;
                    float arcBonus = (d > 0.0001f && dot >= FrontArcDot) ? 0.35f : 0f;
                    float crowdPenalty = (float)_attackerCounts[j] * 2.2f;
                    float routingPenalty = soldiers.States[j] == (int)SoldierState.Routing ? 6f : 0f;
                    float jitter = (float)((i * 17 + j * 31) % 11) - 5f;
                    jitter *= 0.05f;
                    float score = d + crowdPenalty + routingPenalty - arcBonus + jitter;
                    if (score < bestScoreGroup)
                    {
                        bestScoreGroup = score;
                        bestGroup = j;
                    }
                }
            }
            if (bestGroup >= 0)
            {
                float gdX = soldiers.Positions[bestGroup].x - pos.x;
                float gdZ = soldiers.Positions[bestGroup].z - pos.z;
                if (gdX * gdX + gdZ * gdZ > 0.0001f)
                    soldiers.Facings[i] = Mathf.Atan2(gdX, gdZ);
            }
            return bestGroup;
        }

        void _swing(int i, int t, UnitDefinition aDef)
        {
            int tFid = soldiers.FormationIds[t];
            if (tFid < 0 || tFid >= defs.Length) return;
            UnitDefinition dDef = defs[tFid];
            int aFid = soldiers.FormationIds[i];
            float cohesion = (aFid >= 0 && aFid < formationSystem.Formations.Count)
                ? formationSystem.Formations[aFid].Cohesion : 1f;
            bool hit, blocked; float damage; int arc;
            DamageResolver.Resolve(aDef, dDef, soldiers.Positions[i], soldiers.Positions[t],
                soldiers.Facings[t], cohesion, ref _rng, out hit, out blocked, out damage, out arc);
            cooldowns[i] = _cooldown(aDef);
            events.Add(new Dictionary<string, object> { ["type"] = "swing", ["from"] = i, ["to"] = t, ["arc"] = arc });
            if (hit && !blocked)
            {
                bool charged = false;
                if (_chargeAvailable(i, aDef))
                {
                    charged = true;
                    float mult = ChargeDamageMultiplier(aDef);
                    damage *= mult;
                    _spendCharge(i);
                    _applyChargeImpact(i, t, arc);
                    events.Add(new Dictionary<string, object>
                    {
                        ["type"] = "charge", ["from"] = i, ["to"] = t, ["arc"] = arc, ["multiplier"] = mult
                    });
                }
                if (servicesEffects != null)
                {
                    damage *= servicesEffects.HighGroundBonus(
                        new Vector2(soldiers.Positions[i].x, soldiers.Positions[i].z),
                        new Vector2(soldiers.Positions[t].x, soldiers.Positions[t].z));
                }
                soldiers.Hp[t] -= damage;
                events.Add(new Dictionary<string, object>
                {
                    ["type"] = "impact", ["from"] = i, ["to"] = t, ["damage"] = damage, ["charge"] = charged
                });
                if (soldiers.Hp[t] <= 0f) _kill(t);
            }
            else if (blocked)
            {
                events.Add(new Dictionary<string, object> { ["type"] = "block", ["from"] = i, ["to"] = t });
            }
        }

        /// <summary>The ONE public damage entry point for in-flight projectiles. Tombstone path.</summary>
        public void DamageSoldier(int target, float amount, Vector3 fromPos)
        {
            if (target < 0 || target >= soldiers.Count) return;
            if (soldiers.States[target] == (int)SoldierState.Dead) return;
            events.Add(new Dictionary<string, object>
            {
                ["type"] = "projectile_impact", ["to"] = target, ["damage"] = amount, ["pos"] = fromPos
            });
            soldiers.Hp[target] -= amount;
            if (soldiers.Hp[target] <= 0f) _kill(target);
        }

        void _kill(int t)
        {
            soldiers.States[t] = (int)SoldierState.Dead;
            soldiers.Hp[t] = 0f;
            soldiers.Velocities[t] = Vector3.zero;
            targets[t] = -1;
            int fid = soldiers.FormationIds[t];
            if (fid >= 0 && fid < casualties.Length) casualties[fid]++;
            events.Add(new Dictionary<string, object> { ["type"] = "death", ["id"] = t, ["pos"] = soldiers.Positions[t] });
        }

        float _cooldown(UnitDefinition a) => a.WeaponType == WeaponType.Axe ? 1.3f : 1.0f;

        /// <summary>Wake a formation out of an ordered state when in direct melee contact.</summary>
        public void ClearEngagement(int fid)
        {
            if (fid >= 0 && fid < _engagedLatch.Length) _engagedLatch[fid] = false;
            if (fid >= 0 && fid < _formationEngaged.Length) _formationEngaged[fid] = false;
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            int nf = formationSystem.Formations.Count;
            if (_teams.Length != nf) _teams = new int[nf];
            for (int f = 0; f < nf; f++) _teams[f] = formationSystem.Formations[f].Team;
            _updateEngagedFormations();

            // Pre-count existing valid targets so target distribution spreads attackers.
            for (int i = 0; i < soldiers.Count; i++)
            {
                int st = soldiers.States[i];
                if (st == (int)SoldierState.Dead || st == (int)SoldierState.Routing)
                {
                    targets[i] = -1; continue;
                }
                int t = targets[i];
                if (t >= 0 && t < soldiers.Count && soldiers.States[t] != (int)SoldierState.Dead)
                    _attackerCounts[t]++;
            }
            _buildGroupLists();

            // Randomized soldier processing order each tick.
            if (_soldierOrder.Length != soldiers.Count) _soldierOrder = new int[soldiers.Count];
            for (int idx = 0; idx < soldiers.Count; idx++) _soldierOrder[idx] = idx;
            for (int idx = soldiers.Count - 1; idx > 0; idx--)
            {
                int pick = _rng.NextInt(idx + 1);
                int tmp = _soldierOrder[idx]; _soldierOrder[idx] = _soldierOrder[pick];
                _soldierOrder[pick] = tmp;
            }

            for (int i = 0; i < soldiers.Count; i++)
            {
                int st = soldiers.States[i];
                if (st == (int)SoldierState.Dead || st == (int)SoldierState.Routing) continue;
                cooldowns[i] = Mathf.Max(0f, cooldowns[i] - dt);
                int fid = soldiers.FormationIds[i];
                if (fid < 0 || fid >= defs.Length || defs[fid] == null) continue;
                if (_isMissileFid(fid))
                {
                    targets[i] = -1; continue;
                }
                UnitDefinition aDef = defs[fid];
                float reach = aDef.WeaponRange;
                if (reach <= 0f) continue;
                bool engaged = fid < _formationEngaged.Length && _formationEngaged[fid];

                int t = targets[i];
                if (_groupRefresh[i] > 0f) _groupRefresh[i] = Mathf.Max(0f, _groupRefresh[i] - dt);
                if (!_validTarget(i, t, reach, engaged))
                {
                    if (engaged && t >= 0 && _groupRefresh[i] > 0f && _validGroupTarget(i, t))
                    {
                        // keep sticky group target
                    }
                    else
                    {
                        if (t >= 0 && t < _attackerCounts.Length && _attackerCounts[t] > 0)
                            _attackerCounts[t]--;
                        t = _acquire(i, reach, engaged);
                        if (t >= 0 && t < _attackerCounts.Length) _attackerCounts[t]++;
                        if (engaged) _groupRefresh[i] = GroupRefreshInterval;
                    }
                }
                targets[i] = t;

                if (t >= 0)
                {
                    soldiers.States[i] = (int)SoldierState.Fighting;
                    if (_xzDist(soldiers.Positions[i], soldiers.Positions[t]) <= reach)
                    {
                        Vector3 toT = soldiers.Positions[t] - soldiers.Positions[i];
                        if (Mathf.Abs(toT.x) > 0.0001f || Mathf.Abs(toT.z) > 0.0001f)
                            soldiers.Facings[i] = Mathf.Atan2(toT.x, toT.z);
                        if (cooldowns[i] <= 0f) _swing(i, t, aDef);
                    }
                }
                else if (soldiers.States[i] == (int)SoldierState.Fighting)
                {
                    var form = formationSystem.Formations[fid];
                    soldiers.States[i] = (int)(form.HasOrder ? SoldierState.Moving : SoldierState.Forming);
                }
            }

            // Same-tick re-acquisition for dead/routed targets.
            for (int i = 0; i < soldiers.Count; i++)
            {
                if (soldiers.States[i] != (int)SoldierState.Fighting) continue;
                int t = targets[i];
                if (t >= 0 && t < soldiers.Count && soldiers.States[t] != (int)SoldierState.Dead) continue;
                int fid = soldiers.FormationIds[i];
                if (fid < 0 || fid >= defs.Length || defs[fid] == null || defs[fid].WeaponRange <= 0f) continue;
                bool engaged = fid < _formationEngaged.Length && _formationEngaged[fid];
                int nextT = _acquire(i, defs[fid].WeaponRange, engaged);
                targets[i] = nextT;
                if (nextT >= 0 && nextT < _attackerCounts.Length) _attackerCounts[nextT]++;
                else if (nextT < 0)
                {
                    var form = formationSystem.Formations[fid];
                    soldiers.States[i] = (int)(form.HasOrder ? SoldierState.Moving : SoldierState.Forming);
                }
            }
            _updateCharges(dt);
        }

        public List<Dictionary<string, object>> DrainEvents()
        {
            var outList = events;
            events = new List<Dictionary<string, object>>();
            return outList;
        }
    }

    public struct ChargeShock { public int Fid; public int Arc; }
}
