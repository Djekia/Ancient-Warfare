using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    // Every catalog battlefield must ship a preview texture under
    // Resources/MapPreviews/<mapId> for the Custom Battle thumbnail. Adding a map
    // without re-running the preview bake fails here instead of silently showing
    // the text-only fallback.
    public class MapPreviewAssetTests
    {
        [Test]
        public void EveryCatalogMap_HasALoadablePreviewTexture()
        {
            var maps = BattlefieldCatalog.AllBattlefields();
            Assert.IsNotEmpty(maps, "catalog must contain battlefields");
            foreach (var map in maps)
            {
                var tex = Resources.Load<Texture2D>("MapPreviews/" + map.Id);
                Assert.IsNotNull(tex, $"map '{map.Id}' has no preview at Resources/MapPreviews/{map.Id}");
                Assert.Greater(tex.width, 0, $"map '{map.Id}' preview has no width");
                Assert.Greater(tex.height, 0, $"map '{map.Id}' preview has no height");
            }
        }
    }
}
