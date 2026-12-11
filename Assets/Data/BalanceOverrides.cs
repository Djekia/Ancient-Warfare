using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AncientWarfare.Data
{
    // Externalised balance: unit stats can be patched from JSON without touching code.
    // A patch names a unit and sets only the fields it wants to change (absent fields keep
    // their authored values). Files are read once, in this order:
    //   <persistentDataPath>/balance_overrides.json   (user edits)
    //   <StreamingAssets>/balance_overrides.json      (shipped defaults)
    // Example:
    // { "Units": [ { "UnitName": "Legionary", "Health": 130, "Experience": 60 } ] }
    public static class BalanceOverrides
    {
        public const string FileName = "balance_overrides.json";

        [System.Serializable]
        public class UnitPatch
        {
            public string UnitName;
            public float Health = -1f, Attack = -1f, Defense = -1f, Armor = -1f, Morale = -1f;
            public float Speed = -1f, Fatigue = -1f, ChargeStrength = -1f, WeaponRange = -1f;
            public float Mass = -1f, Discipline = -1f, ProjectileSpeed = -1f, FireCooldown = -1f;
            public float Spacing = -1f;
            public int Experience = -1, MissileAmmo = -1, UnitSize = -1, Files = -1;
        }

        [System.Serializable]
        public class PatchList
        {
            public UnitPatch[] Units;
        }

        private static bool _loaded;

        // Parse a JSON document and apply every patch whose UnitName matches. Returns the
        // number of applied patches. Kept pure (no file access) so tests can drive it.
        public static int ApplyJson(string json, IEnumerable<UnitDefinition> units)
        {
            if (string.IsNullOrWhiteSpace(json) || units == null) return 0;
            PatchList list;
            try { list = JsonUtility.FromJson<PatchList>(json); }
            catch (System.Exception) { return 0; }
            if (list?.Units == null) return 0;
            int applied = 0;
            foreach (var patch in list.Units)
            {
                if (patch == null || string.IsNullOrEmpty(patch.UnitName)) continue;
                foreach (var unit in units)
                {
                    if (unit == null || unit.UnitName != patch.UnitName) continue;
                    ApplyPatch(unit, patch);
                    applied++;
                }
            }
            return applied;
        }

        public static void ApplyPatch(UnitDefinition u, UnitPatch p)
        {
            if (p.Health >= 0f) u.Health = p.Health;
            if (p.Attack >= 0f) u.Attack = p.Attack;
            if (p.Defense >= 0f) u.Defense = p.Defense;
            if (p.Armor >= 0f) u.Armor = p.Armor;
            if (p.Morale >= 0f) u.Morale = p.Morale;
            if (p.Speed >= 0f) u.Speed = p.Speed;
            if (p.Fatigue >= 0f) u.Fatigue = p.Fatigue;
            if (p.ChargeStrength >= 0f) u.ChargeStrength = p.ChargeStrength;
            if (p.WeaponRange >= 0f) u.WeaponRange = p.WeaponRange;
            if (p.Mass >= 0f) u.Mass = p.Mass;
            if (p.Discipline >= 0f) u.Discipline = p.Discipline;
            if (p.ProjectileSpeed >= 0f) u.ProjectileSpeed = p.ProjectileSpeed;
            if (p.FireCooldown >= 0f) u.FireCooldown = p.FireCooldown;
            if (p.Spacing >= 0f) u.Spacing = p.Spacing;
            if (p.Experience >= 0) u.Experience = p.Experience;
            if (p.MissileAmmo >= 0) u.MissileAmmo = p.MissileAmmo;
            if (p.UnitSize >= 0) u.UnitSize = p.UnitSize;
            if (p.Files >= 0) u.Files = p.Files;
        }

        public static string ReadJson()
        {
            var paths = new[]
            {
                Path.Combine(Application.persistentDataPath, FileName),
                Path.Combine(Application.streamingAssetsPath, FileName),
            };
            foreach (var path in paths)
            {
                try
                {
                    if (File.Exists(path)) return File.ReadAllText(path);
                }
                catch (System.Exception)
                {
                    // Unreadable override file: fall through to the next source.
                }
            }
            return null;
        }

        // Called once from ArmyPresets.AllFactions(): patch every faction roster.
        public static void ApplyToFactions(List<FactionDefinition> factions)
        {
            if (_loaded || factions == null) return;
            _loaded = true;
            string json = ReadJson();
            if (string.IsNullOrEmpty(json)) return;
            var units = new List<UnitDefinition>();
            foreach (var faction in factions)
                units.AddRange(faction.Roster);
            ApplyJson(json, units);
        }

        // Test seam: forget that the on-disk file was read.
        public static void ResetLoaded() => _loaded = false;
    }
}
