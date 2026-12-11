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
    }
}
