using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The drive-in burger bar: a little diner beside a suburban street with a giant burger turning on its
    /// roof, a server at the kerb with a bag held out, and a yellow box painted on the kerb lane in front.
    /// Roll through the box slowly enough to take the bag and it is one heart back (or a few points, if the
    /// car has all its hearts) - once a run. Go through flat out and the server just watches you go by: with
    /// the police behind, slowing down is the price. Where it stands comes from the map seed.
    /// </summary>
    public class BurgerBar : MonoBehaviour
    {
        public const int FullBonus = 50;
        public const float MaxSpeed = 12f, BayOut = 5.6f, BayHalfLong = 4f, BayHalfWide = 2f, DinerOut = 13.5f, KerbOut = 8.7f;

        Vector3 _at, _along, _side;
        Transform _burger, _bag;
        VoxelPerson _server;
        float _nag;
        bool _was;

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        public Vector3 Direction => _along;
        public Vector3 Side => _side;
        /// <summary>The middle of the yellow box.</summary>
        public Vector3 Bay => _at + _side * BayOut;
        public bool Served { get; private set; }

        /// <summary>The bag has been handed over (true: it was worth a heart; false: the car had them all).</summary>
        public event System.Action<bool> Handed;
        /// <summary>The player went through the box too fast to be served.</summary>
        public event System.Action TooFast;

        /// <summary>Is a car this far along and across from the middle of the road, at this speed, in the box and slow enough to be served?</summary>
        public static bool InBay(float along, float across) => Mathf.Abs(along) < BayHalfLong && Mathf.Abs(across - BayOut) < BayHalfWide;

        /// <summary>
        /// Where it stands: beside a straight suburban street (houses on that side, not a junction or a bridge, not by
        /// the railway), with clear ground for the diner, far from the start and from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 along, out Vector3 side)
        {
            var rng = new System.Random(seed ^ 0xB06E2);
            at = default;
            along = Vector3.right;
            side = Vector3.forward;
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
                    if (world.NearRail(c, 20f) || Vector3.Distance(c, start) < 80f || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 36f))
                        continue;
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
                c.y = 0f;
                var s = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                if (world.DistrictAt(c + s * 20f) != District.Suburb || World.IsBlocked(c + s * DinerOut, 4.6f) || World.IsBlocked(c + s * KerbOut, 1f))
                    continue;
                at = c;
                along = eastWest ? Vector3.right : Vector3.forward;
                side = s;
                return true;
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out _at, out _along, out _side))
                return;
            world.ClearScenery(_at + _side * 12f, 7f);
            var cream = Materials.For(Palette.Hex("F4EBD0"));
            var red = Materials.For(Palette.Hex("D8322A"));
            var dark = Materials.For(Palette.Hex("2A2D34"));
            var bun = Materials.For(Palette.Hex("D9A441"));
            var patty = Materials.For(Palette.Hex("5A3420"));
            var cheese = Materials.For(Palette.Hex("F2C230"));
            var lettuce = Materials.For(Palette.Hex("5FBF4A"));
            var paint = Materials.For(Palette.Hex("FFE04A"));
            // The diner (solid): local z points from it out towards the road.
            var diner = new GameObject("BurgerBar").transform;
            diner.SetParent(transform, false);
            diner.SetPositionAndRotation(_at + _side * DinerOut + Vector3.up * World.Curb, Quaternion.LookRotation(-_side));
            Part(diner, PrimitiveType.Cube, new Vector3(0f, 1.7f, 0f), new Vector3(7f, 3.4f, 5f), cream);
            Part(diner, PrimitiveType.Cube, new Vector3(0f, 2.9f, 0f), new Vector3(7.06f, 0.5f, 5.06f), red);
            Part(diner, PrimitiveType.Cube, new Vector3(0f, 3.5f, 0.4f), new Vector3(7.6f, 0.2f, 6.2f), red);
            Part(diner, PrimitiveType.Cube, new Vector3(0f, 1.7f, 2.52f), new Vector3(2.6f, 1.2f, 0.06f), dark);          // the hatch
            var box = diner.gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.7f, 0f);
            box.size = new Vector3(7f, 3.4f, 5f);
            // The giant burger on the roof, turning.
            _burger = new GameObject("GiantBurger").transform;
            _burger.SetParent(diner, false);
            _burger.localPosition = new Vector3(0f, 3.7f, 0f);
            Part(_burger, PrimitiveType.Cylinder, new Vector3(0f, 0.35f, 0f), new Vector3(3.8f, 0.35f, 3.8f), bun);
            Part(_burger, PrimitiveType.Cylinder, new Vector3(0f, 0.95f, 0f), new Vector3(4f, 0.28f, 4f), patty);
            Part(_burger, PrimitiveType.Cube, new Vector3(0f, 1.28f, 0f), new Vector3(3.4f, 0.1f, 3.4f), cheese).localRotation = Quaternion.Euler(0f, 45f, 0f);
            Part(_burger, PrimitiveType.Cylinder, new Vector3(0f, 1.45f, 0f), new Vector3(4.2f, 0.1f, 4.2f), lettuce);
            Part(_burger, PrimitiveType.Sphere, new Vector3(0f, 1.75f, 0f), new Vector3(3.8f, 1.9f, 3.8f), bun);
            // The box on the kerb lane.
            var bay = new GameObject("BurgerBay").transform;
            bay.SetParent(transform, false);
            bay.SetPositionAndRotation(Bay + Vector3.up * 0.035f, Quaternion.LookRotation(_along));
            foreach (float x in new[] { -1f, 1f })
                Part(bay, PrimitiveType.Cube, new Vector3(x * BayHalfWide, 0f, 0f), new Vector3(0.25f, 0.02f, BayHalfLong * 2f), paint);
            foreach (float z in new[] { -1f, 1f })
                Part(bay, PrimitiveType.Cube, new Vector3(0f, 0f, z * BayHalfLong), new Vector3(BayHalfWide * 2f + 0.25f, 0.02f, 0.25f), paint);
            // The server at the kerb, a bag held out.
            var go = new GameObject("BurgerServer");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(_at + _side * KerbOut + Vector3.up * World.Curb, Quaternion.LookRotation(-_side));
            _server = go.AddComponent<VoxelPerson>();
            var o = Pedestrian.RandomOutfit();
            _server.Build(Palette.Hex("D8322A"), Palette.White, Palette.Hex("2A2D34"), false, o.skin, o.hair);
            _bag = Part(go.transform, PrimitiveType.Cube, new Vector3(0.3f, 1.25f, 0.55f), new Vector3(0.5f, 0.6f, 0.36f), Materials.For(Palette.Hex("B98A50")));
            Exists = true;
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

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            bool near = where.HasValue && new Vector2(where.Value.x - _at.x, where.Value.z - _at.z).sqrMagnitude < 150f * 150f;
            if (near)
            {
                _burger.Rotate(0f, 25f * dt, 0f, Space.Self);
                _server.Talking = !Served;
                _server.Animate(0f, dt);
            }
            bool inBay = false;
            if (car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 0.6f)
            {
                var rel = car.transform.position - _at;
                inBay = InBay(Vector3.Dot(rel, _along), Vector3.Dot(rel, _side));
            }
            if (inBay && !Served)
            {
                if (car.Speed <= MaxSpeed)
                {
                    // Handed in through the window as the car rolls by.
                    Served = true;
                    _bag.gameObject.SetActive(false);
                    bool worthAHeart = car.Health < car.MaxHearts - 0.01f;
                    if (worthAHeart)
                        car.Heal(1f);
                    Sound.Play(Sfx.Heart, null, 0.9f);
                    Effects.Sparkle(car.transform.position + Vector3.up, Palette.Hex("F2C230"), 14, 3f, Vector3.up * 3f);
                    Handed?.Invoke(worthAHeart);
                }
                else if (!_was && Time.time >= _nag)
                {
                    _nag = Time.time + 8f;
                    TooFast?.Invoke();
                }
            }
            _was = inBay;
        }
    }
}
