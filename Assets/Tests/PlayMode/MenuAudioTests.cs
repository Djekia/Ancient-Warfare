using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using AncientWarfare.Presentation;

namespace AncientWarfare.Tests
{
    // Coverage for the menu click-sound helper (AncientWarfare.UI.UiClickSound). The PlayMode
    // assembly intentionally does not reference AncientWarfare.UI, so the static type is driven
    // by reflection like the other UI tests. Assertions are observable and deterministic:
    // whether the pooled source object was created, what the synthesized clip looks like, and
    // that the helper never adds an AudioListener of its own.
    public class MenuAudioTests
    {
        private const string ClickType = "AncientWarfare.UI.UiClickSound";
        private const string RootName = "AW UI Click Sound";

        private static Type UiType(string name)
        {
            Type type = Type.GetType(name + ", AncientWarfare.UI", false);
            if (type != null) return type;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = assembly.GetType(name, false);
                if (type != null) return type;
            }
            try
            {
                type = Assembly.Load("AncientWarfare.UI").GetType(name, false);
                if (type != null) return type;
            }
            catch (Exception)
            {
                // fall through to the explicit failure below
            }
            Assert.Fail("UI type not found: " + name + " (AncientWarfare.UI not loaded)");
            return null;
        }

        // The helper caches its pool/clip in static fields; clearing them forces a fresh build
        // so both the muted and unmuted branches can be exercised in one run.
        private static void ResetHelper(Type type)
        {
            // A previous test may have created the pooled object and the synthesized clip;
            // drop both so "was it created / was it cached" is a clean signal.
            var existing = GameObject.Find(RootName);
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing);

