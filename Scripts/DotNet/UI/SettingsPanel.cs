using Godot;
using System;
using Gameplay.Audio;
using Gameplay.Settings;

namespace Gameplay.UI
{
    public partial class SettingsPanel : PanelContainer
    {
        private static readonly Color BgCream = new(1.0f, 0.973f, 0.925f);
        private static readonly Color CardWhite = new(1.0f, 1.0f, 1.0f);
        private static readonly Color BorderCaramel = new(0.90f, 0.83f, 0.71f);
        private static readonly Color TextCocoa = new(0.24f, 0.17f, 0.12f);
        private static readonly Color TextMocha = new(0.48f, 0.38f, 0.32f);
        private static readonly Color AccentHoney = new(0.94f, 0.55f, 0.23f);
        private static readonly Color AccentSky = new(0.36f, 0.60f, 0.82f);
        private static readonly Color SoftOat = new(0.937f, 0.894f, 0.824f);

        public event Action Closed;

        private FontFile _goofyFont;
        private FontFile _bodyFont;

        private Button _videoTabBtn;
        private Button _audioTabBtn;
        private Button _voiceTabBtn;
        private VBoxContainer _videoTab;
        private VBoxContainer _audioTab;
        private VBoxContainer _voiceTab;

        // Controls
        private OptionButton _resOption;
        private OptionButton _modeOption;
        private OptionButton _qualityOption;
        private CheckBox _vsyncCheck;
        private HSlider _fovSlider;
        private Label _fovLabel;
        private HSlider _shakeSlider;
        private Label _shakeLabel;
        private HSlider _sensSlider;
        private Label _sensLabel;

        private HSlider _masterSlider;
        private Label _masterLabel;
        private HSlider _sfxSlider;
        private Label _sfxLabel;
        private HSlider _ambSlider;
        private Label _ambLabel;
        private HSlider _voiceVolSlider;
        private Label _voiceVolLabel;

        private CheckBox _voiceEnableCheck;
        private CheckBox _pttCheck;
        private OptionButton _micOption;
        private HSlider _micGainSlider;
        private Label _micGainLabel;
        private HSlider _micThreshSlider;
        private Label _micThreshLabel;
        private ProgressBar _micMeter;

        public override void _Ready()
        {
            GameSettings.EnsureLoaded();
            _goofyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Chewy-Regular.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Chewy-Regular.ttf")
                : null;
            _bodyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Fredoka.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Fredoka.ttf")
                : null;

            BuildUi();
            SyncFromSettings();
            SetActiveTab(0);
        }

        public override void _Process(double delta)
        {
            if (Visible && _micMeter != null && IsInstanceValid(_micMeter))
            {
                _micMeter.Value = ProximityVoiceChat.LocalMicLevel * 100f;
            }
        }

        public void Open()
        {
            RefreshMicDevices();
            SyncFromSettings();
            Visible = true;
        }

