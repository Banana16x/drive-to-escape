using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The musical crossing: eight broad coloured stripes across a straight street, like the keys of a toy
    /// piano. Each plays a note as the car goes over it and lights up. Cross all eight in a row at a steady
    /// sixty or so and the notes come out as a tune - and that pays; too fast and it is a blur, too slow and
    /// it is a dirge. It plays the same either way along the street. Nothing here is solid. Which streets
    /// have one comes from the map seed.
    /// </summary>
    public class MusicalCrossing : MonoBehaviour
    {
        public const int Count = 2, Keys = 8, TuneBonus = 60;
        public const float MinApart = 200f, Gap = 3f, KeyLong = 1.6f, HalfRoad = 7.6f, TuneMin = 8.5f, TuneMax = 13.5f, PaysEvery = 30f, MaxBetween = 3f, HintRange = 42f,
            KeepClear = 30f, GlowFor = 0.45f, Racing = 1.6f;

        /// <summary>The tune, in semitones above the first note: up the chord and down again - the same from either end.</summary>
        public static readonly int[] Tune = { 0, 4, 7, 12, 12, 7, 4, 0 };

        static readonly Color[] KeyColours =
        {
            Palette.Hex("E8323C"), Palette.Hex("FF8A1E"), Palette.Hex("FFD21F"), Palette.Hex("2FBF71"), Palette.Hex("2FBF71"), Palette.Hex("FFD21F"), Palette.Hex("FF8A1E"), Palette.Hex("E8323C"),
        };

        public enum Verdict { InTune, TooFast, TooSlow }

        class Crossing
        {
            public Vector3 At, Along;
            public readonly MeshRenderer[] Keys = new MeshRenderer[MusicalCrossing.Keys];
            public readonly float[] Lit = new float[MusicalCrossing.Keys];
            public float LastS = float.NaN, LastNote, Ready, NagReady, Fastest, Slowest, Front = 1f;       // Front: which way the car's nose points along the street
            public int Next = -1, Step, Played;       // Next: the key due next in the row being played (-1: none begun)
            public bool Hinted;
        }

        readonly List<Crossing> _all = new();
        Material[] _dull, _bright;

        public int Total => _all.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var c in _all) yield return c.At; } }
        public Vector3 Position(int i) => _all[i].At;
        public Vector3 Along(int i) => _all[i].Along;
        public int Notes { get; private set; }

        /// <summary>The player has driven up to one for the first time this run.</summary>
        public event System.Action Met;
        /// <summary>All eight keys have been crossed in a row: how it sounded, and whether this one pays.</summary>
        public event System.Action<Verdict, bool> Played;

        /// <summary>How far along the street key k is from the middle of the crossing.</summary>
        public static float KeyAt(int k) => (k - (Keys - 1) * 0.5f) * Gap;

        /// <summary>The pitch key k plays at (as a multiple of the note sound's own).</summary>
        public static float PitchOf(int k) => Mathf.Pow(2f, Tune[Mathf.Clamp(k, 0, Keys - 1)] / 12f);

        /// <summary>How a row of eight sounded, from the fastest and slowest the car went over a key.</summary>
        public static Verdict Judge(float slowest, float fastest) => fastest > TuneMax ? Verdict.TooFast : slowest < TuneMin ? Verdict.TooSlow : Verdict.InTune;

        /// <summary>Which key (if any) lies between two places along the street - the one the car has just gone over.</summary>
        public static int KeyBetween(float before, float now)
        {
            for (int k = 0; k < Keys; k++)
                if ((before < KeyAt(k)) != (now < KeyAt(k)))
                    return k;
            return -1;
        }

        /// <summary>
        /// Which streets: across the middle of a straight suburban street (suburb both sides, not a bridge, not by the
        /// railway), far from the start, from each other and from everything in avoid. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x9A40);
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
            var spots = new List<(Vector3, Vector3)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Count)
                    break;
                var at = World.TileCenter(t);
                at.y = 0f;
                bool eastWest = t.y % World.Block == 0;
                var along = eastWest ? Vector3.right : Vector3.forward;
                var side = eastWest ? Vector3.forward : Vector3.right;
                if (world.DistrictAt(at + side * 14f) != District.Suburb || world.DistrictAt(at - side * 14f) != District.Suburb || world.NearRail(at, 20f)
                    || Vector3.Distance(at, start) < 100f || World.IsBlocked(at, 6f)
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), at) < KeepClear) || spots.Exists(s => Vector3.Distance(s.Item1, at) < MinApart))
                    continue;
                spots.Add((at, along));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            _dull = new Material[KeyColours.Length];
            _bright = new Material[KeyColours.Length];
            for (int k = 0; k < KeyColours.Length; k++)
            {
                _dull[k] = Materials.For(Color.Lerp(KeyColours[k], Palette.White, 0.25f));
                _bright[k] = Materials.Emissive(KeyColours[k], 2.2f);
            }
            foreach (var (at, along) in Place(world, seed, start, avoid))
            {
                var c = new Crossing { At = at, Along = along };
                var root = new GameObject("MusicalCrossing").transform;
                root.SetParent(transform, false);
                root.SetPositionAndRotation(at, Quaternion.LookRotation(along));         // local z runs along the street
                for (int k = 0; k < Keys; k++)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(go.GetComponent<Collider>());
                    go.transform.SetParent(root, false);
                    go.transform.localPosition = new Vector3(0f, 0.03f, KeyAt(k));
                    go.transform.localScale = new Vector3(HalfRoad * 2f, 0.04f, KeyLong);
                    var r = go.GetComponent<MeshRenderer>();
                    r.sharedMaterial = _dull[k];
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    c.Keys[k] = r;
                }
                _all.Add(c);
            }
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The run is over: no key left glowing over the results.</summary>
        public void Dull()
        {
            foreach (var c in _all)
                for (int k = 0; k < Keys; k++)
                {
                    c.Lit[k] = 0f;
                    c.Keys[k].sharedMaterial = _dull[k];
                }
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            foreach (var c in _all)
            {
                // Keys that were played, going dull again.
                for (int k = 0; k < Keys; k++)
                    if (c.Lit[k] > 0f && (c.Lit[k] -= dt) <= 0f)
                        c.Keys[k].sharedMaterial = _dull[k];
                if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.Hopping || car.Altitude > 1f)
                {
                    c.LastS = float.NaN;
                    c.Next = -1;
                    continue;
                }
                var rel = Flat(car.transform.position - c.At);
                float s = Vector3.Dot(rel, c.Along), across = Vector3.Dot(rel, Vector3.Cross(Vector3.up, c.Along));
                if (Mathf.Abs(across) > HalfRoad || Mathf.Abs(s) > HintRange)
                {
                    c.LastS = float.NaN;
                    c.Next = -1;
                    continue;
                }
                if (!c.Hinted)
                {
                    c.Hinted = true;
                    Met?.Invoke();
                }
                // (The front of the car is what plays the key.)
                // (Which end that is changes only when it is really going the other way - not with every wobble at a standstill,
                // which would play keys a short car had never touched.)
                float going = Vector3.Dot(Flat(car.Velocity), c.Along);
                if (Mathf.Abs(going) > 1f && Mathf.Sign(going) != c.Front)
                {
                    c.Front = Mathf.Sign(going);
                    c.LastS = float.NaN;
                }
                s += c.Front * car.Size.extents.z * 0.8f;
                float before = c.LastS;
                c.LastS = s;
                if (float.IsNaN(before) || Mathf.Abs(s - before) > Gap)
                    continue;           // (just arrived, or put down here: nothing crossed)
                int key = KeyBetween(before, s);
                if (key < 0)
                    continue;
                // A note, and the key lights up.
                Notes++;
                Sound.Play(Sfx.Note, c.At + c.Along * KeyAt(key), 0.9f, PitchOf(key));
                c.Keys[key].sharedMaterial = _bright[key];
                c.Lit[key] = GlowFor;
                // The row: begun at either end key, each next key in turn, none too long after the last.
                int step = s > before ? 1 : -1;
                bool carriesOn = c.Next == key && c.Step == step && Time.time - c.LastNote <= MaxBetween;
                if (!carriesOn)
                {
                    if (key != (step > 0 ? 0 : Keys - 1))
                    {
                        c.Next = -1;
                        continue;
                    }
                    c.Step = step;
                    c.Played = 0;
                    c.Fastest = 0f;
                    c.Slowest = float.MaxValue;
                }
                c.Played++;
                c.Fastest = Mathf.Max(c.Fastest, car.Speed);
                c.Slowest = Mathf.Min(c.Slowest, car.Speed);
                c.LastNote = Time.time;
                c.Next = key + step;
                if (c.Played < Keys)
                    continue;
                c.Next = -1;
                var verdict = Judge(c.Slowest, c.Fastest);
                if (verdict != Verdict.InTune)
                {
                    // Not a tune - and said so only now and then, and not at all to a car simply tearing down the street.
                    if (c.Fastest > TuneMax * Racing || Time.time < c.NagReady)
                        continue;
                    c.NagReady = Time.time + PaysEvery;
                }
                bool pays = verdict == Verdict.InTune && Time.time >= c.Ready;
                if (pays)
                    c.Ready = Time.time + PaysEvery;
                if (verdict == Verdict.InTune)
                    Effects.Sparkle(car.transform.position + Vector3.up * 1.5f, Palette.Hex("FFD21F"), 16, 4f, Vector3.up * 3f);
                Played?.Invoke(verdict, pays);
            }
        }
    }
}
