using Godot;
using System.Collections.Generic;

namespace Gameplay.Characters
{
    public readonly struct ArtistMaterialSlot
    {
        public readonly int SurfaceIndex;
        public readonly Material Material;
        public readonly ShaderMaterial CelMaterial;
        public readonly StandardMaterial3D BlackMaterial;
        public readonly ShaderMaterial OutlinePass;
        public readonly Color OriginalAlbedo;
        public readonly bool IsBlackInk;

        public ArtistMaterialSlot(
            int surfaceIndex,
            Material material,
            ShaderMaterial celMaterial,
            StandardMaterial3D blackMaterial,
            ShaderMaterial outlinePass,
            Color originalAlbedo,
            bool isBlackInk)
        {
            SurfaceIndex = surfaceIndex;
            Material = material;
            CelMaterial = celMaterial;
            BlackMaterial = blackMaterial;
            OutlinePass = outlinePass;
            OriginalAlbedo = originalAlbedo;
            IsBlackInk = isBlackInk;
        }

        public void ApplyAppearance(Color combatColor, bool hasCombatTint, float alpha, Shader opaqueCelShader, Shader fadeCelShader)
        {
            bool fading = alpha < 0.995f;
            if (IsBlackInk && BlackMaterial != null)
            {
                BlackMaterial.Transparency = fading
                    ? BaseMaterial3D.TransparencyEnum.Alpha
                    : BaseMaterial3D.TransparencyEnum.Disabled;
                BlackMaterial.AlbedoColor = new Color(0.015f, 0.015f, 0.02f, alpha);
                return;
            }

            if (CelMaterial != null)
            {
                Shader targetShader = fading ? fadeCelShader : opaqueCelShader;
                if (targetShader != null && CelMaterial.Shader != targetShader)
                {
                    CelMaterial.Shader = targetShader;
                }
                // Detach outline NextPass while fading in HideSpot so no ghost outline floats over smoke
                CelMaterial.NextPass = fading ? null : OutlinePass;

                Color tinted = hasCombatTint ? OriginalAlbedo.Lerp(combatColor, 0.48f) : OriginalAlbedo;
                CelMaterial.SetShaderParameter("albedo_color", new Color(tinted.R, tinted.G, tinted.B, 1.0f));
                CelMaterial.SetShaderParameter("emission_color", hasCombatTint ? new Vector3(combatColor.R, combatColor.G, combatColor.B) : new Vector3(OriginalAlbedo.R, OriginalAlbedo.G, OriginalAlbedo.B));
                CelMaterial.SetShaderParameter("emission_strength", hasCombatTint ? 0.30f : 0.04f);
                if (fading)
                {
                    CelMaterial.SetShaderParameter("alpha_fade", alpha);
                }
            }
        }
    }

    public static class CharacterMeshFilter
    {
        private static readonly Dictionary<string, ArrayMesh> _meshCache = new();
        private static Shader _celShader;
        private static Shader _celFadeShader;
        private static Shader _outlineShader;

        public static Shader OpaqueCelShader => _celShader ??= ResourceLoader.Load<Shader>("res://Scripts/Shaders/CelShading.gdshader");
        public static Shader FadeCelShader => _celFadeShader ??= ResourceLoader.Load<Shader>("res://Scripts/Shaders/CelShadingFade.gdshader");
        public static Shader OutlineShader => _outlineShader ??= ResourceLoader.Load<Shader>("res://Scripts/Shaders/CelOutline.gdshader");

