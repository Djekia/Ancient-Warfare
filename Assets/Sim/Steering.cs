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
        public WeatherSystem ServicesWeather = null;

        public const float CorrectionGain = 3f;
        // Velocity damping on the slot error. Without it the slot loop has complex eigenvalues
        // (|lambda| 0.775, ~2.9 s period) and soldiers visibly overshoot and wobble around their
        // slot; 0.075 makes the discrete 20 Hz loop critically damped (double root 0.755).
        public const float CorrectionDamping = 0.075f;
        public const float SepRadius = 0.7f;
        public const float SepRadiusSq = SepRadius * SepRadius;
        public const float InvSepRadius = 1f / SepRadius;
        public const float SepWeight = 1.5f;
        public const float Accel = 8f;
        public const float SpeedHeadroom = 1.6f;
        public const float KnockbackControlDamp = 0.85f;
        // Soldiers wheel toward their heading instead of snapping to it. This rate is fast enough
        // that a formation keeps facing its direction of march, slow enough to read as a turn.
        public const float TurnRate = 6f;
        // How far to look for a passable cell when a soldier finds himself embedded in blocked
        // ground. Wide enough to clear a wall or a grove, small enough to stay a local fix.
        public const float EscapeSearchRadius = 9f;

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
                // Wall/tower-mounted archers and active ram crews are positioned directly by
                // SiegeSystem; skipping per-soldier blocked-cell escape here prevents 20 Hz
                // NearestPassable storms on blocked wall footprints.
                if (f.GarrisonStructureId >= 0 || f.RamId >= 0)
                    continue;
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
                if (isMissile) reach = CombatSystem.MissileFallbackReach;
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
                    var relHold = Soldiers.Velocities[i];
                    relHold.y = 0f;
                    desired = toSlot * CorrectionGain - relHold * CorrectionDamping;
                }
                else if (engagedTarget >= 0)
                {
                    toT = Soldiers.Positions[engagedTarget] - posI;
                    toT.y = 0f;
                    distT = toT.magnitude;
                    var hold = reach * 0.72f;
                    float closingSpeed = Mathf.Min(f.Speed, Mathf.Max(0f, distT - hold) * 5f);
                    desired = distT > 0.001f ? toT * (closingSpeed / distT) : Vector3.zero;
                    if (f.AttackTargetId < 0 && distT > reach)
                    {
                        float cohesionPull = Mathf.InverseLerp(2f, 6f, toSlot.magnitude);
                        var returnToRank = Vector3.ClampMagnitude(toSlot * CorrectionGain, f.Speed);
                        desired = Vector3.Lerp(desired, returnToRank, cohesionPull * 0.8f);
                    }
                }
                else
                {
                    // Formation feed-forward plus a critically damped pull toward the slot.
                    var rel = Soldiers.Velocities[i] - f.Velocity;
                    rel.y = 0f;
                    desired = f.Velocity + toSlot * CorrectionGain - rel * CorrectionDamping;
                }

                var sep = Vector3.zero;
                var flankFlow = Vector3.zero;
                var dirT = distT > 0.0001f ? (toT / distT) : Vector3.zero;
                var rightT = new Vector3(-dirT.z, 0f, dirT.x);
                // Direction this soldier is trying to go, used to tell "queue behind a friendly"
                // from "push through one".
                var travel = desired.sqrMagnitude > 0.0001f ? desired.normalized : Vector3.zero;
                // On a bridge deck or between walls there is nowhere to flow around: flanking
                // sideways only shoves soldiers into the walls and jams the crossing.
                bool corridor = false;
                if (engagedTarget >= 0 && distT > reach)
                {
                    corridor = Terrain.BlockedAt(new Vector2(posI.x + rightT.x * 1.6f, posI.z + rightT.z * 1.6f))
                        && Terrain.BlockedAt(new Vector2(posI.x - rightT.x * 1.6f, posI.z - rightT.z * 1.6f));
                }
                float queueBlock = 0f;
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
                    if (friendly && travel.sqrMagnitude > 0.5f && factor > 0f)
                    {
                        float ahead = -(diffX * travel.x + diffZ * travel.z) * invD;
                        if (ahead > 0.45f)
                        {
                            int st = Soldiers.States[j];
                            if (st == (int)SoldierState.Fighting || st == (int)SoldierState.Forming)
                            {
                                float block = factor * ahead;
                                if (block > queueBlock) queueBlock = block;
                            }
                        }
                    }
                    if (engagedTarget >= 0 && distT > reach && friendly && !corridor)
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
                if (queueBlock > 0f)
                {
                    // Queue instead of shoving: damp only the component along the travel line so
                    // the soldier can still flow sideways around the obstacle.
                    float along = Vector3.Dot(desired, travel);
                    desired -= travel * (along * 0.7f * Mathf.Clamp01(queueBlock * 1.6f));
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
                // Exhausted soldiers march slower (FatigueSystem owns the curve); close-order
                // drills trade speed for protection (FormationTactics owns that curve).
                maxSp *= FatigueSystem.MoveSpeedMult(Soldiers.Fatigue[i]);
                maxSp *= FormationTactics.MoveSpeedMult(f.Layout);
                if (ServicesWeather != null) maxSp *= ServicesWeather.MudSpeedMult();
                if (desired.sqrMagnitude > maxSp * maxSp)
                    desired = desired.normalized * maxSp;

                Soldiers.Velocities[i] = Vector3.Lerp(Soldiers.Velocities[i], desired, maxFactor);
                var newPos = posI + Soldiers.Velocities[i] * dt;
                var bxz = Terrain.ClampToBounds(new Vector2(newPos.x, newPos.z));
                newPos.x = bxz.x;
                newPos.z = bxz.y;
                var clearance = BattleTerrain.AgentClearance;
                if (!Terrain.IsPassable(bxz, clearance))
                {
                    var pos2 = new Vector2(posI.x, posI.z);
                    var vel = Soldiers.Velocities[i];
                    var stepV = new Vector2(vel.x, vel.z) * dt;
                    var c2 = Vector2.zero;
                    var found = false;

                    // A jammed soldier has ~zero velocity, and a velocity-sized probe (a few
                    // millimetres) cannot clear the agent-clearance band that surrounds an
                    // obstacle, so every candidate reads as blocked and he stays stuck on the
                    // cell boundary forever. Probe at least one clearance wide, aimed at the slot
                    // when there is no velocity to follow.
                    float probeLen = Mathf.Max(stepV.magnitude, clearance);
                    Vector2 probeDir;
                    if (stepV.sqrMagnitude > 0.000001f)
                    {
                        probeDir = stepV.normalized;
                    }
                    else
                    {
                        var slotDir = new Vector2(toSlot.x, toSlot.z);
                        probeDir = slotDir.sqrMagnitude > 0.000001f ? slotDir.normalized : new Vector2(1f, 0f);
                    }
                    var probe = probeDir * probeLen;

                    // 1) Axis slides: keep flowing along a wall instead of pressing into it.
                    if (Mathf.Abs(probe.x) > 0.00001f)
                    {
                        var tryX = Terrain.ClampToBounds(new Vector2(pos2.x + probe.x, pos2.y));
                        if (Terrain.IsPassable(tryX, clearance)) { c2 = tryX; found = true; }
                    }
                    if (!found && Mathf.Abs(probe.y) > 0.00001f)
                    {
                        var tryZ = Terrain.ClampToBounds(new Vector2(pos2.x, pos2.y + probe.y));
                        if (Terrain.IsPassable(tryZ, clearance)) { c2 = tryZ; found = true; }
                    }

                    // 2) Obstacle detour: outward normal + tangent toward the slot.
                    if (!found)
                    {
                        var normal = _ObstacleNormal(pos2);
                        var slot2 = new Vector2(toSlot.x, toSlot.z);
                        if (normal.sqrMagnitude < 0.0001f)
                            normal = slot2.sqrMagnitude > 0.0001f ? -slot2.normalized : new Vector2(1f, 0f);
                        var tangent = new Vector2(-normal.y, normal.x);
                        if (Vector2.Dot(tangent, slot2) < 0f)
                            tangent = -tangent;
                        var avoid = (normal * 0.6f + tangent).normalized;
                        var step = probeLen;
                        var cand = Terrain.ClampToBounds(pos2 + avoid * step);
                        if (!Terrain.IsPassable(cand, clearance))
                            cand = Terrain.ClampToBounds(pos2 + tangent * step);
                        if (!Terrain.IsPassable(cand, clearance))
                            cand = Terrain.ClampToBounds(pos2 + normal * step);
                        if (Terrain.IsPassable(cand, clearance)) { c2 = cand; found = true; }
                    }

                    if (found)
                    {
                        newPos.x = c2.x;
                        newPos.z = c2.y;
                        // Velocity must describe the motion that actually happened, so facing,
                        // charge gates and knockback follow the detour instead of the wall.
                        if (dt > 0f)
                        {
                            var actual = new Vector3((c2.x - pos2.x) / dt, 0f, (c2.y - pos2.y) / dt);
                            if (actual.sqrMagnitude > maxSp * maxSp)
                                actual = actual.normalized * maxSp;
                            Soldiers.Velocities[i] = actual;
                        }
                    }
                    else
                    {
                        // Nothing passable. Normally that means the soldier is pressed into a
                        // wall and should stop rather than grind into it. But if he is standing
                        // *inside* blocked ground — knocked back into an obstacle, a structure
                        // raised over him, a slot squeezed into a tree line — every candidate
                        // step is blocked as well and a plain stop traps him there forever.
                        // Walk him straight out to the nearest passable cell instead.
                        var here = new Vector2(posI.x, posI.z);
                        if (!Terrain.IsPassable(here, clearance))
                        {
                            var escape = Terrain.NearestPassable(here, EscapeSearchRadius, clearance);
                            var delta = escape - here;
                            if (delta.sqrMagnitude > 0.000001f)
                            {
                                var dirEsc = delta.normalized;
                                float stepLen = Mathf.Max(vel.magnitude, f.Speed) * dt;
                                var esc = here + dirEsc * stepLen;
                                var ec = Terrain.ClampToBounds(esc);
                                // Deliberately skip the passability test for this step: the cell
                                // the soldier occupies is already invalid, so any motion that
                                // closes on passable ground is an improvement.
                                newPos.x = ec.x;
                                newPos.z = ec.y;
                                float escSpeed = Mathf.Max(f.Speed * 0.7f, 0.2f);
                                Soldiers.Velocities[i] = new Vector3(dirEsc.x * escSpeed, 0f, dirEsc.y * escSpeed);
                            }
                            else
                            {
                                Soldiers.Velocities[i] = Vector3.zero;
                                newPos.x = posI.x;
                                newPos.z = posI.z;
                            }
                        }
                        else
                        {
                            // Genuinely walled in: stop instead of grinding into the obstacle.
                            Soldiers.Velocities[i] = Vector3.zero;
                            newPos.x = posI.x;
                            newPos.z = posI.z;
                        }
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
                    Soldiers.Facings[i] = FormationSystem.RotateToward(
                        Soldiers.Facings[i], Mathf.Atan2(ft.x, ft.z), TurnRate * dt);
                }
                else if (Soldiers.Velocities[i].sqrMagnitude > 0.09f && (fleeing || f.HasOrder || toSlot.sqrMagnitude > 0.25f))
                {
                    Soldiers.Facings[i] = FormationSystem.RotateToward(
                        Soldiers.Facings[i], Mathf.Atan2(Soldiers.Velocities[i].x, Soldiers.Velocities[i].z),
                        TurnRate * dt);
                }
                else
                {
                    Soldiers.Facings[i] = FormationSystem.RotateToward(Soldiers.Facings[i], f.Yaw, TurnRate * dt);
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
                    if (s.Radius > 0f && s.Amount > 0f)
                        Morale.ApplyAreaShock(s.Pos, s.Team, s.Radius, s.Amount, -1);
                }
                Combat.chargeShocks.Clear();
            }
        }
    }
}