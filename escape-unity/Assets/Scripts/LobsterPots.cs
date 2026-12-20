using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Lobster pots: a zig-zag string of six marker buoys out in the bay, each with a little flag. Touch one
    /// with a boat and the clock starts: haul all six - run the boat up to each buoy and its pot comes up
    /// beside it - before the time runs out, for a full catch. Each pot is worth a little by itself. Then the
    /// string is left alone for a while. Nothing here is solid. Where the string lies comes from the map seed.
    /// </summary>
    public class LobsterPots : MonoBehaviour
    {
        public const int Buoys = 6, PotBonus = 10, CatchBonus = 80;
        public const float Gap = 16f, Aside = 7f, Reach = 3.2f, HaulSpeed = 2f, TimeLimit = 16f, Rests = 40f, FromOthers = 70f, PotShows = 1.2f;

        class Buoy
        {
            public Vector3 At;
            public Transform Float, Flag, Pot;
            public bool Hauled;
            public float Since = 99f;       // seconds since it was hauled
        }

        Vector3 _centre, _along;
        readonly List<Buoy> _buoys = new();
        float _clock = -1f, _restUntil = -99f;       // _clock: seconds left (< 0: no haul going on)
        int _hauled;

        public bool Exists { get; private set; }
        public Vector3 Centre => _centre;
        public Vector3 Along => _along;
        public Vector3 Buoy_(int i) => _buoys[i].At;
        public bool IsHauled(int i) => _buoys[i].Hauled;
        /// <summary>A haul is on (the clock is running).</summary>
        public bool Hauling => _clock >= 0f;
        public float TimeLeft => Mathf.Max(0f, _clock);
        public int Hauled => _hauled;
        public bool Resting => Time.time < _restUntil;

        /// <summary>The first buoy has been touched: the clock starts.</summary>
        public event System.Action Began;
        /// <summary>A pot is up (how many that makes).</summary>
        public event System.Action<int> Pot;
        /// <summary>The haul is over: how many pots, and whether it was all of them in time.</summary>
        public event System.Action<int, bool> Over;

        /// <summary>Where buoy i is: along the string, to one side and the other by turns.</summary>
        public static Vector3 BuoyAt(Vector3 centre, Vector3 along, int i) =>
            centre + along * ((i - (Buoys - 1) * 0.5f) * Gap) + Vector3.Cross(Vector3.up, along) * ((i % 2 == 0 ? -1f : 1f) * Aside);

        /// <summary>How far a boat must go to take them in order, end to end.</summary>
        public static float Course
        {
            get
            {
                float d = 0f;
                for (int i = 1; i < Buoys; i++)
                    d += Vector3.Distance(BuoyAt(Vector3.zero, Vector3.right, i), BuoyAt(Vector3.zero, Vector3.right, i - 1));
                return d;
            }
        }

        /// <summary>
        /// Where the string lies: east-west through the middle of a block of open sea, open water round every buoy,
        /// far from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 centre, out Vector3 along)
        {
            var rng = new System.Random(seed ^ 0x10B57);
            centre = default;
            along = Vector3.right;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var spots = new List<Vector3>();
            for (int by = 0; by < World.SeaRows; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    bool open = !keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < FromOthers);
                    for (int i = 0; i < Buoys && open; i++)
                    {
                        var p = BuoyAt(c, Vector3.right, i);
                        open = world.IsBoatWater(p, 8f) && !world.UnderBridge(p) && !keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), p) < FromOthers * 0.6f);
                    }
                    if (open)
                        spots.Add(c);
                }
            if (spots.Count == 0)
                return false;
            centre = spots[rng.Next(spots.Count)];
            return true;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _centre, out _along))
                return;
            var orange = Materials.For(Palette.Hex("FF7A1E"));
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var red = Materials.For(Palette.Hex("E8323C"));
            var dark = Materials.For(Palette.Hex("23262E"));
            var wood = Materials.For(Palette.Hex("8A5A2E"));
            for (int i = 0; i < Buoys; i++)
            {
                var b = new Buoy { At = BuoyAt(_centre, _along, i) };
                // The float: an orange ball with a white band, a pole and a red flag (drawn big).
                b.Float = new GameObject("PotBuoy").transform;
                b.Float.SetParent(transform, false);
                Part(b.Float, PrimitiveType.Sphere, Vector3.zero, new Vector3(1.6f, 1.4f, 1.6f), orange);
                Part(b.Float, PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.66f, 0.12f, 1.66f), white);
                Part(b.Float, PrimitiveType.Cylinder, new Vector3(0f, 1.3f, 0f), new Vector3(0.12f, 1.2f, 0.12f), dark);
                b.Flag = Part(b.Float, PrimitiveType.Cube, new Vector3(0.45f, 2.2f, 0f), new Vector3(0.9f, 0.6f, 0.06f), red);
                // Its pot: a wooden cage that comes up beside it when it is hauled.
                b.Pot = new GameObject("LobsterPot").transform;
                b.Pot.SetParent(transform, false);
                Part(b.Pot, PrimitiveType.Cube, Vector3.zero, new Vector3(1.5f, 0.9f, 1.1f), wood);
                foreach (float x in new[] { -0.5f, 0f, 0.5f })
                    Part(b.Pot, PrimitiveType.Cube, new Vector3(x, 0f, 0f), new Vector3(0.1f, 0.94f, 1.14f), dark);
                Part(b.Pot, PrimitiveType.Sphere, new Vector3(0f, 0.55f, 0f), new Vector3(0.7f, 0.3f, 0.4f), red);       // a lobster on top
                b.Pot.gameObject.SetActive(false);
                _buoys.Add(b);
            }
            Exists = true;
            Show(0f);
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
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

        void Show(float dt)
        {
            for (int i = 0; i < _buoys.Count; i++)
            {
                var b = _buoys[i];
                b.Since += dt;
                float bob = Mathf.Sin(Time.time * 1.6f + i * 1.3f) * 0.15f;
                // Hauled: riding low, its flag dipped. Waiting: bobbing, flag up.
                b.Float.SetPositionAndRotation(b.At + Vector3.up * (World.SeaLevel + (b.Hauled ? -0.35f : 0.25f) + bob),
                    Quaternion.Euler(Mathf.Sin(Time.time * 1.1f + i) * 6f, i * 50f, b.Hauled ? 35f : Mathf.Sin(Time.time * 0.9f + i) * 6f));
                bool pot = b.Hauled && b.Since < PotShows;
                if (b.Pot.gameObject.activeSelf != pot)
                    b.Pot.gameObject.SetActive(pot);
                if (pot)
                    b.Pot.position = b.At + Vector3.Cross(Vector3.up, _along) * 1.8f + Vector3.up * (World.SeaLevel + Mathf.Sin(Mathf.Clamp01(b.Since / PotShows) * Mathf.PI) * 2.2f);
            }
        }

        void End(bool full)
        {
            int got = _hauled;
            _clock = -1f;
            _restUntil = Time.time + Rests;
            Over?.Invoke(got, full);
        }

        /// <summary>Every buoy back as it was (the rest is over, or the run is).</summary>
        public void Reset_()
        {
            _clock = -1f;
            _hauled = 0;
            foreach (var b in _buoys)
            {
                b.Hauled = false;
                b.Since = 99f;
            }
        }

        /// <summary>The run is over: no pot left hanging in the air over the results.</summary>
        public void Clear()
        {
            Reset_();
            if (Exists)
                Show(0f);
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? Flat(where.Value - _centre).magnitude : float.MaxValue;
            if (away < 260f)
                Show(dt);
            // Rested: the pots are down again.
            if (!Hauling && _hauled > 0 && !Resting)
                Reset_();
            if (Hauling)
            {
                _clock -= dt;
                if (_clock <= 0f)
                {
                    End(false);
                    return;
                }
            }
            if (Resting || car == null || !car.IsBoatHull || car.Flying || car.Hidden || car.Hopping || car.Speed < HaulSpeed)
                return;
            foreach (var b in _buoys)
            {
                if (b.Hauled || Flat(b.At - car.transform.position).sqrMagnitude > Reach * Reach)
                    continue;
                if (!Hauling)
                {
                    _clock = TimeLimit;
                    Began?.Invoke();
                }
                b.Hauled = true;
                b.Since = 0f;
                _hauled++;
                Sound.Play(Sfx.Splash, b.At, 0.8f, 1.3f);
                Effects.Splash(b.At, 1.6f);
                Pot?.Invoke(_hauled);
                if (_hauled >= Buoys)
                    End(true);
                break;
            }
        }
    }
}
