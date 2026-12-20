using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The art bible's palette: the single source for every colour in the game.
    /// Style: bright voxel city chase — chunky cube-built cars and buildings,
    /// clean flat colours, crisp sun shadows, readable from a high angled camera.
    /// Mood: high midday sun from the south-west, warm key, cool sky-blue bounce;
    /// police light bars pulse red and blue.
    /// </summary>
    public static class Palette
    {
        // World
        public static readonly Color Asphalt = Hex("4A4D55");
        public static readonly Color LanePaint = Hex("E9E6DA");
        public static readonly Color Sidewalk = Hex("A8A49A");
        public static readonly Color LotGround = Hex("8E8B84");
        public static readonly Color Grass = Hex("6CC84E");
        public static readonly Color Sea = Hex("2F8FD8");
        public static readonly Color Sky = Hex("8EC9EF");

        // Buildings
        public static readonly Color[] Walls =
        {
            Hex("E2CFA8"), Hex("C9A77C"), Hex("D9D4CB"), Hex("B7C3CF"),
            Hex("D88F6F"), Hex("EFE6D2"), Hex("A9B89A"),
        };
        public static readonly Color Window = Hex("4F86C6");
        public static readonly Color WindowLit = Hex("8FC3F0");
        public static readonly Color Roof = Hex("6D6F75");
        public static readonly Color RoofBox = Hex("B9BCC2");
        public static readonly Color Door = Hex("3A2A1F");

        // Districts (ground and props)
        public static readonly Color RoadAsphalt = Hex("47484F");
        public static readonly Color RoadYellow = Hex("F2C230");
        public static readonly Color RoadWhite = Hex("EDEDED");
        public static readonly Color CityGround = Hex("3B3A55");       // Escape Road's dark navy-purple downtown
        public static readonly Color CityPlaza = Hex("4A4966");
        public static readonly Color CitySidewalk = Hex("A6A2C8");
        public static readonly Color Lawn = Hex("7ED35A");
        public static readonly Color SuburbSidewalk = Hex("D8D6E8");
        public static readonly Color Driveway = Hex("A3A09A");
        public static readonly Color Sand = Hex("EAD27A");          // bright yellow desert, like Escape Road
        public static readonly Color SandDark = Hex("D8BC60");
        public static readonly Color SandLight = Hex("F4E39A");
        public static readonly Color Scrub = Hex("8C9A4A");
        public static readonly Color Rust = Hex("A0522D");
        public static readonly Color Interior = Hex("2C2F38");
        public static readonly Color Seat = Hex("4A4F5C");
        public static readonly Color DryGrass = Hex("B8C46A");
        public static readonly Color FarmGrass = Hex("8ED46A");
        public static readonly Color Crop = Hex("4E9A3A");
        public static readonly Color Wheat = Hex("E2C35A");
        public static readonly Color Soil = Hex("8A6A48");
        public static readonly Color[] HouseWalls = { Hex("F2E6D0"), Hex("BFD8E8"), Hex("F2C9C0"), Hex("D8E8C4"), Hex("F5E3A8"), Hex("E0D2F0") };
        public static readonly Color[] Roofs = { Hex("B5483B"), Hex("4E6E8E"), Hex("5E8C4E"), Hex("6B5A8E"), Hex("8E5E3E") };
        public static readonly Color Brick = Hex("9E4A3A");
        public static readonly Color Wood = Hex("8A5A36");
        public static readonly Color BarnRed = Hex("B8352B");
        public static readonly Color BarnRoof = Hex("5A5F66");
        public static readonly Color Cactus = Hex("4C9A4A");
        public static readonly Color Adobe = Hex("C98E62");
        public static readonly Color[] Rock = { Hex("B65A3C"), Hex("C8714A"), Hex("A04A34"), Hex("D88A5E") };
        public static readonly Color[] Flower = { Hex("F25C8A"), Hex("FFD23F"), Hex("F2F2F2"), Hex("FF8C42") };
        public static readonly Color[] Awnings = { Hex("E2483C"), Hex("2F8FD8"), Hex("2FBF71"), Hex("F2A63A"), Hex("8E5CD8") };

        // Trees
        public static readonly Color Trunk = Hex("6B4A2F");
        public static readonly Color[] Leaves = { Hex("4F9A3C"), Hex("3F8A33"), Hex("5FAE47"), Hex("37772D") };

        // Cars
        public static readonly Color Player = Hex("2F5FD0");
        public static readonly Color PoliceBody = Hex("F2F2F2");
        public static readonly Color PoliceDark = Hex("1D1F26");
        public static readonly Color SirenRed = Hex("FF2B2B");
        public static readonly Color SirenBlue = Hex("2B6BFF");
        public static readonly Color Taxi = Hex("F3C623");
        public static readonly Color[] Traffic =
        {
            Hex("D8432F"), Hex("2F8F4E"), Hex("E8E3D8"), Hex("3A7BD5"),
            Hex("8C8F96"), Hex("E27B2D"), Hex("6B3FA0"), Hex("2A9D9A"),
        };
        public static readonly Color Glass = Hex("31496A");
        public static readonly Color GlassShine = Hex("7FA6CF");    // the reflection strip along the top of car windows
        public static readonly Color Tire = Hex("1B1B1F");
        public static readonly Color Hub = Hex("8A8F98");
        public static readonly Color Headlight = Hex("FFF3B0");
        public static readonly Color Taillight = Hex("E0262B");
        public static readonly Color Army = Hex("5B6B3A");
        public static readonly Color ArmyStar = Hex("E8E2C8");
        public static readonly Color Bumper = Hex("3B3E45");
        public static readonly Color White = Hex("FFFFFF");
        public static readonly Color Burnt = Hex("1F1C1A");

        // Light and effects
        public static readonly Color SunKey = Hex("FFF2DC");
        public static readonly Color AmbientSky = Hex("BFD9F2");
        public static readonly Color AmbientEquator = Hex("C4C6CC");
        public static readonly Color AmbientGround = Hex("7A6E62");
        public static readonly Color Shadow = Hex("3A4560");
        public static readonly Color Fire = Hex("FF9A26");
        public static readonly Color NitroFlame = Hex("FF8C1A");
        public static readonly Color Smoke = new(0.86f, 0.87f, 0.9f, 0.55f);
        public static readonly Color Spark = Hex("FFC24A");
        public static readonly Color Dust = new(0.72f, 0.62f, 0.45f, 0.6f);
        public static readonly Color Foam = new(0.92f, 0.97f, 1f, 0.85f);
        public static readonly Color SkidMark = new(0.62f, 0.62f, 0.96f, 0.6f);   // lavender drift tracks, like Escape Road
        public static readonly Color ReverseLight = Hex("E6E9EE");
        public static readonly Color Moon = Hex("9DB4FF");
        public static readonly Color NightSky = Hex("141B33");
        public static readonly Color LampGlow = Hex("FFD08A");
        public static readonly Color LampPole = Hex("4A4F5A");
        public static readonly Color WindowNight = Hex("FFD98A");

        // UI and accent
        public static readonly Color Accent = Hex("FFD23F");     // coins, stars, titles
        public static readonly Color Danger = Hex("FF4040");     // busted meter
        public static readonly Color HeartRed = Hex("E8323C");
        public static readonly Color UiPanel = Hex("2A3046");      // boxed HUD panels
        public static readonly Color MenuBlue = Hex("3C6FD1");
        public static readonly Color MenuGrey = Hex("5A6178");
        public static readonly Color SkinPurple = Hex("8E4FD8");
        public static readonly Color UiEmpty = new(0.12f, 0.13f, 0.18f, 0.55f);
        public static readonly Color CashGreen = Hex("3DBE5A");
        public static readonly Color CashDark = Hex("23853C");
        public static readonly Color Parchment = Hex("EFE0B8");
        public static readonly Color PosterInk = Hex("4A3422");
        public static readonly Color Nitro = Hex("5FD3FF");
        public static readonly Color UiText = Hex("FFFFFF");
        public static readonly Color UiOutline = Hex("10131A");
        public static readonly Color UiDim = new Color(0.04f, 0.05f, 0.08f, 0.62f);

        // Special vehicles: these voxel colours always glow (see Materials.ForVehicle).
        public static readonly Color NeonCyan = Hex("3FF5FF");
        public static readonly Color TimeGlow = Hex("6FB8FF");
        public static readonly Color NeonMagenta = Hex("FF4FE0");
        /// <summary>Neon tube colours for downtown signs and tower crowns (they glow at night).</summary>
        public static readonly Color[] Neon = { Hex("FF5AD9"), Hex("4AF0FF"), Hex("FFE04A"), Hex("6BFF7A") };
        public static readonly Color IceCrystal = Hex("BFF2FF");
        public static readonly Color FlameYellow = Hex("FFC83A");
        public static readonly Color RocketFlame = Hex("FF7A1A");
        public static readonly Color Steel = Hex("C9D1DB");
        public static readonly Color Ice = new(0.75f, 0.93f, 1f, 0.75f);
        public static readonly Color IcePatch = Hex("CFEFFF");
        public static readonly Color GhostWhite = Hex("E8E6FF");
        public static readonly Color Cone = Hex("FF7A1A");
        public static readonly Color Hydrant = Hex("D8323A");
        public static readonly Color BinGreen = Hex("3E7D4A");
        public static readonly Color RepairGreen = Hex("46E07A");
        public static readonly Color LightRed = Hex("FF3030");
        public static readonly Color LightGreen = Hex("3CFF6A");
        public static readonly Color LightAmber = Hex("FFB020");
        public static readonly Color Radio = Hex("8EC5FF");

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out var c);
            return c;
        }
    }
}
