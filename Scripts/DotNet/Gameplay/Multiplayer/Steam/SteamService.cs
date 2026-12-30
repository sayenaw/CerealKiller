using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Steamworks;
using Steamworks.Data;

namespace Gameplay.Multiplayer.Steam
{
    public sealed class SteamLobbyInfo
    {
        public ulong LobbyId { get; init; }
        public string HostName { get; init; } = "Unknown";
        public string MapPath { get; init; } = "res://Scenes/MainFactoryLevel.tscn";
        public int MemberCount { get; init; }
        public int MaxMembers { get; init; } = 4;
        public bool IncludeDummies { get; init; } = true;

        public string MapDisplayName => "Main Factory";
    }

    public sealed class SteamFriendEntry
    {
        public ulong SteamId { get; init; }
        public string Name { get; init; } = "Friend";
        public bool IsPlayingThisGame { get; init; }
        public bool IsOnline { get; init; }
        public string StatusText { get; init; } = "Offline";
        public int SortRank { get; init; }
    }

    public sealed class SteamService
    {
        public const uint DefaultAppId = 480;
        public const string LobbyGameTag = "CerealKiller_v1";

        public bool IsAvailable { get; private set; }
        public bool IsInitialized { get; private set; }
        public bool IsOverlayEnabled => IsAvailable && SteamClient.IsValid && SteamUtils.IsOverlayEnabled;
        public string StatusMessage { get; private set; } = "Steam not initialized.";
        public uint ActiveAppId { get; private set; } = DefaultAppId;
        public Lobby? CurrentLobby { get; private set; }
        public ulong CurrentLobbyId => CurrentLobby?.Id.Value ?? 0UL;
        public ulong PendingJoinLobbyId { get; private set; }

        public event Action<ulong> LobbyInviteAccepted;
        public event Action<string> StatusChanged;

        private bool _hooksAttached;

        public string LocalPlayerName => IsAvailable && SteamClient.IsValid ? SteamClient.Name : "Player";
        public SteamId LocalSteamId => IsAvailable && SteamClient.IsValid ? SteamClient.SteamId : default;

        public void Initialize()
        {
            if (IsInitialized) return;
            IsInitialized = true;

            if (ShouldSkipSteam())
            {
                IsAvailable = false;
                SetStatus("Steam skipped (headless/autotest mode).");
                return;
            }

            ActiveAppId = ReadConfiguredAppId();

            try
            {
                SteamClient.Init(ActiveAppId, asyncCallbacks: false);
                if (!SteamClient.IsValid)
                {
                    IsAvailable = false;
                    SetStatus("Steam client is not running. Start Steam to play online.");
                    return;
                }

                IsAvailable = true;
                try
                {
                    SteamNetworkingUtils.InitRelayNetworkAccess();
                }
                catch (Exception relayEx)
                {
                    GD.PushWarning($"[SteamService] InitRelayNetworkAccess warning: {relayEx.Message}");
                }

                AttachHooks();
                PendingJoinLobbyId = ParseConnectLobbyArg();

                SetStatus($"Steam ready as {SteamClient.Name} (AppID {ActiveAppId}).");
            }
            catch (Exception ex)
            {
                IsAvailable = false;
                SetStatus("Steam offline — open Steam desktop app for online play.");
                GD.PushWarning($"[SteamService] SteamClient.Init failed: {ex.Message}");
            }
        }

        public void RunCallbacks()
        {
            if (!IsAvailable) return;
            try
            {
                if (SteamClient.IsValid)
                {
                    SteamClient.RunCallbacks();
                }
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[SteamService] RunCallbacks error: {ex.Message}");
            }
        }

        public ulong ConsumePendingJoinLobbyId()
        {
            ulong id = PendingJoinLobbyId;
            PendingJoinLobbyId = 0;
            return id;
        }

        public void Shutdown()
        {
            LeaveLobby();
            DetachHooks();

            if (IsAvailable)
            {
                try
                {
                    if (SteamClient.IsValid) SteamClient.Shutdown();
                }
                catch (Exception ex)
                {
                    GD.PushWarning($"[SteamService] Shutdown warning: {ex.Message}");
                }
                IsAvailable = false;
            }
        }

