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
    public enum SessionFlowMode
    {
        None,
        SoloSandbox,
        LegacyDirectNet,
        LobbyWait,
        LobbyMatch
    }

    public sealed class LobbyPlayerInfo
    {
        public long PeerId { get; set; }
        public string DisplayName { get; set; } = "Player";
        public int KidVariant { get; set; } = -1;          // -1 = unselected, 0 = Girl, 1 = Boy
        public int GuardVariant { get; set; } = -1;        // -1 = unselected, 0 = Sibil, 1 = Abroo
        public int SquadId { get; set; } = 0;              // 0 = Squad A, 1 = Squad B (persists across side swaps!)
        public TeamRole AssignedTeam { get; set; } = TeamRole.Kid;
        public int ResolvedKidVariant { get; set; } = 0;   // Guaranteed unique within Squad
        public int ResolvedGuardVariant { get; set; } = 0; // Guaranteed unique within Squad
        public bool IsHost => PeerId == 1;
    }

    public partial class NetworkManager : Node
    {
        public const int MinLobbyPlayers = 2;
        public const int MaxLobbyPlayers = 4;
        public const string StartMenuScenePath = "res://Scenes/StartMenu.tscn";
        public const string LobbyScenePath = "res://Scenes/MultiplayerLobby.tscn";
        public const string DefaultLobbyMapPath = "res://Scenes/MainFactoryLevel.tscn";

        public static NetworkManager Instance { get; private set; }
        public static int ExpectedAutoTestPlayers = 2;

        public bool IsOnline => Multiplayer.HasMultiplayerPeer() && !(Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer);
        public bool IsHost => !IsOnline || Multiplayer.IsServer();
        public bool IsSteamSession { get; private set; } = false;
        public SteamService Steam { get; private set; }
        public ulong ActiveSteamLobbyId => Steam?.CurrentLobbyId ?? 0UL;
        public bool IncludeDummiesInMatch { get; set; } = true;
        public int LastPort { get; private set; } = 7777;
        public string LastStatus { get; private set; } = "";

        public SessionFlowMode FlowMode { get; private set; } = SessionFlowMode.None;
        public bool IsInLobbySession => FlowMode == SessionFlowMode.LobbyWait || FlowMode == SessionFlowMode.LobbyMatch;
        public string LobbySelectedMapPath { get; private set; } = DefaultLobbyMapPath;
        public IReadOnlyList<LobbyPlayerInfo> LobbyRoster => _lobbyRoster;

        // Persistent BO5 series fields (survive scene loads & side swaps)
        public bool SeriesSquadAIsKids { get; set; } = true;
        public int SeriesRoundNumber { get; set; } = 1;
        public int SeriesSquadAScore { get; set; } = 0;
        public int SeriesSquadBScore { get; set; } = 0;

        [Signal] public delegate void StatusChangedEventHandler(string message);
        [Signal] public delegate void ConnectionFailedEventHandler(string reason);
        [Signal] public delegate void LobbyRosterUpdatedEventHandler();
        [Signal] public delegate void LobbyMapChangedEventHandler(string mapPath);

        private PackedScene _playerScene;
        private readonly Dictionary<long, TeamRole> _peerTeams = new();
        private readonly List<LobbyPlayerInfo> _lobbyRoster = new();
        private readonly HashSet<long> _arenaReadyPeers = new();
        private bool _lobbyPlayersSpawned = false;
        private bool _hooksAttached = false;
        private bool _cliHandled = false;
        private string _pendingAutoTestArg = "";
        private string _activeLevelPath = "res://Scenes/MainFactoryLevel.tscn";
        private bool _lobbyRegisteredOnConnect = false;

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
            _ = JoinLobbySteamAsync(lobbyId, GetLocalDisplayName());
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

        public string GetLocalDisplayName()
        {
            string steamName = Steam != null && Steam.IsAvailable ? Steam.LocalPlayerName : "";
            return GameSessionConfig.GetSafeNickname(steamName);
        }

        public long LocalPeerId => IsOnline ? Multiplayer.GetUniqueId() : 1L;

        public LobbyPlayerInfo GetLobbyPlayer(long peerId)
        {
            for (int i = 0; i < _lobbyRoster.Count; i++)
            {
                if (_lobbyRoster[i].PeerId == peerId) return _lobbyRoster[i];
            }
            return null;
        }

        public string GetSquadNames(int squadId)
        {
            var names = new List<string>();
            for (int i = 0; i < _lobbyRoster.Count; i++)
            {
                if (_lobbyRoster[i].SquadId == squadId) names.Add(_lobbyRoster[i].DisplayName);
            }
            return names.Count > 0 ? string.Join(" & ", names) : (squadId == 0 ? "Squad A" : "Squad B");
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
            string nick = "";
            TeamRole team = TeamRole.Kid;
            bool includeDummies = true;
            bool doHost = false;
            bool doJoin = false;
            bool doHostLobby = false;
            bool doJoinLobby = false;
            bool teamSpecified = false;

            bool doAutoSolo = false;
            bool doAutoNetHost = false;
            bool doAutoNetClient = false;
            bool doAutoLobbyHost = false;
            bool doAutoLobbyClient = false;

            foreach (string raw in args)
            {
                if (raw == "--host" || raw == "--server") doHost = true;
                else if (raw == "--join") doJoin = true;
                else if (raw == "--host-lobby") doHostLobby = true;
                else if (raw == "--join-lobby") doJoinLobby = true;
                else if (raw == "--nodummies") includeDummies = false;
                else if (raw.StartsWith("--name="))
                {
                    nick = raw.Substring(7).Trim();
                    GameSessionConfig.LocalPlayerNickname = nick;
                }
                else if (raw.StartsWith("--level="))
                {
                    GameSessionConfig.SelectedLevelPath = DefaultLobbyMapPath;
                }
                else if (raw.StartsWith("--port=") && int.TryParse(raw.Substring(7), out int parsedPort)) port = parsedPort;
                else if (raw.StartsWith("--expected-players=") && int.TryParse(raw.Substring(19), out int expP)) ExpectedAutoTestPlayers = Mathf.Clamp(expP, 2, 4);
                else if (raw.StartsWith("--ip=")) ip = raw.Substring(5).Trim();
                else if (raw.StartsWith("--team="))
                {
                    teamSpecified = true;
                    string t = raw.Substring(7).Trim().ToLowerInvariant();
                    team = t == "guard" ? TeamRole.Guard : TeamRole.Kid;
                }
                else if (raw == "--autotest-solo") doAutoSolo = true;
                else if (raw == "--autotest-net-host") doAutoNetHost = true;
                else if (raw == "--autotest-net-client") doAutoNetClient = true;
                else if (raw == "--autotest-lobby-host") doAutoLobbyHost = true;
                else if (raw == "--autotest-lobby-client") doAutoLobbyClient = true;
            }

            if (doAutoSolo)
            {
                _pendingAutoTestArg = "solo";
                GameSessionConfig.SelectedLevelPath = DefaultLobbyMapPath;
                StartSolo();
                return;
            }
            if (doAutoNetHost)
            {
                _pendingAutoTestArg = "net-host";
                GameSessionConfig.SelectedLevelPath = DefaultLobbyMapPath;
                HostGame(port == 7777 ? 17777 : port, tryUpnp: false, includeDummies: true, hostTeam: TeamRole.Kid);
                return;
            }
            if (doAutoNetClient)
            {
                _pendingAutoTestArg = "net-client";
                GameSessionConfig.SelectedLevelPath = DefaultLobbyMapPath;
                JoinGame(ip, port == 7777 ? 17777 : port, preferredTeam: TeamRole.Guard);
                return;
            }
            if (doAutoLobbyHost)
            {
                int targetPort = port == 7777 ? 17779 : port;
                string hostName = string.IsNullOrEmpty(nick) ? "HostTester" : nick;
                HostLobbyLan(targetPort, tryUpnp: false, nickname: hostName);
                SpawnPersistentAutoTest("lobby-host");
                return;
            }
            if (doAutoLobbyClient)
            {
                int targetPort = port == 7777 ? 17779 : port;
                string clientName = string.IsNullOrEmpty(nick) ? "ClientTester" : nick;
                JoinLobbyLan(ip, targetPort, nickname: clientName);
                SpawnPersistentAutoTest("lobby-client");
                return;
            }

            if (doHostLobby)
            {
                HostLobbyLan(port, tryUpnp: false, nickname: nick);
            }
            else if (doJoinLobby)
            {
                JoinLobbyLan(ip, port, nickname: nick);
            }
            else if (doHost)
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
                    _ = JoinLobbySteamAsync(pendingLobby, GetLocalDisplayName());
                }
            }
        }

        private void SpawnPersistentAutoTest(string mode)
        {
            var tester = new MechanicsAutoTest { Name = $"AutoTest_{mode}", Mode = mode };
            AddChild(tester);
        }

        // ============================================================
        // NEW LOBBY MULTIPLAYER FLOW (2-4 players, random teams, BO5)
        // ============================================================

        public Error HostLobbyLan(int port = 7777, bool tryUpnp = false, string nickname = "")
        {
            Disconnect();
            if (!string.IsNullOrWhiteSpace(nickname))
            {
                GameSessionConfig.LocalPlayerNickname = nickname.Trim();
            }

            var peer = new ENetMultiplayerPeer();
            Error err = peer.CreateServer(port, MaxLobbyPlayers - 1);
            if (err != Error.Ok)
            {
                SetStatus($"Could not create lobby on port {port} ({err}).");
                EmitSignal(SignalName.ConnectionFailed, LastStatus);
                return err;
            }

            Multiplayer.MultiplayerPeer = peer;
            LastPort = port;
            IsSteamSession = false;
            IncludeDummiesInMatch = false;
            FlowMode = SessionFlowMode.LobbyWait;
            GameSessionConfig.IsLobbyMatch = true;
            LobbySelectedMapPath = DefaultLobbyMapPath;
            GameSessionConfig.SelectedLevelPath = LobbySelectedMapPath;
            ResetSeriesStats();

            _lobbyRoster.Clear();
            _lobbyRoster.Add(new LobbyPlayerInfo
            {
                PeerId = 1,
                DisplayName = GetLocalDisplayName(),
                KidVariant = 0,
                GuardVariant = 0,
                SquadId = 0,
                AssignedTeam = TeamRole.Kid,
                ResolvedKidVariant = 0,
                ResolvedGuardVariant = 0
            });
            SyncLocalPreferredSkins(1);

            SetStatus($"Lobby open on port {port}! Waiting for friends (2-4 players)...");
            if (tryUpnp) StartUpnpForwardAsync(port);

            GetTree().ChangeSceneToFile(LobbyScenePath);
            EmitSignal(SignalName.LobbyRosterUpdated);
            return Error.Ok;
        }

        public Error JoinLobbyLan(string address, int port = 7777, string nickname = "")
        {
            Disconnect();
            if (!string.IsNullOrWhiteSpace(nickname))
            {
                GameSessionConfig.LocalPlayerNickname = nickname.Trim();
            }

            string host = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
            var peer = new ENetMultiplayerPeer();
            Error err = peer.CreateClient(host, port);
            if (err != Error.Ok)
            {
                SetStatus($"Could not join lobby at {host}:{port} ({err}).");
                EmitSignal(SignalName.ConnectionFailed, LastStatus);
                return err;
            }

            Multiplayer.MultiplayerPeer = peer;
            LastPort = port;
            IsSteamSession = false;
            IncludeDummiesInMatch = false;
            FlowMode = SessionFlowMode.LobbyWait;
            GameSessionConfig.IsLobbyMatch = true;
            _lobbyRegisteredOnConnect = false;
            ResetSeriesStats();
            SetStatus($"Connecting to lobby at {host}:{port}...");
            return Error.Ok;
        }

        public async Task<Error> HostLobbySteamAsync(string nickname = "")
        {
            Disconnect();
            if (!string.IsNullOrWhiteSpace(nickname))
            {
                GameSessionConfig.LocalPlayerNickname = nickname.Trim();
            }

            if (Steam == null || !Steam.IsAvailable)
            {
                string msg = "Steam is not running! Open Steam desktop app to host online.";
                SetStatus(msg);
                EmitSignal(SignalName.ConnectionFailed, msg);
                return Error.Unavailable;
            }

            LobbySelectedMapPath = DefaultLobbyMapPath;
            GameSessionConfig.SelectedLevelPath = LobbySelectedMapPath;

            var lobby = await Steam.CreateLobbyAsync(MaxLobbyPlayers, LobbySelectedMapPath, includeDummies: false);
            if (!lobby.HasValue)
            {
                EmitSignal(SignalName.ConnectionFailed, LastStatus);
                return Error.CantCreate;
            }

            SetStatus("Warming up Steam Relay network...");
            await Steam.EnsureRelayReadyAsync(3.5f);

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
            IncludeDummiesInMatch = false;
            FlowMode = SessionFlowMode.LobbyWait;
            GameSessionConfig.IsLobbyMatch = true;
            ResetSeriesStats();

            _lobbyRoster.Clear();
            _lobbyRoster.Add(new LobbyPlayerInfo
            {
                PeerId = 1,
                DisplayName = GetLocalDisplayName(),
                KidVariant = 0,
                GuardVariant = 0,
                SquadId = 0,
                AssignedTeam = TeamRole.Kid,
                ResolvedKidVariant = 0,
                ResolvedGuardVariant = 0
            });
            SyncLocalPreferredSkins(1);

            SetStatus($"Steam Lobby {lobby.Value.Id.Value} ready! Invite friends (2-4 players).");
            GetTree().ChangeSceneToFile(LobbyScenePath);
            EmitSignal(SignalName.LobbyRosterUpdated);
            return Error.Ok;
        }

        public async Task<Error> JoinLobbySteamAsync(ulong lobbyId, string nickname = "")
        {
            Disconnect();
            if (!string.IsNullOrWhiteSpace(nickname))
            {
                GameSessionConfig.LocalPlayerNickname = nickname.Trim();
            }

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
                string rawHostId = lobby.Value.GetData("host_steam_id");
                if (ulong.TryParse(rawHostId, out ulong parsedHostId) && parsedHostId > 0)
                {
                    hostSteamId = (Steamworks.SteamId)parsedHostId;
                }
            }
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
                LobbySelectedMapPath = mapPath;
                GameSessionConfig.SelectedLevelPath = mapPath;
            }

            SetStatus("Warming up Steam Relay network...");
            await Steam.EnsureRelayReadyAsync(3.5f);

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
            IncludeDummiesInMatch = false;
            FlowMode = SessionFlowMode.LobbyWait;
            GameSessionConfig.IsLobbyMatch = true;
            _lobbyRegisteredOnConnect = false;
            ResetSeriesStats();
            SetStatus($"Joining {lobby.Value.Owner.Name}'s Steam lobby...");
            return Error.Ok;
        }

        public void LaunchSecondLocalLobbyInstance(string ip, int port, string nickname = "")
        {
            string exePath = OS.GetExecutablePath();
            string host = string.IsNullOrWhiteSpace(ip) ? "127.0.0.1" : ip.Trim();
            string nick = string.IsNullOrWhiteSpace(nickname) ? $"Friend {_lobbyRoster.Count + 1}" : nickname.Trim();

            var launchArgs = new List<string>();
            if (!OS.HasFeature("standalone"))
            {
                launchArgs.Add("--path");
                launchArgs.Add(ProjectSettings.GlobalizePath("res://"));
            }
            launchArgs.Add("--");
            launchArgs.Add("--join-lobby");
            launchArgs.Add($"--ip={host}");
            launchArgs.Add($"--port={port}");
            launchArgs.Add($"--name={nick}");

            int pid = OS.CreateProcess(exePath, launchArgs.ToArray());
            if (pid > 0)
            {
                SetStatus($"Opened 2nd window (PID {pid}) joining lobby {host}:{port}!");
            }
            else
            {
                SetStatus("Failed to launch 2nd local lobby window.");
            }
        }

        public int GetMaxClaimsPerSkin()
        {
            // 1–2 players: strictly 1 claimant per skin (no duplicates at all!)
            // 3–4 players: up to 2 claimants per skin so 3–4 players can never softlock (still guaranteed unique per team!)
            return Math.Max(1, (_lobbyRoster.Count + 1) / 2);
        }

        public bool CanPlayerSelectSkin(long peerId, bool isKidSkin, int variant, out string takenByName)
        {
            takenByName = "";
            if (variant < 0 || variant > 1) return false;

            int maxClaims = GetMaxClaimsPerSkin();
            int otherCount = 0;
            string firstOther = "";
            for (int i = 0; i < _lobbyRoster.Count; i++)
            {
                var p = _lobbyRoster[i];
                if (p.PeerId == peerId) continue;
                int cur = isKidSkin ? p.KidVariant : p.GuardVariant;
                if (cur == variant)
                {
                    otherCount++;
                    if (string.IsNullOrEmpty(firstOther)) firstOther = p.DisplayName;
                }
            }

            if (otherCount >= maxClaims)
            {
                takenByName = otherCount >= 2 ? $"{otherCount} players" : firstOther;
                return false;
            }
            return true;
        }

        private int PickFirstAvailableSkin(long excludePeerId, bool isKidSkin)
        {
            int c0 = 0, c1 = 0;
            for (int i = 0; i < _lobbyRoster.Count; i++)
            {
                var p = _lobbyRoster[i];
                if (p.PeerId == excludePeerId) continue;
                int v = isKidSkin ? p.KidVariant : p.GuardVariant;
                if (v == 0) c0++;
                else if (v == 1) c1++;
            }
            return c0 <= c1 ? 0 : 1;
        }

        private void SyncLocalPreferredSkins(long localId)
        {
            var me = GetLobbyPlayer(localId);
            if (me == null) return;
            if (me.KidVariant >= 0) GameSessionConfig.PreferredKidVariant = me.KidVariant;
            if (me.GuardVariant >= 0) GameSessionConfig.PreferredGuardVariant = me.GuardVariant;
        }

        public void RequestSelectSkin(bool isKidSkin, int variant)
        {
            if (FlowMode != SessionFlowMode.LobbyWait) return;
            if (!IsOnline || Multiplayer.IsServer())
            {
                ApplySkinSelectionOnServer(1, isKidSkin, variant);
            }
            else
            {
                RpcId(1, nameof(RpcLobbySelectSkin), isKidSkin, variant);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        public void RpcLobbySelectSkin(bool isKidSkin, int variant)
        {
            if (!Multiplayer.IsServer() || FlowMode != SessionFlowMode.LobbyWait) return;
            long senderId = Multiplayer.GetRemoteSenderId();
            ApplySkinSelectionOnServer(senderId, isKidSkin, variant);
        }

        private void ApplySkinSelectionOnServer(long peerId, bool isKidSkin, int variant)
        {
            var info = GetLobbyPlayer(peerId);
            if (info == null) return;

            int current = isKidSkin ? info.KidVariant : info.GuardVariant;
            if (current == variant)
            {
                // Toggle off to release skin so friends can trade cleanly
                if (isKidSkin) info.KidVariant = -1;
                else info.GuardVariant = -1;
                BroadcastLobbyRoster();
                return;
            }

            if (!CanPlayerSelectSkin(peerId, isKidSkin, variant, out _))
            {
                return;
            }

            if (isKidSkin) info.KidVariant = variant;
            else info.GuardVariant = variant;

            BroadcastLobbyRoster();
        }

        public void RequestChangeLobbyMap(string mapPath)
        {
            if (!IsHost || FlowMode != SessionFlowMode.LobbyWait || string.IsNullOrEmpty(mapPath)) return;
            if (!ResourceLoader.Exists(mapPath)) return;

            LobbySelectedMapPath = mapPath;
            GameSessionConfig.SelectedLevelPath = mapPath;
            Steam?.UpdateLobbyMap(mapPath);

            if (IsOnline) Rpc(nameof(RpcSyncLobbyMap), mapPath);
            else EmitSignal(SignalName.LobbyMapChanged, mapPath);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcSyncLobbyMap(string mapPath)
        {
            if (string.IsNullOrEmpty(mapPath)) return;
            LobbySelectedMapPath = mapPath;
            GameSessionConfig.SelectedLevelPath = mapPath;
            EmitSignal(SignalName.LobbyMapChanged, mapPath);
        }

        public bool RequestStartLobbyMatch()
        {
            if (!IsHost || FlowMode != SessionFlowMode.LobbyWait) return false;
            if (_lobbyRoster.Count < MinLobbyPlayers || _lobbyRoster.Count > MaxLobbyPlayers) return false;

            // Fill any unselected (-1) skins before launching
            for (int i = 0; i < _lobbyRoster.Count; i++)
            {
                var p = _lobbyRoster[i];
                if (p.KidVariant < 0) p.KidVariant = PickFirstAvailableSkin(p.PeerId, true);
                if (p.GuardVariant < 0) p.GuardVariant = PickFirstAvailableSkin(p.PeerId, false);
            }

            // Preserve players' chosen squads when balanced (1-2 per team); otherwise rebalance cleanly
            int countA = 0, countB = 0;
            for (int i = 0; i < _lobbyRoster.Count; i++)
            {
                if (_lobbyRoster[i].SquadId == 0) countA++;
                else countB++;
            }

            bool squadsValid = countA >= 1 && countB >= 1 && countA <= 2 && countB <= 2;
            var rng = new RandomNumberGenerator();
            rng.Randomize();

            if (!squadsValid)
            {
                ShuffleSquadsOnServer();
                countA = 0;
                countB = 0;
                for (int i = 0; i < _lobbyRoster.Count; i++)
                {
                    if (_lobbyRoster[i].SquadId == 0) countA++;
                    else countB++;
                }
            }

            if (_lobbyRoster.Count == 3)
            {
                // 3-player split: the 2-player squad starts as Kids vs 1 Guard
                SeriesSquadAIsKids = countA >= countB;
            }
            else
            {
                SeriesSquadAIsKids = rng.RandiRange(0, 1) == 0;
            }

            SeriesRoundNumber = 1;
            SeriesSquadAScore = 0;
            SeriesSquadBScore = 0;
            ApplySquadRolesAndResolveUniqueSkins();

            FlowMode = SessionFlowMode.LobbyMatch;
            GameSessionConfig.IsLobbyMatch = true;
            IncludeDummiesInMatch = false;
            _arenaReadyPeers.Clear();
            _lobbyPlayersSpawned = false;
            _activeLevelPath = LobbySelectedMapPath;

            BroadcastLobbyRoster();

            if (IsOnline)
            {
                Rpc(nameof(RpcBeginLobbyMatchLoad), _activeLevelPath);
            }
            else
            {
                RpcBeginLobbyMatchLoad(_activeLevelPath);
            }
            return true;
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcBeginLobbyMatchLoad(string levelPath)
        {
            FlowMode = SessionFlowMode.LobbyMatch;
            GameSessionConfig.IsLobbyMatch = true;
            IncludeDummiesInMatch = false;
            _arenaReadyPeers.Clear();
            _lobbyPlayersSpawned = false;
            _activeLevelPath = levelPath;
            GameSessionConfig.SelectedLevelPath = levelPath;
            GetTree().ChangeSceneToFile(levelPath);
        }

        public void SwapSeriesSidesAndBroadcast()
        {
            if (!IsHost) return;
            SeriesSquadAIsKids = !SeriesSquadAIsKids;
            ApplySquadRolesAndResolveUniqueSkins();
            BroadcastLobbyRoster();
        }

        private void ApplySquadRolesAndResolveUniqueSkins()
        {
            for (int i = 0; i < _lobbyRoster.Count; i++)
            {
                var p = _lobbyRoster[i];
                bool isKid = (p.SquadId == 0) == SeriesSquadAIsKids;
                p.AssignedTeam = isKid ? TeamRole.Kid : TeamRole.Guard;
                p.ResolvedKidVariant = Mathf.Clamp(p.KidVariant, 0, 1);
                p.ResolvedGuardVariant = Mathf.Clamp(p.GuardVariant, 0, 1);
            }

            // Guarantee zero duplicate skins inside the same squad for BOTH Kid and Guard roles
            for (int squad = 0; squad <= 1; squad++)
            {
                var members = new List<LobbyPlayerInfo>();
                for (int i = 0; i < _lobbyRoster.Count; i++)
                {
                    if (_lobbyRoster[i].SquadId == squad) members.Add(_lobbyRoster[i]);
                }

                if (members.Count >= 2)
                {
                    if (members[1].ResolvedKidVariant == members[0].ResolvedKidVariant)
                    {
                        members[1].ResolvedKidVariant = 1 - members[0].ResolvedKidVariant;
                    }
                    if (members[1].ResolvedGuardVariant == members[0].ResolvedGuardVariant)
                    {
                        members[1].ResolvedGuardVariant = 1 - members[0].ResolvedGuardVariant;
                    }
                }
            }
        }

        public void RequestReturnToLobby()
        {
            if (!IsHost || !IsInLobbySession) return;
            ResetSeriesStats();
            FlowMode = SessionFlowMode.LobbyWait;

            if (IsOnline) Rpc(nameof(RpcReturnToLobby));
            else RpcReturnToLobby();
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcReturnToLobby()
        {
            ResetSeriesStats();
            FlowMode = SessionFlowMode.LobbyWait;
            GameSessionConfig.IsLobbyMatch = true;
            _arenaReadyPeers.Clear();
            _lobbyPlayersSpawned = false;
            Input.MouseMode = Input.MouseModeEnum.Visible;

            // Remove replicated player nodes before changing scene to prevent stale MultiplayerSynchronizer errors
            var playersNode = GetPlayersContainer();
            if (playersNode != null && IsInstanceValid(playersNode))
            {
                foreach (Node ch in playersNode.GetChildren())
                {
                    playersNode.RemoveChild(ch);
                    ch.QueueFree();
                }
            }

            GetTree().ChangeSceneToFile(LobbyScenePath);
            EmitSignal(SignalName.LobbyRosterUpdated);
        }

        private void ResetSeriesStats()
        {
            SeriesRoundNumber = 1;
            SeriesSquadAScore = 0;
            SeriesSquadBScore = 0;
            SeriesSquadAIsKids = true;
        }

        public void RequestLobbyRosterResync()
        {
            if (!IsOnline || Multiplayer.IsServer() || FlowMode != SessionFlowMode.LobbyWait) return;
            RpcId(1, nameof(RpcLobbyRegisterPlayer), GetLocalDisplayName());
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        public void RpcLobbyRegisterPlayer(string displayName)
        {
            if (!Multiplayer.IsServer()) return;
            long senderId = Multiplayer.GetRemoteSenderId();

            string cleanName = string.IsNullOrWhiteSpace(displayName) ? $"Player {_lobbyRoster.Count + 1}" : displayName.Trim();
            if (cleanName.Length > 20) cleanName = cleanName.Substring(0, 20);

            var existing = GetLobbyPlayer(senderId);
            if (existing != null)
            {
                // Idempotent resync — never reject an already-registered peer even when lobby is full!
                existing.DisplayName = cleanName;
                RpcId(senderId, nameof(RpcSyncLobbyMap), LobbySelectedMapPath);
                BroadcastLobbyRoster();
                return;
            }

            if (FlowMode != SessionFlowMode.LobbyWait || _lobbyRoster.Count >= MaxLobbyPlayers)
            {
                GD.Print($"[NetworkManager] Rejecting peer {senderId} (mode={FlowMode}, count={_lobbyRoster.Count}).");
                Multiplayer.MultiplayerPeer?.DisconnectPeer((int)senderId);
                return;
            }

            int c0 = 0, c1 = 0;
            for (int i = 0; i < _lobbyRoster.Count; i++)
            {
                if (_lobbyRoster[i].SquadId == 0) c0++;
                else c1++;
            }
            int assignedSquad = c0 <= c1 ? 0 : 1;

            _lobbyRoster.Add(new LobbyPlayerInfo
            {
                PeerId = senderId,
                DisplayName = cleanName,
                KidVariant = PickFirstAvailableSkin(senderId, true),
                GuardVariant = PickFirstAvailableSkin(senderId, false),
                SquadId = assignedSquad,
                AssignedTeam = TeamRole.Kid
            });

            RpcId(senderId, nameof(RpcSyncLobbyMap), LobbySelectedMapPath);
            BroadcastLobbyRoster();
        }

        private void RebalanceSquadsIfNeeded()
        {
            if (_lobbyRoster.Count <= 1)
            {
                if (_lobbyRoster.Count == 1) _lobbyRoster[0].SquadId = 0;
                return;
            }
            int c0 = 0, c1 = 0;
            for (int i = 0; i < _lobbyRoster.Count; i++)
            {
                if (_lobbyRoster[i].SquadId == 0) c0++;
                else c1++;
            }
            if (c0 == 0 || c1 == 0 || c0 > 2 || c1 > 2)
            {
                for (int i = 0; i < _lobbyRoster.Count; i++)
                {
                    _lobbyRoster[i].SquadId = i % 2;
                }
            }
        }

        public void RequestSwitchSquad(int targetSquad)
        {
            if (FlowMode != SessionFlowMode.LobbyWait) return;
            int clamped = targetSquad == 1 ? 1 : 0;
            if (!IsOnline || Multiplayer.IsServer())
            {
                SwitchPlayerSquadOnServer(1L, clamped);
            }
            else
            {
                RpcId(1, nameof(RpcLobbySwitchSquad), clamped);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        public void RpcLobbySwitchSquad(int targetSquad)
        {
            if (!Multiplayer.IsServer() || FlowMode != SessionFlowMode.LobbyWait) return;
            long senderId = Multiplayer.GetRemoteSenderId();
            SwitchPlayerSquadOnServer(senderId, targetSquad == 1 ? 1 : 0);
        }

        private void SwitchPlayerSquadOnServer(long peerId, int targetSquad)
        {
            var me = GetLobbyPlayer(peerId);
            if (me == null || me.SquadId == targetSquad) return;

            var onTarget = new List<LobbyPlayerInfo>();
            for (int i = 0; i < _lobbyRoster.Count; i++)
            {
                if (_lobbyRoster[i].SquadId == targetSquad) onTarget.Add(_lobbyRoster[i]);
            }

            if (onTarget.Count < 2)
            {
                me.SquadId = targetSquad;
                // Avoid leaving the other team completely empty when 2 players are in lobby
                RebalanceSquadsIfNeeded();
            }
            else
            {
                // Full target team (2 players): swap with the last member on target team
                var swapWith = onTarget[onTarget.Count - 1];
                int oldSquad = me.SquadId;
                me.SquadId = targetSquad;
                swapWith.SquadId = oldSquad;
            }
            BroadcastLobbyRoster();
        }

        public void RequestSwapPlayers(long peerA, long peerB)
        {
            if (FlowMode != SessionFlowMode.LobbyWait || peerA == peerB) return;
            if (!IsOnline || Multiplayer.IsServer())
            {
                SwapPlayersOnServer(1L, peerA, peerB);
            }
            else
            {
                RpcId(1, nameof(RpcLobbySwapPlayers), peerA, peerB);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        public void RpcLobbySwapPlayers(long peerA, long peerB)
        {
            if (!Multiplayer.IsServer() || FlowMode != SessionFlowMode.LobbyWait) return;
            long senderId = Multiplayer.GetRemoteSenderId();
            SwapPlayersOnServer(senderId, peerA, peerB);
        }

        private void SwapPlayersOnServer(long requesterId, long peerA, long peerB)
        {
            if (requesterId != 1L && requesterId != peerA && requesterId != peerB) return;
            var a = GetLobbyPlayer(peerA);
            var b = GetLobbyPlayer(peerB);
            if (a == null || b == null || a.SquadId == b.SquadId) return;

            (a.SquadId, b.SquadId) = (b.SquadId, a.SquadId);
            BroadcastLobbyRoster();
        }

        public void RequestShuffleSquads()
        {
            if (!IsHost || FlowMode != SessionFlowMode.LobbyWait) return;
            ShuffleSquadsOnServer();
            BroadcastLobbyRoster();
        }

        private void ShuffleSquadsOnServer()
        {
            var shuffled = new List<LobbyPlayerInfo>(_lobbyRoster);
            var rng = new RandomNumberGenerator();
            rng.Randomize();
            for (int i = shuffled.Count - 1; i > 0; i--)
            {
                int j = rng.RandiRange(0, i);
                (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
            }
            for (int i = 0; i < shuffled.Count; i++)
            {
                shuffled[i].SquadId = (i < (shuffled.Count + 1) / 2) ? 0 : 1;
            }
        }

        public void BroadcastLobbyRoster()
        {
            if (!Multiplayer.IsServer() && IsOnline) return;

            int n = _lobbyRoster.Count;
            var peerIds = new long[n];
            var names = new string[n];
            var kidVars = new int[n];
            var guardVars = new int[n];
            var squadIds = new int[n];
            var teams = new int[n];
            var resKidVars = new int[n];
            var resGuardVars = new int[n];

            for (int i = 0; i < n; i++)
            {
                var p = _lobbyRoster[i];
                peerIds[i] = p.PeerId;
                names[i] = p.DisplayName;
                kidVars[i] = p.KidVariant;
                guardVars[i] = p.GuardVariant;
                squadIds[i] = p.SquadId;
                teams[i] = (int)p.AssignedTeam;
                resKidVars[i] = p.ResolvedKidVariant;
                resGuardVars[i] = p.ResolvedGuardVariant;
            }

            if (IsOnline)
            {
                Rpc(nameof(RpcSyncLobbyRoster), peerIds, names, kidVars, guardVars, squadIds, teams, resKidVars, resGuardVars, SeriesSquadAIsKids);
            }
            else
            {
                RpcSyncLobbyRoster(peerIds, names, kidVars, guardVars, squadIds, teams, resKidVars, resGuardVars, SeriesSquadAIsKids);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcSyncLobbyRoster(
            long[] peerIds,
            string[] names,
            int[] kidVars,
            int[] guardVars,
            int[] squadIds,
            int[] teams,
            int[] resKidVars,
            int[] resGuardVars,
            bool squadAIsKids)
        {
            _lobbyRoster.Clear();
            SeriesSquadAIsKids = squadAIsKids;

            int n = peerIds?.Length ?? 0;
            for (int i = 0; i < n; i++)
            {
                _lobbyRoster.Add(new LobbyPlayerInfo
                {
                    PeerId = peerIds[i],
                    DisplayName = names[i],
                    KidVariant = kidVars[i],
                    GuardVariant = guardVars[i],
                    SquadId = squadIds[i],
                    AssignedTeam = teams[i] == (int)TeamRole.Guard ? TeamRole.Guard : TeamRole.Kid,
                    ResolvedKidVariant = resKidVars[i],
                    ResolvedGuardVariant = resGuardVars[i]
                });
            }

            SyncLocalPreferredSkins(LocalPeerId);
            EmitSignal(SignalName.LobbyRosterUpdated);
        }

        // ============================================================
        // LEGACY SOLO / DIRECT-NET FLOW (preserved for Dev & autotests)
        // ============================================================

        public void StartSolo()
        {
            Disconnect();
            FlowMode = SessionFlowMode.SoloSandbox;
            GameSessionConfig.IsLobbyMatch = false;
            IncludeDummiesInMatch = true;
            _activeLevelPath = string.IsNullOrEmpty(GameSessionConfig.SelectedLevelPath)
                ? DefaultLobbyMapPath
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
            FlowMode = SessionFlowMode.LegacyDirectNet;
            GameSessionConfig.IsLobbyMatch = false;
            IncludeDummiesInMatch = includeDummies;
            GameSessionConfig.StartingTeam = hostTeam;
            _activeLevelPath = string.IsNullOrEmpty(GameSessionConfig.SelectedLevelPath)
                ? DefaultLobbyMapPath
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
            FlowMode = SessionFlowMode.LegacyDirectNet;
            GameSessionConfig.IsLobbyMatch = false;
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
                ? DefaultLobbyMapPath
                : GameSessionConfig.SelectedLevelPath;

            var lobby = await Steam.CreateLobbyAsync(4, _activeLevelPath, includeDummies);
            if (!lobby.HasValue)
            {
                EmitSignal(SignalName.ConnectionFailed, LastStatus);
                return Error.CantCreate;
            }

            SetStatus("Warming up Steam Relay network...");
            await Steam.EnsureRelayReadyAsync(3.5f);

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
            FlowMode = SessionFlowMode.LegacyDirectNet;
            GameSessionConfig.IsLobbyMatch = false;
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
            FlowMode = SessionFlowMode.LegacyDirectNet;
            GameSessionConfig.IsLobbyMatch = false;
            GameSessionConfig.StartingTeam = preferredTeam;
            SetStatus($"Connecting to {lobby.Value.Owner.Name} via Steam Relay...");
            return Error.Ok;
        }

        public void Disconnect()
        {
            _peerTeams.Clear();
            _lobbyRoster.Clear();
            _arenaReadyPeers.Clear();
            _lobbyPlayersSpawned = false;
            _lobbyRegisteredOnConnect = false;
            ResetSeriesStats();
            FlowMode = SessionFlowMode.None;
            GameSessionConfig.IsLobbyMatch = false;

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
            }
            launchArgs.Add("--");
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
            GD.Print($"[NetworkManager] Peer connected: {id} (mode={FlowMode})");
            if (!Multiplayer.IsServer()) return;

            if (FlowMode == SessionFlowMode.LobbyWait)
            {
                if (_lobbyRoster.Count >= MaxLobbyPlayers)
                {
                    Multiplayer.MultiplayerPeer?.DisconnectPeer((int)id);
                }
                else
                {
                    RpcId(id, nameof(RpcSyncLobbyMap), LobbySelectedMapPath);
                }
            }
            else if (FlowMode == SessionFlowMode.LobbyMatch)
            {
                Multiplayer.MultiplayerPeer?.DisconnectPeer((int)id);
            }
            else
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
            _arenaReadyPeers.Remove(id);

            bool wasInRoster = false;
            for (int i = _lobbyRoster.Count - 1; i >= 0; i--)
            {
                if (_lobbyRoster[i].PeerId == id)
                {
                    _lobbyRoster.RemoveAt(i);
                    wasInRoster = true;
                }
            }

            if (Multiplayer.IsServer())
            {
                if (FlowMode == SessionFlowMode.LobbyWait && wasInRoster)
                {
                    RebalanceSquadsIfNeeded();
                    BroadcastLobbyRoster();
                }

                var playersNode = GetPlayersContainer();
                var player = playersNode?.GetNodeOrNull(id.ToString());
                if (player is PlayerCharacter pc && pc.HasArtifact)
                {
                    pc.CarriedArtifact.Drop(pc.GlobalPosition + Vector3.Up * 0.9f, pc);
                }
                player?.QueueFree();

                if (FlowMode == SessionFlowMode.LobbyMatch)
                {
                    BroadcastLobbyRoster();
                    if (!_lobbyPlayersSpawned)
                    {
                        TrySpawnAllLobbyPlayers(GetPlayersContainer());
                    }
                    MatchManager.Instance?.CallDeferred(nameof(MatchManager.OnLobbyPeerDisconnected), id);
                }
            }
        }

        private void OnConnectedToServer()
        {
            if (FlowMode == SessionFlowMode.LobbyWait)
            {
                SetStatus("Connected! Entering lobby...");
                GetTree().ChangeSceneToFile(LobbyScenePath);
                if (!_lobbyRegisteredOnConnect)
                {
                    _lobbyRegisteredOnConnect = true;
                    RpcId(1, nameof(RpcLobbyRegisterPlayer), GetLocalDisplayName());
                }
                return;
            }

            string targetLevel = string.IsNullOrEmpty(GameSessionConfig.SelectedLevelPath)
                ? DefaultLobbyMapPath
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
            Input.MouseMode = Input.MouseModeEnum.Visible;
            GetTree().ChangeSceneToFile(StartMenuScenePath);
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
                if (FlowMode == SessionFlowMode.LobbyMatch)
                {
                    _arenaReadyPeers.Add(1L);
                    TrySpawnAllLobbyPlayers(playersContainer);
                }
                else
                {
                    SpawnPlayerForPeer(playersContainer, 1, GameSessionConfig.StartingTeam);
                }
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

            TeamRole assignedTeam;
            if (FlowMode == SessionFlowMode.LobbyMatch)
            {
                var info = GetLobbyPlayer(senderId);
                assignedTeam = info?.AssignedTeam ?? TeamRole.Guard;
            }
            else
            {
                assignedTeam = preferredTeamInt == (int)TeamRole.Guard ? TeamRole.Guard : TeamRole.Kid;
            }

            _peerTeams[senderId] = assignedTeam;

            // Sync dummies enabled/disabled flag to joining client
            RpcId(senderId, nameof(RpcSetDummiesEnabled), IncludeDummiesInMatch);

            if (FlowMode == SessionFlowMode.LobbyMatch)
            {
                _arenaReadyPeers.Add(senderId);
                if (!_lobbyPlayersSpawned)
                {
                    TrySpawnAllLobbyPlayers(playersContainer);
                }
                else
                {
                    // Late fallback if barrier already released on timeout
                    SpawnPlayerForPeer(playersContainer, senderId, assignedTeam);
                }
                return;
            }

            // Spawn joining client player under Players (replicated by MultiplayerSpawner)
            SpawnPlayerForPeer(playersContainer, senderId, assignedTeam);
        }

        private void TrySpawnAllLobbyPlayers(Node3D playersContainer)
        {
            if (_lobbyPlayersSpawned || playersContainer == null) return;
            if (_arenaReadyPeers.Count < _lobbyRoster.Count) return;
            ForceSpawnReadyLobbyPlayers();
        }

        public void ForceSpawnReadyLobbyPlayers()
        {
            if (!Multiplayer.IsServer() || FlowMode != SessionFlowMode.LobbyMatch || _lobbyPlayersSpawned) return;
            var playersContainer = GetPlayersContainer();
            if (playersContainer == null) return;

            _lobbyPlayersSpawned = true;
            var ordered = new List<long>(_arenaReadyPeers);
            ordered.Sort();
            for (int i = 0; i < ordered.Count; i++)
            {
                long pid = ordered[i];
                var info = GetLobbyPlayer(pid);
                TeamRole team = info?.AssignedTeam ?? (pid == 1L ? TeamRole.Kid : TeamRole.Guard);
                SpawnPlayerForPeer(playersContainer, pid, team);
            }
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
            Gameplay.Items.Artifact.ActiveInstance?.SendStateToPeer(senderId);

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

            Vector3 spawnPos = MatchManager.Instance != null
                ? MatchManager.Instance.GetDeterministicSpawnForPeer(peerId, team)
                : (team == TeamRole.Kid ? new Vector3(-2.5f, 0.56f, 22.1f) : new Vector3(-2.65f, 9.17f, -14.0f));

            LobbyPlayerInfo lobbyInfo = FlowMode == SessionFlowMode.LobbyMatch ? GetLobbyPlayer(peerId) : null;
            int resolvedVariant = lobbyInfo != null
                ? (team == TeamRole.Kid ? lobbyInfo.ResolvedKidVariant : lobbyInfo.ResolvedGuardVariant)
                : -1;
            string displayName = lobbyInfo?.DisplayName ?? "";

            player.Position = spawnPos;
            player.NetPosition = spawnPos;
            player.AssignedSpawnPosition = spawnPos;

            var melee = player.GetNodeOrNull<Gameplay.Combat.MeleeCombat>("MeleeCombat");
            if (melee != null) melee.SuppressSpawnBroadcast = true;
            playersContainer.AddChild(player, true);
            player.GlobalPosition = spawnPos;

            if (lobbyInfo != null)
            {
                player.ApplyTeamAndProfile(team, resolvedVariant, displayName, teleportToSpawn: false);
                if (IsOnline && Multiplayer.IsServer())
                {
                    player.Rpc(nameof(PlayerCharacter.RpcApplyTeamAndProfile), (int)team, resolvedVariant, displayName);
                }
            }
            else
            {
                player.ApplyTeam(team, teleportToSpawn: false);
            }

            player.BroadcastRespawn(spawnPos);
            player.IsLocked = MatchManager.Instance != null && MatchManager.IsInputFrozen;

            if (melee != null) melee.SuppressSpawnBroadcast = false;

            if (FlowMode == SessionFlowMode.LobbyMatch)
            {
                MatchManager.Instance?.OnLobbyPlayerSpawned(peerId);
            }
        }
    }
}
