using System.Collections.Generic;

namespace Escape
{
    /// <summary>The ways to play. Append only: saves key records by ModeRules.Id, never by number.</summary>
    public enum GameMode { Classic, FreeRoam, Blitz, Wrecking, DriftKing, MostWanted, TimeTrial }

    /// <summary>What a mode's score counts.</summary>
    public enum ScoreKind { Classic, Wrecks, Drift, Checkpoints }

    /// <summary>
    /// The rules of one game mode. Everything a run needs to know is here, so
    /// GameManager just reads Rules instead of checking which mode it is.
    /// </summary>
    public sealed class ModeRules
    {
        public GameMode Mode;
        public string Id, Name, Blurb, StartRadio, ScoreLabel = "SCORE";
        public bool Police = true, Quests = true, KeepCashOnQuit;
        public bool Heists = true;                // bank jobs get offered during the run
        public bool Meteors = true;               // meteor showers now and then
        public float TimeLimit;                   // seconds; 0 = until busted or wrecked
        public float HeatRate = 1f;               // how fast the stars climb
        public float CashMultiplier = 1f;
        public float WreckTimeBonus;              // seconds added per police car wrecked (timed modes)
        public int StartStars = 1, ExtraCoins;
        public string LoanerVehicle = "";         // "" = the player's equipped car
        public bool InDaily;                      // can be the daily challenge
        public ScoreKind Kind;
        public int Bronze, Silver, Gold;          // medal thresholds; 0 = no medals

        public bool HasMedals => Bronze > 0;

        /// <summary>The run's score in this mode. classic is the usual time + cash + bonus score.</summary>
        public int ScoreOf(RunStats run, int classic) => Kind switch
        {
            ScoreKind.Wrecks => run == null ? 0 : run.Wrecks * 100 + run.Smashed * 10,
            ScoreKind.Drift => run?.DriftPoints ?? 0,
            ScoreKind.Checkpoints => run == null ? 0 : run.Checkpoints * TimeTrial.PointsPerCheckpoint + run.TrialBonus,
            _ => classic,
        };

        /// <summary>0 = none, 1 = bronze, 2 = silver, 3 = gold.</summary>
        public int MedalFor(int score) =>
            !HasMedals ? 0 : score >= Gold ? 3 : score >= Silver ? 2 : score >= Bronze ? 1 : 0;
    }

    public static class GameModes
    {
        public static readonly int[] MedalRewards = { 150, 300, 600 };       // bronze, silver, gold
        public static readonly string[] MedalNames = { "", "BRONZE", "SILVER", "GOLD" };