            foreach (string field in new[] { "s_Clip", "s_Pool", "s_Root" })
            {
                var info = type.GetField(field, BindingFlags.Static | BindingFlags.NonPublic);
                Assert.IsNotNull(info, "UiClickSound missing cached field " + field);
                if (field == "s_Clip")
                {
                    var oldClip = info.GetValue(null) as AudioClip;
                    if (oldClip != null) UnityEngine.Object.DestroyImmediate(oldClip);
                }
                info.SetValue(null, null);
            }
            type.GetField("s_Failed", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);
            type.GetField("s_Next", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0);
        }

        private static void Play(Type type)
        {
            var play = type.GetMethod("Play", BindingFlags.Static | BindingFlags.Public);
            Assert.IsNotNull(play, "UiClickSound must expose a public static Play()");
            play.Invoke(null, null);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // A single live listener, as MusicPlayer provides at runtime.
            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
            {
                var go = new GameObject("Menu Audio Test Listener");
                go.AddComponent<AudioListener>();
            }
            GameSettings.EnsureLoaded();
            GameSettings.MasterVolume = GameSettings.DefaultVolume;
            GameSettings.SfxVolume = GameSettings.DefaultSfxVolume;
            AudioListener.volume = 1f;
            AudioListener.pause = false;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var root = GameObject.Find(RootName);
            if (root != null) UnityEngine.Object.Destroy(root);
            var listener = GameObject.Find("Menu Audio Test Listener");
            if (listener != null) UnityEngine.Object.Destroy(listener);
            // GameSettings and AudioListener are process-wide statics: restore them so a
            // muted test cannot poison the next one (or the rest of the PlayMode suite).
            GameSettings.MasterVolume = GameSettings.DefaultVolume;
            GameSettings.SfxVolume = GameSettings.DefaultSfxVolume;
            AudioListener.volume = 1f;
            AudioListener.pause = false;
            yield return null;
        }

        [Test]
        public void ReleaseScoreProvidesDistinctStereoLoops()
        {
            var menu = Resources.Load<AudioClip>("Menu/music_menu");
            var battle = Resources.Load<AudioClip>("Menu/music_battle");
            Assert.IsNotNull(menu);
            Assert.IsNotNull(battle);
            Assert.AreNotSame(menu, battle);
            Assert.AreEqual(2, menu.channels);
            Assert.AreEqual(2, battle.channels);
            Assert.Greater(menu.length, 80f);
            Assert.Greater(battle.length, 60f);
        }

        [UnityTest]
        public IEnumerator ClickBuildsAPooledSourceWithAValidClipAndNoExtraListener()
        {
            var type = UiType(ClickType);
            ResetHelper(type);
            GameSettings.SfxVolume = 1f;
            AudioListener.volume = 1f;
            AudioListener.pause = false;

            Assert.IsNull(GameObject.Find(RootName), "the pooled object must not exist before the first click");

            Play(type);

            var root = GameObject.Find(RootName);
            Assert.IsNotNull(root, "the first click must lazily create the pooled click object");

            var sources = root.GetComponentsInChildren<AudioSource>(true);
            Assert.GreaterOrEqual(sources.Length, 1, "the pool must contain at least one AudioSource");
            foreach (var src in sources)
            {
                Assert.IsFalse(src.loop, "a click must not loop");
                Assert.AreEqual(0f, src.spatialBlend, 0.001f, "a menu click must be 2D");
            }
            Assert.IsNull(root.GetComponent<AudioListener>(),
                "the click helper must never create its own AudioListener");
            Assert.AreEqual(0, root.GetComponentsInChildren<AudioListener>(true).Length,
                "no child of the click object may host an AudioListener either");

            var clipField = type.GetField("s_Clip", BindingFlags.Static | BindingFlags.NonPublic);
            var clip = (AudioClip)clipField.GetValue(null);
            Assert.IsNotNull(clip, "the click clip must be synthesized and cached");
            Assert.AreEqual(1, clip.channels, "the click clip is mono");
            Assert.AreEqual(44100, clip.frequency, "the click clip uses the shared sample rate");
            Assert.Greater(clip.samples, 0, "the click clip must contain samples");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClickIsANoOpWhileSfxVolumeIsZero()
        {
            var type = UiType(ClickType);
            ResetHelper(type);
            GameSettings.SfxVolume = 0f;
            AudioListener.volume = 1f;
            AudioListener.pause = false;

            Play(type);

            Assert.IsNull(GameObject.Find(RootName),
                "a muted SFX slider must skip the work entirely (no pooled object)");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClickIsANoOpWhileMasterVolumeIsMuted()
        {
            var type = UiType(ClickType);
            ResetHelper(type);
            GameSettings.SfxVolume = 1f;
            AudioListener.volume = 0f; // master mute
            AudioListener.pause = false;

            Play(type);

            Assert.IsNull(GameObject.Find(RootName),
                "a muted master volume must skip the click entirely");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClickIsANoOpWhenThePersistedMasterVolumeIsZero()
        {
            var type = UiType(ClickType);
            ResetHelper(type);
            GameSettings.MasterVolume = 0f;   // persisted mute, listener not yet re-synced
            GameSettings.SfxVolume = 1f;
            AudioListener.volume = 1f;
            AudioListener.pause = false;

            Play(type);

            Assert.IsNull(GameObject.Find(RootName),
                "a persisted zero master volume must skip the click before MusicPlayer applies it");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClickIsANoOpWhileTheAudioListenerIsPaused()
        {
            var type = UiType(ClickType);
            ResetHelper(type);
            GameSettings.MasterVolume = GameSettings.DefaultVolume;
            GameSettings.SfxVolume = 1f;
            AudioListener.volume = 1f;
            AudioListener.pause = true;

            Play(type);

            Assert.IsNull(GameObject.Find(RootName),
                "a paused listener means audio is disabled: no work may be done");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClickIsSafeAndReusableAcrossRepeatedPresses()
        {
            var type = UiType(ClickType);
            ResetHelper(type);
            GameSettings.SfxVolume = 1f;
            AudioListener.volume = 1f;
            AudioListener.pause = false;

            // Many presses must reuse the cached pool instead of allocating per click.
            for (int i = 0; i < 12; i++) Play(type);

            var root = GameObject.Find(RootName);
            Assert.IsNotNull(root);
            Assert.LessOrEqual(root.GetComponentsInChildren<AudioSource>(true).Length, 8,
                "the click pool must stay small and cached, not grow per press");

            // Restore the persisted default so other tests see a sane value.
            GameSettings.SfxVolume = GameSettings.DefaultSfxVolume;
            yield return null;
        }
    }
}
