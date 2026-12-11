using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AncientWarfare.Data
{
    // Player-built army compositions, persisted as JSON next to the balance overrides.
    // Unit references are by name (the roster is data, not asset ids), and counts are a
    // parallel array so JsonUtility can round-trip the whole thing without dictionaries.
    public static class ArmyCompositionStore
    {
        public const string FileName = "army_compositions.json";
        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        [Serializable]
        public class SavedArmy
        {
            public string Name;
            public string FactionId;
            public string[] UnitNames = Array.Empty<string>();
            public int[] Counts = Array.Empty<int>();
        }

        [Serializable]
        private class SavedArmyList
        {
            public SavedArmy[] Armies = Array.Empty<SavedArmy>();
        }

        // Snapshot the editor counts. Only non-empty rows are kept, so a saved file stays
        // readable and survives roster reordering for the units it actually names.
        public static SavedArmy Capture(string name, string factionId, IReadOnlyList<UnitDefinition> roster, int[] counts)
        {
            var names = new List<string>();
            var kept = new List<int>();
            int n = Mathf.Min(roster?.Count ?? 0, counts?.Length ?? 0);
            for (int i = 0; i < n; i++)
            {
                if (counts[i] <= 0) continue;
                names.Add(roster[i].UnitName);
                kept.Add(counts[i]);
            }
            return new SavedArmy
            {
                Name = string.IsNullOrEmpty(name) ? "Army" : name.Trim(),
                FactionId = factionId ?? "",
                UnitNames = names.ToArray(),
                Counts = kept.ToArray()
            };
        }

        // Expand a saved entry back onto a roster of the same faction. Unknown unit names are
        // dropped rather than guessed at, so a renamed unit can never silently become another.
        public static int[] ToCounts(SavedArmy saved, IReadOnlyList<UnitDefinition> roster)
        {
            var counts = new int[roster?.Count ?? 0];
            if (saved == null || saved.UnitNames == null || saved.Counts == null) return counts;
            for (int u = 0; u < saved.UnitNames.Length && u < saved.Counts.Length; u++)
            {
                if (saved.UnitNames[u] == null || saved.Counts[u] <= 0) continue;
                for (int i = 0; i < counts.Length; i++)
                    if (roster[i].UnitName == saved.UnitNames[u]) { counts[i] += saved.Counts[u]; break; }
            }
            return counts;
        }

        // Same name + faction replaces, so saving twice updates instead of duplicating.
        public static void Upsert(List<SavedArmy> armies, SavedArmy entry)
        {
            if (armies == null || entry == null) return;
            for (int i = 0; i < armies.Count; i++)
            {
                if (armies[i] == null) continue;
                if (armies[i].Name == entry.Name && armies[i].FactionId == entry.FactionId)
                {
                    armies[i] = entry;
                    return;
                }
            }
            armies.Add(entry);
        }

        public static List<SavedArmy> Load()
        {
            var result = new List<SavedArmy>();
            try
            {
                if (!File.Exists(FilePath)) return result;
                var list = JsonUtility.FromJson<SavedArmyList>(File.ReadAllText(FilePath));
                if (list?.Armies == null) return result;
                foreach (var army in list.Armies)
                    if (army != null && !string.IsNullOrEmpty(army.Name)) result.Add(army);
            }
            catch (Exception)
            {
                // A corrupt file must not take the menu down; start empty instead.
            }
            return result;
        }

        public static void Save(List<SavedArmy> armies)
        {
            try
            {
                var list = new SavedArmyList { Armies = armies?.ToArray() ?? Array.Empty<SavedArmy>() };
                File.WriteAllText(FilePath, JsonUtility.ToJson(list, true));
            }
            catch (Exception)
            {
                // Read-only profile or full disk: the in-session list still works.
            }
        }

        public static List<SavedArmy> ForFaction(List<SavedArmy> armies, string factionId)
        {
            var result = new List<SavedArmy>();
            if (armies == null) return result;
            foreach (var army in armies)
                if (army != null && army.FactionId == factionId) result.Add(army);
            return result;
        }
    }
}
