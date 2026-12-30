using Godot;
using System;
using System.Collections.Generic;
using Gameplay.Characters;
using Gameplay.Match;
using Gameplay.Teams;
using Gameplay.UI;

namespace Gameplay.Environment
{
    public partial class SecurityTerminal : Node3D
    {
        public static bool IsAnyLocalFeedActive { get; private set; } = false;
        public static bool IsAnyDeadGuardMonitorActive { get; private set; } = false;

        private static readonly List<SecurityTerminal> _activeTerminals = new();

        [Export] public SecurityCamera TargetCamera;
        [Export] public Godot.Collections.Array<SecurityCamera> ExtraCameras = new();
        [Export] public HackableDoor LinkedDoor;

        private Area3D _area;
        private Label3D _label;
        private PlayerCharacter _interactingPlayer;
        private bool _isViewingCamera = false;
        private bool _isDeadGuardMode = false;
        private float _deadGuardFallbackRemaining = 0f;
        private int _activeCamIndex = 0;
        private Camera3D _playerCamera;

        private CanvasLayer _overlayLayer;
        private SecurityMapWidget _mapWidget;
        private PanelContainer _deadGuardBanner;
        private Label _deadGuardBannerLabel;
        private Label _recLabel;
        private Label _statusLabel;
        private Label _alertLabel;
        private Label _controlsLabel;
        private float _feedElapsed = 0f;
        private AudioStreamPlayer _terminalAudio;
        private AudioStream _terminalEnterClip;
        private AudioStream _terminalExitClip;

        public static bool TryEnterDeadGuardMonitor(PlayerCharacter deadGuard, float respawnDuration)
        {
            if (deadGuard == null || !IsInstanceValid(deadGuard) || !deadGuard.IsInsideTree()) return false;
            var group = deadGuard.GetTree().GetNodesInGroup("SecurityTerminals");
            for (int i = 0; i < group.Count; i++)
            {
                if (group[i] is SecurityTerminal term && IsInstanceValid(term) && term.GetAllCameras().Count > 0)
                {
                    return term.EnterDeadGuardMonitor(deadGuard, respawnDuration);
                }
            }
            return false;
        }

        public static void ExitAllLocalFeeds(bool restorePlayerControl)
        {
            for (int i = _activeTerminals.Count - 1; i >= 0; i--)
            {
                var term = _activeTerminals[i];
                if (term != null && IsInstanceValid(term) && term._isViewingCamera)
                {
                    term.ExitFeed(restorePlayerControl);
                }
            }
            RefreshStaticFlags();
        }

        private static void RefreshStaticFlags()
        {
            bool any = false;
            bool anyDead = false;
            for (int i = _activeTerminals.Count - 1; i >= 0; i--)
            {
                var t = _activeTerminals[i];
                if (t == null || !IsInstanceValid(t))
                {
                    _activeTerminals.RemoveAt(i);
                    continue;
                }
                if (t._isViewingCamera)
                {
                    any = true;
                    if (t._isDeadGuardMode) anyDead = true;
                }
            }
            IsAnyLocalFeedActive = any;
            IsAnyDeadGuardMonitorActive = anyDead;
        }

        public override void _Ready()
        {
            AddToGroup("SecurityTerminals");
            if (!_activeTerminals.Contains(this)) _activeTerminals.Add(this);

            _area = GetNodeOrNull<Area3D>("Area3D");
            _label = GetNodeOrNull<Label3D>("Label3D");

            if (_area != null)
            {
                _area.BodyEntered += OnBodyEntered;
                _area.BodyExited += OnBodyExited;
            }

            SetupTerminalAudio();
            BuildCameraFeedOverlay();
        }

        public override void _ExitTree()
        {
            if (_isViewingCamera) ExitFeed(restorePlayerControl: false);
            _activeTerminals.Remove(this);
            RefreshStaticFlags();
        }

