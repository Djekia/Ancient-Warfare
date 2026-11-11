using System.Collections.Generic;
using UnityEngine;

namespace AncientWarfare.Data
{
    // Static catalog: 4 factions x 5 units x 3 presets. Numbers match army_presets.gd exactly.
    public static class ArmyPresets
    {
        public static List<FactionDefinition> AllFactions()
            => new List<FactionDefinition> { Rome(), Carthage(), Gauls(), Greeks() };

        public static FactionDefinition GetFaction(string id)
        {
            foreach (var f in AllFactions())
                if (f.FactionId == id) return f;
            return null;
        }

        // ---- builders -----------------------------------------------------

        private static UnitDefinition Unit(
            string name, UnitClass cls,
            float health = 100f, float attack = 10f, float defense = 8f, float armor = 5f,
            float morale = 60f, float speed = 3f, float range = 1.2f,
            float charge = 5f, float mass = 1f, float discipline = 1f,
            WeaponType weapon = WeaponType.Sword, ShieldType shield = ShieldType.Light,
            int size = 20, int files = 10, int ammo = 0, bool general = false)
        {
            return new UnitDefinition
            {
                UnitName = name,
                UnitClass = cls,
                Health = health,
                Attack = attack,
                Defense = defense,
                Armor = armor,
                Morale = morale,
                Speed = speed,
                WeaponRange = range,
                ChargeStrength = charge,
                Mass = mass,
                Discipline = discipline,
                WeaponType = weapon,
                Shield = shield,
                UnitSize = size,
                Files = files,
                MissileAmmo = ammo,
                IsGeneral = general,
            };
        }

        private static FactionDefinition.ArmyPreset Preset(
            string name, string description, params (string unit, int count)[] composition)
        {
            var p = new FactionDefinition.ArmyPreset { PresetName = name, Description = description };
            foreach (var c in composition)
                p.Composition.Add(new FactionDefinition.CompositionEntry(c.unit, c.count));
            return p;
        }

        private static FactionDefinition Faction(string id, string name, Color color)
            => new FactionDefinition { FactionId = id, FactionName = name, FactionColor = color };

        // ---- factions -----------------------------------------------------

        private static FactionDefinition Rome()
        {
            var f = Faction("rome", "Rome", new Color(0.78f, 0.16f, 0.16f));
            f.Roster.AddRange(new[]
            {
                Unit("Legionary", UnitClass.Infantry, health: 110f, attack: 12f, defense: 11f,
                    armor: 8f, morale: 72f, charge: 6f, mass: 1.1f, discipline: 1.2f,
                    weapon: WeaponType.Sword, shield: ShieldType.Heavy),
                Unit("Principes", UnitClass.Infantry, health: 105f, attack: 11f, defense: 10f,
                    armor: 7f, morale: 70f, range: 1.6f, charge: 5f, mass: 1.1f,
                    discipline: 1.1f, weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Velites", UnitClass.Archer, health: 80f, attack: 8f, defense: 6f,
                    armor: 3f, morale: 55f, speed: 4.2f, range: 12f, ammo: 6,
                    weapon: WeaponType.Missile, shield: ShieldType.Light, files: 12),
                Unit("Equites", UnitClass.Cavalry, health: 95f, attack: 12f, defense: 8f,
                    armor: 5f, morale: 65f, speed: 6f, range: 1.8f, charge: 9f, mass: 1.6f,
                    discipline: 1f, weapon: WeaponType.Lance, shield: ShieldType.Light,
                    size: 12, files: 6),
                Unit("Consul", UnitClass.Infantry, health: 120f, attack: 13f, defense: 12f,
                    armor: 9f, morale: 85f, charge: 6f, mass: 1.1f, discipline: 1.3f,
                    weapon: WeaponType.Sword, shield: ShieldType.Heavy, files: 8, general: true),
            });
            f.Presets.AddRange(new[]
            {
                Preset("Consular Legion",
                    "Balanced citizen line with skirmishers and a cavalry wing.",
                    ("Legionary", 6), ("Principes", 2), ("Velites", 2),
                    ("Equites", 1), ("Consul", 1)),
                Preset("Triplex Acies",
                    "Classic three-line legion: hastati, principes, triarii in depth.",
                    ("Legionary", 4), ("Principes", 4), ("Velites", 2), ("Consul", 1)),
                Preset("Cavalry Screen",
                    "Mounted-heavy force to flank and pursue routers.",
                    ("Equites", 3), ("Velites", 2), ("Legionary", 2), ("Consul", 1)),
            });
            return f;
        }

