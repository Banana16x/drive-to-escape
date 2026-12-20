using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The stepping stones: seven flat rocks awash in the bay, in a line that bends out and back. The one at the end glows.
    /// Skim a boat over it and it rises out of the water and chimes, and the next one lights: take all
    /// seven in order, one note higher each time, before the time runs out, for a prize. Skip one and they
    /// all sink back to start again. After a full run the order turns round, so the way back is a run too.
    /// Nothing here is solid. Where the curve lies comes from the map seed.
    /// </summary>
    public class SteppingStones : MonoBehaviour
    {
        public const int Stones = 7, AllBonus = 90;
        public const float Gap = 13f, Turn = 14f, Reach = 4f, TimeLimit = 8f, Rests = 30f, Lockout = 1.5f, StoneRadius = 2.2f, Rise = 0.9f, FromOthers = 40f;

        static readonly int[] Scale = { 0, 2, 4, 5, 7, 9, 11 };

        class Stone
        {
            public Vector3 At;
            public Transform Rock;
            public MeshRenderer Ring;
            public float Up;        // 0 awash, 1 right out of the water
        }

        readonly Stone[] _stones = new Stone[Stones];
        Material _ringOff, _ringNext, _ringDone;
        int _next;
        bool _reversed;
        float _clock = -1f, _restUntil = -99f, _lockUntil = -99f, _sinkAt = -1f;

        public bool Exists { get; private set; }
        /// <summary>Where stone i is, in the order they are to be taken just now.</summary>
        public Vector3 StoneSpot(int i) => _stones[Index(i)].At;
        /// <summary>How many have been taken in this run.</summary>
        public int Taken => _next;
        public bool Running => _clock >= 0f;
        public float TimeLeft => Mathf.Max(0f, _clock);
        public bool Resting => Time.time < _restUntil;
        public bool Reversed => _reversed;
        public Vector3 Middle => _stones[Stones / 2].At;

        /// <summary>A stone has been taken in its turn (how many that makes).</summary>
        public event System.Action<int> Stepped;
        /// <summary>One was skipped: they all sink back.</summary>
        public event System.Action OutOfOrder;
        /// <summary>The time ran out.</summary>
        public event System.Action TooSlow;
        /// <summary>All seven, in order, in time.</summary>
        public event System.Action Done;

        int Index(int order) => _reversed ? Stones - 1 - order : order;

        /// <summary>Where the stones lie: from a start, each a Gap on from the last, the line bending out (to the left or the right) and back again.</summary>
        public static Vector3[] Layout(Vector3 start, float heading, bool left)
        {
            var spots = new Vector3[Stones];
            var p = start;
            for (int i = 0; i < Stones; i++)
            {
                spots[i] = p;
                // (An arc: out to one side and round again to the line it started on - a bulge to steer round, not a straight dash.)
                p += Quaternion.Euler(0f, heading + (left ? -Turn : Turn) * ((Stones - 2) * 0.5f - i), 0f) * Vector3.forward * Gap;
            }
            return spots;
        }

        /// <summary>The pitch of the note stone n (0 first) plays: up a major scale.</summary>
        public static float NoteOf(int n) => Mathf.Pow(2f, Scale[Mathf.Clamp(n, 0, Scale.Length - 1)] / 12f);

        /// <summary>What touching the stone that is nth in the order means when `next` are taken already: +1 it is the next one, 0 one taken already, -1 one skipped ahead to.</summary>
        public static int Judge(int nth, int next) => nth == next ? 1 : nth < next ? 0 : -1;

        /// <summary>
        /// Where: a curve of seven stones on open sea, none under a bridge, clear of everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 start, out float heading, out bool left)
        {
            var rng = new System.Random(seed ^ 0x570E5);
            start = default;
            heading = 0f;
            left = false;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var found = new List<(Vector3 start, float heading, bool left)>();
            for (int by = 0; by < World.SeaRows; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    // (East or west along the bay, curving one way or the other.)
                    foreach (float h in new[] { 90f, 270f })
                        foreach (bool l in new[] { false, true })
                        {
                            bool open = true;
                            foreach (var p in Layout(c, h, l))
                                open &= world.IsBoatWater(p, 7f) && !world.UnderBridge(p) && !keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), p) < FromOthers);
                            if (open)
                                found.Add((c, h, l));
                        }
                }
            if (found.Count == 0)
                return false;
            var pick = found[rng.Next(found.Count)];
            start = pick.start;
            heading = pick.heading;
            left = pick.left;
            return true;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out var start, out float heading, out bool left))
                return;
            var spots = Layout(start, heading, left);
            var rock = Materials.For(Palette.Hex("5A5F6A"));
            var top = Materials.For(Palette.Hex("8A8F9A"));
            _ringOff = Materials.For(Palette.Hex("3A3F4A"));
            _ringNext = Materials.Emissive(Palette.Hex("2FD8E8"), 2.2f);
            _ringDone = Materials.Emissive(Palette.Hex("FFD21F"), 1.6f);
            for (int i = 0; i < Stones; i++)
            {
                var s = new Stone { At = spots[i] };
                s.Rock = new GameObject("SteppingStone").transform;
                s.Rock.SetParent(transform, false);
                Part(s.Rock, new Vector3(0f, -0.3f, 0f), new Vector3(StoneRadius * 2f, 0.3f, StoneRadius * 2f), rock);
                Part(s.Rock, new Vector3(0f, 0.02f, 0f), new Vector3(StoneRadius * 1.7f, 0.03f, StoneRadius * 1.7f), top);
                s.Ring = Part(s.Rock, new Vector3(0f, 0.06f, 0f), new Vector3(StoneRadius * 1.1f, 0.02f, StoneRadius * 1.1f), _ringOff);
                Part(s.Rock, new Vector3(0f, 0.08f, 0f), new Vector3(StoneRadius * 0.75f, 0.02f, StoneRadius * 0.75f), top);
                _stones[i] = s;
            }
            Exists = true;
            Show(0f);
        }

        static MeshRenderer Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Every stone where it is: awash, or up out of the water; the next one to take lit, the ones taken gold.</summary>
        void Show(float dt)
        {
            for (int order = 0; order < Stones; order++)
            {
                var s = _stones[Index(order)];
                bool taken = order < _next;
                s.Up = Mathf.MoveTowards(s.Up, taken ? 1f : 0f, dt * (taken ? 5f : 1.5f));
                s.Rock.position = s.At + Vector3.up * (World.SeaLevel + 0.05f + s.Up * Rise + Mathf.Sin(Time.time * 1.3f + order) * 0.03f);
                var ring = taken ? _ringDone : order == _next && !Resting ? _ringNext : _ringOff;
                if (s.Ring.sharedMaterial != ring)
                    s.Ring.sharedMaterial = ring;
            }
        }

        void Reset_(bool turnRound)
        {
            _next = 0;
            _clock = -1f;
            _sinkAt = -1f;
            if (turnRound)
                _reversed = !_reversed;
        }

        /// <summary>The run is over: every stone awash, the order as it was.</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            Reset_(false);
            foreach (var s in _stones)
                s.Up = 0f;
            Show(0f);
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            if (where.HasValue && Flat(where.Value - Middle).sqrMagnitude < 260f * 260f)
                Show(dt);
            // A full run stands proud for a moment, then sinks back - and the order turns round.
            if (_sinkAt >= 0f && Time.time >= _sinkAt)
                Reset_(true);
            if (Running)
            {
                _clock -= dt;
                if (_clock <= 0f)
                {
                    Reset_(false);
                    _lockUntil = Time.time + Lockout;
                    TooSlow?.Invoke();
                }
            }
            if (_sinkAt >= 0f || Resting || Time.time < _lockUntil || car == null || !car.IsBoatHull || car.Flying || car.Hidden || car.Hopping)
                return;
            for (int order = 0; order < Stones; order++)
            {
                var s = _stones[Index(order)];
                if (Flat(s.At - car.transform.position).sqrMagnitude > Reach * Reach)
                    continue;
                int verdict = Judge(order, _next);
                if (verdict == 0)
                    continue;
                if (verdict < 0)
                {
                    // Skipped one: back they all go. (Nothing is said for blundering over the far stones with no run on.)
                    bool running = Running;
                    Reset_(false);
                    _lockUntil = Time.time + Lockout;
                    if (running)
                    {
                        Sound.Play(Sfx.Thud, s.At, 0.7f, 0.7f);
                        OutOfOrder?.Invoke();
                    }
                    break;
                }
                if (_next == 0)
                    _clock = TimeLimit;
                _next++;
                Sound.Play(Sfx.Note, s.At, 1f, NoteOf(order));
                Effects.Splash(s.At, 1.4f);
                Stepped?.Invoke(_next);
                if (_next >= Stones)
                {
                    _clock = -1f;
                    _restUntil = Time.time + Rests;
                    _sinkAt = Time.time + 3f;
                    Sound.Play(Sfx.Jingle, s.At, 1f, 1f);
                    Done?.Invoke();
                }
                break;
            }
        }
    }
}
