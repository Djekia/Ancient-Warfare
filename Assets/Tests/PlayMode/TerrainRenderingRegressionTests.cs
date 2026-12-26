using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;
using AncientWarfare.Presentation;

namespace AncientWarfare.Tests
{
    // Regression tests for the terrain repair: (1) BuildMesh must produce a full-extent, finite,
    // full-grid, up-wound mesh by deriving world coordinates directly from HalfExtent and
    // the grid size (not stale BattleTerrain internal metrics); (2) repeated Build calls must
    // cleanly rebind a fresh mesh to BOTH the MeshFilter and the MeshCollider, retire the old
    // mesh only afterward, and keep the renderer enabled; (3) the camera's close-zoom ground
    // clamp must keep it above the sampled terrain clearance (no underground "transparent" dips).
    public class TerrainRenderingRegressionTests
    {
        private readonly List<GameObject> _owned = new List<GameObject>();

        [TearDown]
        public void Cleanup()
        {
            for (int i = 0; i < _owned.Count; i++)
                if (_owned[i] != null) UnityEngine.Object.Destroy(_owned[i]);
            _owned.Clear();
        }

        private static bool Finite(float x)
        {
            return !float.IsNaN(x) && !float.IsInfinity(x);
        }

        private static BattleTerrain MakeTerrain(int seed = 7)
        {
            var t = new BattleTerrain(); // full terrain grid (HalfExtent 200, 401 wide)
            t.GenerateHills(seed, 2f);
            return t;
        }

