using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gameplay.Characters;
using Gameplay.Match;
using Gameplay.Multiplayer.Steam;
using Gameplay.Settings;
using Gameplay.Teams;
using Gameplay.Testing;

namespace Gameplay.Multiplayer
{
    public partial class NetworkManager : Node
    {
        public static NetworkManager Instance { get; private set; }

        public bool IsOnline => Multiplayer.HasMultiplayerPeer() && !(Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer);
        public bool IsHost => !IsOnline || Multiplayer.IsServer();
        public bool IsSteamSession { get; private set; } = false;
        public SteamService Steam { get; private set; }
        public ulong ActiveSteamLobbyId => Steam?.CurrentLobbyId ?? 0UL;
        public bool IncludeDummiesInMatch { get; set; } = true;
        public int LastPort { get; private set; } = 7777;
        public string LastStatus { get; private set; } = "";

        [Signal] public delegate void StatusChangedEventHandler(string message);
        [Signal] public delegate void ConnectionFailedEventHandler(string reason);

        private PackedScene _playerScene;
        private readonly Dictionary<long, TeamRole> _peerTeams = new();
        private bool _hooksAttached = false;
        private bool _cliHandled = false;
        private string _pendingAutoTestArg = "";
        private string _activeLevelPath = "res://Scenes/MechanicsTestArena.tscn";

        public override void _EnterTree()
        {
            Instance = this;
        }

        public override void _Ready()
        {
            GameSettings.EnsureLoaded();
            _playerScene = ResourceLoader.Load<PackedScene>("res://Scenes/PlayerPrefab.tscn");
            AttachMultiplayerHooks();

            Steam = new SteamService();
            Steam.StatusChanged += OnSteamStatusChanged;
            Steam.LobbyInviteAccepted += OnSteamLobbyInviteAccepted;
            Steam.Initialize();

            CallDeferred(nameof(HandleCommandLineArgs));
        }

        public override void _Process(double delta)
        {
            Steam?.RunCallbacks();
        }

        public override void _ExitTree()
        {
            if (Steam != null)
            {
                Steam.StatusChanged -= OnSteamStatusChanged;
                Steam.LobbyInviteAccepted -= OnSteamLobbyInviteAccepted;
                Steam.Shutdown();
            }
            if (Instance == this) Instance = null;
        }

        private void OnSteamStatusChanged(string msg)
        {
            LastStatus = msg;
            EmitSignal(SignalName.StatusChanged, msg);
        }

        private void OnSteamLobbyInviteAccepted(ulong lobbyId)
        {
            SetStatus($"Accepting Steam invite to lobby {lobbyId}...");
            _ = JoinSteamLobbyAsync(lobbyId, GameSessionConfig.StartingTeam);
        }

        private void AttachMultiplayerHooks()
        {
            if (_hooksAttached) return;
            _hooksAttached = true;

            Multiplayer.PeerConnected += OnPeerConnected;
            Multiplayer.PeerDisconnected += OnPeerDisconnected;
            Multiplayer.ConnectedToServer += OnConnectedToServer;
            Multiplayer.ConnectionFailed += OnConnectionFailed;
            Multiplayer.ServerDisconnected += OnServerDisconnected;
        }

        private void SetStatus(string msg)
        {
            LastStatus = msg;
            GD.Print($"[NetworkManager] {msg}");
            EmitSignal(SignalName.StatusChanged, msg);
        }

        private Node3D GetPlayersContainer()
        {
            return MatchManager.Instance?.PlayersContainer
                ?? GetTree().CurrentScene?.GetNodeOrNull<Node3D>("Players");
        }

