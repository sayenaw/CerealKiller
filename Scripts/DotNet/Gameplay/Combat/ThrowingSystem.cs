using Godot;
using System.Collections.Generic;
using Gameplay.Characters;
using Gameplay.Items;

namespace Gameplay.Combat
{
    public partial class ThrowingSystem : Node3D
    {
        [Export] public float MaxThrowPower = 22f;
        [Export] public float MinThrowPower = 7f;
        [Export] public float ChargeTime = 1.2f;
        [Export] public float ArcWidth = 0.09f;
        [Export] public float LandingRingInnerRadius = 0.28f;
        [Export] public float LandingRingOuterRadius = 0.38f;

        [Export] public Node3D ThrowOrigin;

        public bool IsCharging => _isCharging;

        private float _currentCharge = 0f;
        private bool _isCharging = false;
        private PlayerCharacter _ownerPlayer;
        private MeshInstance3D _lineMeshInstance;
        private ImmediateMesh _immediateMesh;

        public override void _Ready()
        {
            _ownerPlayer = GetParentOrNull<PlayerCharacter>();

            if (ThrowOrigin == null) ThrowOrigin = GetNodeOrNull<Node3D>("../CameraPivot/ThrowOrigin");
            if (ThrowOrigin == null) ThrowOrigin = GetNodeOrNull<Node3D>("../CameraPivot");

            _lineMeshInstance = new MeshInstance3D
            {
                TopLevel = true,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            GetTree().Root.CallDeferred(Node.MethodName.AddChild, _lineMeshInstance);

            _immediateMesh = new ImmediateMesh();
            _lineMeshInstance.Mesh = _immediateMesh;

            var material = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 1f, 1f, 1f),
                VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                NoDepthTest = false
            };
            _lineMeshInstance.MaterialOverride = material;
        }

        public override void _Process(double delta)
        {
            if (!_isCharging)
            {
                _immediateMesh.ClearSurfaces();
                return;
            }

            if (_ownerPlayer == null || !_ownerPlayer.HasArtifact)
            {
                CancelCharging();
                return;
            }

            _currentCharge = Mathf.Clamp(_currentCharge + (float)delta, 0f, ChargeTime);
            UpdateLine();
        }

        public void StartCharging()
        {
            if (_ownerPlayer == null || !_ownerPlayer.HasArtifact) return;

            _isCharging = true;
            _currentCharge = 0f;
        }

        public void CancelCharging()
        {
            _isCharging = false;
            _currentCharge = 0f;
            _immediateMesh?.ClearSurfaces();
        }

