using Godot;
using System.Collections.Generic;
using Gameplay.Teams;

namespace Gameplay.Characters
{
    /// <summary>
    /// Lightweight physics ragdoll spawned when a player dies and removed on respawn.
    /// Collides only with StaticObjects (layer 1) so live players, doors, and cereal never snag on corpses.
    /// </summary>
    public partial class CharacterRagdoll : RigidBody3D
    {
        private struct LimbSpring
        {
            public int BoneIdx;
            public Quaternion BaseRot;
            public Quaternion Offset;
            public Vector3 AngVel;
            public Vector3 LocalUp;
            public float MaxAngle;
            public float Stiffness;
            public float Damping;
            public float WhipFactor;
        }

        private Skeleton3D _skeleton;
        private readonly List<LimbSpring> _limbs = new();
        private Vector3 _prevVel = Vector3.Zero;
        private float _age = 0f;
        private float _settleTime = 0f;
        private bool _settled = false;

        public static CharacterRagdoll SpawnForPlayer(PlayerCharacter player, Vector3 impulse)
        {
            if (player == null || !IsInstanceValid(player) || !player.IsInsideTree()) return null;

            Node parent = player.GetTree().CurrentScene ?? player.GetParent();
            if (parent == null) return null;

            TeamRole team = player.Team;
            TeamPreset cfg = TeamConfig.Get(team);
            float standHeight = cfg.StandHeight;
            var (modelPath, rawHeight) = HumanoidVisualController.ResolveCharacterModel(team, player.CharacterVariant);
            PackedScene scene = HumanoidVisualController.LoadModelScene(modelPath);
            if (scene == null) return null;

            float scaleFactor = Mathf.Max(standHeight / Mathf.Max(rawHeight, 0.05f), 0.1f);
            float centerY = standHeight * 0.48f;

            var ragdoll = new CharacterRagdoll
            {
                Name = $"Ragdoll_{player.Name}",
                CollisionLayer = 0u,
                CollisionMask = 1u,
                Mass = team == TeamRole.Guard ? 1.8f : 1.0f,
                LinearDamp = 0.55f,
                AngularDamp = 1.65f,
                ContinuousCd = true,
                PhysicsMaterialOverride = new PhysicsMaterial
                {
                    Friction = 0.85f,
                    Bounce = 0.12f
                }
            };

            // Compound body collision so torso, head, and legs settle realistically on floors & stairs
            ragdoll.AddChild(new CollisionShape3D
            {
                Name = "TorsoShape",
                Position = new Vector3(0f, standHeight * 0.04f, 0f),
                Shape = new CapsuleShape3D
                {
                    Radius = cfg.Radius * 0.72f,
                    Height = standHeight * 0.54f
                }
            });
            ragdoll.AddChild(new CollisionShape3D
            {
                Name = "HeadShape",
                Position = new Vector3(0f, standHeight * 0.36f, 0f),
                Shape = new SphereShape3D
                {
                    Radius = cfg.Radius * 0.55f
                }
            });
            ragdoll.AddChild(new CollisionShape3D
            {
                Name = "LegsShape",
                Position = new Vector3(0f, -standHeight * 0.24f, 0f),
                Shape = new CapsuleShape3D
                {
                    Radius = cfg.Radius * 0.62f,
                    Height = standHeight * 0.44f
                }
            });

            var modelPivot = new Node3D
            {
                Name = "ModelPivot",
                Position = new Vector3(0f, -centerY, 0f),
                Scale = Vector3.One * scaleFactor
            };
            ragdoll.AddChild(modelPivot);

            var modelInst = scene.Instantiate<Node3D>();
            modelInst.Name = "HumanoidModel";
            modelInst.Rotation = new Vector3(0f, Mathf.Pi, 0f);
            modelPivot.AddChild(modelInst);

            // Convert artist materials to match the exact matte look, jet-black eyes, and cel outline
            var meshes = new List<MeshInstance3D>();
            CollectMeshes(modelInst, meshes);
            for (int i = 0; i < meshes.Count; i++)
            {
                if (meshes[i].Mesh is ArrayMesh arrMesh)
                {
                    meshes[i].MaterialOverride = null;
                    meshes[i].Layers = 1u;
                    meshes[i].CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
                    CharacterMeshFilter.ConvertArtistMaterials(meshes[i], arrMesh, allowShaderOutline: true);
                }
            }

            // Stop embedded AnimationPlayer so procedural limp spring physics owns the skeleton
            var animPlayer = FindFirst<AnimationPlayer>(modelInst);
            if (animPlayer != null)
            {
                animPlayer.Stop(keepState: true);
                animPlayer.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
            }

            var sk = FindFirst<Skeleton3D>(modelInst);
            var captured = player.GetNodeOrNull<HumanoidVisualController>("VisualRoot")?.CaptureBonePoseRotations();
            if (sk != null && captured != null && captured.Count > 0)
            {
                foreach (var kv in captured)
                {
                    if (kv.Key >= 0 && kv.Key < sk.GetBoneCount())
                    {
                        sk.SetBonePoseRotation(kv.Key, kv.Value);
                    }
                }
            }

            parent.AddChild(ragdoll);
            ragdoll.GlobalPosition = player.GlobalPosition + Vector3.Up * centerY;
            ragdoll.GlobalRotation = new Vector3(0f, player.GlobalRotation.Y, 0f);

            ragdoll.InitLimbSprings(sk);

            Vector3 launch = impulse.LengthSquared() >= 0.25f
                ? impulse
                : (player.GlobalTransform.Basis.Z * 2.2f + Vector3.Up * 1.4f);
            Vector3 carryVel = new Vector3(player.Velocity.X * 0.45f, 0f, player.Velocity.Z * 0.45f);
            ragdoll.LinearVelocity = carryVel + launch;
            ragdoll._prevVel = ragdoll.LinearVelocity;

            Vector3 flatLaunch = new Vector3(launch.X, 0f, launch.Z);
            Vector3 tumbleAxis = Vector3.Up.Cross(flatLaunch);
            if (tumbleAxis.LengthSquared() < 0.001f)
            {
                tumbleAxis = player.GlobalTransform.Basis.X;
            }
            tumbleAxis = tumbleAxis.Normalized();
            ragdoll.AngularVelocity = tumbleAxis * 4.8f + Vector3.Up * (float)GD.RandRange(-2.5, 2.5);

            return ragdoll;
        }

