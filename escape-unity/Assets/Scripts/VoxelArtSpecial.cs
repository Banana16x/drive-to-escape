using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Models for the special garage vehicles (rocket car, time machine, hover car…)
    /// and their moving parts (armour plates, wings). Each one has its own shape and
    /// details, not just a recoloured car. Front = +Z.
    /// </summary>
    public static partial class VoxelArt
    {
        /// <summary>How far the body sits above the ground (the monster truck rides on its huge wheels).</summary>
        public static float RideHeight(CarKind kind) => kind switch
        {
            CarKind.MonsterTruck => 0.85f * VehicleScale,
            CarKind.HoverCar => 0.45f * VehicleScale,
            _ => 0f,
        };

        /// <summary>Wheel size relative to a normal car wheel.</summary>
        public static float WheelScale(CarKind kind) => kind switch
        {
            CarKind.MonsterTruck => 2.5f,
            CarKind.Bus => 1.2f,
            CarKind.Lowrider => 0.85f,                 // small wheels tucked right up under the arches
            _ => 1f,
        };

        /// <summary>
        /// The special cars' own parts, added on top of the car template (same
        /// coordinates: x 0-10 left to right, z 0-21 back to front, beltline y 5).
        /// </summary>
        static void SpecialDetails(CarKind kind, Dictionary<Vector3Int, Color> v, CabinShape cab, Color body, Color lower, int mid)
        {
            int right = BodyW - 1, last = BodyL - 1, roofUp = cab.Roof + 1;
            switch (kind)
            {
                case CarKind.RocketCar:
                    // Two steel boosters on the rear deck, nozzles glowing, a centre fin.
                    foreach (int x0 in new[] { 0, right - 1 })
                    {
                        Voxel.Fill(v, V(x0, 6, -3), V(x0 + 1, 7, 6), Palette.Steel);
                        Voxel.Fill(v, V(x0, 6, -4), V(x0 + 1, 7, -4), Palette.Bumper);
                        v[V(x0, 6, -4)] = Palette.RocketFlame;
                        v[V(x0 + 1, 7, -4)] = Palette.RocketFlame;
                    }
                    Voxel.Fill(v, V(5, 6, 0), V(5, 9, 3), body);
                    Voxel.Fill(v, V(3, 5, 18), V(7, 5, 19), Palette.Bumper);                    // air intake
                    break;
                case CarKind.TimeMachine:
                    Voxel.Fill(v, V(2, 6, 1), V(right - 2, 6, cab.From - 2), Palette.Bumper);    // engine deck
                    foreach (int x in new[] { 2, 5, right - 2 })
                    {
                        v[V(x, 7, 2)] = Palette.TimeGlow;                                        // coils
                        v[V(x, 7, 4)] = Palette.TimeGlow;
                    }
                    for (int z = 2; z < last; z += 3)                                            // energy strips
                        foreach (int x in new[] { 0, right })
                            if (v.ContainsKey(V(x, 3, z)))
                                v[V(x, 3, z)] = Palette.TimeGlow;
                    v[V(3, 3, -1)] = Palette.TimeGlow;                                           // twin vents
                    v[V(right - 3, 3, -1)] = Palette.TimeGlow;
                    break;
                case CarKind.HoverCar:
                    // No wheels: neon sills, glowing pads where the wheels would be, tail fins.
                    for (int z = 1; z < last; z++)
                    {
                        v[V(0, 1, z)] = Palette.NeonCyan;
                        v[V(right, 1, z)] = Palette.NeonCyan;
                    }
                    foreach (int axle in new[] { RearAxle, FrontAxle })
                    {
                        Voxel.Fill(v, V(0, 0, axle - 1), V(2, 0, axle + 1), Palette.NeonCyan);
                        Voxel.Fill(v, V(right - 2, 0, axle - 1), V(right, 0, axle + 1), Palette.NeonCyan);
                    }
                    foreach (int x in new[] { 0, right })
                    {
                        Voxel.Fill(v, V(x, 6, 0), V(x, 8, 2), body);
                        v[V(x, 8, 0)] = Palette.NeonCyan;
                    }
                    break;
                case CarKind.MonsterTruck:
                    Voxel.Fill(v, V(0, 6, 5), V(0, 8, 5), Palette.Bumper);                       // roll bar
                    Voxel.Fill(v, V(right, 6, 5), V(right, 8, 5), Palette.Bumper);
                    Voxel.Fill(v, V(0, 9, 5), V(right, 9, 5), Palette.Bumper);
                    Voxel.Fill(v, V(3, roofUp, cab.To - 1), V(right - 3, roofUp, cab.To - 1), Palette.Headlight);   // roof lights
                    Voxel.Fill(v, V(-1, 1, last + 2), V(BodyW, 3, last + 2), Palette.Steel);    // push bar
                    foreach (int axle in new[] { RearAxle, FrontAxle })                         // fender flares
                    {
                        Voxel.Fill(v, V(-1, 4, axle - 2), V(-1, 4, axle + 2), body);
                        Voxel.Fill(v, V(BodyW, 4, axle - 2), V(BodyW, 4, axle + 2), body);
                    }
                    break;
                case CarKind.GhostCar:
                    for (int z = 1; z < last; z++)
                        foreach (int x in new[] { 0, right })
                            if (v.ContainsKey(V(x, 1, z)))
                                v[V(x, 1, z)] = Palette.NeonMagenta;
                    Voxel.Fill(v, V(1, 3, last), V(2, 3, last), Palette.NeonMagenta);            // eerie headlights
                    Voxel.Fill(v, V(right - 2, 3, last), V(right - 1, 3, last), Palette.NeonMagenta);
                    Voxel.Fill(v, V(3, roofUp, 4), V(right - 3, roofUp, 12), body);             // hearse roof hump
                    break;
                case CarKind.IceCar:
                    for (int x = 0; x <= right; x += 2)
                        v[V(x, 1, last + 1)] = Palette.IceCrystal;                               // spikes
                    v[V(1, 2, last + 1)] = Palette.IceCrystal;
                    v[V(right - 1, 2, last + 1)] = Palette.IceCrystal;
                    Voxel.Fill(v, V(5, roofUp, 10), V(5, roofUp + 2, 11), Palette.IceCrystal);   // roof crystal
                    v[V(4, roofUp, 11)] = Palette.IceCrystal;
                    v[V(6, roofUp, 10)] = Palette.IceCrystal;
                    for (int z = 1; z < last; z += 3)                                            // frosted sills
                        foreach (int x in new[] { 0, right })
                            if (v.ContainsKey(V(x, 1, z)))
                                v[V(x, 1, z)] = Palette.IceCrystal;
                    break;
                case CarKind.Lowrider:
                {
                    // Cream roof, a chrome strip down each side, gold pinstripes along the bonnet and boot,
                    // tail fins and chrome bumpers.
                    var cream = Palette.Hex("F4EBD0");
                    var gold = Palette.Hex("E8B923");
                    var keys = new List<Vector3Int>(v.Keys);
                    foreach (var k in keys)
                    {
                        if (v[k] != body)
                            continue;
                        if (k.y >= cab.Roof)
                            v[k] = cream;                                                   // the roof
                        else if ((k.x == 0 || k.x == right) && k.y == 3 && k.z > 0 && k.z < last)
                            v[k] = Palette.Steel;                                           // side strip
                        else if (k.y == 5 && (k.x == 3 || k.x == right - 3) && (k.z > cab.To + 1 || k.z < cab.From - 1))
                            v[k] = gold;                                                    // pinstripes
                    }
                    foreach (int x in new[] { 0, right })
                    {
                        Voxel.Fill(v, V(x, 6, 0), V(x, 6, 3), body);                        // fins
                        v[V(x, 6, 0)] = Palette.Hex("D8322A");                              // with a tail light on the tip
                    }
                    Voxel.Fill(v, V(0, 1, -1), V(right, 1, -1), Palette.Steel);             // bumpers
                    Voxel.Fill(v, V(0, 1, last + 1), V(right, 1, last + 1), Palette.Steel);
                    break;
                }
                case CarKind.FireCar:
                    // Flames painted up the bonnet from the grille, and down both sides.
                    for (int z = 14; z <= last; z++)
                    for (int x = 0; x <= right; x++)
                    {
                        float reach = last - z;
                        float edge = Mathf.Abs(x - 5) + (x % 2 == 0 ? 0.5f : 0f);
                        if (reach <= 6f - edge * 0.9f && v.TryGetValue(V(x, 5, z), out var c) && c == body)
                            v[V(x, 5, z)] = reach < 2f ? Palette.FlameYellow : Palette.RocketFlame;
                    }
                    for (int z = 8; z <= 14; z++)
                        if (z % 2 == 0)
                            foreach (int x in new[] { 0, right })
                                v[V(x, 4, z)] = Palette.RocketFlame;
                    Voxel.Fill(v, V(-1, 1, 7), V(-1, 1, 14), Palette.Steel);                    // side pipes
                    Voxel.Fill(v, V(BodyW, 1, 7), V(BodyW, 1, 14), Palette.Steel);
                    break;
                case CarKind.Teleporter:
                    foreach (int x in new[] { -1, BodyW })
                        foreach (int zc in new[] { 9, 12 })
                        {
                            v[V(x, 2, zc)] = Palette.NeonMagenta;                                // warp rings
                            v[V(x, 4, zc)] = Palette.NeonMagenta;
                            v[V(x, 3, zc - 1)] = Palette.NeonMagenta;
                            v[V(x, 3, zc + 1)] = Palette.NeonMagenta;
                        }
                    v[V(5, roofUp, 8)] = Palette.Steel;                                          // antenna orb
                    v[V(5, roofUp + 1, 8)] = Palette.NeonMagenta;
                    break;
                case CarKind.Transformer:
                    for (int z = 7; z <= 14; z += 2)                                             // panel seams
                        foreach (int x in new[] { 0, right })
                            v[V(x, 3, z)] = Palette.Bumper;
                    v[V(5, 4, last)] = Palette.NeonCyan;                                         // sensor eye
                    Spoiler(v, lower);
                    break;
                case CarKind.ClownCar:
                {
                    // Polka dots all over the paint, a big red nose, a flower on the roof, yellow bumpers.
                    var dots = new[] { Palette.Accent, Palette.Hex("2F8FD8"), Palette.Hex("2FBF71"), Palette.White };
                    int k = 0;
                    foreach (var key in new List<Vector3Int>(v.Keys))
                        if (v[key] == body && (key.x * 3 + key.y * 5 + key.z * 7) % 11 == 0)
                            v[key] = dots[k++ % dots.Length];
                    Voxel.Fill(v, V(4, 2, last + 1), V(6, 4, last + 2), Palette.SirenRed);   // the nose
                    v[V(5, 3, last + 3)] = Palette.SirenRed;
                    v[V(4, 4, last + 2)] = Palette.White;                                       // shine on the nose
                    foreach (var key in new List<Vector3Int>(v.Keys))
                        if (v[key] == Palette.Bumper && key.y <= 1)
                            v[key] = Palette.Accent;                                            // yellow bumpers
                    int f = cab.Roof + 1, fz = (cab.From + cab.To) / 2;
                    Voxel.Fill(v, V(5, f, fz), V(5, f + 2, fz), Palette.Hex("2FBF71"));         // flower stem
                    foreach (var (dx, dz) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                        v[V(5 + dx, f + 3, fz + dz)] = Palette.Hex("FF4FE0");                  // petals
                    v[V(5, f + 3, fz)] = Palette.Accent;
                    v[V(5, f + 4, fz)] = Palette.Hex("FF4FE0");
                    break;
                }
                case CarKind.DonutTruck:
                {
                    // A giant frosted donut on the roof, a striped awning over the serving hatch.
                    int y = roofUp, cz = mid;
                    var dough = Palette.Hex("D9A066");
                    var icing = Palette.Hex("FF6FB5");
                    var sprinkles = new[] { Palette.Accent, Palette.NeonCyan, Palette.White, Palette.CashGreen };
                    int s = 0;
                    for (int x = 1; x <= right - 1; x++)
                        for (int z = cz - 4; z <= cz + 4; z++)
                        {
                            float d = new Vector2(x - 5f, z - cz).magnitude;
                            if (d > 4.3f || d < 1.6f)
                                continue;                                                        // ring with a hole
                            v[V(x, y, z)] = dough;
                            v[V(x, y + 1, z)] = (x + z) % 5 == 0 ? sprinkles[s++ % sprinkles.Length] : icing;
                        }
                    for (int z = 6; z <= 13; z++)                                                // awning stripes, left side
                        v[V(-1, 6, z)] = z % 2 == 0 ? icing : Palette.White;
                    Voxel.Fill(v, V(0, 3, 7), V(0, 5, 12), Palette.Glass);                       // serving hatch
                    break;
                }
                case CarKind.TowTruck:
                {
                    // A red crane boom on the bed with a hook hanging off the back, amber beacons on the cab.
                    var red = Palette.Hex("C0392B");
                    Voxel.Fill(v, V(4, 6, 3), V(6, 7, 5), red);                                  // turntable
                    for (int i = 0; i <= 5; i++)
                        Voxel.Fill(v, V(5, 8 + i / 2, 4 - i), V(5, 8 + i / 2, 4 - i), red);      // boom, rising backwards
                    Voxel.Fill(v, V(5, 7, -2), V(5, 9, -2), Palette.Bumper);                     // cable
                    Voxel.Fill(v, V(4, 6, -2), V(6, 6, -2), Palette.Bumper);                     // hook
                    v[V(4, 7, -2)] = Palette.Bumper;
                    foreach (int x in new[] { 1, right - 1 })
                        v[V(x, roofUp, cab.From + 2)] = Palette.Hex("F2A230");                   // beacons
                    Voxel.Fill(v, V(0, 6, 0), V(0, 6, cab.From - 1), Palette.Steel);             // bed rails
                    Voxel.Fill(v, V(right, 6, 0), V(right, 6, cab.From - 1), Palette.Steel);
                    break;
                }
                case CarKind.StormCar:
                {
                    // A copper Tesla coil on the rear deck with a glowing ball, cyan strips along the sills.
                    var copper = Palette.Hex("C87533");
                    Voxel.Fill(v, V(5, 6, 2), V(5, 9, 3), copper);
                    foreach (int y in new[] { 7, 9 })
                        Voxel.Fill(v, V(4, y, 1), V(6, y, 4), Palette.Steel);                    // coil rings
                    Voxel.Fill(v, V(4, 10, 2), V(6, 11, 3), Palette.NeonCyan);                   // charged ball
                    for (int z = 1; z < last; z++)
                        foreach (int x in new[] { 0, right })
                            if (v.ContainsKey(V(x, 1, z)) && z % 2 == 0)
                                v[V(x, 1, z)] = Palette.NeonCyan;
                    Voxel.Fill(v, V(2, 5, last - 3), V(right - 2, 5, last - 3), Palette.NeonCyan);   // bonnet bolt
                    break;
                }
                case CarKind.DiscoVan:
                {
                    // Rainbow stripes down the sides, speakers on the back, and a mirror ball on the roof.
                    var rainbow = new[] { Palette.Hex("E2483C"), Palette.Hex("F2A230"), Palette.Hex("F2E230"), Palette.Hex("2FBF71"), Palette.Hex("2F8FD8"), Palette.Hex("8E5CD8") };
                    for (int z = 0; z <= last; z++)
                        foreach (int x in new[] { 0, right })
                            for (int y = 2; y <= 4; y++)
                                if (v.ContainsKey(V(x, y, z)) && v[V(x, y, z)] == body)
                                    v[V(x, y, z)] = rainbow[(z + y) % rainbow.Length];
                    int y0 = roofUp, cz = mid;
                    Voxel.Fill(v, V(5, y0, cz), V(5, y0 + 1, cz), Palette.Steel);                // the ball's stalk
                    for (int x = 3; x <= 7; x++)
                        for (int y = y0 + 2; y <= y0 + 6; y++)
                            for (int z = cz - 2; z <= cz + 2; z++)
                            {
                                float d = new Vector3(x - 5f, y - (y0 + 4f), z - cz).magnitude;
                                if (d <= 2.4f)
                                    v[V(x, y, z)] = (x + y + z) % 2 == 0 ? Palette.GlassShine : Palette.Steel;   // mirror tiles
                            }
                    foreach (int x in new[] { 1, right - 1 })
                        Voxel.Fill(v, V(x, 2, -1), V(x, 4, -1), Palette.Bumper);                 // speakers
                    break;
                }
                case CarKind.MoleDrill:
                {
                    // A huge spiral drill cone on the nose, caterpillar-ish skirts and a beacon.
                    var steel = Palette.Steel;
                    var dark = Palette.Hex("5A5F68");
                    for (int k = 0; k <= 6; k++)
                    {
                        float r = 3.6f - k * 0.55f;
                        int z = last + 1 + k;
                        for (int x = 0; x <= right; x++)
                            for (int y = 0; y <= 8; y++)
                            {
                                float d = new Vector2(x - 5f, y - 3.5f).magnitude;
                                if (d <= r)
                                    v[V(x, y, z)] = ((Mathf.Atan2(y - 3.5f, x - 5f) * 3f + k) % 2f + 2f) % 2f < 1f ? steel : dark;   // spiral grooves
                            }
                    }
                    foreach (int x in new[] { -1, right + 1 })
                        Voxel.Fill(v, V(x, 0, 1), V(x, 2, last - 1), Palette.Bumper);          // track skirts
                    v[V(5, roofUp, cab.From + 2)] = Palette.Hex("F2A230");                     // beacon
                    break;
                }
                case CarKind.BubbleCar:
                {
                    // A glass bubble dome, chrome tail fins, and a satellite-dish ray gun with a lime tip.
                    for (int x = 1; x <= right - 1; x++)
                        for (int z = cab.From; z <= cab.To; z++)
                        {
                            float dx = (x - 5f) / 4.5f, dz = (z - (cab.From + cab.To) / 2f) / ((cab.To - cab.From) / 2f + 0.5f);
                            float h = 1f - dx * dx - dz * dz;
                            if (h <= 0f)
                                continue;
                            int top = cab.Roof + Mathf.RoundToInt(h * 2.5f);
                            for (int y = 6; y <= top; y++)
                                if (!v.ContainsKey(V(x, y, z)) || y >= cab.Roof)
                                    v[V(x, y, z)] = y == top ? Palette.GlassShine : Palette.Glass;
                        }
                    foreach (int x in new[] { 0, right })
                        Voxel.Fill(v, V(x, 6, 0), V(x, 8, 2), Palette.Steel);                    // fins
                    int dish = cab.Roof + 4;
                    Voxel.Fill(v, V(4, dish, mid - 1), V(6, dish, mid + 1), Palette.Steel);      // dish
                    v[V(5, dish - 1, mid)] = Palette.Steel;
                    v[V(5, dish + 1, mid)] = Palette.Hex("9BFF3C");                              // ray tip
                    break;
                }
                case CarKind.SkyCar:
                    Voxel.Fill(v, V(4, 3, -1), V(6, 4, -1), Palette.Steel);                     // jet nozzle
                    v[V(5, 3, -2)] = Palette.NeonCyan;
                    Voxel.Fill(v, V(5, roofUp, cab.From), V(5, roofUp + 1, cab.From + 2), body); // tail fin
                    break;
            }
        }

        // --- Moving parts ---

        /// <summary>A folding wing for the sky car (+X is the tip).</summary>
        public static (Mesh mesh, Material[] materials) Wing(Color color)
        {
            string key = $"wing_{ColorUtility.ToHtmlStringRGB(color)}";
            if (Cache.TryGetValue(key, out var m))
                return m;
            var v = new Dictionary<Vector3Int, Color>();
            for (int x = 0; x < 9; x++)
                Voxel.Fill(v, V(x, 0, 0), V(x, 0, 4 - x / 3), color);                 // swept back
            v[V(8, 0, 0)] = Palette.NeonCyan;
            v[V(8, 0, 1)] = Palette.NeonCyan;
            Cache[key] = m = Voxel.Build(v, CarVoxel).Commit(key, Materials.ForVehicle);
            return m;
        }

        /// <summary>Armour for the transforming car: a side plate (spiked) and a front ram.</summary>
        public static ((Mesh, Material[]) side, (Mesh, Material[]) ram) Armor()
        {
            const string key = "armor";
            if (!Cache.TryGetValue(key + "_side", out var side))
            {
                var s = new Dictionary<Vector3Int, Color>();
                Voxel.Fill(s, V(0, 0, 0), V(0, 3, 13), Palette.Steel);
                for (int z = 1; z < 13; z += 3)
                    AddSpikes(s, z);
                Cache[key + "_side"] = side = Voxel.Build(s, CarVoxel).Commit(key + "_side", Materials.ForVehicle);

                var r = new Dictionary<Vector3Int, Color>();
                Voxel.Fill(r, V(0, 0, 0), V(10, 3, 0), Palette.Steel);
                for (int x = 0; x <= 10; x += 2)
                    r[V(x, 2, 1)] = Palette.Bumper;                                   // ram teeth
                Voxel.Fill(r, V(4, 1, 1), V(6, 1, 1), Palette.NeonCyan);
                Cache[key + "_ram"] = Voxel.Build(r, CarVoxel).Commit(key + "_ram", Materials.ForVehicle);
            }
            return (side, Cache[key + "_ram"]);

            static void AddSpikes(Dictionary<Vector3Int, Color> s, int z)
            {
                s[V(-1, 2, z)] = Palette.Bumper;                                      // spikes
                s[V(-2, 2, z)] = Palette.Bumper;
            }
        }

        /// <summary>A flat ring of glowing voxels: the time machine's portal.</summary>
        public static (Mesh mesh, Material[] materials) PortalRing()
        {
            const string key = "portal";
            if (Cache.TryGetValue(key, out var m))
                return m;
            var v = new Dictionary<Vector3Int, Color>();
            for (int x = -12; x <= 12; x++)
            for (int y = -12; y <= 12; y++)
            {
                float r = Mathf.Sqrt(x * x + y * y);
                if (r > 9.5f && r <= 12f)
                    v[V(x, y + 12, 0)] = r > 11f ? Palette.NeonCyan : Palette.TimeGlow;
            }
            Cache[key] = m = Voxel.Build(v, 0.2f).Commit(key, Materials.ForVehicle);
            return m;
        }
    }
}
