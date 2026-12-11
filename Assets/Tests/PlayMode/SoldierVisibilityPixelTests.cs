using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Presentation;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    public class SoldierVisibilityPixelTests
    {
        [TestCase(30f)]
        [TestCase(1f)]
        public void FormationBannerDoesNotMarkEmptySpaceBetweenSurvivors(float separation)
        {
            var root = new GameObject("Split formation banner");
            try
            {
                var boot = root.AddComponent<BattleBootstrap>();
                boot.StartNewBattle();
                var form = boot.Sim.FormationSystem.Formations[0];
                for (int i = 0; i < boot.Sim.Soldiers.Count; i++)
                    if (i != form.MemberStart + 1 && i != form.MemberStart + 2) boot.Sim.Soldiers.Kill(i);
                for (int s = 1; s <= 2; s++)
                {
                    int i = form.MemberStart + s;
                    boot.Sim.Soldiers.States[i] = (int)SoldierState.Fighting;
                    boot.Sim.Soldiers.Positions[i] = new Vector3(s == 1 ? -separation : separation, 0f, 0f);
                }
                var banner = boot.GetComponent<FormationBannerView>();
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(FormationBannerView).GetMethod("RebuildSnapshot", flags).Invoke(banner,
                    new object[] { boot.Sim.FormationSystem.Formations });
                var snapshots = (System.Collections.IList)typeof(FormationBannerView).GetField("_snaps", flags).GetValue(banner);
                Assert.AreEqual(1, snapshots.Count);
                var snapshot = snapshots[0];
                var bounds = (LiveBounds)snapshot.GetType().GetField("Bounds").GetValue(snapshot);
                float nearest = Mathf.Min(Vector3.Distance(bounds.Center, new Vector3(-separation, 0f, 0f)),
                    Vector3.Distance(bounds.Center, new Vector3(separation, 0f, 0f)));
                Assert.LessOrEqual(nearest, 2f, "Banner marks empty ground instead of surviving soldiers");
                if (separation <= 2f) Assert.AreEqual(Vector3.zero, bounds.Center, "Compact formation should retain its centered banner");
                Assert.AreEqual(2, bounds.Alive);
                Assert.AreEqual(Vector3.zero, boot.Sim.FormationLiveBounds(0).Center, "Visual anchor must not alter gameplay bounds");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ColorOnlyMarkersKeepTheirInstanceColorWithoutAtlasProperties()
        {
            var cameraObject = new GameObject("Marker camera");
            var target = new RenderTexture(96, 96, 24);
            var pixels = new Texture2D(96, 96, TextureFormat.RGB24, false);
            var material = new Material(Shader.Find("AncientWarfare/InstancedSoldier")) { enableInstancing = true };
            var mesh = SoldierMeshFactory.BuildInfantry();
            var previous = RenderTexture.active;
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.orthographic = true;
                camera.orthographicSize = 2f;
                camera.transform.position = new Vector3(0, 8, 0);
                camera.transform.rotation = Quaternion.Euler(90, 0, 0);
                camera.targetTexture = target;
                var properties = new MaterialPropertyBlock();
                properties.SetVectorArray("_Color", new[] { new Vector4(1, 0, 0, 1) });
                Graphics.DrawMeshInstanced(mesh, 0, material, new[] { Matrix4x4.identity }, 1, properties,
                    UnityEngine.Rendering.ShadowCastingMode.Off, false, 31, camera);
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 96, 96), 0, 0);
                pixels.Apply();
                int redPixels = 0;
                foreach (var pixel in pixels.GetPixels())
                    if (pixel.r > 0.08f && pixel.r > pixel.g * 2f && pixel.r > pixel.b * 2f) redPixels++;
                Assert.Greater(redPixels, 0, "Atlas shader ignored the red marker tint");
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(pixels);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(mesh);
            }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator MovingBodiesFollowTheirPositionsAcrossFrames()
        {
            var root = new GameObject("Moving visibility renderer") { layer = 31 };
            var cameraObject = new GameObject("Moving visibility camera");
            var target = new RenderTexture(512, 512, 24);
            var pixels = new Texture2D(512, 512, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = true;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.fieldOfView = 50f;
                camera.transform.rotation = Quaternion.Euler(55f, 35f, 0f);
                camera.transform.position = -(camera.transform.forward) * 40f;
                camera.targetTexture = target;
                var sim = new BattleSimulation();
                sim.Setup(new UnitDefinition(), new[]
                {
                    new FormationSpec { Team = 0, Color = Color.red,
                        Def = new UnitDefinition { UnitSize = 120, Files = 12 } }
                });
                var renderer = root.AddComponent<SoldierRenderer>();
                for (int frame = 0; frame < 8; frame++)
                {
                    yield return null;
                    for (int i = 0; i < sim.Soldiers.Count; i++)
                    {
                        var pos = new Vector3((i % 12 - 6) * 1.5f + frame, 0f, (i / 12 - 5) * 1.5f);
                        sim.Soldiers.Positions[i] = pos;
                        sim.Soldiers.PrevPositions[i] = pos;
                        sim.Soldiers.Facings[i] = frame * 0.6f;
                        sim.Soldiers.States[i] = i < frame * 3 ? (int)SoldierState.Dead : (int)SoldierState.Fighting;
                    }
                    renderer.RenderSim(sim, 0.5f);
                    yield return null;
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
                    pixels.Apply();
                    for (int i = frame * 3; i < sim.Soldiers.Count; i++)
                    {
                        var screen = camera.WorldToScreenPoint(sim.Soldiers.Positions[i] + Vector3.up * 0.85f);
                        int visible = 0;
                        for (int y = (int)screen.y - 4; y <= (int)screen.y + 4; y++)
                            for (int x = (int)screen.x - 4; x <= (int)screen.x + 4; x++)
                                if (pixels.GetPixel(x, y).r > 0.08f) visible++;
                        Assert.Greater(visible, 0, $"Body missing in frame {frame}, soldier {i}");
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(pixels);
            }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator OrderedBattleRendersThroughNormalFrameLoop()
        {
            var root = new GameObject("Ordered visibility battle");
            var target = new RenderTexture(1280, 720, 24);
            var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var boot = root.AddComponent<BattleBootstrap>();
                boot.StartNewBattle();
                boot.Camera.enabled = false;
                boot.GetComponent<SimpleBattleInput>().enabled = false;
                var camera = boot.Camera.GetComponent<Camera>();
                camera.targetTexture = target;
                boot.BeginBattle();
                var ids = new System.Collections.Generic.List<int>();
                for (int f = 0; f < boot.Sim.FormationSystem.Formations.Count; f++)
                    if (boot.Sim.FormationSystem.Formations[f].Team == 0) ids.Add(f);
                boot.SelectFormations(ids, false);
                boot.OrderMoveTo(new Vector3(20f, 0f, 0f));
                boot.Clock.GameSpeed = 0f;
                for (int frame = 0; frame < 60; frame++)
                {
                    for (int tick = 0; tick < 20; tick++) boot.Ticker.OnTick(0.05f);
                    yield return null;
                }
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                pixels.Apply();
                int visible = 0;
                foreach (var pixel in pixels.GetPixels())
                    if (pixel.r > 0.18f && pixel.r > pixel.g * 1.6f && pixel.r > pixel.b * 1.6f) visible++;
                var banner = boot.GetComponent<FormationBannerView>();
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(FormationBannerView).GetMethod("RebuildSnapshot", flags).Invoke(banner,
                    new object[] { boot.Sim.FormationSystem.Formations });
                var snapshots = (System.Collections.IList)typeof(FormationBannerView).GetField("_snaps", flags).GetValue(banner);
                Assert.Greater(snapshots.Count, 0);
                foreach (var snapshot in snapshots)
                {
                    int fid = (int)snapshot.GetType().GetField("Fid").GetValue(snapshot);
                    var bounds = (LiveBounds)snapshot.GetType().GetField("Bounds").GetValue(snapshot);
                    float nearest = float.PositiveInfinity;
                    var form = boot.Sim.FormationSystem.Formations[fid];
                    for (int i = form.MemberStart; i < form.MemberStart + form.MemberCount; i++)
                    {
                        if (!boot.Sim.Soldiers.IsAlive(i)) continue;
                        var delta = boot.Sim.Soldiers.Positions[i] - bounds.Center;
                        delta.y = 0f;
                        nearest = Mathf.Min(nearest, delta.magnitude);
                    }
                    Assert.LessOrEqual(nearest, 2f, $"Formation {fid} banner detached after pursuit");
                }
                Assert.Greater(visible, 100, "No visible Roman bodies after battle orders");
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(pixels);
            }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator MarchingArmyBodiesRemainAboveRenderedTerrainOnGrassland()
            => CheckMarchingArmyVisibility("grassland");

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator MarchingArmyBodiesRemainAboveRenderedTerrainAtRiver()
            => CheckMarchingArmyVisibility("river");

        private System.Collections.IEnumerator CheckMarchingArmyVisibility(string map)
        {
            // Instanced draw submissions stay active for the frame. Separate the baseline
            // capture from other rendering cases so their soldiers cannot enter it.
            yield return null;
            // 5 px per metre: at the 400 m field a 1024 target squeezed bodies down to a
            // couple of anti-aliased pixels and the darkest (river) ones fell under the
            // contrast threshold even though they rendered.
            const int Res = 2048;
            var root = new GameObject("March visibility battle");
            var cameraObject = new GameObject("March visibility camera");
            var target = new RenderTexture(Res, Res, 24);
            var pixels = new Texture2D(Res, Res, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var boot = root.AddComponent<BattleBootstrap>();
                boot.Map = map;
                boot.StartNewBattle();
                boot.enabled = false;
                boot.Camera.gameObject.SetActive(false);
                boot.Soldiers.gameObject.layer = 31;
                // Count the body itself. Bronze, iron and cloth can be darker than the
                // background, and the blob shadow must not count as a visible body.
                boot.Soldiers.ShadowColor = Color.clear;
                boot.Terrain.gameObject.layer = 31;
                var sim = boot.Sim;
                for (int fid = 0; fid < sim.FormationSystem.Formations.Count; fid++)
                {
                    var form = sim.FormationSystem.Formations[fid];
                    var goal = form.Anchor;
                    if (map == "river") goal.z = -goal.z;
                    else goal.x = -goal.x;
                    sim.EnqueueMove(fid, goal);
                }
                for (int tick = 0; tick < 600; tick++) sim.Tick(0.05f);
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.orthographic = true;
                // The whole battlefield must fit: a narrower overview silently drops
                // formations that only cross the river in Z and keep their far-flank X.
                camera.orthographicSize = sim.Services.Terrain.HalfExtent + 2f;
                camera.transform.position = new Vector3(0, 120, 0);
                camera.transform.rotation = Quaternion.Euler(90, 0, 0);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, Res, Res), 0, 0);
                pixels.Apply();
                var groundPixels = pixels.GetPixels();
                boot.Soldiers.RenderSim(sim, 0.5f);
                camera.Render();
                pixels.ReadPixels(new Rect(0, 0, Res, Res), 0, 0);
                pixels.Apply();
                var bodyPixels = pixels.GetPixels();
                var missing = new System.Collections.Generic.List<int>();
                int alive = 0;
                for (int i = 0; i < sim.Soldiers.Count; i++)
                {
                    if (!sim.Soldiers.IsAlive(i)) continue;
                    alive++;
                    var pos = Vector3.Lerp(sim.Soldiers.PrevPositions[i], sim.Soldiers.Positions[i], 0.5f);
                    var screen = camera.WorldToScreenPoint(pos);
                    int sx = (int)screen.x, sy = (int)screen.y;
                    bool visible = false;
                    // Keep the probe inside the render target: an off-screen soldier must
                    // fail as missing, not wrap a negative index into an unrelated pixel row.
                    if (sx >= 5 && sx < Res - 5 && sy >= 5 && sy < Res - 5)
                    {
                        for (int y = sy - 5; y <= sy + 5; y++)
                            for (int x = sx - 5; x <= sx + 5; x++)
                            {
                                int index = y * Res + x;
                                var delta = bodyPixels[index] - groundPixels[index];
                                if (Mathf.Max(Mathf.Abs(delta.r), Mathf.Abs(delta.g), Mathf.Abs(delta.b)) > 0.06f) visible = true;
                            }
                    }
                    if (!visible) missing.Add(i);
                }
                Debug.Log($"March visibility {map}: alive={alive}, missing={missing.Count}; ids={string.Join(",", missing)}");
                if (missing.Count > 0)
                {
                    var detail = new System.Text.StringBuilder();
                    foreach (int i in missing)
                    {
                        Vector3 p = sim.Soldiers.Positions[i];
                        Vector3 prev = sim.Soldiers.PrevPositions[i];
                        Vector3 drawn = Vector3.Lerp(prev, p, 0.5f);
                        Vector3 screen = camera.WorldToScreenPoint(drawn);
                        int sx = (int)screen.x, sy = (int)screen.y;
                        float maxDelta = 0f;
                        if (sx >= 5 && sx < Res - 5 && sy >= 5 && sy < Res - 5)
                            for (int yy = sy - 5; yy <= sy + 5; yy++)
                                for (int xx = sx - 5; xx <= sx + 5; xx++)
                                {
                                    var d = bodyPixels[yy * Res + xx] - groundPixels[yy * Res + xx];
                                    maxDelta = Mathf.Max(maxDelta, Mathf.Max(Mathf.Abs(d.r), Mathf.Max(Mathf.Abs(d.g), Mathf.Abs(d.b))));
                                }
                        detail.Append($"#{i} pos={p} ground={sim.Services.Terrain.SampleHeight(new Vector2(drawn.x, drawn.z)):F2} screen={screen} maxDelta={maxDelta:F3}; ");
                    }
                    Debug.LogWarning($"March visibility {map} missing detail: {detail}");
                }
                Assert.Greater(alive, 100);
                Assert.IsEmpty(missing, "Living bodies hidden by terrain");
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(pixels);
            }
        }

        [TestCase(436)]
        [TestCase(1200)]
        public void FullArmyRendersEveryLivingBodyAfterMovement(int count)
        {
            var root = new GameObject("Full army renderer") { layer = 31 };
            var cameraObject = new GameObject("Full army camera");
            var target = new RenderTexture(1024, 1024, 24);
            var pixels = new Texture2D(1024, 1024, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.orthographic = true;
                camera.orthographicSize = 55f;
                camera.transform.position = new Vector3(0, 100, 0);
                camera.transform.rotation = Quaternion.Euler(90, 0, 0);
                camera.targetTexture = target;
                var sim = new BattleSimulation();
                sim.Setup(new UnitDefinition(), new[]
                {
                    new FormationSpec { Team = 0, Color = Color.red,
                        Def = new UnitDefinition { UnitSize = count, Files = 35, UnitClass = UnitClass.Infantry } }
                });
                for (int i = 0; i < count; i++)
                {
                    var pos = new Vector3((i % 35 - 17) * 3f, 0f, (i / 35 - 17) * 3f);
                    sim.Soldiers.Positions[i] = pos;
                    sim.Soldiers.PrevPositions[i] = pos - Vector3.right * 0.1f;
                    sim.Soldiers.States[i] = (int)SoldierState.Moving;
                }
                var renderer = root.AddComponent<SoldierRenderer>();
                renderer.RenderSim(sim, 1f);
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1024, 1024), 0, 0);
                pixels.Apply();
                var missing = new System.Collections.Generic.List<int>();
                for (int i = 0; i < count; i++)
                {
                    Vector3 screen = camera.WorldToScreenPoint(sim.Soldiers.Positions[i]);
                    int visible = 0;
                    for (int y = (int)screen.y - 6; y <= (int)screen.y + 6; y++)
                        for (int x = (int)screen.x - 6; x <= (int)screen.x + 6; x++)
                            if (pixels.GetPixel(x, y).maxColorComponent > 0.08f) visible++;
                    if (visible == 0) missing.Add(i);
                }
                Assert.IsEmpty(missing, "Living body pixels missing at soldier indices: " + string.Join(",", missing));
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(pixels);
            }
        }

        [Test]
        public void MixedClassesRenderBodiesAtTheirSeparatePositions()
        {
            var root = new GameObject("Visibility renderer") { layer = 31 };
            var cameraObject = new GameObject("Visibility camera");
            var target = new RenderTexture(192, 192, 24);
            var pixels = new Texture2D(192, 192, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.orthographic = true;
                camera.orthographicSize = 5f;
                camera.transform.position = new Vector3(0, 10, 0);
                camera.transform.rotation = Quaternion.Euler(90, 0, 0);
                camera.targetTexture = target;
                var sim = new BattleSimulation();
                sim.Setup(new UnitDefinition(), new[]
                {
                    new FormationSpec { Team = 0, Anchor = new Vector3(-3, 0, 0), Def = new UnitDefinition { UnitSize = 1, Files = 1, UnitClass = UnitClass.Infantry } },
                    new FormationSpec { Team = 0, Anchor = Vector3.zero, Def = new UnitDefinition { UnitSize = 1, Files = 1, UnitClass = UnitClass.Cavalry } },
                    new FormationSpec { Team = 1, Anchor = new Vector3(3, 0, 0), Def = new UnitDefinition { UnitSize = 1, Files = 1, UnitClass = UnitClass.Archer } },
                });
                var renderer = root.AddComponent<SoldierRenderer>();
                renderer.Initialize();
                renderer.RenderSim(sim, 1f);
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 192, 192), 0, 0);
                pixels.Apply();
                for (int unit = 0; unit < 3; unit++)
                {
                    int visible = 0;
                    int center = 38 + unit * 58;
                    for (int y = 78; y < 115; y++)
                        for (int x = center - 12; x < center + 12; x++)
                            if (pixels.GetPixel(x, y).maxColorComponent > 0.08f) visible++;
                    Assert.Greater(visible, 0, "Body pixels missing for " + (UnitClass)unit);
                }
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(pixels);
            }
        }
    }
}
