using UnityEngine;
using System.Collections.Generic;

namespace AncientWarfare.Sim
{
    public struct FormationPlacement
    {
        public int FormationId;
        public Vector3 Anchor;
        public float Yaw;
        public int Files;
        public bool UseLineLayout;
    }

    public static class FormationOrderPlanner
    {
        const float DragGap = 1.5f;

        static bool Finite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        static bool Finite(Vector2 v) { return Finite(v.x) && Finite(v.y); }
        static bool Finite(Vector3 v) { return Finite(v.x) && Finite(v.y) && Finite(v.z); }

        public static bool Build(BattleSimulation sim, IReadOnlyList<int> ids, Vector3 start, Vector3 end,
            bool drag, bool deployment, Vector2 zone, Vector2 half, List<FormationPlacement> output,
            IReadOnlyDictionary<int, FormationData> shapes = null, int playerTeam = 0)
        {
            if (output == null) return false;
            output.Clear();
            if (sim == null || ids == null || sim.FormationSystem == null || sim.FormationSystem.Formations == null) return false;
            if (sim.Services == null || sim.Services.Terrain == null) return false;
            if (!Finite(start) || !Finite(end)) return false;
            if (deployment && (!Finite(zone) || !Finite(half))) return false;

            List<FormationData> forms = new List<FormationData>();
            HashSet<int> seen = new HashSet<int>();
            List<FormationData> all = sim.FormationSystem.Formations;
            for (int i = 0; i < ids.Count; i++)
            {
                int id = ids[i];
                if (!seen.Add(id)) continue;
                FormationData f = null;
                for (int k = 0; k < all.Count; k++)
                    if (all[k] != null && all[k].Id == id) { f = all[k]; break; }
                if (f == null || f.Team != playerTeam || f.MemberCount <= 0 || sim.AliveCount(id) <= 0) continue;
                forms.Add(f);
            }
            if (forms.Count == 0) return false;

            Vector3 d = end - start; d.y = 0f;
            bool line = drag && d.sqrMagnitude > 1e-10f;
            Vector3 right = Vector3.zero;
            Vector2 mid = new Vector2((start.x + end.x) * 0.5f, (start.z + end.z) * 0.5f);
            float yaw = 0f, span = 0f;
            List<int> fileCounts = null;
            Vector2 mean = Vector2.zero;
            if (line)
            {
                right = d.normalized;
                Vector3 fwd = new Vector3(-right.z, 0f, right.x);
                yaw = Mathf.Atan2(fwd.x, fwd.z);
                // Keep the group's current left-to-right order along the dragged line so
                // multi-formation fronts never cross. Stable insertion sort (selections are tiny).
                for (int k = 1; k < forms.Count; k++)
                {
                    FormationData v = forms[k];
                    float dv = Vector3.Dot(v.Anchor, right);
                    int j = k - 1;
                    while (j >= 0 && Vector3.Dot(forms[j].Anchor, right) > dv)
                    {
                        forms[j + 1] = forms[j];
                        j--;
                    }
                    forms[j + 1] = v;
                }
                int total = 0;
                for (int i = 0; i < forms.Count; i++) total += forms[i].MemberCount;
                float frontage = d.magnitude;
                fileCounts = new List<int>(forms.Count);
                for (int i = 0; i < forms.Count; i++)
                {
                    FormationData f = forms[i];
                    float alloc = frontage * f.MemberCount / total;
                    int files = Mathf.Clamp(Mathf.RoundToInt(alloc / Mathf.Max(0.0001f, f.Spacing)), 1, f.MemberCount);
                    fileCounts.Add(files);
                    span += files * f.Spacing; // full per-unit footprint width, blocks never overlap
                }
                span += DragGap * (forms.Count - 1);
            }
            else
            {
                for (int i = 0; i < forms.Count; i++)
                {
                    if (!Finite(forms[i].Anchor)) { output.Clear(); return false; }
                    mean += new Vector2(forms[i].Anchor.x, forms[i].Anchor.z);
                }
                mean /= forms.Count;
            }

            float gMinX = float.MaxValue, gMaxX = float.MinValue, gMinZ = float.MaxValue, gMaxZ = float.MinValue;
            float rLoX = float.MinValue, rHiX = float.MaxValue, rLoZ = float.MinValue, rHiZ = float.MaxValue;
            float cursor = -span * 0.5f; // center actual combined span about drag midpoint
            for (int i = 0; i < forms.Count; i++)
            {
                FormationData f = forms[i];
                FormationData geo = f;
                if (shapes != null && shapes.TryGetValue(f.Id, out var sh) && sh != null) geo = sh;
                FormationPlacement p;
                p.FormationId = f.Id;
                p.UseLineLayout = line;
                p.Files = line ? fileCounts[i] : geo.Files;
                p.Yaw = line ? yaw : geo.Yaw;
                Vector2 b;
                if (line)
                {
                    float w = p.Files * geo.Spacing;
                    b = mid + new Vector2(right.x, right.z) * (cursor + w * 0.5f);
                    cursor += w + DragGap;
                }
                else b = new Vector2(start.x, start.z) + new Vector2(f.Anchor.x, f.Anchor.z) - mean;
                p.Anchor = new Vector3(b.x, 0f, b.y);
                float c = Mathf.Cos(p.Yaw), s = Mathf.Sin(p.Yaw), sp = geo.Spacing;
                int fl = Mathf.Clamp(p.Files, 1, f.MemberCount);
                int ranks = line ? Mathf.CeilToInt(f.MemberCount / (float)fl) : 0;
                float lMinX = float.MaxValue, lMaxX = float.MinValue, lMinZ = float.MaxValue, lMaxZ = float.MinValue, r2 = 0f;
                for (int j = 0; j < f.MemberCount; j++) // footprint includes dead tombstone slots
                {
                    float lx, lz;
                    if (line)
                    {
                        lx = (j % fl) * sp - (fl - 1) * sp * 0.5f;
                        lz = -(j / fl) * sp + (ranks - 1) * sp * 0.5f;
                    }
                    else
                    {
                        Vector2 o = (geo.Offsets != null && j < geo.Offsets.Length) ? geo.Offsets[j] : Vector2.zero;
                        lx = o.x; lz = o.y;
                    }
                    float dx = c * lx + s * lz, dz = -s * lx + c * lz;
                    if (dx < lMinX) lMinX = dx;
                    if (dx > lMaxX) lMaxX = dx;
                    if (dz < lMinZ) lMinZ = dz;
                    if (dz > lMaxZ) lMaxZ = dz;
                    float m2 = dx * dx + dz * dz;
                    if (m2 > r2) r2 = m2;
                }
                float rad = Mathf.Sqrt(r2); // radial slot extent used by ResolveMoveTarget inset
                gMinX = Mathf.Min(gMinX, b.x + lMinX); gMaxX = Mathf.Max(gMaxX, b.x + lMaxX);
                gMinZ = Mathf.Min(gMinZ, b.y + lMinZ); gMaxZ = Mathf.Max(gMaxZ, b.y + lMaxZ);
                rLoX = Mathf.Max(rLoX, rad - b.x); rHiX = Mathf.Min(rHiX, -rad - b.x);
                rLoZ = Mathf.Max(rLoZ, rad - b.y); rHiZ = Mathf.Min(rHiZ, -rad - b.y);
                output.Add(p);
            }

            BattleTerrain terrain = sim.Services.Terrain;
            float H = terrain.HalfExtent;
            float ax0 = -H, ax1 = H, az0 = -H, az1 = H;
            if (deployment)
            {
                ax0 = Mathf.Max(ax0, zone.x - half.x); ax1 = Mathf.Min(ax1, zone.x + half.x);
                az0 = Mathf.Max(az0, zone.y - half.y); az1 = Mathf.Min(az1, zone.y + half.y);
            }
            // Rigid shift range: slot bounds inside allowed rect AND per-anchor terrain radius inset.
            float loX = Mathf.Max(-H + rLoX, ax0 - gMinX), hiX = Mathf.Min(H + rHiX, ax1 - gMaxX);
            float loZ = Mathf.Max(-H + rLoZ, az0 - gMinZ), hiZ = Mathf.Min(H + rHiZ, az1 - gMaxZ);
            bool fit = ax0 <= ax1 && az0 <= az1 && loX <= hiX && loZ <= hiZ;
            float tx = fit ? Mathf.Clamp(0f, loX, hiX) : (loX + hiX) * 0.5f;
            float tz = fit ? Mathf.Clamp(0f, loZ, hiZ) : (loZ + hiZ) * 0.5f;

            bool ok = fit;
            for (int i = 0; i < output.Count; i++)
            {
                FormationPlacement p = output[i];
                FormationData f = forms[i];
                FormationData geo = shapes != null && shapes.TryGetValue(f.Id, out var pending) && pending != null ? pending : f;
                Vector2 xz = new Vector2(p.Anchor.x + tx, p.Anchor.z + tz);
                p.Anchor = new Vector3(xz.x, terrain.SampleHeight(xz), xz.y);
                output[i] = p;
                if (!terrain.IsPassable(xz)) ok = false;
                if (sim.Soldiers == null || f.MemberStart < 0) continue;
                for (int j = 0; j < f.MemberCount; j++)
                {
                    if (!sim.Soldiers.IsAlive(f.MemberStart + j)) continue;
                    Vector3 w = SlotPosition(geo, p, j);
                    if (!terrain.IsPassable(new Vector2(w.x, w.z), BattleTerrain.AgentClearance)) ok = false;
                }
            }
            return ok; // false keeps plans in output for red ghosts; sim never mutated
        }

        public static Vector3 SlotPosition(FormationData form, FormationPlacement placement, int localSlot)
        {
            if (form == null || localSlot < 0 || localSlot >= form.MemberCount) return placement.Anchor;
            float x, z;
            if (placement.UseLineLayout)
            {
                int files = Mathf.Clamp(placement.Files, 1, form.MemberCount);
                int ranks = Mathf.CeilToInt(form.MemberCount / (float)files);
                float sp = form.Spacing;
                x = (localSlot % files) * sp - (files - 1) * sp * 0.5f;
                z = -(localSlot / files) * sp + (ranks - 1) * sp * 0.5f;
            }
            else
            {
                Vector2 o = (form.Offsets != null && localSlot < form.Offsets.Length) ? form.Offsets[localSlot] : Vector2.zero;
                x = o.x; z = o.y;
            }
            float c = Mathf.Cos(placement.Yaw), s = Mathf.Sin(placement.Yaw);
            return placement.Anchor + new Vector3(c, 0f, -s) * x + new Vector3(s, 0f, c) * z;
        }
    }
}