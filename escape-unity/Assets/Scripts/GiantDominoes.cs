using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Giant dominoes in a park: twelve man-high dominoes stood in a curving row. Knock the one at either
    /// end and they go down one after another along the row, each paying a little more than the last,
    /// with a prize if the whole row falls. Hit one in the middle and the run goes both ways from there.
    /// They stand back up a couple of minutes later, when nobody is looking. Nothing here is a physics
    /// body: a domino falls because the one before it reached it. Seeded.
    /// </summary>
    public class GiantDominoes : MonoBehaviour
    {
        public const int Count = 12, PerDomino = 10, AllDownBonus = 150;
        public const float Spacing = 2.3f, Height = 3.4f, FallTime = 0.34f, ResetAfter = 120f, MinSpeed = 4f;
        /// <summary>How far a domino has tipped when its top meets the next one (the gap is Spacing less its thickness).</summary>
        public static float ContactAngle => Mathf.Asin((Spacing - Thick) / Height) * Mathf.Rad2Deg;
        /// <summary>The angle at which a row of leaning dominoes rests, each flat against the next.</summary>
        public static float RestAngle => Mathf.Acos(Thick / Spacing) * Mathf.Rad2Deg;
        const float Width = 1.7f, Thick = 0.42f, HitReach = 1.7f;

        class Domino
        {
            public Transform Pivot;             // at its foot; it falls by turning about this
            public Vector3 At, Along;           // where it stands, and the way the row runs past it
            public float Fall = -1f;            // 0..1 while falling, 1 = down; -1 = standing
            public float Direction;             // +1 falls on along the row, -1 falls back along it
            public float Angle;                 // how far over it is, degrees
            public bool Passed, Settled;
        }

        readonly List<Domino> _row = new();
        int _down, _paid;
        float _resetAt = -1f;
        bool _allPaid;

        public bool Exists { get; private set; }
        public Vector3 Centre { get; private set; }
        public int Down => _down;
        /// <summary>Where domino i stands.</summary>
        public Vector3 Position(int i) => _row[i].At;
        /// <summary>The way the row runs past domino i.</summary>
        public Vector3 Direction(int i) => _row[i].Along;

        /// <summary>A domino has gone down (how many are down now, and what this one pays).</summary>
        public event System.Action<int, int> Toppled;
        /// <summary>The whole row is down.</summary>
        public event System.Action AllDown;

        /// <summary>What the nth domino to fall in a run pays: a little more each time.</summary>
        public static int Pays(int nth) => PerDomino + (nth - 1) * 2;

        /// <summary>
        /// Where the row goes: across the middle band of a park that has nothing from avoid in it, on clear ground.
        /// start: the first domino. heading: the way the row sets off (it curves gently from there). Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 start, out Vector3 heading, out float curve)
        {
            var rng = new System.Random(seed ^ 0x0D0A1205);
            start = default;
            heading = Vector3.forward;
            curve = 0f;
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
            foreach (var park in parks)
            {
                if (keep.Exists(p => Mathf.Abs(p.x - park.x) < World.Lot * 0.5f + 4f && Mathf.Abs(p.z - park.z) < World.Lot * 0.5f + 4f))
                    continue;                                   // something else already has this park
                int first = rng.Next(4);
                float bend = (rng.Next(2) == 0 ? -1f : 1f) * 3f;       // degrees turned at each domino
                for (int k = 0; k < 4; k++)
                {
                    var h = Quaternion.Euler(0f, (first + k) * 90f, 0f) * Vector3.forward;
                    var side = Vector3.Cross(Vector3.up, h);
                    // Along one side of the park (the middle is where the jets stand), bowing in towards it.
                    // (It starts on the side it turns away from, so either way it curls in towards the park - and it
                    // starts far enough out that its far end still stands well clear of the aircraft in the middle.)
                    var s = park - side * (18f * Mathf.Sign(bend)) - h * (Spacing * (Count - 1) * 0.5f);
                    bool clear = true;
                    foreach (var p in Layout(s, h, bend))
                        clear &= !World.IsBlocked(p.at, 2.2f) && !world.IsWater(p.at, 3f) && world.DistrictAt(p.at) == District.Park
                                 && Mathf.Abs(p.at.x - park.x) < World.Lot * 0.5f - 2f && Mathf.Abs(p.at.z - park.z) < World.Lot * 0.5f - 2f;
                    if (!clear || world.NearRail(s, 30f))
                        continue;
                    start = s;
                    heading = h;
                    curve = bend;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Where each domino stands and which way the row runs past it.</summary>
        public static List<(Vector3 at, Vector3 along)> Layout(Vector3 start, Vector3 heading, float curve)
        {
            var row = new List<(Vector3, Vector3)>();
            var at = start;
            var dir = heading;
            for (int i = 0; i < Count; i++)
            {
                row.Add((at, dir));
                dir = Quaternion.Euler(0f, curve, 0f) * dir;
                at += dir * Spacing;
            }
            return row;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out var start, out var heading, out float curve))
                return;
            var layout = Layout(start, heading, curve);
            Centre = layout[Count / 2].at;
            world.ClearScenery(Centre, Spacing * Count * 0.5f + 4f);
            var ivory = Materials.For(Palette.Hex("F4EBD0"));
            var pip = Materials.For(Palette.Hex("1D1F26"));
            var edge = Materials.For(Palette.Hex("D8322A"));
            int n = 0;
            foreach (var (at, along) in layout)
            {
                var pivot = new GameObject("Domino").transform;
                pivot.SetParent(transform, false);
                pivot.SetPositionAndRotation(at + Vector3.up * 0.12f, Quaternion.LookRotation(along));
                Part(pivot, PrimitiveType.Cube, new Vector3(0f, Height * 0.5f, 0f), new Vector3(Width, Height, Thick), ivory);
                Part(pivot, PrimitiveType.Cube, new Vector3(0f, Height * 0.5f, 0f), new Vector3(Width + 0.04f, 0.1f, Thick + 0.04f), edge);          // the bar across the middle
                // Pips on both faces: a different pair of numbers on each domino.
                int top = n % 6 + 1, bottom = (n * 5 + 2) % 6 + 1;
                foreach (float face in new[] { -1f, 1f })
                {
                    Pips(pivot, top, Height * 0.75f, face, pip);
                    Pips(pivot, bottom, Height * 0.25f, face, pip);
                }
                _row.Add(new Domino { Pivot = pivot, At = at, Along = along });
                n++;
            }
            Exists = true;
        }

        static readonly Vector2[][] PipLayouts =
        {
            new[] { new Vector2(0f, 0f) },
            new[] { new Vector2(-1f, 1f), new Vector2(1f, -1f) },
            new[] { new Vector2(-1f, 1f), new Vector2(0f, 0f), new Vector2(1f, -1f) },
            new[] { new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(-1f, -1f), new Vector2(1f, -1f) },
            new[] { new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(-1f, -1f), new Vector2(1f, -1f) },
            new[] { new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(-1f, 0f), new Vector2(1f, 0f), new Vector2(-1f, -1f), new Vector2(1f, -1f) },
        };

        static void Pips(Transform pivot, int count, float y, float face, Material mat)
        {
            foreach (var p in PipLayouts[count - 1])
                Part(pivot, PrimitiveType.Cylinder, new Vector3(p.x * 0.45f, y + p.y * 0.45f, face * (Thick * 0.5f + 0.005f)), new Vector3(0.26f, 0.012f, 0.26f), mat).localRotation = Quaternion.Euler(90f, 0f, 0f);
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

        void Topple(int i, float direction)
        {
            var d = _row[i];
            if (d.Fall >= 0f)
                return;
            d.Fall = 0f;
            d.Angle = 0f;
            d.Direction = direction;
            d.Passed = d.Settled = false;
            _down++;
            _paid++;
            Sound.Play(Sfx.Thud, d.At, 0.55f, 1.1f + 0.05f * _down);
            Toppled?.Invoke(_down, Pays(_paid));
            if (_down == Count && !_allPaid)
            {
                _allPaid = true;
                AllDown?.Invoke();
            }
        }

        public void Tick(float dt, PlayerCar car)
        {
            if (!Exists)
                return;
            // Stood back up after a while, when the player is not there to see them rise.
            if (_down > 0 && _resetAt < 0f)
                _resetAt = Time.time + ResetAfter;
            if (_resetAt >= 0f && Time.time >= _resetAt && (car == null || Vector3.Distance(car.transform.position, Centre) > 50f))
            {
                foreach (var d in _row)
                {
                    d.Fall = -1f;
                    d.Angle = 0f;
                    d.Settled = false;
                    d.Pivot.rotation = Quaternion.LookRotation(d.Along);
                }
                _down = _paid = 0;
                _allPaid = false;
                _resetAt = -1f;
            }
            for (int i = 0; i < _row.Count; i++)
            {
                var d = _row[i];
                if (d.Fall < 0f)
                {
                    // Standing: does the player's car knock it? It falls the way the car is going along the row.
                    if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.Altitude > 1.5f || car.Speed < MinSpeed)
                        continue;
                    var rel = car.transform.position - d.At;
                    rel.y = 0f;
                    if (rel.sqrMagnitude > HitReach * HitReach)
                        continue;
                    Effects.Dust(d.At, Vector3.up);
                    Topple(i, Vector3.Dot(car.Velocity, d.Along) >= 0f ? 1f : -1f);
                    continue;
                }
                if (d.Settled)
                    continue;
                // Falling: over it goes until it meets the next one, then on down with it, to rest leaning on it
                // (or flat, at the end of the row). It never gets ahead of the domino it is pushing.
                d.Fall = Mathf.Min(1f, d.Fall + dt / FallTime);
                int next = i + (d.Direction > 0f ? 1 : -1);
                bool leans = next >= 0 && next < _row.Count;
                float rest = leans ? RestAngle : 88f;
                float angle = rest * d.Fall * d.Fall;
                if (leans)
                    angle = Mathf.Min(angle, (_row[next].Fall >= 0f ? _row[next].Angle : 0f) + ContactAngle);
                d.Angle = Mathf.Max(d.Angle, angle);
                d.Pivot.rotation = Quaternion.LookRotation(d.Along) * Quaternion.Euler(d.Angle * d.Direction, 0f, 0f);
                if (!d.Passed && d.Angle >= ContactAngle - 0.5f)
                {
                    d.Passed = true;
                    if (leans)
                        Topple(next, d.Direction);
                }
                if (d.Fall >= 1f && d.Angle >= rest - 0.5f)
                    d.Settled = true;
            }
        }
    }
}
