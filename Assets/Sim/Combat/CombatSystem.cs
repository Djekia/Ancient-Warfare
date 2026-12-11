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
        public WeatherSystem servicesWeather = null; // fog/night shortens target acquisition

        public float[] cooldowns;
        public int[] targets;
        public int[] casualties;
        public bool EmitEvents = true;
        public List<Dictionary<string, object>> events = new List<Dictionary<string, object>>();

        // --- M07 charge state (SoA parallel arrays, indexed by soldier id) -------------------
        // A cavalry/lance soldier gets ONE charge per commitment: charge_ready flips to 0 on a
        // landed charged impact and re-arms after disengaging (~2 s with no target) or moving
        // beyond CHARGE_REARM_DIST from where the charge was spent.
        public byte[] chargeReady;
        public float[] chargeDisengageTimer;
        public Vector3[] chargeRefPos;
        // Charge re-arm bookkeeping: horizontal travel accumulated since the charge was spent,
        // sampled from the last position so slopes do not count as distance.
        public Vector3[] chargeLastPos;
        public float[] chargeTravel;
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
        bool[] _engagedLatchPrev = System.Array.Empty<bool>();
        int _capacitySoldiers = -1;
        int _capacityFormations = -1;
        int _listCapacity = -1;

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
        const float DefensiveEngageRadius = 9f;
        public const float MissileFallbackReach = 1.2f;
        public ProjectileSystem Projectiles;
        private bool[] _hasRangedAmmo;

        // --- M07 charge tuning ---------------------------------------------------------------
        const float ChargeMinSpeedFraction = 0.70f; // must be moving >= 70% of unit speed
        const float ChargeFacingDot = 0.80f;        // velocity must align with facing
        const float ChargeDamageScale = 2.5f;       // damage x (1 + charge_strength*scale/100)
        const float ChargeRearmTime = 2.0f;         // seconds disengaged before a new charge
        const float ChargeRearmDist = 6.0f;         // or this much horizontal travel after the charge
        const float ChargeDisengageRadius = 10f;   // no living enemy inside this radius = disengaged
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
            servicesWeather = null;
            int n = store.Count;
            cooldowns = new float[n];
            targets = new int[n];
            _attackerCounts = new int[n];
            _soldierOrder = new int[n];
            chargeReady = new byte[n];
            chargeDisengageTimer = new float[n];
            chargeRefPos = new Vector3[n];
            chargeLastPos = new Vector3[n];
            chargeTravel = new float[n];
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
                chargeLastPos[i] = store.Positions[i];
                chargeTravel[i] = 0f;
                knockbackImpulse[i] = Vector3.zero;
                knockbackControl[i] = 0f;
                _groupRefresh[i] = 0f;
            }
            int nf = fs.Formations.Count;
            casualties = new int[nf];
            _formationEngaged = new bool[nf];
            _engagedLatch = new bool[nf];
            _formationRouting = new bool[nf];
            _hasRangedAmmo = new bool[nf];
            for (int f = 0; f < nf; f++)
            {
                casualties[f] = 0;
                _formationEngaged[f] = false;
                _engagedLatch[f] = false;
                _formationRouting[f] = false;
            }
            _teams = new int[nf];
            _capacitySoldiers = n;
            _capacityFormations = nf;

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
                _listCapacity = n;
            }
        }

        /// <summary>
        /// Keep every per-soldier / per-formation buffer in sync with the store. Setup sizes
        /// them once, but reinforcements, restarts and roster edits change the live counts;
        /// without this the tick loop indexes past the end of arrays that Tick used to resize
        /// opportunistically (and silently drops state in the ones it did not).
        /// </summary>
        void EnsureCapacity()
        {
            int n = soldiers.Count;
            int nf = formationSystem != null ? formationSystem.Formations.Count : 0;

            if (_capacitySoldiers != n || cooldowns == null)
            {
                int old = Mathf.Max(0, _capacitySoldiers);
                System.Array.Resize(ref cooldowns, n);
                System.Array.Resize(ref targets, n);
                System.Array.Resize(ref _attackerCounts, n);
                System.Array.Resize(ref _soldierOrder, n);
                System.Array.Resize(ref chargeReady, n);
                System.Array.Resize(ref chargeDisengageTimer, n);
                System.Array.Resize(ref chargeRefPos, n);
                System.Array.Resize(ref chargeLastPos, n);
                System.Array.Resize(ref chargeTravel, n);
                System.Array.Resize(ref knockbackImpulse, n);
                System.Array.Resize(ref knockbackControl, n);
                System.Array.Resize(ref _groupRefresh, n);
                for (int i = old; i < n; i++)
                {
                    cooldowns[i] = 0f;
                    targets[i] = -1;
                    _attackerCounts[i] = 0;
                    _soldierOrder[i] = i;
                    chargeReady[i] = 1;
                    chargeDisengageTimer[i] = 0f;
                    chargeRefPos[i] = soldiers.Positions[i];
                    chargeLastPos[i] = soldiers.Positions[i];
                    chargeTravel[i] = 0f;
                    knockbackImpulse[i] = Vector3.zero;
                    knockbackControl[i] = 0f;
                    _groupRefresh[i] = 0f;
                }
                _capacitySoldiers = n;
                _listCapacity = -1; // group-list arrays are per-team and sized to soldiers.Count
            }

            if (_capacityFormations != nf || _teams == null)
            {
                System.Array.Resize(ref casualties, nf);
                System.Array.Resize(ref _formationEngaged, nf);
                System.Array.Resize(ref _engagedLatch, nf);
                System.Array.Resize(ref _engagedLatchPrev, nf);
                System.Array.Resize(ref _formationRouting, nf);
                System.Array.Resize(ref _hasRangedAmmo, nf);
                System.Array.Resize(ref _teams, nf);
                _capacityFormations = nf;
            }
        }

        // --- helpers -----------------------------------------------------------------------

        // A missile formation draws sidearms once its last living shooter runs out.
        bool _isMissileFid(int fid) => fid >= 0 && fid < defs.Length && defs[fid] != null
            && defs[fid].WeaponType == WeaponType.Missile
            && (Projectiles == null || (fid < _hasRangedAmmo.Length && _hasRangedAmmo[fid]));

        private float GroupRadiusSq(int fid)
        {
            var form = formationSystem.Formations[fid];
            float radius = form.AttackTargetId >= 0 ? GroupEngageRadius : form.HasOrder ? 0f : DefensiveEngageRadius;
            radius *= VisibilityMult();
            return radius * radius;
        }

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

        // Weather is a real perception modifier: fog, rain and night shorten the radius at which
        // a soldier notices and commits to a target. Clamped so even Fog 0.45 leaves a usable
        // melee bubble instead of making formations blind at arm's length.
        float VisibilityMult()
            => servicesWeather != null ? servicesWeather.PerceptionMult() : 1f;

        private int[] _contactCounts = System.Array.Empty<int>();
        private bool[] _baseEngaged = System.Array.Empty<bool>();

        void _updateEngagedFormations()
        {
            int nf = formationSystem.Formations.Count;
            if (_formationEngaged.Length != nf) _formationEngaged = new bool[nf];
            if (_engagedLatch.Length != nf) System.Array.Resize(ref _engagedLatch, nf);
            if (_engagedLatchPrev.Length != nf) System.Array.Resize(ref _engagedLatchPrev, nf);
            if (_formationRouting.Length != nf) _formationRouting = new bool[nf];
            for (int f = 0; f < nf; f++) _engagedLatchPrev[f] = _engagedLatch[f];
            for (int f = 0; f < nf; f++)
            {
                // The latch must survive a tick where contact briefly drops: clearing it
                // here made melee lines oscillate between Fighting and Moving every frame.
                _engagedLatch[f] = _engagedLatchPrev[f];
                _formationEngaged[f] = _engagedLatchPrev[f];
                _formationRouting[f] = _computeIsFormationRouting(f);
            }
            if (_attackerCounts.Length != soldiers.Count) _attackerCounts = new int[soldiers.Count];
            for (int i = 0; i < soldiers.Count; i++) _attackerCounts[i] = 0;

            // 1) Direct melee contact wakes both formations when at least one was ordered to
            //    move/attack, already engaged, or has >= 3 soldiers in direct melee contact.
            //    Only applies when BOTH formations are hostile to each other.
            if (_contactCounts.Length != nf) _contactCounts = new int[nf];
            System.Array.Clear(_contactCounts, 0, nf);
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
                        _contactCounts[fid]++;
                        bool otherActive = (fOther.AttackTargetId >= 0 || _engagedLatch[jfid])
                            && !_isFormationRouting(jfid);
                        if ((selfActive && _contactCounts[fid] >= 1)
                            || (otherActive && _contactCounts[fid] >= 1)
                            || _contactCounts[fid] >= 3)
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
                        if (_xzDist(form.Anchor, enemyCenter) <= AttackEngageRadius * VisibilityMult())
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
            if (_baseEngaged.Length != nf) _baseEngaged = new bool[nf];
            System.Array.Copy(_formationEngaged, _baseEngaged, nf);
            foreach (var form in formationSystem.Formations)
            {
                if (_formationEngaged[form.Id] || _isFormationRouting(form.Id)) continue;
                if (form.Id < 0 || form.Id >= defs.Length || defs[form.Id] == null
                    || defs[form.Id].WeaponRange <= 0f) continue;
                if (_isMissileFid(form.Id)) continue;
                for (int allyId = 0; allyId < nf; allyId++)
                {
                    if (allyId == form.Id || !_baseEngaged[allyId] || !_isFriendly(form.Id, allyId))
                        continue;
                    var allyAnchor = formationSystem.Formations[allyId].Anchor;
                    if (_xzDist(form.Anchor, allyAnchor) <= GroupSupportRadius * VisibilityMult())
                    {
                        if (form.HasOrder && form.AttackTargetId < 0) continue;
                        _engagedLatch[form.Id] = true;
                        _formationEngaged[form.Id] = true;
                        break;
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
            if (i < chargeLastPos.Length)
            {
                chargeLastPos[i] = soldiers.Positions[i];
                chargeTravel[i] = 0f;
            }
        }

        // A stationary spear formation in a close drill, struck from the front,
        // has its points levelled: the charge breaks on the hedge.
        public const float BraceChargeMult = 0.3f;
        public const float BraceKnockbackMult = 0.25f;
        public const float BraceShockMult = 0.35f;

        bool _isBraced(int tFid, UnitDefinition dDef, int arc)
        {
            if (arc != 0 || dDef == null || dDef.WeaponType != WeaponType.Spear) return false;
            if (tFid < 0 || tFid >= formationSystem.Formations.Count) return false;
            var f = formationSystem.Formations[tFid];
            if (f.Layout != Layout.Line && f.Layout != Layout.Phalanx && f.Layout != Layout.Square)
                return false;
            return f.Velocity.sqrMagnitude < 0.25f; // standing firm (under 0.5 m/s)
        }

        void _applyChargeImpact(int i, int t, int arc, bool braced = false)
        {
            if (t < 0 || t >= soldiers.Count) return;
            Vector3 away = soldiers.Positions[t] - soldiers.Positions[i];
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f)
                away = new Vector3(Mathf.Sin(soldiers.Facings[i]), 0f, Mathf.Cos(soldiers.Facings[i]));
            away = away.normalized;
            float kbMult = KnockbackArcMult(arc) * (braced ? BraceKnockbackMult : 1f);
            knockbackImpulse[t] += away * KnockbackBase * kbMult;
            knockbackControl[t] = Mathf.Max(knockbackControl[t], KnockbackControlTime);
            int tFid = soldiers.FormationIds[t];
            int aFid = soldiers.FormationIds[i];
            UnitDefinition aDef = aFid >= 0 && aFid < defs.Length ? defs[aFid] : null;
            chargeShocks.Add(new ChargeShock
            {
                Fid = tFid,
                Arc = arc,
                // v1.9: chariots and other shock troops radiate panic around the struck soldier.
                Pos = soldiers.Positions[t],
                Team = aFid >= 0 && aFid < _teams.Length ? _teams[aFid] : -1,
                Radius = aDef != null ? aDef.ShockRadius : 0f,
                Amount = (aDef != null ? aDef.ShockStrength : 0f) * (braced ? BraceShockMult : 1f),
            });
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

                Vector3 p = soldiers.Positions[i];
                if (i < chargeLastPos.Length && i < chargeTravel.Length)
                {
                    float dx = p.x - chargeLastPos[i].x;
                    float dz = p.z - chargeLastPos[i].z;
                    chargeTravel[i] += Mathf.Sqrt(dx * dx + dz * dz);
                    chargeLastPos[i] = p;
                }

                // A sticky group target can stay alive 35 m away, so "has a target" no longer
                // means "still in the charge". Disengagement is an actual absence of nearby
                // living enemies; travel is accumulated, not measured from the impact point.
                bool enemyNear = false;
                if (spatial != null)
                {
                    _neighborBuf.Clear();
                    var neighbors = spatial.QueryNeighbors(p, ChargeDisengageRadius, _neighborBuf);
                    int fid = soldiers.FormationIds[i];
                    int fidTeam = (fid >= 0 && fid < _teams.Length) ? _teams[fid] : -2;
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
                        enemyNear = true;
                        break;
                    }
                }
                chargeDisengageTimer[i] = enemyNear ? 0f : chargeDisengageTimer[i] + dt;

                if (chargeDisengageTimer[i] >= ChargeRearmTime
                    || (i < chargeTravel.Length && chargeTravel[i] >= ChargeRearmDist))
                {
                    chargeReady[i] = 1;
                    chargeDisengageTimer[i] = 0f;
                    if (i < chargeTravel.Length) chargeTravel[i] = 0f;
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
            if (_listIdx == null || _listIdx.Length != nt || _listX == null
                || _listX.Length != nt || _listCapacity != soldiers.Count)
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
                _listCapacity = soldiers.Count;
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
            return dx * dx + dz * dz <= GroupRadiusSq(fid);
        }

        int _acquire(int i, float reach, bool engaged = false)
        {
            reach *= VisibilityMult();
            int fid = soldiers.FormationIds[i];
            int orderedEnemy = formationSystem.Formations[fid].AttackTargetId;
            int fidTeam = (fid >= 0 && fid < _teams.Length) ? _teams[fid] : -2;
            Vector3 pos = soldiers.Positions[i];
            float fwdX = Mathf.Sin(soldiers.Facings[i]);
            float fwdZ = Mathf.Cos(soldiers.Facings[i]);

            int bestInReach = -1;
            float bestScore = 1e20f;
            int nearestInReach = -1;
            float nearestReachScore = float.PositiveInfinity;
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
                float focus = orderedEnemy >= 0 && jfid == orderedEnemy ? 0.3f : 0f;
                float reachScore = d - focus;
                if (reachScore < nearestReachScore)
                {
                    nearestReachScore = reachScore;
                    nearestInReach = j;
                }
                float invD = 1f / d;
                float dot = (fwdX * dx + fwdZ * dz) * invD;
                if (dot >= FrontArcDot)
                {
                    float routingSC = soldiers.States[j] == (int)SoldierState.Routing ? 3f : 0f;
                    float sc = reachScore + (float)_attackerCounts[j] * 0.4f + routingSC;
                    if (sc < bestScore)
                    {
                        bestScore = sc;
                        bestInReach = j;
                    }
                }
            }
            if (bestInReach >= 0) return bestInReach;
            if (nearestInReach >= 0) return nearestInReach;

            float groupRadiusSq = GroupRadiusSq(fid);
            if (!engaged || groupRadiusSq <= 0f) return -1;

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
                        if (d2 > groupRadiusSq) continue;
                        float d = Mathf.Sqrt(d2);
                        float invD = d > 0.0001f ? 1f / d : 0f;
                        float dot = (fwdX * dx + fwdZ * dz) * invD;
                        float arcBonus = (d > 0.0001f && dot >= FrontArcDot) ? 0.35f : 0f;
                        float crowdPenalty = (float)accs[j] * 2.2f;
                        float routingPenalty = routs[j] != 0 ? 6f : 0f;
                        float jitter = (float)((i * 17 + j * 31) % 11) - 5f;
                        jitter *= 0.05f;
                        float focus = orderedEnemy >= 0 && soldiers.FormationIds[j] == orderedEnemy ? 1.5f : 0f;
                        float score = d + crowdPenalty + routingPenalty - arcBonus + jitter - focus;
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
                    if (d2 > groupRadiusSq) continue;
                    float d = Mathf.Sqrt(d2);
                    float invD = d > 0.0001f ? 1f / d : 0f;
                    float dot = (fwdX * dx + fwdZ * dz) * invD;
                    float arcBonus = (d > 0.0001f && dot >= FrontArcDot) ? 0.35f : 0f;
                    float crowdPenalty = (float)_attackerCounts[j] * 2.2f;
                    float routingPenalty = soldiers.States[j] == (int)SoldierState.Routing ? 6f : 0f;
                    float jitter = (float)((i * 17 + j * 31) % 11) - 5f;
                    jitter *= 0.05f;
                    float focus = orderedEnemy >= 0 && soldiers.FormationIds[j] == orderedEnemy ? 1.5f : 0f;
                    float score = d + crowdPenalty + routingPenalty - arcBonus + jitter - focus;
                    if (score < bestScoreGroup)
                    {
                        bestScoreGroup = score;
                        bestGroup = j;
                    }
                }
            }
            return bestGroup;
        }

        void _swing(int i, int t, UnitDefinition aDef)
        {
            int tFid = soldiers.FormationIds[t];
            if (tFid < 0 || tFid >= defs.Length) return;
            UnitDefinition dDef = defs[tFid];
            int aFid = soldiers.FormationIds[i];
            // Cohesion under missile fire: a disordered formation swings worse.
            float cohesion = (aFid >= 0 && aFid < formationSystem.Formations.Count)
                ? formationSystem.Formations[aFid].Cohesion
                    * (1f - 0.5f * formationSystem.Formations[aFid].MissileDisorder)
                : 1f;
            Layout aLayout = aFid >= 0 && aFid < formationSystem.Formations.Count
                ? formationSystem.Formations[aFid].Layout : Layout.Line;
            Layout dLayout = tFid >= 0 && tFid < formationSystem.Formations.Count
                ? formationSystem.Formations[tFid].Layout : Layout.Line;
            bool hit, blocked; float damage; int arc;
            DamageResolver.Resolve(aDef, dDef, soldiers.Positions[i], soldiers.Positions[t],
                soldiers.Facings[t], cohesion, aLayout, dLayout,
                ref _rng, out hit, out blocked, out damage, out arc);
            cooldowns[i] = _cooldown(aDef);
            if (EmitEvents) events.Add(new Dictionary<string, object> { ["type"] = "swing", ["from"] = i, ["to"] = t, ["arc"] = arc });
            if (hit && !blocked)
            {
                bool charged = false;
                if (_chargeAvailable(i, aDef))
                {
                    charged = true;
                    float mult = ChargeDamageMultiplier(aDef)
                        * FormationTactics.ChargeDamageTakenMult(dLayout, arc);
                    bool braced = _isBraced(tFid, dDef, arc);
                    if (braced) mult *= BraceChargeMult;
                    // Churned ground eats a charge: horses and men lose their footing.
                    if (servicesWeather != null) mult *= servicesWeather.MudChargeMult();
                    damage *= mult;
                    _spendCharge(i);
                    _applyChargeImpact(i, t, arc, braced);
                    if (EmitEvents) events.Add(new Dictionary<string, object>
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
                // Exhausted attackers swing weaker. Applied after the hit/block rolls so the
                // combat RNG stream and its call order are unchanged.
                damage *= FatigueSystem.MeleeDamageMult(soldiers.Fatigue[i]);
                int aRank = (aFid >= 0 && aFid < formationSystem.Formations.Count)
                    ? formationSystem.Formations[aFid].Rank : 0;
                damage *= Veterancy.DamageMult(aRank);
                soldiers.Hp[t] -= damage;
                bool killed = soldiers.Hp[t] <= 0f;
                if (aFid >= 0 && aFid < formationSystem.Formations.Count)
                {
                    int victimRank = (tFid >= 0 && tFid < formationSystem.Formations.Count)
                        ? formationSystem.Formations[tFid].Rank : 0;
                    Veterancy.Record(formationSystem.Formations[aFid], damage, killed, victimRank);
                }
                if (EmitEvents) events.Add(new Dictionary<string, object>
                {
                    ["type"] = "impact", ["from"] = i, ["to"] = t, ["damage"] = damage, ["charge"] = charged
                });
                if (killed) _kill(t);
            }
            else if (blocked)
            {
                if (EmitEvents) events.Add(new Dictionary<string, object> { ["type"] = "block", ["from"] = i, ["to"] = t });
            }
        }

        /// <summary>The ONE public damage entry point for in-flight projectiles. Tombstone path.</summary>
        public void DamageSoldier(int target, float amount, Vector3 fromPos, int sourceFid = -1)
        {
            if (target < 0 || target >= soldiers.Count) return;
            if (soldiers.States[target] == (int)SoldierState.Dead) return;
            if (EmitEvents) events.Add(new Dictionary<string, object>
            {
                ["type"] = "projectile_impact", ["to"] = target, ["damage"] = amount, ["pos"] = fromPos
            });
            soldiers.Hp[target] -= amount;
            bool killed = soldiers.Hp[target] <= 0f;
            if (sourceFid >= 0 && sourceFid < formationSystem.Formations.Count)
            {
                int victimFid = soldiers.FormationIds[target];
                int victimRank = (victimFid >= 0 && victimFid < formationSystem.Formations.Count)
                    ? formationSystem.Formations[victimFid].Rank : 0;
                Veterancy.Record(formationSystem.Formations[sourceFid], amount, killed, victimRank);
            }
            if (killed) _kill(target);
        }

        void _kill(int t)
        {
            soldiers.States[t] = (int)SoldierState.Dead;
            soldiers.Hp[t] = 0f;
            soldiers.Velocities[t] = Vector3.zero;
            targets[t] = -1;
            int fid = soldiers.FormationIds[t];
            if (fid >= 0 && fid < casualties.Length) casualties[fid]++;
            if (EmitEvents) events.Add(new Dictionary<string, object> { ["type"] = "death", ["id"] = t, ["pos"] = soldiers.Positions[t] });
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
            EnsureCapacity();
            int nf = formationSystem.Formations.Count;
            if (_teams.Length != nf) _teams = new int[nf];
            for (int f = 0; f < nf; f++)
            {
                var form = formationSystem.Formations[f];
                _teams[f] = form.Team;
                _hasRangedAmmo[f] = false;
                if (Projectiles == null || f >= defs.Length || defs[f] == null || defs[f].WeaponType != WeaponType.Missile)
                    continue;
                for (int i = form.MemberStart; i < form.MemberStart + form.MemberCount; i++)
                {
                    if (soldiers.States[i] == (int)SoldierState.Dead || Projectiles.AmmoOf(i) <= 0) continue;
                    _hasRangedAmmo[f] = true;
                    break;
                }
            }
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
                float reach = aDef.WeaponType == WeaponType.Missile ? MissileFallbackReach : aDef.WeaponRange;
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
                            soldiers.Facings[i] = FormationSystem.RotateToward(soldiers.Facings[i],
                                Mathf.Atan2(toT.x, toT.z), Steering.TurnRate * dt);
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
                if (_isMissileFid(fid)) continue;
                float reach = defs[fid].WeaponType == WeaponType.Missile ? MissileFallbackReach : defs[fid].WeaponRange;
                int nextT = _acquire(i, reach, engaged);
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

    public struct ChargeShock
    {
        public int Fid;
        public int Arc;
        public Vector3 Pos;
        public int Team;
        public float Radius;
        public float Amount;
    }
}
