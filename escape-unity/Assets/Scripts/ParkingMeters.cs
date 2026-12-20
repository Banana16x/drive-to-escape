using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Rows of parking meters along downtown kerbs. Mount the pavement and mow one down and it goes flying in
    /// a spray of coins - a few points each, a cash stack out of every second one (left lying by the kerb to
    /// be grabbed), and a prize for taking the whole row. Only the player knocks them, and they are not put
    /// back: the money is real. Nothing here is solid. Where the rows are comes from the map seed.
    /// </summary>
    public class ParkingMeters : MonoBehaviour
    {
        public const int Rows = 3, PerRow = 6, MeterBonus = 5, RowBonus = 50;
        public const float MinApart = 150f, Gap = 2.8f, Out = 8.6f, KnockSpeed = 5f, CoinIn = 2.6f, AwayFromJunction = 2.5f;

        class Meter
        {
            public Transform T;
            public Vector3 At, Velocity, Spin;
            public int Row, Index;
            public bool Down;
            public float Life;
        }

        readonly List<Meter> _meters = new();
        readonly List<(Vector3 at, Vector3 along, Vector3 side)> _rows = new();
        readonly int[] _left = new int[Rows];

        public int RowCount => _rows.Count;
        public int Total => _meters.Count;
        public int Knocked { get; private set; }
        public IEnumerable<Vector3> Positions { get { foreach (var r in _rows) yield return r.at; } }
        public Vector3 RowAt(int i) => _rows[i].at;
        public Vector3 RowAlong(int i) => _rows[i].along;
        public Vector3 RowSide(int i) => _rows[i].side;
        /// <summary>Where meter k of row i stands.</summary>
        public static Vector3 MeterAt(Vector3 at, Vector3 along, Vector3 side, int k) => at + side * Out + along * ((k - (PerRow - 1) * 0.5f) * Gap);
        /// <summary>Does meter k of a row pay out a cash stack? (Every second one.)</summary>
        public static bool HasCoin(int k) => k % 2 == 1;

        /// <summary>
        /// A meter is down: where it stood, where its cash stack lands (by the kerb, on the road), whether it had one,
        /// and whether that was the last of its row.
        /// </summary>
        public event System.Action<Vector3, Vector3, bool, bool> MeterDown;

        /// <summary>
        /// Where the rows are: along one kerb of a straight downtown street (an end tile of a block - the middle ones
        /// are for the glass carriers and the cranes - not a bridge, not by the railway or water), clear pavement for
        /// every meter, far from the start, from each other and from everything in avoid. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along, Vector3 side)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x3E7E25);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    if (eastWest == northSouth || (eastWest ? x : y) % World.Block == World.Block / 2)
                        continue;
                    var t = new Vector2Int(x, y);
                    if (world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    var c = World.TileCenter(t);
                    if (world.NearRail(c, 16f) || world.IsWater(c, 16f) || Vector3.Distance(c, start) < 70f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 30f))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<(Vector3, Vector3, Vector3)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Rows)
                    break;
                var c = World.TileCenter(t);
                bool eastWest = t.y % World.Block == 0;
                var along = eastWest ? Vector3.right : Vector3.forward;
                var side = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                // (Moved a little way from the junction this tile is next to: its traffic-light pole stands on the corner,
                // just where the end meter of the row would be.)
                c += along * ((eastWest ? t.x : t.y) % World.Block < World.Block / 2 ? AwayFromJunction : -AwayFromJunction);
                if (world.DistrictAt(c + side * 20f) != District.Downtown || spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart))
                    continue;
                bool clear = true;
                for (int k = 0; k < PerRow; k++)
                    clear &= !World.IsBlocked(MeterAt(c, along, side, k), 0.8f);
                if (clear)
                    spots.Add((c, along, side));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var post = Materials.For(Palette.Hex("8A8F98"));
            var head = Materials.For(Palette.Hex("F2C230"));       // (bright yellow heads: grey meters on a grey pavement could not be seen)
            var window = Materials.For(Palette.Hex("1D1F26"));
            var red = Materials.For(Palette.Hex("E2483C"));
            var green = Materials.For(Palette.Hex("2FBF71"));
            foreach (var row in Place(world, seed, start, avoid))
            {
                int r = _rows.Count;
                _rows.Add(row);
                _left[r] = PerRow;
                for (int k = 0; k < PerRow; k++)
                {
                    var at = MeterAt(row.at, row.along, row.side, k);
                    var t = new GameObject("ParkingMeter").transform;
                    t.SetParent(transform, false);
                    t.SetPositionAndRotation(at + Vector3.up * World.Curb, Quaternion.LookRotation(-row.side));
                    t.localScale = Vector3.one * 1.45f;
                    // Drawn big (over two metres): a grey post, a dark head with a pale window, a red or green flag on top.
                    Part(t, new Vector3(0f, 0.85f, 0f), new Vector3(0.16f, 1.7f, 0.16f), post);
                    Part(t, new Vector3(0f, 1.95f, 0f), new Vector3(0.56f, 0.66f, 0.36f), head);
                    Part(t, new Vector3(0f, 2.02f, 0.02f), new Vector3(0.4f, 0.24f, 0.36f), window);
                    Part(t, new Vector3(0f, 2.34f, 0f), new Vector3(0.34f, 0.14f, 0.3f), (r + k) % 3 == 0 ? red : green);
                    _meters.Add(new Meter { T = t, At = at, Row = r, Index = k });
                }
            }
        }

        static void Part(Transform parent, Vector3 local, Vector3 size, Material mat)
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

        public void Tick(float dt, PlayerCar car)
        {
            bool canKnock = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 1.6f && car.Speed >= KnockSpeed;
            var player = car != null ? car.transform.position : Vector3.zero;
            foreach (var m in _meters)
            {
                if (!m.Down)
                {
                    if (!canKnock || new Vector2(player.x - m.At.x, player.z - m.At.z).sqrMagnitude > 1.3f * 1.3f)
                        continue;
                    // Off it goes, end over end, the way the car is going.
                    m.Down = true;
                    m.Life = 5f;
                    m.Velocity = new Vector3(car.Velocity.x, 0f, car.Velocity.z) * 0.6f + Vector3.up * 7f;
                    m.Spin = new Vector3(360f + m.Index * 70f, 90f, 200f - m.Index * 40f);
                    Knocked++;
                    _left[m.Row]--;
                    var row = _rows[m.Row];
                    Effects.Sparkle(m.At + Vector3.up * 1.8f, Palette.Hex("F2C230"), 10, 3.5f, Vector3.up * 4f);       // a spray of coins
                    Sound.Play(Sfx.Impact, m.At, 0.5f, 1.5f);
                    Sound.Play(Sfx.Cash, m.At, 0.6f, 1f + m.Index * 0.06f);
                    MeterDown?.Invoke(m.At, m.At - row.side * CoinIn, HasCoin(m.Index), _left[m.Row] == 0);
                    continue;
                }
                if (m.Life <= 0f)
                    continue;
                m.Life -= dt;
                var p = m.T.position;
                if (p.y > 0.2f || m.Velocity.y > 0f)
                {
                    m.Velocity += Vector3.down * (22f * dt);
                    p += m.Velocity * dt;
                    m.T.Rotate(m.Spin * dt, Space.Self);
                    if (p.y <= 0.2f)
                    {
                        p.y = 0.2f;
                        m.Velocity = Vector3.zero;
                        m.T.rotation = Quaternion.Euler(90f, m.T.eulerAngles.y, 0f);        // flat on its side
                    }
                    m.T.position = p;
                }
                if (m.Life <= 0f)
                    m.T.gameObject.SetActive(false);
            }
        }
    }
}
