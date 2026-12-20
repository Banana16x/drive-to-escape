using UnityEngine;

namespace Escape
{
    /// <summary>
    /// When rain or a storm clears in daylight, a rainbow arches over a road near you for a
    /// little while. Drive under it for luck: cash and a full nitro tank. One go per rainbow.
    /// </summary>
    public class Rainbow : MonoBehaviour
    {
        public const int Cash = 150;
        const float Life = 45f, Radius = 11f;
        static readonly Color[] Bands =
        {
            Palette.Hex("E2483C"), Palette.Hex("F2A230"), Palette.Hex("F2E230"), Palette.Hex("6BD13C"),
            Palette.Hex("3C9CE2"), Palette.Hex("5A4FD8"), Palette.Hex("9B4FD8"),
        };

        World _world;
        WeatherKind _last;
        Transform _arch;
        Vector3 _centre, _across;
        float _until;
        Material[] _mats;

        /// <summary>Where it stands (for the map), while there is one.</summary>
        public Vector3? MapPos => _arch != null ? _centre : null;

        public void Init(World world)
        {
            _world = world;
            _last = Weather.Current;
            if (Weather.Instance != null)
                Weather.Instance.Changed += OnWeather;
        }

        void OnDestroy()
        {
            FreeMaterials();
            if (Weather.Instance != null)
                Weather.Instance.Changed -= OnWeather;
        }

        Vector3 _player;
        void OnWeather(WeatherKind now)
        {
            bool wasWet = _last is WeatherKind.Rain or WeatherKind.Storm;
            _last = now;
            if (wasWet && now == WeatherKind.Clear && DayNight.Night < 0.3f)
                Spawn(_player);
        }

        /// <summary>For tests: put one up now.</summary>
        public void DebugSpawn(Vector3 near) => Spawn(near);

        void Spawn(Vector3 near)
        {
            if (_arch != null)
                Destroy(_arch.gameObject);
            for (int tries = 0; tries < 20; tries++)
            {
                var spot = _world.RandomRoadPositionNear(near, 50f, 90f);
                if (spot == null)
                    continue;
                var t = World.TileOf(spot.Value);
                bool alongX = t.y % World.Block == 0, alongZ = t.x % World.Block == 0;
                if (alongX == alongZ || _world.IsBridge(t))
                    continue;                                       // a straight stretch, not a junction or bridge
                _centre = World.TileCenter(t);
                _centre.y = 0f;
                _across = alongX ? Vector3.forward : Vector3.right;   // the arch spans the road
                Build();
                _until = Time.time + Life;
                return;
            }
        }

        void FreeMaterials()
        {
            if (_mats == null)
                return;
            foreach (var m in _mats)
                if (m != null) Destroy(m);
            _mats = null;
        }

        void Build()
        {
            FreeMaterials();
            _arch = new GameObject("Rainbow").transform;
            _arch.SetParent(transform, false);
            _arch.position = _centre;
            _mats = new Material[Bands.Length];
            for (int b = 0; b < Bands.Length; b++)
            {
                _mats[b] = Materials.Glow(new Color(Bands[b].r, Bands[b].g, Bands[b].b, 0.75f));
                float r = Radius + 3f - b * 0.5f;                  // red on the outside
                const int Segments = 28;
                for (int s = 0; s < Segments; s++)
                {
                    float a0 = Mathf.PI * s / Segments, a1 = Mathf.PI * (s + 1) / Segments, am = (a0 + a1) * 0.5f;
                    var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(seg.GetComponent<Collider>());
                    seg.transform.SetParent(_arch, false);
                    seg.transform.position = _centre + _across * (Mathf.Cos(am) * r) + Vector3.up * (Mathf.Sin(am) * r);
                    seg.transform.rotation = Quaternion.LookRotation(Vector3.Cross(_across, Vector3.up), _across * -Mathf.Sin(am) + Vector3.up * Mathf.Cos(am))
                        * Quaternion.identity;
                    seg.transform.localScale = new Vector3(0.6f, r * Mathf.PI / Segments + 0.05f, 0.5f);
                    var mr = seg.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = _mats[b];
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        /// <summary>One frame; true when the player has just driven under it.</summary>
        public bool Tick(PlayerCar car, Vector3 player)
        {
            _player = player;
            if (_arch == null)
                return false;
            float left = _until - Time.time;
            if (left <= 0f)
            {
                Destroy(_arch.gameObject);
                _arch = null;
                return false;
            }
            if (left < 3f)
                foreach (var m in _mats)
                {
                    var c = m.color;
                    c.a = 0.75f * left / 3f;                        // fades away at the end
                    m.color = c;
                }
            if (car == null || car.Flying)
                return false;
            var d = car.transform.position - _centre;
            d.y = 0f;
            var along = Vector3.Cross(Vector3.up, _across);
            if (Mathf.Abs(Vector3.Dot(d, along)) > 1.5f || Mathf.Abs(Vector3.Dot(d, _across)) > Radius)
                return false;
            Effects.Sparkle(car.transform.position + Vector3.up * 2f, Palette.Accent, 40, 3f, Vector3.up * 3f);
            Destroy(_arch.gameObject, 0.5f);
            _arch = null;
            return true;
        }
    }
}
