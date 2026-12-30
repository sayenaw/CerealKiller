using Godot;
using System;
using Gameplay.Multiplayer;

namespace Gameplay.UI
{
    public partial class IntroCutscene : Node3D
    {
        public const float TotalDuration = 5.65f;
        public const float SpotlightOnTime = 1.05f;
        public const float MusicStartTime = 1.00f;
        public const float Caption1Time = 2.15f;
        public const float Caption2Time = 3.65f;
        public const float FadeOutStartTime = 4.85f;

        private SpotLight3D _heroSpotlight;
        private MeshInstance3D _volumetricBeam;
        private CpuParticles3D _goldenDust;
        private Node3D _cerealRoot;
        private Camera3D _camera;
        private AudioStreamPlayer _switchPlayer;
        private AudioStreamPlayer _musicPlayer;

        private CanvasLayer _hudLayer;
        private Label _captionLabel;
        private Label _titleLabel;
        private Label _skipHint;
        private ColorRect _fadeCurtain;

        private float _elapsed = 0f;
        private bool _spotlightTriggered = false;
        private bool _musicTriggered = false;
        private bool _exiting = false;
        private bool _suppressedForCli = false;

        public override void _Ready()
        {
            BuildStage();
            BuildOverlay();

            if (ShouldBypassCutscene())
            {
                _suppressedForCli = true;
                return;
            }

            Input.MouseMode = Input.MouseModeEnum.Visible;
        }

        private static bool ShouldBypassCutscene()
        {
            if (string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            foreach (string raw in OS.GetCmdlineUserArgs())
            {
                if (raw.StartsWith("--autotest-", StringComparison.OrdinalIgnoreCase)
                    || raw == "--host" || raw == "--server" || raw == "--join"
                    || raw == "--host-lobby" || raw == "--join-lobby")
                {
                    return true;
                }
            }
            return false;
        }

        private void BuildStage()
        {
            // Pure pitch-black environment with zero ambient light
            var env = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = Colors.Black,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = Colors.Black,
                AmbientLightEnergy = 0.0f,
                TonemapMode = Godot.Environment.ToneMapper.Aces
            };
            AddChild(new WorldEnvironment { Environment = env });

            // Dark matte floor catches the crisp circular spotlight pool
            var floor = new MeshInstance3D
            {
                Name = "DarkStageFloor",
                Mesh = new PlaneMesh { Size = new Vector2(30f, 30f) },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.08f, 0.075f, 0.07f),
                    Roughness = 0.92f,
                    Metallic = 0.0f
                }
            };
            AddChild(floor);

            // Pedestal bistro table + sacred CerealKiller box
            var tableScene = ResourceLoader.Load<PackedScene>("res://Assets/Models/Stylized/MintGG/cafe-bistro-table.glb");
            if (tableScene != null)
            {
                var table = tableScene.Instantiate<Node3D>();
                table.Name = "PedestalTable";
                table.Scale = Vector3.One * 0.48f;
                table.Position = new Vector3(0f, 0.46f, 0f);
                AddChild(table);
            }

            _cerealRoot = new Node3D
            {
                Name = "SacredCerealRoot",
                Position = new Vector3(0f, 1.18f, 0f)
            };
            AddChild(_cerealRoot);

            var cerealScene = ResourceLoader.Load<PackedScene>("res://Scenes/CerealBoxVisual.tscn");
            if (cerealScene != null)
            {
                var box = cerealScene.Instantiate<Node3D>();
                box.Name = "CerealBoxVisual";
                box.Scale = Vector3.One * 1.28f;
                _cerealRoot.AddChild(box);
            }

            // Dramatic overhead spotlight — starts at 0 energy (completely pitch black!)
            _heroSpotlight = new SpotLight3D
            {
                Name = "HeroSpotlight",
                Position = new Vector3(0f, 5.0f, 1.15f),
                RotationDegrees = new Vector3(-75f, 0f, 0f),
                LightColor = new Color(1.0f, 0.94f, 0.78f),
                LightEnergy = 0.0f,
                SpotRange = 13.0f,
                SpotAngle = 22.0f,
                SpotAttenuation = 0.78f,
                ShadowEnabled = true,
                ShadowBias = 0.03f
            };
            AddChild(_heroSpotlight);

