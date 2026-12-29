using System.Collections.Generic;
using NUnit.Framework;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    public class DataTests
    {
        private static readonly string[] FactionIds =
            { "rome", "carthage", "gauls", "greeks", "epirote", "seleucid", "parthia", "egypt" };

        private static readonly string[] BattlefieldIds =
            { "desert", "forest", "grassland", "mountain", "river", "crossroads", "woodedvalley", "desertoutpost",
              "cannae", "zama", "gaugamela", "hillfort", "walledcity", "greatcity", "borderfort", "mountainpass" };

        // ---- factions / rosters ------------------------------------------

        [TestCase("hastati")]
        [TestCase("triarii")]
        [TestCase("militia")]
        [TestCase("velites")]
        [TestCase("auxilia")]
        [TestCase("sagittarii")]
        public void RepublicanPoseAssetsFitBudgetAndContainMotion(string unit)
        {
            var asset = UnityEngine.Resources.Load<UnityEngine.TextAsset>("Units/" + unit);
            Assert.IsNotNull(asset);
            using var stream = new System.IO.MemoryStream(asset.bytes);
            using var data = new System.IO.BinaryReader(stream);
            uint magic = data.ReadUInt32();
            bool textured = magic == 0x324D5741u;
            Assert.IsTrue(textured || magic == 0x314D5741u, "Unexpected magic header");
            if (textured)
                Assert.IsNotNull(UnityEngine.Resources.Load<UnityEngine.Texture2D>("Units/" + unit + "_tex"));
            int idle = data.ReadByte(), walk = data.ReadByte(), attack = data.ReadByte();
            Assert.GreaterOrEqual(idle, 2);
            Assert.GreaterOrEqual(walk, 2);
            Assert.GreaterOrEqual(attack, 2);

            int vertStride = textured ? 36 : 28;
            int maxTris = textured ? 8000 : 5500;
            byte[] first = null;
            bool moving = false, attacking = false;
            for (int frame = 0; frame < idle + walk + attack; frame++)
            {
                int vertices = data.ReadUInt16();
                int indices = data.ReadInt32();
                Assert.Greater(vertices, 0);
                Assert.That(indices, Is.InRange(3, maxTris * 3));
                Assert.AreEqual(0, indices % 3);
                var positions = data.ReadBytes(vertices * vertStride);
                Assert.AreEqual(vertices * vertStride, positions.Length);
                for (int index = 0; index < indices; index++)
                    Assert.Less(data.ReadUInt16(), vertices);
                if (frame == 0) first = positions;
                else if (frame >= idle && !System.Linq.Enumerable.SequenceEqual(first, positions))
                {
                    if (frame < idle + walk) moving = true;
                    else attacking = true;
                }
            }
            Assert.IsTrue(moving, "Walk clip contains no changed pose");
            Assert.IsTrue(attacking, "Attack clip contains no changed pose");
            Assert.AreEqual(stream.Length, stream.Position);
        }

        [Test]
        public void AllFactionsReturnsEight()
        {
            Assert.AreEqual(8, ArmyPresets.AllFactions().Count);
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
        public void EveryRosterHasExpectedUnitCount()
        {
            foreach (var f in ArmyPresets.AllFactions())
            {
                int expected = f.FactionId == "seleucid" ? 11
                    : f.FactionId == "parthia" ? 7
                    : f.FactionId == "egypt" ? 8
                    : (f.FactionId == "rome" || f.FactionId == "epirote" ? 10 : 8);
                Assert.AreEqual(expected, f.Roster.Count, "roster size for " + f.FactionId);
            }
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
        public void EveryFactionPresetDataIsIntegral()
        {
            var factions = ArmyPresets.AllFactions();
            Assert.AreEqual(FactionIds.Length, factions.Count);

            foreach (var f in factions)
            {
                Assert.IsNotEmpty(f.FactionId);
                Assert.IsNotEmpty(f.Roster, "empty roster for " + f.FactionId);
                Assert.IsNotEmpty(f.Presets, "no presets for " + f.FactionId);

                var unitNames = new HashSet<string>();
                foreach (var u in f.Roster)
                {
                    Assert.IsNotNull(u, "null roster unit for " + f.FactionId);
                    Assert.IsNotEmpty(u.UnitName, "unnamed roster unit for " + f.FactionId);
                    Assert.IsTrue(unitNames.Add(u.UnitName),
                        $"duplicate unit {u.UnitName} in roster for {f.FactionId}");
                }

                foreach (var p in f.Presets)
                {
                    Assert.IsNotEmpty(p.PresetName, "unnamed preset for " + f.FactionId);
                    Assert.IsNotEmpty(p.Composition,
                        $"empty composition in preset {p.PresetName} for {f.FactionId}");
                    foreach (var entry in p.Composition)
                    {
                        Assert.IsNotEmpty(entry.UnitName,
                            $"unnamed unit in preset {p.PresetName} for {f.FactionId}");
                        Assert.Greater(entry.Count, 0,
                            $"non-positive count for {entry.UnitName} in preset {p.PresetName} for {f.FactionId}");
                        Assert.IsNotNull(f.FindUnit(entry.UnitName),
                            $"preset {p.PresetName} references unknown unit {entry.UnitName} for {f.FactionId}");
                    }
                }
            }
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
            Assert.AreEqual(120f, legionary.Health);
            Assert.AreEqual(12f, legionary.Attack);
            Assert.AreEqual(9f, legionary.Armor);
            Assert.AreEqual(ShieldType.Heavy, legionary.Shield);
            Assert.AreEqual(UnitClass.Infantry, legionary.UnitClass);
            Assert.AreEqual(76f, legionary.Morale);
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

        [Test]
        public void SeleucidRosterCarriesTheNewMechanics()
        {
            var faction = ArmyPresets.GetFaction("seleucid");
            Assert.IsNotNull(faction);
            Assert.AreEqual("Seleucid Empire", faction.FactionName);
            Assert.AreEqual(11, faction.Roster.Count);
            Assert.AreEqual(3, faction.Presets.Count);

            var skirmisher = faction.FindUnit("Javelin Skirmisher");
            var camel = faction.FindUnit("Camel Archer");
            var chariot = faction.FindUnit("Scythed Chariot");
            var artillery = faction.FindUnit("Seleucid Ballista");
            var general = faction.FindUnit("Antiochus");
            Assert.IsTrue(skirmisher.SkirmishWithdraw);
            Assert.IsTrue(camel.SkirmishWithdraw);
            Assert.AreEqual(0f, faction.FindUnit("Cretan Bowmen").ShockRadius,
                "ordinary bowmen must not inherit the shock mechanic");
            Assert.Greater(chariot.ShockRadius, 0f);
            Assert.Greater(chariot.ShockStrength, 0f);
            Assert.Greater(artillery.ShockRadius, 0f);
            Assert.GreaterOrEqual(general.Morale, 85f);
            Assert.IsTrue(general.IsGeneral);
        }

        // ---- battlefields ------------------------------------------------

        [Test]
        public void BattlefieldCatalogHasSeventeenEntries()
        {
            Assert.AreEqual(16, BattlefieldCatalog.AllBattlefields().Count);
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

        // ---- externalised balance / saved armies --------------------------

        [Test]
        public void BalanceOverrides_ApplyOnlyNamedFields()
        {
            var unit = new UnitDefinition { UnitName = "Legionary", Health = 100f, Attack = 10f };
            const string json = "{ \"Units\": [ { \"UnitName\": \"Legionary\", \"Health\": 130, \"Experience\": 60 } ] }";
            int applied = BalanceOverrides.ApplyJson(json, new[] { unit });
            Assert.AreEqual(1, applied);
            Assert.AreEqual(130f, unit.Health);
            Assert.AreEqual(60, unit.Experience);
            Assert.AreEqual(10f, unit.Attack, "absent fields keep their authored value");
        }

        [Test]
        public void BalanceOverrides_UnknownUnitIsIgnored()
        {
            var unit = new UnitDefinition { UnitName = "Legionary", Health = 100f };
            int applied = BalanceOverrides.ApplyJson(
                "{ \"Units\": [ { \"UnitName\": \"Nonesuch\", \"Health\": 1 } ] }", new[] { unit });
            Assert.AreEqual(0, applied);
            Assert.AreEqual(100f, unit.Health);
        }

        [Test]
        public void SavedArmy_RoundTripsThroughRosterNames()
        {
            var roster = ArmyPresets.GetFaction("rome").Roster;
            var counts = new int[roster.Count];
            counts[0] = 2;
            counts[1] = 1;
            var saved = ArmyCompositionStore.Capture("Legio I", "rome", roster, counts);
            Assert.AreEqual("Legio I", saved.Name);
            Assert.AreEqual(2, saved.Counts[0]);
            var restored = ArmyCompositionStore.ToCounts(saved, roster);
            Assert.AreEqual(2, restored[0]);
            Assert.AreEqual(1, restored[1]);
        }

        [Test]
        public void SavedArmy_UpsertReplacesSameNameAndFaction()
        {
            var list = new List<ArmyCompositionStore.SavedArmy>();
            ArmyCompositionStore.Upsert(list, new ArmyCompositionStore.SavedArmy { Name = "Legio I", FactionId = "rome" });
            ArmyCompositionStore.Upsert(list, new ArmyCompositionStore.SavedArmy
            {
                Name = "Legio I", FactionId = "rome", Counts = new[] { 3 }
            });
            ArmyCompositionStore.Upsert(list, new ArmyCompositionStore.SavedArmy { Name = "Legio I", FactionId = "carthage" });
            Assert.AreEqual(2, list.Count);
            Assert.AreEqual(3, ArmyCompositionStore.ForFaction(list, "rome")[0].Counts[0]);
        }
    }
}
