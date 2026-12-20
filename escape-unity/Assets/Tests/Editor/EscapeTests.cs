using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Escape.Tests
{
    /// <summary>
    /// Edit-mode tests for the systems everything else depends on: content data,
    /// saving (including recovery from a damaged save and old save versions),
    /// progression and rewards, world generation, and police line of sight.
    /// Run them from Window > General > Test Runner, or `unity command test run`.
    /// </summary>
    public class EscapeTests
    {
        string _tempFolder;
        string _savedFolder;

        [SetUp]
        public void SetUp()
        {
            ArtCaches.Reset();                 // art made in a Play session may already be destroyed
            // (The art the last test made - every building, car and prop mesh of its worlds - is now referred to by nothing:
            // free it. Left to pile up over a hundred and more tests it ran the Editor out of memory, twice.)
            UnityEditor.EditorUtility.UnloadUnusedAssetsImmediate();
            _savedFolder = SaveData.Folder;
            _tempFolder = Path.Combine(Path.GetTempPath(), "EscapeTests_" + System.Guid.NewGuid().ToString("N"));
            SaveData.Folder = _tempFolder;     // never touch the real save
        }

        [OneTimeTearDown]
        public void FreeTheArt()
        {
            ArtCaches.Reset();
            UnityEditor.EditorUtility.UnloadUnusedAssetsImmediate();
            System.GC.Collect();
        }

        [TearDown]
        public void TearDown()
        {
            SaveData.Folder = _savedFolder;
            if (Directory.Exists(_tempFolder))
                Directory.Delete(_tempFolder, true);
        }

        // --- Content ---

        [Test]
        public void DefaultContent_IsValid()
        {
            var problems = GameData.Validate(GameData.DefaultVehicles, GameData.DefaultSkins, GameData.DefaultQuests);
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void LiveCatalog_IsValid()
        {
            GameData.ReloadCatalog();
            var problems = GameData.Validate(GameData.Vehicles, GameData.Skins, GameData.Quests);
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void EveryAbility_HasAComponent()
        {
            foreach (AbilityType type in System.Enum.GetValues(typeof(AbilityType)))
            {
                if (type == AbilityType.None)
                    continue;
                var t = VehicleAbility.TypeFor(type);
                Assert.IsNotNull(t, $"{type} has no ability class");
                Assert.IsTrue(typeof(VehicleAbility).IsAssignableFrom(t));
            }
        }

        [Test]
        public void EveryQuestType_IsTrackedByRunStats()
        {
            var run = new RunStats { Seconds = 1, Coins = 2, Wrecks = 3, MaxStars = 4, NitroSeconds = 5, Distance = 6, Smashed = 7, Jumps = 8, Evades = 9, DriftPoints = 10, Heists = 11 };
            var seen = new System.Collections.Generic.HashSet<float>();
            foreach (QuestType t in System.Enum.GetValues(typeof(QuestType)))
                Assert.IsTrue(seen.Add(run.Get(t)), $"{t} reads the same stat as another quest type");
        }

        // --- Saving ---

        [Test]
        public void Save_RoundTrips()
        {
            var data = new SaveData { cash = 1234, bestScore = 99 };
            data.ownedVehicles.Add("muscle");
            data.Save();
            var loaded = SaveData.Load();
            Assert.AreEqual(1234, loaded.cash);
            Assert.AreEqual(99, loaded.bestScore);
            CollectionAssert.Contains(loaded.ownedVehicles, "muscle");
        }

        [Test]
        public void DamagedSave_FallsBackToBackup()
        {
            var data = new SaveData { cash = 100 };
            data.Save();
            data.cash = 200;
            data.Save();                         // the 100-cash save is now the backup
            File.WriteAllText(Path.Combine(_tempFolder, "save.json"), "{ \"cash\": 5, \"ownedVeh");   // cut off mid-write
            LogAssertIgnore();
            var loaded = SaveData.Load();
            Assert.AreEqual(100, loaded.cash);
        }

        [Test]
        public void MissingSave_StartsFresh()
        {
            var loaded = SaveData.Load();
            Assert.AreEqual(0, loaded.cash);
            CollectionAssert.Contains(loaded.ownedVehicles, "racer");
        }

        [Test]
        public void VersionOneSave_LoadsWithNewFieldsAtDefaults()
        {
            Directory.CreateDirectory(_tempFolder);
            File.WriteAllText(Path.Combine(_tempFolder, "save.json"),
                "{\"bestScore\":50,\"cash\":300,\"ownedVehicles\":[\"racer\"],\"ownedSkins\":[\"blue\"],\"vehicle\":\"racer\",\"skin\":\"blue\",\"quests\":[],\"questsCompleted\":2}");
            var loaded = SaveData.Load();
            Assert.AreEqual(300, loaded.cash);
            Assert.AreEqual(SaveData.CurrentVersion, loaded.version);
            Assert.AreEqual(0, loaded.runs);
            Assert.IsNotNull(loaded.achievements);
            Assert.AreEqual("", loaded.lastDaily);
        }

        // --- Progression ---

        [Test]
        public void Buying_NeedsEnoughCash_ThenEquips()
        {
            var p = new Progress(new SaveData { cash = 100 });
            var muscle = GameData.Vehicle("muscle");
            Assert.IsFalse(p.BuyOrEquip(muscle));
            Assert.IsFalse(p.Owns(muscle));
            p.Data.cash = muscle.Price + 5;
            Assert.IsTrue(p.BuyOrEquip(muscle));
            Assert.IsTrue(p.Owns(muscle));
            Assert.AreEqual(5, p.Data.cash);
            Assert.AreEqual("muscle", p.Data.vehicle);
        }

        [Test]
        public void MapVehicles_CannotBeBought()
        {
            var p = new Progress(new SaveData { cash = 100000 });
            Assert.IsFalse(p.BuyOrEquip(GameData.Vehicle("jet")));
        }

        [Test]
        public void DailyReward_ClaimsOncePerDay_AndStreaks()
        {
            var p = new Progress(new SaveData { lastDaily = DailyChallenge.DayKey(System.DateTime.Now.AddDays(-1)), dailyStreak = 2 });
            Assert.IsTrue(p.DailyAvailable);
            Assert.AreEqual(3, p.NextDailyDay);
            int got = p.ClaimDaily();
            Assert.AreEqual(GameData.DailyRewards[2], got);
            Assert.AreEqual(0, p.ClaimDaily(), "second claim on the same day pays nothing");
            Assert.IsFalse(p.DailyAvailable);
        }

        [Test]
        public void DailyReward_MissedDay_ResetsStreak()
        {
            var p = new Progress(new SaveData { lastDaily = "2000-01-01", dailyStreak = 5 });
            Assert.AreEqual(1, p.NextDailyDay);
        }

        [Test]
        public void FinishedQuests_PayAndAreReplaced()
        {
            var p = new Progress(new SaveData());
            var q = p.Data.quests[0];
            var type = GameData.Quests[q.def].Type;
            var run = new RunStats();
            switch (type)
            {
                case QuestType.Survive: run.Seconds = q.target; break;
                case QuestType.Coins: run.Coins = q.target; break;
                case QuestType.Wrecks: run.Wrecks = q.target; break;
                case QuestType.Stars: run.MaxStars = q.target; break;
                case QuestType.NitroSeconds: run.NitroSeconds = q.target; break;
                case QuestType.Smash: run.Smashed = q.target; break;
                case QuestType.Jumps: run.Jumps = q.target; break;
                case QuestType.Evade: run.Evades = q.target; break;
                case QuestType.Drift: run.DriftPoints = q.target; break;
                case QuestType.Heists: run.Heists = q.target; break;
                default: run.Distance = q.target; break;
            }
            var done = p.CompleteQuests(run);
            Assert.GreaterOrEqual(done.Count, 1);
            Assert.AreEqual(q.reward, p.Data.cash - SumOtherRewards(done, q.reward));
            Assert.AreNotSame(q, p.Data.quests[0]);
            Assert.AreEqual(Progress.ActiveQuests, p.Data.quests.Count);
        }

        static int SumOtherRewards(System.Collections.Generic.List<(string text, int reward)> done, int first)
        {
            int total = 0;
            foreach (var (_, r) in done) total += r;
            return total - first;
        }

        [Test]
        public void HeliNet_LandsOnACarThatHoldsItsLine()
        {
            var start = new Vector3(10f, 0.6f, -4f);
            foreach (float speed in new[] { 8f, 20f, 36f, 45f })
            {
                var v = new Vector3(1f, 0f, 0.5f).normalized * speed;
                var target = HeliNets.Aim(start, v);
                Assert.AreEqual(0f, target.y, 1e-4f);
                // Holds its line and speed: dead centre when it lands, whatever the speed.
                Assert.IsTrue(HeliNets.Covers(target, start + v * HeliNets.FallTime), $"missed a car holding {speed} m/s");
                Assert.Less(Vector3.Distance(target, new Vector3(start.x, 0f, start.z) + v * HeliNets.FallTime), 0.01f);
                // Stopped dead the moment it was let go: clear of it at any speed worth netting.
                Assert.IsFalse(HeliNets.Covers(target, start), $"caught a car that braked from {speed} m/s");
                // Swerved one net-width sideways: clear too.
                var side = Vector3.Cross(Vector3.up, v.normalized) * (HeliNets.Radius + 0.5f);
                Assert.IsFalse(HeliNets.Covers(target, start + v * HeliNets.FallTime + side));
            }
            Assert.GreaterOrEqual(HeliNets.FromStars, 9);
            Assert.Greater(HeliNets.DodgeBonus, 0);
        }

        [Test]
        public void Lowrider_HasHydraulics_AShortHopNotAFreeGhost()
        {
            var lowrider = System.Array.Find(GameData.Vehicles, v => v.Id == "lowrider");
            Assert.IsNotNull(lowrider, "the Lowrider is missing from the catalog (regenerate GameCatalog.asset)");
            Assert.AreEqual(AbilityType.Hydraulics, lowrider.Ability);
            Assert.AreEqual(CarKind.Lowrider, lowrider.Model);
            Assert.Greater(lowrider.Price, 0);
            Assert.AreEqual(typeof(HydraulicsAbility), VehicleAbility.TypeFor(AbilityType.Hydraulics));
            // Every power in the list has a component behind it.
            foreach (AbilityType type in System.Enum.GetValues(typeof(AbilityType)))
                if (type != AbilityType.None)
                    Assert.IsNotNull(VehicleAbility.TypeFor(type), $"{type} has no component");
            // A bounce is short and low, and the car spends most of its time on the road (a hopping car passes through traffic).
            Assert.Less(HydraulicsAbility.HopHeight, 2.5f);
            Assert.Less(HydraulicsAbility.HopTime / (HydraulicsAbility.HopTime + HydraulicsAbility.Recharge), 0.25f);
        }

        [Test]
        public void ShootingStars_OnlyAtNight_AndNothingToWishOnWithoutOne()
        {
            var go = new GameObject("StarsTest");
            try
            {
                var stars = go.AddComponent<ShootingStars>();
                stars.DebugStreakNow();
                for (int i = 0; i < 50; i++)
                    stars.Tick(1f, night: false);
                Assert.IsFalse(stars.InSky, "a shooting star came out in daylight");
                Assert.IsFalse(stars.CanWish);
                Assert.IsFalse(stars.Wish(), "a wish was granted with no star in the sky");
                Assert.AreEqual(0, stars.Seen);
                // A star is gone long before the next one is due, and the prizes are worth having.
                Assert.Less(ShootingStars.AirTime, ShootingStars.MinGap);
                Assert.Less(ShootingStars.MinGap, ShootingStars.MaxGap);
                Assert.Greater(GameManager.WishCash, 0);
                Assert.Greater(GameManager.WishPoints, 0);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void CashVan_IsWorthRobbing_ButNotMoreThanTheGoldCar()
        {
            Assert.AreEqual(3, TrafficCar.CashVanHits);
            int haul = TrafficCar.CashVanStacks * Coins.Value;
            Assert.GreaterOrEqual(haul, 250, "three knocks and a star for pocket change");
            Assert.Less(haul, 500, "the cash van should not out-pay the gold car");
            Assert.IsNull(TrafficCar.CashVan, "a cash van is left over from an earlier run");
            // A bounce only counts as clearing a car from a real height.
            Assert.Greater(HydraulicsAbility.MinClearHeight, 0.5f);
            Assert.Less(HydraulicsAbility.MinClearHeight, HydraulicsAbility.HopHeight);
        }

        [Test]
        public void CircusCannon_SameMapSameCannon_AndItAimsAtOpenRoad()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                Assert.IsTrue(CircusCannon.Place(world, 4242, null, out var at, out var target, out _), "no park had room for the cannon");
                Assert.IsTrue(CircusCannon.Place(world, 4242, null, out var at2, out var target2, out _));
                Assert.AreEqual(District.Park, world.DistrictAt(at));
                Assert.Less(Vector3.Distance(at, at2), 0.01f, "the cannon moved between two builds of the same map");
                Assert.Less(Vector3.Distance(target, target2), 0.01f, "the first shot differs between two builds of the same map");
                float range = Vector3.Distance(target, at);
                Assert.GreaterOrEqual(range, CircusCannon.MinRange - World.TileSize);
                Assert.LessOrEqual(range, CircusCannon.MaxRange + World.TileSize);
                var tile = World.TileOf(target);
                Assert.AreEqual(Tile.Road, world.TileAt(tile), "the cannon is aimed at something that is not a road");
                Assert.IsFalse(world.IsBridge(tile));
                Assert.IsFalse(world.IsWater(target));
                Assert.Greater(CircusCannon.FirstShot, CircusCannon.LaterShot);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SteamManholes_SameMapSameManholes_OnStraightDowntownStreets()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = SteamManholes.Place(world, 4242, world.SpawnPosition);
                var b = SteamManholes.Place(world, 4242, world.SpawnPosition);
                Assert.Greater(a.Count, 3, "hardly any manholes downtown");
                Assert.LessOrEqual(a.Count, SteamManholes.Count);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i], b[i]), 0.001f, "manholes moved between two builds of the same map");
                    var t = World.TileOf(a[i]);
                    Assert.AreEqual(Tile.Road, world.TileAt(t));
                    Assert.AreEqual(District.Downtown, world.DistrictAt(a[i]));
                    Assert.IsFalse(world.IsBridge(t));
                    Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a manhole in the middle of a junction");
                    Assert.Greater(Vector3.Distance(a[i], world.SpawnPosition), 30f, "a manhole under the start line");
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i], a[j]), SteamManholes.MinSpacing);
                }
                Assert.Less(SteamManholes.Warning + SteamManholes.BlowTime, SteamManholes.MinGap);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void GiantFootball_SameMapSamePitch_InAParkAwayFromTheCannon()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                Assert.IsTrue(CircusCannon.Place(world, 4242, null, out var cannon, out _, out _));
                Assert.IsTrue(GiantFootball.Place(world, 4242, new[] { cannon }, out var spot, out var dir), "no park had room for the pitch");
                Assert.IsTrue(GiantFootball.Place(world, 4242, new[] { cannon }, out var spot2, out var dir2));
                Assert.Less(Vector3.Distance(spot, spot2), 0.01f, "the pitch moved between two builds of the same map");
                Assert.Less(Vector3.Distance(dir, dir2), 0.01f);
                Assert.AreEqual(District.Park, world.DistrictAt(spot));
                Assert.AreEqual(District.Park, world.DistrictAt(spot + dir * GiantFootball.ShotLength), "the goal is outside the park");
                Assert.Greater(Vector3.Distance(spot, cannon), World.Lot * 0.5f, "the pitch shares a park with the cannon");
                Assert.IsFalse(world.IsWater(spot));
                Assert.Greater(GiantFootball.GoalHalfWidth, GiantFootball.BallRadius * 1.5f, "the ball barely fits the goal");
                Assert.Greater(GiantFootball.FirstGoal, GiantFootball.LaterGoal);
                Assert.Greater(Tumbleweeds.Bonus, 0);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TollBooths_SameMapSamePlazas_OnStraightRoadsFarApart()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = TollBooths.Place(world, 4242, world.SpawnPosition, null);
                var b = TollBooths.Place(world, 4242, world.SpawnPosition, null);
                Assert.AreEqual(TollBooths.Plazas, a.Count, "not enough room on the map for the toll plazas");
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a toll plaza moved between two builds of the same map");
                    var t = World.TileOf(a[i].at);
                    Assert.AreEqual(Tile.Road, world.TileAt(t));
                    Assert.IsFalse(world.IsBridge(t));
                    Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a toll plaza in a junction");
                    Assert.AreEqual(1f, Mathf.Abs(a[i].along.x) + Mathf.Abs(a[i].along.z), 1e-4f);
                    Assert.Greater(Vector3.Distance(a[i].at, world.SpawnPosition), 80f);
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), TollBooths.MinApart);
                }
                // An arm from each kerb covers its half of the road (the road is one tile wide).
                Assert.GreaterOrEqual(TollBooths.ArmLength * 2f, World.TileSize - 2.5f);
                Assert.Greater(TollBooths.DodgeBonus, 0);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void OilDrums_SameMapSameDrums_OnTheShoulderInTheIndustrialZone()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = OilDrums.Place(world, 4242, world.SpawnPosition);
                var b = OilDrums.Place(world, 4242, world.SpawnPosition);
                Assert.Greater(a.Count, 2, "hardly any oil drums in the industrial zone");
                Assert.LessOrEqual(a.Count, OilDrums.Clusters);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "oil drums moved between two builds of the same map");
                    Assert.AreEqual(District.Industrial, world.DistrictAt(a[i].at));
                    var t = World.TileOf(a[i].at);
                    Assert.AreEqual(Tile.Road, world.TileAt(t), "the drums stand on the road's own shoulder");
                    // Off the driving lanes, and the spill points back at the road.
                    var fromCentre = a[i].at - World.TileCenter(t);
                    float out_ = Mathf.Abs(Vector3.Dot(fromCentre, a[i].toRoad));
                    Assert.Greater(out_, 7.2f, "drums standing in a traffic lane");
                    Assert.Less(Vector3.Dot(fromCentre, a[i].toRoad), 0f);
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), OilDrums.MinSpacing);
                }
                Assert.Greater(OilDrums.SlipBonus, 0);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void JetBlast_StaysInsideTheAirfield()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                Assert.IsNotNull(world.AirportSpot, "this map has no airfield");
                Assert.IsTrue(JetBlast.Place(world, null, out var centre, out var tail), "no room for the airliner on the strip");
                Assert.IsTrue(world.IsAirport(centre));
                // The whole corridor, edge to edge, is on the airfield's own block: nothing on the public road is blown about.
                foreach (float along in new[] { 0.5f, JetBlast.Length * 0.5f, JetBlast.Length - 0.5f })
                    foreach (float across in new[] { -JetBlast.HalfWidth, 0f, JetBlast.HalfWidth })
                    {
                        var p = tail + Vector3.right * along + Vector3.forward * across;
                        Assert.IsTrue(world.IsAirport(p), $"the blast reaches off the airfield at {along:0.0} m along, {across:0.0} m across");
                        Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(p)), "the blast reaches a public road");
                    }
                // A ramp standing on the strip rules the airliner out.
                Assert.IsFalse(JetBlast.Place(world, new[] { tail + Vector3.right * 10f }, out _, out _));
                Assert.Less(JetBlast.SpoolTime + JetBlast.BlastTime, JetBlast.MinGap);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WaterRamps_FloatMidRiver_WithOpenWaterEitherWay()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = WaterRamps.Place(world, 4242, null);
                var b = WaterRamps.Place(world, 4242, null);
                Assert.Greater(a.Count, 0, "no straight reach of river for a ramp");
                Assert.LessOrEqual(a.Count, WaterRamps.Max);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i], b[i]), 0.001f, "a water ramp moved between two builds of the same map");
                    // Open water for a whole jump upstream and downstream, and nothing overhead.
                    for (float dz = -WaterRamps.ClearWater; dz <= WaterRamps.ClearWater; dz += 4f)
                    {
                        var p = a[i] + Vector3.forward * dz;
                        Assert.IsTrue(world.IsBoatWater(p, 5f), $"a jump from ramp {i} would come down on the bank ({dz:0} m along)");
                        Assert.IsFalse(world.UnderBridge(p), $"ramp {i} throws boats at a bridge ({dz:0} m along)");
                    }
                }
                // The longest jump a boat can make stays inside the water that was checked.
                Assert.Less(WaterRamps.MaxFlight + 4f, WaterRamps.ClearWater, "a fast boat jumps further than the water checked");
                // The ferry's crossing rules a reach out.
                if (a.Count > 0)
                    Assert.IsFalse(WaterRamps.Place(world, 4242, new[] { a[0] + Vector3.right * 30f }).Exists(p => Vector3.Distance(p, a[0]) < 1f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void CattleCrossings_SameMapSameCrossings_WithFarmlandBothSides()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = CattleCrossing.Place(world, 4242, world.SpawnPosition, null);
                var b = CattleCrossing.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no farm road with fields on both sides");
                Assert.LessOrEqual(a.Count, CattleCrossing.Crossings);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a cattle crossing moved between two builds of the same map");
                    var t = World.TileOf(a[i].at);
                    Assert.AreEqual(Tile.Road, world.TileAt(t));
                    Assert.IsFalse(world.IsBridge(t));
                    var side = Vector3.Cross(Vector3.up, a[i].along);
                    Assert.AreEqual(District.Farm, world.DistrictAt(a[i].at + side * 16f));
                    Assert.AreEqual(District.Farm, world.DistrictAt(a[i].at - side * 16f));
                    Assert.Greater(Vector3.Distance(a[i].at, world.SpawnPosition), 100f);
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), CattleCrossing.MinApart);
                }
                // Honking is worth it: a trotting herd clears the road several times faster.
                Assert.Greater(CattleCrossing.TrotSpeed, CattleCrossing.WalkSpeed * 3f);
                // Something in the way rules a spot out.
                Assert.IsFalse(CattleCrossing.Place(world, 4242, world.SpawnPosition, new[] { a[0].at }).Exists(s => Vector3.Distance(s.at, a[0].at) < 1f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void DynamitePlungers_SameMapSameSites_OnStraightDesertRoads()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = DynamitePlungers.Place(world, 4242, world.SpawnPosition, null);
                var b = DynamitePlungers.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no straight desert road for a blasting site");
                Assert.LessOrEqual(a.Count, DynamitePlungers.Sites);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a blasting site moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(a[i].side, b[i].side), 0.001f);
                    // The rocks and both plates are on straight road: no junction, no bridge.
                    foreach (float along in new[] { -DynamitePlungers.PlateOut, 0f, DynamitePlungers.PlateOut })
                    {
                        var t = World.TileOf(a[i].at + a[i].along * along);
                        Assert.AreEqual(Tile.Road, world.TileAt(t));
                        Assert.IsFalse(world.IsBridge(t));
                        Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a plate or the rubble in a junction");
                    }
                    Assert.AreEqual(District.Desert, world.DistrictAt(a[i].at + a[i].side * 20f));
                    Assert.IsFalse(world.IsAirport(a[i].at + a[i].side * 20f));
                    Assert.AreEqual(0f, Vector3.Dot(a[i].side, a[i].along), 1e-4f);
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), DynamitePlungers.MinApart);
                }
                // A car leaving a plate at the slowest speed that sets it off is still well clear when the rocks land.
                Assert.Greater(DynamitePlungers.PlateOut, 12f);
                Assert.Less(DynamitePlungers.WallTime, DynamitePlungers.RearmTime);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Windmills_SweepTheKerbsideLane_AndNeverTheInsideLanes()
        {
            // Lane centres are 1.8 m and 5.4 m out from the middle of the road, on both sides.
            bool kerbHit = false, kerbClear = false;
            for (float angle = 0f; angle < 360f; angle += 0.5f)
            {
                Assert.IsFalse(Windmills.SailAt(1.8f, angle), $"a sail reaches the inside lane at {angle} degrees");
                Assert.IsFalse(Windmills.SailAt(-1.8f, angle), "a sail reaches the far side of the road");
                Assert.IsFalse(Windmills.SailAt(-5.4f, angle), "a sail reaches the far side of the road");
                if (Windmills.SailAt(5.4f, angle))
                    kerbHit = true;
                else
                    kerbClear = true;
            }
            Assert.IsTrue(kerbHit, "the sails never come down into the kerbside lane");
            Assert.IsTrue(kerbClear, "the kerbside lane is never clear");
            // Clear for long enough to get a car through: the longest gap, in seconds.
            float longest = 0f, run = 0f;
            for (float angle = 0f; angle < 720f; angle += 0.5f)
            {
                run = Windmills.SailAt(5.4f, angle) ? 0f : run + 0.5f / Windmills.DegreesPerSecond;
                longest = Mathf.Max(longest, run);
            }
            Assert.Greater(longest, 0.8f, "the gap between sails is too short to drive through");
            // The sails stop short of the ground.
            Assert.Less(Windmills.BladeLength, Windmills.HubHeight);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = Windmills.Place(world, 4242, world.SpawnPosition, null);
                var b = Windmills.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no farm road with room for a windmill");
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a windmill moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(a[i].side, b[i].side), 0.001f);
                    Assert.AreEqual(District.Farm, world.DistrictAt(a[i].at + a[i].side * 20f));
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(a[i].at)));
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SubwayTunnels_TwoMouthsInTown_FarApart()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = SubwayTunnels.Place(world, 4242, world.SpawnPosition, null);
                var b = SubwayTunnels.Place(world, 4242, world.SpawnPosition, null);
                Assert.AreEqual(2, a.Count, "no room in town for the two tunnel mouths");
                Assert.AreEqual(2, b.Count);
                for (int i = 0; i < 2; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].road, b[i].road), 0.001f, "a tunnel mouth moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(a[i].side, b[i].side), 0.001f);
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(a[i].road)));
                    var inside = a[i].road + a[i].side * 13.5f;
                    Assert.IsTrue(world.DistrictAt(inside) is District.Downtown or District.Suburb, "a tunnel mouth out of town");
                    Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(inside)), "a tunnel mouth standing in a road");
                    Assert.IsFalse(world.IsWater(inside));
                }
                Assert.GreaterOrEqual(Vector3.Distance(a[0].road, a[1].road), SubwayTunnels.MinApart);
                // You cannot come out of one mouth and be swallowed again before driving clear.
                Assert.Greater(SubwayTunnels.ClearToRearm, SubwayTunnels.EnterRadius * 2f);
                // Something standing where a mouth would go rules that spot out.
                var blocked = SubwayTunnels.Place(world, 4242, world.SpawnPosition, new[] { a[0].road + a[0].side * 13.5f });
                Assert.IsFalse(blocked.Exists(s => Vector3.Distance(s.road, a[0].road) < 1f && s.side == a[0].side));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void FireworksTruck_IsOneKnock_AndWorthLessThanTheCashVan()
        {
            Assert.IsNull(TrafficCar.FireworksTruck, "a fireworks truck is left over from an earlier run");
            // A nudge in traffic does not set it off; a proper ram does (the same knock the cash van needs).
            Assert.GreaterOrEqual(TrafficCar.FireworksImpact, 4f);
            Assert.Greater(TrafficCar.DazzleRange, 20f);
            Assert.Greater(GameManager.FireworksBonus, 0);
            Assert.Less(GameManager.FireworksBonus, TrafficCar.CashVanStacks * Coins.Value, "the fireworks truck out-pays the cash van");
            Assert.Greater(FireworkShow.Duration, 2f);
        }

        [Test]
        public void HalfPipe_InAParkOfItsOwn_AndEachAirInARowPaysMore()
        {
            for (int chain = 1; chain < HalfPipe.MaxChain; chain++)
                Assert.Greater(HalfPipe.Points(chain + 1), HalfPipe.Points(chain));
            Assert.AreEqual(HalfPipe.Points(HalfPipe.MaxChain), HalfPipe.Points(HalfPipe.MaxChain + 3), "the row has a ceiling");
            // Faster at the wall = higher and longer, within limits; and an air always fits inside the chain window.
            var slow = HalfPipe.AirFor(HalfPipe.MinSpeed);
            var fast = HalfPipe.AirFor(30f);
            Assert.Greater(fast.height, slow.height);
            Assert.GreaterOrEqual(fast.time, slow.time);
            Assert.LessOrEqual(fast.height, 7f);
            Assert.Less(fast.time, HalfPipe.ChainTimeout);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                Assert.IsTrue(CircusCannon.Place(world, 4242, null, out var cannon, out _, out _));
                Assert.IsTrue(GiantFootball.Place(world, 4242, new[] { cannon }, out var spot, out _));
                var taken = new[] { cannon, spot };
                Assert.IsTrue(HalfPipe.Place(world, 4242, taken, out var centre, out var along), "no park had room for the half-pipe");
                Assert.IsTrue(HalfPipe.Place(world, 4242, taken, out var centre2, out var along2));
                Assert.Less(Vector3.Distance(centre, centre2), 0.01f, "the half-pipe moved between two builds of the same map");
                Assert.Less(Vector3.Distance(along, along2), 0.01f);
                var across = Vector3.Cross(Vector3.up, along);
                float reach = HalfPipe.FlatHalf + HalfPipe.WallWidth;
                foreach (float l in new[] { -HalfPipe.HalfLength, 0f, HalfPipe.HalfLength })
                    foreach (float w in new[] { -reach, 0f, reach })
                        Assert.AreEqual(District.Park, world.DistrictAt(centre + along * l + across * w), "the half-pipe sticks out of the park");
                Assert.Greater(Vector3.Distance(centre, cannon), World.Lot * 0.5f, "the half-pipe shares a park with the cannon");
                Assert.Greater(Vector3.Distance(centre, spot), World.Lot * 0.5f, "the half-pipe shares a park with the football pitch");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void BeatTheTrain_TheCloserTheMore()
        {
            Assert.Greater(Railway.BeatBonus(0.3f), Railway.BeatBonus(1f));
            Assert.Greater(Railway.BeatBonus(1f), Railway.BeatBonus(2f));
            Assert.Greater(Railway.BeatBonus(Railway.BeatWindow), 0);
            // The barriers come down long before the window opens: a close call means going round or through them.
            Assert.Less(Railway.BeatWindow, 3.5f);
        }

        [Test]
        public void AbductionUfo_HangsOverAFarmField_AndSetsCarsDownOnOpenRoad()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                Assert.IsTrue(AbductionUfo.Place(world, 4242, null, out var spot, out var target, out var rng), "no farm field for the saucer");
                Assert.IsTrue(AbductionUfo.Place(world, 4242, null, out var spot2, out var target2, out _));
                Assert.Less(Vector3.Distance(spot, spot2), 0.01f, "the saucer's field changed between two builds of the same map");
                Assert.Less(Vector3.Distance(target, target2), 0.01f, "the first ride ends somewhere else on a second build of the same map");
                Assert.AreEqual(District.Farm, world.DistrictAt(spot));
                Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(spot)), "the beam is on a road: you would be taken just driving past");
                // Every ride ends on an ordinary stretch of road.
                for (int ride = 0; ride < 12; ride++)
                {
                    var tile = World.TileOf(target);
                    Assert.AreEqual(Tile.Road, world.TileAt(tile), $"ride {ride} ends off the road");
                    Assert.IsFalse(world.IsBridge(tile));
                    Assert.IsFalse(world.IsWater(target));
                    var next = CircusCannon.FindTarget(world, rng, spot);
                    Assert.IsTrue(next.HasValue);
                    target = next.Value;
                }
                // Something standing in the field rules it out.
                Assert.IsFalse(AbductionUfo.Place(world, 4242, new[] { spot }, out var other, out _, out _) && Vector3.Distance(other, spot) < 1f);
                Assert.Greater(AbductionUfo.FirstRide, AbductionUfo.LaterRide);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Pinata_HangsInAParkOfItsOwn_AndPaysLessThanTheCashVan()
        {
            Assert.AreEqual(3, Pinata.Hits);
            Assert.Less(Pinata.Stacks * Coins.Value, TrafficCar.CashVanStacks * Coins.Value, "the pinata out-pays the cash van");
            Assert.GreaterOrEqual(Pinata.RehangAfter, 90f, "a fresh pinata every minute is a cash machine");
            // A car fits between the posts with room to spare.
            Assert.Greater(Pinata.PostGap, 5f);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                Assert.IsTrue(CircusCannon.Place(world, 4242, null, out var cannon, out _, out _));
                Assert.IsTrue(GiantFootball.Place(world, 4242, new[] { cannon }, out var spot, out _));
                Assert.IsTrue(HalfPipe.Place(world, 4242, new[] { cannon, spot }, out var pipe, out _));
                var taken = new[] { cannon, spot, pipe };
                Assert.IsTrue(Pinata.Place(world, 4242, taken, out var at, out var facing), "no park had room for the pinata");
                Assert.IsTrue(Pinata.Place(world, 4242, taken, out var at2, out var facing2));
                Assert.Less(Vector3.Distance(at, at2), 0.01f, "the pinata moved between two builds of the same map");
                Assert.Less(Vector3.Distance(facing, facing2), 0.01f);
                Assert.AreEqual(District.Park, world.DistrictAt(at));
                foreach (var other in taken)
                    Assert.Greater(Vector3.Distance(at, other), World.Lot * 0.5f, "the pinata shares a park with something else");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SmallChange_TrolleysAndTumbleweedsPayPennies()
        {
            // Things that turn up by themselves near the player pay little: a few points and a combo tick.
            Assert.LessOrEqual(ShoppingTrolleys.Bonus, 15);
            Assert.LessOrEqual(Tumbleweeds.Bonus, 15);
            Assert.Greater(ShoppingTrolleys.Bonus, 0);
            Assert.LessOrEqual(ShoppingTrolleys.Max, 8);
        }

        [Test]
        public void MudPatches_OneSideOfAFarmRoad_TheOtherSideClean()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = MudPatches.Place(world, 4242, world.SpawnPosition, null);
                var b = MudPatches.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no farm road for a mud patch");
                Assert.LessOrEqual(a.Count, MudPatches.Count);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a mud patch moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(a[i].side, b[i].side), 0.001f);
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(a[i].at)));
                    Assert.AreEqual(District.Farm, world.DistrictAt(a[i].at + a[i].side * 20f), "mud with no farm gate beside it");
                    // Both lanes on the gate's side are mud; both lanes on the other side are clean.
                    foreach (float lane in new[] { 1.8f, 5.4f })
                    {
                        Assert.IsTrue(MudPatches.InMud(a[i].at, a[i].along, a[i].side, a[i].at + a[i].side * lane), $"lane {lane} on the muddy side is dry");
                        Assert.IsFalse(MudPatches.InMud(a[i].at, a[i].along, a[i].side, a[i].at - a[i].side * lane), $"lane {lane} on the clean side is muddy");
                    }
                    Assert.IsFalse(MudPatches.InMud(a[i].at, a[i].along, a[i].side, a[i].at + a[i].side * 3.6f + a[i].along * (MudPatches.HalfLength + 1f)));
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), MudPatches.MinApart);
                }
                // The police come off worse than the player.
                Assert.Less(MudPatches.PoliceSpeed, MudPatches.PlayerSpeed);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void GiantDominoes_ARowThatCanReachItsNeighbour_InAParkOfItsOwn()
        {
            // A falling domino reaches the next one: it is taller than the gap, with room to lean.
            Assert.Greater(GiantDominoes.Height, GiantDominoes.Spacing + 0.5f);
            // Each one in a run pays a little more than the last, and the whole row is worth knocking down.
            int total = 0;
            for (int nth = 1; nth <= GiantDominoes.Count; nth++)
            {
                if (nth > 1)
                    Assert.Greater(GiantDominoes.Pays(nth), GiantDominoes.Pays(nth - 1));
                total += GiantDominoes.Pays(nth);
            }
            Assert.Less(total + GiantDominoes.AllDownBonus, 500, "the dominoes out-pay a jump off the car transporter and a cannon shot put together");
            Assert.GreaterOrEqual(GiantDominoes.ResetAfter, 90f);
            // The row is evenly spaced along its curve.
            var row = GiantDominoes.Layout(Vector3.zero, Vector3.forward, 5f);
            Assert.AreEqual(GiantDominoes.Count, row.Count);
            for (int i = 1; i < row.Count; i++)
                Assert.AreEqual(GiantDominoes.Spacing, Vector3.Distance(row[i].at, row[i - 1].at), 0.01f);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                Assert.IsTrue(CircusCannon.Place(world, 4242, null, out var cannon, out _, out _));
                Assert.IsTrue(GiantFootball.Place(world, 4242, new[] { cannon }, out var spot, out _));
                Assert.IsTrue(HalfPipe.Place(world, 4242, new[] { cannon, spot }, out var pipe, out _));
                Assert.IsTrue(Pinata.Place(world, 4242, new[] { cannon, spot, pipe }, out var pinata, out _));
                var taken = new[] { cannon, spot, pipe, pinata };
                Assert.IsTrue(GiantDominoes.Place(world, 4242, taken, out var start, out var heading, out float curve), "no park had room for the dominoes");
                Assert.IsTrue(GiantDominoes.Place(world, 4242, taken, out var start2, out var heading2, out float curve2));
                Assert.Less(Vector3.Distance(start, start2), 0.01f, "the dominoes moved between two builds of the same map");
                Assert.Less(Vector3.Distance(heading, heading2), 0.01f);
                Assert.AreEqual(curve, curve2);
                foreach (var (at, _) in GiantDominoes.Layout(start, heading, curve))
                {
                    Assert.AreEqual(District.Park, world.DistrictAt(at), "a domino stands outside the park");
                    foreach (var other in taken)
                        Assert.Greater(Vector3.Distance(at, other), World.Lot * 0.5f - 4f, "the dominoes share a park with something else");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Beehives_OnTheVergeOfFarmFields_OffTheRoad()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = Beehives.Place(world, 4242, world.SpawnPosition, null);
                var b = Beehives.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no farm verge for the beehives");
                Assert.LessOrEqual(a.Count, Beehives.Clusters);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "beehives moved between two builds of the same map");
                    Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(a[i].at)), "beehives standing in the road");
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(a[i].at + a[i].toRoad * 6f)), "the hives are not beside a road");
                    Assert.AreEqual(District.Farm, world.DistrictAt(a[i].at - a[i].toRoad * 10f));
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), Beehives.MinApart);
                }
                // A swarm can catch a police car that has slowed for a corner, and stays long enough to matter.
                Assert.Greater(Beehives.SwarmSpeed, 12f);
                Assert.Greater(Beehives.StingTime, 3f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void PaintSpill_ThreePuddlesOnOneSideOfADowntownStreet()
        {
            Assert.AreEqual(PaintSpill.Puddles, PaintSpill.Colours.Length, "one colour per puddle");
            // The puddles do not run into each other, and the whole spill fits on the three straight tiles of a block.
            Assert.Greater(PaintSpill.PuddleGap, PaintSpill.PuddleRadius * 2f);
            Assert.Less(PaintSpill.PuddleGap + PaintSpill.PuddleRadius, World.TileSize * 1.5f - 2f);
            Assert.Greater(PaintSpill.StripeTime, 2f);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                Assert.IsTrue(PaintSpill.Place(world, 4242, world.SpawnPosition, null, out var at, out var along, out var side), "no downtown street for the paint spill");
                Assert.IsTrue(PaintSpill.Place(world, 4242, world.SpawnPosition, null, out var at2, out var along2, out var side2));
                Assert.Less(Vector3.Distance(at, at2), 0.001f, "the paint spill moved between two builds of the same map");
                Assert.Less(Vector3.Distance(side, side2), 0.001f);
                Assert.AreEqual(0f, Vector3.Dot(along, side), 1e-4f);
                for (int i = -1; i <= 1; i++)
                {
                    var puddle = at + side * 3.6f + along * (i * PaintSpill.PuddleGap);
                    var t = World.TileOf(puddle);
                    Assert.AreEqual(Tile.Road, world.TileAt(t), "a puddle off the road");
                    Assert.AreEqual(District.Downtown, world.DistrictAt(puddle));
                    Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a puddle in a junction");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SpeedBumps_AcrossStraightSuburbanStreets_ALittleAir()
        {
            // Faster = higher and longer, but never more than a hop.
            var slow = SpeedBumps.AirFor(SpeedBumps.AirSpeed);
            var fast = SpeedBumps.AirFor(40f);
            Assert.GreaterOrEqual(fast.height, slow.height);
            Assert.GreaterOrEqual(fast.time, slow.time);
            Assert.LessOrEqual(fast.height, 2.2f);
            Assert.LessOrEqual(fast.time, 0.75f);
            Assert.LessOrEqual(SpeedBumps.AirBonus, 25, "a speed bump is small change");
            // No spike strip is laid where a bump would throw the car clean over it.
            for (float speed = SpeedBumps.AirSpeed; speed <= 90f; speed += 3f)
                Assert.Less(speed * SpeedBumps.AirFor(speed).time + SpeedBumps.HalfDepth, GameManager.SpikesClearOfBumps - 2f, "a bump that throws the car past where spike strips are kept clear");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = SpeedBumps.Place(world, 4242, world.SpawnPosition, null);
                var b = SpeedBumps.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no suburban street for a speed bump");
                Assert.LessOrEqual(a.Count, SpeedBumps.Count);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a speed bump moved between two builds of the same map");
                    var t = World.TileOf(a[i].at);
                    Assert.AreEqual(Tile.Road, world.TileAt(t));
                    Assert.IsFalse(world.IsBridge(t));
                    Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a speed bump in a junction");
                    var across = Vector3.Cross(Vector3.up, a[i].along);
                    Assert.AreEqual(District.Suburb, world.DistrictAt(a[i].at + across * 20f));
                    Assert.AreEqual(District.Suburb, world.DistrictAt(a[i].at - across * 20f));
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), SpeedBumps.MinApart);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void BouncyCastle_ABigSoftBounce_InAParkOfItsOwnWhenThereIsOne()
        {
            var gentle = BouncyCastle.BounceFor(BouncyCastle.MinSpeed);
            var flatOut = BouncyCastle.BounceFor(45f);
            Assert.GreaterOrEqual(gentle.height, 4f, "a bouncy castle that barely bounces");
            Assert.Greater(flatOut.height, gentle.height);
            Assert.LessOrEqual(flatOut.height, 7.5f);
            Assert.Less(flatOut.time, BouncyCastle.Rest, "it can throw the car again before it has come down");
            Assert.Greater(BouncyCastle.FirstBounce, BouncyCastle.LaterBounce);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                Assert.IsTrue(CircusCannon.Place(world, 4242, null, out var cannon, out _, out _));
                Assert.IsTrue(GiantFootball.Place(world, 4242, new[] { cannon }, out var spot, out _));
                Assert.IsTrue(HalfPipe.Place(world, 4242, new[] { cannon, spot }, out var pipe, out _));
                Assert.IsTrue(Pinata.Place(world, 4242, new[] { cannon, spot, pipe }, out var pinata, out _));
                Assert.IsTrue(GiantDominoes.Place(world, 4242, new[] { cannon, spot, pipe, pinata }, out var dominoes, out _, out _));
                var taken = new[] { cannon, spot, pipe, pinata, dominoes };
                // Not every map has a sixth park: when this one does, the castle is alone in it and the same every time.
                if (BouncyCastle.Place(world, 4242, taken, out var at, out var facing))
                {
                    Assert.IsTrue(BouncyCastle.Place(world, 4242, taken, out var at2, out var facing2));
                    Assert.Less(Vector3.Distance(at, at2), 0.01f, "the bouncy castle moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(facing, facing2), 0.01f);
                    Assert.AreEqual(District.Park, world.DistrictAt(at));
                    foreach (var other in taken)
                        Assert.Greater(Vector3.Distance(at, other), World.Lot * 0.5f - 6f, "the bouncy castle shares a park with something else");
                    // The way in runs from the street side towards the middle of the park, and however the car goes in
                    // it is never thrown out of the park: the room it is given ends inside the lot.
                    Assert.IsTrue(BouncyCastle.Place(world, 4242, taken, out _, out _, out var park));
                    Assert.Greater(Vector3.Dot(park - at, facing), 10f, "the way into the castle points out of the park");
                    foreach (var dir in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right, new Vector3(0.7071f, 0f, 0.7071f), new Vector3(-0.7071f, 0f, -0.7071f) })
                    {
                        float room = BouncyCastle.Room(at, dir, park);
                        var lands = at + dir * room;
                        Assert.LessOrEqual(Mathf.Abs(lands.x - park.x), World.Lot * 0.5f - 2.9f, "a bounce that leaves the park");
                        Assert.LessOrEqual(Mathf.Abs(lands.z - park.z), World.Lot * 0.5f - 2.9f, "a bounce that leaves the park");
                        Assert.Greater(room, 2f);
                    }
                    Assert.Greater(BouncyCastle.Room(at, facing, park), 25f, "no room to fly on into the park through the front");
                }
                // A park that is taken is never used.
                Assert.IsFalse(BouncyCastle.Place(world, 4242, new[] { cannon }, out var again, out _) && Vector3.Distance(again, cannon) < World.Lot * 0.5f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void GlassCarriers_AcrossAStraightDowntownStreet_PavementBothSides()
        {
            Assert.Greater(GlassCarriers.FirstBonus, GlassCarriers.LaterBonus);
            // They wait wholly off the road, and are across it in well under half a minute.
            Assert.Greater(GlassCarriers.Reach - GlassCarriers.PaneWidth * 0.5f - GlassCarriers.Arm, GlassCarriers.HalfRoad);
            Assert.Less(2f * GlassCarriers.Reach / GlassCarriers.WalkSpeed, 20f);
            Assert.Greater(GlassCarriers.NewPaneAfter, 20f, "a new pane every few seconds is a cash machine");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = GlassCarriers.Place(world, 4242, world.SpawnPosition, null);
                var b = GlassCarriers.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no downtown street with room for the glass carriers");
                Assert.LessOrEqual(a.Count, GlassCarriers.Sites);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "the glass carriers moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(a[i].side, b[i].side), 0.001f);
                    Assert.AreEqual(0f, Vector3.Dot(a[i].along, a[i].side), 1e-4f);
                    var t = World.TileOf(a[i].at);
                    Assert.AreEqual(Tile.Road, world.TileAt(t));
                    Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "glass carriers in a junction");
                    Assert.AreEqual(District.Downtown, world.DistrictAt(a[i].at + a[i].side * 20f));
                    Assert.AreEqual(District.Downtown, world.DistrictAt(a[i].at - a[i].side * 20f));
                    Assert.Greater(Vector3.Distance(a[i].at, world.SpawnPosition), 79f);
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), GlassCarriers.MinApart);
                }
                // Somewhere another street feature already is, is left alone.
                foreach (var spot in GlassCarriers.Place(world, 4242, world.SpawnPosition, new[] { a[0].at }))
                    Assert.Greater(Vector3.Distance(spot.at, a[0].at), 39f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HayBales_OnTheVergeOfFarmRoads_RollOnAheadOfTheCar()
        {
            Assert.AreEqual(HayBales.MinKick, HayBales.KickFor(0f));
            Assert.AreEqual(HayBales.MaxKick, HayBales.KickFor(100f));
            Assert.Greater(HayBales.KickFor(20f), 20f, "a bale that the car drives straight through");
            Assert.Greater(HayBales.RollDistance(HayBales.MinKick), 8f);
            Assert.Less(HayBales.RollDistance(HayBales.MaxKick), 160f, "a bale that rolls across half the map");
            Assert.Greater(HayBales.StrikeBonus, HayBales.StrawBonus);
            Assert.Greater(HayBales.StrawBonus, HayBales.KickBonus);
            Assert.Greater(HayBales.MinKick, HayBales.StrikeSpeed, "a bale knocked at any speed should be able to bowl");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = HayBales.Place(world, 4242, world.SpawnPosition, null);
                var b = HayBales.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no farm verge for a hay bale");
                Assert.LessOrEqual(a.Count, HayBales.Count);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a hay bale moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(a[i].along, b[i].along), 0.001f);
                    Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(a[i].at)), "a hay bale standing in the road");
                    Assert.AreEqual(District.Farm, world.DistrictAt(a[i].at));
                    Assert.IsFalse(World.IsBlocked(a[i].at, HayBales.Radius));
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), HayBales.MinApart);
                }
                foreach (var spot in HayBales.Place(world, 4242, world.SpawnPosition, new[] { a[0].at }))
                    Assert.Greater(Vector3.Distance(spot.at, a[0].at), 35f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void PianoDrop_OverAStraightDowntownStreet_NeverOnThePlayer()
        {
            // The rope only goes for a car that will be well clear of the spot when the piano lands.
            Assert.Greater(PianoDrop.ClearBy(PianoDrop.TriggerSpeed), PianoDrop.CrushRadius + 2.5f);
            Assert.Greater(PianoDrop.FlatBonus, PianoDrop.DentBonus);
            Assert.Less(PianoDrop.FallTime, 1.2f, "a piano that takes so long to fall that the police have gone by");
            Assert.Greater(PianoDrop.Height, 4f);
            Assert.Less(PianoDrop.LaneOut + 2.3f, 8f, "the piano hangs over the pavement, where no car goes");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = PianoDrop.Place(world, 4242, world.SpawnPosition, null);
                var b = PianoDrop.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no downtown street for the piano crane");
                Assert.LessOrEqual(a.Count, PianoDrop.Sites);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "the piano crane moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(a[i].side, b[i].side), 0.001f);
                    Assert.AreEqual(0f, Vector3.Dot(a[i].along, a[i].side), 1e-4f);
                    var t = World.TileOf(a[i].at);
                    Assert.AreEqual(Tile.Road, world.TileAt(t));
                    Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a piano over a junction");
                    Assert.AreEqual(District.Downtown, world.DistrictAt(a[i].at));
                    Assert.IsFalse(World.IsBlocked(a[i].at + a[i].side * PianoDrop.CraneOut, 2f), "the crane lorry is parked in a wall");
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), PianoDrop.MinApart);
                }
                foreach (var spot in PianoDrop.Place(world, 4242, world.SpawnPosition, new[] { a[0].at }))
                    Assert.Greater(Vector3.Distance(spot.at, a[0].at), 44f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void BalloonArch_OverAStraightStreet_ACurtainToDriveThrough()
        {
            Assert.AreEqual(BalloonArch.Top, BalloonArch.ArchHeight(0f), 1e-4f);
            Assert.AreEqual(0f, BalloonArch.ArchHeight(BalloonArch.HalfSpan), 1e-3f);
            // The strings hang inside the arch: even the outermost column is under it.
            float outer = (BalloonArch.Columns - 1) * 0.5f * BalloonArch.ColumnGap;
            Assert.Less(outer, 7.6f, "balloons hanging over the pavement");
            Assert.Greater(BalloonArch.ArchHeight(outer), 1f + (BalloonArch.PerColumn - 1) * 1.1f + 0.5f);
            Assert.Less(BalloonArch.CurtainSize * BalloonArch.PopBonus + BalloonArch.SweepBonus, 400, "an arch that pays like a bank job");
            Assert.Greater(BalloonArch.Regrow, 30f);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = BalloonArch.Place(world, 4242, world.SpawnPosition, null);
                var b = BalloonArch.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no street for a balloon arch");
                Assert.LessOrEqual(a.Count, BalloonArch.Arches);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a balloon arch moved between two builds of the same map");
                    var t = World.TileOf(a[i].at);
                    Assert.AreEqual(Tile.Road, world.TileAt(t));
                    Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a balloon arch over a junction");
                    var across = Vector3.Cross(Vector3.up, a[i].along);
                    Assert.AreEqual(world.DistrictAt(a[i].at + across * 20f), world.DistrictAt(a[i].at - across * 20f));
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), BalloonArch.MinApart);
                }
                foreach (var spot in BalloonArch.Place(world, 4242, world.SpawnPosition, new[] { a[0].at }))
                    Assert.Greater(Vector3.Distance(spot.at, a[0].at), 39f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Scarecrows_InTheFarmFields_ALittleWayInFromTheRoad()
        {
            Assert.Greater(Scarecrows.InField, 10f, "a scarecrow on the verge, where the hay bales are");
            Assert.Greater(Scarecrows.CoverEvery, Scarecrows.CoverFor * 5f, "crows that hide the car most of the time");
            Assert.Greater(Scarecrows.StandsUpAfter, 60f);
            Assert.LessOrEqual(Scarecrows.ScareBonus, 50);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = Scarecrows.Place(world, 4242, world.SpawnPosition, null);
                var b = Scarecrows.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no farm field for a scarecrow");
                Assert.LessOrEqual(a.Count, Scarecrows.Count);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a scarecrow moved between two builds of the same map");
                    Assert.AreEqual(District.Farm, world.DistrictAt(a[i].at));
                    Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(a[i].at)), "a scarecrow in the road");
                    // It faces the road it stands beside.
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(a[i].at + a[i].toRoad * Scarecrows.InField)));
                    Assert.IsFalse(World.IsBlocked(a[i].at, 1.5f));
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), Scarecrows.MinApart);
                }
                foreach (var spot in Scarecrows.Place(world, 4242, world.SpawnPosition, new[] { a[0].at }))
                    Assert.Greater(Vector3.Distance(spot.at, a[0].at), 29f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Geysers_BlowOnTheRunClock_AndNeverThrowTheCarTooFar()
        {
            // Quiet until its first blow, then a couple of seconds in every half minute.
            Assert.IsFalse(Geysers.IsBlowing(3f, 12f));
            Assert.AreEqual(9f, Geysers.UntilBlow(3f, 12f), 1e-4f);
            Assert.IsTrue(Geysers.IsBlowing(12.1f, 12f));
            Assert.AreEqual(0f, Geysers.UntilBlow(13f, 12f));
            Assert.IsFalse(Geysers.IsBlowing(12f + Geysers.Blows + 0.1f, 12f));
            Assert.IsTrue(Geysers.IsBlowing(12f + Geysers.Period * 3f + 1f, 12f));
            Assert.AreEqual(Geysers.Period - 10f, Geysers.UntilBlow(22f, 12f), 1e-3f);
            Assert.Greater(Geysers.Period, Geysers.Blows + Geysers.Warning);
            for (float speed = 0f; speed <= 50f; speed += 2.5f)
            {
                var air = Geysers.AirFor(speed);
                Assert.GreaterOrEqual(air.height, 6f, "big air");
                Assert.LessOrEqual(speed * air.time, Geysers.MaxFlight + 0.5f, "a geyser that throws the car off the road it is on");
            }

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = Geysers.Place(world, 4242, world.SpawnPosition, null);
                var b = Geysers.Place(world, 4242, world.SpawnPosition, null);
                Assert.LessOrEqual(a.Count, Geysers.Count);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a geyser moved between two builds of the same map");
                    Assert.AreEqual(a[i].offset, b[i].offset, 1e-5f, "a geyser blows at a different time on the same map");
                    Assert.GreaterOrEqual(a[i].offset, 8f);
                    Assert.Less(a[i].offset, Geysers.Period);
                    var t = World.TileOf(a[i].at);
                    Assert.AreEqual(Tile.Road, world.TileAt(t));
                    Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a geyser in a junction");
                    var across = Vector3.Cross(Vector3.up, a[i].along);
                    Assert.AreEqual(District.Desert, world.DistrictAt(a[i].at + across * 20f));
                    // Straight road for the whole of the longest flight, both ways.
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(a[i].at + a[i].along * Geysers.MaxFlight)));
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(a[i].at - a[i].along * Geysers.MaxFlight)));
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), Geysers.MinApart);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ParkingMeters_ARowAlongADowntownKerb_CoinsLandOnTheRoad()
        {
            int coins = 0;
            for (int k = 0; k < ParkingMeters.PerRow; k++)
                if (ParkingMeters.HasCoin(k))
                    coins++;
            Assert.AreEqual(ParkingMeters.PerRow / 2, coins, "every second meter pays out");
            Assert.LessOrEqual(ParkingMeters.Rows * coins * Coins.Value, 300, "parking meters that pay better than the cash van");
            Assert.Less((ParkingMeters.PerRow - 1) * ParkingMeters.Gap, World.TileSize, "a row longer than the tile it stands by");
            Assert.Greater(ParkingMeters.Out, 8f, "meters standing in the road");
            Assert.Less(ParkingMeters.Out - ParkingMeters.CoinIn, 7.2f, "the cash lands on the pavement, not on the road");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = ParkingMeters.Place(world, 4242, world.SpawnPosition, null);
                var b = ParkingMeters.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no downtown kerb for the parking meters");
                Assert.LessOrEqual(a.Count, ParkingMeters.Rows);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a row of meters moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(a[i].side, b[i].side), 0.001f);
                    Assert.AreEqual(District.Downtown, world.DistrictAt(a[i].at + a[i].side * 20f));
                    for (int k = 0; k < ParkingMeters.PerRow; k++)
                    {
                        var meter = ParkingMeters.MeterAt(a[i].at, a[i].along, a[i].side, k);
                        Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(meter)), "a meter in the road");
                        Assert.IsFalse(World.IsBlocked(meter, 0.7f), "a meter in a wall");
                        // Clear of the traffic-light pole on the corner of the junction the row is next to (8.7 m out from
                        // the middle of the junction, both ways).
                        var tile = World.TileOf(a[i].at);
                        var junction = World.TileCenter(new Vector2Int(Mathf.RoundToInt(tile.x / (float)World.Block) * World.Block, Mathf.RoundToInt(tile.y / (float)World.Block) * World.Block));
                        Assert.Greater(Mathf.Abs(Vector3.Dot(meter - junction, a[i].along)), 10.5f, "a meter growing out of a traffic-light pole");
                        Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(meter - a[i].side * ParkingMeters.CoinIn)), "its cash does not land on the road");
                    }
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), ParkingMeters.MinApart);
                }
                foreach (var spot in ParkingMeters.Place(world, 4242, world.SpawnPosition, new[] { a[0].at }))
                    Assert.Greater(Vector3.Distance(spot.at, a[0].at), 29f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void RailRider_AlongTheLine_PaysMoreTheLongerTheRide()
        {
            Assert.AreEqual(0, RailRider.MilestonesFor(99f));
            Assert.AreEqual(50, RailRider.MilestonesFor(100f));
            Assert.AreEqual(150, RailRider.MilestonesFor(250f));
            Assert.AreEqual(350, RailRider.MilestonesFor(600f));
            // Each stretch pays more per metre than the one before: staying on beats hopping off and on again.
            float last = 0f, lastRate = 0f;
            foreach (var m in RailRider.Milestones)
            {
                float rate = m.bonus / (m.metres - last);
                Assert.Greater(rate, lastRate);
                last = m.metres;
                lastRate = rate;
            }
            Assert.Less(RailRider.Trickle / RailRider.PayEvery, 15f, "a trickle, not a tap");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                if (world.HasRail)
                {
                    // Somewhere on the line that is dry land.
                    var p = new Vector3(World.MapSize * 0.5f, 0f, world.RailZ);
                    for (float x = 40f; x < World.MapSize - 40f && world.IsWater(p); x += 16f)
                        p.x = x;
                    Assert.IsFalse(world.IsWater(p), "the whole railway is over water");
                    Assert.IsTrue(RailRider.OnTheRails(world, p, new Vector3(20f, 0f, 0f)));
                    Assert.IsTrue(RailRider.OnTheRails(world, p + Vector3.forward * 1.2f, new Vector3(-20f, 0f, 3f)), "a little off the middle, a little off straight");
                    Assert.IsFalse(RailRider.OnTheRails(world, p, new Vector3(0f, 0f, 20f)), "crossing the line is not riding it");
                    Assert.IsFalse(RailRider.OnTheRails(world, p, new Vector3(RailRider.MinSpeed - 1f, 0f, 0f)), "crawling along it");
                    Assert.IsFalse(RailRider.OnTheRails(world, p + Vector3.forward * 3f, new Vector3(20f, 0f, 0f)), "beside the track");
                }
                Assert.IsFalse(RailRider.OnTheRails(null, Vector3.zero, new Vector3(20f, 0f, 0f)));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void CementSpill_AnUnbrokenStripBehindTheMixer_ThatBogsCarsDown()
        {
            // The slabs overlap into one strip, a few car lengths long, starting just behind the lorry.
            Assert.Less(CementSpill.SlabGap, Hazards.Radius * 2f, "gaps between the slabs of cement");
            var from = new Vector3(100f, 0f, 200f);
            for (int i = 0; i < CementSpill.Slabs; i++)
            {
                var slab = CementSpill.SlabAt(from, Vector3.back, i);
                Assert.AreEqual(100f, slab.x, 1e-4f);
                Assert.Less(slab.z, from.z - 1f, "cement under the lorry itself");
                if (i > 0)
                    Assert.AreEqual(CementSpill.SlabGap, CementSpill.SlabAt(from, Vector3.back, i - 1).z - slab.z, 1e-4f);
            }
            Assert.Greater(CementSpill.Lies, 10f);
            Assert.Less(CementSpill.StuckBonus, GameManager.MixerBonus + 1);
            Assert.AreNotEqual(HazardType.Mud, HazardType.Cement, "cement is its own thing: mud patches must not claim it");
        }

        [Test]
        public void ScrapMagnet_OverAnIndustrialStreet_TakesPoliceCarsButNotTheHeavyOnes()
        {
            Assert.IsTrue(ScrapMagnet.Lifts(PursuitUnit.Police));
            Assert.IsTrue(ScrapMagnet.Lifts(PursuitUnit.Swat));
            Assert.IsTrue(ScrapMagnet.Lifts(PursuitUnit.Humvee));
            Assert.IsFalse(ScrapMagnet.Lifts(PursuitUnit.Tank), "a tank on a scrapyard magnet");
            Assert.IsFalse(ScrapMagnet.Lifts(PursuitUnit.Juggernaut), "the boss carried off by a crane");
            Assert.IsFalse(ScrapMagnet.Lifts(PursuitUnit.Helicopter));
            Assert.IsFalse(ScrapMagnet.Lifts(PursuitUnit.Boat));
            // The magnet hangs over the road, the heap is on the pavement, the mast behind the heap.
            Assert.Less(ScrapMagnet.LaneOut + ScrapMagnet.GrabRadius, 8f);
            Assert.Greater(ScrapMagnet.HeapOut, 8f + 1.5f);
            Assert.Greater(ScrapMagnet.MastOut, ScrapMagnet.HeapOut + 2f);
            Assert.Greater(ScrapMagnet.Breather, 3f, "a magnet that hoovers up a whole convoy");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = ScrapMagnet.Place(world, 4242, world.SpawnPosition, null);
                var b = ScrapMagnet.Place(world, 4242, world.SpawnPosition, null);
                Assert.LessOrEqual(a.Count, ScrapMagnet.Sites);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "the scrapyard crane moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(a[i].side, b[i].side), 0.001f);
                    var t = World.TileOf(a[i].at);
                    Assert.AreEqual(Tile.Road, world.TileAt(t));
                    Assert.AreEqual(0, t.x % World.Block, "not a north-south street (the wrecking balls have the others)");
                    Assert.AreNotEqual(0, t.y % World.Block, "a magnet over a junction");
                    Assert.AreEqual(District.Industrial, world.DistrictAt(a[i].at + a[i].side * 20f));
                    Assert.IsFalse(World.IsBlocked(a[i].at + a[i].side * ScrapMagnet.MastOut, 1.2f), "the mast is in a wall");
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), ScrapMagnet.MinApart);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void PinballBumpers_FlingACarStraightBackOffThem()
        {
            // Head on: straight back, a little faster.
            var back = PinballBumpers.Fling(new Vector3(0f, 0f, -20f), Vector3.forward);
            Assert.AreEqual(0f, back.x, 1e-3f);
            Assert.AreEqual(20f * PinballBumpers.Boost, back.z, 1e-2f);
            // Slow or fast, it leaves between the two limits, and always away from the bumper.
            foreach (var v in new[] { new Vector3(0f, 0f, -2f), new Vector3(15f, 0f, -3f), new Vector3(-40f, 0f, -40f), new Vector3(0f, 0f, 0f), new Vector3(25f, 0f, 0.5f) })
            {
                var f = PinballBumpers.Fling(v, Vector3.forward);
                Assert.GreaterOrEqual(f.magnitude, PinballBumpers.MinFling - 0.01f);
                Assert.LessOrEqual(f.magnitude, PinballBumpers.MaxFling + 0.01f);
                Assert.Greater(f.z, 0f, "flung into the bumper");
                Assert.AreEqual(0f, f.y);
            }
            // Three in a row down the aisle, inside the pad, the rubber far enough apart for a car - but not far enough
            // apart to get between two without being flung by one.
            var lot = new Vector3(100f, 0f, 200f);
            Assert.Less(Mathf.Abs(PinballBumpers.BumperAt(lot, 0).x - lot.x) + PinballBumpers.Radius, 10.5f);
            Assert.AreEqual(lot.z, PinballBumpers.BumperAt(lot, 1).z);
            Assert.Greater(PinballBumpers.Gap - 2f * PinballBumpers.Radius, 2.4f);
            Assert.Less(PinballBumpers.Gap - 2f * PinballBumpers.Reach, 2f);
            Assert.Less(PinballBumpers.Reach, 3f, "bumpers that reach the parking bays (they start 3 m from the aisle's middle)");
            Assert.Greater(PinballBumpers.MultiballBonus, PinballBumpers.BounceBonus * 3);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                if (PinballBumpers.Place(world, 4242, world.SpawnPosition, null, out var a))
                {
                    Assert.IsTrue(PinballBumpers.Place(world, 4242, world.SpawnPosition, null, out var b));
                    Assert.Less(Vector3.Distance(a, b), 0.001f, "the pinball car park moved between two builds of the same map");
                    Assert.IsTrue(world.InParkingLot(a));
                    for (int i = 0; i < PinballBumpers.Bumpers; i++)
                        Assert.IsTrue(world.InParkingLot(PinballBumpers.BumperAt(a, i)), "a bumper off the car park");
                    // A car park that is taken is left alone.
                    Assert.IsFalse(PinballBumpers.Place(world, 4242, world.SpawnPosition, new[] { a }, out var c) && Vector3.Distance(c, a) < 1f);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void DonutRings_OnQuietCrossroads_EachDonutInARowWorthMore()
        {
            Assert.AreEqual(75, DonutRings.PrizeFor(1, false));
            Assert.AreEqual(100, DonutRings.PrizeFor(2, false));
            Assert.AreEqual(150, DonutRings.PrizeFor(3, false));
            Assert.AreEqual(DonutRings.ColdDonut, DonutRings.PrizeFor(4, false), "a ring that pays for ever");
            Assert.AreEqual(DonutRings.ColdDonut, DonutRings.PrizeFor(1, true), "a ring that has just paid out pays in full again");
            Assert.Less(DonutRings.Inside, 8f, "a ring wider than the crossroads it is painted on");
            Assert.Greater(DonutRings.Inside, DonutRings.Radius);
            Assert.Greater(DonutRings.ColdFor, 20f);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = DonutRings.Place(world, 4242, world.SpawnPosition, null);
                var b = DonutRings.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "no quiet crossroads for a donut ring");
                Assert.LessOrEqual(a.Count, DonutRings.Rings);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i], b[i]), 0.001f, "a donut ring moved between two builds of the same map");
                    var t = World.TileOf(a[i]);
                    Assert.AreEqual(0, t.x % World.Block, "not a crossroads");
                    Assert.AreEqual(0, t.y % World.Block, "not a crossroads");
                    foreach (var d in new[] { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down })
                        Assert.AreEqual(Tile.Road, world.TileAt(t + d), "a ring where a road ends");
                    foreach (var corner in new[] { new Vector3(20f, 0f, 20f), new Vector3(-20f, 0f, 20f), new Vector3(20f, 0f, -20f), new Vector3(-20f, 0f, -20f) })
                        Assert.AreNotEqual(District.Downtown, world.DistrictAt(a[i] + corner), "a donut ring under the downtown traffic lights");
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i], a[j]), DonutRings.MinApart);
                }
                foreach (var spot in DonutRings.Place(world, 4242, world.SpawnPosition, new[] { a[0] }))
                    Assert.Greater(Vector3.Distance(spot, a[0]), 33f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Slalom_EveryMarkOnTheOtherSideFromTheLast_InOrder()
        {
            // Start at either end, on either side; then the next one along, on the other side.
            Assert.IsTrue(Slalom.NextIs(0, 0, 0f, 0, 0, 1f));
            Assert.IsTrue(Slalom.NextIs(0, 0, 0f, 0, Slalom.Marks - 1, -1f));
            Assert.IsFalse(Slalom.NextIs(0, 0, 0f, 0, 2, 1f), "a run that starts in the middle");
            Assert.IsTrue(Slalom.NextIs(1, 0, 1f, 1, 1, -1f));
            Assert.IsFalse(Slalom.NextIs(1, 0, 1f, 1, 1, 1f), "two in a row on the same side");
            Assert.IsFalse(Slalom.NextIs(1, 0, 1f, 1, 2, -1f), "one skipped");
            Assert.IsTrue(Slalom.NextIs(2, 3, -1f, -1, 2, 1f), "down the line from the far end");
            // The marks are in a line, the middle one at the middle, and the whole road course fits a block's straight.
            var at = new Vector3(100f, 0f, 200f);
            Assert.Less(Vector3.Distance(at, Slalom.MarkAt(at, Vector3.right, Slalom.RoadGap, Slalom.Marks / 2)), 1e-4f);
            Assert.AreEqual(Slalom.RoadGap, Slalom.MarkAt(at, Vector3.right, Slalom.RoadGap, 1).x - Slalom.MarkAt(at, Vector3.right, Slalom.RoadGap, 0).x, 1e-4f);
            Assert.Less((Slalom.Marks - 1) * 0.5f * Slalom.RoadGap, World.TileSize * 1.5f - 2f);
            Assert.Less((Slalom.Marks - 1) * 0.5f * Slalom.WaterGap, World.TileSize * 2.5f);
            Assert.Greater(Slalom.Bonus, Slalom.FastBonus);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = Slalom.Place(world, 4242, world.SpawnPosition, null);
                var b = Slalom.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0, "nowhere for a slalom");
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a slalom moved between two builds of the same map");
                    Assert.AreEqual(a[i].water, b[i].water);
                    float gap = a[i].water ? Slalom.WaterGap : Slalom.RoadGap;
                    for (int k = 0; k < Slalom.Marks; k++)
                    {
                        var mark = Slalom.MarkAt(a[i].at, a[i].along, gap, k);
                        Assert.AreEqual(a[i].water ? Tile.Water : Tile.Road, world.TileAt(World.TileOf(mark)), a[i].water ? "a buoy on dry land" : "a cone off the road");
                        if (!a[i].water)
                        {
                            var t = World.TileOf(mark);
                            Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a cone in a junction");
                        }
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SharkFins_OneBeyondEachWaterRamp_WithinReachOfAGoodJump()
        {
            var ramps = new[] { new Vector3(100f, 0f, 300f), new Vector3(420f, 0f, 700f), new Vector3(60f, 0f, 900f) };
            var a = SharkFins.Place(ramps, 4242);
            var b = SharkFins.Place(ramps, 4242);
            Assert.AreEqual(ramps.Length, a.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.Less(Vector3.Distance(a[i], b[i]), 0.001f, "a shark moved between two builds of the same map");
                Assert.AreEqual(ramps[i].x, a[i].x, 1e-4f, "a shark off the line of its ramp");
                Assert.AreEqual(SharkFins.Beyond, Mathf.Abs(a[i].z - ramps[i].z), 1e-4f);
            }
            Assert.AreEqual(0, SharkFins.Place(null, 4242).Count);
            // A boat off the ramp at a fair speed flies clean over where the shark swims; the longest jump goes well past it;
            // and the water was checked that far when the ramp was placed.
            float fair = 16f, flight = fair * Mathf.Min(1f + fair * 0.012f, WaterRamps.MaxFlight / fair);
            Assert.Greater(flight, SharkFins.Beyond + SharkFins.Circle, "nobody can jump the shark");
            Assert.Less(WaterRamps.MinSpeed * Mathf.Min(1f + WaterRamps.MinSpeed * 0.012f, WaterRamps.MaxFlight / WaterRamps.MinSpeed), SharkFins.Beyond - SharkFins.Circle, "every jump clears the shark: no sport in it");
            Assert.Less(SharkFins.Beyond + SharkFins.Circle + 4f, WaterRamps.ClearWater);
            Assert.Greater(SharkFins.JumpBonus, WaterRamps.JumpBonus);
        }

        [Test]
        public void FactorySmoke_ABankAcrossTheStreet_NowAndThen_AndNotForLong()
        {
            Assert.IsFalse(FactorySmoke.IsOn(3f, 10f));
            Assert.AreEqual(7f, FactorySmoke.UntilOn(3f, 10f), 1e-4f);
            Assert.IsTrue(FactorySmoke.IsOn(10.5f, 10f));
            Assert.AreEqual(0f, FactorySmoke.UntilOn(12f, 10f));
            Assert.IsFalse(FactorySmoke.IsOn(10f + FactorySmoke.On + 0.5f, 10f));
            Assert.IsTrue(FactorySmoke.IsOn(10f + FactorySmoke.Period * 2f + 1f, 10f));
            // Clear air for longer than smoke, and the cover runs out well before the smoke does.
            Assert.Greater(FactorySmoke.Period - FactorySmoke.On, FactorySmoke.On);
            Assert.Less(FactorySmoke.MaxCover, FactorySmoke.On * 0.5f, "a smoke bank that is a hideout");
            // It breaks the line of sight; it must never by itself keep the police blind long enough to be LOST (a star off).
            Assert.Less(FactorySmoke.MaxCover + FactorySmoke.BlindTail + GameManager.SeenGrace, GameManager.EvadeTime - 1f, "every smoke bank is a free escape");
            Assert.Less(Scarecrows.CoverFor + GameManager.SeenGrace, GameManager.EvadeTime - 1f, "every scarecrow is a free escape");
            Assert.IsTrue(FactorySmoke.InBank(0f, 0f));
            Assert.IsTrue(FactorySmoke.InBank(FactorySmoke.HalfLong - 0.5f, -7f), "the kerb lane is outside the smoke");
            Assert.IsFalse(FactorySmoke.InBank(FactorySmoke.HalfLong + 0.5f, 0f));
            Assert.Less(FactorySmoke.HalfLong, World.TileSize * 0.5f + 0.01f, "smoke over the junction next door");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = FactorySmoke.Place(world, 4242, world.SpawnPosition, null);
                var b = FactorySmoke.Place(world, 4242, world.SpawnPosition, null);
                Assert.LessOrEqual(a.Count, FactorySmoke.Sites);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a chimney moved between two builds of the same map");
                    Assert.AreEqual(a[i].offset, b[i].offset, 1e-5f, "a chimney smokes at a different time on the same map");
                    Assert.Less(a[i].offset, FactorySmoke.Period);
                    var t = World.TileOf(a[i].at);
                    Assert.AreEqual(Tile.Road, world.TileAt(t));
                    Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a smoke bank over a junction");
                    Assert.AreEqual(District.Industrial, world.DistrictAt(a[i].at + a[i].side * 20f));
                    Assert.IsFalse(World.IsBlocked(a[i].at + a[i].side * FactorySmoke.ChimneyOut, 2f), "the chimney is in a wall");
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), FactorySmoke.MinApart);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TinCans_OffTheWeddingCar_TripPoliceAtSpeedOnly()
        {
            Assert.Greater(TinCans.Lies, 10f);
            Assert.Less(TinCans.Lies, 60f, "cans that litter the road for the whole run");
            Assert.Greater(TinCans.TripSpeed, 3f, "a police car creeping over a can is thrown about");
            Assert.Less(TinCans.Reach, 3.6f, "a can that trips cars in the next lane");
            Assert.LessOrEqual(TinCans.TripBonus, GameManager.WeddingBonus);
            Assert.Greater(TrafficCar.WeddingImpact, 2f, "a nudge in traffic sets the cans loose");
        }

        [Test]
        public void GiantFans_AWindTunnelAlongADesertRoad()
        {
            Assert.IsTrue(GiantFans.InWind(0f, 0f));
            Assert.IsTrue(GiantFans.InWind(GiantFans.After - 1f, 7f));
            Assert.IsFalse(GiantFans.InWind(GiantFans.After + 1f, 0f));
            Assert.IsFalse(GiantFans.InWind(-GiantFans.Before - 1f, 0f));
            Assert.IsFalse(GiantFans.InWind(0f, GiantFans.HalfWide + 0.5f), "wind out on the verge");
            Assert.Greater(GiantFans.Before + GiantFans.After, GiantFans.MinRide + 10f, "a tunnel too short to ride");
            Assert.Greater(GiantFans.FanOut - GiantFans.FanRadius, 8f, "a fan standing in the road");
            // The tunnel is at the middle of a block: the cross street begins 24 m along from the middle fan.
            Assert.Less(GiantFans.FanGap + GiantFans.SockPast, World.TileSize * 1.5f - 0.5f, "the windsock stands in the cross street");
            Assert.Greater(GiantFans.Push, GiantFans.PolicePush - 0.01f, "the police get more out of it than the player");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = GiantFans.Place(world, 4242, world.SpawnPosition, null);
                var b = GiantFans.Place(world, 4242, world.SpawnPosition, null);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "the wind tunnel moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(a[i].wind, b[i].wind), 0.001f, "the wind changed between two builds of the same map");
                    Assert.AreEqual(0f, Vector3.Dot(a[i].wind, a[i].side), 1e-4f);
                    Assert.AreEqual(District.Desert, world.DistrictAt(a[i].at + a[i].side * 20f));
                    // Road under the whole of the wind.
                    foreach (float along in new[] { -GiantFans.Before, 0f, GiantFans.After })
                        Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(a[i].at + a[i].wind * along)), "wind blowing over open desert");
                    for (int k = 0; k < GiantFans.Fans; k++)
                        Assert.IsFalse(World.IsBlocked(a[i].at + a[i].wind * ((k - 1) * GiantFans.FanGap) + a[i].side * GiantFans.FanOut, GiantFans.FanRadius - 0.5f), "a fan in a rock");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void MarchingBand_ThreeByThree_UpAndDownAShortPath_InACornerOfAPark()
        {
            Assert.AreEqual(0f, MarchingBand.Along(0f), 1e-4f);
            for (float t = 0f; t < 60f; t += 0.7f)
                Assert.LessOrEqual(Mathf.Abs(MarchingBand.Along(t)), MarchingBand.March + 1e-3f, "the band marches off its path");
            // Nine different places, the middle player in the middle.
            var sum = Vector3.zero;
            for (int i = 0; i < MarchingBand.Players; i++)
            {
                sum += MarchingBand.SlotOf(i, Vector3.forward);
                for (int j = 0; j < i; j++)
                    Assert.Greater(Vector3.Distance(MarchingBand.SlotOf(i, Vector3.forward), MarchingBand.SlotOf(j, Vector3.forward)), MarchingBand.Spacing - 0.01f);
            }
            Assert.Less(sum.magnitude, 1e-3f);
            Assert.Less(MarchingBand.SlotOf(4, Vector3.forward).magnitude, 1e-3f);
            Assert.Greater(MarchingBand.TubaBonus, MarchingBand.ScatterBonus);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                if (MarchingBand.Place(world, 4242, null, out var at, out var dir, out var park))
                {
                    Assert.IsTrue(MarchingBand.Place(world, 4242, null, out var at2, out var dir2, out _));
                    Assert.Less(Vector3.Distance(at, at2), 0.001f, "the band moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(dir, dir2), 0.001f);
                    Assert.AreEqual(District.Park, world.DistrictAt(at));
                    // The whole path is inside its park, and nothing that was there first is within reach of it.
                    foreach (float s in new[] { -MarchingBand.March - MarchingBand.Spacing, MarchingBand.March + MarchingBand.Spacing })
                    {
                        Assert.Less(Mathf.Abs((at + dir * s).x - park.x), World.Lot * 0.5f - 1f);
                        Assert.Less(Mathf.Abs((at + dir * s).z - park.z), World.Lot * 0.5f - 1f);
                    }
                    if (MarchingBand.Place(world, 4242, new[] { at }, out var moved, out _, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), MarchingBand.KeepClear);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void BurgerBar_BesideASuburbanStreet_TheBoxIsInTheKerbLane()
        {
            Assert.IsTrue(BurgerBar.InBay(0f, BurgerBar.BayOut));
            Assert.IsFalse(BurgerBar.InBay(0f, -BurgerBar.BayOut), "served from the far side of the road");
            Assert.IsFalse(BurgerBar.InBay(0f, 1.8f), "served from the middle lane");
            Assert.IsFalse(BurgerBar.InBay(BurgerBar.BayHalfLong + 0.5f, BurgerBar.BayOut));
            Assert.Less(BurgerBar.BayOut + BurgerBar.BayHalfWide, 8f, "the box is on the pavement");
            Assert.Greater(BurgerBar.KerbOut, 8f, "the server stands in the road");
            Assert.Less(BurgerBar.MaxSpeed, 20f, "a burger at full speed costs nothing to collect");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                Assert.IsTrue(BurgerBar.Place(world, 4242, world.SpawnPosition, null, out var at, out var along, out var side), "no suburban street for the burger bar");
                Assert.IsTrue(BurgerBar.Place(world, 4242, world.SpawnPosition, null, out var at2, out _, out var side2));
                Assert.Less(Vector3.Distance(at, at2), 0.001f, "the burger bar moved between two builds of the same map");
                Assert.Less(Vector3.Distance(side, side2), 0.001f);
                Assert.AreEqual(0f, Vector3.Dot(along, side), 1e-4f);
                var t = World.TileOf(at);
                Assert.AreEqual(Tile.Road, world.TileAt(t));
                Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a burger bar on a junction");
                Assert.AreEqual(District.Suburb, world.DistrictAt(at + side * 20f));
                Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(at + side * BurgerBar.BayOut)), "the box is off the road");
                Assert.IsFalse(World.IsBlocked(at + side * BurgerBar.DinerOut, 4f), "the diner is inside a house");
                Assert.IsFalse(BurgerBar.Place(world, 4242, world.SpawnPosition, new[] { at }, out var moved, out _, out _) && Vector3.Distance(moved, at) < 35f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Lighthouse_OnTheShore_ItsBeamIsLongAndNarrow()
        {
            var from = new Vector3(100f, 0f, 100f);
            Assert.IsTrue(Lighthouse.InBeam(from, 0f, from + Vector3.forward * 50f));
            Assert.IsTrue(Lighthouse.InBeam(from, 90f, from + Vector3.right * 80f));
            Assert.IsFalse(Lighthouse.InBeam(from, 0f, from + Vector3.back * 50f), "caught behind the lamp");
            Assert.IsFalse(Lighthouse.InBeam(from, 0f, from + Quaternion.Euler(0f, 20f, 0f) * Vector3.forward * 50f), "a beam as wide as a floodlight");
            Assert.IsFalse(Lighthouse.InBeam(from, 0f, from + Vector3.forward * 5f), "caught at the foot of the tower");
            Assert.IsFalse(Lighthouse.InBeam(from, 0f, from + Vector3.forward * (Lighthouse.Range + 5f)));
            // A full turn takes long enough to cross the beam's path between sweeps, short enough to matter.
            Assert.Greater(360f / Lighthouse.TurnRate, 6f);
            Assert.Less(360f / Lighthouse.TurnRate, 20f);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                if (Lighthouse.Place(world, 4242, null, out var at))
                {
                    Assert.IsTrue(Lighthouse.Place(world, 4242, null, out var at2));
                    // Something already there (a lock-up on the coast road is 1 m from the spot): another column, or none.
                    Assert.IsFalse(Lighthouse.Place(world, 4242, new[] { at + Vector3.back * 12.5f }, out var moved) && Vector3.Distance(moved, at) < 1f, "a lighthouse built on top of a lock-up");
                    Assert.Less(Vector3.Distance(at, at2), 0.001f, "the lighthouse moved between two builds of the same map");
                    Assert.IsFalse(world.IsWater(at), "a lighthouse in the sea");
                    Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(at)), "a lighthouse in the road");
                    Assert.IsTrue(world.IsWater(at + Vector3.back * 40f), "a lighthouse with no sea in front of it");
                    Assert.IsFalse(World.IsBlocked(at, 3f));
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void RubberDuck_OutInTheBay_ScootsOffFasterThanTheBoatThatBumpedIt()
        {
            Assert.AreEqual(RubberDuck.MinScoot, RubberDuck.ScootFor(0f));
            Assert.AreEqual(RubberDuck.MaxScoot, RubberDuck.ScootFor(100f));
            Assert.Greater(RubberDuck.ScootFor(15f), 15f, "a duck the boat drives straight through");
            // It stops by itself, within a couple of hundred metres at the very most.
            Assert.Less(RubberDuck.MaxScoot * RubberDuck.MaxScoot / (2f * RubberDuck.Slows), 200f);
            Assert.Greater(RubberDuck.PaysEvery, 5f, "a duck that pays on every nudge");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                if (RubberDuck.Place(world, 4242, out var home))
                {
                    Assert.IsTrue(RubberDuck.Place(world, 4242, out var home2));
                    Assert.Less(Vector3.Distance(home, home2), 0.001f, "the duck moved between two builds of the same map");
                    Assert.IsTrue(world.IsBoatWater(home, 20f), "a duck on the beach");
                    Assert.Less(home.z, World.BlockCenter(0, World.SeaRows).z, "a duck up the river, not out in the bay");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void EarthquakeCracks_OpenOnTheRunClock_FromKerbToKerb()
        {
            Assert.IsFalse(EarthquakeCracks.IsOpenAt(5f, 30f));
            Assert.AreEqual(25f, EarthquakeCracks.UntilOpen(5f, 30f), 1e-4f);
            Assert.IsTrue(EarthquakeCracks.IsOpenAt(31f, 30f));
            Assert.AreEqual(0f, EarthquakeCracks.UntilOpen(40f, 30f));
            Assert.IsFalse(EarthquakeCracks.IsOpenAt(30f + EarthquakeCracks.Open + 1f, 30f));
            Assert.IsTrue(EarthquakeCracks.IsOpenAt(30f + EarthquakeCracks.Period * 2f + 3f, 30f));
            Assert.Greater(EarthquakeCracks.Period - EarthquakeCracks.Open, EarthquakeCracks.Open * 2f, "roads that are split more often than not");
            // The gap is the road, and only the road: the pavement either side is the way round.
            Assert.IsTrue(EarthquakeCracks.InGap(0f, 7.5f));
            Assert.IsFalse(EarthquakeCracks.InGap(0f, 9f), "a crack right across the pavement: no way round");
            Assert.IsFalse(EarthquakeCracks.InGap(EarthquakeCracks.HalfGap + 0.5f, 0f));
            Assert.Greater(EarthquakeCracks.PoliceStuck, EarthquakeCracks.PlayerStuck * 3f);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = EarthquakeCracks.Place(world, 4242, world.SpawnPosition, null);
                var b = EarthquakeCracks.Place(world, 4242, world.SpawnPosition, null);
                Assert.Greater(a.Count, 0);
                Assert.LessOrEqual(a.Count, EarthquakeCracks.Sites);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a crack moved between two builds of the same map");
                    Assert.AreEqual(a[i].offset, b[i].offset, 1e-5f, "a quake at a different time on the same map");
                    var t = World.TileOf(a[i].at);
                    Assert.AreEqual(Tile.Road, world.TileAt(t));
                    Assert.AreNotEqual(t.x % World.Block == 0, t.y % World.Block == 0, "a crack through a junction");
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), EarthquakeCracks.MinApart);
                }
                foreach (var spot in EarthquakeCracks.Place(world, 4242, world.SpawnPosition, new[] { a[0].at }))
                    Assert.Greater(Vector3.Distance(spot.at, a[0].at), 39f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Mirages_OutInTheDesert_BackFromTheRoad()
        {
            // Only a car that has left the road (and its pavement, which ends 12 m from the middle at the most) sets it off.
            Assert.Greater(Mirages.Back - Mirages.Vanishes, 13f, "a mirage that vanishes for a car just driving by on the road");
            Assert.Greater(Mirages.ComesBack, 30f);
            Assert.LessOrEqual(Mirages.FooledBonus, 50);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = Mirages.Place(world, 4242, world.SpawnPosition, null);
                var b = Mirages.Place(world, 4242, world.SpawnPosition, null);
                Assert.LessOrEqual(a.Count, Mirages.Count);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i], b[i]), 0.001f, "a mirage moved between two builds of the same map");
                    Assert.AreEqual(District.Desert, world.DistrictAt(a[i]));
                    Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(a[i])), "a mirage in the road");
                    Assert.IsFalse(World.IsBlocked(a[i], 6f), "a mirage in a rock");
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i], a[j]), Mirages.MinApart);
                }
                if (a.Count > 0)
                    foreach (var spot in Mirages.Place(world, 4242, world.SpawnPosition, new[] { a[0] }))
                        Assert.Greater(Vector3.Distance(spot, a[0]), 31f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void GhostTrain_DownOneStreet_OnceEveryPeriod()
        {
            // Due once when the clock passes its first time, and once each Period after that - never twice for one moment.
            Assert.IsFalse(GhostTrain.DueBetween(10f, 20f, 40f));
            Assert.IsTrue(GhostTrain.DueBetween(39.9f, 40.1f, 40f));
            Assert.IsFalse(GhostTrain.DueBetween(40.1f, 40.2f, 40f));
            Assert.IsFalse(GhostTrain.DueBetween(60f, 100f, 40f));
            Assert.IsTrue(GhostTrain.DueBetween(119.9f, 120.1f, 40f));
            Assert.IsTrue(GhostTrain.DueBetween(40f + GhostTrain.Period * 3f - 0.01f, 40f + GhostTrain.Period * 3f + 0.01f, 40f));
            // In the train: from its nose back to the end of the last coach, as wide as a coach.
            Assert.IsTrue(GhostTrain.Inside(1f, 0f));
            Assert.IsTrue(GhostTrain.Inside(GhostTrain.Coaches * GhostTrain.CoachLength - 1f, 2f));
            Assert.IsFalse(GhostTrain.Inside(-3f, 0f), "caught by a train that has not arrived");
            Assert.IsFalse(GhostTrain.Inside(GhostTrain.Coaches * GhostTrain.CoachLength + 3f, 0f));
            Assert.IsFalse(GhostTrain.Inside(5f, 3.6f), "caught in the next lane");
            // The whole map in less than a Period: one train at a time.
            Assert.Less((World.MapSize + 2f * GhostTrain.RunOff + GhostTrain.Coaches * GhostTrain.CoachLength) / GhostTrain.Speed, GhostTrain.Period);

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                GhostTrain.Place(world, 4242, out var from, out var dir, out float offset);
                GhostTrain.Place(world, 4242, out var from2, out var dir2, out float offset2);
                Assert.Less(Vector3.Distance(from, from2), 0.001f, "the ghost train haunts a different street on the same map");
                Assert.Less(Vector3.Distance(dir, dir2), 0.001f);
                Assert.AreEqual(offset, offset2, 1e-5f);
                Assert.Less(offset, GhostTrain.Period);
                // Its street is one of the lines the roads run on, not the edge of the map - and most of it is road
                // (not a line out at sea or down the middle of the river).
                var t = World.TileOf(from + dir * (World.MapSize * 0.5f));
                int line = dir.x > 0.5f ? t.y : t.x;
                Assert.AreEqual(0, line % World.Block, "the ghost train runs through the middle of the blocks");
                Assert.Greater(line, 0);
                Assert.Less(line, World.MapTiles - 1);
                int road = 0;
                for (int k = 0; k < World.MapTiles; k++)
                    if (world.TileAt(dir.x > 0.5f ? new Vector2Int(k, line) : new Vector2Int(line, k)) == Tile.Road)
                        road++;
                Assert.Greater(road * 2, World.MapTiles, "the ghost train haunts open water");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Barnstormer_ALongBarnInAFarmField_OpenAtBothEnds()
        {
            Assert.IsTrue(Barnstormer.Inside(0f, 0f));
            Assert.IsTrue(Barnstormer.Inside(Barnstormer.HalfLong - 0.5f, 3f));
            Assert.IsFalse(Barnstormer.Inside(Barnstormer.HalfLong + 0.5f, 0f));
            Assert.IsFalse(Barnstormer.Inside(0f, Barnstormer.HalfDoor + 0.3f), "inside the wall");
            Assert.Greater(Barnstormer.HalfDoor, 2.6f, "doors a car cannot get through");
            Assert.Less(Barnstormer.HalfDoor, Barnstormer.HalfWide - 0.5f, "doors wider than the barn");
            Assert.Greater(Barnstormer.Back - Barnstormer.HalfWide, 12f, "a barn on the verge of the road");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                var a = Barnstormer.Place(world, 4242, world.SpawnPosition, null);
                var b = Barnstormer.Place(world, 4242, world.SpawnPosition, null);
                Assert.LessOrEqual(a.Count, Barnstormer.Barns);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.Less(Vector3.Distance(a[i].at, b[i].at), 0.001f, "a barn moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(a[i].along, b[i].along), 0.001f);
                    // Farm field under the whole of it and under the way in and out at each end; no wall in the way.
                    foreach (float s in new[] { -Barnstormer.HalfLong - 8f, 0f, Barnstormer.HalfLong + 8f })
                    {
                        var p = a[i].at + a[i].along * s;
                        Assert.AreEqual(District.Farm, world.DistrictAt(p));
                        Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(p)), "a barn across the road");
                        Assert.IsFalse(World.IsBlocked(p, Barnstormer.HalfWide), "a barn you cannot get into or out of");
                    }
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector3.Distance(a[i].at, a[j].at), Barnstormer.MinApart);
                }
                if (a.Count > 0)
                    foreach (var spot in Barnstormer.Place(world, 4242, world.SpawnPosition, new[] { a[0].at }))
                        Assert.Greater(Vector3.Distance(spot.at, a[0].at), 37f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void BuriedTreasure_ABottleOnAJetty_AndAnXFarOffInTheCountry()
        {
            // The chest's cash lies in a ring round the spot, clear of where the digger stands.
            var spot0 = new Vector3(100f, 0f, 200f);
            for (int k = 0; k < BuriedTreasure.Stacks; k++)
            {
                Assert.AreEqual(BuriedTreasure.CashRing, Vector3.Distance(spot0, BuriedTreasure.StackAt(spot0, k, Vector3.forward)), 1e-3f);
                for (int j = 0; j < k; j++)
                    Assert.Greater(Vector3.Distance(BuriedTreasure.StackAt(spot0, k, Vector3.forward), BuriedTreasure.StackAt(spot0, j, Vector3.forward)), 2f);
            }
            Assert.Greater(BuriedTreasure.CashRing, BuriedTreasure.DigRadius);
            // The chest comes up in the gap in the ring: not on top of any of its own cash, nor on whoever dug.
            // Whichever side the digger is on, it is beyond the X from them, clear of every stack.
            foreach (var digger in new[] { spot0, spot0 + Vector3.forward * 2f, spot0 + Vector3.left * 2.5f, spot0 + new Vector3(1.5f, 0f, -1.5f) })
            {
                var away = BuriedTreasure.AwayFrom(spot0, digger);
                Assert.AreEqual(1f, away.magnitude, 1e-3f);
                var chest = BuriedTreasure.ChestAt(spot0, away);
                for (int k = 0; k < BuriedTreasure.Stacks; k++)
                {
                    Assert.Greater(Vector3.Distance(chest, BuriedTreasure.StackAt(spot0, k, away)), 2f, "a cash stack inside the chest");
                    Assert.AreEqual(BuriedTreasure.CashRing, Vector3.Distance(spot0, BuriedTreasure.StackAt(spot0, k, away)), 1e-3f);
                }
                Assert.GreaterOrEqual(Vector3.Distance(chest, digger), BuriedTreasure.ChestOut - 0.01f, "the chest came up on the digger's side");
            }
            // A long car (5.6 m) parked dead on the X, pointing at the chest, stops short of it (the chest is 1.3 m deep).
            Assert.Greater(BuriedTreasure.ChestOut - 0.65f, 2.8f + 0.2f);
            Assert.LessOrEqual(BuriedTreasure.Stacks * Coins.Value, 250, "a chest worth more than the cash van");

            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                if (BuriedTreasure.Place(world, 4242, world.SpawnPosition, null, out var bottle, out var spot))
                {
                    Assert.IsTrue(BuriedTreasure.Place(world, 4242, world.SpawnPosition, null, out var bottle2, out var spot2));
                    Assert.Less(Vector3.Distance(bottle, bottle2), 0.001f, "the bottle moved between two builds of the same map");
                    Assert.Less(Vector3.Distance(spot, spot2), 0.001f, "the X moved between two builds of the same map");
                    Assert.IsTrue(world.OnDock(bottle), "the bottle is not on a jetty: nobody can reach it");
                    Assert.GreaterOrEqual(Vector3.Distance(bottle, spot), BuriedTreasure.MinApart);
                    Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(spot)), "treasure buried in the road");
                    Assert.IsTrue(world.DistrictAt(spot) is District.Desert or District.Farm);
                    Assert.IsFalse(World.IsBlocked(spot, BuriedTreasure.CashRing), "treasure buried under a rock");
                    Assert.IsFalse(BuriedTreasure.Place(world, 4242, world.SpawnPosition, new[] { spot }, out _, out var moved) && Vector3.Distance(moved, spot) < 29f);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void RedLightRunner_OnlyRealRedsAtSpeedCount_FiveInARowPaysBig()
        {
            Assert.IsTrue(RedLightRunner.Counts(true, true, RedLightRunner.MinSpeed));
            Assert.IsFalse(RedLightRunner.Counts(true, false, 30f), "paid for driving through a green");
            Assert.IsFalse(RedLightRunner.Counts(false, true, 30f), "paid at a junction with no lights");
            Assert.IsFalse(RedLightRunner.Counts(true, true, RedLightRunner.MinSpeed - 1f), "paid for creeping over the line");
            // The light is red for one way exactly when it is green or amber for the other: never red both ways, never neither.
            for (float t = 0f; t < 40f; t += 0.25f)
                Assert.AreNotEqual(StreetProps.RedAt(t, true), StreetProps.RedAt(t, false), "at " + t);
            Assert.IsFalse(StreetProps.RedAt(0.1f, true), "red at the start of its own green");
            Assert.AreEqual(RedLightRunner.RedBonus, RedLightRunner.PrizeFor(1));
            Assert.AreEqual(RedLightRunner.RedBonus, RedLightRunner.PrizeFor(RedLightRunner.StreakLength - 1));
            Assert.AreEqual(RedLightRunner.RedBonus + RedLightRunner.StreakBonus, RedLightRunner.PrizeFor(RedLightRunner.StreakLength));
            Assert.IsTrue(RedLightRunner.IsJunction(new Vector2Int(World.Block * 3, World.Block * 5)));
            Assert.IsFalse(RedLightRunner.IsJunction(new Vector2Int(World.Block * 3 + 1, World.Block * 5)));
            Assert.Greater(RedLightRunner.MinSpeed, RedLightRunner.StopSpeed);
            // Round and round one corner pays once per turn of the lights; the next junction along pays at once.
            Assert.IsFalse(RedLightRunner.CountsAgain(true, 3f), "a junction paid twice in three seconds");
            Assert.IsFalse(RedLightRunner.CountsAgain(true, StreetProps.LightCycle - 0.5f));
            Assert.IsTrue(RedLightRunner.CountsAgain(true, StreetProps.LightCycle));
            Assert.IsTrue(RedLightRunner.CountsAgain(false, 0.5f));
            // Long enough to get from one set of lights to the next (a block is 64 m) at a fair speed, with some to spare.
            Assert.Greater(RedLightRunner.StreakLasts * 15f, World.TileSize * World.Block * 3f);
        }

        [Test]
        public void GiantDice_OppositeFacesMakeSeven_DoublesPay_DoubleSixPaysMost()
        {
            for (int n = 1; n <= 6; n++)
            {
                Assert.Less(Vector3.Distance(GiantDice.FaceUp(n) * GiantDice.FaceNormal(n), Vector3.up), 1e-3f, "face " + n + " is not on top");
                Assert.Less(Vector3.Distance(GiantDice.FaceNormal(n), -GiantDice.FaceNormal(7 - n)), 1e-3f, "opposite faces do not add up to seven");
                var pips = GiantDice.Pips(n);
                Assert.AreEqual(n, pips.Count);
                Assert.AreEqual(n, new System.Collections.Generic.HashSet<Vector2Int>(pips).Count, "two pips in one place on face " + n);
            }
            Assert.AreEqual(9, GiantDice.PrizeFor(4, 5));
            Assert.AreEqual(GiantDice.SevenBonus, GiantDice.PrizeFor(3, 4));
            Assert.AreEqual(GiantDice.DoubleBonus, GiantDice.PrizeFor(1, 1));
            Assert.AreEqual(GiantDice.DoubleSixBonus, GiantDice.PrizeFor(6, 6));
            for (int a = 1; a <= 6; a++)
                for (int b = 1; b <= 6; b++)
                {
                    Assert.AreEqual(GiantDice.PrizeFor(a, b), GiantDice.PrizeFor(b, a));
                    Assert.LessOrEqual(GiantDice.PrizeFor(a, b), GiantDice.DoubleSixBonus);
                    if (a != b)
                        Assert.Less(GiantDice.PrizeFor(a, b), GiantDice.DoubleBonus, "a plain throw pays as much as a double");
                    StringAssert.DoesNotContain("  ", GiantDice.Call(a, b).Replace("!  ", "! "));
                }
            StringAssert.Contains("FOURS", GiantDice.Call(4, 4));
            Assert.AreEqual("ROLLED 9", GiantDice.Call(4, 5));
            Assert.AreEqual(GiantDice.MinScoot, GiantDice.ScootFor(0f));
            // In a shared park the dice keep to their corner: where they begin is inside it, and nothing kept KeepClear
            // away from them can be reached (with room for a thing a few metres across).
            Assert.IsTrue(GiantDice.InCorner(Vector3.zero, Vector3.right * (GiantDice.Apart * 0.5f + GiantDice.Side * 0.5f)));
            Assert.IsFalse(GiantDice.InCorner(Vector3.zero, new Vector3(0f, 0f, GiantDice.Roam + 0.1f)));
            Assert.Less(GiantDice.Roam * Mathf.Sqrt(2f) + 4.5f, GiantDice.KeepClear);
            Assert.AreEqual(GiantDice.MaxScoot, GiantDice.ScootFor(60f));
            // A die sent off as fast as it can go stops inside a park (a lot is 7 tiles across), and well inside the rest.
            Assert.Less(GiantDice.MaxScoot * GiantDice.MaxScoot / (2f * GiantDice.Slows), World.TileSize * (World.Block - 1) * 0.5f);
            Assert.Less(GiantDice.MaxScoot / GiantDice.Slows + GiantDice.SettleTime, GiantDice.Rest);
            // Seeded: the same park every time, the two dice on open grass.
            int placed = 0;
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!GiantDice.Place(world, seed, null, out var at, out var side))
                        continue;
                    placed++;
                    Assert.IsTrue(GiantDice.Place(world, seed, null, out var again, out var side2));
                    Assert.AreEqual(at, again);
                    Assert.AreEqual(side, side2);
                    foreach (float s in new[] { -0.5f, 0.5f })
                    {
                        var p = at + side * (s * GiantDice.Apart);
                        Assert.AreEqual(District.Park, world.DistrictAt(p));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(p)));
                        Assert.IsFalse(World.IsBlocked(p, GiantDice.Side * 0.5f), "a die inside something solid");
                    }
                    // Kept clear of something already standing right there.
                    if (GiantDice.Place(world, seed, new[] { at }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), GiantDice.KeepClear - 0.01f);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
            Assert.GreaterOrEqual(placed, 1, "no map has the dice");
        }

        [Test]
        public void BirdsOnAWire_ARowOverAFarmRoad_PolesOnTheVerges()
        {
            // The row is centred over the road and every bird is over the tarmac, between the poles.
            var sum = Vector3.zero;
            for (int i = 0; i < BirdsOnAWire.Birds; i++)
            {
                var p = BirdsOnAWire.PerchOf(Vector3.zero, Vector3.forward, i);
                sum += p;
                Assert.AreEqual(BirdsOnAWire.WireHeight, p.y, 1e-4f);
                Assert.Less(Mathf.Abs(p.z), World.TileSize * 0.5f, "a bird sitting past the edge of the road");
                Assert.AreEqual(0f, p.x, 1e-4f);
            }
            Assert.Less(new Vector2(sum.x, sum.z).magnitude, 1e-3f);
            Assert.Greater(BirdsOnAWire.PoleOut, World.TileSize * 0.5f + 1f, "a pole standing in the road");
            Assert.Greater(BirdsOnAWire.WireHeight, 5f, "a lorry would take the wire down");
            Assert.IsTrue(BirdsOnAWire.InEarshot(Vector3.zero, new Vector3(BirdsOnAWire.HonkRange - 1f, 3f, 0f)));
            Assert.IsFalse(BirdsOnAWire.InEarshot(Vector3.zero, new Vector3(BirdsOnAWire.HonkRange + 1f, 0f, 0f)));
            Assert.Greater(BirdsOnAWire.NoticeRange, BirdsOnAWire.HonkRange, "told to honk after driving out of earshot");
            Assert.Greater(BirdsOnAWire.ComesBack, BirdsOnAWire.FlyTime);
            Assert.Less(BirdsOnAWire.SplatFor, 4f);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    var wires = BirdsOnAWire.Place(world, seed, world.SpawnPosition, null);
                    var again = BirdsOnAWire.Place(world, seed, world.SpawnPosition, null);
                    Assert.AreEqual(wires.Count, again.Count);
                    Assert.LessOrEqual(wires.Count, BirdsOnAWire.Wires);
                    for (int i = 0; i < wires.Count; i++)
                    {
                        var (at, across) = wires[i];
                        Assert.AreEqual(at, again[i].at);
                        Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(at)));
                        foreach (float s in new[] { -1f, 1f })
                        {
                            var pole = at + across * (s * BirdsOnAWire.PoleOut);
                            Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(pole)), "a pole in the road");
                            Assert.AreEqual(District.Farm, world.DistrictAt(pole));
                            Assert.IsFalse(World.IsBlocked(pole, 1f), "a pole inside something solid");
                        }
                        Assert.Greater(Vector3.Distance(at, world.SpawnPosition), 100f);
                        for (int j = 0; j < i; j++)
                            Assert.GreaterOrEqual(Vector3.Distance(at, wires[j].at), BirdsOnAWire.MinApart);
                    }
                    if (wires.Count > 0)
                        foreach (var (at, _) in BirdsOnAWire.Place(world, seed, world.SpawnPosition, new[] { wires[0].at }))
                            Assert.GreaterOrEqual(Vector3.Distance(at, wires[0].at), 30f);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void RunawayBalloons_UpAlongAndDown_ToOpenGroundWithinReach()
        {
            Assert.AreEqual(RunawayBalloons.HoldHeight, RunawayBalloons.HeightAt(0f), 1e-3f);
            Assert.AreEqual(RunawayBalloons.CatchHeight, RunawayBalloons.HeightAt(RunawayBalloons.Flight), 1e-3f);
            Assert.AreEqual(RunawayBalloons.Cruise, RunawayBalloons.HeightAt(RunawayBalloons.Flight * 0.5f), 1e-3f);
            for (float t = 0f; t < RunawayBalloons.Flight; t += 0.1f)
            {
                float h = RunawayBalloons.HeightAt(t), next = RunawayBalloons.HeightAt(t + 0.1f);
                Assert.LessOrEqual(h, RunawayBalloons.Cruise + 1e-3f);
                Assert.GreaterOrEqual(h, RunawayBalloons.CatchHeight - 1e-3f);
                if (t > RunawayBalloons.Flight - RunawayBalloons.DownTime)
                    Assert.LessOrEqual(next, h + 1e-3f, "it goes up again on the way down");
            }
            Assert.Greater(RunawayBalloons.Flight, RunawayBalloons.UpTime + RunawayBalloons.DownTime);
            Assert.IsTrue(RunawayBalloons.Tears(5f, RunawayBalloons.TearSpeed));
            Assert.IsFalse(RunawayBalloons.Tears(5f, RunawayBalloons.TearSpeed - 1f), "pulled loose by a car going slowly");
            Assert.IsFalse(RunawayBalloons.Tears(RunawayBalloons.PassRadius + 1f, 40f));
            Assert.Greater(RunawayBalloons.KerbClear, 1.5f);
            // The near lanes pass close enough; the seller is on the pavement, not in the road.
            Assert.Greater(RunawayBalloons.KerbOut, World.TileSize * 0.5f + 1f);
            Assert.Greater(RunawayBalloons.PassRadius, RunawayBalloons.KerbOut - 1.8f, "the lane by the white line is too far away to count");
            // It drifts slower than any car drives: it can be beaten to where it comes down.
            Assert.Less(RunawayBalloons.Drift / RunawayBalloons.Flight, 12f);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!RunawayBalloons.Place(world, seed, world.SpawnPosition, null, out var at, out var side))
                        continue;
                    Assert.IsTrue(RunawayBalloons.Place(world, seed, world.SpawnPosition, null, out var again, out _));
                    Assert.AreEqual(at, again);
                    Assert.AreEqual(District.Suburb, world.DistrictAt(at));
                    Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(at)), "the seller is standing in the road");
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(at - side * RunawayBalloons.KerbOut)));
                    Assert.IsFalse(World.IsBlocked(at, 1f));
                    if (RunawayBalloons.Place(world, seed, world.SpawnPosition, new[] { at }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), 30f);
                    // Wherever the car was going, the bunch comes down in reach, and on open ground whenever there is any.
                    var along = Vector3.Cross(Vector3.up, side);
                    foreach (var way in new[] { along, -along })
                        for (int pick = 0; pick < 5; pick++)
                        {
                            var land = RunawayBalloons.LandingFor(world, at, way, pick);
                            Assert.LessOrEqual(Vector3.Distance(land, at), RunawayBalloons.Drift + 0.01f);
                            Assert.GreaterOrEqual(Vector3.Distance(land, at), 20f);
                            Assert.IsFalse(world.IsWater(land), "the balloons come down in the water");
                            Assert.AreEqual(land, RunawayBalloons.LandingFor(world, at, way, pick));
                        }
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void Whale_WarnsRisesBlowsAndSinks_OnTheRunClock_InOpenSea()
        {
            Assert.AreEqual(Whale.Phase.Warning, Whale.PhaseAt(0f));
            Assert.AreEqual(Whale.Phase.Rising, Whale.PhaseAt(Whale.Warning + 0.01f));
            Assert.AreEqual(Whale.Phase.Up, Whale.PhaseAt(Whale.Warning + Whale.Rise + 0.01f));
            Assert.AreEqual(Whale.Phase.Sinking, Whale.PhaseAt(Whale.Warning + Whale.Rise + Whale.Up + 0.01f));
            Assert.AreEqual(Whale.Phase.Deep, Whale.PhaseAt(Whale.Warning + Whale.Rise + Whale.Up + Whale.Sink + 0.01f));
            Assert.IsFalse(Whale.BackIsUp(Whale.Phase.Warning), "tossed by a whale that is still under the water");
            Assert.IsTrue(Whale.BackIsUp(Whale.Phase.Rising));
            Assert.IsTrue(Whale.BackIsUp(Whale.Phase.Up));
            Assert.IsFalse(Whale.BackIsUp(Whale.Phase.Sinking));
            // Never deeper than deep, right up while it is up, and always coming up through the warning and the rise.
            float whole = Whale.Warning + Whale.Rise + Whale.Up + Whale.Sink;
            for (float t = 0f; t < whole; t += 0.05f)
            {
                float d = Whale.DepthAt(t);
                Assert.GreaterOrEqual(d, -1e-3f);
                Assert.LessOrEqual(d, Whale.Deep + 1e-3f);
                if (t < Whale.Warning + Whale.Rise - 0.05f)
                    Assert.LessOrEqual(Whale.DepthAt(t + 0.05f), d + 1e-3f, "it goes down again on the way up");
                if (Whale.PhaseAt(t) == Whale.Phase.Up)
                    Assert.AreEqual(0f, d, 1e-4f);
            }
            Assert.Less(whole, Whale.Period, "it is due up again before it has gone down");
            Assert.Greater(Whale.Warning, 2f, "no time to get there");
            // Once every Period on the run clock, from its offset on.
            Assert.IsFalse(Whale.DueBetween(0f, 9.9f, 10f));
            Assert.IsTrue(Whale.DueBetween(9.9f, 10.1f, 10f));
            Assert.IsFalse(Whale.DueBetween(10.1f, 10.2f, 10f));
            Assert.IsTrue(Whale.DueBetween(10f + Whale.Period - 0.1f, 10f + Whale.Period + 0.1f, 10f));
            // Over its back: along it, not out beside it or past its ends.
            Assert.IsTrue(Whale.OverBack(Vector3.zero, Vector3.forward, new Vector3(1f, 0f, 5f)));
            Assert.IsFalse(Whale.OverBack(Vector3.zero, Vector3.forward, new Vector3(Whale.Reach * 0.6f, 0f, 0f)));
            Assert.IsFalse(Whale.OverBack(Vector3.zero, Vector3.forward, new Vector3(0f, 0f, Whale.Reach + 0.5f)));
            Assert.IsTrue(Whale.OverBack(Vector3.zero, Vector3.right, new Vector3(5f, 0f, 1f)));
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                if (Whale.Place(world, 4242, null, out var home))
                {
                    Assert.IsTrue(Whale.Place(world, 4242, null, out var again));
                    Assert.AreEqual(home, again);
                    Assert.IsTrue(world.IsBoatWater(home, 30f), "the whale lives on the beach");
                    if (Whale.Place(world, 4242, new[] { home }, out var moved))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, home), Whale.FromOthers);
                    var seen = new System.Collections.Generic.HashSet<Vector3>();
                    for (int n = 0; n < 12; n++)
                    {
                        var spot = Whale.SpotFor(world, home, 4242, n);
                        Assert.AreEqual(spot, Whale.SpotFor(world, home, 4242, n), "not the same place for the same map and the same time");
                        Assert.LessOrEqual(Vector3.Distance(spot, home), Whale.Wander + 0.01f);
                        Assert.IsTrue(world.IsBoatWater(spot), "it comes up on dry land");
                        seen.Add(spot);
                    }
                    Assert.Greater(seen.Count, 3, "it always comes up in the same place");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void KiteFlyer_TheStringIsCaughtBetweenTheChildAndTheKite_AndPaysByTheSecond()
        {
            Assert.IsTrue(KiteFlyer.Catches(4f, 0.5f, KiteFlyer.SnagSpeed));
            Assert.IsFalse(KiteFlyer.Catches(4f, 0.5f, KiteFlyer.SnagSpeed - 1f), "caught by a car creeping through");
            Assert.IsFalse(KiteFlyer.Catches(1f, 0f, 30f), "caught by running the child down");
            Assert.IsFalse(KiteFlyer.Catches(KiteFlyer.StringOut, 0f, 30f), "caught where the string is far overhead");
            Assert.IsFalse(KiteFlyer.Catches(4f, KiteFlyer.SnagWide + 0.2f, 30f));
            Assert.IsFalse(KiteFlyer.Catches(-4f, 0f, 30f), "caught from behind the child");
            Assert.Less(KiteFlyer.SnagTo, KiteFlyer.StringOut);
            // Where it can be caught, the string is low enough for a car to be seen to touch it; further out it is overhead.
            for (float a = KiteFlyer.SnagFrom; a <= KiteFlyer.SnagTo; a += 0.25f)
                Assert.LessOrEqual(KiteFlyer.StringHeightAt(a), 2.1f, "caught a string well over the car's roof, " + a + " m out");
            Assert.AreEqual(KiteFlyer.LowHeight, KiteFlyer.StringHeightAt(KiteFlyer.LowAt), 1e-3f);
            Assert.AreEqual(KiteFlyer.KiteHeight, KiteFlyer.StringHeightAt(KiteFlyer.StringOut), 1e-3f);
            Assert.Greater(KiteFlyer.StringHeightAt(KiteFlyer.StringOut - 2f), 8f);
            // Higher the faster, between low and high.
            Assert.AreEqual(KiteFlyer.LowFly, KiteFlyer.HeightFor(KiteFlyer.MinFly), 1e-3f);
            Assert.AreEqual(KiteFlyer.HighFly, KiteFlyer.HeightFor(60f), 1e-3f);
            for (float v = KiteFlyer.MinFly; v < 40f; v += 1f)
                Assert.GreaterOrEqual(KiteFlyer.HeightFor(v + 1f), KiteFlyer.HeightFor(v));
            // The snag, then so much a whole second, and no more after it has to come down.
            Assert.AreEqual(KiteFlyer.SnagBonus, KiteFlyer.PaidAfter(0.9f));
            Assert.AreEqual(KiteFlyer.SnagBonus + 3 * KiteFlyer.PerSecond, KiteFlyer.PaidAfter(3.5f));
            Assert.AreEqual(KiteFlyer.PaidAfter(KiteFlyer.MaxFly), KiteFlyer.PaidAfter(KiteFlyer.MaxFly + 60f));
            Assert.LessOrEqual(KiteFlyer.PaidAfter(KiteFlyer.MaxFly), 200, "one kite worth more than a double six");
            Assert.Less(KiteFlyer.SnagSpeed, KiteFlyer.MinFly + 0.01f);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!KiteFlyer.Place(world, seed, null, out var at, out var dir))
                        continue;
                    Assert.IsTrue(KiteFlyer.Place(world, seed, null, out var again, out var dir2));
                    Assert.AreEqual(at, again);
                    Assert.AreEqual(dir, dir2);
                    foreach (float s in new[] { 0f, KiteFlyer.StringOut * 0.5f, KiteFlyer.StringOut })
                    {
                        var p = at + dir * s;
                        Assert.AreEqual(District.Park, world.DistrictAt(p));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(p)), "the string runs out over the road");
                        Assert.IsFalse(World.IsBlocked(p, 2f));
                    }
                    if (KiteFlyer.Place(world, seed, new[] { at }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), KiteFlyer.KeepClear * 0.6f - 0.01f);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void LawnSprinklers_SweepToAndFro_ARainbowOfSevenBands_OnOpenSuburbanLawns()
        {
            for (float t = 0f; t < 20f; t += 0.1f)
                Assert.LessOrEqual(Mathf.Abs(LawnSprinklers.Sweep(t)), LawnSprinklers.SweepAngle + 1e-3f);
            Assert.AreEqual(LawnSprinklers.Sweep(1f), LawnSprinklers.Sweep(1f + LawnSprinklers.SweepPeriod), 1e-2f);
            Assert.Greater(LawnSprinklers.Sweep(LawnSprinklers.SweepPeriod * 0.25f), LawnSprinklers.SweepAngle - 0.1f);
            Assert.IsTrue(LawnSprinklers.InSpray(3f, LawnSprinklers.MinSpeed));
            Assert.IsFalse(LawnSprinklers.InSpray(3f, LawnSprinklers.MinSpeed - 1f), "soaked while parked in it");
            Assert.IsFalse(LawnSprinklers.InSpray(LawnSprinklers.SprayRadius + 0.5f, 30f));
            // The rainbow: an arch standing on the ground, the outer band outside the inner all the way over.
            for (int j = 0; j < LawnSprinklers.Segments; j++)
            {
                var outer = LawnSprinklers.RainbowPoint(0, j, out float turn);
                var inner = LawnSprinklers.RainbowPoint(LawnSprinklers.Bands - 1, j, out _);
                Assert.Greater(outer.y, 0f);
                Assert.Greater(outer.magnitude, inner.magnitude + LawnSprinklers.BandWidth * (LawnSprinklers.Bands - 1) - 0.01f);
                Assert.AreEqual(LawnSprinklers.RainbowRadius, outer.magnitude, 1e-3f);
                // Each piece lies along the arch: its long side square to the line out from the middle.
                var lies = Quaternion.Euler(0f, 0f, turn) * Vector3.up;
                Assert.Less(Mathf.Abs(Vector2.Dot(new Vector2(lies.x, lies.y), outer.normalized)), 0.01f, "a piece of the rainbow sticks out like a spoke");
            }
            Assert.Less(LawnSprinklers.RainbowPoint(0, 0, out _).x, 0f);
            Assert.Greater(LawnSprinklers.RainbowPoint(0, LawnSprinklers.Segments - 1, out _).x, 0f);
            Assert.Greater(LawnSprinklers.RainbowRadius - LawnSprinklers.BandWidth * LawnSprinklers.Bands, 2f, "no room to drive under it");
            // The spray stays on its own quarter of the lawn: short of the pavement and of the middle of the block.
            Assert.Less(LawnSprinklers.InLot + LawnSprinklers.SprayRadius, World.Lot * 0.5f - 1f);
            Assert.Greater(LawnSprinklers.InLot - LawnSprinklers.SprayRadius, 3f);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    var spots = LawnSprinklers.Place(world, seed, world.SpawnPosition, null);
                    var again = LawnSprinklers.Place(world, seed, world.SpawnPosition, null);
                    Assert.AreEqual(spots.Count, again.Count);
                    Assert.LessOrEqual(spots.Count, LawnSprinklers.Count);
                    for (int i = 0; i < spots.Count; i++)
                    {
                        Assert.AreEqual(spots[i], again[i]);
                        Assert.AreEqual(District.Suburb, world.DistrictAt(spots[i]));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(spots[i])));
                        Assert.IsFalse(World.IsBlocked(spots[i], LawnSprinklers.SprayRadius), "a house in the spray");
                        for (int j = 0; j < i; j++)
                            Assert.GreaterOrEqual(Vector3.Distance(spots[i], spots[j]), LawnSprinklers.MinApart);
                    }
                    if (spots.Count > 0)
                        foreach (var p in LawnSprinklers.Place(world, seed, world.SpawnPosition, new[] { spots[0] }))
                            Assert.GreaterOrEqual(Vector3.Distance(p, spots[0]), LawnSprinklers.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void GiantGolf_FurtherTheFasterItIsHit_TheHolePaysMost_AndOnlyOnceInFull()
        {
            Assert.AreEqual(GiantGolf.MinCarry, GiantGolf.CarryFor(0f));
            Assert.AreEqual(GiantGolf.MaxCarry, GiantGolf.CarryFor(100f));
            for (float v = 0f; v < 40f; v += 1f)
                Assert.GreaterOrEqual(GiantGolf.CarryFor(v + 1f), GiantGolf.CarryFor(v));
            // The hole can be reached (carry and roll) by a car well inside its normal speed, and overshot by a fast one.
            float tee2hole = GiantGolf.HoleOut * 2f;
            Assert.Less(tee2hole / (GiantGolf.PerSpeed * (1f + GiantGolf.RollOn)), 30f);
            Assert.Greater(GiantGolf.MaxCarry, tee2hole + GiantGolf.GreenRadius);
            // Up and down again: on the ground at both ends, highest in the middle.
            Assert.AreEqual(0f, GiantGolf.HeightAt(0f, 40f), 1e-4f);
            Assert.AreEqual(0f, GiantGolf.HeightAt(1f, 40f), 1e-4f);
            Assert.Greater(GiantGolf.HeightAt(0.5f, 40f), 5f);
            Assert.Greater(GiantGolf.HeightAt(0.5f, 40f), GiantGolf.HeightAt(0.2f, 40f));
            // In the hole, on the green, on the fairway, in the rough.
            Assert.AreEqual(GiantGolf.HoleBonus, GiantGolf.PrizeFor(1f, 0.5f, tee2hole - 1f));
            Assert.AreEqual(GiantGolf.GreenBonus, GiantGolf.PrizeFor(GiantGolf.GreenRadius - 0.5f, 3f, tee2hole));
            Assert.AreEqual(GiantGolf.FairwayBonus, GiantGolf.PrizeFor(20f, 2f, 20f));
            Assert.AreEqual(0, GiantGolf.PrizeFor(20f, GiantGolf.FairwayHalf + 1f, 20f));
            Assert.AreEqual(0, GiantGolf.PrizeFor(tee2hole - 1f, 0f, 1f), "paid for knocking it off the tee");
            Assert.AreEqual("HOLE IN ONE!", GiantGolf.Call(1f, 0f, tee2hole));
            Assert.AreEqual("IN THE ROUGH", GiantGolf.Call(30f, 12f, 20f));
            // The first hole in one pays in full whenever it comes; later ones as the green; nothing twice inside PaysEvery.
            Assert.AreEqual(GiantGolf.HoleBonus, GiantGolf.Pays(GiantGolf.HoleBonus, 0, 1f));
            Assert.AreEqual(GiantGolf.GreenBonus, GiantGolf.Pays(GiantGolf.HoleBonus, 1, GiantGolf.PaysEvery + 1f));
            Assert.AreEqual(0, GiantGolf.Pays(GiantGolf.HoleBonus, 1, 5f), "a second hole in one paid inside the wait");
            Assert.AreEqual(0, GiantGolf.Pays(GiantGolf.GreenBonus, 0, 5f));
            Assert.AreEqual(GiantGolf.FairwayBonus, GiantGolf.Pays(GiantGolf.FairwayBonus, 0, GiantGolf.PaysEvery));
            Assert.AreEqual(0, GiantGolf.Pays(0, 0, 999f));
            // The course fits on its block: the green short of the road.
            Assert.Less(GiantGolf.HoleOut + GiantGolf.GreenRadius, World.Lot * 0.5f + 4.5f);
            // The ball stays on its own block and the roads round it: never among the next block's things.
            Assert.IsTrue(GiantGolf.OnOwnBlock(Vector3.zero, new Vector3(World.Lot * 0.5f + 5f, 0f, 0f)));
            Assert.IsFalse(GiantGolf.OnOwnBlock(Vector3.zero, new Vector3(0f, 0f, World.Lot * 0.5f + World.TileSize + 1f)));
            Assert.Greater(GiantGolf.Reaches, GiantGolf.HoleOut + GiantGolf.GreenRadius + 4f, "a shot through the green cannot run off the back of it");
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!GiantGolf.Place(world, seed, null, out var centre, out var dir))
                        continue;
                    Assert.IsTrue(GiantGolf.Place(world, seed, null, out var again, out var dir2));
                    Assert.AreEqual(centre, again);
                    Assert.AreEqual(dir, dir2);
                    Assert.AreEqual(1f, dir.magnitude, 1e-4f);
                    Assert.AreEqual(District.Desert, world.DistrictAt(centre));
                    Assert.IsFalse(world.IsAirport(centre), "golf on the runway");
                    foreach (float s in new[] { -GiantGolf.HoleOut, 0f, GiantGolf.HoleOut })
                        Assert.IsFalse(World.IsBlocked(centre + dir * s, GiantGolf.GreenRadius), "a rock on the course");
                    if (GiantGolf.Place(world, seed, new[] { centre }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, centre), GiantGolf.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void GiantTrampoline_EachBounceInARowHigherAndWorthMore_UpToFive()
        {
            for (int n = 1; n < GiantTrampoline.MaxChain; n++)
            {
                Assert.Greater(GiantTrampoline.HeightFor(n + 1), GiantTrampoline.HeightFor(n));
                Assert.Greater(GiantTrampoline.TimeFor(n + 1), GiantTrampoline.TimeFor(n));
                Assert.Greater(GiantTrampoline.PrizeFor(n + 1), GiantTrampoline.PrizeFor(n));
            }
            Assert.AreEqual(GiantTrampoline.HeightFor(GiantTrampoline.MaxChain), GiantTrampoline.HeightFor(GiantTrampoline.MaxChain + 3), "a sixth bounce goes higher still");
            Assert.AreEqual(GiantTrampoline.PrizeFor(GiantTrampoline.MaxChain), GiantTrampoline.PrizeFor(99));
            int row = 0;
            for (int n = 1; n <= GiantTrampoline.MaxChain; n++)
                row += GiantTrampoline.PrizeFor(n);
            Assert.LessOrEqual(row, 120, "a full row worth more than catching the balloons");
            // On the mat, not on the rim; and what speed is left carries the car less than the mat is wide, so it can stay on.
            Assert.IsTrue(GiantTrampoline.OnMat(Vector3.zero, new Vector3(3f, 0f, 3f)));
            Assert.IsFalse(GiantTrampoline.OnMat(Vector3.zero, new Vector3(GiantTrampoline.Radius, 0f, 0f)));
            Assert.Less(GiantTrampoline.SoakTo * GiantTrampoline.TimeFor(1), GiantTrampoline.Radius);
            Assert.Less(GiantTrampoline.SoakTo * GiantTrampoline.TimeFor(GiantTrampoline.MaxChain), GiantTrampoline.Radius * 2f);
            Assert.GreaterOrEqual(GiantTrampoline.MinSpeed, 2f);
            // Every row is followed by a rest in proportion: short rows cannot out-earn a full one by much.
            Assert.AreEqual(GiantTrampoline.Rest, GiantTrampoline.RestAfter(GiantTrampoline.MaxChain), 1e-4f);
            Assert.Greater(GiantTrampoline.RestAfter(1), 2f);
            float fullRate = row / GiantTrampoline.Rest;
            for (int n = 1, sum = 0; n < GiantTrampoline.MaxChain; n++)
            {
                sum += GiantTrampoline.PrizeFor(n);
                Assert.LessOrEqual(sum / GiantTrampoline.RestAfter(n), fullRate * 1.6f, "a row of " + n + " again and again pays far better than a full row");
            }
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!GiantTrampoline.Place(world, seed, null, out var at))
                        continue;
                    Assert.IsTrue(GiantTrampoline.Place(world, seed, null, out var again));
                    Assert.AreEqual(at, again);
                    Assert.AreEqual(District.Park, world.DistrictAt(at));
                    Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(at)));
                    Assert.IsFalse(World.IsBlocked(at, GiantTrampoline.Radius), "something solid on the mat");
                    if (GiantTrampoline.Place(world, seed, new[] { at }, out var moved))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), GiantTrampoline.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void DolphinPod_SwimsALoopOnTheRunClock_InOpenSea()
        {
            var c = new Vector3(500f, 0f, 60f);
            Assert.Greater(DolphinPod.LapTime, 10f);
            for (float t = 0f; t < DolphinPod.LapTime; t += 0.5f)
            {
                var p = DolphinPod.PodAt(c, Vector3.right, t) - c;
                Assert.AreEqual(1f, p.x * p.x / (DolphinPod.Long * DolphinPod.Long) + p.z * p.z / (DolphinPod.Wide * DolphinPod.Wide), 1e-3f, "off its loop");
                var step = DolphinPod.PodAt(c, Vector3.right, t + 0.05f) - DolphinPod.PodAt(c, Vector3.right, t);
                var heading = DolphinPod.HeadingAt(Vector3.right, t);
                Assert.AreEqual(1f, heading.magnitude, 1e-3f);
                Assert.Greater(Vector3.Dot(step.normalized, heading), 0.99f, "swimming sideways");
                // Never so fast that a boat cannot keep up, nor so slow that keeping up is not moving.
                Assert.Less(step.magnitude / 0.05f, 16f);
                Assert.Greater(step.magnitude / 0.05f, DolphinPod.MinSpeed);
            }
            Assert.Less(Vector3.Distance(DolphinPod.PodAt(c, Vector3.right, 3f), DolphinPod.PodAt(c, Vector3.right, 3f + DolphinPod.LapTime)), 0.05f);
            Assert.IsTrue(DolphinPod.Alongside(DolphinPod.Near - 1f, DolphinPod.MinSpeed));
            Assert.IsFalse(DolphinPod.Alongside(DolphinPod.Near - 1f, DolphinPod.MinSpeed - 1f), "won over by a boat lying still in their way");
            Assert.IsFalse(DolphinPod.Alongside(DolphinPod.Near + 1f, 20f));
            Assert.AreEqual(0f, DolphinPod.LeapAt(0f), 1e-4f);
            Assert.AreEqual(DolphinPod.LeapHigh, DolphinPod.LeapAt(0.5f), 1e-3f);
            Assert.Less(DolphinPod.LeapAt(1f), 0.01f);
            Assert.Greater(DolphinPod.LeapHigh, 3f, "they would go through the boat, not over it");
            Assert.Greater(DolphinPod.FromOthers, DolphinPod.Long + Whale.Wander + Whale.Length * 0.5f, "their loop reaches where the whale comes up");
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                if (DolphinPod.Place(world, 4242, null, out var centre, out var along))
                {
                    Assert.IsTrue(DolphinPod.Place(world, 4242, null, out var again, out _));
                    Assert.AreEqual(centre, again);
                    for (float t = 0f; t < DolphinPod.LapTime; t += 0.4f)
                        Assert.IsTrue(world.IsBoatWater(DolphinPod.PodAt(centre, along, t), 4f), "the dolphins swim up the beach");
                    if (DolphinPod.Place(world, 4242, new[] { centre }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, centre), DolphinPod.FromOthers);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void MaizeMaze_ASquareOfStalksRoundAScarecrow_InAFarmQuarterAwayFromTheBarn()
        {
            // The stalks fill the square evenly, the middle four give way to the scarecrow, the field fits in its quarter.
            var c = new Vector3(300f, 0f, 400f);
            var sum = Vector3.zero;
            int gaps = 0;
            for (int iz = 0; iz < MaizeMaze.Across; iz++)
                for (int ix = 0; ix < MaizeMaze.Across; ix++)
                {
                    var p = MaizeMaze.StalkAt(c, ix, iz);
                    sum += p - c;
                    Assert.IsTrue(MaizeMaze.Inside(c, p, 0f), "a stalk outside the field");
                    if (MaizeMaze.ScarecrowStandsHere(ix, iz))
                    {
                        gaps++;
                        Assert.Less(Vector3.Distance(p, c), MaizeMaze.Spacing, "a gap that is not where the scarecrow is");
                    }
                    if (ix > 0)
                        Assert.AreEqual(MaizeMaze.Spacing, Vector3.Distance(p, MaizeMaze.StalkAt(c, ix - 1, iz)), 1e-3f);
                }
            Assert.AreEqual(4, gaps);
            Assert.Less(sum.magnitude, 1e-2f);
            Assert.Less(MaizeMaze.InQuarter + MaizeMaze.Half, World.Lot * 0.5f - 1f, "the maize grows over the pavement");
            Assert.Greater(MaizeMaze.InQuarter - MaizeMaze.Half, 1f, "the maize grows into the next quarter");
            Assert.IsTrue(MaizeMaze.Inside(c, c + Vector3.right * (MaizeMaze.Half - 3f), MaizeMaze.DeepIn));
            Assert.IsFalse(MaizeMaze.Inside(c, c + Vector3.right * (MaizeMaze.Half - 1f), MaizeMaze.DeepIn), "hidden while only brushing the edge");
            // A car cannot slip between two stalks without touching either; hiding in it is well short of losing the police outright.
            Assert.Greater(MaizeMaze.Reach * 2f, MaizeMaze.Spacing * 1.4f);
            Assert.Less(MaizeMaze.CoverFor + GameManager.SeenGrace, GameManager.EvadeTime * 0.7f);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!MaizeMaze.Place(world, seed, world.SpawnPosition, null, out var centre))
                        continue;
                    Assert.IsTrue(MaizeMaze.Place(world, seed, world.SpawnPosition, null, out var again));
                    Assert.AreEqual(centre, again);
                    Assert.AreEqual(District.Farm, world.DistrictAt(centre));
                    Assert.IsFalse(World.IsBlocked(centre, MaizeMaze.Half + MaizeMaze.StandsClear - 0.1f), "the barn - or a windmill - is in the maize");
                    foreach (var corner in new[] { new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f), new Vector3(1f, 0f, -1f), new Vector3(-1f, 0f, -1f) })
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(centre + corner * MaizeMaze.Half)), "maize in the road");
                    if (MaizeMaze.Place(world, seed, world.SpawnPosition, new[] { centre }, out var moved))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, centre), MaizeMaze.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void Carousel_EveryRamFaster_UpToFullSpeed_SixHorsesEvenlyRound()
        {
            float spin = Carousel.Idle;
            int rams = 0;
            while (spin < Carousel.Full && rams < 20)
            {
                float next = Carousel.SpinAfterRam(spin, 12f);
                Assert.Greater(next, spin);
                spin = next;
                rams++;
            }
            Assert.AreEqual(Carousel.Full, spin, 1e-3f);
            Assert.GreaterOrEqual(rams, 2, "one knock and the horses are off");
            Assert.LessOrEqual(rams, 6);
            Assert.AreEqual(Carousel.Full, Carousel.SpinAfterRam(Carousel.Full, 40f), "faster than full speed");
            // One ram cannot be undone before the next can land: it winds down slower than a ram a second winds it up.
            Assert.Less(Carousel.WindsDown * Carousel.Rearm, Carousel.PerRam);
            var sum = Vector3.zero;
            for (int i = 0; i < Carousel.Horses; i++)
            {
                var p = Carousel.HorseAt(i);
                sum += p;
                Assert.Less(p.magnitude, Carousel.Radius - 0.5f, "a horse hanging over the edge of the deck");
                Assert.Greater(Vector3.Distance(p, Carousel.HorseAt((i + 1) % Carousel.Horses)), 2f);
            }
            Assert.Less(sum.magnitude, 1e-3f);
            Assert.LessOrEqual(Carousel.RamBonus * Carousel.MaxPaidRams + Carousel.FullBonus, 200);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!Carousel.Place(world, seed, null, out var at))
                        continue;
                    Assert.IsTrue(Carousel.Place(world, seed, null, out var again));
                    Assert.AreEqual(at, again);
                    Assert.AreEqual(District.Park, world.DistrictAt(at));
                    Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(at)));
                    Assert.IsFalse(World.IsBlocked(at, Carousel.Radius + 2f));
                    if (Carousel.Place(world, seed, new[] { at }, out var moved))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), Carousel.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void SeeSaw_TheLowEndInTowardsThePark_TheCarFlungOnToOpenGrass()
        {
            var pivot = new Vector3(200f, 0f, 300f);
            var dir = Vector3.right;
            Assert.Less(Vector3.Distance(SeeSaw.LowEnd(pivot, dir) + SeeSaw.HighEnd(pivot, dir), pivot * 2f), 1e-3f, "the pivot is not in the middle");
            Assert.Greater(Vector3.Dot(SeeSaw.LowEnd(pivot, dir) - pivot, dir), 0f);
            Assert.AreEqual(SeeSaw.Throw, Vector3.Distance(SeeSaw.Landing(pivot, dir), SeeSaw.LowEnd(pivot, dir)), 1e-3f);
            Assert.Greater(Vector3.Dot(SeeSaw.Landing(pivot, dir) - pivot, dir), SeeSaw.HalfPlank, "flung back over the see-saw");
            // Sitting: stopped, on the low end - not rolling over it, not on the high end.
            Assert.IsTrue(SeeSaw.OnLowEnd(pivot, dir, SeeSaw.LowEnd(pivot, dir) + Vector3.forward, 0.5f));
            Assert.IsFalse(SeeSaw.OnLowEnd(pivot, dir, SeeSaw.LowEnd(pivot, dir), SeeSaw.SeatSpeed + 1f), "flung while driving over it");
            Assert.IsFalse(SeeSaw.OnLowEnd(pivot, dir, SeeSaw.HighEnd(pivot, dir), 0f));
            // The police: over the high half only.
            Assert.IsTrue(SeeSaw.OverHighEnd(pivot, dir, SeeSaw.HighEnd(pivot, dir)));
            Assert.IsFalse(SeeSaw.OverHighEnd(pivot, dir, SeeSaw.LowEnd(pivot, dir)), "set off by a police car at the player's own end");
            Assert.IsFalse(SeeSaw.OverHighEnd(pivot, dir, pivot));
            Assert.IsFalse(SeeSaw.OverHighEnd(pivot, dir, SeeSaw.HighEnd(pivot, dir) + Vector3.forward * (SeeSaw.HighWide + 0.5f)));
            // In a park corner (13 m out from the middle each way) the whole thing stays on the grass, landing and all.
            Assert.Less(13f + SeeSaw.HalfPlank, World.Lot * 0.5f - 2f);
            Assert.Less(SeeSaw.HalfPlank - 1f + SeeSaw.Throw - 13f, World.Lot * 0.5f - 4f);
            Assert.Less(SeeSaw.HalfPlank * Mathf.Sin(SeeSaw.Tilt * Mathf.Deg2Rad), SeeSaw.PivotHeight + 0.2f, "the low end goes into the ground");
            Assert.Less(SeeSaw.CopJump, 1f);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!SeeSaw.Place(world, seed, null, out var at, out var way))
                        continue;
                    Assert.IsTrue(SeeSaw.Place(world, seed, null, out var again, out var way2));
                    Assert.AreEqual(at, again);
                    Assert.AreEqual(way, way2);
                    foreach (var p in new[] { at, SeeSaw.LowEnd(at, way), SeeSaw.HighEnd(at, way), SeeSaw.Landing(at, way) })
                    {
                        Assert.AreEqual(District.Park, world.DistrictAt(p));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(p)), "part of it - or the landing - is in the road");
                        Assert.IsFalse(World.IsBlocked(p, 2.5f));
                    }
                    if (SeeSaw.Place(world, seed, new[] { at }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), SeeSaw.KeepClear - 3.01f);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void MusicalCrossing_EightKeysAcrossTheStreet_TheSameTuneEitherWay_AtASteadySixty()
        {
            Assert.AreEqual(MusicalCrossing.Keys, MusicalCrossing.Tune.Length);
            float sum = 0f;
            for (int k = 0; k < MusicalCrossing.Keys; k++)
            {
                sum += MusicalCrossing.KeyAt(k);
                Assert.AreEqual(MusicalCrossing.Tune[k], MusicalCrossing.Tune[MusicalCrossing.Keys - 1 - k], "the tune is different backwards");
                Assert.AreEqual(MusicalCrossing.PitchOf(k), MusicalCrossing.PitchOf(MusicalCrossing.Keys - 1 - k), 1e-5f);
                Assert.GreaterOrEqual(MusicalCrossing.PitchOf(k), 1f);
                Assert.LessOrEqual(MusicalCrossing.PitchOf(k), 2.001f);
                if (k > 0)
                    Assert.AreEqual(MusicalCrossing.Gap, MusicalCrossing.KeyAt(k) - MusicalCrossing.KeyAt(k - 1), 1e-4f);
            }
            Assert.AreEqual(0f, sum, 1e-3f);
            Assert.AreEqual(2f, MusicalCrossing.PitchOf(3), 1e-3f, "the top note is not an octave up");
            Assert.Less(MusicalCrossing.KeyLong, MusicalCrossing.Gap, "the keys run into each other");
            Assert.Less(Mathf.Abs(MusicalCrossing.KeyAt(0)) + MusicalCrossing.KeyLong, World.TileSize, "the keys reach the next junction");
            Assert.Less(MusicalCrossing.HalfRoad, World.TileSize * 0.5f + 0.01f);
            // Going over a key, one way or the other; nothing between two keys; never two at once at any sane step.
            Assert.AreEqual(0, MusicalCrossing.KeyBetween(MusicalCrossing.KeyAt(0) - 0.2f, MusicalCrossing.KeyAt(0) + 0.2f));
            Assert.AreEqual(5, MusicalCrossing.KeyBetween(MusicalCrossing.KeyAt(5) + 0.3f, MusicalCrossing.KeyAt(5) - 0.3f));
            Assert.AreEqual(-1, MusicalCrossing.KeyBetween(MusicalCrossing.KeyAt(2) + 0.5f, MusicalCrossing.KeyAt(2) + 1.5f));
            Assert.AreEqual(-1, MusicalCrossing.KeyBetween(-60f, -50f));
            // A steady sixty is in tune; flat out is a rush; a crawl is a dirge.
            Assert.AreEqual(MusicalCrossing.Verdict.InTune, MusicalCrossing.Judge(10.5f, 11.5f));
            Assert.AreEqual(MusicalCrossing.Verdict.TooFast, MusicalCrossing.Judge(11f, 30f));
            Assert.AreEqual(MusicalCrossing.Verdict.TooSlow, MusicalCrossing.Judge(4f, 11f));
            Assert.Greater(MusicalCrossing.TuneMax - MusicalCrossing.TuneMin, 3f, "nobody could hold a speed that exactly");
            Assert.Less(MusicalCrossing.Gap / MusicalCrossing.TuneMin, MusicalCrossing.MaxBetween, "in tune, yet too long between the notes to count");
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    var spots = MusicalCrossing.Place(world, seed, world.SpawnPosition, null);
                    var again = MusicalCrossing.Place(world, seed, world.SpawnPosition, null);
                    Assert.AreEqual(spots.Count, again.Count);
                    Assert.LessOrEqual(spots.Count, MusicalCrossing.Count);
                    for (int i = 0; i < spots.Count; i++)
                    {
                        var (at, along) = spots[i];
                        Assert.AreEqual(at, again[i].at);
                        for (int k = 0; k < MusicalCrossing.Keys; k++)
                            Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(at + along * MusicalCrossing.KeyAt(k))), "a key off the road");
                        var side = Vector3.Cross(Vector3.up, along);
                        Assert.AreEqual(District.Suburb, world.DistrictAt(at + side * 14f));
                        Assert.Greater(Vector3.Distance(at, world.SpawnPosition), 100f);
                        for (int j = 0; j < i; j++)
                            Assert.GreaterOrEqual(Vector3.Distance(at, spots[j].at), MusicalCrossing.MinApart);
                    }
                    if (spots.Count > 0)
                        foreach (var (at, _) in MusicalCrossing.Place(world, seed, world.SpawnPosition, new[] { spots[0].at }))
                            Assert.GreaterOrEqual(Vector3.Distance(at, spots[0].at), MusicalCrossing.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void Submarine_ThePeriscopeGoesToAndFroOnTheRunClock_TheHullComesUpUnderWhatRammedIt()
        {
            var c = new Vector3(800f, 0f, 60f);
            float lap = Submarine.Patrol * 4f / Submarine.Speed;
            for (float t = 0f; t < lap * 1.5f; t += 0.3f)
            {
                var p = Submarine.PatrolAt(c, Vector3.right, t);
                Assert.AreEqual(c.z, p.z, 1e-4f);
                Assert.LessOrEqual(Mathf.Abs(p.x - c.x), Submarine.Patrol + 1e-3f, "off the end of its line");
                var step = Submarine.PatrolAt(c, Vector3.right, t + 0.05f) - p;
                Assert.LessOrEqual(step.magnitude, Submarine.Speed * 0.05f + 1e-3f);
                // (Except right at the turn) it is going the way it says it is.
                if (Mathf.Abs(Mathf.Abs(p.x - c.x) - Submarine.Patrol) > 1f)
                    Assert.Greater(step.x * Submarine.WayAt(t), 0f, "the periscope looks the wrong way at " + t);
            }
            Assert.Less(Vector3.Distance(Submarine.PatrolAt(c, Vector3.right, 5f), Submarine.PatrolAt(c, Vector3.right, 5f + lap)), 0.05f);
            // A ram is the boat closing on the periscope, which is moving itself: keeping pace beside it and drifting in is not one.
            var scope = Vector3.right * Submarine.Speed;
            Assert.IsTrue(Submarine.Rams(Vector3.forward * 10f, scope, Vector3.forward * 2f));
            Assert.IsFalse(Submarine.Rams(scope + Vector3.forward * 2f, scope, Vector3.forward * 2f), "a nudge from a boat keeping pace counted as a ram");
            Assert.IsFalse(Submarine.Rams(Vector3.back * 10f, scope, Vector3.forward * 2f), "going away from it");
            Assert.IsTrue(Submarine.Rams(Vector3.left * 4f, scope, Vector3.left * 2f), "head on, the two speeds add up");
            Assert.IsFalse(Submarine.Rams(Vector3.zero, scope, Vector3.left * 2f), "a boat lying still in its path, run into by the periscope, counted as ramming it");
            Assert.IsFalse(Submarine.Rams(Vector3.left * 10f, scope, Vector3.zero));
            Assert.AreEqual(Submarine.Deep, Submarine.DepthAt(0f), 1e-3f);
            Assert.AreEqual(0f, Submarine.DepthAt(1f), 1e-3f);
            Assert.Greater(Submarine.DepthAt(0.3f), Submarine.DepthAt(0.7f));
            // Over the hull: along it, not out beside it or beyond its ends; whatever rams the periscope is over it.
            Assert.IsTrue(Submarine.OverHull(c, Vector3.right, c + Vector3.right * 10f + Vector3.forward * 1.5f));
            Assert.IsFalse(Submarine.OverHull(c, Vector3.right, c + Vector3.forward * (Submarine.HullWide * 0.5f + 2f)));
            Assert.IsFalse(Submarine.OverHull(c, Vector3.right, c + Vector3.right * (Submarine.HullLong * 0.5f + 1f)));
            Assert.IsTrue(Submarine.OverHull(c, Vector3.right, c + Vector3.forward * Submarine.Reach * 0.9f) || Submarine.Reach * 0.9f > Submarine.HullWide * 0.5f + 1.2f);
            Assert.Greater(Submarine.FromOthers * 0.62f, DolphinPod.Long + Submarine.HullWide, "it patrols through the dolphins' loop");
            Assert.Greater(Submarine.FromOthers * 0.62f, Whale.Wander + Whale.Length * 0.5f + Submarine.HullWide);
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                if (Submarine.Place(world, 4242, null, out var centre, out var along))
                {
                    Assert.IsTrue(Submarine.Place(world, 4242, null, out var again, out _));
                    Assert.AreEqual(centre, again);
                    for (float s = -Submarine.Patrol; s <= Submarine.Patrol; s += 4f)
                        Assert.IsTrue(world.IsBoatWater(centre + along * s, 4f), "the periscope runs up the beach");
                    if (Submarine.Place(world, 4242, new[] { centre }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, centre), Submarine.FromOthers);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void GiantChess_BothBackRanksAlongTheBoard_TheKingPaysMost()
        {
            Assert.AreEqual(GiantChess.Files, GiantChess.Rank.Length);
            int kings = 0, queens = 0, total = 0;
            foreach (var k in GiantChess.Rank)
            {
                if (k == GiantChess.Kind.King) kings++;
                if (k == GiantChess.Kind.Queen) queens++;
                total += GiantChess.PrizeFor(k);
                Assert.LessOrEqual(GiantChess.PrizeFor(k), GiantChess.PrizeFor(GiantChess.Kind.King));
                Assert.LessOrEqual(GiantChess.HeightOf(k), GiantChess.HeightOf(GiantChess.Kind.King));
            }
            Assert.AreEqual(1, kings);
            Assert.AreEqual(1, queens);
            Assert.AreEqual(GiantChess.Rank[0], GiantChess.Rank[GiantChess.Files - 1], "the corners are not both rooks");
            Assert.AreEqual(GiantChess.Kind.Rook, GiantChess.Rank[0]);
            Assert.Greater(GiantChess.PrizeFor(GiantChess.Kind.Queen), GiantChess.PrizeFor(GiantChess.Kind.Rook));
            Assert.LessOrEqual(total * 2, 200, "a board worth more than the horses off the carousel");
            // The two sides stand along the two long edges, a square apart along it, the same file facing the same file.
            var at = new Vector3(100f, 0f, 100f);
            var sum = Vector3.zero;
            for (int f = 0; f < GiantChess.Files; f++)
            {
                var a = GiantChess.SquareOf(at, Vector3.right, f, 0);
                var b = GiantChess.SquareOf(at, Vector3.right, f, 1);
                sum += a - at + (b - at);
                Assert.AreEqual((GiantChess.Ranks - 1) * GiantChess.Square, Vector3.Distance(a, b), 1e-3f);
                Assert.AreEqual(a.x, b.x, 1e-3f);
                if (f > 0)
                    Assert.AreEqual(GiantChess.Square, Vector3.Distance(a, GiantChess.SquareOf(at, Vector3.right, f - 1, 0)), 1e-3f);
            }
            Assert.Less(sum.magnitude, 1e-2f);
            // A car can drive down the middle of the board between the two sides without touching either.
            Assert.Greater((GiantChess.Ranks - 1) * GiantChess.Square * 0.5f, GiantChess.Reach + 0.5f);
            // In a park corner (13 m out each way) the board stays on the grass.
            Assert.Less(13f + GiantChess.Files * GiantChess.Square * 0.5f, World.Lot * 0.5f - 2f);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!GiantChess.Place(world, seed, null, out var c, out var along))
                        continue;
                    Assert.IsTrue(GiantChess.Place(world, seed, null, out var again, out var along2));
                    Assert.AreEqual(c, again);
                    Assert.AreEqual(along, along2);
                    for (int f = 0; f < GiantChess.Files; f++)
                        for (int side = 0; side < 2; side++)
                        {
                            var p = GiantChess.SquareOf(c, along, f, side);
                            Assert.AreEqual(District.Park, world.DistrictAt(p));
                            Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(p)), "a piece standing in the road");
                            Assert.IsFalse(World.IsBlocked(p, 1f));
                        }
                    if (GiantChess.Place(world, seed, new[] { c }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, c), GiantChess.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void BubbleMachine_AStringOfPopsPaysMoreEachTime_UpToALimit()
        {
            for (int n = 1; n < BubbleMachine.BestStreak; n++)
                Assert.Greater(BubbleMachine.PrizeFor(n + 1), BubbleMachine.PrizeFor(n));
            Assert.AreEqual(BubbleMachine.PrizeFor(BubbleMachine.BestStreak), BubbleMachine.PrizeFor(50), "a long string pays without limit");
            Assert.AreEqual(BubbleMachine.PrizeFor(1), BubbleMachine.PrizeFor(0));
            // Every bubble it can blow in a minute, all popped in one string, is still modest.
            Assert.LessOrEqual(60f / BubbleMachine.Every * BubbleMachine.PrizeFor(99), 260f);
            Assert.IsTrue(BubbleMachine.Bursts(1f, BubbleMachine.MinSize));
            Assert.IsFalse(BubbleMachine.Bursts(BubbleMachine.MaxSize * 0.5f + BubbleMachine.CarReach + 0.2f, BubbleMachine.MaxSize));
            // A string cannot be kept going for ever on the bubbles as they are blown: they come slower than a string allows.
            Assert.Greater(BubbleMachine.Every, BubbleMachine.StringWithin);
            // Something beside the line the bubbles drift along is near it; something off to the side, or behind the machine, is not.
            Assert.IsTrue(BubbleMachine.NearDriftLine(Vector3.zero, Vector3.right, new Vector3(20f, 0f, 3f), BubbleMachine.LineClear));
            Assert.IsFalse(BubbleMachine.NearDriftLine(Vector3.zero, Vector3.right, new Vector3(20f, 0f, 12f), BubbleMachine.LineClear));
            Assert.IsFalse(BubbleMachine.NearDriftLine(Vector3.zero, Vector3.right, new Vector3(-12f, 0f, 0f), BubbleMachine.LineClear));
            // They stay over the park: from its edge they drift no further than across it.
            Assert.Less(BubbleMachine.Drift * BubbleMachine.Lives, World.Lot - 6f);
            Assert.GreaterOrEqual(Mathf.CeilToInt(BubbleMachine.Lives / BubbleMachine.Every), BubbleMachine.MaxBubbles - 2);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!BubbleMachine.Place(world, seed, null, out var at, out var wind))
                        continue;
                    Assert.IsTrue(BubbleMachine.Place(world, seed, null, out var again, out var wind2));
                    Assert.AreEqual(at, again);
                    Assert.AreEqual(wind, wind2);
                    Assert.AreEqual(1f, wind.magnitude, 1e-3f);
                    Assert.AreEqual(District.Park, world.DistrictAt(at));
                    Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(at)));
                    Assert.IsFalse(World.IsBlocked(at, 2f));
                    // The wind blows in over the park, not out into the street.
                    Assert.AreEqual(District.Park, world.DistrictAt(at + wind * 12f));
                    Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(at + wind * BubbleMachine.Drift * BubbleMachine.Lives)), "the bubbles end up over the road");
                    if (BubbleMachine.Place(world, seed, new[] { at }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), BubbleMachine.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void DinoBones_InByTheJawsAndOutAlongTheRibs_TheSkullSnapsShutAndOpensAgain()
        {
            Assert.IsTrue(DinoBones.Inside(0f, 0f));
            Assert.IsTrue(DinoBones.Inside(DinoBones.HalfLong - 0.5f, DinoBones.HalfWide - 0.3f));
            Assert.IsFalse(DinoBones.Inside(0f, DinoBones.HalfWide + 0.2f), "out through the ribs still counts as inside");
            Assert.IsFalse(DinoBones.Inside(DinoBones.HalfLong + 0.5f, 0f));
            // The jaws are at the skull end only, just outside the ribcage.
            Assert.IsTrue(DinoBones.InJaws(-DinoBones.HalfLong - 2f, 1f));
            Assert.IsFalse(DinoBones.InJaws(DinoBones.HalfLong + 2f, 0f), "the tail bites");
            Assert.IsFalse(DinoBones.InJaws(-DinoBones.HalfLong + 1f, 0f));
            Assert.IsFalse(DinoBones.InJaws(-DinoBones.HalfLong - DinoBones.SkullLong - 1f, 0f));
            // Open, shut in a snap, held shut, open again.
            Assert.AreEqual(DinoBones.JawOpen, DinoBones.JawAt(-1f), 1e-4f);
            Assert.AreEqual(0f, DinoBones.JawAt(DinoBones.SnapTime + 0.5f), 1e-4f);
            Assert.AreEqual(DinoBones.JawOpen, DinoBones.JawAt(DinoBones.SnapTime + DinoBones.ShutFor + 5f), 1e-3f);
            Assert.Less(DinoBones.JawAt(DinoBones.SnapTime * 0.5f), DinoBones.JawOpen);
            // The ribs: from the backbone overhead out and down to the sand, wider than the lane all the way down to a car's height.
            Assert.AreEqual(DinoBones.RibHigh, DinoBones.RibPoint(0f).y, 1e-3f);
            Assert.AreEqual(0f, DinoBones.RibPoint(0f).x, 1e-3f);
            Assert.AreEqual(DinoBones.RibWide, DinoBones.RibPoint(1f).x, 1e-3f);
            Assert.Less(DinoBones.RibPoint(1f).y, 0.01f);
            for (float k = 0f; k < 1f; k += 0.1f)
                if (DinoBones.RibPoint(k).y < 2.2f)
                    Assert.Greater(DinoBones.RibPoint(k).x, DinoBones.HalfWide, "a rib across the lane at car height");
            Assert.Greater(DinoBones.RibHigh, 3.5f);
            // It lies clear of the road it is beside.
            Assert.Greater(DinoBones.Back - DinoBones.RibWide - 1f, World.TileSize * 0.5f + 1f);
            Assert.Less(DinoBones.SnapArmedFor, 10f);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!DinoBones.Place(world, seed, world.SpawnPosition, null, out var at, out var along))
                        continue;
                    Assert.IsTrue(DinoBones.Place(world, seed, world.SpawnPosition, null, out var again, out var along2));
                    Assert.AreEqual(at, again);
                    Assert.AreEqual(along, along2);
                    foreach (float s in new[] { -DinoBones.HalfLong - DinoBones.SkullLong, 0f, DinoBones.HalfLong })
                    {
                        var p = at + along * s;
                        Assert.AreEqual(District.Desert, world.DistrictAt(p));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(p)), "bones across the road");
                        Assert.IsFalse(World.IsBlocked(p, DinoBones.RibWide), "a rock in the ribcage");
                    }
                    if (DinoBones.Place(world, seed, world.SpawnPosition, new[] { at }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), DinoBones.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void BullPaddock_ChargesStraightToTheFarFence_ANearMissIsADodge()
        {
            var c = new Vector3(300f, 0f, 500f);
            Assert.IsTrue(BullPaddock.Inside(c, c + new Vector3(BullPaddock.Half - 0.5f, 0f, 0f)));
            Assert.IsFalse(BullPaddock.Inside(c, c + new Vector3(0f, 0f, BullPaddock.Half + 0.5f)));
            // A charge ends inside the paddock, on the far side, and never goes backwards.
            foreach (var from in new[] { c, c + new Vector3(-6f, 0f, 3f), c + new Vector3(7f, 0f, -7f) })
                for (int a = 0; a < 360; a += 20)
                {
                    var dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                    var end = BullPaddock.ChargeEnd(c, from, dir);
                    Assert.IsTrue(BullPaddock.Inside(c, end), "the bull ran out through the fence");
                    Assert.GreaterOrEqual(Vector3.Dot(end - from, dir), -1e-3f);
                    Assert.Less(Vector3.Cross(end - from, dir).magnitude, 1e-2f, "the charge is not straight");
                }
            Assert.Greater(Vector3.Distance(BullPaddock.ChargeEnd(c, c, Vector3.right), c), BullPaddock.Half - 2f);
            // Close and untouched is a dodge; touched is not; far away is not.
            Assert.IsTrue(BullPaddock.IsDodge(BullPaddock.HitRadius + 0.5f, false));
            Assert.IsFalse(BullPaddock.IsDodge(1f, true));
            Assert.IsFalse(BullPaddock.IsDodge(BullPaddock.DodgeNear + 1f, false), "paid for staying out of the way altogether");
            Assert.Greater(BullPaddock.DodgeNear, BullPaddock.HitRadius + 2f);
            // A bout is a few charges, then a rest that is longer than the bout; walking away does not reset it sooner than that.
            Assert.LessOrEqual(BullPaddock.MaxCharges * BullPaddock.DodgeBonus, 120);
            Assert.Greater(BullPaddock.TiredFor, BullPaddock.MaxCharges * (BullPaddock.WindUp + BullPaddock.Cooling + 2f * BullPaddock.Half / BullPaddock.ChargeSpeed));
            Assert.GreaterOrEqual(BullPaddock.CalmsAfter, 20f);
            Assert.Less(BullPaddock.InQuarter + BullPaddock.Half, World.Lot * 0.5f - 1f, "the paddock is on the pavement");
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!BullPaddock.Place(world, seed, world.SpawnPosition, null, null, out var centre))
                        continue;
                    Assert.IsTrue(BullPaddock.Place(world, seed, world.SpawnPosition, null, null, out var again));
                    Assert.AreEqual(centre, again);
                    Assert.AreEqual(District.Farm, world.DistrictAt(centre));
                    Assert.IsFalse(World.IsBlocked(centre, BullPaddock.Half + BullPaddock.StandsClear - 0.1f), "the barn - or a windmill - is in the paddock");
                    if (BullPaddock.Place(world, seed, world.SpawnPosition, new[] { centre }, null, out var moved))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, centre), BullPaddock.KeepClear);
                    if (BullPaddock.Place(world, seed, world.SpawnPosition, null, new[] { centre }, out var grazed))
                        Assert.GreaterOrEqual(Vector3.Distance(grazed, centre), BullPaddock.GrazingClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void WhackAMole_SixHolesInARing_ARowOfWhacksPaysMore_UpToALimit()
        {
            var at = new Vector3(200f, 0f, 200f);
            var sum = Vector3.zero;
            for (int i = 0; i < WhackAMole.Holes; i++)
            {
                var h = WhackAMole.HoleAt(at, i);
                sum += h - at;
                Assert.AreEqual(WhackAMole.Ring, Vector3.Distance(h, at), 1e-3f);
                // The holes are far enough apart that a car on one is not on the next as well.
                Assert.Greater(Vector3.Distance(h, WhackAMole.HoleAt(at, (i + 1) % WhackAMole.Holes)), WhackAMole.Reach * 2f + 0.5f);
            }
            Assert.Less(sum.magnitude, 1e-2f);
            for (int n = 1; n < WhackAMole.BestStreak; n++)
                Assert.Greater(WhackAMole.PrizeFor(n + 1), WhackAMole.PrizeFor(n));
            Assert.AreEqual(WhackAMole.PrizeFor(WhackAMole.BestStreak), WhackAMole.PrizeFor(40));
            int game = WhackAMole.PerfectBonus;
            for (int n = 1; n <= WhackAMole.Moles; n++)
                game += WhackAMole.PrizeFor(n);
            Assert.LessOrEqual(game, 240, "a perfect game is worth too much");
            // A mole comes up, stays, and goes down again by itself; there is time to get from one side of the ring to the other.
            Assert.AreEqual(0f, WhackAMole.UpAt(-0.1f));
            Assert.AreEqual(1f, WhackAMole.UpAt(WhackAMole.UpFor * 0.5f), 1e-4f);
            Assert.AreEqual(0f, WhackAMole.UpAt(WhackAMole.UpFor + 0.1f));
            Assert.Greater((WhackAMole.UpFor + WhackAMole.Gap) * 8f, WhackAMole.Ring * 2f, "no car could get across the ring in time");
            // The moles rest longer than a game lasts.
            Assert.Greater(WhackAMole.Rests, WhackAMole.Moles * (WhackAMole.UpFor + WhackAMole.Gap));
            // In a park corner or at the middle of a side, the whole ring stays on the grass.
            Assert.Less(14f + WhackAMole.Ring + WhackAMole.HoleSize * 0.5f, World.Lot * 0.5f - 1f);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!WhackAMole.Place(world, seed, null, out var c))
                        continue;
                    Assert.IsTrue(WhackAMole.Place(world, seed, null, out var again));
                    Assert.AreEqual(c, again);
                    for (int i = 0; i < WhackAMole.Holes; i++)
                    {
                        var h = WhackAMole.HoleAt(c, i);
                        Assert.AreEqual(District.Park, world.DistrictAt(h));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(h)), "a mole-hole in the road");
                        Assert.IsFalse(World.IsBlocked(h, 1f));
                    }
                    if (WhackAMole.Place(world, seed, new[] { c }, out var moved))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, c), WhackAMole.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void Hopscotch_EightNumberedSquaresDownTheStreet_QuickerPaysMore()
        {
            Assert.AreEqual(Hopscotch.Squares, Hopscotch.Sides.Length);
            float last = float.MinValue;
            for (int k = 0; k < Hopscotch.Squares; k++)
            {
                var p = Hopscotch.SquareAt(k);
                Assert.Greater(p.y, last, "the squares do not run on down the street in order");
                last = p.y;
                // On the road, with room for the whole square.
                Assert.Less(Mathf.Abs(p.x) + Hopscotch.SquareSize * 0.5f, World.TileSize * 0.5f - 1f, "a square on the pavement");
                // A car on one square is not on the next: they have to be driven to, one after another.
                if (k > 0)
                    Assert.Greater(Vector2.Distance(p, Hopscotch.SquareAt(k - 1)), Hopscotch.Touch + 2f);
            }
            Assert.AreEqual(0f, Hopscotch.SquareAt(0).x, 1e-4f, "the first square is not in the middle of the road");
            Assert.AreEqual(0f, Hopscotch.SquareAt(Hopscotch.Squares - 1).x, 1e-4f);
            // The whole of it lies on the straight between two junctions (three tiles, less a margin).
            Assert.Less(Hopscotch.SquareAt(Hopscotch.Squares - 1).y + Hopscotch.SquareSize * 0.5f, World.TileSize * 1.5f - 0.5f);
            // Figures: a 1 is two strokes, an 8 all seven, every figure from 1 to 8 different.
            int Count(int n) { int c = 0; for (int s = 0; s < 7; s++) if (Hopscotch.Stroke(n, s)) c++; return c; }
            Assert.AreEqual(2, Count(1));
            Assert.AreEqual(7, Count(8));
            Assert.AreEqual(3, Count(7));
            for (int a = 1; a <= 8; a++)
                for (int b = a + 1; b <= 8; b++)
                {
                    bool same = true;
                    for (int s = 0; s < 7; s++)
                        same &= Hopscotch.Stroke(a, s) == Hopscotch.Stroke(b, s);
                    Assert.IsFalse(same, a + " and " + b + " are drawn alike");
                }
            // Quicker pays more; too slow pays nothing; gold can be had at a speed a car can weave at.
            Assert.AreEqual(Hopscotch.GoldBonus, Hopscotch.PrizeFor(Hopscotch.GoldTime - 0.1f));
            Assert.AreEqual(Hopscotch.SilverBonus, Hopscotch.PrizeFor(Hopscotch.GoldTime + 0.5f));
            Assert.AreEqual(Hopscotch.BronzeBonus, Hopscotch.PrizeFor(Hopscotch.SilverTime + 0.5f));
            Assert.AreEqual(0, Hopscotch.PrizeFor(Hopscotch.TimeLimit + 1f));
            Assert.Greater(Hopscotch.GoldBonus, Hopscotch.SilverBonus);
            Assert.Greater(Hopscotch.SilverBonus, Hopscotch.BronzeBonus);
            float run = Hopscotch.SquareAt(Hopscotch.Squares - 1).y - Hopscotch.SquareAt(0).y;
            Assert.Less(run / Hopscotch.GoldTime, 14f, "gold needs a speed nobody could weave at");
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!Hopscotch.Place(world, seed, world.SpawnPosition, null, out var at, out var along))
                        continue;
                    Assert.IsTrue(Hopscotch.Place(world, seed, world.SpawnPosition, null, out var again, out var along2));
                    Assert.AreEqual(at, again);
                    Assert.AreEqual(along, along2);
                    var across = Vector3.Cross(Vector3.up, along);
                    for (int k = 0; k < Hopscotch.Squares; k++)
                    {
                        var p = Hopscotch.SquareAt(k);
                        Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(at + along * p.y + across * p.x)), "square " + (k + 1) + " is off the road");
                    }
                    Assert.AreEqual(District.Suburb, world.DistrictAt(at + across * 14f));
                    if (Hopscotch.Place(world, seed, world.SpawnPosition, new[] { at }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), Hopscotch.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void JackInTheBox_ThreeTurnsOfTheCrankAndOutHeSprings()
        {
            // In the box; then up with a bounce to full stretch, never much over it, settling there.
            Assert.AreEqual(0f, JackInTheBox.SpringAt(0f), 1e-4f);
            Assert.AreEqual(0f, JackInTheBox.SpringAt(-1f), 1e-4f);
            float top = 0f;
            for (float t = 0f; t < JackInTheBox.UpFor; t += 0.02f)
                top = Mathf.Max(top, JackInTheBox.SpringAt(t));
            Assert.Greater(top, 1.1f, "no bounce in his spring");
            Assert.Less(top, 2f);
            Assert.AreEqual(1f, JackInTheBox.SpringAt(3f), 0.01f);
            Assert.Greater(JackInTheBox.SpringAt(0.15f), 0.5f, "he comes out slowly");
            // Each turn plays a higher note than the last.
            for (int n = 1; n < JackInTheBox.Turns; n++)
                Assert.Greater(JackInTheBox.NoteOf(n + 1), JackInTheBox.NoteOf(n));
            Assert.AreEqual(1f, JackInTheBox.NoteOf(1), 1e-4f);
            // The winding can be done before the crank runs down; a pop and everything with it is a modest prize; the rest is longer than he is out.
            Assert.Less(JackInTheBox.Rearm * JackInTheBox.Turns, JackInTheBox.Unwinds);
            Assert.LessOrEqual(JackInTheBox.WindBonus * (JackInTheBox.Turns - 1) + JackInTheBox.PopBonus + JackInTheBox.BoxedBonus * JackInTheBox.MostBoxed, 200);
            Assert.Greater(JackInTheBox.Rests, JackInTheBox.UpFor * 3f);
            Assert.Greater(JackInTheBox.BoxReach, JackInTheBox.Size * 0.5f + 3f, "no police car could be near enough to be boxed");
            // In a park corner or at the middle of a side, the box is on the grass.
            Assert.Less(15f + JackInTheBox.Size, World.Lot * 0.5f - 1f);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!JackInTheBox.Place(world, seed, null, out var at))
                        continue;
                    Assert.IsTrue(JackInTheBox.Place(world, seed, null, out var again));
                    Assert.AreEqual(at, again);
                    Assert.AreEqual(District.Park, world.DistrictAt(at));
                    Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(at)));
                    Assert.IsFalse(World.IsBlocked(at, JackInTheBox.Size + 2f));
                    if (JackInTheBox.Place(world, seed, new[] { at }, out var moved))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), JackInTheBox.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void SandWorm_WakesUnderItsPatch_AFastCarOutrunsIt_ASlowOneDoesNot()
        {
            var c = new Vector3(1000f, 0f, 600f);
            Assert.IsTrue(SandWorm.OnSand(c, c + new Vector3(SandWorm.HalfLot - 1f, 0f, 0f)));
            Assert.IsFalse(SandWorm.OnSand(c, c + new Vector3(0f, 0f, SandWorm.HalfLot + 1f)), "still being chased on the road");
            Assert.IsTrue(SandWorm.Wakes(SandWorm.WakeRadius - 0.5f));
            Assert.IsFalse(SandWorm.Wakes(SandWorm.WakeRadius + 0.5f), "woken from beside the patch");
            // The sand is the lot and no more; the patch is well inside it.
            Assert.LessOrEqual(SandWorm.HalfLot, World.Lot * 0.5f);
            Assert.Less(SandWorm.WakeRadius * 2f, SandWorm.HalfLot);
            // Straight across the patch: flat out and at a fair speed it is outrun; crawling, or stopping on it, it is not.
            Assert.IsTrue(SandWorm.Outruns(30f));
            Assert.IsTrue(SandWorm.Outruns(18f));
            Assert.IsFalse(SandWorm.Outruns(7f), "a crawl outruns the worm");
            Assert.IsFalse(SandWorm.Outruns(0f));
            // Faster is never worse.
            bool before = false;
            for (float v = 2f; v <= 36f; v += 1f)
            {
                bool now = SandWorm.Outruns(v);
                Assert.IsFalse(before && !now, "outrun at " + (v - 1f) + " m/s but not at " + v);
                before = now;
            }
            Assert.Greater(SandWorm.Speed, 14f, "any car could dawdle away from it");
            Assert.Greater(SandWorm.PaysEvery, SandWorm.Sleeps);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!SandWorm.Place(world, seed, null, out var centre))
                        continue;
                    Assert.IsTrue(SandWorm.Place(world, seed, null, out var again));
                    Assert.AreEqual(centre, again);
                    Assert.AreEqual(District.Desert, world.DistrictAt(centre));
                    Assert.IsFalse(world.IsAirport(centre), "a worm under the runway");
                    Assert.IsFalse(World.IsBlocked(centre, SandWorm.Clear - 0.1f), "a rock in the worm's sand");
                    if (SandWorm.Place(world, seed, new[] { centre }, out var moved))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, centre), SandWorm.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void LobsterPots_AZigZagStringOfSixBuoys_ThatCanBeHauledInTheTime()
        {
            var c = new Vector3(700f, 0f, 60f);
            var sum = Vector3.zero;
            for (int i = 0; i < LobsterPots.Buoys; i++)
            {
                var p = LobsterPots.BuoyAt(c, Vector3.right, i);
                sum += p - c;
                Assert.AreEqual(LobsterPots.Aside, Mathf.Abs(p.z - c.z), 1e-3f);
                if (i > 0)
                {
                    var q = LobsterPots.BuoyAt(c, Vector3.right, i - 1);
                    Assert.AreEqual(LobsterPots.Gap, p.x - q.x, 1e-3f);
                    Assert.Less((p.z - c.z) * (q.z - c.z), 0f, "two buoys running on the same side");
                    Assert.Greater(Vector3.Distance(p, q), LobsterPots.Reach * 2f + 2f, "one pass of the boat hauls two pots");
                }
            }
            Assert.Less(Mathf.Abs(sum.x), 1e-2f);
            // The whole string can be hauled in the time at a speed a boat makes easily - but not at a crawl.
            Assert.Less(LobsterPots.Course / LobsterPots.TimeLimit, 12f);
            Assert.Greater(LobsterPots.Course / LobsterPots.TimeLimit, 4f);
            Assert.LessOrEqual(LobsterPots.PotBonus * LobsterPots.Buoys + LobsterPots.CatchBonus, 160);
            Assert.Greater(LobsterPots.Rests, LobsterPots.TimeLimit);
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                if (LobsterPots.Place(world, 4242, null, out var centre, out var along))
                {
                    Assert.IsTrue(LobsterPots.Place(world, 4242, null, out var again, out _));
                    Assert.AreEqual(centre, again);
                    for (int i = 0; i < LobsterPots.Buoys; i++)
                        Assert.IsTrue(world.IsBoatWater(LobsterPots.BuoyAt(centre, along, i), 5f), "a buoy on the beach");
                    if (LobsterPots.Place(world, 4242, new[] { centre }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, centre), LobsterPots.FromOthers);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HighStriker_TheFasterTheHigher_FlatOutRingsTheBell()
        {
            Assert.AreEqual(0f, HighStriker.HeightFor(HighStriker.MinSpeed), 1e-4f);
            Assert.AreEqual(1f, HighStriker.HeightFor(HighStriker.BellSpeed), 1e-4f);
            Assert.AreEqual(1f, HighStriker.HeightFor(60f), 1e-4f, "the puck goes through the bell");
            for (float v = 0f; v < 40f; v += 1f)
            {
                Assert.GreaterOrEqual(HighStriker.HeightFor(v + 1f), HighStriker.HeightFor(v));
                Assert.GreaterOrEqual(HighStriker.BandFor(v + 1f), HighStriker.BandFor(v));
                Assert.GreaterOrEqual(HighStriker.PrizeFor(HighStriker.BandFor(v + 1f)), HighStriker.PrizeFor(HighStriker.BandFor(v)));
            }
            Assert.AreEqual(3, HighStriker.BandFor(HighStriker.BellSpeed));
            Assert.AreEqual(2, HighStriker.BandFor(HighStriker.BellSpeed - 0.5f));
            Assert.AreEqual(0, HighStriker.BandFor(HighStriker.LowSpeed - 0.5f));
            Assert.AreEqual(0, HighStriker.PrizeFor(0));
            Assert.AreEqual(HighStriker.BellBonus, HighStriker.PrizeFor(3));
            // The bell can be rung by a car at its ordinary top speed (36), but not at half that.
            Assert.Less(HighStriker.BellSpeed, 34f);
            Assert.Greater(HighStriker.BellSpeed, 18f);
            // In one spell only the best strike counts: a better one tops it up, a worse one adds nothing.
            Assert.AreEqual(HighStriker.BellBonus - HighStriker.LowBonus, HighStriker.Topup(HighStriker.BellBonus, HighStriker.LowBonus));
            Assert.AreEqual(0, HighStriker.Topup(HighStriker.LowBonus, HighStriker.BellBonus));
            Assert.AreEqual(HighStriker.HighBonus, HighStriker.Topup(HighStriker.HighBonus, 0));
            // The puck: up quickly to where it was sent, a moment there, and down again.
            Assert.AreEqual(0f, HighStriker.PuckAt(0f), 1e-4f);
            Assert.AreEqual(1f, HighStriker.PuckAt(HighStriker.RiseTime + HighStriker.HangTime * 0.5f), 1e-4f);
            Assert.AreEqual(0f, HighStriker.PuckAt(HighStriker.RiseTime + HighStriker.HangTime + HighStriker.FallTime + 0.1f), 1e-4f);
            Assert.Less(HighStriker.RiseTime + HighStriker.HangTime + HighStriker.FallTime, HighStriker.Rearm + 1f);
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    if (!HighStriker.Place(world, seed, null, out var at, out var side))
                        continue;
                    Assert.IsTrue(HighStriker.Place(world, seed, null, out var again, out var side2));
                    Assert.AreEqual(at, again);
                    Assert.AreEqual(side, side2);
                    Assert.AreEqual(1f, side.magnitude, 1e-4f);
                    foreach (var p in new[] { at, at + side * HighStriker.PadOut, at + side * (HighStriker.PadOut + 6f) })
                    {
                        Assert.AreEqual(District.Park, world.DistrictAt(p));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(p)), "the pad - or the run past it - is in the road");
                    }
                    Assert.IsFalse(World.IsBlocked(at + side * HighStriker.PadOut, HighStriker.PadHalf + 1f));
                    if (HighStriker.Place(world, seed, new[] { at }, out var moved, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(moved, at), HighStriker.KeepClear - 3.01f);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void LightFloor_PatternsCanBeDrivenAndThePrizesGrow()
        {
            // Every pattern: the right length, each tile next to the last, never straight back.
            var rng = new System.Random(5);
            for (int n = 0; n < 200; n++)
            {
                int length = LightFloor.FirstLength + n % (LightFloor.LastLength - LightFloor.FirstLength + 1);
                var p = LightFloor.MakePattern(length, k => rng.Next(k));
                Assert.AreEqual(length, p.Count);
                for (int i = 0; i < p.Count; i++)
                {
                    Assert.IsTrue(p[i] >= 0 && p[i] < LightFloor.Tiles);
                    if (i > 0)
                        Assert.IsTrue(LightFloor.Neighbours(p[i - 1], p[i]), "each tile is next to the one before");
                    if (i > 1)
                        Assert.AreNotEqual(p[i - 2], p[i], "never straight back");
                }
            }
            Assert.IsTrue(LightFloor.Neighbours(0, 4));
            Assert.IsTrue(LightFloor.Neighbours(4, 8));
            Assert.IsFalse(LightFloor.Neighbours(0, 2));
            Assert.IsFalse(LightFloor.Neighbours(2, 3), "the end of one row is not next to the start of the next");
            Assert.IsFalse(LightFloor.Neighbours(4, 4));
            // The middle of each tile is on it; the gaps between tiles and the grass round the floor are on none.
            var at = new Vector3(100f, 0f, 200f);
            for (int i = 0; i < LightFloor.Tiles; i++)
                Assert.AreEqual(i, LightFloor.TileUnder(at, LightFloor.TileAt(at, i)));
            Assert.AreEqual(4, LightFloor.TileUnder(at, at));
            Assert.AreEqual(-1, LightFloor.TileUnder(at, at + Vector3.right * LightFloor.Pitch * 0.5f));
            Assert.AreEqual(-1, LightFloor.TileUnder(at, at + Vector3.right * LightFloor.Pitch * 2f));
            // A longer pattern is worth more, and the longest the most.
            Assert.AreEqual(LightFloor.PerLevel, LightFloor.PrizeFor(LightFloor.FirstLength));
            for (int l = LightFloor.FirstLength; l < LightFloor.LastLength; l++)
                Assert.Less(LightFloor.PrizeFor(l), LightFloor.PrizeFor(l + 1));
            Assert.AreEqual(LightFloor.PrizeFor(LightFloor.LastLength), LightFloor.PrizeFor(LightFloor.LastLength + 3));
            // Where it lies: in a park, on the lot, the same place for the same seed, clear of what it is told to avoid.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(LightFloor.Place(world, seed, null, out var a), "seed " + seed);
                    Assert.IsTrue(LightFloor.Place(world, seed, null, out var b));
                    Assert.AreEqual(a, b);
                    Assert.AreEqual(District.Park, world.DistrictAt(a));
                    for (int i = 0; i < LightFloor.Tiles; i++)
                    {
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(LightFloor.TileAt(a, i))), "every tile is on the grass");
                        Assert.AreEqual(District.Park, world.DistrictAt(LightFloor.TileAt(a, i)));
                    }
                    Assert.IsTrue(LightFloor.Place(world, seed, new[] { a }, out var c));
                    Assert.GreaterOrEqual(Vector3.Distance(a, c), LightFloor.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void Roadrunner_RacesDownAStraightDesertRoad()
        {
            float length = Roadrunner.MostBlocks * World.Block * World.TileSize;
            // A car flat out beats it; a car pottering along does not; the slowest vehicle flat out still can.
            Assert.IsTrue(Roadrunner.Beats(36f, length));
            Assert.IsTrue(Roadrunner.Beats(36f * 0.85f, length), "the slowest vehicle, flat out");
            Assert.IsFalse(Roadrunner.Beats(Roadrunner.Speed - 4f, length));
            Assert.IsFalse(Roadrunner.Beats(15f, length));
            Assert.IsFalse(Roadrunner.Beats(0f, length));
            Assert.Greater(Roadrunner.TimeFor(length), Roadrunner.TimeFor(length - 64f));
            Assert.Greater(Roadrunner.TimeFor(length), (length - Roadrunner.EndGap * 2f) / Roadrunner.Speed, "it takes a moment to get going");
            // What sets it off: a car close behind it, on the road, going its way - not one ahead of it, far back, off the road, crawling or coming the other way.
            Assert.IsTrue(Roadrunner.SetsOff(12f, 1, 2f, 1.8f, 20f));
            Assert.IsTrue(Roadrunner.SetsOff(180f, -1, 190f, -5f, -20f), "and the same back the other way");
            Assert.IsFalse(Roadrunner.SetsOff(12f, 1, 12f - Roadrunner.StartBehind - 5f, 1.8f, 20f), "too far back");
            Assert.IsFalse(Roadrunner.SetsOff(12f, 1, 12f + Roadrunner.StartAhead + 3f, 1.8f, 20f), "already past it");
            Assert.IsFalse(Roadrunner.SetsOff(12f, 1, 2f, Roadrunner.OnRoad + 2f, 20f), "off the road");
            Assert.IsFalse(Roadrunner.SetsOff(12f, 1, 2f, 1.8f, 3f), "crawling");
            Assert.IsFalse(Roadrunner.SetsOff(12f, 1, 20f, 1.8f, -20f), "coming the other way");
            // Which road: desert on both sides all the way, no bridge, the same for the same seed.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(Roadrunner.Place(world, seed, world.SpawnPosition, out var from, out var dir, out var side, out float len), "seed " + seed);
                    Assert.IsTrue(Roadrunner.Place(world, seed, world.SpawnPosition, out var from2, out var dir2, out var side2, out float len2));
                    Assert.AreEqual(from, from2);
                    Assert.AreEqual(dir, dir2);
                    Assert.AreEqual(side, side2);
                    Assert.AreEqual(len, len2);
                    Assert.GreaterOrEqual(len, Roadrunner.FewestBlocks * World.Block * World.TileSize);
                    Assert.AreEqual(0f, Vector3.Dot(dir, side), 0.001f);
                    for (float s = 0f; s <= len; s += 4f)
                    {
                        var p = from + dir * s;
                        Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(p)), "road all the way");
                        Assert.IsFalse(world.IsBridge(World.TileOf(p)));
                        Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(Roadrunner.SpotAt(from, dir, side, s))), "the bird keeps to the shoulder");
                        float along = s % (World.Block * World.TileSize);
                        if (along > World.TileSize && along < (World.Block - 1) * World.TileSize)
                        {
                            Assert.AreEqual(District.Desert, world.DistrictAt(p + side * 14f));
                            Assert.AreEqual(District.Desert, world.DistrictAt(p - side * 14f));
                        }
                    }
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void FruitMachine_PaysForMatchesAndStandsOnADowntownPavement()
        {
            // What the reels pay: three sevens the jackpot, three alike well, two alike a little, nothing for nothing.
            Assert.AreEqual(FruitMachine.Jackpot, FruitMachine.PrizeFor(FruitMachine.Seven, FruitMachine.Seven, FruitMachine.Seven));
            Assert.AreEqual(FruitMachine.ThreeBonus, FruitMachine.PrizeFor(1, 1, 1));
            Assert.AreEqual(FruitMachine.TwoBonus, FruitMachine.PrizeFor(1, 1, 3));
            Assert.AreEqual(FruitMachine.TwoBonus, FruitMachine.PrizeFor(3, 1, 3));
            Assert.AreEqual(FruitMachine.TwoBonus, FruitMachine.PrizeFor(0, 2, 2));
            Assert.AreEqual(0, FruitMachine.PrizeFor(0, 1, 2));
            Assert.AreEqual(3, FruitMachine.Matched(3, 1, 3));
            Assert.AreEqual(2, FruitMachine.Matched(0, 2, 2));
            Assert.AreEqual(-1, FruitMachine.Matched(0, 1, 2));
            Assert.Greater(FruitMachine.Jackpot, FruitMachine.ThreeBonus);
            Assert.Greater(FruitMachine.ThreeBonus, FruitMachine.TwoBonus);
            // Many pulls: every symbol is a real one, three alike about one time in ten, two alike about four in ten, and a jackpot now and then.
            var rng = new System.Random(11);
            int three = 0, two = 0, none = 0, jackpots = 0, total = 0;
            for (int n = 0; n < 4000; n++)
            {
                var (a, b, c) = FruitMachine.Spin(k => rng.Next(k));
                foreach (int s in new[] { a, b, c })
                    Assert.IsTrue(s >= 0 && s < FruitMachine.Symbols);
                int prize = FruitMachine.PrizeFor(a, b, c);
                total += prize;
                if (prize >= FruitMachine.ThreeBonus) three++;
                else if (prize > 0) two++;
                else none++;
                if (prize == FruitMachine.Jackpot) jackpots++;
            }
            Assert.That(three, Is.InRange(300, 500));
            Assert.That(two, Is.InRange(1400, 1800));
            Assert.That(none, Is.InRange(1800, 2200));
            Assert.Greater(jackpots, 20);
            Assert.Less(total / 4000f, 40f, "a pull is worth a couple of dozen points on average, no more");
            Assert.Less(FruitMachine.StopsAt(0), FruitMachine.StopsAt(1));
            Assert.Less(FruitMachine.StopsAt(1), FruitMachine.StopsAt(2));
            // Where it stands: on a downtown pavement beside a road, facing it, the same place for the same seed.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(FruitMachine.Place(world, seed, world.SpawnPosition, null, out var at, out var front), "seed " + seed);
                    Assert.IsTrue(FruitMachine.Place(world, seed, world.SpawnPosition, null, out var at2, out var front2));
                    Assert.AreEqual(at, at2);
                    Assert.AreEqual(front, front2);
                    Assert.AreEqual(District.Downtown, world.DistrictAt(at));
                    Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(at)));
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(at + front * FruitMachine.Out)), "it faces the street");
                    Assert.IsFalse(World.IsBlocked(at, FruitMachine.Width * 0.5f), "not in a building");
                    Assert.IsTrue(front == Vector3.back || front == Vector3.left, "its reels face the camera (which looks from the south-west)");
                    Assert.IsTrue(FruitMachine.Place(world, seed, world.SpawnPosition, new[] { at }, out var other, out _));
                    Assert.GreaterOrEqual(Vector3.Distance(at, other), FruitMachine.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void Bullseye_PaysMoreNearerTheMiddle()
        {
            // The rings: the bull in the middle, then inner, middle, outer - and off the target nothing.
            Assert.AreEqual(4, Bullseye.BandFor(0f));
            Assert.AreEqual(4, Bullseye.BandFor(Bullseye.Bull));
            Assert.AreEqual(3, Bullseye.BandFor(Bullseye.Bull + 0.1f));
            Assert.AreEqual(2, Bullseye.BandFor(Bullseye.InnerRing + 0.1f));
            Assert.AreEqual(1, Bullseye.BandFor(Bullseye.MiddleRing + 0.1f));
            Assert.AreEqual(1, Bullseye.BandFor(Bullseye.Radius));
            Assert.AreEqual(0, Bullseye.BandFor(Bullseye.Radius + 0.1f));
            for (int band = 0; band < 4; band++)
                Assert.Less(Bullseye.PrizeFor(band), Bullseye.PrizeFor(band + 1));
            Assert.AreEqual(0, Bullseye.PrizeFor(0));
            Assert.AreEqual(Bullseye.BullBonus, Bullseye.PrizeFor(4));
            // Only the best landing of a spell counts: a better one pays the difference, a worse one nothing.
            Assert.AreEqual(Bullseye.BullBonus - Bullseye.MiddleBonus, Bullseye.Topup(Bullseye.BullBonus, Bullseye.MiddleBonus));
            Assert.AreEqual(0, Bullseye.Topup(Bullseye.OuterBonus, Bullseye.InnerBonus));
            // Speed is what aims it: too slow lands short of the target, too fast sails over it, and there is a speed that hits the bull.
            Assert.AreEqual(0, Bullseye.BandFor(Mathf.Abs(Bullseye.LandsAt(12f) - Bullseye.Distance)), "too slow: short");
            Assert.AreEqual(0, Bullseye.BandFor(Mathf.Abs(Bullseye.LandsAt(34f) - Bullseye.Distance)), "flat out: over the top");
            bool bull = false;
            for (float v = 10f; v < 36f; v += 0.25f)
                bull |= Bullseye.BandFor(Mathf.Abs(Bullseye.LandsAt(v) - Bullseye.Distance)) == 4;
            Assert.IsTrue(bull);
            // Where: ramp and target both on a block of desert, the target straight ahead of the ramp, the same for the same seed.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(Bullseye.Place(world, seed, world.SpawnPosition, null, out var ramp, out var dir), "seed " + seed);
                    Assert.IsTrue(Bullseye.Place(world, seed, world.SpawnPosition, null, out var ramp2, out var dir2));
                    Assert.AreEqual(ramp, ramp2);
                    Assert.AreEqual(dir, dir2);
                    var target = ramp + dir * Bullseye.Distance;
                    foreach (var p in new[] { ramp, target, target + dir * Bullseye.Radius, target - Vector3.Cross(Vector3.up, dir) * Bullseye.Radius, target + Vector3.Cross(Vector3.up, dir) * Bullseye.Radius })
                    {
                        Assert.AreEqual(District.Desert, world.DistrictAt(p));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(p)), "all on the sand");
                    }
                    Assert.IsFalse(World.IsBlocked(target, Bullseye.Radius));
                    Assert.IsFalse(World.IsBlocked(ramp, 4f));
                    Assert.IsTrue(Bullseye.Place(world, seed, world.SpawnPosition, new[] { ramp }, out var other, out _));
                    Assert.Greater(Vector3.Distance(ramp, other), 40f, "another block when told to keep off this one");
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void NewtonsCradle_SwingsLessEachTimeAndStandsInAPark()
        {
            // A harder ram sends the far ball further - up to a full swing, never past it.
            Assert.Less(NewtonsCradle.SwingFor(NewtonsCradle.RamSpeed), NewtonsCradle.SwingFor(12f));
            Assert.Less(NewtonsCradle.SwingFor(12f), NewtonsCradle.SwingFor(NewtonsCradle.FullSpeed));
            Assert.AreEqual(1f, NewtonsCradle.SwingFor(NewtonsCradle.FullSpeed), 0.001f);
            Assert.AreEqual(1f, NewtonsCradle.SwingFor(40f), 0.001f);
            Assert.GreaterOrEqual(NewtonsCradle.SwingFor(NewtonsCradle.FullSpeed), NewtonsCradle.WhacksFrom);
            // A ball goes out and comes back in SwingTime: furthest out half-way, in the row at both ends.
            Assert.AreEqual(0f, NewtonsCradle.OutAt(0f), 0.001f);
            Assert.AreEqual(1f, NewtonsCradle.OutAt(NewtonsCradle.SwingTime * 0.5f), 0.001f);
            Assert.AreEqual(0f, NewtonsCradle.OutAt(NewtonsCradle.SwingTime), 0.001f);
            Assert.AreEqual(0f, NewtonsCradle.OutAt(NewtonsCradle.SwingTime + 1f), 0.001f);
            // Each swing is less than the last, and it is soon still.
            int swings = 0;
            while (NewtonsCradle.SwingOf(1f, swings) >= NewtonsCradle.Stops)
            {
                Assert.Less(NewtonsCradle.SwingOf(1f, swings + 1), NewtonsCradle.SwingOf(1f, swings));
                swings++;
            }
            Assert.That(swings, Is.InRange(3, 6));
            // Where a ball swings: just beyond its end of the row, not behind it, not far out, not off to the side.
            Assert.IsTrue(NewtonsCradle.InSwing(2f, 0f));
            Assert.IsTrue(NewtonsCradle.InSwing(2f, -2f));
            Assert.IsFalse(NewtonsCradle.InSwing(-1f, 0f));
            Assert.IsFalse(NewtonsCradle.InSwing(NewtonsCradle.ReachOut + 1f, 0f));
            Assert.IsFalse(NewtonsCradle.InSwing(2f, NewtonsCradle.ReachAside + 0.5f));
            // Where it stands: in a park, the whole row on the grass, the same place for the same seed.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(NewtonsCradle.Place(world, seed, null, out var at, out var along), "seed " + seed);
                    Assert.IsTrue(NewtonsCradle.Place(world, seed, null, out var at2, out var along2));
                    Assert.AreEqual(at, at2);
                    Assert.AreEqual(along, along2);
                    float half = NewtonsCradle.Gap * NewtonsCradle.Balls * 0.5f;
                    foreach (float s in new[] { -half, 0f, half })
                    {
                        Assert.AreEqual(District.Park, world.DistrictAt(at + along * s));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(at + along * s)));
                    }
                    Assert.IsTrue(NewtonsCradle.Place(world, seed, new[] { at }, out var other, out _));
                    Assert.GreaterOrEqual(Vector3.Distance(at, other), NewtonsCradle.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void BarrelRace_RoundTheBarrelsAndBackThroughTheGate()
        {
            // The more time left, the more it pays - up to a limit.
            Assert.AreEqual(BarrelRace.BasePrize, BarrelRace.PrizeFor(0.4f));
            Assert.AreEqual(BarrelRace.BasePrize + 5 * BarrelRace.PerSecond, BarrelRace.PrizeFor(5.9f));
            Assert.AreEqual(BarrelRace.MostPrize, BarrelRace.PrizeFor(BarrelRace.TimeLimit));
            // Through the gate: in, out, or neither (beside the gate does not count).
            Assert.AreEqual(1, BarrelRace.Through(-0.5f, 0.3f, 2f));
            Assert.AreEqual(-1, BarrelRace.Through(0.4f, -0.2f, -3f));
            Assert.AreEqual(0, BarrelRace.Through(-0.5f, -0.1f, 0f));
            Assert.AreEqual(0, BarrelRace.Through(-0.5f, 0.3f, BarrelRace.GateHalf + 1f), "round the outside of the post");
            // Going round a barrel: bearings added up the short way, across the +/-180 seam too; three quarters of a turn is round.
            float turned = 0f, last = 170f;
            foreach (float bearing in new[] { -170f, -120f, -60f, 0f, 60f, 110f })
            {
                turned += BarrelRace.Swept(last, bearing);
                last = bearing;
            }
            Assert.AreEqual(300f, turned, 0.01f);
            Assert.IsTrue(BarrelRace.IsRound(turned));
            Assert.IsTrue(BarrelRace.IsRound(-280f), "either way round");
            Assert.IsFalse(BarrelRace.IsRound(200f));
            // The barrels: far enough apart that the rings round them do not overlap, and the gate is clear of them.
            var gate = new Vector3(50f, 0f, 80f);
            for (int i = 0; i < BarrelRace.Barrels; i++)
            {
                Assert.Greater(Vector3.Distance(gate, BarrelRace.BarrelAt(gate, Vector3.forward, i)), BarrelRace.Zone);
                for (int j = i + 1; j < BarrelRace.Barrels; j++)
                    Assert.Greater(Vector3.Distance(BarrelRace.BarrelAt(gate, Vector3.forward, i), BarrelRace.BarrelAt(gate, Vector3.forward, j)), BarrelRace.Zone * 2f);
            }
            // Where: in a farm field, every barrel on open ground, the same place for the same seed.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(BarrelRace.Place(world, seed, world.SpawnPosition, null, null, out var g, out var dir), "seed " + seed);
                    Assert.IsTrue(BarrelRace.Place(world, seed, world.SpawnPosition, null, null, out var g2, out var dir2));
                    Assert.AreEqual(g, g2);
                    Assert.AreEqual(dir, dir2);
                    Assert.AreEqual(District.Farm, world.DistrictAt(g));
                    for (int i = 0; i < BarrelRace.Barrels; i++)
                    {
                        var b = BarrelRace.BarrelAt(g, dir, i);
                        Assert.AreEqual(District.Farm, world.DistrictAt(b));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(b)));
                        Assert.IsFalse(World.IsBlocked(b, BarrelRace.Zone), "room to go round it");
                    }
                    var middle = g + dir * (BarrelRace.LastRow * 0.6f);
                    Assert.IsTrue(BarrelRace.Place(world, seed, world.SpawnPosition, new[] { middle }, null, out var other, out _));
                    Assert.Greater(Vector3.Distance(g, other), 10f, "somewhere else when told to keep off this spot");
                    Assert.IsTrue(BarrelRace.Place(world, seed, world.SpawnPosition, null, new[] { middle }, out var third, out _));
                    Assert.Greater(Vector3.Distance(middle, third), BarrelRace.CowsClear - 20f, "not in a field with cattle in it");
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void DuckCrossing_GoodDriversWaitAndFarmersAreNotPaid()
        {
            // They follow the mother in a line: each a gap behind the one in front, none before the start or past the end.
            Assert.AreEqual(5f, DuckCrossing.Walked(5f, 0), 0.001f);
            Assert.AreEqual(5f - 2 * DuckCrossing.Gap, DuckCrossing.Walked(5f, 2), 0.001f);
            Assert.AreEqual(0f, DuckCrossing.Walked(1f, 3), 0.001f);
            Assert.AreEqual(DuckCrossing.Out * 2f, DuckCrossing.Walked(100f, 5), 0.001f);
            // On the verge at either end, on the road between.
            Assert.IsFalse(DuckCrossing.OnRoad(0f));
            Assert.IsTrue(DuckCrossing.OnRoad(DuckCrossing.Out));
            Assert.IsFalse(DuckCrossing.OnRoad(DuckCrossing.Out * 2f));
            Assert.Greater(DuckCrossing.Interval, DuckCrossing.CrossingTime, "they are over before they set off again");
            // Waiting: stopped on the street near the crossing - not driving, not far off, not parked on a lawn.
            Assert.IsTrue(DuckCrossing.Waiting(10f, 3f, 0f));
            Assert.IsFalse(DuckCrossing.Waiting(10f, 3f, 6f));
            Assert.IsFalse(DuckCrossing.Waiting(DuckCrossing.WaitRange + 2f, 3f, 0f));
            Assert.IsFalse(DuckCrossing.Waiting(10f, 14f, 0f));
            // A good driver waited, scared nobody, saw them over - and has been away since last being paid.
            Assert.IsTrue(DuckCrossing.GoodDriver(DuckCrossing.NeedWait + 1f, false, true, true));
            Assert.IsFalse(DuckCrossing.GoodDriver(1f, false, true, true), "barely stopped");
            Assert.IsFalse(DuckCrossing.GoodDriver(DuckCrossing.NeedWait + 1f, true, true, true), "made one take off");
            Assert.IsFalse(DuckCrossing.GoodDriver(DuckCrossing.NeedWait + 1f, false, false, true), "drove off before the last one was over");
            Assert.IsFalse(DuckCrossing.GoodDriver(DuckCrossing.NeedWait + 1f, false, true, false), "sat by the puddle since the last time");
            // Which street: suburb on both sides, the same for the same seed, both puddles on the verge.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(DuckCrossing.Place(world, seed, world.SpawnPosition, null, out var at, out var along), "seed " + seed);
                    Assert.IsTrue(DuckCrossing.Place(world, seed, world.SpawnPosition, null, out var at2, out var along2));
                    Assert.AreEqual(at, at2);
                    Assert.AreEqual(along, along2);
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(at)));
                    var side = Vector3.Cross(Vector3.up, along);
                    foreach (float k in new[] { -1f, 1f })
                    {
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(at + side * (k * DuckCrossing.Out))));
                        Assert.AreEqual(District.Suburb, world.DistrictAt(at + side * (k * 14f)));
                        Assert.IsFalse(World.IsBlocked(at + side * (k * DuckCrossing.Out), 2f));
                    }
                    Assert.IsTrue(DuckCrossing.Place(world, seed, world.SpawnPosition, new[] { at }, out var other, out _));
                    Assert.GreaterOrEqual(Vector3.Distance(at, other), DuckCrossing.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void BigWave_PaysForSecondsOnTheCrest()
        {
            // The wave: it rises, rolls its length at a steady speed, and sinks back.
            Assert.AreEqual(0f, BigWave.Travelled(0f), 0.001f);
            Assert.AreEqual(BigWave.Speed * 3f, BigWave.Travelled(3f), 0.001f);
            Assert.AreEqual(BigWave.Length, BigWave.Travelled(BigWave.Life + 5f), 0.001f);
            Assert.AreEqual(0f, BigWave.HeightAt(0f), 0.001f);
            Assert.AreEqual(1f, BigWave.HeightAt(BigWave.Life * 0.5f), 0.001f);
            Assert.AreEqual(0f, BigWave.HeightAt(BigWave.Life), 0.001f);
            Assert.Less(BigWave.HeightAt(BigWave.Rise * 0.5f), 1f);
            // On the crest: close to it front and back, and not off the end of it.
            Assert.IsTrue(BigWave.OnCrest(0f, 0f));
            Assert.IsTrue(BigWave.OnCrest(-BigWave.CrestHalf + 0.5f, 10f));
            Assert.IsFalse(BigWave.OnCrest(BigWave.CrestHalf + 0.5f, 0f));
            Assert.IsFalse(BigWave.OnCrest(0f, BigWave.Width * 0.5f + 1f));
            // The prize: nothing for a moment on it, so much a second after that, extra for riding it all the way in.
            Assert.AreEqual(0, BigWave.PrizeFor(BigWave.MinRide - 0.5f));
            Assert.AreEqual(BigWave.PerSecond * 5, BigWave.PrizeFor(5.7f));
            Assert.IsFalse(BigWave.IsAllTheWay(BigWave.Life * 0.5f));
            Assert.IsTrue(BigWave.IsAllTheWay(BigWave.Life * 0.9f));
            Assert.AreEqual(BigWave.PerSecond * BigWave.MostSeconds + BigWave.AllTheWay, BigWave.PrizeFor(BigWave.Life));
            Assert.Greater(BigWave.Interval, BigWave.Life, "one wave at a time");
            // Which stretch: open sea all along it and across its width, the same for the same seed.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(BigWave.Place(world, seed, null, out var from, out var dir), "seed " + seed);
                    Assert.IsTrue(BigWave.Place(world, seed, null, out var from2, out var dir2));
                    Assert.AreEqual(from, from2);
                    Assert.AreEqual(dir, dir2);
                    Assert.IsTrue(dir == Vector3.right || dir == Vector3.left);
                    for (float s = 0f; s <= BigWave.Length; s += 8f)
                        foreach (float k in new[] { -1f, 0f, 1f })
                        {
                            var p = from + dir * s + Vector3.forward * (k * BigWave.Width * 0.5f);
                            Assert.IsTrue(world.IsBoatWater(p), "open water all the way");
                            Assert.IsFalse(world.UnderBridge(p));
                        }
                    var middle = from + dir * (BigWave.Length * 0.5f);
                    if (BigWave.Place(world, seed, new[] { middle }, out var other, out var otherDir))
                        Assert.Greater(Vector3.Distance(other + otherDir * (BigWave.Length * 0.5f), middle), 30f, "somewhere else when told to keep off this stretch");
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void ConveyorBelt_AgainstItFromTheFarEnd()
        {
            float half = ConveyorBelt.Length * 0.5f;
            // On the belt: within its length and its width.
            Assert.IsTrue(ConveyorBelt.OnBelt(0f, 0f));
            Assert.IsTrue(ConveyorBelt.OnBelt(half - 0.5f, ConveyorBelt.Width * 0.5f - 0.2f));
            Assert.IsFalse(ConveyorBelt.OnBelt(half + 1f, 0f));
            Assert.IsFalse(ConveyorBelt.OnBelt(0f, ConveyorBelt.Width * 0.5f + 0.5f));
            // A run against it begins only at the end the belt runs to, going against it.
            Assert.IsTrue(ConveyorBelt.Begins(half - 1f, 0f, -8f));
            Assert.IsFalse(ConveyorBelt.Begins(half - 1f, 0f, 8f), "going with it");
            Assert.IsFalse(ConveyorBelt.Begins(0f, 0f, -8f), "joined half-way along");
            Assert.IsFalse(ConveyorBelt.Begins(half - 1f, ConveyorBelt.Width, -8f), "beside it");
            // ...and ends at the end it comes from.
            Assert.IsFalse(ConveyorBelt.Finished(0f));
            Assert.IsTrue(ConveyorBelt.Finished(-half + 1f));
            // The slats: evenly spaced, always on the belt, moving the way it runs and coming round again.
            for (int k = 0; k < ConveyorBelt.Slats; k++)
                foreach (float rolled in new[] { 0f, 3.3f, 17f, ConveyorBelt.Length - 0.1f })
                    Assert.That(ConveyorBelt.SlatAt(k, rolled), Is.InRange(-half, half));
            Assert.AreEqual(ConveyorBelt.SlatAt(3, 0f) + 1f, ConveyorBelt.SlatAt(3, 1f), 0.001f);
            Assert.AreEqual(ConveyorBelt.SlatAt(3, 0f), ConveyorBelt.SlatAt(3, ConveyorBelt.Length), 0.001f);
            Assert.Greater(ConveyorBelt.Push, ConveyorBelt.PolicePush * 0.5f);
            // Which street: industrial on both sides, the whole belt on the road, the same for the same seed.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(ConveyorBelt.Place(world, seed, world.SpawnPosition, null, out var at, out var dir), "seed " + seed);
                    Assert.IsTrue(ConveyorBelt.Place(world, seed, world.SpawnPosition, null, out var at2, out var dir2));
                    Assert.AreEqual(at, at2);
                    Assert.AreEqual(dir, dir2);
                    var side = Vector3.Cross(Vector3.up, dir);
                    foreach (float s in new[] { -half, 0f, half })
                        foreach (float k in new[] { -1f, 1f })
                        {
                            var p = at + dir * s + side * (k * ConveyorBelt.Width * 0.5f);
                            Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(p)), "all of it on the road");
                            Assert.IsFalse(world.IsBridge(World.TileOf(p)));
                        }
                    Assert.IsTrue(ConveyorBelt.HasRunUp(world, at, dir), "a straight run-up to the end a run against it starts from");
                    for (float s = half; s <= half + ConveyorBelt.RunUp; s += 8f)
                        Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(at + dir * s)));
                    Assert.AreEqual(District.Industrial, world.DistrictAt(at + side * 24f));
                    Assert.AreEqual(District.Industrial, world.DistrictAt(at - side * 24f));
                    if (ConveyorBelt.Place(world, seed, world.SpawnPosition, new[] { at }, out var other, out _))
                        Assert.Greater(Vector3.Distance(at, other), ConveyorBelt.KeepClear - ConveyorBelt.Aside * 2f, "another street when told to keep off this one");
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void Pinwheels_SpinInTheWindOfAFastCarGoingBy()
        {
            // A fast car close by sets one spinning; a slow one, or one on the far side of the street, does not.
            Assert.IsTrue(Pinwheels.Catches(5f, 25f));
            Assert.IsFalse(Pinwheels.Catches(5f, Pinwheels.MinSpeed - 2f));
            Assert.IsFalse(Pinwheels.Catches(Pinwheels.Wind + 1f, 30f));
            // (The lanes on its own side of the street are near enough; the lanes on the other side are not.)
            Assert.IsTrue(Pinwheels.Catches(Pinwheels.Out - 1.8f, 20f));
            Assert.IsFalse(Pinwheels.Catches(Pinwheels.Out + 1.8f, 20f));
            // Faster car, faster spin - up to a limit; and it runs down afterwards.
            Assert.Less(Pinwheels.SpinFor(15f), Pinwheels.SpinFor(25f));
            Assert.AreEqual(Pinwheels.TopSpin, Pinwheels.SpinFor(80f), 0.01f);
            Assert.GreaterOrEqual(Pinwheels.SpinFor(Pinwheels.MinSpeed), Pinwheels.Spinning, "any car fast enough to catch one sets it properly spinning");
            Assert.Less(Pinwheels.RunDown(1000f, 2f), 1000f);
            Assert.Less(Pinwheels.RunDown(1000f, 20f), Pinwheels.Spinning);
            // One pass: a car at the least speed is past the whole row while the first is still spinning.
            float passTime = (Pinwheels.Count - 1) * Pinwheels.Gap / Pinwheels.MinSpeed;
            Assert.Less(passTime, Pinwheels.Window);
            Assert.GreaterOrEqual(Pinwheels.RunDown(Pinwheels.SpinFor(Pinwheels.MinSpeed), passTime), Pinwheels.Spinning);
            Assert.IsTrue(Pinwheels.OnePass(new[] { 10f, 10.5f, 11f, 11.5f, 12f, 12.5f }, 12.5f));
            Assert.IsFalse(Pinwheels.OnePass(new[] { 2f, 10.5f, 11f, 11.5f, 12f, 12.5f }, 12.5f), "one of them was set going long ago");
            // Which street: suburb, the whole row on the verge in a line along the street, the same for the same seed.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(Pinwheels.Place(world, seed, world.SpawnPosition, null, out var at, out var along, out var side), "seed " + seed);
                    Assert.IsTrue(Pinwheels.Place(world, seed, world.SpawnPosition, null, out var at2, out var along2, out var side2));
                    Assert.AreEqual(at, at2);
                    Assert.AreEqual(along, along2);
                    Assert.AreEqual(side, side2);
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(at)));
                    for (int i = 0; i < Pinwheels.Count; i++)
                    {
                        var p = Pinwheels.SpotAt(at, along, side, i);
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(p)), "on the verge");
                        Assert.AreEqual(District.Suburb, world.DistrictAt(p));
                        Assert.IsFalse(World.IsBlocked(p, 1.2f));
                        Assert.AreEqual(Pinwheels.Out, Mathf.Abs(Vector3.Dot(p - at, side)), 0.01f);
                    }
                    Assert.IsTrue(Pinwheels.Place(world, seed, world.SpawnPosition, new[] { at }, out var other, out _, out _));
                    Assert.GreaterOrEqual(Vector3.Distance(at, other), Pinwheels.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void ToyCarTower_CapsulesHoldSomethingUseful()
        {
            // What is in a capsule: points, nitro or a repair - each of them some of the time.
            int points = 0, nitro = 0, repair = 0;
            for (int roll = 0; roll < 100; roll++)
            {
                var p = ToyCarTower.PrizeFor(roll);
                if (p == ToyCarTower.Prize.Points) points++;
                else if (p == ToyCarTower.Prize.Nitro) nitro++;
                else repair++;
            }
            Assert.AreEqual(40, points);
            Assert.AreEqual(30, nitro);
            Assert.AreEqual(30, repair);
            // A repair for a car with nothing wrong, or nitro for a full tank, turns into points; otherwise it is what it is.
            Assert.AreEqual(ToyCarTower.Prize.Points, ToyCarTower.Useful(ToyCarTower.Prize.Repair, false, false));
            Assert.AreEqual(ToyCarTower.Prize.Repair, ToyCarTower.Useful(ToyCarTower.Prize.Repair, true, true));
            Assert.AreEqual(ToyCarTower.Prize.Points, ToyCarTower.Useful(ToyCarTower.Prize.Nitro, true, true));
            Assert.AreEqual(ToyCarTower.Prize.Nitro, ToyCarTower.Useful(ToyCarTower.Prize.Nitro, false, false));
            Assert.AreEqual(ToyCarTower.Prize.Points, ToyCarTower.Useful(ToyCarTower.Prize.Points, true, false));
            // The capsule rolls out and is gone before the tower has restocked.
            Assert.AreEqual(0f, ToyCarTower.RolledAt(0f), 0.001f);
            Assert.AreEqual(1f, ToyCarTower.RolledAt(ToyCarTower.RollTime + 1f), 0.001f);
            Assert.Less(ToyCarTower.RollTime, ToyCarTower.Restocks);
            // Where it stands: a downtown pavement, facing the street and the camera, the same for the same seed, far from the fruit machine.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(ToyCarTower.Place(world, seed, world.SpawnPosition, null, null, out var at, out var front), "seed " + seed);
                    Assert.IsTrue(ToyCarTower.Place(world, seed, world.SpawnPosition, null, null, out var at2, out var front2));
                    Assert.AreEqual(at, at2);
                    Assert.AreEqual(front, front2);
                    Assert.AreEqual(District.Downtown, world.DistrictAt(at));
                    Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(at)));
                    Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(at + front * ToyCarTower.Out)), "it faces the street");
                    Assert.IsTrue(front == Vector3.back || front == Vector3.left, "and the camera");
                    Assert.IsFalse(World.IsBlocked(at, ToyCarTower.Width * 0.5f));
                    Assert.IsTrue(FruitMachine.Place(world, seed, world.SpawnPosition, null, out var fruit, out _));
                    if (ToyCarTower.Place(world, seed, world.SpawnPosition, new[] { fruit }, new[] { fruit }, out var away, out _))
                        Assert.GreaterOrEqual(Vector3.Distance(away, fruit), ToyCarTower.Apart);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void TugOfWar_TheTeamHeavesAndHeavyVehiclesAreHardToHold()
        {
            // The team: a steady pull, and a harder heave in rhythm.
            Assert.AreEqual(TugOfWar.HoldPull, TugOfWar.PullAt(0.1f), 0.001f, "it begins with a hold");
            Assert.AreEqual(TugOfWar.HeavePull, TugOfWar.PullAt(TugOfWar.HeaveEvery - 0.1f), 0.001f);
            Assert.AreEqual(TugOfWar.HoldPull, TugOfWar.PullAt(TugOfWar.HeaveEvery + 0.1f), 0.001f);
            Assert.IsTrue(TugOfWar.Heaving(TugOfWar.HeaveEvery * 2f - 0.05f));
            Assert.Greater(TugOfWar.HeavePull, 34f, "a heave is more than an ordinary engine pulls");
            Assert.Less(TugOfWar.HoldPull, 34f, "between heaves an ordinary car gains ground");
            // A heavy vehicle is hard for them to hold, a light one easy; an ordinary car is the measure.
            Assert.AreEqual(TugOfWar.HoldPull, TugOfWar.PullOn(TugOfWar.HoldPull, TugOfWar.OrdinaryCar), 0.001f);
            Assert.Less(TugOfWar.PullOn(TugOfWar.HoldPull, 5f), TugOfWar.HoldPull * 0.6f);
            Assert.AreEqual(TugOfWar.HoldPull, TugOfWar.PullOn(TugOfWar.HoldPull, 1f), 0.001f, "a light car is no easier to hold than an ordinary one: every car can win");
            // The faster the car gets away, the harder they dig in; a car coming back to them is pulled less, never pushed.
            Assert.Greater(TugOfWar.Resisting(TugOfWar.HoldPull, 3f), TugOfWar.HoldPull);
            Assert.Less(TugOfWar.Resisting(TugOfWar.HoldPull, -2f), TugOfWar.HoldPull);
            Assert.AreEqual(0f, TugOfWar.Resisting(TugOfWar.HoldPull, -50f), 0.001f);
            // (An ordinary engine, 34 m/s2: it gains ground between heaves and loses some on each heave - but gains on the whole.)
            float hold = (34f - TugOfWar.HoldPull) / (0.6f + TugOfWar.Give), heave = (34f - TugOfWar.HeavePull) / (0.6f + TugOfWar.Give);
            Assert.Greater(hold, 0f);
            Assert.Less(heave, 0f);
            Assert.Greater(hold * (TugOfWar.HeaveEvery - TugOfWar.HeaveFor) + heave * TugOfWar.HeaveFor, 0.5f);
            // Who is winning: the car's distance from where the team stood, less the rope - as far as a win one way, a loss the other.
            Assert.AreEqual(0f, TugOfWar.GainFor(TugOfWar.Rope), 0.001f);
            Assert.AreEqual(3f, TugOfWar.GainFor(TugOfWar.Rope + 3f), 0.001f);
            Assert.AreEqual(TugOfWar.Win, TugOfWar.GainFor(TugOfWar.Rope + 30f), 0.001f);
            Assert.AreEqual(-TugOfWar.Lose, TugOfWar.GainFor(0f), 0.001f);
            // Hooking on: over the ring, going away from the team.
            Assert.IsTrue(TugOfWar.Hooks(1f, 10f));
            Assert.IsFalse(TugOfWar.Hooks(1f, -10f), "towards the team");
            Assert.IsFalse(TugOfWar.Hooks(1f, 1f), "barely moving");
            Assert.IsFalse(TugOfWar.Hooks(TugOfWar.HookRadius + 1f, 10f), "wide of the ring");
            // The taut rope: a point beside the middle of it is near it; one beyond its end, or well to the side, is not.
            var a = new Vector3(0f, 1f, 0f);
            var b = new Vector3(10f, 0.5f, 0f);
            Assert.AreEqual(1f, TugOfWar.FromRope(a, b, new Vector3(5f, 0f, 1f)), 0.001f);
            Assert.AreEqual(4f, TugOfWar.FromRope(a, b, new Vector3(14f, 0f, 0f)), 0.001f);
            Assert.AreEqual(3f, TugOfWar.FromRope(a, b, new Vector3(2f, 0f, -3f)), 0.001f);
            // Where: in a park, the team, the rope and the pull all on the grass, the same for the same seed.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(TugOfWar.Place(world, seed, null, out var home, out var axis), "seed " + seed);
                    Assert.IsTrue(TugOfWar.Place(world, seed, null, out var home2, out var axis2));
                    Assert.AreEqual(home, home2);
                    Assert.AreEqual(axis, axis2);
                    for (float s = -TugOfWar.Spacing * TugOfWar.Team; s <= TugOfWar.Stretch; s += 2f)
                    {
                        Assert.AreEqual(District.Park, world.DistrictAt(home + axis * s));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(home + axis * s)), "all on the grass");
                        Assert.IsFalse(World.IsBlocked(home + axis * s, 2.5f));
                    }
                    Assert.IsTrue(TugOfWar.Place(world, seed, new[] { home + axis * 8f }, out var other, out _));
                    Assert.Greater(Vector3.Distance(home, other), 10f, "somewhere else when told to keep off this stretch");
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void SteppingStones_InOrderUpTheScale()
        {
            // The line: seven stones, each a gap on from the last, bending out and back - not straight, and no two rings touching.
            var spots = SteppingStones.Layout(new Vector3(100f, 0f, 50f), 90f, false);
            Assert.AreEqual(SteppingStones.Stones, spots.Length);
            for (int i = 1; i < spots.Length; i++)
                Assert.AreEqual(SteppingStones.Gap, Vector3.Distance(spots[i - 1], spots[i]), 0.01f);
            for (int i = 0; i < spots.Length; i++)
                for (int j = i + 1; j < spots.Length; j++)
                    Assert.Greater(Vector3.Distance(spots[i], spots[j]), SteppingStones.Reach * 2f, "one stone at a time");
            float straight = Vector3.Distance(spots[0], spots[spots.Length - 1]);
            Assert.Less(straight, SteppingStones.Gap * (SteppingStones.Stones - 1) - 2f, "it bends");
            var mid = (spots[0] + spots[spots.Length - 1]) * 0.5f;
            Assert.Greater(Vector3.Distance(spots[spots.Length / 2], mid), SteppingStones.Reach * 2f, "the middle stone is well off the straight line between the ends");
            var mirror = SteppingStones.Layout(new Vector3(100f, 0f, 50f), 90f, true);
            Assert.AreEqual(spots[3].x, mirror[3].x, 0.01f);
            Assert.AreEqual(spots[3].z - 50f, -(mirror[3].z - 50f), 0.01f, "the other way is the mirror image");
            // The notes go up a scale.
            for (int n = 1; n < SteppingStones.Stones; n++)
                Assert.Greater(SteppingStones.NoteOf(n), SteppingStones.NoteOf(n - 1));
            Assert.AreEqual(1f, SteppingStones.NoteOf(0), 0.001f);
            // In order: the next one counts, one taken already is nothing, one skipped ahead to is a miss.
            Assert.AreEqual(1, SteppingStones.Judge(0, 0));
            Assert.AreEqual(1, SteppingStones.Judge(3, 3));
            Assert.AreEqual(0, SteppingStones.Judge(1, 3));
            Assert.AreEqual(-1, SteppingStones.Judge(5, 3));
            // Where: open sea under every stone, the same for the same seed.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(SteppingStones.Place(world, seed, null, out var start, out float heading, out bool left), "seed " + seed);
                    Assert.IsTrue(SteppingStones.Place(world, seed, null, out var start2, out float heading2, out bool left2));
                    Assert.AreEqual(start, start2);
                    Assert.AreEqual(heading, heading2);
                    Assert.AreEqual(left, left2);
                    foreach (var p in SteppingStones.Layout(start, heading, left))
                    {
                        Assert.IsTrue(world.IsBoatWater(p, 5f), "open water round every stone");
                        Assert.IsFalse(world.UnderBridge(p));
                    }
                    var middle = SteppingStones.Layout(start, heading, left)[SteppingStones.Stones / 2];
                    if (SteppingStones.Place(world, seed, new[] { middle }, out var other, out float otherHeading, out bool otherLeft))
                        foreach (var p in SteppingStones.Layout(other, otherHeading, otherLeft))
                            Assert.GreaterOrEqual(Vector3.Distance(p, middle), SteppingStones.FromOthers);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void SkittleAlley_TenInATriangleAndAStrikePaysMost()
        {
            // The skittles: ten, in rows of one, two, three and four, no two closer than a skittle apart, the head pin nearest the tumbleweed.
            var head = new Vector3(40f, 0f, 60f);
            var dir = Vector3.forward;
            var spots = new Vector3[SkittleAlley.Pins];
            for (int i = 0; i < SkittleAlley.Pins; i++)
                spots[i] = SkittleAlley.PinAt(head, dir, i);
            Assert.AreEqual(head, spots[0]);
            for (int i = 0; i < SkittleAlley.Pins; i++)
            {
                Assert.GreaterOrEqual(Vector3.Dot(spots[i] - head, dir), -0.001f, "none in front of the head pin");
                Assert.LessOrEqual(Mathf.Abs(spots[i].x - head.x), SkittleAlley.PinGap * 1.5f + 0.01f);
                for (int j = i + 1; j < SkittleAlley.Pins; j++)
                    Assert.GreaterOrEqual(Vector3.Distance(spots[i], spots[j]), SkittleAlley.PinGap - 0.01f);
            }
            Assert.AreEqual(spots[1].z, spots[2].z, 0.001f);
            Assert.AreEqual(spots[6].z, spots[9].z, 0.001f);
            Assert.AreEqual(-(spots[6].x - head.x), spots[9].x - head.x, 0.001f, "the back row is square across the lane");
            // The tumbleweed goes a little faster than the car that hit it, up to a limit.
            Assert.Greater(SkittleAlley.RollSpeed(20f), 20f);
            Assert.AreEqual(SkittleAlley.MaxRoll, SkittleAlley.RollSpeed(80f), 0.001f);
            // Touching a skittle; and which skittles a falling one can take with it: close ones, in the way it falls.
            Assert.IsTrue(SkittleAlley.Hits(1.5f));
            Assert.IsFalse(SkittleAlley.Hits(SkittleAlley.BallRadius + SkittleAlley.PinRadius + 0.2f));
            Assert.IsTrue(SkittleAlley.InTheWay(spots[1] - spots[0], dir), "the head pin, falling straight back, can take the second row");
            Assert.IsTrue(SkittleAlley.InTheWay(spots[2] - spots[0], dir));
            Assert.IsFalse(SkittleAlley.InTheWay(spots[0] - spots[1], dir), "not the one in front of it");
            Assert.IsFalse(SkittleAlley.InTheWay(spots[2] - spots[1], dir), "nor the one beside it");
            Assert.IsFalse(SkittleAlley.InTheWay(spots[9] - spots[0], dir), "nor one right across the triangle");
            // A straight roll down the middle touches six of them itself; the other four have to be taken by falling skittles.
            int touched = 0;
            foreach (var p in spots)
                if (SkittleAlley.Hits(Mathf.Abs(p.x - head.x)))
                    touched++;
            Assert.AreEqual(6, touched);
            // The prize: so much a skittle, and a strike pays most.
            Assert.AreEqual(0, SkittleAlley.PrizeFor(0));
            Assert.AreEqual(SkittleAlley.PerPin * 7, SkittleAlley.PrizeFor(7));
            Assert.Greater(SkittleAlley.PrizeFor(SkittleAlley.Pins), SkittleAlley.PrizeFor(SkittleAlley.Pins - 1));
            // Where: a block of desert, the mark and every skittle on open sand, the same for the same seed.
            foreach (int seed in new[] { 4242, 7 })
            {
                var go = new GameObject("TestWorld");
                try
                {
                    var world = go.AddComponent<World>();
                    world.Generate(seed);
                    Assert.IsTrue(SkittleAlley.Place(world, seed, world.SpawnPosition, null, out var centre, out var way), "seed " + seed);
                    Assert.IsTrue(SkittleAlley.Place(world, seed, world.SpawnPosition, null, out var centre2, out var way2));
                    Assert.AreEqual(centre, centre2);
                    Assert.AreEqual(way, way2);
                    var mark = centre - way * SkittleAlley.BallBack;
                    Assert.AreEqual(District.Desert, world.DistrictAt(mark));
                    Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(mark)));
                    Assert.IsFalse(World.IsBlocked(mark, 3f));
                    for (int i = 0; i < SkittleAlley.Pins; i++)
                    {
                        var p = SkittleAlley.PinAt(centre + way * SkittleAlley.HeadPin, way, i);
                        Assert.AreEqual(District.Desert, world.DistrictAt(p));
                        Assert.AreEqual(Tile.Lot, world.TileAt(World.TileOf(p)));
                        Assert.IsFalse(World.IsBlocked(p, 1.5f));
                    }
                    Assert.IsTrue(SkittleAlley.Place(world, seed, world.SpawnPosition, new[] { centre }, out var other, out _));
                    Assert.GreaterOrEqual(Vector3.Distance(centre, other), SkittleAlley.KeepClear);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void SpeedZones_MedalsBySpeed()
        {
            Assert.AreEqual(0, SpeedZones.Medal(SpeedZones.BronzeKmh - 1));
            Assert.AreEqual(1, SpeedZones.Medal(SpeedZones.BronzeKmh));
            Assert.AreEqual(2, SpeedZones.Medal(SpeedZones.SilverKmh));
            Assert.AreEqual(3, SpeedZones.Medal(SpeedZones.GoldKmh + 30));
            // A car at its normal top speed (36 units/s, 198 km/h) can make silver; gold needs nitro (45 units/s).
            Assert.AreEqual(2, SpeedZones.Medal(SpeedZones.AverageKmh(SpeedZones.ZoneLength / 36f)));
            Assert.AreEqual(3, SpeedZones.Medal(SpeedZones.AverageKmh(SpeedZones.ZoneLength / 45f)));
            Assert.AreEqual(0f, SpeedZones.AverageKmh(0f));
            Assert.Less(SpeedZones.Bonus[1], SpeedZones.Bonus[3]);
        }

        [Test]
        public void Nitro_IsABurst_NotASecondEngine()
        {
            // The user found nitro "too OP": it must stay a short burst that can't be held most of the time.
            Assert.AreEqual(3f, PlayerCar.NitroDuration);                    // a full tank is 3 s
            Assert.GreaterOrEqual(PlayerCar.NitroRegenDelay, 1f);            // no instant refill after letting go
            Assert.That(PlayerCar.NitroMinToStart, Is.InRange(0.1f, 0.3f));  // can't feather a nearly empty tank
            Assert.LessOrEqual(PlayerCar.NitroRegen, 0.05f);                 // 20+ s to refill by itself
            foreach (var skin in GameData.Skins)
            {
                Assert.LessOrEqual(skin.NitroRegen, 1.25f, skin.Name);
                Assert.LessOrEqual(skin.NitroDuration, 1.25f, skin.Name);
            }
        }

        [Test]
        public void DriverGrade_RisesWithStyle()
        {
            Assert.AreEqual("D", new RunStats().Grade);
            Assert.AreEqual("C", new RunStats { Seconds = 120f, MaxStars = 2 }.Grade);
            var wild = new RunStats { Wrecks = 20, NearMisses = 30, Jumps = 8, MaxStars = 10, Seconds = 300f, BestCombo = 6 };
            Assert.AreEqual("S", wild.Grade);
            var a = new RunStats { Wrecks = 5, MaxStars = 6, Seconds = 180f, NearMisses = 10, Jumps = 2 };
            Assert.Less(a.StylePoints, wild.StylePoints);
            Assert.That(a.Grade, Is.EqualTo("B").Or.EqualTo("A"));
        }

        [Test]
        public void Achievements_PayOnce()
        {
            var p = new Progress(new SaveData());
            p.Data.runs = 1;
            var first = p.CheckAchievements(null);
            Assert.IsTrue(first.Exists(a => a.Id == "first_run"));
            int cash = p.Data.cash;
            Assert.IsEmpty(p.CheckAchievements(null));
            Assert.AreEqual(cash, p.Data.cash);
        }

        // --- Game modes and the daily challenge ---

        [Test]
        public void GameModes_TableIsValid()
        {
            GameData.ReloadCatalog();
            var problems = GameModes.Validate();
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void ClassicRules_MatchTheOldGame()
        {
            var c = GameModes.Get(GameMode.Classic);
            Assert.IsTrue(c.Police && c.Quests);
            Assert.AreEqual(1, c.StartStars);
            Assert.AreEqual(0f, c.TimeLimit);
            Assert.AreEqual(1f, c.HeatRate);
            Assert.AreEqual(1f, c.CashMultiplier);
            Assert.AreEqual(0, c.ExtraCoins);
            Assert.AreEqual(1234, c.ScoreOf(new RunStats(), 1234), "chase score is unchanged");
            var free = GameModes.Get(GameMode.FreeRoam);
            Assert.IsFalse(free.Police || free.Quests || free.HasMedals);
            Assert.IsTrue(free.KeepCashOnQuit);
        }

        [Test]
        public void ModeScores_ReadTheRightStat()
        {
            var run = new RunStats { Wrecks = 3, Smashed = 4, DriftPoints = 777 };
            Assert.AreEqual(340, GameModes.Get(GameMode.Wrecking).ScoreOf(run, 5));
            Assert.AreEqual(777, GameModes.Get(GameMode.DriftKing).ScoreOf(run, 5));
            Assert.AreEqual(0, GameModes.Get(GameMode.Wrecking).ScoreOf(null, 5));
        }

        [Test]
        public void Medals_HaveTheRightThresholds()
        {
            var b = GameModes.Get(GameMode.Blitz);
            Assert.AreEqual(0, b.MedalFor(b.Bronze - 1));
            Assert.AreEqual(1, b.MedalFor(b.Bronze));
            Assert.AreEqual(2, b.MedalFor(b.Silver));
            Assert.AreEqual(3, b.MedalFor(b.Gold + 1000));
            Assert.AreEqual(0, GameModes.Get(GameMode.FreeRoam).MedalFor(999999));
        }

        [Test]
        public void ModeMedals_PayEachTierOnce_AndKeepTheBest()
        {
            var p = new Progress(new SaveData());
            var w = GameModes.Get(GameMode.Wrecking);
            var (medal, paid) = p.RecordModeScore(w, w.Gold);
            Assert.AreEqual(3, medal);
            Assert.AreEqual(150 + 300 + 600, paid);
            Assert.AreEqual(1050, p.Data.cash);
            Assert.AreEqual(0, p.RecordModeScore(w, w.Gold).paid, "no second payout");
            p.RecordModeScore(w, 10);
            Assert.AreEqual(w.Gold, p.BestFor(w), "a worse run keeps the best");
            Assert.AreEqual(3, p.MedalOf(w));
        }

        [Test]
        public void ClassicMedals_UseBestScore_AndPayRetroactively()
        {
            var c = GameModes.Get(GameMode.Classic);
            // Paid as soon as the old save loads, without playing a Classic run first.
            var p = new Progress(new SaveData { bestScore = c.Silver });
            Assert.AreEqual(2, p.MedalOf(c));
            Assert.AreEqual(450, p.Data.cash, "bronze + silver for the old best");
            var (medal, paid) = p.RecordModeScore(c, 100);
            Assert.AreEqual(2, medal);
            Assert.AreEqual(0, paid, "never paid twice");
            Assert.AreEqual(c.Silver, p.Data.bestScore);
        }

        [Test]
        public void TimedRuns_DoNotSetTheSurvivalRecord()
        {
            var p = new Progress(new SaveData());
            p.RecordRun(new RunStats { Seconds = 90 }, 0, chase: false);
            Assert.AreEqual(0f, p.Data.bestTime);
            p.RecordRun(new RunStats { Seconds = 30 }, 0);
            Assert.AreEqual(30f, p.Data.bestTime);
        }

        [Test]
        public void DailyChallenge_IsTheSameAllDay()
        {
            var a = DailyChallenge.For(new System.DateTime(2026, 12, 3, 8, 0, 0));
            var b = DailyChallenge.For(new System.DateTime(2026, 12, 3, 23, 59, 0));
            Assert.AreEqual(a.Mode, b.Mode);
            Assert.AreEqual(a.VehicleId, b.VehicleId);
            Assert.AreEqual(a.Modifier, b.Modifier);
            Assert.AreEqual(a.WorldSeed, b.WorldSeed);
            Assert.AreEqual(a.Target, b.Target);
            Assert.AreEqual("2026-12-03", a.Date);
            Assert.AreEqual("2026-12-02", a.PreviousDate);
        }

        [Test]
        public void DailyChallenge_FollowsTheRulesForAYear()
        {
            GameData.ReloadCatalog();
            var modes = new System.Collections.Generic.HashSet<GameMode>();
            var cars = new System.Collections.Generic.HashSet<string>();
            var mods = new System.Collections.Generic.HashSet<DailyModifier>();
            var day = new System.DateTime(2027, 1, 1);
            for (int i = 0; i < 365; i++, day = day.AddDays(1))
            {
                var c = DailyChallenge.For(day);
                Assert.AreNotEqual(GameMode.FreeRoam, c.Mode);
                Assert.IsFalse(c.Vehicle.MapOnly, $"{c.Date}: map-only car {c.VehicleId}");
                Assert.AreEqual(c.VehicleId, c.Vehicle.Id, $"{c.Date}: unknown car");
                if (c.Mode == GameMode.Wrecking)
                    Assert.IsTrue(c.Vehicle.Bulldozer || c.Vehicle.Crusher || c.Vehicle.Ability != AbilityType.None, $"{c.Date}: no way to wreck police in {c.VehicleId}");
                if (!c.Rules.Police)
                    Assert.AreNotEqual(DailyModifier.HotStart, c.Modifier);
                Assert.Greater(c.Target, 0);
                Assert.IsFalse(string.IsNullOrEmpty(c.Describe()));
                if (i < 60)
                {
                    modes.Add(c.Mode);
                    cars.Add(c.VehicleId);
                    mods.Add(c.Modifier);
                }
            }
            Assert.GreaterOrEqual(modes.Count, 4, "variety of modes");
            Assert.GreaterOrEqual(cars.Count, 6, "variety of cars");
            Assert.GreaterOrEqual(mods.Count, 5, "variety of twists");
        }

        [Test]
        public void DailyChallenge_PaysOncePerDay_AndBuildsAStreak()
        {
            var p = new Progress(new SaveData());
            var d1 = DailyChallenge.For(new System.DateTime(2027, 3, 1));
            var d2 = DailyChallenge.For(new System.DateTime(2027, 3, 2));
            var d4 = DailyChallenge.For(new System.DateTime(2027, 3, 4));
            Assert.AreEqual(0, p.RecordDaily(d1, d1.Target - 1), "below target");
            Assert.AreEqual(d1.Target - 1, p.Data.dailyBest);
            Assert.AreEqual(300, p.RecordDaily(d1, d1.Target));
            Assert.AreEqual(1, p.Data.dailyChallengeStreak);
            Assert.AreEqual(0, p.RecordDaily(d1, d1.Target * 2), "only once a day");
            Assert.AreEqual(350, p.RecordDaily(d2, d2.Target));
            Assert.AreEqual(2, p.Data.dailyChallengeStreak);
            Assert.AreEqual(300, p.RecordDaily(d4, d4.Target), "a missed day resets the streak");
            Assert.AreEqual(1, p.Data.dailyChallengeStreak);
            Assert.AreEqual(950, p.Data.cash);
        }

        [Test]
        public void DailyStreakOf7_GivesAFreeSpin_UsedBeforeCash()
        {
            var p = new Progress(new SaveData());
            var day = new System.DateTime(2027, 5, 1);
            for (int i = 0; i < 7; i++)
            {
                var c = DailyChallenge.For(day.AddDays(i));
                p.RecordDaily(c, c.Target);
            }
            Assert.AreEqual(7, p.Data.dailyChallengeStreak);
            Assert.AreEqual(1, p.Data.freeSpins);
            p.Data.cash = 0;
            Assert.IsNotNull(p.OpenCrate(), "the free spin works with no cash");
            Assert.AreEqual(0, p.Data.freeSpins);
            Assert.IsNull(p.OpenCrate(), "then it is back to paying");
            var regular = System.Array.Find(GameData.Achievements, a => a.Id == "daily_7");
            Assert.IsTrue(regular.Check(p.Data, null));
        }

        [Test]
        public void VersionTwoSave_LoadsWithModeFieldsAtDefaults()
        {
            Directory.CreateDirectory(_tempFolder);
            File.WriteAllText(Path.Combine(_tempFolder, "save.json"),
                "{\"version\":2,\"bestScore\":4100,\"cash\":300,\"ownedVehicles\":[\"racer\"],\"ownedSkins\":[\"blue\"],\"vehicle\":\"racer\",\"skin\":\"blue\",\"quests\":[],\"runs\":5,\"lastDaily\":\"2026-11-30\",\"dailyStreak\":3}");
            var loaded = SaveData.Load();
            Assert.AreEqual(SaveData.CurrentVersion, loaded.version);
            Assert.AreEqual(4100, loaded.bestScore);
            Assert.AreEqual(5, loaded.runs);
            Assert.AreEqual(3, loaded.dailyStreak);
            Assert.IsNotNull(loaded.modeBests);
            Assert.IsEmpty(loaded.modeBests);
            Assert.AreEqual("", loaded.dailyChallengeDate);
            Assert.AreEqual(0, loaded.freeSpins);
        }

        [Test]
        public void ModeBests_AndDaily_SurviveSaveAndLoad()
        {
            var p = new Progress(new SaveData());
            p.RecordModeScore(GameModes.Get(GameMode.Blitz), 3200);
            var c = DailyChallenge.For(new System.DateTime(2027, 2, 2));
            p.RecordDaily(c, c.Target);
            p.Data.Save();
            var loaded = new Progress(SaveData.Load());
            Assert.AreEqual(3200, loaded.BestFor(GameModes.Get(GameMode.Blitz)));
            Assert.AreEqual(2, loaded.MedalOf(GameModes.Get(GameMode.Blitz)));
            Assert.AreEqual("2027-02-02", loaded.Data.dailyChallengeDate);
            Assert.IsTrue(loaded.DailyChallengeDone(c));
        }

        // --- Characters ---

        [Test]
        public void EveryHatAndHairstyle_Builds()
        {
            foreach (HatKind hat in System.Enum.GetValues(typeof(HatKind)))
                foreach (HairStyle hair in System.Enum.GetValues(typeof(HairStyle)))
                {
                    var look = new CharacterLook { Hat = hat, HatColor = Color.red, Hair = hair, Glasses = true, Backpack = true };
                    var (body, leg, arm) = VoxelArt.Character(Color.blue, look: look);
                    Assert.Greater(body.Item1.vertexCount, 0, $"{hat}/{hair}");
                    Assert.Less(body.Item1.bounds.size.y, 2.2f, $"{hat}/{hair} is too tall");
                }
            var plain = VoxelArt.Character(Color.blue).body.Item1;
            var styled = VoxelArt.Character(Color.blue, look: new CharacterLook { Hat = HatKind.Cowboy }).body.Item1;
            Assert.AreNotSame(plain, styled, "different looks get different meshes");
        }

        [Test]
        public void EveryFootPower_IsOnASkin()
        {
            GameData.ReloadCatalog();
            foreach (FootPower p in System.Enum.GetValues(typeof(FootPower)))
                if (p != FootPower.None)
                    Assert.IsTrue(System.Array.Exists(GameData.Skins, s => s.Power == p), $"no skin has {p}");
            foreach (var s in GameData.Skins)
                if (s.Power != FootPower.None)
                    Assert.AreNotEqual(Rarity.Common, s.Rarity, $"{s.Id}: powers are for rare skins and up");
        }

        // --- Power-ups ---

        [Test]
        public void PowerUps_NeverRollAnEmpWithoutPolice()
        {
            var seen = new System.Collections.Generic.HashSet<PowerUpKind>();
            for (int i = 0; i < 2000; i++)
            {
                var k = PowerUps.Roll(police: false);
                Assert.AreNotEqual(PowerUpKind.Emp, k);
                Assert.AreNotEqual(PowerUpKind.Snowballs, k);
                seen.Add(PowerUps.Roll(police: true));
            }
            Assert.AreEqual(System.Enum.GetValues(typeof(PowerUpKind)).Length, seen.Count, "every prize turns up with police");
            foreach (PowerUpKind k in System.Enum.GetValues(typeof(PowerUpKind)))
                Assert.IsFalse(string.IsNullOrEmpty(PowerUps.Name(k)));
        }

        [Test]
        public void PaintShop_RepaintsOwnedCarsForCash()
        {
            GameData.ReloadCatalog();
            var p = new Progress(new SaveData { cash = 250 });
            var racer = GameData.Vehicle("racer");
            var muscle = GameData.Vehicle("muscle");
            Assert.IsNull(p.PaintFor(racer), "factory paint to start with");
            Assert.IsFalse(p.BuyPaint(muscle, Color.red), "only cars you own");
            Assert.IsTrue(p.BuyPaint(racer, Progress.ShopColors[2]));
            Assert.AreEqual(50, p.Data.cash);
            Assert.AreEqual(ColorUtility.ToHtmlStringRGB(Progress.ShopColors[2]), ColorUtility.ToHtmlStringRGB(p.PaintFor(racer).Value));
            Assert.IsFalse(p.BuyPaint(racer, Color.blue), "not enough cash");
            Assert.IsFalse(p.BuyFinish(racer, PaintFinish.Chrome), "not enough cash for a finish either");
            p.Data.cash = 100;
            Assert.IsTrue(p.BuyFinish(racer, PaintFinish.Chrome));
            Assert.AreEqual(PaintFinish.Chrome, p.FinishFor(racer));
            Assert.IsFalse(Progress.Paintable(GameData.Vehicle("cruiser")), "the police livery stays");
        }

        // --- Levels and mastery ---

        [Test]
        public void Xp_LevelsUp_AndPaysEachLevel()
        {
            var p = new Progress(new SaveData());
            int need = Progress.XpForLevel(1) + Progress.XpForLevel(2);
            var reached = p.AddXp(need + 7);
            CollectionAssert.AreEqual(new[] { 2, 3 }, reached);
            Assert.AreEqual(3, p.Data.level);
            Assert.AreEqual(7, p.Data.xp);
            Assert.AreEqual(Progress.LevelReward(2) + Progress.LevelReward(3), p.Data.cash);
            Assert.IsEmpty(p.AddXp(0));
            Assert.Greater(Progress.RunXp(new RunStats { Wrecks = 2 }, 800), Progress.RunXp(new RunStats(), 800));
        }

        [Test]
        public void EveryFifthLevel_GivesAFreeSpin()
        {
            var p = new Progress(new SaveData { level = 4 });
            p.AddXp(Progress.XpForLevel(4));
            Assert.AreEqual(5, p.Data.level);
            Assert.AreEqual(1, p.Data.freeSpins);
        }

        [Test]
        public void Mastery_PaysEachTierOnce_OnlyForGarageCars()
        {
            GameData.ReloadCatalog();
            var p = new Progress(new SaveData());
            var racer = GameData.Vehicle("racer");
            var (tier, paid) = p.AddMastery(racer, Progress.MasteryXp[1]);
            Assert.AreEqual(2, tier);
            Assert.AreEqual(Progress.MasteryRewards[0] + Progress.MasteryRewards[1], paid);
            Assert.AreEqual(0, p.AddMastery(racer, 1).paid, "no repeat payouts");
            p.AddMastery(racer, 100000);
            Assert.AreEqual(3, p.MasteryTier(racer), "gold is the top tier");
            var mapOnly = System.Array.Find(GameData.Vehicles, v => v.MapOnly);
            Assert.AreEqual(0, p.AddMastery(mapOnly, 5000).paid, "map vehicles have no mastery");
            Assert.AreEqual(20, Progress.MasteryXpFor(1000f, 0));
            Assert.AreEqual(30, Progress.MasteryXpFor(500f, 2));
        }

        [Test]
        public void Completion_StaysBetween0And100()
        {
            GameData.ReloadCatalog();
            var fresh = new Progress(new SaveData());
            Assert.GreaterOrEqual(fresh.CompletionPercent, 0);
            Assert.Less(fresh.CompletionPercent, 20);
            var full = new Progress(new SaveData());
            foreach (var v in GameData.Vehicles)
                if (!v.MapOnly)
                {
                    full.Data.ownedVehicles.Add(v.Id);
                    full.AddMastery(v, 100000);
                }
            foreach (var s in GameData.Skins)
                full.Data.ownedSkins.Add(s.Id);
            foreach (var a in GameData.Achievements)
                full.Data.achievements.Add(a.Id);
            foreach (var m in GameModes.All)
                if (m.HasMedals)
                    full.RecordModeScore(m, m.Gold);
            Assert.AreEqual(100, full.CompletionPercent);
        }

        [Test]
        public void VersionThreeSave_LoadsAtLevelOne()
        {
            Directory.CreateDirectory(_tempFolder);
            File.WriteAllText(Path.Combine(_tempFolder, "save.json"),
                "{\"version\":3,\"bestScore\":10,\"cash\":50,\"ownedVehicles\":[\"racer\"],\"ownedSkins\":[\"blue\"],\"vehicle\":\"racer\",\"skin\":\"blue\",\"quests\":[],\"modeBests\":[]}");
            var loaded = SaveData.Load();
            Assert.AreEqual(4, loaded.version);
            Assert.AreEqual(1, loaded.level);
            Assert.AreEqual(0, loaded.xp);
            Assert.IsNotNull(loaded.mastery);
            Assert.AreEqual(50, loaded.cash);
        }

        // --- World and police ---

        [Test]
        public void World_GeneratesPlayableMap()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(12345);
                var spawn = world.SpawnPosition;
                Assert.AreEqual(Tile.Road, world.TileAt(World.TileOf(spawn)), "spawn must be on a road");
                Assert.AreEqual(Surface.Asphalt, world.SurfaceAt(spawn));
                Assert.IsFalse(world.IsWater(spawn));
                Assert.IsNotNull(world.RandomRoadPositionNear(spawn, 40f, 80f));
                var path = world.FindPath(spawn, spawn + new Vector3(World.TileSize * World.Block * 2f, 0f, 0f));
                Assert.Greater(path.Count, 0, "police must be able to path across the map");
                var map = world.BuildMapTexture();
                Assert.AreEqual(Mathf.CeilToInt(World.MapSize / World.MapUnitsPerPixel), map.width);
                Object.DestroyImmediate(map);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Pedestrians_SpawnOnTownSidewalks()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(4242);
                Physics.SyncTransforms();
                int found = 0;
                for (int i = 0; i < 40; i++)
                {
                    var spot = Pedestrian.RandomSidewalkSpot(world, world.SpawnPosition, 10f, 150f);
                    if (spot == null)
                        continue;
                    found++;
                    var p = spot.Value.pos;
                    var d = world.DistrictAt(p);
                    Assert.IsTrue(d is District.Downtown or District.Suburb or District.Park, $"town only, got {d}");
                    Assert.AreNotEqual(Tile.Road, world.TileAt(World.TileOf(p)), "on the sidewalk, not the road");
                    Assert.IsFalse(world.IsWater(p));
                    var c = World.BlockCenter(spot.Value.block.x, spot.Value.block.y);
                    float edge = Mathf.Max(Mathf.Abs(p.x - c.x), Mathf.Abs(p.z - c.z));
                    Assert.AreEqual(World.Lot / 2f - Pedestrian.PathInset, edge, 0.01f, "on the block's sidewalk loop");
                }
                Assert.Greater(found, 20, "the town centre has room for people");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void World_HasAnIndustrialHarbourAndAnAirport()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(9001);
                int industrial = 0;
                for (int by = 0; by < World.BlocksPerSide; by++)
                    for (int bx = 0; bx < World.BlocksPerSide; bx++)
                        if (world.DistrictAt(World.BlockCenter(bx, by)) == District.Industrial)
                        {
                            industrial++;
                            Assert.Less(by, World.SeaRows + 2, "industry sits along the coast");
                            Assert.AreEqual(Surface.Pavement, world.SurfaceAt(World.BlockCenter(bx, by)));
                        }
                Assert.Greater(industrial, 2);
                var airport = world.AirportSpot;
                Assert.IsNotNull(airport, "every map has an airfield");
                Assert.IsTrue(world.IsAirport(airport.Value.pos));
                Assert.AreEqual(District.Desert, world.DistrictAt(airport.Value.pos));
                Assert.IsFalse(World.IsBlocked(airport.Value.pos, 2f), "the jet's spot on the runway is clear");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Railway_RunsAcrossTheMap_ClearOfBuildings()
        {
            var go = new GameObject("TestWorld");
            try
            {
                var world = go.AddComponent<World>();
                world.Generate(31337);
                Physics.SyncTransforms();
                Assert.IsTrue(world.HasRail, "every map has a railway");
                for (float x = 8f; x < World.MapSize - 8f; x += 6f)
                {
                    var p = new Vector3(x, 0f, world.RailZ);
                    Assert.IsFalse(Physics.CheckBox(p + Vector3.up * 1.5f, new Vector3(2.5f, 1f, 1.8f), Quaternion.identity, Layers.WallMask, QueryTriggerInteraction.Ignore),
                        $"something solid on the tracks at x={x}");
                }
                foreach (var car in world.ParkedCars)
                    Assert.IsFalse(world.NearRail(car.pos, 2f), "no cars parked on the tracks");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Police_NeedLineOfSight()
        {
            var worldGo = new GameObject("TestWorld");
            var copGo = new GameObject("Cop");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var world = worldGo.AddComponent<World>();
                world.Generate(777);
                PoliceCar.ResetPursuit();
                var origin = new Vector3(-500f, 0f, -500f);        // empty ground off the map
                var cop = copGo.AddComponent<PoliceCar>();
                cop.Setup(PursuitUnit.Police, () => null, world, 1f);
                cop.Teleport(origin, Quaternion.identity);       // facing +Z
                Physics.SyncTransforms();

                Assert.IsTrue(cop.CanSeePlayer(origin + new Vector3(0f, 0f, 15f)), "close by: always noticed");
                Assert.IsTrue(cop.CanSeePlayer(origin + new Vector3(0f, 0f, 60f)), "ahead, in the view cone");
                Assert.IsFalse(cop.CanSeePlayer(origin + new Vector3(0f, 0f, -60f)), "behind and out of earshot");
                Assert.IsFalse(cop.CanSeePlayer(origin + new Vector3(0f, 0f, 120f)), "too far away");

                wall.transform.position = origin + new Vector3(0f, 1f, 45f);
                wall.transform.localScale = new Vector3(20f, 6f, 2f);
                Physics.SyncTransforms();
                Assert.IsFalse(cop.CanSeePlayer(origin + new Vector3(0f, 0f, 60f)), "a building blocks the view");

                PoliceCar.LoseTrack(null, 5f);
                Assert.IsFalse(cop.CanSeePlayer(origin + new Vector3(0f, 0f, 15f)), "blind while cloaked");
            }
            finally
            {
                PoliceCar.ResetPursuit();
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(copGo);
                Object.DestroyImmediate(worldGo);
            }
        }

        [Test]
        public void TimeTrial_ScoresCheckpointsAndTimeBonus()
        {
            var rules = GameModes.Get(GameMode.TimeTrial);
            Assert.AreEqual(ScoreKind.Checkpoints, rules.Kind);
            Assert.IsFalse(rules.Police);
            var run = new RunStats { Checkpoints = TimeTrial.Checkpoints, TrialBonus = 20 * TimeTrial.PointsPerSecondLeft };
            int score = rules.ScoreOf(run, 99999);
            Assert.AreEqual(TimeTrial.Checkpoints * TimeTrial.PointsPerCheckpoint + 2000, score);
            Assert.AreEqual(3, rules.MedalFor(score), "a clean course with 20 s to spare is gold");
            Assert.AreEqual(0, rules.MedalFor(rules.ScoreOf(new RunStats { Checkpoints = 4 }, 0)));
            CollectionAssert.IsEmpty(GameModes.Validate());
        }

        [Test]
        public void GoldenGnomes_PayAndMilestoneEveryTen()
        {
            var p = new Progress(new SaveData { cash = 0, gnomes = 8 });
            Assert.AreEqual((Gnomes.Reward, false), p.FindGnome());
            Assert.AreEqual((Gnomes.Reward + Gnomes.MilestoneReward, true), p.FindGnome(), "the 10th pays the milestone");
            Assert.AreEqual(10, p.Data.gnomes);
            Assert.AreEqual(2 * Gnomes.Reward + Gnomes.MilestoneReward, p.Data.cash);
            p.Data.gnomes = Gnomes.Total;
            Assert.AreEqual((0, false), p.FindGnome(), "nothing past the last one");
        }

        [Test]
        public void WeeklyChallenge_SameAllWeek_AlwaysTwisted_PaysOnce()
        {
            GameData.ReloadCatalog();
            var mon = new System.DateTime(2026, 11, 30);              // ISO week 49 runs Mon 30 Nov - Sun 6 Dec
            var a = DailyChallenge.ForWeek(mon);
            var b = DailyChallenge.ForWeek(mon.AddDays(6));
            Assert.AreEqual("W2026-49", a.Date);
            Assert.AreEqual(a.Date, b.Date);
            Assert.AreEqual(a.Mode, b.Mode);
            Assert.AreEqual(a.Target, b.Target);
            Assert.AreNotEqual(DailyModifier.None, a.Modifier, "the weekly always has a twist");
            Assert.AreNotEqual(a.Date, DailyChallenge.ForWeek(mon.AddDays(7)).Date);
            Assert.IsTrue(a.IsCurrent(mon.AddDays(3)));
            var p = new Progress(new SaveData { cash = 0 });
            Assert.AreEqual(0, p.RecordWeekly(a, a.Target - 1));
            Assert.AreEqual(DailyChallenge.WeeklyReward, p.RecordWeekly(a, a.Target));
            Assert.AreEqual(0, p.RecordWeekly(a, a.Target + 500), "once a week");
            Assert.AreEqual(1, p.Data.freeSpins);
            Assert.IsFalse(p.DailyChallengeDone(DailyChallenge.For(mon)), "the daily is separate");
        }

        static void LogAssertIgnore() => UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
    }
}
