using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    // Per-soldier steering: formation feed-forward + slot correction + separation.
    // No physics bodies, no per-soldier navigation agents.
    // Ported from steering.gd.
    public class Steering
    {
        public SoldierStore Soldiers;
        public FormationSystem FormationSystem;
        public SpatialHashGrid Spatial;
        public BattleTerrain Terrain;
        public CombatSystem Combat = null;
        public ProjectileSystem Projectiles = null;
        public MoraleSystem Morale = null;
        public TerrainEffects ServicesEffects = null;

        public const float CorrectionGain = 3f;
        public const float SepRadius = 0.7f;
        public const float SepRadiusSq = SepRadius * SepRadius;
        public const float InvSepRadius = 1f / SepRadius;
        public const float SepWeight = 1.5f;
        public const float Accel = 8f;
        public const float SpeedHeadroom = 1.6f;
        public const float KnockbackControlDamp = 0.85f;

        private List<int> _sepGridBuf = new List<int>();
        private SpatialHashGrid _sepGrid = new SpatialHashGrid(0.75f);

        public void Setup(SoldierStore store, FormationSystem fs, SpatialHashGrid grid, BattleTerrain ground)
        {
            Soldiers = store;
            FormationSystem = fs;
            Spatial = grid;
            Terrain = ground;
            _sepGrid = new SpatialHashGrid(0.75f);
        }

        public void Tick(float dt)
        {
            _ApplyChargeEffects();
            _sepGrid.Rebuild(Soldiers.Positions, Soldiers.Count);
            var maxFactor = Mathf.Clamp(Accel * dt, 0f, 1f);
            for (int i = 0; i < Soldiers.Count; i++)
            {
                if (Soldiers.States[i] == (int)SoldierState.Dead)
                {
                    Soldiers.Velocities[i] = Vector3.zero;
                    continue;
                }
                int fid = Soldiers.FormationIds[i];
                if (fid < 0 || fid >= FormationSystem.Formations.Count)
                    continue;
                var f = FormationSystem.Formations[fid];
                var posI = Soldiers.Positions[i];
                var slot = i < FormationSystem.WorldSlots.Length ? FormationSystem.WorldSlots[i] : posI;
                var toSlot = slot - posI;
                toSlot.y = 0f;
                var desired = Vector3.zero;
                int engagedTarget = -1;
                float reach = 1.2f;
                if (Combat != null && fid >= 0 && fid < Combat.defs.Length && Combat.defs[fid] != null)
                    reach = Combat.defs[fid].WeaponRange;
                var fleeing = Morale != null && i < Morale.fleeTargets.Length && Soldiers.States[i] == (int)SoldierState.Routing;
                var isMissile = Combat != null && fid >= 0 && fid < Combat.defs.Length && Combat.defs[fid] != null
                    && Combat.defs[fid].WeaponType == WeaponType.Missile;
                var holdRanged = isMissile && Projectiles != null && Projectiles.HasTarget(i);
                if (!fleeing && Combat != null && Soldiers.States[i] == (int)SoldierState.Fighting)
                {
                    var candT = Combat.targets[i];
                    if (candT >= 0 && candT < Soldiers.Count && Soldiers.States[candT] != (int)SoldierState.Dead)
                        engagedTarget = candT;
                }
                var toT = Vector3.zero;
                float distT = 0f;
                if (fleeing)
                {
                    var toFlee = Morale.fleeTargets[i] - posI;
                    toFlee.y = 0f;
                    desired = toFlee.sqrMagnitude > 0.04f ? toFlee.normalized * f.Speed : Vector3.zero;
                }
                else if (holdRanged)
                {
                    desired = toSlot * CorrectionGain;
                }
                else if (engagedTarget >= 0)
                {
                    toT = Soldiers.Positions[engagedTarget] - posI;
                    toT.y = 0f;
                    distT = toT.magnitude;
                    var hold = reach * 0.72f;
                    desired = distT > hold ? toT.normalized * f.Speed : Vector3.zero;
                }
                else
                {
                    desired = f.Velocity + toSlot * CorrectionGain;
                }

                var sep = Vector3.zero;
                var flankFlow = Vector3.zero;
                var dirT = distT > 0.0001f ? (toT / distT) : Vector3.zero;
                var rightT = new Vector3(-dirT.z, 0f, dirT.x);
                _sepGridBuf.Clear();
                var neighbors = _sepGrid.QueryNeighbors(posI, SepRadius, _sepGridBuf);
                for (int k = 0; k < neighbors.Count; k++)
                {
                    int j = neighbors[k];
                    if (j == i || Soldiers.States[j] == (int)SoldierState.Dead)
                        continue;
                    var diffX = posI.x - Soldiers.Positions[j].x;
                    var diffZ = posI.z - Soldiers.Positions[j].z;
                    var d2 = diffX * diffX + diffZ * diffZ;
                    if (d2 < 0.0001f)
                    {
                        sep.x += i < j ? -1f : 1f;
                        continue;
                    }
                    if (d2 >= SepRadiusSq) continue;
                    var d = Mathf.Sqrt(d2);
                    var invD = 1f / d;
                    var factor = 1f - d * InvSepRadius;
                    sep.x += diffX * invD * factor;
                    sep.z += diffZ * invD * factor;
                    // Flank flow: when closing on an enemy outside strike range, flow laterally
                    // around friendly soldiers blocking the front.
                    var jFid = Soldiers.FormationIds[j];
                    var friendly = jFid == fid;
                    if (!friendly && fid >= 0 && fid < FormationSystem.Formations.Count)
                    {
                        var fidTeam = FormationSystem.Formations[fid].Team;
                        var jTeam = jFid >= 0 && jFid < FormationSystem.Formations.Count ? FormationSystem.Formations[jFid].Team : -2;
                        if (fidTeam >= 0 && jTeam >= 0)
                            friendly = fidTeam == jTeam;
                        else
                            friendly = FormationSystem.IsFriendly(fid, jFid);
                    }
                    if (engagedTarget >= 0 && distT > reach && friendly)
                    {
                        var dotDir = -(diffX * dirT.x + diffZ * dirT.z);
                        if (dotDir > 0.05f)
                        {
                            var dotRight = diffX * rightT.x + diffZ * rightT.z;
                            var side = dotRight >= 0f ? 1f : -1f;
                            flankFlow += rightT * (side * factor);
                        }
                    }
                }
                if (engagedTarget >= 0 && distT <= reach)
                    sep *= 0.45f;
                desired += sep * SepWeight + flankFlow * (f.Speed * 0.85f);

                if (Combat != null && i < Combat.knockbackControl.Length && Combat.knockbackControl[i] > 0f)
                {
                    var damp = Mathf.Clamp(Combat.knockbackControl[i] / CombatSystem.KnockbackControlTime, 0f, 1f);
                    desired *= 1f - damp * KnockbackControlDamp;
                }

                var maxSp = f.Speed * SpeedHeadroom;
                if (ServicesEffects != null)
                    maxSp *= ServicesEffects.SpeedMultiplier(new Vector2(posI.x, posI.z));
                if (desired.sqrMagnitude > maxSp * maxSp)
                    desired = desired.normalized * maxSp;

                Soldiers.Velocities[i] = Vector3.Lerp(Soldiers.Velocities[i], desired, maxFactor);
                var newPos = posI + Soldiers.Velocities[i] * dt;
                var bxz = Terrain.ClampToBounds(new Vector2(newPos.x, newPos.z));
                newPos.x = bxz.x;
                newPos.z = bxz.y;
                var clearance = BattleTerrain.AgentClearance;
                if (Terrain.IsPassable(bxz, clearance))
                {
                    // pass
                }
                else
                {
                    // Blocked by an obstacle: route around it (outward normal + tangent toward
                    // the slot) instead of pressing straight in and gluing.
                    var pos2 = new Vector2(posI.x, posI.z);
                    var normal = _ObstacleNormal(pos2);
                    var slot2 = new Vector2(toSlot.x, toSlot.z);
                    if (normal.sqrMagnitude < 0.0001f)
                        normal = slot2.sqrMagnitude > 0.0001f ? -slot2.normalized : new Vector2(1f, 0f);
                    var tangent = new Vector2(-normal.y, normal.x);
                    if (Vector2.Dot(tangent, slot2) < 0f)
                        tangent = -tangent;
                    var avoid = (normal * 0.6f + tangent).normalized;
                    var step = Mathf.Max(Soldiers.Velocities[i].magnitude, f.Speed) * dt;
                    var c2 = Terrain.ClampToBounds(pos2 + avoid * step);
                    if (!Terrain.IsPassable(c2, clearance))
                        c2 = Terrain.ClampToBounds(pos2 + tangent * step);
                    if (!Terrain.IsPassable(c2, clearance))
                        c2 = Terrain.ClampToBounds(pos2 + normal * step);
                    if (Terrain.IsPassable(c2, clearance))
                    {
                        newPos.x = c2.x;
                        newPos.z = c2.y;
                    }
                    else
                    {
                        // Both candidate and detour are impassable: soldier stays put and
                        // velocity is halved (do not move into impassable ground).
                        Soldiers.Velocities[i] *= 0.5f;
                        newPos.x = posI.x;
                        newPos.z = posI.z;
                    }
                }
                newPos.y = Terrain.SampleHeight(new Vector2(newPos.x, newPos.z));
                Soldiers.Positions[i] = newPos;

                if (holdRanged)
                {
                    // ProjectileSystem owns the archer's aim facing.
                }
                else if (engagedTarget >= 0 && engagedTarget < Soldiers.Count)
                {
                    var ft = Soldiers.Positions[engagedTarget] - newPos;
                    Soldiers.Facings[i] = Mathf.Atan2(ft.x, ft.z);
                }
                else if (Soldiers.Velocities[i].magnitude > 0.05f)
                {
                    Soldiers.Facings[i] = Mathf.Atan2(Soldiers.Velocities[i].x, Soldiers.Velocities[i].z);
                }
                else
                {
                    Soldiers.Facings[i] = f.Yaw;
                }
            }
        }

        // Outward direction away from nearby blocked cells. Probes the blocked mask around `pos`.
        private Vector2 _ObstacleNormal(Vector2 pos)
        {
            var n = Vector2.zero;
            var probe = Terrain.CellSize() * 2f;
            for (int k = 0; k < 8; k++)
            {
                var ang = Mathf.PI * 2 * k / 8f;
                var d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                if (Terrain.BlockedAt(pos + d * probe))
                    n -= d;
            }
            return n.normalized;
        }

        // Drain CombatSystem's one-shot charge effects at the start of the tick.
        private void _ApplyChargeEffects()
        {
            if (Combat == null)
                return;
            var impulses = Combat.knockbackImpulse;
            for (int i = 0; i < Mathf.Min(impulses.Length, Soldiers.Count); i++)
            {
                var impulse = impulses[i];
                if (impulse != Vector3.zero)
                {
                    if (Soldiers.States[i] != (int)SoldierState.Dead)
                        Soldiers.Velocities[i] = Soldiers.Velocities[i] + impulse;
                    impulses[i] = Vector3.zero;
                }
            }
            if (Morale != null && Combat.chargeShocks.Count > 0)
            {
                for (int k = 0; k < Combat.chargeShocks.Count; k++)
                {
                    var s = Combat.chargeShocks[k];
                    Morale.ApplyChargeShock(s.Fid, s.Arc);
                }
                Combat.chargeShocks.Clear();
            }
        }
    }
}