using Godot;
using System;
using System.Collections.Generic;

namespace Gameplay.Environment
{
    public partial class SecurityMapWidget : Control
    {
        private readonly struct WallRect
        {
            public readonly Rect2 WorldXZ;
            public readonly bool IsUpperFloor;
            public WallRect(Rect2 worldXZ, bool isUpperFloor)
            {
                WorldXZ = worldXZ;
                IsUpperFloor = isUpperFloor;
            }
        }

        private readonly struct CamMarker
        {
            public readonly int Index;
            public readonly SecurityCamera Camera;
            public readonly Vector2 ScreenPos;
            public CamMarker(int index, SecurityCamera camera, Vector2 screenPos)
            {
                Index = index;
                Camera = camera;
                ScreenPos = screenPos;
            }
        }

        private readonly struct DoorMarker
        {
            public readonly int Index;
            public readonly HackableDoor Door;
            public readonly Vector2 ScreenPos;
            public readonly float RotationRad;
            public DoorMarker(int index, HackableDoor door, Vector2 screenPos, float rotationRad)
            {
                Index = index;
                Door = door;
                ScreenPos = screenPos;
                RotationRad = rotationRad;
            }
        }

        public event Action<int> OnCameraSelected;
        public event Action<HackableDoor> OnDoorClicked;

        private const float WidgetWidth = 358f;
        private const float WidgetHeight = 294f;
        private const float HeaderHeight = 24f;
        private const float FooterHeight = 22f;
        private const float HitRadius = 18f;

        private static readonly Color BgPhosphor = new(0.020f, 0.071f, 0.043f, 0.92f);
        private static readonly Color BorderBright = new(0.196f, 0.910f, 0.486f, 0.95f);
        private static readonly Color BorderDim = new(0.078f, 0.349f, 0.196f, 0.85f);
        private static readonly Color GridColor = new(0.14f, 0.56f, 0.32f, 0.14f);
        private static readonly Color FloorFill = new(0.06f, 0.18f, 0.11f, 0.55f);
        private static readonly Color WallGround = new(0.157f, 0.722f, 0.384f, 0.92f);
        private static readonly Color WallUpper = new(0.161f, 0.533f, 0.600f, 0.70f);
        private static readonly Color ScanlineColor = new(0f, 0f, 0f, 0.16f);

        private readonly List<WallRect> _walls = new();
        private readonly List<Rect2> _floors = new();
        private readonly List<SecurityCamera> _cameras = new();
        private readonly List<HackableDoor> _doors = new();
        private readonly List<CamMarker> _camMarkers = new();
        private readonly List<DoorMarker> _doorMarkers = new();

        private SecurityTerminal _ownerTerminal;
        private ExitZone _exitZone;
        private int _activeCamIndex = 0;
        private HackableDoor _visibleDoor;
        private int _hoveredCamIdx = -1;
        private int _hoveredDoorIdx = -1;

        private Rect2 _worldBounds = new(-30f, -50f, 60f, 80f);
        private Rect2 _mapViewport = new(12f, 30f, 334f, 236f);
        private float _scale = 1f;
        private Vector2 _mapOrigin = Vector2.Zero;
        private Font _font;

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Stop;
            CustomMinimumSize = new Vector2(WidgetWidth, WidgetHeight);
            Size = new Vector2(WidgetWidth, WidgetHeight);
            AnchorLeft = 1f;
            AnchorRight = 1f;
            AnchorTop = 0f;
            AnchorBottom = 0f;
            OffsetLeft = -WidgetWidth - 18f;
            OffsetRight = -18f;
            OffsetTop = 18f;
            OffsetBottom = 18f + WidgetHeight;

            _mapViewport = new Rect2(12f, HeaderHeight + 6f, WidgetWidth - 24f, WidgetHeight - HeaderHeight - FooterHeight - 12f);
            _font = ThemeDB.FallbackFont;
        }

