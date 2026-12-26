using System.Collections.Generic;
using UnityEngine;

namespace AncientWarfare.Sim
{
    // Moves formation anchors, computes world slots + cohesion. Soldiers steer to slots.
    // Ported from formation_system.gd.
    public class FormationSystem
    {
        public List<FormationData> Formations = new List<FormationData>();
        public Vector3[] WorldSlots;
        public SoldierStore Soldiers;
        public BattleTerrain Terrain;
        public TerrainEffects ServicesEffects = null; /// M11: surface speed hook for the anchor (nullable)
        public NavQuery NavQuery = null; /// optional: anchor pathfinding (retried if empty)

        public const float CohesionTolerance = 2f;
        public const float ArriveDist = 0.25f;
        public const float NavRetryInterval = 0.75f;
        // A tracked attack target moves; rebuild the path when its end no longer lands near the
        // current order target.
        public const float PathRefreshDist = 3f;
        // Anchor stall timeout before a plain move order is dropped.
        public const float StallTimeout = 1.5f;
        private const float MarchAcceleration = 8f;
        private const float WheelRate = 2.4f;

        public void Setup(SoldierStore store, BattleTerrain ground)
        {
            Soldiers = store;
            Terrain = ground;
            WorldSlots = new Vector3[store.Count];
            SnapshotPrevious();
        }

        /// Capture pre-tick anchor/yaw for presentation interpolation.
        public void SnapshotPrevious()
        {
            for (int f = 0; f < Formations.Count; f++)
            {
                Formations[f].PrevAnchor = Formations[f].Anchor;
                Formations[f].PrevYaw = Formations[f].Yaw;
            }
        }

        /// True when two formations belong to the same side (same id, same explicit team >= 0,
        /// or same non-white color).
        public bool IsFriendly(int aFid, int bFid)
        {
            if (aFid == bFid) return true;
            if (aFid < 0 || bFid < 0 || aFid >= Formations.Count || bFid >= Formations.Count)
                return false;
            var fa = Formations[aFid];
            var fb = Formations[bFid];
            if (fa.Team >= 0 && fb.Team >= 0)
                return fa.Team == fb.Team;
            if (fa.Color != Color.white && fb.Color != Color.white)
                return ColorApprox(fa.Color, fb.Color);
            return false;
        }

        private static bool ColorApprox(Color a, Color b)
        {
            const float eps = 0.0001f;
            return Mathf.Abs(a.r - b.r) < eps && Mathf.Abs(a.g - b.g) < eps
                && Mathf.Abs(a.b - b.b) < eps && Mathf.Abs(a.a - b.a) < eps;
        }

        private void LiveCentroidAndCounts(FormationData f, out int alive, out int fighting, out Vector3 center)
            => LiveCentroidAndCounts(f, out alive, out fighting, out center, out _);

        private void LiveCentroidAndCounts(FormationData f, out int alive, out int fighting,
            out Vector3 center, out float avgFatigue)
        {
            float sumX = 0f;
            float sumZ = 0f;
            float sumFatigue = 0f;
            alive = 0;
            fighting = 0;
            for (int s = 0; s < f.MemberCount; s++)
            {
                int idx = f.MemberStart + s;
                if (idx < 0 || idx >= Soldiers.Count)
                    continue;
                if (Soldiers.States[idx] == (int)SoldierState.Dead)
                    continue;
                sumX += Soldiers.Positions[idx].x;
                sumZ += Soldiers.Positions[idx].z;
                sumFatigue += Soldiers.Fatigue[idx];
                alive++;
                if (Soldiers.States[idx] == (int)SoldierState.Fighting)
                    fighting++;
            }
            center = alive > 0 ? new Vector3(sumX / alive, 0f, sumZ / alive) : f.Anchor;
            avgFatigue = alive > 0 ? sumFatigue / alive : FatigueSystem.FatigueMax;
        }

        /// Blend the anchor toward the living soldiers' centroid. Used for holding missile
        /// formations.
        public void SyncAnchorToLive(int fid, float dt)
        {
            if (fid < 0 || fid >= Formations.Count || dt <= 0f)
                return;
            var f = Formations[fid];
            LiveCentroidAndCounts(f, out int alive, out _, out var liveCenter);
            if (alive == 0)
                return;
            var blend = Mathf.Clamp01(dt * 5f);
            var nx = Mathf.Lerp(f.Anchor.x, liveCenter.x, blend);
            var nz = Mathf.Lerp(f.Anchor.z, liveCenter.z, blend);
            var cxz = Terrain.ClampToBounds(new Vector2(nx, nz));
            if (Terrain.IsPassable(cxz))
            {
                f.Anchor.x = cxz.x;
                f.Anchor.z = cxz.y;
            }
        }

