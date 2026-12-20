using Escape;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Builds Assets/Scenes/Main.unity: camera rig (Cinemachine), warm key light,
/// gradient ambient, global post-processing Volume and the GameManager.
/// Run with: unity command script run --file AgentScripts/SceneBuilder.cs --entry SceneBuilder.Build
/// Safe to re-run; it rebuilds the scene from scratch.
/// </summary>
public static class SceneBuilder
{
    const string ScenePath = "Assets/Scenes/Main.unity";
    const string ProfilePath = "Assets/Settings/EscapeVolume.asset";

    public static string Build()
    {
        NameLayers();
        ConfigureProject();
        CreateBaseMaterials();
        CreatePixelFont();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Lighting: warm key from the south-west, gradient ambient, no skybox.
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = Palette.SunKey;
        sun.intensity = 1.25f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.7f;               // soft, readable shadows rather than black ones
        sun.transform.rotation = Quaternion.Euler(48f, 35f, 0f);
        RenderSettings.sun = sun;
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Palette.AmbientSky;
        RenderSettings.ambientEquatorColor = Palette.AmbientEquator;
        RenderSettings.ambientGroundColor = Palette.AmbientGround;
        RenderSettings.fog = false;

        // Main camera with post-processing on, driven by Cinemachine.
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.orthographic = true;                 // isometric view like Escape Road
        cam.backgroundColor = Palette.Sky;
        var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        camGo.AddComponent<AudioListener>();
        camGo.AddComponent<CinemachineBrain>();

        // Fixed-angle chase camera: high, angled like Escape Road, world-space offset.
        var offset = new Vector3(0f, 36f, -22f);
        var vcamGo = new GameObject("GameplayCam");
        var vcam = vcamGo.AddComponent<CinemachineCamera>();
        var lens = vcam.Lens;
        lens.FieldOfView = 30f;
        lens.NearClipPlane = 0.5f;
        lens.FarClipPlane = 500f;
        vcam.Lens = lens;
        var follow = vcamGo.AddComponent<CinemachineFollow>();
        follow.FollowOffset = offset;
        var tracker = follow.TrackerSettings;
        tracker.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.WorldSpace;
        tracker.PositionDamping = new Vector3(0.35f, 0.35f, 0.35f);
        follow.TrackerSettings = tracker;
        vcamGo.transform.rotation = Quaternion.LookRotation(-offset);

        // Global post-processing Volume.
        var volumeGo = new GameObject("Global Volume");
        var volume = volumeGo.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = BuildProfile();

        new GameObject("GameManager").AddComponent<GameManager>();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        return $"Built {ScenePath}";
    }

    static VolumeProfile BuildProfile()
    {
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath) != null)
            AssetDatabase.DeleteAsset(ProfilePath);
        System.IO.Directory.CreateDirectory("Assets/Settings");
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, ProfilePath);

        var tone = profile.Add<Tonemapping>();
        tone.mode.overrideState = true;
        tone.mode.value = TonemappingMode.Neutral;   // keeps Escape Road's bright, saturated colours

        var bloom = profile.Add<Bloom>();
        bloom.intensity.overrideState = true;
        bloom.intensity.value = 0.2f;
        bloom.threshold.overrideState = true;
        bloom.threshold.value = 1.1f;

        var vignette = profile.Add<Vignette>();
        vignette.intensity.overrideState = true;
        vignette.intensity.value = 0.12f;

        var color = profile.Add<ColorAdjustments>();
        color.saturation.overrideState = true;
        color.saturation.value = 18f;
        color.contrast.overrideState = true;
        color.contrast.value = 4f;
        color.postExposure.overrideState = true;
        color.postExposure.value = 0.2f;    // a bright, sunny day

        // Sub-assets so the overrides persist inside the profile file.
        foreach (var c in profile.components)
            AssetDatabase.AddObjectToAsset(c, profile);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    /// <summary>
    /// Materials under Resources/Materials whose shaders the game creates materials from
    /// at runtime. Saving them as assets keeps those shaders in the build (no pink).
    /// </summary>
    static void CreateBaseMaterials()
    {
        System.IO.Directory.CreateDirectory("Assets/Resources/Materials");
        void Save(string name, string shaderName)
        {
            string path = $"Assets/Resources/Materials/{name}.mat";
            var shader = Shader.Find(shaderName);
            if (shader == null)
                throw new System.Exception("Shader not found: " + shaderName);
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                existing.shader = shader;
            else
                AssetDatabase.CreateAsset(new Material(shader), path);
        }
        Save("Water", "Escape/Water");
        Save("Unlit", "Universal Render Pipeline/Unlit");
        Save("Particle", "Sprites/Default");
        AssetDatabase.SaveAssets();
    }

    /// <summary>
    /// Makes the HUD's pixel font (Silkscreen Bold, SIL Open Font License) into a TextMeshPro
    /// font asset under Resources/Fonts, pre-filled with the printable ASCII characters.
    /// </summary>
    static void CreatePixelFont()
    {
        const string path = "Assets/Resources/Fonts/Silkscreen SDF.asset";
        if (AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(path) != null)
            return;
        var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/Silkscreen-Bold.ttf");
        if (font == null)
            throw new System.Exception("Assets/Fonts/Silkscreen-Bold.ttf is missing.");
        var asset = TMPro.TMP_FontAsset.CreateFontAsset(font, 64, 6,
            UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 512, 512, TMPro.AtlasPopulationMode.Dynamic);
        asset.name = "Silkscreen SDF";
        System.IO.Directory.CreateDirectory("Assets/Resources/Fonts");
        AssetDatabase.CreateAsset(asset, path);
        asset.material.name = "Silkscreen SDF Material";
        AssetDatabase.AddObjectToAsset(asset.material, asset);
        asset.atlasTexture.name = "Silkscreen SDF Atlas";
        AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
        // Printable ASCII, 32 to 126.
        var ascii = new System.Text.StringBuilder();
        for (char ch = ' '; ch <= '~'; ch++)
            ascii.Append(ch);
        asset.TryAddCharacters(ascii.ToString());
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
    }

    static void ConfigureProject()
    {
        PlayerSettings.productName = "Escape";
        PlayerSettings.companyName = "GameBack";

        // Highest quality tier for desktop.
        QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, true);

        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp == null)
            throw new System.Exception("URP is not the active render pipeline.");
        urp.supportsHDR = true;
        urp.shadowDistance = 140f;
        EditorUtility.SetDirty(urp);
    }

    static void NameLayers()
    {
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tagManager.FindProperty("layers");
        layers.GetArrayElementAtIndex(Layers.Player).stringValue = "Player";
        layers.GetArrayElementAtIndex(Layers.Police).stringValue = "Police";
        layers.GetArrayElementAtIndex(Layers.Traffic).stringValue = "Traffic";
        layers.GetArrayElementAtIndex(Layers.Debris).stringValue = "Debris";
        layers.GetArrayElementAtIndex(Layers.Flying).stringValue = "Flying";
        tagManager.ApplyModifiedProperties();
    }
}
