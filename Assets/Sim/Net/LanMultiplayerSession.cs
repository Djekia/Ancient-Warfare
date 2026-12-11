using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace AncientWarfare.Sim.Net
{
    public enum MpRole { None, Host, Client }
    public enum MpPhase { Idle, Listening, Connecting, Lobby, InBattle, Disconnected }

    [Serializable]
    public sealed class MpMatchConfig
    {
        public string FactionA = "rome";
        public string PresetA = "";
        public string FactionB = "carthage";
        public string PresetB = "";
        public string MapId = "grassland";
        public int Weather = -1;
        public int Mode = 0; // BattleMode ordinal
        public int TimeLimitSeconds = 0;
        public int SiegeAttackerTeam = 0;
        public int SiegeRams = 2;
        public string HostName = "Host";
        public string ClientName = "Friend";
        public bool ClientReady = false;
    }

    [Serializable]
    public sealed class NetOrder
    {
        public string Type = "";
        public int FormationId = -1;
        public int TargetId = -1;
        public int GateId = -1;
        public int Layout = 0;
        public int Files = 0;
        public float X, Y, Z;
        public bool HasYaw;
        public float Yaw;
        public float Delta;
    }

    [Serializable]
    internal sealed class TurnPacket
    {
        public int Turn;
        public NetOrder[] Orders;
        // Hash of the sender's sim state AFTER applying turn (Turn - InputDelayTurns).
        // Lets each peer detect divergence at the turn where it first split.
        public int StateHash;
    }

    [Serializable]
    internal sealed class ClientChoicePacket
    {
        public string FactionB = "carthage";
        public string PresetB = "";
        public bool Ready = false;
        public string Name = "Friend";
    }

    // Direct TCP LAN / VPN (Hamachi, Radmin VPN) multiplayer session.
    // Runs on a single main-thread Poll() loop with non-blocking socket reads so Unity
    // callers need zero locks, and uses deterministic 10 Hz lockstep turns (2 sim ticks/turn)
    // with a 2-turn input buffer for smooth play over VPN latency.
    public sealed class LanMultiplayerSession : IDisposable
    {
        public const int DefaultPort = 7777;
        public const int TicksPerTurn = 2;
        public const int InputDelayTurns = 2;

        public MpRole Role { get; private set; } = MpRole.None;
        public MpPhase Phase { get; private set; } = MpPhase.Idle;
        public int LocalTeam => Role == MpRole.Client ? 1 : 0;
        public bool IsActive => Role != MpRole.None && Phase != MpPhase.Idle;
        public bool IsInBattle => Phase == MpPhase.InBattle;
        public bool WaitingForPeer { get; private set; }
        public string StatusMessage { get; private set; } = "";
        public int Port { get; private set; } = DefaultPort;

        public MpMatchConfig Config = new MpMatchConfig();

        public event Action<MpMatchConfig> OnBattleStartReceived;
        public event Action<string> OnDisconnected;
        // Raised when the peer's state hash for a turn disagrees with ours — the two
        // simulations have diverged and the battle cannot be trusted past that turn.
        public event Action<int, int, int> OnDesync;
        public bool DesyncDetected { get; private set; }
        public int DesyncTurn { get; private set; } = -1;

        private TcpListener _listener;
        private TcpClient _client;
        private NetworkStream _stream;
        private IAsyncResult _connectResult;
        private readonly StringBuilder _rxBuffer = new StringBuilder(4096);
        private readonly byte[] _rxScratch = new byte[4096];

        private readonly List<NetOrder> _localOutbox = new List<NetOrder>();
        private readonly Dictionary<int, NetOrder[]> _localTurns = new Dictionary<int, NetOrder[]>();
        private readonly Dictionary<int, NetOrder[]> _remoteTurns = new Dictionary<int, NetOrder[]>();
        private readonly Queue<NetOrder> _incomingDeployOrders = new Queue<NetOrder>();
        private bool _remoteBeginBattle;
        private int _lastSentTurn = -1;
        private int _lastAppliedTurn = -1;
        private readonly Dictionary<int, int> _localHashes = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _remoteHashes = new Dictionary<int, int>();
        private float _keepaliveTimer;

        public static List<string> GetLocalIPv4Addresses()
        {
            var vpn = new List<string>();
            var lan = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    string desc = ((ni.Name ?? "") + " " + (ni.Description ?? "")).ToLowerInvariant();
                    bool isVpn = desc.Contains("radmin") || desc.Contains("hamachi") || desc.Contains("vpn");
                    foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string addr = ip.Address.ToString();
                        if (addr.StartsWith("127.") || addr.StartsWith("169.254.")) continue;
                        if (isVpn || addr.StartsWith("26.") || addr.StartsWith("25."))
                            vpn.Add(addr + (isVpn ? " (VPN)" : ""));
                        else
                            lan.Add(addr);
                    }
                }
            }
            catch { }
            vpn.AddRange(lan);
            if (vpn.Count == 0) vpn.Add("127.0.0.1");
            return vpn;
        }

        public bool StartHost(int port = DefaultPort, MpMatchConfig initial = null)
        {
            Disconnect();
            Port = port > 0 && port <= 65535 ? port : DefaultPort;
            if (initial != null) Config = initial;
            Config.ClientReady = false;
            try
            {
                _listener = new TcpListener(IPAddress.Any, Port);
                _listener.Start();
                Role = MpRole.Host;
                Phase = MpPhase.Listening;
                StatusMessage = $"Hosting on port {Port}. Waiting for friend to join...";
                return true;
            }
            catch (Exception ex)
            {
                StatusMessage = "Could not host: " + ex.Message;
                Disconnect();
                return false;
            }
        }

        public bool StartClient(string hostIp, int port = DefaultPort, string playerName = "Friend")
        {
            Disconnect();
            Port = port > 0 && port <= 65535 ? port : DefaultPort;
            string trimmed = (hostIp ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                StatusMessage = "Enter Host IP address (e.g. Radmin/Hamachi IP).";
                return false;
            }
            Config.ClientName = string.IsNullOrEmpty(playerName) ? "Friend" : playerName;
            try
            {
                _client = new TcpClient { NoDelay = true };
                _connectResult = _client.BeginConnect(trimmed, Port, null, null);
                Role = MpRole.Client;
                Phase = MpPhase.Connecting;
                StatusMessage = $"Connecting to {trimmed}:{Port}...";
                return true;
            }
            catch (Exception ex)
            {
                StatusMessage = "Connection error: " + ex.Message;
                Disconnect();
                return false;
            }
        }

        public void Disconnect(string reason = null)
        {
            bool wasActive = IsActive;
            try { _stream?.Close(); } catch { }
            try { _client?.Close(); } catch { }
            try { _listener?.Stop(); } catch { }
            _stream = null;
            _client = null;
            _listener = null;
            _connectResult = null;
            _rxBuffer.Clear();
            ResetBattleSync();
            Role = MpRole.None;
            Phase = reason != null ? MpPhase.Disconnected : MpPhase.Idle;
            WaitingForPeer = false;
            if (!string.IsNullOrEmpty(reason)) StatusMessage = reason;
            if (wasActive && !string.IsNullOrEmpty(reason)) OnDisconnected?.Invoke(reason);
        }

        public void Dispose() => Disconnect();

        public void SendLobbyState()
        {
            if (Role != MpRole.Host || _stream == null) return;
            SendLine("LOBBY|" + JsonUtility.ToJson(Config));
        }

        public void SendClientChoice(string factionB, string presetB, bool ready, string name = null)
        {
            Config.FactionB = factionB;
            Config.PresetB = presetB;
            Config.ClientReady = ready;
            if (!string.IsNullOrEmpty(name)) Config.ClientName = name;
            if (Role != MpRole.Client || _stream == null) return;
            var pkt = new ClientChoicePacket
            {
                FactionB = Config.FactionB,
                PresetB = Config.PresetB,
                Ready = Config.ClientReady,
                Name = Config.ClientName,
            };
            SendLine("CLIENT|" + JsonUtility.ToJson(pkt));
        }

        public bool HostStartBattle()
        {
            if (Role != MpRole.Host || Phase != MpPhase.Lobby || _stream == null) return false;
            ResetBattleSync();
            Phase = MpPhase.InBattle;
            SendLine("START|" + JsonUtility.ToJson(Config));
            OnBattleStartReceived?.Invoke(Config);
            return true;
        }

        public void SendDeployOrder(NetOrder order)
        {
            if (_stream == null || order == null) return;
            SendLine("DEPLOY|" + JsonUtility.ToJson(order));
        }

        public void SendBeginBattle()
        {
            if (_stream == null) return;
            SendLine("BEGIN|");
        }

        public bool TryDequeueDeployOrder(out NetOrder order)
        {
            if (_incomingDeployOrders.Count > 0)
            {
                order = _incomingDeployOrders.Dequeue();
                return true;
            }
            order = null;
            return false;
        }

        public bool ConsumeRemoteBeginBattle()
        {
            if (!_remoteBeginBattle) return false;
            _remoteBeginBattle = false;
            return true;
        }

        public void QueueBattleOrder(NetOrder order)
        {
            if (order != null) _localOutbox.Add(order);
        }

        public void ResetBattleSync()
        {
            _localOutbox.Clear();
            _localTurns.Clear();
            _remoteTurns.Clear();
            _incomingDeployOrders.Clear();
            _remoteBeginBattle = false;
            _lastSentTurn = InputDelayTurns - 1;
            _lastAppliedTurn = -1;
            _localHashes.Clear();
            _remoteHashes.Clear();
            DesyncDetected = false;
            DesyncTurn = -1;
            WaitingForPeer = false;
            for (int t = 0; t < InputDelayTurns; t++)
            {
                _localTurns[t] = Array.Empty<NetOrder>();
                _remoteTurns[t] = Array.Empty<NetOrder>();
            }
        }

        // Called before each simulation tick during an active multiplayer battle.
        // Returns true if the sim is cleared to advance this tick, false if waiting for peer.
        public bool PrepareTick(BattleSimulation sim, int simTick)
        {
            if (Phase != MpPhase.InBattle) return false;
            if (simTick % TicksPerTurn != 0)
            {
                WaitingForPeer = false;
                return true;
            }

            int turn = simTick / TicksPerTurn;
            int sendTurn = turn + InputDelayTurns;
            if (sendTurn > _lastSentTurn)
            {
                var orders = _localOutbox.Count > 0 ? _localOutbox.ToArray() : Array.Empty<NetOrder>();
                _localOutbox.Clear();
                _localTurns[sendTurn] = orders;
                _lastSentTurn = sendTurn;
                // Piggyback the hash of the turn applied InputDelayTurns ago — computed
                // at apply time, so both peers fold the identical state point. Turns
                // before the first applied turn have no hash yet (seeded empty turns
                // hash symmetrically via the initial-state entry stored at reset send).
                int hashTurn = turn - InputDelayTurns;
                int stateHash = hashTurn >= 0 && _localHashes.TryGetValue(hashTurn, out int stored)
                    ? stored
                    : ComputeStateHash(sim);
                if (hashTurn >= 0) _localHashes[hashTurn] = stateHash;
                SendLine("TURN|" + JsonUtility.ToJson(new TurnPacket { Turn = sendTurn, Orders = orders, StateHash = stateHash }));
            }

            if (turn == _lastAppliedTurn)
            {
                WaitingForPeer = false;
                return true;
            }

            if (!_remoteTurns.TryGetValue(turn, out NetOrder[] remoteOrders))
            {
                WaitingForPeer = true;
                return false;
            }

            _localTurns.TryGetValue(turn, out NetOrder[] localOrders);
            _localTurns.Remove(turn);
            _remoteTurns.Remove(turn);
            _lastAppliedTurn = turn;
            WaitingForPeer = false;

            // Canonical deterministic order: Team 0 (Host) orders first, then Team 1 (Client).
            NetOrder[] team0 = Role == MpRole.Host ? localOrders : remoteOrders;
            NetOrder[] team1 = Role == MpRole.Host ? remoteOrders : localOrders;
            ApplyBatch(sim, team0);
            ApplyBatch(sim, team1);
            // Hash what JUST got applied (this turn), and compare against the peer's
            // hash for this turn if it has already arrived (it rides on TURN turn+delay).
            int appliedHash = ComputeStateHash(sim);
            _localHashes[turn] = appliedHash;
            CheckDesync(turn, appliedHash);
            return true;
        }

        private void CheckDesync(int turn, int localHash)
        {
            if (DesyncDetected) return;
            if (!_remoteHashes.TryGetValue(turn, out int remoteHash)) return;
            if (remoteHash == localHash) return;
            DesyncDetected = true;
            DesyncTurn = turn;
            StatusMessage = $"Multiplayer desync at turn {turn} — simulations diverged.";
            OnDesync?.Invoke(turn, localHash, remoteHash);
        }

        // FNV-1a over quantized authoritative state. Positions quantized to whole
        // millimetres so benign float noise cannot false-positive, while any real
        // divergence (different orders, RNG drift, NaN) changes the fold.
        public static int ComputeStateHash(BattleSimulation sim)
        {
            if (sim == null || sim.Soldiers == null) return 0;
            var store = sim.Soldiers;
            unchecked
            {
                uint h = 2166136261u;
                int n = store.Count;
                for (int i = 0; i < n; i++)
                {
                    int state = store.States[i];
                    if (state == (int)AncientWarfare.Sim.SoldierState.Dead)
                    {
                        h ^= (uint)(state + 1) * 16777619u;
                        continue;
                    }
                    Vector3 p = store.Positions[i];
                    int qx = Mathf.RoundToInt(p.x * 1000f);
                    int qz = Mathf.RoundToInt(p.z * 1000f);
                    int qhp = Mathf.RoundToInt(store.Hp[i] * 100f);
                    h ^= (uint)qx * 0x9E3779B1u; h *= 16777619u;
                    h ^= (uint)qz * 0x85EBCA6Bu; h *= 16777619u;
                    h ^= (uint)(qhp + state * 7919); h *= 16777619u;
                }
                return (int)h;
            }
        }

        public static void ApplyNetOrder(BattleSimulation sim, NetOrder o)
        {
            if (sim == null || o == null) return;
            var pos = new Vector3(o.X, o.Y, o.Z);
            switch (o.Type)
            {
                case "move":
                    if (o.HasYaw) sim.EnqueueMoveFacing(o.FormationId, pos, o.Yaw);
                    else sim.EnqueueMove(o.FormationId, pos);
                    break;
                case "attack":
                    sim.EnqueueAttack(o.FormationId, o.TargetId, pos, o.Yaw);
                    break;
                case "attack_gate":
                    sim.EnqueueAttackGate(o.FormationId, o.GateId);
                    break;
                case "ram_gate":
                    sim.Siege?.OrderRamToGate(o.TargetId, o.GateId);
                    break;
                case "mount_wall":
                    sim.EnqueueMountWall(o.FormationId, o.GateId);
                    break;
                case "mount_wall_now":
                    sim.Siege?.MountFormationNow(o.FormationId, o.GateId);
                    break;
                case "dismount_wall":
                    sim.EnqueueDismountWall(o.FormationId, pos);
                    break;
                case "dismount_wall_now":
                    sim.Siege?.DismountFormation(o.FormationId, new Vector2(o.X, o.Z));
                    break;
                case "equip_ram":
                    sim.EnqueueEquipRam(o.FormationId, o.GateId);
                    break;
                case "equip_ram_now":
                    sim.Siege?.AttachCrew(o.FormationId, o.GateId);
                    break;
                case "drop_ram":
                    sim.EnqueueDropRam(o.FormationId);
                    break;
                case "drop_ram_now":
                    sim.Siege?.DetachCrew(o.FormationId);
                    break;
                case "halt":
                    sim.EnqueueHalt(o.FormationId);
                    break;
                case "rotate":
                    sim.EnqueueRotate(o.FormationId, o.Delta);
                    break;
                case "reform":
                    sim.EnqueueReform(o.FormationId);
                    break;
                case "layout":
                    sim.EnqueueSetLayout(o.FormationId, o.Layout);
                    break;
                case "width":
                    sim.EnqueueSetWidth(o.FormationId, o.Files);
                    break;
                case "rally":
                    sim.EnqueueRally(o.FormationId, pos);
                    break;
                case "place":
                    if (o.HasYaw && o.FormationId >= 0 && o.FormationId < sim.FormationSystem.Formations.Count)
                    {
                        var f = sim.FormationSystem.Formations[o.FormationId];
                        f.Yaw = o.Yaw;
                        f.PrevYaw = o.Yaw;
                    }
                    sim.PlaceFormation(o.FormationId, pos);
                    break;
            }
        }

        private static void ApplyBatch(BattleSimulation sim, NetOrder[] orders)
        {
            if (orders == null) return;
            for (int i = 0; i < orders.Length; i++) ApplyNetOrder(sim, orders[i]);
        }

        public void Poll(float dt = 0.016f)
        {
            if (Phase == MpPhase.Listening && _listener != null)
            {
                try
                {
                    if (_listener.Pending())
                    {
                        _client = _listener.AcceptTcpClient();
                        _client.NoDelay = true;
                        _stream = _client.GetStream();
                        Phase = MpPhase.Lobby;
                        StatusMessage = "Friend connected! Configure battle and click Start.";
                        SendLobbyState();
                    }
                }
                catch (Exception ex)
                {
                    Disconnect("Host accept failed: " + ex.Message);
                }
                return;
            }

            if (Phase == MpPhase.Connecting && _connectResult != null)
            {
                if (_connectResult.IsCompleted)
                {
                    try
                    {
                        _client.EndConnect(_connectResult);
                        _connectResult = null;
                        _stream = _client.GetStream();
                        Phase = MpPhase.Lobby;
                        StatusMessage = "Connected to Host! Pick your army and click Ready.";
                        SendClientChoice(Config.FactionB, Config.PresetB, false, Config.ClientName);
                    }
                    catch (Exception ex)
                    {
                        Disconnect("Could not connect: " + ex.Message);
                    }
                }
                return;
            }

            if (_client == null || _stream == null) return;

            try
            {
                // Detect remote close cleanly.
                Socket sock = _client.Client;
                if (sock == null || !sock.Connected || (sock.Poll(0, SelectMode.SelectRead) && sock.Available == 0))
                {
                    Disconnect("Peer disconnected.");
                    return;
                }

                while (sock.Available > 0)
                {
                    int read = _stream.Read(_rxScratch, 0, Math.Min(_rxScratch.Length, sock.Available));
                    if (read <= 0) { Disconnect("Peer disconnected."); return; }
                    _rxBuffer.Append(Encoding.UTF8.GetString(_rxScratch, 0, read));
                }

                DrainLines();

                _keepaliveTimer += dt;
                if (_keepaliveTimer >= 2.0f)
                {
                    _keepaliveTimer = 0f;
                    SendLine("PING|");
                }
            }
            catch (Exception ex)
            {
                Disconnect("Connection lost: " + ex.Message);
            }
        }

        private void DrainLines()
        {
            while (true)
            {
                string current = _rxBuffer.ToString();
                int nl = current.IndexOf('\n');
                if (nl < 0) break;
                string line = current.Substring(0, nl).TrimEnd('\r');
                _rxBuffer.Remove(0, nl + 1);
                if (line.Length > 0) HandleLine(line);
            }
        }

        private void HandleLine(string line)
        {
            int sep = line.IndexOf('|');
            if (sep <= 0) return;
            string tag = line.Substring(0, sep);
            string payload = line.Substring(sep + 1);

            switch (tag)
            {
                case "LOBBY":
                    if (Role == MpRole.Client)
                    {
                        var incoming = JsonUtility.FromJson<MpMatchConfig>(payload);
                        if (incoming != null)
                        {
                            // Preserve client's own ready/faction if host echoed stale state?
                            // Host is authoritative for Lobby state, so accept host's view.
                            Config = incoming;
                        }
                    }
                    break;
                case "CLIENT":
                    if (Role == MpRole.Host)
                    {
                        var pkt = JsonUtility.FromJson<ClientChoicePacket>(payload);
                        if (pkt != null)
                        {
                            Config.FactionB = pkt.FactionB;
                            Config.PresetB = pkt.PresetB;
                            Config.ClientReady = pkt.Ready;
                            if (!string.IsNullOrEmpty(pkt.Name)) Config.ClientName = pkt.Name;
                            SendLobbyState();
                        }
                    }
                    break;
                case "START":
                    if (Role == MpRole.Client)
                    {
                        var cfg = JsonUtility.FromJson<MpMatchConfig>(payload);
                        if (cfg != null) Config = cfg;
                        ResetBattleSync();
                        Phase = MpPhase.InBattle;
                        OnBattleStartReceived?.Invoke(Config);
                    }
                    break;
                case "DEPLOY":
                {
                    var ord = JsonUtility.FromJson<NetOrder>(payload);
                    if (ord != null) _incomingDeployOrders.Enqueue(ord);
                    break;
                }
                case "BEGIN":
                    _remoteBeginBattle = true;
                    break;
                case "TURN":
                {
                    var pkt = JsonUtility.FromJson<TurnPacket>(payload);
                    if (pkt != null)
                    {
                        _remoteTurns[pkt.Turn] = pkt.Orders ?? Array.Empty<NetOrder>();
                        int hashTurn = pkt.Turn - InputDelayTurns;
                        if (hashTurn >= 0)
                        {
                            _remoteHashes[hashTurn] = pkt.StateHash;
                            if (_localHashes.TryGetValue(hashTurn, out int localHash))
                                CheckDesync(hashTurn, localHash);
                        }
                    }
                    break;
                }
                case "PING":
                    break;
            }
        }

        private void SendLine(string line)
        {
            if (_stream == null) return;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
                _stream.Write(bytes, 0, bytes.Length);
            }
            catch (Exception ex)
            {
                Disconnect("Send failed: " + ex.Message);
            }
        }
    }
}
