using System.Threading;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Sim;
using AncientWarfare.Sim.Net;

namespace AncientWarfare.Tests
{
    // Regression coverage for lockstep turn application. The original long
    // LanMultiplayerTests test only exercises the happy path where both peers tick
    // from the start. These pin the failure modes found while wiring
    // BattleBootstrap: a fast peer's TURN arriving before the slow peer's first
    // PrepareTick, PrepareTick polled repeatedly at the same boundary (ticker
    // retry), and local orders queued while waiting for the peer.
    public class LanMultiplayerRegressionTests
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

        private static (LanMultiplayerSession host, LanMultiplayerSession client) ConnectPair(int port)
        {
            var host = new LanMultiplayerSession();
            var client = new LanMultiplayerSession();
            Assert.IsTrue(host.StartHost(port, new MpMatchConfig
            {
                FactionA = "rome", FactionB = "carthage", MapId = "grassland", Mode = (int)BattleMode.Field
            }), "host must start listening");
            Assert.IsTrue(client.StartClient("127.0.0.1", port, "Tester"), "client must start connecting");
            for (int i = 0; i < 80 && (host.Phase != MpPhase.Lobby || client.Phase != MpPhase.Lobby); i++)
            {
                host.Poll();
                client.Poll();
                Thread.Sleep(10);
            }
            Assert.AreEqual(MpPhase.Lobby, host.Phase, "host must enter lobby");
            Assert.AreEqual(MpPhase.Lobby, client.Phase, "client must enter lobby");
            Assert.IsTrue(host.HostStartBattle(), "host must start the battle");
            for (int i = 0; i < 80 && (!host.IsInBattle || !client.IsInBattle); i++)
            {
                host.Poll();
                client.Poll();
                Thread.Sleep(10);
            }
            Assert.IsTrue(host.IsInBattle && client.IsInBattle, "both peers must be in battle");
            return (host, client);
        }

        [Test]
        public void FastPeerOrder_StillAppliedBySlowPeerOnFirstLockstepTurn()
        {
            const int port = 17791;
            var (host, client) = ConnectPair(port);
            using (host)
            using (client)
            {
                var simHost = MakeTestSim();
                var simClient = MakeTestSim();

                // Client queues its move immediately, before the host ticks at all.
                client.QueueBattleOrder(new NetOrder { Type = "move", FormationId = 1, X = 0f, Y = 0f, Z = -5f });

                // The client's first gate call flushes its TURN (turn InputDelayTurns).
                Assert.IsTrue(client.PrepareTick(simClient, 0),
                    "client must be allowed its first tick (turn 0 pre-seeded empty on both sides)");

                // Host starts late; its own turn 0 is empty, the client's move must
                // still reach the host sim at the turn where it belongs.
                int hTick = 0;
                for (int step = 0; step < 400 && hTick < 8; step++)
                {
                    host.Poll();
                    client.Poll();
                    if (host.PrepareTick(simHost, hTick)) { simHost.Tick(GameClock.FIXED_DT); hTick++; }
                    if (client.PrepareTick(simClient, hTick)) { simClient.Tick(GameClock.FIXED_DT); }
                    Thread.Sleep(5);
                }
                Assert.AreEqual(8, hTick);
                var enemyForm = simHost.FormationSystem.Formations[1];
                Assert.IsTrue(enemyForm.HasOrder, "host must have applied the client move order for formation 1");
                Assert.AreEqual(-5f, enemyForm.OrderTarget.z, 0.5f);
            }
        }

