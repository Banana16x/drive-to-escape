using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Escape
{
    /// <summary>One active quest: which template, its target and reward.</summary>
    [System.Serializable]
    public class QuestState
    {
        public int def;
        public int target;
        public int reward;
    }

    /// <summary>Best score and medal won in one game mode (keyed by the mode's Id).</summary>
    [System.Serializable]
    public class ModeBest
    {
        public string mode;
        public int best;
        public int medal;
    }

    /// <summary>A paint-shop job on one vehicle: colour (hex) and finish (-1 = the car's own).</summary>
    [System.Serializable]
    public class CustomPaint
    {
        public string id;
        public string color = "";
        public int finish = -1;
    }

    /// <summary>Mastery of one garage vehicle: XP earned driving it, and the tier reached (1-3).</summary>
    [System.Serializable]
    public class VehicleXp
    {
        public string id;
        public int xp;
        public int tier;
    }

    /// <summary>
    /// Local progress, saved as JSON in the player's app-data folder. Version 2 added
    /// lifetime stats, achievements and the daily reward; version 3 added game-mode
    /// bests and medals and the daily challenge; version 4 player level, XP and
    /// vehicle mastery. Older saves load with the new fields
    /// at their defaults.
    /// </summary>
    [System.Serializable]
    public class SaveData
    {
        public const int CurrentVersion = 4;

        public int version = CurrentVersion;
        public int bestScore;
        public int cash;
        public List<string> ownedVehicles = new() { "racer" };
        public List<string> ownedSkins = new() { "blue" };
        public string vehicle = "racer";
        public string skin = "blue";
        public List<QuestState> quests = new();
        public int questsCompleted;

        // Lifetime statistics.
        public int runs, totalWrecks, totalCashEarned, evades, jumps, smashed;
        public float totalDistance, bestTime, topSpeedKmh;
        public int bestStars;

        public List<string> achievements = new();
        public string lastDaily = "";       // yyyy-MM-dd of the last daily reward claimed
        public int dailyStreak;

        // Game modes and the daily challenge (v3).
        public List<ModeBest> modeBests = new();     // Classic's best score stays in bestScore
        public string dailyChallengeDate = "";       // last day the daily challenge was beaten
        public int dailyChallengeStreak, dailyChallengesWon, freeSpins;
        public string dailyBestDate = "";
        public int dailyBest;
        public string weeklyDate = "", weeklyBestDate = "";   // weekly challenge (ISO week keys)
        public int weeklyBest, weeklyWon;

        // Player level and vehicle mastery (v4).
        public string smokeColor = "";           // tyre smoke colour (hex), "" = white
        public int tipRuns;                         // runs that showed the first-run tips
        public string giftDay = "";              // holiday gifts found today (they don't respawn on restart)
        public int giftsToday;
        public int stuntJumps;                      // stunt-jump ramps cleared, career
        public int speedTrapBest;                   // fastest flash past a speed camera, km/h
        public int gnomes;                          // golden gnomes found (of Gnomes.Total)
        public int level = 1;
        public int xp;                              // towards the next level
        public List<VehicleXp> mastery = new();
        public List<CustomPaint> paints = new();   // paint shop (v4+, optional)

        /// <summary>Where saves go. Tests point this at a temporary folder.</summary>
        public static string Folder
        {
            get => _folder ??= Application.persistentDataPath;
            set => _folder = value;
        }
        static string _folder;
        static string FilePath => Path.Combine(Folder, "save.json");
        static string BackupPath => FilePath + ".bak";
        static string TempPath => FilePath + ".tmp";

        /// <summary>
        /// Loads the save; if it's missing its closing data or won't parse (say the game
        /// was killed mid-write), falls back to the previous good save (.bak).
        /// </summary>
        public static SaveData Load()
        {
            foreach (var path in new[] { FilePath, BackupPath })
            {
                try
                {
                    if (!File.Exists(path))
                        continue;
                    var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                    if (data == null || data.ownedVehicles == null || data.ownedVehicles.Count == 0)
                        throw new IOException("save is empty or damaged");
                    if (path == BackupPath)
                        Debug.LogWarning("Escape: main save was damaged; restored the backup.");
                    if (data.version < 4)
                        data.xp += data.totalCashEarned / 3;   // players from before levels start with XP for what they have already played
                    data.version = CurrentVersion;    // upgraded in place: new fields simply start at zero
                    data.modeBests ??= new();
                    data.mastery ??= new();
                    data.paints ??= new();
                    data.level = Mathf.Max(1, data.level);
                    data.dailyChallengeDate ??= "";
                    data.dailyBestDate ??= "";
                    data.weeklyDate ??= "";
                    data.weeklyBestDate ??= "";
                    data.giftDay ??= "";
                    data.smokeColor ??= "";
                    return data;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"Escape: could not read {Path.GetFileName(path)} ({e.Message}).");
                }
            }
            return new SaveData();
        }

        /// <summary>
        /// Safe write: the new save goes to a temp file first, the old one becomes the
        /// backup, then the temp file takes its place. A crash at any point leaves at
        /// least one good save on disk.
        /// </summary>
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(TempPath, JsonUtility.ToJson(this, true));
                if (File.Exists(FilePath))
                    File.Copy(FilePath, BackupPath, overwrite: true);
                File.Copy(TempPath, FilePath, overwrite: true);
                File.Delete(TempPath);
            }
            catch (System.Exception e)
            {
                Debug.LogError($"Escape: could not write save file ({e.Message}).");
            }
        }
    }
}
