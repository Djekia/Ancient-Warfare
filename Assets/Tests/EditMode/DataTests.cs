using System.Collections.Generic;
using NUnit.Framework;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    public class DataTests
    {
        private static readonly string[] FactionIds = { "rome", "carthage", "gauls", "greeks" };

        private static readonly string[] BattlefieldIds =
            { "coast", "desert", "forest", "grassland", "mountain", "river" };

        // ---- factions / rosters ------------------------------------------

        [Test]
        public void AllFactionsReturnsFour()
        {
            Assert.AreEqual(4, ArmyPresets.AllFactions().Count);
        }

        [Test]
        public void GetFactionReturnsAllKnownIds()
        {
            foreach (var id in FactionIds)
                Assert.IsNotNull(ArmyPresets.GetFaction(id), "missing faction: " + id);
        }

        [Test]
        public void GetFactionUnknownReturnsNull()
        {
            Assert.IsNull(ArmyPresets.GetFaction("not-a-faction"));
        }

        [Test]
        public void EveryRosterHasFiveUnits()
        {
            foreach (var f in ArmyPresets.AllFactions())
                Assert.AreEqual(5, f.Roster.Count, "roster size for " + f.FactionId);
        }

        [Test]
        public void EveryFactionHasThreePresets()
        {
            foreach (var f in ArmyPresets.AllFactions())
                Assert.AreEqual(3, f.Presets.Count, "preset count for " + f.FactionId);
        }

        [Test]
        public void EveryPresetEntryResolvesToRoster()
        {
            foreach (var f in ArmyPresets.AllFactions())
                foreach (var p in f.Presets)
                    foreach (var entry in p.Composition)
                        Assert.IsNotNull(f.FindUnit(entry.UnitName),
                            $"preset {p.PresetName} references unknown unit {entry.UnitName}");
        }

        [Test]
        public void EveryRosterHasExactlyOneGeneral()
        {
            foreach (var f in ArmyPresets.AllFactions())
            {
                int generals = 0;
                foreach (var u in f.Roster) if (u.IsGeneral) generals++;
                Assert.AreEqual(1, generals, "general count for " + f.FactionId);
            }
        }

        // ---- spot-check stats --------------------------------------------

        [Test]
        public void RomeLegionaryStatsMatch()
        {
            var legionary = ArmyPresets.GetFaction("rome").FindUnit("Legionary");
            Assert.IsNotNull(legionary);
            Assert.AreEqual(110f, legionary.Health);
            Assert.AreEqual(12f, legionary.Attack);
            Assert.AreEqual(8f, legionary.Armor);
            Assert.AreEqual(ShieldType.Heavy, legionary.Shield);
            Assert.AreEqual(UnitClass.Infantry, legionary.UnitClass);
            Assert.AreEqual(72f, legionary.Morale);
        }

        [Test]
        public void CarthageHannibalStatsMatch()
        {
            var hannibal = ArmyPresets.GetFaction("carthage").FindUnit("Hannibal");
            Assert.IsNotNull(hannibal);
            Assert.AreEqual(88f, hannibal.Morale);
            Assert.IsTrue(hannibal.IsGeneral);
            Assert.AreEqual(14f, hannibal.Attack);
        }

        [Test]
        public void GreekSpartanRoyalGuardStatsMatch()
        {
            var guard = ArmyPresets.GetFaction("greeks").FindUnit("Spartan Royal Guard");
            Assert.IsNotNull(guard);
            Assert.AreEqual(125f, guard.Health);
            Assert.AreEqual(15f, guard.Defense);
            Assert.AreEqual(ShieldType.Heavy, guard.Shield);
        }

        // ---- battlefields ------------------------------------------------

        [Test]
        public void BattlefieldCatalogHasSixEntries()
        {
            Assert.AreEqual(6, BattlefieldCatalog.AllBattlefields().Count);
        }

        [Test]
        public void BattlefieldCatalogIdsCorrect()
        {
            var all = BattlefieldCatalog.AllBattlefields();
            Assert.AreEqual(BattlefieldIds.Length, all.Count);
            for (int i = 0; i < all.Count; i++)
                Assert.AreEqual(BattlefieldIds[i], all[i].Id);
        }

        [Test]
        public void BattlefieldGetReturnsAllKnownIds()
        {
            foreach (var id in BattlefieldIds)
                Assert.IsNotNull(BattlefieldCatalog.Get(id), "missing battlefield: " + id);
        }

        [Test]
        public void BattlefieldGetUnknownReturnsNull()
        {
            Assert.IsNull(BattlefieldCatalog.Get("not-a-battlefield"));
        }

        [Test]
        public void BattlefieldsHaveIdentifiersAndNames()
        {
            foreach (var b in BattlefieldCatalog.AllBattlefields())
            {
                Assert.IsNotEmpty(b.Id);
                Assert.IsNotEmpty(b.BattlefieldName);
            }
        }
    }
}