        private void HandleCommandLineArgs()
        {
            if (_cliHandled) return;
            _cliHandled = true;

            var args = new List<string>(OS.GetCmdlineUserArgs());
            args.AddRange(OS.GetCmdlineArgs());

            int port = 7777;
            string ip = "127.0.0.1";
            TeamRole team = TeamRole.Kid;
            bool includeDummies = true;
            bool doHost = false;
            bool doJoin = false;
            bool teamSpecified = false;

            foreach (string raw in args)
            {
                if (raw == "--host" || raw == "--server") doHost = true;
                else if (raw == "--join") doJoin = true;
                else if (raw == "--nodummies") includeDummies = false;
                else if (raw.StartsWith("--level="))
                {
                    string lvl = raw.Substring(8).Trim().ToLowerInvariant();
                    GameSessionConfig.SelectedLevelPath = lvl == "main"
                        ? "res://Scenes/MainFactoryLevel.tscn"
                        : "res://Scenes/MechanicsTestArena.tscn";
                }
                else if (raw.StartsWith("--port=") && int.TryParse(raw.Substring(7), out int parsedPort)) port = parsedPort;
                else if (raw.StartsWith("--ip=")) ip = raw.Substring(5).Trim();
                else if (raw.StartsWith("--team="))
                {
                    teamSpecified = true;
                    string t = raw.Substring(7).Trim().ToLowerInvariant();
                    team = t == "guard" ? TeamRole.Guard : TeamRole.Kid;
                }
                else if (raw == "--autotest-solo")
                {
                    _pendingAutoTestArg = "solo";
                    GameSessionConfig.SelectedLevelPath = "res://Scenes/MechanicsTestArena.tscn";
                    StartSolo();
                    return;
                }
                else if (raw == "--autotest-net-host")
                {
                    _pendingAutoTestArg = "net-host";
                    GameSessionConfig.SelectedLevelPath = "res://Scenes/MechanicsTestArena.tscn";
                    HostGame(port == 7777 ? 17777 : port, tryUpnp: false, includeDummies: true, hostTeam: TeamRole.Kid);
                    return;
                }
                else if (raw == "--autotest-net-client")
                {
                    _pendingAutoTestArg = "net-client";
                    GameSessionConfig.SelectedLevelPath = "res://Scenes/MechanicsTestArena.tscn";
                    JoinGame(ip, port == 7777 ? 17777 : port, preferredTeam: TeamRole.Guard);
                    return;
                }
            }

            if (doHost)
            {
                HostGame(port, tryUpnp: false, includeDummies: includeDummies, hostTeam: teamSpecified ? team : TeamRole.Kid);
            }
            else if (doJoin)
            {
                JoinGame(ip, port, preferredTeam: teamSpecified ? team : TeamRole.Guard);
            }
            else if (Steam != null)
            {
                ulong pendingLobby = Steam.ConsumePendingJoinLobbyId();
                if (pendingLobby != 0)
                {
                    _ = JoinSteamLobbyAsync(pendingLobby, teamSpecified ? team : GameSessionConfig.StartingTeam);
                }
            }
        }

        public void StartSolo()
        {
            Disconnect();
            IncludeDummiesInMatch = true;
            _activeLevelPath = string.IsNullOrEmpty(GameSessionConfig.SelectedLevelPath)
                ? "res://Scenes/MechanicsTestArena.tscn"
                : GameSessionConfig.SelectedLevelPath;
            SetStatus($"Starting solo ({System.IO.Path.GetFileNameWithoutExtension(_activeLevelPath)})...");
            GetTree().ChangeSceneToFile(_activeLevelPath);
        }

        public Error HostGame(int port = 7777, bool tryUpnp = false, bool includeDummies = true, TeamRole hostTeam = TeamRole.Kid)
        {
            Disconnect();

            var peer = new ENetMultiplayerPeer();
            Error err = peer.CreateServer(port, 4);
            if (err != Error.Ok)
            {
                SetStatus($"Could not host on port {port} ({err}).");
                EmitSignal(SignalName.ConnectionFailed, LastStatus);
                return err;
            }

            Multiplayer.MultiplayerPeer = peer;
            LastPort = port;
            IncludeDummiesInMatch = includeDummies;
            GameSessionConfig.StartingTeam = hostTeam;
            _activeLevelPath = string.IsNullOrEmpty(GameSessionConfig.SelectedLevelPath)
                ? "res://Scenes/MechanicsTestArena.tscn"
                : GameSessionConfig.SelectedLevelPath;
            _peerTeams[1] = hostTeam;

            SetStatus($"Hosting on port {port} (Local IP: 127.0.0.1)...");

            if (tryUpnp)
            {
                StartUpnpForwardAsync(port);
            }

            GetTree().ChangeSceneToFile(_activeLevelPath);
            return Error.Ok;
        }

