using UnityEngine;

namespace Escape
{
    public enum WeatherKind { Clear, Rain, Storm, Fog, Snow, Sandstorm }

    /// <summary>
    /// Dynamic weather. In Dynamic mode it changes every minute or two during a run,
    /// blending over a few seconds. Rain and storms wet the roads (shinier asphalt,
    /// less grip, spray behind cars); storms add lightning and thunder; snow settles
    /// on the ground, roofs and trees and makes everything slippery; fog and
    /// sandstorms close in the view. Cars read Grip; traffic reads Slow.
    /// </summary>
    public class Weather : MonoBehaviour
    {
        const float BlendTime = 6f;
        const float DryTime = 25f;                  // roads take a while to dry after rain

        public static Weather Instance { get; private set; }
        public static WeatherKind Current { get; private set; } = WeatherKind.Clear;
        /// <summary>How wet the roads are (0..1).</summary>
        public static float Wetness { get; private set; }
        /// <summary>How much snow has settled (0..1).</summary>
        public static float SnowCover { get; private set; }
        /// <summary>Tyre grip multiplier for the current conditions.</summary>
        public static float Grip => 1f - 0.4f * Wetness - 0.5f * SnowCover;
        /// <summary>How much civilian drivers slow down (0 = not at all).</summary>
        /// <summary>0..1: how thick the fog or sandstorm is (police see less in it).</summary>
        public static float Haze => _fog;
        public static float Slow => Mathf.Max(Wetness * 0.3f, SnowCover * 0.4f, _fog * 0.3f);

        /// <summary>Fired when the weather changes (for the radio line).</summary>
        public event System.Action<WeatherKind> Changed;

        static float _fog;
        float _rain, _snowFall, _storm, _sand;          // current intensities, blending toward targets
        float _rainTarget, _snowTarget, _stormTarget, _fogTarget, _sandTarget;
        float _nextChange, _lightningTimer, _flash;
        WeatherKind _nextKind;

        /// <summary>The weather radar: what's coming next and in how many seconds (null when it won't change).</summary>
        public (WeatherKind kind, float seconds)? Forecast =>
            _mode == WeatherMode.Dynamic && _nextChange < 10000f ? (_nextKind, Mathf.Max(0f, _nextChange)) : null;
        Transform _focus;
        ParticleSystem _rainPs, _snowPs, _sandPs;
        Light _lightning;
        AudioSource _rainAudio, _windAudio;
        WeatherMode _mode;
        Color _fogColor = Color.gray;

        static readonly Color[] SnowyGround =
        {
            Palette.Lawn, Palette.Grass, Palette.FarmGrass, Palette.Crop, Palette.Wheat, Palette.Soil,
            Palette.CityGround, Palette.CityPlaza, Palette.CitySidewalk, Palette.SuburbSidewalk,
            Palette.Driveway, Palette.Sand, Palette.SandDark, Palette.Roof, Palette.RoofBox,
        };

        void Awake()
        {
            Instance = this;
            _rainPs = Precipitation("Rain", new Color(0.75f, 0.82f, 0.95f, 0.55f), 0.07f, 1.2f, stretch: true);
            _snowPs = Precipitation("Snow", new Color(1f, 1f, 1f, 0.9f), 0.28f, 6f, stretch: false);
            _sandPs = Precipitation("Sand", new Color(0.86f, 0.66f, 0.38f, 0.5f), 0.7f, 3f, stretch: false);
            _lightning = new GameObject("Lightning").AddComponent<Light>();
            _lightning.transform.SetParent(transform, false);
            _lightning.transform.rotation = Quaternion.Euler(70f, -30f, 0f);
            _lightning.type = LightType.Directional;
            _lightning.color = new Color(0.85f, 0.9f, 1f);
            _lightning.intensity = 0f;
            _lightning.shadows = LightShadows.None;
            _lightning.enabled = false;
        }

        /// <summary>Starts the weather for a new run (or the title screen) around focus.</summary>
        public void Begin(Transform focus, WeatherMode mode, bool run)
        {
            _focus = focus;
            _mode = mode;
            if (_rainAudio == null)
            {
                _rainAudio = Sound.AddLoop(gameObject, Sound.RainLoop, spatial: false);
                _windAudio = Sound.AddLoop(gameObject, Sound.WindLoop, spatial: false);
            }
            Set(mode == WeatherMode.Dynamic ? WeatherKind.Clear : (WeatherKind)((int)mode - 1), instant: true);
            _nextChange = run ? Random.Range(40f, 70f) : float.MaxValue;
            _nextKind = RandomWeather(Current);         // decided now, so the radar can show it coming
        }

