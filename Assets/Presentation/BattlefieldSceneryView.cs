using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Data;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Static battlefield scenery. Every catalog structure is rebuilt once per map into one
    // combined mesh per material family (<=11 static draw calls total, zero per-frame cost).
    //
    // Indices 0..6 keep their exact original assignments (1 = Timber is test-pinned); indices
    // 7..10 add Rome II architectural variety: warm Roman plaster, ivory marble temples,
    // dark forged iron gate hardware, and Celtic thatch/earth ramparts.
    public class BattlefieldSceneryView : MonoBehaviour
    {
        public const string NodeName = "BattlefieldScenery";

        // Warm Mediterranean / Rome II architectural palette.
        private static readonly Color[] FamilyTints =
        {
            new Color(0.67f, 0.61f, 0.50f), // 0 Stone (travertine / limestone walls & towers)
            new Color(0.35f, 0.23f, 0.13f), // 1 Timber (weathered oak — test-pinned index!)
            new Color(0.24f, 0.31f, 0.14f), // 2 Foliage (Mediterranean olive / cypress / pine)
            new Color(0.45f, 0.42f, 0.38f), // 3 Rock (stratified crags)
            new Color(0.82f, 0.76f, 0.62f), // 4 Canvas (linen tents & market awnings)
            new Color(0.62f, 0.14f, 0.11f), // 5 Banner (Roman crimson standards)
            new Color(0.71f, 0.31f, 0.18f), // 6 Terracotta (Roman clay roof tiles)
            new Color(0.83f, 0.75f, 0.61f), // 7 Plaster (warm Mediterranean stucco domus/insulae)
            new Color(0.88f, 0.85f, 0.78f), // 8 Marble (ivory Capitolium temples & columns)
            new Color(0.22f, 0.22f, 0.24f), // 9 Iron (forged dark iron gate bands / portcullis)
            new Color(0.56f, 0.46f, 0.28f), // 10 Thatch (Celtic thatched roofs & earth berms)
            new Color(0.27f, 0.35f, 0.15f), // 11 Grass (non-shadow-casting full-field meadow ground cover)
        };

        // Maps each family index to _SceneryStyle in TerrainVertexColor.shader so trees never get
        // horizontal stone masonry bands and iron hardware gets metallic specular highlights.
        private static readonly float[] FamilyStyles =
        {
            0f, // Stone
            1f, // Timber
            2f, // Foliage
            3f, // Rock
            4f, // Canvas
            4f, // Banner
            5f, // Terracotta
            6f, // Plaster
            6f, // Marble
            7f, // Iron
            8f, // Thatch
            2f, // Grass
        };

        private readonly BattlefieldSceneryMeshBuilder _scenery = new BattlefieldSceneryMeshBuilder();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly List<GameObject> _nodes = new List<GameObject>();
        private readonly List<Mesh> _gateMeshes = new List<Mesh>();
        private readonly List<GameObject> _gateNodes = new List<GameObject>();
        private Material[] _materials;

        public void Rebuild(BattlefieldDefinition def, BattleTerrain terrain, TerrainEffects effects = null,
            WeatherState weather = null, HashSet<int> skipStructureIndices = null)
        {
            Clear();
            if (def == null || terrain == null) return;
            EnsureMaterials();
            for (int i = 0; i < _materials.Length; i++)
            {
                TerrainView.ApplyAtmosphere(_materials[i], weather);
                // Iron and marble stay true to material tone with gentler ground tint influence.
                Color tint = (i == 8 || i == 9)
                    ? Color.Lerp(Color.white, def.GroundTint, 0.45f)
                    : def.GroundTint;
                _materials[i].SetColor("_Color", FamilyTints[i] * tint);
            }

            _scenery.BuildStatic(def, terrain, effects);
            EmitFamilyNodes(_meshes, _nodes, "Scenery", FamilyName);
            _scenery.Clear();

            RebuildGatesOnly(def, terrain, skipStructureIndices);
        }

        // Fast-path mid-battle breach update: rebuilds only the 2-3 siege gatehouse meshes (<0.5 ms)
        // instead of re-generating walls, houses, trees, and 121k grass tufts on the main thread.
        public void RebuildGatesOnly(BattlefieldDefinition def, BattleTerrain terrain,
            HashSet<int> breachedIndices = null)
        {
            ClearGates();
            if (def == null || terrain == null) return;
            EnsureMaterials();
            _scenery.BuildGatesOnly(def, terrain, breachedIndices);
            EmitFamilyNodes(_gateMeshes, _gateNodes, "SceneryGate", f => "Gate" + FamilyName(f));
            _scenery.Clear();
        }

        private void EmitFamilyNodes(List<Mesh> meshOut, List<GameObject> nodeOut,
            string meshPrefix, System.Func<int, string> nodeName)
        {
            for (int f = 0; f < BattlefieldSceneryMeshBuilder.FamilyCount; f++)
            {
                if (_scenery.TriangleCount(f) == 0) continue;
                var mesh = _scenery.ToMesh(f, meshPrefix + f);
                meshOut.Add(mesh);

                var go = new GameObject(nodeName(f));
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _materials[f];
                // Ground-cover grass blades receive shadows without casting 3M+ shadow-cascade tris/frame!
                bool castsShadows = GameSettings.ShadowQualityLevel > 0
                    && f != BattlefieldSceneryMeshBuilder.GroundCover;
                mr.shadowCastingMode = castsShadows
                    ? ShadowCastingMode.On
                    : ShadowCastingMode.Off;
                mr.receiveShadows = GameSettings.ShadowQualityLevel > 0;
                nodeOut.Add(go);
            }
        }

        private void ClearGates()
        {
            for (int i = 0; i < _gateNodes.Count; i++)
                if (_gateNodes[i] != null) Destroy(_gateNodes[i]);
            _gateNodes.Clear();
            for (int i = 0; i < _gateMeshes.Count; i++)
                if (_gateMeshes[i] != null) Destroy(_gateMeshes[i]);
            _gateMeshes.Clear();
        }

        public void Clear()
        {
            ClearGates();
            for (int i = 0; i < _nodes.Count; i++)
                if (_nodes[i] != null) Destroy(_nodes[i]);
            _nodes.Clear();
            for (int i = 0; i < _meshes.Count; i++)
                if (_meshes[i] != null) Destroy(_meshes[i]);
            _meshes.Clear();
            _scenery.Clear();
        }

        private void OnDestroy()
        {
            Clear();
            if (_materials != null)
                for (int i = 0; i < _materials.Length; i++)
                    if (_materials[i] != null) Destroy(_materials[i]);
            _materials = null;
        }

        private void EnsureMaterials()
        {
            if (_materials != null) return;
            var shader = Shader.Find("AncientWarfare/TerrainVertexColor");
            if (shader == null) shader = Shader.Find("Legacy Shaders/Diffuse");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) return;

            _materials = new Material[FamilyTints.Length];
            for (int f = 0; f < FamilyTints.Length; f++)
            {
                var m = new Material(shader);
                if (m.HasProperty("_GroundDetail")) m.SetFloat("_GroundDetail", 0f);
                if (m.HasProperty("_SceneryStyle")) m.SetFloat("_SceneryStyle", FamilyStyles[f]);
                if (m.HasProperty("_Color")) m.SetColor("_Color", FamilyTints[f]);
                if (m.HasProperty("_FallbackColor")) m.SetColor("_FallbackColor", FamilyTints[f]);
                _materials[f] = m;
            }
        }

        private static string FamilyName(int f)
        {
            switch (f)
            {
                case 0: return "SceneryStone";
                case 1: return "SceneryTimber";
                case 2: return "SceneryFoliage";
                case 3: return "SceneryRock";
                case 4: return "SceneryCanvas";
                case 5: return "SceneryBanner";
                case 6: return "SceneryTerracotta";
                case 7: return "SceneryPlaster";
                case 8: return "SceneryMarble";
                case 9: return "SceneryIron";
                case 10: return "SceneryThatch";
                default: return "SceneryGrass";
            }
        }
    }
}