        public void Tick(float dt)
        {
            for (int f = 0; f < Formations.Count; f++)
            {
                var formRef = Formations[f];
                if (dt > 0f && formRef.NavRetryTimer > 0f)
                    formRef.NavRetryTimer = Mathf.Max(0f, formRef.NavRetryTimer - dt);

                // Wall/tower-mounted garrisons and active ram crews are positioned directly by
                // SiegeSystem. Skipping anchor marching & SqueezeLateral/NearestPassable here
                // eliminates the 20 Hz blocked-cell search storm on 100+ garrisoned soldiers.
                if (formRef.GarrisonStructureId >= 0 || formRef.RamId >= 0)
                {
                    formRef.Cohesion = 1f;
                    if (formRef.MissileDisorder > 0f)
                    {
                        formRef.MissileDisorderAge += dt;
                        if (formRef.MissileDisorderAge > 4f)
                            formRef.MissileDisorder = Mathf.Max(0f, formRef.MissileDisorder - 0.08f * dt);
                    }
                    continue;
                }

                var oldAnchor = formRef.Anchor;
                LiveCentroidAndCounts(Formations[f], out var aliveCnt, out var fightingCnt,
                    out var liveCenter, out var avgFatigue);

                // Update persistent attack order target to track living enemy formation.
                if (Formations[f].AttackTargetId >= 0)
                {
                    if (Formations[f].AttackTargetId >= Formations.Count ||
                        IsFriendly(f, Formations[f].AttackTargetId))
                    {
                        Formations[f].AttackTargetId = -1;
                    }
                    else
                    {
                        var targetForm = Formations[Formations[f].AttackTargetId];
                        LiveCentroidAndCounts(targetForm, out var enemyAlive, out _, out var enemyLiveCenter);
                        if (enemyAlive == 0)
                        {
                            Formations[f].AttackTargetId = -1;
                            Formations[f].HasOrder = false;
                        }
                        else if (dt > 0f && !Formations[f].HoldFormation)
                        {
                            var ec = enemyLiveCenter;
                            var exz = Terrain.ClampToBounds(new Vector2(ec.x, ec.z));
                            Formations[f].OrderTarget = new Vector3(exz.x, 0f, exz.y);
                            Formations[f].HasOrder = true;
                            var dirE = Formations[f].OrderTarget - Formations[f].Anchor;
                            dirE.y = 0f;
                            if (dirE.sqrMagnitude > 9f)
                                Formations[f].Yaw = RotateToward(Formations[f].Yaw, Mathf.Atan2(dirE.x, dirE.z), dt * WheelRate);
                            // The tracked enemy moves: refresh a path that no longer ends near it.
                            if (NavQuery != null && Formations[f].NavRetryTimer <= 0f)
                            {
                                var old = Formations[f].Path;
                                bool stale = old == null || old.Length == 0;
                                if (!stale)
                                {
                                    var last = old[old.Length - 1];
                                    float ex = last.x - exz.x;
                                    float ez = last.z - exz.y;
                                    stale = ex * ex + ez * ez > PathRefreshDist * PathRefreshDist;
                                }
                                if (stale)
                                {
                                    Formations[f].Path = NavQuery.GetPath(Formations[f].Anchor, Formations[f].OrderTarget)
                                        ?? System.Array.Empty<Vector3>();
                                    Formations[f].PathIndex = 0;
                                    Formations[f].NavRetryTimer = NavRetryInterval;
                                }
                            }
                        }
                    }
                }

                if (fightingCnt * 2 >= aliveCnt && dt > 0f && aliveCnt > 0
                    && (!Formations[f].HasOrder || Formations[f].AttackTargetId >= 0))
                {
                    var blend = Mathf.Clamp01(dt * 5f);
                    var nx = Mathf.Lerp(Formations[f].Anchor.x, liveCenter.x, blend);
                    var nz = Mathf.Lerp(Formations[f].Anchor.z, liveCenter.z, blend);
                    var cxz = Terrain.ClampToBounds(new Vector2(nx, nz));
                    if (Terrain.IsPassable(cxz))
                    {
                        Formations[f].Anchor.x = cxz.x;
                        Formations[f].Anchor.z = cxz.y;
                    }
                    if (Formations[f].AttackTargetId < 0)
                    {
                        Formations[f].HasOrder = false;
                        if (dt > 0f)
                        {
                            var nearestEnemyDist = float.PositiveInfinity;
                            var nearestEnemyCenter = Vector3.zero;
                            for (int o = 0; o < Formations.Count; o++)
                            {
                                if (o != f && !IsFriendly(f, o))
                                {
                                    var d = (Formations[o].Anchor - Formations[f].Anchor).magnitude;
                                    if (d < nearestEnemyDist) // strict < keeps first-wins among ties (deterministic)
                                    {
                                        nearestEnemyDist = d;
                                        nearestEnemyCenter = Formations[o].Anchor;
                                    }
                                }
                            }
                            if (nearestEnemyDist < 40f)
                            {
                                var toEnemy = nearestEnemyCenter - Formations[f].Anchor;
                                toEnemy.y = 0f;
                                if (toEnemy.sqrMagnitude > 0.01f)
                                {
                                    var targetYaw = Mathf.Atan2(toEnemy.x, toEnemy.z);
                                    Formations[f].Yaw = RotateToward(Formations[f].Yaw, targetYaw, dt * 3f);
                                }
                            }
                        }
                    }
                }
                else if (Formations[f].HasOrder && dt > 0f)
                {
                    // An anchor standing inside blocked ground (a structure raised on it, a shove
                    // during a melee) can never take a legal step: every slide is blocked too and
                    // the whole formation would sit frozen until the stall timer drops the order.
                    // Lift the anchor onto the nearest legal cell first so the march continues.
                    var anchorXZ = new Vector2(Formations[f].Anchor.x, Formations[f].Anchor.z);
                    if (!Terrain.IsPassable(anchorXZ))
                    {
                        var lift = Terrain.NearestPassable(anchorXZ, 10f);
                        if (lift != anchorXZ)
                        {
                            Formations[f].Anchor.x = lift.x;
                            Formations[f].Anchor.z = lift.y;
                        }
                    }
                    var path = Formations[f].Path ?? System.Array.Empty<Vector3>();
                    if (path.Length == 0 && NavQuery != null && Formations[f].NavRetryTimer <= 0f)
                    {
                        path = NavQuery.GetPath(Formations[f].Anchor, Formations[f].OrderTarget)
                            ?? System.Array.Empty<Vector3>();
                        Formations[f].Path = path;
                        Formations[f].PathIndex = 0;
                        Formations[f].NavRetryTimer = NavRetryInterval;
                    }
                    while (Formations[f].PathIndex < path.Length)
                    {
                        var wp = path[Formations[f].PathIndex];
                        float wpArrive = Formations[f].PathIndex < path.Length - 1 ? 0.85f : ArriveDist;
                        if (new Vector2(wp.x - Formations[f].Anchor.x, wp.z - Formations[f].Anchor.z).magnitude <= wpArrive)
                        {
                            Formations[f].PathIndex++;
                        }
                        else
                        {
                            break;
                        }
                    }
                    Vector3 goal = Formations[f].OrderTarget;
                    if (Formations[f].PathIndex < path.Length)
                        goal = path[Formations[f].PathIndex];
                    var to = goal - Formations[f].Anchor;
                    to.y = 0f;
                    var dist = to.magnitude;
                    if (dist <= ArriveDist)
                    {
                        if (Formations[f].AttackTargetId < 0)
                            Formations[f].HasOrder = false;
                        Formations[f].StallTimer = 0f;
                    }
                    else
                    {
                        var dir = to / dist;
                        if (Formations[f].FaceTravel && Formations[f].AttackTargetId < 0 && dist > 1.5f)
                            Formations[f].Yaw = RotateToward(Formations[f].Yaw, Mathf.Atan2(dir.x, dir.z), dt * WheelRate);

                        float speed = Formations[f].Speed * FatigueSystem.MoveSpeedMult(avgFatigue)
                            * FormationTactics.MoveSpeedMult(Formations[f].Layout);
                        if (ServicesEffects != null)
                            speed *= ServicesEffects.SpeedMultiplier(new Vector2(Formations[f].Anchor.x, Formations[f].Anchor.z));
                        var velocity = Formations[f].Velocity;
                        velocity.y = 0f;
                        float marchSpeed = Mathf.MoveTowards(velocity.magnitude, speed, MarchAcceleration * dt);
                        float endSpeed = Mathf.Sqrt(2f * MarchAcceleration * dist);
                        float step = Mathf.Min(Mathf.Min(marchSpeed, endSpeed) * dt, dist);
                        // Keep testing a full march step after a collision. Resetting velocity
                        // on contact must not let tiny retry steps creep into a blocking cell.
                        if (Formations[f].StallTimer > 0f)
                            step = Mathf.Min(Mathf.Max(step, speed * dt), dist);
                        var candidate = Formations[f].Anchor + dir * step;
                        var cxz = Terrain.ClampToBounds(new Vector2(candidate.x, candidate.z));
                        candidate.x = cxz.x;
                        candidate.z = cxz.y;
                        if (Terrain.IsPassable(cxz))
                        {
                            Formations[f].Anchor = candidate;
                        }
                        else
                        {
                            // Blocked: slide along one axis so the formation flows around the
                            // obstacle instead of freezing against it. A slide is only attempted
                            // when the march direction actually has a component on that axis,
                            // otherwise a head-on wall would "slide" by zero and never stall.
                            bool slid = false;
                            if (Mathf.Abs(dir.x) > 0.05f)
                            {
                                var tryX = Terrain.ClampToBounds(new Vector2(Formations[f].Anchor.x + dir.x * step, Formations[f].Anchor.z));
                                if (Terrain.IsPassable(tryX))
                                {
                                    Formations[f].Anchor.x = tryX.x;
                                    slid = true;
                                }
                            }
                            if (!slid && Mathf.Abs(dir.z) > 0.05f)
                            {
                                var tryZ = Terrain.ClampToBounds(new Vector2(Formations[f].Anchor.x, Formations[f].Anchor.z + dir.z * step));
                                if (Terrain.IsPassable(tryZ))
                                {
                                    Formations[f].Anchor.z = tryZ.y;
                                    slid = true;
                                }
                            }
                        }
                        // Stall means "no progress toward the waypoint", not "could not take a
                        // step". A slide that keeps the anchor pressed against the same obstacle
                        // is motion without progress, and resetting the timer on it (as this used
                        // to) let a blocked march hug the wall for the rest of the battle.
                        var goalXZ = new Vector2(goal.x, goal.z);
                        var afterXZ = new Vector2(Formations[f].Anchor.x, Formations[f].Anchor.z);
                        if ((goalXZ - afterXZ).magnitude < dist - 0.02f)
                        {
                            Formations[f].StallTimer = 0f;
                        }
                        else
                        {
                            Formations[f].StallTimer += dt;
                            if (Formations[f].StallTimer >= StallTimeout && Formations[f].AttackTargetId < 0)
                            {
                                // Give up rather than march in place (and drain fatigue) forever.
                                Formations[f].HasOrder = false;
                                Formations[f].StallTimer = 0f;
                            }
                        }
                    }
                }
                Formations[f].Velocity = dt > 0f ? (Formations[f].Anchor - oldAnchor) / dt : Vector3.zero;
                Formations[f].Anchor.y = Terrain.SampleHeight(new Vector2(Formations[f].Anchor.x, Formations[f].Anchor.z));

                // Compute world slots + cohesion.
                var totalDist = 0f;
                var alive = 0;
                FitCorridorWidth(Formations[f]);
                var fRight = Formations[f].Right();
                var fFwd = Formations[f].Forward();
                for (int s = 0; s < Formations[f].MemberCount; s++)
                {
                    int idx = Formations[f].MemberStart + s;
                    if (idx < 0 || idx >= Soldiers.Count)
                        continue;
                    if (Soldiers.States[idx] == (int)SoldierState.Dead)
                        continue;
                    if (dt > 0f && !Formations[f].HasOrder && Soldiers.States[idx] == (int)SoldierState.Moving)
                        Soldiers.States[idx] = (int)SoldierState.Forming;
                    var o = s < Formations[f].Offsets.Length ? Formations[f].Offsets[s] : Vector2.zero;
                    var ws = Formations[f].Anchor + fRight * o.x + fFwd * o.y;
                    var sxz = new Vector2(ws.x, ws.z);
                    if (!Terrain.IsPassable(sxz, BattleTerrain.AgentClearance))
                    {
                        // Narrow ground (bridge deck, gate, gap between walls): pull the slot in
                        // along the rank line first. NearestPassable alone throws slots onto a
                        // bank or into a neighbouring formation, which is what jams a crossing.
                        var squeezed = SqueezeLateral(Formations[f], fRight, fFwd, o);
                        sxz = squeezed ?? Terrain.NearestPassable(sxz, 12f, BattleTerrain.AgentClearance);
                        ws.x = sxz.x;
                        ws.z = sxz.y;
                    }
                    ws.y = Terrain.SampleHeight(sxz);
                    if (idx < WorldSlots.Length)
                        WorldSlots[idx] = ws;
                    totalDist += Vector3.Distance(Soldiers.Positions[idx], ws);
                    alive++;
                }
                var avg = totalDist / Mathf.Max(1f, alive);
                Formations[f].Cohesion = Mathf.Clamp01(1f - avg / CohesionTolerance);
                // Missile disorder decays a few seconds after the last hit lands.
                var form = Formations[f];
                if (form.MissileDisorder > 0f)
                {
                    form.MissileDisorderAge += dt;
                    if (form.MissileDisorderAge > 4f)
                        form.MissileDisorder = Mathf.Max(0f, form.MissileDisorder - 0.08f * dt);
                }
            }
        }