        public async Task<Lobby?> CreateLobbyAsync(int maxMembers, string mapPath, bool includeDummies)
        {
            if (!EnsureAvailable()) return null;

            LeaveLobby();

            try
            {
                SetStatus("Creating Steam lobby...");
                Lobby? created = await SteamMatchmaking.CreateLobbyAsync(Math.Clamp(maxMembers, 2, 8));
                if (!created.HasValue)
                {
                    SetStatus("Failed to create Steam lobby.");
                    return null;
                }

                Lobby lobby = created.Value;
                lobby.SetPublic();
                lobby.SetJoinable(true);
                lobby.SetData("game", LobbyGameTag);
                lobby.SetData("host_name", SteamClient.Name);
                lobby.SetData("host_steam_id", SteamClient.SteamId.Value.ToString());
                lobby.SetData("map", string.IsNullOrEmpty(mapPath) ? "res://Scenes/MainFactoryLevel.tscn" : mapPath);
                lobby.SetData("dummies", includeDummies ? "1" : "0");

                CurrentLobby = lobby;
                SetStatus($"Steam lobby created (ID: {lobby.Id.Value}). Invite friends!");
                return lobby;
            }
            catch (Exception ex)
            {
                SetStatus($"Steam lobby creation error: {ex.Message}");
                return null;
            }
        }

        public async Task<List<SteamLobbyInfo>> RefreshLobbiesAsync()
        {
            var results = new List<SteamLobbyInfo>();
            if (!EnsureAvailable()) return results;

            try
            {
                SetStatus("Searching Steam lobbies...");
                Lobby[] lobbies = await SteamMatchmaking.LobbyList
                    .WithKeyValue("game", LobbyGameTag)
                    .FilterDistanceWorldwide()
                    .WithMaxResults(25)
                    .RequestAsync();

                if (lobbies != null)
                {
                    foreach (Lobby lobby in lobbies)
                    {
                        if (lobby.Id.Value == 0) continue;
                        string map = lobby.GetData("map");
                        if (string.IsNullOrEmpty(map)) map = "res://Scenes/MainFactoryLevel.tscn";
                        string hostName = lobby.GetData("host_name");
                        if (string.IsNullOrEmpty(hostName)) hostName = lobby.Owner.Name;
                        if (string.IsNullOrEmpty(hostName)) hostName = "Host";

                        results.Add(new SteamLobbyInfo
                        {
                            LobbyId = lobby.Id.Value,
                            HostName = hostName,
                            MapPath = map,
                            MemberCount = lobby.MemberCount,
                            MaxMembers = lobby.MaxMembers > 0 ? lobby.MaxMembers : 4,
                            IncludeDummies = lobby.GetData("dummies") != "0"
                        });
                    }
                }

                SetStatus(results.Count == 0
                    ? "No open CerealKiller lobbies found. Host one!"
                    : $"Found {results.Count} Steam {(results.Count == 1 ? "lobby" : "lobbies")}.");
            }
            catch (Exception ex)
            {
                SetStatus($"Could not fetch lobbies: {ex.Message}");
            }

            return results;
        }

        public async Task<Lobby?> JoinLobbyByIdAsync(ulong lobbyId)
        {
            if (!EnsureAvailable()) return null;
            if (lobbyId == 0)
            {
                SetStatus("Invalid Steam Lobby ID.");
                return null;
            }

            LeaveLobby();

            try
            {
                SetStatus($"Joining Steam lobby {lobbyId}...");
                Lobby? joined = await SteamMatchmaking.JoinLobbyAsync((SteamId)lobbyId);
                if (!joined.HasValue || joined.Value.Id.Value == 0)
                {
                    SetStatus($"Could not join lobby {lobbyId}. Check the ID and try again.");
                    return null;
                }

                CurrentLobby = joined.Value;
                string hostName = joined.Value.GetData("host_name");
                if (string.IsNullOrEmpty(hostName)) hostName = joined.Value.Owner.Name;
                SetStatus($"Joined {hostName}'s lobby! Connecting over Steam Relay...");
                return joined.Value;
            }
            catch (Exception ex)
            {
                SetStatus($"Join lobby error: {ex.Message}");
                return null;
            }
        }

