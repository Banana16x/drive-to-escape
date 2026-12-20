using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Escape
{
    /// <summary>
    /// One shared URP/Lit material per palette colour, cloned from the pipeline's
    /// default material so the shader always matches the active render pipeline.
    /// </summary>
    public static class Materials
    {
        static readonly Dictionary<Color, Material> Cache = new();

        /// <summary>Forgets every cached material (see ArtCaches).</summary>
        public static void ResetCaches()
        {
            Cache.Clear();
            Library.Clear();
            FadedCache.Clear();
            _base = null;
            _water = null;
            _spriteMaterial = null;
            _softParticle = null;
            _fireParticle = null;
            _night = -1f;
        }
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        static Material _base;

        public static Material For(Color c)
        {
            if (Cache.TryGetValue(c, out var m))
                return m;
            if (_base == null)
            {
                // The pipeline's default material only exists in the Editor; builds load ours from Resources.
                _base = BaseMaterial("Lit", "Universal Render Pipeline/Lit");
            }
            m = new Material(_base) { name = "Voxel_" + ColorUtility.ToHtmlStringRGB(c) };
            m.SetColor(BaseColor, c);
            m.SetFloat(Smoothness, 0.15f);
            m.enableInstancing = true;
            Cache[c] = m;
            return m;
        }

        // --- Vehicle material library ---

        static readonly Dictionary<(Color, string), Material> Library = new();
        static readonly int Metallic = Shader.PropertyToID("_Metallic");
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        /// <summary>
        /// The right surface for a vehicle voxel colour: glossy paint by default; glass,
        /// chrome, rubber and plastic for those parts; glowing lens for lights.
        /// </summary>
        public static Material ForVehicle(Color c)
        {
            if (c == Palette.Glass || c == Palette.GlassShine) return Surface(c, "glass", smooth: 0.92f, metal: 0.1f);
            if (c == Palette.Hub) return Surface(c, "chrome", smooth: 0.85f, metal: 0.9f);
            if (c == Palette.Tire) return Surface(c, "rubber", smooth: 0.05f, metal: 0f);
            if (c == Palette.Bumper || c == Palette.PoliceDark) return Surface(c, "plastic", smooth: 0.35f, metal: 0f);
            if (c == Palette.Headlight) return Emissive(c, 1.6f);
            if (c == Palette.Taillight) return Emissive(c, 0.8f);
            if (c == Palette.ReverseLight) return Surface(c, "lens", smooth: 0.9f, metal: 0f);
            if (c == Palette.SirenRed || c == Palette.SirenBlue) return Emissive(c, 0.6f);
            if (c == Palette.NeonCyan || c == Palette.TimeGlow || c == Palette.NeonMagenta || c == Palette.RocketFlame
                || c == Palette.FlameYellow || c == Palette.IceCrystal || c == Palette.RepairGreen)
                return Emissive(c, 2.2f);
            if (c == Palette.Steel) return Surface(c, "chrome", smooth: 0.88f, metal: 0.95f);
            return Surface(c, "paint", smooth: 0.62f, metal: 0.2f);   // glossy metallic paint
        }

        /// <summary>The body paint for a finish: matte, gloss, metallic, pearl or chrome.</summary>
        public static Material Paint(Color c, PaintFinish finish) => finish switch
        {
            PaintFinish.Matte => Surface(c, "matte", smooth: 0.12f, metal: 0f),
            PaintFinish.Metallic => Surface(c, "metallic", smooth: 0.75f, metal: 0.7f),
            PaintFinish.Pearl => PearlPaint(c),
            PaintFinish.Chrome => Surface(c, "chromepaint", smooth: 0.95f, metal: 1f),
            _ => Surface(c, "paint", smooth: 0.62f, metal: 0.2f),
        };

        /// <summary>Pearlescent: very smooth with a faint glow of a lighter tint, so it shimmers in bloom.</summary>
        static Material PearlPaint(Color c)
        {
            if (Library.TryGetValue((c, "pearl"), out var m))
                return m;
            m = new Material(Surface(c, "paint", 0.62f, 0.2f)) { name = $"pearl_{ColorUtility.ToHtmlStringRGB(c)}" };
            m.SetFloat(Smoothness, 0.9f);
            m.SetFloat(Metallic, 0.45f);
            m.EnableKeyword("_EMISSION");
            m.SetColor(EmissionColor, Color.Lerp(c, Color.white, 0.6f).linear * 0.18f);
            Library[(c, "pearl")] = m;
            return m;
        }

        public static Material Surface(Color c, string role, float smooth, float metal)
        {
            if (Library.TryGetValue((c, role), out var m))
                return m;
            m = new Material(For(c)) { name = $"{role}_{ColorUtility.ToHtmlStringRGB(c)}" };
            m.SetFloat(Smoothness, smooth);
            m.SetFloat(Metallic, metal);
            Library[(c, role)] = m;
            return m;
        }

        /// <summary>A glowing material; intensity above ~1 crosses the bloom threshold.</summary>
        public static Material Emissive(Color c, float intensity)
        {
            string role = "glow" + intensity.ToString("F1");
            if (Library.TryGetValue((c, role), out var m))
                return m;
            m = new Material(For(c)) { name = $"{role}_{ColorUtility.ToHtmlStringRGB(c)}" };
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor(EmissionColor, c.linear * intensity);
            Library[(c, role)] = m;
            return m;
        }

        // --- Night glow ---

        static float _night = -1f;

        /// <summary>The glowing head of every streetlamp (one shared material, brightened at night).</summary>
        public static Material StreetLamp() => Surface(Palette.LampGlow, "lamp", smooth: 0.5f, metal: 0f);

        /// <summary>
        /// Lights the city for the time of day by changing a handful of shared materials:
        /// lit windows, streetlamp heads and car headlights glow as night falls.
        /// </summary>
        public static void SetNightGlow(float night)
        {
            if (Mathf.Abs(night - _night) < 0.01f)
                return;
            _night = night;
            SetGlow(For(Palette.WindowLit), Palette.WindowNight, night * 2.4f);
            SetGlow(For(Palette.Window), Palette.Window, night * 0.15f);
            SetGlow(StreetLamp(), Palette.LampGlow, 0.15f + night * 5f);
            SetGlow(Emissive(Palette.Headlight, 1.6f), Palette.Headlight, 1.6f + night * 3f);
            SetGlow(Emissive(Palette.Taillight, 0.8f), Palette.Taillight, 0.8f + night * 1.2f);
            foreach (var neon in Palette.Neon)
                SetGlow(For(neon), neon, 0.3f + night * 3.5f);        // downtown neon signs
        }

        /// <summary>
        /// At dusk the neon tubes stutter into life: each colour flickers on and off for a
        /// while as the night comes in, then holds steady.
        /// </summary>
        public static void FlickerNeon(float night)
        {
            if (night < 0.12f || night > 0.55f)
                return;
            for (int i = 0; i < Palette.Neon.Length; i++)
            {
                var c = Palette.Neon[i];
                // Each tube 'catches' at its own moment; before that it sputters.
                float catchAt = 0.2f + i * 0.08f;
                bool sputter = night < catchAt + 0.06f && Mathf.PerlinNoise(Time.time * 9f, i * 3.7f) < 0.45f;
                SetGlow(For(c), c, sputter ? 0.05f : 0.3f + night * 3.5f);
            }
        }

        static void SetGlow(Material m, Color c, float strength)
        {
            if (strength <= 0.001f)
            {
                m.DisableKeyword("_EMISSION");
                return;
            }
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor(EmissionColor, c.linear * strength);
        }

        static Material _water;

        /// <summary>The animated water surface (Escape/Water shader).</summary>
        public static Material Water() => _water ??= new Material(BaseMaterial("Water", "Escape/Water")) { name = "Water" };

        /// <summary>
        /// A base material saved under Resources/Materials, so its shader is always in the
        /// build (shaders only referenced from code can be stripped and render pink).
        /// Falls back to finding the shader by name.
        /// </summary>
        static Material BaseMaterial(string resource, string shaderName)
        {
            var saved = Resources.Load<Material>("Materials/" + resource);
            if (saved != null)
                return saved;
            var shader = Shader.Find(shaderName);
            if (shader == null)
                Debug.LogError($"Escape: shader {shaderName} not found.");
            return new Material(shader);
        }

        static Material _spriteMaterial;

        /// <summary>Unlit, vertex-coloured and alpha blended: particles and skid marks.</summary>
        public static Material Particle()
        {
            if (_spriteMaterial == null)
            {
                _spriteMaterial = new Material(BaseMaterial("Particle", "Sprites/Default")) { name = "VoxelParticles" };
            }
            return _spriteMaterial;
        }

        public static Material VertexColorTransparent() => Particle();

        static Material _softParticle, _fireParticle;

        /// <summary>
        /// Additive soft particles for fire: overlapping flames add up to a bright, glowing
        /// core (and catch the bloom) instead of looking like flat orange blobs.
        /// </summary>
        public static Material FireParticle()
        {
            if (_fireParticle != null)
                return _fireParticle;
            var soft = SoftParticle();
            var saved = Resources.Load<Material>("Materials/FireAdditive");
            _fireParticle = saved != null ? new Material(saved) { name = "FireParticles" } : new Material(soft) { name = "FireParticles" };
            if (_fireParticle.HasProperty("_BaseMap"))
                _fireParticle.SetTexture("_BaseMap", soft.mainTexture);
            _fireParticle.mainTexture = soft.mainTexture;
            return _fireParticle;
        }

        /// <summary>
        /// Particles drawn as soft round puffs (a generated radial-gradient texture), so
        /// smoke, dust and splashes read as clouds rather than flying squares.
        /// </summary>
        public static Material SoftParticle()
        {
            if (_softParticle != null)
                return _softParticle;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "SoftPuff" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                float a = Mathf.Clamp01(1f - d);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * a * a * (3f - 2f * a)));
            }
            tex.SetPixels32(px);
            tex.Apply();
            _softParticle = new Material(Particle()) { name = "SoftParticles", mainTexture = tex };
            return _softParticle;
        }

        static readonly Dictionary<Material, Material> FadedCache = new();
        const float FadedAlpha = 0.28f;

        /// <summary>A see-through version of a voxel material, for buildings in front of the camera.</summary>
        public static Material Faded(Material source)
        {
            if (FadedCache.TryGetValue(source, out var m))
                return m;
            // A pale, unlit ghost of the original colour: reads as "light", never as a dark smear.
            var c = Color.Lerp(source.GetColor(BaseColor), Palette.White, 0.65f);
            c.a = FadedAlpha;
            m = Glow(c);
            m.name = source.name + "_Faded";
            m.SetShaderPassEnabled("ShadowCaster", false);   // see-through buildings stop casting shadows
            FadedCache[source] = m;
            return m;
        }

        static void MakeTransparent(Material m)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        static readonly Dictionary<Color, Material> SharedGlows = new();

        /// <summary>Like Glow, but one shared material per colour (for things spawned again and again).</summary>
        public static Material GlowShared(Color c)
        {
            if (SharedGlows.TryGetValue(c, out var m) && m != null)
                return m;
            return SharedGlows[c] = Glow(c);
        }

        /// <summary>An unlit, transparent colour, for flashes and glows.</summary>
        public static Material Glow(Color c)
        {
            var m = new Material(BaseMaterial("Unlit", "Universal Render Pipeline/Unlit"));
            m.SetColor(BaseColor, c);
            MakeTransparent(m);
            return m;
        }
    }
}
