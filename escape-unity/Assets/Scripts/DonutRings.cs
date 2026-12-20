using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Donut rings: a circle painted on the tarmac in the middle of a quiet crossroads (never downtown - no
    /// traffic lights, not much traffic), the mark of a street meet. Keep the car inside it and spin it a
    /// full turn for "DONUT!"; keep going the same way for a second and a third, each worth more. Leave the
    /// ring, stop, or turn back the other way and the count starts again - and a ring that has just paid out
    /// is worth little for a while. Where the rings are comes from the map seed.
    /// </summary>
    public class DonutRings : MonoBehaviour
    {
        public const int Rings = 2, ColdDonut = 25;
        public static readonly int[] Prizes = { 75, 100, 150 };
        public const float MinApart = 250f, Radius = 6.6f, Inside = 7.4f, MinSpeed = 4f, MinTurn = 45f, ColdFor = 45f, Stall = 1f;

        class Ring
        {
            public Vector3 At;
            public float Turned, Slow, Away, ColdUntil;      // Turned: degrees so far, signed (the way the car is spinning)
            public int InARow;
            public bool Was;
        }

        readonly List<Ring> _rings = new();
        float _lastYaw;
        Car _lastCar;
        int _teleports;

        public int Count => _rings.Count;
        public int Donuts { get; private set; }
        public IEnumerable<Vector3> Positions { get { foreach (var r in _rings) yield return r.At; } }
        public Vector3 Position(int i) => _rings[i].At;
        /// <summary>How far round (degrees, 0-360) the car is on its way to the next donut in ring i.</summary>
        public float Progress(int i) => Mathf.Abs(_rings[i].Turned);

        /// <summary>A donut: how many in a row that makes, and what it pays.</summary>
        public event System.Action<int, int> Donut;

        /// <summary>What the nth donut in a row pays in a ring that is fresh (or cold).</summary>
        public static int PrizeFor(int nth, bool cold) => cold ? ColdDonut : nth <= Prizes.Length ? Prizes[nth - 1] : ColdDonut;

        /// <summary>
        /// Where the rings are: the middle of a four-way crossroads with no downtown block on any corner (not by the
        /// railway or water), far from the start, from each other and from everything in avoid. Seeded.
        /// </summary>
        public static List<Vector3> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x0D0217);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = World.Block; y < World.MapTiles - World.Block; y += World.Block)
                for (int x = World.Block; x < World.MapTiles - World.Block; x += World.Block)
                {
                    var t = new Vector2Int(x, y);
                    bool cross = world.TileAt(t) == Tile.Road && !world.IsBridge(t);
                    foreach (var d in new[] { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down })
                        cross &= world.TileAt(t + d) == Tile.Road && !world.IsBridge(t + d);
                    if (!cross)
                        continue;
                    var c = World.TileCenter(t);
                    bool quiet = true;
                    foreach (var corner in new[] { new Vector3(20f, 0f, 20f), new Vector3(-20f, 0f, 20f), new Vector3(20f, 0f, -20f), new Vector3(-20f, 0f, -20f) })
                        quiet &= world.DistrictAt(c + corner) is not (District.Downtown or District.Water);
                    if (!quiet || world.NearRail(c, 24f) || world.IsWater(c, 20f) || Vector3.Distance(c, start) < 90f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 34f))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<Vector3>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Rings)
                    break;
                var c = World.TileCenter(t);
                c.y = 0f;
                if (!spots.Exists(s => Vector3.Distance(s, c) < MinApart))
                    spots.Add(c);
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var paint = Materials.For(Palette.Hex("FFE04A"));
            var rubber = Materials.For(Palette.Hex("1D1F26"));
            foreach (var at in Place(world, seed, start, avoid))
            {
                var root = new GameObject("DonutRing").transform;
                root.SetParent(transform, false);
                root.position = at;
                // The circle, in fat yellow dashes; inside it, the black rings other people's tyres have left.
                for (int k = 0; k < 28; k++)
                {
                    float a = k * (360f / 28f);
                    var q = Quaternion.Euler(0f, a, 0f);
                    Dash(root, q * (Vector3.forward * Radius), q, new Vector3(1.1f, 0.02f, 0.5f), paint);
                }
                for (int k = 0; k < 40; k++)
                {
                    float a = k * 9f;
                    var q = Quaternion.Euler(0f, a, 0f);
                    Dash(root, q * (Vector3.forward * (3.2f + k % 3 * 0.9f)) + Vector3.down * 0.004f, q, new Vector3(0.9f + k % 2 * 0.5f, 0.02f, 0.22f), rubber);
                }
                _rings.Add(new Ring { At = at });
            }
        }

        static void Dash(Transform parent, Vector3 local, Quaternion rot, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local + Vector3.up * 0.035f;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void Reset(Ring r)
        {
            r.Turned = r.Slow = 0f;
            r.InARow = 0;
        }

        public void Tick(float dt, PlayerCar car)
        {
            float yaw = car != null ? car.transform.eulerAngles.y : 0f;
            // How far the car has turned since the last tick (nothing for a new car or one put down somewhere else).
            float turn = car != null && car == _lastCar && car.TeleportCount == _teleports ? Mathf.DeltaAngle(_lastYaw, yaw) : 0f;
            _lastYaw = yaw;
            _lastCar = car;
            _teleports = car != null ? car.TeleportCount : 0;
            foreach (var r in _rings)
            {
                bool inside = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 0.6f
                              && new Vector2(car.transform.position.x - r.At.x, car.transform.position.z - r.At.z).sqrMagnitude < Inside * Inside;
                if (!inside)
                {
                    // Out of the ring: the count is lost at once; having paid, the ring goes cold for a while.
                    if (r.Was && r.InARow > 0)
                        r.ColdUntil = Time.time + ColdFor;
                    r.Was = false;
                    Reset(r);
                    continue;
                }
                r.Was = true;
                // Spinning: fast enough, and turning hard enough - or the car has stalled and the count is lost.
                bool spinning = car.Speed >= MinSpeed && Mathf.Abs(turn) >= MinTurn * dt;
                r.Slow = spinning ? 0f : r.Slow + dt;
                if (r.Slow > Stall)
                {
                    if (r.InARow > 0)
                        r.ColdUntil = Time.time + ColdFor;
                    Reset(r);
                    continue;
                }
                if (!spinning)
                    continue;
                // The other way round: start again from here.
                if (r.Turned != 0f && Mathf.Sign(turn) != Mathf.Sign(r.Turned))
                {
                    if (r.InARow > 0)
                        r.ColdUntil = Time.time + ColdFor;
                    Reset(r);
                }
                r.Turned += turn;
                if (Mathf.Abs(r.Turned) < 360f)
                    continue;
                r.Turned -= Mathf.Sign(r.Turned) * 360f;
                r.InARow++;
                Donuts++;
                Sound.Play(Sfx.Drift, car.transform.position, 0.8f, 1.2f);
                Effects.Sparkle(car.transform.position + Vector3.up, Palette.Hex("FFE04A"), 14, 4f, Vector3.up * 3f);
                Donut?.Invoke(r.InARow, PrizeFor(r.InARow, Time.time < r.ColdUntil));
            }
        }
    }
}
