using System;
using System.Collections.Generic;
using UnityEngine;

namespace AncientWarfare.Sim
{
    // Army-level arrangements of several formations. A unit keeps its own internal
    // Layout/Offsets; this planner only decides where each formation's anchor goes.
    public enum ArmyFormation
    {
        Line,
        EchelonLeft,
        EchelonRight,
        Column,
        Wedge,
        DoubleLine
    }

    public struct ArmyPlacement
    {
        public int FormationId;
        public Vector3 Anchor;
        public float Yaw;
    }

    // Pure geometry for group moves/rotations and army formations. No scene objects.
    // Used by BattleBootstrap (immediate deployment / queued battle orders) and tests.
    public static class ArmyFormationPlanner
    {
        public const float DefaultGap = 2.5f;

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);

        static List<FormationData> CollectOwnLive(BattleSimulation sim, IReadOnlyList<int> ids, int playerTeam)
        {
            var forms = new List<FormationData>();
            if (sim == null || sim.FormationSystem == null || sim.FormationSystem.Formations == null) return forms;
            var seen = new HashSet<int>();
            var all = sim.FormationSystem.Formations;
            for (int i = 0; i < ids.Count; i++)
            {
                int id = ids[i];
                if (!seen.Add(id)) continue;
                if (id < 0 || id >= all.Count) continue;
                FormationData f = all[id];
                if (f == null || f.Team != playerTeam || f.MemberCount <= 0) continue;
                if (sim.AliveCount(id) <= 0) continue;
                if (!Finite(f.Anchor)) continue;
                forms.Add(f);
            }
            return forms;
        }

