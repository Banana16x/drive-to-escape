using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    public enum Rarity { Common, Rare, Epic, Legendary }

    public enum PaintFinish { Gloss, Matte, Metallic, Pearl, Chrome }

    /// <summary>The special power a vehicle has on the ability key (see VehicleAbility).</summary>
    public enum AbilityType { None, Rocket, TimeJump, HoverJump, Stomp, Cloak, IceTrail, FlameTrail, Blink, ArmorUp, Fly, Balloons, DonutDecoy, TowFlail, ChainLightning, ShrinkRay, DiscoBall, Burrow, Hydraulics }

    /// <summary>A vehicle the player can buy in the garage (or find parked on the map).</summary>
    [System.Serializable]
    public class VehicleDef
    {
        public string Id, Name, Blurb;
        public CarKind Model;
        public int Price;
        public Rarity Rarity = Rarity.Common;
        public float Speed = 1f, Accel = 1f, Handling = 1f, Mass = 1.3f;
        public bool Bulldozer;     // wrecks police on contact
        public bool Crusher;       // wrecks police cars and SWAT vans it hits (not army vehicles)
        public bool Amphibious;    // drives on water (and is faster there)
        /// <summary>Special cars with a power come from the CAR CRATE, not the garage shop.</summary>
        public bool InCrate => Ability != AbilityType.None && !MapOnly;
        public bool CanFly;        // flies whenever it is being driven: over buildings and water
        public float FlightDrain = 1f;  // how fast flying empties the tank (lower = longer flights)
        public bool MapOnly;       // found parked around the city, not sold in the garage
        public int Hearts = 3;     // hits it can take before it explodes
        public bool HasPaint;      // fixed colour (special and map vehicles); otherwise the skin colour
        public Color PaintColor = Color.white;
        public Color? Paint
        {
            get => HasPaint ? PaintColor : null;
            set { HasPaint = value.HasValue; PaintColor = value ?? Color.white; }
        }
        public PaintFinish Finish = PaintFinish.Gloss;
        public EngineSound Engine = EngineSound.Petrol;
        public AbilityType Ability;
    }

    /// <summary>A paint job with a perk, won from the skin machine.</summary>
    [System.Serializable]
    public class SkinDef
    {
        public string Id, Name, Perk;
        public Rarity Rarity;
        public Color Body;
        public float Speed = 1f, Coins = 1f, NitroRegen = 1f, NitroDuration = 1f, Handling = 1f, BustTime = 1f, Run = 1f;
        // The character's look and on-foot power.
        public HatKind Hat;
        public Color HatColor;
        public HairStyle Hair;
        public bool Glasses, Backpack;
        public FootPower Power;

        public CharacterLook Look => new() { Hat = Hat, HatColor = HatColor, Hair = Hair, Glasses = Glasses, Backpack = Backpack, BackpackColor = Color.Lerp(Body, Color.black, 0.25f) };
    }

    public enum HatKind { None, Cap, Beanie, Cowboy, Crown, Headband }
    public enum HairStyle { Short, Spiky, Long, Mohawk, Bald }

    /// <summary>A power the character uses on foot (key E), from their skin.</summary>
    public enum FootPower { None, Dash, SmokeBomb, Shield, Magnet, Disguise }

    /// <summary>What a voxel person wears on top of their clothes: hat, hair, sunglasses, backpack.</summary>
    public struct CharacterLook
    {
        public HatKind Hat;
        public Color HatColor;
        public HairStyle Hair;
        public bool Glasses, Backpack;
        public Color BackpackColor;

        /// <summary>Cache key for the built meshes.</summary>
        public string Key => $"{(int)Hat}{ColorUtility.ToHtmlStringRGB(HatColor)}{(int)Hair}{(Glasses ? 1 : 0)}{(Backpack ? 1 : 0)}{ColorUtility.ToHtmlStringRGB(BackpackColor)}";
    }

    public enum QuestType { Survive, Coins, Wrecks, Stars, NitroSeconds, Distance, Smash, Jumps, Evade, Drift, Heists }

    /// <summary>A milestone that pays cash once. Check sees lifetime stats and (at the end of a run) that run.</summary>
    public class AchievementDef
    {
        public readonly string Id, Name, Description;
        public readonly int Reward;
        public readonly System.Func<SaveData, RunStats, bool> Check;

        public AchievementDef(string id, string name, string description, int reward, System.Func<SaveData, RunStats, bool> check)
        {
            Id = id;
            Name = name;
            Description = description;
            Reward = reward;
            Check = check;
        }
    }

    /// <summary>A quest template; targets and rewards scale with how many quests are done.</summary>
    [System.Serializable]
    public class QuestDef
    {
        public QuestType Type;
        public string Format;       // e.g. "Survive {0} seconds in one run"
        public int BaseTarget, Step, BaseReward;
    }

    /// <summary>The game's catalogues: every vehicle, skin and quest type.</summary>
    public static class GameData
    {
        public const int SpinCost = 1200;          // one CAR CRATE
        public const int DuplicateRefund = 400;    // a car you already have from the crate

        /// <summary>Outfits are bought outright, priced by rarity.</summary>
        public static int SkinPrice(Rarity r) => r switch
        {
            Rarity.Common => 300, Rarity.Rare => 900, Rarity.Epic => 2000, _ => 4500,
        };

        public static readonly VehicleDef[] DefaultVehicles =
        {
            new() { Id = "racer", Name = "Street Racer", Model = CarKind.Sports, Price = 0,
                Blurb = "Your trusty getaway car." },
            new() { Id = "hatch", Name = "Hatchback", Model = CarKind.Hatchback, Price = 300,
                Speed = 0.97f, Handling = 1.15f, Mass = 1.1f,
                Blurb = "Small and nimble: slips through gaps." },
            new() { Id = "muscle", Name = "Muscle", Model = CarKind.Muscle, Price = 800, Finish = PaintFinish.Metallic,
                Speed = 1.1f, Accel = 1.15f, Handling = 0.92f, Mass = 1.6f,
                Blurb = "Faster, heavier, a bit loose in corners." },
            new() { Id = "pickup", Name = "Pickup Truck", Model = CarKind.Pickup, Price = 900, Finish = PaintFinish.Matte,
                Speed = 1.02f, Accel = 1.1f, Handling = 0.95f, Mass = 1.9f, Hearts = 4, Engine = EngineSound.Diesel,
                Blurb = "Tough and heavy: shoves police aside." },
            new() { Id = "suv", Name = "SUV", Model = CarKind.Suv, Price = 1400,
                Speed = 1.05f, Mass = 2f, Hearts = 4, Engine = EngineSound.Diesel,
                Blurb = "Big, sturdy, and quicker than it looks." },
            new() { Id = "interceptor", Name = "Interceptor", Model = CarKind.Sports, Price = 2000, Rarity = Rarity.Rare,
                Finish = PaintFinish.Pearl, Speed = 1.25f, Accel = 1.25f, Handling = 1.1f,
                Blurb = "Top speed and sharp handling." },
            new() { Id = "cruiser", Name = "Police Cruiser", Model = CarKind.Police, Price = 3000, Rarity = Rarity.Rare,
                Speed = 1.15f, Accel = 1.15f, Handling = 1.05f, Hearts = 4,
                Blurb = "A stolen cop car. Fast, with lights and all." },
            new() { Id = "bulldozer", Name = "Bulldozer", Model = CarKind.Bulldozer, Price = 3500, Rarity = Rarity.Rare,
                Speed = 0.85f, Accel = 0.9f, Handling = 0.85f, Mass = 4f, Bulldozer = true, Hearts = 5, Engine = EngineSound.Diesel,
                Blurb = "Slow, but police cars it hits are wrecked." },
            new() { Id = "bus", Name = "City Bus", Model = CarKind.Bus, Price = 6000, Rarity = Rarity.Rare,
                Speed = 0.85f, Accel = 0.8f, Handling = 0.75f, Mass = 5f, Hearts = 8, Engine = EngineSound.Diesel,
                Blurb = "Slow to turn, but it takes a beating." },

            // Special vehicles: each has a power on [E] / right mouse button.
            new() { Id = "clown", Name = "Clown Car", Model = CarKind.ClownCar, Price = 2200, Rarity = Rarity.Rare,
                Paint = Palette.Hex("E2483C"), Finish = PaintFinish.Gloss, Speed = 1.0f, Handling = 1.15f, Mass = 1.0f,
                Ability = AbilityType.Balloons,
                Blurb = "BALLOON BOMBS: drops balloons that blow up any cop who touches them." },
            new() { Id = "teleporter", Name = "Blinker", Model = CarKind.Teleporter, Price = 2500, Rarity = Rarity.Rare,
                Paint = Palette.Hex("6A3FD8"), Finish = PaintFinish.Pearl, Speed = 1.02f, Handling = 1.1f, Mass = 1.1f,
                Engine = EngineSound.Electric, Ability = AbilityType.Blink,
                Blurb = "BLINK: teleports you a block ahead." },
            new() { Id = "icecar", Name = "Frostbite", Model = CarKind.IceCar, Price = 3000, Rarity = Rarity.Rare,
                Paint = Palette.Hex("7FD7FF"), Finish = PaintFinish.Pearl, Speed = 1.08f, Handling = 1.05f,
                Ability = AbilityType.IceTrail,
                Blurb = "ICE TRAIL: police behind you spin out." },
            new() { Id = "firecar", Name = "Hellfire", Model = CarKind.FireCar, Price = 3200, Rarity = Rarity.Rare,
                Paint = Palette.Hex("1D1F26"), Speed = 1.12f, Accel = 1.15f, Handling = 0.95f, Mass = 1.6f,
                Ability = AbilityType.FlameTrail,
                Blurb = "FLAME TRAIL: a wall of fire that burns pursuers." },
            new() { Id = "rocket", Name = "Rocket Car", Model = CarKind.RocketCar, Price = 4000, Rarity = Rarity.Epic,
                Paint = Palette.Hex("E2483C"), Finish = PaintFinish.Metallic, Speed = 1.15f, Accel = 1.2f, Handling = 1.05f,
                Ability = AbilityType.Rocket,
                Blurb = "ROCKET: huge burst of speed. Rams wreck police." },
            new() { Id = "monster", Name = "Monster Truck", Model = CarKind.MonsterTruck, Price = 4500, Rarity = Rarity.Epic,
                Paint = Palette.Hex("2FBF71"), Speed = 1.0f, Accel = 1.05f, Handling = 0.9f, Mass = 3.5f, Hearts = 5,
                Crusher = true, Engine = EngineSound.Diesel, Ability = AbilityType.Stomp,
                Blurb = "Crushes cop cars. STOMP: shockwave throws them away." },
            new() { Id = "hover", Name = "Hover Car", Model = CarKind.HoverCar, Price = 5000, Rarity = Rarity.Epic,
                Paint = Palette.Hex("F2F2F2"), Finish = PaintFinish.Pearl, Speed = 1.15f, Handling = 1.2f, Mass = 1.1f,
                Amphibious = true, Engine = EngineSound.Electric, Ability = AbilityType.HoverJump,
                Blurb = "Floats over water. HOVER JUMP: leap over traffic." },
            new() { Id = "ghost", Name = "Ghost Car", Model = CarKind.GhostCar, Price = 5500, Rarity = Rarity.Epic,
                Paint = Palette.GhostWhite, Finish = PaintFinish.Pearl, Speed = 1.08f, Handling = 1.05f, Hearts = 4,
                Engine = EngineSound.Electric, Ability = AbilityType.Cloak,
                Blurb = "CLOAK: turn invisible, pass through cars, lose the cops." },
            new() { Id = "transformer", Name = "Transformer", Model = CarKind.Transformer, Price = 6500, Rarity = Rarity.Legendary,
                Paint = Palette.Hex("F2A63A"), Finish = PaintFinish.Metallic, Speed = 1.15f, Accel = 1.15f, Handling = 1.05f, Hearts = 4,
                Ability = AbilityType.ArmorUp,
                Blurb = "ARMOR UP: transforms into a battle car that wrecks police." },
            new() { Id = "skycar", Name = "Sky Car", Model = CarKind.SkyCar, Price = 7500, Rarity = Rarity.Legendary,
                Paint = Palette.Hex("2FA8A0"), Finish = PaintFinish.Pearl, Speed = 1.12f, Handling = 1.1f,
                Ability = AbilityType.Fly,
                Blurb = "FLY: wings unfold and you take to the sky." },
            new() { Id = "timemachine", Name = "Time Machine", Model = CarKind.TimeMachine, Price = 9000, Rarity = Rarity.Legendary,
                Paint = Palette.Steel, Speed = 1.18f, Accel = 1.1f, Handling = 1.05f,
                Ability = AbilityType.TimeJump,
                Blurb = "TIME JUMP: slows time, opens a portal and jumps back 10 seconds." },
            new() { Id = "donut", Name = "Donut Wagon", Model = CarKind.DonutTruck, Price = 2800, Rarity = Rarity.Rare,
                Paint = Palette.Hex("FF8FC8"), Finish = PaintFinish.Gloss, Speed = 0.98f, Handling = 1.05f, Mass = 1.4f, Engine = EngineSound.Diesel,
                Ability = AbilityType.DonutDecoy,
                Blurb = "DONUT DECOY: throws a giant donut behind you. Cops stop to eat it." },
            new() { Id = "towtruck", Name = "Hook & Haul", Model = CarKind.TowTruck, Price = 4200, Rarity = Rarity.Epic,
                Paint = Palette.Hex("F2C230"), Finish = PaintFinish.Matte, Accel = 1.05f, Handling = 0.95f, Mass = 2.5f, Hearts = 4, Engine = EngineSound.Diesel,
                Ability = AbilityType.TowFlail,
                Blurb = "WRECKING FLAIL: hooks a cop behind you and swings it into the others." },
            new() { Id = "thunder", Name = "Thunderhead", Model = CarKind.StormCar, Price = 4800, Rarity = Rarity.Epic,
                Paint = Palette.Hex("1B2340"), Finish = PaintFinish.Metallic, Speed = 1.08f, Handling = 1.05f, Mass = 1.2f, Engine = EngineSound.Electric,
                Ability = AbilityType.ChainLightning,
                Blurb = "CHAIN LIGHTNING: bolts jump from cop to cop, stunning and wrecking them." },
            new() { Id = "shrinker", Name = "Mini-Mizer", Model = CarKind.BubbleCar, Price = 7200, Rarity = Rarity.Legendary,
                Paint = Palette.Hex("7FE0B0"), Finish = PaintFinish.Pearl, Speed = 1.1f, Handling = 1.15f, Hearts = 3, Engine = EngineSound.Electric,
                Ability = AbilityType.ShrinkRay,
                Blurb = "SHRINK RAY: shrinks the cops to toys. Drive over them to squish them!" },
            new() { Id = "disco", Name = "Disco Van", Model = CarKind.DiscoVan, Price = 5200, Rarity = Rarity.Epic,
                Paint = Palette.Hex("2A1E4A"), Finish = PaintFinish.Pearl, Speed = 1f, Accel = 1.05f, Handling = 1f, Mass = 1.4f, Hearts = 4,
                Ability = AbilityType.DiscoBall,
                Blurb = "DISCO BALL: dazzles every cop within 30 m - they spin out and lose you." },
            new() { Id = "mole", Name = "Mole Drill", Model = CarKind.MoleDrill, Price = 7600, Rarity = Rarity.Legendary,
                Paint = Palette.Hex("D88A1E"), Finish = PaintFinish.Matte, Speed = 0.95f, Accel = 1f, Handling = 0.95f, Mass = 1.8f, Hearts = 5,
                Engine = EngineSound.Diesel, Ability = AbilityType.Burrow,
                Blurb = "BURROW: dives underground for 3 s - invisible, under everything - then bursts back up." },
            new() { Id = "lowrider", Name = "Lowrider", Model = CarKind.Lowrider, Price = 3600, Rarity = Rarity.Rare,
                Paint = Palette.Hex("7A2FBF"), Finish = PaintFinish.Metallic, Speed = 1.02f, Handling = 1.05f, Mass = 1.4f,
                Ability = AbilityType.Hydraulics,
                Blurb = "HYDRAULICS: bounce over spike strips, nets and bumpers - and make the whole street jump." },
            new() { Id = "boat", Name = "Speedboat",
 Model = CarKind.Boat, MapOnly = true, Paint = Palette.Hex("1F7FD1"),
                Speed = 1.05f, Amphibious = true, Engine = EngineSound.Boat,
                Blurb = "Drives on water, and is faster there." },
            new() { Id = "swatboat", Name = "SWAT Boat", Model = CarKind.PoliceBoat, MapOnly = true, Paint = Palette.PoliceDark,
                Speed = 0.98f, Mass = 2.4f, Hearts = 5, Amphibious = true, Crusher = true, Engine = EngineSound.Boat,
                Blurb = "Armoured police boat: tough, and rams other boats aside." },
            new() { Id = "jet", Name = "Jet", Model = CarKind.Plane, MapOnly = true, Paint = Palette.Hex("D8323A"),
                Speed = 1.15f, CanFly = true, FlightDrain = 1f, Engine = EngineSound.Jet,
                Blurb = "Takes off as soon as you get in: fly over buildings and water. SHIFT boosts." },
            new() { Id = "ufo", Name = "UFO", Model = CarKind.Ufo, MapOnly = true, Paint = Palette.Hex("7A3FE0"),
                Speed = 1.2f, Handling = 1.3f, CanFly = true, FlightDrain = 0.5f, Engine = EngineSound.Electric,
                Blurb = "Flies as soon as you get in, with very sharp turns." },
            new() { Id = "motorbike", Name = "Motorbike", Model = CarKind.Motorbike, MapOnly = true, Paint = Palette.Hex("E0503C"),
                Speed = 1.25f, Accel = 1.3f, Handling = 1.35f, Mass = 0.5f, Hearts = 1,
                Blurb = "Fastest thing on two wheels, and it leans into the bends. One big crash and you're off." },
            new() { Id = "heli", Name = "Helicopter", Model = CarKind.Helicopter, MapOnly = true,
                Speed = 1.1f, Handling = 1.2f, CanFly = true, FlightDrain = 0.6f, Engine = EngineSound.Rotor,
                Blurb = "Lifts off as soon as you get in and flies over the city. SHIFT boosts." },
        };

        public static readonly SkinDef[] DefaultSkins =
        {
            new() { Id = "blue", Name = "Classic Blue", Rarity = Rarity.Common, Body = Palette.Player, Perk = "No perk" },
            new() { Id = "cherry", Name = "Cherry Red", Rarity = Rarity.Common, Body = Palette.Hex("D8323A"),
                Speed = 1.05f, Hat = HatKind.Cap, HatColor = Color.white, Perk = "+5% speed" },
            new() { Id = "lime", Name = "Lime", Rarity = Rarity.Common, Body = Palette.Hex("8FD14F"),
                Coins = 1.1f, Hat = HatKind.Beanie, HatColor = Palette.Hex("2E6B30"), Backpack = true, Perk = "+10% cash" },
            new() { Id = "midnight", Name = "Midnight", Rarity = Rarity.Common, Body = Palette.Hex("2B2E4A"),
                BustTime = 1.15f, Hair = HairStyle.Long, Glasses = true, Perk = "+15% harder to bust" },
            new() { Id = "sprinter", Name = "Sprinter", Rarity = Rarity.Common, Body = Palette.Hex("F2F2F2"),
                Run = 1.2f, Hat = HatKind.Headband, HatColor = Palette.Hex("E0503C"), Hair = HairStyle.Spiky, Perk = "+20% run speed" },
            new() { Id = "gold", Name = "Gold Rush", Rarity = Rarity.Rare, Body = Palette.Hex("E8B923"),
                Coins = 1.25f, Glasses = true, Power = FootPower.Magnet, Perk = "+25% cash, cash magnet on foot" },
            new() { Id = "flame", Name = "Flame", Rarity = Rarity.Rare, Body = Palette.Hex("F2662B"),
                NitroRegen = 1.25f, Hair = HairStyle.Spiky, Power = FootPower.Dash, Perk = "+25% nitro refill, dash on foot" },
            new() { Id = "mint", Name = "Mint", Rarity = Rarity.Rare, Body = Palette.Hex("5FD3B5"),
                Handling = 1.15f, Hat = HatKind.Cap, HatColor = Palette.Hex("2FA88A"), Power = FootPower.Shield, Perk = "+15% handling, shield on foot" },
            new() { Id = "trackstar", Name = "Track Star", Rarity = Rarity.Rare, Body = Palette.Hex("2FBF71"),
                Run = 1.35f, Hat = HatKind.Headband, HatColor = Color.white, Power = FootPower.Dash, Perk = "+35% run, dash on foot" },
            new() { Id = "chrome", Name = "Chrome", Rarity = Rarity.Epic, Body = Palette.Hex("C9D1DB"),
                Speed = 1.12f, Hat = HatKind.Cowboy, HatColor = Palette.Hex("8C6A44"), Glasses = true, Power = FootPower.Shield, Perk = "+12% speed, shield on foot" },
            new() { Id = "ghost", Name = "Ghost", Rarity = Rarity.Epic, Body = Palette.Hex("EDEFF7"),
                BustTime = 1.4f, Hat = HatKind.Beanie, HatColor = Color.white, Power = FootPower.Disguise, Perk = "+40% bust, disguise on foot" },
            new() { Id = "ninja", Name = "Ninja", Rarity = Rarity.Epic, Body = Palette.Hex("1D1F26"),
                Run = 1.3f, BustTime = 1.25f, Hat = HatKind.Headband, HatColor = Palette.Hex("C0392B"), Hair = HairStyle.Spiky, Power = FootPower.SmokeBomb, Perk = "+30% run, +25% bust, smoke bomb" },
            new() { Id = "neon", Name = "Neon", Rarity = Rarity.Legendary, Body = Palette.Hex("FF3FD2"),
                NitroDuration = 1.25f, NitroRegen = 1.25f, Hair = HairStyle.Mohawk, Glasses = true, Power = FootPower.Dash, Perk = "+25% nitro, dash on foot" },
            new() { Id = "royal", Name = "Royal", Rarity = Rarity.Legendary, Body = Palette.Hex("7A3FE0"),
                Speed = 1.15f, Coins = 1.25f, Hat = HatKind.Crown, Power = FootPower.Magnet, Perk = "+15% speed, +25% cash, cash magnet" },
        };

        /// <summary>Spin odds per rarity (percent).</summary>
        public static int Weight(Rarity r) => r switch
        {
            Rarity.Common => 60, Rarity.Rare => 28, Rarity.Epic => 10, _ => 2,
        };

        public static Color RarityColor(Rarity r) => r switch
        {
            Rarity.Common => Palette.UiText, Rarity.Rare => Palette.Nitro,
            Rarity.Epic => Palette.Hex("C77DFF"), _ => Palette.Accent,
        };

        public static readonly QuestDef[] DefaultQuests =
        {
            new() { Type = QuestType.Survive, Format = "Survive {0} seconds in one run", BaseTarget = 45, Step = 15, BaseReward = 150 },
            new() { Type = QuestType.Coins, Format = "Grab {0} cash stacks in one run", BaseTarget = 6, Step = 2, BaseReward = 150 },
            new() { Type = QuestType.Wrecks, Format = "Wreck {0} police cars in one run", BaseTarget = 3, Step = 1, BaseReward = 200 },
            new() { Type = QuestType.Stars, Format = "Reach {0} wanted stars", BaseTarget = 2, Step = 1, BaseReward = 200 },
            new() { Type = QuestType.NitroSeconds, Format = "Use nitro for {0} seconds in one run", BaseTarget = 6, Step = 3, BaseReward = 120 },
            new() { Type = QuestType.Distance, Format = "Drive {0} m in one run", BaseTarget = 800, Step = 300, BaseReward = 150 },
            new() { Type = QuestType.Smash, Format = "Smash {0} street objects in one run", BaseTarget = 8, Step = 4, BaseReward = 150 },
            new() { Type = QuestType.Jumps, Format = "Hit {0} jump ramps in one run", BaseTarget = 2, Step = 1, BaseReward = 200 },
            new() { Type = QuestType.Evade, Format = "Lose the police {0} times in one run", BaseTarget = 1, Step = 1, BaseReward = 250 },
            new() { Type = QuestType.Drift, Format = "Score {0} drift points in one run", BaseTarget = 500, Step = 250, BaseReward = 175 },
            new() { Type = QuestType.Heists, Format = "Pull off {0} bank jobs in one run", BaseTarget = 1, Step = 1, BaseReward = 300 },
        };

        /// <summary>Cash for each day of a daily-reward streak; day 7 is the big one, then it starts over.</summary>
        public static readonly int[] DailyRewards = { 100, 150, 200, 300, 400, 500, 1000 };

        public static readonly AchievementDef[] Achievements =
        {
            new("first_run", "Getaway Driver", "Finish your first run", 100, (s, r) => s.runs >= 1),
            new("survive_120", "Two-Minute Warning", "Survive 2 minutes in one run", 250, (s, r) => r != null && r.Seconds >= 120f),
            new("survive_300", "Most Wanted", "Survive 5 minutes in one run", 750, (s, r) => r != null && r.Seconds >= 300f),
            new("stars_10", "Public Enemy", "Reach 10 wanted stars", 1000, (s, r) => s.bestStars >= 10),
            new("wrecks_10", "Demolition Derby", "Wreck 10 police cars in one run", 400, (s, r) => r != null && r.Wrecks >= 10),
            new("wrecks_100", "Scrapyard", "Wreck 100 police cars in total", 1000, (s, r) => s.totalWrecks >= 100),
            new("distance_10k", "Road Trip", "Drive 10 km in total", 500, (s, r) => s.totalDistance >= 10000f),
            new("evade_1", "Gone Ghost", "Lose the police", 200, (s, r) => s.evades >= 1),
            new("jumps_10", "Stunt Driver", "Hit 10 jump ramps", 300, (s, r) => s.jumps >= 10),
            new("smash_50", "Bull in a China Shop", "Smash 50 street objects", 300, (s, r) => s.smashed >= 50),
            new("drift_3000", "Sideways", "Score 3000 drift points in one run", 600, (s, r) => r != null && r.DriftPoints >= 3000),
            new("garage_5", "Collector", "Own 5 vehicles", 500, (s, r) => s.ownedVehicles.Count >= 5),
            new("skins_8", "Dressed to Kill", "Own 8 skins", 500, (s, r) => s.ownedSkins.Count >= 8),
            new("medal_gold", "Podium", "Win a gold medal in any mode", 500, (s, r) => s.modeBests != null && s.modeBests.Exists(m => m.medal >= 3)),
            new("daily_7", "Regular", "Beat the daily challenge 7 days in a row", 1000, (s, r) => s.dailyChallengeStreak >= 7),
            new("heist_1", "First Score", "Pull off a bank job", 400, (s, r) => r != null && r.Heists >= 1),
            new("level_10", "Veteran", "Reach player level 10", 500, (s, r) => s.level >= 10),
            new("gnome_all", "Gnome Hunter", "Find all 30 golden gnomes", 1500, (s, r) => s.gnomes >= Gnomes.Total),
            new("drone_down", "Grounded", "Knock a police drone out of the sky", 400, (s, r) => r != null && r.DronesDowned >= 1),
            new("train_cop", "Wrong Side of the Tracks", "Get a police car hit by a train", 400, (s, r) => r != null && r.TrainKills >= 1),
            new("tornado_3", "Storm Chaser", "Lead 3 police cars into a tornado in one run", 600, (s, r) => r != null && r.TornadoKills >= 3),
            new("boost_20", "Pad Hopper", "Hit 20 boost pads in one run", 300, (s, r) => r != null && r.Boosts >= 20),
            new("trial_gold", "Speed Demon", "Win gold in Time Trial", 600, (s, r) => s.modeBests != null && s.modeBests.Exists(m => m.mode == "timetrial" && m.medal >= 3)),
            new("nearmiss_10", "Thread the Needle", "Get 10 near misses in one run", 400, (s, r) => r != null && r.NearMisses >= 10),
            new("pump_3", "Fuel to the Fire", "Wreck 3 police cars with gas station blasts in one run", 500, (s, r) => r != null && r.PumpKills >= 3),
            new("taxi_3", "Night Shift", "Complete 3 taxi fares in one run", 400, (s, r) => r != null && r.Fares >= 3),
            new("river_jump", "Daredevil", "Jump the river off a mega ramp", 500, (s, r) => r != null && r.RiverJumps >= 1),
            new("trap_300", "Photo Finish", "Flash a speed camera at 300 km/h", 600, (s, r) => s.speedTrapBest >= 300),
            new("chief", "Chief Embarrassment", "Wreck the Police Chief's gold cruiser", 750, (s, r) => r != null && r.Chiefs >= 1),
            new("race_win", "Street King", "Beat a rival in a street race", 500, (s, r) => r != null && r.RacesWon >= 1),
            new("stunt_10", "Stunt Double", "Clear 10 stunt jumps (gold diamond ramps)", 750, (s, r) => s.stuntJumps >= 10),
            new("hideout_1", "Lying Low", "Shake the police off in a hideout garage", 300, (s, r) => r != null && r.Hideouts >= 1),
            new("combo_5", "Chain Reaction", "Hit a x5 combo", 500, (s, r) => r != null && r.BestCombo >= 5),
            new("extract_1", "Over the Rooftops", "Escape on the getaway helicopter", 1000, (s, r) => r != null && r.Extracted >= 1),
            new("drawbridge_1", "Mind the Gap", "Jump the raised drawbridge", 500, (s, r) => r != null && r.Drawbridges >= 1),
            new("mastery_gold",
 "Master Driver", "Earn gold mastery with any vehicle", 750, (s, r) => s.mastery != null && s.mastery.Exists(m => m.tier >= 3)),
        };

        public static string AbilityName(AbilityType a) => a switch
        {
            AbilityType.TimeJump => "TIME JUMP",
            AbilityType.HoverJump => "HOVER JUMP",
            AbilityType.IceTrail => "ICE TRAIL",
            AbilityType.FlameTrail => "FLAME TRAIL",
            AbilityType.ArmorUp => "ARMOR UP",
            AbilityType.Balloons => "BALLOON BOMBS",
            AbilityType.DonutDecoy => "DONUT DECOY",
            AbilityType.TowFlail => "WRECKING FLAIL",
            AbilityType.ChainLightning => "CHAIN LIGHTNING",
            AbilityType.ShrinkRay => "SHRINK RAY",
            AbilityType.DiscoBall => "DISCO BALL",
            AbilityType.Burrow => "BURROW",
            _ => a.ToString().ToUpperInvariant(),
        };

        // --- The live catalogue: the GameCatalog asset if there is one, else the defaults above ---

        static GameCatalog _catalog;
        static bool _catalogLoaded;

        static GameCatalog Catalog
        {
            get
            {
                if (!_catalogLoaded)
                {
                    _catalogLoaded = true;
                    _catalog = Resources.Load<GameCatalog>(GameCatalog.ResourcePath);
                    if (_catalog != null && !_catalog.IsUsable)
                    {
                        Debug.LogWarning("Escape: GameCatalog asset is empty; using the built-in defaults.");
                        _catalog = null;
                    }
                }
                return _catalog;
            }
        }

        public static VehicleDef[] Vehicles => Catalog != null ? Catalog.vehicles : DefaultVehicles;
        public static SkinDef[] Skins => Catalog != null ? Catalog.skins : DefaultSkins;
        public static QuestDef[] Quests => Catalog != null ? Catalog.quests : DefaultQuests;

        /// <summary>Forget the loaded catalogue (after the editor tool rewrites it).</summary>
        public static void ReloadCatalog() => _catalogLoaded = false;

        /// <summary>
        /// Content checks: unique ids, names, sane prices and stats, every ability has
        /// code behind it, every quest text has a {0} for its target. Returns the
        /// problems found (empty = all good). Run by the editor tool and the tests.
        /// </summary>
        public static List<string> Validate(VehicleDef[] vehicles, SkinDef[] skins, QuestDef[] quests)
        {
            var problems = new List<string>();
            var ids = new HashSet<string>();
            foreach (var v in vehicles)
            {
                if (string.IsNullOrEmpty(v.Id) || !ids.Add(v.Id)) problems.Add($"Vehicle id missing or duplicated: '{v.Id}'");
                if (string.IsNullOrEmpty(v.Name)) problems.Add($"Vehicle {v.Id} has no name");
                if (string.IsNullOrEmpty(v.Blurb)) problems.Add($"Vehicle {v.Id} has no description");
                if (v.Price < 0) problems.Add($"Vehicle {v.Id} has a negative price");
                if (v.Hearts < 1 || v.Hearts > 12) problems.Add($"Vehicle {v.Id} hearts {v.Hearts} out of range 1-12");
                if (v.Speed < 0.5f || v.Speed > 2f || v.Accel < 0.5f || v.Accel > 2f || v.Handling < 0.5f || v.Handling > 2f)
                    problems.Add($"Vehicle {v.Id} has a stat outside 0.5-2");
                if (v.Mass <= 0f) problems.Add($"Vehicle {v.Id} has no mass");
                if (v.Ability != AbilityType.None && VehicleAbility.TypeFor(v.Ability) == null) problems.Add($"Vehicle {v.Id} ability {v.Ability} has no code behind it");
            }
            if (vehicles.Length == 0 || vehicles[0].Price != 0 || vehicles[0].MapOnly)
                problems.Add("The first vehicle must be a free garage car (the starting car)");
            ids.Clear();
            foreach (var s in skins)
            {
                if (string.IsNullOrEmpty(s.Id) || !ids.Add(s.Id)) problems.Add($"Skin id missing or duplicated: '{s.Id}'");
                if (string.IsNullOrEmpty(s.Name) || string.IsNullOrEmpty(s.Perk)) problems.Add($"Skin {s.Id} needs a name and perk text");
            }
            if (skins.Length == 0) problems.Add("There are no skins");
            foreach (var q in quests)
            {
                if (q.Format == null || !q.Format.Contains("{0}")) problems.Add($"Quest '{q.Format}' has no {{0}} for its target");
                if (q.BaseTarget <= 0 || q.BaseReward <= 0) problems.Add($"Quest '{q.Format}' needs a positive target and reward");
            }
            if (quests.Length < Progress.ActiveQuests) problems.Add($"Need at least {Progress.ActiveQuests} quest templates");
            return problems;
        }

        public static VehicleDef Vehicle(string id) => System.Array.Find(Vehicles, v => v.Id == id) ?? Vehicles[0];
        public static SkinDef Skin(string id) => System.Array.Find(Skins, s => s.Id == id) ?? Skins[0];
    }
}