        private static FactionDefinition Carthage()
        {
            var f = Faction("carthage", "Carthage", new Color(0.62f, 0.24f, 0.62f));
            f.Roster.AddRange(new[]
            {
                Unit("Libyan Spearmen", UnitClass.Infantry, health: 110f, attack: 11f,
                    defense: 12f, armor: 8f, morale: 72f, range: 1.6f, charge: 4f,
                    mass: 1.1f, discipline: 1.1f, weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Sacred Band", UnitClass.Infantry, health: 115f, attack: 13f, defense: 12f,
                    armor: 9f, morale: 80f, range: 1.6f, charge: 6f, mass: 1.1f,
                    discipline: 1.3f, weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Numidian Cavalry", UnitClass.Cavalry, health: 90f, attack: 11f,
                    defense: 7f, armor: 4f, morale: 68f, speed: 7f, range: 1.8f,
                    charge: 8f, mass: 1.4f, discipline: 0.9f, weapon: WeaponType.Lance,
                    shield: ShieldType.None, size: 12, files: 6),
                Unit("Balearic Slingers", UnitClass.Archer, health: 75f, attack: 8f,
                    defense: 5f, armor: 2f, morale: 58f, speed: 4f, range: 16f, ammo: 8,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Hannibal", UnitClass.Infantry, health: 120f, attack: 14f, defense: 12f,
                    armor: 9f, morale: 88f, charge: 7f, mass: 1.1f, discipline: 1.3f,
                    weapon: WeaponType.Sword, shield: ShieldType.Heavy, files: 8, general: true),
            });
            f.Presets.AddRange(new[]
            {
                Preset("Hannibal's Host",
                    "Sacred Band anchor, Libyan line, Numidian horse and slingers.",
                    ("Sacred Band", 2), ("Libyan Spearmen", 4), ("Numidian Cavalry", 2),
                    ("Balearic Slingers", 2), ("Hannibal", 1)),
                Preset("Mercenary Line",
                    "Cheap massed spears screened by heavy slinger fire.",
                    ("Libyan Spearmen", 5), ("Balearic Slingers", 3),
                    ("Numidian Cavalry", 2), ("Hannibal", 1)),
                Preset("Cavalry Raid",
                    "Fast hit-and-run force built around Numidian horse.",
                    ("Numidian Cavalry", 4), ("Balearic Slingers", 2),
                    ("Sacred Band", 1), ("Hannibal", 1)),
            });
            return f;
        }

