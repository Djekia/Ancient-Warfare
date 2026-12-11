using System.Collections.Generic;
using UnityEngine;

namespace AncientWarfare.Data
{
    // Static catalog: 8 factions, each with a roster and 3 army presets. These numbers are the
    // balance source of truth for the Unity build (the Godot reference project was removed).
    public static class ArmyPresets
    {
        // Built once: the roster is immutable content, and callers iterate it every frame
        // (unit cards, setup screens, AI). Rebuilding six factions per call was pure garbage.
        private static List<FactionDefinition> _allFactions;

        public static List<FactionDefinition> AllFactions()
        {
            if (_allFactions != null) return _allFactions;
            _allFactions = new List<FactionDefinition>
            {
                Rome(), Carthage(), Gauls(), Greeks(), Epirote(), Seleucid(), Parthia(), Egypt()
            };
            BalanceOverrides.ApplyToFactions(_allFactions);
            return _allFactions;
        }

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
            int size = 20, int files = 10, int ammo = 0, bool general = false,
            bool skirmishWithdraw = false, float shockRadius = 0f, float shockStrength = 0f)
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
                SkirmishWithdraw = skirmishWithdraw,
                ShockRadius = shockRadius,
                ShockStrength = shockStrength,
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
                Unit("Legionary", UnitClass.Infantry, health: 120f, attack: 12f, defense: 11f,
                    armor: 9f, morale: 76f, charge: 6f, mass: 1.1f, discipline: 1.2f,
                    weapon: WeaponType.Sword, shield: ShieldType.Heavy),
                Unit("Principes", UnitClass.Infantry, health: 115f, attack: 11f, defense: 11f,
                    armor: 7f, morale: 70f, range: 1.6f, charge: 5f, mass: 1.1f,
                    discipline: 1.1f, weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Hastati", UnitClass.Infantry, health: 110f, attack: 11f, defense: 11f,
                    armor: 7f, morale: 70f, range: 1.6f, charge: 6f, mass: 1.1f,
                    discipline: 1.05f, weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Triarii", UnitClass.Infantry, health: 115f, attack: 11f, defense: 13f,
                    armor: 8f, morale: 76f, range: 1.7f, charge: 4f, mass: 1.1f,
                    discipline: 1.25f, weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Militia", UnitClass.Infantry, health: 90f, attack: 8f, defense: 9f,
                    armor: 4f, morale: 59f, range: 1.45f, charge: 4f,
                    weapon: WeaponType.Spear, shield: ShieldType.Light),
                Unit("Velites", UnitClass.Archer, health: 80f, attack: 8f, defense: 6f,
                    armor: 3f, morale: 55f, speed: 4.2f, range: 12f, ammo: 6,
                    weapon: WeaponType.Missile, shield: ShieldType.Light, files: 12),
                Unit("Auxilia", UnitClass.Archer, health: 84f, attack: 9f, defense: 7f,
                    armor: 4f, morale: 57f, speed: 4.1f, range: 13f, ammo: 7,
                    weapon: WeaponType.Missile, shield: ShieldType.Light, files: 12),
                Unit("Equites", UnitClass.Cavalry, health: 100f, attack: 12f, defense: 8f,
                    armor: 5f, morale: 65f, speed: 6f, range: 1.8f, charge: 9f, mass: 1.6f,
                    discipline: 1f, weapon: WeaponType.Lance, shield: ShieldType.Light,
                    size: 12, files: 6),
                Unit("Sagittarii", UnitClass.Archer, health: 75f, attack: 8f, defense: 5f,
                    armor: 3f, morale: 55f, speed: 4f, range: 15f, ammo: 8,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Consul", UnitClass.Infantry, health: 120f, attack: 13f, defense: 12f,
                    armor: 9f, morale: 85f, charge: 6f, mass: 1.1f, discipline: 1.3f,
                    weapon: WeaponType.Sword, shield: ShieldType.Heavy, files: 8, general: true),
            });
            f.Presets.AddRange(new[]
            {
                Preset("Consular Legion",
                    "Balanced citizen line with skirmishers and a cavalry wing.",
                    ("Legionary", 5), ("Principes", 2), ("Hastati", 1), ("Velites", 1),
                    ("Auxilia", 1), ("Sagittarii", 1), ("Equites", 1), ("Consul", 1)),
                Preset("Triplex Acies",
                    "Classic three-line legion: hastati, principes, triarii in depth.",
                    ("Militia", 2), ("Hastati", 2), ("Principes", 2), ("Triarii", 2),
                    ("Legionary", 1), ("Velites", 1), ("Auxilia", 1), ("Consul", 1)),
                Preset("Cavalry Screen",
                    "Mounted-heavy force to flank and pursue routers.",
                    ("Equites", 3), ("Auxilia", 2), ("Velites", 1), ("Sagittarii", 1),
                    ("Legionary", 2), ("Consul", 1)),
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
                Unit("Carthaginian Cavalry", UnitClass.Cavalry, health: 100f, attack: 12f,
                    defense: 9f, armor: 6f, morale: 70f, speed: 6.2f, range: 1.9f,
                    charge: 9f, mass: 1.6f, discipline: 1f, weapon: WeaponType.Lance,
                    shield: ShieldType.Light, size: 12, files: 6),
                Unit("Phoenician Archers", UnitClass.Archer, health: 76f, attack: 9f,
                    defense: 6f, armor: 3f, morale: 58f, speed: 4f, range: 15f, ammo: 8,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Balearic Slingers", UnitClass.Archer, health: 75f, attack: 8f,
                    defense: 5f, armor: 2f, morale: 58f, speed: 4f, range: 16f, ammo: 8,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Iberian Swordsmen", UnitClass.Infantry, health: 105f, attack: 12f,
                    defense: 10f, armor: 6f, morale: 68f, speed: 3.1f, range: 1.2f, charge: 6f,
                    mass: 1f, discipline: 1f, weapon: WeaponType.Sword, shield: ShieldType.Light),
                Unit("Hannibal", UnitClass.Infantry, health: 120f, attack: 14f, defense: 12f,
                    armor: 9f, morale: 88f, charge: 7f, mass: 1.1f, discipline: 1.3f,
                    weapon: WeaponType.Sword, shield: ShieldType.Heavy, files: 8, general: true),
            });
            f.Presets.AddRange(new[]
            {
                Preset("Hannibal's Host",
                    "Sacred Band anchor, Libyan line, citizen and Numidian horse, skirmishers.",
                    ("Sacred Band", 2), ("Libyan Spearmen", 4), ("Iberian Swordsmen", 2),
                    ("Numidian Cavalry", 1), ("Carthaginian Cavalry", 1),
                    ("Balearic Slingers", 1), ("Phoenician Archers", 1), ("Hannibal", 1)),
                Preset("Mercenary Line",
                    "Cheap massed spears screened by archers and slingers.",
                    ("Libyan Spearmen", 4), ("Iberian Swordsmen", 2), ("Phoenician Archers", 2),
                    ("Balearic Slingers", 2), ("Numidian Cavalry", 1),
                    ("Carthaginian Cavalry", 1), ("Hannibal", 1)),
                Preset("Cavalry Raid",
                    "Fast hit-and-run force built around Numidian and citizen horse.",
                    ("Numidian Cavalry", 3), ("Carthaginian Cavalry", 2),
                    ("Balearic Slingers", 1), ("Phoenician Archers", 1),
                    ("Iberian Swordsmen", 1), ("Sacred Band", 1), ("Hannibal", 1)),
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
                Unit("Gallic Noble Cavalry", UnitClass.Cavalry, health: 105f, attack: 12f,
                    defense: 9f, armor: 6f, morale: 70f, speed: 6.3f, range: 1.9f,
                    charge: 9f, mass: 1.7f, discipline: 0.9f, weapon: WeaponType.Lance,
                    shield: ShieldType.Heavy, size: 12, files: 6),
                Unit("Gallic Spearmen", UnitClass.Infantry, health: 105f, attack: 10f,
                    defense: 11f, armor: 5f, morale: 64f, speed: 3f, range: 1.6f,
                    charge: 5f, mass: 1.05f, discipline: 0.85f, weapon: WeaponType.Spear,
                    shield: ShieldType.Heavy),
                Unit("Gallic Archers", UnitClass.Archer, health: 70f, attack: 7f,
                    defense: 5f, armor: 2f, morale: 50f, speed: 4f, range: 14f, ammo: 8,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Gallic Slingers", UnitClass.Archer, health: 72f, attack: 7f,
                    defense: 5f, armor: 2f, morale: 55f, speed: 4f, range: 13f, ammo: 8,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Chieftain", UnitClass.Infantry, health: 115f, attack: 14f, defense: 9f,
                    armor: 5f, morale: 82f, speed: 3.2f, charge: 8f, mass: 1f,
                    discipline: 0.8f, weapon: WeaponType.Sword, shield: ShieldType.Light,
                    files: 8, general: true),
            });
            f.Presets.AddRange(new[]
            {
                Preset("Gallic Warband",
                    "Broad warrior line stiffened by spearmen and fanatic Gaesatae.",
                    ("Gallic Warrior", 5), ("Gallic Spearmen", 2), ("Gaesatae", 2),
                    ("Gallic Slingers", 1), ("Gallic Cavalry", 1), ("Chieftain", 1)),
                Preset("Archer Screen",
                    "Massed archers soften the enemy before the warriors close.",
                    ("Gallic Archers", 3), ("Gallic Slingers", 2), ("Gallic Spearmen", 2),
                    ("Gallic Warrior", 3), ("Gallic Noble Cavalry", 1), ("Chieftain", 1)),
                Preset("Wild Charge",
                    "All-out assault: Gaesatae and horse crashing forward together.",
                    ("Gaesatae", 3), ("Gallic Noble Cavalry", 2), ("Gallic Cavalry", 1),
                    ("Gallic Spearmen", 2), ("Gallic Slingers", 1), ("Gallic Warrior", 1),
                    ("Chieftain", 1)),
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
                Unit("Thessalian Cavalry", UnitClass.Cavalry, health: 98f, attack: 12f,
                    defense: 8f, armor: 5f, morale: 68f, speed: 6.4f, range: 1.8f,
                    charge: 9f, mass: 1.6f, discipline: 1f, weapon: WeaponType.Lance,
                    shield: ShieldType.Light, size: 12, files: 6),
                Unit("Greek Heavy Cavalry", UnitClass.Cavalry, health: 108f, attack: 12f,
                    defense: 10f, armor: 8f, morale: 72f, speed: 5.8f, range: 1.9f,
                    charge: 9f, mass: 1.8f, discipline: 1.2f, weapon: WeaponType.Lance,
                    shield: ShieldType.Heavy, size: 12, files: 6),
                Unit("Greek Archers", UnitClass.Archer, health: 78f, attack: 8f,
                    defense: 6f, armor: 3f, morale: 60f, speed: 4.2f, range: 15f, ammo: 8,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Strategos", UnitClass.Infantry, health: 120f, attack: 12f, defense: 14f,
                    armor: 10f, morale: 86f, speed: 2.8f, range: 1.7f, charge: 5f,
                    mass: 1.2f, discipline: 1.4f, weapon: WeaponType.Spear, shield: ShieldType.Heavy,
                    files: 8, general: true),
            });
            f.Presets.AddRange(new[]
            {
                Preset("Hoplite Phalanx",
                    "Deep spear wall with peltast and archer screen, two cavalry wings.",
                    ("Hoplite", 6), ("Peltast", 1), ("Greek Archers", 1),
                    ("Thessalian Cavalry", 1), ("Companion Cavalry", 1),
                    ("Greek Heavy Cavalry", 1), ("Strategos", 1)),
                Preset("Spartan Vanguard",
                    "Elite spearhead: Royal Guard backed by hoplites.",
                    ("Spartan Royal Guard", 3), ("Hoplite", 3), ("Peltast", 1),
                    ("Greek Archers", 1), ("Thessalian Cavalry", 1), ("Strategos", 1)),
                Preset("Combined Arms",
                    "Hoplite core with strong skirmish and cavalry support.",
                    ("Hoplite", 3), ("Peltast", 1), ("Greek Archers", 2),
                    ("Companion Cavalry", 2), ("Thessalian Cavalry", 1),
                    ("Greek Heavy Cavalry", 1), ("Spartan Royal Guard", 1), ("Strategos", 1)),
            });
            return f;
        }

        // v1.8: Pyrrhus' Epirote League. Deep Macedonian spear, Italian cavalry, Cretan shot,
        // war elephants and a slow torsion battery give the fifth faction a distinct tempo:
        // it wins the grinding frontal fight but pays for every minute it does not advance.
        private static FactionDefinition Epirote()
        {
            var f = Faction("epirote", "Epirote League", new Color(0.22f, 0.48f, 0.72f));
            f.Roster.AddRange(new[]
            {
                Unit("Epirote Phalangite", UnitClass.Infantry, health: 112f, attack: 11f,
                    defense: 14f, armor: 9f, morale: 78f, speed: 2.6f, range: 1.8f,
                    charge: 4f, mass: 1.25f, discipline: 1.35f,
                    weapon: WeaponType.Spear, shield: ShieldType.Heavy, files: 10),
                Unit("Molossian Guard", UnitClass.Infantry, health: 128f, attack: 13f,
                    defense: 15f, armor: 11f, morale: 86f, speed: 2.7f, range: 1.8f,
                    charge: 5f, mass: 1.3f, discipline: 1.45f,
                    weapon: WeaponType.Spear, shield: ShieldType.Heavy, files: 10),
                Unit("Corinthian Hoplite", UnitClass.Infantry, health: 110f, attack: 11f,
                    defense: 13f, armor: 9f, morale: 74f, speed: 2.9f, range: 1.7f,
                    charge: 4f, mass: 1.2f, discipline: 1.25f,
                    weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Tarentine Cavalry", UnitClass.Cavalry, health: 92f, attack: 11f,
                    defense: 8f, armor: 5f, morale: 68f, speed: 6.8f, range: 1.8f,
                    charge: 8f, mass: 1.4f, discipline: 0.95f,
                    weapon: WeaponType.Lance, shield: ShieldType.Light, size: 12, files: 6),
                Unit("Molossian Cavalry", UnitClass.Cavalry, health: 106f, attack: 13f,
                    defense: 10f, armor: 8f, morale: 74f, speed: 6.0f, range: 1.9f,
                    charge: 10f, mass: 1.8f, discipline: 1.15f,
                    weapon: WeaponType.Lance, shield: ShieldType.Heavy, size: 12, files: 6),
                Unit("Cretan Archers", UnitClass.Archer, health: 78f, attack: 9f,
                    defense: 6f, armor: 3f, morale: 60f, speed: 4.3f, range: 16f, ammo: 9,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Acarnanian Javelinmen", UnitClass.Archer, health: 76f, attack: 8f,
                    defense: 6f, armor: 2f, morale: 58f, speed: 4.6f, range: 11f, ammo: 7,
                    weapon: WeaponType.Missile, shield: ShieldType.Light, files: 12),
                Unit("War Elephant", UnitClass.Cavalry, health: 260f, attack: 16f,
                    defense: 10f, armor: 12f, morale: 68f, speed: 4.2f, range: 2.2f,
                    charge: 16f, mass: 3.2f, discipline: 0.7f,
                    weapon: WeaponType.Lance, shield: ShieldType.None, size: 6, files: 3),
                Unit("Pyrrhus", UnitClass.Infantry, health: 122f, attack: 14f,
                    defense: 13f, armor: 10f, morale: 88f, speed: 2.8f, range: 1.8f,
                    charge: 6f, mass: 1.3f, discipline: 1.4f,
                    weapon: WeaponType.Spear, shield: ShieldType.Heavy, files: 8, general: true),
            });
            var ballista = Unit("Torsion Ballista", UnitClass.Archer, health: 72f, attack: 18f,
                defense: 5f, armor: 2f, morale: 56f, speed: 2.2f, range: 28f, ammo: 10,
                weapon: WeaponType.Missile, shield: ShieldType.None, size: 8, files: 4);
            ballista.FireCooldown = 2.8f;
            ballista.ProjectileSpeed = 26f;
            f.Roster.Add(ballista);
            f.Presets.AddRange(new[]
            {
                Preset("Epirote Phalanx",
                    "Deep spear wall with a Molossian reserve, missile screen and one elephant shock unit.",
                    ("Epirote Phalangite", 5), ("Molossian Guard", 2), ("Corinthian Hoplite", 1),
                    ("Cretan Archers", 1), ("Torsion Ballista", 1), ("Tarentine Cavalry", 1),
                    ("War Elephant", 1), ("Pyrrhus", 1)),
                Preset("Pyrrhic Strike",
                    "Elephants and heavy horse punch a hole for the phalangites to exploit.",
                    ("Epirote Phalangite", 3), ("Molossian Guard", 2), ("War Elephant", 2),
                    ("Molossian Cavalry", 1), ("Tarentine Cavalry", 1), ("Cretan Archers", 1),
                    ("Torsion Ballista", 1), ("Pyrrhus", 1)),
                Preset("Siege Train",
                    "Slow, well screened battery for breaking fortifications before the spear advance.",
                    ("Epirote Phalangite", 4), ("Corinthian Hoplite", 2), ("Torsion Ballista", 2),
                    ("Cretan Archers", 1), ("Acarnanian Javelinmen", 1), ("War Elephant", 1),
                    ("Pyrrhus", 1)),
            });
            return f;
        }

        // v1.9: the Seleucid Empire. A Hellenistic spear wall backed by an unusually heavy
        // cavalry arm; its javelinmen fall back once their quivers are empty and its scythed
        // chariots break formations through area shock rather than raw damage alone.
        private static FactionDefinition Seleucid()
        {
            var f = Faction("seleucid", "Seleucid Empire", new Color(0.52f, 0.14f, 0.30f));
            f.Roster.AddRange(new[]
            {
                Unit("Seleucid Phalangite", UnitClass.Infantry, health: 112f, attack: 11f,
                    defense: 13f, armor: 9f, morale: 76f, speed: 2.6f, range: 1.9f,
                    charge: 4f, mass: 1.25f, discipline: 1.3f,
                    weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Silver Shield", UnitClass.Infantry, health: 126f, attack: 13f,
                    defense: 15f, armor: 11f, morale: 86f, speed: 2.6f, range: 1.9f,
                    charge: 5f, mass: 1.3f, discipline: 1.45f,
                    weapon: WeaponType.Spear, shield: ShieldType.Heavy, files: 8),
                Unit("Antiochian Hoplite", UnitClass.Infantry, health: 108f, attack: 11f,
                    defense: 12f, armor: 8f, morale: 72f, speed: 2.9f, range: 1.7f,
                    charge: 4f, mass: 1.15f, discipline: 1.2f,
                    weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Cataphract", UnitClass.Cavalry, health: 130f, attack: 13f,
                    defense: 11f, armor: 13f, morale: 76f, speed: 5.4f, range: 2f,
                    charge: 13f, mass: 2.3f, discipline: 1.2f,
                    weapon: WeaponType.Lance, shield: ShieldType.Heavy, size: 10, files: 5),
                Unit("Companion Lancer", UnitClass.Cavalry, health: 100f, attack: 12f,
                    defense: 9f, armor: 7f, morale: 71f, speed: 6.2f, range: 1.9f,
                    charge: 10f, mass: 1.7f, discipline: 1.1f,
                    weapon: WeaponType.Lance, shield: ShieldType.Light, size: 12, files: 6),
                Unit("Cretan Bowmen", UnitClass.Archer, health: 78f, attack: 9f,
                    defense: 6f, armor: 3f, morale: 60f, speed: 4.2f, range: 16f, ammo: 9,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Javelin Skirmisher", UnitClass.Archer, health: 76f, attack: 9f,
                    defense: 6f, armor: 2f, morale: 58f, speed: 4.8f, range: 11f, ammo: 8,
                    weapon: WeaponType.Missile, shield: ShieldType.Light, files: 12,
                    skirmishWithdraw: true),
                Unit("Camel Archer", UnitClass.Archer, health: 92f, attack: 10f,
                    defense: 7f, armor: 4f, morale: 64f, speed: 6.6f, range: 14f, ammo: 10,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 10,
                    skirmishWithdraw: true),
                Unit("Scythed Chariot", UnitClass.Cavalry, health: 145f, attack: 13f,
                    defense: 7f, armor: 6f, morale: 66f, speed: 6.2f, range: 1.8f,
                    charge: 15f, mass: 2.6f, discipline: 0.85f,
                    weapon: WeaponType.Lance, shield: ShieldType.None, size: 4, files: 2,
                    shockRadius: 6.5f, shockStrength: 0.09f),
                Unit("Antiochus", UnitClass.Infantry, health: 122f, attack: 14f,
                    defense: 13f, armor: 10f, morale: 88f, speed: 2.9f, range: 1.9f,
                    charge: 6f, mass: 1.25f, discipline: 1.4f,
                    weapon: WeaponType.Spear, shield: ShieldType.Heavy, files: 8, general: true),
            });
            var ballista = Unit("Seleucid Ballista", UnitClass.Archer, health: 75f, attack: 17f,
                defense: 5f, armor: 2f, morale: 56f, speed: 2.2f, range: 27f, ammo: 10,
                weapon: WeaponType.Missile, shield: ShieldType.None, size: 8, files: 4,
                shockRadius: 5.5f, shockStrength: 0.055f);
            ballista.FireCooldown = 2.6f;
            ballista.ProjectileSpeed = 26f;
            f.Roster.Add(ballista);
            f.Presets.AddRange(new[]
            {
                Preset("Seleucid Phalanx",
                    "A deep sarissa wall with silver shields, screens and one chariot to disrupt the charge.",
                    ("Seleucid Phalangite", 5), ("Silver Shield", 2), ("Antiochian Hoplite", 1),
                    ("Javelin Skirmisher", 1), ("Cretan Bowmen", 1), ("Companion Lancer", 1),
                    ("Scythed Chariot", 1), ("Antiochus", 1)),
                Preset("Cataphract Hammer",
                    "Armoured horse and scythed chariots smash a hole for the phalangites to widen.",
                    ("Seleucid Phalangite", 3), ("Silver Shield", 2), ("Cataphract", 2),
                    ("Scythed Chariot", 2), ("Camel Archer", 1), ("Javelin Skirmisher", 1),
                    ("Antiochus", 1)),
                Preset("Hellenistic Mix",
                    "Balanced spear, bow and horse with a siege train to break up massed infantry.",
                    ("Seleucid Phalangite", 3), ("Silver Shield", 1), ("Antiochian Hoplite", 1),
                    ("Cretan Bowmen", 2), ("Javelin Skirmisher", 1), ("Companion Lancer", 1),
                    ("Cataphract", 1), ("Seleucid Ballista", 1), ("Antiochus", 1)),
            });
            return f;
        }

        // v2.2: Parthia. The horse-archer army: a wide screen of mounted bows that shoots on the
        // move, a cataphract hammer that decides the fight, and thin foot that only holds ground.
        private static FactionDefinition Parthia()
        {
            var f = Faction("parthia", "Parthia", new Color(0.20f, 0.24f, 0.52f));
            f.Roster.AddRange(new[]
            {
                Unit("Parthian Horse Archer", UnitClass.Archer, health: 88f, attack: 9f,
                    defense: 7f, armor: 3f, morale: 66f, speed: 7.0f, range: 15f, ammo: 12,
                    charge: 3f, mass: 1.3f, discipline: 0.9f,
                    weapon: WeaponType.Missile, shield: ShieldType.None, size: 12, files: 6),
                Unit("Parthian Cataphract", UnitClass.Cavalry, health: 135f, attack: 13f,
                    defense: 11f, armor: 14f, morale: 76f, speed: 5.2f, range: 2f,
                    charge: 13f, mass: 2.4f, discipline: 1.2f,
                    weapon: WeaponType.Lance, shield: ShieldType.Heavy, size: 10, files: 5),
                Unit("Parthian Noble Cavalry", UnitClass.Cavalry, health: 104f, attack: 12f,
                    defense: 9f, armor: 7f, morale: 72f, speed: 6.4f, range: 1.9f,
                    charge: 10f, mass: 1.7f, discipline: 1.05f,
                    weapon: WeaponType.Lance, shield: ShieldType.Light, size: 12, files: 6),
                Unit("Median Spearmen", UnitClass.Infantry, health: 105f, attack: 10f,
                    defense: 11f, armor: 6f, morale: 64f, speed: 3.0f, range: 1.7f,
                    charge: 4f, mass: 1.1f, discipline: 0.95f,
                    weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Eastern Hillman", UnitClass.Infantry, health: 95f, attack: 9f,
                    defense: 8f, armor: 3f, morale: 55f, speed: 3.1f, range: 1.3f,
                    charge: 4f, mass: 0.95f, discipline: 0.7f,
                    weapon: WeaponType.Axe, shield: ShieldType.Light),
                Unit("Parthian Foot Archers", UnitClass.Archer, health: 74f, attack: 8f,
                    defense: 5f, armor: 2f, morale: 54f, speed: 4.0f, range: 15f, ammo: 9,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Surena", UnitClass.Infantry, health: 122f, attack: 14f, defense: 12f,
                    armor: 9f, morale: 88f, charge: 7f, mass: 1.15f, discipline: 1.3f,
                    weapon: WeaponType.Sword, shield: ShieldType.Heavy, files: 8, general: true),
            });
            f.Presets.AddRange(new[]
            {
                Preset("Parthian Host",
                    "Horse-archer screen around a cataphract core, with spears to hold the line.",
                    ("Parthian Horse Archer", 4), ("Parthian Cataphract", 2), ("Median Spearmen", 2),
                    ("Parthian Noble Cavalry", 1), ("Parthian Foot Archers", 1), ("Surena", 1)),
                Preset("Cataphract Charge",
                    "Armoured horse massed for one decisive impact, screened by mounted bows.",
                    ("Parthian Cataphract", 4), ("Parthian Horse Archer", 3),
                    ("Parthian Noble Cavalry", 2), ("Median Spearmen", 1), ("Surena", 1)),
                Preset("Horse Archer Screen",
                    "A true steppe fight: shoot, scatter, and let the enemy tire chasing you.",
                    ("Parthian Horse Archer", 6), ("Parthian Foot Archers", 2),
                    ("Parthian Noble Cavalry", 1), ("Eastern Hillman", 1), ("Surena", 1)),
            });
            return f;
        }

        // v2.2: Ptolemaic Egypt. A Hellenistic phalanx over a native levy, stiffened by Galatian
        // mercenaries and African elephants; the most balanced of the successor kingdoms.
        private static FactionDefinition Egypt()
        {
            var f = Faction("egypt", "Ptolemaic Egypt", new Color(0.16f, 0.50f, 0.48f));
            f.Roster.AddRange(new[]
            {
                Unit("Ptolemaic Phalangite", UnitClass.Infantry, health: 112f, attack: 11f,
                    defense: 13f, armor: 9f, morale: 75f, speed: 2.6f, range: 1.9f,
                    charge: 4f, mass: 1.25f, discipline: 1.3f,
                    weapon: WeaponType.Spear, shield: ShieldType.Heavy),
                Unit("Machimoi", UnitClass.Infantry, health: 98f, attack: 9f, defense: 9f,
                    armor: 4f, morale: 58f, speed: 3.0f, range: 1.5f,
                    charge: 4f, discipline: 0.8f,
                    weapon: WeaponType.Spear, shield: ShieldType.Light),
                Unit("Galatian Mercenary", UnitClass.Infantry, health: 112f, attack: 13f,
                    defense: 9f, armor: 6f, morale: 68f, charge: 8f, mass: 1.05f,
                    discipline: 0.85f, weapon: WeaponType.Sword, shield: ShieldType.Heavy),
                Unit("Ptolemaic Companion Cavalry", UnitClass.Cavalry, health: 102f, attack: 12f,
                    defense: 9f, armor: 7f, morale: 70f, speed: 6.2f, range: 1.9f,
                    charge: 10f, mass: 1.7f, discipline: 1.1f,
                    weapon: WeaponType.Lance, shield: ShieldType.Light, size: 12, files: 6),
                Unit("Egyptian Archers", UnitClass.Archer, health: 76f, attack: 8f,
                    defense: 6f, armor: 3f, morale: 56f, speed: 4.1f, range: 15f, ammo: 9,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("Egyptian Slingers", UnitClass.Archer, health: 74f, attack: 8f,
                    defense: 5f, armor: 2f, morale: 56f, speed: 4.2f, range: 14f, ammo: 9,
                    weapon: WeaponType.Missile, shield: ShieldType.None, files: 12),
                Unit("African Elephant", UnitClass.Cavalry, health: 240f, attack: 15f,
                    defense: 9f, armor: 11f, morale: 66f, speed: 4.4f, range: 2.2f,
                    charge: 15f, mass: 3.0f, discipline: 0.7f,
                    weapon: WeaponType.Lance, shield: ShieldType.None, size: 6, files: 3),
                Unit("Ptolemy", UnitClass.Infantry, health: 122f, attack: 13f,
                    defense: 13f, armor: 10f, morale: 88f, speed: 2.8f, range: 1.9f,
                    charge: 5f, mass: 1.25f, discipline: 1.35f,
                    weapon: WeaponType.Spear, shield: ShieldType.Heavy, files: 8, general: true),
            });
            f.Presets.AddRange(new[]
            {
                Preset("Ptolemaic Phalanx",
                    "Sarissa wall with a Galatian flank guard, archers and one elephant.",
                    ("Ptolemaic Phalangite", 5), ("Galatian Mercenary", 2), ("Machimoi", 1),
                    ("Egyptian Archers", 1), ("Ptolemaic Companion Cavalry", 1),
                    ("African Elephant", 1), ("Ptolemy", 1)),
                Preset("Nile Levy",
                    "Cheap native mass behind a small professional core.",
                    ("Machimoi", 4), ("Ptolemaic Phalangite", 3), ("Egyptian Archers", 2),
                    ("Egyptian Slingers", 2), ("Ptolemaic Companion Cavalry", 1), ("Ptolemy", 1)),
                Preset("Elephant Guard",
                    "Heavy beasts and mercenaries punch while the phalanx follows up.",
                    ("African Elephant", 2), ("Galatian Mercenary", 3), ("Ptolemaic Phalangite", 3),
                    ("Ptolemaic Companion Cavalry", 2), ("Egyptian Archers", 1), ("Ptolemy", 1)),
            });
            return f;
        }
    }
}
