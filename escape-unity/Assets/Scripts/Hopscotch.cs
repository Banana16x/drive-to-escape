using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Hopscotch: somebody has chalked a giant hopscotch down a quiet suburban street - eight squares numbered
    /// 1 to 8, some in the middle of the road and some off to one side or the other. Drive over them in order,
    /// 1 first, without missing one, and it pays - more the quicker it is done. Drive past a square without
    /// touching it and the go is over. Nothing here is solid; the traffic drives over it. Which street comes
    /// from the map seed.
    /// </summary>
    public class Hopscotch : MonoBehaviour
    {
        public const int Squares = 8, GoldBonus = 120, SilverBonus = 80, BronzeBonus = 50;
        public const float Gap = 6f, Aside = 3f, SquareSize = 3.2f, Touch = 2.1f, MissedBy = 3.5f, GoldTime = 5f, SilverTime = 8f, TimeLimit = 20f, PaysEvery = 30f, KeepClear = 34f,
            HintRange = 40f;

        /// <summary>Which way each square is off the middle of the road: 0 in the middle, -1 and +1 to the sides.</summary>
        public static readonly int[] Sides = { 0, 0, -1, 1, 0, -1, 1, 0 };

        /// <summary>The seven strokes of a figure (top, top-right, bottom-right, bottom, bottom-left, top-left, middle) that each numeral uses.</summary>
        static readonly int[] Strokes = { 0b0111111, 0b0000110, 0b1011011, 0b1001111, 0b1100110, 0b1101101, 0b1111101, 0b0000111, 0b1111111, 0b1101111 };

        Vector3 _at, _along, _across;
        readonly MeshRenderer[][] _marks = new MeshRenderer[Squares][];
        Material _chalk, _done;
        int _next;              // the square due next (0: not begun)
        float _began, _ready, _lastS = float.MaxValue;
        bool _armed = true;
        bool _hinted;

        public bool Exists { get; private set; }
        /// <summary>The middle of the hopscotch.</summary>
        public Vector3 Position => _at;
        /// <summary>The way it runs, from 1 to 8.</summary>
        public Vector3 Along => _along;
        /// <summary>How many squares of the present go have been driven over.</summary>
        public int Stepped => _next;
        public int Goes { get; private set; }

        /// <summary>The player has driven up to it for the first time this run.</summary>
        public event System.Action Met;
        /// <summary>A go has begun (square 1).</summary>
        public event System.Action Began;
        /// <summary>The go is over: this square (1-8) was missed.</summary>
        public event System.Action<int> Missed;
        /// <summary>All eight in order: how long it took, and what it pays (0: nothing this time).</summary>
        public event System.Action<float, int> Done;

        /// <summary>Where square k (0-7) is: how far along from the middle of the hopscotch, and how far to the side.</summary>
        public static Vector2 SquareAt(int k) => new Vector2(Sides[k] * Aside, (k - (Squares - 1) * 0.5f) * Gap);

        /// <summary>Does numeral n (0-9) use stroke s (0-6)?</summary>
        public static bool Stroke(int n, int s) => (Strokes[Mathf.Clamp(n, 0, 9)] >> s & 1) == 1;

        /// <summary>What a go done in this time is worth.</summary>
        public static int PrizeFor(float seconds) => seconds <= GoldTime ? GoldBonus : seconds <= SilverTime ? SilverBonus : seconds <= TimeLimit ? BronzeBonus : 0;

        /// <summary>
        /// Which street: the middle of a straight suburban street (suburb both sides, no bridge, not by the railway),
        /// far from the start and from everything in avoid; which way the numbers run is from the seed too.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 along)
        {
            var rng = new System.Random(seed ^ 0x40953);
            at = default;
            along = Vector3.right;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    if (eastWest == northSouth || (eastWest ? x : y) % World.Block != World.Block / 2)
                        continue;
                    var t = new Vector2Int(x, y);
                    if (world.TileAt(t) == Tile.Road && !world.IsBridge(t))
                        tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            foreach (var t in tiles)
            {
                var c = World.TileCenter(t);
                c.y = 0f;
                bool eastWest = t.y % World.Block == 0;
                var d = (eastWest ? Vector3.right : Vector3.forward) * (rng.Next(2) == 0 ? -1f : 1f);
                var side = eastWest ? Vector3.forward : Vector3.right;
                if (world.DistrictAt(c + side * 14f) != District.Suburb || world.DistrictAt(c - side * 14f) != District.Suburb || world.NearRail(c, 24f)
                    || Vector3.Distance(c, start) < 100f || World.IsBlocked(c, 6f) || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < KeepClear))
                    continue;
                at = c;
                along = d;
                return true;
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out _at, out _along))
                return;
            _across = Vector3.Cross(Vector3.up, _along);
            _chalk = Materials.For(Palette.Hex("F4F1E6"));
            _done = Materials.Emissive(Palette.Hex("FFD21F"), 1.6f);
            var root = new GameObject("Hopscotch").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(_at, Quaternion.LookRotation(_along));       // local z runs from 1 to 8; local x is across
            for (int k = 0; k < Squares; k++)
            {
                var marks = new List<MeshRenderer>();
                var p = SquareAt(k);
                var sq = new GameObject("Square" + (k + 1)).transform;
                sq.SetParent(root, false);
                sq.localPosition = new Vector3(p.x, 0.03f, p.y);
                // The chalk outline of the square...
                float h = SquareSize * 0.5f;
                foreach (float s in new[] { -1f, 1f })
                {
                    marks.Add(Line(sq, new Vector3(0f, 0f, s * h), new Vector3(SquareSize, 0.02f, 0.16f)));
                    marks.Add(Line(sq, new Vector3(s * h, 0f, 0f), new Vector3(0.16f, 0.02f, SquareSize)));
                }
                // ...and its number, in seven fat strokes, the right way up for a car coming from square 1.
                const float w = 0.8f, t = 0.22f, half = 0.9f;
                var where = new[]
                {
                    (new Vector3(0f, 0f, half), true), (new Vector3(w * 0.5f, 0f, half * 0.5f), false), (new Vector3(w * 0.5f, 0f, -half * 0.5f), false), (new Vector3(0f, 0f, -half), true),
                    (new Vector3(-w * 0.5f, 0f, -half * 0.5f), false), (new Vector3(-w * 0.5f, 0f, half * 0.5f), false), (Vector3.zero, true),
                };
                for (int s = 0; s < 7; s++)
                    if (Stroke(k + 1, s))
                        marks.Add(Line(sq, where[s].Item1, where[s].Item2 ? new Vector3(w + t, 0.02f, t) : new Vector3(t, 0.02f, half + t)));
                _marks[k] = marks.ToArray();
            }
            Exists = true;
        }

        MeshRenderer Line(Transform parent, Vector3 local, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = _chalk;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Every square chalk-white again (a go is over, or the run is).</summary>
        public void Clear()
        {
            _next = 0;
            foreach (var marks in _marks)
                if (marks != null)
                    foreach (var r in marks)
                        r.sharedMaterial = _chalk;
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            if (car == null || car.Flying || car.Hidden || car.IsBoatHull)
            {
                if (_next > 0)
                    Clear();
                _lastS = float.MaxValue;
                return;
            }
            var rel = Flat(car.transform.position - _at);
            float s = Vector3.Dot(rel, _along), x = Vector3.Dot(rel, _across);
            // (Which way it is going along the street: a go starts only from a car coming from the 1 end.)
            bool onward = _lastS < s;
            _lastS = s;
            // (After a miss, a car still sitting on square 1 does not start another go until it has been off it.)
            if (!_armed && new Vector2(x - SquareAt(0).x, s - SquareAt(0).y).sqrMagnitude >= Touch * Touch)
                _armed = true;
            if (Mathf.Abs(s) > HintRange + 20f || Mathf.Abs(x) > 12f)
            {
                if (_next > 0)
                    Clear();
                return;
            }
            if (!_hinted && Mathf.Abs(s) < HintRange)
            {
                _hinted = true;
                Met?.Invoke();
            }
            bool onGround = !car.Hopping && car.Altitude < 1f;
            // Which square is due, and is the car on it?
            if (_next < Squares)
            {
                var p = SquareAt(_next);
                bool on = onGround && new Vector2(x - p.x, s - p.y).sqrMagnitude < Touch * Touch && (_next > 0 || (onward && _armed));
                if (on)
                {
                    if (_next == 0)
                    {
                        _began = Time.time;
                        Began?.Invoke();
                    }
                    foreach (var r in _marks[_next])
                        r.sharedMaterial = _done;
                    Sound.Play(Sfx.Note, _at + _along * p.y, 0.8f, Mathf.Pow(2f, _next * 2 / 12f));
                    _next++;
                    if (_next == Squares)
                    {
                        // Home: all eight, in order.
                        float took = Time.time - _began;
                        int prize = Time.time >= _ready ? PrizeFor(took) : 0;
                        if (prize > 0)
                            _ready = Time.time + PaysEvery;
                        Goes++;
                        Effects.Sparkle(car.transform.position + Vector3.up * 1.5f, Palette.Hex("FFD21F"), 18, 4f, Vector3.up * 3f);
                        Done?.Invoke(took, prize);
                    }
                }
                else if (_next > 0 && (s > p.y + MissedBy || Time.time - _began > TimeLimit || s < SquareAt(0).y - 8f))
                {
                    // Gone by it (or taken all day, or turned back): the go is over.
                    int missed = _next + 1;
                    Clear();
                    _armed = false;
                    Sound.Play(Sfx.Thud, car.transform.position, 0.5f, 0.7f);
                    Missed?.Invoke(missed);
                }
            }
            else if (s > SquareAt(Squares - 1).y + 14f || s < SquareAt(0).y - 6f)
                Clear();        // (well past the end: chalk-white again for the next go)
        }
    }
}
