using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Instanced ghost preview of a tactical right-drag move/frontage order. Draws one flat marker
    // per planned living slot plus a small forward arrowhead per formation ghost; per-formation
    // validity coloring (green valid, red rejected) so one bad placement no longer reddens all.
    public class FormationPreviewView : MonoBehaviour
    {
        private const int BATCH = 1023;

        private static readonly Color ValidColor = new Color(0.42f, 0.85f, 0.40f, 0.9f);
        private static readonly Color InvalidColor = new Color(0.92f, 0.30f, 0.28f, 0.9f);

        private readonly List<FormationPlacement> _placements = new List<FormationPlacement>();
        private readonly Matrix4x4[] _matrices = new Matrix4x4[BATCH];
        private readonly Vector4[] _colors = new Vector4[BATCH];
        // Ghosts use the shared instanced-soldier shader; feed the full white atlas window and
        // full team tint so the valid/invalid _Color drives the albedo directly.
        private static readonly Vector4 FullTex = new Vector4(0f, 0f, 1f, 1f);
        private readonly Vector4[] _uvst = new Vector4[BATCH];
        private readonly Vector4[] _teamTint = new Vector4[BATCH];

        private Mesh _mesh;
        private Material _mat;
        private MaterialPropertyBlock _mpb;
        private BattleBootstrap _b;
        private bool _ready;
        private bool _valid;
        private bool _visible;

        public IReadOnlyList<FormationPlacement> PreviewPlacements => _placements;
        public bool PreviewValid => _valid;
        public bool PreviewVisible => _visible;

        void Awake()
        {
            _b = GetComponentInParent<BattleBootstrap>();
            if (_b == null) return;

            var prim = GameObject.CreatePrimitive(PrimitiveType.Quad);
            // Private copy: never mutate the built-in shared mesh (global engine resource).
            _mesh = Object.Instantiate(prim.GetComponent<MeshFilter>().sharedMesh);
            Destroy(prim);
            // Enlarge bounds so DrawMeshInstanced never frustum-culls the ghost preview.
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(600f, 80f, 600f));
            _mat = new Material(Shader.Find("AncientWarfare/InstancedSoldier"));
            if (_mat.shader == null) _mat = new Material(Shader.Find("Legacy Shaders/Diffuse"));
            _mat.enableInstancing = true;
            _mpb = new MaterialPropertyBlock();
            _ready = true;
        }

        void LateUpdate()
        {
            if (_b == null || _b.Sim == null || !_ready) { Clear(); return; }

            bool show = Application.isFocused && !_b.MenuVisible && _b.Flow != null && !_b.Flow.IsEnd()
                && _b.GestureActive;
            if (!show) { Clear(); return; }

            Recompute();
            Render();
        }

        private void Recompute()
        {
            _placements.Clear();
            Vector2 zone = _b.PlayerDeploymentCenter;
            Vector2 half = _b.MapDef.DeploymentHalfExtent;
            bool deployment = _b.Flow.IsDeploy();
            _valid = FormationOrderPlanner.Build(_b.Sim, _b.SelectedFormations,
                _b.GestureStart, _b.GestureEnd, _b.GestureDragActive, deployment, zone, half, _placements,
                _b.PlannedShapesAccessor(), _b.PlayerTeam);
            _visible = true;
        }

        private void Render()
        {
            int idx = 0;
            var sim = _b.Sim;
            var terrain = sim.Services != null ? sim.Services.Terrain : null;
            bool deployment = _b.Flow.IsDeploy();
            Vector2 zone = _b.PlayerDeploymentCenter;
            Vector2 half = _b.MapDef.DeploymentHalfExtent;

            foreach (var p in _placements)
            {
                if (p.FormationId < 0 || p.FormationId >= sim.FormationSystem.Formations.Count) continue;
                FormationData f = _b.PlannedFormation(p.FormationId);
                if (f == null) continue;
                // Per-formation validity: honest coloring even when the plan as a whole failed.
                bool valid = PlacementValid(f, p, terrain, deployment, zone, half);
                for (int s = 0; s < f.MemberCount; s++)
                {
                    int soldier = f.MemberStart + s;
                    if (soldier < 0 || soldier >= sim.Soldiers.Count) continue;
                    if (sim.Soldiers.States[soldier] == (int)SoldierState.Dead) continue;
                    Vector3 sp = FormationOrderPlanner.SlotPosition(f, p, s);
                    float y = terrain != null ? terrain.SampleHeight(new Vector2(sp.x, sp.z)) : sp.y;
                    idx = AddMarker(new Vector3(sp.x, y + 0.05f, sp.z), false, valid, idx);
                }
                idx = AddArrow(f, p, terrain, valid, idx);
            }

            if (idx > 0) Flush(idx);
        }

        // Mirrors FormationOrderPlanner.Build per-formation checks: bounds, deployment zone,
        // anchor cell passability and live-slot clearance. Falls back to the aggregate verdict
        // when terrain is unavailable.
        private bool PlacementValid(FormationData f, FormationPlacement p, BattleTerrain terrain,
            bool deployment, Vector2 zone, Vector2 half)
        {
            if (terrain == null) return _valid;
            float h = terrain.HalfExtent;
            Vector2 xz = new Vector2(p.Anchor.x, p.Anchor.z);
            if (Mathf.Abs(xz.x) > h || Mathf.Abs(xz.y) > h) return false;
            if (deployment)
            {
                if (xz.x < zone.x - half.x || xz.x > zone.x + half.x
                    || xz.y < zone.y - half.y || xz.y > zone.y + half.y) return false;
            }
            if (!terrain.IsPassable(xz)) return false;
            var sim = _b.Sim;
            if (sim.Soldiers == null || f.MemberStart < 0) return true;
            for (int j = 0; j < f.MemberCount; j++)
            {
                if (!sim.Soldiers.IsAlive(f.MemberStart + j)) continue;
                Vector3 w = FormationOrderPlanner.SlotPosition(f, p, j);
                if (!terrain.IsPassable(new Vector2(w.x, w.z), BattleTerrain.AgentClearance)) return false;
            }
            return true;
        }

        private int AddMarker(Vector3 pos, bool arrow, bool valid, int idx)
        {
            Color baseC = valid ? ValidColor : InvalidColor;
            Color c = arrow ? Color.Lerp(baseC, Color.white, 0.35f) : baseC;
            Vector3 scale = arrow ? new Vector3(0.5f, 0.5f, 1f) : new Vector3(0.7f, 0.7f, 1f);
            _matrices[idx] = Matrix4x4.TRS(pos, Quaternion.Euler(90f, 0f, 0f), scale);
            _colors[idx] = c;
            _uvst[idx] = FullTex;
            _teamTint[idx] = Vector4.one;
            idx++;
            if (idx == BATCH) { Flush(idx); idx = 0; }
            return idx;
        }

        private int AddArrow(FormationData f, FormationPlacement p, BattleTerrain terrain, bool valid, int idx)
        {
            float yaw = p.Yaw;
            Vector3 right = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));
            Vector3 forward = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));

            float ext = 1.5f;
            if (f.Offsets != null && f.Offsets.Length > 0)
            {
                for (int i = 0; i < f.Offsets.Length; i++)
                    ext = Mathf.Max(ext, Mathf.Abs(f.Offsets[i].y));
            }

            float y = terrain != null ? terrain.SampleHeight(new Vector2(p.Anchor.x, p.Anchor.z)) : p.Anchor.y;
            Vector3 tip = new Vector3(
                p.Anchor.x + forward.x * (ext + 1.4f), y + 0.05f,
                p.Anchor.z + forward.z * (ext + 1.4f));
            Vector3 lw = new Vector3(
                p.Anchor.x + forward.x * (ext + 0.7f) + right.x * 0.6f, y + 0.05f,
                p.Anchor.z + forward.z * (ext + 0.7f) + right.z * 0.6f);
            Vector3 rw = new Vector3(
                p.Anchor.x + forward.x * (ext + 0.7f) - right.x * 0.6f, y + 0.05f,
                p.Anchor.z + forward.z * (ext + 0.7f) - right.z * 0.6f);

            idx = AddMarker(tip, true, valid, idx);
            idx = AddMarker(lw, true, valid, idx);
            idx = AddMarker(rw, true, valid, idx);
            return idx;
        }

        private void Flush(int count)
        {
            _mpb.SetVectorArray("_Color", _colors);
            _mpb.SetVectorArray("_TexST", _uvst);
            _mpb.SetVectorArray("_TeamTint", _teamTint);
            Graphics.DrawMeshInstanced(_mesh, 0, _mat, _matrices, count, _mpb,
                ShadowCastingMode.Off, false, gameObject.layer, null, LightProbeUsage.Off);
        }

        private void Clear()
        {
            _visible = false;
            _placements.Clear();
        }

        void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }
    }
}
