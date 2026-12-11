using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Data;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Static battlefield scenery. Every catalog structure is rebuilt once per map into a small
    // number of combined meshes, one per material family (sandstone / timber / foliage / rock),
    // so the whole battlefield draws in four calls with no per-soldier and no per-frame cost.
    //
    // Presentation only. The sim keeps its own structure list; this view never changes
    // passability and adds no colliders, so ground raycasts still hit only the terrain mesh.
    //
    // Geometry matches the sim blockers exactly: a circle structure fills its blocker circle,
    // a rect structure fills its blocker rectangle. Bridge decks follow the sampled ground
    // height so troops that wade a passable ford are never floating under or clipped by a deck.
    public class BattlefieldSceneryView : MonoBehaviour
    {
        public const string NodeName = "BattlefieldScenery";

        // Warm, tactile palette: sandstone, weathered timber, olive foliage, warm grey rock,
        // sun-bleached canvas, muted banner red, and Mediterranean terracotta roof tiles.
        private static readonly Color[] FamilyTints =
        {
            new Color(0.66f, 0.60f, 0.48f),
            new Color(0.34f, 0.22f, 0.12f),
            new Color(0.235f, 0.30f, 0.135f),
            new Color(0.44f, 0.415f, 0.375f),
            new Color(0.80f, 0.74f, 0.60f),
            new Color(0.58f, 0.16f, 0.12f),
            new Color(0.68f, 0.30f, 0.17f),
        };

        private readonly BattlefieldSceneryMeshBuilder _scenery = new BattlefieldSceneryMeshBuilder();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly List<GameObject> _nodes = new List<GameObject>();
        private Material[] _materials;

        // Rebuild the scenery for one map. Old nodes and meshes are destroyed first, so a
        // restart replaces the battlefield instead of stacking another copy on top of it.
        public void Rebuild(BattlefieldDefinition def, BattleTerrain terrain, TerrainEffects effects = null,
            WeatherState weather = null, HashSet<int> skipStructureIndices = null)
        {
            Clear();
            if (def == null || terrain == null) return;
            EnsureMaterials();
            for (int i = 0; i < _materials.Length; i++)
            {
                TerrainView.ApplyAtmosphere(_materials[i], weather);
                _materials[i].SetColor("_Color", FamilyTints[i] * def.GroundTint);
            }

            _scenery.Build(def, terrain, effects, skipStructureIndices);
            for (int f = 0; f < BattlefieldSceneryMeshBuilder.FamilyCount; f++)
            {
                if (_scenery.TriangleCount(f) == 0) continue;
                var mesh = _scenery.ToMesh(f, "Scenery" + f);
                _meshes.Add(mesh);

                var go = new GameObject(FamilyName(f));
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _materials[f];
                // Scenery is static and merged into six draws, so it can afford to cast real
                // shadows now that the terrain shader samples them. This gives walls, towers and
                // trees a moving light direction across the enlarged field without per-object
                // renderer cost.
                mr.shadowCastingMode = GameSettings.ShadowQualityLevel > 0
                    ? ShadowCastingMode.On
                    : ShadowCastingMode.Off;
                mr.receiveShadows = GameSettings.ShadowQualityLevel > 0;
                _nodes.Add(go);
            }
            _scenery.Clear();
        }

        // Remove every scenery node and mesh. Materials stay pooled for the next rebuild.
        public void Clear()
        {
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

        // ---- materials -----------------------------------------------------

        private void EnsureMaterials()
        {
            if (_materials != null) return;
            // The custom terrain shader reads vertex colours and is always included in player
            // builds, so the baked per-vertex shading survives a stripped build.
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
                default: return "SceneryTerracotta";
            }
        }
    }
}
