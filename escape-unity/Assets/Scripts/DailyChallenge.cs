using System.Globalization;
using UnityEngine;

namespace Escape
{
    /// <summary>A twist on the day's challenge.</summary>
    public enum DailyModifier { None, Night, Storm, Snow, Fog, DoubleCash, HotStart }

    /// <summary>
    /// Today's challenge: the same for every player on the same date (mode, car,
    /// twist, city layout and target score), worked out from the date alone with a
    /// fixed integer hash, so nothing is downloaded and nothing is stored but the
    /// result. Beating the target pays once per day and builds a streak.
    /// </summary>
    public sealed class DailyChallenge
    {
        public const int BaseReward = 300, WeeklyReward = 1500;

        /// <summary>The weekly challenge: one per ISO week, always with a twist, aimed near gold.</summary>
        public readonly bool Weekly;

        public readonly string Date;
        public readonly string PreviousDate;
        public readonly int WorldSeed;
        public readonly GameMode Mode;
        public readonly string VehicleId;
        public readonly DailyModifier Modifier;
        public readonly int Target;

        public ModeRules Rules => GameModes.Get(Mode);
        public VehicleDef Vehicle => GameData.Vehicle(VehicleId);

        public TimeOfDayMode? TimeOfDay => Modifier == DailyModifier.Night ? TimeOfDayMode.Night : null;
        public WeatherMode? Weather => Modifier switch
        {
            DailyModifier.Storm => WeatherMode.Storm,
            DailyModifier.Snow => WeatherMode.Snow,
            DailyModifier.Fog => WeatherMode.Fog,
            _ => null,
        };
        public float CashMult => Modifier == DailyModifier.DoubleCash ? 2f : 1f;
        public int ExtraStars => Modifier == DailyModifier.HotStart ? 2 : 0;

        /// <summary>Cash for beating it: 300, rising 50 a day with the streak up to 600.</summary>
        public static int RewardFor(int streak) => BaseReward + 50 * Mathf.Clamp(streak - 1, 0, 6);

        public static string DayKey(System.DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        public static string WeekKey(System.DateTime d) => $"W{ISOWeek.GetYear(d)}-{ISOWeek.GetWeekOfYear(d):00}";

        /// <summary>Still the challenge for now (same day, or same week for the weekly)?</summary>
        public bool IsCurrent(System.DateTime now) => Date == (Weekly ? WeekKey(now) : DayKey(now));

        /// <summary>The challenge that replaces this one at now.</summary>
        public DailyChallenge Renewed(System.DateTime now) => Weekly ? ForWeek(now) : For(now);

        // Vehicles that can actually wreck police (for Wrecking Crew days).
        static bool CanWreck(VehicleDef v) =>
            v.Bulldozer || v.Crusher || v.Ability is AbilityType.Rocket or AbilityType.Stomp or AbilityType.ArmorUp
                or AbilityType.FlameTrail or AbilityType.Balloons;

        DailyChallenge(System.DateTime day, bool weekly = false)
        {
            day = day.Date;
            Weekly = weekly;
            Date = weekly ? WeekKey(day) : DayKey(day);
            PreviousDate = weekly ? WeekKey(day.AddDays(-7)) : DayKey(day.AddDays(-1));
            uint h = weekly ? Mix((uint)(ISOWeek.GetYear(day) * 100 + ISOWeek.GetWeekOfYear(day)) ^ 0x5EED1234u)
                : Mix((uint)(day.Year * 10000 + day.Month * 100 + day.Day));

            var modes = System.Array.FindAll(GameModes.All, r => r.InDaily);
            System.Array.Sort(modes, (a, b) => a.Mode.CompareTo(b.Mode));
            var rules = modes[Pick(ref h, modes.Length)];
            Mode = rules.Mode;

            // A garage car (sorted by Id so the pick doesn't depend on catalogue order).
            var cars = System.Array.FindAll(GameData.Vehicles, v => !v.MapOnly && (Mode != GameMode.Wrecking || CanWreck(v)));
            if (cars.Length == 0)
                cars = System.Array.FindAll(GameData.Vehicles, v => !v.MapOnly);
            System.Array.Sort(cars, (a, b) => string.CompareOrdinal(a.Id, b.Id));
            VehicleId = cars[Pick(ref h, cars.Length)].Id;

            int twists = System.Enum.GetValues(typeof(DailyModifier)).Length;
            Modifier = weekly ? (DailyModifier)(1 + Pick(ref h, twists - 1)) : (DailyModifier)Pick(ref h, twists);   // the weekly always has a twist
            if (Modifier == DailyModifier.HotStart && !rules.Police)
                Modifier = weekly ? DailyModifier.Night : DailyModifier.None;   // the weekly keeps a twist

            WorldSeed = (int)Mix(h ^ 0xA5A5A5A5u);
            // A random car can be a poor fit for the mode, so aim a bit under silver.
            Target = weekly ? Mathf.Max(50, Mathf.RoundToInt(rules.Gold * 0.85f / 50f) * 50)
                : Mathf.Max(50, Mathf.RoundToInt(rules.Silver * 0.8f / 50f) * 50);
        }

        public static DailyChallenge For(System.DateTime day) => new(day);
        public static DailyChallenge ForWeek(System.DateTime day) => new(day, weekly: true);

        /// <summary>One line for the menu, e.g. "BLITZ IN THE MONSTER TRUCK, AT NIGHT: SCORE 2400".</summary>
        public string Describe()
        {
            string twist = Modifier switch
            {
                DailyModifier.Night => ", AT NIGHT",
                DailyModifier.Storm => ", IN A STORM",
                DailyModifier.Snow => ", IN THE SNOW",
                DailyModifier.Fog => ", IN THICK FOG",
                DailyModifier.DoubleCash => ", DOUBLE CASH",
                DailyModifier.HotStart => ", +2 STARS",
                _ => "",
            };
            return $"{Rules.Name.ToUpperInvariant()} IN THE {Vehicle.Name.ToUpperInvariant()}{twist}: {Rules.ScoreLabel} {Target}";
        }

        static uint Mix(uint x)
        {
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return x;
        }

        static int Pick(ref uint h, int n)
        {
            h = Mix(h + 0x9E3779B9u);
            return (int)(h % (uint)n);
        }
    }
}
