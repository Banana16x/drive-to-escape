using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    public enum TimeOfDayMode { Cycle, Day, Sunset, Night }

    /// <summary>
    /// Time of day: moves the sun (or moon), blends sky, ambient and sun colours
    /// between dawn / day / sunset / night, and lights the city at night — windows,
    /// streetlamp heads, car lights, and a small pool of real point lights that
    /// follows the player to the nearest streetlamps (instead of hundreds of lights).
    /// </summary>
    public class DayNight : MonoBehaviour
    {
        const float CycleSeconds = 480f;      // one full day in Cycle mode
        const int LampLights = 16;
        const float LampRange = 16f;
        const float LampIntensity = 9f;

        /// <summary>0 in full daylight, 1 at night.</summary>
        public static float Night { get; private set; }
        public static float Hour { get; private set; } = 13f;

        Light _sun;
        Camera _camera;
        readonly List<Light> _lampPool = new();
        IReadOnlyList<Vector3> _lamps = System.Array.Empty<Vector3>();
        Transform _focus;
        float _poolTimer;

        // Key times of day and their look: sun colour/intensity, sky, ambient (sky / equator / ground).
        struct Look
        {
            public float Hour;
            public Color Sun, Sky, AmbSky, AmbEquator, AmbGround;
            public float Intensity;
        }

        static readonly Look[] Looks =
        {
            new() { Hour = 0f,  Sun = Palette.Moon, Intensity = 0.35f, Sky = Palette.NightSky,
                    AmbSky = Palette.Hex("2A3557"), AmbEquator = Palette.Hex("1C2238"), AmbGround = Palette.Hex("12141C") },
            new() { Hour = 5f,  Sun = Palette.Moon, Intensity = 0.35f, Sky = Palette.NightSky,
                    AmbSky = Palette.Hex("2A3557"), AmbEquator = Palette.Hex("1C2238"), AmbGround = Palette.Hex("12141C") },
            new() { Hour = 6.5f, Sun = Palette.Hex("FFB37A"), Intensity = 0.8f, Sky = Palette.Hex("F2B28C"),
                    AmbSky = Palette.Hex("C9A6B8"), AmbEquator = Palette.Hex("9A8A90"), AmbGround = Palette.Hex("4A3E3A") },
            new() { Hour = 8.5f, Sun = Palette.SunKey, Intensity = 1.25f, Sky = Palette.Sky,
                    AmbSky = Palette.AmbientSky, AmbEquator = Palette.AmbientEquator, AmbGround = Palette.AmbientGround },
            new() { Hour = 16.5f, Sun = Palette.SunKey, Intensity = 1.25f, Sky = Palette.Sky,
                    AmbSky = Palette.AmbientSky, AmbEquator = Palette.AmbientEquator, AmbGround = Palette.AmbientGround },
            new() { Hour = 18.3f, Sun = Palette.Hex("FF8A4C"), Intensity = 0.95f, Sky = Palette.Hex("F08A5D"),
                    AmbSky = Palette.Hex("C98A8A"), AmbEquator = Palette.Hex("8C6A6A"), AmbGround = Palette.Hex("3E2E2E") },
            new() { Hour = 19.6f, Sun = Palette.Moon, Intensity = 0.35f, Sky = Palette.NightSky,
                    AmbSky = Palette.Hex("2A3557"), AmbEquator = Palette.Hex("1C2238"), AmbGround = Palette.Hex("12141C") },
            new() { Hour = 24f, Sun = Palette.Moon, Intensity = 0.35f, Sky = Palette.NightSky,
                    AmbSky = Palette.Hex("2A3557"), AmbEquator = Palette.Hex("1C2238"), AmbGround = Palette.Hex("12141C") },
        };

        public static float StartHour(TimeOfDayMode mode) => mode switch
        {
            TimeOfDayMode.Day => 13f,
            TimeOfDayMode.Sunset => 18.1f,
            TimeOfDayMode.Night => 22.5f,
            _ => Random.Range(7f, 20f),      // cycle: start somewhere in the day, it keeps turning
        };

        void Awake()
        {
            _sun = RenderSettings.sun != null ? RenderSettings.sun : FindAnyObjectByType<Light>();
            _camera = Camera.main;
            var pool = new GameObject("StreetlampLights").transform;
            pool.SetParent(transform, false);
            for (int i = 0; i < LampLights; i++)
            {
                var l = new GameObject("Lamp").AddComponent<Light>();
                l.transform.SetParent(pool, false);
                l.type = LightType.Point;
                l.range = LampRange;
                l.color = Palette.LampGlow;
                l.shadows = LightShadows.None;
                l.enabled = false;
                _lampPool.Add(l);
            }
        }

        /// <summary>A new run (or world): where the lamps are, who to light around, and the start time.</summary>
        public void Begin(IReadOnlyList<Vector3> lamps, Transform focus, TimeOfDayMode mode)
        {
            _lamps = lamps;
            _focus = focus;
            Hour = StartHour(mode);
            _poolTimer = 0f;
            Apply();
        }

        public void SetMode(TimeOfDayMode mode)
        {
            Hour = StartHour(mode);
            Apply();
        }

        void Update()
        {
            if (GraphicsQuality.Settings != null && GraphicsQuality.Settings.timeOfDay == TimeOfDayMode.Cycle)
                Hour = (Hour + Time.deltaTime * 24f / CycleSeconds) % 24f;
            Apply();
            if ((_poolTimer -= Time.deltaTime) <= 0f)
            {
                _poolTimer = 0.25f;
                AssignLampLights();
            }
        }

        void Apply()
        {
            // Blend between the two looks either side of the current hour.
            int i = 0;
            while (i < Looks.Length - 2 && Hour >= Looks[i + 1].Hour)
                i++;
            var a = Looks[i];
            var b = Looks[i + 1];
            float t = Mathf.InverseLerp(a.Hour, b.Hour, Hour);

            Night = Mathf.Clamp01(Mathf.Max(Mathf.InverseLerp(18.2f, 19.6f, Hour), 1f - Mathf.InverseLerp(5.2f, 6.8f, Hour)));
            if (Hour > 6.8f && Hour < 18.2f)
                Night = 0f;

            if (_sun != null)
            {
                _sun.color = Color.Lerp(a.Sun, b.Sun, t);
                _sun.intensity = Mathf.Lerp(a.Intensity, b.Intensity, t);
                _sun.transform.rotation = SunRotation();
            }
            RenderSettings.ambientSkyColor = Color.Lerp(a.AmbSky, b.AmbSky, t);
            RenderSettings.ambientEquatorColor = Color.Lerp(a.AmbEquator, b.AmbEquator, t);
            RenderSettings.ambientGroundColor = Color.Lerp(a.AmbGround, b.AmbGround, t);
            if (_camera != null)
                _camera.backgroundColor = Color.Lerp(a.Sky, b.Sky, t);

            Materials.SetNightGlow(Night);
            Materials.FlickerNeon(Night);
        }

        /// <summary>The sun arcs east to west through the day; at night the moon hangs high in the south-west.</summary>
        Quaternion SunRotation()
        {
            if (Night >= 1f)
                return Quaternion.Euler(55f, 30f, 0f);
            float day = Mathf.InverseLerp(6f, 19f, Hour);                 // 0 at sunrise, 1 at sunset
            float elevation = Mathf.Lerp(8f, 62f, Mathf.Sin(day * Mathf.PI));
            float azimuth = Mathf.Lerp(-80f, 120f, day);
            var sunRot = Quaternion.Euler(elevation, azimuth, 0f);
            return Night > 0f ? Quaternion.Slerp(sunRot, Quaternion.Euler(55f, 30f, 0f), Night) : sunRot;
        }

        /// <summary>Moves the pool of real lights to the streetlamps nearest the player.</summary>
        void AssignLampLights()
        {
            bool on = Night > 0.05f && _focus != null && _lamps.Count > 0;
            if (!on)
            {
                foreach (var l in _lampPool)
                    l.enabled = false;
                return;
            }
            var focus = _focus.position;
            var nearest = new List<Vector3>(_lamps);
            nearest.Sort((p, q) => (p - focus).sqrMagnitude.CompareTo((q - focus).sqrMagnitude));
            for (int i = 0; i < _lampPool.Count; i++)
            {
                var l = _lampPool[i];
                l.enabled = i < nearest.Count;
                if (!l.enabled)
                    continue;
                l.transform.position = nearest[i];
                l.intensity = LampIntensity * Night;
            }
        }
    }
}
