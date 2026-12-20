using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Barnstorming: a long red barn in a farm field beside the road, its big doors open at both ends and its
    /// roof down to the rafters, so you can see right through it. Drive in one end and out of the other and a
    /// cloud of straw and a flock of outraged chickens comes out with the car. The side walls are solid - it
    /// has to be done straight. Where the barns stand comes from the map seed.
    /// </summary>
    public class Barnstormer : MonoBehaviour
    {
        public const int Barns = 2, ThroughBonus = 80, Chickens = 9;
        public const float MinApart = 220f, Back = 19f, HalfLong = 8f, HalfDoor = 3.5f, HalfWide = 4.6f, MinSpeed = 8f, PaysEvery = 30f;

        class Barn
        {
            public Vector3 At, Along, Side;
            public float LastAlong = float.NaN, EnteredFrom, Ready;
        }

        class Chicken
        {
            public Transform T;
            public Vector3 Velocity;
            public float Life, Phase;
        }

        readonly List<Barn> _barns = new();
        readonly List<Chicken> _flock = new();
        readonly Stack<Transform> _spare = new();

        public int Count => _barns.Count;
        public int Runs { get; private set; }
        public IEnumerable<Vector3> Positions { get { foreach (var b in _barns) yield return b.At; } }
        public Vector3 Position(int i) => _barns[i].At;
        public Vector3 Direction(int i) => _barns[i].Along;
        public int ChickensOut => _flock.Count;

        /// <summary>The player has driven right through a barn (true: this one pays).</summary>
        public event System.Action<bool> Through;

        /// <summary>Is a point this far along the barn from its middle, and this far across, inside it (between the walls)?</summary>
        public static bool Inside(float along, float across) => Mathf.Abs(along) < HalfLong && Mathf.Abs(across) < HalfDoor;

        /// <summary>
        /// Where the barns stand: in a farm field, Back metres from the middle of a straight road and lying along it,
        /// on clear ground with field beyond, far from the start, from each other and from everything in avoid.
        /// Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0xBA2A5);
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
                if (spots.Count >= Barns)
                    break;
                bool eastWest = t.y % World.Block == 0;
                var c = World.TileCenter(t);
                var along = eastWest ? Vector3.right : Vector3.forward;
                var side = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                var at = c + side * Back;
                at.y = 0f;
                bool clear = world.DistrictAt(at) == District.Farm && world.DistrictAt(at + side * 10f) == District.Farm && !world.NearRail(at, 16f)
                             && Vector3.Distance(at, start) > 100f;
                // Clear ground for the barn and for a run-up and a run-out at each end.
                foreach (float s in new[] { -HalfLong - 8f, -HalfLong, 0f, HalfLong, HalfLong + 8f })
                    clear = clear && !World.IsBlocked(at + along * s, HalfWide + 1.2f) && world.DistrictAt(at + along * s) == District.Farm;
                if (!clear || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), at) < 38f) || spots.Exists(s => Vector3.Distance(s.Item1, at) < MinApart))
                    continue;
                spots.Add((at, along));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var red = Materials.For(Palette.Hex("B8352A"));
            var white = Materials.For(Palette.Hex("F4EBD0"));
            var wood = Materials.For(Palette.Hex("6E4A2A"));
            var straw = Materials.For(Palette.Hex("E3C25A"));
            foreach (var (at, along) in Place(world, seed, start, avoid))
            {
                world.ClearScenery(at, HalfLong + 9f);
                var barn = new GameObject("OpenBarn").transform;
                barn.SetParent(transform, false);
                barn.SetPositionAndRotation(at, Quaternion.LookRotation(along));         // local z runs through the barn, local x across it
                foreach (float x in new[] { -1f, 1f })
                {
                    // A side wall (solid), with a white rail along it and a little straw stacked against it inside.
                    Part(barn, new Vector3(x * (HalfWide - 0.3f), 2.4f, 0f), new Vector3(0.6f, 4.8f, HalfLong * 2f), red, 0f);
                    Part(barn, new Vector3(x * (HalfWide + 0.02f), 2.4f, 0f), new Vector3(0.06f, 0.3f, HalfLong * 2f), white, 0f);
                    for (int k = 0; k < 3; k++)
                        Part(barn, new Vector3(x * (HalfWide - 1.1f), 0.45f + (k == 1 ? 0.9f : 0f), -4f + k * 2.2f + (x > 0f ? 2.5f : 0f)), new Vector3(0.9f, 0.9f, 1.8f), straw, 0f);
                    var wall = barn.gameObject.AddComponent<BoxCollider>();
                    wall.center = new Vector3(x * (HalfWide - 0.3f), 2.4f, 0f);
                    wall.size = new Vector3(0.6f, 4.8f, HalfLong * 2f);
                    // The roof: down to the rafters, so that the car can be seen going through.
                    for (int k = 0; k <= 6; k++)
                        Part(barn, new Vector3(x * (HalfWide * 0.5f), 4.8f + HalfWide * 0.36f, -HalfLong + k * (HalfLong / 3f)), new Vector3(HalfWide * 1.2f, 0.22f, 0.3f), wood, x * -35f);
                    // And a frame round each doorway.
                    foreach (float z in new[] { -1f, 1f })
                        Part(barn, new Vector3(x * HalfDoor, 2.4f, z * HalfLong), new Vector3(0.35f, 4.8f, 0.35f), white, 0f);
                }
                foreach (float z in new[] { -1f, 1f })
                    Part(barn, new Vector3(0f, 4.9f, z * HalfLong), new Vector3(HalfWide * 2f, 0.35f, 0.35f), white, 0f);
                Part(barn, new Vector3(0f, 4.8f + HalfWide * 0.72f, 0f), new Vector3(0.3f, 0.3f, HalfLong * 2f + 0.6f), wood, 0f);
                _barns.Add(new Barn { At = at, Along = along, Side = Vector3.Cross(Vector3.up, along) });
            }
        }

        static Transform Part(Transform parent, Vector3 local, Vector3 size, Material mat, float roll)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, roll);
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        void Burst(Vector3 door, Vector3 out_, Vector3 side, Vector3 carVelocity)
        {
            Effects.Debris(door + Vector3.up, Palette.Hex("E3C25A"), 12, carVelocity * 0.4f + Vector3.up * 3f);
            Effects.Dust(door, out_ * 4f);
            Sound.Play(Sfx.Thud, door, 0.6f, 1.3f);
            Sound.Play(Sfx.ClownHorn, door, 0.5f, 2.3f);         // squawk
            var white = Materials.For(Palette.White);
            var red = Materials.For(Palette.Hex("D8322A"));
            for (int i = 0; i < Chickens; i++)
            {
                Transform t;
                if (_spare.Count > 0)
                {
                    t = _spare.Pop();
                    t.gameObject.SetActive(true);
                }
                else
                {
                    // Drawn big: a fat white body, a red comb.
                    t = new GameObject("Chicken").transform;
                    t.SetParent(transform, false);
                    Part(t, new Vector3(0f, 0.35f, 0f), new Vector3(0.6f, 0.6f, 0.8f), white, 0f);
                    Part(t, new Vector3(0f, 0.75f, 0.3f), new Vector3(0.14f, 0.24f, 0.3f), red, 0f);
                }
                t.localScale = Vector3.one * 1.3f;
                t.position = door + side * Random.Range(-2.5f, 2.5f) + Vector3.up * 0.3f;
                var v = out_ * Random.Range(4f, 10f) + side * Random.Range(-5f, 5f) + Vector3.up * Random.Range(3f, 7f);
                _flock.Add(new Chicken { T = t, Velocity = v, Life = Random.Range(2.4f, 3.4f), Phase = Random.Range(0f, 6f) });
            }
        }

        public void Tick(float dt, PlayerCar car)
        {
            // The chickens: flapping out and away, coming down slowly, then gone into the crop.
            for (int i = _flock.Count - 1; i >= 0; i--)
            {
                var c = _flock[i];
                c.Velocity += Vector3.down * (9f * dt);
                var p = c.T.position + c.Velocity * dt;
                if (p.y < 0.2f)
                {
                    p.y = 0.2f;
                    c.Velocity = new Vector3(c.Velocity.x * 0.9f, Random.Range(2f, 4f), c.Velocity.z * 0.9f);       // a hop and a flap
                }
                c.T.position = p;
                var flat = new Vector3(c.Velocity.x, 0f, c.Velocity.z);
                if (flat.sqrMagnitude > 0.01f)
                    c.T.rotation = Quaternion.LookRotation(flat) * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 22f + c.Phase) * 25f);
                if ((c.Life -= dt) < 0.4f)
                    c.T.localScale = Vector3.one * (1.3f * Mathf.Max(0f, c.Life / 0.4f));
                if (c.Life <= 0f)
                {
                    c.T.gameObject.SetActive(false);
                    _spare.Push(c.T);
                    _flock.RemoveAt(i);
                }
            }
            foreach (var b in _barns)
            {
                if (car == null || car.Flying || car.Hidden || car.IsBoatHull)
                {
                    b.LastAlong = float.NaN;
                    b.EnteredFrom = 0f;
                    continue;
                }
                var rel = car.transform.position - b.At;
                float along = Vector3.Dot(rel, b.Along), across = Vector3.Dot(rel, b.Side);
                bool inside = Inside(along, across);
                if (!float.IsNaN(b.LastAlong))
                {
                    bool was = Mathf.Abs(b.LastAlong) < HalfLong;
                    if (inside && !was)
                        b.EnteredFrom = Mathf.Sign(b.LastAlong);            // in through this end
                    else if (!inside && was && b.EnteredFrom != 0f)
                    {
                        // Out again: through the far door (and at a fair speed), or back the way it came?
                        if (Mathf.Abs(across) < HalfDoor + 0.6f && Mathf.Sign(along) == -b.EnteredFrom && car.Speed >= MinSpeed)
                        {
                            bool pays = Time.time >= b.Ready;
                            if (pays)
                                b.Ready = Time.time + PaysEvery;
                            Runs++;
                            Burst(b.At + b.Along * (Mathf.Sign(along) * HalfLong), b.Along * Mathf.Sign(along), b.Side, car.Velocity);
                            Through?.Invoke(pays);
                        }
                        b.EnteredFrom = 0f;
                    }
                }
                b.LastAlong = Mathf.Abs(across) < HalfWide + 4f && Mathf.Abs(along) < HalfLong + 30f ? along : float.NaN;
                if (float.IsNaN(b.LastAlong))
                    b.EnteredFrom = 0f;
            }
        }
    }
}
