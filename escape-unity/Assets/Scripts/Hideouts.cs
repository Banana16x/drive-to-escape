using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Hideout garages: lock-ups with a striped roller door beside the road. Pull in
    /// with no police car right on your tail and the door rolls down behind you: the
    /// police lose you completely. Each garage hides you once per run (after that the
    /// door stays shut and the sign goes dark).
    /// </summary>
    public class Hideouts : MonoBehaviour
    {
        const int Count = 6;
        const float Spacing = 260f, EnterRadius = 3.2f;
        public const float TailDistance = 22f;      // a cop closer than this sees you go in

        class Hideout
        {
            public Vector3 Door, Inside, Facing;
            public Transform DoorPanel;
            public GameObject Sign;
            public bool Used;
            public float Closing = -1f;
        }

        readonly List<Hideout> _hideouts = new();

        public IEnumerable<Vector3> Positions
        {
            get
            {
                foreach (var h in _hideouts)
                    if (!h.Used)
                        yield return h.Door;
            }
        }

        /// <summary>
        /// Placed from the map's seed (the same map always has them in the same places: other things are told to
        /// keep clear of them, and those must not move between two attempts at one daily).
        /// </summary>
        public void Init(World world, int seed)
        {
            var saved = Random.state;
            Random.InitState(seed ^ 0x041DE007);
            try
            {
                PlaceAll(world);
            }
            finally
            {
                Random.state = saved;
            }
        }

        void PlaceAll(World world)
        {
            var spots = new List<(Vector3 road, Vector3 side)>();
            for (int by = 0; by < World.BlocksPerSide; by++)
            for (int bx = 0; bx < World.BlocksPerSide; bx++)
            {
                var d = world.DistrictAt(World.BlockCenter(bx, by));
                if (d is not (District.Downtown or District.Suburb or District.Industrial))
                    continue;
                var c = World.TileCenter(new Vector2Int(bx * World.Block + 2, by * World.Block));
                spots.Add((c, Vector3.forward));
                spots.Add((c, Vector3.back));
            }
            for (int i = spots.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (spots[i], spots[j]) = (spots[j], spots[i]);
            }
            foreach (var (road, side) in spots)
            {
                if (_hideouts.Count >= Count)
                    break;
                var tile = World.TileOf(road);
                if (world.TileAt(tile) != Tile.Road || world.IsBridge(tile) || world.IsWater(road) || world.NearRail(road, 14f))
                    continue;
                // The garage sits just past the pavement, its door facing the road.
                var inside = road + side * 13.5f;
                var door = road + side * 10.6f;
                if (World.IsBlocked(inside, 3.4f) || world.IsWater(inside) || _hideouts.Exists(h => Vector3.Distance(h.Door, door) < Spacing))
                    continue;
                _hideouts.Add(Build(door, inside, -side));
            }
        }

        Hideout Build(Vector3 door, Vector3 inside, Vector3 facing)
        {
            var root = new GameObject("Hideout").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(inside + Vector3.up * World.Curb, Quaternion.LookRotation(facing));
            var brick = Palette.Hex("8E5A44");
            var roof = Palette.Hex("4A4D57");
            // Walls (left, right, back) and a flat roof; the front is the door.
            Box(root, new Vector3(-3.3f, 2f, 0f), new Vector3(0.6f, 4f, 6.6f), brick);
            Box(root, new Vector3(3.3f, 2f, 0f), new Vector3(0.6f, 4f, 6.6f), brick);
            Box(root, new Vector3(0f, 2f, -3.1f), new Vector3(7.2f, 4f, 0.6f), brick);
            Box(root, new Vector3(0f, 4.2f, 0f), new Vector3(7.6f, 0.4f, 7f), roof);
            Box(root, new Vector3(0f, 4.6f, 3.2f), new Vector3(7.6f, 0.4f, 0.6f), Palette.Hex("F2C230"));    // yellow trim
            // The roller door: hazard-striped, rolled up into the lintel until you're inside.
            var panel = new GameObject("RollerDoor").transform;
            panel.SetParent(root, false);
            panel.localPosition = new Vector3(0f, 4f, 3.2f);
            for (int i = 0; i < 6; i++)
                Box(panel, new Vector3(0f, -0.33f - i * 0.66f, 0f), new Vector3(6f, 0.62f, 0.15f), i % 2 == 0 ? Palette.Hex("C9D1DB") : Palette.Hex("8A8F98"));
            panel.localScale = new Vector3(1f, 0.05f, 1f);                 // rolled up
            // A glowing green "H" sign so it's findable at night.
            var sign = Box(root, new Vector3(0f, 5.4f, 3.2f), new Vector3(1.6f, 0.9f, 0.2f), Palette.Hex("6BFF7A")).gameObject;
            sign.GetComponent<MeshRenderer>().sharedMaterial = Materials.Emissive(Palette.Hex("6BFF7A"), 2f);
            return new Hideout { Door = door, Inside = inside, Facing = facing, DoorPanel = panel, Sign = sign };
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

        /// <summary>
        /// One frame. Returns true when the player has just slipped into an open hideout
        /// unseen (tailed is true when a cop was right behind: then it doesn't work).
        /// </summary>
        public bool Tick(PlayerCar car, float dt, bool police, System.Func<Vector3, float, bool> copWithin, out bool tailed)
        {
            tailed = false;
            bool hid = false;
            foreach (var h in _hideouts)
            {
                if (h.Closing >= 0f)
                {
                    // Door rolls down, waits, then rolls back up to let you out.
                    h.Closing += dt;
                    float down = h.Closing < 0.6f ? h.Closing / 0.6f : h.Closing < 2.6f ? 1f : Mathf.Max(0f, 1f - (h.Closing - 2.6f) / 0.6f);
                    h.DoorPanel.localScale = new Vector3(1f, Mathf.Max(0.05f, down), 1f);
                    if (h.Closing > 3.3f)
                        h.Closing = -1f;
                    continue;
                }
                if (h.Used || car == null || car.Flying || !police)
                    continue;
                var d = car.transform.position - h.Inside;
                d.y = 0f;
                if (d.magnitude > EnterRadius)
                    continue;
                if (copWithin(car.transform.position, TailDistance))
                {
                    tailed = true;
                    continue;
                }
                h.Used = true;
                h.Closing = 0f;
                h.Sign.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Hex("2A2C33"));
                Sound.Play(Sfx.Door, h.Door, 1f, 0.6f);
                hid = true;
            }
            return hid;
        }

        /// <summary>True while the player is parked in a hideout with its door down.</summary>
        public bool Hiding(Vector3 p)
        {
            foreach (var h in _hideouts)
                if (h.Closing >= 0f && h.Closing < 2.6f && Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(h.Inside.x, 0f, h.Inside.z)) < EnterRadius + 1.5f)
                    return true;
            return false;
        }
    }
}
