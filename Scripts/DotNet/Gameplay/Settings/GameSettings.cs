using Godot;
using System;

namespace Gameplay.Settings
{
    public static class GameSettings
    {
        private const string ConfigPath = "user://settings.cfg";

        public static readonly Vector2I[] Resolutions =
        {
            new(1280, 720),
            new(1600, 900),
            new(1920, 1080),
            new(2560, 1440)
        };

        // Video
        public static int ResolutionIndex { get; set; } = 0;
        public static int WindowMode { get; set; } = 0; // 0=Windowed, 1=Fullscreen, 2=Borderless
        public static int GraphicsQuality { get; set; } = 1; // 0=Low (AMD Safe/Fastest), 1=Medium, 2=High
        public static bool VSyncEnabled { get; set; } = false;
        public static float Fov { get; set; } = 75f;
        public static float CameraShakeScale { get; set; } = 1.0f;

        // Controls
        public static float MouseSensitivity { get; set; } = 0.002f;

        // Audio
        public static float MasterVolume { get; set; } = 0.85f;
        public static float SfxVolume { get; set; } = 0.85f;
        public static float AmbientVolume { get; set; } = 0.70f;
        public static float VoiceVolume { get; set; } = 1.0f;

        // Voice / Mic
        public static bool VoiceEnabled { get; set; } = true;
        public static bool PushToTalk { get; set; } = false;
        public static string MicDevice { get; set; } = "Default";
        public static float MicGain { get; set; } = 1.0f;
        public static float MicThreshold { get; set; } = 0.02f;

        public static event Action SettingsChanged;

        private static bool _loaded = false;

        public static void EnsureLoaded()
        {
            if (!_loaded) Load();
        }

        public static void ResetDefaults()
        {
            ResolutionIndex = 0;
            WindowMode = 0;
            GraphicsQuality = 1;
            VSyncEnabled = false;
            Fov = 75f;
            CameraShakeScale = 1.0f;
            MouseSensitivity = 0.002f;
            MasterVolume = 0.85f;
            SfxVolume = 0.85f;
            AmbientVolume = 0.70f;
            VoiceVolume = 1.0f;
            VoiceEnabled = true;
            PushToTalk = false;
            MicDevice = "Default";
            MicGain = 1.0f;
            MicThreshold = 0.02f;
            Save();
            ApplyAll();
        }

        public static void Load()
        {
            _loaded = true;
            var cfg = new ConfigFile();
            Error err = cfg.Load(ConfigPath);
            if (err == Error.Ok)
            {
                ResolutionIndex = Math.Clamp((int)cfg.GetValue("video", "resolution_index", 0), 0, Resolutions.Length - 1);
                WindowMode = Math.Clamp((int)cfg.GetValue("video", "window_mode", 0), 0, 2);
                GraphicsQuality = Math.Clamp((int)cfg.GetValue("video", "graphics_quality", 1), 0, 2);
                VSyncEnabled = (bool)cfg.GetValue("video", "vsync", false);
                Fov = Mathf.Clamp((float)cfg.GetValue("video", "fov", 75f), 65f, 100f);
                CameraShakeScale = Mathf.Clamp((float)cfg.GetValue("video", "camera_shake", 1.0f), 0f, 1f);

                MouseSensitivity = Mathf.Clamp((float)cfg.GetValue("controls", "mouse_sensitivity", 0.002f), 0.0005f, 0.006f);

                MasterVolume = Mathf.Clamp((float)cfg.GetValue("audio", "master", 0.85f), 0f, 1f);
                SfxVolume = Mathf.Clamp((float)cfg.GetValue("audio", "sfx", 0.85f), 0f, 1f);
                AmbientVolume = Mathf.Clamp((float)cfg.GetValue("audio", "ambient", 0.70f), 0f, 1f);
                VoiceVolume = Mathf.Clamp((float)cfg.GetValue("audio", "voice", 1.0f), 0f, 1f);

                VoiceEnabled = (bool)cfg.GetValue("voice", "enabled", true);
                PushToTalk = (bool)cfg.GetValue("voice", "push_to_talk", false);
                MicDevice = (string)cfg.GetValue("voice", "mic_device", "Default");
                MicGain = Mathf.Clamp((float)cfg.GetValue("voice", "mic_gain", 1.0f), 0.5f, 2.0f);
                MicThreshold = Mathf.Clamp((float)cfg.GetValue("voice", "mic_threshold", 0.02f), 0.005f, 0.12f);
            }
            ApplyAll();
        }