        private void StartUpnpForwardAsync(int port)
        {
            Task.Run(() =>
            {
                try
                {
                    var upnp = new Upnp();
                    int discover = upnp.Discover();
                    if (discover != (int)Upnp.UpnpResult.Success)
                    {
                        CallDeferred(nameof(SetStatus), $"Hosting on {port} (UPnP unavailable: code {discover}). Use Tailscale/ZeroTier/Playit.gg.");
                        return;
                    }

                    var gateway = upnp.GetGateway();
                    if (gateway == null || !gateway.IsValidGateway())
                    {
                        CallDeferred(nameof(SetStatus), $"Hosting on {port} (No valid UPnP router found). Use Tailscale/ZeroTier/Playit.gg.");
                        return;
                    }

                    int mapResult = upnp.AddPortMapping(port, port, "CerealKiller", "UDP");
                    if (mapResult == (int)Upnp.UpnpResult.Success)
                    {
                        string extIp = upnp.QueryExternalAddress();
                        CallDeferred(nameof(SetStatus), $"Hosting! Public IP: {extIp}:{port} (UPnP UDP OK)");
                    }
                    else
                    {
                        CallDeferred(nameof(SetStatus), $"Hosting on {port} (UPnP forward failed: {mapResult}). Use Tailscale/ZeroTier/Playit.gg.");
                    }
                }
                catch (Exception ex)
                {
                    CallDeferred(nameof(SetStatus), $"Hosting on {port} (UPnP error: {ex.Message}).");
                }
            });
        }

        public Error JoinGame(string address, int port = 7777, TeamRole preferredTeam = TeamRole.Guard)
        {
            Disconnect();

            string host = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
            var peer = new ENetMultiplayerPeer();
            Error err = peer.CreateClient(host, port);
            if (err != Error.Ok)
            {
                SetStatus($"Could not connect to {host}:{port} ({err}).");
                EmitSignal(SignalName.ConnectionFailed, LastStatus);
                return err;
            }

            Multiplayer.MultiplayerPeer = peer;
            LastPort = port;
            GameSessionConfig.StartingTeam = preferredTeam;
            SetStatus($"Connecting to {host}:{port}...");
            return Error.Ok;
        }

        public async Task<Error> HostSteamGameAsync(bool includeDummies = true, TeamRole hostTeam = TeamRole.Kid)
        {
            Disconnect();

            if (Steam == null || !Steam.IsAvailable)
            {
                string msg = "Steam is not running! Open Steam desktop app to host online.";
                SetStatus(msg);
                EmitSignal(SignalName.ConnectionFailed, msg);
                return Error.Unavailable;
            }

            _activeLevelPath = string.IsNullOrEmpty(GameSessionConfig.SelectedLevelPath)
                ? "res://Scenes/MechanicsTestArena.tscn"
                : GameSessionConfig.SelectedLevelPath;

            var lobby = await Steam.CreateLobbyAsync(4, _activeLevelPath, includeDummies);
            if (!lobby.HasValue)
            {
                EmitSignal(SignalName.ConnectionFailed, LastStatus);
                return Error.CantCreate;
            }

            var peer = new SteamMultiplayerPeer();
            Error err = peer.CreateHost(Steam.LocalSteamId);
            if (err != Error.Ok)
            {
                Steam.LeaveLobby();
                SetStatus($"Could not open Steam relay socket ({err}).");
                EmitSignal(SignalName.ConnectionFailed, LastStatus);
                return err;
            }

            Multiplayer.MultiplayerPeer = peer;
            IsSteamSession = true;
            IncludeDummiesInMatch = includeDummies;
            GameSessionConfig.StartingTeam = hostTeam;
            _peerTeams[1] = hostTeam;

            SetStatus($"Hosting Steam Lobby {lobby.Value.Id.Value}! Invite friends or share ID.");
            GetTree().ChangeSceneToFile(_activeLevelPath);
            return Error.Ok;
        }

