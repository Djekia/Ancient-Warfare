using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Presentation;

namespace AncientWarfare.Tests
{
    // Pins the shadow-quality table and MSAA mapping that DisplaySettingsApplier
    // applies on top of the Unity quality level. The mapping is pure data (headless
    // safe); the bootstrap regression (EnsureLight must not stomp user settings)
    // is covered by construction: EnsureLight no longer writes QualitySettings.
    public class DisplaySettingsTests
    {
        [Test]
        public void ShadowProfile_Off_DisablesShadows()
        {
            var p = DisplaySettingsApplier.ProfileForLevel(0);
            Assert.AreEqual(ShadowQuality.Disable, p.Shadows);
            Assert.AreEqual(0f, p.Distance);
            Assert.AreEqual(0, p.Cascades);
        }

        [Test]
        public void ShadowProfile_Low_IsHardOnlyShortRange()
        {
            var p = DisplaySettingsApplier.ProfileForLevel(1);
            Assert.AreEqual(ShadowQuality.HardOnly, p.Shadows);
            Assert.AreEqual(ShadowResolution.Low, p.Resolution);
            Assert.AreEqual(120f, p.Distance);
            Assert.AreEqual(2, p.Cascades);
        }

        [Test]
        public void ShadowProfile_Medium_AllShadowsTwoCascades()
        {
            var p = DisplaySettingsApplier.ProfileForLevel(2);
            Assert.AreEqual(ShadowQuality.All, p.Shadows);
            Assert.AreEqual(ShadowResolution.Medium, p.Resolution);
            Assert.AreEqual(190f, p.Distance);
            Assert.AreEqual(2, p.Cascades);
        }

        [Test]
        public void ShadowProfile_High_AllShadowsFourCascades()
        {
            var p = DisplaySettingsApplier.ProfileForLevel(3);
            Assert.AreEqual(ShadowQuality.All, p.Shadows);
            Assert.AreEqual(ShadowResolution.High, p.Resolution);
            Assert.AreEqual(270f, p.Distance);
            Assert.AreEqual(4, p.Cascades);
        }

        [Test]
        public void ShadowProfile_Ultra_IsTheLongestReach()
        {
            var ultra = DisplaySettingsApplier.ProfileForLevel(4);
            var high = DisplaySettingsApplier.ProfileForLevel(3);
            Assert.AreEqual(ShadowQuality.All, ultra.Shadows);
            Assert.AreEqual(ShadowResolution.VeryHigh, ultra.Resolution);
            Assert.AreEqual(360f, ultra.Distance);
            Assert.AreEqual(4, ultra.Cascades);
            Assert.Greater(ultra.Distance, high.Distance, "Ultra must reach further than High");
        }

        [Test]
        public void ShadowProfile_UnknownLevelFallsBackToHigh()
        {
            var p = DisplaySettingsApplier.ProfileForLevel(99);
            Assert.AreEqual(DisplaySettingsApplier.ProfileForLevel(3).Distance, p.Distance);
            Assert.AreEqual(DisplaySettingsApplier.ProfileForLevel(3).Cascades, p.Cascades);
        }

        [Test]
        public void MsaaIndex_MapsToSamplesAndClamps()
        {
            Assert.AreEqual(0, DisplaySettingsApplier.MsaaForIndex(0));
            Assert.AreEqual(2, DisplaySettingsApplier.MsaaForIndex(1));
            Assert.AreEqual(4, DisplaySettingsApplier.MsaaForIndex(2));
            Assert.AreEqual(8, DisplaySettingsApplier.MsaaForIndex(3));
            Assert.AreEqual(8, DisplaySettingsApplier.MsaaForIndex(42), "index must clamp to max");
            Assert.AreEqual(0, DisplaySettingsApplier.MsaaForIndex(-1), "negative index must clamp to off");
        }
    }
}
