using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Street-food carts on downtown pavements - fruit stalls and hot-dog carts with
    /// striped umbrellas. Drive through one and it bursts into a shower of fruit (or
    /// sausages): +25, counts as smashing something, and towards the combo.
    /// </summary>
    public class FoodCarts : MonoBehaviour
    {
        const int Count = 14;

        class Cart
        {
            public Transform T;
            public bool Fruit;
        }

        readonly List<Cart> _carts = new();
        /// <summary>Where the carts stand (they have no colliders: anything built on a kerb later must keep clear itself).</summary>
        public IEnumerable<Vector3> Positions { get { foreach (var c in _carts) if (c.T != null) yield return c.T.position; } }
        static readonly Color[] FruitColours = { Palette.Hex("E2483C"), Palette.Hex("F2A230"), Palette.Hex("F2E230"), Palette.Hex("6BD13C"), Palette.Hex("8E3CC8") };
        static readonly Color[] HotDogColours = { Palette.Hex("C0643A"), Palette.Hex("F2D28A"), Palette.Hex("F2E230"), Palette.Hex("E2483C") };

        /// <summary>
        /// Placed from the map's seed (the same map always has them in the same places: other things are told to
        /// keep clear of them, and those must not move between two attempts at one daily).
        /// </summary>
        public void Init(World world, int seed)
        {
            var saved = Random.state;
            Random.InitState(seed ^ 0x0F00DCA7);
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
            for (int tries = 0; tries < 400 && _carts.Count < Count; tries++)
            {
                int bx = Random.Range(0, World.BlocksPerSide), by = Random.Range(0, World.BlocksPerSide);
                if (world.DistrictAt(World.BlockCenter(bx, by)) != District.Downtown)
                    continue;
                var road = World.TileCenter(new Vector2Int(bx * World.Block + Random.Range(1, 4), by * World.Block));
                var side = Random.value < 0.5f ? Vector3.forward : Vector3.back;
                var spot = road + side * 9.2f;
                if (world.TileAt(World.TileOf(road)) != Tile.Road || world.IsBridge(World.TileOf(road)) || World.IsBlocked(spot, 1.2f)
                    || world.IsWater(spot) || world.NearRail(spot, 5f) || _carts.Exists(c => Vector3.Distance(c.T.position, spot) < 40f))
                    continue;
                _carts.Add(Build(spot + Vector3.up * World.Curb, -side, Random.value < 0.5f));
            }
        }

        Cart Build(Vector3 at, Vector3 facing, bool fruit)
        {
            var root = new GameObject(fruit ? "FruitCart" : "HotDogCart").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.Cross(Vector3.up, facing)));
            var body = fruit ? Palette.Hex("8A5A34") : Palette.Hex("D8D8D8");
            Box(root, new Vector3(0f, 0.6f, 0f), new Vector3(1f, 0.7f, 1.8f), body);
            foreach (float z in new[] { -0.6f, 0.6f })
                Box(root, new Vector3(0.55f, 0.25f, z), new Vector3(0.12f, 0.45f, 0.45f), Palette.Tire);   // wheels
            var goods = fruit ? FruitColours : HotDogColours;
            for (int i = 0; i < 8; i++)
                Box(root, new Vector3(-0.3f + (i % 2) * 0.6f, 1.05f, -0.75f + (i / 2) * 0.5f), Vector3.one * 0.28f, goods[i % goods.Length]);
            Box(root, new Vector3(0f, 1.6f, 0f), new Vector3(0.08f, 1.2f, 0.08f), Palette.Hex("8A8F98"));   // umbrella pole
            var stripe = fruit ? Palette.Hex("2FBF71") : Palette.Hex("E2483C");
            for (int i = 0; i < 4; i++)
                Box(root, new Vector3(0f, 2.25f, -0.9f + i * 0.6f), new Vector3(2f, 0.12f, 0.6f), i % 2 == 0 ? stripe : Palette.White);
            return new Cart { T = root, Fruit = fruit };
        }

        static void Box(Transform parent, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
        }

        /// <summary>One frame: returns how many carts the car has just ploughed through.</summary>
        public int Tick(PlayerCar car)
        {
            if (car == null || car.Flying || car.Hopping || car.Hidden || car.Speed < 6f)
                return 0;
            int hit = 0;
            var p = car.transform.position;
            for (int i = _carts.Count - 1; i >= 0; i--)
            {
                var c = _carts[i];
                var d = c.T.position - p;
                d.y = 0f;
                if (d.magnitude > 2.4f)
                    continue;
                var goods = c.Fruit ? FruitColours : HotDogColours;
                foreach (var colour in goods)
                    Effects.Debris(c.T.position + Vector3.up, colour, 6, car.Velocity * 0.4f + Vector3.up * 6f);
                Effects.Debris(c.T.position + Vector3.up * 0.5f, c.Fruit ? Palette.Hex("8A5A34") : Palette.Hex("D8D8D8"), 8, car.Velocity * 0.5f + Vector3.up * 3f);
                Sound.Play(Sfx.Thud, c.T.position, 1f, 1.3f);
                Pedestrian.Scare(c.T.position, 10f);
                Destroy(c.T.gameObject);
                _carts.RemoveAt(i);
                hit++;
            }
            return hit;
        }
    }
}
