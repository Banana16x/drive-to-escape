using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Voxel models for the city's districts beyond downtown: suburban houses, farm
    /// buildings, desert rocks and plants, and small street props. Cached like VoxelArt.
    /// All models sit on y = 0 and are centred on X/Z.
    /// </summary>
    public static class VoxelProps
    {
        public const float Size = 0.5f;          // voxel size for buildings and rocks
        public const float SmallSize = 0.25f;    // voxel size for small props

        static readonly Dictionary<string, (Mesh, Material[])> Cache = new();

        public static void ResetCache() => Cache.Clear();

        static (Mesh, Material[]) Get(string key, float size, System.Func<Dictionary<Vector3Int, Color>> build)
        {
            if (!Cache.TryGetValue(key, out var m))
                Cache[key] = m = Voxel.Build(build(), size).Commit(key);
            return m;
        }

        static Vector3Int V(int x, int y, int z) => new(x, y, z);
        static void Fill(Dictionary<Vector3Int, Color> v, int x0, int y0, int z0, int x1, int y1, int z1, Color c) =>
            Voxel.Fill(v, V(x0, y0, z0), V(x1, y1, z1), c);

        // --- Suburbs ---

        /// <summary>A house: walls, windows, door, stepped gable roof and a chimney. Front = +Z.</summary>
        public static (Mesh, Material[]) House(int variant) => Get("house_" + variant, Size, () =>
        {
            var rng = new System.Random(variant * 31 + 7);
            var wall = Palette.HouseWalls[variant % Palette.HouseWalls.Length];
            var roof = Palette.Roofs[rng.Next(Palette.Roofs.Length)];
            var trim = Palette.White;
            int w = 13 + rng.Next(0, 4) * 2, d = 11 + rng.Next(0, 3) * 2, h = 6;
            var v = new Dictionary<Vector3Int, Color>();
            Fill(v, 0, 0, 0, w - 1, h - 1, d - 1, wall);
            Fill(v, 0, 0, 0, w - 1, 0, d - 1, Color.Lerp(wall, Color.black, 0.2f));        // foundation band
            // Windows on every side, a door and a little porch on the front.
            for (int x = 2; x < w - 2; x += 4)
            {
                Fill(v, x, 2, d - 1, x + 1, 3, d - 1, Palette.Window);
                Fill(v, x, 2, 0, x + 1, 3, 0, Palette.Window);
            }
            for (int z = 2; z < d - 2; z += 4)
            {
                Fill(v, 0, 2, z, 0, 3, z + 1, Palette.Window);
                Fill(v, w - 1, 2, z, w - 1, 3, z + 1, Palette.Window);
            }
            int door = w / 2;
            Fill(v, door, 1, d - 1, door, 3, d - 1, Palette.Door);
            Fill(v, door - 2, 0, d, door + 2, 0, d + 1, trim);                            // porch step
            // Gable roof, stepping in one voxel per layer along X, with overhanging eaves.
            for (int layer = 0; layer <= w / 2; layer++)
            {
                int x0 = layer - 1, x1 = w - layer;
                if (x0 > x1)
                    break;
                Fill(v, x0, h + layer, -1, x1, h + layer, d, roof);
            }
            int cx = rng.Next(2, w - 3);
            Fill(v, cx, h, d / 2, cx + 1, h + w / 2 + 1, d / 2 + 1, Palette.Brick);        // chimney
            return v;
        });

        public static (Mesh, Material[]) Bush(int variant) => Get("bush_" + variant, SmallSize, () =>
        {
            var rng = new System.Random(variant + 11);
            var v = new Dictionary<Vector3Int, Color>();
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            for (int y = 0; y < 3; y++)
                if (x * x + z * z + y * y <= 6 + rng.Next(0, 2))
                    v[V(x, y, z)] = Palette.Leaves[rng.Next(Palette.Leaves.Length)];
            if (rng.NextDouble() < 0.5)
                v[V(0, 3, 0)] = Palette.Flower[rng.Next(Palette.Flower.Length)];
            return v;
        });

        public static (Mesh, Material[]) Bench() => Get("bench", SmallSize, () =>
        {
            var v = new Dictionary<Vector3Int, Color>();
            Fill(v, 0, 0, 0, 0, 1, 1, Palette.LampPole);
            Fill(v, 7, 0, 0, 7, 1, 1, Palette.LampPole);
            Fill(v, 0, 2, 0, 7, 2, 1, Palette.Wood);
            Fill(v, 0, 3, 1, 7, 4, 1, Palette.Wood);
            return v;
        });

        // --- Farmland ---

        public static (Mesh, Material[]) Barn() => Get("barn", Size, () =>
        {
            var v = new Dictionary<Vector3Int, Color>();
            int w = 16, d = 22, h = 8;
            Fill(v, 0, 0, 0, w - 1, h - 1, d - 1, Palette.BarnRed);
            // White trim on the corners and a big cross-braced door on the front.
            foreach (int x in new[] { 0, w - 1 })
            foreach (int z in new[] { 0, d - 1 })
                Fill(v, x, 0, z, x, h - 1, z, Palette.White);
            Fill(v, 5, 0, d - 1, 10, 5, d - 1, Palette.White);
            Fill(v, 6, 0, d - 1, 9, 4, d - 1, Palette.Hex("8A2E24"));
            Fill(v, 7, 6, d - 1, 8, 6, d - 1, Palette.White);                               // hay loft window
            for (int layer = 0; layer <= w / 2; layer++)
            {
                int x0 = layer - 1, x1 = w - layer;
                if (x0 > x1)
                    break;
                Fill(v, x0, h + layer, -1, x1, h + layer, d, Palette.BarnRoof);
            }
            return v;
        });

        public static (Mesh, Material[]) Silo() => Get("silo", Size, () =>
        {
            var v = new Dictionary<Vector3Int, Color>();
            const int r = 3, h = 18;
            for (int x = -r; x <= r; x++)
            for (int z = -r; z <= r; z++)
            {
                if (x * x + z * z > r * r + 1)
                    continue;
                Fill(v, x, 0, z, x, h - 1, z, Palette.Hex("C9CDD3"));
                for (int y = h; y < h + r; y++)                                            // domed cap
                    if (x * x + z * z + (y - h) * (y - h) * 2 <= r * r + 1)
                        v[V(x, y, z)] = Palette.Hex("8E949C");
            }
            for (int y = 3; y < h; y += 5)                                                  // bands
                for (int x = -r; x <= r; x++)
                    for (int z = -r; z <= r; z++)
                        if (v.ContainsKey(V(x, y, z)) && x * x + z * z >= (r - 1) * (r - 1))
                            v[V(x, y, z)] = Palette.Hex("8E949C");
            return v;
        });

        public static (Mesh, Material[]) HayBale() => Get("hay", SmallSize, () =>
        {
            var v = new Dictionary<Vector3Int, Color>();
            Fill(v, 0, 0, 0, 5, 3, 3, Palette.Wheat);
            Fill(v, 1, 0, 0, 1, 3, 3, Palette.Hex("C9A23E"));
            Fill(v, 4, 0, 0, 4, 3, 3, Palette.Hex("C9A23E"));
            return v;
        });

        // --- Desert ---

        /// <summary>A red sandstone mesa: stacked, eroded layers in two or three tones.</summary>
        public static (Mesh, Material[]) Mesa(int variant) => Get("mesa_" + variant, Size, () =>
        {
            var rng = new System.Random(variant * 97 + 3);
            var v = new Dictionary<Vector3Int, Color>();
            int r = 5 + rng.Next(0, 4);
            int height = 6 + rng.Next(0, 10);
            float ox = (float)rng.NextDouble() * 10f, oz = (float)rng.NextDouble() * 10f;
            for (int y = 0; y < height; y++)
            {
                // Narrower towards the top, with a lumpy outline.
                float layerR = r * (1f - 0.35f * y / height) + (y == height - 1 ? 1f : 0f);
                Color c = Palette.Rock[(y / 3 + variant) % Palette.Rock.Length];
                for (int x = -r - 1; x <= r + 1; x++)
                for (int z = -r - 1; z <= r + 1; z++)
                {
                    float wobble = Mathf.PerlinNoise(ox + x * 0.35f, oz + z * 0.35f + y * 0.1f) * 2.2f;
                    if (Mathf.Sqrt(x * x + z * z) <= layerR - 1f + wobble)
                        v[V(x, y, z)] = c;
                }
            }
            return v;
        });

        public static (Mesh, Material[]) Cactus(int variant) => Get("cactus_" + variant, SmallSize, () =>
        {
            var rng = new System.Random(variant + 41);
            var v = new Dictionary<Vector3Int, Color>();
            int h = 7 + rng.Next(0, 5);
            Fill(v, 0, 0, 0, 1, h, 1, Palette.Cactus);
            int armY = 3 + rng.Next(0, 2);
            Fill(v, 2, armY, 0, 3, armY, 1, Palette.Cactus);                                // right arm
            Fill(v, 3, armY, 0, 3, armY + 3, 1, Palette.Cactus);
            if (rng.NextDouble() < 0.6)
            {
                Fill(v, -2, armY + 1, 0, -1, armY + 1, 1, Palette.Cactus);                  // left arm
                Fill(v, -2, armY + 1, 0, -2, armY + 3, 1, Palette.Cactus);
            }
            if (rng.NextDouble() < 0.5)
                v[V(0, h + 1, 0)] = Palette.Flower[rng.Next(Palette.Flower.Length)];
            return v;
        });

        public static (Mesh, Material[]) DesertRock(int variant) => Get("rock_" + variant, SmallSize, () =>
        {
            var rng = new System.Random(variant + 77);
            var v = new Dictionary<Vector3Int, Color>();
            for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++)
            for (int y = 0; y < 3; y++)
                if (x * x + z * z + y * y * 2 <= 9 + rng.Next(0, 3))
                    v[V(x, y, z)] = Palette.Rock[rng.Next(Palette.Rock.Length)];
            return v;
        });

        /// <summary>A dry desert shrub: a tangle of olive and straw twigs.</summary>
        public static (Mesh, Material[]) Scrub(int variant) => Get("scrub_" + variant, SmallSize, () =>
        {
            var rng = new System.Random(variant + 223);
            var v = new Dictionary<Vector3Int, Color>();
            for (int i = 0; i < 18; i++)
            {
                int x = rng.Next(-2, 3), z = rng.Next(-2, 3), y = rng.Next(0, 3 - Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) / 2);
                v[V(x, y, z)] = rng.NextDouble() < 0.6 ? Palette.Scrub : Palette.Wheat;
            }
            v[V(0, 0, 0)] = Palette.Trunk;
            return v;
        });

        /// <summary>A rusted car wreck sitting on its rims, no glass left.</summary>
        public static (Mesh, Material[]) Wreck(int variant) => Get("wreck_" + variant, SmallSize, () =>
        {
            var v = new Dictionary<Vector3Int, Color>();
            var rust = variant % 2 == 0 ? Palette.Rust : Color.Lerp(Palette.Rust, Palette.Hex("6B7A8F"), 0.5f);
            Fill(v, 0, 1, 0, 7, 2, 15, rust);
            Fill(v, 1, 3, 4, 6, 4, 10, rust);
            Fill(v, 2, 4, 5, 5, 4, 9, Palette.Bumper);                                   // caved-in roof
            Fill(v, 1, 3, 5, 6, 3, 9, Palette.Bumper);                                   // empty windows
            foreach (var (x, z) in new[] { (-1, 3), (8, 3), (-1, 12), (8, 12) })
                Fill(v, x, 0, z - 1, x, 1, z, Palette.Tire);                              // flat tyres
            v[V(3, 3, 14)] = Palette.Sand;                                                 // sand drifting in
            Fill(v, 0, 1, 15, 7, 1, 15, Palette.Sand);
            return v;
        });

        /// <summary>A faded roadside billboard on two wooden posts. Front = +Z.</summary>
        public static (Mesh, Material[]) Billboard(int variant) => Get("billboard_" + variant, Size, () =>
        {
            var v = new Dictionary<Vector3Int, Color>();
            var face = Palette.Awnings[variant % Palette.Awnings.Length];
            Fill(v, 1, 0, 0, 1, 6, 0, Palette.Wood);
            Fill(v, 8, 0, 0, 8, 6, 0, Palette.Wood);
            Fill(v, 0, 7, 0, 9, 11, 0, Color.Lerp(face, Palette.Sand, 0.35f));
            Fill(v, 0, 7, 1, 9, 7, 1, Palette.Wood);                                     // walkway
            Fill(v, 2, 9, 1, 7, 9, 1, Palette.White);                                    // faded slogan
            Fill(v, 3, 10, 1, 5, 10, 1, Palette.White);
            return v;
        });

        /// <summary>An oil pump jack: a landmark for the desert. Front = +Z.</summary>
        public static (Mesh, Material[]) PumpJack() => Get("pumpjack", SmallSize, () =>
        {
            var v = new Dictionary<Vector3Int, Color>();
            Fill(v, -3, 0, -6, 3, 0, 6, Palette.Hub);                                    // base slab
            Fill(v, -1, 1, -1, 1, 6, 1, Palette.Hex("3A3F4A"));                          // tower
            Fill(v, 0, 7, -7, 0, 7, 6, Palette.Hex("E0A030"));                           // walking beam
            Fill(v, -1, 5, 6, 1, 8, 7, Palette.Hex("E0A030"));                           // horse head
            Fill(v, -2, 1, -6, 2, 3, -4, Palette.Bumper);                                // motor
            Fill(v, 0, 1, 7, 0, 4, 7, Palette.Hub);                                      // well rod
            return v;
        });

        /// <summary>An adobe shack with a flat roof, beams poking out and a small window.</summary>

        /// <summary>A giant frosted donut for the roadside signs, standing on edge (faces +Z), 12 m across.</summary>
        public static (Mesh, Material[]) GiantDonut() => Get("giant_donut", Size, () =>
        {
            var dough = Palette.Hex("D9A066");
            var icing = Palette.Hex("FF6FB5");
            var sprinkles = new[] { Palette.Accent, Palette.Hex("2FB8B0"), Palette.White, Palette.Hex("4FB35A"), Palette.Hex("9A5BD1") };
            var v = new Dictionary<Vector3Int, Color>();
            int k = 0;
            for (int x = -12; x <= 12; x++)
            for (int y = -12; y <= 12; y++)
            {
                float d = Mathf.Sqrt(x * x + y * y);
                if (d > 12.2f || d < 4.6f)
                    continue;
                Fill(v, x, y + 12, -2, x, y + 12, 2, dough);
                bool iced = d > 5.6f && d < 11.4f;
                if (iced)
                {
                    var c = (x * 7 + y * 13) % 9 == 0 ? sprinkles[k++ % sprinkles.Length] : icing;
                    v[V(x, y + 12, 3)] = c;
                    v[V(x, y + 12, -3)] = (x * 5 + y * 11) % 9 == 0 ? sprinkles[k++ % sprinkles.Length] : icing;
                }
            }
            return v;
        });

        // --- Industry and the airport ---

        static readonly Color[] ContainerColors =
        {
            Palette.Hex("C0392B"), Palette.Hex("2E6DB4"), Palette.Hex("2F8F5B"), Palette.Hex("E07B24"),
            Palette.Hex("2FA8A0"), Palette.Hex("8E44AD"), Palette.Hex("D9D4C7"),
        };
        public static int ContainerColorCount => ContainerColors.Length;

        /// <summary>A shipping container (front = +Z, long side along X): ribbed walls, doors at one end.</summary>
        public static (Mesh, Material[]) Container(int color) => Get("container_" + color, Size, () =>
        {
            var c = ContainerColors[color % ContainerColors.Length];
            var dark = Color.Lerp(c, Color.black, 0.25f);
            var v = new Dictionary<Vector3Int, Color>();
            Fill(v, 0, 0, 0, 11, 4, 4, c);
            for (int x = 1; x < 11; x += 2)
            {
                Fill(v, x, 1, -1, x, 3, -1, dark);                                         // ribs
                Fill(v, x, 1, 5, x, 3, 5, dark);
            }
            Fill(v, 11, 0, 0, 11, 4, 4, dark);                                             // door end
            Fill(v, 12, 1, 2, 12, 3, 2, Palette.Hub);                                      // door bars
            Fill(v, 0, 4, 0, 11, 4, 4, Color.Lerp(c, Color.white, 0.12f));                 // roof
            return v;
        });

        /// <summary>A warehouse: corrugated walls, a big roller door and loading bay on the front (+Z), a sawtooth roof.</summary>
        public static (Mesh, Material[]) Warehouse(int variant) => Get("warehouse_" + variant, Size, () =>
        {
            var walls = variant % 3 == 0 ? Palette.Hex("A9B0BA") : variant % 3 == 1 ? Palette.Hex("C9A27A") : Palette.Hex("7F8C99");
            var stripe = Color.Lerp(walls, Color.black, 0.15f);
            var roof = Palette.Hex("5E6670");
            int w = 36, d = 22, h = 12;
            var v = new Dictionary<Vector3Int, Color>();
            Fill(v, 0, 0, 0, w - 1, h - 1, d - 1, walls);
            for (int x = 0; x < w; x += 2)                                                  // corrugation
            {
                Fill(v, x, 1, d - 1, x, h - 2, d - 1, stripe);
                Fill(v, x, 1, 0, x, h - 2, 0, stripe);
            }
            Fill(v, 0, h - 1, 0, w - 1, h - 1, d - 1, roof);
            for (int x = 0; x < w; x += 6)                                                  // sawtooth roof lights
                for (int s = 0; s < 3; s++)
                    Fill(v, x + s, h + s, 1, x + 5, h + s, d - 2, s == 2 ? Palette.Window : roof);
            for (int door = 0; door < 2; door++)                                            // roller doors
            {
                int x0 = 5 + door * 16;
                Fill(v, x0, 0, d - 1, x0 + 9, 8, d - 1, Palette.Hex("4A5058"));
                for (int y = 1; y < 9; y += 2)
                    Fill(v, x0, y, d, x0 + 9, y, d, Palette.Hex("3A3F46"));
            }
            Fill(v, 1, 9, d, 8, 10, d, Palette.SirenRed);                                   // company sign
            return v;
        });

        /// <summary>One leg of a gantry crane (bottom at y = 0).</summary>
        public static (Mesh, Material[]) CraneLeg() => Get("crane_leg", Size, () =>
        {
            var v = new Dictionary<Vector3Int, Color>();
            Fill(v, 0, 0, 0, 2, 31, 2, Palette.RoadYellow);
            for (int y = 3; y < 31; y += 4)
                Fill(v, 0, y, 0, 2, y, 2, Palette.Hex("2A2C33"));                           // black bands
            Fill(v, -1, 0, -1, 3, 1, 3, Palette.Hex("3A3F46"));                             // foot
            return v;
        });

        /// <summary>The crane's top beam with its trolley and hook, spanning 28 voxels between the legs.</summary>
        public static (Mesh, Material[]) CraneBeam() => Get("crane_beam", Size, () =>
        {
            var v = new Dictionary<Vector3Int, Color>();
            Fill(v, 0, 0, 0, 30, 2, 2, Palette.RoadYellow);
            Fill(v, 12, -2, -1, 17, -1, 3, Palette.Hex("3A3F46"));                          // trolley
            Fill(v, 14, -9, 1, 15, -3, 1, Palette.Hex("2A2C33"));                           // cable
            Fill(v, 13, -11, 0, 16, -10, 2, Palette.SirenRed);                              // hook block
            return v;
        });

        /// <summary>An aircraft hangar: rounded roof, huge open front (+Z).</summary>
        public static (Mesh, Material[]) Hangar() => Get("hangar", Size, () =>
        {
            var wall = Palette.Hex("B5BCC6");
            var v = new Dictionary<Vector3Int, Color>();
            int w = 40, d = 26;
            for (int x = 0; x < w; x++)
            {
                float t = (x + 0.5f) / w * 2f - 1f;
                int h = 8 + Mathf.RoundToInt(6f * Mathf.Sqrt(Mathf.Max(0f, 1f - t * t)));   // curved roof
                Fill(v, x, 0, 0, x, h, d - 1, x % 2 == 0 ? wall : Color.Lerp(wall, Color.black, 0.1f));
            }
            Fill(v, 3, 0, d - 1, w - 4, 9, d - 1, Palette.Hex("2A2C33"));                   // dark open doorway
            Fill(v, 3, 10, d, w - 4, 10, d, Palette.SirenRed);                              // door frame stripe
            return v;
        });

        /// <summary>The airport control tower: a slim shaft with a glass cab on top.</summary>
        public static (Mesh, Material[]) ControlTower() => Get("tower", Size, () =>
        {
            var v = new Dictionary<Vector3Int, Color>();
            Fill(v, 1, 0, 1, 5, 22, 5, Palette.Hex("D9D4C7"));
            Fill(v, 0, 23, 0, 6, 23, 6, Palette.Hex("5E6670"));
            Fill(v, 0, 24, 0, 6, 26, 6, Palette.Window);                                    // glass cab
            Fill(v, 0, 27, 0, 6, 27, 6, Palette.Hex("5E6670"));
            v[V(3, 28, 3)] = Palette.SirenRed;                                              // beacon
            return v;
        });
        public static (Mesh, Material[]) Shack(int variant) => Get("shack_" + variant, Size, () =>
        {
            var v = new Dictionary<Vector3Int, Color>();
            var wall = variant % 2 == 0 ? Palette.Adobe : Palette.Hex("D9B48A");
            Fill(v, 0, 0, 0, 11, 5, 9, wall);
            Fill(v, 0, 6, 0, 11, 6, 9, Color.Lerp(wall, Color.white, 0.25f));             // roof parapet
            Fill(v, 1, 6, 1, 10, 6, 8, Color.Lerp(wall, Color.black, 0.15f));
            for (int x = 2; x < 11; x += 3)
                v[V(x, 5, 10)] = Palette.Wood;                                              // vigas
            Fill(v, 5, 0, 9, 6, 3, 9, Palette.Door);
            Fill(v, 2, 2, 9, 3, 3, 9, Palette.Window);
            Fill(v, 8, 2, 9, 9, 3, 9, Palette.Window);
            return v;
        });
    }
}