        public void SetMode(WeatherMode mode)
        {
            _mode = mode;
            if (mode != WeatherMode.Dynamic)
                Set((WeatherKind)((int)mode - 1), instant: false);
        }

        /// <summary>Changes the weather; blends over a few seconds unless instant.</summary>
        public void Set(WeatherKind kind, bool instant = false)
        {
            Current = kind;
            if (_nextKind == kind)
                _nextKind = RandomWeather(kind);       // the radar never forecasts what it already is
            _rainTarget = kind switch { WeatherKind.Rain => 0.7f, WeatherKind.Storm => 1f, _ => 0f };
            _stormTarget = kind == WeatherKind.Storm ? 1f : 0f;
            _snowTarget = kind == WeatherKind.Snow ? 1f : 0f;
            _sandTarget = kind == WeatherKind.Sandstorm ? 1f : 0f;
            _fogTarget = kind switch
            {
                WeatherKind.Fog => 1f, WeatherKind.Sandstorm => 0.9f, WeatherKind.Storm => 0.35f,
                WeatherKind.Snow => 0.3f, WeatherKind.Rain => 0.15f, _ => 0f,
            };
            if (kind == WeatherKind.Sandstorm) _fogColor = new Color(0.82f, 0.62f, 0.38f);
            else if (kind == WeatherKind.Snow) _fogColor = new Color(0.85f, 0.88f, 0.94f);
            else if (kind is WeatherKind.Rain or WeatherKind.Storm) _fogColor = new Color(0.5f, 0.55f, 0.62f);
            else _fogColor = new Color(0.72f, 0.76f, 0.8f);
            if (instant)
            {
                _rain = _rainTarget; _storm = _stormTarget; _snowFall = _snowTarget; _sand = _sandTarget; _fog = _fogTarget;
                Wetness = _rainTarget > 0f ? 1f : 0f;
                SnowCover = _snowTarget;
                ApplySurfaces();
            }
            Changed?.Invoke(kind);
        }

        /// <summary>Weighted pick for Dynamic mode: mostly clear, sometimes rain, rarer storms, fog, snow, sand.</summary>
        static WeatherKind RandomWeather(WeatherKind not)
        {
            var pool = new[]
            {
                (WeatherKind.Clear, 38f), (WeatherKind.Rain, 20f), (WeatherKind.Storm, 10f),
                (WeatherKind.Fog, 12f), (WeatherKind.Snow, 12f), (WeatherKind.Sandstorm, 8f),
            };
            for (int tries = 0; tries < 10; tries++)
            {
                float total = 0f;
                foreach (var (_, w) in pool) total += w;
                float roll = Random.value * total;
                foreach (var (k, w) in pool)
                    if ((roll -= w) <= 0f)
                    {
                        if (k != not) return k;
                        break;
                    }
            }
            return WeatherKind.Clear;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (_mode == WeatherMode.Dynamic && (_nextChange -= dt) <= 0f)
            {
                _nextChange = Random.Range(70f, 130f);
                Set(_nextKind == Current ? RandomWeather(Current) : _nextKind);
                _nextKind = RandomWeather(Current);
            }

            float k = dt / BlendTime;
            _rain = Mathf.MoveTowards(_rain, _rainTarget, k);
            _storm = Mathf.MoveTowards(_storm, _stormTarget, k);
            _snowFall = Mathf.MoveTowards(_snowFall, _snowTarget, k);
            _sand = Mathf.MoveTowards(_sand, _sandTarget, k);
            _fog = Mathf.MoveTowards(_fog, _fogTarget, k);
            // Roads soak up quickly and dry slowly; snow settles and melts slowly.
            Wetness = Mathf.MoveTowards(Wetness, _rain > 0.05f ? 1f : 0f, dt / (_rain > 0.05f ? 8f : DryTime));
            SnowCover = Mathf.MoveTowards(SnowCover, _snowFall > 0.05f ? 1f : 0f, dt / 20f);

            if (_focus != null)
            {
                var p = _focus.position;
                foreach (var ps in new[] { _rainPs, _snowPs, _sandPs })
                    ps.transform.position = p + Vector3.up * 22f;
            }
            SetRate(_rainPs, 2200f * _rain);
            SetRate(_snowPs, 900f * _snowFall);
            SetRate(_sandPs, 700f * _sand);

            RenderSettings.fog = _fog > 0.01f;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = Mathf.Lerp(0f, 0.0125f, _fog);
            RenderSettings.fogColor = Color.Lerp(_fogColor, _fogColor * 0.35f, DayNight.Night);

            UpdateLightning(dt);
            ApplySurfaces();
            if (_rainAudio != null)
            {
                Loop(_rainAudio, (0.25f * _rain + 0.2f * _storm) * Sound.Effects);
                Loop(_windAudio, (0.3f * _sand + 0.18f * _snowFall + 0.1f * _storm) * Sound.Effects);
            }
            // Rain hitting the road around the player.
            if (_rain > 0.2f && _focus != null && Random.value < _rain)
                Effects.Splash(_focus.position + new Vector3(Random.Range(-14f, 14f), 0.05f, Random.Range(-14f, 14f)), 0.5f);
        }

