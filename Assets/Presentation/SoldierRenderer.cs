using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Presentation only: draws every living soldier with GPU instancing (no GameObject per
    // soldier). One DrawMeshInstanced call per 1023 instances, per-instance formation color.
    // Reads the sim snapshot and interpolates prev->cur with the ticker's alpha. Ported from
    // soldier_multimesh_renderer.gd, but batched for arbitrarily large armies.
    public class SoldierRenderer : MonoBehaviour
    {
        private const int BATCH = 1023; // Unity instancing batch ceiling

        private Mesh _mesh;
        private Material _mat;
        private MaterialPropertyBlock _mpb;
        private readonly Matrix4x4[] _matrices = new Matrix4x4[BATCH];
        private readonly Vector4[] _colors = new Vector4[BATCH];
        private bool _ready;

        [Tooltip("World-space height of a soldier above the ground sample.")]
        public float HeightOffset = 0.85f;
        public Vector3 SoldierScale = new Vector3(0.45f, 0.85f, 0.45f);
        public Color RoutingTint = Color.white;
        [Range(0f, 1f)] public float RoutingBlend = 0.6f;

        public void Initialize()
        {
            if (_ready) return;
            var prim = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            _mesh = prim.GetComponent<MeshFilter>().sharedMesh;
            Destroy(prim);
            var shader = Shader.Find("AncientWarfare/InstancedSoldier");
            _mat = new Material(shader);
            _mat.enableInstancing = true;
            _mpb = new MaterialPropertyBlock();
            _ready = true;
        }

        // Called once per render frame (LateUpdate) after the sim has ticked.
        public void RenderSim(BattleSimulation sim, float alpha)
        {
            if (!_ready) Initialize();
            if (sim == null || sim.Soldiers == null || _mesh == null) return;

            var store = sim.Soldiers;
            int count = store.Count;
            int idx = 0;
            for (int i = 0; i < count; i++)
            {
                if (store.States[i] == (int)SoldierState.Dead) continue;

                Vector3 pos = Vector3.Lerp(store.PrevPositions[i], store.Positions[i], alpha);
                pos.y += HeightOffset;
                Quaternion rot = Quaternion.Euler(0f, store.Facings[i] * Mathf.Rad2Deg, 0f);
                _matrices[idx] = Matrix4x4.TRS(pos, rot, SoldierScale);

                Color c = sim.FormationColorFor(i);
                if (store.States[i] == (int)SoldierState.Routing)
                    c = Color.Lerp(c, RoutingTint, RoutingBlend);
                _colors[idx] = c;

                idx++;
                if (idx == BATCH) { Flush(idx); idx = 0; }
            }
            if (idx > 0) Flush(idx);
        }

        private void Flush(int count)
        {
            _mpb.SetVectorArray("_Color", _colors);
            Graphics.DrawMeshInstanced(_mesh, 0, _mat, _matrices, count, _mpb,
                ShadowCastingMode.Off, false, gameObject.layer, null, LightProbeUsage.Off);
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }
    }
}