        public static List<ArtistMaterialSlot> ConvertArtistMaterials(MeshInstance3D meshInst, ArrayMesh sourceMesh, bool allowShaderOutline = true)
        {
            var result = new List<ArtistMaterialSlot>();
            if (meshInst == null || sourceMesh == null) return result;

            int surfCount = sourceMesh.GetSurfaceCount();

            // Pre-scan 'Black' triangle count: Sibil/Abroo already carry an ~8.5k-tri baked Solidify outline shell + black eyes,
            // while Girl/Boy only carry eyes/details (< 700 tris) and need an inverted-hull CelOutline NextPass.
            int blackTriCount = 0;
            for (int s = 0; s < surfCount; s++)
            {
                Material raw = sourceMesh.SurfaceGetMaterial(s);
                string nm = (raw?.ResourceName ?? "").ToLowerInvariant();
                if (nm == "black" || nm.Contains("outline"))
                {
                    blackTriCount += GetSurfaceTriangleCount(sourceMesh, s);
                }
            }
            bool needsShaderOutline = allowShaderOutline && blackTriCount < 2500;

            Shader cel = OpaqueCelShader;
            Shader outline = needsShaderOutline ? OutlineShader : null;

            for (int s = 0; s < surfCount; s++)
            {
                Material rawMat = sourceMesh.SurfaceGetMaterial(s);
                string matName = (rawMat?.ResourceName ?? "").ToLowerInvariant();
                bool isBlackMat = matName == "black" || matName.Contains("outline");

                if (isBlackMat)
                {
                    // Fix missing black eyes & baked Solidify outline: glTF exports 'Black' with no baseColorFactor (Godot defaults it to white!)
                    var blackMat = new StandardMaterial3D
                    {
                        AlbedoColor = new Color(0.015f, 0.015f, 0.02f, 1.0f),
                        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                        Roughness = 1.0f,
                        Metallic = 0.0f,
                        CullMode = BaseMaterial3D.CullModeEnum.Back,
                        Transparency = BaseMaterial3D.TransparencyEnum.Disabled
                    };
                    meshInst.SetSurfaceOverrideMaterial(s, blackMat);
                    result.Add(new ArtistMaterialSlot(s, blackMat, null, blackMat, null, blackMat.AlbedoColor, isBlackInk: true));
                    continue;
                }

                // Extract true painted color from emissiveFactor when glTF left baseColorFactor near-black
                StandardMaterial3D origStd = rawMat as StandardMaterial3D;
                Color baseCol = origStd != null ? origStd.AlbedoColor : new Color(0.85f, 0.85f, 0.85f, 1.0f);
                bool albedoNearBlack = baseCol.R < 0.03f && baseCol.G < 0.03f && baseCol.B < 0.03f;

                if (albedoNearBlack && origStd != null && origStd.EmissionEnabled)
                {
                    Color em = origStd.Emission;
                    if (em.R > 0.01f || em.G > 0.01f || em.B > 0.01f)
                    {
                        baseCol = new Color(em.R, em.G, em.B, 1.0f);
                    }
                }

                if (cel != null)
                {
                    ShaderMaterial outlinePass = null;
                    if (outline != null)
                    {
                        outlinePass = new ShaderMaterial { Shader = outline };
                        outlinePass.SetShaderParameter("outline_color", new Color(0.015f, 0.015f, 0.02f, 1.0f));
                        outlinePass.SetShaderParameter("outline_width", 0.0038f);
                    }

                    var celMat = new ShaderMaterial { Shader = cel, NextPass = outlinePass };
                    celMat.SetShaderParameter("albedo_color", new Color(baseCol.R, baseCol.G, baseCol.B, 1.0f));
                    if (origStd != null && origStd.AlbedoTexture != null)
                    {
                        celMat.SetShaderParameter("use_texture", true);
                        celMat.SetShaderParameter("albedo_texture", origStd.AlbedoTexture);
                    }
                    else
                    {
                        celMat.SetShaderParameter("use_texture", false);
                    }
                    celMat.SetShaderParameter("emission_color", new Vector3(baseCol.R, baseCol.G, baseCol.B));
                    celMat.SetShaderParameter("emission_strength", 0.04f);
                    celMat.SetShaderParameter("shadow_threshold", 0.06f);
                    celMat.SetShaderParameter("mid_threshold", 0.52f);
                    celMat.SetShaderParameter("band_smoothness", 0.04f);
                    celMat.SetShaderParameter("shadow_tint", new Color(0.45f, 0.43f, 0.56f));
                    celMat.SetShaderParameter("specular_strength", 0.14f);
                    celMat.SetShaderParameter("rim_strength", 0.22f);
                    celMat.SetShaderParameter("rim_threshold", 0.65f);

                    meshInst.SetSurfaceOverrideMaterial(s, celMat);
                    result.Add(new ArtistMaterialSlot(s, celMat, celMat, null, outlinePass, baseCol, isBlackInk: false));
                }
                else
                {
                    StandardMaterial3D fallback = origStd != null ? (StandardMaterial3D)origStd.Duplicate() : new StandardMaterial3D();
                    fallback.AlbedoColor = baseCol;
                    fallback.CullMode = BaseMaterial3D.CullModeEnum.Back;
                    meshInst.SetSurfaceOverrideMaterial(s, fallback);
                    result.Add(new ArtistMaterialSlot(s, fallback, null, null, null, baseCol, isBlackInk: false));
                }
            }

            return result;
        }

