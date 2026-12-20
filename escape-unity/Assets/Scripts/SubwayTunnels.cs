using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Two subway tunnel mouths in town, a long way apart: a concrete portal beside the road with a dark
    /// ramp inside and a blue sign over it. Drive into one and you come out of the other, rolling. The
    /// police lose sight of you (they go and look where you went in). It works both ways, as often as
    /// you like; the portals re-arm once you have driven clear of where you came out. Seeded.
    /// </summary>
    public class SubwayTunnels : MonoBehaviour
    {
        public const float MinApart = 300f, EnterRadius = 2.6f, ExitSpeed = 12f, ClearToRearm = 9f;
        public const int FirstRideBonus = 50;
        const float Setback = 13.5f;

        class Portal
        {
            public Vector3 Inside, Road, Out;       // where a car sits inside; the road in front; the way out (unit, towards the road)
        }

        readonly List<Portal> _portals = new();
        bool _armed = true;

        public bool Exists => _portals.Count == 2;
        public IEnumerable<Vector3> Positions { get { foreach (var p in _portals) yield return p.Inside; } }
        public int Rides { get; private set; }
        public Vector3 Inside(int i) => _portals[i].Inside;
        public Vector3 Road(int i) => _portals[i].Road;

        /// <summary>The player has gone through: where they went in, where they came out, and whether it is the first ride this run.</summary>
        public event System.Action<Vector3, Vector3, bool> Travelled;

        /// <summary>
        /// Where the two mouths go: beside the middle of a block's street in town (downtown or the suburbs), set back
        /// past the pavement like a lock-up, on clear ground, far apart, and clear of everything in avoid.
        /// road: the middle of the street in front. side: from the road to the portal. Empty unless there is room for both. Seeded.
        /// </summary>
        public static List<(Vector3 road, Vector3 side)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x5AB3A701);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var spots = new List<(Vector3 road, Vector3 side)>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var tile = new Vector2Int(bx * World.Block + 2, by * World.Block);
                    if (tile.x >= World.MapTiles || tile.y >= World.MapTiles)
                        continue;
                    var c = World.TileCenter(tile);
                    if (world.TileAt(tile) != Tile.Road || world.IsBridge(tile) || world.IsWater(c) || world.NearRail(c, 18f) || Vector3.Distance(c, start) < 60f)
                        continue;
                    foreach (var side in new[] { Vector3.forward, Vector3.back })
                    {
                        var inside = c + side * Setback;
                        if (world.DistrictAt(inside) is not (District.Downtown or District.Suburb))
                            continue;
                        if (World.IsBlocked(inside, 4.2f) || world.IsWater(inside, 4f)
                            || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), inside) < 26f))
                            continue;
                        spots.Add((c, side));
                    }
                }
            for (int i = spots.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (spots[i], spots[j]) = (spots[j], spots[i]);
            }
            // The first spot, and the first after it that is far enough away.
            foreach (var a in spots)
                foreach (var b in spots)
                    if (Vector3.Distance(a.road, b.road) >= MinApart)
                        return new List<(Vector3, Vector3)> { a, b };
            return new List<(Vector3, Vector3)>();
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            foreach (var (road, side) in Place(world, seed, start, avoid))
            {
                var portal = new Portal { Road = road, Inside = road + side * Setback, Out = -side };
                world.ClearScenery(portal.Inside, 6f);
                Build(portal);
                _portals.Add(portal);
            }
        }

        void Build(Portal p)
        {
            var root = new GameObject("SubwayPortal");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(p.Inside + Vector3.up * World.Curb, Quaternion.LookRotation(p.Out));
            root.layer = World.WallLayer;
            var concrete = Palette.Hex("9A9EA8");
            var darkConcrete = Palette.Hex("6E727C");
            var black = Palette.Hex("0E0F13");
            var blue = Palette.Hex("2F6FD8");
            // Side walls, a back wall and a roof (all solid: the only way in is the mouth, which faces the road).
            Wall(root, new Vector3(-3.5f, 2.1f, 0f), new Vector3(0.7f, 4.2f, 7f), concrete);
            Wall(root, new Vector3(3.5f, 2.1f, 0f), new Vector3(0.7f, 4.2f, 7f), concrete);
            Wall(root, new Vector3(0f, 2.1f, -3.3f), new Vector3(7.7f, 4.2f, 0.7f), concrete);
            Box(root, new Vector3(0f, 4.4f, 0f), new Vector3(8f, 0.5f, 7.4f), darkConcrete);
            // Inside: a black floor sloping away into the dark, and the back wall painted out.
            Box(root, new Vector3(0f, 0.05f, -0.2f), new Vector3(6.2f, 0.06f, 6.2f), black).localRotation = Quaternion.Euler(-4f, 0f, 0f);
            Box(root, new Vector3(0f, 2f, -2.9f), new Vector3(6.2f, 4f, 0.1f), black);
            // The lintel, a blue sign with a white bar, and yellow kerb marks leading in.
            Box(root, new Vector3(0f, 4.2f, 3.4f), new Vector3(8f, 0.9f, 0.5f), darkConcrete);
            var sign = Box(root, new Vector3(0f, 5.5f, 3.4f), new Vector3(2.2f, 2.2f, 0.25f), blue);
            sign.GetComponent<MeshRenderer>().sharedMaterial = Materials.Emissive(blue, 1.6f);
            Box(root, new Vector3(0f, 5.5f, 3.56f), new Vector3(2.8f, 0.5f, 0.1f), Palette.White);
            foreach (float x in new[] { -1f, 1f })
                Box(root, new Vector3(x * 3f, 0.04f, 5f), new Vector3(0.35f, 0.05f, 3f), Palette.Hex("F2C230"));
        }

        static Transform Box(Transform parent, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
            return go.transform;
        }

        static void Wall(GameObject root, Vector3 pos, Vector3 size, Color c)
        {
            Box(root.transform, pos, size, c);
            var box = root.AddComponent<BoxCollider>();
            box.center = pos;
            box.size = size;
        }

        static Transform Box(GameObject root, Vector3 pos, Vector3 size, Color c) => Box(root.transform, pos, size, c);

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        public void Tick(float dt, PlayerCar car)
        {
            if (!Exists || car == null)
                return;
            var pos = car.transform.position;
            if (!_armed)
            {
                // Out of the mouth you came out of (and not in the other one): ready again.
                if (Flat(pos, _portals[0].Inside) > ClearToRearm && Flat(pos, _portals[1].Inside) > ClearToRearm)
                    _armed = true;
                return;
            }
            if (car.Flying || car.Hopping || car.Hidden || car.IsBoatHull)
                return;
            for (int i = 0; i < 2; i++)
            {
                var from = _portals[i];
                if (Flat(pos, from.Inside) > EnterRadius)
                    continue;
                var to = _portals[1 - i];
                _armed = false;
                Rides++;
                Effects.Dust(from.Inside, Vector3.up);
                car.Teleport(new Vector3(to.Inside.x, pos.y, to.Inside.z), Quaternion.LookRotation(to.Out));
                car.Rb.linearVelocity = to.Out * ExitSpeed;
                Effects.Dust(to.Inside + to.Out * 3f, to.Out * 4f);
                Sound.Play(Sfx.Portal, null, 0.8f, 0.7f);
                Travelled?.Invoke(from.Inside, to.Inside, Rides == 1);
                return;
            }
        }
    }
}