        private void SetupTerminalAudio()
        {
            _terminalEnterClip = LoadAudio("res://Assets/Audio/SFX/terminal_enter");
            _terminalExitClip = LoadAudio("res://Assets/Audio/SFX/terminal_exit");
            _terminalAudio = new AudioStreamPlayer
            {
                Name = "TerminalAudio",
                Bus = "SFX",
                VolumeDb = -6f
            };
            AddChild(_terminalAudio);
        }

        private static AudioStream LoadAudio(string basePath)
        {
            foreach (string ext in new[] { ".ogg", ".wav", ".mp3" })
            {
                string path = basePath + ext;
                if (ResourceLoader.Exists(path)) return ResourceLoader.Load<AudioStream>(path);
            }
            return null;
        }

        private void PlayTerminalSfx(bool entering)
        {
            if (_terminalAudio == null || string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase)) return;
            AudioStream clip = entering ? _terminalEnterClip : _terminalExitClip;
            if (clip == null) return;
            _terminalAudio.Stream = clip;
            _terminalAudio.Play();
        }

        private List<SecurityCamera> GetAllCameras()
        {
            var list = new List<SecurityCamera>();
            if (TargetCamera != null && IsInstanceValid(TargetCamera)) list.Add(TargetCamera);
            if (ExtraCameras != null)
            {
                for (int i = 0; i < ExtraCameras.Count; i++)
                {
                    var c = ExtraCameras[i];
                    if (c != null && IsInstanceValid(c) && !list.Contains(c)) list.Add(c);
                }
            }

            // Auto-discover ALL cameras in the scene (including duplicated/copied ones!)
            if (IsInsideTree())
            {
                var found = new List<SecurityCamera>();
                var group = GetTree().GetNodesInGroup("SecurityCameras");
                for (int i = 0; i < group.Count; i++)
                {
                    if (group[i] is SecurityCamera sc && IsInstanceValid(sc) && !list.Contains(sc))
                    {
                        found.Add(sc);
                    }
                }
                found.Sort((a, b) => string.CompareOrdinal(a.Name.ToString(), b.Name.ToString()));
                list.AddRange(found);
            }
            return list;
        }

        private SecurityCamera GetActiveCamera()
        {
            var cams = GetAllCameras();
            if (cams.Count == 0) return null;
            if (_activeCamIndex < 0 || _activeCamIndex >= cams.Count) _activeCamIndex = 0;
            return cams[_activeCamIndex];
        }

        private HackableDoor GetControlledDoor()
        {
            // Cameras ONLY control a door that is physically visible in that camera's unobstructed feed
            return GetActiveCamera()?.GetVisibleDoor();
        }

        private void BuildCameraFeedOverlay()
        {
            _overlayLayer = new CanvasLayer
            {
                Name = "CameraFeedOverlay",
                Layer = 10,
                Visible = false
            };
            AddChild(_overlayLayer);

            var crtRect = new ColorRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            crtRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);

            var crtShader = ResourceLoader.Load<Shader>("res://Scripts/Shaders/SecurityCameraCRT.gdshader");
            if (crtShader != null)
            {
                crtRect.Material = new ShaderMaterial { Shader = crtShader };
            }
            _overlayLayer.AddChild(crtRect);

            // Top-left Dead Guard Overwatch Banner (keeps clear of top-right Retro Security Map!)
            var topLeft = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            topLeft.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
            topLeft.OffsetLeft = 42;
            topLeft.OffsetTop = 22;
            _overlayLayer.AddChild(topLeft);