        public async Task<Error> JoinSteamLobbyAsync(ulong lobbyId, TeamRole preferredTeam = TeamRole.Guard)
        {
            Disconnect();

            if (Steam == null || !Steam.IsAvailable)
            {
                string msg = "Steam is not running! Open Steam desktop app to join online.";
                SetStatus(msg);
                EmitSignal(SignalName.ConnectionFailed, msg);
                return Error.Unavailable;
            }

            var lobby = await Steam.JoinLobbyByIdAsync(lobbyId);
            if (!lobby.HasValue)
            {
                EmitSignal(SignalName.ConnectionFailed, LastStatus);
                return Error.CantConnect;
            }

            Steamworks.SteamId hostSteamId = lobby.Value.Owner.Id;
            if (hostSteamId.Value == 0)
            {
                Steam.LeaveLobby();
                SetStatus("Could not determine lobby host Steam ID.");
                EmitSignal(SignalName.ConnectionFailed, LastStatus);
                return Error.CantConnect;
            }

            string mapPath = lobby.Value.GetData("map");
            if (!string.IsNullOrEmpty(mapPath))
            {
                GameSessionConfig.SelectedLevelPath = mapPath;
                _activeLevelPath = mapPath;
            }

            var peer = new SteamMultiplayerPeer();
            Error err = peer.CreateClient(Steam.LocalSteamId, hostSteamId);
            if (err != Error.Ok)
            {
                Steam.LeaveLobby();
                SetStatus($"Could not connect via Steam Relay ({err}).");
                EmitSignal(SignalName.ConnectionFailed, LastStatus);
                return err;
            }

            Multiplayer.MultiplayerPeer = peer;
            IsSteamSession = true;
            GameSessionConfig.StartingTeam = preferredTeam;
            SetStatus($"Connecting to {lobby.Value.Owner.Name} via Steam Relay...");
            return Error.Ok;
        }

        public void Disconnect()
        {
            _peerTeams.Clear();
            if (Multiplayer.HasMultiplayerPeer() && !(Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer))
            {
                Multiplayer.MultiplayerPeer.Close();
            }
            Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
            IsSteamSession = false;
            Steam?.LeaveLobby();
        }

        public void LaunchSecondLocalInstance(string ip, int port, TeamRole team)
        {
            string exePath = OS.GetExecutablePath();
            string host = string.IsNullOrWhiteSpace(ip) ? "127.0.0.1" : ip.Trim();
            string teamArg = team == TeamRole.Guard ? "guard" : "kid";

            var launchArgs = new List<string>();
            if (!OS.HasFeature("standalone"))
            {
                launchArgs.Add("--path");
                launchArgs.Add(ProjectSettings.GlobalizePath("res://"));
                launchArgs.Add("--");
            }
            launchArgs.Add("--join");
            launchArgs.Add($"--ip={host}");
            launchArgs.Add($"--port={port}");
            launchArgs.Add($"--team={teamArg}");

            int pid = OS.CreateProcess(exePath, launchArgs.ToArray());
            if (pid > 0)
            {
                SetStatus($"Opened 2nd window (PID {pid}) joining {host}:{port} as {teamArg.ToUpperInvariant()}!");
            }
            else
            {
                SetStatus("Failed to launch 2nd local window.");
            }
        }