        private void BuildUi()
        {
            CustomMinimumSize = new Vector2(450f, 0f);
            AddThemeStyleboxOverride("panel", CreateCardStyle());

            var root = new VBoxContainer();
            root.AddThemeConstantOverride("separation", 10);
            AddChild(root);

            var heading = new Label { Text = "Settings", Modulate = AccentHoney };
            if (_goofyFont != null) heading.AddThemeFontOverride("font", _goofyFont);
            heading.AddThemeFontSizeOverride("font_size", 32);
            root.AddChild(heading);

            var tabs = new HBoxContainer();
            tabs.AddThemeConstantOverride("separation", 8);
            root.AddChild(tabs);

            _videoTabBtn = CreateButton("Video", AccentHoney, Colors.White, 36, 16);
            _videoTabBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _videoTabBtn.Pressed += () => SetActiveTab(0);
            tabs.AddChild(_videoTabBtn);

            _audioTabBtn = CreateButton("Audio", SoftOat, TextCocoa, 36, 16);
            _audioTabBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _audioTabBtn.Pressed += () => SetActiveTab(1);
            tabs.AddChild(_audioTabBtn);

            _voiceTabBtn = CreateButton("Voice & Mic", SoftOat, TextCocoa, 36, 16);
            _voiceTabBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _voiceTabBtn.Pressed += () => SetActiveTab(2);
            tabs.AddChild(_voiceTabBtn);

            // --- Video Tab ---
            _videoTab = new VBoxContainer();
            _videoTab.AddThemeConstantOverride("separation", 8);
            root.AddChild(_videoTab);

            _videoTab.AddChild(MakeLabel("Resolution", 13, TextCocoa));
            _resOption = new OptionButton();
            foreach (var r in GameSettings.Resolutions) _resOption.AddItem($"{r.X} x {r.Y}");
            _resOption.ItemSelected += idx => { GameSettings.ResolutionIndex = (int)idx; SaveAndApply(); };
            _videoTab.AddChild(_resOption);

            _videoTab.AddChild(MakeLabel("Window Mode", 13, TextCocoa));
            _modeOption = new OptionButton();
            _modeOption.AddItem("Windowed");
            _modeOption.AddItem("Fullscreen");
            _modeOption.AddItem("Borderless");
            _modeOption.ItemSelected += idx => { GameSettings.WindowMode = (int)idx; SaveAndApply(); };
            _videoTab.AddChild(_modeOption);

            _videoTab.AddChild(MakeLabel("Graphics Quality (AMD Safe)", 13, TextCocoa));
            _qualityOption = new OptionButton();
            _qualityOption.AddItem("Low (AMD Safe / Fastest)");
            _qualityOption.AddItem("Medium (Balanced)");
            _qualityOption.AddItem("High");
            _qualityOption.ItemSelected += idx => { GameSettings.GraphicsQuality = (int)idx; SaveAndApply(); };
            _videoTab.AddChild(_qualityOption);

            _vsyncCheck = new CheckBox { Text = "VSync", Modulate = TextCocoa };
            if (_bodyFont != null) _vsyncCheck.AddThemeFontOverride("font", _bodyFont);
            _vsyncCheck.Toggled += v => { GameSettings.VSyncEnabled = v; SaveAndApply(); };
            _videoTab.AddChild(_vsyncCheck);

            (_fovLabel, _fovSlider) = AddSlider(_videoTab, "Field of View", 65f, 100f, 1f, v => { GameSettings.Fov = v; UpdateLabels(); SaveAndApply(); });
            (_shakeLabel, _shakeSlider) = AddSlider(_videoTab, "Camera Shake", 0f, 1f, 0.05f, v => { GameSettings.CameraShakeScale = v; UpdateLabels(); SaveAndApply(); });
            (_sensLabel, _sensSlider) = AddSlider(_videoTab, "Mouse Sensitivity", 0.0005f, 0.006f, 0.0001f, v => { GameSettings.MouseSensitivity = v; UpdateLabels(); SaveAndApply(); });

            // --- Audio Tab ---
            _audioTab = new VBoxContainer { Visible = false };
            _audioTab.AddThemeConstantOverride("separation", 10);
            root.AddChild(_audioTab);

            (_masterLabel, _masterSlider) = AddSlider(_audioTab, "Master Volume", 0f, 1f, 0.02f, v => { GameSettings.MasterVolume = v; UpdateLabels(); SaveAndApply(); });
            (_sfxLabel, _sfxSlider) = AddSlider(_audioTab, "Footsteps / SFX", 0f, 1f, 0.02f, v => { GameSettings.SfxVolume = v; UpdateLabels(); SaveAndApply(); });
            (_ambLabel, _ambSlider) = AddSlider(_audioTab, "Factory Ambient", 0f, 1f, 0.02f, v => { GameSettings.AmbientVolume = v; UpdateLabels(); SaveAndApply(); });
            (_voiceVolLabel, _voiceVolSlider) = AddSlider(_audioTab, "Voice Chat Volume", 0f, 1f, 0.02f, v => { GameSettings.VoiceVolume = v; UpdateLabels(); SaveAndApply(); });

            // --- Voice & Mic Tab ---
            _voiceTab = new VBoxContainer { Visible = false };
            _voiceTab.AddThemeConstantOverride("separation", 8);
            root.AddChild(_voiceTab);

            _voiceEnableCheck = new CheckBox { Text = "Enable Proximity Voice Chat", Modulate = TextCocoa };
            if (_bodyFont != null) _voiceEnableCheck.AddThemeFontOverride("font", _bodyFont);
            _voiceEnableCheck.Toggled += v => { GameSettings.VoiceEnabled = v; SaveAndApply(); };
            _voiceTab.AddChild(_voiceEnableCheck);

            _pttCheck = new CheckBox { Text = "Push-to-Talk (hold V)", Modulate = TextCocoa };
            if (_bodyFont != null) _pttCheck.AddThemeFontOverride("font", _bodyFont);
            _pttCheck.Toggled += v => { GameSettings.PushToTalk = v; SaveAndApply(); };
            _voiceTab.AddChild(_pttCheck);

            _voiceTab.AddChild(MakeLabel("Microphone Input", 13, TextCocoa));
            _micOption = new OptionButton();
            RefreshMicDevices();
            _micOption.ItemSelected += idx =>
            {
                GameSettings.MicDevice = _micOption.GetItemText((int)idx);
                SaveAndApply();
            };
            _voiceTab.AddChild(_micOption);

            (_micGainLabel, _micGainSlider) = AddSlider(_voiceTab, "Mic Gain", 0.5f, 2.0f, 0.05f, v => { GameSettings.MicGain = v; UpdateLabels(); SaveAndApply(); });
            (_micThreshLabel, _micThreshSlider) = AddSlider(_voiceTab, "Mic Gate Threshold", 0.005f, 0.12f, 0.005f, v => { GameSettings.MicThreshold = v; UpdateLabels(); SaveAndApply(); });

            _voiceTab.AddChild(MakeLabel("Live Mic Level", 12, TextMocha));
            _micMeter = new ProgressBar
            {
                CustomMinimumSize = new Vector2(0f, 16f),
                MaxValue = 100f,
                Value = 0f,
                ShowPercentage = false
            };
            _micMeter.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.24f, 0.78f, 0.42f) });
            _voiceTab.AddChild(_micMeter);

            var tip = MakeLabel("Proximity chat gets quieter with distance and muffled behind walls.", 12, TextMocha);
            tip.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _voiceTab.AddChild(tip);

            // Footer buttons
            root.AddChild(new HSeparator());
            var footer = new HBoxContainer();
            footer.AddThemeConstantOverride("separation", 10);
            root.AddChild(footer);

            var resetBtn = CreateButton("Reset Defaults", SoftOat, TextCocoa, 40, 17);
            resetBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            resetBtn.Pressed += () =>
            {
                GameSettings.ResetDefaults();
                SyncFromSettings();
            };
            footer.AddChild(resetBtn);

            var closeBtn = CreateButton("Close", AccentSky, Colors.White, 40, 18);
            closeBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            closeBtn.Pressed += () =>
            {
                Visible = false;
                Closed?.Invoke();
            };
            footer.AddChild(closeBtn);
        }

        private void RefreshMicDevices()
        {
            if (_micOption == null) return;
            _micOption.Clear();
            string[] devices = string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase)
                ? new[] { "Default" }
                : AudioServer.GetInputDeviceList();
            if (devices.Length == 0) devices = new[] { "Default" };

            int selected = 0;
            for (int i = 0; i < devices.Length; i++)
            {
                _micOption.AddItem(devices[i]);
                if (string.Equals(devices[i], GameSettings.MicDevice, StringComparison.OrdinalIgnoreCase))
                {
                    selected = i;
                }
            }
            _micOption.Selected = selected;
        }

        private void SyncFromSettings()
        {
            if (_resOption != null) _resOption.Selected = Math.Clamp(GameSettings.ResolutionIndex, 0, GameSettings.Resolutions.Length - 1);
            if (_modeOption != null) _modeOption.Selected = Math.Clamp(GameSettings.WindowMode, 0, 2);
            if (_qualityOption != null) _qualityOption.Selected = Math.Clamp(GameSettings.GraphicsQuality, 0, 2);
            if (_vsyncCheck != null) _vsyncCheck.SetPressedNoSignal(GameSettings.VSyncEnabled);
            if (_fovSlider != null) _fovSlider.SetValueNoSignal(GameSettings.Fov);
            if (_shakeSlider != null) _shakeSlider.SetValueNoSignal(GameSettings.CameraShakeScale);
            if (_sensSlider != null) _sensSlider.SetValueNoSignal(GameSettings.MouseSensitivity);

            if (_masterSlider != null) _masterSlider.SetValueNoSignal(GameSettings.MasterVolume);
            if (_sfxSlider != null) _sfxSlider.SetValueNoSignal(GameSettings.SfxVolume);
            if (_ambSlider != null) _ambSlider.SetValueNoSignal(GameSettings.AmbientVolume);
            if (_voiceVolSlider != null) _voiceVolSlider.SetValueNoSignal(GameSettings.VoiceVolume);

            if (_voiceEnableCheck != null) _voiceEnableCheck.SetPressedNoSignal(GameSettings.VoiceEnabled);
            if (_pttCheck != null) _pttCheck.SetPressedNoSignal(GameSettings.PushToTalk);
            if (_micGainSlider != null) _micGainSlider.SetValueNoSignal(GameSettings.MicGain);
            if (_micThreshSlider != null) _micThreshSlider.SetValueNoSignal(GameSettings.MicThreshold);
            UpdateLabels();
        }

        private void UpdateLabels()
        {
            if (_fovLabel != null) _fovLabel.Text = $"Field of View: {Mathf.RoundToInt(GameSettings.Fov)}°";
            if (_shakeLabel != null) _shakeLabel.Text = $"Camera Shake: {Mathf.RoundToInt(GameSettings.CameraShakeScale * 100f)}%";
            if (_sensLabel != null) _sensLabel.Text = $"Mouse Sensitivity: {GameSettings.MouseSensitivity:F4}";

            if (_masterLabel != null) _masterLabel.Text = $"Master Volume: {Mathf.RoundToInt(GameSettings.MasterVolume * 100f)}%";
            if (_sfxLabel != null) _sfxLabel.Text = $"Footsteps / SFX: {Mathf.RoundToInt(GameSettings.SfxVolume * 100f)}%";
            if (_ambLabel != null) _ambLabel.Text = $"Factory Ambient: {Mathf.RoundToInt(GameSettings.AmbientVolume * 100f)}%";
            if (_voiceVolLabel != null) _voiceVolLabel.Text = $"Voice Chat Volume: {Mathf.RoundToInt(GameSettings.VoiceVolume * 100f)}%";

            if (_micGainLabel != null) _micGainLabel.Text = $"Mic Gain: {GameSettings.MicGain:F2}x";
            if (_micThreshLabel != null) _micThreshLabel.Text = $"Mic Gate Threshold: {GameSettings.MicThreshold:F3}";
        }

        private static void SaveAndApply()
        {
            GameSettings.Save();
            GameSettings.ApplyAll();
        }

        private void SetActiveTab(int index)
        {
            _videoTab.Visible = index == 0;
            _audioTab.Visible = index == 1;
            _voiceTab.Visible = index == 2;
            ApplyTabStyle(_videoTabBtn, index == 0, AccentHoney);
            ApplyTabStyle(_audioTabBtn, index == 1, AccentSky);
            ApplyTabStyle(_voiceTabBtn, index == 2, AccentHoney);
        }

        private (Label label, HSlider slider) AddSlider(VBoxContainer parent, string text, float min, float max, float step, Action<float> onChange)
        {
            var lbl = MakeLabel(text, 13, TextCocoa);
            parent.AddChild(lbl);
            var sl = new HSlider
            {
                MinValue = min,
                MaxValue = max,
                Step = step,
                CustomMinimumSize = new Vector2(0f, 20f)
            };
            sl.ValueChanged += v => onChange((float)v);
            parent.AddChild(sl);
            return (lbl, sl);
        }

        private Label MakeLabel(string text, int size, Color color)
        {
            var l = new Label { Text = text, Modulate = color };
            if (_bodyFont != null) l.AddThemeFontOverride("font", _bodyFont);
            l.AddThemeFontSizeOverride("font_size", size);
            return l;
        }

        private static StyleBoxFlat CreateCardStyle() => new()
        {
            BgColor = CardWhite,
            BorderColor = BorderCaramel,
            BorderWidthLeft = 3,
            BorderWidthRight = 3,
            BorderWidthTop = 3,
            BorderWidthBottom = 3,
            CornerRadiusBottomLeft = 20,
            CornerRadiusBottomRight = 20,
            CornerRadiusTopLeft = 20,
            CornerRadiusTopRight = 20,
            ContentMarginLeft = 26,
            ContentMarginRight = 26,
            ContentMarginTop = 22,
            ContentMarginBottom = 20
        };

        private Button CreateButton(string text, Color bgColor, Color fgColor, int height, int fontSize)
        {
            var btn = new Button { Text = text, CustomMinimumSize = new Vector2(0f, height) };
            if (_goofyFont != null) btn.AddThemeFontOverride("font", _goofyFont);
            btn.AddThemeFontSizeOverride("font_size", fontSize);
            ApplyTabStyle(btn, bgColor != SoftOat, bgColor == SoftOat ? AccentHoney : bgColor);
            btn.AddThemeColorOverride("font_color", fgColor);
            return btn;
        }

        private static void ApplyTabStyle(Button btn, bool active, Color activeColor)
        {
            Color bg = active ? activeColor : SoftOat;
            Color fg = active ? Colors.White : TextCocoa;
            var normal = new StyleBoxFlat
            {
                BgColor = bg,
                BorderColor = active ? TextCocoa : bg.Darkened(0.12f),
                BorderWidthLeft = active ? 2 : 0,
                BorderWidthRight = active ? 2 : 0,
                BorderWidthTop = active ? 2 : 0,
                BorderWidthBottom = 3,
                CornerRadiusBottomLeft = 12,
                CornerRadiusBottomRight = 12,
                CornerRadiusTopLeft = 12,
                CornerRadiusTopRight = 12
            };
            var hover = (StyleBoxFlat)normal.Duplicate();
            hover.BgColor = bg.Lightened(0.08f);
            btn.AddThemeStyleboxOverride("normal", normal);
            btn.AddThemeStyleboxOverride("hover", hover);
            btn.AddThemeStyleboxOverride("pressed", normal);
            btn.AddThemeColorOverride("font_color", fg);
            btn.AddThemeColorOverride("font_hover_color", fg);
            btn.AddThemeColorOverride("font_pressed_color", fg);
        }
    }
}
