using Godot;
using System.Collections.Generic;
using Gameplay.Items;
using Gameplay.Match;
using Gameplay.Teams;
using Gameplay.Testing;
using Gameplay.UI;

namespace Gameplay.Characters
{
    public partial class SpectatorCameraController : Node
    {
        public static SpectatorCameraController Instance { get; private set; }

        public bool IsSpectating { get; private set; } = false;
        public bool IsFirstPersonMode { get; private set; } = false;
        public Node3D CurrentTarget { get; private set; }

        private Camera3D _camera;
        private PlayerCharacter _deadLocalKid;
        private float _orbitYaw = 0f;
        private float _orbitPitch = -0.26f;
        private float _orbitDistance = 3.15f;
        private int _targetIndex = 0;

        private CanvasLayer _hudLayer;
        private Label _targetLabel;
        private Label _hintLabel;

        public override void _EnterTree()
        {
            Instance = this;
        }

        public override void _ExitTree()
        {
            if (Instance == this) Instance = null;
        }

        public override void _Ready()
        {
            _camera = new Camera3D
            {
                Name = "SpectatorCamera3D",
                Fov = 78f,
                Current = false,
                PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off
            };
            AddChild(_camera);
            BuildHud();
        }

        private void BuildHud()
        {
            var goofyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Chewy-Regular.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Chewy-Regular.ttf")
                : null;
            var bodyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Fredoka.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Fredoka.ttf")
                : null;

            _hudLayer = new CanvasLayer { Name = "SpectatorHUD", Layer = 9, Visible = false };
            AddChild(_hudLayer);

            var bottom = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            bottom.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
            bottom.GrowVertical = Control.GrowDirection.Begin;
            bottom.AddThemeConstantOverride("margin_bottom", 26);
            _hudLayer.AddChild(bottom);

            var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            bottom.AddChild(center);

            var pill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            pill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(1.0f, 0.96f, 0.90f, 0.95f),
                BorderColor = new Color(0.96f, 0.48f, 0.18f),
                BorderWidthLeft = 4,
                BorderWidthRight = 4,
                BorderWidthTop = 4,
                BorderWidthBottom = 6,
                CornerRadiusBottomLeft = 22,
                CornerRadiusBottomRight = 22,
                CornerRadiusTopLeft = 22,
                CornerRadiusTopRight = 22,
                ContentMarginLeft = 28,
                ContentMarginRight = 28,
                ContentMarginTop = 10,
                ContentMarginBottom = 10
            });
            center.AddChild(pill);

            var vb = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
            vb.AddThemeConstantOverride("separation", 2);
            pill.AddChild(vb);

            _targetLabel = new Label
            {
                Text = "SPECTATING: Teammate  ·  3RD PERSON",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = new Color(0.92f, 0.40f, 0.12f)
            };
            if (goofyFont != null) _targetLabel.AddThemeFontOverride("font", goofyFont);
            _targetLabel.AddThemeFontSizeOverride("font_size", 24);
            vb.AddChild(_targetLabel);

