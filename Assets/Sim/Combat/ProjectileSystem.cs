using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("AncientWarfare.Tests.EditMode")]

namespace AncientWarfare.Sim
{
    // M06 ranged combat. Pooled SoA projectiles (NO object per arrow), per-soldier
    // ammo/cooldown, front-arc acquisition, a friendly-fire corridor guard, flat homing
    // flight and impact resolution through the same DamageResolver math as M04 melee.
    public sealed class ProjectileSystem
    {
        const int Capacity = 512;
        const float HitRadius = 0.75f;
        const float HitRadiusSq = 0.5625f;
        const float FrontArcDot = 0.3f;
        const float FriendlyClear = 1f;       // sample-point radius that vetoes a loose shot
        const float SelfClear = 1.25f;
        const float SelfClearSq = 1.5625f;
        const int AimSamples = 3;
        const float MuzzleHeight = 1.2f;
        const float BodyHeight = 0.8f;
        const float TtlGrace = 0.75f;
        const float DefaultProjectileSpeed = 18f;
        const float DefaultFireCooldown = 1.5f;

        public SoldierStore soldiers;
        public FormationSystem formationSystem;
        public SpatialHashGrid spatial;
        public CombatSystem combat;
        public MoraleSystem morale;
        public UnitDefinition[] defs;
        public BattleTerrain terrain;
        public TerrainEffects servicesEffects = null;   // M11: cover_factor (nullable)
        public WeatherSystem servicesWeather = null;    // M11: missile_accuracy_mult (nullable)
        public StructureStore servicesStructures = null; // structure cover for the target (nullable)

        // ---- POOLED projectile SoA (fixed capacity; alive[] doubles as the free list) ----
        public int CapacityP;
        public Vector3[] positions;
        public Vector3[] prevPositions;
        public Vector3[] velocities;
        public int[] owners;
        public int[] targetOfShot;
        public float[] ttl;
        public byte[] alive;
        public int activeCount;
        int _freeCursor;

        // ---- Per-soldier parallel state (index = soldier id) ----
        public int[] ammo;
        public float[] cooldowns;
        public int[] targets;   // acquired ranged target (also read by Steering)

        // Deterministic counters.
        public int totalFired;
        public int totalLanded;
        public int totalHits;
        public bool EmitEvents = true;
        public List<Dictionary<string, object>> events = new List<Dictionary<string, object>>();

        SimRandom _rng = new SimRandom(6606);
        int[] _teams;
        float[] _formCx;
        float[] _formCz;
        float[] _formRad;
        int[] _formAlive;
        List<int> _corridorBuf = new List<int>();

        public void Setup(SoldierStore store, FormationSystem fs, SpatialHashGrid grid,
            UnitDefinition[] unitDefs, CombatSystem combatSys, MoraleSystem moraleSys, BattleTerrain ground)
        {
            soldiers = store;
            formationSystem = fs;
            spatial = grid;
            defs = unitDefs;
            combat = combatSys;
            morale = moraleSys;
            terrain = ground;
            _rng = new SimRandom(6606);

            int n = store.Count;
            ammo = new int[n];
            cooldowns = new float[n];
            targets = new int[n];
            for (int i = 0; i < n; i++)
            {
                int fid = soldiers.FormationIds[i];
                ammo[i] = _missileDef(fid) ? Mathf.Max(0, defs[fid].MissileAmmo) : 0;
                cooldowns[i] = 0f;
                targets[i] = -1;
            }
            totalFired = 0; totalLanded = 0; totalHits = 0; events.Clear();
            _initPool();
        }

        void _initPool()
        {
            positions = new Vector3[Capacity];
            prevPositions = new Vector3[Capacity];
            velocities = new Vector3[Capacity];
            owners = new int[Capacity];
            targetOfShot = new int[Capacity];
            ttl = new float[Capacity];
            alive = new byte[Capacity];
            for (int i = 0; i < Capacity; i++)
            {
                alive[i] = 0;
                owners[i] = -1;
                targetOfShot[i] = -1;
                velocities[i] = Vector3.zero;
            }
            activeCount = 0;
            _freeCursor = 0;
            CapacityP = Capacity;
        }

