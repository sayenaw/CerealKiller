using Godot;
using System;
using Gameplay.Characters;
using Gameplay.Teams;

namespace Gameplay.UI
{
    public partial class LobbyModelStage : PanelContainer
    {
        private SubViewportContainer _viewportContainer;
        private SubViewport _viewport;
        private Node3D _turntable;
        private HumanoidVisualController _kidVisual;
        private HumanoidVisualController _guardVisual;
        private int _currentKidVariant = -2;
        private int _currentGuardVariant = -2;
        private bool _isHeadless = false;
        private bool _dragging = false;
        private float _userYaw = 0f;
        private float _swayTime = 0f;
        private Label _headlessLabel;

        public override void _Ready()
        {
            CustomMinimumSize = new Vector2(460f, 300f);
            MouseFilter = MouseFilterEnum.Stop;

            var cardStyle = new StyleBoxFlat
            {
                BgColor = new Color(0.11f, 0.10f, 0.13f, 1.0f),
                BorderColor = new Color(0.90f, 0.83f, 0.71f),
                BorderWidthLeft = 3,
                BorderWidthRight = 3,
                BorderWidthTop = 3,
                BorderWidthBottom = 3,
                CornerRadiusBottomLeft = 20,
                CornerRadiusBottomRight = 20,
                CornerRadiusTopLeft = 20,
                CornerRadiusTopRight = 20,
                ContentMarginLeft = 4,
                ContentMarginRight = 4,
                ContentMarginTop = 4,
                ContentMarginBottom = 4
            };
            AddThemeStyleboxOverride("panel", cardStyle);

            _isHeadless = string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase);
            if (_isHeadless)
            {
                _headlessLabel = new Label
                {
                    Text = "[3D Preview Stage — Headless]",
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Modulate = new Color(0.85f, 0.85f, 0.90f)
                };
                AddChild(_headlessLabel);
                return;
            }

            BuildStudioViewport();
        }