        private static int GetSurfaceTriangleCount(ArrayMesh mesh, int surfaceIdx)
        {
            if (mesh.SurfaceGetPrimitiveType(surfaceIdx) != Mesh.PrimitiveType.Triangles) return 0;
            Godot.Collections.Array arrays = mesh.SurfaceGetArrays(surfaceIdx);
            if (arrays == null || arrays.Count <= (int)Mesh.ArrayType.Index) return 0;
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            return indices != null ? indices.Length / 3 : 0;
        }

        public static ArrayMesh GetFilteredMesh(string modelPath, ArrayMesh src, Skeleton3D sk, bool armsOnly)
        {
            if (src == null || sk == null) return src;
            string key = $"{modelPath}|{(armsOnly ? "ARMS" : "LOWER")}";
            if (_meshCache.TryGetValue(key, out ArrayMesh cached) && GodotObject.IsInstanceValid(cached))
            {
                return cached;
            }

            var armBones = new HashSet<int>();
            var upperHideBones = new HashSet<int>();
            int boneCount = sk.GetBoneCount();
            for (int b = 0; b < boneCount; b++)
            {
                string bn = sk.GetBoneName(b).ToLowerInvariant();
                bool isArm = bn.Contains("arm_stretch") || bn.Contains("arm_twist")
                    || bn.Contains("forearm") || bn.Contains("hand.")
                    || bn.Contains("middle") || bn.Contains("ring")
                    || bn.Contains("pinky") || bn.Contains("thumb");
                if (isArm)
                {
                    armBones.Add(b);
                    upperHideBones.Add(b);
                }
                else if (bn == "head.x" || bn == "neck.x" || bn == "shoulder.l" || bn == "shoulder.r"
                    || bn == "spine_01.x" || bn == "spine_02.x" || bn == "spine_03.x" || bn == "root.x")
                {
                    upperHideBones.Add(b);
                }
            }

            HashSet<int> targetSet = armsOnly ? armBones : upperHideBones;
            var outMesh = new ArrayMesh();

            int surfCount = src.GetSurfaceCount();
            for (int s = 0; s < surfCount; s++)
            {
                if (src.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles) continue;
                Godot.Collections.Array arrays = src.SurfaceGetArrays(s);
                if (arrays == null || arrays.Count <= (int)Mesh.ArrayType.Index) continue;

                var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                var bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
                var weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();

                if (verts.Length == 0 || indices.Length < 3 || bones.Length == 0 || weights.Length == 0)
                {
                    continue;
                }

                int bpv = bones.Length / verts.Length;
                if (bpv <= 0) continue;

                var keptIndices = new List<int>(indices.Length / 2);
                for (int t = 0; t + 2 < indices.Length; t += 3)
                {
                    int i0 = indices[t];
                    int i1 = indices[t + 1];
                    int i2 = indices[t + 2];

                    if (armsOnly)
                    {
                        int hits = 0;
                        if (CalcBoneSetWeight(i0, bpv, bones, weights, targetSet) >= 0.42f) hits++;
                        if (CalcBoneSetWeight(i1, bpv, bones, weights, targetSet) >= 0.42f) hits++;
                        if (CalcBoneSetWeight(i2, bpv, bones, weights, targetSet) >= 0.42f) hits++;
                        if (hits >= 2)
                        {
                            keptIndices.Add(i0);
                            keptIndices.Add(i1);
                            keptIndices.Add(i2);
                        }
                    }
                    else
                    {
                        bool anyUpper = CalcBoneSetWeight(i0, bpv, bones, weights, targetSet) >= 0.15f
                            || CalcBoneSetWeight(i1, bpv, bones, weights, targetSet) >= 0.15f
                            || CalcBoneSetWeight(i2, bpv, bones, weights, targetSet) >= 0.15f;
                        if (!anyUpper)
                        {
                            keptIndices.Add(i0);
                            keptIndices.Add(i1);
                            keptIndices.Add(i2);
                        }
                    }
                }

                if (keptIndices.Count < 3) continue;

                var newArrays = arrays.Duplicate();
                newArrays[(int)Mesh.ArrayType.Index] = keptIndices.ToArray();
                int outIdx = outMesh.GetSurfaceCount();
                outMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, newArrays);

                Material mat = src.SurfaceGetMaterial(s);
                if (mat != null)
                {
                    outMesh.SurfaceSetMaterial(outIdx, mat);
                }
                string sName = src.SurfaceGetName(s);
                if (!string.IsNullOrEmpty(sName))
                {
                    outMesh.SurfaceSetName(outIdx, sName);
                }
            }

