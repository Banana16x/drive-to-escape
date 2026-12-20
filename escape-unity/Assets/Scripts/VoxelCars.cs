using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The car model standard. Every road car (player, traffic, police, special) is
    /// built from one template at a finer voxel size, so they share a quality level
    /// and a coordinate system: 11 voxels wide (x 0-10, left = 0), 22 long (z 0-21,
    /// front = +Z), body sill at y 1, beltline at y 5, glass from y 6 to the roof.
    /// The template gives each car a sloped nose and tail, raked glass with pillars,
    /// an interior, bumpers with lips, wrap-around lights, mirrors, door seams and
    /// handles, and wheel arches cut into the body so the wheels sit inside them.
    /// The driver's door (front left) is returned separately so it can swing open.
    /// </summary>
    public static partial class VoxelArt
    {
        public const int BodyW = 11, BodyL = 22;
        /// <summary>Template voxel size: the same 2.1 × 4.2 footprint as before, at finer detail.</summary>
        public const float BodyVoxel = CarVoxel * 7f / BodyW;
        const int RearAxle = 4, FrontAxle = 17;

        /// <summary>Kinds built from the car template (the rest are one-off models).</summary>
        public static bool IsTemplateCar(CarKind kind) => kind switch
        {
            CarKind.Bulldozer or CarKind.Boat or CarKind.Plane or CarKind.Ufo or CarKind.Tank
                or CarKind.Helicopter or CarKind.Bus or CarKind.PoliceBoat or CarKind.Motorbike => false,
            _ => true,
        };

        public static float VoxelSize(CarKind kind) => IsTemplateCar(kind) ? BodyVoxel : CarVoxel;

        /// <summary>Per-model shape of the cabin: where the glass starts and ends, and the roof height.</summary>
        struct CabinShape
        {
            public int From, To, Roof;
            public bool RakedRear;
        }

        static CabinShape Cabin(CarKind kind) => kind switch
        {
            CarKind.Sports or CarKind.RocketCar or CarKind.TimeMachine or CarKind.IceCar or CarKind.Transformer or CarKind.HoverCar or CarKind.StormCar
                => new CabinShape { From = 8, To = 14, Roof = 7, RakedRear = true },
            CarKind.Muscle or CarKind.FireCar => new CabinShape { From = 6, To = 13, Roof = 7, RakedRear = true },
            CarKind.Lowrider => new CabinShape { From = 5, To = 12, Roof = 7, RakedRear = true },     // long bonnet, long boot, low roof
            CarKind.Hatchback or CarKind.Teleporter => new CabinShape { From = 2, To = 14, Roof = 8 },
            CarKind.ClownCar => new CabinShape { From = 4, To = 14, Roof = 9 },            // tiny and tall
            CarKind.BubbleCar => new CabinShape { From = 6, To = 15, Roof = 8 },          // a bubble dome on top (see SpecialDetails)
            CarKind.Suv => new CabinShape { From = 3, To = 15, Roof = 9 },
            CarKind.Van or CarKind.Swat or CarKind.GhostCar or CarKind.DonutTruck or CarKind.DiscoVan => new CabinShape { From = 1, To = 17, Roof = 9 },
            CarKind.MoleDrill => new CabinShape { From = 4, To = 11, Roof = 8 },          // cab at the back, drill up front
            CarKind.Pickup or CarKind.MonsterTruck or CarKind.TowTruck => new CabinShape { From = 9, To = 15, Roof = 8 },
            CarKind.Humvee => new CabinShape { From = 5, To = 14, Roof = 8 },
            _ => new CabinShape { From = 6, To = 14, Roof = 8, RakedRear = true },   // sedan, police, taxi, sky car
        };

        /// <summary>
        /// A template car's voxels. door receives the driver's door cells (also included
        /// in the returned set, so the full car is whole); hinge is the door's front
        /// outer edge in voxel space.
        /// </summary>
        static Dictionary<Vector3Int, Color> CarBody(CarKind kind, Color color, out HashSet<Vector3Int> door, out Vector3 hinge)
        {
            var v = new Dictionary<Vector3Int, Color>();
            var cab = Cabin(kind);
            Color body = color, lower = Color.Lerp(color, Color.black, 0.3f);
            switch (kind)
            {
                case CarKind.Police: body = Palette.PoliceBody; lower = Palette.PoliceDark; break;
                case CarKind.Taxi: body = Palette.Taxi; lower = Color.Lerp(Palette.Taxi, Color.black, 0.2f); break;
                case CarKind.Swat: body = Palette.PoliceDark; lower = Palette.Hex("111318"); break;
                case CarKind.Humvee: body = Palette.Army; lower = Color.Lerp(Palette.Army, Color.black, 0.3f); break;
            }
            Color seam = Color.Lerp(body, Color.black, 0.22f), arch = Palette.Hex("15161A");
            int mid = (cab.From + cab.To) / 2;
            int last = BodyL - 1, right = BodyW - 1;

            // Underbody, sill, body sides and the beltline that is the top of hood and boot.
            Voxel.Fill(v, V(2, 0, 3), V(8, 0, 18), Palette.Bumper);
            Voxel.Fill(v, V(0, 1, 0), V(right, 1, last), lower);
            Voxel.Fill(v, V(0, 2, 0), V(right, 5, last), body);
            // Nose and tail drop away at the top corners.
            Voxel.Fill(v, V(0, 5, last), V(right, 5, last), body);
            v.Remove(V(0, 5, last)); v.Remove(V(right, 5, last));
            v.Remove(V(0, 5, 0)); v.Remove(V(right, 5, 0));
            if (kind is CarKind.Sports or CarKind.RocketCar or CarKind.TimeMachine or CarKind.IceCar or CarKind.Transformer or CarKind.HoverCar)
                Voxel.Fill(v, V(0, 5, last), V(right, 5, last), Color.clear);           // wedge nose
            foreach (var key in new List<Vector3Int>(v.Keys))
                if (v[key] == Color.clear) v.Remove(key);

            // Bumpers with a lip, front and back.
            Voxel.Fill(v, V(0, 1, last), V(right, 1, last), Palette.Bumper);                     // dark lower lip; the bumper above is painted
            Voxel.Fill(v, V(1, 1, last + 1), V(right - 1, 1, last + 1), Palette.Bumper);
            Voxel.Fill(v, V(0, 1, 0), V(right, 1, 0), Palette.Bumper);
            Voxel.Fill(v, V(1, 1, -1), V(right - 1, 1, -1), Palette.Bumper);

            // Front: headlights at the corners, amber indicators outside them, a grille between.
            Voxel.Fill(v, V(1, 3, last), V(2, 3, last), Palette.Headlight);
            Voxel.Fill(v, V(right - 2, 3, last), V(right - 1, 3, last), Palette.Headlight);
            v[V(0, 3, last)] = Palette.LightAmber;
            v[V(right, 3, last)] = Palette.LightAmber;
            Voxel.Fill(v, V(3, 3, last), V(right - 3, 3, last), Palette.Bumper);
            Voxel.Fill(v, V(4, 2, last), V(right - 4, 2, last), Palette.Hub);         // chrome grille bar

            // Rear: tail lights wrapping round the corners, reverse lights, number plate, exhaust.
            Voxel.Fill(v, V(0, 3, 0), V(2, 3, 0), Palette.Taillight);
            Voxel.Fill(v, V(right - 2, 3, 0), V(right, 3, 0), Palette.Taillight);
            v[V(0, 3, 1)] = Palette.Taillight;
            v[V(right, 3, 1)] = Palette.Taillight;
            v[V(3, 3, 0)] = Palette.ReverseLight;
            v[V(right - 3, 3, 0)] = Palette.ReverseLight;
            Voxel.Fill(v, V(4, 2, 0), V(right - 4, 2, 0), Palette.White);
            v[V(5, 2, 0)] = Palette.PoliceDark;
            v[V(2, 1, -1)] = Palette.Hub;

            // Cabin: glass all round, pillars, roof, and an interior seen through the windows.
            int glassTop = cab.Roof - 1;
            Voxel.Fill(v, V(2, 5, cab.From + 1), V(right - 2, 5, cab.To - 1), Palette.Interior);   // cabin floor
            Voxel.Fill(v, V(2, 6, cab.To - 3), V(3, 7, cab.To - 2), Palette.Seat);                  // front seats
            Voxel.Fill(v, V(right - 3, 6, cab.To - 3), V(right - 2, 7, cab.To - 2), Palette.Seat);
            if (cab.To - cab.From > 6)
                Voxel.Fill(v, V(2, 6, cab.From + 1), V(right - 2, 6, cab.From + 2), Palette.Seat);  // back seat
            v[V(3, 7, cab.To - 1)] = Palette.Bumper;                                               // steering wheel
            for (int y = 6; y <= glassTop; y++)
            {
                Voxel.Fill(v, V(1, y, cab.To), V(right - 1, y, cab.To), Palette.Glass);           // windscreen
                Voxel.Fill(v, V(1, y, cab.From), V(right - 1, y, cab.From), Palette.Glass);       // rear window
                Voxel.Fill(v, V(1, y, cab.From + 1), V(1, y, cab.To - 1), Palette.Glass);         // side windows
                Voxel.Fill(v, V(right - 1, y, cab.From + 1), V(right - 1, y, cab.To - 1), Palette.Glass);
                foreach (int z in new[] { cab.From, cab.To })                                     // A and C pillars
                {
                    v[V(1, y, z)] = body;
                    v[V(right - 1, y, z)] = body;
                }
                if (cab.To - cab.From > 4)
                {
                    v[V(1, y, mid)] = body;                                                        // B pillars
                    v[V(right - 1, y, mid)] = body;
                }
            }
            // A bright reflection strip along the top row of glass, so the windows read at a distance.
            if (glassTop > 6)
                foreach (var key in new List<Vector3Int>(v.Keys))
                    if (key.y == glassTop && v[key] == Palette.Glass)
                        v[key] = Palette.GlassShine;
            // Raked glass: the windscreen (and on saloons the rear window) leans over the bonnet.
            Voxel.Fill(v, V(2, 6, cab.To + 1), V(right - 2, 6, cab.To + 1), glassTop == 6 ? Palette.GlassShine : Palette.Glass);   // low cars: the raked screen catches the light
            if (cab.RakedRear)
                Voxel.Fill(v, V(2, 6, cab.From - 1), V(right - 2, 6, cab.From - 1), Palette.Glass);
            Voxel.Fill(v, V(1, cab.Roof, cab.From), V(right - 1, cab.Roof, cab.To), body);       // roof
            v[V(-1, 6, cab.To - 1)] = body;                                                        // mirrors
            v[V(BodyW, 6, cab.To - 1)] = body;
            v[V(0, 6, cab.To - 1)] = body;
            v[V(right, 6, cab.To - 1)] = body;

            // Door seams and handles on both sides.
            foreach (int x in new[] { 0, right })
            {
                foreach (int z in new[] { mid, cab.From + 1, cab.To })
                    if (z > 0 && z < last)
                        for (int y = 2; y <= 4; y++)
                            if (v.TryGetValue(V(x, y, z), out var c) && c == body)
                                v[V(x, y, z)] = seam;
                v[V(x, 4, mid + 2)] = Palette.Hub;
                if (cab.To - cab.From > 6)
                    v[V(x, 4, cab.From + 3)] = Palette.Hub;
            }

            ModelDetails(kind, v, cab, body, lower, mid);

            // Wheel arches: cut the body away where each wheel sits, with a dark lining inside.
            if (kind != CarKind.HoverCar)
                foreach (int axle in new[] { RearAxle, FrontAxle })
                    for (int z = axle - 2; z <= axle + 2; z++)
                    for (int y = 0; y <= 3; y++)
                    {
                        foreach (int x in new[] { 0, 1, right - 1, right })
                            v.Remove(V(x, y, z));
                        v[V(2, y, z)] = arch;
                        v[V(right - 2, y, z)] = arch;
                    }

            // The driver's (front left) door: the outer panel plus its window.
            door = new HashSet<Vector3Int>();
            for (int z = mid + 1; z < cab.To; z++)
            {
                for (int y = 1; y <= 5; y++)
                    if (v.ContainsKey(V(0, y, z))) door.Add(V(0, y, z));
                for (int y = 6; y <= glassTop; y++)
                    if (v.ContainsKey(V(1, y, z))) door.Add(V(1, y, z));
                for (int y = 0; y <= glassTop; y++)                                     // trim bolted onto the door swings with it
                    if (v.ContainsKey(V(-1, y, z))) door.Add(V(-1, y, z));
            }
            hinge = new Vector3(0f, 0f, cab.To);
            return v;
        }

        /// <summary>Each model's own details on top of the template: liveries, light bars, spoilers, beds, kits.</summary>
        static void ModelDetails(CarKind kind, Dictionary<Vector3Int, Color> v, CabinShape cab, Color body, Color lower, int mid)
        {
            int right = BodyW - 1, last = BodyL - 1, roofUp = cab.Roof + 1;
            switch (kind)
            {
                case CarKind.Sports:
                    for (int z = 0; z <= last; z++)                                                 // centre stripe
                        foreach (int y in new[] { 5, cab.Roof })
                            if (v.TryGetValue(V(5, y, z), out var c) && c == body)
                                v[V(5, y, z)] = Palette.White;
                    Spoiler(v, lower);
                    break;
                case CarKind.Muscle:
                    for (int z = 0; z <= last; z++)                                                 // twin stripes
                        foreach (int x in new[] { 4, 6 })
                            foreach (int y in new[] { 5, cab.Roof })
                                if (v.TryGetValue(V(x, y, z), out var c) && c == body)
                                    v[V(x, y, z)] = Palette.White;
                    Voxel.Fill(v, V(4, 6, 16), V(6, 6, 18), Palette.Bumper);                      // hood scoop
                    break;
                case CarKind.Police:
                    for (int z = cab.From + 1; z < cab.To; z++)                                     // black doors
                        for (int y = 1; y <= 4; y++)
                            foreach (int x in new[] { 0, right })
                                v[V(x, y, z)] = Palette.PoliceDark;
                    foreach (var key in new List<Vector3Int>(v.Keys))                               // black nose: paint only
                        if (key.z >= 15 && v[key] == body)
                            v[key] = Palette.PoliceDark;
                    LightBar(v, roofUp, mid);
                    Voxel.Fill(v, V(2, 1, last + 2), V(right - 2, 3, last + 2), Palette.Bumper);   // push bar
                    break;
                case CarKind.Taxi:
                    Voxel.Fill(v, V(4, roofUp, mid), V(6, roofUp, mid + 1), Palette.PoliceDark);
                    Voxel.Fill(v, V(4, roofUp + 1, mid), V(6, roofUp + 1, mid + 1), Palette.Accent);
                    for (int z = 0; z <= last; z += 2)                                              // chequer band
                        foreach (int x in new[] { 0, right })
                            v[V(x, 3, z)] = Palette.PoliceDark;
                    break;
                case CarKind.Swat:
                    for (int z = 1; z < last; z++)
                        foreach (int x in new[] { 0, right })
                            if (v.ContainsKey(V(x, 3, z)))
                                v[V(x, 3, z)] = Palette.White;
                    LightBar(v, roofUp, mid);
                    break;
                case CarKind.Humvee:
                    Voxel.Fill(v, V(4, 5, 17), V(6, 5, 18), Palette.ArmyStar);
                    Voxel.Fill(v, V(2, roofUp, cab.From + 1), V(2, roofUp + 2, cab.From + 1), Palette.Bumper);   // antenna
                    Voxel.Fill(v, V(0, 1, last + 1), V(right, 2, last + 1), lower);               // heavy bumper
                    break;
                case CarKind.Pickup:
                case CarKind.MonsterTruck:
                    // Open load bed behind the cab.
                    Voxel.Fill(v, V(1, 5, 1), V(right - 1, 5, cab.From - 1), Palette.Bumper);
                    Voxel.Fill(v, V(0, 6, 0), V(0, 6, cab.From - 1), body);
                    Voxel.Fill(v, V(right, 6, 0), V(right, 6, cab.From - 1), body);
                    Voxel.Fill(v, V(0, 6, 0), V(right, 6, 0), body);
                    break;
                case CarKind.Suv:
                    Voxel.Fill(v, V(2, roofUp, cab.From + 2), V(2, roofUp, cab.To - 2), Palette.Hub);   // roof rails
                    Voxel.Fill(v, V(right - 2, roofUp, cab.From + 2), V(right - 2, roofUp, cab.To - 2), Palette.Hub);
                    Voxel.Fill(v, V(4, 4, -1), V(6, 6, -1), Palette.Tire);                         // spare wheel
                    break;
                case CarKind.Van:
                    for (int y = 6; y < cab.Roof; y++)                                              // panel van: no rear side glass
                        for (int z = cab.From + 1; z < mid; z++)
                        {
                            v[V(1, y, z)] = body;
                            v[V(right - 1, y, z)] = body;
                        }
                    break;
            }
            SpecialDetails(kind, v, cab, body, lower, mid);
        }

        static void LightBar(Dictionary<Vector3Int, Color> v, int y, int mid)
        {
            Voxel.Fill(v, V(2, y, mid), V(4, y, mid + 1), Palette.SirenRed);
            Voxel.Fill(v, V(5, y, mid), V(5, y, mid + 1), Palette.White);
            Voxel.Fill(v, V(6, y, mid), V(8, y, mid + 1), Palette.SirenBlue);
        }

        static void Spoiler(Dictionary<Vector3Int, Color> v, Color lower)
        {
            v[V(2, 6, 1)] = lower;
            v[V(BodyW - 3, 6, 1)] = lower;
            Voxel.Fill(v, V(0, 7, 0), V(BodyW - 1, 7, 1), lower);
        }

        /// <summary>Wheel positions for a template car (continuous voxel space): flush with the body sides, in the arches.</summary>
        static (Vector3 pos, bool front)[] TemplateWheels(CarKind kind, Dictionary<Vector3Int, Color> voxels)
        {
            var centre = Voxel.CentreOf(voxels);
            float size = BodyVoxel, scale = WheelScale(kind);
            float radius = WheelRadius * scale / size;           // in voxels
            float halfWidth = WheelWidth * scale / size / 2f;
            bool monster = kind == CarKind.MonsterTruck;
            float left = monster ? -halfWidth - 0.5f : halfWidth - 0.1f;
            float rightX = BodyW - left;
            // Wheel pivots live on the car itself (not the raised body), so the axle sits one radius off the ground.
            Vector3 ToModel(float x, float z) => new Vector3((x - centre.x) * size, WheelRadius * scale, (z - centre.z) * size);
            float front = FrontAxle + 0.5f, rear = RearAxle + 0.5f;
            return new[]
            {
                (ToModel(left, front), true), (ToModel(rightX, front), true),
                (ToModel(left, rear), false), (ToModel(rightX, rear), false),
            };
        }
    }
}