        private void InitLimbSprings(Skeleton3D sk)
        {
            _skeleton = sk;
            _limbs.Clear();
            if (_skeleton == null) return;

            TryAddLimb(new[] { "DEF-spine.02", "spine_02.x" }, maxAngle: 0.45f, stiffness: 10f, damping: 5.5f, whip: 0.14f);
            TryAddLimb(new[] { "DEF-spine.03", "spine_03.x" }, maxAngle: 0.50f, stiffness: 9f, damping: 5.0f, whip: 0.18f);
            TryAddLimb(new[] { "DEF-neck", "neck.x" }, maxAngle: 0.55f, stiffness: 8f, damping: 4.5f, whip: 0.22f);
            TryAddLimb(new[] { "DEF-head", "head.x" }, maxAngle: 0.65f, stiffness: 7f, damping: 4.0f, whip: 0.26f);

            TryAddLimb(new[] { "DEF-upper_arm.L", "arm_stretch.l" }, maxAngle: 1.25f, stiffness: 5f, damping: 3.4f, whip: 0.42f);
            TryAddLimb(new[] { "DEF-upper_arm.R", "arm_stretch.r" }, maxAngle: 1.25f, stiffness: 5f, damping: 3.4f, whip: 0.42f);
            TryAddLimb(new[] { "DEF-forearm.L", "forearm_stretch.l" }, maxAngle: 1.05f, stiffness: 4.5f, damping: 3.2f, whip: 0.36f);
            TryAddLimb(new[] { "DEF-forearm.R", "forearm_stretch.r" }, maxAngle: 1.05f, stiffness: 4.5f, damping: 3.2f, whip: 0.36f);

            TryAddLimb(new[] { "DEF-thigh.L", "thigh_stretch.l" }, maxAngle: 0.85f, stiffness: 7f, damping: 4.4f, whip: 0.25f);
            TryAddLimb(new[] { "DEF-thigh.R", "thigh_stretch.r" }, maxAngle: 0.85f, stiffness: 7f, damping: 4.4f, whip: 0.25f);
            TryAddLimb(new[] { "DEF-shin.L", "leg_stretch.l" }, maxAngle: 0.90f, stiffness: 6f, damping: 4.0f, whip: 0.28f);
            TryAddLimb(new[] { "DEF-shin.R", "leg_stretch.r" }, maxAngle: 0.90f, stiffness: 6f, damping: 4.0f, whip: 0.28f);
        }

