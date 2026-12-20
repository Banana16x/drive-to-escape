using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    public enum CarKind
    {
        Sports, Sedan, Police, Taxi, Van, Muscle, Bulldozer, Boat, Plane, Ufo, Swat, Humvee, Tank, Helicopter, Pickup, Suv, Hatchback, Bus,
        RocketCar, TimeMachine, HoverCar, MonsterTruck, GhostCar, IceCar, FireCar, Teleporter, Transformer, SkyCar,
        PoliceBoat, ClownCar, DonutTruck, TowTruck, StormCar, BubbleCar, Motorbike, DiscoVan, MoleDrill, Lowrider,
    }

    /// <summary>
    /// The game's voxel models, generated in code. Results are cached, so asking
    /// for the same model twice is free. Cars face +Z.
    /// </summary>
    public static partial class VoxelArt
    {
        /// <summary>Vehicles were scaled up 1.5× to match the reference (a car is most of a lane wide).</summary>
        public const float VehicleScale = 1.5f;
        public const float CarVoxel = 0.2f * VehicleScale;
        public const float TreeVoxel = 0.4f;
        public const float BuildingVoxel = 0.5f;

        static readonly Dictionary<string, (Mesh, Material[])> Cache = new();

        public static void ResetCache()
        {
            Cache.Clear();
            Doors.Clear();
        }

        /// <summary>
        /// A vehicle model; voxels in the body colour get the chosen paint finish. For
        /// template cars this is the body without the driver's door (see Door).
        /// </summary>
        public static (Mesh mesh, Material[] materials) Car(CarKind kind, Color color, PaintFinish finish = PaintFinish.Gloss)
        {
            string key = $"car_{kind}_{ColorUtility.ToHtmlStringRGB(color)}_{finish}";
            if (Cache.TryGetValue(key, out var m))
                return m;
            System.Func<Color, Material> material = c => c == color ? Materials.Paint(c, finish) : Materials.ForVehicle(c);
            if (!IsTemplateCar(kind))
                return Cache[key] = Voxel.Build(Voxels(kind, color), CarVoxel).Commit(key, material);

            // Template cars: body and driver's door share an origin so the door fits its gap.
            var full = CarBody(kind, color, out var doorCells, out var hinge);
            var centre = Voxel.CentreOf(full);
            var body = new Dictionary<Vector3Int, Color>(full);
            var door = new Dictionary<Vector3Int, Color>();
            foreach (var p in doorCells)
            {
                door[p] = full[p];
                body.Remove(p);
            }
            m = Voxel.Build(body, BodyVoxel, centre).Commit(key, material);
            if (door.Count > 0)
            {
                var doorMesh = Voxel.Build(door, BodyVoxel, centre).Commit(key + "_door", material);
                Doors[key] = (doorMesh.mesh, doorMesh.materials, (hinge - centre) * BodyVoxel);
            }
            return Cache[key] = m;
        }

        static readonly Dictionary<string, (Mesh, Material[], Vector3)> Doors = new();

        /// <summary>The driver's door of a template car and its hinge (in model space), or null.</summary>
        public static (Mesh mesh, Material[] materials, Vector3 hinge)? Door(CarKind kind, Color color, PaintFinish finish = PaintFinish.Gloss)
        {
            Car(kind, color, finish);
            return Doors.TryGetValue($"car_{kind}_{ColorUtility.ToHtmlStringRGB(color)}_{finish}", out var d) ? d : null;
        }

        static Dictionary<Vector3Int, Color> Voxels(CarKind kind, Color color) => kind switch
        {
            CarKind.Bulldozer => BulldozerVoxels(color),
            CarKind.Boat => BoatVoxels(color),
            CarKind.Plane => PlaneVoxels(color),
            CarKind.Ufo => UfoVoxels(color),
            CarKind.Tank => TankVoxels(),
            CarKind.Helicopter => HelicopterVoxels(),
            CarKind.Bus => BusVoxels(color),
            CarKind.PoliceBoat => PoliceBoatVoxels(),
            CarKind.Motorbike => MotorbikeVoxels(color),
            _ => CarBody(kind, color, out _, out _),
        };

        /// <summary>A motorbike (front = +Z): wheels built in, frame, tank, seat, forks, bars, headlight.</summary>
        static Dictionary<Vector3Int, Color> MotorbikeVoxels(Color color)
        {
            var v = new Dictionary<Vector3Int, Color>();
            var tyre = Palette.Tire;
            var dark = Palette.Hex("2A2C33");
            foreach (int cz in new[] { 2, 11 })
                for (int dz = -2; dz <= 2; dz++)
                for (int dy = -2; dy <= 2; dy++)
                    if (dz * dz + dy * dy <= 5)
                        v[V(1, 2 + dy, cz + dz)] = dz == 0 && dy == 0 ? Palette.Steel : tyre;
            Voxel.Fill(v, V(1, 3, 3), V(1, 3, 10), dark);                 // frame
            Voxel.Fill(v, V(1, 2, 5), V(1, 2, 8), Palette.Steel);         // engine
            Voxel.Fill(v, V(0, 4, 6), V(2, 5, 8), color);                 // tank
            Voxel.Fill(v, V(0, 4, 3), V(2, 4, 5), dark);                  // seat
            Voxel.Fill(v, V(1, 4, 1), V(1, 5, 2), color);                 // tail
            v[V(1, 4, 0)] = Palette.Taillight;                            // tail light
            Voxel.Fill(v, V(1, 3, 10), V(1, 6, 10), Palette.Steel);       // forks
            Voxel.Fill(v, V(-1, 6, 10), V(3, 6, 10), dark);               // handlebar
            Voxel.Fill(v, V(1, 5, 11), V(1, 5, 12), color);               // nose
            v[V(1, 5, 13)] = Palette.Headlight;
            Voxel.Fill(v, V(1, 4, 13), V(1, 4, 13), color);               // front fender
            return v;
        }

        /// <summary>Wheels: 0.72 across and 0.36 wide, in fine voxels so they're round.</summary>
        public const float WheelRadius = 0.36f;
        public const float WheelWidth = 0.36f;
        const float WheelVoxel = 0.12f;
        static readonly Dictionary<CarKind, (Vector3 pos, bool front)[]> Layouts = new();

        /// <summary>
        /// Where this kind's wheels sit, in the car's space (axle centres), and which are
        /// front (steering) wheels. Empty for vehicles without separate wheels.
        /// </summary>
        public static (Vector3 pos, bool front)[] WheelLayout(CarKind kind, Color color)
        {
            if (kind is CarKind.Bulldozer or CarKind.Boat or CarKind.PoliceBoat or CarKind.Plane or CarKind.Ufo or CarKind.Tank or CarKind.Helicopter
                or CarKind.HoverCar or CarKind.Motorbike)
                return System.Array.Empty<(Vector3, bool)>();
            if (Layouts.TryGetValue(kind, out var layout))
                return layout;
            if (kind != CarKind.Bus)
                return Layouts[kind] = TemplateWheels(kind, Voxels(kind, color));
            // The bus: axles at rows 4 and 22, just outside its 9-wide body.
            var voxels = BusVoxels(color);
            var (lo, hi) = Bounds(voxels);
            float scale = WheelScale(kind);
            Vector3 ToModel(float x, float z) => new(
                (x - (lo.x + hi.x + 1) / 2f) * CarVoxel, WheelRadius * scale, (z - (lo.z + hi.z + 1) / 2f) * CarVoxel);
            layout = new[]
            {
                (ToModel(-0.6f, 22f), true), (ToModel(9.6f, 22f), true),
                (ToModel(-0.6f, 4f), false), (ToModel(9.6f, 4f), false),
            };
            return Layouts[kind] = layout;
        }

        /// <summary>
        /// A round wheel centred on its axle: a chunky tyre with a chrome rim and a dark
        /// hub on the outer (+X) face.
        /// </summary>
        public static (Mesh mesh, Material[] materials) Wheel()
        {
            const string key = "wheel";
            if (Cache.TryGetValue(key, out var m))
                return m;
            var v = new Dictionary<Vector3Int, Color>();
            for (int y = 0; y < 6; y++)
            for (int z = 0; z < 6; z++)
            {
                if ((y is 0 or 5) && (z is 0 or 5))
                    continue;                                   // round off the corners
                bool inner = y is >= 1 and <= 4 && z is >= 1 and <= 4;
                bool hub = y is 2 or 3 && z is 2 or 3;
                v[V(0, y, z)] = Palette.Tire;
                v[V(1, y, z)] = Palette.Tire;
                v[V(2, y, z)] = hub ? Palette.Bumper : inner ? Palette.Steel : Palette.Tire;
            }
            Cache[key] = m = Voxel.Build(v, WheelVoxel).Commit(key, Materials.ForVehicle);
            return m;
        }

        static (Vector3Int lo, Vector3Int hi) Bounds(Dictionary<Vector3Int, Color> v)
        {
            var lo = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);
            var hi = new Vector3Int(int.MinValue, int.MinValue, int.MinValue);
            foreach (var p in v.Keys)
            {
                lo = Vector3Int.Min(lo, p);
                hi = Vector3Int.Max(hi, p);
            }
            return (lo, hi);
        }

        public const float LampVoxel = 0.25f;
        /// <summary>Streetlamp head (the light source) relative to the pole's foot, arm along +Z.</summary>
        public static readonly Vector3 LampHeadOffset = new(0f, 4.125f, 1.125f);
        /// <summary>The model's origin sits this far along +Z from the pole (Voxel.Build centres it).</summary>
        public const float LampPoleOffset = 0.5f;

        /// <summary>A streetlamp: base, pole, arm and a glowing head.</summary>
        public static (Mesh mesh, Material[] materials) StreetLamp()
        {
            const string key = "streetlamp";
            if (Cache.TryGetValue(key, out var m))
                return m;
            var v = new Dictionary<Vector3Int, Color>();
            Voxel.Fill(v, V(-1, 0, -1), V(1, 0, 1), Palette.LampPole);               // base
            Voxel.Fill(v, V(0, 1, 0), V(0, 17, 0), Palette.LampPole);                // pole
            Voxel.Fill(v, V(0, 17, 1), V(0, 17, 5), Palette.LampPole);               // arm
            Voxel.Fill(v, V(-1, 16, 4), V(1, 16, 5), Palette.LampGlow);              // lamp head
            Cache[key] = m = Voxel.Build(v, LampVoxel).Commit(key,
                c => c == Palette.LampGlow ? Materials.StreetLamp() : Materials.Surface(c, "metal", 0.45f, 0.6f));
            return m;
        }

        public static (Mesh mesh, Material[] materials) Tree(int variant)
        {
            string key = $"tree_{variant}";
            if (!Cache.TryGetValue(key, out var m))
                Cache[key] = m = Voxel.Build(TreeVoxels(variant), TreeVoxel).Commit(key);
            return m;
        }

        public const float CharacterVoxel = 0.15f;      // ≈1.8 tall: about the height of a car roof
        static readonly Color SkinTone = Palette.Hex("E8B48A");
        static readonly Color Hair = Palette.Hex("3A2A1F");
        static readonly Color Pants = Palette.Hex("2E3A5C");

        /// <summary>
        /// The on-foot character: body (torso + head) plus one leg and one arm mesh
        /// that are reused for both sides and swung while running. Faces +Z.
        /// </summary>
        /// <summary>
        /// A person: body (torso + head) plus one leg and one arm mesh reused for both
        /// sides. hat gives a police / army cap with a peak and a chest badge; pants
        /// overrides the trouser colour (uniforms).
        /// </summary>
        public static ((Mesh, Material[]) body, (Mesh, Material[]) leg, (Mesh, Material[]) arm) Character(Color shirt, Color? hat = null, Color? pants = null, Color? skin = null, Color? hair = null, CharacterLook look = default)
        {
            var skinTone = skin ?? SkinTone;
            var hairColor = hair ?? Hair;
            string key = $"chr_{ColorUtility.ToHtmlStringRGB(shirt)}_{(hat.HasValue ? ColorUtility.ToHtmlStringRGB(hat.Value) : "-")}_{(pants.HasValue ? ColorUtility.ToHtmlStringRGB(pants.Value) : "-")}_{ColorUtility.ToHtmlStringRGB(skinTone)}_{ColorUtility.ToHtmlStringRGB(hairColor)}_{look.Key}";
            if (!Cache.TryGetValue(key + "_body", out var body))
            {
                var v = new Dictionary<Vector3Int, Color>();
                Voxel.Fill(v, V(0, 0, 0), V(5, 3, 2), shirt);                       // torso
                Voxel.Fill(v, V(1, 4, 0), V(4, 7, 3), skinTone);                     // head
                Hairdo(v, look.Hair, hairColor, skinTone);
                Voxel.Fill(v, V(0, 0, 0), V(5, 0, 2), Palette.Bumper);               // belt
                v[V(2, 0, 3)] = Palette.Hub;                                          // buckle
                Voxel.Fill(v, V(2, 3, 3), V(3, 3, 3), Color.Lerp(shirt, Color.white, 0.4f));   // collar
                v[V(2, 5, 3)] = Palette.PoliceDark;                                   // eyes
                v[V(3, 5, 3)] = Palette.PoliceDark;
                Accessories(v, look);
                if (hat.HasValue)
                {
                    Voxel.Fill(v, V(1, 7, 0), V(4, 8, 3), hat.Value);                // cap
                    Voxel.Fill(v, V(1, 7, 4), V(4, 7, 4), Palette.PoliceDark);       // peak
                    v[V(2, 8, 3)] = Palette.Accent;                                   // cap badge
                    v[V(1, 2, 3)] = Palette.Accent;                                   // chest badge
                }
                // Same origin with or without the cap's peak, so every person stands in the same place.
                Cache[key + "_body"] = body = Voxel.Build(v, CharacterVoxel, new Vector3(3f, 0f, 2f)).Commit(key + "_body");

                var leg = new Dictionary<Vector3Int, Color>();
                Voxel.Fill(leg, V(0, 0, 0), V(1, 3, 1), pants ?? Pants);
                Voxel.Fill(leg, V(0, 0, 0), V(1, 0, 2), Palette.PoliceDark);          // shoe
                Cache[key + "_leg"] = Voxel.Build(leg, CharacterVoxel).Commit(key + "_leg");

                var arm = new Dictionary<Vector3Int, Color>();
                Voxel.Fill(arm, V(0, 1, 0), V(0, 3, 1), shirt);
                Voxel.Fill(arm, V(0, 0, 0), V(0, 0, 1), skinTone);                  // hand
                Cache[key + "_arm"] = Voxel.Build(arm, CharacterVoxel).Commit(key + "_arm");
            }
            return (body, Cache[key + "_leg"], Cache[key + "_arm"]);
        }

        /// <summary>The hair on a character's head (head is x 1-4, y 4-7, z 0-3; the face is z 3).</summary>
        static void Hairdo(Dictionary<Vector3Int, Color> v, HairStyle style, Color hair, Color skin)
        {
            switch (style)
            {
                case HairStyle.Bald:
                    Voxel.Fill(v, V(1, 5, 0), V(4, 5, 0), hair);                  // a fringe round the back only
                    break;
                case HairStyle.Mohawk:
                    Voxel.Fill(v, V(2, 7, 0), V(3, 8, 3), hair);                  // a tall strip down the middle
                    v[V(2, 9, 1)] = hair;
                    v[V(3, 9, 2)] = hair;
                    break;
                default:
                    Voxel.Fill(v, V(1, 7, 0), V(4, 7, 3), hair);                  // top
                    Voxel.Fill(v, V(1, 5, 0), V(4, 6, 0), hair);                  // back of head
                    Voxel.Fill(v, V(1, 6, 1), V(1, 6, 2), hair);                  // over the ears
                    Voxel.Fill(v, V(4, 6, 1), V(4, 6, 2), hair);
                    if (style == HairStyle.Spiky)
                        foreach (var x in new[] { 1, 3 })
                            foreach (var z in new[] { 0, 2 })
                                v[V(x + (z == 2 ? 1 : 0), 8, z)] = hair;           // spikes on top
                    else if (style == HairStyle.Long)
                    {
                        Voxel.Fill(v, V(1, 2, -1), V(4, 6, -1), hair);            // down the back
                        Voxel.Fill(v, V(0, 4, 0), V(0, 6, 2), hair);              // over the shoulders
                        Voxel.Fill(v, V(5, 4, 0), V(5, 6, 2), hair);
                    }
                    break;
            }
        }

        /// <summary>Hat, sunglasses and backpack.</summary>
        static void Accessories(Dictionary<Vector3Int, Color> v, CharacterLook look)
        {
            var c = look.HatColor.a > 0f ? look.HatColor : Palette.PoliceDark;
            var dark = Color.Lerp(c, Color.black, 0.35f);
            if (look.Hat is HatKind.Cap or HatKind.Crown)
            {
                v.Remove(V(2, 9, 1));                                         // a mohawk's tips stay under the hat
                v.Remove(V(3, 9, 2));
            }
            switch (look.Hat)
            {
                case HatKind.Cap:
                    Voxel.Fill(v, V(1, 7, 0), V(4, 8, 3), c);
                    Voxel.Fill(v, V(1, 7, 4), V(4, 7, 5), dark);                  // peak
                    break;
                case HatKind.Beanie:
                    Voxel.Fill(v, V(1, 7, 0), V(4, 8, 3), c);
                    Voxel.Fill(v, V(1, 7, 0), V(4, 7, 3), dark);                  // turned-up rim
                    v[V(2, 9, 1)] = Color.white;                                  // bobble
                    v[V(3, 9, 2)] = Color.white;
                    break;
                case HatKind.Cowboy:
                    Voxel.Fill(v, V(0, 8, -1), V(5, 8, 4), c);                    // wide brim
                    Voxel.Fill(v, V(1, 9, 0), V(4, 10, 3), c);                    // crown
                    Voxel.Fill(v, V(1, 9, 0), V(4, 9, 3), dark);                  // band
                    break;
                case HatKind.Crown:
                    var gold = Palette.Hex("F2C230");
                    Voxel.Fill(v, V(1, 8, 0), V(4, 8, 3), gold);
                    foreach (var p in new[] { V(1, 9, 0), V(4, 9, 0), V(1, 9, 3), V(4, 9, 3) })
                        v[p] = gold;                                              // points
                    v[V(2, 8, 4)] = Palette.SirenRed;                             // jewel at the front
                    break;
                case HatKind.Headband:
                    Voxel.Fill(v, V(1, 6, 0), V(4, 6, 3), c);
                    v[V(1, 6, -1)] = c;                                           // knot tails at the back
                    v[V(2, 5, -1)] = c;
                    v[V(2, 6, 3)] = v[V(3, 6, 3)] = c;
                    break;
            }
            if (look.Glasses)
            {
                Voxel.Fill(v, V(1, 5, 4), V(4, 5, 4), Palette.Hex("15171C"));     // sunglasses
                v[V(1, 6, 4)] = Palette.Hex("15171C");
                v[V(4, 6, 4)] = Palette.Hex("15171C");
            }
            if (look.Backpack)
            {
                var bag = look.BackpackColor.a > 0f ? look.BackpackColor : Palette.Hex("C0392B");
                Voxel.Fill(v, V(1, 0, -2), V(4, 3, -1), bag);
                Voxel.Fill(v, V(2, 1, -3), V(3, 2, -3), Color.Lerp(bag, Color.black, 0.3f));   // front pocket
            }
        }

        /// <summary>A building with the given footprint (in voxels) and number of floors.</summary>
        public static (Mesh mesh, Material[] materials) Building(int width, int depth, int floors, int variant)
        {
            string key = $"bld_{width}_{depth}_{floors}_{variant}";
            if (!Cache.TryGetValue(key, out var m))
                Cache[key] = m = Voxel.Build(BuildingVoxels(width, depth, floors, variant), BuildingVoxel).Commit(key);
            return m;
        }

        static Vector3Int V(int x, int y, int z) => new(x, y, z);

        // --- Special vehicles (front = +Z). ---

        static Dictionary<Vector3Int, Color> BulldozerVoxels(Color color)
        {
            var v = new Dictionary<Vector3Int, Color>();
            Color body = Palette.Hex("F2B41C"), dark = Palette.Bumper;
            Voxel.Fill(v, V(-1, 0, 1), V(0, 2, 12), Palette.Tire);           // tracks
            Voxel.Fill(v, V(6, 0, 1), V(7, 2, 12), Palette.Tire);
            Voxel.Fill(v, V(1, 1, 1), V(5, 3, 12), body);                    // body
            Voxel.Fill(v, V(1, 4, 2), V(5, 7, 7), color);                    // cabin in the skin colour
            Voxel.Fill(v, V(1, 5, 7), V(5, 6, 7), Palette.Glass);
            Voxel.Fill(v, V(1, 5, 2), V(5, 6, 2), Palette.Glass);
            Voxel.Fill(v, V(1, 8, 2), V(5, 8, 7), body);
            Voxel.Fill(v, V(-2, 0, 15), V(8, 3, 15), dark);                  // blade
            Voxel.Fill(v, V(2, 2, 13), V(4, 2, 14), dark);                   // blade arms
            v[V(3, 4, 0)] = dark; v[V(3, 5, 0)] = dark;                      // exhaust
            return v;
        }

        static Dictionary<Vector3Int, Color> BoatVoxels(Color color)
        {
            var v = new Dictionary<Vector3Int, Color>();
            for (int z = 0; z < 16; z++)
            {
                // Hull narrows to a point at the bow.
                int half = z < 10 ? 3 : Mathf.Max(0, 3 - (z - 9) / 2);
                Voxel.Fill(v, V(3 - half, 0, z), V(3 + half, 0, z), Palette.White);
                Voxel.Fill(v, V(3 - half, 1, z), V(3 + half, 1, z), color);
            }
            Voxel.Fill(v, V(1, 2, 2), V(5, 2, 8), Palette.Hex("C9A77C"));    // wooden deck
            Voxel.Fill(v, V(1, 2, 9), V(5, 3, 9), Palette.Glass);            // windshield
            Voxel.Fill(v, V(2, 2, 0), V(4, 3, 0), Palette.Bumper);           // outboard motor
            return v;
        }

        /// <summary>
        /// A police / SWAT boat: a bigger, darker hull than the speedboat, a white
        /// stripe, a wheelhouse with a light bar, a push-bow and twin outboards.
        /// </summary>
        static Dictionary<Vector3Int, Color> PoliceBoatVoxels()
        {
            var v = new Dictionary<Vector3Int, Color>();
            Color hull = Palette.PoliceDark, deck = Palette.Hex("3A4150");
            for (int z = 0; z < 20; z++)
            {
                int half = z < 13 ? 4 : Mathf.Max(0, 4 - (z - 12) / 2);     // tapers to the bow
                Voxel.Fill(v, V(4 - half, 0, z), V(4 + half, 0, z), Palette.White);
                Voxel.Fill(v, V(4 - half, 1, z), V(4 + half, 2, z), hull);
                if (half > 0)
                    Voxel.Fill(v, V(5 - half, 2, z), V(3 + half, 2, z), deck);
                v[V(4 - half, 2, z)] = Palette.White;                    // white stripe round the gunwale
                v[V(4 + half, 2, z)] = Palette.White;
            }
            Voxel.Fill(v, V(2, 3, 6), V(6, 5, 11), hull);                   // wheelhouse
            Voxel.Fill(v, V(2, 4, 11), V(6, 4, 11), Palette.Glass);
            Voxel.Fill(v, V(2, 4, 7), V(2, 4, 10), Palette.Glass);
            Voxel.Fill(v, V(6, 4, 7), V(6, 4, 10), Palette.Glass);
            Voxel.Fill(v, V(2, 6, 6), V(6, 6, 11), Palette.White);           // roof
            Voxel.Fill(v, V(2, 7, 8), V(3, 7, 9), Palette.SirenRed);         // light bar
            v[V(4, 7, 8)] = Palette.White; v[V(4, 7, 9)] = Palette.White;
            Voxel.Fill(v, V(5, 7, 8), V(6, 7, 9), Palette.SirenBlue);
            Voxel.Fill(v, V(3, 1, 20), V(5, 3, 20), Palette.Bumper);         // push-bow
            foreach (int x in new[] { 2, 6 })
                Voxel.Fill(v, V(x, 1, -1), V(x, 4, -1), Palette.Bumper);     // twin outboards
            return v;
        }

        static Dictionary<Vector3Int, Color> PlaneVoxels(Color color)
        {
            var v = new Dictionary<Vector3Int, Color>();
            Voxel.Fill(v, V(2, 1, 0), V(4, 3, 15), color);                   // fuselage
            Voxel.Fill(v, V(3, 1, 16), V(3, 2, 17), color);                  // nose
            Voxel.Fill(v, V(2, 3, 9), V(4, 4, 12), Palette.Glass);           // cockpit
            Voxel.Fill(v, V(-6, 2, 6), V(12, 2, 9), Palette.White);          // wings
            Voxel.Fill(v, V(-6, 2, 6), V(-6, 2, 9), Palette.SirenRed);       // wingtip lights
            Voxel.Fill(v, V(12, 2, 6), V(12, 2, 9), Palette.Accent);
            Voxel.Fill(v, V(-1, 2, 0), V(7, 2, 1), Palette.White);           // tailplane
            Voxel.Fill(v, V(3, 4, 0), V(3, 6, 2), color);                    // fin
            Voxel.Fill(v, V(2, 0, 4), V(4, 0, 5), Palette.Tire);             // landing gear
            v[V(3, 0, 13)] = Palette.Tire;
            v[V(3, 1, -1)] = Palette.Fire;                                   // jet exhaust
            return v;
        }

        /// <summary>A city bus: 9 wide, 27 long, a strip of windows and a destination sign.</summary>
        static Dictionary<Vector3Int, Color> BusVoxels(Color color)
        {
            var v = new Dictionary<Vector3Int, Color>();
            var lower = Color.Lerp(color, Color.black, 0.25f);
            Voxel.Fill(v, V(0, 1, 0), V(8, 1, 26), lower);
            Voxel.Fill(v, V(0, 2, 0), V(8, 7, 26), color);
            Voxel.Fill(v, V(0, 8, 0), V(8, 8, 26), Palette.White);                  // white roof
            for (int z = 2; z < 25; z += 3)                                          // side windows
            {
                Voxel.Fill(v, V(0, 4, z), V(0, 6, z + 1), Palette.Glass);
                Voxel.Fill(v, V(8, 4, z), V(8, 6, z + 1), Palette.Glass);
            }
            Voxel.Fill(v, V(1, 3, 26), V(7, 6, 26), Palette.Glass);                 // windscreen
            Voxel.Fill(v, V(2, 7, 26), V(6, 7, 26), Palette.Accent);                // destination sign
            Voxel.Fill(v, V(1, 1, 26), V(7, 1, 26), Palette.Bumper);
            foreach (int x in new[] { 0, 8 })
            {
                v[V(x, 2, 26)] = Palette.Headlight;
                v[V(x, 2, 0)] = Palette.Taillight;
            }
            Voxel.Fill(v, V(1, 0, 4), V(7, 0, 22), Palette.Bumper);                 // underbody
            return v;
        }

        static Dictionary<Vector3Int, Color> TankVoxels()
        {
            var v = new Dictionary<Vector3Int, Color>();
            Color hull = Palette.Army, dark = Color.Lerp(Palette.Army, Color.black, 0.35f);
            Voxel.Fill(v, V(-2, 0, 0), V(0, 2, 17), Palette.Tire);                 // tracks
            Voxel.Fill(v, V(8, 0, 0), V(10, 2, 17), Palette.Tire);
            for (int z = 1; z < 17; z += 3)                                          // road wheels
            {
                v[V(-3, 1, z)] = dark;
                v[V(11, 1, z)] = dark;
            }
            Voxel.Fill(v, V(-2, 3, 0), V(10, 3, 17), dark);                         // track guards
            Voxel.Fill(v, V(1, 1, 1), V(7, 4, 16), hull);                           // hull
            Voxel.Fill(v, V(2, 5, 5), V(6, 7, 12), hull);                           // turret
            Voxel.Fill(v, V(3, 8, 7), V(5, 8, 9), dark);                            // hatch
            Voxel.Fill(v, V(4, 6, 13), V(4, 6, 23), dark);                          // barrel
            Voxel.Fill(v, V(3, 5, 22), V(5, 7, 23), dark);                          // muzzle
            Voxel.Fill(v, V(3, 5, 9), V(5, 5, 10), Palette.ArmyStar);
            return v;
        }

        static Dictionary<Vector3Int, Color> HelicopterVoxels()
        {
            var v = new Dictionary<Vector3Int, Color>();
            Color body = Palette.PoliceDark, trim = Palette.PoliceBody;
            Voxel.Fill(v, V(1, 2, 6), V(6, 6, 16), body);                           // cabin
            Voxel.Fill(v, V(1, 3, 15), V(6, 5, 17), Palette.Glass);                 // nose glass
            Voxel.Fill(v, V(0, 4, 8), V(0, 5, 13), Palette.Glass);                  // side windows
            Voxel.Fill(v, V(7, 4, 8), V(7, 5, 13), Palette.Glass);
            Voxel.Fill(v, V(1, 3, 6), V(6, 3, 14), trim);                           // police stripe
            Voxel.Fill(v, V(3, 4, -6), V(4, 5, 5), body);                           // tail boom
            Voxel.Fill(v, V(3, 6, -6), V(4, 8, -4), body);                          // tail fin
            Voxel.Fill(v, V(2, 4, -6), V(5, 4, -6), trim);                          // tail rotor
            Voxel.Fill(v, V(-1, 0, 7), V(-1, 0, 15), Palette.Hub);                  // skids
            Voxel.Fill(v, V(8, 0, 7), V(8, 0, 15), Palette.Hub);
            Voxel.Fill(v, V(0, 1, 9), V(0, 1, 9), Palette.Hub);
            Voxel.Fill(v, V(7, 1, 9), V(7, 1, 9), Palette.Hub);
            Voxel.Fill(v, V(0, 1, 13), V(0, 1, 13), Palette.Hub);
            Voxel.Fill(v, V(7, 1, 13), V(7, 1, 13), Palette.Hub);
            Voxel.Fill(v, V(3, 7, 10), V(4, 7, 11), Palette.Bumper);                // rotor mast
            v[V(2, 2, 17)] = Palette.SirenRed;
            v[V(5, 2, 17)] = Palette.SirenBlue;
            return v;
        }

        /// <summary>A stack of green banknotes with a paper band: the cash pickup.</summary>
        public static (Mesh mesh, Material[] materials) CashStack()
        {
            const string key = "cash";
            if (Cache.TryGetValue(key, out var m))
                return m;
            var v = new Dictionary<Vector3Int, Color>();
            for (int y = 0; y < 3; y++)
                Voxel.Fill(v, V(0, y, 0), V(8, y, 4), y % 2 == 0 ? Palette.CashGreen : Palette.CashDark);
            Voxel.Fill(v, V(3, 0, -1), V(5, 3, 5), Palette.White);                   // paper band
            Voxel.Fill(v, V(0, 3, 0), V(8, 3, 4), Palette.CashGreen);                 // top bill
            Voxel.Fill(v, V(3, 3, 0), V(5, 3, 4), Palette.White);
            v[V(4, 3, 2)] = Palette.CashDark;                                          // the "$" mark
            v[V(1, 3, 2)] = Palette.CashDark;
            v[V(7, 3, 2)] = Palette.CashDark;
            Cache[key] = m = Voxel.Build(v, 0.2f).Commit(key,
                c => c == Palette.CashGreen ? Materials.Emissive(c, 0.35f) : Materials.For(c));
            return m;
        }

        /// <summary>A chunky pixel heart: the health pickup.</summary>
        public static (Mesh mesh, Material[] materials) Heart()
        {
            const string key = "heart";
            if (Cache.TryGetValue(key, out var m))
                return m;
            string[] rows =
            {
                ".XX.XX.",
                "XXXXXXX",
                "XXXXXXX",
                ".XXXXX.",
                "..XXX..",
                "...X...",
            };
            var v = new Dictionary<Vector3Int, Color>();
            for (int r = 0; r < rows.Length; r++)
            for (int x = 0; x < rows[r].Length; x++)
                if (rows[r][x] == 'X')
                    for (int z = 0; z < 2; z++)
                        v[V(x, rows.Length - 1 - r, z)] = r == 1 && x == 1 ? Palette.White : Palette.HeartRed;
            Cache[key] = m = Voxel.Build(v, 0.2f).Commit(key, c => c == Palette.HeartRed ? Materials.Emissive(c, 0.5f) : Materials.For(c));
            return m;
        }

        /// <summary>A police spike strip, length voxels long (along X): a dark belt studded with steel spikes.</summary>
        public static (Mesh mesh, Material[] materials) SpikeStrip(int length)
        {
            string key = $"spikes_{length}";
            if (Cache.TryGetValue(key, out var m))
                return m;
            var belt = Palette.Hex("2A2C33");
            var steel = Palette.Hex("D7DCE3");
            var v = new Dictionary<Vector3Int, Color>();
            for (int x = 0; x < length; x++)
            {
                for (int z = -1; z <= 1; z++)
                    v[V(x, 0, z)] = belt;
                if (x % 2 == 0)
                    v[V(x, 1, (x / 2) % 2 == 0 ? -1 : 1)] = steel;     // spikes, staggered
                if (x % 4 == 1)
                    v[V(x, 1, 0)] = steel;
            }
            // Yellow-and-black ends so it reads as a police device.
            foreach (int x in new[] { 0, 1, length - 2, length - 1 })
                for (int z = -1; z <= 1; z++)
                    v[V(x, 0, z)] = (x + z) % 2 == 0 ? Palette.RoadYellow : belt;
            Cache[key] = m = Voxel.Build(v, 0.2f, new Vector3(length / 2f, 0f, 0f)).Commit(key);
            return m;
        }

        /// <summary>A power-up crate: a glowing amber box with a "?" on every side.</summary>
        public static (Mesh mesh, Material[] materials) PowerBox()
        {
            const string key = "powerbox";
            if (Cache.TryGetValue(key, out var m))
                return m;
            var amber = Palette.Hex("F2A230");
            var edge = Palette.Hex("B8641C");
            var mark = Palette.White;
            var v = new Dictionary<Vector3Int, Color>();
            for (int x = 0; x < 7; x++)
            for (int y = 0; y < 7; y++)
            for (int z = 0; z < 7; z++)
            {
                int edges = (x == 0 || x == 6 ? 1 : 0) + (y == 0 || y == 6 ? 1 : 0) + (z == 0 || z == 6 ? 1 : 0);
                if (edges > 0)
                    v[V(x, y, z)] = edges >= 2 ? edge : amber;          // dark frame round the edges
            }
            // "?" (3 wide, 5 tall) on all four sides, one voxel proud of the face.
            string[] q = { "XXX", "..X", ".X.", "...", ".X." };
            for (int r = 0; r < q.Length; r++)
            for (int c = 0; c < 3; c++)
            {
                if (q[r][c] != 'X')
                    continue;
                int y = 5 - r, a = 2 + c;
                v[V(a, y, 7)] = mark;
                v[V(6 - a, y, -1)] = mark;
                v[V(-1, y, a)] = mark;
                v[V(7, y, 6 - a)] = mark;
            }
            Cache[key] = m = Voxel.Build(v, 0.2f, new Vector3(3.5f, 3.5f, 3.5f)).Commit(key, c => c == amber ? Materials.Emissive(c, 0.6f) : Materials.For(c));
            return m;
        }

        /// <summary>The helicopter's main rotor: two long blades, spun in code.</summary>
        public static (Mesh mesh, Material[] materials) Rotor()
        {
            const string key = "rotor";
            if (Cache.TryGetValue(key, out var m))
                return m;
            var v = new Dictionary<Vector3Int, Color>();
            Voxel.Fill(v, V(-16, 0, 0), V(16, 0, 0), Palette.Bumper);
            Voxel.Fill(v, V(0, 0, -16), V(0, 0, 16), Palette.Bumper);
            Cache[key] = m = Voxel.Build(v, CarVoxel).Commit(key, Materials.ForVehicle);
            return m;
        }

        static Dictionary<Vector3Int, Color> UfoVoxels(Color color)
        {
            var v = new Dictionary<Vector3Int, Color>();
            Color metal = Palette.Hex("C9D1DB");
            for (int x = -6; x <= 6; x++)
            for (int z = -6; z <= 6; z++)
            {
                float r = Mathf.Sqrt(x * x + z * z);
                if (r <= 6.3f)
                    v[V(x, 1, z)] = r > 5.3f ? color : metal;                // disc with a coloured rim
                if (r <= 4.3f)
                    v[V(x, 0, z)] = metal;
                if (r <= 3.3f)
                    v[V(x, 2, z)] = metal;
                if (r <= 2.3f)
                    v[V(x, 3, z)] = Palette.Nitro;                           // glass dome
                if (r <= 1.3f)
                    v[V(x, 4, z)] = Palette.Nitro;
                if (r > 5.3f && r <= 6.3f && (x + z) % 3 == 0)
                    v[V(x, 1, z)] = Palette.Accent;                          // rim lights
            }
            return v;
        }

        // --- Trees ---

        static Dictionary<Vector3Int, Color> TreeVoxels(int variant)
        {
            var rng = new System.Random(variant * 7919 + 1);
            var v = new Dictionary<Vector3Int, Color>();
            int height = rng.Next(2, 5);
            Voxel.Fill(v, V(0, 0, 0), V(0, height, 0), Palette.Trunk);
            int r = rng.Next(1, 3);
            for (int x = -r; x <= r; x++)
            for (int z = -r; z <= r; z++)
            for (int y = height + 1; y < height + 2 + r * 2; y++)
            {
                // Trim the corners for a rounder canopy.
                bool corner = Mathf.Abs(x) == r && Mathf.Abs(z) == r;
                if (corner && (y == height + 1 || y == height + 1 + r * 2))
                    continue;
                v[V(x, y, z)] = Palette.Leaves[rng.Next(Palette.Leaves.Length)];
            }
            return v;
        }

        // --- Buildings ---

        enum BuildingStyle { Office, Shops, Apartments, Tower }

        /// <summary>
        /// A building in one of four styles, picked from the variant and height:
        /// offices (framed window columns, corner pilasters, AC units, sometimes a water
        /// tower), shop blocks (glass shopfronts, awnings, a rooftop sign), apartments
        /// (balconies, a pitched roof when low) and towers (a set-back top with an
        /// antenna). Hollow shell; the front faces +Z (door and awning side).
        /// </summary>
        static Dictionary<Vector3Int, Color> BuildingVoxels(int width, int depth, int floors, int variant)
        {
            var rng = new System.Random(variant);
            var style = floors >= 5 ? BuildingStyle.Tower : (BuildingStyle)(Mathf.Abs(variant) % 3);
            Color wall = Palette.Walls[Mathf.Abs(variant) % Palette.Walls.Length];
            Color trim = Color.Lerp(wall, Color.black, 0.18f);
            Color frame = Color.Lerp(wall, Color.white, 0.55f);
            const int floorH = 4;
            int height = floors * floorH;
            var v = new Dictionary<Vector3Int, Color>();

            // Towers step in for the top third of their height.
            int setbackFrom = style == BuildingStyle.Tower ? height * 2 / 3 : int.MaxValue;
            int window = style == BuildingStyle.Tower ? 2 : 3;          // window column spacing

            for (int y = 0; y < height; y++)
            {
                int inset = y >= setbackFrom ? 2 : 0;
                int inFloor = y % floorH;
                for (int x = inset; x < width - inset; x++)
                for (int z = inset; z < depth - inset; z++)
                {
                    bool edgeX = x == inset || x == width - 1 - inset, edgeZ = z == inset || z == depth - 1 - inset;
                    if (!edgeX && !edgeZ)
                        continue;
                    Color c = wall;
                    int along = edgeX ? z : x;
                    if (edgeX && edgeZ)
                        c = trim;                                           // corner pilasters
                    else if (inFloor == 0)
                        c = trim;                                           // band between floors
                    else if (inFloor is 1 or 2 && along % window != 0)
                        c = rng.NextDouble() < 0.28 ? Palette.WindowLit : Palette.Window;   // lit at night
                    else if (inFloor == 3 && along % window != 0 && style != BuildingStyle.Tower)
                        c = frame;                                          // lintel over each window
                    v[V(x, y, z)] = c;
                }
            }

            // Ground floor: shopfronts and an awning on shops and offices; a door everywhere.
            if (style is BuildingStyle.Shops or BuildingStyle.Office)
            {
                for (int x = 1; x < width - 1; x++)
                    Voxel.Fill(v, V(x, 1, depth - 1), V(x, 2, depth - 1), Palette.Glass);
                var awning = Palette.Awnings[Mathf.Abs(variant / 7) % Palette.Awnings.Length];
                for (int x = 1; x < width - 1; x++)
                    v[V(x, 3, depth)] = x % 2 == 0 ? awning : Palette.White;
            }
            int door = width / 2;
            Voxel.Fill(v, V(door, 0, depth - 1), V(door + 1, 2, depth - 1), Palette.Door);

            // Apartments: balconies with white railings on the front.
            if (style == BuildingStyle.Apartments)
                for (int f = 1; f < floors; f++)
                    for (int x = 2; x + 2 < width - 1; x += window * 2)
                    {
                        int y = f * floorH;
                        Voxel.Fill(v, V(x, y, depth), V(x + 2, y, depth), trim);                        // slab
                        Voxel.Fill(v, V(x, y + 1, depth + 1), V(x + 2, y + 1, depth + 1), Palette.White);   // railing
                        v[V(x, y + 1, depth)] = Palette.White;
                        v[V(x + 2, y + 1, depth)] = Palette.White;
                    }

            // Low apartment blocks get a pitched roof: rows step in from the long sides to a ridge.
            if (style == BuildingStyle.Apartments && floors <= 3)
            {
                var roof = Palette.Roofs[Mathf.Abs(variant) % Palette.Roofs.Length];
                for (int step = 0; step <= (depth - 1) / 2; step++)
                {
                    int y = height + step;
                    Voxel.Fill(v, V(-1, y, step - 1), V(width, y, step - 1), roof);
                    Voxel.Fill(v, V(-1, y, depth - step), V(width, y, depth - step), roof);
                    Voxel.Fill(v, V(0, y, step), V(0, y, depth - 1 - step), wall);              // gable ends
                    Voxel.Fill(v, V(width - 1, y, step), V(width - 1, y, depth - 1 - step), wall);
                }
                Voxel.Fill(v, V(width / 3, height, depth / 2), V(width / 3, height + depth / 2 + 1, depth / 2), Palette.Brick);   // chimney
                return v;
            }

            // Flat roof with a parapet.
            int inTop = style == BuildingStyle.Tower ? 2 : 0;
            int w0 = inTop, w1 = width - 1 - inTop, d0 = inTop, d1 = depth - 1 - inTop;
            Voxel.Fill(v, V(w0 + 1, height - 1, d0 + 1), V(w1 - 1, height - 1, d1 - 1), Palette.Roof);
            for (int x = w0; x <= w1; x++)
            for (int z = d0; z <= d1; z++)
                if (x == w0 || z == d0 || x == w1 || z == d1)
                    v[V(x, height, z)] = style == BuildingStyle.Tower ? Palette.Neon[Mathf.Abs(variant / 2) % Palette.Neon.Length] : trim;   // towers wear a neon crown
            // AC units with dark grilles.
            int units = rng.Next(1, 4);
            for (int i = 0; i < units; i++)
            {
                int bx = rng.Next(w0 + 2, Mathf.Max(w0 + 3, w1 - 3)), bz = rng.Next(d0 + 2, Mathf.Max(d0 + 3, d1 - 3));
                Voxel.Fill(v, V(bx, height, bz), V(bx + 1, height + 1, bz + 1), Palette.RoofBox);
                v[V(bx, height + 1, bz + 1)] = Palette.Bumper;
            }
            if (style == BuildingStyle.Office && rng.NextDouble() < 0.5)
            {
                // A wooden water tank on legs.
                int tx = w1 - 4, tz = d0 + 2;
                foreach (var (lx, lz) in new[] { (0, 0), (2, 0), (0, 2), (2, 2) })
                    Voxel.Fill(v, V(tx + lx, height, tz + lz), V(tx + lx, height + 1, tz + lz), Palette.Bumper);
                Voxel.Fill(v, V(tx, height + 2, tz), V(tx + 2, height + 4, tz + 2), Palette.Wood);
                v[V(tx + 1, height + 5, tz + 1)] = Palette.Wood;
            }
            else if (style == BuildingStyle.Shops)
            {
                // A sign board on the front parapet, with white "lettering".
                var sign = Palette.Awnings[Mathf.Abs(variant / 3) % Palette.Awnings.Length];
                int s0 = width / 4, s1 = width - 1 - width / 4;
                Voxel.Fill(v, V(s0, height + 1, depth - 2), V(s1, height + 3, depth - 2), sign);
                // Neon "lettering" and a neon tube along the top: they light up after dark.
                var neon = Palette.Neon[Mathf.Abs(variant) % Palette.Neon.Length];
                for (int x = s0 + 1; x < s1; x += 2)
                    v[V(x, height + 2, depth - 1)] = neon;
                Voxel.Fill(v, V(s0, height + 4, depth - 2), V(s1, height + 4, depth - 2), neon);
            }
            else if (style == BuildingStyle.Tower)
            {
                Voxel.Fill(v, V(width / 2, height + 1, depth / 2), V(width / 2, height + 6, depth / 2), Palette.Hub);   // antenna
                v[V(width / 2, height + 7, depth / 2)] = Palette.SirenRed;
            }
            return v;
        }
    }
}
