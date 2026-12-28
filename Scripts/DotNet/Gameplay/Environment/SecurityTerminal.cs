using Godot;
using Gameplay.Characters;
using Gameplay.Teams;

namespace Gameplay.Environment
{
    public partial class SecurityTerminal : Node3D
    {
        [Export] public SecurityCamera TargetCamera;
        [Export] public HackableDoor LinkedDoor;

        private Area3D _area;
        private Label3D _label;
        private PlayerCharacter _interactingPlayer;
        private bool _isViewingCamera = false;
        private Camera3D _playerCamera;

        private CanvasLayer _overlayLayer;
        private Label _recLabel;
        private Label _statusLabel;
        private Label _alertLabel;
        private float _feedElapsed = 0f;

        public override void _Ready()
        {
            _area = GetNodeOrNull<Area3D>("Area3D");
            _label = GetNodeOrNull<Label3D>("Label3D");

            if (_area != null)
            {
                _area.BodyEntered += OnBodyEntered;
                _area.BodyExited += OnBodyExited;
            }

            BuildCameraFeedOverlay();
        }

        private HackableDoor GetControlledDoor()
        {
            return LinkedDoor ?? TargetCamera?.LinkedDoor;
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

            var controlsLabel = new Label
            {
                Text = "[A]/[D] Pan   |   [LMB] or [Q] Close / Open Door   |   [E] or [Esc] Exit",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = new Color(0.85f, 1f, 0.88f, 0.9f)
            };
            controlsLabel.AddThemeFontSizeOverride("font_size", 17);
            bottomVBox.AddChild(controlsLabel);
        }

        private void OnBodyEntered(Node3D body)
        {
            if (body is PlayerCharacter player && player.IsMultiplayerAuthority())
            {
                _interactingPlayer = player;
                UpdateTerminalLabel();
            }
        }

        private void OnBodyExited(Node3D body)
        {
            if (body is PlayerCharacter player && player == _interactingPlayer)
            {
                if (_isViewingCamera) ExitFeed();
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
            if (_isViewingCamera && @event is InputEventKey keyEvent && keyEvent.Pressed && keyEvent.Keycode == Key.Escape)
            {
                ExitFeed();
                GetViewport().SetInputAsHandled();
            }
        }

        public override void _Process(double delta)
        {
            if (_isViewingCamera)
            {
                if (_interactingPlayer == null || !IsInstanceValid(_interactingPlayer) || !_interactingPlayer.IsMultiplayerAuthority() || _interactingPlayer.Team != TeamRole.Guard || _interactingPlayer.IsDead)
                {
                    ExitFeed();
                    return;
                }

                _feedElapsed += (float)delta;
                UpdateOverlayHud();

                if (Input.IsActionJustPressed("interact"))
                {
                    ExitFeed();
                    return;
                }

                if (Input.IsActionJustPressed("attack") || Input.IsActionJustPressed("toggle_door"))
                {
                    GetControlledDoor()?.RequestToggle();
                }

                return;
            }

            if (_interactingPlayer != null && IsInstanceValid(_interactingPlayer) && _interactingPlayer.IsMultiplayerAuthority())
            {
                UpdateTerminalLabel();

                if (_interactingPlayer.Team != TeamRole.Guard)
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
                _label.Text = "[ Security Terminal ]\nGUARDS ONLY\n(Press [Esc] to switch team)";
                _label.Modulate = new Color(1f, 0.3f, 0.25f);
                return;
            }

            HackableDoor door = GetControlledDoor();
            string doorText = door != null ? door.GetStatusSummary() : "NO DOOR LINKED";
            _label.Text = $"[ Security Terminal ]\nDoor: {doorText}\n[E] View Camera  |  [Q] Close/Open Door";
            _label.Modulate = new Color(1f, 1f, 0.25f);
        }

        private void UpdateOverlayHud()
        {
            string camName = TargetCamera != null ? TargetCamera.CameraName : "CAM-01";
            bool recBlink = Mathf.Sin(Time.GetTicksMsec() * 0.006f) > 0f;

            if (_recLabel != null)
            {
                _recLabel.Text = $"{(recBlink ? "●" : "○")} REC  {camName}  //  SECURITY FEED";
            }

            if (_statusLabel != null)
            {
                int totalSec = Mathf.FloorToInt(_feedElapsed);
                int mins = totalSec / 60;
                int secs = totalSec % 60;
                HackableDoor door = GetControlledDoor();
                string doorStatus = door != null ? door.GetStatusSummary() : "N/A";
                _statusLabel.Text = $"{mins:00}:{secs:00}  |  DOOR: {doorStatus}";
            }

            if (_alertLabel != null)
            {
                _alertLabel.Text = (TargetCamera != null && TargetCamera.IsAlerted)
                    ? "! INTRUDER DETECTED !"
                    : "";
            }
        }

        private void ViewFeed()
        {
            if (TargetCamera == null || _interactingPlayer == null || _interactingPlayer.Team != TeamRole.Guard) return;
            var subCam = TargetCamera.GetSubCamera();
            if (subCam == null) return;

            _playerCamera = _interactingPlayer.GetNodeOrNull<Camera3D>("CameraPivot/Camera3D");
            if (_playerCamera == null) return;

            _isViewingCamera = true;
            _feedElapsed = 0f;
            subCam.Current = true;
            TargetCamera.IsManuallyControlled = true;

            _interactingPlayer.IsLocked = true;
            _interactingPlayer.SetHudVisible(false);

            if (_overlayLayer != null) _overlayLayer.Visible = true;
            UpdateOverlayHud();

            if (_label != null)
            {
                _label.Text = "[ Viewing Feed ]";
                _label.Modulate = new Color(1f, 0.3f, 0.3f);
            }
        }

        private void ExitFeed()
        {
            _isViewingCamera = false;

            if (TargetCamera != null)
            {
                TargetCamera.IsManuallyControlled = false;
            }

            if (_overlayLayer != null) _overlayLayer.Visible = false;

            if (_playerCamera != null && IsInstanceValid(_playerCamera))
            {
                _playerCamera.Current = true;
            }

            if (_interactingPlayer != null && IsInstanceValid(_interactingPlayer))
            {
                _interactingPlayer.IsLocked = false;
                _interactingPlayer.SetHudVisible(true);
            }

            Input.MouseMode = Input.MouseModeEnum.Captured;
            UpdateTerminalLabel();
        }
    }
}