            if (outMesh.GetSurfaceCount() == 0)
            {
                return src;
            }

            _meshCache[key] = outMesh;
            return outMesh;
        }

        private static float CalcBoneSetWeight(int vertIdx, int bpv, int[] bones, float[] weights, HashSet<int> set)
        {
            float sum = 0f;
            int baseIdx = vertIdx * bpv;
            for (int k = 0; k < bpv; k++)
            {
                if (set.Contains(bones[baseIdx + k]))
                {
                    sum += weights[baseIdx + k];
                }
            }
            return sum;
        }

        public static void EnsureGuardIdleAnimation(AnimationPlayer ap, Skeleton3D sk)
        {
            if (ap == null || sk == null || ap.HasAnimation("Idle")) return;

            AnimationLibrary lib = ap.HasAnimationLibrary("") ? ap.GetAnimationLibrary("") : null;
            if (lib == null)
            {
                lib = new AnimationLibrary();
                ap.AddAnimationLibrary("", lib);
            }

            string skPath = ap.GetNode(ap.RootNode).GetPathTo(sk).ToString();
            var anim = new Animation
            {
                Length = 2.0f,
                LoopMode = Animation.LoopModeEnum.Linear
            };

            var keyedBones = new HashSet<int>();
            bool hasRef = ap.HasAnimation("Jog");
            Animation refAnim = hasRef ? ap.GetAnimation("Jog") : null;

            AddRelaxedBoneTrack(anim, skPath, sk, refAnim, "root.x", Quaternion.Identity, keyedBones);
            AddRelaxedBoneTrack(anim, skPath, sk, refAnim, "thigh_stretch.l", Quaternion.Identity, keyedBones);
            AddRelaxedBoneTrack(anim, skPath, sk, refAnim, "thigh_stretch.r", Quaternion.Identity, keyedBones);
            AddRelaxedBoneTrack(anim, skPath, sk, refAnim, "leg_stretch.l", Quaternion.Identity, keyedBones);
            AddRelaxedBoneTrack(anim, skPath, sk, refAnim, "leg_stretch.r", Quaternion.Identity, keyedBones);
            AddRelaxedBoneTrack(anim, skPath, sk, refAnim, "foot.l", Quaternion.Identity, keyedBones);
            AddRelaxedBoneTrack(anim, skPath, sk, refAnim, "foot.r", Quaternion.Identity, keyedBones);

            AddBreathingTrack(anim, skPath, sk, "spine_02.x", new Vector3(0.025f, 0f, 0f), keyedBones);
            AddBreathingTrack(anim, skPath, sk, "spine_03.x", new Vector3(0.02f, 0f, 0f), keyedBones);

            AddLoweredArmTrack(anim, skPath, sk, "arm_stretch.l", isLeft: true, angleDeg: 74f, keyedBones);
            AddLoweredArmTrack(anim, skPath, sk, "arm_stretch.r", isLeft: false, angleDeg: 74f, keyedBones);
            AddRelaxedElbowTrack(anim, skPath, sk, "forearm_stretch.l", isLeft: true, keyedBones);
            AddRelaxedElbowTrack(anim, skPath, sk, "forearm_stretch.r", isLeft: false, keyedBones);

            string[] curlBones = { "middle1.l", "middle2.l", "ring1.l", "ring2.l", "pinky1.l", "pinky2.l",
                                   "middle1.r", "middle2.r", "ring1.r", "ring2.r", "pinky1.r", "pinky2.r" };
            for (int i = 0; i < curlBones.Length; i++)
            {
                AddFingerCurlTrack(anim, skPath, sk, curlBones[i], -0.35f, keyedBones);
            }
            string[] tipCurlBones = { "middle3.l", "ring3.l", "pinky3.l",
                                      "middle3.r", "ring3.r", "pinky3.r" };
            for (int i = 0; i < tipCurlBones.Length; i++)
            {
                AddFingerCurlTrack(anim, skPath, sk, tipCurlBones[i], -0.25f, keyedBones);
            }

            int boneCount = sk.GetBoneCount();
            for (int b = 0; b < boneCount; b++)
            {
                if (keyedBones.Contains(b)) continue;
                Quaternion restRot = sk.GetBoneRest(b).Basis.Orthonormalized().GetRotationQuaternion().Normalized();
                int t = anim.AddTrack(Animation.TrackType.Rotation3D);
                anim.TrackSetPath(t, $"{skPath}:{sk.GetBoneName(b)}");
                anim.RotationTrackInsertKey(t, 0.0, restRot);
                anim.RotationTrackInsertKey(t, 1.0, restRot);
                anim.RotationTrackInsertKey(t, 2.0, restRot);
            }

            lib.AddAnimation("Idle", anim);
        }