        static void Loop(AudioSource src, float volume)
        {
            src.volume = volume;
            if (volume > 0.001f && !src.isPlaying) src.Play();
            else if (volume <= 0.001f && src.isPlaying) src.Stop();
        }

        void UpdateLightning(float dt)
        {
            if (_storm > 0.5f && (_lightningTimer -= dt) <= 0f)
            {
                _lightningTimer = Random.Range(6f, 15f);
                _flash = 1f;
                // Thunder follows the flash after a moment.
                Sound.Play(Sfx.Thunder, null, Random.Range(0.6f, 1f), Random.Range(0.85f, 1.1f));
            }
            _flash = Mathf.Max(0f, _flash - dt * 2.5f);
            // A double flicker: bright, dip, bright again.
            float flicker = _flash > 0.6f ? 1f : _flash > 0.45f ? 0.2f : _flash;
            _lightning.enabled = flicker > 0.01f;
            _lightning.intensity = flicker * 3f;
        }

        /// <summary>
        /// Wet roads turn darker and glossy (so the sun and lights glint off them);
        /// snow whitens the ground, roofs and trees. Done by recolouring the few
        /// shared ground materials, so it costs nothing per object.
        /// </summary>
        void ApplySurfaces()
        {
            var road = Materials.For(Palette.RoadAsphalt);
            road.SetFloat("_Smoothness", Mathf.Lerp(0.15f, 0.82f, Wetness));
            road.SetColor("_BaseColor", Color.Lerp(Color.Lerp(Palette.RoadAsphalt, Color.black, 0.25f * Wetness), Palette.White, 0.55f * SnowCover));
            foreach (var c in SnowyGround)
                Tint(c, Color.Lerp(c, Palette.White, 0.82f * SnowCover));
            foreach (var c in Palette.Leaves)
                Tint(c, Color.Lerp(c, Palette.White, 0.5f * SnowCover));
            foreach (var c in Palette.Roofs)
                Tint(c, Color.Lerp(c, Palette.White, 0.75f * SnowCover));
        }

        static void Tint(Color original, Color now) => Materials.For(original).SetColor("_BaseColor", now);

        void SetRate(ParticleSystem ps, float rate)
        {
            var e = ps.emission;
            e.rateOverTime = rate * 2.4f * GraphicsQuality.ParticleDensity;   // same density over the bigger box
        }

        /// <summary>A box of falling particles that follows the player (rain streaks, snowflakes or sand).</summary>
        ParticleSystem Precipitation(string name, Color color, float size, float fallTime, bool stretch)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = fallTime;
            main.startSize = size;
            main.startColor = color;
            main.startSpeed = 0f;
            main.maxParticles = 12000;
            main.playOnAwake = false;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(140f, 1f, 140f);         // covers the corners of the wider view
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            float fall = 22f / fallTime;
            vel.x = new ParticleSystem.MinMaxCurve(name == "Sand" ? 14f : 2f, name == "Sand" ? 20f : 4f);
            vel.y = new ParticleSystem.MinMaxCurve(-fall * 1.1f, -fall * 0.9f);
            vel.z = new ParticleSystem.MinMaxCurve(name == "Sand" ? 6f : 0.5f, name == "Sand" ? 10f : 1.5f);
            if (!stretch)
            {
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = name == "Sand" ? 3f : 1.2f;
                noise.frequency = 0.4f;
            }
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Materials.SoftParticle();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (stretch)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.035f;
                r.lengthScale = 1f;
            }
            ps.Play();
            return ps;
        }

        void OnDestroy()
        {
            // Put the shared ground materials back to normal.
            Wetness = SnowCover = _fog = 0f;
            ApplySurfaces();
            RenderSettings.fog = false;
            if (Instance == this)
                Instance = null;
        }
    }
}
