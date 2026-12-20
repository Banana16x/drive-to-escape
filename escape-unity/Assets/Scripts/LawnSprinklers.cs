using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Lawn sprinklers: on a few suburban lawns a sprinkler turns to and fro, a fan of water sweeping over a
    /// round patch of wet grass. Drive through the spray and there is a rainbow over the lawn for a moment and
    /// a few points - and whatever paint or wet cement the tyres were trailing is washed off. Nothing here is
    /// solid. Which lawns comes from the map seed.
    /// </summary>
    public class LawnSprinklers : MonoBehaviour
    {
        public const int Count = 4, RainbowBonus = 25, Bands = 7, Segments = 14, Jets = 5;
        public const float MinApart = 150f, InLot = 11f, SprayRadius = 7f, MinSpeed = 6f, PaysEvery = 30f, SweepAngle = 65f, SweepPeriod = 4f,
            RainbowFor = 3.5f, RainbowRadius = 6.5f, BandWidth = 0.32f, KeepClear = 24f;

        static readonly Color[] BandColours =
        {
            Palette.Hex("E8323C"), Palette.Hex("FF8A1E"), Palette.Hex("FFD21F"), Palette.Hex("2FBF71"), Palette.Hex("2F8FD8"), Palette.Hex("4B4FD8"), Palette.Hex("9B4FE0"),
        };

        class Sprinkler
        {
            public Vector3 At;
            public Transform Head;
            public float Ready, Phase;
            public bool Inside;
        }

        readonly List<Sprinkler> _all = new();
        Transform _rainbow;
        float _rainbowUntil, _drip;

        public int Total => _all.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var s in _all) yield return s.At; } }
        public Vector3 Position(int i) => _all[i].At;
        public int Soakings { get; private set; }
        public bool RainbowUp => _rainbow != null && _rainbow.gameObject.activeSelf;

        /// <summary>The player has driven through a sprinkler's spray (true: this one pays).</summary>
        public event System.Action<bool> Soaked;

        /// <summary>Which way the fan of water points (degrees either side of straight ahead), this long into its sweep.</summary>
        public static float Sweep(float t) => Mathf.Sin(t * (Mathf.PI * 2f / SweepPeriod)) * SweepAngle;

        /// <summary>Is a car this far from the sprinkler, going this fast, driving through the spray?</summary>
        public static bool InSpray(float distance, float speed) => distance < SprayRadius && speed >= MinSpeed;

        /// <summary>Where segment j of band i of the rainbow is, in the plane of the arch (x across, y up), and how far it is turned (about the way the arch faces) so that it lies along the arch.</summary>
        public static Vector2 RainbowPoint(int band, int segment, out float turn)
        {
            float r = RainbowRadius - band * BandWidth;
            float a = (segment + 0.5f) * (180f / Segments);
            turn = -a;          // (the segment's long side lies along the arch, not across it)
            return new Vector2(-Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * r;
        }

        /// <summary>
        /// Which lawns: a quarter of a suburban block, InLot metres out from its middle each way, on open grass with
        /// nothing solid in the spray, far from the start, from each other and from everything in avoid. Seeded.
        /// </summary>
        public static List<Vector3> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x5921A);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var lawns = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) != District.Suburb)
                        continue;
                    foreach (float x in new[] { -InLot, InLot })
                        foreach (float z in new[] { -InLot, InLot })
                            lawns.Add(c + new Vector3(x, 0f, z));
                }
            for (int i = lawns.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (lawns[i], lawns[j]) = (lawns[j], lawns[i]);
            }
            var spots = new List<Vector3>();
            foreach (var p in lawns)
            {
                if (spots.Count >= Count)
                    break;
                if (world.DistrictAt(p) != District.Suburb || world.TileAt(World.TileOf(p)) != Tile.Lot || World.IsBlocked(p, SprayRadius + 0.5f) || world.IsWater(p, 2f)
                    || world.NearRail(p, 12f) || Vector3.Distance(p, start) < 60f
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), p) < KeepClear) || spots.Exists(s => Vector3.Distance(s, p) < MinApart))
                    continue;
                spots.Add(p);
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var brass = Materials.For(Palette.Hex("C9A227"));
            var wet = Materials.For(Palette.Hex("3E9E3A"));
            var water = Materials.GlowShared(new Color(0.75f, 0.92f, 1f, 0.6f));
            foreach (var at in Place(world, seed, start, avoid))
            {
                world.ClearScenery(at, SprayRadius);
                var s = new Sprinkler { At = at, Phase = _all.Count * 1.3f };
                var root = new GameObject("LawnSprinkler").transform;
                root.SetParent(transform, false);
                root.position = at + Vector3.up * World.Curb;
                // The wet patch of grass, the little brass head, and the fan of water it throws.
                Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0f), new Vector3(SprayRadius * 2f, 0.02f, SprayRadius * 2f), wet, Quaternion.identity);
                Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.3f, 0f), new Vector3(0.3f, 0.3f, 0.3f), brass, Quaternion.identity);
                s.Head = new GameObject("Head").transform;
                s.Head.SetParent(root, false);
                s.Head.localPosition = new Vector3(0f, 0.6f, 0f);
                Part(s.Head, PrimitiveType.Cube, Vector3.zero, new Vector3(0.5f, 0.2f, 0.3f), brass, Quaternion.identity);
                for (int j = 0; j < Jets; j++)
                {
                    // Each jet a long thin streak going up and out, and its mirror the other way (it throws both sides).
                    float lean = 30f + j * 9f, len = SprayRadius - 0.6f - j * 0.7f;
                    foreach (float way in new[] { 1f, -1f })
                    {
                        var rot = Quaternion.Euler(-lean, way > 0f ? 0f : 180f, 0f);
                        Part(s.Head, PrimitiveType.Cube, rot * (Vector3.forward * (len * 0.5f)), new Vector3(0.1f, 0.1f, len), water, rot);
                    }
                }
                _all.Add(s);
            }
            // One rainbow, put up over whichever sprinkler was last driven through.
            _rainbow = new GameObject("Rainbow").transform;
            _rainbow.SetParent(transform, false);
            for (int b = 0; b < Bands; b++)
            {
                var c = BandColours[b];
                var mat = Materials.GlowShared(new Color(c.r, c.g, c.b, 0.8f));
                float arc = (RainbowRadius - b * BandWidth) * Mathf.PI / Segments;
                for (int j = 0; j < Segments; j++)
                {
                    var p = RainbowPoint(b, j, out float turn);
                    Part(_rainbow, PrimitiveType.Cube, new Vector3(p.x, p.y, 0f), new Vector3(BandWidth, arc * 1.05f, 0.12f), mat, Quaternion.Euler(0f, 0f, turn));
                }
            }
            _rainbow.gameObject.SetActive(false);
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The run is over: no rainbow left standing half-grown over the results.</summary>
        public void Clear()
        {
            if (_rainbow != null)
                _rainbow.gameObject.SetActive(false);
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (_rainbow != null && _rainbow.gameObject.activeSelf)
            {
                // Fading out by shrinking a little into the ground at the end.
                float left = _rainbowUntil - Time.time;
                if (left <= 0f)
                    _rainbow.gameObject.SetActive(false);
                else
                    _rainbow.localScale = Vector3.one * Mathf.Clamp01(Mathf.Min(left / 0.5f, (RainbowFor - left) / 0.3f + 0.2f));
            }
            _drip -= dt;
            foreach (var s in _all)
            {
                float away = where.HasValue ? Flat(where.Value - s.At).magnitude : float.MaxValue;
                if (away < 160f)
                {
                    float yaw = Sweep(Time.time + s.Phase);
                    s.Head.localRotation = Quaternion.Euler(0f, yaw, 0f);
                    if (away < 70f && _drip <= 0f)
                    {
                        // Drops landing where the fan is pointing, both sides.
                        var out_ = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (SprayRadius - 1.2f);
                        Effects.Splash(s.At + out_ * Random.Range(0.5f, 1f), 0.4f);
                        Effects.Splash(s.At - out_ * Random.Range(0.5f, 1f), 0.4f);
                    }
                }
                bool inside = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 2f
                              && InSpray(Flat(car.transform.position - s.At).magnitude, car.Speed);
                if (inside && !s.Inside)
                {
                    // Through the spray: a rainbow across the way the car is going, facing whoever is looking.
                    Soakings++;
                    bool pays = Time.time >= s.Ready;
                    if (pays)
                        s.Ready = Time.time + PaysEvery;
                    var cam = Camera.main;
                    var face = cam != null ? Flat(cam.transform.forward) : Vector3.forward;
                    _rainbow.SetPositionAndRotation(s.At + Vector3.up * 0.2f, Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? face.normalized : Vector3.forward));
                    _rainbow.localScale = Vector3.one * 0.2f;
                    _rainbow.gameObject.SetActive(true);
                    _rainbowUntil = Time.time + RainbowFor;
                    Sound.Play(Sfx.Splash, s.At, 0.7f, 1.4f);
                    Effects.Splash(car.transform.position, 2f);
                    Soaked?.Invoke(pays);
                }
                // (Out again only once well clear or stopped - so sitting on the edge of the spray is not a string of soakings.)
                if (!inside && (car == null || Flat(car.transform.position - s.At).magnitude > SprayRadius + 2f))
                    s.Inside = false;
                else if (inside)
                    s.Inside = true;
            }
            if (_drip <= 0f)
                _drip = 0.12f;
        }
    }
}
