using Godot;
using System;
using System.Collections.Generic;
using Gameplay.Characters;
using Gameplay.Testing;

namespace Gameplay.Environment
{
    public static class CelShadingApplier
    {
        private static Shader _celShader;
        private static readonly Dictionary<ulong, ShaderMaterial> _materialCache = new();
        public static int LastConvertedCount { get; private set; } = 0;

        public static int ApplyToScene(Node root)
        {
            LastConvertedCount = 0;
            if (root == null) return 0;

            _celShader ??= ResourceLoader.Load<Shader>("res://Scripts/Shaders/CelShading.gdshader");
            if (_celShader == null) return 0;

            _materialCache.Clear();
            ApplyRecursive(root);
            GD.Print($"[CelShadingApplier] Converted {LastConvertedCount} environment material slot(s) to cel shading.");
            return LastConvertedCount;
        }

        private static bool ShouldSkipNode(Node node)
        {
            if (node is PlayerCharacter || node is DummyPlayer || node is HumanoidVisualController || node is FirstPersonCombatAnimator)
            {
                return true;
            }
            if (node is CpuParticles3D || node is GpuParticles3D || node is Label3D)
            {
                return true;
            }

            string name = node.Name.ToString();
            if (string.Equals(name, "VisualRoot", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "FirstPersonHands", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "GuidePipes", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "WonkaPipes", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("GuidePipe_", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "StatusLedMesh", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "IntakeChamber", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "GroundSmoke", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "GroundSmokeBase", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private static void ApplyRecursive(Node node)
        {
            if (ShouldSkipNode(node)) return;

            if (node is MeshInstance3D meshInst && meshInst.Mesh != null)
            {
                ConvertMeshInstance(meshInst);
            }
            else if (node is CsgBox3D csgBox)
            {
                if (csgBox.Material is StandardMaterial3D std && IsEligible(std))
                {
                    csgBox.Material = GetOrCreateCelMaterial(std);
                    LastConvertedCount++;
                }
            }
            else if (node is CsgCylinder3D csgCyl)
            {
                if (csgCyl.Material is StandardMaterial3D std && IsEligible(std))
                {
                    csgCyl.Material = GetOrCreateCelMaterial(std);
                    LastConvertedCount++;
                }
            }
            else if (node is CsgSphere3D csgSph)
            {
                if (csgSph.Material is StandardMaterial3D std && IsEligible(std))
                {
                    csgSph.Material = GetOrCreateCelMaterial(std);
                    LastConvertedCount++;
                }
            }
            else if (node is CsgMesh3D csgMesh)
            {
                if (csgMesh.Material is StandardMaterial3D std && IsEligible(std))
                {
                    csgMesh.Material = GetOrCreateCelMaterial(std);
                    LastConvertedCount++;
                }
            }

            foreach (Node child in node.GetChildren())
            {
                ApplyRecursive(child);
            }
        }

        private static void ConvertMeshInstance(MeshInstance3D meshInst)
        {
            if (meshInst.MaterialOverride is ShaderMaterial) return;
            if (meshInst.MaterialOverride is StandardMaterial3D overStd)
            {
                if (IsEligible(overStd))
                {
                    meshInst.MaterialOverride = GetOrCreateCelMaterial(overStd);
                    LastConvertedCount++;
                }
                return;
            }

            int surfCount = meshInst.Mesh.GetSurfaceCount();
            for (int s = 0; s < surfCount; s++)
            {
                Material active = meshInst.GetActiveMaterial(s);
                if (active is StandardMaterial3D std && IsEligible(std))
                {
                    meshInst.SetSurfaceOverrideMaterial(s, GetOrCreateCelMaterial(std));
                    LastConvertedCount++;
                }
            }
        }

        private static bool IsEligible(StandardMaterial3D std)
        {
            if (std == null) return false;
            if (std.Transparency != BaseMaterial3D.TransparencyEnum.Disabled) return false;
            if (std.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded) return false;
            if (std.EmissionEnabled && std.EmissionEnergyMultiplier >= 0.5f) return false;
            return true;
        }

        private static ShaderMaterial GetOrCreateCelMaterial(StandardMaterial3D std)
        {
            ulong id = std.GetInstanceId();
            if (_materialCache.TryGetValue(id, out ShaderMaterial cached) && GodotObject.IsInstanceValid(cached))
            {
                return cached;
            }

            var mat = new ShaderMaterial { Shader = _celShader };
            mat.SetShaderParameter("albedo_color", std.AlbedoColor);
            if (std.AlbedoTexture != null)
            {
                mat.SetShaderParameter("use_texture", true);
                mat.SetShaderParameter("albedo_texture", std.AlbedoTexture);
            }
            else
            {
                mat.SetShaderParameter("use_texture", false);
            }
            mat.SetShaderParameter("uv_scale", std.Uv1Scale);

            if (std.EmissionEnabled && std.EmissionEnergyMultiplier > 0.001f)
            {
                mat.SetShaderParameter("emission_color", new Vector3(std.Emission.R, std.Emission.G, std.Emission.B));
                mat.SetShaderParameter("emission_strength", Mathf.Min(std.EmissionEnergyMultiplier, 0.35f));
            }
            else
            {
                mat.SetShaderParameter("emission_color", Vector3.Zero);
                mat.SetShaderParameter("emission_strength", 0.0f);
            }

            // Balanced environment cel settings
            mat.SetShaderParameter("shadow_threshold", 0.05f);
            mat.SetShaderParameter("mid_threshold", 0.50f);
            mat.SetShaderParameter("band_smoothness", 0.06f);
            mat.SetShaderParameter("shadow_tint", new Color(0.50f, 0.48f, 0.60f));
            mat.SetShaderParameter("specular_strength", 0.10f);
            mat.SetShaderParameter("rim_strength", 0.12f);
            mat.SetShaderParameter("rim_threshold", 0.68f);

            _materialCache[id] = mat;
            return mat;
        }
    }
}
