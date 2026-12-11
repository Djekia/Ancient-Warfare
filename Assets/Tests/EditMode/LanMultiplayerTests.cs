using System.Threading;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Sim;
using AncientWarfare.Sim.Net;

namespace AncientWarfare.Tests
{
    public class LanMultiplayerTests
    {
        private static BattleSimulation MakeTestSim()
        {
            var def = new UnitDefinition { UnitName = "Test", UnitSize = 4, Files = 2, Speed = 3f };
            var sim = new BattleSimulation();
            sim.Setup(def, new[]
            {
                new FormationSpec { Anchor = new Vector3(-20f, 0f, 0f), Team = 0, Color = Color.red, Def = def },
                new FormationSpec { Anchor = new Vector3(20f, 0f, 0f), Team = 1, Color = Color.blue, Def = def },
            });
            sim.Services.Terrain.SetFlat();
            return sim;
        }

        [Test]
        public void HostAndClient_ConnectSyncLobbyAndRunDeterministicLockstep()
        {
            const int port = 17789;
            using var host = new LanMultiplayerSession();
            using var client = new LanMultiplayerSession();

            bool hostStarted = false, clientStarted = false;
            host.OnBattleStartReceived += _ => hostStarted = true;
            client.OnBattleStartReceived += _ => clientStarted = true;

            Assert.IsTrue(host.StartHost(port, new MpMatchConfig
            {
                FactionA = "rome", FactionB = "carthage", MapId = "grassland", Mode = (int)BattleMode.HoldGround
            }));
            Assert.IsTrue(client.StartClient("127.0.0.1", port, "Tester"));

            for (int i = 0; i < 60 && (host.Phase != MpPhase.Lobby || client.Phase != MpPhase.Lobby); i++)
            {
                host.Poll();
                client.Poll();
                Thread.Sleep(10);
            }
            Assert.AreEqual(MpPhase.Lobby, host.Phase, "host must enter lobby");
            Assert.AreEqual(MpPhase.Lobby, client.Phase, "client must enter lobby");

            client.SendClientChoice("greece", "", true, "Tester");
            for (int i = 0; i < 40 && !host.Config.ClientReady; i++)
            {
                host.Poll();
                client.Poll();
                Thread.Sleep(10);
            }
            Assert.IsTrue(host.Config.ClientReady, "host must receive client ready");
            Assert.AreEqual("greece", host.Config.FactionB);

            Assert.IsTrue(host.HostStartBattle());
            for (int i = 0; i < 40 && !clientStarted; i++)
            {
                host.Poll();
                client.Poll();
                Thread.Sleep(10);
            }
            Assert.IsTrue(hostStarted && clientStarted, "both peers must enter battle");

            var simHost = MakeTestSim();
            var simClient = MakeTestSim();

            host.QueueBattleOrder(new NetOrder { Type = "move", FormationId = 0, X = 0f, Y = 0f, Z = 5f });
            client.QueueBattleOrder(new NetOrder { Type = "move", FormationId = 1, X = 0f, Y = 0f, Z = -5f });

            int hTick = 0, cTick = 0;
            for (int step = 0; step < 200 && (hTick < 12 || cTick < 12); step++)
            {
                host.Poll();
                client.Poll();
                if (hTick < 12 && host.PrepareTick(simHost, hTick)) { simHost.Tick(GameClock.FIXED_DT); hTick++; }
                if (cTick < 12 && client.PrepareTick(simClient, cTick)) { simClient.Tick(GameClock.FIXED_DT); cTick++; }
                Thread.Sleep(5);
            }

            Assert.AreEqual(12, hTick, "host must advance 12 lockstep ticks");
            Assert.AreEqual(12, cTick, "client must advance 12 lockstep ticks");
            for (int s = 0; s < simHost.Soldiers.Count; s++)
            {
                Assert.AreEqual(simHost.Soldiers.Positions[s].x, simClient.Soldiers.Positions[s].x, 0.0001f);
                Assert.AreEqual(simHost.Soldiers.Positions[s].z, simClient.Soldiers.Positions[s].z, 0.0001f);
            }
        }
    }
}