        private void TryAddLimb(string[] names, float maxAngle, float stiffness, float damping, float whip)
        {
            int idx = -1;
            for (int i = 0; i < names.Length; i++)
            {
                idx = _skeleton.FindBone(names[i]);
                if (idx >= 0) break;
            }
            if (idx < 0) return;

            Quaternion baseRot = _skeleton.GetBonePoseRotation(idx);
            baseRot = baseRot.LengthSquared() < 0.00001f ? Quaternion.Identity : baseRot.Normalized();
            Vector3 localUp = _skeleton.GetBoneGlobalRest(idx).Basis.Orthonormalized().Inverse() * Vector3.Up;
            if (localUp.LengthSquared() < 0.0001f) localUp = Vector3.Up;

            _limbs.Add(new LimbSpring
            {
                BoneIdx = idx,
                BaseRot = baseRot,
                Offset = Quaternion.Identity,
                AngVel = Vector3.Zero,
                LocalUp = localUp.Normalized(),
                MaxAngle = maxAngle,
                Stiffness = stiffness,
                Damping = damping,
                WhipFactor = whip
            });
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_settled) return;

            float dt = Mathf.Min((float)delta, 0.05f);
            _age += dt;

            Vector3 curVel = LinearVelocity;
            Vector3 accel = (curVel - _prevVel) / Mathf.Max(dt, 0.001f);
            _prevVel = curVel;

            // Convert gravity + body deceleration whip into ragdoll local space to drive limp bone flop
            Basis invBasis = GlobalTransform.Basis.Orthonormalized().Inverse();
            Vector3 localPull = (invBasis * (Vector3.Down * 9.8f - accel * 0.45f));
            if (localPull.Length() > 28f) localPull = localPull.Normalized() * 28f;

            if (_skeleton != null && _limbs.Count > 0)
            {
                for (int i = 0; i < _limbs.Count; i++)
                {
                    LimbSpring limb = _limbs[i];
                    Vector3 curEuler = limb.Offset.GetEuler();

                    Vector3 targetDir = localPull.LengthSquared() > 0.01f ? localPull.Normalized() : Vector3.Down;
                    Vector3 swingTorque = limb.LocalUp.Cross(targetDir) * limb.WhipFactor;
                    Vector3 targetEuler = new Vector3(
                        Mathf.Clamp(swingTorque.X * 1.4f, -limb.MaxAngle, limb.MaxAngle),
                        Mathf.Clamp(swingTorque.Y * 0.5f, -limb.MaxAngle * 0.45f, limb.MaxAngle * 0.45f),
                        Mathf.Clamp(swingTorque.Z * 1.4f, -limb.MaxAngle, limb.MaxAngle));

                    Vector3 springAccel = (targetEuler - curEuler) * limb.Stiffness - limb.AngVel * limb.Damping;
                    limb.AngVel += springAccel * dt;
                    Vector3 nextEuler = curEuler + limb.AngVel * dt;

                    float mag = nextEuler.Length();
                    if (mag > limb.MaxAngle)
                    {
                        nextEuler = nextEuler / mag * limb.MaxAngle;
                        limb.AngVel *= 0.4f;
                    }

                    limb.Offset = Quaternion.FromEuler(nextEuler).Normalized();
                    _skeleton.SetBonePoseRotation(limb.BoneIdx, (limb.BaseRot * limb.Offset).Normalized());
                    _limbs[i] = limb;
                }
            }

            if (_age > 1.8f && curVel.Length() < 0.08f && AngularVelocity.Length() < 0.08f)
            {
                _settleTime += dt;
                if (_settleTime >= 0.45f)
                {
                    Freeze = true;
                    LinearVelocity = Vector3.Zero;
                    AngularVelocity = Vector3.Zero;
                    _settled = true;
                }
            }
            else
            {
                _settleTime = 0f;
            }
        }

        private static void CollectMeshes(Node node, List<MeshInstance3D> dest)
        {
            if (node is MeshInstance3D mesh) dest.Add(mesh);
            foreach (Node ch in node.GetChildren())
            {
                CollectMeshes(ch, dest);
            }
        }

        private static T FindFirst<T>(Node node) where T : Node
        {
            if (node is T hit) return hit;
            foreach (Node ch in node.GetChildren())
            {
                T found = FindFirst<T>(ch);
                if (found != null) return found;
            }
            return null;
        }
    }
}
