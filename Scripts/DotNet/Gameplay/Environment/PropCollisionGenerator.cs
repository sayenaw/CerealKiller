using Godot;
using System;

namespace Gameplay.Environment
{
    public static class PropCollisionGenerator
    {
        public static int LastGeneratedCount { get; private set; } = 0;

        private static readonly string[] SkipExactSubtrees =
        {
            "Players", "Dummies", "Spawns", "Lights", "AssetPalette_CopyFromHere",
            "WonkaPipes", "WallBanners", "WallTrimBands", "CerealArtifact"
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
            if (levelRoot == null) return 0;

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

            if (LastGeneratedCount > 0)
            {
                GD.Print($"[PropCollisionGenerator] Generated {LastGeneratedCount} trimesh collider(s) (staircases skipped).");
            }
            return LastGeneratedCount;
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
