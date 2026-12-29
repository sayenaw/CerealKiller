using Godot;
using System;
using System.Collections.Generic;

namespace Gameplay.Environment
{
    public static class PropCollisionGenerator
    {
        public static int LastGeneratedCount { get; private set; } = 0;
        public static int LastStairRampCount { get; private set; } = 0;

        private static readonly string[] SkipExactSubtrees =
        {
            "Players", "Dummies", "Spawns", "Lights", "AssetPalette_CopyFromHere",
            "WonkaPipes", "WallBanners", "WallTrimBands", "CerealArtifact", "GuidePipes"
        };

        private static readonly string[] SkipNamePrefixes =
        {
            "HideSpot", "ExitZone", "SecurityCamera", "HackableDoor", "SecurityTerminal", "Transporter"
        };

        private static readonly string[] SkipKeywords =
        {
            "stair", "rug", "carpet", "pictureframe", "banner", "arrow", "coin", "guidepipe", "label", "light"
        };

        public static int EnsurePropCollisions(Node levelRoot)
        {
            LastGeneratedCount = 0;
            LastStairRampCount = 0;
            if (levelRoot == null) return 0;

            LastStairRampCount = EnsureInvisibleStairGroundColliders(levelRoot);

            Node props = levelRoot.GetNodeOrNull("Props");
            if (props != null)
            {
                LastGeneratedCount += ProcessContainer(props);
            }

            Node decor = levelRoot.GetNodeOrNull("Environment/FactoryDecor");
            if (decor != null)
            {
                LastGeneratedCount += ProcessContainer(decor);
            }

            if (LastGeneratedCount > 0 || LastStairRampCount > 0)
            {
                GD.Print($"[PropCollisionGenerator] Generated {LastGeneratedCount} trimesh collider(s) and {LastStairRampCount} invisible stair ramp collider(s).");
            }
            return LastGeneratedCount;
        }

        public static int EnsureInvisibleStairGroundColliders(Node levelRoot)
        {
            if (levelRoot == null) return 0;

            var found = new List<CsgBox3D>();
            FindStairGroundBoxes(levelRoot, found);

            int created = 0;
            for (int i = 0; i < found.Count; i++)
            {
                CsgBox3D box = found[i];
                Node parent = box.GetParent();
                if (parent == null) continue;

                string colName = box.Name + "_RampCollider";
                if (parent.GetNodeOrNull(colName) != null) continue;

                // Keep solid walkable collision even while the visual CSGBox3D is hidden (Visible = false)
                box.UseCollision = false;

                var body = new StaticBody3D
                {
                    Name = colName,
                    Transform = box.Transform
                };
                body.AddToGroup("Stairs");

                Vector3 sz = box.Size;
                // Thicken ultra-thin slabs (e.g. 0.014m) so fast sprinting never tunnels through
                float thickZ = Mathf.Max(sz.Z, 0.16f);
                var shape = new BoxShape3D
                {
                    Size = new Vector3(Mathf.Max(sz.X, 0.12f), Mathf.Max(sz.Y, 0.12f), thickZ)
                };
                var colShape = new CollisionShape3D
                {
                    Name = "CollisionShape3D",
                    Shape = shape
                };
                body.AddChild(colShape);

                // Defer safe insertion if called during scene _Ready()
                parent.AddChild(body);
                if (box.IsInsideTree())
                {
                    body.GlobalTransform = box.GlobalTransform;
                }
                created++;
            }

            return created;
        }

        private static void FindStairGroundBoxes(Node node, List<CsgBox3D> dest)
        {
            if (node is CsgBox3D csg)
            {
                string lower = csg.Name.ToString().ToLowerInvariant();
                if (lower.Contains("stair ground"))
                {
                    dest.Add(csg);
                }
            }

            foreach (Node child in node.GetChildren())
            {
                FindStairGroundBoxes(child, dest);
            }
        }

        private static int ProcessContainer(Node container)
        {
            int count = 0;
            foreach (Node child in container.GetChildren())
            {
                if (ShouldSkipSubtree(child)) continue;
                if (HasCollisionObjectRecursive(child)) continue;
                count += GenerateForSubtree(child);
            }
            return count;
        }

        private static int GenerateForSubtree(Node node)
        {
            if (ShouldSkipSubtree(node)) return 0;

            int count = 0;
            if (node is MeshInstance3D meshInst && meshInst.Visible && meshInst.Mesh != null && meshInst.Mesh.GetSurfaceCount() > 0)
            {
                meshInst.CreateTrimeshCollision();
                count++;
                return count;
            }

            foreach (Node child in node.GetChildren())
            {
                count += GenerateForSubtree(child);
            }
            return count;
        }

        private static bool HasCollisionObjectRecursive(Node node)
        {
            if (node is CollisionObject3D) return true;
            foreach (Node child in node.GetChildren())
            {
                if (HasCollisionObjectRecursive(child)) return true;
            }
            return false;
        }

        public static bool ShouldSkipSubtree(Node node)
        {
            string name = node.Name.ToString();
            string lowerName = name.ToLowerInvariant();
            string lowerScene = (node.SceneFilePath ?? "").ToLowerInvariant();

            foreach (string exact in SkipExactSubtrees)
            {
                if (string.Equals(name, exact, StringComparison.OrdinalIgnoreCase)) return true;
            }

            foreach (string prefix in SkipNamePrefixes)
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }

            foreach (string kw in SkipKeywords)
            {
                if (lowerName.Contains(kw) || lowerScene.Contains(kw)) return true;
            }

            return false;
        }
    }
}