        bool _missileDef(int fid) => fid >= 0 && fid < defs.Length && defs[fid] != null
            && defs[fid].WeaponType == WeaponType.Missile;

        public int AmmoOf(int i) => i >= 0 && i < ammo.Length ? ammo[i] : 0;

        public bool HasTarget(int i) => i >= 0 && i < targets.Length && targets[i] >= 0;

        float AccuracyMult() => servicesWeather != null
            ? servicesWeather.MissileAccuracyMult() * servicesWeather.WindAccuracyMult() : 1f;

        // Fog/night also shorten the range at which archers notice a target. Clamped so a Fog
        // preset still leaves a meaningful skirmish bubble rather than firing blind at nothing.
        float VisibilityMult()
            => servicesWeather != null ? servicesWeather.PerceptionMult() : 1f;

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            int nf = formationSystem.Formations.Count;
            if (_teams == null || _teams.Length != nf)
            {
                _teams = new int[nf];
                _formCx = new float[nf];
                _formCz = new float[nf];
                _formRad = new float[nf];
                _formAlive = new int[nf];
            }
            for (int f = 0; f < nf; f++)
            {
                var form = formationSystem.Formations[f];
                _teams[f] = form.Team;
                float sx = 0f, sz = 0f;
                int aliveCnt = 0;
                int end = Mathf.Min(form.MemberStart + form.MemberCount, soldiers.Count);
                for (int s = form.MemberStart; s < end; s++)
                {
                    if (s < 0 || soldiers.States[s] == (int)SoldierState.Dead) continue;
                    sx += soldiers.Positions[s].x;
                    sz += soldiers.Positions[s].z;
                    aliveCnt++;
                }
                _formAlive[f] = aliveCnt;
                if (aliveCnt > 0)
                {
                    float cx = sx / aliveCnt, cz = sz / aliveCnt, r2 = 0f;
                    for (int s = form.MemberStart; s < end; s++)
                    {
                        if (s < 0 || soldiers.States[s] == (int)SoldierState.Dead) continue;
                        float dx = soldiers.Positions[s].x - cx;
                        float dz = soldiers.Positions[s].z - cz;
                        float d2 = dx * dx + dz * dz;
                        if (d2 > r2) r2 = d2;
                    }
                    _formCx[f] = cx;
                    _formCz[f] = cz;
                    _formRad[f] = Mathf.Sqrt(r2);
                }
            }
            _tickFire(dt);
            _tickFlight(dt);
        }

