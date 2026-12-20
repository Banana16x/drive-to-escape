using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The bubble machine: a bright box on wheels at the edge of a park with a big hoop on top, blowing giant
    /// soap bubbles that wobble away across the grass at about the height of a car. Drive through one and it
    /// pops; pop another soon after and it is a string - each pop in a string worth a little more than the
    /// last. Police cars pop them too. The bubbles that nobody pops burst by themselves in the end. Nothing
    /// here is solid. Which park, and which way the bubbles drift, come from the map seed.
    /// </summary>
    public class BubbleMachine : MonoBehaviour
    {
        public const int MaxBubbles = 8, BestStreak = 5, PerStreak = 2;
        public const float Every = 2.5f, Lives = 16f, Drift = 2.2f, StringWithin = 2f, KeepClear = 15f, MinSize = 1.7f, MaxSize = 2.5f, CarReach = 1.3f, RunsWhenWithin = 160f, PopSpeed = 3f, LineClear = 7f;

        static readonly Color[] Tints =
        {
            new Color(0.7f, 0.9f, 1f, 0.52f), new Color(1f, 0.75f, 0.95f, 0.52f), new Color(0.8f, 1f, 0.8f, 0.52f), new Color(1f, 0.95f, 0.7f, 0.52f),
        };

        class Bubble
        {
            public Transform T;
            public Vector3 Pos;
            public float Size, Age, Phase, Height;
        }

        Vector3 _at, _wind;
        Transform _hoop;
        readonly List<Bubble> _bubbles = new();
        readonly Stack<Transform>[] _spare = { new(), new(), new(), new() };
        float _next, _lastPop = -99f;
        int _blown;

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>The way the bubbles drift.</summary>
        public Vector3 Wind => _wind;
        public int Floating => _bubbles.Count;
        public Vector3 BubbleAt(int i) => _bubbles[i].Pos;
        /// <summary>Pops in the string so far.</summary>
        public int Streak { get; private set; }
        public int Pops { get; private set; }

        /// <summary>The player has popped a bubble: which pop of the string this is.</summary>
        public event System.Action<int> Popped;

        /// <summary>What the nth pop of a string pays.</summary>
        public static int PrizeFor(int nth) => PerStreak * Mathf.Clamp(nth, 1, BestStreak);

        /// <summary>Does a car this far (along the ground) from the middle of a bubble this big go through it?</summary>
        public static bool Bursts(float distance, float size) => distance < size * 0.5f + CarReach;

        /// <summary>Is this point within clear of the line the bubbles drift along from a machine at at, blowing along wind?</summary>
        public static bool NearDriftLine(Vector3 at, Vector3 wind, Vector3 point, float clear)
        {
            var rel = new Vector3(point.x - at.x, 0f, point.z - at.z);
            float t = Mathf.Clamp(Vector3.Dot(rel, wind), 0f, Drift * Lives);
            return (rel - wind * t).magnitude < clear;
        }

        /// <summary>
        /// Where it stands: at the edge of a park - a corner, or the middle of a side - with open grass downwind for the
        /// bubbles to cross, away from the railway and from everything in avoid. wind: in towards the middle of the
        /// park. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 wind)
        {
            var rng = new System.Random(seed ^ 0xB0BB1E);
            at = default;
            wind = Vector3.right;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var parks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Park)
                        parks.Add(c);
                }
            for (int i = parks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (parks[i], parks[j]) = (parks[j], parks[i]);
            }
            var offsets = new[]
            {
                new Vector3(-14f, 0f, -14f), new Vector3(14f, 0f, -14f), new Vector3(-14f, 0f, 14f), new Vector3(14f, 0f, 14f),
                new Vector3(-17f, 0f, 0f), new Vector3(17f, 0f, 0f), new Vector3(0f, 0f, -17f), new Vector3(0f, 0f, 17f),
            };
            foreach (var park in parks)
            {
                int first = rng.Next(offsets.Length);
                for (int k = 0; k < offsets.Length; k++)
                {
                    var c = park + offsets[(first + k) % offsets.Length];
                    var w = (park - c).normalized;
                    if (world.NearRail(c, 12f) || World.IsBlocked(c, 3f) || world.IsWater(c, 3f) || world.DistrictAt(c) != District.Park || world.TileAt(World.TileOf(c)) != Tile.Lot
                        || keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), c) < KeepClear) || World.IsBlocked(c + w * 8f, 2.5f)
                        || World.IsBlocked(c + w * 18f, 2f) || World.IsBlocked(c + w * 28f, 2f) || keep.Exists(o => NearDriftLine(c, w, o, LineClear)))
                        continue;
                    at = c;
                    wind = w;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at, out _wind))
                return;
            world.ClearScenery(_at, 3f);
            var body = Materials.For(Palette.Hex("FF4FA8"));
            var trim = Materials.For(Palette.Hex("FFD21F"));
            var dark = Materials.For(Palette.Hex("23262E"));
            var root = new GameObject("BubbleMachine").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(_at + Vector3.up * World.Curb, Quaternion.LookRotation(_wind));
            // A pink box on four wheels, a yellow funnel, and the hoop the bubbles come out of.
            Part(root, PrimitiveType.Cube, new Vector3(0f, 1f, 0f), new Vector3(2f, 1.4f, 2.6f), body);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 1.8f, 0.3f), new Vector3(1.2f, 0.5f, 1.2f), trim);
            foreach (float x in new[] { -1.05f, 1.05f })
                foreach (float z in new[] { -0.9f, 0.9f })
                    Part(root, PrimitiveType.Cylinder, new Vector3(x, 0.35f, z), new Vector3(0.7f, 0.12f, 0.7f), dark).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            _hoop = new GameObject("Hoop").transform;
            _hoop.SetParent(root, false);
            _hoop.localPosition = new Vector3(0f, 2.9f, 0.9f);
            for (int i = 0; i < 12; i++)
            {
                var q = Quaternion.Euler(0f, 0f, i * 30f);
                Part(_hoop, PrimitiveType.Cube, q * (Vector3.up * 0.9f), new Vector3(0.5f, 0.14f, 0.14f), trim).transform.localRotation = q;
            }
            Exists = true;
        }

        static GameObject Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The run is over: no bubbles left hanging over the results.</summary>
        public void Clear()
        {
            for (int i = _bubbles.Count - 1; i >= 0; i--)
                Burst(i, false);
            Streak = 0;
        }

        void Blow()
        {
            int tint = _blown % Tints.Length;
            Transform t;
            if (_spare[tint].Count > 0)
            {
                t = _spare[tint].Pop();
                t.gameObject.SetActive(true);
            }
            else
            {
                // A bubble: a see-through ball with a little bright glint on its shoulder.
                t = new GameObject("Bubble").transform;
                t.SetParent(transform, false);
                Part(t, PrimitiveType.Sphere, Vector3.zero, Vector3.one, Materials.GlowShared(Tints[tint])).GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Part(t, PrimitiveType.Sphere, new Vector3(-0.22f, 0.26f, -0.22f), Vector3.one * 0.24f, Materials.GlowShared(new Color(1f, 1f, 1f, 0.9f))).GetComponent<MeshRenderer>().shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var b = new Bubble
            {
                T = t,
                Pos = _hoop.position,
                Size = Random.Range(MinSize, MaxSize),
                Phase = Random.Range(0f, 6f),
                Height = Random.Range(1.3f, 2.1f),
            };
            b.T.name = "Bubble" + tint;
            _blown++;
            _bubbles.Add(b);
        }

        void Burst(int i, bool loud)
        {
            var b = _bubbles[i];
            if (loud)
            {
                Effects.Sparkle(b.Pos, Palette.White, 10, b.Size, Vector3.up * 1.5f);
                Sound.Play(Sfx.Pop, b.Pos, 0.8f, 0.9f + Mathf.Min(Streak, BestStreak) * 0.12f);
            }
            b.T.gameObject.SetActive(false);
            _spare[b.T.name[b.T.name.Length - 1] - '0'].Push(b.T);
            _bubbles.RemoveAt(i);
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? Flat(where.Value - _at).magnitude : float.MaxValue;
            if (away > RunsWhenWithin)
            {
                // Nobody to see them: none in the air.
                for (int i = _bubbles.Count - 1; i >= 0; i--)
                    Burst(i, false);
                return;
            }
            _hoop.localRotation = Quaternion.Euler(0f, Mathf.Sin(Time.time * 1.1f) * 18f, 0f);
            if ((_next -= dt) <= 0f && _bubbles.Count < MaxBubbles)
            {
                _next = Every;
                Blow();
            }
            if (Streak > 0 && Time.time - _lastPop > StringWithin)
                Streak = 0;
            bool driving = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 3f;
            for (int i = _bubbles.Count - 1; i >= 0; i--)
            {
                var b = _bubbles[i];
                b.Age += dt;
                // Out of the hoop, down to car height, and away on the wind with a wobble.
                var side = Vector3.Cross(Vector3.up, _wind);
                b.Pos += (_wind * Drift + side * (Mathf.Sin(b.Age * 0.9f + b.Phase) * 0.9f)) * dt;
                b.Pos.y = Mathf.Lerp(b.Pos.y, World.Curb + b.Height + Mathf.Sin(b.Age * 1.7f + b.Phase) * 0.25f, dt * 1.5f);
                float grow = Mathf.Clamp01(b.Age / 0.6f), squash = 1f + Mathf.Sin(b.Age * 3.1f + b.Phase) * 0.06f;
                b.T.position = b.Pos;
                b.T.localScale = new Vector3(b.Size * grow * squash, b.Size * grow / squash, b.Size * grow * squash);
                if (b.Age > Lives)
                {
                    Burst(i, away < 60f);
                    continue;
                }
                if (b.Age < 0.6f)
                    continue;           // (still coming out of the hoop)
                if (driving && Bursts(Flat(car.transform.position - b.Pos).magnitude, b.Size))
                {
                    if (car.Speed < PopSpeed)
                    {
                        // (Drifted into a car that is standing there: it bursts, but that is not popping it.)
                        Burst(i, true);
                        continue;
                    }
                    Streak++;
                    Pops++;
                    _lastPop = Time.time;
                    Burst(i, true);
                    Popped?.Invoke(Streak);
                    continue;
                }
                if (police == null)
                    continue;
                foreach (var cop in police)
                    if (cop != null && !cop.Flies && !cop.IsBoat && Bursts(Flat(cop.transform.position - b.Pos).magnitude, b.Size))
                    {
                        Burst(i, true);
                        break;
                    }
            }
        }
    }
}