        public static void Save()
        {
            var cfg = new ConfigFile();
            cfg.SetValue("video", "resolution_index", ResolutionIndex);
            cfg.SetValue("video", "window_mode", WindowMode);
            cfg.SetValue("video", "graphics_quality", GraphicsQuality);
            cfg.SetValue("video", "vsync", VSyncEnabled);
            cfg.SetValue("video", "fov", Fov);
            cfg.SetValue("video", "camera_shake", CameraShakeScale);

            cfg.SetValue("controls", "mouse_sensitivity", MouseSensitivity);

            cfg.SetValue("audio", "master", MasterVolume);
            cfg.SetValue("audio", "sfx", SfxVolume);
            cfg.SetValue("audio", "ambient", AmbientVolume);
            cfg.SetValue("audio", "voice", VoiceVolume);

            cfg.SetValue("voice", "enabled", VoiceEnabled);
            cfg.SetValue("voice", "push_to_talk", PushToTalk);
            cfg.SetValue("voice", "mic_device", MicDevice ?? "Default");
            cfg.SetValue("voice", "mic_gain", MicGain);
            cfg.SetValue("voice", "mic_threshold", MicThreshold);

            cfg.Save(ConfigPath);
        }

        public static void ApplyAll()
        {
            bool headless = string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase);

            if (!headless)
            {
                try
                {
                    DisplayServer.WindowMode dm = WindowMode switch
                    {
                        1 => DisplayServer.WindowMode.Fullscreen,
                        2 => DisplayServer.WindowMode.ExclusiveFullscreen,
                        _ => DisplayServer.WindowMode.Windowed
                    };
                    DisplayServer.WindowSetMode(dm);

                    if (WindowMode == 0)
                    {
                        Vector2I res = Resolutions[Math.Clamp(ResolutionIndex, 0, Resolutions.Length - 1)];
                        DisplayServer.WindowSetSize(res);
                    }

                    DisplayServer.WindowSetVsyncMode(VSyncEnabled
                        ? DisplayServer.VSyncMode.Enabled
                        : DisplayServer.VSyncMode.Disabled);

                    if (Engine.GetMainLoop() is SceneTree tree && tree.Root != null)
                    {
                        Viewport rootVp = tree.Root;
                        rootVp.Scaling3DMode = Viewport.Scaling3DModeEnum.Fsr;
                        switch (GraphicsQuality)
                        {
                            case 0: // Low (AMD Safe / Fastest)
                                rootVp.Scaling3DScale = 0.72f;
                                rootVp.PositionalShadowAtlasSize = 1024;
                                rootVp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled;
                                break;
                            case 2: // High
                                rootVp.Scaling3DScale = 1.00f;
                                rootVp.PositionalShadowAtlasSize = 2048;
                                rootVp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
                                break;
                            default: // Medium (Balanced)
                                rootVp.Scaling3DScale = 0.85f;
                                rootVp.PositionalShadowAtlasSize = 2048;
                                rootVp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
                                break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    GD.PushWarning($"[GameSettings] Display apply warning: {ex.Message}");
                }
            }

            SetBusVolume("Master", MasterVolume);
            SetBusVolume("SFX", SfxVolume);
            SetBusVolume("Ambient", AmbientVolume);
            SetBusVolume("Voice", VoiceVolume);

            if (!headless)
            {
                try
                {
                    string[] inputs = AudioServer.GetInputDeviceList();
                    if (!string.IsNullOrEmpty(MicDevice) && Array.IndexOf(inputs, MicDevice) >= 0)
                    {
                        AudioServer.InputDevice = MicDevice;
                    }
                    else if (inputs.Length > 0 && Array.IndexOf(inputs, "Default") >= 0)
                    {
                        AudioServer.InputDevice = "Default";
                    }
                }
                catch (Exception ex)
                {
                    GD.PushWarning($"[GameSettings] Mic device apply warning: {ex.Message}");
                }
            }

            SettingsChanged?.Invoke();
        }

        private static void SetBusVolume(string busName, float linear01)
        {
            int idx = AudioServer.GetBusIndex(busName);
            if (idx < 0) return;

            float clamped = Mathf.Clamp(linear01, 0f, 1f);
            bool mute = clamped <= 0.001f;
            AudioServer.SetBusMute(idx, mute);
            AudioServer.SetBusVolumeDb(idx, mute ? -80f : Mathf.LinearToDb(clamped));
        }
    }
}