        void _tickFire(float dt)
        {
            for (int i = 0; i < soldiers.Count; i++)
            {
                int st = soldiers.States[i];
                if (st == (int)SoldierState.Dead || st == (int)SoldierState.Routing)
                {
                    targets[i] = -1; continue;
                }
                int fid = soldiers.FormationIds[i];
                if (!_missileDef(fid) || ammo[i] <= 0)
                {
                    targets[i] = -1; continue;
                }
                cooldowns[i] = Mathf.Max(0f, cooldowns[i] - dt);
                UnitDefinition def = defs[fid];
                int t = targets[i];
                if (!_validTarget(i, t))
                {
                    float reach = def.WeaponRange * VisibilityMult();
                    if (formationSystem != null && fid >= 0 && fid < formationSystem.Formations.Count
                        && formationSystem.Formations[fid].GarrisonStructureId >= 0)
                        reach *= 1.28f;
                    t = _acquire(i, reach);
                }
                targets[i] = t;
                if (t < 0) continue;
                Vector3 p = soldiers.Positions[i];
                Vector3 tp = soldiers.Positions[t];
                float dx = tp.x - p.x;
                float dz = tp.z - p.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < 0.0001f) continue;
                // Front-arc gate.
                float dot = (Mathf.Sin(soldiers.Facings[i]) * dx + Mathf.Cos(soldiers.Facings[i]) * dz) / d;
                if (dot < FrontArcDot)
                {
                    soldiers.Facings[i] = Mathf.Atan2(dx, dz);
                    continue;
                }
                if (cooldowns[i] > 0f) continue;
                if (!_shotClear(i, t)) continue;
                _loose(i, t, def);
                if (ammo[i] <= 0) targets[i] = -1;
            }
        }

        bool _validTarget(int i, int t)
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
            else if (formationSystem.IsFriendly(fid, tt)) return false;
            float reach = (fid >= 0 && fid < defs.Length && defs[fid] != null)
                ? defs[fid].WeaponRange * VisibilityMult() : 0f;
            if (formationSystem != null && fid >= 0 && fid < formationSystem.Formations.Count
                && formationSystem.Formations[fid].GarrisonStructureId >= 0)
                reach *= 1.28f; // High-ground range bonus from city walls & fort watchtowers
            float dx = soldiers.Positions[t].x - soldiers.Positions[i].x;
            float dz = soldiers.Positions[t].z - soldiers.Positions[i].z;
            return dx * dx + dz * dz <= reach * reach;
        }

        int _acquire(int i, float reach)
        {
            if (reach <= 0f) return -1;
            int fid = soldiers.FormationIds[i];
            int fidTeam = (fid >= 0 && fid < _teams.Length) ? _teams[fid] : -2;
            Vector3 p = soldiers.Positions[i];
            float fwdX = Mathf.Sin(soldiers.Facings[i]);
            float fwdZ = Mathf.Cos(soldiers.Facings[i]);
            int bestFront = -1;
            float bestFrontD = reach;
            int nearest = -1;
            float nearestD = reach;
            float reachSq = reach * reach;

            // Coarse formation-circle reject avoids scanning thousands of empty 2m spatial grid
            // cells per archer per tick (~100x faster while remaining 100% deterministic).
            var forms = formationSystem.Formations;
            int nf = forms.Count;
            for (int ef = 0; ef < nf; ef++)
            {
                if (ef == fid || _formAlive[ef] <= 0) continue;
                if (fidTeam >= 0 && _teams[ef] >= 0)
                {
                    if (_teams[ef] == fidTeam) continue;
                }
                else if (formationSystem.IsFriendly(fid, ef)) continue;

                float maxD = reach + _formRad[ef];
                float fdx = _formCx[ef] - p.x;
                float fdz = _formCz[ef] - p.z;
                if (fdx * fdx + fdz * fdz > maxD * maxD) continue;

                var eForm = forms[ef];
                int end = Mathf.Min(eForm.MemberStart + eForm.MemberCount, soldiers.Count);
                for (int j = eForm.MemberStart; j < end; j++)
                {
                    if (j == i || j < 0 || soldiers.States[j] == (int)SoldierState.Dead) continue;
                    Vector3 jp = soldiers.Positions[j];
                    float dx = jp.x - p.x;
                    float dz = jp.z - p.z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 > reachSq || d2 < 0.000001f) continue;
                    float d = Mathf.Sqrt(d2);
                    if (d < nearestD) { nearestD = d; nearest = j; }
                    float invD = 1f / d;
                    if ((fwdX * dx + fwdZ * dz) * invD >= FrontArcDot && d < bestFrontD)
                    {
                        bestFrontD = d;
                        bestFront = j;
                    }
                }
            }
            return bestFront >= 0 ? bestFront : nearest;
        }

        // Friendly-fire guard: ~3 samples along the shot line.
        bool _shotClear(int i, int t)
        {
            Vector3 a = soldiers.Positions[i];
            Vector3 b = soldiers.Positions[t];
            int fid = soldiers.FormationIds[i];
            for (int k = 0; k < AimSamples; k++)
            {
                float frac = (float)(k + 1) / (AimSamples + 1);
                Vector3 sample = new Vector3(
                    Mathf.Lerp(a.x, b.x, frac), 0f, Mathf.Lerp(a.z, b.z, frac));
                var near = spatial.QueryNeighbors(sample, FriendlyClear, _corridorBuf);
                foreach (int j in near)
                {
                    if (j == i || j == t || j < 0 || j >= soldiers.Count) continue;
                    if (soldiers.States[j] == (int)SoldierState.Dead) continue;
                    if (!formationSystem.IsFriendly(fid, soldiers.FormationIds[j])) continue;
                    Vector3 jp = soldiers.Positions[j];
                    float sx = jp.x - a.x;
                    float sz = jp.z - a.z;
                    if (sx * sx + sz * sz <= SelfClearSq) continue;
                    float dx = jp.x - sample.x;
                    float dz = jp.z - sample.z;
                    if (dx * dx + dz * dz <= FriendlyClear * FriendlyClear) return false;
                }
            }
            return true;
        }

        void _loose(int i, int t, UnitDefinition def)
        {
            int s = _alloc();
            if (s < 0) return;
            Vector3 from = soldiers.Positions[i] + new Vector3(0f, MuzzleHeight, 0f);
            Vector3 to = soldiers.Positions[t] + new Vector3(0f, BodyHeight, 0f);
            Vector3 dir = to - from;
            float speed = _projectileSpeed(def);
            float len = dir.magnitude;
            if (len < 0.0001f) { dir = new Vector3(0.001f, 0f, 0f); len = 0.001f; }
            positions[s] = from;
            prevPositions[s] = from;
            velocities[s] = dir / len * speed;
            owners[s] = i;
            targetOfShot[s] = t;
            ttl[s] = len / speed + TtlGrace;
            alive[s] = 1;
            activeCount++;
            ammo[i]--;
            cooldowns[i] = _fireCooldown(def);
            totalFired++;
            if (EmitEvents) events.Add(new Dictionary<string, object> { ["type"] = "projectile_fired", ["from"] = i, ["to"] = t });
        }

        float _projectileSpeed(UnitDefinition def) =>
            def.ProjectileSpeed > 0f ? def.ProjectileSpeed : DefaultProjectileSpeed;

        float _fireCooldown(UnitDefinition def) =>
            def.FireCooldown > 0f ? def.FireCooldown : DefaultFireCooldown;

        int _alloc()
        {
            for (int k = 0; k < Capacity; k++)
            {
                int s = (_freeCursor + k) % Capacity;
                if (alive[s] == 0)
                {
                    _freeCursor = (s + 1) % Capacity;
                    return s;
                }
            }
            return -1;
        }

        void _retire(int s)
        {
            alive[s] = 0;
            velocities[s] = Vector3.zero;
            owners[s] = -1;
            targetOfShot[s] = -1;
            activeCount = Mathf.Max(0, activeCount - 1);
        }

        void _tickFlight(float dt)
        {
            float half = terrain != null ? terrain.HalfExtent : 30f;
            for (int s = 0; s < Capacity; s++)
            {
                if (alive[s] == 0) continue;
                prevPositions[s] = positions[s];
                ttl[s] -= dt;
                float speed = velocities[s].magnitude;
                if (speed <= 0.0001f) speed = DefaultProjectileSpeed;
                int t = targetOfShot[s];
                if (t >= 0 && t < soldiers.Count && soldiers.States[t] != (int)SoldierState.Dead)
                {
                    Vector3 dest = soldiers.Positions[t] + new Vector3(0f, BodyHeight, 0f);
                    Vector3 dir = dest - positions[s];
                    float len = dir.magnitude;
                    if (len > 0.0001f) velocities[s] = dir / len * speed;
                }
                Vector3 step = velocities[s];
                if (servicesWeather != null) step += servicesWeather.WindVector() * 0.12f;
                Vector3 np = positions[s] + step * dt;
                positions[s] = np;
                if (ttl[s] <= 0f || Mathf.Abs(np.x) > half || Mathf.Abs(np.z) > half)
                {
                    _retire(s); continue;
                }
                if (t >= 0 && t < soldiers.Count && soldiers.States[t] != (int)SoldierState.Dead)
                {
                    Vector3 tp = soldiers.Positions[t];
                    float dx = np.x - tp.x;
                    float dz = np.z - tp.z;
                    if (dx * dx + dz * dz <= HitRadiusSq)
                    {
                        totalLanded++;
                        _impact(s, t);
                        _retire(s);
                    }
                }
            }
        }

        void _impact(int s, int t)
        {
            int owner = owners[s];
            int ofid = (owner >= 0 && owner < soldiers.Count) ? soldiers.FormationIds[owner] : -1;
            int tfid = soldiers.FormationIds[t];
            if (!_missileDef(ofid) || tfid < 0 || tfid >= defs.Length || defs[tfid] == null)
                return;
            UnitDefinition aDef = defs[ofid];
            UnitDefinition dDef = defs[tfid];
            Vector3 fromPos = positions[s];
            int arc = DamageResolver.ArcIndex(soldiers.Positions[t], soldiers.Facings[t], fromPos);
            // v1.9: heavy shot disturbs morale on landing, independently of the hit/block rolls.
            // Placed before them so no RNG draw order changes and a near miss still shakes the
            // target line; the struck soldier skips the area pulse because it already receives
            // the existing per-projectile morale shock.
            if (aDef.ShockRadius > 0f && aDef.ShockStrength > 0f && morale != null)
            {
                int shooterTeam = ofid >= 0 && ofid < _teams.Length ? _teams[ofid] : -1;
                morale.ApplyAreaShock(fromPos, shooterTeam, aDef.ShockRadius, aDef.ShockStrength, t);
            }
            var form = formationSystem.Formations[ofid];
            var targetForm = formationSystem.Formations[tfid];
            float cohesion = form.Cohesion;
            float hc = Mathf.Clamp(DamageResolver.HitChance(aDef, dDef, cohesion)
                * AccuracyMult() * FormationTactics.MissileHitMult(targetForm.Layout), 0f, 1f);
            if (_rng.NextFloat() >= hc)
            {
                if (EmitEvents) events.Add(new Dictionary<string, object> { ["type"] = "projectile_miss", ["to"] = t });
                return;
            }
            float blockChance = Mathf.Clamp(DamageResolver.BlockChance(dDef, arc)
                * FormationTactics.BlockChanceMult(targetForm.Layout, arc), 0f, 0.95f);
            if (_rng.NextFloat() < blockChance)
            {
                if (EmitEvents) events.Add(new Dictionary<string, object> { ["type"] = "projectile_block", ["to"] = t, ["arc"] = arc });
                return;
            }
            float dmg = DamageResolver.DamageFor(aDef, dDef, arc)
                * FormationTactics.MissileDamageMult(targetForm.Layout);
            if (servicesEffects != null)
            {
                dmg *= servicesEffects.CoverFactor(new Vector2(soldiers.Positions[t].x, soldiers.Positions[t].z));
            }
            // Structure cover (walls/ruins/towers/trees): a target inside or behind cover takes
            // reduced missile damage. Damage-only, after the hit/block rolls — the projectile
            // RNG stream and its call order are unchanged.
            if (servicesStructures != null)
            {
                dmg *= servicesStructures.CoverFactorAt(new Vector2(soldiers.Positions[t].x, soldiers.Positions[t].z));
            }
            // Battering ram wet-hide penthouse protects the pushing crew from arrow volleys.
            if (targetForm.RamId >= 0)
            {
                dmg *= SiegeSystem.RamPenthouseCoverMult;
            }
            totalHits++;
            if (EmitEvents) events.Add(new Dictionary<string, object>
            {
                ["type"] = "projectile_landed", ["from"] = owner, ["to"] = t, ["damage"] = dmg, ["arc"] = arc, ["pos"] = fromPos
            });
            if (morale != null) morale.OnProjectileImpact(t);
            // Standing under fire disorders the struck formation (decays in
            // FormationSystem). No RNG: pure bookkeeping on the landed hit.
            int hitFid = soldiers.FormationIds[t];
            if (formationSystem != null && hitFid >= 0 && hitFid < formationSystem.Formations.Count)
            {
                var hf = formationSystem.Formations[hitFid];
                hf.MissileDisorder = Mathf.Min(1f, hf.MissileDisorder + 0.06f);
                hf.MissileDisorderAge = 0f;
            }
            combat.DamageSoldier(t, dmg, fromPos, ofid);
        }

        public List<Dictionary<string, object>> DrainEvents()
        {
            var outList = events;
            events = new List<Dictionary<string, object>>();
            return outList;
        }
    }
}
