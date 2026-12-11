using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // Instanced projectile arrows — one DrawMeshInstanced call per frame,
    // batched in groups of 1023. Reads the sim snapshot; never mutates sim.
    public class ProjectileView : MonoBehaviour
    {
        private const int BATCH = 1023;

        private Mesh _mesh;
        private Material _mat;
        private MaterialPropertyBlock _mpb;
        private readonly Matrix4x4[] _matrices = new Matrix4x4[BATCH];
        private readonly Vector4[] _colors = new Vector4[BATCH];
        // The shared instanced-soldier shader samples an atlas window; projectiles use the
        // full white texture with full team tint so the bronze _Color shows through exactly
        // as it did before the faction/class atlas was introduced.
        private static readonly Vector4 FullTex = new Vector4(0f, 0f, 1f, 1f);
        private readonly Vector4[] _uvst = new Vector4[BATCH];
        private readonly Vector4[] _teamTint = new Vector4[BATCH];
        private bool _ready;

        void Awake()
        {
            // bind BattleBootstrap
            _b = Object.FindAnyObjectByType<BattleBootstrap>();
            if (_b == null) return;

            // build mesh + material once (proven pattern from SoldierRenderer.Initialize)
            var prim = GameObject.CreatePrimitive(PrimitiveType.Cube);
            // Private copy: never mutate the built-in shared mesh (global engine resource).
            _mesh = Object.Instantiate(prim.GetComponent<MeshFilter>().sharedMesh);
            Destroy(prim);
            // Enlarge bounds so DrawMeshInstanced never frustum-culls the batch.
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(600f, 80f, 600f));
            _mat = new Material(Shader.Find("AncientWarfare/InstancedSoldier"));
            if (_mat.shader == null) _mat = new Material(Shader.Find("Legacy Shaders/Diffuse"));
            _mat.enableInstancing = true;
            _mpb = new MaterialPropertyBlock();
            _ready = true;
        }

        void LateUpdate()
        {
            if (_b == null || _b.Sim == null) return;
            var ps = _b.Sim.Projectiles;
            if (ps == null || ps.positions == null) return;

            float alpha = _b.Ticker != null ? _b.Ticker.InterpolationAlpha : 1f;
            int idx = 0;
            for (int s = 0; s < ps.CapacityP; s++)
            {
                if (ps.alive[s] == 0) continue;
                Vector3 pos = Vector3.Lerp(ps.prevPositions[s], ps.positions[s], alpha);
                Vector3 vel = ps.velocities[s];
                Quaternion rot = vel.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(vel) : Quaternion.identity;
                _matrices[idx] = Matrix4x4.TRS(pos, rot, new Vector3(0.06f, 0.06f, 0.55f));
                _colors[idx] = new Color(0.85f, 0.62f, 0.30f, 1f); // warm bronze
                _uvst[idx] = FullTex;
                _teamTint[idx] = Vector4.one;
                idx++;
                if (idx == BATCH) { Flush(idx); idx = 0; }
            }
            if (idx > 0) Flush(idx);
        }

        void Flush(int count)
        {
            _mpb.SetVectorArray("_Color", _colors);
            _mpb.SetVectorArray("_TexST", _uvst);
            _mpb.SetVectorArray("_TeamTint", _teamTint);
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