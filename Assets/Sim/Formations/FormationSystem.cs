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
        {
            float sumX = 0f;
            float sumZ = 0f;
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
                alive++;
                if (Soldiers.States[idx] == (int)SoldierState.Fighting)
                    fighting++;
            }
            center = alive > 0 ? new Vector3(sumX / alive, 0f, sumZ / alive) : f.Anchor;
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
                var oldAnchor = Formations[f].Anchor;
                LiveCentroidAndCounts(Formations[f], out var aliveCnt, out var fightingCnt, out var liveCenter);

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
                        LiveCentroidAndCounts(targetForm, out var enemyAlive, out _, out _);
                        if (enemyAlive == 0)
                        {
                            Formations[f].AttackTargetId = -1;
                            Formations[f].HasOrder = false;
                        }
                        else if (dt > 0f && !Formations[f].HoldFormation)
                        {
                            var ec = targetForm.Anchor; // center approximated by anchor per source
                            var exz = Terrain.ClampToBounds(new Vector2(ec.x, ec.z));
                            Formations[f].OrderTarget = new Vector3(exz.x, 0f, exz.y);
                            Formations[f].HasOrder = true;
                            var dirE = Formations[f].OrderTarget - Formations[f].Anchor;
                            dirE.y = 0f;
                            if (dirE.sqrMagnitude > 0.01f)
                                Formations[f].Yaw = Mathf.Atan2(dirE.x, dirE.z);
                        }
                    }
                }

                if (fightingCnt * 2 >= aliveCnt && dt > 0f && aliveCnt > 0)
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
                    var path = Formations[f].Path ?? System.Array.Empty<Vector3>();
                    if (path.Length == 0 && NavQuery != null)
                    {
                        if (Formations[f].NavRetryTimer <= 0f)
                        {
                            path = NavQuery.GetPath(Formations[f].Anchor, Formations[f].OrderTarget) ?? System.Array.Empty<Vector3>();
                            Formations[f].Path = path;
                            Formations[f].PathIndex = 0;
                            Formations[f].NavRetryTimer = 0.75f;
                        }
                        else
                        {
                            Formations[f].NavRetryTimer -= dt;
                        }
                    }
                    while (Formations[f].PathIndex < path.Length)
                    {
                        var wp = path[Formations[f].PathIndex];
                        if (new Vector2(wp.x - Formations[f].Anchor.x, wp.z - Formations[f].Anchor.z).magnitude <= ArriveDist)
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
                    }
                    else
                    {
                        var step = Mathf.Min(Formations[f].Speed * dt, dist);
                        if (ServicesEffects != null)
                            step *= ServicesEffects.SpeedMultiplier(new Vector2(Formations[f].Anchor.x, Formations[f].Anchor.z));
                        var candidate = Formations[f].Anchor + to.normalized * step;
                        var cxz = Terrain.ClampToBounds(new Vector2(candidate.x, candidate.z));
                        candidate.x = cxz.x;
                        candidate.z = cxz.y;
                        if (Terrain.IsPassable(cxz))
                            Formations[f].Anchor = candidate;
                    }
                }
                Formations[f].Velocity = dt > 0f ? (Formations[f].Anchor - oldAnchor) / dt : Vector3.zero;
                Formations[f].Anchor.y = Terrain.SampleHeight(new Vector2(Formations[f].Anchor.x, Formations[f].Anchor.z));

                // Compute world slots + cohesion.
                var totalDist = 0f;
                var alive = 0;
                var fRight = Formations[f].Right();
                var fFwd = Formations[f].Forward();
                for (int s = 0; s < Formations[f].MemberCount; s++)
                {
                    int idx = Formations[f].MemberStart + s;
                    if (idx < 0 || idx >= Soldiers.Count)
                        continue;
                    var o = s < Formations[f].Offsets.Length ? Formations[f].Offsets[s] : Vector2.zero;
                    var ws = Formations[f].Anchor + fRight * o.x + fFwd * o.y;
                    var sxz = new Vector2(ws.x, ws.z);
                    if (!Terrain.IsPassable(sxz, BattleTerrain.AgentClearance))
                    {
                        sxz = Terrain.NearestPassable(sxz, 12f, BattleTerrain.AgentClearance);
                        ws.x = sxz.x;
                        ws.z = sxz.y;
                    }
                    ws.y = Terrain.SampleHeight(sxz);
                    if (idx < WorldSlots.Length)
                        WorldSlots[idx] = ws;
                    if (Soldiers.States[idx] != (int)SoldierState.Dead)
                    {
                        totalDist += Vector3.Distance(Soldiers.Positions[idx], ws);
                        alive++;
                    }
                }
                var avg = totalDist / Mathf.Max(1f, alive);
                Formations[f].Cohesion = Mathf.Clamp01(1f - avg / CohesionTolerance);
            }
        }

        /// Blend `current` toward `target` by at most `maxStep` radians, using the shortest
        /// arc. Yaw is in radians (Godot rotate_toward), so wrap the delta to [-PI, PI].
        public static float RotateToward(float current, float target, float maxStep)
        {
            var dAngle = Mathf.Repeat(target - current + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
            return current + Mathf.Clamp(dAngle, -maxStep, maxStep);
        }
    }
}
