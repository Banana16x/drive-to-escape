using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Whack-a-mole: a ring of six mole-holes in the grass of a park. Drive in among them and the game is on:
    /// ten moles, one after another, each popping up out of one of the holes for a moment before it ducks
    /// again. Run over a mole while it is up and that is a whack; whack the next one too and it is worth more.
    /// After the tenth the moles go to ground for a while. Nothing here is solid and no mole is harmed (they
    /// duck). Which park comes from the map seed; which hole comes next is chance.
    /// </summary>
    public class WhackAMole : MonoBehaviour
    {
        public const int Holes = 6, Moles = 10, PerStreak = 5, BestStreak = 4, PerfectBonus = 50;
        public const float Ring = 5.5f, HoleSize = 2.2f, StartsWithin = 9f, UpFor = 1.9f, Gap = 1.3f, Reach = 1.7f, WhackSpeed = 3f, Rests = 45f, GivesUpBeyond = 30f, KeepClear = 16f;

        Vector3 _at;
        readonly Transform[] _moles = new Transform[Holes];
        int _up = -1, _shown, _hits, _streak, _last = -1;
        float _t, _restUntil = -99f;
        bool _playing, _whacked;

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>A game is on.</summary>
        public bool Playing => _playing;
        /// <summary>Which hole has a mole up out of it (-1: none just now).</summary>
        public int Up => _playing && !_whacked ? _up : -1;
        public int Shown => _shown;
        public int Hits => _hits;
        public bool Resting => Time.time < _restUntil;
        public Vector3 Hole(int i) => HoleAt(_at, i);

        /// <summary>The player has driven in among the holes: a game begins.</summary>
        public event System.Action Started;
        /// <summary>A mole has been whacked: how many in a row that makes.</summary>
        public event System.Action<int> Whacked;
        /// <summary>The game is over: how many of the moles were whacked.</summary>
        public event System.Action<int> Finished;

        /// <summary>Where hole i is: evenly round the ring.</summary>
        public static Vector3 HoleAt(Vector3 at, int i) => at + Quaternion.Euler(0f, i * (360f / Holes), 0f) * (Vector3.forward * Ring);

        /// <summary>What the nth whack in a row pays.</summary>
        public static int PrizeFor(int nth) => PerStreak * Mathf.Clamp(nth, 1, BestStreak);

        /// <summary>How far up out of its hole a mole is (0-1), this long after it began to come up.</summary>
        public static float UpAt(float since) => since < 0f || since > UpFor ? 0f : Mathf.Clamp01(Mathf.Min(since / 0.18f, (UpFor - since) / 0.18f));

        /// <summary>
        /// Where the ring is: in a park - towards a corner or the middle of a side - on clear grass, away from the
        /// railway and from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at)
        {
            var rng = new System.Random(seed ^ 0x3013E);
            at = default;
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
                new Vector3(-13f, 0f, -13f), new Vector3(13f, 0f, -13f), new Vector3(-13f, 0f, 13f), new Vector3(13f, 0f, 13f),
                new Vector3(-14f, 0f, 0f), new Vector3(14f, 0f, 0f), new Vector3(0f, 0f, -14f), new Vector3(0f, 0f, 14f),
            };
            foreach (var park in parks)
            {
                int first = rng.Next(offsets.Length);
                for (int k = 0; k < offsets.Length; k++)
                {
                    var c = park + offsets[(first + k) % offsets.Length];
                    if (world.NearRail(c, 14f) || World.IsBlocked(c, Ring + HoleSize) || world.IsWater(c, 3f) || world.DistrictAt(c) != District.Park || world.TileAt(World.TileOf(c)) != Tile.Lot
                        || keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), c) < KeepClear))
                        continue;
                    at = c;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at))
                return;
            world.ClearScenery(_at, Ring + HoleSize + 1f);
            var earth = Materials.For(Palette.Hex("6B4A2B"));
            var dark = Materials.For(Palette.Hex("1D1610"));
            var fur = Materials.For(Palette.Hex("7A5A3C"));
            var nose = Materials.For(Palette.Hex("FF8FB0"));
            var white = Materials.For(Palette.Hex("F7F3E8"));
            for (int i = 0; i < Holes; i++)
            {
                var hole = new GameObject("MoleHole").transform;
                hole.SetParent(transform, false);
                hole.position = HoleAt(_at, i) + Vector3.up * World.Curb;
                // A mound of earth with a dark hole in the top of it.
                Part(hole, PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0f), new Vector3(HoleSize + 0.9f, 0.06f, HoleSize + 0.9f), earth);
                Part(hole, PrimitiveType.Cylinder, new Vector3(0f, 0.13f, 0f), new Vector3(HoleSize, 0.02f, HoleSize), dark);
                // The mole (drawn big): a fat brown body, a pink nose, two little eyes, two white teeth. Facing the middle.
                var m = new GameObject("Mole").transform;
                m.SetParent(hole, false);
                m.localRotation = Quaternion.LookRotation(-(HoleAt(Vector3.zero, i)).normalized);
                Part(m, PrimitiveType.Sphere, new Vector3(0f, 0.8f, 0f), new Vector3(1.5f, 1.9f, 1.5f), fur);
                Part(m, PrimitiveType.Sphere, new Vector3(0f, 1.1f, 0.72f), new Vector3(0.36f, 0.3f, 0.3f), nose);
                foreach (float x in new[] { -0.3f, 0.3f })
                {
                    Part(m, PrimitiveType.Sphere, new Vector3(x, 1.38f, 0.6f), Vector3.one * 0.16f, dark);
                    Part(m, PrimitiveType.Cube, new Vector3(x * 0.3f, 0.82f, 0.7f), new Vector3(0.14f, 0.24f, 0.08f), white);
                }
                m.gameObject.SetActive(false);
                _moles[i] = m;
            }
            Exists = true;
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The game is over (or the run is): every mole down its hole.</summary>
        public void Clear()
        {
            foreach (var m in _moles)
                if (m != null)
                    m.gameObject.SetActive(false);
            _playing = false;
            _up = -1;
        }

        void End()
        {
            int hits = _hits;
            Clear();
            _restUntil = Time.time + Rests;
            Finished?.Invoke(hits);
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            bool driving = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 1.5f;
            // (How far off the car is, whether or not it is in the air just now: a hop is not going away.)
            float away = car != null ? Flat(car.transform.position - _at).magnitude : float.MaxValue;
            bool gone = car == null || car.Flying || car.IsBoatHull || away > GivesUpBeyond;
            if (!_playing)
            {
                // In among the holes, and the moles rested: a game.
                if (!driving || away > StartsWithin || Resting)
                    return;
                _playing = true;
                _shown = _hits = _streak = 0;
                _up = -1;
                _t = Gap * 0.5f;
                Started?.Invoke();
                return;
            }
            // Gone right away (or out of the car): the moles give up.
            if (gone)
            {
                End();
                return;
            }
            _t += dt;
            if (_up < 0)
            {
                // Between moles: then one comes up out of a hole that is not the last one, and not the one the car is on.
                if (_t < Gap)
                    return;
                if (_shown >= Moles)
                {
                    End();
                    return;
                }
                int pick = Random.Range(0, Holes);
                for (int tries = 0; tries < Holes && (pick == _last || Flat(HoleAt(_at, pick) - car.transform.position).sqrMagnitude < Reach * Reach); tries++)
                    pick = (pick + 1) % Holes;
                _up = _last = pick;
                _shown++;
                _whacked = false;
                _t = 0f;
                _moles[_up].gameObject.SetActive(true);
                Sound.Play(Sfx.Pop, HoleAt(_at, _up), 0.6f, 1.5f);
            }
            // Up, looking about; whacked, or ducking again in its own time.
            var mole = _moles[_up];
            float up = _whacked ? Mathf.Clamp01(1f - _t / 0.12f) : UpAt(_t);
            mole.localPosition = new Vector3(0f, -1.9f * (1f - up), 0f);
            mole.localScale = _whacked ? new Vector3(1.25f, 0.6f, 1.25f) : Vector3.one;
            if (!_whacked && driving && car.Speed >= WhackSpeed && up > 0.5f && Flat(HoleAt(_at, _up) - car.transform.position).sqrMagnitude < Reach * Reach)
            {
                _whacked = true;
                _t = 0f;
                _hits++;
                _streak++;
                Sound.Play(Sfx.Thud, HoleAt(_at, _up), 0.9f, 1.4f + Mathf.Min(_streak, BestStreak) * 0.1f);
                Effects.Sparkle(HoleAt(_at, _up) + Vector3.up * 1.5f, Palette.Hex("FFD21F"), 8, 2f, Vector3.up * 2f);
                Whacked?.Invoke(_streak);
                return;
            }
            if (_whacked ? _t < 0.25f : _t < UpFor)
                return;
            // Down again - un-whacked, and the row is broken.
            if (!_whacked)
                _streak = 0;
            mole.gameObject.SetActive(false);
            _up = -1;
            _t = 0f;
        }
    }
}
