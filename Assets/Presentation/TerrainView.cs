using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // Builds a single terrain mesh from the sim heightfield, baking a warm surface palette into
    // vertex colors, and attaches a MeshCollider so input can raycast the ground. Presentation
    // only: the authoritative heightfield/blocked mask live in BattleTerrain.
    public class TerrainView : MonoBehaviour
    {
        private Mesh _mesh;
        private Material _mat;
        public MeshCollider Collider { get; private set; }

        public void Build(BattleTerrain terrain, TerrainEffects effects)
        {
            if (terrain == null) return;
            if (_mat == null)
            {
                var shader = Shader.Find("AncientWarfare/TerrainVertexColor");
                _mat = new Material(shader);
            }

            _mesh = BuildMesh(terrain, effects);

            var mf = gameObject.GetComponent<MeshFilter>();
            if (mf == null) mf = gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = _mesh;

            var mr = gameObject.GetComponent<MeshRenderer>();
            if (mr == null) mr = gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;

            Collider = gameObject.GetComponent<MeshCollider>();
            if (Collider == null) Collider = gameObject.AddComponent<MeshCollider>();
            Collider.sharedMesh = _mesh;
        }

        public static Mesh BuildMesh(BattleTerrain t, TerrainEffects fx)
        {
            int n = t.GridSize;
            int vcount = n * n;
            var verts = new Vector3[vcount];
            var colors = new Color[vcount];
            var uvs = new Vector2[vcount];

            for (int gz = 0; gz < n; gz++)
            {
                for (int gx = 0; gx < n; gx++)
                {
                    int idx = gz * n + gx;
                    Vector2 w = t.GridToWorldXZ(gx, gz);
                    float h = t.Heights[idx];
                    verts[idx] = new Vector3(w.x, h, w.y);
                    uvs[idx] = new Vector2((float)gx / (n - 1), (float)gz / (n - 1));
                    int surface = fx != null ? fx.Surfaces[idx] : 0;
                    colors[idx] = SurfaceColor(surface, h);
                }
            }

            var tris = new int[(n - 1) * (n - 1) * 6];
            int ti = 0;
            for (int gz = 0; gz < n - 1; gz++)
            {
                for (int gx = 0; gx < n - 1; gx++)
                {
                    int a = gz * n + gx;
                    int b = a + 1;
                    int c = a + n;
                    int d = c + 1;
                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                    tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                }
            }

            var mesh = new Mesh { name = "BattleTerrain" };
            if (vcount > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Warm, tactile palette (no neon). Slight height tint adds relief readability.
        private static Color SurfaceColor(int surface, float height)
        {
            Color c;
            switch ((BattlefieldDefinition.SurfaceType)surface)
            {
                case BattlefieldDefinition.SurfaceType.Road: c = new Color(0.45f, 0.38f, 0.28f); break;
                case BattlefieldDefinition.SurfaceType.Rock: c = new Color(0.42f, 0.40f, 0.37f); break;
                case BattlefieldDefinition.SurfaceType.Sand: c = new Color(0.62f, 0.55f, 0.38f); break;
                case BattlefieldDefinition.SurfaceType.Forest: c = new Color(0.22f, 0.30f, 0.16f); break;
                case BattlefieldDefinition.SurfaceType.Water: c = new Color(0.20f, 0.32f, 0.38f); break;
                case BattlefieldDefinition.SurfaceType.Ford: c = new Color(0.55f, 0.50f, 0.35f); break;
                case BattlefieldDefinition.SurfaceType.Dirt: c = new Color(0.40f, 0.32f, 0.22f); break;
                default: c = new Color(0.36f, 0.42f, 0.22f); break; // Grass
            }
            float tint = Mathf.Clamp(height * 0.02f, -0.06f, 0.08f);
            c.r += tint; c.g += tint; c.b += tint;
            c.a = 1f;
            return c;
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
            if (_mesh != null) Destroy(_mesh);
        }
    }
}