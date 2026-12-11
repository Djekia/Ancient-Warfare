using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    // Locale catalog guard rails. English text is the stable key set, so every authored key
    // must resolve in Russian and Azerbaijani; untranslated identifiers must fall back cleanly.
    // Selection persistence is checked through PlayerPrefs, with the original value restored
    // in TearDown so the suite never changes the editor/user locale.
    public class LocalizationTests
    {
        private const string PrefKey = "aw.language";
        private GameLanguage _priorLanguage;
        private int _priorPref;

        [SetUp]
        public void SetUp()
        {
            Localization.EnsureLoaded();
            _priorLanguage = Localization.Language;
            _priorPref = PlayerPrefs.GetInt(PrefKey, (int)GameLanguage.English);
        }

        [TearDown]
        public void TearDown()
        {
            PlayerPrefs.SetInt(PrefKey, _priorPref);
            PlayerPrefs.Save();
            Localization.SetLanguage(_priorLanguage, false);
        }

        [Test]
        public void EveryEnglishKeyHasRussianAndAzerbaijaniEntries()
        {
            int checkedKeys = 0;
            foreach (string key in Localization.Keys)
            {
                Assert.IsTrue(Localization.Has(key), "missing locale entry: " + key);
                checkedKeys++;
            }
            Assert.Greater(checkedKeys, 200, "the full UI catalog is present");
        }

        [Test]
        public void UnknownKeyFallsBackToEnglish()
        {
            Localization.SetLanguage(GameLanguage.Russian, false);
            Assert.AreEqual("__not_in_catalog__", Localization.T("__not_in_catalog__"));
            Assert.AreEqual("__missing 1__", Localization.F("__missing {0}__", 1));
        }

        [Test]
        public void SwitchingLanguageTranslatesAndFormatsCatalogStrings()
        {
            Localization.SetLanguage(GameLanguage.English, false);
            int version = Localization.StyleVersion;
            Localization.SetLanguage(GameLanguage.Russian, false);
            Assert.Greater(Localization.StyleVersion, version, "style cache version follows language");
            Assert.AreEqual("НАСТРОЙКИ", Localization.T("SETTINGS"));
            Assert.AreEqual("Победа", Localization.T("Victory"));
            Assert.That(Localization.F("Turn each unit {0} left, in place", 45), Does.Contain("45"));

            Localization.SetLanguage(GameLanguage.Azerbaijani, false);
            Assert.AreEqual("TƏNLİFLƏR", Localization.T("SETTINGS"));
            Assert.AreEqual("Qələbə", Localization.T("Victory"));
            Assert.That(Localization.F("Group {0}: click to recall · Shift to add · Ctrl to store", 2),
                Does.Contain("2"));
        }

        [Test]
        public void FontCacheIsPerLanguageSoSwitchingLocaleRebuildsTheFace()
        {
            Localization.SetLanguage(GameLanguage.English, false);
            Font english = Localization.FontFor(23);
            Assert.IsNotNull(english, "an OS font must be available for IMGUI");

            Localization.SetLanguage(GameLanguage.Azerbaijani, false);
            Font azerbaijani = Localization.FontFor(23);
            Assert.IsNotNull(azerbaijani);
            Assert.AreNotSame(english, azerbaijani,
                "the Azerbaijani face must not reuse the English fallback chain");
            Assert.AreEqual(Localization.FontCacheKey(GameLanguage.English, 23),
                Localization.FontCacheKey(GameLanguage.English, 23));
            Assert.AreNotEqual(Localization.FontCacheKey(GameLanguage.English, 23),
                Localization.FontCacheKey(GameLanguage.Azerbaijani, 23));
            Assert.GreaterOrEqual(Localization.FontCacheCount, 2);

            Localization.SetLanguage(GameLanguage.English, false);
            Assert.AreSame(english, Localization.FontFor(23), "returning to English reuses its face");
        }

        [Test]
        public void LanguageSelectionPersistsAndResetRestoresEnglish()
        {
            Localization.SetLanguage(GameLanguage.Russian, true);
            Assert.AreEqual((int)GameLanguage.Russian, PlayerPrefs.GetInt(PrefKey, -1));
            Assert.AreEqual(GameLanguage.Russian, Localization.Language);

            Localization.ResetLanguage();
            Assert.AreEqual((int)GameLanguage.English, PlayerPrefs.GetInt(PrefKey, -1));
            Assert.AreEqual(GameLanguage.English, Localization.Language);
        }
    }
}