        static Vector3 AverageAnchor(List<FormationData> forms)
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < forms.Count; i++) sum += forms[i].Anchor;
            return sum / Mathf.Max(1, forms.Count);
        }

        // Average current facing; fall back to the nearest enemy, then +Z.
        static float FacingFor(BattleSimulation sim, List<FormationData> forms, Vector3 center, int playerTeam)
        {
            Vector3 avg = Vector3.zero;
            for (int i = 0; i < forms.Count; i++) avg += forms[i].Forward();
            avg.y = 0f;
            if (avg.sqrMagnitude > 0.0001f) return Mathf.Atan2(avg.x, avg.z);

            if (sim != null && sim.FormationSystem != null)
            {
                float best = float.MaxValue;
                Vector3 bestDir = Vector3.forward;
                var all = sim.FormationSystem.Formations;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] == null || all[i].Team == playerTeam) continue;
                    Vector3 d = all[i].Anchor - center; d.y = 0f;
                    float m = d.magnitude;
                    if (m > 0.001f && m < best) { best = m; bestDir = d / m; }
                }
                if (best < float.MaxValue) return Mathf.Atan2(bestDir.x, bestDir.z);
            }
            return 0f;
        }

        static float FootprintWidth(FormationData f)
        {
            float w = Mathf.Max(2f, f.Files * f.Spacing);
            if (f.Offsets != null && f.Offsets.Length > 0)
            {
                float min = float.MaxValue, max = float.MinValue;
                for (int i = 0; i < f.Offsets.Length; i++)
                {
                    float x = f.Offsets[i].x;
                    if (x < min) min = x;
                    if (x > max) max = x;
                }
                if (max > min) w = Mathf.Max(w, max - min + f.Spacing);
            }
            return w;
        }

        static float FootprintDepth(FormationData f)
        {
            int ranks = Mathf.Max(1, Mathf.CeilToInt(f.MemberCount / (float)Mathf.Max(1, f.Files)));
            float d = Mathf.Max(2f, ranks * f.Spacing);
            if (f.Offsets != null && f.Offsets.Length > 0)
            {
                float min = float.MaxValue, max = float.MinValue;
                for (int i = 0; i < f.Offsets.Length; i++)
                {
                    float z = f.Offsets[i].y;
                    if (z < min) min = z;
                    if (z > max) max = z;
                }
                if (max > min) d = Mathf.Max(d, max - min + f.Spacing);
            }
            return d;
        }

        /// <summary>
        /// Arrange the selected own formations into an army-level shape around their common
        /// centre. The returned anchors are world positions with Y=0; the caller validates
        /// terrain/deployment bounds and either places immediately or enqueues a move.
        /// </summary>
        public static bool Build(BattleSimulation sim, IReadOnlyList<int> ids, ArmyFormation kind,
            List<ArmyPlacement> output, float gap = DefaultGap,
            Vector3? centerOverride = null, float? yawOverride = null, int playerTeam = 0)
        {
            if (output == null) return false;
            output.Clear();
            if (sim == null || ids == null) return false;

            var forms = CollectOwnLive(sim, ids, playerTeam);
            if (forms.Count == 0) return false;

            Vector3 center = centerOverride.HasValue ? centerOverride.Value : AverageAnchor(forms);
            if (!Finite(center)) return false;
            float yaw = yawOverride.HasValue ? yawOverride.Value : FacingFor(sim, forms, center, playerTeam);
            if (!Finite(yaw)) return false;

            Vector3 right = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));
            Vector3 fwd = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));

            // Stable left-to-right order so lines/echelons never cross.
            forms.Sort((a, b) =>
            {
                float da = Vector3.Dot(a.Anchor - center, right);
                float db = Vector3.Dot(b.Anchor - center, right);
                return da.CompareTo(db);
            });

            var widths = new float[forms.Count];
            var depths = new float[forms.Count];
            for (int i = 0; i < forms.Count; i++)
            {
                widths[i] = FootprintWidth(forms[i]);
                depths[i] = FootprintDepth(forms[i]);
            }

            if (kind == ArmyFormation.Column)
            {
                float depthCursor = 0f;
                for (int i = 0; i < forms.Count; i++)
                {
                    Vector3 anchor = center + fwd * depthCursor;
                    output.Add(new ArmyPlacement { FormationId = forms[i].Id, Anchor = anchor, Yaw = yaw });
                    depthCursor += depths[i] + Mathf.Max(0.5f, gap);
                }
                return true;
            }

            if (kind == ArmyFormation.DoubleLine)
            {
                int frontCount = (forms.Count + 1) / 2;
                ArrangeLine(forms, 0, frontCount, widths, center, right, fwd, 0f, Mathf.Max(0.5f, gap), yaw, output);
                float backOffset = 0f;
                for (int i = 0; i < frontCount; i++) backOffset = Mathf.Max(backOffset, depths[i]);
                ArrangeLine(forms, frontCount, forms.Count - frontCount, widths, center, right, fwd,
                    -(backOffset + Mathf.Max(0.5f, gap)), Mathf.Max(0.5f, gap), yaw, output);
                return true;
            }

            float total = 0f;
            for (int i = 0; i < forms.Count; i++) total += widths[i];
            total += Mathf.Max(0.5f, gap) * (forms.Count - 1);

            float cursor = -total * 0.5f;
            for (int i = 0; i < forms.Count; i++)
            {
                float lateral = cursor + widths[i] * 0.5f;
                cursor += widths[i] + Mathf.Max(0.5f, gap);

                float forward;
                switch (kind)
                {
                    case ArmyFormation.EchelonLeft:
                        forward = -lateral * 0.5f;   // left wing forward
                        break;
                    case ArmyFormation.EchelonRight:
                        forward = lateral * 0.5f;    // right wing forward
                        break;
                    case ArmyFormation.Wedge:
                        forward = -Mathf.Abs(lateral) * 0.65f; // centre tip forward
                        break;
                    default:
                        forward = 0f;
                        break;
                }

                Vector3 anchor = center + right * lateral + fwd * forward;
                output.Add(new ArmyPlacement { FormationId = forms[i].Id, Anchor = anchor, Yaw = yaw });
            }
            return true;
        }

        static void ArrangeLine(List<FormationData> forms, int start, int count, float[] widths,
            Vector3 center, Vector3 right, Vector3 fwd, float forwardOffset, float gap, float yaw,
            List<ArmyPlacement> output)
        {
            if (count <= 0) return;
            float total = 0f;
            for (int i = 0; i < count; i++) total += widths[start + i];
            total += gap * (count - 1);
            float cursor = -total * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float lateral = cursor + widths[start + i] * 0.5f;
                cursor += widths[start + i] + gap;
                Vector3 anchor = center + right * lateral + fwd * forwardOffset;
                output.Add(new ArmyPlacement { FormationId = forms[start + i].Id, Anchor = anchor, Yaw = yaw });
            }
        }

        /// <summary>
        /// Rotate a group rigidly around its common centre: every anchor orbits the centre and
        /// every formation yaw changes by the same delta. Used by Ctrl+R (and deployment).
        /// </summary>
        public static bool RotateGroup(BattleSimulation sim, IReadOnlyList<int> ids, float deltaYaw,
            List<ArmyPlacement> output, Vector3? centerOverride = null, int playerTeam = 0)
        {
            if (output == null) return false;
            output.Clear();
            if (sim == null || ids == null) return false;
            if (!Finite(deltaYaw)) return false;

            var forms = CollectOwnLive(sim, ids, playerTeam);
            if (forms.Count == 0) return false;

            Vector3 center = centerOverride.HasValue ? centerOverride.Value : AverageAnchor(forms);
            if (!Finite(center)) return false;

            float c = Mathf.Cos(deltaYaw), s = Mathf.Sin(deltaYaw);
            for (int i = 0; i < forms.Count; i++)
            {
                FormationData f = forms[i];
                Vector3 off = f.Anchor - center; off.y = 0f;
                // Unity yaw rotation around Y: x' = x*cos + z*sin, z' = -x*sin + z*cos.
                float rx = off.x * c + off.z * s;
                float rz = -off.x * s + off.z * c;
                Vector3 anchor = new Vector3(center.x + rx, 0f, center.z + rz);
                output.Add(new ArmyPlacement
                {
                    FormationId = f.Id,
                    Anchor = anchor,
                    Yaw = f.Yaw + deltaYaw
                });
            }
            return true;
        }
    }
}