        public void RefreshLayout(Node sceneRoot, SecurityTerminal ownerTerminal)
        {
            _ownerTerminal = ownerTerminal;
            _walls.Clear();
            _floors.Clear();
            _doors.Clear();
            _exitZone = null;

            if (sceneRoot == null) return;

            ScanSceneGeometry(sceneRoot);

            if (IsInsideTree())
            {
                var doorNodes = GetTree().GetNodesInGroup("HackableDoors");
                for (int i = 0; i < doorNodes.Count; i++)
                {
                    if (doorNodes[i] is HackableDoor d && IsInstanceValid(d))
                    {
                        _doors.Add(d);
                    }
                }
                _doors.Sort((a, b) => string.CompareOrdinal(a.Name.ToString(), b.Name.ToString()));
            }

            ComputeProjection();
            QueueRedraw();
        }

        public void UpdateLiveState(List<SecurityCamera> cameras, int activeCamIndex, HackableDoor visibleDoor)
        {
            _cameras.Clear();
            if (cameras != null) _cameras.AddRange(cameras);
            _activeCamIndex = activeCamIndex;
            _visibleDoor = visibleDoor;
            RebuildInteractiveMarkers();
            QueueRedraw();
        }

        private void ScanSceneGeometry(Node node)
        {
            if (node is ExitZone ez)
            {
                _exitZone = ez;
            }
            else if (node is CsgBox3D csg && csg.Visible && csg.Operation != CsgShape3D.OperationEnum.Subtraction)
            {
                string lower = csg.Name.ToString().ToLowerInvariant();
                if (!lower.Contains("stair") && !lower.Contains("cutout") && !lower.Contains("ceil")
                    && !lower.Contains("cap") && !lower.Contains("band") && !lower.Contains("stripe")
                    && !lower.Contains("banner") && !lower.Contains("trim"))
                {
                    Vector3 pos = csg.IsInsideTree() ? csg.GlobalPosition : csg.Position;
                    Vector3 sz = csg.Size;
                    Basis basis = csg.IsInsideTree() ? csg.GlobalTransform.Basis : csg.Transform.Basis;
                    // Compute conservative axis-aligned XZ footprint
                    float ex = Mathf.Abs(basis.X.X) * sz.X + Mathf.Abs(basis.Y.X) * sz.Y + Mathf.Abs(basis.Z.X) * sz.Z;
                    float ezLen = Mathf.Abs(basis.X.Z) * sz.X + Mathf.Abs(basis.Y.Z) * sz.Y + Mathf.Abs(basis.Z.Z) * sz.Z;

                    if (ex > 0.15f && ezLen > 0.15f)
                    {
                        var rect = new Rect2(pos.X - ex * 0.5f, pos.Z - ezLen * 0.5f, ex, ezLen);
                        bool isFloorSlab = lower.Contains("floor") || (sz.Y <= 1.2f && ex >= 6f && ezLen >= 6f);
                        if (isFloorSlab)
                        {
                            _floors.Add(rect);
                        }
                        else if (sz.Y >= 1.8f && (ex >= 1.2f || ezLen >= 1.2f))
                        {
                            _walls.Add(new WallRect(rect, isUpperFloor: pos.Y > 5.2f));
                        }
                    }
                }
            }

            foreach (Node ch in node.GetChildren())
            {
                ScanSceneGeometry(ch);
            }
        }