        public void UpdateLobbyMap(string mapPath)
        {
            if (!CurrentLobby.HasValue || !IsAvailable) return;
            try
            {
                Lobby lobby = CurrentLobby.Value;
                lobby.SetData("map", mapPath);
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[SteamService] UpdateLobbyMap warning: {ex.Message}");
            }
        }

        public void LeaveLobby()
        {
            if (!CurrentLobby.HasValue) return;
            try
            {
                if (IsAvailable && SteamClient.IsValid)
                {
                    CurrentLobby.Value.Leave();
                }
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[SteamService] LeaveLobby warning: {ex.Message}");
            }
            CurrentLobby = null;
        }

        public async Task EnsureRelayReadyAsync(float timeoutSeconds = 3.5f)
        {
            if (!EnsureAvailable()) return;

            try
            {
                SteamNetworkingUtils.InitRelayNetworkAccess();
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[SteamService] InitRelayNetworkAccess warning: {ex.Message}");
                return;
            }

            double deadline = Time.GetTicksMsec() / 1000.0 + Math.Max(0.2f, timeoutSeconds);
            while (Time.GetTicksMsec() / 1000.0 < deadline && IsAvailable && SteamClient.IsValid)
            {
                SteamNetworkingAvailability status = SteamNetworkingUtils.Status;
                if (status == SteamNetworkingAvailability.Current ||
                    status == SteamNetworkingAvailability.Failed ||
                    status == SteamNetworkingAvailability.CannotTry)
                {
                    GD.Print($"[SteamService] SDR relay status: {status}");
                    return;
                }

                try { SteamClient.RunCallbacks(); } catch { }
                await Task.Delay(50);
            }

            GD.Print($"[SteamService] SDR relay warmup finished (status={SteamNetworkingUtils.Status}).");
        }