        /// Blend `current` toward `target` by at most `maxStep` radians, using the shortest
        /// arc. Yaw is in radians (Godot rotate_toward), so wrap the delta to [-PI, PI].
        public static float RotateToward(float current, float target, float maxStep)
        {
            var dAngle = Mathf.Repeat(target - current + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
            return current + Mathf.Clamp(dAngle, -maxStep, maxStep);
        }

        // Narrow a moving line/loose formation to the passable width around its anchor (a bridge
        // deck, a gate) and restore the ordered width on open ground. Only while it has an order,
        // so a deployed formation never changes shape by itself.
        private void FitCorridorWidth(FormationData f)
        {
            if (Terrain == null || f == null) return;
            if (!f.HasOrder)
            {
                if (f.BaseFiles > 0 && f.Files != f.BaseFiles)
                {
                    f.Files = f.BaseFiles;
                    f.RebuildOffsets();
                }
                return;
            }
            if (f.Layout != Layout.Line && f.Layout != Layout.Loose) return;
            if (f.BaseFiles <= 0) f.BaseFiles = f.Files;
            if (f.BaseFiles <= 1) return;

            var right = f.Right();
            float half = (f.BaseFiles - 1) * f.Spacing * 0.5f;
            const float Step = 0.5f;
            float reach = 0f;
            bool open = true;
            for (float d = Step; d <= half + 0.001f; d += Step)
            {
                if (Terrain.BlockedAt(new Vector2(f.Anchor.x + right.x * d, f.Anchor.z + right.z * d))
                    || Terrain.BlockedAt(new Vector2(f.Anchor.x - right.x * d, f.Anchor.z - right.z * d)))
                {
                    open = false;
                    break;
                }
                reach = d;
            }
            // Open ground keeps the ordered width; only a wall inside the full half-width narrows
            // the line, and the probe uses the raw blocked mask so agent clearance near a single
            // obstacle cannot shave files off a formation that actually fits.
            int fit = open
                ? f.BaseFiles
                : Mathf.Clamp(Mathf.FloorToInt(reach * 2f / f.Spacing) + 1, 1, f.BaseFiles);
            if (fit < f.Files)
            {
                f.Files = fit;
                f.RebuildOffsets();
            }
            else if (fit >= f.BaseFiles && f.Files != f.BaseFiles)
            {
                f.Files = f.BaseFiles;
                f.RebuildOffsets();
            }
        }

        // Walk a blocked slot inward along the rank line (keeping its depth) until it is passable.
        private Vector2? SqueezeLateral(FormationData f, Vector3 right, Vector3 fwd, Vector2 offset)
        {
            if (Terrain == null || Mathf.Abs(offset.x) < 0.01f) return null;
            const float Step = 0.4f;
            float sign = Mathf.Sign(offset.x);
            for (int k = 1; k < 512; k++)
            {
                float lateral = Mathf.Max(0f, Mathf.Abs(offset.x) - k * Step);
                var candidate = new Vector2(
                    f.Anchor.x + right.x * sign * lateral + fwd.x * offset.y,
                    f.Anchor.z + right.z * sign * lateral + fwd.z * offset.y);
                if (Terrain.IsPassable(candidate, BattleTerrain.AgentClearance)) return candidate;
                if (lateral <= 0f) break;
            }
            return null;
        }
    }
}