        private static void AddRelaxedBoneTrack(Animation anim, string skPath, Skeleton3D sk, Animation refAnim, string boneName, Quaternion fallbackOffset, HashSet<int> keyedBones)
        {
            int idx = sk.FindBone(boneName);
            if (idx < 0) return;
            keyedBones.Add(idx);
            Quaternion restRot = sk.GetBoneRest(idx).Basis.Orthonormalized().GetRotationQuaternion().Normalized();
            Quaternion q = (restRot * fallbackOffset).Normalized();
            int t = anim.AddTrack(Animation.TrackType.Rotation3D);
            anim.TrackSetPath(t, $"{skPath}:{boneName}");
            anim.RotationTrackInsertKey(t, 0.0, q);
            anim.RotationTrackInsertKey(t, 1.0, q);
            anim.RotationTrackInsertKey(t, 2.0, q);
        }

        private static void AddBreathingTrack(Animation anim, string skPath, Skeleton3D sk, string boneName, Vector3 eulerDelta, HashSet<int> keyedBones)
        {
            int idx = sk.FindBone(boneName);
            if (idx < 0) return;
            keyedBones.Add(idx);
            Quaternion restRot = sk.GetBoneRest(idx).Basis.Orthonormalized().GetRotationQuaternion().Normalized();
            Quaternion qMid = (restRot * Quaternion.FromEuler(eulerDelta)).Normalized();
            int t = anim.AddTrack(Animation.TrackType.Rotation3D);
            anim.TrackSetPath(t, $"{skPath}:{boneName}");
            anim.RotationTrackInsertKey(t, 0.0, restRot);
            anim.RotationTrackInsertKey(t, 1.0, qMid);
            anim.RotationTrackInsertKey(t, 2.0, restRot);
        }

