using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AncientWarfare.Data
{
    // Mirrors faction_definition.gd: display info, unit roster, and preset army composition.
    public class FactionDefinition
    {
        // One entry of an army composition: a roster unit name and its count.
        public struct CompositionEntry
        {
            public string UnitName;
            public int Count;

            public CompositionEntry(string unitName, int count)
            {
                UnitName = unitName;
                Count = count;
            }
        }

        public class ArmyPreset
        {
            public string PresetName = "Standard";
            public string Description = "";
            public List<CompositionEntry> Composition = new List<CompositionEntry>();
        }

        public string FactionId = "faction";
        public string FactionName = "Faction";
        public Color FactionColor = new Color(0.8f, 0.2f, 0.2f);
        public List<UnitDefinition> Roster = new List<UnitDefinition>();
        public List<ArmyPreset> Presets = new List<ArmyPreset>();

        public UnitDefinition FindUnit(string name)
            => Roster.FirstOrDefault(u => u != null && u.UnitName == name);

        public ArmyPreset FindPreset(string name)
            => Presets.FirstOrDefault(p => p != null && p.PresetName == name);
    }
}
