using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Car washes: one drive-through gantry over the road in each kind of district.
    /// Drive under one and the brushes spin and the suds fly: any fire is put out,
    /// a heart comes back, and in the foam the police lose a star and track of you
    /// for a moment. Each wash works once per run (then it shows CLOSED).
    /// </summary>
    public class CarWashes : MonoBehaviour
    {
        const float HalfLength = 3.2f, HalfWidth = 7.4f;

        class Wash
        {
            public Vector3 Centre, Along;
            public Transform[] Brushes;
            public GameObject OpenSign, ClosedSign;
            public bool Used;
            public float Spin;
        }

        readonly List<Wash> _washes = new();

        public IEnumerable<Vector3> Positions
        {
            get
            {
                foreach (var w in _washes)
                    if (!w.Used)
                        yield return w.Centre;
            }
        }

        /// <summary>avoid: things the map seed has laid on the streets (the washes go where chance puts them, so they give way).</summary>
        public void Init(World world, IEnumerable<Vector3> avoid = null)
        {
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            foreach (District d in System.Enum.GetValues(typeof(District)))
            {
                if (d == District.Water)
                    continue;
                var spots = new List<(Vector3, Vector3)>();
                for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    if (world.DistrictAt(World.BlockCenter(bx, by)) != d)
                        continue;
                    spots.Add((World.TileCenter(new Vector2Int(bx * World.Block + 1, by * World.Block)), Vector3.right));
                    spots.Add((World.TileCenter(new Vector2Int(bx * World.Block, by * World.Block + 1)), Vector3.forward));
                }
                for (int i = spots.Count - 1; i > 0; i--)
                {
                    int j = Random.Range(0, i + 1);
                    (spots[i], spots[j]) = (spots[j], spots[i]);
                }
                foreach (var (c, along) in spots)
                {
                    var tile = World.TileOf(c);
                    if (world.TileAt(tile) != Tile.Road || world.IsBridge(tile) || world.IsWater(c) || world.NearRail(c, 12f)
                        || Vector3.Distance(c, world.SpawnPosition) < 40f || World.IsBlocked(c, 1f)
                        || keep.Exists(k => new Vector2(k.x - c.x, k.z - c.z).sqrMagnitude < 30f * 30f))
                        continue;
                    _washes.Add(Build(c, along));
                    break;
                }
            }
        }

        Wash Build(Vector3 c, Vector3 along)
        {
            var root = new GameObject("CarWash").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(c, Quaternion.LookRotation(along));
            var frame = Palette.Hex("2F8FD8");
            var white = Palette.White;
            // Two pillars at the road edges and a deep roof across, high enough for a bus.
            foreach (float x in new[] { -HalfWidth - 0.4f, HalfWidth + 0.4f })
                Box(root, new Vector3(x, 2.6f, 0f), new Vector3(0.7f, 5.2f, HalfLength * 2f), frame);
            Box(root, new Vector3(0f, 5.5f, 0f), new Vector3(HalfWidth * 2f + 1.6f, 0.7f, HalfLength * 2f + 0.4f), frame);
            Box(root, new Vector3(0f, 5.95f, 0f), new Vector3(HalfWidth * 2f + 1.6f, 0.2f, HalfLength * 2f + 0.4f), white);
            // Striped curtain flaps along both openings.
            for (float x = -HalfWidth + 0.5f; x <= HalfWidth - 0.5f; x += 1f)
                foreach (float z in new[] { -HalfLength + 0.2f, HalfLength - 0.2f })
                    Box(root, new Vector3(x, 4.65f, z), new Vector3(0.6f, 1f, 0.08f), (Mathf.RoundToInt(x) & 1) == 0 ? frame : white);
            // Spinning brushes: two tall ones at the sides, one long roller overhead.
            var brushes = new List<Transform>();
            foreach (float x in new[] { -HalfWidth + 0.9f, HalfWidth - 0.9f })
                brushes.Add(Brush(root, new Vector3(x, 2.4f, 0f), new Vector3(1.1f, 2.2f, 1.1f), Quaternion.identity));
            brushes.Add(Brush(root, new Vector3(0f, 4.4f, 0f), new Vector3(1.1f, HalfWidth - 1.5f, 1.1f), Quaternion.Euler(0f, 0f, 90f)));
            // OPEN / CLOSED light boxes on the roof.
            var open = Box(root, new Vector3(0f, 6.6f, 0f), new Vector3(4f, 1f, 0.4f), Palette.Hex("6BFF7A")).gameObject;
            var closed = Box(root, new Vector3(0f, 6.6f, 0f), new Vector3(4f, 1f, 0.4f), Palette.Hex("E2483C")).gameObject;
            closed.SetActive(false);
            return new Wash { Centre = c, Along = along, Brushes = brushes.ToArray(), OpenSign = open, ClosedSign = closed };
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

        static Transform Brush(Transform parent, Vector3 pos, Vector3 size, Quaternion rot)
        {
            var pivot = new GameObject("Brush").transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = pos;
            pivot.localRotation = rot;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(pivot, false);
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Hex("4AA8FF"));
            // Bristle stripes so the spin shows.
            foreach (float a in new[] { 0f, 90f })
            {
                var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(stripe.GetComponent<Collider>());
                stripe.transform.SetParent(pivot, false);
                stripe.transform.localRotation = Quaternion.Euler(0f, a, 0f);
                stripe.transform.localScale = new Vector3(size.x * 1.08f, size.y * 1.9f, 0.18f);
                stripe.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.White);
            }
            return pivot;
        }

        /// <summary>One frame. Returns true when the car has just gone through an open wash.</summary>
        public bool Tick(PlayerCar car, float dt)
        {
            bool washed = false;
            foreach (var w in _washes)
            {
                w.Spin = Mathf.MoveTowards(w.Spin, 0f, dt * 0.5f);
                if (w.Spin > 0f)
                    foreach (var b in w.Brushes)
                        b.Rotate(0f, 900f * w.Spin * dt, 0f, Space.Self);
                if (w.Used || car == null || car.Flying)
                    continue;
                var d = car.transform.position - w.Centre;
                var across = Vector3.Cross(Vector3.up, w.Along);
                if (Mathf.Abs(Vector3.Dot(d, w.Along)) > HalfLength || Mathf.Abs(Vector3.Dot(d, across)) > HalfWidth)
                    continue;
                w.Used = true;
                w.Spin = 1f;
                w.OpenSign.SetActive(false);
                w.ClosedSign.SetActive(true);
                Effects.Sparkle(car.transform.position + Vector3.up * 1.5f, Palette.White, 60, 4f);
                Effects.Sparkle(car.transform.position + Vector3.up, Palette.Hex("8FD3FF"), 40, 3f);
                Sound.Play(Sfx.Splash, w.Centre, 1f, 1.2f);
                washed = true;
            }
            return washed;
        }
    }
}