        private static FactionDefinition Gauls()
        {
            var f = Faction("gauls", "Gauls", new Color(0.30f, 0.58f, 0.26f));
            f.Roster.AddRange(new[]
            {
                Unit("Gallic Warrior", UnitClass.Infantry, health: 110f, attack: 13f,
                    defense: 10f, armor: 6f, morale: 70f, speed: 3.2f, charge: 8f,
                    mass: 1f, discipline: 0.8f, weapon: WeaponType.Sword, shield: ShieldType.Heavy),
                Unit("Gaesatae", UnitClass.Infantry, health: 100f, attack: 15f, defense: 6f,
                    armor: 1f, morale: 75f, speed: 3.4f, range: 1.3f, charge: 10f,
                    mass: 0.9f, discipline: 0.6f, weapon: WeaponType.Axe, shield: ShieldType.None),
                Unit("Gallic Cavalry", UnitClass.Cavalry, health: 95f, attack: 11f,
                    defense: 7f, armor: 4f, morale: 62f, speed: 6.5f, range: 1.8f,
                    charge: 8f, mass: 1.5f, discipline: 0.7f, weapon: WeaponType.Lance,
                    shield: ShieldType.Light, size: 12, files: 6),
                Unit("Gallic Archers", UnitClass.Archer, health: 70f, attack: 7f,
                    defense: 5f, armor: 2f, morale: 50f, speed: 4f, range: 14f, ammo: 8,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Chieftain", UnitClass.Infantry, health: 115f, attack: 14f, defense: 9f,
                    armor: 5f, morale: 82f, speed: 3.2f, charge: 8f, mass: 1f,
                    discipline: 0.8f, weapon: WeaponType.Sword, shield: ShieldType.Light,
                    files: 8, general: true),
            });
            f.Presets.AddRange(new[]
            {
                Preset("Gallic Warband",
                    "Broad warrior line stiffened by fanatic Gaesatae.",
                    ("Gallic Warrior", 6), ("Gaesatae", 2),
                    ("Gallic Cavalry", 1), ("Chieftain", 1)),
                Preset("Archer Screen",
                    "Massed archers soften the enemy before the warriors close.",
                    ("Gallic Archers", 4), ("Gallic Warrior", 4),
                    ("Gallic Cavalry", 1), ("Chieftain", 1)),
                Preset("Wild Charge",
                    "All-out assault: Gaesatae and horse crashing forward together.",
                    ("Gaesatae", 4), ("Gallic Cavalry", 3),
                    ("Gallic Warrior", 2), ("Chieftain", 1)),
            });
            return f;
        }

        private static FactionDefinition Greeks()
        {
            var f = Faction("greeks", "Greeks", new Color(0.20f, 0.42f, 0.72f));
            f.Roster.AddRange(new[]
            {
                Unit("Hoplite", UnitClass.Infantry, health: 110f, attack: 11f, defense: 13f,
                    armor: 9f, morale: 75f, speed: 2.8f, range: 1.7f, charge: 4f,
                    mass: 1.2f, discipline: 1.3f, weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Spartan Royal Guard", UnitClass.Infantry, health: 125f, attack: 14f,
                    defense: 15f, armor: 11f, morale: 90f, speed: 2.8f, range: 1.7f,
                    charge: 5f, mass: 1.2f, discipline: 1.5f, weapon: WeaponType.Spear,
                    shield: ShieldType.Heavy),
                Unit("Peltast", UnitClass.Archer, health: 80f, attack: 8f, defense: 7f,
                    armor: 3f, morale: 58f, speed: 4.4f, range: 13f, ammo: 6,
                    weapon: WeaponType.Missile, shield: ShieldType.Light, files: 12),
                Unit("Companion Cavalry", UnitClass.Cavalry, health: 100f, attack: 13f,
                    defense: 9f, armor: 6f, morale: 70f, speed: 6.2f, range: 1.9f,
                    charge: 10f, mass: 1.7f, discipline: 1.1f, weapon: WeaponType.Lance,
                    shield: ShieldType.Light, size: 12, files: 6),
                Unit("Strategos", UnitClass.Infantry, health: 120f, attack: 12f, defense: 14f,
                    armor: 10f, morale: 86f, speed: 2.8f, range: 1.7f, charge: 5f,
                    mass: 1.2f, discipline: 1.4f, weapon: WeaponType.Spear, shield: ShieldType.Heavy,
                    files: 8, general: true),
            });
            f.Presets.AddRange(new[]
            {
                Preset("Hoplite Phalanx",
                    "Deep spear wall with peltast screen and one cavalry wing.",
                    ("Hoplite", 6), ("Peltast", 2),
                    ("Companion Cavalry", 1), ("Strategos", 1)),
                Preset("Spartan Vanguard",
                    "Elite spearhead: Royal Guard backed by hoplites.",
                    ("Spartan Royal Guard", 3), ("Hoplite", 4),
                    ("Peltast", 1), ("Strategos", 1)),
                Preset("Combined Arms",
                    "Hoplite core with strong skirmish and cavalry support.",
                    ("Hoplite", 3), ("Peltast", 3), ("Companion Cavalry", 2),
                    ("Spartan Royal Guard", 1), ("Strategos", 1)),
            });
            return f;
        }
    }
}