        [Test]
        public void PrepareTick_AppliesBothBatchesExactlyOncePerTurn()
        {
            const int port = 17792;
            var (host, client) = ConnectPair(port);
            using (host)
            using (client)
            {
                var simHost = MakeTestSim();
                var simClient = MakeTestSim();

                host.QueueBattleOrder(new NetOrder { Type = "move", FormationId = 0, X = -10f, Y = 0f, Z = 3f });
                client.QueueBattleOrder(new NetOrder { Type = "move", FormationId = 1, X = 10f, Y = 0f, Z = -3f });

                int h = 0, c = 0;
                for (int step = 0; step < 500 && (h < 14 || c < 14); step++)
                {
                    host.Poll();
                    client.Poll();
                    // Deliberately call the gate twice at each boundary (ticker retry path).
                    if (h < 14)
                    {
                        host.PrepareTick(simHost, h);
                        if (host.PrepareTick(simHost, h)) { simHost.Tick(GameClock.FIXED_DT); h++; }
                    }
                    if (c < 14)
                    {
                        client.PrepareTick(simClient, c);
                        if (client.PrepareTick(simClient, c)) { simClient.Tick(GameClock.FIXED_DT); c++; }
                    }
                    Thread.Sleep(5);
                }
                Assert.AreEqual(14, h);
                Assert.AreEqual(14, c);
                for (int s = 0; s < simHost.Soldiers.Count; s++)
                {
                    Assert.AreEqual(simHost.Soldiers.Positions[s].x, simClient.Soldiers.Positions[s].x, 0.0001f, $"soldier {s} x diverged");
                    Assert.AreEqual(simHost.Soldiers.Positions[s].z, simClient.Soldiers.Positions[s].z, 0.0001f, $"soldier {s} z diverged");
                }
                Assert.IsTrue(simHost.FormationSystem.Formations[0].HasOrder, "host move must be applied on host sim");
                Assert.IsTrue(simHost.FormationSystem.Formations[1].HasOrder, "client move must be applied on host sim");
            }
        }

        [Test]
        public void PrepareTick_WaitingForPeer_DoesNotDropLocalOrders()
        {
            const int port = 17793;
            var (host, client) = ConnectPair(port);
            using (host)
            using (client)
            {
                var simHost = MakeTestSim();
                var simClient = MakeTestSim();

                host.QueueBattleOrder(new NetOrder { Type = "move", FormationId = 0, X = 0f, Y = 0f, Z = 7f });

                // Host polls its gate many times before the client ever sends.
                for (int i = 0; i < 20; i++) host.PrepareTick(simHost, 0);
                host.Poll();

                int h = 0, c = 0;
                for (int step = 0; step < 400 && (h < 10 || c < 10); step++)
                {
                    host.Poll();
                    client.Poll();
                    if (h < 10 && host.PrepareTick(simHost, h)) { simHost.Tick(GameClock.FIXED_DT); h++; }
                    if (c < 10 && client.PrepareTick(simClient, c)) { simClient.Tick(GameClock.FIXED_DT); c++; }
                    Thread.Sleep(5);
                }
                Assert.AreEqual(10, h);
                Assert.AreEqual(10, c);
                Assert.IsTrue(simClient.FormationSystem.Formations[0].HasOrder,
                    "client must have applied the host move even after the host pre-polled its gate");
                Assert.AreEqual(7f, simClient.FormationSystem.Formations[0].OrderTarget.z, 0.5f);
            }
        }

        [Test]
        public void DivergentSim_DesyncIsDetectedAndReported()
        {
            const int port = 17794;
            var (host, client) = ConnectPair(port);
            using (host)
            using (client)
            {
                int desyncTurn = -99;
                host.OnDesync += (turn, local, remote) => desyncTurn = turn;

                var simHost = MakeTestSim();
                var simClient = MakeTestSim();

                // Drive both sides normally first so hashes flow.
                int h = 0, c = 0;
                for (int step = 0; step < 300 && (h < 10 || c < 10); step++)
                {
                    host.Poll(); client.Poll();
                    if (h < 10 && host.PrepareTick(simHost, h)) { simHost.Tick(GameClock.FIXED_DT); h++; }
                    if (c < 10 && client.PrepareTick(simClient, c)) { simClient.Tick(GameClock.FIXED_DT); c++; }
                    Thread.Sleep(5);
                }
                Assert.AreEqual(10, h);
                Assert.AreEqual(10, c);
                Assert.IsFalse(host.DesyncDetected, "identical lockstep play must not desync");

                // Force divergence: secretly apply a local-only order on the client sim.
                simClient.EnqueueMove(1, new Vector3(0f, 0f, 42f));

                // Keep both ticking; the poisoned client's next applied hash must differ.
                for (int step = 0; step < 400 && !host.DesyncDetected && !client.DesyncDetected; step++)
                {
                    host.Poll(); client.Poll();
                    if (h < 40 && host.PrepareTick(simHost, h)) { simHost.Tick(GameClock.FIXED_DT); h++; }
                    if (c < 40 && client.PrepareTick(simClient, c)) { simClient.Tick(GameClock.FIXED_DT); c++; }
                    Thread.Sleep(5);
                }
                Assert.IsTrue(host.DesyncDetected || client.DesyncDetected || desyncTurn >= 0,
                    "a secretly diverged sim must be caught by the hash exchange");
                Assert.IsTrue(host.DesyncTurn >= 0 || client.DesyncTurn >= 0);
            }
        }
    }
}