        private void OnPeerConnected(long id)
        {
            GD.Print($"[NetworkManager] Peer connected: {id}");
            if (Multiplayer.IsServer())
            {
                RpcId(id, nameof(RpcLoadLevel), _activeLevelPath);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        public void RpcLoadLevel(string levelPath)
        {
            if (string.IsNullOrEmpty(levelPath)) return;
            GameSessionConfig.SelectedLevelPath = levelPath;
            _activeLevelPath = levelPath;
            if (GetTree().CurrentScene?.SceneFilePath != levelPath)
            {
                GetTree().ChangeSceneToFile(levelPath);
            }
        }

        private void OnPeerDisconnected(long id)
        {
            GD.Print($"[NetworkManager] Peer disconnected: {id}");
            _peerTeams.Remove(id);

            if (Multiplayer.IsServer())
            {
                var playersNode = GetPlayersContainer();
                var player = playersNode?.GetNodeOrNull(id.ToString());
                if (player is PlayerCharacter pc && pc.HasArtifact)
                {
                    pc.CarriedArtifact.Drop(pc.GlobalPosition + Vector3.Up * 0.9f, pc);
                }
                player?.QueueFree();
            }
        }

        private void OnConnectedToServer()
        {
            string targetLevel = string.IsNullOrEmpty(GameSessionConfig.SelectedLevelPath)
                ? "res://Scenes/MechanicsTestArena.tscn"
                : GameSessionConfig.SelectedLevelPath;
            SetStatus("Connected! Loading level...");
            GetTree().ChangeSceneToFile(targetLevel);
        }

        private void OnConnectionFailed()
        {
            Disconnect();
            SetStatus("Connection failed! Check host IP, port, and firewall.");
            EmitSignal(SignalName.ConnectionFailed, LastStatus);
        }

        private void OnServerDisconnected()
        {
            Disconnect();
            SetStatus("Disconnected from host.");
            GetTree().ChangeSceneToFile("res://Scenes/MainMenu.tscn");
        }

        public void OnArenaReady(Node arenaRoot, Node3D playersContainer)
        {
            if (playersContainer == null || _playerScene == null) return;

            if (!IsOnline)
            {
                ApplyDummiesVisibility(true);
                SpawnPlayerForPeer(playersContainer, 1, GameSessionConfig.StartingTeam);
            }
            else if (Multiplayer.IsServer())
            {
                ApplyDummiesVisibility(IncludeDummiesInMatch);
                SpawnPlayerForPeer(playersContainer, 1, GameSessionConfig.StartingTeam);
            }
            else
            {
                RpcId(1, nameof(RpcClientArenaReady), (int)GameSessionConfig.StartingTeam);
            }

            if (!string.IsNullOrEmpty(_pendingAutoTestArg))
            {
                string mode = _pendingAutoTestArg;
                _pendingAutoTestArg = "";
                var tester = new MechanicsAutoTest { Mode = mode };
                arenaRoot.CallDeferred(Node.MethodName.AddChild, tester);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        public void RpcClientArenaReady(int preferredTeamInt)
        {
            if (!Multiplayer.IsServer()) return;

            long senderId = Multiplayer.GetRemoteSenderId();
            var playersContainer = GetPlayersContainer();
            if (playersContainer == null) return;

            TeamRole requested = preferredTeamInt == (int)TeamRole.Guard ? TeamRole.Guard : TeamRole.Kid;
            _peerTeams[senderId] = requested;

            // Sync dummies enabled/disabled flag to joining client
            RpcId(senderId, nameof(RpcSetDummiesEnabled), IncludeDummiesInMatch);

            // Spawn joining client player under Players (replicated by MultiplayerSpawner)
            SpawnPlayerForPeer(playersContainer, senderId, requested);
        }

        public void RequestPlayerSnapshot(int targetPeerId)
        {
            if (IsOnline && !Multiplayer.IsServer())
            {
                RpcId(1, nameof(RpcRequestPlayerSnapshot), targetPeerId);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        public void RpcRequestPlayerSnapshot(int targetPeerId)
        {
            if (!Multiplayer.IsServer()) return;
            long senderId = Multiplayer.GetRemoteSenderId();
            MatchManager.Instance?.SendClockSnapshotToPeer(senderId);

            var playersContainer = GetPlayersContainer();
            var pc = playersContainer?.GetNodeOrNull<PlayerCharacter>(targetPeerId.ToString());
            pc?.SendFullStateToPeer(senderId);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcSetDummiesEnabled(bool enabled)
        {
            ApplyDummiesVisibility(enabled);
        }

        private void ApplyDummiesVisibility(bool enabled)
        {
            var dummies = GetTree().GetNodesInGroup("Dummies");
            for (int i = 0; i < dummies.Count; i++)
            {
                if (dummies[i] is DummyPlayer dm && IsInstanceValid(dm))
                {
                    dm.Visible = enabled;
                    dm.ProcessMode = enabled ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
                    var col = dm.GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
                    col?.SetDeferred(CollisionShape3D.PropertyName.Disabled, !enabled);
                }
            }
        }

        private void SpawnPlayerForPeer(Node3D playersContainer, long peerId, TeamRole team)
        {
            if (playersContainer.HasNode(peerId.ToString())) return;

            var player = _playerScene.Instantiate<PlayerCharacter>();
            player.Name = peerId.ToString();
            player.SetMultiplayerAuthority((int)peerId);
            _peerTeams[peerId] = team;

            // Count existing teammates to pick the next spawn marker cleanly
            int sameTeamCount = 0;
            foreach (Node child in playersContainer.GetChildren())
            {
                if (child is PlayerCharacter other && other.Team == team) sameTeamCount++;
            }

            Vector3 spawnPos = MatchManager.Instance != null
                ? MatchManager.Instance.GetSpawnPosition(team, sameTeamCount)
                : (team == TeamRole.Kid ? new Vector3(0f, 0.5f, 4f) : new Vector3(12f, 0.5f, -13f));

            var melee = player.GetNodeOrNull<Gameplay.Combat.MeleeCombat>("MeleeCombat");
            if (melee != null) melee.SuppressSpawnBroadcast = true;
            playersContainer.AddChild(player, true);
            player.GlobalPosition = spawnPos;
            player.ApplyTeam(team, teleportToSpawn: false);
            if (melee != null) melee.SuppressSpawnBroadcast = false;
        }
    }
}
