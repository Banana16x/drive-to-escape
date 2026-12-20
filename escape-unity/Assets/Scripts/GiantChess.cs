using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The giant chess set: a chequered board laid in the grass of a park corner, with the big pieces of both
    /// sides standing along its two long edges - rooks, knights, bishops, a queen and a king each, taller than
    /// the car. Knock one over and it topples the way it was hit: a few points each, more for a queen, most
    /// for a king. A piece that goes over with a police car right beside it comes down on the police car.
    /// The pieces are stood up again later, when nobody is about. Nothing here is solid. Which park comes
    /// from the map seed.
    /// </summary>
    public class GiantChess : MonoBehaviour
    {
        public enum Kind { Rook, Knight, Bishop, Queen, King }

        public const int Files = 8, Ranks = 4, PoliceBonus = 25;
        public const float Square = 1.6f, Reach = 1.5f, KnockSpeed = 4f, FallTime = 0.35f, PoliceNear = 4.5f, StunFor = 2f, StandsUpAfter = 60f, BackWhenAway = 80f, KeepClear = 17f, PoliceAgain = 10f;

        /// <summary>The back rank, from one corner to the other.</summary>
        public static readonly Kind[] Rank = { Kind.Rook, Kind.Knight, Kind.Bishop, Kind.Queen, Kind.King, Kind.Bishop, Kind.Knight, Kind.Rook };

        class Piece
        {
            public Transform T;
            public Kind Kind;
            public Vector3 At;
            public Quaternion Stands, Lies;
            public float Down = -1f;        // seconds since it was knocked over (< 0: standing)
        }

        Vector3 _at, _along;
        readonly List<Piece> _pieces = new();
        int _downCount;
        readonly Dictionary<PoliceCar, float> _hit = new();

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>The way the long side of the board lies.</summary>
        public Vector3 Along => _along;
        public int Standing => _pieces.Count - _downCount;
        public int Total => _pieces.Count;
        public Vector3 PieceAt(int i) => _pieces[i].At;
        public Kind KindOf(int i) => _pieces[i].Kind;
        public bool IsDown(int i) => _pieces[i].Down >= 0f;

        /// <summary>The player has knocked a piece over.</summary>
        public event System.Action<Kind> Toppled;
        /// <summary>A toppling piece has come down on this police car.</summary>
        public event System.Action<PoliceCar> FellOn;

        /// <summary>What knocking over a piece of this kind pays.</summary>
        public static int PrizeFor(Kind kind) => kind == Kind.King ? 30 : kind == Kind.Queen ? 15 : 5;

        /// <summary>How tall a piece of this kind stands.</summary>
        public static float HeightOf(Kind kind) => kind == Kind.King ? 3.4f : kind == Kind.Queen ? 3.1f : kind == Kind.Bishop ? 2.7f : kind == Kind.Knight ? 2.5f : 2.2f;

        /// <summary>Where the piece on file f (0-7) of one side (0: one long edge of the board, 1: the other) stands, from the middle of the board.</summary>
        public static Vector3 SquareOf(Vector3 at, Vector3 along, int file, int side)
        {
            var across = Vector3.Cross(Vector3.up, along);
            return at + along * ((file - (Files - 1) * 0.5f) * Square) + across * ((side == 0 ? -1f : 1f) * (Ranks - 1) * 0.5f * Square);
        }

        /// <summary>
        /// Where the board lies: in a corner of a park, along one side of it, on clear grass, away from the railway
        /// and from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 along)
        {
            var rng = new System.Random(seed ^ 0xC4E55);
            at = default;
            along = Vector3.right;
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
                int first = rng.Next(4);
                bool alongX = rng.Next(2) == 0;
                for (int k = 0; k < 4; k++)
                {
                    int corner = (first + k) % 4;
                    var c = park + new Vector3(corner % 2 == 0 ? -13f : 13f, 0f, corner / 2 == 0 ? -13f : 13f);
                    var d = alongX ? Vector3.right : Vector3.forward;
                    if (world.NearRail(c, 14f) || keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), c) < KeepClear))
                        continue;
                    bool clear = true;
                    foreach (float s in new[] { -Files * Square * 0.5f, 0f, Files * Square * 0.5f })
                    {
                        var p = c + d * s;
                        clear &= !World.IsBlocked(p, Ranks * Square * 0.5f + 1.5f) && world.DistrictAt(p) == District.Park && world.TileAt(World.TileOf(p)) == Tile.Lot && !world.IsWater(p, 2f);
                    }
                    if (!clear)
                        continue;
                    at = c;
                    along = d;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at, out _along))
                return;
            world.ClearScenery(_at, Files * Square * 0.5f + 2f);
            var across = Vector3.Cross(Vector3.up, _along);
            var light = Materials.For(Palette.Hex("EDE6D3"));
            var dark = Materials.For(Palette.Hex("4A4F5C"));
            var ivory = Materials.For(Palette.Hex("F7F3E8"));
            var ebony = Materials.For(Palette.Hex("23262E"));
            var gold = Materials.For(Palette.Hex("F2C230"));
            var board = new GameObject("ChessBoard").transform;
            board.SetParent(transform, false);
            // (A park's grass is a kerb above the road: the board lies on it, not under it.)
            board.SetPositionAndRotation(_at + Vector3.up * World.Curb, Quaternion.LookRotation(_along));       // local z runs along the board
            for (int f = 0; f < Files; f++)
                for (int r = 0; r < Ranks; r++)
                    Part(board, PrimitiveType.Cube, new Vector3((r - (Ranks - 1) * 0.5f) * Square, 0.03f, (f - (Files - 1) * 0.5f) * Square), new Vector3(Square, 0.04f, Square),
                        (f + r) % 2 == 0 ? light : dark).GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int side = 0; side < 2; side++)
                for (int f = 0; f < Files; f++)
                {
                    var kind = Rank[f];
                    var p = new Piece { Kind = kind, At = SquareOf(_at, _along, f, side) };
                    p.T = new GameObject(kind.ToString()).transform;
                    p.T.SetParent(transform, false);
                    // Each faces across the board at the other side.
                    p.Stands = Quaternion.LookRotation(across * (side == 0 ? 1f : -1f));
                    p.T.SetPositionAndRotation(p.At + Vector3.up * World.Curb, p.Stands);
                    Build(p.T, kind, side == 0 ? ivory : ebony, gold);
                    _pieces.Add(p);
                }
            Exists = true;
        }

        static void Build(Transform t, Kind kind, Material body, Material trim)
        {
            float h = HeightOf(kind);
            Part(t, PrimitiveType.Cylinder, new Vector3(0f, 0.15f, 0f), new Vector3(1.3f, 0.15f, 1.3f), body);
            Part(t, PrimitiveType.Cylinder, new Vector3(0f, h * 0.4f, 0f), new Vector3(0.75f, h * 0.4f - 0.1f, 0.75f), body);
            Part(t, PrimitiveType.Cylinder, new Vector3(0f, h * 0.72f, 0f), new Vector3(1f, 0.08f, 1f), body);
            switch (kind)
            {
                case Kind.Rook:
                    Part(t, PrimitiveType.Cylinder, new Vector3(0f, h * 0.86f, 0f), new Vector3(1.05f, h * 0.14f, 1.05f), body);
                    foreach (float a in new[] { 0f, 90f, 180f, 270f })
                        Part(t, PrimitiveType.Cube, Quaternion.Euler(0f, a, 0f) * new Vector3(0f, h + 0.1f, 0.4f), new Vector3(0.36f, 0.3f, 0.26f), body);
                    break;
                case Kind.Knight:
                    Part(t, PrimitiveType.Cube, new Vector3(0f, h * 0.84f, 0.1f), new Vector3(0.5f, h * 0.3f, 0.75f), body).transform.localRotation = Quaternion.Euler(-18f, 0f, 0f);
                    Part(t, PrimitiveType.Cube, new Vector3(0f, h * 0.9f, 0.55f), new Vector3(0.42f, 0.36f, 0.7f), body).transform.localRotation = Quaternion.Euler(30f, 0f, 0f);
                    Part(t, PrimitiveType.Cube, new Vector3(0f, h + 0.05f, -0.05f), new Vector3(0.16f, 0.3f, 0.2f), body);
                    break;
                case Kind.Bishop:
                    Part(t, PrimitiveType.Sphere, new Vector3(0f, h * 0.86f, 0f), new Vector3(0.8f, h * 0.3f, 0.8f), body);
                    Part(t, PrimitiveType.Sphere, new Vector3(0f, h + 0.05f, 0f), Vector3.one * 0.26f, trim);
                    break;
                case Kind.Queen:
                    Part(t, PrimitiveType.Sphere, new Vector3(0f, h * 0.84f, 0f), new Vector3(0.85f, h * 0.24f, 0.85f), body);
                    Part(t, PrimitiveType.Cylinder, new Vector3(0f, h * 0.95f, 0f), new Vector3(0.9f, 0.08f, 0.9f), trim);
                    Part(t, PrimitiveType.Sphere, new Vector3(0f, h + 0.08f, 0f), Vector3.one * 0.3f, trim);
                    break;
                default:
                    Part(t, PrimitiveType.Sphere, new Vector3(0f, h * 0.82f, 0f), new Vector3(0.9f, h * 0.22f, 0.9f), body);
                    Part(t, PrimitiveType.Cube, new Vector3(0f, h * 0.99f, 0f), new Vector3(0.16f, 0.7f, 0.16f), trim);
                    Part(t, PrimitiveType.Cube, new Vector3(0f, h * 1.02f, 0f), new Vector3(0.5f, 0.16f, 0.16f), trim);
                    break;
            }
        }

        static GameObject Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void Knock(Piece p, Vector3 way)
        {
            p.Down = 0f;
            _downCount++;
            way = Flat(way).sqrMagnitude > 0.01f ? Flat(way).normalized : Vector3.forward;
            // Over about its foot, to lie flat along the way it was hit.
            p.Lies = Quaternion.AngleAxis(88f, Vector3.Cross(Vector3.up, way)) * p.Stands;
            Sound.Play(Sfx.Thud, p.At, 0.8f, p.Kind == Kind.King ? 0.7f : 1.1f);
            Effects.Dust(p.At, way * 3f);
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? Flat(where.Value - _at).magnitude : float.MaxValue;
            if (away > 120f && _downCount == 0)
                return;
            bool driving = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Speed >= KnockSpeed;
            foreach (var p in _pieces)
            {
                if (p.Down >= 0f)
                {
                    // Going over, lying there, and (much later, with nobody about and nothing parked on it) stood up again.
                    float before = p.Down;
                    p.Down += dt;
                    if (before < FallTime)
                        p.T.rotation = Quaternion.Slerp(p.Stands, p.Lies, Mathf.Clamp01(p.Down / FallTime));
                    else if (p.Down > StandsUpAfter && away > BackWhenAway && !Physics.CheckSphere(p.At + Vector3.up * 1.4f, 1.1f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        p.Down = -1f;
                        _downCount--;
                        p.T.rotation = p.Stands;
                    }
                    continue;
                }
                // (A car hopping right over the top of a piece misses it; one that only clears its foot does not.)
                if (driving && car.Altitude < HeightOf(p.Kind) - 0.3f && Flat(p.At - car.transform.position).sqrMagnitude < Reach * Reach)
                {
                    // Knocked over by the player: on to a police car if one is right beside it, else the way it was hit.
                    PoliceCar under = null;
                    // (Only a police car the piece is tall enough to reach.)
                    float reach = Mathf.Min(PoliceNear, HeightOf(p.Kind) + 1f), best = reach * reach;
                    if (police != null)
                        foreach (var cop in police)
                        {
                            // (One piece to a police car, now and then: the rest of the row falls the way it is hit.)
                            if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet || cop.Lifted > 1f || _hit.TryGetValue(cop, out float again) && Time.time < again)
                                continue;
                            float d = Flat(cop.transform.position - p.At).sqrMagnitude;
                            if (d < best)
                            {
                                best = d;
                                under = cop;
                            }
                        }
                    Knock(p, under != null ? under.transform.position - p.At : car.Velocity);
                    Toppled?.Invoke(p.Kind);
                    if (under != null)
                    {
                        _hit[under] = Time.time + PoliceAgain;
                        under.Disable(StunFor);
                        Effects.Debris(under.transform.position + Vector3.up * 1.4f, Palette.White, 8, Vector3.up * 3f);
                        FellOn?.Invoke(under);
                    }
                    continue;
                }
                // Police cars barge them over too (for nothing).
                if (police == null)
                    continue;
                foreach (var cop in police)
                {
                    if (cop == null || cop.Flies || cop.IsBoat || cop.HeldByMagnet || cop.Lifted > 1f || cop.Speed < KnockSpeed || Flat(p.At - cop.transform.position).sqrMagnitude > Reach * Reach)
                        continue;
                    Knock(p, cop.Velocity);
                    break;
                }
            }
        }
    }
}
