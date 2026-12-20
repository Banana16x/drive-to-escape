using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>What happened in one run, for quests, stats and achievements.</summary>
    public class RunStats
    {
        public float Seconds, NitroSeconds, Distance, TopSpeedKmh;
        public int Coins, Wrecks, MaxStars, Smashed, Jumps, Evades, DriftPoints, Heists;
        public int Checkpoints, TrialBonus;       // Time Trial
        public int DronesDowned, TrainKills, TornadoKills, Boosts, NearMisses, PumpKills, Fares, RiverJumps, Chiefs, RacesWon, Hideouts, BestCombo, Extracted, Drawbridges;

        public float Get(QuestType t) => t switch
        {
            QuestType.Survive => Seconds,
            QuestType.Coins => Coins,
            QuestType.Wrecks => Wrecks,
            QuestType.Stars => MaxStars,
            QuestType.NitroSeconds => NitroSeconds,
            QuestType.Smash => Smashed,
            QuestType.Jumps => Jumps,
            QuestType.Evade => Evades,
            QuestType.Drift => DriftPoints,
            QuestType.Heists => Heists,
            _ => Distance,
        };

        /// <summary>Getaway-driver style points: wrecks, near misses, air time, smashes, combos, heat and nerve.</summary>
        public float StylePoints =>
            Wrecks * 4f + NearMisses * 1.5f + Jumps * 3f + Smashed * 0.5f + BestCombo * 2f
            + MaxStars * 5f + Seconds / 8f + Evades * 6f + DriftPoints / 400f;

        /// <summary>The letter grade on the poster: S, A, B, C or D.</summary>
        public string Grade
        {
            get
            {
                float p = StylePoints;
                return p >= 160f ? "S" : p >= 95f ? "A" : p >= 55f ? "B" : p >= 25f ? "C" : "D";
            }
        }
    }

    /// <summary>
    /// Player progression on top of SaveData: buying and equipping vehicles,
    /// the skin machine, quests, lifetime stats, achievements and the daily reward.
    /// </summary>
    public class Progress
    {
        public const int ActiveQuests = 3;

        public readonly SaveData Data;

        public Progress(SaveData data)
        {
            Data = data;
            while (Data.quests.Count < ActiveQuests)
                Data.quests.Add(NewQuest());
            Data.modeBests ??= new();
            // A Classic best from before medals existed earns its medals straight away.
            RecordModeScore(GameModes.Get(GameMode.Classic), 0);
            AddXp(0);                                   // cash in any XP carried over from an older save
        }

        // Map vehicles are borrowed, never equipped.
        public VehicleDef Vehicle => GameData.Vehicle(Data.vehicle) is { MapOnly: false } v ? v : GameData.Vehicles[0];
        public SkinDef Skin => GameData.Skin(Data.skin);

        public bool Owns(VehicleDef v) => Data.ownedVehicles.Contains(v.Id);
        public bool Owns(SkinDef s) => Data.ownedSkins.Contains(s.Id);

        /// <summary>Buys the vehicle if needed and affordable, then equips it.</summary>
        public bool BuyOrEquip(VehicleDef v)
        {
            if (v.MapOnly)
                return false;
            if (!Owns(v) && v.InCrate)
                return false;                       // crate cars can't be bought, only won
            if (!Owns(v))
            {
                if (Data.cash < v.Price)
                    return false;
                Data.cash -= v.Price;
                Data.ownedVehicles.Add(v.Id);
            }
            Data.vehicle = v.Id;
            Data.Save();
            return true;
        }

        public bool Equip(SkinDef s)
        {
            if (!Owns(s))
                return false;
            Data.skin = s.Id;
            Data.Save();
            return true;
        }

        /// <summary>The CAR CRATE's prizes: every special car with a power.</summary>
        public static List<VehicleDef> CratePool()
        {
            var pool = new List<VehicleDef>();
            foreach (var v in GameData.Vehicles)
                if (v.InCrate)
                    pool.Add(v);
            return pool;
        }

        /// <summary>Chance (0-1) of each crate car: weighted by rarity, like the odds shown on the crate screen.</summary>
        public static float CrateChance(VehicleDef v)
        {
            int total = 0;
            foreach (var c in CratePool())
                total += GameData.Weight(c.Rarity);
            return total == 0 ? 0f : (float)GameData.Weight(v.Rarity) / total;
        }

        /// <summary>A random crate car, weighted by rarity (also used for the reel's filler cards).</summary>
        public static VehicleDef RollCrate()
        {
            var pool = CratePool();
            int total = 0;
            foreach (var c in pool)
                total += GameData.Weight(c.Rarity);
            int roll = Random.Range(0, total);
            foreach (var c in pool)
                if ((roll -= GameData.Weight(c.Rarity)) < 0)
                    return c;
            return pool[0];
        }

        /// <summary>
        /// Opens a CAR CRATE: a free spin if there is one, otherwise SpinCost cash, for a
        /// random special car (weighted by rarity). A car you already own refunds
        /// DuplicateRefund. Returns null if the player can't afford it.
        /// </summary>
        public (VehicleDef car, bool duplicate)? OpenCrate()
        {
            if (Data.freeSpins > 0)
                Data.freeSpins--;
            else if (Data.cash < GameData.SpinCost)
                return null;
            else
                Data.cash -= GameData.SpinCost;
            var won = RollCrate();
            bool duplicate = Owns(won);
            if (duplicate)
                Data.cash += GameData.DuplicateRefund;
            else
                Data.ownedVehicles.Add(won.Id);
            Data.Save();
            return (won, duplicate);
        }

        /// <summary>Buys an outfit for its price (and wears it). False if it costs too much.</summary>
        public bool BuySkin(SkinDef s)
        {
            if (Owns(s))
                return Equip(s);
            int price = GameData.SkinPrice(s.Rarity);
            if (Data.cash < price)
                return false;
            Data.cash -= price;
            Data.ownedSkins.Add(s.Id);
            Data.skin = s.Id;
            Data.Save();
            return true;
        }


        public string QuestText(QuestState q) =>
            string.Format(GameData.Quests[q.def].Format, q.target);

        public float QuestProgress(QuestState q, RunStats run) =>
            run == null ? 0f : Mathf.Clamp01(run.Get(GameData.Quests[q.def].Type) / q.target);

        /// <summary>
        /// Pays out every quest the run completed, replaces them with new ones,
        /// and returns the finished quests' descriptions and rewards.
        /// </summary>
        public List<(string text, int reward)> CompleteQuests(RunStats run)
        {
            var done = new List<(string, int)>();
            for (int i = 0; i < Data.quests.Count; i++)
            {
                var q = Data.quests[i];
                if (run.Get(GameData.Quests[q.def].Type) < q.target)
                    continue;
                done.Add((QuestText(q), q.reward));
                Data.cash += q.reward;
                Data.questsCompleted++;
                Data.quests[i] = NewQuest();
            }
            return done;
        }

        // --- Lifetime stats and achievements ---

        /// <summary>Adds a finished run to the lifetime statistics.</summary>
        public void RecordRun(RunStats run, int cashEarned, bool chase = true)
        {
            var d = Data;
            d.runs++;
            d.totalWrecks += run.Wrecks;
            d.totalCashEarned += cashEarned;
            d.totalDistance += run.Distance;
            d.evades += run.Evades;
            d.jumps += run.Jumps;
            d.smashed += run.Smashed;
            if (chase)                                   // a timed or police-free run is no survival record
                d.bestTime = Mathf.Max(d.bestTime, run.Seconds);
            d.topSpeedKmh = Mathf.Max(d.topSpeedKmh, run.TopSpeedKmh);
            d.bestStars = Mathf.Max(d.bestStars, run.MaxStars);
        }

        public bool HasAchievement(AchievementDef a) => Data.achievements.Contains(a.Id);

        /// <summary>Unlocks (and pays for) every achievement now earned. run may be null outside a run.</summary>
        public List<AchievementDef> CheckAchievements(RunStats run)
        {
            var unlocked = new List<AchievementDef>();
            foreach (var a in GameData.Achievements)
            {
                if (HasAchievement(a) || !a.Check(Data, run))
                    continue;
                Data.achievements.Add(a.Id);
                Data.cash += a.Reward;
                unlocked.Add(a);
            }
            if (unlocked.Count > 0)
                Data.Save();
            return unlocked;
        }


        // --- Game modes and medals ---

        ModeBest Entry(string id, bool create)
        {
            var e = Data.modeBests.Find(m => m.mode == id);
            if (e == null && create)
                Data.modeBests.Add(e = new ModeBest { mode = id });
            return e;
        }

        /// <summary>Best score in a mode (Classic's lives in bestScore, as it always has).</summary>
        public int BestFor(ModeRules m) => m.Mode == GameMode.Classic ? Data.bestScore : Entry(m.Id, false)?.best ?? 0;

        public int MedalOf(ModeRules m) => Entry(m.Id, false)?.medal ?? 0;

        /// <summary>Medals won across all modes, and how many there are to win.</summary>
        public (int won, int total) MedalCount()
        {
            int won = 0, total = 0;
            foreach (var m in GameModes.All)
                if (m.HasMedals)
                {
                    total += 3;
                    won += MedalOf(m);
                }
            return (won, total);
        }

        /// <summary>
        /// Records a finished run's score in its mode and pays for every medal tier
        /// reached for the first time (judged on the best score, so a Classic best from
        /// before modes existed pays out once). Doesn't save: EndRun does.
        /// </summary>
        public (int medal, int paid) RecordModeScore(ModeRules m, int score)
        {
            var e = Entry(m.Id, true);
            int best;
            if (m.Mode == GameMode.Classic)
                best = Data.bestScore = Mathf.Max(Data.bestScore, score);
            else
                best = e.best = Mathf.Max(e.best, score);
            if (m.Mode == GameMode.Classic)
                e.best = best;
            int medal = m.MedalFor(best), paid = 0;
            for (int t = e.medal + 1; t <= medal; t++)
                paid += GameModes.MedalRewards[t - 1];
            if (medal > e.medal)
                e.medal = medal;
            Data.cash += paid;
            return (medal, paid);
        }

        // --- Daily challenge ---

        public bool DailyChallengeDone(DailyChallenge c) => c.Weekly ? Data.weeklyDate == c.Date : Data.dailyChallengeDate == c.Date;

        /// <summary>Records a weekly-challenge run: beating it the first time that week pays WeeklyReward and a free crate.</summary>
        public int RecordWeekly(DailyChallenge c, int score)
        {
            if (Data.weeklyBestDate != c.Date)
            {
                Data.weeklyBestDate = c.Date;
                Data.weeklyBest = 0;
            }
            Data.weeklyBest = Mathf.Max(Data.weeklyBest, score);
            if (score < c.Target || DailyChallengeDone(c))
                return 0;
            Data.weeklyDate = c.Date;
            Data.weeklyWon++;
            Data.cash += DailyChallenge.WeeklyReward;
            Data.freeSpins++;
            return DailyChallenge.WeeklyReward;
        }

        /// <summary>The daily-challenge streak as it stands today (0 once a day has been missed).</summary>
        public int CurrentDailyStreak
        {
            get
            {
                var today = DailyChallenge.For(System.DateTime.Now);
                return Data.dailyChallengeDate == today.Date || Data.dailyChallengeDate == today.PreviousDate ? Data.dailyChallengeStreak : 0;
            }
        }

        /// <summary>Cash the next win of challenge c would pay (counting the current streak).</summary>
        public int DailyChallengeReward(DailyChallenge c) =>
            DailyChallenge.RewardFor(Data.dailyChallengeDate == c.PreviousDate ? Data.dailyChallengeStreak + 1 : 1);

        /// <summary>
        /// Records a daily-challenge run. Beating the target for the first time that day
        /// pays the streak reward (and a free skin spin every 7th day in a row).
        /// Returns the cash paid (0 if not beaten or already beaten today).
        /// </summary>
        public int RecordDaily(DailyChallenge c, int score)
        {
            if (Data.dailyBestDate != c.Date)
            {
                Data.dailyBestDate = c.Date;
                Data.dailyBest = 0;
            }
            Data.dailyBest = Mathf.Max(Data.dailyBest, score);
            if (score < c.Target || DailyChallengeDone(c))
                return 0;
            int reward = DailyChallengeReward(c);
            Data.dailyChallengeStreak = Data.dailyChallengeDate == c.PreviousDate ? Data.dailyChallengeStreak + 1 : 1;
            Data.dailyChallengeDate = c.Date;
            Data.dailyChallengesWon++;
            Data.cash += reward;
            if (Data.dailyChallengeStreak % 7 == 0)
                Data.freeSpins++;
            return reward;
        }


        // --- Player level and vehicle mastery ---

        /// <summary>XP needed to go from this level to the next.</summary>
        public static int XpForLevel(int level) => 150 + 100 * level;

        /// <summary>Cash for reaching a level (every 5th level also gives a free skin spin).</summary>
        public static int LevelReward(int level) => 100 + 25 * level;

        /// <summary>XP a run earns: from its chase score, plus extra for wrecks and escapes.</summary>
        public static int RunXp(RunStats run, int chaseScore) =>
            Mathf.Max(5, chaseScore / 8 + (run?.Wrecks ?? 0) * 5 + (run?.Evades ?? 0) * 10);

        public float LevelProgress => Mathf.Clamp01((float)Data.xp / XpForLevel(Data.level));

        /// <summary>Adds XP and pays for every level reached. Returns the levels reached (in order).</summary>
        public List<int> AddXp(int amount)
        {
            var reached = new List<int>();
            Data.xp += Mathf.Max(0, amount);
            while (Data.xp >= XpForLevel(Data.level))
            {
                Data.xp -= XpForLevel(Data.level);
                Data.level++;
                Data.cash += LevelReward(Data.level);
                if (Data.level % 5 == 0)
                    Data.freeSpins++;
                reached.Add(Data.level);
            }
            return reached;
        }

        /// <summary>Mastery XP thresholds for bronze, silver and gold, and what each tier pays.</summary>
        public static readonly int[] MasteryXp = { 100, 300, 800 };
        public static readonly int[] MasteryRewards = { 200, 400, 800 };

        /// <summary>Mastery XP for driving distance (metres) and wrecking police in a vehicle.</summary>
        public static int MasteryXpFor(float metres, int wrecks) => Mathf.RoundToInt(metres / 1000f * 20f) + wrecks * 10;

        VehicleXp MasteryEntry(string id, bool create)
        {
            var e = Data.mastery.Find(m => m.id == id);
            if (e == null && create)
                Data.mastery.Add(e = new VehicleXp { id = id });
            return e;
        }

        public int MasteryXpOf(VehicleDef v) => MasteryEntry(v.Id, false)?.xp ?? 0;
        public int MasteryTier(VehicleDef v) => MasteryEntry(v.Id, false)?.tier ?? 0;

        /// <summary>Adds mastery XP to a garage vehicle and pays for each new tier. Returns (tier now, cash paid).</summary>
        public (int tier, int paid) AddMastery(VehicleDef v, int xp)
        {
            if (v == null || v.MapOnly || xp <= 0)
                return (v == null ? 0 : MasteryTier(v), 0);
            var e = MasteryEntry(v.Id, true);
            e.xp += xp;
            int paid = 0;
            while (e.tier < MasteryXp.Length && e.xp >= MasteryXp[e.tier])
            {
                paid += MasteryRewards[e.tier];
                e.tier++;
            }
            Data.cash += paid;
            return (e.tier, paid);
        }

        /// <summary>How much of the game is done, 0-100: vehicles, skins, achievements, medals and mastery.</summary>
        public int CompletionPercent
        {
            get
            {
                int vehicles = 0, owned = 0, tiers = 0;
                foreach (var v in GameData.Vehicles)
                    if (!v.MapOnly)
                    {
                        vehicles++;
                        if (Owns(v)) owned++;
                        tiers += MasteryTier(v);
                    }
                int skins = 0;
                foreach (var s in GameData.Skins)
                    if (Owns(s)) skins++;
                var (medals, medalTotal) = MedalCount();
                float sum = Frac(owned, vehicles) + Frac(skins, GameData.Skins.Length)
                            + Frac(Data.achievements.Count, GameData.Achievements.Length)
                            + Frac(medals, medalTotal) + Frac(tiers, vehicles * MasteryXp.Length);
                return Mathf.Clamp(Mathf.FloorToInt(sum / 5f * 100f), 0, 100);
            }
        }

        static float Frac(int a, int b) => b <= 0 ? 0f : Mathf.Clamp01((float)a / b);
        // --- Golden gnomes ---

        /// <summary>Bags a golden gnome: pays Gnomes.Reward, plus MilestoneReward every 10th. Saved straight away.</summary>
        public (int paid, bool milestone) FindGnome()
        {
            if (Data.gnomes >= Gnomes.Total)
                return (0, false);
            Data.gnomes++;
            bool milestone = Data.gnomes % Gnomes.MilestoneEvery == 0;
            int paid = Gnomes.Reward + (milestone ? Gnomes.MilestoneReward : 0);
            Data.cash += paid;
            Data.totalCashEarned += paid;
            Data.Save();
            return (paid, milestone);
        }

        // --- Paint shop ---

        public const int PaintCost = 200, FinishCost = 100;

        /// <summary>The paint shop's colours.</summary>
        public static readonly Color[] ShopColors =
        {
            Palette.Hex("E0503C"), Palette.Hex("F08A3C"), Palette.Hex("F2C230"), Palette.Hex("8FD14F"),
            Palette.Hex("2FBF71"), Palette.Hex("2FB8B0"), Palette.Hex("3C7FE0"), Palette.Hex("2B3A8F"),
            Palette.Hex("9A5BD1"), Palette.Hex("E86BA8"), Palette.Hex("F2F2F2"), Palette.Hex("8C929C"),
            Palette.Hex("2C2E36"), Palette.Hex("7A4A26"), Palette.Hex("CCD4DE"), Palette.Hex("FF3FD2"),
        };

        CustomPaint PaintEntry(VehicleDef v, bool create)
        {
            Data.paints ??= new();
            var e = Data.paints.Find(p => p.id == v.Id);
            if (e == null && create)
                Data.paints.Add(e = new CustomPaint { id = v.Id });
            return e;
        }

        public static bool Paintable(VehicleDef v) => !v.MapOnly && v.Model != CarKind.Police;

        /// <summary>The car's paint-shop colour, or null for its factory paint.</summary>
        public Color? PaintFor(VehicleDef v)
        {
            var e = Paintable(v) ? PaintEntry(v, false) : null;
            return e != null && ColorUtility.TryParseHtmlString("#" + e.color, out var c) ? c : null;
        }

        public PaintFinish? FinishFor(VehicleDef v)
        {
            var e = Paintable(v) ? PaintEntry(v, false) : null;
            return e != null && e.finish >= 0 ? (PaintFinish)e.finish : null;
        }

        /// <summary>Repaints an owned car (PaintCost). False if not owned, not paintable or too expensive.</summary>
        public bool BuyPaint(VehicleDef v, Color c)
        {
            if (!Owns(v) || !Paintable(v) || Data.cash < PaintCost)
                return false;
            Data.cash -= PaintCost;
            PaintEntry(v, true).color = ColorUtility.ToHtmlStringRGB(c);
            Data.Save();
            return true;
        }

        // --- Tyre smoke colour (one for all your cars) ---

        public const int SmokeCost = 300;
        public static readonly Color[] SmokeColors =
        {
            Palette.Hex("E6E6E6"), Palette.Hex("FF4040"), Palette.Hex("40A0FF"), Palette.Hex("50FF70"),
            Palette.Hex("FF5AD9"), Palette.Hex("FFD23B"), Palette.Hex("A060FF"), Palette.Hex("303036"),
        };

        /// <summary>The bought smoke colour, or null for plain white.</summary>
        public Color? SmokeTint => !string.IsNullOrEmpty(Data.smokeColor) && ColorUtility.TryParseHtmlString("#" + Data.smokeColor, out var c) ? c : null;

        public bool BuySmoke(Color c)
        {
            if (ColorUtility.ToHtmlStringRGB(SmokeTint ?? SmokeColors[0]) == ColorUtility.ToHtmlStringRGB(c))
                return true;                       // already yours: no charge
            if (Data.cash < SmokeCost)
                return false;
            Data.cash -= SmokeCost;
            Data.smokeColor = c == SmokeColors[0] ? "" : ColorUtility.ToHtmlStringRGB(c);
            Data.Save();
            return true;
        }

        /// <summary>Changes an owned car's finish (FinishCost).</summary>
        public bool BuyFinish(VehicleDef v, PaintFinish f)
        {
            if (!Owns(v) || !Paintable(v) || Data.cash < FinishCost)
                return false;
            Data.cash -= FinishCost;
            PaintEntry(v, true).finish = (int)f;
            Data.Save();
            return true;
        }

        // --- Daily reward ---

        static string Today => DailyChallenge.DayKey(System.DateTime.Now);
        static string Yesterday => DailyChallenge.DayKey(System.DateTime.Now.AddDays(-1));

        public bool DailyAvailable => Data.lastDaily != Today;

        /// <summary>The streak day (1-7) the next claim will be, counting a missed day as a reset.</summary>
        public int NextDailyDay => Data.lastDaily == Yesterday ? Data.dailyStreak % GameData.DailyRewards.Length + 1 : 1;

        public int NextDailyReward => GameData.DailyRewards[NextDailyDay - 1];

        /// <summary>Pays today's reward (if not yet claimed) and returns it, else 0.</summary>
        public int ClaimDaily()
        {
            if (!DailyAvailable)
                return 0;
            int reward = NextDailyReward;
            Data.dailyStreak = NextDailyDay;
            Data.lastDaily = Today;
            Data.cash += reward;
            Data.Save();
            return reward;
        }

        QuestState NewQuest()
        {
            // Avoid two active quests of the same type.
            var used = new HashSet<int>();
            foreach (var q in Data.quests)
                used.Add(q.def);
            int def;
            do def = Random.Range(0, GameData.Quests.Length);
            while (used.Contains(def) && used.Count < GameData.Quests.Length);

            var d = GameData.Quests[def];
            int level = Data.questsCompleted / ActiveQuests;      // quests get harder over time
            int target = d.BaseTarget + d.Step * level;
            if (d.Type == QuestType.Stars)
                target = Mathf.Min(target, 5);
            return new QuestState { def = def, target = target, reward = d.BaseReward + 50 * level };
        }
    }
}
