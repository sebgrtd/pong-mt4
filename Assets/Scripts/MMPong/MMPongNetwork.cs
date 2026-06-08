using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace MMPong
{
    public readonly struct UdpPacket
    {
        public readonly IPEndPoint EndPoint;
        public readonly string Text;

        public UdpPacket(IPEndPoint endPoint, string text)
        {
            EndPoint = endPoint;
            Text = text;
        }
    }

    public sealed class MMPongUdpPeer : IDisposable
    {
        readonly ConcurrentQueue<UdpPacket> inbox = new ConcurrentQueue<UdpPacket>();
        UdpClient udp;
        Thread receiveThread;
        volatile bool running;

        public bool IsRunning => running;

        public void Start(int listenPort)
        {
            Stop();

            udp = new UdpClient();
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, listenPort));

            running = true;
            receiveThread = new Thread(ReceiveLoop)
            {
                IsBackground = true,
                Name = "MMPong UDP Receiver"
            };
            receiveThread.Start();
        }

        public bool TryDequeue(out UdpPacket packet)
        {
            return inbox.TryDequeue(out packet);
        }

        public void Send(IPEndPoint destination, string message)
        {
            if (!running || udp == null || destination == null)
                return;

            byte[] bytes = Encoding.UTF8.GetBytes(message);
            try
            {
                udp.Send(bytes, bytes.Length, destination);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("MMPong UDP send failed: " + ex.Message);
            }
        }

        public void Stop()
        {
            running = false;

            if (udp != null)
            {
                udp.Close();
                udp = null;
            }

            if (receiveThread != null && receiveThread.IsAlive)
                receiveThread.Join(80);

            receiveThread = null;
            while (inbox.TryDequeue(out _))
            {
            }
        }

        public void Dispose()
        {
            Stop();
        }

        void ReceiveLoop()
        {
            while (running)
            {
                try
                {
                    IPEndPoint source = new IPEndPoint(IPAddress.Any, 0);
                    byte[] bytes = udp.Receive(ref source);
                    string text = Encoding.UTF8.GetString(bytes);
                    inbox.Enqueue(new UdpPacket(source, text));
                }
                catch (SocketException)
                {
                    if (running)
                        Thread.Sleep(10);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (running)
                        Debug.LogWarning("MMPong UDP receive failed: " + ex.Message);
                }
            }
        }
    }

    public sealed class MMPongServer : IDisposable
    {
        const float SnapshotInterval = 1f / 30f;
        const float PlayerTimeoutSeconds = 10f;

        readonly MMPongUdpPeer peer = new MMPongUdpPeer();
        readonly Dictionary<string, ClientRecord> clientsByEndpoint = new Dictionary<string, ClientRecord>();
        readonly Dictionary<int, ClientRecord> clientsByPlayerId = new Dictionary<int, ClientRecord>();
        readonly MMPongSimulation simulation = new MMPongSimulation();

        float snapshotTimer;
        PongGamePhase phase = PongGamePhase.Lobby;

        public bool IsRunning => peer.IsRunning;
        public MMPongSimulation Simulation => simulation;
        public PongGamePhase Phase => phase;

        public void Start(int port)
        {
            peer.Start(port);
            clientsByEndpoint.Clear();
            clientsByPlayerId.Clear();
            snapshotTimer = 0f;
            phase = PongGamePhase.Lobby;
            simulation.ResetMatch();
        }

        public void Tick(float deltaTime)
        {
            if (!IsRunning)
                return;

            ProcessInbox();

            if (phase == PongGamePhase.Playing)
            {
                simulation.Step(deltaTime);
                if (simulation.HasWinner)
                    phase = PongGamePhase.GameOver;
            }

            simulation.RemoveInactivePlayers(PlayerTimeoutSeconds);
            RemoveMissingClients();

            snapshotTimer += deltaTime;
            if (snapshotTimer >= SnapshotInterval)
            {
                snapshotTimer = 0f;
                Broadcast(MMPongProtocol.Snapshot(CreateServerSnapshot()));
            }
        }

        public void Stop()
        {
            peer.Stop();
            clientsByEndpoint.Clear();
            clientsByPlayerId.Clear();
            phase = PongGamePhase.Lobby;
        }

        public void Dispose()
        {
            Stop();
        }

        void ProcessInbox()
        {
            while (peer.TryDequeue(out UdpPacket packet))
            {
                if (!MMPongProtocol.TryParse(packet.Text, out PongMessage message))
                {
                    peer.Send(packet.EndPoint, MMPongProtocol.Error("Invalid packet"));
                    continue;
                }

                string endpointKey = EndpointKey(packet.EndPoint);
                switch (message.Type)
                {
                    case PongMessageType.Join:
                        HandleJoin(packet.EndPoint, endpointKey, message);
                        break;
                    case PongMessageType.Input:
                        HandleInput(packet.EndPoint, endpointKey, message);
                        break;
                    case PongMessageType.Claim:
                        HandleClaim(packet.EndPoint, endpointKey, message);
                        break;
                    case PongMessageType.Start:
                        HandleStart(endpointKey, message.PlayerId);
                        break;
                    case PongMessageType.Restart:
                        HandleRestart(endpointKey, message.PlayerId);
                        break;
                    case PongMessageType.ChooseSide:
                        HandleChooseSide(endpointKey, message.PlayerId, message.Side);
                        break;
                    case PongMessageType.Leave:
                        HandleLeave(endpointKey, message.PlayerId);
                        break;
                    case PongMessageType.Ping:
                        peer.Send(packet.EndPoint, MMPongProtocol.Pong());
                        break;
                }
            }
        }

        void HandleJoin(IPEndPoint endPoint, string endpointKey, PongMessage message)
        {
            if (clientsByEndpoint.TryGetValue(endpointKey, out ClientRecord existing))
            {
                simulation.TouchPlayer(existing.PlayerId);
                peer.Send(endPoint, MMPongProtocol.Welcome(existing.PlayerId, CreateServerSnapshot()));
                return;
            }

            int playerId = simulation.AddPlayer(message.Name, message.Side);
            var record = new ClientRecord
            {
                PlayerId = playerId,
                EndPoint = CopyEndPoint(endPoint)
            };

            clientsByEndpoint[endpointKey] = record;
            clientsByPlayerId[playerId] = record;
            peer.Send(endPoint, MMPongProtocol.Welcome(playerId, CreateServerSnapshot()));
        }

        void HandleInput(IPEndPoint endPoint, string endpointKey, PongMessage message)
        {
            if (!clientsByEndpoint.TryGetValue(endpointKey, out ClientRecord record))
            {
                peer.Send(endPoint, MMPongProtocol.Error("Join required before input"));
                return;
            }

            if (record.PlayerId != message.PlayerId)
                return;

            simulation.SetInput(message.PlayerId, message.Sequence, message.Direction);
        }

        void HandleClaim(IPEndPoint endPoint, string endpointKey, PongMessage message)
        {
            if (!clientsByEndpoint.TryGetValue(endpointKey, out ClientRecord record))
            {
                peer.Send(endPoint, MMPongProtocol.Error("Join required before bonus claim"));
                return;
            }

            if (record.PlayerId != message.PlayerId)
                return;

            simulation.TryClaimBonus(message.PlayerId, message.Sequence, message.BonusId);
        }

        void HandleStart(string endpointKey, int playerId)
        {
            if (!IsKnownClient(endpointKey, playerId) || phase != PongGamePhase.Lobby)
                return;

            phase = PongGamePhase.Playing;
            simulation.ResetMatch();
            Broadcast(MMPongProtocol.Snapshot(CreateServerSnapshot()));
        }

        void HandleRestart(string endpointKey, int playerId)
        {
            if (!IsKnownClient(endpointKey, playerId) || phase != PongGamePhase.GameOver)
                return;

            phase = PongGamePhase.Lobby;
            simulation.ResetMatch();
            Broadcast(MMPongProtocol.Snapshot(CreateServerSnapshot()));
        }

        void HandleChooseSide(string endpointKey, int playerId, PongSide side)
        {
            if (!IsKnownClient(endpointKey, playerId) || phase != PongGamePhase.Lobby)
                return;

            if (side != PongSide.None && simulation.IsSideOccupied(side, playerId))
            {
                peer.Send(clientsByPlayerId[playerId].EndPoint, MMPongProtocol.Error("Side already chosen by another player"));
                return;
            }

            simulation.ChangePlayerSide(playerId, side);
            Broadcast(MMPongProtocol.Snapshot(CreateServerSnapshot()));
        }

        void HandleLeave(string endpointKey, int playerId)
        {
            clientsByEndpoint.Remove(endpointKey);
            clientsByPlayerId.Remove(playerId);
            simulation.RemovePlayer(playerId);
            Broadcast(MMPongProtocol.Snapshot(CreateServerSnapshot()));
        }

        void RemoveMissingClients()
        {
            var missingIds = new List<int>();
            foreach (int playerId in clientsByPlayerId.Keys)
            {
                if (!simulation.HasPlayer(playerId))
                    missingIds.Add(playerId);
            }

            for (int i = 0; i < missingIds.Count; i++)
            {
                int playerId = missingIds[i];
                ClientRecord record = clientsByPlayerId[playerId];
                clientsByPlayerId.Remove(playerId);
                clientsByEndpoint.Remove(EndpointKey(record.EndPoint));
            }
        }

        void Broadcast(string message)
        {
            foreach (ClientRecord client in clientsByPlayerId.Values)
                peer.Send(client.EndPoint, message);
        }

        PongSnapshot CreateServerSnapshot()
        {
            PongSnapshot snapshot = simulation.CreateSnapshot();
            snapshot.Phase = phase;
            snapshot.WinnerSide = simulation.WinnerSide;
            snapshot.MatchSeconds = simulation.MatchSeconds;
            snapshot.PaddleHits = simulation.PaddleHits;
            snapshot.BonusClaims = simulation.BonusClaims;
            return snapshot;
        }

        bool IsKnownClient(string endpointKey, int playerId)
        {
            return clientsByEndpoint.TryGetValue(endpointKey, out ClientRecord record) &&
                   record.PlayerId == playerId;
        }

        static string EndpointKey(IPEndPoint endPoint)
        {
            return endPoint.Address + ":" + endPoint.Port;
        }

        static IPEndPoint CopyEndPoint(IPEndPoint endPoint)
        {
            return new IPEndPoint(endPoint.Address, endPoint.Port);
        }

        sealed class ClientRecord
        {
            public int PlayerId;
            public IPEndPoint EndPoint;
        }
    }

    public sealed class MMPongClient : IDisposable
    {
        readonly MMPongUdpPeer peer = new MMPongUdpPeer();
        IPEndPoint serverEndPoint;
        int sequence;
        float joinRetryTimer;
        string joinName;
        PongSide joinSide;

        public int PlayerId { get; private set; }
        public bool IsRunning => peer.IsRunning;
        public bool IsJoined => PlayerId > 0;
        public PongSnapshot LatestSnapshot { get; private set; }
        public string LastStatus { get; private set; } = "Idle";

        public void Start(string serverIp, int serverPort, string playerName, PongSide side)
        {
            Stop();

            serverEndPoint = new IPEndPoint(IPAddress.Parse(serverIp), serverPort);
            joinName = playerName;
            joinSide = side;
            sequence = 0;
            PlayerId = 0;
            LatestSnapshot = null;
            LastStatus = "Connecting...";

            peer.Start(0);
            SendJoin();
        }

        public void Tick(float deltaTime, int direction)
        {
            Tick(deltaTime, direction, 0);
        }

        public void Tick(float deltaTime, int direction, int bonusClaimId)
        {
            if (!IsRunning)
                return;

            ProcessInbox();

            if (!IsJoined)
            {
                joinRetryTimer += deltaTime;
                if (joinRetryTimer > 1f)
                    SendJoin();
                return;
            }

            peer.Send(serverEndPoint, MMPongProtocol.Input(PlayerId, ++sequence, direction));
            if (bonusClaimId > 0)
                peer.Send(serverEndPoint, MMPongProtocol.Claim(PlayerId, ++sequence, bonusClaimId));
        }

        public void RequestStart()
        {
            if (IsRunning && IsJoined)
                peer.Send(serverEndPoint, MMPongProtocol.Start(PlayerId));
        }

        public void RequestChooseSide(PongSide side)
        {
            if (IsRunning && IsJoined && serverEndPoint != null)
                peer.Send(serverEndPoint, MMPongProtocol.ChooseSide(PlayerId, side));
        }

        public void RequestRestart()
        {
            if (IsRunning && IsJoined)
                peer.Send(serverEndPoint, MMPongProtocol.Restart(PlayerId));
        }

        public void Stop()
        {
            if (IsRunning && IsJoined && serverEndPoint != null)
                peer.Send(serverEndPoint, MMPongProtocol.Leave(PlayerId));

            peer.Stop();
            PlayerId = 0;
            LatestSnapshot = null;
            LastStatus = "Disconnected";
        }

        public void Dispose()
        {
            Stop();
        }

        void SendJoin()
        {
            joinRetryTimer = 0f;
            peer.Send(serverEndPoint, MMPongProtocol.Join(joinName, joinSide));
        }

        void ProcessInbox()
        {
            while (peer.TryDequeue(out UdpPacket packet))
            {
                if (!MMPongProtocol.TryParse(packet.Text, out PongMessage message))
                    continue;

                switch (message.Type)
                {
                    case PongMessageType.Welcome:
                        PlayerId = message.PlayerId;
                        LatestSnapshot = message.Snapshot;
                        LastStatus = "Connected as player " + PlayerId;
                        break;
                    case PongMessageType.Snapshot:
                        if (LatestSnapshot == null || message.Tick >= LatestSnapshot.Tick)
                            LatestSnapshot = message.Snapshot;
                        break;
                    case PongMessageType.Error:
                        LastStatus = "Server error: " + message.Error;
                        break;
                    case PongMessageType.Ping:
                        peer.Send(packet.EndPoint, MMPongProtocol.Pong());
                        break;
                }
            }
        }
    }
}
