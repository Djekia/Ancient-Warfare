using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using AncientWarfare.Data;
using AncientWarfare.Presentation;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    // Renders one overview image per battlefield through the real terrain, scenery and soldier
    // renderers and writes it to Logs/MapPreviews. The images are a delivery aid (they show the
    // maps without needing a foreground window); the assertions are the guard rails: every map
    // renders a full field (no blank background where ground should be, no error-shaded
    // surfaces) and carries the man-made landmarks.
    //
    // Each battle is built in its own throwaway scene so objects other tests leave in the shared
    // scene (another map's water plane, highlight boxes) cannot cover the terrain. A layer mask is
    // deliberately not used: instanced ground cover and foliage submit on their own cached layer.
    public class MapPreviewTests
    {
        private static readonly Color Background = new Color(0.62f, 0.68f, 0.78f);

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator EveryBattlefieldRendersAnOverview()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "MapPreviews"));
            Directory.CreateDirectory(dir);
            const int width = 1280, height = 720;
            Scene originalScene = SceneManager.GetActiveScene();

            foreach (var def in BattlefieldCatalog.AllBattlefields())
            {
                var root = new GameObject("Map preview " + def.Id);
                var cameraObject = new GameObject("Map preview camera");
                Scene previewScene = SceneManager.CreateScene("MapPreview_" + def.Id);
                RenderTexture target = null;
                Texture2D pixels = null;
                try
                {
                    int camps = 0, palisades = 0, houses = 0, tents = 0;
                    foreach (var s in def.Structures)
                    {
                        if (s.Kind == BattlefieldDefinition.Structure.StructureKind.Camp) camps++;
                        else if (s.Kind == BattlefieldDefinition.Structure.StructureKind.Palisade) palisades++;
                        else if (s.Kind == BattlefieldDefinition.Structure.StructureKind.House) houses++;
                        else if (s.Kind == BattlefieldDefinition.Structure.StructureKind.Tent) tents++;
                    }
                    Assert.GreaterOrEqual(camps, 1, def.Id + " has no camp");
                    Assert.GreaterOrEqual(palisades, 1, def.Id + " has no palisade");
                    Assert.GreaterOrEqual(houses, 1, def.Id + " has no house");
                    Assert.GreaterOrEqual(tents, 1, def.Id + " has no tent");

                    var boot = root.AddComponent<BattleBootstrap>();
                    boot.Map = def.Id;
                    boot.WeatherOverride = (int)WeatherState.Preset.Clear;
                    boot.StartNewBattle();
                    boot.enabled = false;
                    boot.Camera.gameObject.SetActive(false);

                    SceneManager.MoveGameObjectToScene(root, previewScene);
                    SceneManager.MoveGameObjectToScene(cameraObject, previewScene);
                    SceneManager.SetActiveScene(previewScene);

                    var camera = cameraObject.AddComponent<Camera>();
                    camera.enabled = false;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = Background;
                    camera.fieldOfView = 70f;
                    camera.transform.position = new Vector3(0f, 210f, -250f);
                    camera.transform.rotation = Quaternion.Euler(58f, 0f, 0f);
                    target = new RenderTexture(width, height, 24);
                    camera.targetTexture = target;

                    yield return null;
                    boot.Soldiers.RenderSim(boot.Sim, 1f);
                    camera.Render();

                    var previous = RenderTexture.active;
                    RenderTexture.active = target;
                    pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
                    pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    pixels.Apply();
                    RenderTexture.active = previous;
                    File.WriteAllBytes(Path.Combine(dir, def.Id + ".png"), pixels.EncodeToPNG());

                    int blank = 0, magenta = 0, blankForeground = 0;
                    var all = pixels.GetPixels();
                    for (int y = 0; y < height; y++)
                    {
                        for (int x = 0; x < width; x++)
                        {
                            var p = all[y * width + x];
                            bool isBlank = Mathf.Abs(p.r - Background.r) < 0.03f
                                && Mathf.Abs(p.g - Background.g) < 0.03f
                                && Mathf.Abs(p.b - Background.b) < 0.03f;
                            if (isBlank)
                            {
                                blank++;
                                if (y < height / 2) blankForeground++;
                            }
                            if (p.r > 0.75f && p.g < 0.3f && p.b > 0.75f) magenta++;
                        }
                    }
                    Debug.Log($"Map preview {def.Id}: blank={blank} blankForeground={blankForeground} "
                        + $"magenta={magenta} structures={def.Structures.Count} camps={camps} "
                        + $"palisades={palisades} houses={houses} tents={tents}");
                    Assert.AreEqual(0, magenta, def.Id + " shows error-shaded surfaces");
                    Assert.Less(blank, width * height / 4, def.Id + " is mostly blank background");
                    Assert.Less(blankForeground, width * height / 20,
                        def.Id + " has no ground in the foreground; the terrain did not render");
                }
                finally
                {
                    if (target != null) Object.DestroyImmediate(target);
                    if (pixels != null) Object.DestroyImmediate(pixels);
                    Object.DestroyImmediate(cameraObject);
                    Object.DestroyImmediate(root);
                }
                SceneManager.SetActiveScene(originalScene);
                yield return SceneManager.UnloadSceneAsync(previewScene);
                yield return null;
            }
        }
    }
}