        private void ComputeProjection()
        {
            bool hasAny = false;
            float minX = 0f, maxX = 0f, minZ = 0f, maxZ = 0f;

            void Expand(float x, float z)
            {
                if (!hasAny)
                {
                    minX = maxX = x;
                    minZ = maxZ = z;
                    hasAny = true;
                }
                else
                {
                    minX = Mathf.Min(minX, x);
                    maxX = Mathf.Max(maxX, x);
                    minZ = Mathf.Min(minZ, z);
                    maxZ = Mathf.Max(maxZ, z);
                }
            }

            for (int i = 0; i < _floors.Count; i++)
            {
                Expand(_floors[i].Position.X, _floors[i].Position.Y);
                Expand(_floors[i].End.X, _floors[i].End.Y);
            }
            for (int i = 0; i < _walls.Count; i++)
            {
                Expand(_walls[i].WorldXZ.Position.X, _walls[i].WorldXZ.Position.Y);
                Expand(_walls[i].WorldXZ.End.X, _walls[i].WorldXZ.End.Y);
            }
            for (int i = 0; i < _doors.Count; i++)
            {
                if (IsInstanceValid(_doors[i]))
                {
                    Vector3 p = _doors[i].GlobalPosition;
                    Expand(p.X, p.Z);
                }
            }
            for (int i = 0; i < _cameras.Count; i++)
            {
                if (IsInstanceValid(_cameras[i]))
                {
                    Vector3 p = _cameras[i].GlobalPosition;
                    Expand(p.X, p.Z);
                }
            }

            if (!hasAny)
            {
                minX = -30f; maxX = 30f; minZ = -45f; maxZ = 25f;
            }

            float pad = 4.0f;
            _worldBounds = new Rect2(minX - pad, minZ - pad, (maxX - minX) + pad * 2f, (maxZ - minZ) + pad * 2f);

            float sx = _mapViewport.Size.X / Mathf.Max(_worldBounds.Size.X, 1f);
            float sz = _mapViewport.Size.Y / Mathf.Max(_worldBounds.Size.Y, 1f);
            _scale = Mathf.Min(sx, sz);

            Vector2 usedSize = _worldBounds.Size * _scale;
            _mapOrigin = _mapViewport.Position + (_mapViewport.Size - usedSize) * 0.5f;
        }

        private Vector2 WorldToMap(float x, float z)
        {
            return _mapOrigin + new Vector2((x - _worldBounds.Position.X) * _scale, (z - _worldBounds.Position.Y) * _scale);
        }

        private Rect2 WorldRectToMap(Rect2 worldXZ)
        {
            Vector2 tl = WorldToMap(worldXZ.Position.X, worldXZ.Position.Y);
            Vector2 br = WorldToMap(worldXZ.End.X, worldXZ.End.Y);
            return new Rect2(tl, br - tl);
        }

        private void RebuildInteractiveMarkers()
        {
            _camMarkers.Clear();
            for (int i = 0; i < _cameras.Count; i++)
            {
                var cam = _cameras[i];
                if (cam == null || !IsInstanceValid(cam)) continue;
                Vector3 p = cam.GlobalPosition;
                _camMarkers.Add(new CamMarker(i, cam, WorldToMap(p.X, p.Z)));
            }

            _doorMarkers.Clear();
            for (int i = 0; i < _doors.Count; i++)
            {
                var door = _doors[i];
                if (door == null || !IsInstanceValid(door)) continue;
                Vector3 p = door.GlobalPosition;
                Vector3 right = door.GlobalTransform.Basis.X;
                float rot = Mathf.Atan2(right.Z, right.X);
                _doorMarkers.Add(new DoorMarker(i, door, WorldToMap(p.X, p.Z), rot));
            }
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseMotion mm)
            {
                UpdateHover(mm.Position);
                AcceptEvent();
                return;
            }

            if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                UpdateHover(mb.Position);

                if (_hoveredCamIdx >= 0 && _hoveredCamIdx < _camMarkers.Count)
                {
                    OnCameraSelected?.Invoke(_camMarkers[_hoveredCamIdx].Index);
                    AcceptEvent();
                    return;
                }

                if (_hoveredDoorIdx >= 0 && _hoveredDoorIdx < _doorMarkers.Count)
                {
                    OnDoorClicked?.Invoke(_doorMarkers[_hoveredDoorIdx].Door);
                    AcceptEvent();
                    return;
                }

