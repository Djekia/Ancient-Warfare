using System.Collections;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Presentation;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    // End-to-end live BattleBootstrap regression for City Siege battering rams:
    // verifies SetupBattlefield -> Setup binding, equipping with any selected unit,
    // right-clicking a chosen city gate, rolling/breaching, and unequipping on demand.
    public class CitySiegePlayModeTests
    {
        private GameObject _root;

        [TearDown]
        public void Cleanup()
        {
            if (_root != null) Object.Destroy(_root);
            _root = null;
        }

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator LiveCitySiege_EquipRam_RightClickGate_MoveAndDrop_WorksWithoutFreeze()
        {
            _root = new GameObject("LiveCitySiegeTest");
            var boot = _root.AddComponent<BattleBootstrap>();
            var rules = BattleRules.Standard;
            rules.Mode = BattleMode.CitySiege;
            rules.SiegeAttackerTeam = 0;
            rules.SiegeRams = 2;

            Assert.IsTrue(boot.StartCustomBattle("greeks", "", "rome", "", "walledcity", 0, rules, null, null));
            yield return null;

            Assert.IsNotNull(boot.Sim.Siege, "SiegeSystem must exist");
            Assert.IsNotNull(boot.Sim.Siege.Soldiers, "SiegeSystem.Soldiers must be bound after BuildBattle");
            Assert.AreEqual(2, boot.Sim.Siege.Rams.Count, "City Siege attacker must spawn 2 battering rams");

            // Find first player unit and equip ram 0 during deployment.
            int playerFid = -1;
            var forms = boot.Sim.FormationSystem.Formations;
            for (int i = 0; i < forms.Count; i++)
                if (forms[i].Team == 0 && boot.Sim.AliveCount(i) > 0) { playerFid = i; break; }
            Assert.GreaterOrEqual(playerFid, 0);

            boot.SelectFormation(playerFid);
            boot.OrderEquipNearestRam();
            Assert.GreaterOrEqual(forms[playerFid].RamId, 0, "selected unit must immediately crew ram in deploy");
            int ramId = forms[playerFid].RamId;
            Vector3 startRamPos = boot.Sim.Siege.Rams[ramId].Position;

            // Start battle and right-click an intact city gate.
            boot.BeginBattle();
            int targetGate = -1;
            var st = boot.Sim.Services.Structures;
            for (int i = 0; i < st.Count; i++)
                if (st.IsGate(i) && !st.IsBreached(i)) { targetGate = i; break; }
            Assert.GreaterOrEqual(targetGate, 0);

            Vector2 gp = st.GatePosition(targetGate);
            boot.OrderGroundOrAttack(new Vector3(gp.x, 0f, gp.y));

            // Advance sim ticks and confirm the ram + crew physically advance toward the gate.
            for (int t = 0; t < 60; t++) boot.Sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(targetGate, boot.Sim.Siege.Rams[ramId].TargetGateId);
            Assert.Greater(Vector3.Distance(startRamPos, boot.Sim.Siege.Rams[ramId].Position), 2.5f,
                "crewed ram must roll toward the right-clicked gate");

            // Unequip at any time via OrderDropRam and confirm unit detaches cleanly.
            boot.OrderDropRam();
            boot.Sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(-1, forms[playerFid].RamId, "OrderDropRam must detach crew at any time");
            Assert.IsFalse(boot.Sim.Siege.Rams[ramId].IsCrewed, "dropped ram must become uncrewed");

            // Order detached unit to move elsewhere and confirm it moves freely.
            Vector3 afterDrop = boot.Sim.FormationCenter(playerFid);
            boot.OrderGroundOrAttack(afterDrop + new Vector3(-12f, 0f, 8f));
            for (int t = 0; t < 60; t++) boot.Sim.Tick(GameClock.FIXED_DT);
            Assert.Greater(Vector3.Distance(afterDrop, boot.Sim.FormationCenter(playerFid)), 2f,
                "detached unit must move freely on ground right-click");
        }
    }
}