        private static void AddLoweredArmTrack(Animation anim, string skPath, Skeleton3D sk, string boneName, bool isLeft, float angleDeg, HashSet<int> keyedBones)
        {
            int idx = sk.FindBone(boneName);
            if (idx < 0) return;
            keyedBones.Add(idx);
            Transform3D globalRest = sk.GetBoneGlobalRest(idx);
            Transform3D localRest = sk.GetBoneRest(idx);
            Basis parentGlobal = globalRest.Basis.Orthonormalized() * localRest.Basis.Orthonormalized().Inverse();
            Vector3 boneDir = (globalRest.Basis.Orthonormalized() * Vector3.Up).Normalized();
            Quaternion deltaGlobal = new Quaternion(boneDir, (Vector3.Down + (isLeft ? Vector3.Right : Vector3.Left) * 0.16f).Normalized()).Normalized();
            if (isLeft && boneDir.X < 0f)
                deltaGlobal = new Quaternion(boneDir, (Vector3.Down + Vector3.Left * 0.16f).Normalized()).Normalized();
            else if (!isLeft && boneDir.X > 0f)
                deltaGlobal = new Quaternion(boneDir, (Vector3.Down + Vector3.Right * 0.16f).Normalized()).Normalized();

            Basis desiredGlobal = new Basis(deltaGlobal) * globalRest.Basis.Orthonormalized();
            Basis desiredLocal = (parentGlobal.Inverse() * desiredGlobal).Orthonormalized();
            Quaternion q = desiredLocal.GetRotationQuaternion().Normalized();
            Quaternion qBreath = (q * Quaternion.FromEuler(new Vector3(0.02f, 0f, isLeft ? -0.02f : 0.02f))).Normalized();

            int t = anim.AddTrack(Animation.TrackType.Rotation3D);
            anim.TrackSetPath(t, $"{skPath}:{boneName}");
            anim.RotationTrackInsertKey(t, 0.0, q);
            anim.RotationTrackInsertKey(t, 1.0, qBreath);
            anim.RotationTrackInsertKey(t, 2.0, q);
        }

        private static void AddRelaxedElbowTrack(Animation anim, string skPath, Skeleton3D sk, string boneName, bool isLeft, HashSet<int> keyedBones)
        {
            int idx = sk.FindBone(boneName);
            if (idx < 0) return;
            keyedBones.Add(idx);
            Quaternion restRot = sk.GetBoneRest(idx).Basis.Orthonormalized().GetRotationQuaternion().Normalized();
            Quaternion q = (restRot * Quaternion.FromEuler(new Vector3(0.22f, 0f, 0f))).Normalized();
            int t = anim.AddTrack(Animation.TrackType.Rotation3D);
            anim.TrackSetPath(t, $"{skPath}:{boneName}");
            anim.RotationTrackInsertKey(t, 0.0, q);
            anim.RotationTrackInsertKey(t, 1.0, q);
            anim.RotationTrackInsertKey(t, 2.0, q);
        }

        private static void AddFingerCurlTrack(Animation anim, string skPath, Skeleton3D sk, string boneName, float curlRad, HashSet<int> keyedBones)
        {
            int idx = sk.FindBone(boneName);
            if (idx < 0) return;
            keyedBones.Add(idx);
            Quaternion restRot = sk.GetBoneRest(idx).Basis.Orthonormalized().GetRotationQuaternion().Normalized();
            Quaternion q = (restRot * Quaternion.FromEuler(new Vector3(curlRad, 0f, 0f))).Normalized();
            int t = anim.AddTrack(Animation.TrackType.Rotation3D);
            anim.TrackSetPath(t, $"{skPath}:{boneName}");
            anim.RotationTrackInsertKey(t, 0.0, q);
            anim.RotationTrackInsertKey(t, 2.0, q);
        }
    }
}