            _hintLabel = new Label
            {
                Text = "[Mouse] Orbit  ·  [Space] Toggle 3P / 1P View  ·  [Tab] Next Teammate  ·  [Esc] Pause",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = new Color(0.32f, 0.22f, 0.16f)
            };
            if (bodyFont != null) _hintLabel.AddThemeFontOverride("font", bodyFont);
            _hintLabel.AddThemeFontSizeOverride("font_size", 13);
            vb.AddChild(_hintLabel);
        }

        public bool StartSpectating(PlayerCharacter deadLocalKid)
        {
            _deadLocalKid = deadLocalKid;
            var targets = GatherAliveKidTargets();
            if (targets.Count == 0)
            {
                StopSpectating(restorePlayerCamera: false);
                return false;
            }

            _targetIndex = 0;
            CurrentTarget = targets[0];
            IsSpectating = true;
            IsFirstPersonMode = false;
            _orbitYaw = CurrentTarget.GlobalRotation.Y + Mathf.Pi;
            _orbitPitch = -0.24f;

            _deadLocalKid?.SetHudVisible(false);
            _camera.GlobalPosition = CurrentTarget.GlobalPosition + new Vector3(0f, 1.8f, 3.0f);
            _camera.Current = true;
            _hudLayer.Visible = true;
            UpdateHudText();

            if (!PauseMenu.IsOpen && !MatchManager.IsInputFrozen)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
            return true;
        }

        public void StopSpectating(bool restorePlayerCamera = false)
        {
            IsSpectating = false;
            CurrentTarget = null;
            if (_hudLayer != null) _hudLayer.Visible = false;
            if (_camera != null) _camera.Current = false;

            if (restorePlayerCamera && _deadLocalKid != null && IsInstanceValid(_deadLocalKid))
            {
                var pCam = _deadLocalKid.GetNodeOrNull<Camera3D>("CameraPivot/Camera3D");
                if (pCam != null) pCam.Current = true;
                _deadLocalKid.SetHudVisible(true);
            }
            _deadLocalKid = null;
        }

        public void ToggleViewMode()
        {
            if (!IsSpectating) return;
            IsFirstPersonMode = !IsFirstPersonMode;
            UpdateHudText();
        }

        public void CycleTarget()
        {
            var targets = GatherAliveKidTargets();
            if (targets.Count == 0)
            {
                StopSpectating(restorePlayerCamera: false);
                return;
            }
            _targetIndex = (_targetIndex + 1) % targets.Count;
            CurrentTarget = targets[_targetIndex];
            UpdateHudText();
        }

        private List<Node3D> GatherAliveKidTargets()
        {
            var list = new List<Node3D>();
            if (!IsInsideTree()) return list;

            var players = GetTree().GetNodesInGroup("Players");
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is PlayerCharacter pc && IsInstanceValid(pc) && pc != _deadLocalKid && !pc.IsDead && pc.Team == TeamRole.Kid)
                {
                    list.Add(pc);
                }
            }

            // Fallback in Solo/Dev sandbox so you can test spectating with a Kid dummy!
            if (list.Count == 0 && !GameSessionConfig.IsLobbyMatch)
            {
                var dummies = GetTree().GetNodesInGroup("Dummies");
                for (int i = 0; i < dummies.Count; i++)
                {
                    if (dummies[i] is DummyPlayer dm && IsInstanceValid(dm)
                        && dm.ProcessMode != ProcessModeEnum.Disabled
                        && !dm.IsShowcaseOnly && !dm.IsDead && dm.Team == TeamRole.Kid)
                    {
                        list.Add(dm);
                    }
                }
            }
            return list;
        }

        private void UpdateHudText()
        {
            if (_targetLabel == null || CurrentTarget == null || !IsInstanceValid(CurrentTarget)) return;
            string name = CurrentTarget is PlayerCharacter pc && !string.IsNullOrEmpty(pc.DisplayName)
                ? pc.DisplayName
                : CurrentTarget.Name.ToString();
            string mode = IsFirstPersonMode ? "1ST PERSON POV" : "3RD PERSON ORBIT";
            _targetLabel.Text = $"SPECTATING: {name}  ·  {mode}";
            if (_hintLabel != null)
            {
                _hintLabel.Text = IsFirstPersonMode
                    ? "[Space] Switch to 3P Orbit  ·  [Tab] Next Teammate  ·  [Esc] Pause"
                    : "[Mouse] Orbit  ·  [Space] Switch to 1P POV  ·  [Tab] Next Teammate  ·  [Esc] Pause";
            }
        }

        public override void _Input(InputEvent @event)
        {
            if (!IsSpectating || PauseMenu.IsOpen || MatchManager.IsInputFrozen) return;

            if (@event is InputEventMouseMotion mm && !IsFirstPersonMode && Input.MouseMode == Input.MouseModeEnum.Captured)
            {
                _orbitYaw -= mm.Relative.X * 0.004f;
                _orbitPitch = Mathf.Clamp(_orbitPitch - mm.Relative.Y * 0.0035f, Mathf.DegToRad(-55f), Mathf.DegToRad(58f));
            }
            else if (@event is InputEventKey key && key.Pressed && !key.Echo)
            {
                if (key.Keycode == Key.Space)
                {
                    ToggleViewMode();
                    GetViewport().SetInputAsHandled();
                }
                else if (key.Keycode == Key.Tab)
                {
                    CycleTarget();
                    GetViewport().SetInputAsHandled();
                }
            }
            else if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                if (Input.MouseMode == Input.MouseModeEnum.Visible)
                {
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                }
                else
                {
                    CycleTarget();
                }
            }
        }

        public override void _Process(double delta)
        {
            if (!IsSpectating) return;
            if (MatchManager.IsInputFrozen)
            {
                StopSpectating(restorePlayerCamera: false);
                return;
            }

            if (CurrentTarget == null || !IsInstanceValid(CurrentTarget)
                || (CurrentTarget is PlayerCharacter tpc && tpc.IsDead)
                || (CurrentTarget is DummyPlayer tdm && tdm.IsDead))
            {
                var next = GatherAliveKidTargets();
                if (next.Count == 0)
                {
                    StopSpectating(restorePlayerCamera: false);
                    return;
                }
                _targetIndex = 0;
                CurrentTarget = next[0];
                UpdateHudText();
            }

            float dt = (float)delta;

            if (IsFirstPersonMode)
            {
                var pivotNode = CurrentTarget.GetNodeOrNull<Node3D>("CameraPivot");
                Vector3 eye = pivotNode != null ? pivotNode.GlobalPosition : (CurrentTarget.GlobalPosition + Vector3.Up * 1.05f);
                Basis viewBasis = pivotNode != null ? pivotNode.GlobalTransform.Basis : CurrentTarget.GlobalTransform.Basis;
                Vector3 fwd = -viewBasis.Z.Normalized();
                _camera.GlobalTransform = new Transform3D(viewBasis.Orthonormalized(), eye + fwd * 0.24f);
                return;
            }

            // 3rd-person orbit with anti-wall-clipping raycast
            Vector3 targetPivot = CurrentTarget.GlobalPosition + Vector3.Up * 1.15f;
            Basis orbitBasis = Basis.FromEuler(new Vector3(_orbitPitch, _orbitYaw, 0f));
            Vector3 desiredPos = targetPivot + orbitBasis * new Vector3(0f, 0.30f, _orbitDistance);

            var exclude = new Godot.Collections.Array<Rid>();
            var players = GetTree().GetNodesInGroup("Players");
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is CollisionObject3D co) exclude.Add(co.GetRid());
            }
            var dummies = GetTree().GetNodesInGroup("Dummies");
            for (int i = 0; i < dummies.Count; i++)
            {
                if (dummies[i] is CollisionObject3D co) exclude.Add(co.GetRid());
            }
            if (Artifact.ActiveInstance != null && IsInstanceValid(Artifact.ActiveInstance))
            {
                exclude.Add(Artifact.ActiveInstance.GetRid());
            }

            var query = PhysicsRayQueryParameters3D.Create(targetPivot, desiredPos);
            query.Exclude = exclude;
            query.CollideWithAreas = false;
            var hit = _camera.GetWorld3D().DirectSpaceState.IntersectRay(query);
            Vector3 finalPos = desiredPos;
            if (hit.Count > 0)
            {
                Vector3 hitPos = (Vector3)hit["position"];
                Vector3 dir = (hitPos - targetPivot).Normalized();
                float safeDist = Mathf.Max(0.45f, targetPivot.DistanceTo(hitPos) - 0.25f);
                finalPos = targetPivot + dir * safeDist;
            }

            _camera.GlobalPosition = _camera.GlobalPosition.Lerp(finalPos, Mathf.Clamp(dt * 16f, 0f, 1f));
            if (_camera.GlobalPosition.DistanceSquaredTo(targetPivot) > 0.01f)
            {
                _camera.LookAt(targetPivot, Vector3.Up);
            }
        }
    }
}