        public float GetCurrentChargeRatio()
        {
            return ChargeTime > 0f ? Mathf.Clamp(_currentCharge / ChargeTime, 0f, 1f) : 0f;
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcExecuteThrow(float chargeRatio, Vector3 cameraZ, Vector3 cameraX, Vector3 spawnPos)
        {
            if (!Multiplayer.IsServer()) return;

            Artifact artifact = _ownerPlayer?.CarriedArtifact;
            if (artifact == null || !IsInstanceValid(artifact)) return;

            float clampedRatio = Mathf.Clamp(chargeRatio, 0f, 1f);
            float power = Mathf.Lerp(MinThrowPower, MaxThrowPower, clampedRatio);
            float pitchAngle = Mathf.Lerp(5f, 35f, clampedRatio);

            Vector3 forward = cameraZ.LengthSquared() > 0.0001f ? -cameraZ.Normalized() : Vector3.Forward;
            Vector3 right = cameraX.LengthSquared() > 0.0001f ? cameraX.Normalized() : Vector3.Right;
            Vector3 throwDir = forward.Rotated(right, Mathf.DegToRad(pitchAngle)).Normalized();

            artifact.Throw(spawnPos + throwDir * 0.45f, throwDir * power, _ownerPlayer);
        }

        private void UpdateLine()
        {
            Node3D originNode = ThrowOrigin ?? this;
            float ratio = GetCurrentChargeRatio();
            float power = Mathf.Lerp(MinThrowPower, MaxThrowPower, ratio);
            float pitchAngle = Mathf.Lerp(5f, 35f, ratio);

            Vector3 forward = -originNode.GlobalTransform.Basis.Z.Normalized();
            Vector3 right = originNode.GlobalTransform.Basis.X.Normalized();
            Vector3 launchDir = forward.Rotated(right, Mathf.DegToRad(pitchAngle)).Normalized();
            Vector3 physStart = originNode.GlobalPosition + launchDir * 0.45f;
            Vector3 velocity = launchDir * power;

            float gravityValue = (float)ProjectSettings.GetSetting("physics/3d/default_gravity", 9.8f);
            Vector3 gravity = new Vector3(0, -gravityValue, 0);

            var exclude = new Godot.Collections.Array<Rid>();
            if (_ownerPlayer != null && IsInstanceValid(_ownerPlayer))
            {
                exclude.Add(_ownerPlayer.GetRid());
            }
            if (Artifact.ActiveInstance != null && IsInstanceValid(Artifact.ActiveInstance))
            {
                exclude.Add(Artifact.ActiveInstance.GetRid());
            }

            const int maxSteps = 80;
            const float timeStep = 0.035f;

            var points = new List<Vector3>(maxSteps + 1) { physStart };
            var times = new List<float>(maxSteps + 1) { 0f };

            bool hasHit = false;
            Vector3 hitPoint = physStart;
            Vector3 hitNormal = Vector3.Up;

            var spaceState = GetWorld3D().DirectSpaceState;
            Vector3 prevPos = physStart;

            for (int i = 1; i <= maxSteps; i++)
            {
                float t = i * timeStep;
                Vector3 nextPos = physStart + velocity * t + 0.5f * gravity * (t * t);

                var query = PhysicsRayQueryParameters3D.Create(prevPos, nextPos);
                query.Exclude = exclude;
                var result = spaceState.IntersectRay(query);

                if (result.Count > 0)
                {
                    hitPoint = (Vector3)result["position"];
                    hitNormal = ((Vector3)result["normal"]).Normalized();
                    points.Add(hitPoint);
                    times.Add(t);
                    hasHit = true;
                    break;
                }

                points.Add(nextPos);
                times.Add(t);
                prevPos = nextPos;
            }

            if (points.Count < 2)
            {
                _immediateMesh.ClearSurfaces();
                return;
            }

            // Smoothly blend the curve start from the player's hand/hold point into the true ballistic arc
            if (_ownerPlayer?.HoldPoint != null && IsInstanceValid(_ownerPlayer.HoldPoint))
            {
                Vector3 handStart = _ownerPlayer.HoldPoint.GlobalPosition;
                const float blendDuration = 0.35f;
                int lastIdx = points.Count - 1;
                for (int i = 0; i < lastIdx; i++)
                {
                    if (times[i] >= blendDuration) break;
                    float u = Mathf.Clamp(times[i] / blendDuration, 0f, 1f);
                    float smooth = u * u * (3f - 2f * u);
                    points[i] = handStart.Lerp(points[i], smooth);
                }
            }

            Vector3 camPos = GetViewport()?.GetCamera3D()?.GlobalPosition ?? originNode.GlobalPosition;

            _immediateMesh.ClearSurfaces();
            _immediateMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);

            // Thick transparent white camera-facing ribbon
            int lastPointIdx = points.Count - 1;
            var leftPts = new Vector3[points.Count];
            var rightPts = new Vector3[points.Count];
            var alphas = new float[points.Count];

            for (int i = 0; i < points.Count; i++)
            {
                Vector3 tangent;
                if (i == 0) tangent = points[1] - points[0];
                else if (i == lastPointIdx) tangent = points[lastPointIdx] - points[lastPointIdx - 1];
                else tangent = points[i + 1] - points[i - 1];

                if (tangent.LengthSquared() < 0.000001f) tangent = forward;
                else tangent = tangent.Normalized();

                Vector3 toCam = camPos - points[i];
                if (toCam.LengthSquared() < 0.000001f) toCam = Vector3.Up;
                else toCam = toCam.Normalized();

                Vector3 side = tangent.Cross(toCam);
                if (side.LengthSquared() < 0.0001f) side = right;
                else side = side.Normalized();

                float frac = (float)i / lastPointIdx;
                float halfW = ArcWidth * 0.5f * Mathf.Lerp(0.45f, 1.0f, Mathf.Clamp(frac * 4f, 0f, 1f));

                leftPts[i] = points[i] - side * halfW;
                rightPts[i] = points[i] + side * halfW;
                alphas[i] = Mathf.Lerp(0.0f, 0.48f, Mathf.Clamp(frac * 5f, 0f, 1f));
            }

            for (int i = 0; i < lastPointIdx; i++)
            {
                Color c0 = new Color(1f, 1f, 1f, alphas[i]);
                Color c1 = new Color(1f, 1f, 1f, alphas[i + 1]);

                _immediateMesh.SurfaceSetColor(c0);
                _immediateMesh.SurfaceAddVertex(leftPts[i]);
                _immediateMesh.SurfaceSetColor(c0);
                _immediateMesh.SurfaceAddVertex(rightPts[i]);
                _immediateMesh.SurfaceSetColor(c1);
                _immediateMesh.SurfaceAddVertex(leftPts[i + 1]);

                _immediateMesh.SurfaceSetColor(c0);
                _immediateMesh.SurfaceAddVertex(rightPts[i]);
                _immediateMesh.SurfaceSetColor(c1);
                _immediateMesh.SurfaceAddVertex(rightPts[i + 1]);
                _immediateMesh.SurfaceSetColor(c1);
                _immediateMesh.SurfaceAddVertex(leftPts[i + 1]);
            }

            // Landing circle indicator (outer ring + faint inner fill disc)
            if (hasHit)
            {
                Vector3 refAxis = Mathf.Abs(hitNormal.Y) < 0.95f ? Vector3.Up : Vector3.Right;
                Vector3 uAxis = hitNormal.Cross(refAxis).Normalized();
                Vector3 vAxis = hitNormal.Cross(uAxis).Normalized();
                Vector3 center = hitPoint + hitNormal * 0.025f;

                const int ringSegments = 32;
                Color fillColor = new Color(1f, 1f, 1f, 0.16f);
                Color ringColor = new Color(1f, 1f, 1f, 0.62f);

                for (int i = 0; i < ringSegments; i++)
                {
                    float a0 = (Mathf.Tau * i) / ringSegments;
                    float a1 = (Mathf.Tau * (i + 1)) / ringSegments;

                    Vector3 dir0 = uAxis * Mathf.Cos(a0) + vAxis * Mathf.Sin(a0);
                    Vector3 dir1 = uAxis * Mathf.Cos(a1) + vAxis * Mathf.Sin(a1);

                    Vector3 inner0 = center + dir0 * LandingRingInnerRadius;
                    Vector3 inner1 = center + dir1 * LandingRingInnerRadius;
                    Vector3 outer0 = center + dir0 * LandingRingOuterRadius;
                    Vector3 outer1 = center + dir1 * LandingRingOuterRadius;

                    // Translucent inner fill disc
                    _immediateMesh.SurfaceSetColor(fillColor);
                    _immediateMesh.SurfaceAddVertex(center);
                    _immediateMesh.SurfaceAddVertex(inner0);
                    _immediateMesh.SurfaceAddVertex(inner1);

                    // Brighter outer ring
                    _immediateMesh.SurfaceSetColor(ringColor);
                    _immediateMesh.SurfaceAddVertex(inner0);
                    _immediateMesh.SurfaceAddVertex(outer0);
                    _immediateMesh.SurfaceAddVertex(inner1);

                    _immediateMesh.SurfaceAddVertex(outer0);
                    _immediateMesh.SurfaceAddVertex(outer1);
                    _immediateMesh.SurfaceAddVertex(inner1);
                }
            }

            _immediateMesh.SurfaceEnd();
        }

        public override void _ExitTree()
        {
            if (_lineMeshInstance != null && IsInstanceValid(_lineMeshInstance))
            {
                _lineMeshInstance.QueueFree();
            }
        }
    }
}
