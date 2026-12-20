using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A balloon arch over a street, left up from some fun run: an arch of balloons from kerb to kerb, and
    /// hanging from it a curtain of balloons on strings, right down to bonnet height. Drive through and the
    /// ones in the car's way go pop-pop-pop, a few points each; pop every last one for a prize. A few balloons
    /// catch on the car and trail behind it for a while. Only the player (and the police, for nothing) pops
    /// them. Nothing here is solid. They are blown up again later, when nobody is looking. Seeded.
    /// </summary>
    public class BalloonArch : MonoBehaviour
    {
        public const int Arches = 2, Columns = 12, PerColumn = 3, PopBonus = 5, SweepBonus = 100, TiedOn = 3;
        public const float MinApart = 220f, HalfSpan = 8.6f, Top = 6.2f, ColumnGap = 1.2f, Regrow = 75f, TiedFor = 12f;
        const float BalloonSize = 1.05f;

        static readonly Color[] Colours = { Palette.Hex("E8323C"), Palette.Hex("F2C230"), Palette.Hex("2F8FD8"), Palette.Hex("2FBF71"), Palette.Hex("FF4FE0"), Palette.Hex("FF8A1E") };

        class Bob
        {
            public Transform T;
            public Vector3 Home;        // where it hangs
            public float Across, Phase, PopAt = -1f;
            public int Colour;
            public bool Popped;
        }

        class Arch
        {
            public Vector3 At, Along, Side;
            public readonly List<Bob> Curtain = new();
            public float LastSide, SincePop;
            public int Left;
            public bool Swept;
        }

        readonly List<Arch> _arches = new();
        float _tiedUntil;
        static readonly Collider[] Hits = new Collider[8];

        public int Count => _arches.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var a in _arches) yield return a.At; } }
        public Vector3 Position(int i) => _arches[i].At;
        public Vector3 Direction(int i) => _arches[i].Along;
        public Vector3 Across(int i) => _arches[i].Side;
        /// <summary>How many of arch i's hanging balloons are still up.</summary>
        public int Left(int i) => _arches[i].Left;
        public const int CurtainSize = Columns * PerColumn;

        /// <summary>The player has driven through: this many popped.</summary>
        public event System.Action<int> Burst;
        /// <summary>The player has popped the last hanging balloon of an arch.</summary>
        public event System.Action Sweep;

        /// <summary>How high the arch is this far across from the middle of the road.</summary>
        public static float ArchHeight(float across) => Top * Mathf.Sqrt(Mathf.Max(0f, 1f - across * across / (HalfSpan * HalfSpan)));

        /// <summary>
        /// Where the arches go: across a straight street with houses or city blocks on both sides (not a bridge, not by
        /// the railway or water), with room on both kerbs for the feet, far from the start, from each other and from
        /// everything in avoid. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x0BA1100A);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    var t = new Vector2Int(x, y);
                    if (eastWest == northSouth || world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    var c = World.TileCenter(t);
                    var across = eastWest ? Vector3.forward : Vector3.right;
                    var one = world.DistrictAt(c + across * 20f);
                    if (one != world.DistrictAt(c - across * 20f) || one != District.Suburb && one != District.Downtown
                        || world.NearRail(c, 16f) || world.IsWater(c, 14f) || Vector3.Distance(c, start) < 90f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 40f)
                        || World.IsBlocked(c + across * (HalfSpan + 0.3f), 0.9f) || World.IsBlocked(c - across * (HalfSpan + 0.3f), 0.9f))
                        continue;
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
                if (spots.Count >= Arches)
                    break;
                var c = World.TileCenter(t);
                if (spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart))
                    continue;
                spots.Add((c, t.y % World.Block == 0 ? Vector3.right : Vector3.forward));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var white = Materials.For(Palette.White);
            var weight = Materials.For(Palette.Hex("3A4252"));
            foreach (var (at, along) in Place(world, seed, start, avoid))
            {
                var a = new Arch { At = at, Along = along, Side = Vector3.Cross(Vector3.up, along) };
                var root = new GameObject("BalloonArch").transform;
                root.SetParent(transform, false);
                root.SetPositionAndRotation(at, Quaternion.LookRotation(along));       // local x runs across the road
                // The arch itself: fat balloons shoulder to shoulder from one kerb over to the other, on two weighted feet.
                int n = 0;
                for (float deg = 4f; deg <= 176f; deg += 8.6f)
                {
                    float r = deg * Mathf.Deg2Rad;
                    var p = new Vector3(Mathf.Cos(r) * HalfSpan, Mathf.Sin(r) * Top + 0.5f, 0f);
                    Ball(root, p + new Vector3(0f, 0f, n % 2 == 0 ? 0.22f : -0.22f), 1.25f, Colours[n % Colours.Length]);
                    n++;
                }
                foreach (float x in new[] { -1f, 1f })
                    Box(root, new Vector3(x * HalfSpan, 0.3f, 0f), new Vector3(0.9f, 0.6f, 0.9f), weight);
                // The curtain: strings of three hanging from the arch, the lowest at bonnet height.
                for (int c = 0; c < Columns; c++)
                {
                    float x = (c - (Columns - 1) * 0.5f) * ColumnGap;
                    float top = ArchHeight(x);
                    Box(root, new Vector3(x, (top + 1f) * 0.5f, 0f), new Vector3(0.03f, top - 1f, 0.03f), white);
                    for (int k = 0; k < PerColumn; k++)
                    {
                        int colour = (c * 2 + k) % Colours.Length;
                        var local = new Vector3(x, 1f + k * 1.1f, 0f);
                        var t = Ball(root, local, BalloonSize, Colours[colour]);
                        a.Curtain.Add(new Bob { T = t, Home = local, Across = x, Phase = c * 0.9f + k * 1.7f, Colour = colour });
                    }
                }
                a.Left = a.Curtain.Count;
                _arches.Add(a);
            }
        }

        static Transform Ball(Transform parent, Vector3 local, float size, Color colour)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = new Vector3(size, size * 1.15f, size);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = Materials.Paint(colour, PaintFinish.Gloss);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static void Box(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// A car has gone through the curtain here: the balloons in its way are set to go, one after another. Returns
        /// how many.
        /// </summary>
        static int Through(Arch a, float across, float altitude, float halfWidth)
        {
            int n = 0;
            foreach (var b in a.Curtain)
            {
                if (b.Popped || b.PopAt >= 0f || Mathf.Abs(b.Across - across) > halfWidth + BalloonSize * 0.5f + 0.2f || Mathf.Abs(b.Home.y - (altitude + 1f)) > 2.6f)
                    continue;
                b.PopAt = Time.time + n * 0.045f;
                n++;
            }
            a.Left -= n;
            if (n > 0)
                a.SincePop = 0f;
            return n;
        }

        /// <summary>where: where the player is, in a car or on foot (so that nothing is put back while they stand and watch).</summary>
        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            foreach (var a in _arches)
            {
                var player = car != null ? car.transform.position : Vector3.positiveInfinity;
                float away = where.HasValue ? new Vector2(where.Value.x - a.At.x, where.Value.z - a.At.z).magnitude : float.MaxValue;
                // Blown up again, when nobody is near enough to see it done.
                a.SincePop += dt;
                if (a.Left < a.Curtain.Count && a.SincePop > Regrow && away > 90f)
                {
                    foreach (var b in a.Curtain)
                    {
                        b.Popped = false;
                        b.PopAt = -1f;
                        b.T.gameObject.SetActive(true);
                    }
                    a.Left = a.Curtain.Count;
                    a.Swept = false;
                }
                if (away > 140f)
                    continue;
                // The balloons bob on their strings; the ones a car has gone through go one after another.
                int order = 0;
                foreach (var b in a.Curtain)
                {
                    if (b.Popped)
                        continue;
                    if (b.PopAt >= 0f && Time.time >= b.PopAt)
                    {
                        b.Popped = true;
                        b.T.gameObject.SetActive(false);
                        Effects.Sparkle(b.T.position, Colours[b.Colour], 7, 3f, Vector3.up * 2f);
                        Sound.Play(Sfx.Pop, b.T.position, 0.55f, 1f + (order++ % 6) * 0.12f);
                        continue;
                    }
                    b.T.localPosition = b.Home + new Vector3(Mathf.Sin(Time.time * 1.6f + b.Phase) * 0.12f, Mathf.Sin(Time.time * 2.3f + b.Phase) * 0.06f, Mathf.Cos(Time.time * 1.3f + b.Phase) * 0.14f);
                }
                // The player through the curtain: the side of the line the car is on has changed.
                if (car != null && !car.Flying && !car.InCannonFlight && !car.Hidden && !car.IsBoatHull)
                {
                    var rel = player - a.At;
                    float side = Vector3.Dot(rel, a.Along), across = Vector3.Dot(rel, a.Side);
                    bool crossed = a.LastSide != 0f && Mathf.Sign(side) != Mathf.Sign(a.LastSide) && Mathf.Abs(side) < 6f && Mathf.Abs(a.LastSide) < 6f;
                    a.LastSide = Mathf.Abs(side) < 40f ? side : 0f;        // (a teleport to the far side is not a drive through)
                    if (crossed && Mathf.Abs(across) < HalfSpan)
                    {
                        int n = Through(a, across, car.Altitude, 1f);
                        if (n > 0)
                        {
                            Burst?.Invoke(n);
                            if (n >= 3 && Time.time >= _tiedUntil)
                            {
                                // A few catch on the car and trail behind it (one bunch at a time).
                                _tiedUntil = Time.time + TiedFor + TiedOn;
                                Balloon.TieTo(car, TiedOn, TiedFor);
                            }
                            if (a.Left == 0 && !a.Swept)
                            {
                                a.Swept = true;
                                Sweep?.Invoke();
                            }
                        }
                    }
                }
                else
                    a.LastSide = 0f;
                // Police cars pop them too (for nothing).
                if (a.Left == 0)
                    continue;
                int hits = Physics.OverlapBoxNonAlloc(a.At + Vector3.up, new Vector3(HalfSpan, 1f, 0.8f), Hits, Quaternion.LookRotation(a.Along), 1 << Layers.Police, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits; i++)
                {
                    var body = Hits[i].attachedRigidbody;
                    if (body != null && body.linearVelocity.sqrMagnitude > 4f)
                        Through(a, Vector3.Dot(body.position - a.At, a.Side), 0f, 1.1f);
                }
            }
        }
    }
}