                AcceptEvent();
            }
        }

        private void UpdateHover(Vector2 localPos)
        {
            int nextCam = -1;
            float bestCamDist = HitRadius;
            for (int i = 0; i < _camMarkers.Count; i++)
            {
                float d = localPos.DistanceTo(_camMarkers[i].ScreenPos);
                if (d < bestCamDist)
                {
                    bestCamDist = d;
                    nextCam = i;
                }
            }

            int nextDoor = -1;
            if (nextCam < 0)
            {
                float bestDoorDist = HitRadius;
                for (int i = 0; i < _doorMarkers.Count; i++)
                {
                    float d = localPos.DistanceTo(_doorMarkers[i].ScreenPos);
                    if (d < bestDoorDist)
                    {
                        bestDoorDist = d;
                        nextDoor = i;
                    }
                }
            }

            if (nextCam != _hoveredCamIdx || nextDoor != _hoveredDoorIdx)
            {
                _hoveredCamIdx = nextCam;
                _hoveredDoorIdx = nextDoor;
                QueueRedraw();
            }
        }

        public override void _Draw()
        {
            var fullRect = new Rect2(Vector2.Zero, Size);
            DrawRect(fullRect, BgPhosphor, filled: true);
            DrawRect(fullRect.Grow(-1f), BorderBright, filled: false, width: 2f);
            DrawRect(fullRect.Grow(-5f), BorderDim, filled: false, width: 1f);

            // Schematic blueprint grid
            for (float x = _mapViewport.Position.X; x <= _mapViewport.End.X; x += 24f)
            {
                DrawLine(new Vector2(x, _mapViewport.Position.Y), new Vector2(x, _mapViewport.End.Y), GridColor, 1f);
            }
            for (float y = _mapViewport.Position.Y; y <= _mapViewport.End.Y; y += 24f)
            {
                DrawLine(new Vector2(_mapViewport.Position.X, y), new Vector2(_mapViewport.End.X, y), GridColor, 1f);
            }

            // Floor footprint tint
            for (int i = 0; i < _floors.Count; i++)
            {
                DrawRect(WorldRectToMap(_floors[i]), FloorFill, filled: true);
            }

            // Ground-floor walls (crisp phosphor green)
            for (int i = 0; i < _walls.Count; i++)
            {
                if (_walls[i].IsUpperFloor) continue;
                Rect2 r = WorldRectToMap(_walls[i].WorldXZ);
                r.Size = new Vector2(Mathf.Max(r.Size.X, 2f), Mathf.Max(r.Size.Y, 2f));
                DrawRect(r, WallGround, filled: true);
            }

            // Upper-floor walls (subtle teal blueprint lines)
            for (int i = 0; i < _walls.Count; i++)
            {
                if (!_walls[i].IsUpperFloor) continue;
                Rect2 r = WorldRectToMap(_walls[i].WorldXZ);
                r.Size = new Vector2(Mathf.Max(r.Size.X, 2f), Mathf.Max(r.Size.Y, 2f));
                DrawRect(r, WallUpper, filled: false, width: 1.5f);
            }

            // ExitZone marker
            if (_exitZone != null && IsInstanceValid(_exitZone))
            {
                Vector2 ep = WorldToMap(_exitZone.GlobalPosition.X, _exitZone.GlobalPosition.Z);
                var eRect = new Rect2(ep - new Vector2(14f, 6f), new Vector2(28f, 12f));
                DrawRect(eRect, new Color(0.20f, 0.72f, 0.44f, 0.45f), filled: true);
                DrawRect(eRect, new Color(0.32f, 0.96f, 0.60f, 0.9f), filled: false, width: 1.2f);
                DrawString(_font, ep + new Vector2(-12f, 4f), "EXIT", HorizontalAlignment.Left, -1, 9, new Color(0.76f, 1f, 0.84f));
            }

            // Owner Terminal marker
            if (_ownerTerminal != null && IsInstanceValid(_ownerTerminal))
            {
                Vector2 tp = WorldToMap(_ownerTerminal.GlobalPosition.X, _ownerTerminal.GlobalPosition.Z);
                DrawRect(new Rect2(tp - new Vector2(4f, 4f), new Vector2(8f, 8f)), new Color(0.45f, 0.82f, 1f, 0.85f), filled: true);
            }

            // Door icons (clickable)
            for (int i = 0; i < _doorMarkers.Count; i++)
            {
                var dm = _doorMarkers[i];
                Color col = dm.Door.CurrentState switch
                {
                    HackableDoor.DoorState.CycleActive when dm.Door.IsClosed && dm.Door.RemainingCycleTime <= dm.Door.WarningThreshold
                        => new Color(1.0f, 0.84f, 0.16f),
                    HackableDoor.DoorState.CycleActive when dm.Door.IsClosed
                        => new Color(1.0f, 0.25f, 0.22f),
                    HackableDoor.DoorState.Cooldown
                        => new Color(0.44f, 0.68f, 0.92f),
                    _ => new Color(0.28f, 0.96f, 0.50f)
                };

                bool isHovered = i == _hoveredDoorIdx;
                bool isVisibleInCam = dm.Door == _visibleDoor;
                float halfLen = isHovered ? 12f : 10f;
                float halfThick = isHovered ? 5.5f : 4.5f;

                DrawSetTransform(dm.ScreenPos, dm.RotationRad, Vector2.One);
                DrawRect(new Rect2(-halfLen, -halfThick, halfLen * 2f, halfThick * 2f), col, filled: true);
                DrawRect(new Rect2(-halfLen, -halfThick, halfLen * 2f, halfThick * 2f), Colors.White, filled: false, width: isHovered ? 1.8f : 1f);
                DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

                if (isVisibleInCam)
                {
                    DrawCornerBrackets(dm.ScreenPos, 15f, new Color(0.45f, 0.96f, 1f, 0.95f), 1.5f);
                }

                string lbl = dm.Door.CurrentState == HackableDoor.DoorState.CycleActive || dm.Door.CurrentState == HackableDoor.DoorState.Cooldown
                    ? $"D{dm.Index + 1}:{Mathf.CeilToInt(dm.Door.CurrentState == HackableDoor.DoorState.Cooldown ? dm.Door.RemainingCooldownTime : dm.Door.RemainingCycleTime)}s"
                    : $"D{dm.Index + 1}";
                DrawString(_font, dm.ScreenPos + new Vector2(-11f, -8f), lbl, HorizontalAlignment.Left, -1, 10, new Color(0.95f, 1f, 0.96f));
            }

            // Camera FOV wedges & clickable icons
            float blink = Mathf.Sin(Time.GetTicksMsec() * 0.012f);
            for (int i = 0; i < _camMarkers.Count; i++)
            {
                var cm = _camMarkers[i];
                bool isActive = cm.Index == _activeCamIndex;
                bool isHovered = i == _hoveredCamIdx;
                bool isAlerted = cm.Camera.IsAlerted;

                var subCam = cm.Camera.GetSubCamera();
                Vector3 fwd3 = subCam != null ? -subCam.GlobalTransform.Basis.Z : -cm.Camera.GlobalTransform.Basis.Z;
                Vector2 fwd2 = new Vector2(fwd3.X, fwd3.Z);
                if (fwd2.LengthSquared() < 0.0001f) fwd2 = new Vector2(0f, -1f);
                fwd2 = fwd2.Normalized();

                float coneRad = Mathf.DegToRad(cm.Camera.VisionConeAngle);
                float wedgeLen = Mathf.Clamp(cm.Camera.VisionRange * _scale, 18f, 44f);
                Color wedgeCol = isAlerted
                    ? new Color(1f, 0.22f, 0.20f, 0.26f)
                    : (isActive ? new Color(0.31f, 0.95f, 1f, 0.24f) : new Color(0.24f, 1f, 0.55f, 0.12f));

                var pts = new Vector2[9];
                pts[0] = cm.ScreenPos;
                for (int s = 0; s < 8; s++)
                {
                    float a = Mathf.Lerp(-coneRad, coneRad, s / 7f);
                    pts[s + 1] = cm.ScreenPos + fwd2.Rotated(a) * wedgeLen;
                }
                DrawPolygon(pts, new[] { wedgeCol });

                Color nodeCol = isAlerted && blink > 0f
                    ? new Color(1f, 0.22f, 0.20f)
                    : (isActive ? new Color(0.31f, 0.95f, 1f) : new Color(0.24f, 1f, 0.55f));
                float r = isActive || isHovered ? 9.5f : 7.5f;
                DrawCircle(cm.ScreenPos, r, nodeCol);
                DrawArc(cm.ScreenPos, r + 1f, 0f, Mathf.Tau, 16, new Color(0.02f, 0.08f, 0.04f, 0.9f), 1.5f);

                if (isActive)
                {
                    DrawCornerBrackets(cm.ScreenPos, 13f, new Color(0.31f, 0.95f, 1f, 0.95f), 1.5f);
                }
                else if (isHovered)
                {
                    DrawArc(cm.ScreenPos, 12.5f, 0f, Mathf.Tau, 20, Colors.White, 1.3f);
                }

                DrawString(_font, cm.ScreenPos + new Vector2(-6f, 4f), $"{cm.Index + 1}", HorizontalAlignment.Left, -1, 10, new Color(0.02f, 0.06f, 0.03f));
            }

            // Subtle horizontal CRT scanlines
            for (float y = 2f; y < Size.Y - 2f; y += 4f)
            {
                DrawLine(new Vector2(2f, y), new Vector2(Size.X - 2f, y), ScanlineColor, 1f);
            }

            // Outer corner brackets
            DrawCornerBrackets(new Vector2(WidgetWidth * 0.5f, WidgetHeight * 0.5f), WidgetWidth * 0.5f - 2f, BorderBright, 2f, WidgetHeight * 0.5f - 2f);

            // Header bar
            DrawRect(new Rect2(2f, 2f, Size.X - 4f, HeaderHeight), new Color(0.05f, 0.20f, 0.11f, 0.88f), filled: true);
            DrawLine(new Vector2(2f, HeaderHeight + 2f), new Vector2(Size.X - 2f, HeaderHeight + 2f), BorderBright, 1f);
            DrawString(_font, new Vector2(10f, 18f), "SEC-MAP // FLOORPLAN", HorizontalAlignment.Left, -1, 12, BorderBright);
            DrawString(_font, new Vector2(Size.X - 78f, 18f), $"{_camMarkers.Count}C / {_doorMarkers.Count}D", HorizontalAlignment.Left, -1, 11, new Color(0.55f, 0.95f, 0.72f));

            // Footer status bar (hover feedback)
            float footerY = Size.Y - FooterHeight - 2f;
            DrawRect(new Rect2(2f, footerY, Size.X - 4f, FooterHeight), new Color(0.04f, 0.16f, 0.09f, 0.90f), filled: true);
            DrawLine(new Vector2(2f, footerY), new Vector2(Size.X - 2f, footerY), BorderDim, 1f);

            string footerText;
            if (_hoveredCamIdx >= 0 && _hoveredCamIdx < _camMarkers.Count)
            {
                var c = _camMarkers[_hoveredCamIdx];
                footerText = $"CLICK: SWITCH TO {c.Camera.CameraName}";
            }
            else if (_hoveredDoorIdx >= 0 && _hoveredDoorIdx < _doorMarkers.Count)
            {
                var d = _doorMarkers[_hoveredDoorIdx];
                footerText = $"CLICK: D{d.Index + 1} ({d.Door.GetStatusSummary()})";
            }
            else
            {
                footerText = "CLICK CAM TO SWITCH  |  CLICK DOOR TO TOGGLE";
            }
            DrawString(_font, new Vector2(10f, footerY + 15f), footerText, HorizontalAlignment.Left, -1, 10, new Color(0.76f, 1f, 0.85f));
        }

        private void DrawCornerBrackets(Vector2 center, float halfW, Color col, float width, float halfH = -1f)
        {
            if (halfH < 0f) halfH = halfW;
            float len = Mathf.Min(halfW, halfH) * 0.42f;
            len = Mathf.Clamp(len, 4f, 14f);

            Vector2 tl = center + new Vector2(-halfW, -halfH);
            Vector2 tr = center + new Vector2(halfW, -halfH);
            Vector2 bl = center + new Vector2(-halfW, halfH);
            Vector2 br = center + new Vector2(halfW, halfH);

            DrawLine(tl, tl + new Vector2(len, 0), col, width);
            DrawLine(tl, tl + new Vector2(0, len), col, width);
            DrawLine(tr, tr + new Vector2(-len, 0), col, width);
            DrawLine(tr, tr + new Vector2(0, len), col, width);
            DrawLine(bl, bl + new Vector2(len, 0), col, width);
            DrawLine(bl, bl + new Vector2(0, -len), col, width);
            DrawLine(br, br + new Vector2(-len, 0), col, width);
            DrawLine(br, br + new Vector2(0, -len), col, width);
        }
    }
}
