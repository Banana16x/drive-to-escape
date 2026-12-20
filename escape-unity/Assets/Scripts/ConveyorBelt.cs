using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The conveyor belt: a long rubber belt laid down one side of a street in the industrial estate, its
    /// slats rolling steadily from one end to the other. Drive on to it going its way and it is a free push.
    /// Drive on at the far end and go its whole length against it - it pushes back harder than most engines
    /// pull, so it takes a good run-up - for a prize. It carries police cars along (or holds them back) just the same. Nothing here is solid. Which
    /// street, which side of it and which way the belt runs come from the map seed.
    /// </summary>
    public class ConveyorBelt : MonoBehaviour
    {
        public const int AgainstBonus = 50, Slats = 22;
        public const float Length = 44f, Width = 5f, Aside = 4.5f, BeltSpeed = 9f, Push = 35f, Carries = 40f, RunUp = 100f, PolicePush = 12f, EndZone = 4f, PaysEvery = 30f, KeepClear = 40f, FromStart = 100f;

        Vector3 _at, _dir, _side;       // the middle of the belt, the way it runs, and across it
        readonly Transform[] _slats = new Transform[Slats];
        float _roll, _ready;
        bool _against;

        public bool Exists { get; private set; }
        /// <summary>The middle of the belt, and the way it runs.</summary>
        public Vector3 Position => _at;
        public Vector3 Dir => _dir;
        /// <summary>A run against the belt is under way.</summary>
        public bool Against => _against;
        public int Runs { get; private set; }

        /// <summary>The player has driven the whole belt against it (true: this one pays).</summary>
        public event System.Action<bool> WentAgainst;

        /// <summary>Is a car on the belt? along: how far it is from the middle the way the belt runs; across: how far to the side.</summary>
        public static bool OnBelt(float along, float across) => Mathf.Abs(along) <= Length * 0.5f && Mathf.Abs(across) <= Width * 0.5f;

        /// <summary>Does a car here, going this fast the belt's way (against it: negative), begin a run against it? Only from the end the belt runs to.</summary>
        public static bool Begins(float along, float across, float speedAlong) => OnBelt(along, across) && along > Length * 0.5f - EndZone && speedAlong < -1f;

        /// <summary>Has a car going against it reached the end the belt comes from?</summary>
        public static bool Finished(float along) => along < -Length * 0.5f + 1.5f;

        /// <summary>Where slat k is along the belt (from its middle), the belt having rolled this far.</summary>
        public static float SlatAt(int k, float rolled) => Mathf.Repeat(k * (Length / Slats) + rolled, Length) - Length * 0.5f;

        /// <summary>
        /// Which street: half-way along a straight street with the industrial estate on both sides (not a bridge, not
        /// by the railway or the water), far from the start and from everything in avoid; the belt on one side of the
        /// middle of the road, running one way or the other. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 dir)
        {
            var rng = new System.Random(seed ^ 0xC0BE17);
            at = default;
            dir = Vector3.right;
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
                var along = eastWest ? Vector3.right : Vector3.forward;
                var across = eastWest ? Vector3.forward : Vector3.right;
                float whichSide = rng.Next(2) == 0 ? 1f : -1f, whichWay = rng.Next(2) == 0 ? 1f : -1f;
                if (world.DistrictAt(c + across * 20f) != District.Industrial || world.DistrictAt(c - across * 20f) != District.Industrial || world.NearRail(c, 20f) || world.IsWater(c, 20f)
                    || Vector3.Distance(c, new Vector3(start.x, 0f, start.z)) < FromStart || World.IsBlocked(c, 7f)
                    || world.TileAt(World.TileOf(c + along * (Length * 0.5f))) != Tile.Road || world.TileAt(World.TileOf(c - along * (Length * 0.5f))) != Tile.Road
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < KeepClear))
                    continue;
                // (Going against it takes a run-up: the street must run straight on, on dry land, beyond the end the belt runs
                // to. If it does not that way, the belt runs the other way; if neither, another street.)
                if (!HasRunUp(world, c, along * whichWay))
                {
                    whichWay = -whichWay;
                    if (!HasRunUp(world, c, along * whichWay))
                        continue;
                }
                at = c + across * (whichSide * Aside);
                dir = along * whichWay;
                return true;
            }
            return false;
        }

        /// <summary>Is there straight road, not a bridge, for RunUp metres beyond the end of a belt that runs this way from here?</summary>
        public static bool HasRunUp(World world, Vector3 middle, Vector3 dir)
        {
            for (float s = Length * 0.5f; s <= Length * 0.5f + RunUp; s += World.TileSize * 0.5f)
            {
                var t = World.TileOf(middle + dir * s);
                if (world.TileAt(t) != Tile.Road || world.IsBridge(t))
                    return false;
            }
            return true;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out _at, out _dir))
                return;
            _side = Vector3.Cross(Vector3.up, _dir);
            var rubber = Materials.For(Palette.Hex("2A2D34"));
            var slat = Materials.For(Palette.Hex("5A606C"));
            var rail = Materials.For(Palette.Hex("FFD21F"));
            var steel = Materials.For(Palette.Hex("C9CED6"));
            var root = new GameObject("ConveyorBelt").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(_at, Quaternion.LookRotation(_dir));      // local z: the way the belt runs
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.04f, 0f), new Vector3(Width, 0.06f, Length), rubber, Quaternion.identity);
            foreach (float x in new[] { -1f, 1f })
                Part(root, PrimitiveType.Cube, new Vector3(x * (Width * 0.5f + 0.1f), 0.08f, 0f), new Vector3(0.2f, 0.14f, Length + 0.6f), rail, Quaternion.identity);
            foreach (float z in new[] { -1f, 1f })
                Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.12f, z * (Length * 0.5f + 0.1f)), new Vector3(0.5f, Width * 0.5f + 0.2f, 0.5f), steel, Quaternion.Euler(0f, 0f, 90f));
            // The slats: lighter bars across the belt, each an arrowhead pointing the way it runs, that roll along it and come round again.
            for (int k = 0; k < Slats; k++)
            {
                var s = new GameObject("Slat").transform;
                s.SetParent(root, false);
                foreach (float x in new[] { -1f, 1f })
                    Part(s, PrimitiveType.Cube, new Vector3(x * Width * 0.22f, 0f, 0f), new Vector3(Width * 0.5f, 0.02f, 0.35f), slat, Quaternion.Euler(0f, x * 24f, 0f));
                _slats[k] = s;
            }
            Exists = true;
            Show();
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void Show()
        {
            for (int k = 0; k < Slats; k++)
                _slats[k].localPosition = new Vector3(0f, 0.085f, SlatAt(k, _roll));
        }

        /// <summary>The run is over: no run against the belt half counted.</summary>
        public void Clear()
        {
            _against = false;
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            if (where.HasValue && Flat(where.Value - _at).sqrMagnitude < 170f * 170f)
            {
                _roll = Mathf.Repeat(_roll + BeltSpeed * dt, Length);
                Show();
            }
            // Police cars on it are carried along, or held back, like anything else.
            if (police != null)
                foreach (var cop in police)
                {
                    if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet)
                        continue;
                    var r = cop.transform.position - _at;
                    if (OnBelt(Vector3.Dot(r, _dir), Vector3.Dot(r, _side)))
                        cop.Rb.linearVelocity += _dir * (PolicePush * dt);
                }
            if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.Hopping)
            {
                _against = false;
                return;
            }
            var rel = car.transform.position - _at;
            float along = Vector3.Dot(rel, _dir), across = Vector3.Dot(rel, _side);
            if (!OnBelt(along, across))
            {
                _against = false;
                return;
            }
            // On the belt: pushed the way it runs - harder than most engines pull, so going against it takes a run-up -
            // though not past the speed it carries things at.
            float speedAlong = Vector3.Dot(car.Velocity, _dir);
            if (speedAlong < Carries)
                car.Rb.linearVelocity += _dir * Mathf.Min(Push * dt, Carries - speedAlong);
            if (!_against)
            {
                _against = Begins(along, across, speedAlong);
                return;
            }
            if (!Finished(along))
                return;
            // The whole length against it.
            _against = false;
            Runs++;
            bool pays = Time.time >= _ready;
            if (pays)
                _ready = Time.time + PaysEvery;
            Sound.Play(Sfx.Note, _at - _dir * (Length * 0.5f), 1f, 1.6f);
            WentAgainst?.Invoke(pays);
        }
    }
}
