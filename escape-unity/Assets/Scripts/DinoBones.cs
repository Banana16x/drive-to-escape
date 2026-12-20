using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The dinosaur bones: a great skeleton lying half out of the sand beside a desert road - a skull as big as
    /// a van with its jaws open at one end, a tunnel of ribs arching over from the backbone, the tail trailing
    /// off at the other. Drive in through the jaws and out along the ribcage (or the other way) for a prize.
    /// Go in by the jaws with the police behind and the skull snaps shut on the first police car to follow.
    /// Nothing here is solid - it is a prize for driving straight and true. Where it lies comes from the map
    /// seed.
    /// </summary>
    public class DinoBones : MonoBehaviour
    {
        public const int ThroughBonus = 90, ChompBonus = 50, Ribs = 10;
        public const float Back = 15f, HalfLong = 11f, HalfWide = 3.2f, SkullLong = 6f, RibHigh = 5f, RibWide = 3.7f, MinSpeed = 8f, PaysEvery = 30f, SnapArmedFor = 6f, JawOpen = 28f,
            SnapTime = 0.12f, ShutFor = 1.6f, StunFor = 3f, KeepClear = 34f;

        Vector3 _at, _along, _side;
        Transform _skullTop;
        float _lastAlong = float.NaN, _enteredFrom, _ready, _armedUntil = -99f, _snap = -1f;       // _snap: seconds since the jaws snapped (< 0: open)
        PoliceCar _caught;

        public bool Exists { get; private set; }
        /// <summary>The middle of the ribcage.</summary>
        public Vector3 Position => _at;
        /// <summary>The way it lies: from the skull towards the tail.</summary>
        public Vector3 Along => _along;
        /// <summary>Where the jaws are.</summary>
        public Vector3 Jaws => _at - _along * (HalfLong + SkullLong * 0.5f);
        public int Runs { get; private set; }
        public int Chomps { get; private set; }
        public bool JawsShut => _snap >= 0f && _snap < SnapTime + ShutFor;
        /// <summary>The jaws are waiting for a police car (the player has just gone in by them).</summary>
        public bool Armed => Time.time < _armedUntil;

        /// <summary>The player has driven right through (true: this one pays; true: went in by the jaws).</summary>
        public event System.Action<bool, bool> Through;
        /// <summary>The skull has snapped shut on this police car.</summary>
        public event System.Action<PoliceCar> Chomped;

        /// <summary>Is a point this far along the skeleton from its middle, and this far across, inside the ribcage?</summary>
        public static bool Inside(float along, float across) => Mathf.Abs(along) < HalfLong && Mathf.Abs(across) < HalfWide;

        /// <summary>Is a point between the jaws?</summary>
        public static bool InJaws(float along, float across) => along < -HalfLong && along > -HalfLong - SkullLong && Mathf.Abs(across) < HalfWide;

        /// <summary>How far open the jaws are (degrees), this long after they snapped.</summary>
        public static float JawAt(float sinceSnap) =>
            sinceSnap < 0f ? JawOpen : sinceSnap < SnapTime ? Mathf.Lerp(JawOpen, 0f, sinceSnap / SnapTime) : sinceSnap < SnapTime + ShutFor ? 0f
            : Mathf.Lerp(0f, JawOpen, Mathf.Clamp01((sinceSnap - SnapTime - ShutFor) / 0.8f));

        /// <summary>Where a point on a rib is: this far (0 at the backbone, 1 at the ground) down one side.</summary>
        public static Vector2 RibPoint(float down) => new Vector2(Mathf.Sin(down * Mathf.PI * 0.5f) * RibWide, Mathf.Cos(down * Mathf.PI * 0.5f) * RibHigh);

        /// <summary>
        /// Where it lies: on open desert, Back metres from the middle of a straight desert road and lying along it,
        /// clear ground for its whole length and a run-in at each end, far from the start and from everything in avoid.
        /// Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 along)
        {
            var rng = new System.Random(seed ^ 0xD1205);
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
                bool eastWest = t.y % World.Block == 0;
                var c = World.TileCenter(t);
                var d = (eastWest ? Vector3.right : Vector3.forward) * (rng.Next(2) == 0 ? -1f : 1f);
                var side = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                var p = c + side * Back;
                p.y = 0f;
                if (world.IsAirport(p) || world.NearRail(p, 16f) || Vector3.Distance(p, start) < 100f || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), p) < KeepClear))
                    continue;
                bool clear = true;
                foreach (float s in new[] { -HalfLong - SkullLong - 3f, -HalfLong, -HalfLong * 0.5f, 0f, HalfLong * 0.5f, HalfLong, HalfLong + 6f })
                    clear = clear && world.DistrictAt(p + d * s) == District.Desert && world.TileAt(World.TileOf(p + d * s)) == Tile.Lot && !World.IsBlocked(p + d * s, RibWide + 2f)
                            && !world.IsWater(p + d * s, 3f);
                if (!clear)
                    continue;
                at = p;
                along = d;
                return true;
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out _at, out _along))
                return;
            _side = Vector3.Cross(Vector3.up, _along);
            world.ClearScenery(_at, HalfLong + SkullLong + 4f);
            var bone = Materials.For(Palette.Hex("FBF8EE"));
            var shade = Materials.For(Palette.Hex("D9D2BC"));
            var dark = Materials.For(Palette.Hex("2A2622"));
            var root = new GameObject("DinoBones").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(_at + Vector3.up * World.LotGround, Quaternion.LookRotation(_along));       // local z runs from the skull to the tail
            // The backbone along the top, and the ribs arching down from it to the sand each side.
            for (int v = 0; v <= Ribs * 2; v++)
                Part(root, PrimitiveType.Cube, new Vector3(0f, RibHigh + 0.1f, -HalfLong + v * (HalfLong / Ribs)), new Vector3(0.9f, 0.7f, 0.8f), v % 2 == 0 ? bone : shade, Quaternion.identity);
            const int pieces = 5;
            for (int r = 0; r < Ribs; r++)
            {
                float z = -HalfLong + (r + 0.5f) * (HalfLong * 2f / Ribs);
                foreach (float x in new[] { -1f, 1f })
                    for (int k = 0; k < pieces; k++)
                    {
                        var a = RibPoint(k / (float)pieces);
                        var b = RibPoint((k + 1) / (float)pieces);
                        var mid = (a + b) * 0.5f;
                        float tilt = Mathf.Atan2(b.x - a.x, a.y - b.y) * Mathf.Rad2Deg;       // how far this piece leans out from straight down
                        Part(root, PrimitiveType.Cube, new Vector3(x * mid.x, mid.y, z), new Vector3(0.42f, (b - a).magnitude + 0.1f, 0.5f), bone, Quaternion.Euler(0f, 0f, x * tilt));
                    }
            }
            // The tail: vertebrae getting smaller, sinking into the sand.
            for (int v = 0; v < 9; v++)
            {
                float k = v / 8f;
                Part(root, PrimitiveType.Cube, new Vector3(Mathf.Sin(k * 1.6f) * 2.2f, Mathf.Lerp(RibHigh - 0.3f, 0.3f, k), HalfLong + 1f + v * 1.25f), Vector3.one * Mathf.Lerp(0.85f, 0.35f, k), v % 2 == 0 ? bone : shade,
                    Quaternion.Euler(k * 30f, k * 40f, 0f));
            }
            // The lower jaw: two long bars on the sand with teeth, room for a car between them.
            float sz = -HalfLong - SkullLong * 0.5f;
            foreach (float x in new[] { -1f, 1f })
            {
                Part(root, PrimitiveType.Cube, new Vector3(x * (HalfWide + 0.5f), 0.45f, sz), new Vector3(0.9f, 0.9f, SkullLong), bone, Quaternion.identity);
                for (int t = 0; t < 5; t++)
                    Part(root, PrimitiveType.Cube, new Vector3(x * (HalfWide + 0.35f), 1.2f, sz - SkullLong * 0.4f + t * 1.15f), new Vector3(0.36f, 0.7f, 0.36f), bone, Quaternion.Euler(0f, 0f, x * 8f));
            }
            // The top of the skull: hinged at the back, so that the whole thing lifts to open and drops to bite.
            _skullTop = new GameObject("SkullTop").transform;
            _skullTop.SetParent(root, false);
            _skullTop.localPosition = new Vector3(0f, 2.3f, -HalfLong + 0.2f);       // (low enough that, shut, its teeth come down on a car's roof)
            Part(_skullTop, PrimitiveType.Cube, new Vector3(0f, 1.3f, -SkullLong * 0.5f), new Vector3(HalfWide * 2f + 1.8f, 2.2f, SkullLong), bone, Quaternion.identity);
            Part(_skullTop, PrimitiveType.Cube, new Vector3(0f, 0.5f, -SkullLong * 0.95f), new Vector3(HalfWide * 2f + 0.6f, 1.2f, 1.6f), shade, Quaternion.identity);       // the snout
            foreach (float x in new[] { -1f, 1f })
            {
                Part(_skullTop, PrimitiveType.Sphere, new Vector3(x * (HalfWide + 0.75f), 1.6f, -SkullLong * 0.3f), new Vector3(0.5f, 1.2f, 1.4f), dark, Quaternion.identity);       // an eye socket
                for (int t = 0; t < 5; t++)
                    Part(_skullTop, PrimitiveType.Cube, new Vector3(x * (HalfWide + 0.35f), -0.2f, -SkullLong * 0.9f + t * 1.15f), new Vector3(0.36f, 0.8f, 0.36f), bone, Quaternion.Euler(0f, 0f, x * -8f));
            }
            Exists = true;
            Gape();
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        /// <summary>The top of the skull at its angle (hinged at the back: its snout - towards local -z - up).</summary>
        void Gape() => _skullTop.localRotation = Quaternion.Euler(JawAt(_snap), 0f, 0f);

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police)
        {
            if (!Exists)
                return;
            // The jaws: shut on something, then slowly open again.
            if (_snap >= 0f)
            {
                _snap += dt;
                if (_snap > SnapTime + ShutFor + 0.8f)
                    _snap = -1f;
                Gape();
            }
            // Armed, and a police car has followed the player in between them: snap.
            if (Armed && _snap < 0f && police != null)
                foreach (var cop in police)
                {
                    // (Not one that is stopped already - bitten a moment ago, or stalled by something else: no second helping.)
                    if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet || cop.Disabled)
                        continue;
                    var rel = cop.transform.position - _at;
                    if (!InJaws(Vector3.Dot(rel, _along), Vector3.Dot(rel, _side)))
                        continue;
                    _snap = 0f;
                    _armedUntil = -99f;
                    Chomps++;
                    cop.Disable(StunFor);
                    Sound.Play(Sfx.ImpactHeavy, Jaws, 1f, 0.7f);
                    Effects.Dust(Jaws, Vector3.up * 3f);
                    Effects.Shake(0.5f);
                    Chomped?.Invoke(cop);
                    break;
                }
            // The player: in at one end, out at the other, never out through the ribs.
            if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.Hopping)
            {
                _lastAlong = float.NaN;
                _enteredFrom = 0f;
                return;
            }
            var at = car.transform.position - _at;
            float along = Vector3.Dot(at, _along), across = Vector3.Dot(at, _side);
            bool inside = Inside(along, across);
            if (!float.IsNaN(_lastAlong))
            {
                bool was = Mathf.Abs(_lastAlong) < HalfLong;
                if (inside && !was)
                {
                    _enteredFrom = Mathf.Sign(_lastAlong);            // in at this end (-1: by the jaws)
                    if (_enteredFrom < 0f && car.Speed >= MinSpeed && _snap < 0f)
                        _armedUntil = Time.time + SnapArmedFor;       // the jaws are waiting for whoever comes next
                }
                else if (!inside && was && _enteredFrom != 0f)
                {
                    // (Out past the far end - not out through the ribs half way along.)
                    if (Mathf.Abs(along) >= HalfLong && Mathf.Abs(across) < HalfWide + 0.6f && Mathf.Sign(along) == -_enteredFrom && car.Speed >= MinSpeed)
                    {
                        bool pays = Time.time >= _ready;
                        if (pays)
                            _ready = Time.time + PaysEvery;
                        Runs++;
                        Sound.Play(Sfx.Whoosh, car.transform.position, 0.8f, 0.9f);
                        Effects.Dust(car.transform.position, car.Velocity * 0.3f);
                        Through?.Invoke(pays, _enteredFrom < 0f);
                    }
                    _enteredFrom = 0f;
                }
            }
            _lastAlong = Mathf.Abs(across) < HalfWide + 4f && Mathf.Abs(along) < HalfLong + 30f ? along : float.NaN;
            if (float.IsNaN(_lastAlong))
                _enteredFrom = 0f;
        }
    }
}