            // Soft feathered volumetric god-ray cone (fresnel edge fade + vertical falloff — zero hard beige edges!)
            var beamShader = new Shader
            {
                Code = @"
shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded;
uniform vec4 beam_color : source_color = vec4(1.0, 0.90, 0.62, 1.0);
uniform float intensity = 0.14;
void fragment() {
	float v_fade = smoothstep(0.0, 0.25, UV.y) * smoothstep(1.0, 0.12, UV.y);
	float edge = pow(abs(dot(normalize(NORMAL), normalize(VIEW))), 2.2);
	ALBEDO = beam_color.rgb;
	ALPHA = v_fade * edge * intensity;
}"
            };
            var beamMat = new ShaderMaterial { Shader = beamShader };
            var coneMesh = new CylinderMesh
            {
                TopRadius = 0.20f,
                BottomRadius = 1.75f,
                Height = 5.1f,
                RadialSegments = 48,
                CapTop = false,
                CapBottom = false
            };
            _volumetricBeam = new MeshInstance3D
            {
                Name = "VolumetricBeam",
                Mesh = coneMesh,
                Position = new Vector3(0f, 2.55f, 0.56f),
                RotationDegrees = new Vector3(13f, 0f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
                MaterialOverride = beamMat
            };
            AddChild(_volumetricBeam);

            // Subtle soft golden dust sparkles using smoke_puff texture (no hard squares!)
            var dustMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(1.0f, 0.92f, 0.64f, 0.55f),
                AlbedoTexture = ResourceLoader.Exists("res://Assets/Textures/VFX/smoke_puff.png")
                    ? ResourceLoader.Load<Texture2D>("res://Assets/Textures/VFX/smoke_puff.png")
                    : null,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled
            };
            _goldenDust = new CpuParticles3D
            {
                Name = "GoldenDust",
                Position = new Vector3(0f, 1.55f, 0f),
                Emitting = false,
                Amount = 44,
                Lifetime = 2.8f,
                Mesh = new QuadMesh { Size = new Vector2(0.065f, 0.065f), Material = dustMat },
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(0.75f, 1.15f, 0.75f),
                Direction = Vector3.Up,
                Spread = 35f,
                Gravity = new Vector3(0f, 0.04f, 0f),
                InitialVelocityMin = 0.08f,
                InitialVelocityMax = 0.24f,
                ScaleAmountMin = 0.55f,
                ScaleAmountMax = 1.25f
            };
            AddChild(_goldenDust);

            _camera = new Camera3D
            {
                Name = "IntroCamera",
                Fov = 46f,
                Current = true,
                Position = new Vector3(0f, 1.38f, 3.85f)
            };
            AddChild(_camera);
            _camera.LookAt(new Vector3(0f, 1.06f, 0f), Vector3.Up);

            // Spotlight switch clunk SFX
            _switchPlayer = new AudioStreamPlayer
            {
                Name = "SwitchClickPlayer",
                Bus = "SFX",
                VolumeDb = -2f,
                PitchScale = 0.72f
            };
            if (ResourceLoader.Exists("res://Assets/Audio/SFX/flashlight_toggle.ogg"))
            {
                _switchPlayer.Stream = ResourceLoader.Load<AudioStream>("res://Assets/Audio/SFX/flashlight_toggle.ogg");
            }
            AddChild(_switchPlayer);

