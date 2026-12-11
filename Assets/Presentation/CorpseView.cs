using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // Instanced fallen bodies — dead soldiers persist on the field using their baked unit
    // mesh lying flat (or flattened capsule fallback when no baked model exists).
    // Drawn with GPU instancing in groups of 1023 with zero per-frame allocations.
    public class CorpseView : MonoBehaviour
    {
        private const int BATCH = 1023;
        private static readonly Vector3 ModelCorpseScale = new Vector3(0.85f, 0.85f, 0.85f);
        private static readonly Vector3 CapsuleCorpseScale = new Vector3(0.30f, 0.30f, 0.08f);
        private static readonly Color CorpseTint = new Color(0.18f, 0.15f, 0.12f);

        private sealed class MeshBatch
        {
            public readonly Matrix4x4[] Matrices = new Matrix4x4[BATCH];
            public readonly Vector4[] Colors = new Vector4[BATCH];
            public int Count;
        }

        private Mesh _mesh;
        private Material _mat;
        private Material _paletteMat;
        private MaterialPropertyBlock _mpb;
        private readonly Matrix4x4[] _matrices = new Matrix4x4[BATCH];
        private readonly Vector4[] _colors = new Vector4[BATCH];
        private readonly Vector4[] _uvst = new Vector4[BATCH];
        private readonly Vector4[] _teamTint = new Vector4[BATCH];
        private readonly Dictionary<Mesh, MeshBatch> _modelBatches = new Dictionary<Mesh, MeshBatch>();
        private readonly List<Mesh> _activeMeshes = new List<Mesh>();
        private bool _ready;
        private Vector4 _uvstAll;
        private Vector4 _teamTintFull;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int TexSTId = Shader.PropertyToID("_TexST");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int TeamTintId = Shader.PropertyToID("_TeamTint");
        private static readonly int PaletteId = Shader.PropertyToID("_VertexPalette");

        private BattleBootstrap _b;

        void Awake()
        {
            _b = Object.FindAnyObjectByType<BattleBootstrap>();
            if (_b == null) return;

            // build mesh + material once (proven pattern from SoldierRenderer.Initialize)
            var prim = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            // Private copy: mutating the built-in shared mesh's bounds corrupts a global engine
            // resource and can knock out unrelated renderers (the terrain). Never edit sharedMesh.
            _mesh = Object.Instantiate(prim.GetComponent<MeshFilter>().sharedMesh);
            Destroy(prim);
            // Enlarge bounds so DrawMeshInstanced never frustum-culls the batch (primitive bounds
            // are tiny and at the origin; without this corpses vanish when the camera looks away).
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(600f, 80f, 600f));

            var shader = Shader.Find("AncientWarfare/InstancedSoldier");
            if (shader == null) shader = Shader.Find("Legacy Shaders/Diffuse");
            _mat = new Material(shader) { enableInstancing = true };
            _paletteMat = new Material(shader) { enableInstancing = true };
            if (_paletteMat.HasProperty(PaletteId)) _paletteMat.SetFloat(PaletteId, 1f);

            _mpb = new MaterialPropertyBlock();
            _uvstAll = new Vector4(0f, 0f, 1f, 1f);
            _teamTintFull = new Vector4(1f, 0f, 0f, 0f);
            // _TexST is an instanced-only property, so gate on _MainTex (declared in Properties).
            if (_mat.HasProperty(MainTexId))
            {
                Texture2D atlas = SoldierVisualStyles.Atlas;
                if (atlas != null) _mat.SetTexture(MainTexId, atlas);
            }
            _ready = true;
        }

        void LateUpdate()
        {
            if (!_ready || _b == null || _b.Sim == null) return;
            var store = _b.Sim.Soldiers;
            if (store == null) return;

            bool hasTerrain = _b.Sim.Services != null && _b.Sim.Services.Terrain != null;
            int idx = 0;
            for (int i = 0; i < store.Count; i++)
            {
                if (store.States[i] != (int)SoldierState.Dead) continue;

                Vector3 p = store.Positions[i];
                float gy = hasTerrain
                    ? _b.Sim.Services.Terrain.SampleHeight(new Vector2(p.x, p.z))
                    : p.y;
                p.y = gy + 0.08f;

                Quaternion rot = Quaternion.Euler(90f, store.Facings[i] * Mathf.Rad2Deg, 0f);
                Color c = Color.Lerp(_b.Sim.FormationColorFor(i), CorpseTint, 0.7f);

                int fid = store.FormationIds[i];
                if (_b.Soldiers != null && _b.Soldiers.TryGetCorpseMesh(fid, out Mesh unitMesh))
                {
                    if (!_modelBatches.TryGetValue(unitMesh, out var batch))
                    {
                        batch = new MeshBatch();
                        _modelBatches[unitMesh] = batch;
                    }
                    if (batch.Count == 0) _activeMeshes.Add(unitMesh);
                    batch.Matrices[batch.Count] = Matrix4x4.TRS(p, rot, ModelCorpseScale);
                    batch.Colors[batch.Count] = c;
                    batch.Count++;
                    if (batch.Count == BATCH)
                    {
                        FlushModelBatch(unitMesh, batch);
                        batch.Count = 0;
                    }
                    continue;
                }

                p.y = gy + 0.06f;
                _matrices[idx] = Matrix4x4.TRS(p, rot, CapsuleCorpseScale);
                _colors[idx] = c;
                _uvst[idx] = _uvstAll;
                _teamTint[idx] = _teamTintFull;
                idx++;
                if (idx == BATCH) { FlushCapsule(idx); idx = 0; }
            }

            for (int m = 0; m < _activeMeshes.Count; m++)
            {
                Mesh unitMesh = _activeMeshes[m];
                MeshBatch batch = _modelBatches[unitMesh];
                if (batch.Count > 0)
                {
                    FlushModelBatch(unitMesh, batch);
                    batch.Count = 0;
                }
            }
            _activeMeshes.Clear();

            if (idx > 0) FlushCapsule(idx);
        }

        private void FlushModelBatch(Mesh mesh, MeshBatch batch)
        {
            _mpb.Clear();
            _mpb.SetVectorArray(ColorId, batch.Colors);
            Graphics.DrawMeshInstanced(mesh, 0, _paletteMat, batch.Matrices, batch.Count, _mpb,
                ShadowCastingMode.Off, false, gameObject.layer, null, LightProbeUsage.Off);
        }

        private void FlushCapsule(int count)
        {
            _mpb.Clear();
            _mpb.SetVectorArray(ColorId, _colors);
            _mpb.SetVectorArray(TexSTId, _uvst);
            _mpb.SetVectorArray(TeamTintId, _teamTint);
            Graphics.DrawMeshInstanced(_mesh, 0, _mat, _matrices, count, _mpb,
                ShadowCastingMode.Off, false, gameObject.layer, null, LightProbeUsage.Off);
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_mat != null) Destroy(_mat);
            if (_paletteMat != null) Destroy(_paletteMat);
        }
    }
}