        public static readonly ModeRules[] All =
        {
            new()
            {
                Mode = GameMode.Classic, Id = "classic", Name = "Chase", InDaily = true,
                Blurb = "Escape the police for as long as you can.",
                StartRadio = "DISPATCH: ALL UNITS, STOLEN VEHICLE FLEEING DOWNTOWN",
                Bronze = 1500, Silver = 4000, Gold = 8000,
            },
            new()
            {
                Mode = GameMode.FreeRoam, Id = "freeroam", Name = "Free Roam", Heists = false,
                Police = false, Quests = false, KeepCashOnQuit = true, StartStars = 0,
                Blurb = "No police. Explore and keep the cash you find.",
                StartRadio = "FREE ROAM: NO POLICE. ESC THEN Q TO LEAVE",
            },
            new()
            {
                Mode = GameMode.Blitz, Id = "blitz", Name = "Blitz", InDaily = true,
                StartStars = 3, TimeLimit = 90f, HeatRate = 2f, CashMultiplier = 1.5f, ExtraCoins = 6,
                Blurb = "90 s. Starts at 3 stars, heat x2, cash x1.5.",
                StartRadio = "DISPATCH: SUSPECT IS ARMED AND FAST. EVERY UNIT RESPOND",
                Bronze = 1500, Silver = 3000, Gold = 5500,
            },
            new()
            {
                Mode = GameMode.Wrecking, Id = "wrecking", Name = "Wrecking Crew", InDaily = true, Heists = false,
                StartStars = 2, TimeLimit = 60f, HeatRate = 1.5f, WreckTimeBonus = 3f,
                LoanerVehicle = "monster", Kind = ScoreKind.Wrecks, ScoreLabel = "WRECK SCORE",
                Blurb = "60 s in a monster truck. Each wreck adds 3 s.",
                StartRadio = "DISPATCH: A MONSTER TRUCK IS FLATTENING OUR CARS!",
                Bronze = 600, Silver = 1400, Gold = 2600,
            },
            new()
            {
                Mode = GameMode.DriftKing, Id = "drift", Name = "Drift King", InDaily = true, Heists = false, Meteors = false,
                Police = false, Quests = false, StartStars = 0, TimeLimit = 90f,
                Kind = ScoreKind.Drift, ScoreLabel = "DRIFT SCORE",
                Blurb = "No police, 90 s. Hold CTRL and slide for points.",
                StartRadio = "DRIFT KING: HOLD CTRL TO SLIDE. STRAIGHTEN UP TO BANK POINTS",
                Bronze = 1500, Silver = 3000, Gold = 6000,
            },
            new()
            {
                Mode = GameMode.MostWanted, Id = "mostwanted", Name = "Most Wanted", InDaily = true,
                StartStars = 4, CashMultiplier = 2f,
                Blurb = "Start at 4 stars. Cash pays double.",
                StartRadio = "DISPATCH: MOST WANTED SPOTTED. SWAT AND ARMY EN ROUTE",
                Bronze = 1500, Silver = 4000, Gold = 8000,
            },
            new()
            {
                Mode = GameMode.TimeTrial, Id = "timetrial", Name = "Time Trial", Heists = false, Meteors = false,
                Police = false, Quests = false, StartStars = 0, TimeLimit = 25f,
                Kind = ScoreKind.Checkpoints, ScoreLabel = "TRIAL SCORE",
                Blurb = "12 checkpoints, +8 s each. Time left at the end is a bonus.",
                StartRadio = "TIME TRIAL: FOLLOW THE GOLD RINGS. GO GO GO!",
                Bronze = 3000, Silver = 6000, Gold = 8000,
            },
        };

        public static ModeRules Get(
GameMode m) => System.Array.Find(All, r => r.Mode == m) ?? All[0];

        /// <summary>Problems with the mode table (empty when it's fine). Run by the tests and Validate Content.</summary>
        public static List<string> Validate()
        {
            var errors = new List<string>();
            var ids = new HashSet<string>();
            foreach (GameMode m in System.Enum.GetValues(typeof(GameMode)))
                if (System.Array.FindAll(All, r => r.Mode == m).Length != 1)
                    errors.Add($"mode {m} needs exactly one row");
            foreach (var r in All)
            {
                if (string.IsNullOrEmpty(r.Id) || !ids.Add(r.Id))
                    errors.Add($"{r.Name}: missing or duplicate Id");
                if (r.HasMedals && !(r.Bronze < r.Silver && r.Silver < r.Gold))
                    errors.Add($"{r.Id}: medals must rise bronze < silver < gold");
                if (r.WreckTimeBonus > 0f && r.TimeLimit <= 0f)
                    errors.Add($"{r.Id}: a wreck time bonus needs a time limit");
                if (r.Police != r.StartStars > 0)
                    errors.Add($"{r.Id}: start stars must be > 0 exactly when there are police");
                if (r.InDaily && !r.HasMedals)
                    errors.Add($"{r.Id}: daily modes need medal thresholds (the target comes from them)");
                if (!string.IsNullOrEmpty(r.LoanerVehicle))
                {
                    var v = System.Array.Find(GameData.Vehicles, x => x.Id == r.LoanerVehicle);
                    if (v == null || v.MapOnly)
                        errors.Add($"{r.Id}: loaner vehicle '{r.LoanerVehicle}' must be a garage vehicle");
                }
            }
            return errors;
        }
    }
}