            // Dramatic choir / orchestral sting music
            _musicPlayer = new AudioStreamPlayer
            {
                Name = "MusicPlayer",
                Bus = "Master",
                VolumeDb = -4f
            };
            foreach (string ext in new[] { ".mp3", ".ogg", ".wav" })
            {
                string path = "res://Assets/Audio/Music/cereal_reveal_dramatic" + ext;
                if (ResourceLoader.Exists(path))
                {
                    _musicPlayer.Stream = ResourceLoader.Load<AudioStream>(path);
                    break;
                }
            }
            AddChild(_musicPlayer);
        }

        private void BuildOverlay()
        {
            var goofyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Chewy-Regular.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Chewy-Regular.ttf")
                : null;
            var bodyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Fredoka.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Fredoka.ttf")
                : null;

            _hudLayer = new CanvasLayer { Name = "IntroOverlay", Layer = 10 };
            AddChild(_hudLayer);

            // Cinematic black letterbox bars
            var topBar = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
            topBar.SetAnchorsPreset(Control.LayoutPreset.TopWide);
            topBar.OffsetBottom = 52f;
            _hudLayer.AddChild(topBar);

            var botBar = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
            botBar.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
            botBar.OffsetTop = -52f;
            botBar.GrowVertical = Control.GrowDirection.Begin;
            _hudLayer.AddChild(botBar);

            // Dramatic narrative caption
            _captionLabel = new Label
            {
                Text = "IN A WORLD OUT OF BREAKFAST...\nONLY ONE BOX REMAINS.",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = new Color(1.0f, 0.96f, 0.86f, 0.0f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _captionLabel.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
            _captionLabel.OffsetTop = -152f;
            _captionLabel.OffsetBottom = -66f;
            if (bodyFont != null) _captionLabel.AddThemeFontOverride("font", bodyFont);
            _captionLabel.AddThemeFontSizeOverride("font_size", 24);
            _captionLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
            _captionLabel.AddThemeConstantOverride("outline_size", 6);
            _hudLayer.AddChild(_captionLabel);

            // Big honey-gold CerealKiller! reveal logo
            _titleLabel = new Label
            {
                Text = "CerealKiller!",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = new Color(1.0f, 0.68f, 0.22f, 0.0f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _titleLabel.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
            _titleLabel.OffsetTop = -162f;
            _titleLabel.OffsetBottom = -64f;
            if (goofyFont != null) _titleLabel.AddThemeFontOverride("font", goofyFont);
            _titleLabel.AddThemeFontSizeOverride("font_size", 66);
            _titleLabel.AddThemeColorOverride("font_outline_color", new Color(0.18f, 0.08f, 0.02f));
            _titleLabel.AddThemeConstantOverride("outline_size", 10);
            _hudLayer.AddChild(_titleLabel);

            // Subtle skip hint
            _skipHint = new Label
            {
                Text = "[Space / Click] Skip",
                HorizontalAlignment = HorizontalAlignment.Right,
                Modulate = new Color(1f, 1f, 1f, 0.42f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _skipHint.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
            _skipHint.OffsetLeft = -210f;
            _skipHint.OffsetRight = -24f;
            _skipHint.OffsetTop = -36f;
            _skipHint.OffsetBottom = -12f;
            if (bodyFont != null) _skipHint.AddThemeFontOverride("font", bodyFont);
            _skipHint.AddThemeFontSizeOverride("font_size", 14);
            _hudLayer.AddChild(_skipHint);

            // Black fade-out curtain
            _fadeCurtain = new ColorRect
            {
                Color = new Color(0f, 0f, 0f, 0f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _fadeCurtain.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _hudLayer.AddChild(_fadeCurtain);
        }

        public override void _Input(InputEvent @event)
        {
            if (_suppressedForCli || _exiting || _elapsed < 0.2f) return;

            if (@event is InputEventKey key && key.Pressed && !key.Echo
                && (key.Keycode == Key.Space || key.Keycode == Key.Enter || key.Keycode == Key.Escape))
            {
                FinishCutscene();
            }
            else if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                FinishCutscene();
            }
        }

        public override void _Process(double delta)
        {
            if (_suppressedForCli || _exiting) return;
            float dt = (float)delta;
            _elapsed += dt;
            ApplyCutsceneAtTime(_elapsed);

            if (_elapsed >= TotalDuration)
            {
                FinishCutscene();
            }
        }

        public void ApplyCutsceneAtTime(float t)
        {
            if (!_musicTriggered && t >= MusicStartTime)
            {
                _musicTriggered = true;
                if (_musicPlayer?.Stream != null) _musicPlayer.Play();
            }

            if (!_spotlightTriggered && t >= SpotlightOnTime)
            {
                _spotlightTriggered = true;
                if (_switchPlayer?.Stream != null) _switchPlayer.Play();
                if (_heroSpotlight != null) _heroSpotlight.LightEnergy = 11.5f;
                if (_volumetricBeam != null) _volumetricBeam.Visible = true;
                if (_goldenDust != null) _goldenDust.Emitting = true;
            }

            if (_cerealRoot != null && t >= SpotlightOnTime)
            {
                float spinT = t - SpotlightOnTime;
                _cerealRoot.Rotation = new Vector3(0f, Mathf.DegToRad(spinT * 20f), 0f);
                _cerealRoot.Position = new Vector3(0f, 1.18f + Mathf.Sin(spinT * 1.6f) * 0.025f, 0f);
            }

            if (_camera != null)
            {
                float u = Mathf.Clamp((t - SpotlightOnTime) / (FadeOutStartTime - SpotlightOnTime), 0f, 1f);
                float eased = 1f - Mathf.Pow(1f - u, 3f);
                _camera.Position = new Vector3(0f, Mathf.Lerp(1.38f, 1.24f, eased), Mathf.Lerp(3.85f, 1.82f, eased));
                _camera.Fov = Mathf.Lerp(46f, 34f, eased);
                _camera.LookAt(new Vector3(0f, 1.08f, 0f), Vector3.Up);
            }

            // Dramatic caption -> CerealKiller! title reveal
            float capAlpha = 0f;
            if (t >= Caption1Time && t < Caption2Time)
            {
                capAlpha = Mathf.Clamp((t - Caption1Time) / 0.35f, 0f, 1f);
                if (t > Caption2Time - 0.35f) capAlpha = Mathf.Clamp((Caption2Time - t) / 0.35f, 0f, 1f);
            }
            if (_captionLabel != null)
            {
                _captionLabel.Modulate = new Color(1.0f, 0.96f, 0.86f, capAlpha);
            }

            float titleAlpha = 0f;
            if (t >= Caption2Time)
            {
                titleAlpha = Mathf.Clamp((t - Caption2Time) / 0.35f, 0f, 1f);
            }
            if (_titleLabel != null)
            {
                _titleLabel.Modulate = new Color(1.0f, 0.68f, 0.22f, titleAlpha);
            }

            // Fade to black & fade music out smoothly
            if (t >= FadeOutStartTime)
            {
                float fade = Mathf.Clamp((t - FadeOutStartTime) / (TotalDuration - FadeOutStartTime), 0f, 1f);
                if (_fadeCurtain != null) _fadeCurtain.Color = new Color(0f, 0f, 0f, fade);
                if (_musicPlayer != null && _musicPlayer.Playing)
                {
                    _musicPlayer.VolumeDb = Mathf.Lerp(-4f, -40f, fade);
                }
            }
        }

        private void FinishCutscene()
        {
            if (_exiting) return;
            _exiting = true;
            _musicPlayer?.Stop();
            GetTree().ChangeSceneToFile(NetworkManager.StartMenuScenePath);
        }
    }
}