        private static Mesh LastBuiltMesh(TerrainView view)
        {
            return (Mesh)typeof(TerrainView).GetField("_mesh",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(view);
        }

        [TestCase("grassland")]
        [TestCase("mountain")]
        [TestCase("river")]
        [TestCase("forest")]
        public void MovingEnemyHoverSword_DoesNotTransformBattlefield(string map)
        {
            var root = new GameObject("Hover transform regression");
            _owned.Add(root);
            var boot = root.AddComponent<BattleBootstrap>();
            boot.Map = map;
            boot.StartNewBattle();
            boot.Camera.enabled = false;
            var hover = boot.GetComponent<EnemyHoverView>();
            var sword = (SpriteRenderer)typeof(EnemyHoverView).GetField("_sword",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(hover);
            Assert.IsNotNull(sword);

            Matrix4x4 terrainMatrix = boot.Terrain.transform.localToWorldMatrix;
            Matrix4x4 cameraMatrix = boot.Camera.transform.localToWorldMatrix;
            Bounds terrainBounds = boot.Terrain.GetComponent<MeshRenderer>().bounds;
            Vector3 soldierPosition = boot.Sim.Soldiers.Positions[0];
            var mesh = boot.Terrain.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] vertices = mesh.vertices;

            sword.transform.position = new Vector3(36f, 4f, 10f);
            sword.transform.rotation = Quaternion.Euler(55f, 30f, 0f);
            sword.transform.localScale = new Vector3(0.76f, 0.76f, 1f);
            sword.enabled = true;

            Assert.AreEqual(Vector3.zero, root.transform.position, "Hover icon moved the battle root");
            Assert.AreEqual(Quaternion.identity, root.transform.rotation, "Hover icon rotated the battle root");
            Assert.AreEqual(Vector3.one, root.transform.localScale, "Hover icon scaled the battle root");
            Assert.AreEqual(terrainMatrix, boot.Terrain.transform.localToWorldMatrix);
            Assert.AreEqual(cameraMatrix, boot.Camera.transform.localToWorldMatrix);
            Assert.AreEqual(terrainBounds, boot.Terrain.GetComponent<MeshRenderer>().bounds);
            Assert.AreSame(mesh, boot.Terrain.Collider.sharedMesh);
            CollectionAssert.AreEqual(vertices, mesh.vertices);
            Assert.AreEqual(soldierPosition, boot.Sim.Soldiers.Positions[0]);
        }

        [Test]
        public void FriendlyHoverRingHighlightsOnlyUnselectedOwnFormation()
        {
            var root = new GameObject("Friendly hover regression");
            _owned.Add(root);
            var boot = root.AddComponent<BattleBootstrap>();
            boot.StartNewBattle();
            boot.Camera.enabled = false;

            var hover = boot.GetComponent<FriendlyHoverView>();
            Assert.IsNotNull(hover, "Battle setup must create the friendly hover view");
            var ring = (LineRenderer)typeof(FriendlyHoverView).GetField("_ring",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(hover);
            var refresh = typeof(FriendlyHoverView).GetMethod("Refresh",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var hovered = (int)typeof(FriendlyHoverView).GetField("_hovered",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(hover);
            Assert.IsNotNull(ring);
            Assert.IsNotNull(refresh);

            int fid = -1;
            var forms = boot.Sim.FormationSystem.Formations;
            for (int i = 0; i < forms.Count; i++)
            {
                if (boot.IsPlayerTeam(forms[i].Team) && boot.Sim.AliveCount(i) > 0)
                {
                    fid = i;
                    break;
                }
            }
            Assert.GreaterOrEqual(fid, 0, "Battle must contain a living player formation");

            LiveBounds bounds = boot.Sim.FormationLiveBounds(fid);
            refresh.Invoke(hover, new object[] { bounds.Center });

            hovered = (int)typeof(FriendlyHoverView).GetField("_hovered",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(hover);
            Assert.AreEqual(fid, hovered);
            Assert.IsTrue(ring.enabled, "Hovering an unselected own formation must show its ring");
            Assert.AreEqual(48, ring.positionCount);
            float expectedRadius = Mathf.Max(1.2f, bounds.Radius + 0.25f);
            for (int i = 0; i < ring.positionCount; i++)
            {
                Vector3 p = ring.GetPosition(i);
                float radius = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(bounds.Center.x, bounds.Center.z));
                Assert.AreEqual(expectedRadius, radius, 0.01f);
            }
            Assert.AreEqual(Vector3.zero, root.transform.position, "Hover ring moved the battle root");
            Assert.AreEqual(Quaternion.identity, root.transform.rotation, "Hover ring rotated the battle root");
            Assert.AreEqual(Vector3.one, root.transform.localScale, "Hover ring scaled the battle root");

            boot.SelectFormation(fid);
            refresh.Invoke(hover, new object[] { bounds.Center });
            hovered = (int)typeof(FriendlyHoverView).GetField("_hovered",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(hover);
            Assert.AreEqual(-1, hovered, "The selected formation already has its selection ring");
            Assert.IsFalse(ring.enabled);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FreshBattleRestoresDefaultCameraPose(bool changeMap)
        {
            var root = new GameObject("Camera reset regression");
            _owned.Add(root);
            var boot = root.AddComponent<BattleBootstrap>();
            boot.StartNewBattle();
            boot.Camera.enabled = false;
            var apply = typeof(RtsCamera).GetMethod("ApplyTransform", BindingFlags.NonPublic | BindingFlags.Instance);
            apply.Invoke(boot.Camera, null);
            Quaternion initialRotation = boot.Camera.transform.rotation;
            boot.Camera.Yaw = 145f;
            boot.Camera.Pitch = 70f;
            boot.Camera.Distance = 115f;
            boot.Camera.FocusOn(new Vector3(35f, 0f, -25f));
            for (int i = 0; i < 120; i++) apply.Invoke(boot.Camera, null);
            Vector3 draggedPosition = boot.Camera.transform.position;
            if (changeMap)
            {
                boot.ReturnToMenu();
                boot.StartConfiguredBattle("rome", "", "carthage", "", "river", -1);
            }
            else boot.Restart();

            // A fresh battle frames the player's own deployment zone from the default angle; it
            // must never inherit the dragged pose.
            Vector2 zone = boot.PlayerDeploymentCenter;
            Vector2 half = boot.MapDef.DeploymentHalfExtent;
            Assert.Less(Quaternion.Angle(initialRotation, boot.Camera.transform.rotation), 0.01f,
                "New deployment inherited the previous camera rotation");
            Assert.AreEqual(0f, boot.Camera.Yaw);
            Assert.AreEqual(55f, boot.Camera.Pitch);
            Assert.AreEqual(new Vector3(zone.x, 0f, zone.y), boot.Camera.Focus);
            Assert.AreEqual(
                Mathf.Clamp(Mathf.Max(half.x, half.y) * 2.3f, boot.Camera.MinDistance, boot.Camera.MaxDistance),
                boot.Camera.Distance, 0.001f);
            apply.Invoke(boot.Camera, null);
            Assert.Greater(Vector3.Distance(draggedPosition, boot.Camera.transform.position), 5f,
                "New deployment inherited the previous camera position");
        }

        [Test]
        public void ResumePreservesCameraPose()
        {
            var root = new GameObject("Camera resume regression");
            _owned.Add(root);
            var boot = root.AddComponent<BattleBootstrap>();
            boot.StartNewBattle();
            boot.Camera.enabled = false;
            boot.Camera.Yaw = 145f;
            boot.Camera.Distance = 85f;
            boot.Camera.FocusOn(new Vector3(15f, 0f, -10f));
            boot.Camera.AdvanceFocusTween(1f); // the Rome II camera glides; land the jump before capturing the pose
            var apply = typeof(RtsCamera).GetMethod("ApplyTransform", BindingFlags.NonPublic | BindingFlags.Instance);
            for (int i = 0; i < 120; i++) apply.Invoke(boot.Camera, null);
            var position = boot.Camera.transform.position;
            var rotation = boot.Camera.transform.rotation;
            boot.ReturnToMenu();
            boot.ResumeBattle();
            Assert.AreEqual(145f, boot.Camera.Yaw);
            Assert.AreEqual(85f, boot.Camera.Distance);
            Assert.AreEqual(new Vector3(15f, 0f, -10f), boot.Camera.Focus);
            Assert.AreEqual(position, boot.Camera.transform.position);
            Assert.AreEqual(rotation, boot.Camera.transform.rotation);
        }

        [Test]
        public void BuildMesh_DimensionsExtentsNormals_AreFullFiniteStandardGrid()
        {
            var terrain = MakeTerrain();
            var fx = new TerrainEffects();
            var mesh = TerrainView.BuildMesh(terrain, fx);

            int n = terrain.GridSize;
            Assert.AreEqual(n * n, mesh.vertexCount, "full terrain grid");
            Assert.AreEqual((n - 1) * (n - 1) * 6, mesh.triangles.Length, "triangle index count");

            // Full extents derived from HalfExtent (world spans [-half,half]).
            float half = terrain.HalfExtent;
            Assert.AreEqual(half, mesh.bounds.extents.x, 1e-4f, "extent.x");
            Assert.AreEqual(half, mesh.bounds.extents.z, 1e-4f, "extent.z");
            Assert.AreEqual(-half, mesh.bounds.min.x, 1e-4f, "min.x");
            Assert.AreEqual(-half, mesh.bounds.min.z, 1e-4f, "min.z");
            Assert.AreEqual(half, mesh.bounds.max.x, 1e-4f, "max.x");
            Assert.AreEqual(half, mesh.bounds.max.z, 1e-4f, "max.z");

            var verts = mesh.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                Assert.IsTrue(Finite(verts[i].x), $"v{i}.x");
                Assert.IsTrue(Finite(verts[i].y), $"v{i}.y");
                Assert.IsTrue(Finite(verts[i].z), $"v{i}.z");
            }

            var norms = mesh.normals;
            Assert.AreEqual(verts.Length, norms.Length, "one normal per vertex");
            for (int i = 0; i < norms.Length; i++)
            {
                Assert.IsTrue(Finite(norms[i].x), $"n{i}.x");
                Assert.IsTrue(Finite(norms[i].y), $"n{i}.y");
                Assert.IsTrue(Finite(norms[i].z), $"n{i}.z");
                Assert.AreEqual(1f, norms[i].magnitude, 1e-2f, $"n{i} must be unit");
            }
        }

        [Test]
        public void BuildMesh_ChangedExtentDoesNotReuseOldCellSpacing()
        {
            var terrain = MakeTerrain();
            terrain.HalfExtent = 42f;
            var mesh = TerrainView.BuildMesh(terrain, null);
            try
            {
                Assert.AreEqual(-42f, mesh.bounds.min.x, 0.001f);
                Assert.AreEqual(42f, mesh.bounds.max.x, 0.001f);
                Assert.AreEqual(-42f, mesh.bounds.min.z, 0.001f);
                Assert.AreEqual(42f, mesh.bounds.max.z, 0.001f);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void CameraClampUsesReplacementBattleTerrain()
        {
            var root = new GameObject("Camera map replacement");
            _owned.Add(root);
            var boot = root.AddComponent<BattleBootstrap>();
            var first = new BattleTerrain();
            var second = new BattleTerrain();
            for (int i = 0; i < first.Heights.Length; i++)
            {
                first.Heights[i] = 10f;
                second.Heights[i] = 20f;
            }
            boot.Sim.Services.Terrain = first;
            Assert.AreEqual(11.5f, boot.Camera.ClampAboveGround(Vector3.zero).y, 0.001f);
            boot.Sim.Services.Terrain = second;
            Assert.AreEqual(21.5f, boot.Camera.ClampAboveGround(Vector3.zero).y, 0.001f);
        }

        [Test]
        public void BuildMesh_Winding_AllTrianglesFaceUp()
        {
            var terrain = MakeTerrain();
            var fx = new TerrainEffects();
            var mesh = TerrainView.BuildMesh(terrain, fx);
            var verts = mesh.vertices;
            int[] tris = mesh.triangles;
            Assert.GreaterOrEqual(tris.Length, 6);
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 a = verts[tris[i]];
                Vector3 b = verts[tris[i + 1]];
                Vector3 c = verts[tris[i + 2]];
                Vector3 nrm = Vector3.Cross(b - a, c - a);
                Assert.Greater(nrm.y, 0f, $"tri {i / 3} must be front-facing up (CCW from above)");
            }
        }

        [Test]
        public void RepeatedBuild_ColliderReboundToNewMesh_RendererEnabled()
        {
            var go = new GameObject("TerrainViewUnderTest");
            _owned.Add(go);
            var view = go.AddComponent<TerrainView>();
            var terrain = MakeTerrain();
            var fx = new TerrainEffects();

            view.Build(terrain, fx);
            var first = LastBuiltMesh(view);
            Assert.IsNotNull(first);
            Assert.AreSame(first, view.Collider.sharedMesh, "first build must wire the collider");

            view.Build(terrain, fx);
            var second = LastBuiltMesh(view);
            Assert.AreNotSame(first, second, "second build must produce a fresh mesh");
            Assert.AreSame(second, view.Collider.sharedMesh, "collider must follow the new mesh");
            Assert.AreSame(second, go.GetComponent<MeshFilter>().sharedMesh, "filter must follow the new mesh");

            var mr = go.GetComponent<MeshRenderer>();
            Assert.IsNotNull(mr, "renderer must exist");
            Assert.IsTrue(mr.enabled, "renderer must stay enabled after rebuild");
        }

        [Test]
        public void CameraCloseZoom_ClampsAboveGroundClearance_WithoutLoweringAboveGround()
        {
            var go = new GameObject("CameraUnderTest");
            _owned.Add(go);
            var cam = go.AddComponent<RtsCamera>();
            cam.GroundClearance = 1.5f;
            var terrain = MakeTerrain();

            cam.Focus = Vector3.zero;

            // A camera position forced underground on the hillfield must be lifted above clearance.
            var underground = new Vector3(5f, -5f, 5f);
            float groundUnderCam = terrain.SampleHeight(new Vector2(underground.x, underground.z));
            var lifted = cam.ClampAboveGround(underground, terrain);
            Assert.GreaterOrEqual(lifted.y, groundUnderCam + cam.GroundClearance - 1e-3f,
                "camera must sit at least GroundClearance above the sampled terrain");
            Assert.AreEqual(underground.x, lifted.x, 1e-4f, "x unchanged");
            Assert.AreEqual(underground.z, lifted.z, 1e-4f, "z unchanged");

            // An already-above camera must never be pushed down.
            float aboveGround = terrain.SampleHeight(new Vector2(-8f, -8f)) + cam.GroundClearance + 10f;
            var above = new Vector3(-8f, aboveGround, -8f);
            var stay = cam.ClampAboveGround(above, terrain);
            Assert.AreEqual(above.y, stay.y, 1e-3f, "already-above camera must not be lowered");
        }

        // Non-origin structures expose offsets mistakenly used as beam endpoints.
        [TestCase(BattlefieldDefinition.Structure.StructureKind.Fence)]
        [TestCase(BattlefieldDefinition.Structure.StructureKind.Bridge)]
        [TestCase(BattlefieldDefinition.Structure.StructureKind.Barricade)]
        public void SceneryTimberBeams_StayWithinLocalBoxAtStructurePosition(
            BattlefieldDefinition.Structure.StructureKind kind)
        {
            var terrain = new BattleTerrain();
            terrain.SetFlat(); // flat ground at y=0

            var def = new BattlefieldDefinition();
            var s = new BattlefieldDefinition.Structure
            {
                Kind = kind,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = new Vector2(12f, 14f),
                RectHalfExtent = new Vector2(2f, 2f),
                Height = 1.4f,
            };
            def.Structures.Add(s);

            const int Timber = 1;
            var builder = new BattlefieldSceneryMeshBuilder();
            builder.Build(def, terrain);
            var mesh = builder.ToMesh(Timber, "TimberSceneryRegression");
            try
            {
                Assert.Greater(mesh.vertexCount, 0, kind + " must emit timber geometry");
                var verts = mesh.vertices;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 v = verts[i];
                    Assert.IsTrue(Finite(v.x) && Finite(v.y) && Finite(v.z), $"v{i} must be finite");
                    Assert.IsTrue(v.x >= 7f && v.x <= 17f, $"v{i}.x={v.x} must sit in x box");
                    Assert.IsTrue(v.z >= 9f && v.z <= 19f, $"v{i}.z={v.z} must sit in z box");
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void Grassland_StructuresStayGroundedOnSlopes_AndGrassAndTreesSpanPlayableArea()
        {
            var def = BattlefieldCatalog.Get("grassland");
            Assert.IsNotNull(def);
            var bundle = BattlefieldBuilder.Build(def);
            var builder = new BattlefieldSceneryMeshBuilder();
            builder.Build(def, bundle.Terrain, bundle.Effects);

            // 1) Non-shadow-casting GroundCover grass must cover all 4 quadrants AND deployment zones.
            Assert.Greater(builder.VertexCount(BattlefieldSceneryMeshBuilder.GroundCover), 1000,
                "grassland must emit ground-cover grass");
            var grassMesh = builder.ToMesh(BattlefieldSceneryMeshBuilder.GroundCover, "GrassCheck");
            try
            {
                bool hasWestDeploy = false, hasEastDeploy = false, hasFarNorth = false, hasFarSouth = false;
                var verts = grassMesh.vertices;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 v = verts[i];
                    if (v.x < -110f && Mathf.Abs(v.z) < 60f) hasWestDeploy = true;
                    if (v.x > 110f && Mathf.Abs(v.z) < 60f) hasEastDeploy = true;
                    if (v.z > 140f) hasFarNorth = true;
                    if (v.z < -140f) hasFarSouth = true;
                }
                Assert.IsTrue(hasWestDeploy, "grass must cover west deployment playable area");
                Assert.IsTrue(hasEastDeploy, "grass must cover east deployment playable area");
                Assert.IsTrue(hasFarNorth, "grass must extend to far north playable border");
                Assert.IsTrue(hasFarSouth, "grass must extend to far south playable border");
            }
            finally { Object.DestroyImmediate(grassMesh); }

            // 2) Trees must span far flanks/borders across the playable area (not just center).
            int outerTrees = 0;
            foreach (var s in def.Structures)
            {
                if (s.Kind == BattlefieldDefinition.Structure.StructureKind.Tree
                    && (Mathf.Abs(s.Position.x) > 130f || Mathf.Abs(s.Position.y) > 120f))
                    outerTrees++;
            }
            Assert.GreaterOrEqual(outerTrees, 15, "grassland must scatter trees across outer playable flanks/borders");

            // 3) Steep-slope grounding check: Shrine, Camp, Tent, and House must embed below local terrain.
            var slopeTerrain = new BattleTerrain();
            for (int gz = 0; gz < slopeTerrain.GridSize; gz++)
            for (int gx = 0; gx < slopeTerrain.GridSize; gx++)
                slopeTerrain.Heights[gz * slopeTerrain.GridSize + gx] = gx * 0.25f; // steady hillside slope

            var slopeDef = new BattlefieldDefinition { Id = "slopetest", BaseSurface = BattlefieldDefinition.SurfaceType.Grass };
            slopeDef.Structures.Add(new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Shrine,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = new Vector2(0f, 0f), RectHalfExtent = new Vector2(3f, 2.5f), Height = 4.5f,
            });
            slopeDef.Structures.Add(new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Camp,
                Shape = BattlefieldDefinition.Structure.StructureShape.Circle,
                Position = new Vector2(20f, 0f), Radius = 4.5f, Height = 2.6f,
            });

            var slopeBuilder = new BattlefieldSceneryMeshBuilder();
            slopeBuilder.BuildStatic(slopeDef, slopeTerrain, null);
            var stoneMesh = slopeBuilder.ToMesh(0, "SlopeStone");
            try
            {
                float minDownhillY = slopeTerrain.SampleHeight(new Vector2(-3f, 0f));
                float minVertY = float.PositiveInfinity;
                foreach (var v in stoneMesh.vertices)
                    if (v.y < minVertY) minVertY = v.y;
                Assert.LessOrEqual(minVertY, minDownhillY,
                    "shrine foundation must sink at/below lowest downhill terrain corner");
            }
            finally { Object.DestroyImmediate(stoneMesh); }
        }

        [Test]
        public void FloatingSpearAndPhalangiteUnits_ComputeGroundOffset_GroundsSandalSoles()
        {
            static float ReadAssetOffset(string unitName)
            {
                var asset = Resources.Load<TextAsset>("Units/" + unitName);
                Assert.IsNotNull(asset, $"missing unit asset Units/{unitName}");
                using var br = new System.IO.BinaryReader(new System.IO.MemoryStream(asset.bytes, false));
                uint magic = br.ReadUInt32();
                bool textured = magic == 0x324D5741u;
                br.ReadByte(); br.ReadByte(); br.ReadByte();
                int count = br.ReadUInt16();
                br.ReadInt32();
                var pos = new Vector3[count];
                var nrm = new Vector3[count];
                for (int i = 0; i < count; i++)
                {
                    pos[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    nrm[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    if (textured) { br.ReadSingle(); br.ReadSingle(); }
                    br.ReadUInt32();
                }
                Resources.UnloadAsset(asset);
                return UnitModelRenderer.ComputeGroundOffset(pos, nrm);
            }

            foreach (var phalangite in new[] { "epirote_phalangite", "molossian_guard", "ptolemaic_phalangite", "seleucid_phalangite" })
                Assert.AreEqual(0.195f, ReadAssetOffset(phalangite), 0.01f, $"{phalangite} soles must be grounded");

            foreach (var hoplite in new[] { "hoplite", "corinthian_hoplite", "machimoi", "pyrrhus", "ptolemy" })
                Assert.AreEqual(0.125f, ReadAssetOffset(hoplite), 0.01f, $"{hoplite} soles must be grounded");

            foreach (var grounded in new[] { "legionary", "equites", "war_elephant", "companion_cavalry" })
                Assert.AreEqual(0f, ReadAssetOffset(grounded), 0.001f, $"{grounded} is already grounded");
        }

        [Test]
        public void SkyDome_BuildsSunCloudsAndSeamlessHorizonAtmosphere()
        {
            var go = new GameObject("SkyHorizonUnderTest");
            _owned.Add(go);
            var view = go.AddComponent<TerrainView>();
            var terrain = MakeTerrain();
            var fx = new TerrainEffects();
            var map = BattlefieldCatalog.Get("grassland");
            var weather = WeatherState.MakePreset(WeatherState.Preset.Clear);
            weather.TimeOfDay = 11.5f;

            view.Build(terrain, fx, map, weather);

            var sky = go.transform.Find("BattleSkyDome");
            var sun = go.transform.Find("BattleSun");
            var clouds = go.transform.Find("BattleClouds");
            Assert.IsNotNull(sky, "sky dome child must exist");
            Assert.IsNotNull(sun, "sun disc child must exist");
            Assert.IsNotNull(clouds, "clouds child must exist");
            Assert.Greater(sun.GetComponent<MeshFilter>().sharedMesh.vertexCount, 24, "sun mesh must have concentric disc rings");
            Assert.Greater(clouds.GetComponent<MeshFilter>().sharedMesh.vertexCount, 200, "cloud layer must contain soft puff clusters");

            var mat = go.GetComponent<MeshRenderer>().sharedMaterial;
            if (mat != null && mat.HasProperty("_AirColor"))
            {
                Color expected = TerrainView.ComputeHorizonColor(weather);
                Color actual = mat.GetColor("_AirColor");
                Assert.AreEqual(expected.r, actual.r, 0.01f, "terrain horizon haze must match sky horizon red");
                Assert.AreEqual(expected.g, actual.g, 0.01f, "terrain horizon haze must match sky horizon green");
                Assert.AreEqual(expected.b, actual.b, 0.01f, "terrain horizon haze must match sky horizon blue");
            }
        }

        [Test]
        public void ResultScreenView_ButtonsDoNotOverlapTableFooter()
        {
            var type = System.Type.GetType("AncientWarfare.UI.ResultScreenView, AncientWarfare.UI");
            Assert.IsNotNull(type, "ResultScreenView type must resolve");
            var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            float panelH = (float)type.GetField("PanelHeight", flags).GetRawConstantValue();
            float footerBottom = (float)type.GetField("FooterBottomY", flags).GetRawConstantValue();
            float buttonY = (float)type.GetField("ButtonY", flags).GetRawConstantValue();
            float buttonH = (float)type.GetField("ButtonHeight", flags).GetRawConstantValue();

            Assert.GreaterOrEqual(buttonY - footerBottom, 24f,
                $"ResultScreenView buttons (y={buttonY}) must sit well below table footer (yMax={footerBottom})");
            Assert.Less(buttonY + buttonH, panelH - 16f,
                $"ResultScreenView buttons (yMax={buttonY + buttonH}) must fit comfortably inside panel (h={panelH})");
        }
    }
}