        private void BuildStudioViewport()
        {
            _viewportContainer = new SubViewportContainer
            {
                Stretch = true,
                MouseFilter = MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill
            };
            AddChild(_viewportContainer);

            _viewport = new SubViewport
            {
                OwnWorld3D = true,
                TransparentBg = false,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
                Msaa3D = Viewport.Msaa.Msaa2X,
                Size = new Vector2I(520, 300)
            };
            _viewportContainer.AddChild(_viewport);

            var studioRoot = new Node3D { Name = "LobbyStudioRoot" };
            _viewport.AddChild(studioRoot);

            var env = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.115f, 0.105f, 0.135f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.92f, 0.88f, 0.84f),
                AmbientLightEnergy = 0.58f
            };
            studioRoot.AddChild(new WorldEnvironment { Environment = env });

            // Key & rim lights so both GLB character textures pop crisply
            var keyLight = new DirectionalLight3D
            {
                LightColor = new Color(1.0f, 0.96f, 0.90f),
                LightEnergy = 1.25f,
                RotationDegrees = new Vector3(-34f, 28f, 0f)
            };
            studioRoot.AddChild(keyLight);

            var rimLight = new DirectionalLight3D
            {
                LightColor = new Color(0.76f, 0.88f, 1.0f),
                LightEnergy = 0.55f,
                RotationDegrees = new Vector3(-20f, -155f, 0f)
            };
            studioRoot.AddChild(rimLight);

            // Studio floor backdrop disc
            var floorMesh = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 4.5f, BottomRadius = 4.5f, Height = 0.06f },
                Position = new Vector3(0f, -0.09f, 0f),
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.16f, 0.145f, 0.18f),
                    Roughness = 0.88f
                }
            };
            studioRoot.AddChild(floorMesh);

            _turntable = new Node3D { Name = "Turntable" };
            studioRoot.AddChild(_turntable);

            // Left pedestal: Kid (warm candy honey glow)
            var kidPedestal = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.58f, BottomRadius = 0.64f, Height = 0.12f },
                Position = new Vector3(-0.82f, -0.06f, 0f),
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.94f, 0.55f, 0.23f),
                    EmissionEnabled = true,
                    Emission = new Color(0.94f, 0.55f, 0.23f),
                    EmissionEnergyMultiplier = 0.18f,
                    Roughness = 0.55f
                }
            };
            _turntable.AddChild(kidPedestal);

            _turntable.AddChild(new OmniLight3D
            {
                Position = new Vector3(-0.82f, 1.6f, 0.9f),
                LightColor = new Color(1.0f, 0.72f, 0.42f),
                LightEnergy = 0.9f,
                OmniRange = 4.0f
            });

            _kidVisual = new HumanoidVisualController
            {
                Name = "KidPreview",
                Position = new Vector3(-0.82f, 0f, 0f),
                RotationDegrees = new Vector3(0f, 180f, 0f),
                ShowcaseIdleFullSpeed = true
            };
            _turntable.AddChild(_kidVisual);

            // Right pedestal: Guard (retro CRT phosphor teal glow)
            var guardPedestal = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.64f, BottomRadius = 0.70f, Height = 0.12f },
                Position = new Vector3(0.82f, -0.06f, 0f),
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.20f, 0.64f, 0.54f),
                    EmissionEnabled = true,
                    Emission = new Color(0.20f, 0.85f, 0.54f),
                    EmissionEnergyMultiplier = 0.16f,
                    Roughness = 0.55f
                }
            };
            _turntable.AddChild(guardPedestal);

            _turntable.AddChild(new OmniLight3D
            {
                Position = new Vector3(0.82f, 1.9f, 0.9f),
                LightColor = new Color(0.45f, 0.95f, 0.78f),
                LightEnergy = 0.85f,
                OmniRange = 4.5f
            });

            _guardVisual = new HumanoidVisualController
            {
                Name = "GuardPreview",
                Position = new Vector3(0.82f, 0f, 0f),
                RotationDegrees = new Vector3(0f, 180f, 0f),
                ShowcaseIdleFullSpeed = true
            };
            _turntable.AddChild(_guardVisual);

            // Studio Camera framed cleanly for both 1.45m Kid & 2.05m Guard
            var cam = new Camera3D
            {
                Fov = 38f,
                Current = true,
                Position = new Vector3(0f, 1.15f, 3.85f)
            };
            studioRoot.AddChild(cam);
            cam.LookAt(new Vector3(0f, 0.96f, 0f), Vector3.Up);
        }

        public void SetPreviewSkins(int kidVariant, int guardVariant)
        {
            if (_isHeadless)
            {
                if (_headlessLabel != null)
                {
                    string k = kidVariant == 0 ? "Girl" : (kidVariant == 1 ? "Boy" : "None");
                    string g = guardVariant == 0 ? "Sibil" : (guardVariant == 1 ? "Abroo" : "None");
                    _headlessLabel.Text = $"[Preview: Kid={k} | Guard={g}]";
                }
                return;
            }

            if (_kidVisual != null && kidVariant != _currentKidVariant)
            {
                _currentKidVariant = kidVariant;
                if (kidVariant >= 0)
                {
                    _kidVisual.Visible = true;
                    _kidVisual.ApplyTeamVisual(TeamRole.Kid, TeamConfig.Kid.StandHeight, kidVariant);
                    _kidVisual.SetAppearance(TeamConfig.Kid.BaseColor, 1f, true);
                }
                else
                {
                    _kidVisual.Visible = false;
                }
            }

            if (_guardVisual != null && guardVariant != _currentGuardVariant)
            {
                _currentGuardVariant = guardVariant;
                if (guardVariant >= 0)
                {
                    _guardVisual.Visible = true;
                    _guardVisual.ApplyTeamVisual(TeamRole.Guard, TeamConfig.Guard.StandHeight, guardVariant);
                    _guardVisual.SetAppearance(TeamConfig.Guard.BaseColor, 1f, true);
                }
                else
                {
                    _guardVisual.Visible = false;
                }
            }
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
            {
                _dragging = mb.Pressed;
            }
            else if (@event is InputEventMouseMotion mm && _dragging)
            {
                _userYaw += mm.Relative.X * 0.012f;
            }
        }

        public override void _Process(double delta)
        {
            if (_isHeadless) return;
            float dt = (float)delta;
            _swayTime += dt;

            if (_turntable != null)
            {
                float autoSway = _dragging ? 0f : Mathf.Sin(_swayTime * 0.75f) * 0.22f;
                _turntable.Rotation = new Vector3(0f, _userYaw + autoSway, 0f);
            }

            if (_kidVisual != null && _kidVisual.Visible)
            {
                _kidVisual.UpdateAnimation(0f, true, false, false, null, isDead: false);
            }
            if (_guardVisual != null && _guardVisual.Visible)
            {
                _guardVisual.UpdateAnimation(0f, true, false, false, null, isDead: false);
            }
        }
    }
}
