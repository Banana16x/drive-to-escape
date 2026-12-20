using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Escape
{
    public enum QualityPreset { Low, Medium, High, Ultra }

    /// <summary>Dynamic changes during runs; the rest pin one kind of weather (same order as WeatherKind, after Dynamic).</summary>
    public enum WeatherMode { Dynamic, Clear, Rain, Storm, Fog, Snow, Sandstorm }

    /// <summary>The player's display, graphics and audio choices, saved as JSON.</summary>
    [System.Serializable]
    public class DisplaySettings
    {
        public QualityPreset preset = QualityPreset.High;
        public FullScreenMode screenMode = FullScreenMode.FullScreenWindow;
        public int width, height;          // 0 = the monitor's native resolution
        public int version = 2;
        public bool vsync;                 // off by default: VSync held fast PCs at the monitor's 60 Hz
        public int fpsLimit = 240;         // used when vsync is off; 0 = unlimited
        public bool motionBlur;
        public TimeOfDayMode timeOfDay = TimeOfDayMode.Cycle;
        public WeatherMode weather = WeatherMode.Dynamic;
        public bool manualDrive;           // W to drive instead of the car going by itself
        public float masterVolume = 0.8f, musicVolume = 0.5f, effectsVolume = 0.9f;

        static string FilePath => Path.Combine(Application.persistentDataPath, "settings.json");

        public static DisplaySettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonUtility.FromJson<DisplaySettings>(File.ReadAllText(FilePath)) ?? new DisplaySettings();
                    if (s.version < 2)
                    {
                        // Older settings had VSync on, which capped the game at 60 fps: uncap it once.
                        s.vsync = false;
                        s.fpsLimit = 240;
                        s.version = 2;
                    }
                    return s;
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"Escape: could not read settings, using defaults ({e.Message}).");
            }
            return new DisplaySettings();
        }

        public void Save()
        {
            try { File.WriteAllText(FilePath, JsonUtility.ToJson(this, true)); }
            catch (System.Exception e) { Debug.LogError($"Escape: could not save settings ({e.Message})."); }
        }
    }

    /// <summary>
    /// Applies graphics presets (Low / Medium / High / Ultra) and display settings.
    /// Works on a runtime copy of the project's URP asset, so the asset on disk is
    /// never changed. Gameplay systems read the density multipliers below.
    /// </summary>
    public static class GraphicsQuality
    {
        public static DisplaySettings Settings { get; private set; }
        public static float TrafficDensity { get; private set; } = 1f;
        public static float ParticleDensity { get; private set; } = 1f;

        static UniversalRenderPipelineAsset _runtimeAsset;

        public static readonly int[] FpsLimits = { 30, 60, 120, 144, 240, 0 };

        public static void Init()
        {
            Settings ??= DisplaySettings.Load();
            Apply();
        }

        public static void Apply()
        {
            var s = Settings;
            if (_runtimeAsset == null)
            {
                var source = QualitySettings.renderPipeline as UniversalRenderPipelineAsset
                             ?? GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
                if (source == null)
                {
                    Debug.LogError("Escape: URP is not the active render pipeline.");
                    return;
                }
                _runtimeAsset = Object.Instantiate(source);
                _runtimeAsset.name = source.name + " (runtime)";
                QualitySettings.renderPipeline = _runtimeAsset;
                // When the game (or Editor Play mode) ends, hand back the project's own asset so
                // nothing is left pointing at the destroyed copy (the build step trips over it).
                var original = source;
                Application.quitting += () =>
                {
                    QualitySettings.renderPipeline = original;
                    _runtimeAsset = null;
                };
            }
            var a = _runtimeAsset;
            a.supportsHDR = true;
            a.upscalingFilter = UpscalingFilterSelection.FSR;

            switch (s.preset)
            {
                case QualityPreset.Low:
                    a.renderScale = 0.75f; a.msaaSampleCount = 1; a.shadowDistance = 110f; a.shadowCascadeCount = 1;
                    a.mainLightShadowmapResolution = 1024;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
                    QualitySettings.globalTextureMipmapLimit = 1;
                    QualitySettings.lodBias = 0.7f;
                    TrafficDensity = 0.6f; ParticleDensity = 0.5f;
                    break;
                case QualityPreset.Medium:
                    a.renderScale = 0.9f; a.msaaSampleCount = 2; a.shadowDistance = 120f; a.shadowCascadeCount = 2;
                    a.mainLightShadowmapResolution = 2048;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
                    QualitySettings.globalTextureMipmapLimit = 0;
                    QualitySettings.lodBias = 1f;
                    TrafficDensity = 0.8f; ParticleDensity = 0.75f;
                    break;
                case QualityPreset.High:
                    a.renderScale = 1f; a.msaaSampleCount = 4; a.shadowDistance = 140f; a.shadowCascadeCount = 4;
                    a.mainLightShadowmapResolution = 2048;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                    QualitySettings.globalTextureMipmapLimit = 0;
                    QualitySettings.lodBias = 1.5f;
                    TrafficDensity = 1f; ParticleDensity = 1f;
                    break;
                case QualityPreset.Ultra:
                    a.renderScale = 1f; a.msaaSampleCount = 8; a.shadowDistance = 180f; a.shadowCascadeCount = 4;
                    a.mainLightShadowmapResolution = 4096;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                    QualitySettings.globalTextureMipmapLimit = 0;
                    QualitySettings.lodBias = 2f;
                    TrafficDensity = 1.2f; ParticleDensity = 1.3f;
                    break;
            }

            ApplyFrameRate();
            ApplyDisplay();
            ApplyCameraAndPost();
        }

        /// <summary>Frame pacing only: VSync, else the chosen cap. (The FPS and VSync buttons.)</summary>
        public static void ApplyFrameRate()
        {
            var s = Settings;
            QualitySettings.vSyncCount = s.vsync ? 1 : 0;
            Application.targetFrameRate = s.vsync ? -1 : s.fpsLimit == 0 ? -1 : s.fpsLimit;
        }

        /// <summary>Display mode and resolution (the Editor's Game view ignores these).</summary>
        public static void ApplyDisplay()
        {
            var s = Settings;
            int w = s.width > 0 ? s.width : Screen.currentResolution.width;
            int h = s.height > 0 ? s.height : Screen.currentResolution.height;
            // Only when one of them really changed: re-setting the same mode makes a fullscreen
            // display blink, which showed up as a flash on every other settings button (FPS, VSync...).
            if (!Application.isEditor && (w != _appliedWidth || h != _appliedHeight || s.screenMode != _appliedMode))
            {
                Screen.SetResolution(w, h, s.screenMode);
                _appliedWidth = w;
                _appliedHeight = h;
                _appliedMode = s.screenMode;
            }
        }

        static int _appliedWidth = -1, _appliedHeight = -1;
        static FullScreenMode _appliedMode = (FullScreenMode)(-1);

        /// <summary>Anti-aliasing on the camera and the effects that depend on the preset.</summary>
        public static void ApplyCameraAndPost()
        {
            var s = Settings;
            var cam = Camera.main;
            if (cam != null && cam.TryGetComponent(out UniversalAdditionalCameraData data))
            {
                data.antialiasing = s.preset == QualityPreset.Low ? AntialiasingMode.FastApproximateAntialiasing
                    : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = s.preset >= QualityPreset.High ? AntialiasingQuality.High : AntialiasingQuality.Medium;
            }
            var volume = Object.FindAnyObjectByType<Volume>();
            if (volume == null)
                return;
            var profile = volume.profile;    // runtime instance: never edits the asset
            if (!profile.TryGet(out Bloom bloom))
                bloom = profile.Add<Bloom>();
            bloom.active = s.preset != QualityPreset.Low;
            bloom.intensity.overrideState = bloom.threshold.overrideState = bloom.scatter.overrideState = true;
            bloom.intensity.value = 0.55f;                       // soft glow on lights, neon and fire
            bloom.threshold.value = 0.95f;
            bloom.scatter.value = 0.6f;
            // A punchier, cleaner look: filmic tonemapping, richer colour, a light vignette.
            if (!profile.TryGet(out Tonemapping tone))
                tone = profile.Add<Tonemapping>();
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.Neutral;
            if (!profile.TryGet(out ColorAdjustments grade))
                grade = profile.Add<ColorAdjustments>();
            grade.saturation.overrideState = grade.contrast.overrideState = grade.postExposure.overrideState = true;
            if (_baseSaturation == null)
            {
                grade.saturation.value = 18f;
                grade.contrast.value = 12f;
                grade.postExposure.value = 0.15f;
            }
            if (!profile.TryGet(out Vignette vignette))
                vignette = profile.Add<Vignette>();
            vignette.intensity.overrideState = vignette.smoothness.overrideState = true;
            vignette.intensity.value = 0.18f;
            vignette.smoothness.value = 0.5f;
            if (cam != null)
                cam.allowHDR = true;
            if (!profile.TryGet(out MotionBlur blur))
                blur = profile.Add<MotionBlur>();
            blur.active = s.motionBlur;
            blur.intensity.overrideState = true;
            blur.intensity.value = 0.25f;
        }

        static float? _baseSaturation, _baseHue;

        /// <summary>
        /// The time machine's distortion (0 = off, 1 = full): the colours drain and
        /// shift blue, and the edges of the screen split into colour fringes and bulge.
        /// </summary>
        public static void SetTimeWarp(float amount)
        {
            var volume = Object.FindAnyObjectByType<Volume>();
            if (volume == null)
                return;
            var profile = volume.profile;
            if (profile.TryGet(out ColorAdjustments color))
            {
                _baseSaturation ??= color.saturation.value;
                _baseHue ??= color.hueShift.value;
                color.saturation.overrideState = color.hueShift.overrideState = true;
                color.saturation.value = Mathf.Lerp(_baseSaturation.Value, -55f, amount);
                color.hueShift.value = Mathf.Lerp(_baseHue.Value, -25f, amount);
            }
            if (!profile.TryGet(out ChromaticAberration fringe))
                fringe = profile.Add<ChromaticAberration>();
            fringe.active = amount > 0.001f;
            fringe.intensity.overrideState = true;
            fringe.intensity.value = amount;
            if (!profile.TryGet(out LensDistortion lens))
                lens = profile.Add<LensDistortion>();
            lens.active = amount > 0.001f;
            lens.intensity.overrideState = true;
            lens.intensity.value = -0.35f * amount;
        }

        public static string Describe(FullScreenMode m) => m switch
        {
            FullScreenMode.ExclusiveFullScreen => "Fullscreen",
            FullScreenMode.FullScreenWindow => "Borderless",
            _ => "Windowed",
        };
    }
}
