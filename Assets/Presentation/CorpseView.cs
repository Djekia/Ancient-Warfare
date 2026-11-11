using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // Instanced fallen bodies — dead soldiers persist on the field as flattened capsules.
    // One DrawMeshInstanced call per frame, batched in groups of 1023.
    public class CorpseView : MonoBehaviour
    {
        private const int BATCH = 1023;

        private Mesh _mesh;
        private Material _mat;
        private MaterialPropertyBlock _mpb;
        private readonly Matrix4x4[] _matrices = new Matrix4x4[BATCH];
        private readonly Vector4[] _colors = new Vector4[BATCH];
        private bool _ready;

        void Awake()
        {
            _b = Object.FindAnyObjectByType<BattleBootstrap>();
            if (_b == null) return;

            // build mesh + material once (proven pattern from SoldierRenderer.Initialize)
            var prim = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            _mesh = prim.GetComponent<MeshFilter>().sharedMesh;
            Destroy(prim);
            _mat = new Material(Shader.Find("AncientWarfare/InstancedSoldier"));
            _mat.enableInstancing = true;
            _mpb = new MaterialPropertyBlock();
            _ready = true;
        }

        void LateUpdate()
        {
            if (_b == null || _b.Sim == null) return;
            var store = _b.Sim.Soldiers;
            if (store == null) return;

            int idx = 0;
            for (int i = 0; i < store.Count; i++)
            {
                if (store.States[i] != (int)SoldierState.Dead) continue;

                Vector3 p = store.Positions[i];
                // sample terrain height
                float gy = 0f;
                if (_b.Sim.Services != null && _b.Sim.Services.Terrain != null)
                    gy = _b.Sim.Services.Terrain.SampleHeight(new Vector2(p.x, p.z));
                p.y = gy + 0.06f;

                Quaternion rot = Quaternion.Euler(90f, store.Facings[i] * Mathf.Rad2Deg, 0f); // lie flat
                _matrices[idx] = Matrix4x4.TRS(p, rot, new Vector3(0.42f, 0.42f, 0.10f));

                Color c = _b.Sim.FormationColorFor(i);
                _colors[idx] = Color.Lerp(c, new Color(0.18f, 0.15f, 0.12f), 0.7f); // desaturated, dark
                idx++;
                if (idx == BATCH) { Flush(idx); idx = 0; }
            }
            if (idx > 0) Flush(idx);
        }

        void Flush(int count)
        {
            _mpb.SetVectorArray("_Color", _colors);
            Graphics.DrawMeshInstanced(_mesh, 0, _mat, _matrices, count, _mpb,
                ShadowCastingMode.Off, false, gameObject.layer, null, LightProbeUsage.Off);
        }

        void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }

        private BattleBootstrap _b;
    }
}