        public List<SteamFriendEntry> GetSteamFriends()
        {
            var list = new List<SteamFriendEntry>();
            if (!IsAvailable || !SteamClient.IsValid) return list;

            try
            {
                foreach (Friend f in SteamFriends.GetFriends())
                {
                    if (f.Id.Value == 0) continue;

                    bool playingThis = false;
                    string statusText;
                    int rank;

                    bool isOnline = f.IsOnline ||
                        (f.State != FriendState.Offline && f.State != FriendState.Invisible);

                    if (f.IsPlayingThisGame)
                    {
                        playingThis = true;
                        statusText = "Playing CerealKiller";
                        rank = 0;
                    }
                    else if (f.GameInfo.HasValue)
                    {
                        statusText = "In-Game (Other)";
                        rank = 1;
                    }
                    else if (f.State == FriendState.Online || f.State == FriendState.LookingToPlay || f.State == FriendState.LookingToTrade)
                    {
                        statusText = "Online";
                        rank = 2;
                    }
                    else if (f.State == FriendState.Away || f.State == FriendState.Busy || f.State == FriendState.Snooze)
                    {
                        statusText = f.State.ToString();
                        rank = 3;
                    }
                    else
                    {
                        statusText = "Offline";
                        rank = 4;
                    }

                    string display = string.IsNullOrWhiteSpace(f.Name) ? f.Id.Value.ToString() : f.Name;
                    list.Add(new SteamFriendEntry
                    {
                        SteamId = f.Id.Value,
                        Name = display,
                        IsPlayingThisGame = playingThis,
                        IsOnline = isOnline,
                        StatusText = statusText,
                        SortRank = rank
                    });
                }

                list.Sort((a, b) =>
                {
                    int cmp = a.SortRank.CompareTo(b.SortRank);
                    if (cmp != 0) return cmp;
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[SteamService] GetSteamFriends error: {ex.Message}");
            }

            return list;
        }

        public bool InviteFriendToCurrentLobby(ulong friendSteamId, string friendName = "")
        {
            if (!EnsureAvailable() || !CurrentLobby.HasValue)
            {
                SetStatus("Host a Steam lobby first to invite friends.");
                return false;
            }

            if (friendSteamId == 0) return false;

            try
            {
                bool ok = CurrentLobby.Value.InviteFriend((SteamId)friendSteamId);
                string who = string.IsNullOrWhiteSpace(friendName) ? friendSteamId.ToString() : friendName;
                SetStatus(ok
                    ? $"Sent Steam invite to {who}!"
                    : $"Could not invite {who} — share Lobby ID {CurrentLobby.Value.Id.Value}.");
                return ok;
            }
            catch (Exception ex)
            {
                SetStatus($"Invite error: {ex.Message}");
                return false;
            }
        }

        public bool OpenInviteOverlay()
        {
            if (!EnsureAvailable() || !CurrentLobby.HasValue)
            {
                SetStatus("Host a Steam lobby first to invite friends.");
                return false;
            }

            if (!IsOverlayEnabled)
            {
                SetStatus("Steam Overlay is disabled (not launched from Steam) — use the built-in friend list!");
                return false;
            }

            try
            {
                SteamFriends.OpenGameInviteOverlay(CurrentLobby.Value.Id);
                return true;
            }
            catch (Exception ex)
            {
                SetStatus($"Could not open Steam invite overlay: {ex.Message}");
                return false;
            }
        }

        private bool EnsureAvailable()
        {
            if (IsAvailable && SteamClient.IsValid) return true;
            SetStatus("Steam is not running! Open Steam and restart the game.");
            return false;
        }

        private void AttachHooks()
        {
            if (_hooksAttached) return;
            _hooksAttached = true;
            SteamFriends.OnGameLobbyJoinRequested += OnGameLobbyJoinRequested;
        }

        private void DetachHooks()
        {
            if (!_hooksAttached) return;
            _hooksAttached = false;
            SteamFriends.OnGameLobbyJoinRequested -= OnGameLobbyJoinRequested;
        }

        private void OnGameLobbyJoinRequested(Lobby lobby, SteamId friendId)
        {
            if (lobby.Id.Value == 0) return;
            GD.Print($"[SteamService] Invite accepted for lobby {lobby.Id.Value} from {friendId}");
            LobbyInviteAccepted?.Invoke(lobby.Id.Value);
        }

        private void SetStatus(string msg)
        {
            StatusMessage = msg;
            GD.Print($"[SteamService] {msg}");
            StatusChanged?.Invoke(msg);
        }

        private static bool ShouldSkipSteam()
        {
            if (string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var args = new List<string>(OS.GetCmdlineUserArgs());
            args.AddRange(OS.GetCmdlineArgs());
            foreach (string raw in args)
            {
                if (raw.StartsWith("--autotest-", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(raw, "--no-steam", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static uint ReadConfiguredAppId()
        {
            try
            {
                string[] candidates =
                {
                    Path.Combine(AppContext.BaseDirectory, "steam_appid.txt"),
                    ProjectSettings.GlobalizePath("res://steam_appid.txt")
                };

                foreach (string path in candidates)
                {
                    if (!File.Exists(path)) continue;
                    string text = File.ReadAllText(path).Trim();
                    if (uint.TryParse(text, out uint parsed) && parsed > 0)
                    {
                        return parsed;
                    }
                }
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[SteamService] Could not read steam_appid.txt: {ex.Message}");
            }

            return DefaultAppId;
        }

        private static ulong ParseConnectLobbyArg()
        {
            var args = new List<string>(OS.GetCmdlineArgs());
            args.AddRange(OS.GetCmdlineUserArgs());

            for (int i = 0; i < args.Count; i++)
            {
                string a = args[i];
                if (string.Equals(a, "+connect_lobby", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Count)
                {
                    if (ulong.TryParse(args[i + 1].Trim(), out ulong id)) return id;
                }
                else if (a.StartsWith("+connect_lobby=", StringComparison.OrdinalIgnoreCase))
                {
                    if (ulong.TryParse(a.Substring(15).Trim(), out ulong id)) return id;
                }
            }

            return 0;
        }
    }
}