            _deadGuardBanner = new PanelContainer
            {
                Visible = false,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _deadGuardBanner.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.025f, 0.088f, 0.052f, 0.94f),
                BorderColor = new Color(1.0f, 0.72f, 0.22f, 0.96f),
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                CornerRadiusBottomLeft = 6,
                CornerRadiusBottomRight = 6,
                CornerRadiusTopLeft = 6,
                CornerRadiusTopRight = 6,
                ContentMarginLeft = 18,
                ContentMarginRight = 18,
                ContentMarginTop = 8,
                ContentMarginBottom = 8
            });
            topLeft.AddChild(_deadGuardBanner);

            _deadGuardBannerLabel = new Label
            {
                Text = "[ GUARD DOWN — OVERWATCH ]   RESPAWNING IN 30s",
                HorizontalAlignment = HorizontalAlignment.Left,
                Modulate = new Color(1.0f, 0.84f, 0.30f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _deadGuardBannerLabel.AddThemeFontSizeOverride("font_size", 19);
            _deadGuardBanner.AddChild(_deadGuardBannerLabel);

            var bottomMargin = new MarginContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                GrowVertical = Control.GrowDirection.Begin
            };
            bottomMargin.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
            bottomMargin.AddThemeConstantOverride("margin_left", 36);
            bottomMargin.AddThemeConstantOverride("margin_right", 36);
            bottomMargin.AddThemeConstantOverride("margin_top", 12);
            bottomMargin.AddThemeConstantOverride("margin_bottom", 24);
            _overlayLayer.AddChild(bottomMargin);

            var bottomVBox = new VBoxContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            bottomVBox.AddThemeConstantOverride("separation", 8);
            bottomMargin.AddChild(bottomVBox);

            var topRow = new HBoxContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            bottomVBox.AddChild(topRow);

            _recLabel = new Label
            {
                Text = "● REC  CAM-01  //  SECURITY FEED",
                HorizontalAlignment = HorizontalAlignment.Left,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                Modulate = new Color(1f, 0.25f, 0.25f)
            };
            _recLabel.AddThemeFontSizeOverride("font_size", 20);
            topRow.AddChild(_recLabel);

            _alertLabel = new Label
            {
                Text = "",
                HorizontalAlignment = HorizontalAlignment.Center,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                Modulate = new Color(1f, 0.2f, 0.2f)
            };
            _alertLabel.AddThemeFontSizeOverride("font_size", 22);
            topRow.AddChild(_alertLabel);

            _statusLabel = new Label
            {
                Text = "00:00  |  DOOR: OPEN",
                HorizontalAlignment = HorizontalAlignment.Right,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                Modulate = new Color(0.85f, 1f, 0.88f)
            };
            _statusLabel.AddThemeFontSizeOverride("font_size", 20);
            topRow.AddChild(_statusLabel);

            _controlsLabel = new Label
            {
                Text = "[Click Map] Cam/Door  |  [Tab]/[1-9] Cam  |  [A]/[D] Pan  |  [Q] Door  |  [E]/[Esc] Exit",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = new Color(0.85f, 1f, 0.88f, 0.9f)
            };
            _controlsLabel.AddThemeFontSizeOverride("font_size", 17);
            bottomVBox.AddChild(_controlsLabel);

            _mapWidget = new SecurityMapWidget { Name = "RetroSecurityMap" };
            _mapWidget.OnCameraSelected += SwitchCameraToIndex;
            _mapWidget.OnDoorClicked += (door) => door?.RequestToggle();
            _overlayLayer.AddChild(_mapWidget);
        }

        private void OnBodyEntered(Node3D body)
        {
            if (_isDeadGuardMode) return;
            if (body is PlayerCharacter player && player.IsMultiplayerAuthority())
            {
                _interactingPlayer = player;
                UpdateTerminalLabel();
            }
        }

        private void OnBodyExited(Node3D body)
        {
            if (_isDeadGuardMode) return;
            if (body is PlayerCharacter player && player == _interactingPlayer)
            {
                if (_isViewingCamera) ExitFeed(restorePlayerControl: true);
                _interactingPlayer = null;
                if (_label != null)
                {
                    _label.Text = "[ Security Terminal ]";
                    _label.Modulate = new Color(0.2f, 0.8f, 1f);
                }
            }
        }

        public override void _Input(InputEvent @event)
        {
            if (!_isViewingCamera || @event is not InputEventKey keyEvent || !keyEvent.Pressed || keyEvent.Echo) return;
            if (PauseMenu.IsOpen) return;

            if (keyEvent.Keycode == Key.Escape)
            {
                // In Dead Guard remote mode, let Esc fall through to PauseMenu cleanly!
                if (!_isDeadGuardMode)
                {
                    ExitFeed(restorePlayerControl: true);
                    GetViewport().SetInputAsHandled();
                }
            }
            else if (keyEvent.Keycode == Key.Tab)
            {
                SwitchCameraByDelta(1);
                GetViewport().SetInputAsHandled();
            }
            else if (keyEvent.Keycode >= Key.Key1 && keyEvent.Keycode <= Key.Key9)
            {
                int idx = (int)(keyEvent.Keycode - Key.Key1);
                SwitchCameraToIndex(idx);
                GetViewport().SetInputAsHandled();
            }
        }

        private void SwitchCameraByDelta(int delta)
        {
            var cams = GetAllCameras();
            if (cams.Count <= 1) return;
            SwitchCameraToIndex((_activeCamIndex + delta + cams.Count) % cams.Count);
        }

        private void SwitchCameraToIndex(int index)
        {
            var cams = GetAllCameras();
            if (cams.Count == 0 || index < 0 || index >= cams.Count) return;

            var oldCam = GetActiveCamera();
            if (oldCam != null) oldCam.SetLocalViewerActive(false);

            _activeCamIndex = index;
            var newCam = cams[_activeCamIndex];
            var subCam = newCam.GetSubCamera();
            if (subCam != null)
            {
                subCam.Current = true;
                newCam.SetLocalViewerActive(true);
            }
            UpdateOverlayHud();
        }

        public override void _Process(double delta)
        {
            if (_isViewingCamera)
            {
                if (MatchManager.IsInputFrozen)
                {
                    ExitFeed(restorePlayerControl: false);
                    return;
                }

                if (_isDeadGuardMode)
                {
                    if (_interactingPlayer == null || !IsInstanceValid(_interactingPlayer) || !_interactingPlayer.IsMultiplayerAuthority() || !_interactingPlayer.IsDead)
                    {
                        ExitFeed(restorePlayerControl: true);
                        return;
                    }
                    _deadGuardFallbackRemaining = Mathf.Max(0f, _deadGuardFallbackRemaining - (float)delta);
                }
                else
                {
                    if (_interactingPlayer == null || !IsInstanceValid(_interactingPlayer) || !_interactingPlayer.IsMultiplayerAuthority() || _interactingPlayer.Team != TeamRole.Guard || _interactingPlayer.IsDead)
                    {
                        ExitFeed(restorePlayerControl: true);
                        return;
                    }
                }

                _feedElapsed += (float)delta;
                _mapWidget?.UpdateLiveState(GetAllCameras(), _activeCamIndex, GetControlledDoor());
                UpdateOverlayHud();

                if (PauseMenu.IsOpen) return;

                if (!_isDeadGuardMode && Input.IsActionJustPressed("interact"))
                {
                    ExitFeed(restorePlayerControl: true);
                    return;
                }

                if (Input.IsActionJustPressed("toggle_door"))
                {
                    GetControlledDoor()?.RequestToggle();
                }
                else if (Input.IsActionJustPressed("attack"))
                {
                    Vector2 mp = GetViewport().GetMousePosition();
                    bool overMap = _mapWidget != null && _mapWidget.Visible && _mapWidget.GetGlobalRect().HasPoint(mp);
                    if (!overMap)
                    {
                        GetControlledDoor()?.RequestToggle();
                    }
                }

                return;
            }

            if (_interactingPlayer != null && IsInstanceValid(_interactingPlayer) && _interactingPlayer.IsMultiplayerAuthority())
            {
                UpdateTerminalLabel();

                if (_interactingPlayer.Team != TeamRole.Guard || _interactingPlayer.IsDead || MatchManager.IsInputFrozen)
                {
                    return;
                }

                if (Input.IsActionJustPressed("interact"))
                {
                    ViewFeed();
                }
                else if (Input.IsActionJustPressed("toggle_door"))
                {
                    GetControlledDoor()?.RequestToggle();
                }
            }
        }

        private void UpdateTerminalLabel()
        {
            if (_label == null) return;

            if (_interactingPlayer != null && _interactingPlayer.Team != TeamRole.Guard)
            {
                _label.Text = "[ Security Terminal ]\nGUARDS ONLY\n(Press [Esc] to pause)";
                _label.Modulate = new Color(1f, 0.3f, 0.25f);
                return;
            }

            var cams = GetAllCameras();
            HackableDoor door = GetControlledDoor();
            string camLine = $"Cameras Online: {cams.Count}";
            string actions = door != null
                ? $"Door: {door.GetStatusSummary()}\n[E] View Cameras  |  [Q] Close/Open Door"
                : "[E] View Cameras";
            _label.Text = $"[ Security Terminal ]\n{camLine}\n{actions}";
            _label.Modulate = new Color(1f, 1f, 0.25f);
        }

        private void UpdateOverlayHud()
        {
            var cams = GetAllCameras();
            var activeCam = GetActiveCamera();
            string camName = activeCam != null ? activeCam.CameraName : "CAM-01";
            string camCountTag = cams.Count > 1 ? $" ({_activeCamIndex + 1}/{cams.Count})" : "";
            bool recBlink = Mathf.Sin(Time.GetTicksMsec() * 0.006f) > 0f;

            if (_recLabel != null)
            {
                _recLabel.Text = $"{(recBlink ? "●" : "○")} REC  {camName}{camCountTag}  //  SECURITY FEED";
            }

            if (_deadGuardBanner != null)
            {
                _deadGuardBanner.Visible = _isDeadGuardMode;
                if (_isDeadGuardMode && _deadGuardBannerLabel != null)
                {
                    float rem = MatchManager.Instance != null && MatchManager.Instance.LocalRespawnRemaining > 0.01f
                        ? MatchManager.Instance.LocalRespawnRemaining
                        : _deadGuardFallbackRemaining;
                    int sec = Mathf.Max(0, Mathf.CeilToInt(rem));
                    _deadGuardBannerLabel.Text = $"[ GUARD DOWN — OVERWATCH ]   RESPAWNING IN {sec:00}s";
                }
            }

            HackableDoor door = GetControlledDoor();
            if (_statusLabel != null)
            {
                int totalSec = Mathf.FloorToInt(_feedElapsed);
                int mins = totalSec / 60;
                int secs = totalSec % 60;
                string doorStatus = door != null ? door.GetStatusSummary() : "NONE IN VIEW";
                _statusLabel.Text = $"{mins:00}:{secs:00}  |  DOOR: {doorStatus}";
            }

            if (_alertLabel != null)
            {
                _alertLabel.Text = (activeCam != null && activeCam.IsAlerted)
                    ? "! INTRUDER DETECTED !"
                    : "";
            }

            if (_controlsLabel != null)
            {
                bool hasDoor = door != null;
                string exitPart = _isDeadGuardMode ? "[Esc] Pause" : "[E]/[Esc] Exit";
                if (cams.Count > 1)
                {
                    _controlsLabel.Text = hasDoor
                        ? $"[Click Map] Cam/Door  |  [Tab]/[1-9] Cam  |  [A]/[D] or RMB Drag Pan  |  [Q] Door  |  {exitPart}"
                        : $"[Click Map] Cam/Door  |  [Tab]/[1-9] Cam  |  [A]/[D] or RMB Drag Pan  |  {exitPart}";
                }
                else
                {
                    _controlsLabel.Text = hasDoor
                        ? $"[Click Map] Cam/Door  |  [A]/[D] or RMB Drag Pan  |  [Q] Door  |  {exitPart}"
                        : $"[Click Map] Cam/Door  |  [A]/[D] or RMB Drag Pan  |  {exitPart}";
                }
            }
        }

        private bool EnterDeadGuardMonitor(PlayerCharacter deadGuard, float respawnDuration)
        {
            ExitAllLocalFeeds(restorePlayerControl: false);

            var activeCam = GetActiveCamera();
            var subCam = activeCam?.GetSubCamera();
            if (activeCam == null || subCam == null) return false;

            _interactingPlayer = deadGuard;
            _playerCamera = deadGuard.GetNodeOrNull<Camera3D>("CameraPivot/Camera3D");
            _isDeadGuardMode = true;
            _deadGuardFallbackRemaining = Mathf.Max(0f, respawnDuration);
            _isViewingCamera = true;
            _feedElapsed = 0f;
            subCam.Current = true;
            activeCam.SetLocalViewerActive(true);

            deadGuard.IsLocked = true;
            deadGuard.SetHudVisible(false);

            if (_overlayLayer != null) _overlayLayer.Visible = true;
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _mapWidget?.RefreshLayout(GetTree().CurrentScene, this);
            _mapWidget?.UpdateLiveState(GetAllCameras(), _activeCamIndex, GetControlledDoor());
            PlayTerminalSfx(entering: true);
            RefreshStaticFlags();
            UpdateOverlayHud();
            return true;
        }

        private void ViewFeed()
        {
            var activeCam = GetActiveCamera();
            if (activeCam == null || _interactingPlayer == null || _interactingPlayer.Team != TeamRole.Guard) return;
            var subCam = activeCam.GetSubCamera();
            if (subCam == null) return;

            _playerCamera = _interactingPlayer.GetNodeOrNull<Camera3D>("CameraPivot/Camera3D");
            if (_playerCamera == null) return;

            _isDeadGuardMode = false;
            _isViewingCamera = true;
            _feedElapsed = 0f;
            subCam.Current = true;
            activeCam.SetLocalViewerActive(true);

            _interactingPlayer.IsLocked = true;
            _interactingPlayer.SetHudVisible(false);

            if (_overlayLayer != null) _overlayLayer.Visible = true;
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _mapWidget?.RefreshLayout(GetTree().CurrentScene, this);
            _mapWidget?.UpdateLiveState(GetAllCameras(), _activeCamIndex, GetControlledDoor());
            PlayTerminalSfx(entering: true);
            RefreshStaticFlags();
            UpdateOverlayHud();

            if (_label != null)
            {
                _label.Text = "[ Viewing Feed ]";
                _label.Modulate = new Color(1f, 0.3f, 0.3f);
            }
        }

        private void ExitFeed(bool restorePlayerControl)
        {
            bool wasDeadMode = _isDeadGuardMode;
            _isViewingCamera = false;
            _isDeadGuardMode = false;
            _deadGuardFallbackRemaining = 0f;
            if (_deadGuardBanner != null) _deadGuardBanner.Visible = false;
            PlayTerminalSfx(entering: false);

            var cams = GetAllCameras();
            for (int i = 0; i < cams.Count; i++)
            {
                if (cams[i].IsManuallyControlled) cams[i].SetLocalViewerActive(false);
            }

            if (_overlayLayer != null) _overlayLayer.Visible = false;

            if (restorePlayerControl)
            {
                if (_playerCamera != null && IsInstanceValid(_playerCamera))
                {
                    _playerCamera.Current = true;
                }

                if (_interactingPlayer != null && IsInstanceValid(_interactingPlayer))
                {
                    if (!MatchManager.IsInputFrozen && !PauseMenu.IsOpen)
                    {
                        _interactingPlayer.IsLocked = false;
                        Input.MouseMode = Input.MouseModeEnum.Captured;
                    }
                    _interactingPlayer.SetHudVisible(true);
                }
            }

            if (wasDeadMode) _interactingPlayer = null;
            RefreshStaticFlags();
            UpdateTerminalLabel();
        }
    }
}
