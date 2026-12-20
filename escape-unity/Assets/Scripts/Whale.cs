using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The whale in the bay: every so often a great dark shape rises under the water (bubbles, a growing
    /// shadow - that is the warning), then its back breaks the surface, it blows, lies there a few seconds and
    /// sinks again. Be over its back in a boat while it is up and the boat is tossed into the air - a prize,
    /// once each time it surfaces; a police boat that is there is flung aside. It hurts nobody and nothing
    /// here is solid. Where it lives comes from the map seed, when it surfaces from the run clock, and where
    /// exactly each time from both - so a daily is the same for everybody.
    /// </summary>
    public class Whale : MonoBehaviour
    {
        public const int TossBonus = 100, PoliceBonus = 40;
        public const float Period = 50f, Warning = 4f, Rise = 0.8f, Up = 3.5f, Sink = 1.5f, Reach = 7f, Wander = 28f, TossHeight = 7f, TossTime = 1.8f,
            FromOthers = 60f, Deep = 4.5f, Length = 15f;

        public enum Phase { Deep, Warning, Rising, Up, Sinking }

        World _world;
        Vector3 _home, _spot;
        int _seed, _surfacings;
        float _offset, _clock, _since = float.NaN, _bubble, _spoutAt;      // _since: seconds since this surfacing began (NaN: deep)
        bool _tossed, _blown;
        Transform _body, _shadow, _spout;
        readonly HashSet<PoliceCar> _flung = new();

        public bool Exists { get; private set; }
        public Vector3 Home => _home;
        /// <summary>Where it is surfacing (or last surfaced).</summary>
        public Vector3 Spot => _spot;
        public Phase Now => float.IsNaN(_since) ? Phase.Deep : PhaseAt(_since);
        public int Surfacings => _surfacings;
        /// <summary>The run clock it keeps time by (tests wind it on).</summary>
        public float Clock { get => _clock; set => _clock = value; }
        public float Offset => _offset;

        /// <summary>The player's boat has been tossed.</summary>
        public event System.Action Tossed;
        /// <summary>A police boat has been flung off its back.</summary>
        public event System.Action<PoliceCar> Flung;

        /// <summary>What it is doing, this long after a surfacing began.</summary>
        public static Phase PhaseAt(float since) =>
            since < 0f ? Phase.Deep : since < Warning ? Phase.Warning : since < Warning + Rise ? Phase.Rising : since < Warning + Rise + Up ? Phase.Up
            : since < Warning + Rise + Up + Sink ? Phase.Sinking : Phase.Deep;

        /// <summary>Is its back out of the water (so that a boat over it is tossed)?</summary>
        public static bool BackIsUp(Phase p) => p is Phase.Rising or Phase.Up;

        /// <summary>How far under the sea its back is (0: right up), this long after a surfacing began.</summary>
        public static float DepthAt(float since) => PhaseAt(since) switch
        {
            Phase.Warning => Mathf.Lerp(Deep, Deep * 0.45f, since / Warning),
            Phase.Rising => Mathf.Lerp(Deep * 0.45f, 0f, Mathf.SmoothStep(0f, 1f, (since - Warning) / Rise)),
            Phase.Up => 0f,
            Phase.Sinking => Mathf.Lerp(0f, Deep, (since - Warning - Rise - Up) / Sink),
            _ => Deep,
        };

        /// <summary>Is a surfacing due to begin between these two moments on the run clock? (Once every Period, from offset on.)</summary>
        public static bool DueBetween(float before, float now, float offset) =>
            now >= offset && (before < offset || Mathf.Floor((now - offset) / Period) > Mathf.Floor((before - offset) / Period));

        /// <summary>Where it lives: out in the open sea of the bay, well clear of the shore, the bridges and everything in avoid. Seeded.</summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 home)
        {
            var rng = new System.Random(seed ^ 0x3A1E);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var spots = new List<Vector3>();
            for (int by = 0; by < World.SeaRows; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.IsBoatWater(c, 30f) && !world.UnderBridge(c) && !keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < FromOthers))
                        spots.Add(c);
                }
            home = spots.Count > 0 ? spots[rng.Next(spots.Count)] : default;
            return spots.Count > 0;
        }

        /// <summary>
        /// Where the nth surfacing is: somewhere within Wander of home - the same for the same map and the same n -
        /// on open water (home itself if that somewhere is not).
        /// </summary>
        public static Vector3 SpotFor(World world, Vector3 home, int seed, int n)
        {
            var rng = new System.Random(seed * 31 + n * 7919 + 17);
            var p = home + Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f) * (Vector3.forward * (6f + (float)rng.NextDouble() * (Wander - 6f)));
            return world != null && world.IsBoatWater(p, 10f) && !world.UnderBridge(p) ? p : home;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            _world = world;
            _seed = seed;
            if (!Place(world, seed, avoid, out _home))
                return;
            _spot = _home;
            _offset = 15f + (float)new System.Random(seed ^ 0x0FF5E7).NextDouble() * (Period - 15f);
            var hide = Materials.For(Palette.Hex("2E4A6B"));
            var pale = Materials.For(Palette.Hex("9FB6C8"));
            _body = new GameObject("Whale").transform;
            _body.SetParent(transform, false);
            // A long dark back (most of it stays under), a paler patch, the flukes of the tail standing up behind.
            Part(_body, Vector3.zero, new Vector3(5.6f, 3.4f, Length), hide);
            Part(_body, new Vector3(0f, 0.9f, 3.2f), new Vector3(3.2f, 1.9f, 4.4f), pale);
            Part(_body, new Vector3(0f, 0.6f, -Length * 0.52f), new Vector3(1.4f, 1.2f, 3f), hide);
            foreach (float x in new[] { -1f, 1f })
                Part(_body, new Vector3(x * 1.7f, 1.5f, -Length * 0.62f), new Vector3(3.2f, 0.5f, 1.8f), hide).localRotation = Quaternion.Euler(-25f, x * 25f, 0f);
            _body.gameObject.SetActive(false);
            // Its shadow under the water before it comes up, and the spout when it blows.
            _shadow = Part(transform, Vector3.zero, new Vector3(6f, 0.02f, Length), Materials.GlowShared(new Color(0.02f, 0.08f, 0.16f, 0.5f)));
            _shadow.gameObject.SetActive(false);
            _spout = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
            Destroy(_spout.GetComponent<Collider>());
            _spout.SetParent(transform, false);
            var sr = _spout.GetComponent<MeshRenderer>();
            sr.sharedMaterial = Materials.GlowShared(new Color(0.85f, 0.95f, 1f, 0.7f));
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _spout.gameObject.SetActive(false);
            Exists = true;
        }

        static Transform Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Is a boat here over its back (the whale lying along heading at spot)?</summary>
        public static bool OverBack(Vector3 spot, Vector3 heading, Vector3 boat)
        {
            var rel = Flat(boat - spot);
            float along = Vector3.Dot(rel, heading), across = Vector3.Dot(rel, Vector3.Cross(Vector3.up, heading));
            return Mathf.Abs(along) < Reach && Mathf.Abs(across) < Reach * 0.55f;
        }

        Vector3 Heading => Quaternion.Euler(0f, (_seed % 360 + _surfacings * 67) % 360, 0f) * Vector3.forward;

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            float before = _clock;
            _clock += dt;
            if (float.IsNaN(_since))
            {
                if (!DueBetween(before, _clock, _offset))
                    return;
                // Time to come up: somewhere new each time.
                _since = 0f;
                _spot = SpotFor(_world, _home, _seed, _surfacings);
                _surfacings++;
                _tossed = _blown = false;
                _flung.Clear();
                _shadow.gameObject.SetActive(true);
            }
            else
                _since += dt;
            var phase = PhaseAt(_since);
            var heading = Heading;
            float sea = World.SeaLevel;
            float away = where.HasValue ? Flat(where.Value - _spot).magnitude : float.MaxValue;
            if (phase == Phase.Deep)
            {
                _since = float.NaN;
                _body.gameObject.SetActive(false);
                _shadow.gameObject.SetActive(false);
                _spout.gameObject.SetActive(false);
                return;
            }
            float depth = DepthAt(_since);
            // The shadow: small and faint when it is deep, the size of the whale as it comes up.
            float grow = Mathf.Lerp(0.35f, 1f, 1f - depth / Deep);
            _shadow.SetPositionAndRotation(_spot + Vector3.up * (sea + 0.04f), Quaternion.LookRotation(heading));
            _shadow.localScale = new Vector3(6f * grow, 0.02f, Length * grow);
            _shadow.gameObject.SetActive(phase is Phase.Warning or Phase.Sinking);
            bool show = phase != Phase.Warning;
            if (_body.gameObject.activeSelf != show)
                _body.gameObject.SetActive(show);
            // (The top of its back stands a metre out of the sea when it is right up.)
            _body.SetPositionAndRotation(_spot + Vector3.up * (sea - 0.7f - depth + Mathf.Sin(Time.time * 1.2f) * 0.08f), Quaternion.LookRotation(heading));
            if (away < 220f && (_bubble -= dt) <= 0f)
            {
                _bubble = phase == Phase.Warning ? 0.25f : 0.5f;
                var at = _spot + heading * Random.Range(-Length * 0.4f, Length * 0.4f) + Vector3.Cross(Vector3.up, heading) * Random.Range(-2.5f, 2.5f);
                Effects.Splash(at, phase == Phase.Warning ? 0.3f + (1f - depth / Deep) * 1.2f : 0.8f);
            }
            if (phase == Phase.Rising && !_blown)
            {
                // Up she comes - and blows.
                _blown = true;
                _spoutAt = _since;
                Sound.Play(Sfx.Splash, _spot, 1f, 0.6f);
                Sound.Play(Sfx.BoatHorn, _spot, 0.6f, 0.45f);        // a long low note
                if (away < 120f)
                    Effects.Shake(0.4f);
                for (int i = 0; i < 6; i++)
                    Effects.Splash(_spot + heading * ((i - 2.5f) * 2.4f), 2.5f);
            }
            // The spout: a column of spray from the blow-hole, up and down again in a couple of seconds.
            float blowing = _blown ? (_since - _spoutAt) / 2.2f : 2f;
            bool spouting = blowing >= 0f && blowing < 1f;
            if (_spout.gameObject.activeSelf != spouting)
                _spout.gameObject.SetActive(spouting);
            if (spouting)
            {
                float h = Mathf.Sin(blowing * Mathf.PI) * 6f + 0.2f;
                _spout.position = _spot + heading * 3.2f + Vector3.up * (sea + 0.6f - depth + h * 0.5f);
                _spout.localScale = new Vector3(0.7f + blowing * 0.8f, h * 0.5f, 0.7f + blowing * 0.8f);
                if (away < 220f && Random.value < dt * 14f)
                    Effects.Splash(_spot + heading * 3.2f + Vector3.up * (sea + h), 1.5f);
            }
            if (!BackIsUp(phase))
                return;
            // The player's boat over its back: tossed, once each time the whale comes up.
            if (car != null && !_tossed && car.IsBoatHull && !car.Flying && !car.Hidden && !car.Hopping && OverBack(_spot, heading, car.transform.position))
            {
                _tossed = true;
                car.Hop(TossHeight, TossTime);
                Sound.Play(Sfx.Whoosh, null, 0.9f, 0.7f);
                Effects.Splash(car.transform.position, 3f);
                Effects.Shake(0.6f);
                Tossed?.Invoke();
            }
            if (police == null)
                return;
            foreach (var cop in police)
            {
                if (cop == null || !cop.IsBoat || cop.IsWrecked || _flung.Contains(cop) || !OverBack(_spot, heading, cop.transform.position))
                    continue;
                _flung.Add(cop);
                var off = Flat(cop.transform.position - _spot);
                cop.Knock((off.sqrMagnitude > 0.01f ? off.normalized : heading) * 11f, 0.5f);
                Effects.Splash(cop.transform.position, 2.5f);
                Flung?.Invoke(cop);
            }
        }
    }
}
