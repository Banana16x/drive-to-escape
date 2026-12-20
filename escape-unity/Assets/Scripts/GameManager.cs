using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace Escape
{
    public enum GameState { Title, Playing, Paused, Ended }

    /// <summary>
    /// Game flow: title menu -> run -> game over. Builds the world, the player's car
    /// and the vehicles parked around the map; the player can get out (SPACE) and
    /// into any empty vehicle. Spawns police and traffic, runs the wanted level,
    /// scoring, quests, the "busted" check, see-through buildings and the camera.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        const float BustTime = 1.6f;            // seconds boxed in before getting busted
        const float BustRadius = 6f;
        const float BustSpeed = 3.2f;
        const float SecondsPerStar = 18f;       // seconds in sight of the police per extra star
        public const float EvadeTime = 10f;            // out of sight this long and you lose them (one star off)
        public const float SeenGrace = 2f;             // police keep tracking this long after losing sight
        const float OpeningChase = 12f;         // the first seconds of a run, everyone knows where you are
        const float WreckWantedSeconds = 4f;    // wrecking a pursuer brings the next star closer
        const int StarsBeforeEscalationCap = 6;   // pursuers stop getting faster past this many stars
        const int CoinCount = 12;            // fewer pickups, each worth more
        const int HeartPickups = 3;
        const float CoinRadius = 3f;
        const float CoinNitro = 0.04f;          // nitro tank refilled per coin (was 0.08: cash kept the tank full)
        const int WreckBonus = 50;
        const float PoliceDespawnDistance = 160f;
        const int TrafficCount = 40;
        const float TrafficDespawnDistance = 150f;
        const int PedestrianCount = 36;
        const float PedestrianDespawnDistance = 120f;
        Transform _people;
        bool _peopleFilled;
        const float EnterDistance = 5.5f;
        const int MapBoats = 18, MapJets = 7, MapUfos = 5, MapHelis = 7, ParkedCars = 48;
        const float GameOverInputDelay = 0.8f;
        const float KmhPerUnit = 5.5f;
        const float CameraZoomAtSpeed = 1.1f;   // only a gentle pull-back at speed: a steady view, like Escape Road
        const float FadeRadius = 2.5f;
        const float OrthoSize = 28f;          // half the screen height in world units (user: 14 was too zoomed in)
        const float ShowroomZoom = 0.37f;     // title screen: close on the car (same framing as before the zoom-out)
        const float ShowroomOffset = 3.4f;    // ...and shifted so it sits right of the menu
        // Isometric view like Escape Road: 45° to the side, ~45° down. Orthographic, so the
        // distance only matters for clipping and the see-through-building check.
        static readonly Vector3 CameraOffset = new(-37f, 36f, -37f);   // 45° to the side, ~35° down

        public GameState State { get; private set; } = GameState.Title;
        /// <summary>Which mode this run is (Chase, Blitz, Drift King...).</summary>
        public GameMode RunMode { get; private set; }
        /// <summary>The current mode's rules: police, timer, scoring, cash multiplier...</summary>
        public ModeRules Rules { get; private set; } = GameModes.Get(GameMode.Classic);
        /// <summary>No police this run (Free Roam, Drift King): no wanted level at all.</summary>
        public bool FreeRoam => !Rules.Police;
        /// <summary>Today's challenge, if this run is the daily challenge.</summary>
        public DailyChallenge Daily => _daily;
        DailyChallenge _daily;
        float _timeLeft;
        int _lastBeep, _startStars;
        bool _timeWarned;
        public PlayerCar Driving { get; private set; }       // null while on foot
        public OnFootPlayer Walker { get; private set; }     // null while driving
        public World World { get; private set; }
        public Progress Progress { get; private set; }
        public float RunTime => _run?.Seconds ?? 0f;
        public string EndReason { get; private set; } = "";
        public int Score => Rules.ScoreOf(_run, (int)(RunTime * 10f) + _runCash + _bonus);

        /// <summary>Whatever the player is right now: their vehicle, or themselves on foot.</summary>
        public Rigidbody PlayerBody => Driving != null ? Driving.Rb : Walker != null ? Walker.Body : null;
        Vector3 PlayerPos => PlayerBody.position;
        /// <summary>Where the player is, in a car or on foot (null between the two).</summary>
        Vector3? PlayerWhere => PlayerBody != null ? PlayerBody.position : (Vector3?)null;
        float PlayerSpeed => PlayerBody.linearVelocity.magnitude;
        bool Airborne => Driving != null && Driving.Flying;

        DayNight _dayNight;
        CinemachineCamera _vcam;
        CinemachineFollow _follow;
        Transform _cameraTarget;
        float _zoom = 1f;
        Vector3 _lookAhead;
        readonly HashSet<Collider> _fadeColliders = new();

        Hud _hud;
        MenuUI _menu;
        Transform _runRoot;
        Coins _coins, _hearts;
        PowerUps _powerUps;
        HeistJob _heist;
        Meteors _meteors;
        Mascots _mascots;
        TimeTrial _trial;
        Gnomes _gnomes;
        Tornado _tornado;
        LightningStrikes _lightning;
        BoostPads _pads;
        CarWashes _washes;
        Holiday _holiday;
        DriveIn _driveIn;
        Fireworks _fireworks;
        ShootingStars _shootingStars;
        Pigeons _pigeons;
        FoodCarts _carts;
        WaterTowers _towers;
        StingerCops _stingers;
        CashDrop _cashDrop;
        Searchlights _searchlights;
        WreckingBalls _balls;
        SkyCash _skyCash;
        Drawbridge _drawbridge;
        DriftZones _driftZones;
        Rainbow _rainbow;
        Parade _parade;
        BowlingPins _bowling;
        Steamrollers _rollers;
        NewsBlimp _blimp;
        Junkyards _junkyards;
        SpeedZones _speedZones;
        FireRings _fireRings;
        PhoneJobs _phone;
        Ferry _ferry;
        DerbyRing _derby;
        CircusCannon _cannon;
        SteamManholes _manholes;
        TollBooths _tolls;
        SubwayTunnels _subway;
        AbductionUfo _ufo;
        MudPatches _mud;
        Beehives _beehives;
        PaintSpill _paint;
        SpeedBumps _speedBumps;
        GlassCarriers _glass;
        HayBales _hay;
        PianoDrop _piano;
        BalloonArch _arch;
        Scarecrows _scarecrows;
        Geysers _geysers;
        ParkingMeters _parkingMeters;
        RailRider _railRider;
        CementSpill _cement;
        TinCans _cans;
        float _weddingNext;
        bool _weddingAnnounced;
        public const int WeddingBonus = 40;
        ScrapMagnet _magnet;
        PinballBumpers _pinball;
        DonutRings _donuts;
        Slalom _slalom;
        SharkFins _sharks;
        FactorySmoke _smoke;
        GiantFans _fans;
        MarchingBand _band;
        BurgerBar _burger;
        Lighthouse _lighthouse;
        RubberDuck _duck;
        EarthquakeCracks _quakes;
        Mirages _mirages;
        GhostTrain _ghostTrain;
        Barnstormer _barnstormer;
        BuriedTreasure _treasure;
        RedLightRunner _redLights;
        GiantDice _dice;
        BirdsOnAWire _birds;
        RunawayBalloons _seller;
        Whale _whale;
        KiteFlyer _kite;
        int _kiteSnagPaid;
        LawnSprinklers _sprinklers;
        GiantGolf _golf;
        GiantTrampoline _trampoline;
        DolphinPod _dolphins;
        MaizeMaze _maize;
        Carousel _carousel;
        SeeSaw _seeSaw;
        MusicalCrossing _crossing;
        Submarine _submarine;
        GiantChess _chess;
        BubbleMachine _bubbles;
        DinoBones _dino;
        BullPaddock _bull;
        WhackAMole _moles;
        Hopscotch _hopscotch;
        JackInTheBox _jack;
        SandWorm _worm;
        LobsterPots _pots;
        HighStriker _striker;
        LightFloor _floor;
        Roadrunner _runner;
        FruitMachine _fruit;
        Bullseye _bullseye;
        NewtonsCradle _cradle;
        BarrelRace _barrels;
        DuckCrossing _ducks;
        BigWave _wave;
        ConveyorBelt _belt;
        Pinwheels _pinwheels;
        ToyCarTower _tower;
        TugOfWar _tug;
        SteppingStones _stones;
        SkittleAlley _alley;
        float _maizeCoverReady;
        bool _inLighthouse;
        float _lighthouseToast;
        bool _slalomToasted;
        bool _pinballToasted;
        bool _magnetAnnounced;
        float _mixerNext;
        bool _mixerAnnounced;
        public const int MixerBonus = 60;
        bool _meterToasted;
        float _crowCoverReady;
        bool _pianoWarned;
        bool _hayToasted;
        int _glassSmashed;
        bool _bumpToasted;
        bool _beesToasted;
        bool _mudToasted;
        bool _ufoAnnounced;
        float _subwayShakeReady;
        public const float SubwayShakeEvery = 60f;
        Windmills _windmills;
        DynamitePlungers _dynamite;
        CattleCrossing _cattle;
        WaterRamps _waterRamps;
        JetBlast _jetBlast;
        OilDrums _oilDrums;
        bool _oilSpillAnnounced;
        GiantFootball _football;
        HalfPipe _halfPipe;
        Pinata _pinata;
        GiantDominoes _dominoes;
        BouncyCastle _castle;
        Tumbleweeds _tumbleweeds;
        ShoppingTrolleys _trolleys;
        bool _trolleyToasted;
        bool _tumbleweedToasted;
        HeliNets _nets;
        bool _ferryHailed, _ferryRode;
        bool _inDriftZone;
        bool _inSearchlight;
        TowTrucks _tows;
        Buskers _buskers;
        Hideouts _hideouts;
        float _hideUntil, _tailWarned;
        TaxiJob _taxi;
        StreetRace _race;
        Extraction _extract;
        MegaRamps _mega;
        SpeedTraps _traps;
        readonly List<PoliceDrone> _drones = new();
        float _droneTimer;
        Railway _railway;
        const int PowerUpCount = 3;
        const float EmpRadius = 50f, EmpSeconds = 5f, ShieldSeconds = 8f, MagnetSeconds = 12f, OilSeconds = 4f;
        const int CashBonus = 150;
        float _shieldUntil, _magnetUntil, _oilUntil, _oilTimer;


        /// <summary>A power-up crate's prize.</summary>
        void ApplyPowerUp(PowerUpKind kind, Vector3 at)
        {
            Sound.Play(Sfx.Unlock, at, 0.9f, 1.2f);
            Effects.Sparkle(at, Palette.Accent, 24, 2f);
            _hud.Toast(PowerUps.Name(kind));
            switch (kind)
            {
                case PowerUpKind.Nitro:
                    Driving.AddNitro(1f);
                    break;
                case PowerUpKind.Shield:
                    _shieldUntil = Time.time + ShieldSeconds;
                    Sound.Play(Sfx.Zap, null, 0.8f);
                    break;
                case PowerUpKind.Emp:
                    // A blue shockwave: every police car close by stops dead (helicopters fly on).
                    Effects.Sparkle(PlayerPos + Vector3.up, Palette.NeonCyan, 60, 8f);
                    Sound.Play(Sfx.Zap, null, 1f, 0.6f);
                    Effects.Shake(0.4f);
                    int hit = 0;
                    foreach (var cop in ActivePolice())
                        if (!cop.Flies && Vector3.Distance(cop.transform.position, PlayerPos) < EmpRadius)
                        {
                            cop.Disable(EmpSeconds);
                            hit++;
                        }
                    foreach (var drone in _drones)
                        if (!drone.Gone && Vector3.Distance(drone.transform.position, PlayerPos) < EmpRadius)
                        {
                            drone.KnockOut();
                            _run.DronesDowned++;
                            _droneTimer = Mathf.Max(_droneTimer, 20f);
                            hit++;
                        }
                    if (hit > 0)
                        _hud.Radio("DISPATCH: UNITS REPORT TOTAL POWER FAILURE!");
                    break;
                case PowerUpKind.Magnet:
                    _magnetUntil = Time.time + MagnetSeconds;
                    break;
                case PowerUpKind.OilSlick:
                    _oilUntil = Time.time + OilSeconds;
                    break;
                case PowerUpKind.Snowballs:
                    _snowballs = 6;
                    _snowTimer = 0.2f;
                    break;
                case PowerUpKind.CashBonus:
                    _runCash += Mathf.RoundToInt(CashBonus * Rules.CashMultiplier * (_daily?.CashMult ?? 1f));
                    Sound.Play(Sfx.Cash);
                    break;
            }
        }

        /// <summary>Timed power-ups: the shield's sparkle and armour, the oil trail.</summary>
        void UpdatePowerUps(float dt)
        {
            // The shield belongs to the car you're driving: getting out or swapping cars
            // takes it off the old one, and it never outlasts its time.
            bool shield = Time.time < _shieldUntil && Driving != null;
            if (_shieldCar != null && (!shield || _shieldCar != Driving))
                ClearShield();
            if (shield)
            {
                _shieldCar = Driving;
                Driving.Invulnerable = true;
                if (Random.value < dt * 30f)
                    Effects.Sparkle(PlayerPos + Vector3.up + Random.onUnitSphere * 2.2f, Palette.NeonCyan, 1, 0.2f);
            }
            if (Time.time < _oilUntil && Driving != null && !Airborne && !Driving.IsBoatHull && (_oilTimer -= dt) <= 0f)
            {
                _oilTimer = 0.12f;
                var back = Driving.transform.position - Driving.transform.forward * 3f;
                if (!World.IsWater(back))
                    Hazards.Add(back, HazardType.Oil, 12f);
            }
        }

        PlayerCar _shieldCar;

        /// <summary>Takes the crate shield off its car (the Transformer's own armour stays if it's on).</summary>
        void ClearShield()
        {
            if (_shieldCar != null && !(_shieldCar.Ability is ArmorUpAbility { Active: true }))
                _shieldCar.Invulnerable = false;
            _shieldCar = null;
        }
        Transform _police, _traffic, _vehicles, _effects;

        RunStats _run;
        readonly HashSet<QuestState> _announcedQuests = new();
        float _hudTimer;
        int _runCash, _bonus, _wanted = 1;
        float _bustMeter, _spawnTimer, _gameOverTime;
        float _wantedTime, _sinceSeen, _roadblockTimer, _beepTimer;
        StreetProps _props;
        Weather _weather;
        float _driftPoints, _driftTime, _driftIdle;
        readonly HashSet<PursuitUnit> _announcedUnits = new();

        void Awake()
        {
            Time.fixedDeltaTime = 1f / 60f;
            GraphicsQuality.Init();
            Sound.Create();
            Sound.ApplyVolumes();
            _dayNight = gameObject.AddComponent<DayNight>();
            _weather = gameObject.AddComponent<Weather>();
            _weather.Changed += OnWeatherChanged;
            GameInput.Init();
            Layers.ConfigureCollisions();
            Progress = new Progress(SaveData.Load());

            _vcam = FindAnyObjectByType<CinemachineCamera>();
            if (_vcam == null)
                Debug.LogError("Escape: no CinemachineCamera in the scene; run the scene builder.");
            else
            {
                _follow = _vcam.GetComponent<CinemachineFollow>();
                _follow.FollowOffset = CameraOffset;
                _follow.TrackerSettings.PositionDamping = Vector3.zero;   // our own smoothing only: no extra lag
                if (Camera.main != null && Camera.main.TryGetComponent(out CinemachineBrain brain))
                    brain.UpdateMethod = CinemachineBrain.UpdateMethods.LateUpdate;   // every rendered frame, after the cars move
                if (Camera.main != null)
                    Camera.main.orthographic = true;    // Cinemachine's ortho lens needs an ortho camera
                _vcam.transform.rotation = Quaternion.LookRotation(-CameraOffset);
                // Crashes shake the camera through Cinemachine Impulse.
                if (!_vcam.TryGetComponent<CinemachineImpulseListener>(out _))
                    _vcam.gameObject.AddComponent<CinemachineImpulseListener>();
            }
            _cameraTarget = new GameObject("CameraTarget").transform;
            // Hear the world from the player's position, not from the camera high above it.
            if (Camera.main != null && Camera.main.TryGetComponent(out AudioListener camListener))
                Destroy(camListener);
            _cameraTarget.gameObject.AddComponent<AudioListener>();
            StreetProps.Smashed += OnPropSmashed;
            VehicleFire.BurnedOut += OnCarBurnedOut;

            _hud = new GameObject("HUD").AddComponent<Hud>();
            _hud.Build();
            _hud.RetryPressed += () =>
            {
                if (State == GameState.Ended && _gameOverTime >= GameOverInputDelay)
                    StartRun(RunMode, _daily);
            };
            _hud.PausePressed += () => { if (State == GameState.Playing) SetPaused(true); };
            _hud.ResumePressed += () => { if (State == GameState.Paused) SetPaused(false); };
            _hud.RestartPressed += () =>
            {
                if (State != GameState.Paused)
                    return;
                if (_testDrive != null)
                {
                    _pendingTestDrive = _testDrive;           // restart the test drive itself
                    _runCash = 0;
                }
                if (Rules.KeepCashOnQuit)
                    Progress.Data.cash += _runCash;          // free roam keeps what it found, like HOME
                Progress.Data.Save();
                SetPaused(false);
                StartRun(RunMode, _daily);
            };
            _hud.HomePressed += () => { if (State == GameState.Paused) GoHome(); };
            _hud.MenuPressed += () =>
            {
                if (State != GameState.Ended || _gameOverTime < GameOverInputDelay)
                    return;
                ResetWorld();
                ShowTitle();
            };
            if (DebugMenu.Allowed)
                new GameObject("DebugMenu").AddComponent<DebugMenu>().Build(this);
            _menu = new GameObject("Menu").AddComponent<MenuUI>();
            _menu.Build(Progress);
            _menu.PlayPressed += () => StartRun(GameMode.Classic);
            _menu.ModePressed += m => StartRun(m);
            _menu.TestDrivePressed += v =>
            {
                _pendingTestDrive = v;
                StartRun(GameMode.FreeRoam);
            };
            _menu.DailyChallengePressed += () => StartRun(GameMode.Classic, DailyChallenge.For(System.DateTime.Now));
            _menu.WeeklyChallengePressed += () => StartRun(GameMode.Classic, DailyChallenge.ForWeek(System.DateTime.Now));
            _menu.QuitPressed += Quit;
            _menu.LoadoutChanged += () => SpawnPlayerCar();
            _menu.PreviewVehicle += def => SpawnPlayerCar(def);

            ResetWorld();
            ShowTitle();
        }

        void OnApplicationQuit() => Progress?.Data.Save();

        /// <summary>Static events outlive this object (Play mode keeps statics between runs): unhook them.</summary>
        void OnDestroy()
        {
            StreetProps.Smashed -= OnPropSmashed;
            VehicleFire.BurnedOut -= OnCarBurnedOut;
            TrafficCar.GoldenRammed -= OnGoldenRammed;
            TrafficCar.TankerHit -= OnTankerHit;
            HydraulicsAbility.ClearedCar -= OnBouncedOverCar;
            TrafficCar.CashVanHit -= OnCashVanHit;
            TrafficCar.CashSpilled -= OnCashSpilled;
            TrafficCar.FireworksWentUp -= OnFireworksWentUp;
            TrafficCar.CementSpilled -= OnCementSpilled;
            TrafficCar.CansScattered -= OnCansScattered;
        }

        void OnPropSmashed()
        {
            if (State == GameState.Playing && _run != null)
                _run.Smashed++;
        }

        // --- Flow ---

        void ShowTitle()
        {
            State = GameState.Title;
            Time.timeScale = 1f;
            GraphicsQuality.SetTimeWarp(0f);
            _hud.HideAll();
            _menu.Show();
            Sound.Music(run: false);
        }

        /// <summary>
        /// Starts a run in the given mode, or today's challenge (daily overrides the mode,
        /// car, city, weather and time of day).
        /// </summary>
        public void StartRun(GameMode mode = GameMode.Classic, DailyChallenge daily = null)
        {
            _menu.Hide();
            // Retrying after midnight moves on to the new day's challenge.
            bool newDay = daily != null && !daily.IsCurrent(System.DateTime.Now);
            if (newDay)
                daily = daily.Renewed(System.DateTime.Now);
            if (daily != null)
                mode = daily.Mode;
            RunMode = mode;
            Rules = GameModes.Get(mode);
            _daily = daily;
            var loaner = string.IsNullOrEmpty(Rules.LoanerVehicle) ? null : GameData.Vehicle(Rules.LoanerVehicle);
            // A garage test drive: 30 s of Free Roam in a car you don't own (nothing earned).
            _testDrive = _pendingTestDrive;
            _pendingTestDrive = null;
            _testDriveLeft = TestDriveSeconds;
            if (_testDrive != null)
                loaner = _testDrive;
            ResetWorld(daily?.WorldSeed, daily?.Vehicle ?? loaner, daily?.TimeOfDay);
            _run = new RunStats();
            _vehicleUse.Clear();
            _announcedQuests.Clear();
            _runCash = _bonus = 0;
            int stars = Rules.Police ? Rules.StartStars + (daily?.ExtraStars ?? 0) : 0;
            _wanted = stars;
            _startStars = stars;
            _bustMeter = 0f;
            _wantedTime = _sinceSeen = 0f;
            _wantedTime = Mathf.Max(0, stars - 1) * SecondsPerStar;   // modes that start hot
            _timeLeft = Rules.TimeLimit;
            _lastBeep = 99;
            _timeWarned = false;
            _roadblockTimer = 20f;
            _nextBossStars = 8;
            _chiefOut = false;
            _driftPoints = _driftTime = 0f;
            _announcedUnits.Clear();
            PoliceCar.ResetPursuit();
            _spawnTimer = 3f;          // short head start before the first police car
            EndReason = "";
            Driving.ControlsEnabled = true;
            State = GameState.Playing;
            _trial = null;
            if (Rules.Kind == ScoreKind.Checkpoints)
            {
                _trial = new GameObject("TimeTrial").AddComponent<TimeTrial>();
                _trial.transform.SetParent(_runRoot, false);
                _trial.Init(World, PlayerPos);
            }
            _taxi = null;
            _tipIndex = 0;
            _starHistory.Clear();
            _fallingBoards.Clear();
            _canisters.Clear();
            _downBoards.Clear();
            _cashRainAt = -1f;
            _cashRainUntil = 0f;
            _chatterTimer = 30f;
            _bestAnnounced = false;
            _nextMilestone = Mathf.Max(5, (stars / 5 + 1) * 5);   // modes that start hot don't pay for stars they began with
            _starSample = 0f;
            _comboCount = 0;
            _lastCombo = -10f;
            _snowballs = 0;
            _flyingSnow.Clear();
            _tipsThisRun = Progress.Data.tipRuns < TipRuns && daily == null && _testDrive == null;
            if (Rules.Mode is GameMode.Classic or GameMode.FreeRoam && daily == null && _testDrive == null)
            {
                _taxi = new GameObject("TaxiJob").AddComponent<TaxiJob>();
                _taxi.transform.SetParent(_runRoot, false);
                _taxi.Init(World);
                _taxi.Paid += fare =>
                {
                    _runCash += fare;
                    _run.Fares++;
                    Sound.Play(Sfx.Cash);
                    _hud.Toast($"FARE PAID!  +${fare}");
                };
                _taxi.Failed += () => _hud.Toast("YOUR FARE GOT OUT...");
            }
            _phone = null;
            if (Rules.Mode is GameMode.Classic or GameMode.FreeRoam && daily == null && _testDrive == null)
            {
                _phone = new GameObject("PhoneJobs").AddComponent<PhoneJobs>();
                _phone.transform.SetParent(_runRoot, false);
                _phone.Init(World);
                _phone.Started += job =>
                {
                    _hud.Radio("CALLER: GOT A JOB FOR YOU. " + job + ". CLOCK'S RUNNING.");
                    _hud.Toast("JOB: " + job);
                };
                _phone.Paid += (cash, job) =>
                {
                    int amount = Mathf.RoundToInt(cash * Rules.CashMultiplier);
                    _runCash += amount;
                    Combo(100);
                    Sound.Play(Sfx.Cash);
                    _hud.Toast($"JOB DONE!  +${amount}");
                };
                _phone.Failed += job => _hud.Toast("JOB FAILED: OUT OF TIME");
            }
            _searchlights = null;
            _inSearchlight = false;
            if (Rules.Police)
            {
                _searchlights = new GameObject("Searchlights").AddComponent<Searchlights>();
                _searchlights.transform.SetParent(_runRoot, false);
                _searchlights.Init(World);
            }
            _cashDrop = null;
            if ((Rules.Police && Rules.Kind == ScoreKind.Classic || RunMode == GameMode.FreeRoam) && daily == null && _testDrive == null)
            {
                _cashDrop = new GameObject("CashDrop").AddComponent<CashDrop>();
                _cashDrop.transform.SetParent(_runRoot, false);
                _cashDrop.Init(World);
                _cashDrop.Dropped += () => _hud.Radio("CARGO PLANE OVERHEAD - A CRATE OF CASH IS COMING DOWN! FOLLOW THE RING");
            }
            _extract = null;
            if (Rules.Police && Rules.Kind == ScoreKind.Classic && daily == null && _testDrive == null)
            {
                _extract = new GameObject("Extraction").AddComponent<Extraction>();
                _extract.transform.SetParent(_runRoot, false);
                _extract.Offered += () =>
                {
                    _hud.Radio("GETAWAY PILOT: CHOPPER INBOUND - GET TO THE GREEN PAD, I CAN'T WAIT LONG!");
                    _hud.Toast("GETAWAY CHOPPER!  REACH THE GREEN PAD");
                    Sound.Play(Sfx.Quest);
                };
                _extract.Missed += () => _hud.Radio("GETAWAY PILOT: TOO HOT DOWN THERE - I'M OUT!");
            }
            _race = null;
            if (Rules.Mode is GameMode.Classic or GameMode.FreeRoam && daily == null && _testDrive == null)
            {
                _race = new GameObject("StreetRace").AddComponent<StreetRace>();
                _race.transform.SetParent(_runRoot, false);
                _race.Init(World);
                _race.Started += () => { _hud.Toast("GO GO GO!"); Sound.Play(Sfx.Beep, null, 1f, 1.6f); };
                _race.Won += prize =>
                {
                    _runCash += prize;
                    _run.RacesWon++;
                    Sound.Play(Sfx.Unlock);
                    _hud.Toast($"YOU WON THE RACE!  +${prize}");
                };
                _race.Lost += () => _hud.Toast("THE RIVAL WON THIS ONE...");
                _race.Offered += () => _hud.Toast("A RIVAL WANTS TO RACE!  STOP NEXT TO IT");
            }
            _gnomes = new GameObject("Gnomes").AddComponent<Gnomes>();
            _gnomes.transform.SetParent(_runRoot, false);
            var noGnomes = new List<(Vector3 at, float radius)>();
            if (_driveIn != null && _driveIn.Position is { } cinemaLot)
                noGnomes.Add((cinemaLot, 22f));
            if (_junkyards != null)
                foreach (var yard in _junkyards.Positions)
                    noGnomes.Add((yard, 16f));
            if (_derby != null && _derby.Exists)
                noGnomes.Add((_derby.Centre, DerbyRing.Radius + 3f));
            if (_cannon != null && _cannon.Exists)
                noGnomes.Add((_cannon.Position, 12f));
            // (Nor inside a die, under the bubble machine or down a mole-hole.)
            if (_dice != null && _dice.Exists)
                noGnomes.Add((_dice.Home, GiantDice.Apart * 0.5f + GiantDice.Side));
            if (_bubbles != null && _bubbles.Exists)
                noGnomes.Add((_bubbles.Position, 3f));
            if (_floor != null && _floor.Exists)
                noGnomes.Add((_floor.Position, LightFloor.Reach + 1.5f));
            if (_striker != null && _striker.Exists)
            {
                noGnomes.Add((_striker.Position, 3f));
                noGnomes.Add((_striker.Pad, HighStriker.PadHalf + 1f));
            }
            if (_fruit != null && _fruit.Exists)
                noGnomes.Add((_fruit.Position, FruitMachine.Width));
            if (_tower != null && _tower.Exists)
                noGnomes.Add((_tower.Position, ToyCarTower.Width + 3f));
            if (_bullseye != null && _bullseye.Exists)
                noGnomes.Add((_bullseye.Target, Bullseye.Radius + 1f));
            if (_alley != null && _alley.Exists)
                noGnomes.Add((_alley.Centre + _alley.Dir * (SkittleAlley.HeadPin + 3f), 7f));
            if (_cradle != null && _cradle.Exists)
                noGnomes.Add((_cradle.Position, NewtonsCradle.Gap * NewtonsCradle.Balls * 0.5f + 2f));
            if (_tug != null && _tug.Exists)
                for (float along = -6f; along <= TugOfWar.Rope; along += 3f)
                    noGnomes.Add((_tug.Home + _tug.Axis * along, 2.5f));
            if (_barrels != null && _barrels.Exists)
                for (int i = 0; i < BarrelRace.Barrels; i++)
                    noGnomes.Add((_barrels.BarrelSpot(i), 2.5f));
            if (_ducks != null && _ducks.Exists)
            {
                noGnomes.Add((_ducks.Puddle(false), 3f));
                noGnomes.Add((_ducks.Puddle(true), 3f));
            }
            if (_pinwheels != null && _pinwheels.Exists)
                for (int i = 0; i < Pinwheels.Count; i++)
                    noGnomes.Add((_pinwheels.WheelSpot(i), 2f));
            if (_moles != null && _moles.Exists)
                noGnomes.Add((_moles.Position, WhackAMole.Ring + WhackAMole.HoleSize));
            if (_worm != null && _worm.Exists)
                noGnomes.Add((_worm.Centre, SandWorm.WakeRadius + 2f));
            // (Nor inside a chess piece, nor lost among the maize.)
            if (_chess != null && _chess.Exists)
                noGnomes.Add((_chess.Position, GiantChess.Files * GiantChess.Square * 0.5f + 2f));
            if (_maize != null && _maize.Exists)
                noGnomes.Add((_maize.Centre, MaizeMaze.Half * 1.5f));
            if (_halfPipe != null && _halfPipe.Exists)
                noGnomes.Add((_halfPipe.Centre, HalfPipe.HalfLength + 4f));
            if (_pinata != null && _pinata.Exists)
                noGnomes.Add((_pinata.Position, 9f));
            if (_dominoes != null && _dominoes.Exists)
                noGnomes.Add((_dominoes.Centre, 18f));
            if (_castle != null && _castle.Exists)
                noGnomes.Add((_castle.Position, 9f));
            if (_cattle != null)
                foreach (var crossing in _cattle.Positions)
                    noGnomes.Add((crossing, 24f));
            if (_dynamite != null)
                foreach (var site in _dynamite.Positions)
                    noGnomes.Add((site, 22f));
            if (_windmills != null)
                foreach (var mill in _windmills.Positions)
                    noGnomes.Add((mill, 20f));
            if (_subway != null)
                foreach (var mouth in _subway.Positions)
                    noGnomes.Add((mouth, 12f));
            if (_ufo != null && _ufo.Exists)
                noGnomes.Add((_ufo.Spot, 8f));
            if (_mud != null)
                foreach (var patch in _mud.Positions)
                    noGnomes.Add((patch, 12f));
            if (_jetBlast != null && _jetBlast.Exists)
                noGnomes.Add((_jetBlast.Tail + _jetBlast.Direction * 4f, 30f));
            if (_football != null && _football.Exists)
                noGnomes.Add((_football.Spot + _football.Direction * (GiantFootball.ShotLength * 0.5f), GiantFootball.ShotLength * 0.5f + 5f));
            _gnomes.Init(World, _testDrive != null ? Gnomes.Total : Progress.Data.gnomes, noGnomes);
            _gnomes.Found += at =>
            {
                var (paid, milestone) = Progress.FindGnome();
                if (paid <= 0)
                    return;
                Sound.Play(Sfx.Quest, at, 1f, 1.4f);
                _achievementCheck = 0f;          // Gnome Hunter pops up straight away
                _hud.Toast(milestone ? $"{Progress.Data.gnomes} GOLDEN GNOMES!  +${paid}" : $"GOLDEN GNOME {Progress.Data.gnomes}/{Gnomes.Total}  +${paid}");
            };
            _hud.ClearRadio();
            _hud.ClearToasts();
            _hud.ShowRun();
            string title = daily != null ? (daily.Weekly ? "WEEKLY: " : "DAILY: ") + Rules.Name.ToUpperInvariant()
                : mode == GameMode.Classic ? null : Rules.Name.ToUpperInvariant();
            _hud.SetMode(title, Rules.Police, Rules.Quests);
            _weather.Begin(_cameraTarget, daily?.Weather ?? GraphicsQuality.Settings.weather, run: true);
            Sound.Music(run: true);
            Sound.Play(Sfx.Door);
            _hud.Radio(Rules.StartRadio);
            if (daily != null)
                _hud.Toast(daily.Weekly ? $"{(newDay ? "NEW WEEK! " : "")}WEEKLY CHALLENGE: {Rules.ScoreLabel} {daily.Target}" : $"{(newDay ? "NEW DAY! " : "")}DAILY CHALLENGE: {Rules.ScoreLabel} {daily.Target}");
            else if (Rules.HasMedals && Rules.Mode != GameMode.Classic)
                _hud.Toast($"{Rules.Name.ToUpperInvariant()}: GOLD AT {Rules.Gold}");
        }

        void EndRun(string reason)
        {
            if (State != GameState.Playing)
                return;
            if (_testDrive != null)
            {
                EndTestDrive();                          // a wrecked test drive just goes back to the garage
                return;
            }
            State = GameState.Ended;
            StopTransitions();
            TrafficCar.GangActive = false;
            _slowMoUntil = 0f;
            GraphicsQuality.SetTimeWarp(0f);
            AudioListener.pause = false;
            Sound.SetIntensity(0f);
            _tornado?.Silence();
            _lightning?.Clear();
            _shootingStars?.Clear();
            _sprinklers?.Clear();
            _trampoline?.Drop();
            _seeSaw?.Drop();
            _crossing?.Dull();
            _bubbles?.Clear();
            _moles?.Clear();
            _hopscotch?.Clear();
            _jack?.Clear();
            _worm?.Hide();
            _pots?.Clear();
            _floor?.Clear();
            _striker?.Clear();
            _runner?.Clear();
            _fruit?.Clear();
            _bullseye?.Clear();
            _cradle?.Clear();
            _barrels?.Clear();
            _ducks?.Clear();
            _wave?.Clear();
            _belt?.Clear();
            _pinwheels?.Clear();
            _tower?.Clear();
            _tug?.Clear();
            _stones?.Clear();
            _alley?.Clear();
            foreach (var drone in _drones)
                if (drone != null)
                    Destroy(drone.gameObject);
            _drones.Clear();
            if (_enterLine != null)
                _enterLine.enabled = _enterBox.enabled = false;
            _hud.UpdateEnterLabel(null, null, "");
            EndReason = reason;
            _gameOverTime = 0f;
            if (_blimp != null)
                _blimp.SignOff(reason.StartsWith("BUSTED") ? "SUSPECT IN CUSTODY"
                    : reason.StartsWith("ESCAPED") ? "SUSPECT ESCAPES BY HELICOPTER"
                    : reason.StartsWith("WASTED") ? "SUSPECT SHOT BY POLICE"
                    : reason.StartsWith("WRECKED") ? "CHASE ENDS IN A FIREBALL"
                    : "THE CHASE IS OVER");
            if (Driving != null)
                Driving.ControlsEnabled = false;
            if (Walker != null)
                Walker.ControlsEnabled = false;
            Driving?.Ability?.ForceEnd();
            Time.timeScale = 1f;
            GraphicsQuality.SetTimeWarp(0f);
            var data = Progress.Data;
            int score = Score, best;
            data.cash += _runCash;
            Progress.RecordRun(_run, _runCash, chase: Rules.Police && Rules.TimeLimit <= 0f);
            var rewards = new List<(string, int)>();
            if (_daily != null && _daily.Weekly)
            {
                int got = Progress.RecordWeekly(_daily, score);
                best = data.weeklyBest;
                if (got > 0)
                    rewards.Add(("WEEKLY CHALLENGE BEATEN! + FREE CAR CRATE", got));
            }
            else if (_daily != null)
            {
                // Daily runs never count towards mode bests or medals (the car is a loaner).
                int got = Progress.RecordDaily(_daily, score);
                best = data.dailyBest;
                if (got > 0)
                    rewards.Add(($"DAILY CHALLENGE BEATEN! STREAK {data.dailyChallengeStreak}", got));
                if (got > 0 && data.dailyChallengeStreak % 7 == 0)
                    rewards.Add(("7-DAY STREAK: FREE SKIN SPIN", 0));
            }
            else
            {
                var (medal, paid) = Progress.RecordModeScore(Rules, score);
                best = Progress.BestFor(Rules);
                if (paid > 0)
                    rewards.Add(($"{GameModes.MedalNames[medal]} MEDAL: {Rules.Name.ToUpperInvariant()}", paid));
            }
            // XP for the player's level, and mastery for every garage car driven this run.
            int xp = Progress.RunXp(_run, (int)(RunTime * 10f) + _runCash + _bonus);
            rewards.Add(($"+{xp} XP", 0));
            foreach (int level in Progress.AddXp(xp))
                rewards.Add(($"LEVEL {level}!{(level % 5 == 0 ? " + FREE SPIN" : "")}", Progress.LevelReward(level)));
            foreach (var use in _vehicleUse)
            {
                var v = GameData.Vehicle(use.Key);
                var (tier, mastery) = Progress.AddMastery(v, Progress.MasteryXpFor(use.Value.metres, use.Value.wrecks));
                if (mastery > 0)
                    rewards.Add(($"{v.Name.ToUpperInvariant()} MASTERY: {GameModes.MedalNames[tier]}", mastery));
            }
            if (Rules.Quests)
                foreach (var (text, reward) in Progress.CompleteQuests(_run))
                    rewards.Add(($"QUEST: {text}", reward));
            foreach (var a in Progress.CheckAchievements(_run))
                rewards.Add(($"ACHIEVEMENT: {a.Name}", a.Reward));
            data.Save();
            _hud.ShowGameOver(reason, score, best, RunTime, _runCash, _wanted, rewards, Rules.ScoreLabel, _daily != null ? _daily.Target : 0,
                _daily != null ? (_daily.Weekly ? "WEEKLY CHALLENGE" : "DAILY CHALLENGE") : RunMode == GameMode.Classic ? null : Rules.Name.ToUpperInvariant());
            _starHistory.Add(_wanted);                 // the graph ends where the run ended
            _hud.SetPosterGraph(Rules.Police ? _starHistory : null);
            _hud.SetPosterGrade(Rules.Police ? _run.Grade : null);
            Sound.Play(Sfx.ImpactHeavy, null, 0.8f, 0.6f);
        }

        /// <summary>From the pause menu back to the home screen (free roam keeps the cash it found).</summary>
        VehicleDef _testDrive, _pendingTestDrive;
        float _testDriveLeft;
        const float TestDriveSeconds = 30f;

        /// <summary>The test drive is over: back to the garage with that car selected.</summary>
        void EndTestDrive() => GoHome();

        void GoHome()
        {
            var testCar = _testDrive;
            if (testCar != null)
                _runCash = 0;                        // nothing earned on a test drive
            _testDrive = null;
            if (Rules.KeepCashOnQuit)
                Progress.Data.cash += _runCash;
            Progress.Data.Save();
            Time.timeScale = 1f;
            ResetWorld();
            ShowTitle();
            if (testCar != null)
                _menu.ShowGarage(testCar, $"Hope you enjoyed the {testCar.Name}!");   // back where the test drive started
        }

        void SetPaused(bool paused)
        {
            if (!paused && _photo)
                SetPhotoMode(false);
            if (paused && _slowMoUntil > 0f)
            {
                _slowMoUntil = 0f;
                GraphicsQuality.SetTimeWarp(0f);
            }
            State = paused ? GameState.Paused : GameState.Playing;
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;              // engines, skids, sirens and wind hold; music and menu clicks carry on
            if (paused)
                _hud.ShowPause();
            else
                _hud.ShowRun();
        }

        void ResetWorld(int? seed = null, VehicleDef vehicle = null, TimeOfDayMode? timeOfDay = null)
        {
            StopTransitions();                   // any half-finished getting in or out
            AudioListener.pause = false;          // restarted or went home from the pause menu
            _activePoliceFrame = -1;               // the old world's police list is stale
            _transitionCar = null;
            if (_runRoot != null)
            {
                Ferry.ClearInstance();                     // the old ferry must not count as dry land while the new map is built
                _runRoot.gameObject.SetActive(false);      // its colliders leave physics now, not at the end of the frame
                Destroy(_runRoot.gameObject);
            }
            _runRoot = new GameObject("Run").transform;
            _drones.Clear();
            _droneTimer = 0f;
            _fadeColliders.Clear();

            World = new GameObject("World").AddComponent<World>();
            World.transform.SetParent(_runRoot, false);
            int worldSeed = seed ?? Random.Range(int.MinValue, int.MaxValue);
            World.Generate(worldSeed);
            Car.CurrentWorld = World;
            Effects.Create(_runRoot);
            _props = new GameObject("StreetProps").AddComponent<StreetProps>();
            _props.transform.SetParent(_runRoot, false);
            _props.Build(World, worldSeed);
            PoliceCar.ResetPursuit();
            _dayNight.Begin(World.LampLights, _cameraTarget, timeOfDay ?? GraphicsQuality.Settings.timeOfDay);
            _weather.Begin(_cameraTarget, GraphicsQuality.Settings.weather, run: false);
            _hud.Minimap.SetWorld(World);

            _coins = new GameObject("Coins").AddComponent<Coins>();
            _coins.transform.SetParent(_runRoot, false);
            _coins.Init(World);
            _hearts = new GameObject("Hearts").AddComponent<Coins>();
            _hearts.transform.SetParent(_runRoot, false);
            var heart = VoxelArt.Heart();
            _hearts.Init(World, heart.mesh, heart.materials, 62f, 125f);
            _powerUps = new GameObject("PowerUps").AddComponent<PowerUps>();
            _powerUps.transform.SetParent(_runRoot, false);
            _powerUps.Init(World);
            _heist = new GameObject("HeistJob").AddComponent<HeistJob>();
            _heist.transform.SetParent(_runRoot, false);
            _heist.Init(World);
            _heist.Offered += () =>
            {
                _hud.Radio("TIP-OFF: FIRST NATIONAL VAULT IS WIDE OPEN - BANK JOB DOWNTOWN");
                Sound.Play(Sfx.Quest);
            };
            _heist.Cracked += () =>
            {
                // The alarm: +2 stars, and every unit knows where you are.
                _wantedTime += 2f * SecondsPerStar;
                _sinceSeen = 0f;
                PoliceCar.LastKnown = PlayerPos;
                _heist.SetLoot(Mathf.RoundToInt((400 + 150 * _wanted) * Rules.CashMultiplier * (_daily?.CashMult ?? 1f)));
                _hud.Radio("DISPATCH: 211 IN PROGRESS AT FIRST NATIONAL, ALL UNITS!");
                _hud.Toast("VAULT CRACKED! $" + _heist.Loot + " - GET TO THE HIDEOUT");
            };
            _heist.Banked += amount =>
            {
                _runCash += amount;
                _run.Heists++;
                PoliceCar.LoseTrack(PlayerPos, 4f);
                Sound.Play(Sfx.Cash);
                _hud.Toast("HEIST COMPLETE!  +$" + amount);
            };
            _shieldUntil = _magnetUntil = _oilUntil = 0f;
            _shieldCar = null;
            _police = Child("Police");
            _traffic = Child("Traffic");
            _people = Child("People");
            _peopleFilled = false;
            _vehicles = Child("Vehicles");
            _effects = Child("Effects");
            _meteors = new GameObject("Meteors").AddComponent<Meteors>();
            _meteors.transform.SetParent(_runRoot, false);
            _meteors.Init(World, _effects);
            _meteors.Started += () =>
            {
                _hud.Flash(Palette.Fire, 0.6f);
                Sound.Play(Sfx.Thunder);
                _hud.Radio("DISPATCH: ...ARE THOSE METEORS?! TAKE COVER!");
                _hud.Toast("METEOR SHOWER! DODGE THE RED RINGS");
            };
            _lightning = new GameObject("Lightning").AddComponent<LightningStrikes>();
            _lightning.transform.SetParent(_runRoot, false);
            _lightning.Init(_effects);
            _lightning.CopsStruck += n =>
            {
                if (State != GameState.Playing || !Rules.Police)
                    return;
                _bonus += 150 * n;
                _hud.Toast(n > 1 ? $"STRUCK BY LIGHTNING! x{n}  +{150 * n}" : "STRUCK BY LIGHTNING!  +150");
            };
            _tornado = new GameObject("Tornado").AddComponent<Tornado>();
            _tornado.transform.SetParent(_runRoot, false);
            _tornado.Init(World);
            _tornado.Started += () =>
            {
                _hud.Flash(Palette.Hex("8C8A86"), 0.5f);
                Sound.Play(Sfx.Thunder);
                _hud.Radio("DISPATCH: TORNADO ON THE GROUND! ALL UNITS PULL BACK!");
                _hud.Toast("TORNADO! OUTRUN IT - OR LEAD THE COPS IN");
            };
            _tornado.CopWrecked += () =>
            {
                if (State != GameState.Playing || !Rules.Police)
                    return;
                _bonus += 200;
                _run.TornadoKills++;
                _hud.Toast("TWISTED!  +200");
            };
            _pads = new GameObject("BoostPads").AddComponent<BoostPads>();
            _pads.transform.SetParent(_runRoot, false);
            _pads.Init(World);
            _traps = new GameObject("SpeedTraps").AddComponent<SpeedTraps>();
            _traps.transform.SetParent(_runRoot, false);
            _traps.Init(World, _pads.Positions);
            _mega = new GameObject("MegaRamps").AddComponent<MegaRamps>();
            _mega.transform.SetParent(_runRoot, false);
            _mega.Init(World);
            _ferry = null;
            _ferryHailed = _ferryRode = false;
            if (World.FerryWest is { } ferryWest && World.FerryEast is { } ferryEast)
            {
                _ferry = new GameObject("Ferry").AddComponent<Ferry>();
                _ferry.transform.SetParent(_runRoot, false);
                _ferry.Init(World.TileCenter(ferryWest), World.TileCenter(ferryEast));
            }
            // Floating jump ramps out on the river (seeded; clear of the bridges and of the ferry's crossing).
            _waterRamps = new GameObject("WaterRamps").AddComponent<WaterRamps>();
            _waterRamps.transform.SetParent(_runRoot, false);
            _waterRamps.Init(World, worldSeed, World.FerryWest is { } landing ? new[] { World.TileCenter(landing) } : null);
            _waterRamps.Jumped += speed =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += WaterRamps.JumpBonus;
                Combo(WaterRamps.JumpBonus);
                _run.Jumps++;
                _hud.Toast("BOAT JUMP!  +" + WaterRamps.JumpBonus);
            };
            _hideouts = new GameObject("Hideouts").AddComponent<Hideouts>();
            _hideouts.transform.SetParent(_runRoot, false);
            _hideouts.Init(World, worldSeed);
            _hideUntil = 0f;
            _holiday = null;
            if (Holiday.Season)
            {
                // December: a tree, street lights and gifts to find.
                _holiday = new GameObject("Holiday").AddComponent<Holiday>();
                _holiday.transform.SetParent(_runRoot, false);
                string today = DailyChallenge.DayKey(System.DateTime.Now);
                if (Progress.Data.giftDay != today)
                {
                    Progress.Data.giftDay = today;
                    Progress.Data.giftsToday = 0;
                }
                _holiday.Init(World, _testDrive != null ? Holiday.Gifts : Progress.Data.giftsToday);
                _holiday.GiftFound += at =>
                {
                    if (State != GameState.Playing || _testDrive != null)
                        return;
                    int cash = Mathf.RoundToInt(Holiday.GiftCash * Rules.CashMultiplier * (_daily?.CashMult ?? 1f));
                    Progress.Data.giftsToday++;
                    Progress.Data.cash += cash;          // straight into the bank: the gift is used up for today even if the run is lost
                    Progress.Data.totalCashEarned += cash;
                    Sound.Play(Sfx.Jingle, null, 0.6f, 1.4f);
                    _hud.Toast($"A GIFT!  +${cash}");
                };
            }
            _buskers = new GameObject("Buskers").AddComponent<Buskers>();
            _buskers.transform.SetParent(_runRoot, false);
            _buskers.Init(World, worldSeed);
            _tows = new GameObject("TowTrucks").AddComponent<TowTrucks>();
            _tows.transform.SetParent(_runRoot, false);
            _tows.Init(World);
            _carts = new GameObject("FoodCarts").AddComponent<FoodCarts>();
            _carts.transform.SetParent(_runRoot, false);
            _carts.Init(World, worldSeed);
            _towers = new GameObject("WaterTowers").AddComponent<WaterTowers>();
            _towers.transform.SetParent(_runRoot, false);
            _towers.Init(World);
            _balls = new GameObject("WreckingBalls").AddComponent<WreckingBalls>();
            _balls.transform.SetParent(_runRoot, false);
            _balls.Init(World);
            _skyCash = new GameObject("SkyCash").AddComponent<SkyCash>();
            _skyCash.transform.SetParent(_runRoot, false);
            _skyCash.Init(_props, World, worldSeed);
            _fireRings = new GameObject("FireRings").AddComponent<FireRings>();
            _fireRings.transform.SetParent(_runRoot, false);
            _fireRings.Init(_props.Ramps, _skyCash.AllPositions, World, worldSeed);
            _driftZones = new GameObject("DriftZones").AddComponent<DriftZones>();
            _driftZones.transform.SetParent(_runRoot, false);
            _driftZones.Init(World, worldSeed);
            if (!_goldenHooked)
            {
                TrafficCar.GoldenRammed += OnGoldenRammed;
                TrafficCar.TankerHit += OnTankerHit;
                HydraulicsAbility.ClearedCar += OnBouncedOverCar;
                TrafficCar.CashVanHit += OnCashVanHit;
                TrafficCar.CashSpilled += OnCashSpilled;
                TrafficCar.FireworksWentUp += OnFireworksWentUp;
                TrafficCar.CementSpilled += OnCementSpilled;
                TrafficCar.CansScattered += OnCansScattered;
                _goldenHooked = true;
            }
            _goldenNext = Time.time + Random.Range(60f, 120f);
            _tankerAnnounced = _transporterAnnounced = _cashVanAnnounced = _fireworksAnnounced = false;
            _fireworksNext = Time.time + Random.Range(50f, 100f);
            _mixerAnnounced = false;
            _weddingAnnounced = false;
            _weddingNext = Time.time + Random.Range(60f, 120f);
            _mixerNext = Time.time + Random.Range(40f, 90f);
            _cashVanNext = Time.time + Random.Range(40f, 80f);
            _stripsCleared.Clear();
            _stripsOver.Clear();
            _tipTimer = 25f;
            _tipPending = false;
            _rainbow = new GameObject("Rainbow").AddComponent<Rainbow>();
            _rainbow.transform.SetParent(_runRoot, false);
            _rainbow.Init(World);
            _speedZones = new GameObject("SpeedZones").AddComponent<SpeedZones>();
            _speedZones.transform.SetParent(_runRoot, false);
            _speedZones.Clocked += (kmh, medal) =>
            {
                if (State != GameState.Playing)
                    return;
                if (medal == 0)
                {
                    _hud.Toast($"SPEED ZONE: {kmh} KM/H - NEEDS {SpeedZones.BronzeKmh}+");
                    return;
                }
                int points = SpeedZones.Bonus[medal];
                _bonus += points;
                Combo(points);
                Sound.Play(medal == 3 ? Sfx.Jingle : Sfx.Quest, null, 0.9f, 1f + medal * 0.1f);
                _hud.Toast($"SPEED ZONE: {kmh} KM/H  {SpeedZones.MedalNames[medal]}!  +{points}");
            };
            _junkyards = new GameObject("Junkyards").AddComponent<Junkyards>();
            _junkyards.transform.SetParent(_runRoot, false);
            _junkyards.Init(World, worldSeed, _props.RampPositions, _fireRings.Feet);
            _junkyards.Jumped += speed =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += Junkyards.JumpBonus;
                _run.Jumps++;
                Combo(Junkyards.JumpBonus);
                Sound.Play(Sfx.Ramp, null, 1f, 0.75f);
                Effects.Shake(0.4f);
                _hud.Toast("JUNKYARD JUMP!  +" + Junkyards.JumpBonus);
            };
            _junkyards.Bounced += () => _hud.Toast("SOLID SCRAP!  HIT THE LOW END FAST");
            _junkyards.CopCrashed += cop =>
            {
                if (State == GameState.Playing)
                    Combo(50);
            };
            // The demolition derby ring (after the scrap heaps and hoops: it keeps clear of them and of the ramps).
            _derby = new GameObject("DerbyRing").AddComponent<DerbyRing>();
            _derby.transform.SetParent(_runRoot, false);
            // It is only built where it can run: the open modes, not a daily or a test drive (an unbuilt ring is nowhere:
            // no icon, nothing kept clear of it).
            if (RunMode is GameMode.Classic or GameMode.FreeRoam && _daily == null && _testDrive == null)
                _derby.Init(World, System.Linq.Enumerable.Concat(System.Linq.Enumerable.Concat(_props.RampPositions, _junkyards.Positions), _fireRings.Feet));
            _derby.Started += () =>
            {
                _hud.Toast("DEMOLITION DERBY!  SURVIVE 60 SECONDS");
                _hud.Radio("ANNOUNCER: THE GATE IS DOWN! FOUR BANGERS, ONE MINUTE - EVERY WRECK PAYS!");
            };
            _derby.Wrecked += count =>
            {
                if (State != GameState.Playing)
                    return;
                int cash = Mathf.RoundToInt(DerbyRing.WreckCash * Rules.CashMultiplier);
                _runCash += cash;
                _run.Smashed++;
                Combo(100);
                Sound.Play(Sfx.Cash, null, 0.8f, 1.1f);
                _hud.Toast($"BANGER WRECKED!  +${cash}");
            };
            _derby.Finished += (survived, wrecks) =>
            {
                if (State != GameState.Playing)
                    return;
                if (!survived)
                {
                    _hud.Toast($"DERBY OVER - {wrecks} WRECKED");
                    return;
                }
                int cash = Mathf.RoundToInt(DerbyRing.SurvivalCash * Rules.CashMultiplier);
                _runCash += cash;
                Sound.Play(Sfx.Jingle, null, 1f, 1.1f);
                _hud.Toast($"DERBY SURVIVED!  +${cash}  ({wrecks} WRECKED)");
                _hud.Radio("ANNOUNCER: THEY'RE STILL ROLLING! WHAT A DRIVE!");
            };
            // The circus cannon in a park (seeded: the same place and the same shots for everyone on this map).
            _cannon = new GameObject("CircusCannon").AddComponent<CircusCannon>();
            _cannon.transform.SetParent(_runRoot, false);
            // (Things standing in the parks with no collider of their own: the park ramps, and the big tree in December.)
            var inParks = new List<Vector3>(_props.RampPositions);
            inParks.AddRange(_junkyards.Positions);
            inParks.AddRange(_fireRings.Feet);
            if (_holiday != null && _holiday.TreePosition.HasValue)
                inParks.Add(_holiday.TreePosition.Value);
            inParks.AddRange(_hideouts.Positions);           // (a lock-up on a park's kerb stands a few metres inside the park)
            _cannon.Init(World, worldSeed, inParks);
            _cannon.Lit += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("THE FUSE IS LIT!  HOLD ON");
            };
            _cannon.Fired += shot =>
            {
                if (State != GameState.Playing)
                    return;
                int points = shot == 1 ? CircusCannon.FirstShot : CircusCannon.LaterShot;
                _bonus += points;
                Combo(points);
                _run.Jumps++;
                _hud.Toast($"HUMAN CANNONBALL!  +{points}");
                if (shot == 1)
                    _hud.Radio("RINGMASTER: LADIES AND GENTLEMEN - THE FLYING GETAWAY CAR!");
            };
            // A giant football and a goal in another park (seeded; never the cannon's park).
            _football = new GameObject("GiantFootball").AddComponent<GiantFootball>();
            _football.transform.SetParent(_runRoot, false);
            if (_cannon.Exists)
                inParks.Add(_cannon.Position);
            _football.Init(World, worldSeed, inParks);      // (it skips any park that has one of these in it)
            _football.Goal += count =>
            {
                if (State != GameState.Playing)
                    return;
                int points = count == 1 ? GiantFootball.FirstGoal : GiantFootball.LaterGoal;
                _bonus += points;
                Combo(points);
                _hud.Toast($"GOAL!  +{points}");
                if (count == 1)
                    _hud.Radio("COMMENTATOR: AND IT'S IN! WHAT A FINISH FROM THE GETAWAY DRIVER!");
            };
            // The skate park's half-pipe, in a park of its own (seeded).
            if (_football.Exists)
                inParks.Add(_football.Spot);
            _halfPipe = new GameObject("HalfPipe").AddComponent<HalfPipe>();
            _halfPipe.transform.SetParent(_runRoot, false);
            _halfPipe.Init(World, worldSeed, inParks);
            if (_halfPipe.Exists)
                inParks.Add(_halfPipe.Centre);
            _halfPipe.Air += (chain, points) =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += points;
                Combo(points);
                if (chain == 1)
                    _run.Jumps++;                   // (a whole row of airs is one jump for the quests and the grade)
                _hud.Toast(chain switch
                {
                    1 => $"AIR!  +{points}",
                    2 => $"DOUBLE AIR!  +{points}",
                    3 => $"TRIPLE AIR!  +{points}",
                    _ => $"{chain} AIRS IN A ROW!  +{points}",
                });
            };
            // A pinata in a park of its own (seeded).
            _pinata = new GameObject("Pinata").AddComponent<Pinata>();
            _pinata.transform.SetParent(_runRoot, false);
            _pinata.Init(World, worldSeed, inParks);
            if (_pinata.Exists)
                inParks.Add(_pinata.Position);
            _pinata.Hit += left =>
            {
                if (State == GameState.Playing)
                    _hud.Toast(left == 1 ? "PINATA!  ONE MORE HIT" : $"PINATA!  {left} MORE HITS");
            };
            _pinata.Burst += at =>
            {
                if (State != GameState.Playing)
                    return;
                // The cash lands in a ring round where it hung (always the same ring: a daily is the same for everyone).
                int spilled = 0;
                for (int i = 0; i < Pinata.Stacks; i++)
                {
                    float a = i * Mathf.PI * 2f / Pinata.Stacks;
                    var spot = at + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * (i % 2 == 0 ? 4f : 6.5f);
                    if (World.IsWater(spot) || World.IsBlocked(spot, 0.8f))
                        continue;
                    _coins.AddAt(spot);
                    spilled++;
                }
                _bonus += Pinata.BurstBonus;
                Combo(Pinata.BurstBonus);
                Sound.Play(Sfx.Cash, null, 1f, 1f);
                _hud.Toast($"PINATA BURST!  CASH EVERYWHERE  +{Pinata.BurstBonus}");
            };
            // Giant dominoes in a park of their own (seeded).
            _dominoes = new GameObject("GiantDominoes").AddComponent<GiantDominoes>();
            _dominoes.transform.SetParent(_runRoot, false);
            _dominoes.Init(World, worldSeed, inParks);
            if (_dominoes.Exists)
            {
                inParks.Add(_dominoes.Centre);
                // (The whole row, not just its middle: it is 25 m long and has no walls, and things placed later go by this list.)
                for (int i = 0; i < GiantDominoes.Count; i++)
                    inParks.Add(_dominoes.Position(i));
            }
            _dominoes.Toppled += (down, points) =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += points;
                if (down == 1)
                {
                    Combo(points);
                    _hud.Toast("DOMINOES!");
                }
            };
            _dominoes.AllDown += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += GiantDominoes.AllDownBonus;
                Combo(GiantDominoes.AllDownBonus);
                Sound.Play(Sfx.Jingle, null, 0.8f, 1.1f);
                _hud.Toast($"ALL {GiantDominoes.Count} DOWN!  +{GiantDominoes.AllDownBonus}");
            };
            // A bouncy castle in a park of its own, if there is one left (seeded).
            _castle = new GameObject("BouncyCastle").AddComponent<BouncyCastle>();
            _castle.transform.SetParent(_runRoot, false);
            _castle.Init(World, worldSeed, inParks);
            if (_castle.Exists)
                inParks.Add(_castle.Position);
            _castle.Bounced += (bounce, height) =>
            {
                if (State != GameState.Playing)
                    return;
                int points = bounce == 1 ? BouncyCastle.FirstBounce : BouncyCastle.LaterBounce;
                _bonus += points;
                Combo(points);
                _hud.Toast($"BOING!  +{points}");
            };
            // The airliner on the airfield's south strip, and its jet blast (the timing is seeded).
            var onTheStrip = new List<Vector3>(inParks);
            if (_derby != null && _derby.Exists)
                onTheStrip.Add(_derby.Centre);
            _jetBlast = new GameObject("JetBlast").AddComponent<JetBlast>();
            _jetBlast.transform.SetParent(_runRoot, false);
            _jetBlast.Init(World, worldSeed, onTheStrip);
            _jetBlast.Spooling += () =>
            {
                if (State == GameState.Playing && Vector3.Distance(PlayerPos, _jetBlast.Tail) < 80f)
                    _hud.Toast("JET ENGINES SPOOLING UP!");
            };
            _jetBlast.Boosted += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += JetBlast.BoostBonus;
                Combo(JetBlast.BoostBonus);
                _hud.Toast("JET BLAST!  +" + JetBlast.BoostBonus);
            };
            _jetBlast.CopFlung += cop =>
            {
                if (State != GameState.Playing)
                    return;
                Combo(JetBlast.BoostBonus);
                _hud.Toast("COP BLOWN AWAY!");
            };
            _blimp = null;
            _nets = null;
            if (Rules.Police)
            {
                _nets = new GameObject("HeliNets").AddComponent<HeliNets>();
                _nets.transform.SetParent(_runRoot, false);
                _nets.Released += () =>
                {
                    _hud.Toast("NET INCOMING!  GET OUT OF THE RED RING");
                    _hud.Radio("AIR UNIT: NET AWAY!");
                };
                _nets.Landed += result =>
                {
                    if (State != GameState.Playing)
                        return;
                    switch (result)
                    {
                        case HeliNets.Result.Caught:
                            _hud.Toast("NETTED!");
                            Effects.Shake(0.4f);
                            break;
                        case HeliNets.Result.SlidOff:
                            // It came down on the car, but the shield was up (or the car had just vanished): no harm, no prize.
                            _hud.Toast("THE NET SLID OFF");
                            break;
                        case HeliNets.Result.Dodged:
                            _bonus += HeliNets.DodgeBonus;
                            Combo(HeliNets.DodgeBonus);
                            _hud.Toast("NET DODGED!  +" + HeliNets.DodgeBonus);
                            break;
                    }
                };
                _blimp = new GameObject("NewsBlimp").AddComponent<NewsBlimp>();
                _blimp.transform.SetParent(_runRoot, false);
            }
            // Runaway shopping trolleys in the downtown gutters.
            _trolleys = new GameObject("ShoppingTrolleys").AddComponent<ShoppingTrolleys>();
            _trolleys.transform.SetParent(_runRoot, false);
            _trolleys.Init(World);
            _trolleyToasted = false;
            _trolleys.Smashed += at =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += ShoppingTrolleys.Bonus;
                Combo(ShoppingTrolleys.Bonus);
                if (!_trolleyToasted)
                {
                    // (Only the first one of a run gets a banner, like the tumbleweeds.)
                    _trolleyToasted = true;
                    _hud.Toast("RUNAWAY TROLLEY!  +" + ShoppingTrolleys.Bonus);
                }
            };
            // Tumbleweeds on the wind out in the desert.
            _tumbleweeds = new GameObject("Tumbleweeds").AddComponent<Tumbleweeds>();
            _tumbleweeds.transform.SetParent(_runRoot, false);
            _tumbleweeds.Init(World);
            _tumbleweedToasted = false;
            _tumbleweeds.Smashed += at =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += Tumbleweeds.Bonus;
                Combo(Tumbleweeds.Bonus);
                if (!_tumbleweedToasted)
                {
                    // (Only the first one of a run gets a banner: after that the combo ticking up says enough.)
                    _tumbleweedToasted = true;
                    _hud.Toast("TUMBLEWEED!  +" + Tumbleweeds.Bonus);
                }
            };
            // Steam manholes downtown (seeded, like the roadworks).
            _manholes = new GameObject("SteamManholes").AddComponent<SteamManholes>();
            _manholes.transform.SetParent(_runRoot, false);
            _manholes.Init(World, worldSeed, World.SpawnPosition);
            _manholes.Popped += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += SteamManholes.PopBonus;
                Combo(SteamManholes.PopBonus);
                Sound.Play(Sfx.Ramp, null, 0.8f, 1.2f);
                _hud.Toast("MANHOLE POP!  +" + SteamManholes.PopBonus);
            };
            _manholes.CopBlown += cop =>
            {
                if (State != GameState.Playing)
                    return;
                Combo(SteamManholes.PopBonus);
                _hud.Toast("COP STEAMED!");
            };
            _rollers = new GameObject("Steamrollers").AddComponent<Steamrollers>();
            _rollers.transform.SetParent(_runRoot, false);
            _rollers.Init(World, World.SpawnPosition, worldSeed);   // (the new car isn't there yet: PlayerPos is still last run's)
            _rollers.Flattened += at =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += Steamrollers.FlattenBonus;
                Combo(Steamrollers.FlattenBonus);
                _hud.Toast("FLATTENED!  +" + Steamrollers.FlattenBonus);
            };
            _speedZones.Init(World, worldSeed, World.SpawnPosition);   // after the roadworks: zones avoid those streets
            // Oil drums by the road in the industrial zone (seeded).
            _oilDrums = new GameObject("OilDrums").AddComponent<OilDrums>();
            _oilDrums.transform.SetParent(_runRoot, false);
            _oilDrums.Init(World, worldSeed, World.SpawnPosition);
            _oilSpillAnnounced = false;
            _oilDrums.Spilled += byPlayer =>
            {
                if (State != GameState.Playing || !byPlayer)
                    return;
                _hud.Toast("OIL SPILL!  MIND THE SLICK");
                if (!_oilSpillAnnounced && Rules.Police)
                {
                    _oilSpillAnnounced = true;
                    _hud.Radio("DISPATCH: OIL ALL OVER THE ROAD IN THE INDUSTRIAL ZONE - ALL UNITS TAKE CARE");
                }
            };
            _oilDrums.CopSlipped += cop =>
            {
                // (Only a spin-out the player is there to see counts: drums get knocked over all across the zone.)
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 90f)
                    return;
                _bonus += OilDrums.SlipBonus;
                Combo(OilDrums.SlipBonus);
                _hud.Toast("COP ON THE OIL!  +" + OilDrums.SlipBonus);
            };
            // Toll plazas (seeded; clear of the roadworks, the manholes and the speed traps).
            var noTolls = new List<Vector3>(Steamrollers.Centres);
            noTolls.AddRange(_manholes.Positions);
            noTolls.AddRange(_speedZones.Positions);
            noTolls.AddRange(_oilDrums.Positions);
            // (Things on the kerb with no collider for the plaza to see: garage doors, food carts, buskers.)
            noTolls.AddRange(_hideouts.Positions);
            noTolls.AddRange(_carts.Positions);
            noTolls.AddRange(_buskers.Positions);
            _tolls = new GameObject("TollBooths").AddComponent<TollBooths>();
            _tolls.transform.SetParent(_runRoot, false);
            _tolls.Init(World, worldSeed, World.SpawnPosition, noTolls);
            // Cattle crossings on the farm roads (seeded; clear of all of the above and of the toll plazas).
            var noCows = new List<Vector3>(noTolls);
            noCows.AddRange(_tolls.Positions);
            _cattle = new GameObject("CattleCrossing").AddComponent<CattleCrossing>();
            _cattle.transform.SetParent(_runRoot, false);
            _cattle.Init(World, worldSeed, World.SpawnPosition, noCows);
            // Blasting sites on the desert roads (seeded; clear of everything above and of what stands in the desert lots).
            var noBlasting = new List<Vector3>(noCows);
            noBlasting.AddRange(_cattle.Positions);
            noBlasting.AddRange(inParks);
            if (_derby != null && _derby.Exists)
                noBlasting.Add(_derby.Centre);
            _dynamite = new GameObject("DynamitePlungers").AddComponent<DynamitePlungers>();
            _dynamite.transform.SetParent(_runRoot, false);
            _dynamite.Init(World, worldSeed, World.SpawnPosition, noBlasting);
            _dynamite.Blown += caught =>
            {
                if (State != GameState.Playing)
                    return;
                int points = DynamitePlungers.BlastBonus + caught * DynamitePlungers.CaughtBonus;
                _bonus += points;
                Combo(points);
                _hud.Toast(caught > 0 ? $"ROCKSLIDE!  {caught} POLICE UNDER IT  +{points}" : $"ROCKSLIDE!  THE ROAD IS BLOCKED  +{points}");
                if (Rules.Police)
                    _hud.Radio("DISPATCH: THE DESERT ROAD IS BLOCKED BY A ROCKSLIDE - FIND ANOTHER WAY ROUND");
            };
            // Windmills at the edge of the farm fields, sails across the kerbside lane (seeded).
            var noMills = new List<Vector3>(noBlasting);
            noMills.AddRange(_dynamite.Positions);
            _windmills = new GameObject("Windmills").AddComponent<Windmills>();
            _windmills.transform.SetParent(_runRoot, false);
            _windmills.Init(World, worldSeed, World.SpawnPosition, noMills);
            _windmills.Threaded += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += Windmills.ThreadBonus;
                Combo(Windmills.ThreadBonus);
                _hud.Toast("THREADED THE SAILS!  +" + Windmills.ThreadBonus);
            };
            _windmills.PlayerSwatted += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("SWATTED BY THE WINDMILL!");
            };
            _windmills.CopSwatted += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 90f)
                    return;
                _bonus += Windmills.SwatBonus;
                Combo(Windmills.SwatBonus);
                _hud.Toast("COP SWATTED BY THE WINDMILL!  +" + Windmills.SwatBonus);
            };
            // Two subway tunnel mouths in town (seeded; clear of the lock-ups, carts, buskers, tolls and the rest).
            var noSubway = new List<Vector3>(noMills);
            noSubway.AddRange(_windmills.Positions);
            _subway = new GameObject("SubwayTunnels").AddComponent<SubwayTunnels>();
            _subway.transform.SetParent(_runRoot, false);
            _subway.Init(World, worldSeed, World.SpawnPosition, noSubway);
            _subwayShakeReady = 0f;
            _subway.Travelled += (from, to, first) =>
            {
                if (State != GameState.Playing)
                    return;
                _hud.Flash(Color.black, 0.9f);
                // The police fall for it once a minute: they go and look where you went in. Ride again sooner and
                // they have a car waiting at the other end, in a manner of speaking - they simply keep after you.
                bool shaken = Rules.Police && Time.time >= _subwayShakeReady;
                if (shaken)
                {
                    PoliceCar.LoseTrack(from, 6f);
                    _subwayShakeReady = Time.time + SubwayShakeEvery;
                }
                if (first)
                {
                    _bonus += SubwayTunnels.FirstRideBonus;
                    Combo(SubwayTunnels.FirstRideBonus);
                    _hud.Toast("TOOK THE SUBWAY!  +" + SubwayTunnels.FirstRideBonus);
                }
                else
                    _hud.Toast(shaken ? "SUBWAY!  THE POLICE HAVE LOST SIGHT OF YOU" : Rules.Police ? "SUBWAY!  (THE POLICE ARE WISE TO IT FOR A MINUTE)" : "SUBWAY!");
            };
            // The flying saucer over a farm field after dark (seeded; not over the cows, the mills or a blasting site).
            var noUfo = new List<Vector3>(noSubway);
            _ufo = new GameObject("AbductionUfo").AddComponent<AbductionUfo>();
            _ufo.transform.SetParent(_runRoot, false);
            _ufo.Init(World, worldSeed, noUfo);
            _ufoAnnounced = false;
            _ufo.Caught += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("THE BEAM HAS YOU!");
            };
            _ufo.Abducted += ride =>
            {
                if (State != GameState.Playing)
                    return;
                int points = ride == 1 ? AbductionUfo.FirstRide : AbductionUfo.LaterRide;
                _bonus += points;
                Combo(points);
                _hud.Toast($"ABDUCTED!  +{points}");
            };
            // Mud across one side of the road by the farm gates (seeded).
            var noMud = new List<Vector3>(noUfo);
            if (_ufo.Exists)
                noMud.Add(_ufo.Spot);
            _mud = new GameObject("MudPatches").AddComponent<MudPatches>();
            _mud.transform.SetParent(_runRoot, false);
            _mud.Init(World, worldSeed, World.SpawnPosition, noMud);
            _mudToasted = false;
            _mud.Entered += () =>
            {
                if (State != GameState.Playing || _mudToasted)
                    return;
                _mudToasted = true;                 // (said once a run: after that the flying mud says it)
                _hud.Toast("MUD!  NO GRIP - GO ROUND");
            };
            _mud.CopBogged += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 90f)
                    return;
                _bonus += MudPatches.BogBonus;
                Combo(MudPatches.BogBonus);
                _hud.Toast("POLICE STUCK IN THE MUD!  +" + MudPatches.BogBonus);
            };
            // Beehives on the verge of the farm fields (seeded).
            var noHives = new List<Vector3>(noMud);
            noHives.AddRange(_mud.Positions);
            _beehives = new GameObject("Beehives").AddComponent<Beehives>();
            _beehives.transform.SetParent(_runRoot, false);
            _beehives.Init(World, worldSeed, World.SpawnPosition, noHives);
            _beesToasted = false;
            _beehives.Released += () =>
            {
                if (State != GameState.Playing || _beesToasted)
                    return;
                _beesToasted = true;
                _hud.Toast(Rules.Police ? "BEES!  THEY HATE SIRENS" : "BEES!");
            };
            _beehives.Stung += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 110f)
                    return;
                _bonus += Beehives.StingBonus;
                Combo(Beehives.StingBonus);
                _hud.Toast("THE BEES ARE ON THE POLICE!  +" + Beehives.StingBonus);
            };
            // A paint lorry on its side downtown, and its three puddles (seeded).
            var noPaint = new List<Vector3>(noHives);
            noPaint.AddRange(_subway.Positions);
            _paint = new GameObject("PaintSpill").AddComponent<PaintSpill>();
            _paint.transform.SetParent(_runRoot, false);
            _paint.Init(World, worldSeed, World.SpawnPosition, noPaint);
            _paint.Dipped += (colour, pays) =>
            {
                if (State != GameState.Playing)
                    return;
                if (!pays)
                    return;
                _bonus += PaintSpill.PaintBonus;
                Combo(PaintSpill.PaintBonus);
                _hud.Toast("PAINT JOB!  +" + PaintSpill.PaintBonus);
            };
            // Speed bumps on the suburban streets (seeded).
            var noBumps = new List<Vector3>(noPaint);
            if (_paint.Exists)
                noBumps.Add(_paint.Position);
            _speedBumps = new GameObject("SpeedBumps").AddComponent<SpeedBumps>();
            _speedBumps.transform.SetParent(_runRoot, false);
            _speedBumps.Init(World, worldSeed, World.SpawnPosition, noBumps);
            _bumpToasted = false;
            _speedBumps.Air += speed =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += SpeedBumps.AirBonus;
                Combo(SpeedBumps.AirBonus);
                if (!_bumpToasted)
                {
                    // (Only the first of a run gets a banner: after that the combo ticking up says enough.)
                    _bumpToasted = true;
                    _hud.Toast("SPEED BUMP AIR!  +" + SpeedBumps.AirBonus);
                }
            };
            // Two workers with a sheet of glass, crossing a downtown street (seeded).
            var noGlass = new List<Vector3>(noBumps);
            noGlass.AddRange(_speedBumps.Positions);
            _glass = new GameObject("GlassCarriers").AddComponent<GlassCarriers>();
            _glass.transform.SetParent(_runRoot, false);
            _glass.Init(World, worldSeed, World.SpawnPosition, noGlass);
            _glassSmashed = 0;
            _glass.Smashed += (byPlayer, pays) =>
            {
                if (State != GameState.Playing || !byPlayer || !pays)
                    return;
                int prize = _glassSmashed++ == 0 ? GlassCarriers.FirstBonus : GlassCarriers.LaterBonus;
                _bonus += prize;
                Combo(prize);
                _hud.Toast((prize == GlassCarriers.FirstBonus ? "CLASSIC!  +" : "THROUGH THE GLASS!  +") + prize);
                if (prize == GlassCarriers.FirstBonus)
                    _hud.Radio("GLAZIER: THAT IS THE THIRD ONE THIS WEEK!");
            };
            // A piano on a crane hook over a downtown street (seeded).
            var noPiano = new List<Vector3>(noGlass);
            noPiano.AddRange(_glass.Positions);
            _piano = new GameObject("PianoDrop").AddComponent<PianoDrop>();
            _piano.transform.SetParent(_runRoot, false);
            _piano.Init(World, worldSeed, World.SpawnPosition, noPiano);
            _pianoWarned = false;
            _piano.Snapped += () =>
            {
                if (State != GameState.Playing || _pianoWarned)
                    return;
                _pianoWarned = true;
                _hud.Radio("CRANE DRIVER: THE ROPE! LOOK OUT BELOW!");
            };
            _piano.Flattened += (cop, wrecked) =>
            {
                if (State != GameState.Playing)
                    return;
                int prize = wrecked ? PianoDrop.FlatBonus : PianoDrop.DentBonus;
                _bonus += prize;
                Combo(prize);
                _hud.Toast((wrecked ? "FLAT NOTE!  +" : "OUT OF TUNE!  +") + prize);
            };
            // A balloon arch over a street or two (seeded).
            var noArch = new List<Vector3>(noPiano);
            noArch.AddRange(_piano.Positions);
            _arch = new GameObject("BalloonArch").AddComponent<BalloonArch>();
            _arch.transform.SetParent(_runRoot, false);
            _arch.Init(World, worldSeed, World.SpawnPosition, noArch);
            _arch.Burst += popped =>
            {
                if (State != GameState.Playing)
                    return;
                int prize = popped * BalloonArch.PopBonus;
                _bonus += prize;
                Combo(prize);
                _hud.Toast("POP! POP! POP!  +" + prize);
            };
            _arch.Sweep += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += BalloonArch.SweepBonus;
                Combo(BalloonArch.SweepBonus);
                _hud.Toast("EVERY LAST BALLOON!  +" + BalloonArch.SweepBonus);
            };
            // Rows of parking meters along downtown kerbs (seeded).
            var noMeters = new List<Vector3>(noArch);
            noMeters.AddRange(_arch.Positions);
            _parkingMeters = new GameObject("ParkingMeters").AddComponent<ParkingMeters>();
            _parkingMeters.transform.SetParent(_runRoot, false);
            _parkingMeters.Init(World, worldSeed, World.SpawnPosition, noMeters);
            _meterToasted = false;
            _parkingMeters.MeterDown += (at, coinAt, coin, rowDone) =>
            {
                if (State != GameState.Playing)
                    return;
                int prize = ParkingMeters.MeterBonus + (rowDone ? ParkingMeters.RowBonus : 0);
                _bonus += prize;
                Combo(prize);
                // Every second one leaves a cash stack by the kerb.
                if (coin && _coins != null && !World.IsWater(coinAt))
                    _coins.AddAt(coinAt);
                if (rowDone)
                    _hud.Toast("THE WHOLE ROW!  +" + ParkingMeters.RowBonus);
                else if (!_meterToasted)
                {
                    _meterToasted = true;
                    _hud.Toast("PARKING METERS!  COINS EVERYWHERE");
                }
            };
            // Riding the rails (nothing to place: it is the railway line itself).
            _railRider = new GameObject("RailRider").AddComponent<RailRider>();
            _railRider.transform.SetParent(_runRoot, false);
            _railRider.Started += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("RAIL RIDER!  STAY ON FOR MORE");
            };
            _railRider.Paid += points =>
            {
                if (State == GameState.Playing)
                    _bonus += points;
            };
            _railRider.Milestone += (metres, prize) =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += prize;
                Combo(prize);
                _hud.Toast("RAIL RIDER  " + (int)metres + " M!  +" + prize);
            };
            // Wet cement (laid by a rammed cement mixer: nothing until then).
            _cement = new GameObject("CementSpill").AddComponent<CementSpill>();
            _cement.transform.SetParent(_runRoot, false);
            _cement.Driven += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("WET CEMENT!  MIND YOUR TYRES");
            };
            _cement.Stuck += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 110f)
                    return;
                _bonus += CementSpill.StuckBonus;
                Combo(CementSpill.StuckBonus);
                _hud.Toast("POLICE CAR IN THE CEMENT!  +" + CementSpill.StuckBonus);
            };
            // The tin cans off a rammed wedding car (nothing until then).
            _cans = new GameObject("TinCans").AddComponent<TinCans>();
            _cans.transform.SetParent(_runRoot, false);
            _cans.Tripped += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 110f)
                    return;
                _bonus += TinCans.TripBonus;
                Combo(TinCans.TripBonus);
                _hud.Toast("POLICE CAR ON THE TIN CANS!  +" + TinCans.TripBonus);
            };
            // Round hay bales on the verges of the farm roads (seeded).
            var noHay = new List<Vector3>(noGlass);
            noHay.AddRange(_beehives.Positions);
            _hay = new GameObject("HayBales").AddComponent<HayBales>();
            _hay.transform.SetParent(_runRoot, false);
            _hay.Init(World, worldSeed, World.SpawnPosition, noHay);
            _hayToasted = false;
            _hay.Kicked += first =>
            {
                if (State != GameState.Playing || !first)
                    return;
                _bonus += HayBales.KickBonus;
                Combo(HayBales.KickBonus);
                if (!_hayToasted)
                {
                    _hayToasted = true;
                    _hud.Toast("HAY BALE ROLLING!  +" + HayBales.KickBonus);
                }
            };
            _hay.Strike += (cop, bowled) =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 110f)
                    return;
                int prize = bowled ? HayBales.StrikeBonus : HayBales.StrawBonus;
                _bonus += prize;
                Combo(prize);
                _hud.Toast((bowled ? "BOWLED OVER!  +" : "HAY FEVER!  +") + prize);
            };
            // Scarecrows in the farm fields, and their crows (seeded).
            var noScare = new List<Vector3>(noHay);
            noScare.AddRange(_hay.Positions);
            _scarecrows = new GameObject("Scarecrows").AddComponent<Scarecrows>();
            _scarecrows.transform.SetParent(_runRoot, false);
            _scarecrows.Init(World, worldSeed, World.SpawnPosition, noScare);
            _crowCoverReady = 0f;
            _scarecrows.Scared += at =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += Scarecrows.ScareBonus;
                Combo(Scarecrows.ScareBonus);
                // With the police after the car, the cloud of crows hides it for a few seconds (not every time).
                bool cover = Rules.Police && ActivePolice().Count > 0 && Time.time >= _crowCoverReady;
                if (cover)
                {
                    _crowCoverReady = Time.time + Scarecrows.CoverEvery;
                    PoliceCar.LoseTrack(at, Scarecrows.CoverFor);
                }
                _hud.Toast((cover ? "LOST IN THE CROWS!  +" : "CROWS UP!  +") + Scarecrows.ScareBonus);
            };
            // Geysers up through the desert roads (seeded, and timed by the run clock).
            var noGeyser = new List<Vector3>(noScare);
            noGeyser.AddRange(_scarecrows.Positions);
            _geysers = new GameObject("Geysers").AddComponent<Geysers>();
            _geysers.transform.SetParent(_runRoot, false);
            _geysers.Init(World, worldSeed, World.SpawnPosition, noGeyser);
            _geysers.Launched += height =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += Geysers.AirBonus;
                Combo(Geysers.AirBonus);
                _hud.Toast("THAR SHE BLOWS!  +" + Geysers.AirBonus);
            };
            _geysers.Tossed += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 110f)
                    return;
                _bonus += Geysers.TossBonus;
                Combo(Geysers.TossBonus);
                _hud.Toast("POLICE CAR IN THE GEYSER!  +" + Geysers.TossBonus);
            };
            // The scrapyard magnet over an industrial street (seeded).
            var noMagnet = new List<Vector3>(noGeyser);
            noMagnet.AddRange(_geysers.Positions);
            _magnet = new GameObject("ScrapMagnet").AddComponent<ScrapMagnet>();
            _magnet.transform.SetParent(_runRoot, false);
            _magnet.Init(World, worldSeed, World.SpawnPosition, noMagnet);
            _magnetAnnounced = false;
            _magnet.Caught += cop =>
            {
                if (State == GameState.Playing && cop != null && Vector3.Distance(cop.transform.position, PlayerPos) < 150f)
                    _hud.Toast("THE MAGNET HAS ONE!");
            };
            _magnet.Dropped += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += ScrapMagnet.ScrapBonus;
                Combo(ScrapMagnet.ScrapBonus);
                _hud.Toast("SCRAPPED!  +" + ScrapMagnet.ScrapBonus);
                if (!_magnetAnnounced)
                {
                    _magnetAnnounced = true;
                    _hud.Radio("SCRAP MERCHANT: ANOTHER ONE FOR THE CRUSHER. KEEP THEM COMING");
                }
            };
            // Pinball bumpers down the aisle of a downtown car park (seeded).
            var noPinball = new List<Vector3>(noMeters);
            noPinball.AddRange(_parkingMeters.Positions);
            _pinball = new GameObject("PinballBumpers").AddComponent<PinballBumpers>();
            _pinball.transform.SetParent(_runRoot, false);
            _pinball.Init(World, worldSeed, World.SpawnPosition, noPinball);
            _pinballToasted = false;
            _pinball.Bounced += which =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += PinballBumpers.BounceBonus;
                Combo(PinballBumpers.BounceBonus);
                if (!_pinballToasted)
                {
                    _pinballToasted = true;
                    _hud.Toast("PINBALL!  +" + PinballBumpers.BounceBonus + "  -  HIT ALL THREE");
                }
            };
            _pinball.Multiball += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += PinballBumpers.MultiballBonus;
                Combo(PinballBumpers.MultiballBonus);
                _hud.Toast("MULTIBALL!  +" + PinballBumpers.MultiballBonus);
            };
            _pinball.Tilt += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 110f)
                    return;
                _bonus += PinballBumpers.TiltBonus;
                Combo(PinballBumpers.TiltBonus);
                _hud.Toast("TILT!  POLICE CAR OFF THE BUMPER  +" + PinballBumpers.TiltBonus);
            };
            // Donut rings painted on quiet crossroads (seeded).
            var noDonut = new List<Vector3>(noMagnet);
            noDonut.AddRange(_magnet.Positions);
            noDonut.AddRange(_arch.Positions);
            _donuts = new GameObject("DonutRings").AddComponent<DonutRings>();
            _donuts.transform.SetParent(_runRoot, false);
            _donuts.Init(World, worldSeed, World.SpawnPosition, noDonut);
            _donuts.Donut += (inARow, prize) =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += prize;
                Combo(prize);
                _hud.Toast((prize == DonutRings.ColdDonut ? "DONUT!" : inARow == 1 ? "DONUT!" : inARow == 2 ? "DOUBLE DONUT!" : "TRIPLE DONUT!") + "  +" + prize);
            };
            // A slalom of cones down a quiet street, and of buoys down a reach of the river (seeded).
            var noSlalom = new List<Vector3>(noDonut);
            noSlalom.AddRange(_donuts.Positions);
            noSlalom.AddRange(_waterRamps.Positions);
            if (World.FerryWest is { } slalomWest && World.FerryEast is { } slalomEast)
            {
                // (The ferry's whole crossing, not just its landings.)
                for (int k = 0; k <= 6; k++)
                    noSlalom.Add(Vector3.Lerp(World.TileCenter(slalomWest), World.TileCenter(slalomEast), k / 6f));
            }
            _slalom = new GameObject("Slalom").AddComponent<Slalom>();
            _slalom.transform.SetParent(_runRoot, false);
            _slalom.Init(World, worldSeed, World.SpawnPosition, noSlalom);
            _slalomToasted = false;
            _slalom.Under += course =>
            {
                if (State != GameState.Playing || _slalomToasted)
                    return;
                _slalomToasted = true;
                _hud.Toast("SLALOM!  WEAVE THEM ALL, TOUCH NONE");
            };
            _slalom.Knocked += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("ONE DOWN!  IT WILL BE PUT BACK - TRY AGAIN");
            };
            _slalom.Done += (water, seconds, fast) =>
            {
                if (State != GameState.Playing)
                    return;
                int prize = Slalom.Bonus + (fast ? Slalom.FastBonus : 0);
                _bonus += prize;
                Combo(prize);
                _hud.Toast((fast ? "SLALOM - AND FAST!  " : "SLALOM!  ") + seconds.ToString("0.0") + " S  +" + prize);
            };
            // A shark circling in the river beyond each water ramp (seeded).
            _sharks = new GameObject("SharkFins").AddComponent<SharkFins>();
            _sharks.transform.SetParent(_runRoot, false);
            _sharks.Init(_waterRamps.Positions, worldSeed);
            _sharks.Jumped += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += SharkFins.JumpBonus;
                Combo(SharkFins.JumpBonus);
                _hud.Toast("JUMPED THE SHARK!  +" + SharkFins.JumpBonus);
            };
            // Factory chimneys whose smoke lies across an industrial street now and then (seeded, on the run clock).
            var noSmoke = new List<Vector3>(noSlalom);
            noSmoke.AddRange(_slalom.Positions);
            _smoke = new GameObject("FactorySmoke").AddComponent<FactorySmoke>();
            _smoke.transform.SetParent(_runRoot, false);
            _smoke.Init(World, worldSeed, World.SpawnPosition, noSmoke);
            _smoke.Hidden += () =>
            {
                if (State != GameState.Playing)
                    return;
                if (Rules.Police && ActivePolice().Count > 0)
                {
                    _bonus += FactorySmoke.HideBonus;
                    Combo(FactorySmoke.HideBonus);
                    _hud.Toast("LOST IN THE SMOKE!  +" + FactorySmoke.HideBonus);
                }
                else
                    _hud.Toast("FACTORY SMOKE - NOBODY CAN SEE YOU IN HERE");
            };
            // The wind tunnel: three giant fans along a desert road (seeded).
            var noFans = new List<Vector3>(noSmoke);
            noFans.AddRange(_smoke.Positions);
            _fans = new GameObject("GiantFans").AddComponent<GiantFans>();
            _fans.transform.SetParent(_runRoot, false);
            _fans.Init(World, worldSeed, World.SpawnPosition, noFans);
            _fans.Tailwind += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += GiantFans.TailwindBonus;
                Combo(GiantFans.TailwindBonus);
                _hud.Toast("TAILWIND!  +" + GiantFans.TailwindBonus);
            };
            // A marching band practising in a corner of a park (seeded; it can share a park with something in another corner).
            _band = new GameObject("MarchingBand").AddComponent<MarchingBand>();
            _band.transform.SetParent(_runRoot, false);
            _band.Init(World, worldSeed, inParks);
            _band.Scatter += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += MarchingBand.ScatterBonus;
                Combo(MarchingBand.ScatterBonus);
                _hud.Toast("STRIKE UP THE BAND!  +" + MarchingBand.ScatterBonus);
            };
            _band.TubaLanded += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += MarchingBand.TubaBonus;
                Combo(MarchingBand.TubaBonus);
                _hud.Toast("TUBA ON A POLICE CAR!  +" + MarchingBand.TubaBonus);
            };
            // The drive-in burger bar beside a suburban street (seeded).
            var noBurger = new List<Vector3>(noFans);
            noBurger.AddRange(_fans.Positions);
            noBurger.AddRange(_arch.Positions);
            _burger = new GameObject("BurgerBar").AddComponent<BurgerBar>();
            _burger.transform.SetParent(_runRoot, false);
            _burger.Init(World, worldSeed, World.SpawnPosition, noBurger);
            _burger.Handed += heart =>
            {
                if (State != GameState.Playing)
                    return;
                if (heart)
                    _hud.Toast("BURGER TO GO!  ONE HEART BACK");
                else
                {
                    _bonus += BurgerBar.FullBonus;
                    Combo(BurgerBar.FullBonus);
                    _hud.Toast("BURGER TO GO!  +" + BurgerBar.FullBonus);
                }
            };
            _burger.TooFast += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("SLOW DOWN FOR YOUR BURGER");
            };
            // The lighthouse on the shore of the bay (seeded).
            _lighthouse = new GameObject("Lighthouse").AddComponent<Lighthouse>();
            _lighthouse.transform.SetParent(_runRoot, false);
            // (Clear of everything else placed from the seed: most of it has no walls for the ground test to see.)
            var noLighthouse = new List<Vector3>(noBurger);
            if (_burger.Exists)
                noLighthouse.Add(_burger.Position);
            _lighthouse.Init(World, worldSeed, noLighthouse);
            _inLighthouse = false;
            _lighthouseToast = 0f;
            // The giant rubber duck out in the bay (seeded).
            _duck = new GameObject("RubberDuck").AddComponent<RubberDuck>();
            _duck.transform.SetParent(_runRoot, false);
            _duck.Init(World, worldSeed);
            _duck.Quack += pays =>
            {
                if (State != GameState.Playing || !pays)
                    return;
                _bonus += RubberDuck.QuackBonus;
                Combo(RubberDuck.QuackBonus);
                _hud.Toast("QUACK!  +" + RubberDuck.QuackBonus);
            };
            _duck.Bounced += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += RubberDuck.BounceBonus;
                Combo(RubberDuck.BounceBonus);
                _hud.Toast("POLICE BOAT OFF THE DUCK!  +" + RubberDuck.BounceBonus);
            };
            // Earthquake cracks across a few roads (seeded, and timed by the run clock).
            var noQuake = new List<Vector3>(noLighthouse);
            if (_lighthouse.Exists)
                noQuake.Add(_lighthouse.Position);
            noQuake.AddRange(_glass.Positions);
            noQuake.AddRange(_piano.Positions);
            noQuake.AddRange(_parkingMeters.Positions);
            _quakes = new GameObject("EarthquakeCracks").AddComponent<EarthquakeCracks>();
            _quakes.transform.SetParent(_runRoot, false);
            _quakes.Init(World, worldSeed, World.SpawnPosition, noQuake);
            _quakes.Quake += () =>
            {
                if (State != GameState.Playing)
                    return;
                _hud.Toast("EARTHQUAKE!  THE ROAD HAS SPLIT");
                _hud.Radio("DISPATCH: ALL UNITS, THE ROAD IS OUT - GO ROUND");
            };
            _quakes.PlayerIn += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("A WHEEL IN THE CRACK!");
            };
            _quakes.Hopped += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += EarthquakeCracks.HopBonus;
                Combo(EarthquakeCracks.HopBonus);
                _hud.Toast("OVER THE CRACK!  +" + EarthquakeCracks.HopBonus);
            };
            _quakes.PoliceIn += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += EarthquakeCracks.StuckBonus;
                Combo(EarthquakeCracks.StuckBonus);
                _hud.Toast("POLICE CAR IN THE CRACK!  +" + EarthquakeCracks.StuckBonus);
            };
            // Mirages out in the desert (seeded).
            var noMirage = new List<Vector3>(noQuake);
            noMirage.AddRange(_quakes.Positions);
            _mirages = new GameObject("Mirages").AddComponent<Mirages>();
            _mirages.transform.SetParent(_runRoot, false);
            _mirages.Init(World, worldSeed, World.SpawnPosition, noMirage);
            _mirages.Vanished += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += Mirages.FooledBonus;
                Combo(Mirages.FooledBonus);
                _hud.Toast("A MIRAGE!  +" + Mirages.FooledBonus);
            };
            // The ghost train that haunts one street after dark (seeded, on the run clock).
            _ghostTrain = new GameObject("GhostTrain").AddComponent<GhostTrain>();
            _ghostTrain.transform.SetParent(_runRoot, false);
            _ghostTrain.Init(World, worldSeed);
            _ghostTrain.Fright += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += GhostTrain.FrightBonus;
                Combo(GhostTrain.FrightBonus);
                _hud.Toast("THE GHOST TRAIN!  +" + GhostTrain.FrightBonus);
            };
            _ghostTrain.Spooked += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += GhostTrain.SpookBonus;
                Combo(GhostTrain.SpookBonus);
                _hud.Toast("THE GHOST TRAIN SPOOKED THEM!  +" + GhostTrain.SpookBonus);
            };
            // Open barns to drive through, in the farm fields (seeded).
            var noBarn = new List<Vector3>(noMirage);
            noBarn.AddRange(_mirages.Positions);
            _barnstormer = new GameObject("Barnstormer").AddComponent<Barnstormer>();
            _barnstormer.transform.SetParent(_runRoot, false);
            _barnstormer.Init(World, worldSeed, World.SpawnPosition, noBarn);
            // (A water tower put up at random where a barn or a scarecrow now stands gives way to it.)
            _towers?.RemoveNear(_barnstormer.Positions, 24f);
            _towers?.RemoveNear(_scarecrows.Positions, 7f);
            _barnstormer.Through += pays =>
            {
                if (State != GameState.Playing || !pays)
                    return;
                _bonus += Barnstormer.ThroughBonus;
                Combo(Barnstormer.ThroughBonus);
                _hud.Toast("BARNSTORMER!  +" + Barnstormer.ThroughBonus);
            };
            // Buried treasure: a bottle on a jetty, and the X its map leads to (seeded).
            var noTreasure = new List<Vector3>(noBarn);
            noTreasure.AddRange(_barnstormer.Positions);
            _treasure = new GameObject("BuriedTreasure").AddComponent<BuriedTreasure>();
            _treasure.transform.SetParent(_runRoot, false);
            _treasure.Init(World, worldSeed, World.SpawnPosition, noTreasure);
            _treasure.Found += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("A MESSAGE IN A BOTTLE!  X MARKS THE SPOT - SEE THE MAP");
            };
            _treasure.DugUp += stacks =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += BuriedTreasure.ChestBonus;
                Combo(BuriedTreasure.ChestBonus);
                if (_coins != null)
                    foreach (var at in stacks)
                        if (!World.IsWater(at))
                            _coins.AddAt(at);
                _hud.Toast("BURIED TREASURE!  +" + BuriedTreasure.ChestBonus + " AND A CHEST OF CASH");
            };
            // Running red lights (nothing to place: it is the traffic lights themselves).
            _redLights = new GameObject("RedLightRunner").AddComponent<RedLightRunner>();
            _redLights.transform.SetParent(_runRoot, false);
            _redLights.RanRed += made =>
            {
                if (State != GameState.Playing)
                    return;
                int prize = RedLightRunner.PrizeFor(made);
                _bonus += prize;
                Combo(prize);
                _hud.Toast(made >= RedLightRunner.StreakLength ? "RED-LIGHT RUNNER!  FIVE IN A ROW  +" + prize : "RAN A RED!  " + made + " IN A ROW  +" + prize);
            };
            // Two giant dice on the grass of a park (seeded; what they roll is chance).
            var noDice = new List<Vector3>(inParks);
            if (_band.Exists)
                noDice.Add(_band.Position);
            _dice = new GameObject("GiantDice").AddComponent<GiantDice>();
            _dice.transform.SetParent(_runRoot, false);
            _dice.Init(World, worldSeed, noDice);
            _dice.Rolled += face =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("ROLLED A " + face + " - NOW THE OTHER ONE");
            };
            _dice.Thrown += (a, b) =>
            {
                if (State != GameState.Playing)
                    return;
                int prize = GiantDice.PrizeFor(a, b);
                _bonus += prize;
                Combo(prize);
                _hud.Toast(GiantDice.Call(a, b) + "  +" + prize);
                if (a == b)
                    Sound.Play(Sfx.Quest, null, 0.8f);
            };
            // Birds on a wire over the farm roads (seeded).
            var noBirds = new List<Vector3>(noTreasure);
            if (_treasure.Exists)
                noBirds.Add(_treasure.Spot);
            _birds = new GameObject("BirdsOnAWire").AddComponent<BirdsOnAWire>();
            _birds.transform.SetParent(_runRoot, false);
            _birds.Init(World, worldSeed, World.SpawnPosition, noBirds);
            _birds.Spotted += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast($"BIRDS ON A WIRE: HONK ({KeyFor("Horn")})");
            };
            _birds.WentUp += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += BirdsOnAWire.ScareBonus;
                Combo(BirdsOnAWire.ScareBonus);
                _hud.Toast("OFF THEY GO!  +" + BirdsOnAWire.ScareBonus);
            };
            _birds.Present += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += BirdsOnAWire.PresentBonus;
                Combo(BirdsOnAWire.PresentBonus);
                _hud.Toast("SPLAT ON THE POLICE!  +" + BirdsOnAWire.PresentBonus);
            };
            // The balloon seller on a suburban kerb (seeded).
            var noBalloons = new List<Vector3>(noBirds);
            noBalloons.AddRange(_birds.Positions);
            noBalloons.AddRange(_props.StationPositions);        // (a Gas & Repair pad has no walls either, and sits on the same line)
            _seller = new GameObject("RunawayBalloons").AddComponent<RunawayBalloons>();
            _seller.transform.SetParent(_runRoot, false);
            _seller.Init(World, worldSeed, World.SpawnPosition, noBalloons, _props.BreakablePositions);
            _seller.Loose += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("THE BALLOONS ARE LOOSE!  BE UNDER THEM WHEN THEY COME DOWN");
            };
            _seller.Caught += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += RunawayBalloons.CatchBonus;
                Combo(RunawayBalloons.CatchBonus);
                _hud.Toast("CAUGHT THE BALLOONS!  +" + RunawayBalloons.CatchBonus);
            };
            _seller.Missed += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("POP!  THE BALLOONS GOT AWAY");
            };
            // The whale out in the bay (seeded, and timed by the run clock). It keeps clear of the duck.
            _whale = new GameObject("Whale").AddComponent<Whale>();
            _whale.transform.SetParent(_runRoot, false);
            var noWhale = new List<Vector3>();
            if (_duck.Exists)
                noWhale.Add(_duck.Home);
            // (Nor among the buoys of the boat slalom, if that is out in the bay: it would wreck every run at it.)
            for (int i = 0; i < _slalom.Count; i++)
                if (_slalom.OnWater(i))
                    for (int m = 0; m < Slalom.Marks; m++)
                        noWhale.Add(_slalom.MarkAt(i, m));
            _whale.Init(World, worldSeed, noWhale);
            _duck.WhaleBelow = _whale;
            _whale.Tossed += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += Whale.TossBonus;
                Combo(Whale.TossBonus);
                _hud.Toast("THAR SHE BLOWS!  +" + Whale.TossBonus);
            };
            _whale.Flung += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += Whale.PoliceBonus;
                Combo(Whale.PoliceBonus);
                _hud.Toast("POLICE BOAT OFF THE WHALE!  +" + Whale.PoliceBonus);
            };
            // A child flying a kite in a corner of a park (seeded).
            var noKite = new List<Vector3>(noDice);
            if (_dice.Exists)
                noKite.Add(_dice.Home);
            _kite = new GameObject("KiteFlyer").AddComponent<KiteFlyer>();
            _kite.transform.SetParent(_runRoot, false);
            _kite.Init(World, worldSeed, noKite);
            _kite.Caught += () =>
            {
                if (State != GameState.Playing)
                    return;
                int before = _bonus;
                _bonus += KiteFlyer.SnagBonus;
                Combo(KiteFlyer.SnagBonus);
                _kiteSnagPaid = _bonus - before;        // (what the snag really paid, combo and all - for the total at the end)
                _hud.Toast("GOT THE KITE!  KEEP IT FLYING  +" + KiteFlyer.SnagBonus);
            };
            _kite.Paid += points =>
            {
                if (State == GameState.Playing)
                    _bonus += points;
            };
            _kite.Down += total =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("THE KITE IS DOWN  +" + (total - KiteFlyer.SnagBonus + _kiteSnagPaid) + " IN ALL");
            };
            // Sprinklers on a few suburban lawns (seeded).
            var noSprinklers = new List<Vector3>(noBalloons);
            if (_seller.Exists)
                noSprinklers.Add(_seller.Position);
            noSprinklers.AddRange(_hideouts.Positions);
            _sprinklers = new GameObject("LawnSprinklers").AddComponent<LawnSprinklers>();
            _sprinklers.transform.SetParent(_runRoot, false);
            _sprinklers.Init(World, worldSeed, World.SpawnPosition, noSprinklers);
            _sprinklers.Soaked += pays =>
            {
                if (State != GameState.Playing)
                    return;
                // The water takes the paint and the wet cement off the tyres.
                bool washed = (_paint != null && _paint.WashOff()) | (_cement != null && _cement.WashOff());
                if (pays)
                {
                    _bonus += LawnSprinklers.RainbowBonus;
                    Combo(LawnSprinklers.RainbowBonus);
                }
                if (pays)
                    _hud.Toast((washed ? "WASHED CLEAN - AND A RAINBOW!  +" : "A RAINBOW!  +") + LawnSprinklers.RainbowBonus);
                else if (washed)
                    _hud.Toast("WASHED CLEAN!");
            };
            // Giant golf on a block of open desert (seeded).
            var noGolf = new List<Vector3>(noSprinklers);
            noGolf.AddRange(_props.RampPositions);
            noGolf.AddRange(_props.StuntPositions);
            noGolf.AddRange(_junkyards.Positions);
            if (_derby != null && _derby.Exists)
                noGolf.Add(_derby.Centre);
            _golf = new GameObject("GiantGolf").AddComponent<GiantGolf>();
            _golf.transform.SetParent(_runRoot, false);
            _golf.Init(World, worldSeed, noGolf);
            _golf.Stopped += (call, prize) =>
            {
                if (State != GameState.Playing)
                    return;
                if (prize > 0)
                {
                    _bonus += prize;
                    Combo(prize);
                }
                _hud.Toast(prize > 0 ? call + "  +" + prize : call);
            };
            // A giant trampoline sunk in the grass of a park corner (seeded).
            var noTrampoline = new List<Vector3>(noKite);
            if (_kite.Exists)
            {
                noTrampoline.Add(_kite.Position);
                noTrampoline.Add(_kite.Position + _kite.Direction * KiteFlyer.StringOut);
            }
            _trampoline = new GameObject("GiantTrampoline").AddComponent<GiantTrampoline>();
            _trampoline.transform.SetParent(_runRoot, false);
            _trampoline.Init(World, worldSeed, noTrampoline);
            _trampoline.Bounced += n =>
            {
                if (State != GameState.Playing)
                    return;
                int prize = GiantTrampoline.PrizeFor(n);
                _bonus += prize;
                // (Only the first of a row feeds the combo: five quick ones would run it up and pay several times what it says.)
                if (n == 1)
                    Combo(prize);
                _hud.Toast(n == 1 ? "SPROING!  +" + prize : "SPROING x" + n + "!  +" + prize);
            };
            _trampoline.Ended += n =>
            {
                if (State == GameState.Playing && n >= GiantTrampoline.MaxChain)
                    _hud.Toast("FIVE IN A ROW!  THE SPRINGS NEED A REST");
            };
            _trampoline.ThrewPolice += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += GiantTrampoline.PoliceBonus;
                Combo(GiantTrampoline.PoliceBonus);
                _hud.Toast("POLICE OFF THE TRAMPOLINE!  +" + GiantTrampoline.PoliceBonus);
            };
            // A pod of dolphins swimming a loop in the bay (seeded, and timed by the run clock): clear of the whale, the duck and the slalom.
            var noDolphins = new List<Vector3>(noWhale);
            if (_whale.Exists)
                noDolphins.Add(_whale.Home);
            _dolphins = new GameObject("DolphinPod").AddComponent<DolphinPod>();
            _dolphins.transform.SetParent(_runRoot, false);
            _dolphins.Init(World, worldSeed, noDolphins);
            _dolphins.Met += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("DOLPHINS!  KEEP ALONGSIDE THEM");
            };
            _dolphins.LeaptOver += pays =>
            {
                if (State != GameState.Playing)
                    return;
                if (pays)
                {
                    _bonus += DolphinPod.LeapBonus;
                    Combo(DolphinPod.LeapBonus);
                }
                _hud.Toast(pays ? "WITH THE DOLPHINS!  +" + DolphinPod.LeapBonus : "OVER THE BOAT THEY GO!");
            };
            // A field of tall maize with a golden scarecrow in it, in the quarter of a farm away from the barn (seeded).
            _maize = new GameObject("MaizeMaze").AddComponent<MaizeMaze>();
            _maize.transform.SetParent(_runRoot, false);
            _maize.Init(World, worldSeed, World.SpawnPosition, noGolf, _cattle.Grazing);
            _maizeCoverReady = 0f;
            if (_maize.Exists)
                _towers?.RemoveNear(new[] { _maize.Centre }, MaizeMaze.Half + 4f);
            _maize.Entered += at =>
            {
                // With the police after the car, the maize hides it for a few seconds (not every time).
                if (State != GameState.Playing || !Rules.Police || ActivePolice().Count == 0 || Time.time < _maizeCoverReady)
                    return;
                _maizeCoverReady = Time.time + MaizeMaze.CoverEvery;
                PoliceCar.LoseTrack(at, MaizeMaze.CoverFor);
                _hud.Toast("LOST IN THE MAIZE!");
            };
            _maize.Reached += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += MaizeMaze.GoldBonus;
                Combo(MaizeMaze.GoldBonus);
                _hud.Toast("GOLDEN SCARECROW!  +" + MaizeMaze.GoldBonus);
            };
            // A carousel in a corner of a park (seeded). It is solid.
            var noCarousel = new List<Vector3>(noTrampoline);
            if (_trampoline.Exists)
                noCarousel.Add(_trampoline.Position);
            _carousel = new GameObject("Carousel").AddComponent<Carousel>();
            _carousel.transform.SetParent(_runRoot, false);
            _carousel.Init(World, worldSeed, noCarousel);
            _carousel.Rammed += (level, pays) =>
            {
                if (State != GameState.Playing || !pays || level >= 1f)
                    return;
                _bonus += Carousel.RamBonus;        // (no combo: a string of quick rams would run it up and pay several times what it says)
                _hud.Toast("ROUND IT GOES!  +" + Carousel.RamBonus);
            };
            _carousel.HorsesOff += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += Carousel.FullBonus;
                Combo(Carousel.FullBonus);
                _hud.Toast("THE HORSES ARE OFF!  +" + Carousel.FullBonus);
            };
            _carousel.HorseLanded += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += Carousel.HorseBonus;
                Combo(Carousel.HorseBonus);
                _hud.Toast("A HORSE ON THE POLICE!  +" + Carousel.HorseBonus);
            };
            // A giant see-saw near the edge of a park (seeded).
            var noSeeSaw = new List<Vector3>(noCarousel);
            if (_carousel.Exists)
                noSeeSaw.Add(_carousel.Position);
            _seeSaw = new GameObject("SeeSaw").AddComponent<SeeSaw>();
            _seeSaw.transform.SetParent(_runRoot, false);
            _seeSaw.Init(World, worldSeed, noSeeSaw);
            _seeSaw.Sat += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast(Rules.Police ? "ON THE SEE-SAW!  NOW A POLICE CAR ON THE OTHER END" : "ON THE SEE-SAW!");
            };
            _seeSaw.Flung += cop =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += SeeSaw.FlingBonus;
                Combo(SeeSaw.FlingBonus);
                _hud.Toast("FLUNG OVER THE PARK!  +" + SeeSaw.FlingBonus);
            };
            // Musical crossings on a couple of suburban streets (seeded).
            var noCrossing = new List<Vector3>(noGolf);
            if (_golf.Exists)
                noCrossing.Add(_golf.Centre);
            _crossing = new GameObject("MusicalCrossing").AddComponent<MusicalCrossing>();
            _crossing.transform.SetParent(_runRoot, false);
            _crossing.Init(World, worldSeed, World.SpawnPosition, noCrossing);
            // (The boost pads go where chance puts them - the same middle-of-the-block tiles: one on the keys would kick the car out of tune.)
            _pads?.RemoveNear(_crossing.Positions, 24f);
            _crossing.Met += () =>
            {
                if (State != GameState.Playing)
                    return;
                int kmh = Mathf.RoundToInt((MusicalCrossing.TuneMin + MusicalCrossing.TuneMax) * 0.5f * KmhPerUnit / 10f) * 10;
                _hud.Toast("MUSICAL CROSSING!  A STEADY " + kmh + " KM/H PLAYS THE TUNE");
            };
            _crossing.Played += (verdict, pays) =>
            {
                if (State != GameState.Playing)
                    return;
                if (pays)
                {
                    _bonus += MusicalCrossing.TuneBonus;
                    Combo(MusicalCrossing.TuneBonus);
                }
                _hud.Toast(verdict == MusicalCrossing.Verdict.TooFast ? "TOO FAST - ALL IN A RUSH" : verdict == MusicalCrossing.Verdict.TooSlow ? "TOO SLOW - WHAT A DIRGE"
                    : pays ? "IN TUNE!  +" + MusicalCrossing.TuneBonus : "IN TUNE!");
            };
            // A submarine on patrol in the bay, only its periscope showing (seeded, and timed by the run clock).
            var noSubmarine = new List<Vector3>(noDolphins);
            if (_dolphins.Exists)
                noSubmarine.Add(_dolphins.Centre);
            _submarine = new GameObject("Submarine").AddComponent<Submarine>();
            _submarine.transform.SetParent(_runRoot, false);
            _submarine.Init(World, worldSeed, noSubmarine);
            _duck.SubBelow = _submarine;
            _submarine.Rammed += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += Submarine.RamBonus;
                Combo(Submarine.RamBonus);
                _hud.Toast("UP SHE COMES!  +" + Submarine.RamBonus);
            };
            _submarine.Threw += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += Submarine.PoliceBonus;
                Combo(Submarine.PoliceBonus);
                _hud.Toast("POLICE BOAT OFF THE SUB!  +" + Submarine.PoliceBonus);
            };
            // A giant chess set on a board in the grass of a park corner (seeded).
            var noChess = new List<Vector3>(noSeeSaw);
            if (_seeSaw.Exists)
            {
                noChess.Add(_seeSaw.Pivot);
                noChess.Add(_seeSaw.Low);
                noChess.Add(SeeSaw.Landing(_seeSaw.Pivot, _seeSaw.Direction));
            }
            _chess = new GameObject("GiantChess").AddComponent<GiantChess>();
            _chess.transform.SetParent(_runRoot, false);
            _chess.Init(World, worldSeed, noChess);
            _chess.Toppled += kind =>
            {
                if (State != GameState.Playing)
                    return;
                int prize = GiantChess.PrizeFor(kind);
                _bonus += prize;
                // (Only the big two are announced and feed the combo: sixteen pieces go over in a few seconds.)
                if (kind == GiantChess.Kind.King)
                {
                    Combo(prize);
                    _hud.Toast("CHECKMATE!  +" + prize);
                }
                else if (kind == GiantChess.Kind.Queen)
                    _hud.Toast("THE QUEEN IS DOWN!  +" + prize);
            };
            _chess.FellOn += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += GiantChess.PoliceBonus;
                Combo(GiantChess.PoliceBonus);
                _hud.Toast("CHECK!  ON THE POLICE  +" + GiantChess.PoliceBonus);
            };
            // A bubble machine at the edge of a park (seeded).
            var noBubbles = new List<Vector3>(noChess);
            if (_chess.Exists)
                noBubbles.Add(_chess.Position);
            _bubbles = new GameObject("BubbleMachine").AddComponent<BubbleMachine>();
            _bubbles.transform.SetParent(_runRoot, false);
            _bubbles.Init(World, worldSeed, noBubbles);
            // Whack-a-mole: a ring of mole-holes in a park (seeded; which hole comes next is chance).
            var noMoles = new List<Vector3>(noBubbles);
            if (_bubbles.Exists)
                noMoles.Add(_bubbles.Position);
            _moles = new GameObject("WhackAMole").AddComponent<WhackAMole>();
            _moles.transform.SetParent(_runRoot, false);
            _moles.Init(World, worldSeed, noMoles);
            // A giant jack-in-the-box in a park (seeded). It is solid.
            var noJack = new List<Vector3>(noMoles);
            if (_moles.Exists)
                noJack.Add(_moles.Position);
            _jack = new GameObject("JackInTheBox").AddComponent<JackInTheBox>();
            _jack.transform.SetParent(_runRoot, false);
            _jack.Init(World, worldSeed, noJack);
            // A fairground high striker in a park (seeded).
            var noStriker = new List<Vector3>(noJack);
            if (_jack.Exists)
                noStriker.Add(_jack.Position);
            _striker = new GameObject("HighStriker").AddComponent<HighStriker>();
            _striker.transform.SetParent(_runRoot, false);
            _striker.Init(World, worldSeed, noStriker);
            // A light-up floor in a park: watch the tiles, then drive them in the same order (seeded; the patterns are chance).
            var noFloor = new List<Vector3>(noStriker);
            if (_striker.Exists)
            {
                noFloor.Add(_striker.Position);
                noFloor.Add(_striker.Pad);
            }
            _floor = new GameObject("LightFloor").AddComponent<LightFloor>();
            _floor.transform.SetParent(_runRoot, false);
            _floor.Init(World, worldSeed, noFloor);
            // Newton's cradle in a park: ram an end ball and the far one swings out at whoever is there (seeded).
            var noCradle = new List<Vector3>(noFloor);
            if (_floor.Exists)
                noCradle.Add(_floor.Position);
            _cradle = new GameObject("NewtonsCradle").AddComponent<NewtonsCradle>();
            _cradle.transform.SetParent(_runRoot, false);
            _cradle.Init(World, worldSeed, noCradle);
            // A tug of war in a park: hook the car on to the rope and drag the team of dummies over (seeded).
            var noTug = new List<Vector3>(noCradle);
            if (_cradle.Exists)
                foreach (float along in new[] { -5.5f, 0f, 5.5f })
                    noTug.Add(_cradle.Position + _cradle.Along * along);
            _tug = new GameObject("TugOfWar").AddComponent<TugOfWar>();
            _tug.transform.SetParent(_runRoot, false);
            _tug.Init(World, worldSeed, noTug);
            _tug.Hooked += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("HOOKED ON!  DRAG THE TEAM OVER THE LINE");
            };
            _tug.Won += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += TugOfWar.WinBonus;
                Combo(TugOfWar.WinBonus);
                _hud.Toast("PULLED THE WHOLE TEAM OVER!  +" + TugOfWar.WinBonus);
            };
            _tug.Lost += clock =>
            {
                if (State == GameState.Playing)
                    _hud.Toast(clock ? "THE TEAM HELD OUT - THEY WIN THE TUG" : "DRAGGED BACK!  THE TEAM WINS THE TUG");
            };
            _tug.LetGo += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("OFF THE ROPE");
            };
            _tug.Tripped += cop =>
            {
                if (State != GameState.Playing || cop == null)
                    return;
                _bonus += TugOfWar.TripBonus;       // (no combo: the tug itself feeds it)
                _hud.Toast("TRIPPED BY THE ROPE!  +" + TugOfWar.TripBonus);
            };
            _cradle.Struck += (swing, pays) =>
            {
                if (State != GameState.Playing)
                    return;
                if (pays)
                    _bonus += NewtonsCradle.SwingBonus;       // (no combo: the rams come one after another)
                _hud.Toast(pays ? "CLACK!  FULL SWING  +" + NewtonsCradle.SwingBonus : "CLACK!");
            };
            _cradle.Whacked += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += NewtonsCradle.WhackBonus;
                Combo(NewtonsCradle.WhackBonus);
                _hud.Toast("WHACKED BY THE CRADLE!  +" + NewtonsCradle.WhackBonus);
            };
            _cradle.CameBack += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("IT CAME BACK!");
            };
            // (The rules once a run: a car that only crosses the floor in a chase is not told them every time.)
            bool floorMet = false;
            _floor.Started += () =>
            {
                if (State != GameState.Playing || floorMet)
                    return;
                floorMet = true;
                _hud.Toast("WATCH THE TILES - THEN DRIVE THEM IN ORDER");
            };
            _floor.Cleared += (length, prize) =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += prize;
                bool last = length >= LightFloor.LastLength;
                if (last)
                    Combo(prize);       // (only the last: the patterns come one after another)
                _hud.Toast(last ? "PERFECT MEMORY!  +" + prize : "RIGHT!  +" + prize + "  -  ONE MORE TILE");
            };
            _floor.Failed += (wrongTile, left) =>
            {
                if (State == GameState.Playing)
                    _hud.Toast(wrongTile ? "WRONG TILE!" : left ? "YOU LEFT THE FLOOR" : "TOO SLOW - THE FLOOR WENT DARK");
            };
            _striker.Struck += (band, prize) =>
            {
                if (State != GameState.Playing)
                    return;
                if (prize > 0)
                {
                    _bonus += prize;
                    if (band >= 3)
                        Combo(prize);
                }
                string call = band >= 3 ? "DING!  RANG THE BELL" : band == 2 ? "SO CLOSE!" : band == 1 ? "HALF WAY UP" : "WEAKLING!  HIT IT FASTER";
                _hud.Toast(prize > 0 ? call + "  +" + prize : call);
            };
            _jack.WoundUp += turn =>
            {
                if (State != GameState.Playing || turn >= JackInTheBox.Turns)
                    return;
                _bonus += JackInTheBox.WindBonus;       // (no combo: the rams come one after another)
                _hud.Toast("WIND IT UP!  " + turn + " OF " + JackInTheBox.Turns + "  +" + JackInTheBox.WindBonus);
            };
            _jack.Popped += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += JackInTheBox.PopBonus;
                Combo(JackInTheBox.PopBonus);
                _hud.Toast("JACK'S OUT!  +" + JackInTheBox.PopBonus);
            };
            _jack.Boxed += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += JackInTheBox.BoxedBonus;
                Combo(JackInTheBox.BoxedBonus);
                _hud.Toast("BOXED ON THE NOSE!  +" + JackInTheBox.BoxedBonus);
            };
            _moles.Started += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("WHACK-A-MOLE!  " + WhackAMole.Moles + " MOLES - RUN THEM OVER");
            };
            _moles.Whacked += nth =>
            {
                if (State != GameState.Playing)
                    return;
                int prize = WhackAMole.PrizeFor(nth);
                _bonus += prize;        // (no combo: they come one after another)
                _hud.Toast(nth >= 2 ? "WHACK x" + nth + "!  +" + prize : "WHACK!  +" + prize);
            };
            _moles.Finished += hits =>
            {
                if (State != GameState.Playing)
                    return;
                if (hits >= WhackAMole.Moles)
                {
                    _bonus += WhackAMole.PerfectBonus;
                    Combo(WhackAMole.PerfectBonus);
                    _hud.Toast("ALL " + WhackAMole.Moles + " MOLES!  +" + WhackAMole.PerfectBonus);
                }
                else
                    _hud.Toast(hits + " OF " + WhackAMole.Moles + " MOLES");
            };
            // (The dice may have taken an empty park for their own and roam all of it - but things placed since only kept
            // clear of where the dice began. If any of them is in that park, the dice keep to their own patch.)
            if (_dice.Exists)
            {
                var later = new List<Vector3>();
                if (_kite.Exists) later.Add(_kite.Position);
                if (_trampoline.Exists) later.Add(_trampoline.Position);
                if (_carousel.Exists) later.Add(_carousel.Position);
                if (_seeSaw.Exists) later.Add(_seeSaw.Pivot);
                if (_chess.Exists) later.Add(_chess.Position);
                if (_bubbles.Exists) later.Add(_bubbles.Position);
                if (_moles.Exists) later.Add(_moles.Position);
                if (_jack.Exists) later.Add(_jack.Position);
                if (_striker.Exists) later.Add(_striker.Position);
                if (_floor.Exists) later.Add(_floor.Position);
                if (_cradle.Exists) later.Add(_cradle.Position);
                if (_tug.Exists) { later.Add(_tug.Home); later.Add(_tug.Home + _tug.Axis * TugOfWar.Stretch); }
                if (later.Exists(p => Vector3.Distance(new Vector3(p.x, 0f, p.z), _dice.Home) < 40f))
                    _dice.Confine();
            }
            _bubbles.Popped += nth =>
            {
                if (State != GameState.Playing)
                    return;
                int prize = BubbleMachine.PrizeFor(nth);
                _bonus += prize;        // (no combo: they come one after another)
                if (nth >= 3)
                    _hud.Toast("POP x" + nth + "!  +" + prize);
            };
            // A dinosaur's skeleton half out of the sand beside a desert road (seeded).
            var noDino = new List<Vector3>(noCrossing);
            _dino = new GameObject("DinoBones").AddComponent<DinoBones>();
            _dino.transform.SetParent(_runRoot, false);
            _dino.Init(World, worldSeed, World.SpawnPosition, noDino);
            _dino.Through += (pays, byTheJaws) =>
            {
                if (State != GameState.Playing || !pays)
                    return;
                _bonus += DinoBones.ThroughBonus;
                Combo(DinoBones.ThroughBonus);
                _hud.Toast((byTheJaws ? "IN AT THE JAWS!  +" : "THROUGH THE RIBS!  +") + DinoBones.ThroughBonus);
            };
            _dino.Chomped += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += DinoBones.ChompBonus;
                Combo(DinoBones.ChompBonus);
                _hud.Toast("CHOMP!  +" + DinoBones.ChompBonus);
            };
            // A bull in a paddock on a farm (seeded): clear of the maize and of where the cattle graze.
            var noBull = new List<Vector3>(noDino);
            if (_maize.Exists)
                noBull.Add(_maize.Centre);
            _bull = new GameObject("BullPaddock").AddComponent<BullPaddock>();
            _bull.transform.SetParent(_runRoot, false);
            _bull.Init(World, worldSeed, World.SpawnPosition, noBull, _cattle.Grazing);
            if (_bull.Exists)
                _towers?.RemoveNear(new[] { _bull.Centre }, BullPaddock.Half + 4f);
            _bull.Dodged += nth =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += BullPaddock.DodgeBonus;       // (no combo: they come one after another)
                _hud.Toast(nth >= BullPaddock.MaxCharges ? "OLE!  +" + BullPaddock.DodgeBonus + "  THE BULL HAS HAD ENOUGH" : "OLE!  +" + BullPaddock.DodgeBonus);
            };
            _bull.Tossed += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("TOSSED BY THE BULL!");
            };
            _bull.Gored += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += BullPaddock.PoliceBonus;
                Combo(BullPaddock.PoliceBonus);
                _hud.Toast("THE BULL GOT THE POLICE!  +" + BullPaddock.PoliceBonus);
            };
            // A giant hopscotch chalked down a quiet suburban street (seeded).
            var noHopscotch = new List<Vector3>(noDino);
            noHopscotch.AddRange(_crossing.Positions);
            // (Nor on a street with roadworks: their cones stand out in the road, where the side squares go.)
            foreach (var prop in _props.BreakablePositions)
                if (World.TileAt(World.TileOf(prop)) == Tile.Road)
                    noHopscotch.Add(prop);
            _hopscotch = new GameObject("Hopscotch").AddComponent<Hopscotch>();
            _hopscotch.transform.SetParent(_runRoot, false);
            _hopscotch.Init(World, worldSeed, World.SpawnPosition, noHopscotch);
            if (_hopscotch.Exists)
                _pads?.RemoveNear(new[] { _hopscotch.Position }, 30f);       // (a boost pad among the squares would fire the car past them)
            _hopscotch.Met += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("HOPSCOTCH!  DRIVE OVER 1 TO " + Hopscotch.Squares + " IN ORDER");
            };
            _hopscotch.Missed += n =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("MISSED NUMBER " + n);
            };
            _hopscotch.Done += (seconds, prize) =>
            {
                if (State != GameState.Playing)
                    return;
                if (prize > 0)
                {
                    _bonus += prize;
                    Combo(prize);
                }
                _hud.Toast("HOPSCOTCH IN " + seconds.ToString("0.0") + " s" + (prize > 0 ? "!  +" + prize : ""));
            };
            // A sand worm under an empty block of desert (seeded).
            var noWorm = new List<Vector3>(noDino);
            if (_dino.Exists)
            {
                noWorm.Add(_dino.Position);
                noWorm.Add(_dino.Jaws);
            }
            _worm = new GameObject("SandWorm").AddComponent<SandWorm>();
            _worm.transform.SetParent(_runRoot, false);
            _worm.Init(World, worldSeed, noWorm);
            _worm.Woke += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("SOMETHING IS UNDER THE SAND - GO!");
            };
            _worm.Outran += pays =>
            {
                if (State != GameState.Playing)
                    return;
                if (pays)
                {
                    _bonus += SandWorm.OutrunBonus;
                    Combo(SandWorm.OutrunBonus);
                }
                _hud.Toast(pays ? "OUTRAN THE WORM!  +" + SandWorm.OutrunBonus : "OUTRAN THE WORM!");
            };
            _worm.Caught += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("THE WORM GOT YOU!");
            };
            _worm.TookPolice += cop =>
            {
                if (State != GameState.Playing || cop == null || Vector3.Distance(cop.transform.position, PlayerPos) > 150f)
                    return;
                _bonus += SandWorm.PoliceBonus;
                Combo(SandWorm.PoliceBonus);
                _hud.Toast("THE WORM TOOK A POLICE CAR!  +" + SandWorm.PoliceBonus);
            };
            // A string of lobster-pot buoys out in the bay (seeded): clear of the submarine's line, the dolphins, the whale, the duck and the slalom.
            var noPots = new List<Vector3>(noSubmarine);
            if (_submarine.Exists)
                foreach (float along in new[] { -Submarine.Patrol, 0f, Submarine.Patrol })
                    noPots.Add(_submarine.Centre + _submarine.Along * along);
            _pots = new GameObject("LobsterPots").AddComponent<LobsterPots>();
            _pots.transform.SetParent(_runRoot, false);
            _pots.Init(World, worldSeed, noPots);
            _pots.Began += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("LOBSTER POTS!  HAUL ALL " + LobsterPots.Buoys + " IN " + (int)LobsterPots.TimeLimit + " SECONDS");
            };
            _pots.Pot += n =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += LobsterPots.PotBonus;         // (no combo: they come one after another)
                if (n < LobsterPots.Buoys)
                    _hud.Toast("POT " + n + " OF " + LobsterPots.Buoys + "  +" + LobsterPots.PotBonus);
            };
            _pots.Over += (n, full) =>
            {
                if (State != GameState.Playing)
                    return;
                if (full)
                {
                    _bonus += LobsterPots.CatchBonus;
                    Combo(LobsterPots.CatchBonus);
                }
                _hud.Toast(full ? "A FULL CATCH!  +" + LobsterPots.CatchBonus : "THE TIDE HAS TURNED - " + n + " OF " + LobsterPots.Buoys + " POTS");
            };
            // A roadrunner on the shoulder of a long desert road: come up behind it and it races the car to the far junction (seeded).
            _runner = new GameObject("Roadrunner").AddComponent<Roadrunner>();
            _runner.transform.SetParent(_runRoot, false);
            _runner.Init(World, worldSeed, World.SpawnPosition);
            _runner.Off += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("RACE THE ROADRUNNER TO THE JUNCTION!");
            };
            _runner.Over += carWon =>
            {
                if (State != GameState.Playing)
                    return;
                if (carWon)
                {
                    _bonus += Roadrunner.WinBonus;
                    Combo(Roadrunner.WinBonus);
                    _hud.Toast("BEAT THE ROADRUNNER!  +" + Roadrunner.WinBonus);
                }
                else if (Vector3.Distance(_runner.Position, PlayerPos) < 150f)
                    _hud.Toast("THE ROADRUNNER WON");
            };
            // A giant fruit machine on a downtown pavement: ram it to pull the lever (seeded; what the reels show is luck; points only).
            var noFruit = new List<Vector3>();
            void KeepFruitOff(IEnumerable<Vector3> spots)
            {
                if (spots != null)
                    noFruit.AddRange(spots);
            }
            KeepFruitOff(_buskers?.Positions);
            KeepFruitOff(_carts?.Positions);
            KeepFruitOff(_hideouts?.Positions);
            KeepFruitOff(_subway?.Positions);
            KeepFruitOff(_piano?.Positions);
            KeepFruitOff(_parkingMeters?.Positions);
            KeepFruitOff(_arch?.Positions);
            KeepFruitOff(_glass?.Positions);        // (the glass carriers stand on just such a pavement, and have no colliders to be seen by)
            KeepFruitOff(_props?.BreakablePositions);
            _fruit = new GameObject("FruitMachine").AddComponent<FruitMachine>();
            _fruit.transform.SetParent(_runRoot, false);
            _fruit.Init(World, worldSeed, World.SpawnPosition, noFruit);
            _fruit.Pulled += left =>
            {
                if (State == GameState.Playing)
                    _hud.Toast(left > 0 ? "PULLED THE LEVER!  " + left + (left == 1 ? " GO LEFT" : " GOES LEFT") : "PULLED THE LEVER!  LAST GO");
            };
            _fruit.Refused += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("THE FRUIT MACHINE NEEDS A REST");
            };
            _fruit.Stopped += (a, b, c, prize) =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += prize;        // (points - never cash)
                if (prize >= FruitMachine.ThreeBonus)
                    Combo(prize);
                int alike = FruitMachine.Matched(a, b, c);
                _hud.Toast(prize >= FruitMachine.Jackpot ? "JACKPOT!  7 7 7  +" + prize
                    : prize >= FruitMachine.ThreeBonus ? "THREE " + FruitMachine.NameOf(alike) + "!  +" + prize
                    : prize > 0 ? "TWO " + FruitMachine.NameOf(alike) + "  +" + prize : "NO LUCK THIS TIME");
            };
            // A bullseye landing: a ramp on a block of open desert, and a target painted on the sand beyond it (seeded).
            var noBullseye = new List<Vector3>(noWorm);
            if (_worm.Exists)
                noBullseye.Add(_worm.Centre);
            noBullseye.AddRange(_props.RampPositions);
            noBullseye.AddRange(_props.StuntPositions);
            noBullseye.AddRange(_props.StationPositions);
            _bullseye = new GameObject("Bullseye").AddComponent<Bullseye>();
            _bullseye.transform.SetParent(_runRoot, false);
            _bullseye.Init(World, worldSeed, World.SpawnPosition, noBullseye);
            if (_bullseye.Exists)
                _props.AddRamp(_bullseye.Ramp, _bullseye.Dir);      // (its own ramp: it jumps like any other)
            _bullseye.Landed += (band, prize) =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += prize;        // (no combo: the jump off the ramp has fed it already)
                string call = band >= 4 ? "BULLSEYE!" : band == 3 ? "SO CLOSE TO THE MIDDLE!" : band == 2 ? "ON THE TARGET" : band == 1 ? "JUST ON THE EDGE" : "MISSED THE TARGET";
                _hud.Toast(prize > 0 ? call + "  +" + prize : call);
            };
            // A barrel race in a farm field: in through the gate, round the three barrels, out again against the clock (seeded).
            var noBarrels = new List<Vector3>(noBull);
            if (_bull.Exists)
                noBarrels.Add(_bull.Centre);
            void KeepBarrelsOff(IEnumerable<Vector3> spots)
            {
                if (spots != null)
                    noBarrels.AddRange(spots);
            }
            KeepBarrelsOff(_hay?.Positions);
            KeepBarrelsOff(_scarecrows?.Positions);
            KeepBarrelsOff(_beehives?.Positions);
            KeepBarrelsOff(_windmills?.Positions);
            KeepBarrelsOff(_props.RampPositions);
            KeepBarrelsOff(_props.StuntPositions);
            KeepBarrelsOff(_props.StationPositions);
            _barrels = new GameObject("BarrelRace").AddComponent<BarrelRace>();
            _barrels.transform.SetParent(_runRoot, false);
            _barrels.Init(World, worldSeed, World.SpawnPosition, noBarrels, _cattle.Grazing);
            if (_barrels.Exists)
                _towers?.RemoveNear(new[] { _barrels.BarrelSpot(0), _barrels.BarrelSpot(1), _barrels.BarrelSpot(2), _barrels.Gate }, BarrelRace.Zone + 3f);
            _barrels.Started += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("BARREL RACE!  ROUND ALL THREE - THEN BACK OUT THROUGH THE GATE");
            };
            _barrels.RoundedOne += n =>
            {
                if (State == GameState.Playing)
                    _hud.Toast(n >= BarrelRace.Barrels ? "ALL THREE!  BACK THROUGH THE GATE" : "BARREL " + n + " OF " + BarrelRace.Barrels);
            };
            _barrels.Knocked += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("BARREL DOWN!  -" + (int)BarrelRace.Penalty + " SECONDS");
            };
            _barrels.Hurry += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast((int)BarrelRace.Warn + " SECONDS LEFT!");
            };
            _barrels.Finished += (left, prize) =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += prize;
                Combo(prize);
                _hud.Toast("BARREL RACE WON WITH " + Mathf.FloorToInt(left) + " s TO SPARE!  +" + prize);
            };
            _barrels.Failed += left =>
            {
                if (State == GameState.Playing)
                    _hud.Toast(left ? "BARREL RACE ABANDONED" : "OUT OF TIME");
            };
            // A duck family that crosses a quiet suburban street now and then: wait for them for a good-driver bonus (seeded).
            var noDucks = new List<Vector3>(noHopscotch);
            if (_hopscotch.Exists)
                noDucks.Add(_hopscotch.Position);
            _ducks = new GameObject("DuckCrossing").AddComponent<DuckCrossing>();
            _ducks.transform.SetParent(_runRoot, false);
            _ducks.Init(World, worldSeed, World.SpawnPosition, noDucks);
            if (_ducks.Exists)
                _pads?.RemoveNear(new[] { _ducks.Position }, 30f);       // (a boost pad at the crossing would fire the car through them)
            _ducks.SetOff += () =>
            {
                if (State == GameState.Playing && Vector3.Distance(_ducks.Position, PlayerPos) < 70f)
                    _hud.Toast("DUCKS CROSSING!  STOP AND LET THEM OVER");
            };
            _ducks.Spooked += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("YOU SCARED THE DUCKS!");
            };
            _ducks.Over += good =>
            {
                if (State != GameState.Playing || !good)
                    return;
                _bonus += DuckCrossing.GoodDriverBonus;       // (no combo: it is for sitting still)
                _hud.Toast("GOOD DRIVER!  THE DUCKS ARE SAFELY OVER  +" + DuckCrossing.GoodDriverBonus);
            };
            // A big wave that rolls along a stretch of the bay now and then: ride its crest in a boat (seeded).
            var noWave = new List<Vector3>(noPots);
            if (_pots.Exists)
                for (int i = 0; i < LobsterPots.Buoys; i++)
                    noWave.Add(_pots.Buoy_(i));
            _wave = new GameObject("BigWave").AddComponent<BigWave>();
            _wave.transform.SetParent(_runRoot, false);
            _wave.Init(World, worldSeed, noWave);
            _wave.Rose += () =>
            {
                if (State == GameState.Playing && Driving != null && Driving.IsBoatHull && Vector3.Distance(_wave.From, PlayerPos) < 260f)
                    _hud.Toast("BIG WAVE COMING IN!  GET ON ITS CREST");
            };
            _wave.Caught += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("ON THE CREST!  STAY WITH IT");
            };
            _wave.Sank += (seconds, prize, allTheWay) =>
            {
                if (State != GameState.Playing || prize <= 0)
                    return;
                _bonus += prize;
                Combo(prize);
                _hud.Toast(allTheWay ? "RODE THE WAVE ALL THE WAY IN!  +" + prize : "RODE THE WAVE FOR " + Mathf.FloorToInt(seconds) + " s  +" + prize);
            };
            // A conveyor belt down one side of a street in the industrial estate: a free push with it, a prize for its whole length against it (seeded).
            var noBelt = new List<Vector3>();
            void KeepBeltOff(IEnumerable<Vector3> spots)
            {
                if (spots != null)
                    noBelt.AddRange(spots);
            }
            KeepBeltOff(_magnet?.Positions);
            KeepBeltOff(_smoke?.Positions);
            KeepBeltOff(_oilDrums?.Positions);
            KeepBeltOff(_speedBumps?.Positions);
            KeepBeltOff(_tolls?.Positions);
            KeepBeltOff(_speedZones?.Positions);
            KeepBeltOff(_manholes?.Positions);
            KeepBeltOff(_mud?.Positions);
            KeepBeltOff(_glass?.Positions);
            KeepBeltOff(Steamrollers.Centres);       // (their coned-off lane, and the roller in it, is just where the belt would lie)
            foreach (var prop in _props.BreakablePositions)
                if (World.TileAt(World.TileOf(prop)) == Tile.Road)
                    noBelt.Add(prop);       // (roadworks: their cones stand out in the road)
            _belt = new GameObject("ConveyorBelt").AddComponent<ConveyorBelt>();
            _belt.transform.SetParent(_runRoot, false);
            _belt.Init(World, worldSeed, World.SpawnPosition, noBelt);
            if (_belt.Exists)
                _pads?.RemoveNear(new[] { _belt.Position, _belt.Position + _belt.Dir * 16f, _belt.Position - _belt.Dir * 16f }, 14f);
            _belt.WentAgainst += pays =>
            {
                if (State != GameState.Playing)
                    return;
                if (pays)
                {
                    _bonus += ConveyorBelt.AgainstBonus;
                    Combo(ConveyorBelt.AgainstBonus);
                }
                _hud.Toast(pays ? "AGAINST THE CONVEYOR, END TO END!  +" + ConveyorBelt.AgainstBonus : "AGAINST THE CONVEYOR, END TO END!");
            };
            // A row of giant pinwheels along a suburban street: rush past and set all six spinning (seeded).
            var noPinwheels = new List<Vector3>(noDucks);
            if (_ducks.Exists)
                noPinwheels.Add(_ducks.Position);
            _pinwheels = new GameObject("Pinwheels").AddComponent<Pinwheels>();
            _pinwheels.transform.SetParent(_runRoot, false);
            _pinwheels.Init(World, worldSeed, World.SpawnPosition, noPinwheels);
            _pinwheels.AllSpinning += pays =>
            {
                if (State != GameState.Playing)
                    return;
                if (pays)
                {
                    _bonus += Pinwheels.AllBonus;
                    Combo(Pinwheels.AllBonus);
                }
                _hud.Toast(pays ? "ALL SIX PINWHEELS SPINNING!  +" + Pinwheels.AllBonus : "ALL SIX PINWHEELS SPINNING!");
            };
            // A toy-car vending tower on a downtown pavement: ram its button for a prize capsule - nitro, a repair or points (seeded; the prize is luck).
            var noTower = new List<Vector3>(noFruit);
            var farFromTower = new List<Vector3>();
            if (_fruit.Exists)
            {
                noTower.Add(_fruit.Position);
                farFromTower.Add(_fruit.Position);      // (not on the fruit machine's doorstep: the other end of town)
            }
            _tower = new GameObject("ToyCarTower").AddComponent<ToyCarTower>();
            _tower.transform.SetParent(_runRoot, false);
            _tower.Init(World, worldSeed, World.SpawnPosition, noTower, farFromTower);
            _tower.Refused += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("THE TOY-CAR TOWER IS RESTOCKING");
            };
            _tower.Popped += prize =>
            {
                if (State != GameState.Playing)
                    return;
                var car = Driving;
                switch (ToyCarTower.Useful(prize, car != null && car.Health < car.MaxHearts - 0.5f, car == null || car.NitroTank >= 0.99f))
                {
                    case ToyCarTower.Prize.Nitro:
                        car.AddNitro(1f);
                        _hud.Toast("PRIZE CAPSULE: A FULL TANK OF NITRO");
                        break;
                    case ToyCarTower.Prize.Repair:
                        car.Heal(1f);
                        Sound.Play(Sfx.Repair);
                        _hud.Toast("PRIZE CAPSULE: A REPAIR  +1 HEART");
                        break;
                    default:
                        _bonus += ToyCarTower.Points;       // (points - never cash; no combo)
                        _hud.Toast("PRIZE CAPSULE:  +" + ToyCarTower.Points);
                        break;
                }
            };
            // Stepping stones in the bay: skim a boat over all seven in order (seeded).
            var noStones = new List<Vector3>(noWave);
            if (_wave.Exists)
                for (float along = 0f; along <= BigWave.Length; along += 40f)
                    noStones.Add(_wave.From + _wave.Dir * along);
            _stones = new GameObject("SteppingStones").AddComponent<SteppingStones>();
            _stones.transform.SetParent(_runRoot, false);
            _stones.Init(World, worldSeed, noStones);
            _stones.Stepped += n =>
            {
                if (State == GameState.Playing && n == 1)
                    _hud.Toast("STEPPING STONES!  TAKE ALL " + SteppingStones.Stones + " IN ORDER");
            };
            _stones.OutOfOrder += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("MISSED ONE - BACK TO THE FIRST STONE");
            };
            _stones.TooSlow += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("TOO SLOW - THE STONES SANK BACK");
            };
            _stones.Done += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += SteppingStones.AllBonus;
                Combo(SteppingStones.AllBonus);
                _hud.Toast("ALL " + SteppingStones.Stones + " STEPPING STONES!  +" + SteppingStones.AllBonus);
            };
            // Tumbleweed bowling on a block of open desert: knock the tumbleweed down the lane at the skittles (seeded; how they fall is partly luck).
            var noAlley = new List<Vector3>(noBullseye);
            if (_bullseye.Exists)
            {
                noAlley.Add(_bullseye.Ramp);
                noAlley.Add(_bullseye.Target);
            }
            _alley = new GameObject("SkittleAlley").AddComponent<SkittleAlley>();
            _alley.transform.SetParent(_runRoot, false);
            _alley.Init(World, worldSeed, World.SpawnPosition, noAlley);
            _alley.Bowled += () =>
            {
                if (State == GameState.Playing)
                    _hud.Toast("TUMBLEWEED BOWLING!  STEER OFF BEFORE THE SKITTLES");
            };
            _alley.Counted += (pins, fouls) =>
            {
                if (State != GameState.Playing)
                    return;
                int prize = SkittleAlley.PrizeFor(pins);
                _bonus += prize;
                if (pins >= SkittleAlley.Pins)
                    Combo(prize);
                _hud.Toast(pins >= SkittleAlley.Pins ? "STRIKE!  +" + prize
                    : pins > 0 ? pins + (pins == 1 ? " SKITTLE  +" : " SKITTLES  +") + prize + (fouls > 0 ? "   (" + fouls + " BY THE CAR: NO SCORE)" : "")
                    : fouls > 0 ? "FOUL!  SKITTLES THE CAR KNOCKS DOWN DO NOT COUNT" : "GUTTER BALL");
            };
            _cattle.HeldUpPolice += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += CattleCrossing.HoldUpBonus;
                Combo(CattleCrossing.HoldUpBonus);
                _hud.Toast("THE COWS ARE HOLDING UP THE POLICE!  +" + CattleCrossing.HoldUpBonus);
            };
            _tolls.Smashed += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += TollBooths.DodgeBonus;
                Combo(TollBooths.DodgeBonus);
                _hud.Toast("TOLL DODGED!  +" + TollBooths.DodgeBonus);
            };
            _bowling = new GameObject("BowlingPins").AddComponent<BowlingPins>();
            _bowling.transform.SetParent(_runRoot, false);
            // (The pins go wherever chance puts them - so they give way to what the map seed has put in the parks.)
            var noBowling = new List<Vector3>(noDice);
            if (_dice.Exists)
                noBowling.Add(_dice.Home);
            if (_kite.Exists)
            {
                noBowling.Add(_kite.Position);
                noBowling.Add(_kite.Position + _kite.Direction * KiteFlyer.StringOut);
            }
            noBowling.AddRange(_sprinklers.Positions);
            if (_trampoline.Exists)
                noBowling.Add(_trampoline.Position);
            if (_carousel.Exists)
                noBowling.Add(_carousel.Position);
            if (_chess.Exists)
                noBowling.Add(_chess.Position);
            if (_bubbles.Exists)
                noBowling.Add(_bubbles.Position);
            if (_moles.Exists)
                noBowling.Add(_moles.Position);
            if (_jack.Exists)
                noBowling.Add(_jack.Position);
            if (_striker.Exists)
            {
                noBowling.Add(_striker.Position);
                noBowling.Add(_striker.Pad);
            }
            if (_floor.Exists)
                noBowling.Add(_floor.Position);
            if (_cradle.Exists)
                noBowling.Add(_cradle.Position);
            if (_tug.Exists)
                for (float along = -4f; along <= TugOfWar.Stretch; along += 8f)
                    noBowling.Add(_tug.Home + _tug.Axis * along);
            if (_ducks.Exists)
            {
                noBowling.Add(_ducks.Puddle(false));
                noBowling.Add(_ducks.Puddle(true));
            }
            if (_pinwheels.Exists)
                noBowling.Add(_pinwheels.Position + _pinwheels.Side * Pinwheels.Out);
            if (_seeSaw.Exists)
            {
                noBowling.Add(_seeSaw.Pivot);
                noBowling.Add(SeeSaw.Landing(_seeSaw.Pivot, _seeSaw.Direction));
            }
            _bowling.Init(World, noBowling);
            _bowling.Bowled += (pins, strike) =>
            {
                if (State != GameState.Playing || pins <= 0)
                    return;
                int points = strike ? BowlingPins.StrikeBonus : pins * BowlingPins.PinBonus;
                _bonus += points;
                _run.Smashed += pins;
                Combo(points);
                if (strike)
                {
                    Sound.Play(Sfx.Jingle, null, 1f, 1.3f);
                    _hud.Flash(Palette.Accent, 0.4f);
                }
                _hud.Toast(strike ? "STRIKE!  +" + points : pins + " PINS  +" + points);
            };
            _parade = null;
            if (Rules.Police || RunMode == GameMode.FreeRoam)
            {
                _parade = new GameObject("Parade").AddComponent<Parade>();
                _parade.transform.SetParent(_runRoot, false);
                _parade.Init(World);
                _parade.Started += at => _hud.Radio(Rules.Police ? "DISPATCH: PARADE ON THE ROUTE - UNITS FIND ANOTHER WAY ROUND" : "CITY RADIO: THE PARADE IS ON! FLOATS ON THE STREETS");
            }
            _inDriftZone = false;
            _drawbridge = new GameObject("Drawbridge").AddComponent<Drawbridge>();
            _drawbridge.transform.SetParent(_runRoot, false);
            _drawbridge.Init(World);
            _drawbridge.Warned += () =>
            {
                if (Vector3.Distance(PlayerPos, _drawbridge.Gap) < 250f)
                    _hud.Radio("HARBOUR MASTER: DRAWBRIDGE LIFTING ON THE RIVER - HIT IT FAST AND JUMP IT!");
            };
            _drawbridge.Jumped += () =>
            {
                _bonus += Drawbridge.JumpBonus;
                _run.Jumps++;
                Combo(Drawbridge.JumpBonus);
                Sound.Play(Sfx.Ramp, null, 1f, 0.7f);
                Effects.Shake(0.4f);
                _hud.Toast("DRAWBRIDGE JUMP!  +" + Drawbridge.JumpBonus);
                _run.Drawbridges++;
            };
            _drawbridge.Blocked += () => _hud.Toast("THE BRIDGE IS UP!");
            _stingers = new GameObject("StingerCops").AddComponent<StingerCops>();
            _stingers.transform.SetParent(_runRoot, false);
            _stingers.Init(World);
            _pigeons = new GameObject("Pigeons").AddComponent<Pigeons>();
            _pigeons.transform.SetParent(_runRoot, false);
            // (The pigeons go where chance puts them: not on the trampoline's mat, the dice or the kite flyer.)
            var noPigeons = new List<Vector3>();
            if (_trampoline != null && _trampoline.Exists)
                noPigeons.Add(_trampoline.Position);
            if (_dice != null && _dice.Exists)
                noPigeons.Add(_dice.Home);
            if (_kite != null && _kite.Exists)
                noPigeons.Add(_kite.Position);
            if (_seeSaw != null && _seeSaw.Exists)
                noPigeons.Add(_seeSaw.Pivot);
            if (_chess != null && _chess.Exists)
                noPigeons.Add(_chess.Position);
            if (_bubbles != null && _bubbles.Exists)
                noPigeons.Add(_bubbles.Position);
            if (_moles != null && _moles.Exists)
                noPigeons.Add(_moles.Position);
            if (_jack != null && _jack.Exists)
                noPigeons.Add(_jack.Position);
            if (_striker != null && _striker.Exists)
                noPigeons.Add(_striker.Pad);
            if (_floor != null && _floor.Exists)
                noPigeons.Add(_floor.Position);
            if (_cradle != null && _cradle.Exists)
                noPigeons.Add(_cradle.Position);
            if (_tug != null && _tug.Exists)
                for (float along = -4f; along <= TugOfWar.Stretch; along += 6f)
                    noPigeons.Add(_tug.Home + _tug.Axis * along);
            if (_fruit != null && _fruit.Exists)
                noPigeons.Add(_fruit.Position);
            if (_tower != null && _tower.Exists)
                noPigeons.Add(_tower.Position);
            _pigeons.Init(World, noPigeons);
            // Shooting stars to wish on (not in a daily or a test drive: a wish is luck, and dailies are the same for everyone).
            _shootingStars = null;
            if (_daily == null && _testDrive == null)
            {
                _shootingStars = new GameObject("ShootingStars").AddComponent<ShootingStars>();
                _shootingStars.transform.SetParent(_runRoot, false);
                _shootingStars.Appeared += () =>
                {
                    if (State == GameState.Playing)
                        _hud.Toast(Mode == PlayerMode.Driving ? $"SHOOTING STAR!  HONK ({KeyFor("Horn")}) TO MAKE A WISH" : "SHOOTING STAR!");
                };
            }
            _fireworks = new GameObject("Fireworks").AddComponent<Fireworks>();
            _fireworks.transform.SetParent(_runRoot, false);
            _fireworks.Started += () => { if (State == GameState.Playing) _hud.Toast("MIDNIGHT!  FIREWORKS - DRIVE UNDER THEM"); };
            _fireworks.UnderBurst += () =>
            {
                if (State != GameState.Playing)
                    return;
                _bonus += 50;
                Combo(50);
            };
            _driveIn = new GameObject("DriveIn").AddComponent<DriveIn>();
            _driveIn.transform.SetParent(_runRoot, false);
            // (The buried treasure has no walls for the cinema to see: it is told where the X is.)
            var noCinema = new List<Vector3>(System.Linq.Enumerable.Concat(System.Linq.Enumerable.Concat(_props.RampPositions, _props.StuntPositions), _derby != null && _derby.Exists ? System.Linq.Enumerable.Append(_junkyards.Positions, _derby.Centre) : _junkyards.Positions));
            if (_treasure != null && _treasure.Exists)
                noCinema.Add(_treasure.Spot);
            if (_golf != null && _golf.Exists)
                noCinema.Add(_golf.Centre);          // (nor has the golf course)
            if (_worm != null && _worm.Exists)
                noCinema.Add(_worm.Centre);          // (nor has the sand worm's dune)
            if (_bullseye != null && _bullseye.Exists)
                noCinema.Add(_bullseye.Target);
            if (_alley != null && _alley.Exists)
                noCinema.Add(_alley.Centre);
            if (_dino != null && _dino.Exists)
            {
                noCinema.Add(_dino.Position);        // (nor have the dinosaur's bones)
                noCinema.Add(_dino.Jaws);
            }
            _driveIn.Init(World, noCinema);
            _washes = new GameObject("CarWashes").AddComponent<CarWashes>();
            _washes.transform.SetParent(_runRoot, false);
            // (Not over the hopscotch or a musical crossing, which lie on the next tile along the same streets.)
            var noWashes = new List<Vector3>();
            if (_hopscotch != null && _hopscotch.Exists)
                noWashes.Add(_hopscotch.Position);
            if (_crossing != null)
                noWashes.AddRange(_crossing.Positions);
            if (_ducks != null && _ducks.Exists)
                noWashes.Add(_ducks.Position);
            if (_pinwheels != null && _pinwheels.Exists)
                noWashes.Add(_pinwheels.Position);
            _washes.Init(World, noWashes);
            _railway = new GameObject("Railway").AddComponent<Railway>();
            _railway.transform.SetParent(_runRoot, false);
            _railway.Init(World, () => Driving, () => Walker);
            _railway.Beaten += ahead =>
            {
                if (State != GameState.Playing)
                    return;
                int points = Railway.BeatBonus(ahead);
                _bonus += points;
                Combo(points);
                Effects.Shake(0.4f);
                _hud.Toast(points >= 300 ? $"BEAT THE TRAIN BY A WHISKER!  +{points}" : $"BEAT THE TRAIN!  +{points}");
            };
            _railway.Smashed += kills =>
            {
                _run.TrainKills += kills;
                if (!Rules.Police || State != GameState.Playing)
                    return;
                _bonus += 150 * kills;
                _hud.Toast("TRAIN'D!  x" + kills + "  +" + (150 * kills));
            };
            _mascots = new GameObject("Mascots").AddComponent<Mascots>();
            _mascots.transform.SetParent(_runRoot, false);
            _mascots.Init(World, worldSeed);
            _mascots.Rolled += () =>
            {
                _hud.Radio("DISPATCH: ...IS THAT A GIANT DONUT?!");
                Effects.Shake(0.6f);
            };
            _mascots.Crushed += crushed =>
            {
                if (crushed <= 0 || !Rules.Police || State != GameState.Playing)
                    return;
                int bonus = 100 * crushed + (crushed >= 5 ? 500 : 0);
                _bonus += bonus;
                _hud.Toast("DONUT'D!  x" + crushed + "  +" + bonus);
            };
            _meteors.Ended += kills =>
            {
                if (kills > 0)
                    _hud.Toast("METEOR SHOWER OVER - " + kills + " COPS FLATTENED");
            };
            _officerRoot = Child("Officers");
            _officers.Clear();
            _heliTimers.Clear();
            _footPowerReadyAt = 0f;
            _fireWarned = false;
            Walker = null;
            Driving = null;
            SpawnPlayerCar(vehicle);
            SpawnMapVehicles();
        }

        /// <summary>
        /// (Re)creates the player's car at the spawn point: the equipped loadout, or
        /// another vehicle to preview in the garage.
        /// </summary>
        void SpawnPlayerCar(VehicleDef def = null)
        {
            if (Driving != null)
                Destroy(Driving.gameObject);
            Driving = SpawnVehicle(def ?? Progress.Vehicle, World.SpawnPosition, Quaternion.identity);
            Mode = PlayerMode.Driving;
            SnapCamera();
        }

        PlayerCar SpawnVehicle(VehicleDef def, Vector3 pos, Quaternion rot)
        {
            var car = new GameObject(def.Name).AddComponent<PlayerCar>();
            car.transform.SetParent(_vehicles, false);
            car.World = World;
            car.Configure(def, Progress.Skin, Progress.PaintFor(def), Progress.FinishFor(def));
            car.SmokeTint = Progress.SmokeTint;
            car.Teleport(pos, rot);
            car.Destroyed += OnVehicleDestroyed;
            car.Crashed += impact => OnPlayerCrashed(car, impact);
            car.ControlsEnabled = false;
            return car;
        }

        /// <summary>Boats wait at lake edges; jets and UFOs in parks. Each gets a marker.</summary>
        void SpawnMapVehicles()
        {
            // The closest lake and parks to the start always get one of each, so they're easy
            // to find; the rest are spread at random.
            var start = World.SpawnPosition;
            var shore = World.ShoreSpots();
            var parks = World.ParkSpots();
            shore.Sort((a, b) => Vector3.Distance(a.pos, start).CompareTo(Vector3.Distance(b.pos, start)));
            parks.Sort((a, b) => Vector3.Distance(a, start).CompareTo(Vector3.Distance(b, start)));
            if (shore.Count > 1) { var rest = shore.GetRange(1, shore.Count - 1); Shuffle(rest); shore.RemoveRange(1, shore.Count - 1); shore.AddRange(rest); }
            if (parks.Count > 3) { var rest = parks.GetRange(3, parks.Count - 3); Shuffle(rest); parks.RemoveRange(3, parks.Count - 3); parks.AddRange(rest); }
            // Boats wait at the docks: speedboats and SWAT boats, the closest dock first.
            var berths = new List<(Vector3 pos, Quaternion rot)>(World.DockBerths);
            berths.Sort((a, b) => Vector3.Distance(a.pos, start).CompareTo(Vector3.Distance(b.pos, start)));
            for (int i = 0; i < Mathf.Min(MapBoats, berths.Count); i++)
                AddMapVehicle(i % 2 == 0 ? "boat" : "swatboat", berths[i].pos, berths[i].rot);
            if (berths.Count == 0)
                for (int i = 0; i < Mathf.Min(2, shore.Count); i++)
                    AddMapVehicle("boat", shore[i].pos + shore[i].rot * Vector3.forward * (World.TileSize - 2f), shore[i].rot);   // out on the water, not the road
            // Parks in order: heli, jet, UFO near the start, then the same again further out.
            var flyers = new List<string>();
            for (int i = 0; i < Mathf.Max(MapJets, Mathf.Max(MapUfos, MapHelis)); i++)
            {
                if (i < MapHelis) flyers.Add("heli");
                if (i < MapJets) flyers.Add("jet");
                if (i < MapUfos) flyers.Add("ufo");
            }
            for (int i = 0; i < flyers.Count && i < parks.Count; i++)
                AddMapVehicle(flyers[i], parks[i], Quaternion.Euler(0f, Random.Range(0, 4) * 90f, 0f));
            // Motorbikes parked at the kerb: two in every kind of district.
            foreach (District d in System.Enum.GetValues(typeof(District)))
            {
                if (d == District.Water)
                    continue;
                var blocks = new List<Vector2Int>();
                for (int by = 0; by < World.BlocksPerSide; by++)
                    for (int bx = 0; bx < World.BlocksPerSide; bx++)
                        if (World.DistrictAt(World.BlockCenter(bx, by)) == d)
                            blocks.Add(new Vector2Int(bx, by));
                Shuffle(blocks);
                int placed = 0;
                foreach (var b in blocks)
                {
                    if (placed >= 2)
                        break;
                    var tile = new Vector2Int(b.x * World.Block + 2, b.y * World.Block);
                    var pos = World.TileCenter(tile) + new Vector3(0f, World.Curb, -8.9f);   // up on the pavement, out of the traffic lanes
                    if (World.TileAt(tile) != Tile.Road || World.IsBridge(tile) || World.IsWater(pos) || World.NearRail(pos, 4f) || World.IsBlocked(pos, 1f))
                        continue;
                    // (Not on the duck family's verge: they would spend the run in the air over it.)
                    if (_ducks != null && _ducks.Exists && Vector3.Distance(new Vector3(pos.x, 0f, pos.z), _ducks.Position) < 16f)
                        continue;
                    AddMapVehicle("motorbike", pos, Quaternion.LookRotation(Vector3.right));
                    placed++;
                }
            }
            if (World.AirportSpot is { } airport)
                AddMapVehicle("jet", airport.pos, airport.rot);          // a jet waiting on the airport runway

            // Ordinary cars left in suburban driveways: empty, so you can take one.
            var parked = new List<(Vector3 pos, Quaternion rot)>(World.ParkedCars);
            Shuffle(parked);
            var kinds = new[] { CarKind.Sedan, CarKind.Sedan, CarKind.Van, CarKind.Muscle, CarKind.Taxi };
            for (int i = 0; i < Mathf.Min(ParkedCars, parked.Count); i++)
            {
                var def = new VehicleDef
                {
                    Id = "parked", Name = "Car", MapOnly = true,
                    Model = kinds[Random.Range(0, kinds.Length)],
                    Paint = Palette.Traffic[Random.Range(0, Palette.Traffic.Length)],
                };
                SpawnVehicle(def, parked[i].pos, parked[i].rot);
            }
        }

        void AddMapVehicle(string id, Vector3 pos, Quaternion rot)
        {
            var car = SpawnVehicle(GameData.Vehicle(id), pos, rot);
            VehicleMarker.Attach(car.transform, 4f);
        }

        static void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        void SnapCamera()
        {
            bool showroom = State == GameState.Title;
            _cameraTarget.position = PlayerPos;
            if (showroom && Camera.main != null)
                _cameraTarget.position -= Flat(Camera.main.transform.right).normalized * ShowroomOffset;
            _zoom = showroom ? ShowroomZoom : 1f;
            if (_vcam != null)
            {
                _vcam.Follow = _cameraTarget;
                _vcam.transform.rotation = Quaternion.LookRotation(-CameraOffset);
                _vcam.PreviousStateIsValid = false;     // snap instead of gliding across the map
            }
        }

        Transform Child(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(_runRoot, false);
            return t;
        }

        // --- Getting in and out ---

        /// <summary>
        /// What the player is doing. Exactly one at a time, and each allows only its own
        /// controls, so driving and walking can never both be live.
        /// </summary>
        public enum PlayerMode { OnFoot, Entering, Driving, Exiting }
        public PlayerMode Mode { get; private set; } = PlayerMode.Driving;
        PlayerCar _transitionCar;                // the car being got into or out of
        PlayerCar _justLeft;
        float _justLeftTime;

        const float DoorOpenTime = 0.15f;      // quick: getting out should feel like a bail-out, not a ceremony
        const float StepOutTime = 0.28f;
        const float ClimbInTime = 0.3f;
        const float DoorCloseTime = 0.18f;

        float _footPowerReadyAt;

        /// <summary>Distance (m) and wrecks per garage vehicle this run, for mastery.</summary>
        readonly Dictionary<string, (float metres, int wrecks)> _vehicleUse = new();

        void TrackVehicle(string id, float metres, int wrecks)
        {
            _vehicleUse.TryGetValue(id, out var u);
            _vehicleUse[id] = (u.metres + metres, u.wrecks + wrecks);
        }

        /// <summary>
        /// A motorbike is open: while you ride one, your character sits on the saddle
        /// (parented to the model, so they lean into the bends with it).
        /// </summary>
        void SetRider(PlayerCar car, bool on)
        {
            if (car == null || car.Kind != CarKind.Motorbike)
                return;
            var old = car.ModelTransform.Find("Rider");
            if (old != null)
                Destroy(old.gameObject);
            if (!on)
                return;
            var rider = new GameObject("Rider");
            rider.transform.SetParent(car.ModelTransform, false);
            var local = car.ModelTransform.InverseTransformPoint(car.SeatPoint);
            rider.transform.localPosition = new Vector3(local.x, car.Size.size.y * 0.42f, local.z);
            var person = rider.AddComponent<VoxelPerson>();
            person.Build(Progress.Skin.Body, look: Progress.Skin.Look);
            person.Crouch = 0.75f;
            person.Animate(0f, 1f);
        }

        OnFootPlayer SpawnWalker(Vector3 pos, Quaternion rot)
        {
            var walker = new GameObject("OnFoot").AddComponent<OnFootPlayer>();
            walker.transform.SetParent(_runRoot, false);
            walker.Build(Progress.Skin, World);
            walker.Teleport(pos, rot);
            walker.Shot += OnWalkerShot;
            // The power's cooldown carries over between getting out of cars (no car-hop resets).
            walker.SetPowerCooldown(Mathf.Max(0f, _footPowerReadyAt - Time.time));
            walker.PowerUsed += cd => _footPowerReadyAt = Time.time + cd;
            return walker;
        }

        /// <summary>
        /// Gets out. Normally an animated sequence: the driver's door opens, the character
        /// swings out of the seat and stands up beside the car, the door shuts, then they
        /// can run. Sinking or exploding cars throw the driver straight out instead.
        /// </summary>
        void Exit(bool intoWater = false, bool thrown = false)
        {
            if (Driving == null || Mode != PlayerMode.Driving)
                return;
            // A boat under a bridge: there's nowhere to climb out to (the deck is overhead), so you stay aboard.
            if (!intoWater && !thrown && BoatUnderBridge(Driving))
            {
                _hud.Toast("CAN'T GET OUT UNDER A BRIDGE");
                return;
            }
            var car = Driving;
            _justLeft = Driving;
            _justLeftTime = Time.time;
            car.Ability?.ForceEnd();
            car.ControlsEnabled = false;
            Driving = null;
            SetRider(car, false);
            var spot = FindExitSpot(car, out bool driverSide);
            if (intoWater || thrown || spot == null)
            {
                // No time for doors: out where the car is (in the water, or clear of the wreck).
                // Beside the hull, never inside its collider.
                // In the water that means open water: never a bridge tile, which would stand you on the deck.
                // (A Hover Car out on the water counts like a boat; and the plain 'beside the car' spot never
                // crosses a railing either - then it's the other side.)
                bool onWater = car.IsBoatHull || car.Vehicle != null && car.Vehicle.Amphibious && World.IsWater(car.transform.position);
                var beside = car.transform.position - car.transform.right * (car.Size.extents.x + 0.7f);
                var pos = spot != null && !intoWater ? spot.Value
                    : onWater || intoWater ? WaterDropPoint(car)
                    : World.RailBetween(car.transform.position, beside) ? car.transform.position + car.transform.right * (car.Size.extents.x + 0.7f)
                    : beside;
                Walker = SpawnWalker(pos, car.transform.rotation);
                Mode = PlayerMode.OnFoot;
                return;
            }
            Walker = SpawnWalker(car.SeatPoint, car.transform.rotation);
            Mode = PlayerMode.Exiting;
            _transitionCar = car;
            StartCoroutine(ExitSequence(car, spot.Value, driverSide));
        }

        bool BoatUnderBridge(PlayerCar car) => car != null && car.IsBoatHull && World.UnderBridge(car.transform.position);

        /// <summary>
        /// Where someone lands when they're tipped out of a boat (or a sinking car): open water right
        /// beside the hull. Bridge tiles count as road, so a spot on one would put you up on the deck -
        /// under or beside a bridge it steps out across it (north/south) to the nearest open water.
        /// </summary>
        Vector3 WaterDropPoint(PlayerCar car)
        {
            var t = car.transform;
            var c = t.position;
            c.y = 0f;
            float sx = car.Size.extents.x + 0.7f, sz = car.Size.extents.z + 1.6f;
            bool Ok(Vector3 p) => World.IsWater(p, 0.3f) && !World.UnderBridge(p) && !World.IsBlocked(p, 0.6f);
            foreach (var p in new[] { c - t.right * sx, c + t.right * sx, c - t.forward * sz, c + t.forward * sz })
                if (Ok(p))
                    return p;
            for (float d = 1f; d <= World.TileSize * 1.5f; d += 1f)
                foreach (float s in new[] { 1f, -1f })
                {
                    var p = c + Vector3.forward * (s * d);     // bridges run east-west
                    if (Ok(p))
                        return p;
                }
            return c - t.right * sx;                           // nothing better (the old behaviour)
        }

        System.Collections.IEnumerator ExitSequence(PlayerCar car, Vector3 spot, bool driverSide)
        {
            var walker = Walker;
            walker.SetScripted(true);
            walker.SetCrouch(1f);
            Sound.Play(Sfx.Door, car.transform.position, 0.8f, 1.1f);
            // 1. Sitting, the door swings open (driver's side only: the other side just climbs out).
            for (float t = 0f; t < DoorOpenTime && Valid(car); t += Time.deltaTime)
            {
                if (driverSide)
                    car.SetDoorOpen(t / DoorOpenTime);
                walker.ScriptStep(car.SeatPoint, -car.transform.right, 0f);
                yield return null;
            }
            // 2. Swing out of the seat and stand up beside the car.
            var outside = spot;
            for (float t = 0f; t < StepOutTime && Valid(car); t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / StepOutTime);
                if (driverSide)
                    outside = car.DoorStandPoint;                 // follows the car if it's still rolling
                var p = Vector3.Lerp(car.SeatPoint, outside, k);
                walker.SetCrouch(1f - Mathf.Clamp01(k * 1.4f));
                walker.ScriptStep(p, outside - car.transform.position, 5f);
                yield return null;
            }
            if (!Valid(car) || walker == null)
                outside = spot;
            else if (!IsClear(outside, car))
                outside = FindExitSpot(car, out _) ?? spot;     // the car rolled on: the planned spot is blocked now
            // 3. On their feet: hand over the controls.
            if (walker != null)
            {
                walker.SetCrouch(0f);
                walker.SetScripted(false);
                // Keep running the way the car was going (on foot you run automatically).
                walker.Teleport(outside, Quaternion.LookRotation(Valid(car) ? Flat(car.transform.forward) : walker.transform.forward));
                // Off a boat onto a dock, running on would take you straight into the water.
                walker.WaitForInput = car != null && car.IsBoatHull;
            }
            Mode = PlayerMode.OnFoot;
            // 4. The door shuts behind them.
            for (float t = 0f; t < DoorCloseTime && Valid(car); t += Time.deltaTime)
            {
                car.SetDoorOpen(1f - t / DoorCloseTime);
                yield return null;
            }
            if (Valid(car))
            {
                car.SetDoorOpen(0f);
                if (driverSide)
                    Sound.Play(Sfx.Door, car.transform.position, 0.9f, 0.9f);
            }
            _transitionCar = null;
        }

        /// <summary>
        /// Gets in: walk to the driver's door, open it, climb into the seat, shut the
        /// door, then the car is yours. Cancelled if the car is wrecked or sinks first.
        /// </summary>
        void Enter(PlayerCar car)
        {
            if (Mode != PlayerMode.OnFoot || Walker == null || !Valid(car) || car == _transitionCar)
                return;
            Mode = PlayerMode.Entering;
            _transitionCar = car;
            StartCoroutine(EnterSequence(car));
        }

        System.Collections.IEnumerator EnterSequence(PlayerCar car)
        {
            var walker = Walker;
            walker.SetScripted(true);
            // 1. Run to the door, round the front or back of the car if starting on the far side.
            var route = new List<Vector3> { walker.transform.position };
            var local = car.transform.InverseTransformPoint(route[0]);
            var size = car.Size.extents;
            if (local.x > -size.x)
            {
                // Not already on the driver's side: go via the nearer corner on the driver's side.
                float endZ = local.z >= 0f ? size.z + 1.2f : -size.z - 1.2f;
                if (local.x > size.x * 0.5f)
                    route.Add(car.transform.TransformPoint(new Vector3(size.x + 1.2f, 0f, endZ)));   // passenger-side corner first
                route.Add(car.transform.TransformPoint(new Vector3(-size.x - 1.2f, 0f, endZ)));
            }
            for (int leg = 0; leg < route.Count; leg++)
            {
                var from = route[leg];
                bool last = leg == route.Count - 1;
                var to = last ? car.DoorStandPoint : route[leg + 1];
                to.y = 0f;
                float walk = Mathf.Clamp(Vector3.Distance(from, to) / OnFootPlayer.RunSpeed, 0.05f, 0.8f);
                for (float t = 0f; t < walk; t += Time.deltaTime)
                {
                    if (!Valid(car)) { CancelEnter(walker); yield break; }
                    var target = last ? car.DoorStandPoint : to;
                    walker.ScriptStep(Vector3.Lerp(from, target, t / walk), target - from, OnFootPlayer.RunSpeed);
                    yield return null;
                }
            }
            // 2. Face the car and open the door.
            Sound.Play(Sfx.Door, car.transform.position, 0.8f, 1.1f);
            for (float t = 0f; t < DoorOpenTime; t += Time.deltaTime)
            {
                if (!Valid(car)) { CancelEnter(walker); yield break; }
                car.SetDoorOpen(t / DoorOpenTime);
                walker.ScriptStep(car.DoorStandPoint, car.transform.right, 0f);
                yield return null;
            }
            // 3. Climb in and sit down.
            for (float t = 0f; t < ClimbInTime; t += Time.deltaTime)
            {
                if (!Valid(car)) { CancelEnter(walker); yield break; }
                float k = Mathf.SmoothStep(0f, 1f, t / ClimbInTime);
                walker.SetCrouch(k);
                var facing = Vector3.Slerp(car.transform.right, car.transform.forward, k);
                walker.ScriptStep(Vector3.Lerp(car.DoorStandPoint, car.SeatPoint, k), facing, 4f);
                yield return null;
            }
            walker.SetVisible(false);
            // 4. Shut the door, then take the wheel.
            for (float t = 0f; t < DoorCloseTime && Valid(car); t += Time.deltaTime)
            {
                car.SetDoorOpen(1f - t / DoorCloseTime);
                yield return null;
            }
            if (!Valid(car)) { CancelEnter(walker); yield break; }
            car.SetDoorOpen(0f);
            Sound.Play(Sfx.Door, car.transform.position, 0.9f, 0.9f);
            Destroy(walker.gameObject);
            Walker = null;
            Driving = car;
            SetRider(car, true);
            car.ControlsEnabled = true;
            Mode = PlayerMode.Driving;
            _transitionCar = null;
            var marker = car.GetComponentInChildren<VehicleMarker>();
            if (marker != null)
                Destroy(marker.gameObject);
        }

        /// <summary>The car was wrecked or sank while we were getting in: back on your feet.</summary>
        void CancelEnter(OnFootPlayer walker)
        {
            if (_transitionCar != null)
                _transitionCar.SetDoorOpen(0f);
            if (walker != null)
            {
                walker.SetVisible(true);
                walker.SetCrouch(0f);
                // Half inside the car? Step out to a clear spot before collisions come back on.
                var car = _transitionCar;
                if (car != null && Vector3.Distance(Flat(walker.transform.position - car.transform.position), Vector3.zero) < car.Size.extents.z + 0.6f
                    && FindExitSpot(car, out _) is { } spot)
                    walker.Teleport(spot, walker.transform.rotation);
                walker.SetScripted(false);
            }
            Mode = PlayerMode.OnFoot;
            _transitionCar = null;
        }

        /// <summary>
        /// Cancels any half-finished getting in or out (game over, reset, debug swap, the
        /// car blowing up): the door shuts and the person is left standing, in control.
        /// </summary>
        void StopTransitions()
        {
            StopAllCoroutines();
            if (Mode is PlayerMode.Entering or PlayerMode.Exiting)
                CancelEnter(Walker);
            else if (_transitionCar != null)
                _transitionCar.SetDoorOpen(0f);
            _transitionCar = null;
        }

        static bool Valid(PlayerCar car) => car != null && !car.IsDestroyed && !car.Sinking;

        /// <summary>
        /// Where to stand after getting out: the driver's side if it's clear, else the
        /// passenger side, else behind or in front. Clear means no building, water or
        /// other vehicle there. driverSide says whether it's the door that animates.
        /// </summary>
        Vector3? FindExitSpot(PlayerCar car, out bool driverSide)
        {
            var t = car.transform;
            var door = car.DoorStandPoint;
            var local = t.InverseTransformPoint(door);
            var candidates = new[]
            {
                door,
                t.TransformPoint(new Vector3(-local.x, 0f, local.z)),                       // passenger side
                t.position - t.forward * (car.Size.extents.z + 1.6f),                        // behind
                t.position + t.forward * (car.Size.extents.z + 1.6f),                        // in front
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                var p = candidates[i];
                p.y = 0f;
                if (IsClear(p, car))
                {
                    driverSide = i == 0;
                    return p;
                }
            }
            driverSide = false;
            return null;
        }

        bool IsClear(Vector3 p, PlayerCar ignore)
        {
            if (World.IsBlocked(p, 0.6f) || World.IsWater(p))
                return false;
            // Never out through a railing (a Hover Car hugging a bridge, a car parked against the coast rail).
            if (ignore != null && World.RailBetween(ignore.transform.position, p))
                return false;
            // From a boat you can step onto a dock or the shore, never up onto a bridge deck overhead.
            if (ignore != null && ignore.IsBoatHull && (World.UnderBridge(p) || World.UnderBridge(ignore.transform.position)))
                return false;
            foreach (var hit in Physics.OverlapSphere(p + Vector3.up, 0.8f, Layers.CarMask, QueryTriggerInteraction.Ignore))
                if (hit.attachedRigidbody != null && hit.attachedRigidbody != ignore.Rb)
                    return false;
            return true;
        }

        /// <summary>
        /// The closest vehicle you could get into right now, within reach of its
        /// bodywork: empty map vehicles (cars, boats, planes, UFOs), traffic, and
        /// police vehicles nobody is in (stopped, no officer out, not a helicopter).
        /// </summary>
        Car NearestEnterable()
        {
            Car best = null;
            float bestScore = float.MaxValue;
            var facing = Walker != null ? Walker.transform.forward : Vector3.forward;
            bool byWater = World.IsWater(PlayerPos) || World.OnDock(PlayerPos);
            void Consider(Car car)
            {
                if (car == null || car == Driving || !car.TryGetComponent<Collider>(out var col))
                    return;
                // A real boat hull sits down at water level; the Hover Car is amphibious too, but it rides up on
                // the road (and the bridge deck) like any car unless it's actually out on the water.
                bool hull = car is PlayerCar { IsBoatHull: true } || car is PoliceCar { IsBoat: true };
                bool boat = hull || car is PlayerCar { Vehicle: { Amphibious: true } };
                float d = Vector3.Distance(col.ClosestPoint(PlayerPos), PlayerPos);
                if (d > EnterReach + (boat ? 1.5f : 0f))           // boats sit low beside the dock: a little more reach
                    return;
                // Never through a railing: swimming beside a bridge you can't reach a car up on the deck,
                // and from the deck you can't drop into a boat passing underneath.
                // (Only a swimmer reaching something that's down on the water too may pass 'under' a railing.)
                bool carLow = hull || boat && World.IsWater(car.transform.position);
                if (!(carLow && byWater) && World.RailBetween(PlayerPos, col.ClosestPoint(PlayerPos)))
                    return;
                if (hull && !byWater && World.UnderBridge(car.transform.position))
                    return;
                // Prefer what you're running toward, and boats when you're on a dock or in the water,
                // so the car you just got out of doesn't always win.
                var to = car.transform.position - PlayerPos;
                to.y = 0f;
                float score = d - 2.5f * Mathf.Max(0f, Vector3.Dot(facing, to.normalized)) - (boat && byWater ? 3f : 0f)
                              + (car == _justLeft && Time.time - _justLeftTime < 3f ? 2.5f : 0f);   // you just got out of that one
                if (score < bestScore)
                {
                    bestScore = score;
                    best = car;
                }
            }
            foreach (Transform t in _vehicles)
                if (t.TryGetComponent(out PlayerCar car) && !car.Sinking && !car.IsDestroyed)
                    Consider(car);
            foreach (Transform t in _traffic)
                if (t.TryGetComponent(out TrafficCar traffic) && !traffic.BuiltFromParts && !VehicleFire.IsBurning(traffic) && traffic.CanCatchFire)   // (nobody steals a fuel tanker)
                    Consider(traffic);
            foreach (var cop in PoliceCar.All)
                if (!cop.IsWrecked && !cop.Flies && !cop.OfficerOut && cop.Speed < 4f && cop.Unit != PursuitUnit.Juggernaut)   // the boss can't be stolen
                    Consider(cop);
            return best;
        }

        const float EnterReach = 4.5f;    // metres from the vehicle's side

        public static string VehicleName(Car car) => car switch
        {
            PlayerCar p => p.Vehicle.Name,
            PoliceCar c => c.Unit switch
            {
                PursuitUnit.Swat => "SWAT Van", PursuitUnit.Humvee => "Army Humvee", PursuitUnit.Tank => "Tank",
                PursuitUnit.Boat => "Police Boat", PursuitUnit.Juggernaut => "Juggernaut", PursuitUnit.BountyHunter => "Bounty Hunter", _ => "Police Car",
            },
            _ => car.Kind switch
            {
                CarKind.Taxi => "Taxi", CarKind.Van => "Van", CarKind.Bus => "City Bus", CarKind.Pickup => "Pickup",
                CarKind.Suv => "SUV", CarKind.Hatchback => "Hatchback", _ => "Car",
            },
        };

        /// <summary>Gets into any vehicle: traffic and police vehicles are taken over first (the same model and colour, now yours).</summary>
        void EnterAny(Car car)
        {
            if (Mode != PlayerMode.OnFoot || car == null)
                return;
            if (car is PlayerCar mine)
            {
                Enter(mine);
                return;
            }
            var t = car.transform;
            var stolen = SpawnVehicle(StolenDef(car), t.position, t.rotation);
            Destroy(car.gameObject);
            Enter(stolen);
        }

        /// <summary>Stats for a taken-over vehicle, by what it is.</summary>
        static VehicleDef StolenDef(Car car)
        {
            var def = new VehicleDef { Id = "stolen", Name = VehicleName(car), MapOnly = true, Model = car.Kind, Paint = car.BodyColor, Speed = 0.95f };
            switch (car.Kind)
            {
                case CarKind.Police: def.Speed = 1.1f; def.Accel = 1.1f; def.Hearts = 4; break;
                case CarKind.Swat: def.Speed = 0.95f; def.Mass = 2.2f; def.Hearts = 5; def.Engine = EngineSound.Diesel; break;
                case CarKind.Humvee: def.Speed = 1f; def.Mass = 2.6f; def.Hearts = 6; def.Crusher = true; def.Engine = EngineSound.Diesel; break;
                case CarKind.Tank: def.Speed = 0.6f; def.Accel = 0.6f; def.Handling = 0.7f; def.Mass = 14f; def.Hearts = 10; def.Bulldozer = true; def.Engine = EngineSound.Diesel; break;
                case CarKind.PoliceBoat: def.Mass = 2.4f; def.Hearts = 5; def.Amphibious = true; def.Crusher = true; def.Engine = EngineSound.Boat; break;
                case CarKind.Bus: def.Speed = 0.85f; def.Accel = 0.8f; def.Handling = 0.75f; def.Mass = 5f; def.Hearts = 8; def.Engine = EngineSound.Diesel; break;
                case CarKind.Pickup: case CarKind.Suv: case CarKind.Van: def.Mass = 1.9f; def.Hearts = 4; def.Engine = EngineSound.Diesel; break;
            }
            return def;
        }

        // --- Per frame ---

        void Update()
        {
            HandleInput();
            // Title screen: the car turns slowly on its spot, like a showroom turntable.
            if (State == GameState.Title && Driving != null)
            {
                Driving.Teleport(World.SpawnPosition, Quaternion.Euler(0f, Time.time * 30f, 0f));
                // The home screen shows the city, not the car; other screens (garage...) show the car.
                bool home = _menu.OnHome;
                if (Driving.gameObject.activeSelf == home)
                    Driving.gameObject.SetActive(!home);
            }
            if (State == GameState.Paused)
                return;
            UpdateCamera(Time.deltaTime);
            UpdateTraffic();
            UpdatePedestrians();
            if (State == GameState.Ended)
                _gameOverTime += Time.deltaTime;
            if (State != GameState.Playing)
                return;

            // The time machine slows the world down while it charges.
            Time.timeScale = Time.unscaledTime < _slowMoUntil ? 0.35f : Driving != null && Driving.Ability != null ? Driving.Ability.TimeScale : 1f;
            if (_slowMoUntil > 0f && Time.unscaledTime >= _slowMoUntil)
            {
                _slowMoUntil = 0f;
                GraphicsQuality.SetTimeWarp(0f);
            }
            float dt = Time.deltaTime;
            _run.Seconds += dt;
            _run.Distance += PlayerSpeed * dt;
            if (Driving != null && !Driving.Vehicle.MapOnly)
                TrackVehicle(Driving.Vehicle.Id, PlayerSpeed * dt, 0);
            _run.TopSpeedKmh = Mathf.Max(_run.TopSpeedKmh, PlayerSpeed * KmhPerUnit);
            if (Driving != null && (Driving.NitroActive || Driving.Flying))
                _run.NitroSeconds += dt;
            if (Rules.TimeLimit > 0f)
            {
                // Timed modes: a countdown with a warning and beeps for the last seconds.
                _timeLeft -= dt;
                int secs = Mathf.CeilToInt(_timeLeft);
                if (secs <= 10 && !_timeWarned)
                {
                    _timeWarned = true;
                    _hud.Toast("10 SECONDS LEFT!");
                }
                if (secs <= 5 && secs < _lastBeep && secs > 0)
                {
                    _lastBeep = secs;
                    Sound.Play(Sfx.Beep, null, 0.8f, 1.6f);
                }
                if (_timeLeft <= 0f)
                {
                    BankPendingDrift();                  // a slide still going at the buzzer counts
                    EndRun("TIME UP!");
                    return;
                }
            }
            if (!FreeRoam)
            {
                UpdateDetection(dt);
                _wanted = 1 + (int)(_wantedTime / SecondsPerStar);     // no limit: the stars keep coming
                // Star milestones (5, 10, 15, 20) pay out the first time in a run.
                if (_wanted >= _nextMilestone && _testDrive == null)
                {
                    int cash = Mathf.RoundToInt(_nextMilestone * 50 * Rules.CashMultiplier * (_daily?.CashMult ?? 1f));
                    _runCash += cash;
                    _hud.Flash(Palette.Accent, 0.35f);
                    Sound.Play(Sfx.Unlock, null, 0.9f, 0.9f);
                    _hud.Toast(_nextMilestone >= 15 ? $"{_nextMilestone} STARS - PUBLIC ENEMY No.1!  +${cash}" : $"{_nextMilestone} STARS!  +${cash}");
                    _nextMilestone = _nextMilestone >= 20 ? int.MaxValue : _nextMilestone + 5;
                }
                // Stars earned this run: modes that start hot don't hand out star quests for free.
                _run.MaxStars = Mathf.Max(_run.MaxStars, _wanted - Mathf.Max(0, _startStars - 1));
                UpdatePolice(dt);
                UpdateBust(dt);
                if (State != GameState.Playing)
                    return;
            }
            UpdateDrift(dt);
            if (!FreeRoam)
                UpdateOfficers(dt);
            UpdateFireWarning();

            _coins.Maintain(PlayerPos, CoinCount + Rules.ExtraCoins + (Time.time < _cashRainUntil ? 30 : 0));
            _hearts.Maintain(PlayerPos, HeartPickups);
            if (Driving != null && !Airborne && (Driving.Health < Driving.MaxHearts || VehicleFire.IsBurning(Driving)))
            {
                int healed = _hearts.CollectNear(PlayerPos, CoinRadius);
                if (healed > 0)
                {
                    Driving.Heal(healed);
                    Sound.Play(Sfx.Heart);
                }
            }
            _powerUps.Maintain(PlayerPos, PowerUpCount);
            if (Driving != null && !Airborne && _powerUps.CollectNear(PlayerPos, CoinRadius + 0.8f, out var boxAt))
                ApplyPowerUp(PowerUps.Roll(Rules.Police), boxAt);
            UpdatePowerUps(dt);
            // The cash-magnet skin (on foot) and the magnet power-up pull in cash from much further away.
            bool magnet = Walker != null && Driving == null && Walker.Power == FootPower.Magnet || Time.time < _magnetUntil;
            float reach = magnet ? CoinRadius * 4f : CoinRadius;
            int collected = Airborne ? 0 : _coins.CollectNear(PlayerPos, reach);
            if (collected > 0)
                Sound.Play(Sfx.Cash);
            _run.Coins += collected;
            _runCash += Mathf.RoundToInt(collected * Coins.Value * Progress.Skin.Coins * Rules.CashMultiplier * (_daily?.CashMult ?? 1f));
            if (Driving != null)
                Driving.AddNitro(collected * CoinNitro);
            UpdateRampsAndRepairs();
            if (Rules.Heists)
            {
                var carrier = Driving != null ? Driving.transform : Walker != null ? Walker.transform : null;
                float top = Driving != null ? Driving.ModelTransform.localPosition.y + Driving.Size.max.y + 0.1f : 1.5f;   // on the roof, ride height included
                _heist.Tick(dt, RunTime, PlayerPos, PlayerSpeed * KmhPerUnit, Driving == null, carrier, top, false, AnyCopWithin);
            }
            if (_mascots != null)
                _mascots.Tick(dt, Driving, Walker);
            if (_meteors != null)
                _meteors.Tick(dt, RunTime, PlayerPos, Driving, Walker, Rules.Meteors && !(_tornado != null && _tornado.Active), Rules.TimeLimit > 0f ? 30f : 120f);
            if (_lightning != null)
                _lightning.Tick(dt, World, PlayerPos, Driving, Walker, Rules.Meteors);
            if (_tornado != null)
                _tornado.Tick(dt, RunTime, PlayerPos, Driving, Walker, Rules.Meteors && Rules.Police && Rules.TimeLimit <= 0f, _meteors != null && _meteors.Active || Rules.Heists && _heist.Objective != null);
            if (_gnomes != null)
                _gnomes.Tick(PlayerPos, Airborne);
            if (_holiday != null)
                _holiday.Tick(PlayerPos, Airborne);
            if (_driveIn != null && _driveIn.Tick(dt, Driving, Rules.Police && _wanted > 1, AnyCopWithin(PlayerPos, 25f)))
            {
                // Parked among the moviegoers after dark: lost in the crowd.
                _wantedTime = Mathf.Max(0f, _wantedTime - SecondsPerStar);
                PoliceCar.LoseTrack(World.RandomRoadPositionNear(PlayerPos, 60f, 120f) ?? PlayerPos, 5f);
                _run.Evades++;
                _hud.Toast("LOST IN THE CROWD AT THE DRIVE-IN!  -1 STAR");
                Sound.Play(Sfx.Unlock);
            }
            UpdateTips();
            UpdateCombo();
            if ((_starSample -= dt) <= 0f)
            {
                _starSample = 2f;
                _starHistory.Add(_wanted);            // for the graph on the game-over poster
            }
            UpdateSnowballs(dt);
            UpdateIce(dt);
            if (_pigeons != null)
                _pigeons.Tick(dt, PlayerPos);
            if (_tows != null)
                _tows.Tick(dt, PlayerPos);
            if (_buskers != null)
                _buskers.Tick(dt, PlayerPos, PlayerSpeed);
            if (_fireRings != null && _fireRings.Tick(dt, Driving) is var hoops and > 0)
            {
                int points = (_fireRings.Lit ? FireRings.NightBonus : FireRings.DayBonus) * hoops;
                _bonus += points;
                Combo(points);
                Sound.Play(_fireRings.Lit ? Sfx.Rocket : Sfx.Whoosh, null, 0.9f, 1.2f);
                _hud.Toast((_fireRings.Lit ? "RING OF FIRE!  +" : "THROUGH THE HOOP!  +") + points);
            }
            if (_skyCash != null && _skyCash.Tick(dt, Driving) is var sky and > 0)
            {
                int amount = Mathf.RoundToInt(SkyCash.Value * sky * Rules.CashMultiplier * (_daily?.CashMult ?? 1f));
                _runCash += amount;
                Combo(50);
                Sound.Play(Sfx.Cash, null, 1f, 1.3f);
                _hud.Toast("SKY CASH!  +$" + amount);
            }
            _parade?.Tick(dt, PlayerPos);
            UpdateIceCream(dt);
            _bowling?.Tick(dt, Driving);
            _rollers?.Tick(dt);
            if (_nets != null)
                _nets.Tick(dt, _wanted, Driving, ActivePolice(), Time.time < _shieldUntil);
            _cannon?.Tick(dt, Driving);
            _manholes?.Tick(dt, Driving, ActivePolice(), PlayerPos);
            _tumbleweeds?.Tick(dt, Driving, PlayerPos, ActivePolice());
            _trolleys?.Tick(dt, Driving, PlayerPos, ActivePolice());
            _tolls?.Tick(dt, Driving);
            _speedBumps?.Tick(dt, Driving);
            _glass?.Tick(dt, Driving, PlayerWhere);
            _hay?.Tick(dt, Driving, PlayerWhere);
            _piano?.Tick(dt, Driving, PlayerWhere);
            _arch?.Tick(dt, Driving, PlayerWhere);
            _scarecrows?.Tick(dt, Driving, PlayerWhere);
            _geysers?.Tick(dt, Driving, PlayerWhere);
            _parkingMeters?.Tick(dt, Driving);
            _railRider?.Tick(dt, Driving, World);
            _cement?.Tick(dt, Driving, ActivePolice(), World);
            _cans?.Tick(dt, Driving, ActivePolice());
            _magnet?.Tick(dt, ActivePolice(), PlayerWhere);
            _pinball?.Tick(dt, Driving, PlayerWhere);
            _donuts?.Tick(dt, Driving);
            _slalom?.Tick(dt, Driving, PlayerWhere);
            _sharks?.Tick(dt, Driving);
            _smoke?.Tick(dt, Driving, PlayerWhere);
            _fans?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _band?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _burger?.Tick(dt, Driving, PlayerWhere);
            _lighthouse?.Tick(dt);
            _duck?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _quakes?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _mirages?.Tick(dt, PlayerWhere);
            _ghostTrain?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _barnstormer?.Tick(dt, Driving);
            _redLights?.Tick(dt, Driving);
            _dice?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _birds?.Tick(dt, Driving, PlayerWhere);
            _seller?.Tick(dt, Driving, PlayerWhere);
            _whale?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _kite?.Tick(dt, Driving, PlayerWhere);
            _sprinklers?.Tick(dt, Driving, PlayerWhere);
            _golf?.Tick(dt, Driving, PlayerWhere);
            _trampoline?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _dolphins?.Tick(dt, Driving, PlayerWhere);
            _maize?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _carousel?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _seeSaw?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _crossing?.Tick(dt, Driving, PlayerWhere);
            _submarine?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _chess?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _bubbles?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _dino?.Tick(dt, Driving, ActivePolice());
            _bull?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _moles?.Tick(dt, Driving, PlayerWhere);
            _hopscotch?.Tick(dt, Driving, PlayerWhere);
            _jack?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _worm?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _pots?.Tick(dt, Driving, PlayerWhere);
            _striker?.Tick(dt, Driving, PlayerWhere);
            _floor?.Tick(dt, Driving, PlayerWhere);
            _runner?.Tick(dt, Driving, PlayerWhere);
            _fruit?.Tick(dt, Driving, PlayerWhere);
            _bullseye?.Tick(dt, Driving, PlayerWhere);
            _cradle?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _barrels?.Tick(dt, Driving, PlayerWhere);
            _ducks?.Tick(dt, Driving, PlayerWhere);
            _wave?.Tick(dt, Driving, PlayerWhere);
            _belt?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _pinwheels?.Tick(dt, Driving, PlayerWhere);
            _tower?.Tick(dt, Driving, PlayerWhere);
            _tug?.Tick(dt, Driving, ActivePolice(), PlayerWhere);
            _stones?.Tick(dt, Driving, PlayerWhere);
            _alley?.Tick(dt, Driving, PlayerWhere);
            _treasure?.Tick(dt, PlayerWhere, PlayerBody != null ? PlayerBody.linearVelocity.magnitude : 0f);
            // (In the bank: out of sight, searched for where the car went in.)
            if (_smoke != null && _smoke.Covering && Rules.Police)
                PoliceCar.LoseTrack(_smoke.EnteredAt, FactorySmoke.BlindTail);
            _paint?.Tick(dt, Driving);
            _beehives?.Tick(dt, Driving, ActivePolice());
            _mud?.Tick(dt, Driving, ActivePolice());
            if (_ufo != null)
            {
                bool dark = DayNight.Night >= AbductionUfo.NightFrom;
                _ufo.Tick(dt, Driving, dark);
                if (dark && _ufo.Present && !_ufoAnnounced)
                {
                    _ufoAnnounced = true;
                    _hud.Radio("FARMER ON THE CB: THAT LIGHT IS OVER MY FIELD AGAIN. NOBODY DRIVE INTO IT");
                }
            }
            _subway?.Tick(dt, Driving);
            _windmills?.Tick(dt, Driving, ActivePolice());
            _dynamite?.Tick(dt, Driving, ActivePolice());
            _cattle?.Tick(dt, Driving, ActivePolice());
            _waterRamps?.Tick(dt, Driving);
            _jetBlast?.Tick(dt, Driving, ActivePolice());
            _oilDrums?.Tick(dt, Driving, ActivePolice());
            _football?.Tick(dt, Driving, ActivePolice());
            _halfPipe?.Tick(dt, Driving);
            _pinata?.Tick(dt, Driving);
            _dominoes?.Tick(dt, Driving);
            _castle?.Tick(dt, Driving);
            // The derby gate stays up while something else is going on: a bank job, a race, a fare, a phone job, a pick-up.
            if (_derby != null)
                _derby.Tick(dt, Driving, Rules.Heists && _heist.Objective != null || _race != null && (_race.Busy || _race.Pending)
                                         || _taxi != null && _taxi.Riding || _phone != null && _phone.Working || _extract != null && _extract.Active);
            if (_ferry != null)
            {
                _ferry.Tick(dt, PlayerBody);
                // Officers and dogs on the deck are not physics bodies: carry them along too.
                if (_ferry.Moving && _officerRoot != null)
                    foreach (Transform t in _officerRoot)
                        if (Ferry.DeckAt(t.position))
                            t.position += _ferry.FrameDelta;
                // The first time you come near it, and the first time it takes you across.
                if (!_ferryHailed && Vector3.Distance(PlayerPos, _ferry.Position) < 70f)
                {
                    _ferryHailed = true;
                    _hud.Radio("FERRY: DRIVE ON WHEN THE GATE'S UP - WE'LL TAKE YOU ACROSS THE RIVER");
                }
                if (!_ferryRode && _ferry.Moving && Ferry.DeckAt(PlayerPos))
                {
                    _ferryRode = true;
                    _hud.Toast(Rules.Police ? "ALL ABOARD!  THE POLICE CAN'T FOLLOW" : "ALL ABOARD!");
                }
            }
            _junkyards?.Tick(dt, Driving, ActivePolice());
            _speedZones?.Tick(Driving);
            if (_blimp != null)
                _blimp.Report(_wanted, PoliceCar.PlayerSeen, DistrictPhrase(World.DistrictAt(PlayerPos)), SuspectPhrase(), ActivePolice().Count);
            if (_rainbow != null && _rainbow.Tick(Driving, PlayerPos))
            {
                int amount = Mathf.RoundToInt(Rainbow.Cash * Rules.CashMultiplier * (_daily?.CashMult ?? 1f));
                _runCash += amount;
                Driving.AddNitro(1f);
                Combo(100);
                Sound.Play(Sfx.Jingle, null, 0.9f, 1.2f);
                _hud.Toast("LUCKY RAINBOW!  +$" + amount + "  FULL NITRO");
            }
            if (_drawbridge != null && _drawbridge.Tick(dt, Driving, PlayerPos, ActivePolice()) > 0)
                _hud.Toast("COP IN THE RIVER!");
            if (_balls != null && _balls.Tick(dt, Driving, ActivePolice()) > 0)
                _hud.Toast("WRECKING BALL!");
            if (_carts != null && _carts.Tick(Driving) is var carts and > 0)
            {
                _bonus += 25 * carts;
                _run.Smashed += carts;
                Combo(25);
                _hud.Toast("FOOD FIGHT!  +25");
            }
            if (_towers != null && _towers.Tick(Driving, dt) is var towers and > 0)
            {
                _bonus += 150 * towers;
                _run.Smashed += towers;
                Combo(150);
                _hud.Toast("WATER TOWER DOWN!  +150");
            }
            UpdateCashRain();
            UpdatePit(dt);
            UpdateCanisters();
            if (_cashDrop != null && _cashDrop.Tick(dt, Driving, PlayerPos) is var (dropCash, caught) && dropCash > 0)
            {
                int amount = Mathf.RoundToInt(dropCash * Rules.CashMultiplier);
                _runCash += amount;
                Combo(caught ? 200 : 100);
                Sound.Play(Sfx.Cash);
                _hud.Toast(caught ? "CAUGHT IT MID-AIR!  +$" + amount : "CASH CRATE!  +$" + amount);
            }
            TrafficCar.GangActive = Rules.Police;
            UpdateBillboards(dt);
            if (_extract != null)
            {
                if (!_extract.Used && _wanted >= 8 && Time.time > _extractRetry)
                {
                    _extractRetry = Time.time + 3f;       // no landing spot found? try again in a moment, not every frame
                    _extract.Offer(World, PlayerPos);
                }
                if (_extract.Tick(dt, Driving, PlayerPos, Walker != null))
                {
                    // Up, up and away: the run ends in style.
                    int prize = 3000 + 250 * _wanted;
                    _bonus += prize;
                    _run.Extracted++;
                    _hud.Toast($"YOU GOT AWAY!  +{prize}");
                    Sound.Play(Sfx.Unlock);
                    EndRun("ESCAPED!");
                    return;
                }
            }
            UpdateChatter(dt);
            _shootingStars?.Tick(dt, DayNight.Night >= ShootingStars.NightFrom);
            if (_fireworks != null)
                _fireworks.Tick(dt, PlayerPos, _daily == null);   // dailies stay identical for everyone
            // (A derby in progress counts like a bank job: nothing else starts or runs its clock meanwhile.)
            bool heistBusy = Rules.Heists && _heist.Objective != null || _derby != null && _derby.State == DerbyRing.Phase.Running;
            // A ringing phone or a phone job holds off new race offers and taxi hails (they take turns).
            bool phoneBusy = _phone != null && (_phone.Ringing || _phone.Working);
            if (_race != null)
            {
                _race.Tick(dt, Driving, heistBusy && !_race.Busy || _taxi != null && (_taxi.Riding || _taxi.Hailing) || phoneBusy);
                // 3-2-1: both cars wait on the line.
                if (_race.Counting && Driving != null)
                    Driving.Rb.linearVelocity = Vector3.MoveTowards(Driving.Rb.linearVelocity, Vector3.zero, 60f * dt);
            }
            if (_taxi != null)
                _taxi.Tick(dt, PlayerPos, Driving, heistBusy || _race != null && _race.Pending || phoneBusy);
            // Phone-booth jobs wait their turn behind the bigger things (a bank job, a race, a fare).
            if (_phone != null)
                _phone.Tick(dt, PlayerPos, PlayerSpeed, Driving != null && Driving.Flying, _run, Rules.Police, _wanted,
                    heistBusy || _race != null && (_race.Pending || _race.Busy) || _taxi != null && (_taxi.Riding || _taxi.Hailing));
            // The music heats up with the chase: layer 1 from 3 stars, layer 2 from 6 (or a boss on the way).
            Sound.SetIntensity(Rules.Police ? Mathf.Clamp((_wanted - 2) / 3f, 0f, 2f) : Rules.TimeLimit > 0f && _timeLeft < 15f ? 1f : 0f);
            // Achievements pop up the moment they're earned, not just at the end of the run.
            if (_testDrive != null)
            {
                _testDriveLeft -= dt;
                _hud.SetObjective($"TEST DRIVE: {_testDrive.Name.ToUpperInvariant()}   {Mathf.CeilToInt(Mathf.Max(0f, _testDriveLeft))}s", _testDriveLeft / TestDriveSeconds);
                if (_testDriveLeft <= 0f)
                {
                    EndTestDrive();
                    return;
                }
            }
            else if ((_achievementCheck -= dt) <= 0f)
            {
                _achievementCheck = 2f;
                foreach (var a in Progress.CheckAchievements(_run))
                    _hud.Achievement(a.Name, a.Reward);
            }
            if (_trial != null && _trial.Tick(PlayerPos))
            {
                _run.Checkpoints++;
                Sound.Play(Sfx.Quest, null, 0.9f, 1.2f);
                if (_trial.Finished)
                {
                    _run.TrialBonus = Mathf.CeilToInt(Mathf.Max(0f, _timeLeft)) * TimeTrial.PointsPerSecondLeft;
                    _hud.Toast($"COURSE COMPLETE! +{_run.TrialBonus} TIME BONUS");
                    EndRun("FINISHED!");
                    return;
                }
                _timeLeft += TimeTrial.TimeBonus;
                _timeWarned = _timeLeft <= 10f;
                _lastBeep = 99;
                _hud.Toast($"CHECKPOINT {_trial.Cleared}/{_trial.Total}  +{TimeTrial.TimeBonus:0}s");
            }
            string objective = Rules.Heists ? _heist.Objective : null;
            if (_testDrive != null)
            {
                // the test-drive countdown banner is already up
            }
            else if (_extract != null && _extract.Active)
                _hud.SetObjective($"GETAWAY CHOPPER   {Mathf.CeilToInt(_extract.Left)}s", _extract.Left / 60f);
            else if (_derby != null && _derby.Objective != null)
                _hud.SetObjective(_derby.Objective, _derby.Progress01);
            else if (_race != null && _race.Busy)
                _hud.SetObjective(_race.Objective, _race.Progress01);
            else if (_trial != null)
                _hud.SetObjective($"CHECKPOINT {Mathf.Min(_trial.Cleared + 1, _trial.Total)} / {_trial.Total}", _trial.LegProgress01);
            else if (objective == null && _phone != null && _phone.Objective != null)
                _hud.SetObjective(_phone.Objective, _phone.Progress01);          // a job on the clock outranks the weather banners
            else if (objective == null && _tornado != null && _tornado.Active)
                _hud.SetObjective("TORNADO!  LEAD THE POLICE INTO IT", _tornado.Left / 30f);
            else if (objective == null && _meteors != null && _meteors.Active)
                _hud.SetObjective("METEOR SHOWER!  DODGE THE RED RINGS", _meteors.Left / 25f);
            else if (objective == null && _race != null && _race.Objective != null)
                _hud.SetObjective(_race.Objective, _race.Progress01);
            else if (objective == null && _taxi != null && _taxi.Objective != null)
                _hud.SetObjective(_taxi.Objective, _taxi.Progress01);
            else if (objective == null && _barrels != null && _barrels.Racing)
                _hud.SetObjective($"BARREL RACE   {_barrels.Rounded} / {BarrelRace.Barrels}   {Mathf.CeilToInt(_barrels.TimeLeft)}s", _barrels.TimeLeft / BarrelRace.TimeLimit);
            else
                _hud.SetObjective(objective, _heist.Progress01);

            // A car that drives into the water sinks, and you swim out. Police can't follow.
            if (Driving != null && !Driving.Flying && !Driving.Hopping && !Driving.Vehicle.Amphibious && World.IsWater(PlayerPos, 1.2f))
            {
                var sinking = Driving;
                Exit(intoWater: true);
                sinking.Sink();
            }
            // Empty cars that roll into the water sink too.
            foreach (Transform t in _vehicles)
                if (t.TryGetComponent(out PlayerCar empty) && empty != Driving && empty != _transitionCar && !empty.Sinking
                    && !empty.IsDestroyed && !empty.Vehicle.Amphibious && !empty.Flying && World.IsWater(t.position, 1.2f))
                    empty.Sink();

            string prompt = "";
            Car enterTarget = null;
            if (Mode == PlayerMode.Driving && Driving != null)
                prompt = Driving.Flying || Driving.Hopping || BoatUnderBridge(Driving) ? "" : "EXIT";
            else if (Mode == PlayerMode.OnFoot && NearestEnterable() is { } near)
            {
                enterTarget = near;
                prompt = $"GET IN {VehicleName(near).ToUpperInvariant()}";
            }
            else if (Mode == PlayerMode.Entering)
            {
                enterTarget = _transitionCar;
                prompt = "ENTERING...";
            }
            else if (Mode == PlayerMode.Exiting)
                prompt = "EXITING...";
            UpdateEnterHighlight(enterTarget);
            UpdateHudExtras(dt);
            UpdateMap();
            _hud.SetTimeUrgent(Rules.TimeLimit > 0f && _timeLeft < 10f);
            _hud.UpdateRun(Rules.TimeLimit > 0f ? Mathf.Max(0f, _timeLeft) : RunTime, Score, _runCash, _wanted, _bustMeter / (BustTime * Progress.Skin.BustTime),
                (int)(PlayerSpeed * KmhPerUnit), Driving != null ? Driving.NitroTank : null, prompt,
                Driving != null ? Driving.Health : Walker != null ? Walker.Health : 0f,
                Driving != null ? Driving.MaxHearts : Walker != null ? OnFootPlayer.MaxHealth : 0,
                Driving != null && !Driving.Vehicle.MapOnly ? Driving.Gear : 0);
            if (Driving != null || Walker == null)
                _hud.UpdateAbility(Driving != null ? Driving.Ability : null);
            else
                _hud.UpdateAbility(Walker.PowerName, Walker.PowerCharge, Walker.PowerActive, Walker.PowerReady, Walker.PowerCooldownLeft, Walker.PowerPassive);
            _hud.UpdateEvade(_sinceSeen / EvadeTime, !FreeRoam && !PoliceCar.PlayerSeen);
        }

        // --- Police on foot, gunfire, fire ---

        const int MaxOfficers = 2;
        const float OfficerAccuracy = 0.3f;        // close range, standing still
        const float HeliAccuracy = 0.18f;
        const float HeliFireInterval = 3f;
        const float HeliRange = 22f;
        const float BlastRadius = 5.5f;

        readonly List<PoliceOfficer> _officers = new();
        readonly List<K9Dog> _dogs = new();
        const int MaxDogs = 2;
        readonly Dictionary<PoliceCar, float> _heliTimers = new();
        Transform _officerRoot;
        bool _fireWarned;

        /// <summary>
        /// While the player is on foot, police cars that pull up nearby let an officer
        /// out (up to MaxOfficers at once) who runs into range and shoots; helicopters
        /// shoot from above. Once the player is driving again, officers go back to their cars.
        /// </summary>
        void UpdateOfficers(float dt)
        {
            bool onFoot = Walker != null && Mode == PlayerMode.OnFoot && !Walker.IsDown;
            _officers.RemoveAll(o => o == null);
            _dogs.RemoveAll(d => d == null || d.Gone);
            if (onFoot)
            {
                foreach (var cop in ActivePolice())
                {
                    if (_officers.Count >= MaxOfficers)
                        break;
                    if (!cop.CanDeployOfficer || Vector3.Distance(cop.transform.position, PlayerPos) > PoliceCar.OnFootStopDistance + 4f
                        || !cop.CanSeePlayer(PlayerPos))
                        continue;
                    var spot = cop.DoorStandPoint;
                    if (World.IsBlocked(spot, 0.4f) || World.IsWater(spot))
                        continue;
                    var officer = PoliceOfficer.Spawn(cop, spot, World, _officerRoot);
                    officer.Fire += OnOfficerFire;
                    cop.DeployOfficer(officer);
                    cop.SetDoorOpen(1f);
                    _officers.Add(officer);
                    Sound.Play(Sfx.Door, spot, 0.7f);
                    if (_officers.Count == 1)
                        _hud.Radio("UNIT 4: SUSPECT ON FOOT, OFFICERS PURSUING. SHOTS AUTHORISED");
                    // From 3 stars a K-9 often jumps out too.
                    if (_wanted >= 3 && _dogs.Count < MaxDogs && Random.value < 0.6f)
                    {
                        var dogSpot = spot - cop.transform.forward * 1.2f;
                        if (!World.IsBlocked(dogSpot, 0.3f) && !World.IsWater(dogSpot))
                        {
                            _dogs.Add(K9Dog.Spawn(cop, dogSpot, World, _officerRoot));
                            _hud.Radio("UNIT 4: K-9 RELEASED!");
                            Sound.Play(Sfx.Beep, dogSpot, 0.6f, 1.8f);
                        }
                    }
                }
                // Helicopters fire down from above, police boats from the water, when close.
                foreach (var cop in ActivePolice())
                {
                    if (!cop.Flies && !cop.IsBoat)
                        continue;
                    var flat = cop.transform.position - PlayerPos;
                    flat.y = 0f;
                    _heliTimers.TryGetValue(cop, out float timer);
                    timer -= dt;
                    if (flat.magnitude < HeliRange && timer <= 0f)
                    {
                        timer = HeliFireInterval;
                        Shoot(cop.transform.position + Vector3.up * (cop.Flies ? 7f : 1.6f), HeliAccuracy);
                    }
                    _heliTimers[cop] = timer;
                }
            }
            // Officers chase whenever the player is out of a car (even mid get-in, so a cancelled
            // get-in doesn't send them home); once the player is driving they head back.
            Vector3? target = Walker != null && !Walker.IsDown && Mode != PlayerMode.Driving && !PoliceCar.Blind ? Walker.Chest : null;
            foreach (var officer in _officers.ToArray())
                if (officer != null)
                    officer.Tick(target, dt);
            var dogTarget = Walker != null && Walker.Swimming ? null : target;      // dogs don't follow you into the water
            foreach (var dog in _dogs.ToArray())
                if (dog != null && dog.Tick(dogTarget, Driving, dt) && Walker != null)
                    Walker.TakeHit(dog.transform.position);      // a bite: knocked back like a hit
            // Forget helicopters that are gone.
            foreach (var heli in new List<PoliceCar>(_heliTimers.Keys))
                if (heli == null || heli.IsWrecked)
                    _heliTimers.Remove(heli);
            // Doors shut on cars whose officer is back.
            foreach (var cop in ActivePolice())
                if (!cop.OfficerOut && !cop.Flies)
                    cop.SetDoorOpen(0f);
        }

        void OnOfficerFire(PoliceOfficer officer, Vector3 muzzle)
        {
            if (Walker != null && Mode == PlayerMode.OnFoot)
                Shoot(muzzle, OfficerAccuracy);
        }

        /// <summary>
        /// One shot at the player on foot: a bang, a muzzle flash and a tracer. It hits
        /// if the shooter can see them and the dice say so; accuracy drops with range
        /// and against a sprinting target. A miss kicks up dust next to them.
        /// </summary>
        void Shoot(Vector3 muzzle, float accuracy)
        {
            if (Walker == null || PoliceCar.Blind)
                return;
            var target = Walker.Chest;
            float dist = Vector3.Distance(muzzle, target);
            bool clear = !Physics.Linecast(muzzle, target, Layers.WallMask, QueryTriggerInteraction.Ignore);
            float chance = accuracy * Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(dist / 35f)) * (Walker.Speed > OnFootPlayer.RunSpeed + 1f ? 0.65f : 1f);
            bool hit = clear && Random.value < chance;
            var end = hit ? target : target + new Vector3(Random.Range(-1.6f, 1.6f), -target.y + 0.05f, Random.Range(-1.6f, 1.6f));
            Sound.Play(Sfx.Gunshot, muzzle, 0.9f);
            Pedestrian.Scare(muzzle, 25f);
            Effects.Sparkle(muzzle, Palette.FlameYellow, 4, 1.2f);
            Tracer(muzzle, end);
            if (hit)
                Walker.TakeHit(muzzle);
            else
            {
                Effects.Dust(end, Vector3.zero);
                Sound.Play(Sfx.Ricochet, end, 0.5f);
            }
        }

        static Material _tracerMaterial;

        /// <summary>A brief bright streak from the gun to where the bullet went.</summary>
        void Tracer(Vector3 from, Vector3 to)
        {
            var go = new GameObject("Tracer");
            go.transform.SetParent(_effects, false);
            var line = go.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startWidth = 0.08f;
            line.endWidth = 0.03f;
            line.sharedMaterial = _tracerMaterial != null ? _tracerMaterial : _tracerMaterial = Materials.Glow(new Color(1f, 0.92f, 0.55f, 0.9f));
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Destroy(go, 0.07f);
        }

        /// <summary>The player on foot was shot: red flash and a jolt; the third hit ends the run.</summary>
        void OnWalkerShot(Vector3 from)
        {
            _hud.Flash(Palette.Danger, 0.45f);
            Effects.Shake(0.5f);
            Sound.Play(Sfx.Hurt, null, 1f);
            if (Walker != null && Walker.IsDown)
                EndRun("WASTED!");
        }

        /// <summary>Anything burned out by fire explodes: the player's or a parked car, police, traffic.</summary>
        void OnCarBurnedOut(Car car)
        {
            if (car == null || World == null)
                return;
            switch (car)
            {
                case PlayerCar pc:
                    pc.BurnOut();                     // explodes through the normal destroyed path
                    return;
                case PoliceCar cop:
                    cop.TakeDamage(999f);             // wrecked: OnPoliceWrecked spawns the explosion
                    return;
                case TrafficCar traffic:
                    traffic.BurnOut();
                    Explosion.Spawn(car.transform.position, _effects);
                    BlastNear(car.transform.position);
                    return;
            }
        }

        /// <summary>An explosion close to the player on foot knocks them down a heart.</summary>
        void BlastNear(Vector3 at)
        {
            if (Walker != null && Mode == PlayerMode.OnFoot && Vector3.Distance(Walker.transform.position, at) < BlastRadius)
                Walker.TakeHit(at);
        }

        /// <summary>Tell the player the moment their car catches fire, once per fire.</summary>
        void UpdateFireWarning()
        {
            bool burning = Driving != null && VehicleFire.IsBurning(Driving);
            if (burning && !_fireWarned)
            {
                _hud.Toast("ON FIRE! REPAIR IT OR BAIL OUT!");
                Sound.Play(Sfx.Beep, null, 0.8f, 0.8f);
            }
            _fireWarned = burning;
        }

        // --- Enter highlight: a green box round the vehicle and a line to it ---

        LineRenderer _enterLine, _enterBox;
        static Material _enterMaterial;

        LineRenderer NewLine(string name, int points, bool loop)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(_runRoot, false);
            line.positionCount = points;
            line.loop = loop;
            line.useWorldSpace = true;
            line.numCornerVertices = 2;
            line.sharedMaterial = _enterMaterial != null ? _enterMaterial : _enterMaterial = Materials.Glow(new Color(0.25f, 1f, 0.35f, 0.9f));
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        /// <summary>
        /// Shows which vehicle SPACE will get you into: a pulsing green square on the
        /// ground round it and a green line from you to its door, plus "ENTERING..."
        /// over it while you climb in.
        /// </summary>
        void UpdateEnterHighlight(Car target)
        {
            if (_enterLine == null)
            {
                _enterLine = NewLine("EnterLine", 2, false);
                _enterBox = NewLine("EnterBox", 4, true);
            }
            bool show = target != null && Walker != null;
            _enterLine.enabled = _enterBox.enabled = show;
            _hud.UpdateEnterLabel(Camera.main, show ? target.transform.position + Vector3.up * (target.Size.max.y + 1.2f) : null,
                Mode == PlayerMode.Entering ? "ENTERING..." : "");
            if (!show)
                return;
            float pulse = 0.12f + 0.05f * Mathf.Sin(Time.time * 8f);
            _enterBox.startWidth = _enterBox.endWidth = pulse;
            _enterLine.startWidth = 0.1f;
            _enterLine.endWidth = 0.06f;
            var t = target.transform;
            var e = target.Size.extents + new Vector3(0.5f, 0f, 0.5f);
            var c = target.Size.center;
            var corners = new[] { new Vector3(-e.x, 0f, -e.z), new Vector3(-e.x, 0f, e.z), new Vector3(e.x, 0f, e.z), new Vector3(e.x, 0f, -e.z) };
            for (int i = 0; i < 4; i++)
            {
                var p = t.TransformPoint(new Vector3(c.x, 0f, c.z) + corners[i]);
                p.y = 0.15f;
                _enterBox.SetPosition(i, p);
            }
            var from = Walker.transform.position;
            var to = target.DoorStandPoint;
            from.y = to.y = 0.15f;
            _enterLine.SetPosition(0, from);
            _enterLine.SetPosition(1, to);
        }

        // --- Drifting ---

        /// <summary>
        /// Sliding sideways at speed builds drift points: more for a sharper angle and
        /// a faster car, multiplied by a combo that grows every 1.5 s you keep it going.
        /// Straighten up for a moment to bank them into the score; crash and they're lost.
        /// </summary>
        void UpdateDrift(float dt)
        {
            var car = Driving;
            bool drifting = false;
            float angle = 0f;
            if (car != null && !car.Flying && !car.Hopping && car.Speed > 10f)
            {
                angle = Vector3.Angle(car.transform.forward, Flat(car.Velocity));
                drifting = angle > 14f && angle < 110f;
            }
            int combo = 1 + Mathf.Min(4, (int)(_driftTime / 1.5f));
            int banked = 0;
            if (drifting)
            {
                _driftTime += dt;
                _driftIdle = 0f;
                // Neon drift zones downtown pay double.
                bool zone = _driftZones != null && _driftZones.Contains(car.transform.position);
                if (zone && !_inDriftZone)
                    _hud.Toast("DRIFT ZONE!  POINTS x2");
                _inDriftZone = zone;
                _driftPoints += angle * car.Speed * dt * 0.05f * combo * (zone ? DriftZones.Multiplier : 1f);
            }
            if (car == null || _driftZones == null || !_driftZones.Contains(car.transform.position))
                _inDriftZone = false;                     // left the zone (a wobble mid-slide doesn't re-announce it)
            if (!drifting && _driftPoints > 0f && (_driftIdle += dt) > 0.6f)
            {
                banked = (int)_driftPoints;
                if (banked >= 10)
                {
                    _bonus += banked;
                    _run.DriftPoints += banked;
                    Sound.Play(Sfx.Drift);
                }
                else
                    banked = 0;
                _driftPoints = _driftTime = 0f;
            }
            _hud.UpdateDrift((int)_driftPoints, combo, banked);
        }

        /// <summary>Banks a drift still in progress (when a timed run ends mid-slide).</summary>
        void BankPendingDrift()
        {
            int pending = (int)_driftPoints;
            if (pending >= 10)
            {
                _bonus += pending;
                _run.DriftPoints += pending;
            }
            _driftPoints = _driftTime = 0f;
        }

        /// <summary>
        /// Police drones from 7 stars: one, plus another every 3 stars (max 3), launched
        /// every 12 s from just off-screen. True if any of them has eyes on the player.
        /// </summary>
        bool UpdateDrones(float dt)
        {
            // A lost drone (EMP'd, crashed or out of battery) takes a while to replace: a window to slip away.
            if (_drones.RemoveAll(d => d == null || d.Gone) > 0)
                _droneTimer = Mathf.Max(_droneTimer, 20f);
            int want = Rules.Police && State == GameState.Playing && _wanted >= 7 ? Mathf.Min(3, 1 + (_wanted - 7) / 3) : 0;
            _droneTimer -= dt;
            if (_drones.Count < want && _droneTimer <= 0f)
            {
                _droneTimer = 12f;
                var dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                _drones.Add(PoliceDrone.Spawn(PlayerPos + dir * 45f, _runRoot));
                _hud.Radio(_drones.Count == 1 ? "DISPATCH: LAUNCHING SURVEILLANCE DRONE" : "DISPATCH: ANOTHER DRONE IN THE AIR");
                Sound.Play(Sfx.Beep, null, 0.5f, 1.6f);
            }
            bool watching = false;
            foreach (var d in _drones)
            {
                d.Tick(PlayerPos, dt);
                watching |= d.Watching;
            }
            return watching;
        }

        /// <summary>Any working ground pursuer within radius of p?</summary>

        bool AnyCopWithin(Vector3 p, float radius)
        {
            foreach (var cop in PoliceCar.All)
                if (!cop.IsWrecked && !cop.Flies && !cop.Disabled && Vector3.Distance(cop.transform.position, p) < radius)
                    return true;
            return false;
        }

        void OnPlayerCrashed(PlayerCar car, float impact)
        {
            if (car == Driving)
                _lastCrashTime = Time.time;            // a scrape spoils any near miss in progress
            if (car == Driving && _heist != null)
                _heist.OnCrash(impact, car.transform.position);
            // A big crash makes noise: while hidden, the police hear where you are.
            if (car == Driving && impact > 14f && Rules.Police && !PoliceCar.PlayerSeen && !PoliceCar.Blind && State == GameState.Playing)
            {
                PoliceCar.LastKnown = PlayerPos;
                if (Time.time - _lastCrashCall > 8f)
                {
                    _lastCrashCall = Time.time;
                    _hud.Radio("DISPATCH: CRASH REPORTED, ALL UNITS CHECK IT OUT");
                }
            }
            if (car != Driving || _driftPoints <= 0f)
                return;
            _driftPoints = _driftTime = 0f;      // crashed mid-drift: the combo is lost
            _hud.UpdateDrift(0, 1, 0);
        }

        void OnWeatherChanged(WeatherKind kind)
        {
            if (State != GameState.Playing)
                return;
            string line = kind switch
            {
                WeatherKind.Rain => "WEATHER: RAIN - WET ROADS, LESS GRIP",
                WeatherKind.Storm => "WEATHER: THUNDERSTORM - ROADS SLIPPERY",
                WeatherKind.Fog => "WEATHER: FOG ROLLING IN",
                WeatherKind.Snow => "WEATHER: SNOW - ROADS ICY",
                WeatherKind.Sandstorm => "WEATHER: SANDSTORM - LOW VISIBILITY",
                _ => "WEATHER: SKIES CLEARING",
            };
            _hud.Radio(line);
        }

        // --- Minimap ---

        readonly List<(Vector3, MapIcon)> _mapIcons = new();

        /// <summary>Everything the map shows: police, where they last saw you, vehicles to take, repair stations, ramps.</summary>
        void UpdateMap()
        {
            if (PlayerBody == null)
                return;
            _mapIcons.Clear();
            foreach (var cop in PoliceCar.All)
                if (!cop.IsWrecked)
                    _mapIcons.Add((cop.transform.position, cop.Flies ? MapIcon.Air : MapIcon.Police));
            if (!PoliceCar.PlayerSeen && !FreeRoam)
                _mapIcons.Add((PoliceCar.LastKnown, MapIcon.LastSeen));
            foreach (Transform t in _vehicles)
                if (t.TryGetComponent(out PlayerCar car) && car != Driving && !car.IsDestroyed && !car.Sinking)
                    _mapIcons.Add((t.position, MapIcon.Vehicle));
            foreach (var s in _props.StationPositions)
                _mapIcons.Add((s, MapIcon.Repair));
            foreach (var r in _props.RampPositions)
                _mapIcons.Add((r, MapIcon.Ramp));
            foreach (var r in _props.StuntPositions)
                _mapIcons.Add((r, MapIcon.Checkpoint));
            if (_mega != null)
                foreach (var r in _mega.Positions)
                    _mapIcons.Add((r, MapIcon.Ramp));
            foreach (var p in _powerUps.Positions)
                _mapIcons.Add((p, MapIcon.PowerUp));
            if (_mascots != null)
                foreach (var p in _mascots.Positions)
                    _mapIcons.Add((p, MapIcon.Mascot));
            if (_meteors != null)
                foreach (var p in _meteors.RingPositions)
                    _mapIcons.Add((p, MapIcon.Meteor));
            if (_parade != null && _parade.MapPos is { } paradePos)
                _mapIcons.Add((paradePos, MapIcon.Mascot));
            if (_junkyards != null)
                foreach (var p in _junkyards.Positions)
                    _mapIcons.Add((p, MapIcon.Ramp));
            if (_ferry != null)
                _mapIcons.Add((_ferry.Position, MapIcon.Vehicle));
            if (_derby != null && _derby.Exists)
                _mapIcons.Add((_derby.Centre, MapIcon.Checkpoint));
            if (_cannon != null && _cannon.Exists)
                _mapIcons.Add((_cannon.Position, MapIcon.Ramp));
            if (_subway != null)
                foreach (var mouth in _subway.Positions)
                    _mapIcons.Add((mouth, MapIcon.Wash));
            if (_ufo != null && _ufo.Present)
                _mapIcons.Add((_ufo.Spot, MapIcon.Hideout2));
            if (_waterRamps != null)
                foreach (var ramp in _waterRamps.Positions)
                    _mapIcons.Add((ramp, MapIcon.Ramp));
            if (_football != null && _football.Exists)
                _mapIcons.Add((_football.Spot, MapIcon.Mascot));
            if (_halfPipe != null && _halfPipe.Exists)
                _mapIcons.Add((_halfPipe.Centre, MapIcon.Ramp));
            if (_pinata != null && _pinata.Exists && _pinata.Hanging)
                _mapIcons.Add((_pinata.Position, MapIcon.Mascot));
            if (_dominoes != null && _dominoes.Exists && _dominoes.Down == 0)
                _mapIcons.Add((_dominoes.Centre, MapIcon.Mascot));
            if (_castle != null && _castle.Exists)
                _mapIcons.Add((_castle.Position, MapIcon.Mascot));
            if (_pinball != null && _pinball.Exists)
                _mapIcons.Add((_pinball.Centre, MapIcon.Mascot));
            if (_dice != null && _dice.Exists)
                _mapIcons.Add((_dice.Home, MapIcon.Mascot));
            if (_striker != null && _striker.Exists)
                _mapIcons.Add((_striker.Position, MapIcon.Mascot));
            if (_floor != null && _floor.Exists)
                _mapIcons.Add((_floor.Position, MapIcon.Mascot));
            if (_runner != null && _runner.Exists)
                _mapIcons.Add((_runner.Position, MapIcon.Mascot));      // (the dot runs with the bird)
            if (_fruit != null && _fruit.Exists)
                _mapIcons.Add((_fruit.Position, MapIcon.Mascot));
            if (_bullseye != null && _bullseye.Exists)
                _mapIcons.Add((_bullseye.Target, MapIcon.Mascot));
            if (_cradle != null && _cradle.Exists)
                _mapIcons.Add((_cradle.Position, MapIcon.Mascot));
            if (_barrels != null && _barrels.Exists)
                _mapIcons.Add((_barrels.Gate, MapIcon.Mascot));
            if (_ducks != null && _ducks.Exists)
                _mapIcons.Add((_ducks.Position, MapIcon.Mascot));
            if (_wave != null && _wave.Exists)
                _mapIcons.Add((_wave.Rolling ? _wave.Crest : _wave.From, MapIcon.Mascot));      // (the dot rolls in with the wave)
            if (_belt != null && _belt.Exists)
                _mapIcons.Add((_belt.Position, MapIcon.Mascot));
            if (_pinwheels != null && _pinwheels.Exists)
                _mapIcons.Add((_pinwheels.Position + _pinwheels.Side * Pinwheels.Out, MapIcon.Mascot));
            if (_tower != null && _tower.Exists)
                _mapIcons.Add((_tower.Position, MapIcon.Mascot));
            if (_tug != null && _tug.Exists)
                _mapIcons.Add((_tug.Ring, MapIcon.Mascot));
            if (_stones != null && _stones.Exists)
                _mapIcons.Add((_stones.Middle, MapIcon.Mascot));
            if (_alley != null && _alley.Exists)
                _mapIcons.Add((_alley.Centre, MapIcon.Mascot));
            if (_pots != null && _pots.Exists)
                _mapIcons.Add((_pots.Centre, MapIcon.Mascot));
            if (_worm != null && _worm.Exists)
                _mapIcons.Add((_worm.Centre, MapIcon.Mascot));
            if (_jack != null && _jack.Exists)
                _mapIcons.Add((_jack.Position, MapIcon.Mascot));
            if (_hopscotch != null && _hopscotch.Exists)
                _mapIcons.Add((_hopscotch.Position, MapIcon.Mascot));
            if (_moles != null && _moles.Exists)
                _mapIcons.Add((_moles.Position, MapIcon.Mascot));
            if (_bull != null && _bull.Exists)
                _mapIcons.Add((_bull.Centre, MapIcon.Mascot));
            if (_dino != null && _dino.Exists)
                _mapIcons.Add((_dino.Jaws, MapIcon.Mascot));
            if (_bubbles != null && _bubbles.Exists)
                _mapIcons.Add((_bubbles.Position, MapIcon.Mascot));
            if (_chess != null && _chess.Exists)
                _mapIcons.Add((_chess.Position, MapIcon.Mascot));
            if (_submarine != null && _submarine.Exists && _submarine.Now != Submarine.Phase.Away)
                _mapIcons.Add((_submarine.Position, MapIcon.Mascot));     // (the dot goes along with the periscope)
            if (_crossing != null)
                foreach (var at in _crossing.Positions)
                    _mapIcons.Add((at, MapIcon.Mascot));
            if (_seeSaw != null && _seeSaw.Exists)
                _mapIcons.Add((_seeSaw.Low, MapIcon.Mascot));
            if (_carousel != null && _carousel.Exists)
                _mapIcons.Add((_carousel.Position, MapIcon.Mascot));
            if (_maize != null && _maize.Exists && !_maize.Found)
                _mapIcons.Add((_maize.Centre, MapIcon.Mascot));
            if (_dolphins != null && _dolphins.Exists)
                _mapIcons.Add((_dolphins.Position, MapIcon.Mascot));      // (the dot swims round with them)
            if (_trampoline != null && _trampoline.Exists)
                _mapIcons.Add((_trampoline.Position, MapIcon.Mascot));
            if (_golf != null && _golf.Exists)
                _mapIcons.Add((_golf.Tee, MapIcon.Mascot));
            if (_kite != null && _kite.Held)
                _mapIcons.Add((_kite.Position, MapIcon.Mascot));
            if (_whale != null && _whale.Exists)
                _mapIcons.Add((_whale.Now == Whale.Phase.Deep ? _whale.Home : _whale.Spot, MapIcon.Mascot));
            if (_seller != null && (_seller.Stocked || _seller.Flying))
                _mapIcons.Add((_seller.Under, MapIcon.Mascot));      // (the dot goes with the bunch when it is loose)
            if (_band != null && _band.Exists)
                _mapIcons.Add((_band.Position, MapIcon.Mascot));
            if (_duck != null && _duck.Exists)
                _mapIcons.Add((_duck.Position, MapIcon.Mascot));
            // (The bottle is a find; once it is found, the X is a place to go.)
            if (_treasure != null && _treasure.Exists && !_treasure.Dug)
                _mapIcons.Add(_treasure.HaveMap ? (_treasure.Spot, MapIcon.Checkpoint) : (_treasure.BottleAt, MapIcon.Mascot));
            if (_barnstormer != null)
                foreach (var barn in _barnstormer.Positions)
                    _mapIcons.Add((barn, MapIcon.Mascot));
            if (_burger != null && _burger.Exists && !_burger.Served)
                _mapIcons.Add((_burger.Bay, MapIcon.Repair));
            if (_donuts != null)
                foreach (var ring in _donuts.Positions)
                    _mapIcons.Add((ring, MapIcon.Mascot));
            if (_speedZones != null)
                foreach (var p in _speedZones.Positions)
                    _mapIcons.Add((p, MapIcon.Checkpoint));
            if (TrafficCar.IceCreamVan != null)
                _mapIcons.Add((TrafficCar.IceCreamVan.transform.position, MapIcon.Mascot));
            if (TrafficCar.CashVan != null)
                _mapIcons.Add((TrafficCar.CashVan.transform.position, MapIcon.Heist));
            if (TrafficCar.GoldenOne != null)
                _mapIcons.Add((TrafficCar.GoldenOne.transform.position, MapIcon.Heist));
            if (_rainbow != null && _rainbow.MapPos is { } bow)
                _mapIcons.Add((bow, MapIcon.Checkpoint));
            if (_drawbridge != null && _drawbridge.Exists)
                _mapIcons.Add((_drawbridge.Gap, MapIcon.Ramp));
            if (_cashDrop != null && _cashDrop.MapPos is { } dropPos)
                _mapIcons.Add((dropPos, MapIcon.Heist));
            if (_extract != null && _extract.Active)
                _mapIcons.Add((_extract.Pad, MapIcon.Hideout2));
            if (_race != null && _race.MapPos is { } raceMap)
                _mapIcons.Add((raceMap, MapIcon.Checkpoint));
            if (_taxi != null && _taxi.MapPos is { } taxiPos)
                _mapIcons.Add((taxiPos, MapIcon.Taxi));
            if (_phone != null && _phone.MarkerPos is { } phonePos)
                _mapIcons.Add((phonePos, MapIcon.Taxi));
            if (_hideouts != null && Rules.Police)
                foreach (var p in _hideouts.Positions)
                    _mapIcons.Add((p, MapIcon.Hideout2));
            if (Rules.Police && _driveIn != null && _driveIn.Position is { } cinema && !_driveIn.Used)
                _mapIcons.Add((cinema, MapIcon.Hideout2));
            if (_washes != null)
                foreach (var p in _washes.Positions)
                    _mapIcons.Add((p, MapIcon.Wash));
            if (_lightning != null)
                foreach (var p in _lightning.Warnings)
                    _mapIcons.Add((p, MapIcon.Meteor));
            if (_tornado != null && _tornado.Active)
                _mapIcons.Add((_tornado.Position, MapIcon.Tornado));
            if (_trial != null)
                foreach (var p in _trial.Upcoming())
                    _mapIcons.Add((p, MapIcon.Checkpoint));
            if (_heist != null)
                foreach (var (p, hideout) in _heist.Positions)
                    _mapIcons.Add((p, hideout ? MapIcon.Hideout : MapIcon.Heist));
            var facing = Driving != null ? Driving.transform : PlayerBody.transform;
            _hud.Minimap.Refresh(PlayerPos, facing.eulerAngles.y, _mapIcons);
        }

        // --- Developer tools (DebugMenu) ---

        public bool DebugGodMode
        {
            get => PlayerCar.GodMode;
            set => PlayerCar.GodMode = value;
        }

        public void DebugAddStars(int stars) => _wantedTime = Mathf.Max(0f, _wantedTime + stars * SecondsPerStar);

        public void DebugAddCash(int cash)
        {
            Progress.Data.cash += cash;
            Progress.Data.Save();
        }

        public void DebugSpawn(PursuitUnit unit)
        {
            if (State != GameState.Playing || PlayerBody == null)
                return;
            var pos = unit == PursuitUnit.Helicopter ? PlayerPos + Vector3.forward * 40f : FreeRoadSpot(PlayerPos, 30f, 50f);
            if (pos != null)
                SpawnPursuer(unit, pos.Value, Quaternion.LookRotation(Flat(PlayerPos - pos.Value)));
        }

        /// <summary>Puts the player in any vehicle (garage or map-only), right where they are.</summary>
        public void DebugSwapVehicle(VehicleDef def)
        {
            if (State != GameState.Playing || PlayerBody == null)
                return;
            StopTransitions();
            var pos = PlayerPos;
            var rot = PlayerBody.rotation;
            if (Driving != null)
            {
                Driving.Ability?.ForceEnd();
                Destroy(Driving.gameObject);
            }
            if (Walker != null)
            {
                Destroy(Walker.gameObject);
                Walker = null;
            }
            Driving = SpawnVehicle(def, pos, rot);
            Driving.ControlsEnabled = true;
            Mode = PlayerMode.Driving;
            _hud.Radio($"DEBUG: {def.Name.ToUpperInvariant()}");
        }

        public void DebugHeal()
        {
            if (Driving == null)
                return;
            Driving.Heal(Driving.MaxHearts);
            Driving.AddNitro(1f);
        }

        public void DebugRechargeAbility() => Driving?.Ability?.DebugRecharge();

        /// <summary>The F2 readout.</summary>
        public string Telemetry(float fps, float memoryMb)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"FPS {fps:0}  ({1000f / Mathf.Max(fps, 1f):0.0} ms)   MEM {memoryMb:0} MB");
            sb.AppendLine($"STATE {State}  MODE {Rules.Name}{(_daily != null ? " (DAILY " + _daily.Date + ")" : "")}   TIME x{Time.timeScale:0.00}   GOD {(DebugGodMode ? "ON" : "off")}");
            if (Driving != null)
            {
                var d = Driving;
                float slip = d.Speed > 1f ? Vector3.Angle(d.transform.forward, Flat(d.Velocity)) : 0f;
                sb.AppendLine($"CAR {d.Vehicle.Name}  {d.Speed * KmhPerUnit:0} km/h  GEAR {d.Gear}  SLIP {slip:0}°");
                sb.AppendLine($"HEALTH {d.Health:0.00}/{d.MaxHearts} SMOKE {d.DamageStage}  NITRO {d.NitroTank * 100f:0}%  GRIP x{Weather.Grip * d.GripMultiplier:0.00}");
                sb.AppendLine($"AIR {(d.Flying ? "flying" : d.Hopping ? "jumping" : "ground")}  ALT {d.Altitude:0.0}  LAYER {LayerMask.LayerToName(d.gameObject.layer)}");
                if (d.Ability != null)
                    sb.AppendLine($"POWER {d.Ability.Name}  {(d.Ability.Active ? "ACTIVE" : d.Ability.Ready ? "ready" : $"{d.Ability.CooldownLeft:0.0}s")}");
            }
            else if (Walker != null)
                sb.AppendLine($"ON FOOT  {Walker.Speed:0.0} m/s  {(Walker.Swimming ? "swimming" : "")}");
            sb.AppendLine($"WANTED {_wanted}  ({_wantedTime:0}s)  SEEN {PoliceCar.PlayerSeen}  HIDDEN {_sinceSeen:0.0}/{EvadeTime:0}s");
            sb.AppendLine($"POLICE {PoliceCar.All.Count}  TRAFFIC {(_traffic != null ? _traffic.childCount : 0)}  BUST {_bustMeter:0.00}");
            sb.AppendLine($"WEATHER {Weather.Current}  WET {Weather.Wetness:0.00}  SNOW {Weather.SnowCover:0.00}  HOUR {DayNight.Hour:0.0}");
            if (_run != null)
                sb.AppendLine($"RUN  drift {_run.DriftPoints}  jumps {_run.Jumps}  smashed {_run.Smashed}  evades {_run.Evades}");
            return sb.ToString();
        }

        // --- Being seen, searched for and losing the police ---

        /// <summary>
        /// The police only know where you are while one of them can see you. Out of
        /// sight they search where you were last seen; stay hidden for EvadeTime and
        /// you lose them: a star comes off and the units still searching give up.
        /// Stars only build up while you're being chased in plain sight.
        /// </summary>
        void UpdateDetection(float dt)
        {
            var active = ActivePolice();
            // Dispatch knows where a fresh chase starts (no units yet, or the opening seconds).
            bool seen = (active.Count == 0 || RunTime < OpeningChase) && !PoliceCar.Blind;
            foreach (var cop in active)
                if (!seen && cop.CanSeePlayer(PlayerPos))
                    seen = true;
            if (UpdateDrones(dt))
                seen = true;
            // Police searchlights after dark: caught in a beam and they know where you are, and the heat climbs.
            // (not while cloaked/decoyed, hiding in a hideout, or underground)
            bool lit = _searchlights != null && !PoliceCar.Blind && Time.time >= _hideUntil && (Driving == null || !Driving.Hidden)
                && _searchlights.Contains(PlayerPos);
            if (lit)
            {
                seen = true;
                _wantedTime += dt * 1.5f;
                if (!_inSearchlight)
                {
                    _hud.Toast("SEARCHLIGHT! GET OUT OF THE BEAM");
                    _hud.Radio("TOWER: SUSPECT IS IN THE LIGHT, ALL UNITS CONVERGE");
                }
            }
            _inSearchlight = lit;
            // The lighthouse: a boat in its beam after dark is seen by everybody (not one that is cloaked, hidden or in the air).
            bool beam = _lighthouse != null && !PoliceCar.Blind && Time.time >= _hideUntil && Driving != null && !Driving.Hidden && !Driving.Flying
                        && _lighthouse.Catches(PlayerPos, World);
            if (beam)
            {
                seen = true;
                if (!_inLighthouse && Time.time >= _lighthouseToast)
                {
                    _lighthouseToast = Time.time + 25f;
                    _hud.Toast("THE LIGHTHOUSE HAS YOU!  KEEP OUT OF THE BEAM");
                    if (active.Count > 0)
                        _hud.Radio("LIGHTHOUSE KEEPER: BOAT IN THE BAY - I HAVE IT IN THE LIGHT");
                }
            }
            _inLighthouse = beam;
            UpdateTipOffs(dt);
            if (seen)
            {
                PoliceCar.LastKnown = PlayerPos;
                _sinceSeen = 0f;
            }
            else
                _sinceSeen += dt;

            bool wasSeen = PoliceCar.PlayerSeen || PoliceCar.Lost;      // a decoy still gets its "lost visual" call
            if (PoliceCar.Lost)
            {
                PoliceCar.Lost = false;
                _sinceSeen = Mathf.Max(_sinceSeen, SeenGrace);      // a decoy/hideout: no grace period of them still homing in
            }
            PoliceCar.PlayerSeen = _sinceSeen < SeenGrace;
            if (wasSeen && !PoliceCar.PlayerSeen)
                _hud.Radio("DISPATCH: LOST VISUAL - SEARCH THE AREA");
            else if (!wasSeen && PoliceCar.PlayerSeen)
            {
                _hud.Radio("UNIT 12: SUSPECT SPOTTED, IN PURSUIT!");
                Sound.Play(Sfx.Beep, null, 0.6f, 1.3f);
            }
            if (PoliceCar.PlayerSeen)
                _wantedTime += dt * Rules.HeatRate;

            if (_sinceSeen < EvadeTime)
                return;
            // Lost them: the search is called off and a star comes off.
            _sinceSeen = 0f;
            _run.Evades++;
            _wantedTime = Mathf.Max(0f, _wantedTime - SecondsPerStar);
            foreach (var cop in active)
                if (Vector3.Distance(cop.transform.position, PlayerPos) > 30f)
                    Destroy(cop.gameObject);
            PoliceCar.PlayerSeen = true;
            _spawnTimer = 6f;                     // a breather before the next unit is sent
            _hud.Toast("LOST THEM!  -1 STAR");
            _hud.Radio("DISPATCH: SUSPECT LOST. ALL UNITS RESUME PATROL");
            Sound.Play(Sfx.Unlock);
        }

        /// <summary>Driving up a ramp launches you; a Gas &amp; Repair pad fixes and refuels you.</summary>
        float _hornCooldown, _achievementCheck, _slowMoUntil, _busJumpReady;
        float _iceTimer = 3f, _extractRetry, _pitReady;
        float _goldenNext;
        bool _tankerAnnounced, _transporterAnnounced, _cashVanAnnounced, _fireworksAnnounced;
        float _fireworksNext;
        public const int FireworksBonus = 150;
        float _cashVanNext;

        /// <summary>A fuel tanker has been hit: a short fuse, then the same fireball as a gas station.</summary>
        /// <summary>The Lowrider's hydraulics have just carried it clean over another car.</summary>
        void OnBouncedOverCar(bool cop)
        {
            if (State != GameState.Playing)
                return;
            int points = HydraulicsAbility.ClearBonus * (cop ? 2 : 1);
            _bonus += points;
            Combo(points);
            Sound.Play(Sfx.Quest, null, 0.6f, 1.3f);
            _hud.Toast(cop ? $"BOUNCED OVER A COP!  +{points}" : $"BOUNCED OVER!  +{points}");
        }

        // Spike strips already jumped (each pays once).
        readonly HashSet<int> _stripsCleared = new();
        // ...and the ones the car is in the air above right now.
        readonly HashSet<int> _stripsOver = new();

        /// <summary>The player has knocked the armoured cash van.</summary>
        void OnCashVanHit(TrafficCar van, int hits)
        {
            if (State != GameState.Playing)
                return;
            int left = TrafficCar.CashVanHits - hits;
            if (left > 0)
            {
                _hud.Toast(left == 1 ? "CASH VAN!  ONE MORE KNOCK" : $"CASH VAN!  {left} MORE KNOCKS");
                return;
            }
            _bonus += 200;
            Combo(200);
            Effects.Shake(0.4f);
            _hud.Radio("GUARD: WE ARE BEING ROBBED! THE BACK DOORS ARE OPEN!");
            if (Rules.Police)
            {
                _wantedTime += SecondsPerStar;
                _hud.Toast("THE DOORS ARE OPEN!  GRAB THE CASH  +1 STAR");
            }
            else
                _hud.Toast("THE DOORS ARE OPEN!  GRAB THE CASH");
        }

        /// <summary>A cash stack has fallen out of the van: it lies in the road like any other.</summary>
        void OnCashSpilled(Vector3 at)
        {
            if (State != GameState.Playing || _coins == null || World.IsWater(at))
                return;
            _coins.AddAt(at);
            Effects.Sparkle(at + Vector3.up, Palette.Hex("5FD35F"), 6, 1.5f);
        }

        /// <summary>The player has rammed the wedding car: its tin cans are all over the road behind it.</summary>
        void OnCansScattered(Vector3 from, Vector3 back)
        {
            if (State != GameState.Playing || _cans == null)
                return;
            _cans.Begin(from, back);
            _bonus += WeddingBonus;
            Combo(WeddingBonus);
            _hud.Toast("JUST MARRIED!  CANS ALL OVER THE ROAD  +" + WeddingBonus);
            _hud.Radio("NEWLYWEDS: THAT IS GOING IN THE WEDDING VIDEO!");
        }

        /// <summary>The player has rammed the cement mixer: its load pours out across the road behind it.</summary>
        void OnCementSpilled(Vector3 from, Vector3 back)
        {
            if (State != GameState.Playing || _cement == null)
                return;
            _cement.Begin(from, back);
            _bonus += MixerBonus;
            Combo(MixerBonus);
            _hud.Toast("CEMENT MIXER!  THE ROAD IS SETTING  +" + MixerBonus);
            _hud.Radio("MIXER DRIVER: THAT WAS A FULL LOAD!");
        }

        /// <summary>The player has set the fireworks truck off: points, and every police car nearby is dazzled.</summary>
        void OnFireworksWentUp(TrafficCar truck)
        {
            if (State != GameState.Playing || truck == null)
                return;
            int dazzled = 0;
            if (Rules.Police)
            {
                foreach (var cop in PoliceCar.All.ToArray())
                {
                    if (cop == null || cop.IsWrecked || cop.Flies || Vector3.Distance(cop.transform.position, truck.transform.position) > TrafficCar.DazzleRange)
                        continue;
                    // A swerve and a spin: they can't see a thing.
                    var side = Vector3.Cross(Vector3.up, (cop.transform.position - truck.transform.position).normalized);
                    cop.Knock(side * Random.Range(-6f, 6f), 0f);
                    Effects.Sparkle(cop.transform.position + Vector3.up * 2f, Palette.Hex("FFE04A"), 12, 1.5f);
                    dazzled++;
                }
                if (dazzled > 0)
                    PoliceCar.LoseTrack(null, 3.5f);
            }
            int points = FireworksBonus + dazzled * 25;
            _bonus += points;
            Combo(points);
            Effects.Shake(0.5f);
            _hud.Toast(dazzled > 0 ? $"FIREWORKS!  {dazzled} POLICE DAZZLED  +{points}" : $"FIREWORKS!  +{points}");
        }

        void OnTankerHit(TrafficCar tanker)
        {
            if (State != GameState.Playing || tanker == null || _props == null)
                return;
            _props.StartCoroutine(PumpBlast(tanker.transform.position, tanker));   // dies with the world, like the pumps
        }
        float _tailgate, _scoopReady;

        /// <summary>Follow close behind the ice-cream van for a moment and you get a free scoop of nitro.</summary>
        void UpdateIceCream(float dt)
        {
            var van = TrafficCar.IceCreamVan;
            if (van == null || Driving == null || Driving.Flying || van.Wrecked || Time.time < _scoopReady)
            {
                _tailgate = 0f;
                return;
            }
            var rel = Driving.transform.position - van.transform.position;
            rel.y = 0f;
            float behind = -Vector3.Dot(rel, van.transform.forward);
            float side = Mathf.Abs(Vector3.Dot(rel, van.transform.right));
            bool close = behind > 3f && behind < 11f && side < 2.5f && Driving.Speed > 4f
                         && Vector3.Dot(Driving.transform.forward, van.transform.forward) > 0.8f;
            _tailgate = close ? _tailgate + dt : Mathf.Max(0f, _tailgate - dt * 2f);
            if (_tailgate < 2.5f)
                return;
            _tailgate = 0f;
            _scoopReady = Time.time + 15f;
            Driving.AddNitro(0.3f);
            Effects.Sparkle(van.transform.position + Vector3.up * 3f, Palette.Hex("F28AB2"), 30, 2f, Vector3.up * 2f);
            Sound.Play(Sfx.Jingle, null, 0.8f, 1.7f);
            _hud.Toast("FREE SCOOP!  +NITRO");
        }
        float _tipTimer = 25f, _tipLand;
        bool _tipPending;
        Vector3 _tipHeading;

        /// <summary>
        /// While the police have lost you, now and then a witness phones in which way you're
        /// heading. Turn off within a few seconds and the tip is worthless; keep going and the
        /// units are sent to cut you off up ahead.
        /// </summary>
        /// <summary>How the news puts where you are ("DOWNTOWN", "IN THE DESERT", "OUT ON THE WATER").</summary>
        static string DistrictPhrase(District d) => d switch
        {
            District.Downtown => "DOWNTOWN",
            District.Suburb => "IN THE SUBURBS",
            District.Desert => "IN THE DESERT",
            District.Farm => "ON THE FARMS",
            District.Park => "IN THE PARK",
            District.Water => "OUT ON THE WATER",
            District.Industrial => "IN THE INDUSTRIAL ZONE",
            _ => "",
        };

        /// <summary>"A TAXI", "AN INTERCEPTOR", "AN SUV" (said es-you-vee), "A UFO" (said you-eff-oh).</summary>
        public static string WithArticle(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "A CAR";
            bool an = name.StartsWith("SUV") || "AEIO".IndexOf(name[0]) >= 0;
            return (an ? "AN " : "A ") + name;
        }

        PlayerCar _suspectFor;
        string _suspectPhrase = "ON FOOT";

        /// <summary>What the news says you're in: "DRIVING A TAXI", "IN A SPEEDBOAT", "FLYING A JET", "ON FOOT".</summary>
        string SuspectPhrase()
        {
            if (Driving == null)
                return "ON FOOT";
            if (Driving != _suspectFor)
            {
                _suspectFor = Driving;
                string verb = Driving.IsBoatHull ? "IN " : Driving.Vehicle != null && Driving.Vehicle.CanFly ? "FLYING " : "DRIVING ";
                _suspectPhrase = verb + WithArticle(VehicleName(Driving).ToUpperInvariant());
            }
            return _suspectPhrase;
        }

        void UpdateTipOffs(float dt)
        {
            if (!Rules.Police || PoliceCar.PlayerSeen || Driving == null || Driving.Flying || Driving.Hidden || _wanted < 2)
            {
                _tipPending = false;
                _tipTimer = Mathf.Max(_tipTimer, 10f);       // not straight after they lose you
                return;
            }
            if (_tipPending)
            {
                if (Driving.Speed > 5f && Vector3.Angle(Flat(Driving.Velocity), _tipHeading) > 60f)
                {
                    _tipPending = false;
                    _bonus += 50;
                    Combo(50);
                    _hud.Toast("TIP-OFF SHAKEN!  +50");
                    _hud.Radio("DISPATCH: NEGATIVE ON THAT TIP - NO SIGN OF THEM");
                    return;
                }
                if ((_tipLand -= dt) <= 0f)
                {
                    _tipPending = false;
                    PoliceCar.LastKnown = PlayerPos + _tipHeading * 30f;      // they head to cut you off
                    _hud.Radio("DISPATCH: TIP CONFIRMED - UNITS CUTTING THEM OFF AHEAD");
                }
                return;
            }
            if ((_tipTimer -= dt) > 0f)
                return;
            _tipTimer = Random.Range(18f, 30f);
            if (Driving.Speed < 8f)
                return;
            _tipHeading = Flat(Driving.Velocity).normalized;
            string way = Mathf.Abs(_tipHeading.x) > Mathf.Abs(_tipHeading.z)
                ? (_tipHeading.x > 0f ? "EAST" : "WEST")
                : (_tipHeading.z > 0f ? "NORTH" : "SOUTH");
            _tipPending = true;
            _tipLand = 5f;
            _hud.Radio($"DISPATCH: A WITNESS SAYS THE SUSPECT IS HEADING {way} - UNITS MOVE TO INTERCEPT");
            _hud.Toast("TIP-OFF! TURN OFF THIS ROAD");
            Sound.Play(Sfx.RadioChirp, null, 0.7f, 1f);
        }
        bool _goldenHooked;

        /// <summary>Rammed the gold car: a pile of cash - and in a chase, the police take a keen interest.</summary>
        void OnGoldenRammed(TrafficCar car)
        {
            if (State != GameState.Playing)
                return;
            int amount = Mathf.RoundToInt(500 * Rules.CashMultiplier * (_daily?.CashMult ?? 1f));
            _runCash += amount;
            Combo(300);
            Sound.Play(Sfx.Jingle, null, 1f, 1f);
            Sound.Play(Sfx.Cash, null, 1f, 0.8f);
            if (Rules.Police)
            {
                _wantedTime += SecondsPerStar;
                _hud.Toast("GOLD RUSH!  +$" + amount + "  +1 STAR");
            }
            else
                _hud.Toast("GOLD RUSH!  +$" + amount);
        }
        readonly List<(Transform can, float until)> _canisters = new();

        /// <summary>A wrecked SWAT van spills a glowing nitro canister (it rolls clear of the wreck).</summary>
        void DropCanister(Vector3 at)
        {
            var spot = at + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * 4f;
            if (World.IsWater(spot) || World.IsBlocked(spot, 0.8f))
                spot = at;
            var root = new GameObject("NitroCanister").transform;
            root.SetParent(_effects, false);
            root.position = new Vector3(spot.x, 0.7f, spot.z);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(root, false);
            body.transform.localScale = new Vector3(0.9f, 0.7f, 0.9f);
            body.GetComponent<MeshRenderer>().sharedMaterial = Materials.Emissive(Palette.Nitro, 2f);
            var cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(cap.GetComponent<Collider>());
            cap.transform.SetParent(root, false);
            cap.transform.localPosition = Vector3.up * 0.75f;
            cap.transform.localScale = new Vector3(0.45f, 0.1f, 0.45f);
            cap.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Steel);
            _canisters.Add((root, Time.time + 20f));
        }

        void UpdateCanisters()
        {
            for (int i = _canisters.Count - 1; i >= 0; i--)
            {
                var (can, until) = _canisters[i];
                if (can == null || Time.time > until)
                {
                    if (can != null) Destroy(can.gameObject);
                    _canisters.RemoveAt(i);
                    continue;
                }
                can.Rotate(0f, 120f * Time.deltaTime, 0f);
                var d = can.position - PlayerPos;
                d.y = 0f;
                if (Driving == null || Driving.Flying || d.magnitude > 2.6f)
                    continue;
                Driving.AddNitro(0.35f);
                Effects.Sparkle(can.position, Palette.Nitro, 30, 2f);
                Sound.Play(Sfx.Zap, null, 0.7f, 1.6f);
                _hud.Toast("NITRO CANISTER!");
                Destroy(can.gameObject);
                _canisters.RemoveAt(i);
            }
        }

        /// <summary>
        /// From 5 stars, a cruiser that gets alongside your back corner at speed tries a PIT
        /// manoeuvre: a nudge on the rear quarter that spins you out. A shield shrugs it off.
        /// </summary>
        float _pitSpin, _pitSpinUntil;

        /// <summary>The PIT spin itself, once per physics step (so it's as strong at 30 fps as at 240): the car's
        /// steering would cancel a one-off kick, so it's turned for half a second.</summary>
        void FixedUpdate()
        {
            if (State == GameState.Playing && Time.time < _pitSpinUntil && Driving != null && !Driving.Flying)
                Driving.Rb.MoveRotation(Driving.Rb.rotation * Quaternion.Euler(0f, _pitSpin * 220f * Time.fixedDeltaTime, 0f));
        }

        void UpdatePit(float dt)
        {
            if (!Rules.Police || _wanted < 5 || Driving == null || Driving.Flying || Driving.Hopping || Driving.IsBoatHull
                || Driving.Speed < 15f || Time.time < _pitReady || Time.time < _shieldUntil)
                return;
            var car = Driving.transform;
            foreach (var cop in ActivePolice())
            {
                if (cop.Flies || cop.IsBoat || cop.Disabled || cop.Unit is not (PursuitUnit.Police or PursuitUnit.Swat) || cop.Speed < 15f)
                    continue;
                var local = car.InverseTransformPoint(cop.transform.position);
                if (local.z > 0.5f || local.z < -3.5f || Mathf.Abs(local.x) < 1.2f || Mathf.Abs(local.x) > 3.4f)
                    continue;                                   // not at your back corner
                if (Vector3.Dot(cop.transform.forward, car.forward) < 0.7f || Vector3.Dot(cop.Velocity, car.forward) < Driving.Speed - 2f)
                    continue;                                   // just passing (oncoming or crossing), not chasing you down
                _pitReady = Time.time + 8f;
                float side = Mathf.Sign(local.x);               // they're on your left or right
                _pitSpin = -side;
                _pitSpinUntil = Time.time + 0.5f;
                Driving.Rb.linearVelocity += car.right * -side * 4f;
                Effects.Sparkle(cop.transform.position + Vector3.up, Palette.FlameYellow, 12, 1.5f);
                Sound.Play(Sfx.ImpactHeavy, cop.transform.position, 0.7f, 1.2f);
                _hud.Toast("PIT MANOEUVRE!  STRAIGHTEN UP!");
                break;
            }
        }
        readonly List<(Transform board, Quaternion from, float t)> _fallingBoards = new();
        readonly HashSet<Transform> _downBoards = new();

        /// <summary>Drive through a roadside billboard and it topples over backwards: +100.</summary>
        void UpdateBillboards(float dt)
        {
            if (Driving != null && !Driving.Flying && !Driving.Hopping && !Driving.Hidden && Driving.Speed > 10f)
                foreach (var b in World.Billboards)
                {
                    if (b == null || _downBoards.Contains(b))
                        continue;
                    var d = b.position - PlayerPos;
                    d.y = 0f;
                    if (d.magnitude > 3.2f)
                        continue;
                    _downBoards.Add(b);
                    _fallingBoards.Add((b, b.rotation, 0f));
                    Effects.Debris(b.position + Vector3.up * 2f, Palette.Wood, 14, Driving.Velocity * 0.4f + Vector3.up * 4f);
                    Sound.Play(Sfx.ImpactHeavy, b.position, 0.8f, 0.8f);
                    if (State == GameState.Playing)
                    {
                        _bonus += 100;
                        _run.Smashed++;
                        Combo(100);
                        _hud.Toast("BILLBOARD DOWN!  +100");
                    }
                }
            for (int i = _fallingBoards.Count - 1; i >= 0; i--)
            {
                var (board, from, t) = _fallingBoards[i];
                if (board == null)
                {
                    _fallingBoards.RemoveAt(i);
                    continue;
                }
                t = Mathf.Min(1f, t + dt / 0.7f);
                board.rotation = from * Quaternion.Euler(-85f * t * t, 0f, 0f);     // falls away, accelerating
                if (t >= 1f)
                    _fallingBoards.RemoveAt(i);
                else
                    _fallingBoards[i] = (board, from, t);
            }
        }
        float _chatterTimer = 30f;
        bool _bestAnnounced;

        static readonly string[] Chatter =
        {
            "UNIT 7: SUSPECT JUST WAVED AT ME. I THINK.",
            "DISPATCH: WHO LEFT THE DONUTS IN THE SQUAD CAR AGAIN?",
            "UNIT 12: REQUESTING BACKUP... AND A BIGGER ENGINE.",
            "UNIT 3: LOST A HUBCAP. CONTINUING PURSUIT.",
            "DISPATCH: PLEASE STOP RAMMING THE TRAFFIC CONES.",
            "UNIT 9: THIS IS THE MOST FUN I'VE HAD ALL WEEK.",
            "DISPATCH: REMINDER - THE CAR WASH IS NOT A CRIME SCENE.",
            "UNIT 5: SUSPECT IS FASTER THAN THE FORM SAYS.",
            "UNIT 2: MY SIREN IS STUCK ON. ALSO MY RADIO.",
            "DISPATCH: ALL UNITS, TRY NOT TO HIT THE PIGEONS.",
        };

        /// <summary>Now and then during a chase the police radio has something silly to say. Also: a "NEW BEST!" moment mid-run.</summary>
        void UpdateChatter(float dt)
        {
            if (!_bestAnnounced && _daily == null && _testDrive == null && RunMode == GameMode.Classic
                && Progress.Data.bestScore > 0 && Score > Progress.Data.bestScore)
            {
                _bestAnnounced = true;
                _hud.Toast("NEW BEST SCORE!  KEEP GOING!");
                _hud.Flash(Palette.Accent, 0.3f);
                Sound.Play(Sfx.Unlock, null, 0.8f, 1.1f);
            }
            if (!Rules.Police || _wanted < 2 || (_chatterTimer -= dt) > 0f)
                return;
            _chatterTimer = Random.Range(35f, 60f);
            _hud.Radio(Chatter[Random.Range(0, Chatter.Length)]);
        }
        int _nextMilestone = 5;
        float _cashRainUntil, _cashRainAt = -1f;

        /// <summary>Now and then (untimed modes): 15 s of CASH RAIN - gold falls from the sky and the streets fill with cash stacks.</summary>
        void UpdateCashRain()
        {
            if (Rules.TimeLimit > 0f || _testDrive != null || _daily != null)
                return;                                   // dailies stay identical for everyone
            if (_cashRainAt < 0f)
                _cashRainAt = RunTime + Random.Range(80f, 140f);
            if (RunTime >= _cashRainAt)
            {
                _cashRainAt = RunTime + Random.Range(150f, 220f);
                _cashRainUntil = Time.time + 15f;
                _hud.Toast("CASH RAIN!  GRAB IT WHILE IT LASTS");
                _hud.Radio("DISPATCH: ...AN ARMOURED TRUCK JUST BURST OPEN DOWNTOWN?!");
                Sound.Play(Sfx.Cash, null, 1f, 0.8f);
            }
            if (_cashRainUntil > 0f && Time.time >= _cashRainUntil)
            {
                _cashRainUntil = 0f;
                _coins.Trim(PlayerPos, CoinCount + Rules.ExtraCoins);      // the rain's leftovers blow away
            }
            if (Time.time < _cashRainUntil && Random.value < Time.deltaTime * 25f)
                Effects.Sparkle(PlayerPos + new Vector3(Random.Range(-25f, 25f), 18f, Random.Range(-25f, 25f)), Palette.CashGreen, 3, 1f, Vector3.down * 12f);
        }

        /// <summary>In the snow, sheets of black ice form on the roads ahead: slippery for you and the police alike.</summary>
        void UpdateIce(float dt)
        {
            if (Weather.Current != WeatherKind.Snow || (_iceTimer -= dt) > 0f)
                return;
            _iceTimer = Random.Range(3.5f, 6f);
            var ahead = PlayerPos + Flat(PlayerBody.linearVelocity) * Random.Range(1.5f, 3f) + Random.insideUnitSphere * 12f;
            var road = World.RandomRoadPositionNear(ahead, 0f, 14f);
            if (road == null || World.IsWater(road.Value))
                return;
            for (int i = 0; i < 5; i++)
                Hazards.Add(road.Value + new Vector3(Random.Range(-3.5f, 3.5f), 0f, Random.Range(-3.5f, 3.5f)), HazardType.Ice, 25f);
        }

        /// <summary>A heavy concrete barrier block across the road (it can be shoved, at a price). Gone after 40 s.</summary>
        void Barrier(Vector3 at, Vector3 across)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Barrier";
            go.transform.SetParent(_effects, false);
            go.transform.SetPositionAndRotation(at + Vector3.up * 0.6f, Quaternion.LookRotation(across));
            go.transform.localScale = new Vector3(0.9f, 1.2f, 3.2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Hex("B8B4AA"));
            go.layer = Layers.Traffic;                  // solid to cars, but not a 'wall': jumps clear it, police see over it
            var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(stripe.GetComponent<Collider>());
            stripe.transform.SetParent(go.transform, false);
            stripe.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            stripe.transform.localScale = new Vector3(1.02f, 0.18f, 1.01f);
            stripe.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Hex("E2483C"));
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 5f;
            rb.linearDamping = 2f;
            rb.angularDamping = 2f;
            rb.useGravity = false;                      // no ground colliders: it slides on the road plane like the cars
            rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            Destroy(go, 40f);
        }
        static readonly Collider[] BusHits = new Collider[8];

        /// <summary>A traffic bus right in front of the car, going the same way (so its back is a ramp).</summary>
        TrafficCar BusAhead()
        {
            var fwd = Driving.transform.forward;
            var probe = Driving.transform.position + fwd * (Driving.Size.extents.z + 1.6f);
            int n = Physics.OverlapSphereNonAlloc(probe, 1.6f, BusHits, 1 << Layers.Traffic, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (BusHits[i].attachedRigidbody != null && BusHits[i].attachedRigidbody.TryGetComponent<TrafficCar>(out var t)
                    && t.Kind == CarKind.Bus && !t.Tanker && Vector3.Dot(t.transform.forward, fwd) > 0.7f)
                    return t;
            return null;
        }
        readonly List<int> _starHistory = new();
        float _starSample;

        // --- Snowball volley power-up: six snowballs lobbed at the nearest cops, each one spins them out ---

        int _snowballs;
        float _snowTimer;
        readonly List<(Transform ball, PoliceCar target, Vector3 from, float t)> _flyingSnow = new();

        void UpdateSnowballs(float dt)
        {
            if (_snowballs > 0 && Driving != null && (_snowTimer -= dt) <= 0f)
            {
                PoliceCar best = null;
                float bestD = 40f;
                foreach (var cop in ActivePolice())
                {
                    float d = Vector3.Distance(cop.transform.position, PlayerPos);
                    if (!cop.Flies && d < bestD)
                    {
                        best = cop;
                        bestD = d;
                    }
                }
                if (best != null)
                {
                    var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(ball.GetComponent<Collider>());
                    ball.transform.SetParent(_effects, false);
                    ball.transform.localScale = Vector3.one * 0.7f;
                    ball.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.White);
                    _flyingSnow.Add((ball.transform, best, PlayerPos + Vector3.up * 2f, 0f));
                    _snowballs--;
                    _snowTimer = 0.45f;
                    Sound.Play(Sfx.Whoosh, null, 0.6f, 1.8f);
                }
            }
            for (int i = _flyingSnow.Count - 1; i >= 0; i--)
            {
                var (ball, target, from, t) = _flyingSnow[i];
                t += dt / 0.4f;
                if (ball == null || target == null)
                {
                    if (ball != null) Destroy(ball.gameObject);
                    _flyingSnow.RemoveAt(i);
                    continue;
                }
                var to = target.transform.position + Vector3.up;
                ball.position = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * 4f;   // a lob
                if (t < 1f)
                {
                    _flyingSnow[i] = (ball, target, from, t);
                    continue;
                }
                // Splat: a white burst and the cop spins out, blinded for a moment.
                Effects.Sparkle(to, Palette.White, 24, 2f);
                Sound.Play(Sfx.Thud, to, 0.8f, 1.5f);
                var push = Vector3.Cross(Vector3.up, (to - from).normalized) * Random.Range(-7f, 7f);
                target.Knock(push, 1f);
                Destroy(ball.gameObject);
                _flyingSnow.RemoveAt(i);
            }
        }

        // --- Combo: wrecks, pile-ups, near misses and jumps within ComboTime of each other stack up ---

        const float ComboTime = 4f;
        float _lastCombo = -10f;
        int _comboCount;

        /// <summary>Counts a stunt towards the combo and pays the extra (points x (multiplier - 1)).</summary>
        void Combo(int points)
        {
            if (State != GameState.Playing)
                return;
            _comboCount = Time.time - _lastCombo < ComboTime ? _comboCount + 1 : 1;
            _lastCombo = Time.time;
            int mult = Mathf.Min(_comboCount, 5);
            if (mult >= 2)
                _bonus += points * (mult - 1);
            _run.BestCombo = Mathf.Max(_run.BestCombo, mult);
        }

        void UpdateCombo()
        {
            float left = ComboTime - (Time.time - _lastCombo);
            if (left <= 0f)
                _comboCount = 0;
            _hud.SetCombo(left > 0f ? Mathf.Min(_comboCount, 5) : 0, Mathf.Clamp01(left / ComboTime));
        }

        // --- First-run tips ---

        int _tipIndex;
        bool _tipsThisRun;
        static readonly float[] Tips = { 3f, 10f, 18f, 27f, 37f, 48f, 60f };
        const int TipRuns = 3;           // tips show on the player's first few runs

        static string KeyFor(string label)
        {
            foreach (var r in GameInput.Rebindables())
                if (r.Label == label)
                    return r.Key;
            return "?";
        }

        /// <summary>A short tip over the radio every few seconds on the first runs, using the player's own keys.</summary>
        void UpdateTips()
        {
            if (!_tipsThisRun || _tipIndex >= Tips.Length)
                return;
            if (RunTime < Tips[_tipIndex])
                return;
            string tip = _tipIndex switch
            {
                0 => GraphicsQuality.Settings.manualDrive
                    ? $"TIP: HOLD {KeyFor("Gas (manual driving)")} FOR GAS, {KeyFor("Steer left")}/{KeyFor("Steer right")} TO STEER"
                    : $"TIP: {KeyFor("Steer left")}/{KeyFor("Steer right")} TO STEER - THE CAR DRIVES ITSELF",
                1 => $"TIP: HOLD {KeyFor("Nitro")} FOR NITRO (THE BLUE BAR)",
                2 => $"TIP: HOLD {KeyFor("Drift")} TO DRIFT ROUND CORNERS",
                3 => $"TIP: {KeyFor("Get in / out")} GETS YOU OUT - YOU CAN TAKE ANY CAR, BOAT OR JET",
                4 => Rules.Police ? "TIP: STAY OUT OF SIGHT FOR 10 S TO LOSE THE POLICE" : null,
                5 => $"TIP: {KeyFor("Horn")} HONKS, {KeyFor("Map")} OPENS THE MAP, ESC PAUSES",
                _ => Driving != null && Driving.Ability != null ? $"TIP: YOUR CAR HAS A POWER - PRESS {KeyFor("Vehicle power")}" : null,
            };
            _tipIndex++;
            if (_tipIndex == 1)
                Progress.Data.tipRuns++;              // counted once a tip has really been shown
            if (tip != null)
                _hud.Radio(tip);
        }

        /// <summary>
        /// Hideout garages: slip in unseen and the door rolls down - two stars off and the
        /// police search somewhere else. Done directly (not through the normal evade).
        /// </summary>
        void UpdateHideouts(PlayerCar grounded)
        {
            if (_hideouts == null)
                return;
            // A cop close behind, or a bounty hunter anywhere near (they track you), sees you go in.
            bool Watched(Vector3 p, float r) => AnyCopWithin(p, r)
                || PoliceCar.All.Exists(c => c.Unit == PursuitUnit.BountyHunter && !c.IsWrecked && Vector3.Distance(c.transform.position, p) < 150f);
            if (_hideouts.Tick(grounded, Time.deltaTime, Rules.Police && State == GameState.Playing && _wanted >= 1, Watched, out bool tailed))
            {
                _wantedTime = Mathf.Max(0f, _wantedTime - 2f * SecondsPerStar);
                _sinceSeen = SeenGrace;
                PoliceCar.PlayerSeen = false;
                var decoy = World.RandomRoadPositionNear(PlayerPos, 60f, 120f) ?? PlayerPos;
                PoliceCar.LoseTrack(decoy, 6f);
                _hideUntil = Time.time + 2.4f;
                _run.Hideouts++;
                _run.Evades++;                         // counts as losing them
                _hud.Toast("HIDDEN!  THE HEAT IS OFF  -2 STARS");
                _hud.Radio("DISPATCH: WE'VE LOST THE SUSPECT... CHECK THE BACK STREETS");
                Sound.Play(Sfx.Unlock);
            }
            else if (tailed && Time.time - _tailWarned > 3f)
            {
                _tailWarned = Time.time;
                _hud.Toast("THEY SAW YOU GO IN!  LOSE THE TAIL FIRST");
            }
            if (Time.time < _hideUntil && Driving != null)
                Driving.Rb.linearVelocity = Vector3.zero;     // parked in the dark while they drive past
        }

        /// <summary>
        /// A rammed fuel pump: sparks and a hiss, then 1.2 s later a huge fireball. Police
        /// within 15 m are wrecked (the boss and tanks thrown), traffic burns, and the
        /// player gets hurt if still close.
        /// </summary>
        System.Collections.IEnumerator PumpBlast(Vector3 at, TrafficCar tanker = null)
        {
            bool wasTanker = tanker != null;             // (a fuel tanker in traffic goes up the same way)
            Effects.Sparkle(at + Vector3.up, Palette.Fire, 30, 2f);
            Sound.Play(Sfx.BlowOff, at, 1f, 0.6f);
            _hud.Toast(wasTanker ? "TANKER HIT! GET CLEAR!" : "PUMP HIT! GET CLEAR!");
            var world = World;
            for (float t = 0f; t < 1.2f; t += Time.deltaTime)
            {
                if (World != world || State == GameState.Title)
                    yield break;                         // the run was reset
                if (tanker != null)
                    at = tanker.transform.position;      // it may still be rolling
                Effects.Fire(at + Vector3.up * (wasTanker ? 2.4f : 0.8f), Vector3.up * 3f, 2, 0.8f);
                yield return null;
            }
            const float radius = 15f;
            Explosion.Spawn(at, _effects);
            Explosion.Spawn(at + Vector3.right * 3f, _effects);
            Effects.Shockwave(at, 30f, 32);
            Effects.Shake(1f);
            Hazards.Add(at, HazardType.Fire, 12f);
            Pedestrian.Scare(at, 30f);
            int wrecked = 0;
            foreach (var cop in PoliceCar.All.ToArray())
            {
                if (cop.IsWrecked || cop.Flies)
                    continue;
                var d = cop.transform.position - at;
                d.y = 0f;
                if (d.magnitude > radius)
                    continue;
                bool tough = cop.Unit is PursuitUnit.Tank or PursuitUnit.Juggernaut;
                cop.Knock(d.normalized * 18f, tough ? 6f : 999f);
                if (cop.IsWrecked)
                    wrecked++;
            }
            foreach (var hit in Physics.OverlapSphere(at, radius, 1 << Layers.Traffic, QueryTriggerInteraction.Ignore))
                if (hit.attachedRigidbody != null && hit.attachedRigidbody.TryGetComponent<TrafficCar>(out var traffic) && traffic.CanCatchFire)
                    traffic.BurnOut();
            if (Driving != null && !Driving.Flying && Vector3.Distance(Driving.transform.position, at) < 8f)
            {
                Driving.Hit(1f);
                var away = Flat(Driving.transform.position - at).normalized;
                Driving.Rb.linearVelocity += away * 14f;
            }
            else if (Walker != null && Vector3.Distance(Walker.transform.position, at) < 8f)
                Walker.TakeHit(at);
            if (wrecked > 0 && State == GameState.Playing && Rules.Police)
            {
                _bonus += 250 * wrecked;
                if (!wasTanker)
                    _run.PumpKills += wrecked;
                _hud.Toast($"KABOOM! x{wrecked}  +{250 * wrecked}");
                _hud.Radio(wasTanker ? "DISPATCH: FUEL TANKER EXPLOSION! UNITS DOWN!" : "DISPATCH: GAS STATION EXPLOSION! UNITS DOWN!");
            }
        }

        // --- Near misses ---

        const float NearMissSpeed = 22f, NearMissDistance = 3.3f, NearMissChainTime = 3f;
        readonly Dictionary<TrafficCar, (float minDist, float since)> _passing = new();
        readonly List<TrafficCar> _passed = new();
        static readonly Collider[] NearHits = new Collider[16];
        float _lastCrashTime = -10f, _lastNearMiss = -10f;
        int _nearMissChain;

        /// <summary>
        /// Scraping past traffic at speed without touching it: +50, more for each one
        /// chained within 3 s ("NEAR MISS x3!").
        /// </summary>
        void UpdateNearMisses()
        {
            if (Driving == null || Driving.Flying || Driving.Hopping || Driving.Ghost || Driving.gameObject.layer == Layers.Ghost || State != GameState.Playing)
            {
                _passing.Clear();
                return;
            }
            var pos = Driving.transform.position;
            bool fast = Driving.Speed > NearMissSpeed;
            int n = fast ? Physics.OverlapSphereNonAlloc(pos, 7f, NearHits, 1 << Layers.Traffic, QueryTriggerInteraction.Ignore) : 0;
            float now = Time.time;
            for (int i = 0; i < n; i++)
            {
                var rb = NearHits[i].attachedRigidbody;
                if (rb == null || !rb.TryGetComponent<TrafficCar>(out var t) || Mathf.Abs(t.transform.position.y - pos.y) > 1.5f)
                    continue;
                var d = t.transform.position - pos;
                d.y = 0f;
                float dist = d.magnitude;
                _passing[t] = _passing.TryGetValue(t, out var e) ? (Mathf.Min(e.minDist, dist), e.since) : (dist, now);
            }
            _passed.Clear();
            foreach (var kv in _passing)
            {
                var t = kv.Key;
                if (t == null)
                {
                    _passed.Add(t);
                    continue;
                }
                var d = t.transform.position - pos;
                d.y = 0f;
                if (d.magnitude < 7.5f && fast)
                    continue;                                   // still alongside
                _passed.Add(t);
                if (!fast || kv.Value.minDist > NearMissDistance || _lastCrashTime >= kv.Value.since - 0.3f || Driving.LastTouched == t)
                    continue;
                _nearMissChain = now - _lastNearMiss < NearMissChainTime ? _nearMissChain + 1 : 1;
                _lastNearMiss = now;
                int points = 50 * _nearMissChain;
                Combo(50);
                _bonus += points;
                _run.NearMisses++;
                _hud.Toast(_nearMissChain > 1 ? $"NEAR MISS x{_nearMissChain}!  +{points}" : $"NEAR MISS!  +{points}");
                Sound.Play(Sfx.Whoosh, null, 0.6f, 1.6f + 0.1f * Mathf.Min(_nearMissChain, 5));
            }
            foreach (var t in _passed)
                _passing.Remove(t);
        }

        /// <summary>H: the horn. Traffic close by pulls over and slows; people on the pavement jump out of the way.</summary>
        public const int WishCash = 150, WishPoints = 200;

        /// <summary>Honked at a shooting star: a heart back if one is missing, otherwise cash or a full nitro tank.</summary>
        void GrantWish()
        {
            if (State != GameState.Playing || Driving == null)
                return;
            Sound.Play(Sfx.Jingle, null, 0.9f, 1.4f);
            Effects.Sparkle(Driving.transform.position + Vector3.up, Palette.Hex("FFF3B0"), 30, 4f);
            if (Driving.Hearts < Driving.MaxHearts)
            {
                Driving.Heal(1f);
                _hud.Toast("WISH GRANTED!  +1 HEART");
            }
            else if (Random.value < 0.5f)
            {
                int cash = Mathf.RoundToInt(WishCash * Rules.CashMultiplier);
                _runCash += cash;
                _hud.Toast($"WISH GRANTED!  +${cash}");
            }
            else
            {
                Driving.AddNitro(1f);
                _bonus += WishPoints;
                Combo(WishPoints);
                _hud.Toast($"WISH GRANTED!  FULL NITRO  +{WishPoints}");
            }
        }

        void UpdateHorn()
        {
            _hornCooldown -= Time.deltaTime;
            if (Driving == null || !GameInput.Horn.WasPressedThisFrame())
                return;
            // A wish goes through whatever the horn is doing: in a jet (no horn), or with the last honk still sounding.
            if (_shootingStars != null && _shootingStars.Wish())
                GrantWish();
            if (Driving.Flying || _hornCooldown > 0f)
                return;
            if (_cattle != null && _cattle.Honk(Driving.transform.position))
                _hud.Toast("MOO!  THE HERD TROTS CLEAR");
            _birds?.Honk(Driving.transform.position, ActivePolice());
            _hornCooldown = 0.4f;
            var at = Driving.transform.position;
            // Every kind of vehicle has its own horn: big rigs an air horn, the donut truck a
            // jingle, the clown car a squeeze horn, the cruiser a whoop, boats a ship's horn.
            float pitch = Mathf.Lerp(1.35f, 0.7f, Mathf.InverseLerp(0.5f, 2.5f, Driving.Vehicle.Mass));
            var (horn, hornPitch) = Driving.Kind switch
            {
                CarKind.DonutTruck => (Sfx.Jingle, 1f),
                CarKind.ClownCar => (Sfx.ClownHorn, 1f),
                CarKind.Police or CarKind.Swat => (Sfx.Whoop, 1f),
                CarKind.Boat or CarKind.PoliceBoat => (Sfx.BoatHorn, 1f),
                CarKind.Bus or CarKind.MonsterTruck or CarKind.TowTruck or CarKind.Bulldozer or CarKind.Tank or CarKind.FireCar => (Sfx.AirHorn, 1f),
                _ => (Sfx.Honk, pitch),
            };
            Sound.Play(horn, null, 1f, hornPitch);
            _hornCooldown = horn switch { Sfx.Jingle => 1.5f, Sfx.BoatHorn => 1.45f, Sfx.AirHorn => 1.05f, _ => 0.4f };   // no overlapping copies
            TrafficCar.HornAt(at);
            Pedestrian.Scare(at, 14f);
        }

        void UpdateRampsAndRepairs()
        {
            UpdateHorn();
            UpdateNearMisses();
            var grounded = Driving != null && !Driving.Flying && !Driving.Hopping && !Driving.Hidden ? Driving : null;
            bool trapBest = false;
            int kmh = _traps != null ? _traps.Tick(grounded, PlayerSpeed * KmhPerUnit, Time.deltaTime, out trapBest) : 0;
            UpdateHideouts(grounded);
            if (Driving == null || Driving.Flying || Driving.Hopping || Driving.Hidden)
                return;                                   // (underground: no ramps, pads or pumps)
            float speed = Driving.Speed;
            if (kmh > 0 && State == GameState.Playing)
            {
                _bonus += kmh;
                bool career = kmh > Progress.Data.speedTrapBest && _testDrive == null;   // test drives don't set records
                if (career)
                    Progress.Data.speedTrapBest = kmh;
                _hud.Toast(career ? $"SPEED TRAP {kmh} KM/H - NEW RECORD!  +{kmh}" : trapBest ? $"SPEED TRAP {kmh} KM/H - BEST HERE  +{kmh}" : $"SPEED TRAP {kmh} KM/H  +{kmh}");
            }
            if (_washes != null && _washes.Tick(Driving, Time.deltaTime) && State == GameState.Playing)
            {
                // Through the car wash: fire out, a heart back, and the police lose you in the suds.
                Driving.Heal(1f);
                bool star = Rules.Police && _wanted > 1;
                if (star)
                    _wantedTime = Mathf.Max(0f, _wantedTime - SecondsPerStar);
                if (Rules.Police)
                    PoliceCar.LoseTrack(PlayerPos, 3f);
                _hud.Toast(star ? "SQUEAKY CLEAN!  -1 STAR" : "SQUEAKY CLEAN!");
            }
            if (State == GameState.Playing && _props.HitPump(Driving.transform.position, speed) is { } pump)
                _props.StartCoroutine(PumpBlast(pump));       // dies with the world, not with enter/exit transitions
            if (_pads != null
 && _pads.Tick(Driving, Time.deltaTime) && State == GameState.Playing)
            {
                _bonus += 10;
                _run.Boosts++;
            }
            if (_mega != null && speed >= MegaRamps.MinSpeed && !Driving.Vehicle.Amphibious && _mega.OnRamp(Driving.transform.position, Driving.transform.forward, out var megaDir, out float gap))
            {
                // Across the river: enough air time to clear the water and land on the far road.
                Driving.Launch(megaDir * Mathf.Max(MegaRamps.LaunchSpeed, speed), MegaRamps.Height, (gap + 26f) / Mathf.Max(MegaRamps.LaunchSpeed, speed));
                Sound.Play(Sfx.Ramp, null, 1f, 0.7f);
                Effects.Shake(0.4f);
                _run.Jumps++;
                if (State == GameState.Playing)
                {
                    _run.RiverJumps++;
                    _bonus += 500;
                    _hud.Toast("RIVER JUMP!  +500");
                }
                return;
            }
            if (speed > 14f && State == GameState.Playing && !(Driving.Ability != null && Driving.Ability.Active) && _props.TryStunt(Driving.transform.position, Driving.transform.forward))
            {
                // A stunt jump: way up, the world slows right down, and a big one-off bonus.
                Driving.Hop(3.5f + speed * 0.09f, 1.1f + speed * 0.02f);
                _slowMoUntil = Time.unscaledTime + 1.3f;
                GraphicsQuality.SetTimeWarp(0.6f);
                Sound.Play(Sfx.Ramp, null, 1f, 0.8f);
                Sound.Play(Sfx.Unlock, null, 0.7f, 1.2f);
                _run.Jumps++;
                _bonus += 750;
                if (_testDrive == null)
                    Progress.Data.stuntJumps++;
                _hud.Toast($"STUNT JUMP!  +750   ({Progress.Data.stuntJumps} CLEARED)");
            }
            else if (speed > 20f && State == GameState.Playing && Time.time > _busJumpReady && !Driving.IsBoatHull && !World.IsWater(PlayerPos)
                     && !World.UnderBridge(PlayerPos) && BusAhead() is { } bus)
            {
                // Up the back of a bus and over the top like it's a ramp - and a car transporter IS a ramp:
                // up its sloping deck and off over the cab, higher and further.
                _busJumpReady = Time.time + 2f;
                bool rig = bus.Transporter;
                if (rig)
                    Driving.Hop(6.2f + speed * 0.06f, 1.3f + speed * 0.014f);
                else
                    Driving.Hop(4.5f + speed * 0.05f, 1f + speed * 0.012f);
                Sound.Play(Sfx.Ramp, null, 1f, rig ? 0.75f : 0.9f);
                Effects.Shake(rig ? 0.45f : 0.3f);
                _run.Jumps++;
                int jumpPoints = rig ? 300 : 150;
                _bonus += jumpPoints;
                Combo(jumpPoints);
                _hud.Toast(rig ? "TRANSPORTER JUMP!  +300" : "BUS JUMP!  +150");
            }
            else if (speed > 9f && _props.OnRamp(Driving.transform.position, Driving.transform.forward))
            {
                Driving.Hop(1.8f + speed * 0.07f, 0.7f + speed * 0.018f);
                _bullseye?.Launched(Driving);
                Sound.Play(Sfx.Ramp, null, 1f);
                _run.Jumps++;
                _bonus += 25;
                Combo(25);
                _hud.Toast("BIG AIR!  +25");
            }
            if ((Driving.Health < Driving.MaxHearts || Driving.NitroTank < 0.99f || VehicleFire.IsBurning(Driving)) && _props.TryRepair(Driving.transform.position))
            {
                Driving.Heal(Driving.MaxHearts);
                Driving.AddNitro(1f);
                Sound.Play(Sfx.Repair);
                Effects.Sparkle(Driving.transform.position + Vector3.up, Palette.RepairGreen, 30, 3f);
                _hud.Toast("REPAIRED & REFUELLED!");
            }
        }

        /// <summary>Vehicle markers, quest progress and "quest complete" pop-ups (4 times a second).</summary>
        void UpdateHudExtras(float dt)
        {
            foreach (var q in Progress.Data.quests)
                if (Rules.Quests && !_announcedQuests.Contains(q) && Progress.QuestProgress(q, _run) >= 1f)
                {
                    _announcedQuests.Add(q);
                    _hud.Toast($"QUEST COMPLETE!  +${q.reward}");
                    Sound.Play(Sfx.Quest);
                }
            if ((_hudTimer -= dt) > 0f)
                return;
            _hudTimer = 0.25f;

            var quests = new List<(string, float)>();
            foreach (var q in Progress.Data.quests)
                quests.Add((Progress.QuestText(q).ToUpperInvariant(), Progress.QuestProgress(q, _run)));
            _hud.UpdateQuests(quests);

            // The nearest empty boats, jets, UFOs and helicopters get an arrow.
            var targets = new List<(Vector3 pos, string label, float dist)>();
            foreach (Transform t in _vehicles)
            {
                if (!t.TryGetComponent(out PlayerCar car) || car == Driving || car.IsDestroyed || car.Sinking)
                    continue;
                if (!car.Vehicle.MapOnly || car.Vehicle.Id == "parked")
                    continue;
                float d = Vector3.Distance(t.position, PlayerPos);
                if (d < 400f)
                    targets.Add((t.position + Vector3.up * 3f, car.Vehicle.Name.ToUpperInvariant(), d));
            }
            targets.Sort((a, b) => a.dist.CompareTo(b.dist));
            var shown = new List<(Vector3, string)>();
            if (_extract != null && _extract.Active)
                shown.Add((_extract.Pad + Vector3.up * 4f, "GETAWAY"));
            if (_race != null && _race.MarkerPos is { } racePos)
                shown.Add((racePos, _race.MarkerLabel));
            if (_taxi != null && _taxi.MarkerPos is { } fare)
                shown.Add((fare, _taxi.MarkerLabel));
            if (_phone != null && _phone.MarkerPos is { } phoneMark)
                shown.Add((phoneMark, _phone.MarkerLabel));
            if (_trial != null && _trial.NextPos is { } cp)
                shown.Add((cp + Vector3.up * 4f, "CHECKPOINT"));
            if (Rules.Heists && _heist != null && _heist.MarkerPos is { } job)
                shown.Add((job, _heist.MarkerLabel));          // the job always gets an arrow first
            // Hurt: the nearest Gas & Repair comes first.
            if (Driving != null && Driving.Health < Driving.MaxHearts)
            {
                Vector3? best = null;
                foreach (var s in _props.StationPositions)
                    if (best == null || Vector3.Distance(s, PlayerPos) < Vector3.Distance(best.Value, PlayerPos))
                        best = s;
                if (best != null)
                    shown.Add((best.Value + Vector3.up * 3f, "REPAIR"));
            }
            for (int i = 0; i < Mathf.Min(4, targets.Count); i++)
                shown.Add((targets[i].pos, targets[i].label));
            _hud.UpdateMarkers(Camera.main, shown);
        }

        void HandleInput()
        {
            switch (State)
            {
                case GameState.Playing:
                    if (GameInput.Pause.WasPressedThisFrame())
                    {
                        _hud.Minimap.CloseFull();
                        SetPaused(true);
                    }
                    else if (GameInput.Map.WasPressedThisFrame())
                        _hud.Minimap.ToggleFull();
                    else if (GameInput.Radio.WasPressedThisFrame())
                    {
                        _hud.Radio("RADIO: " + Sound.NextStation());
                        Sound.Play(Sfx.Click, null, 0.8f, 1.3f);
                    }
                    else if (GameInput.Interact.WasPressedThisFrame())
                    {
                        if (Mode == PlayerMode.Driving && Driving != null && !Driving.Flying && !Driving.Hopping && !Driving.Hidden)
                            Exit();
                        else if (Mode == PlayerMode.OnFoot && Walker != null && NearestEnterable() is { } car)
                            EnterAny(car);
                    }
                    break;
                case GameState.Paused:
                    if (_photo)
                        UpdatePhotoMode();
                    else if (GameInput.Photo.WasPressedThisFrame())
                        SetPhotoMode(true);
                    else if (GameInput.Pause.WasPressedThisFrame())
                        SetPaused(false);
                    else if (GameInput.Quit.WasPressedThisFrame())
                        GoHome();
                    break;
                case GameState.Ended:
                    if (_gameOverTime < GameOverInputDelay)
                        break;
                    if (GameInput.Confirm.WasPressedThisFrame())
                        StartRun(RunMode, _daily);
                    else if (GameInput.Pause.WasPressedThisFrame())
                    {
                        ResetWorld();
                        ShowTitle();
                    }
                    break;
            }
        }

        // --- Photo mode ---

        bool _photo;
        float _photoZoom = 1f;
        const string PhotoHint = "PHOTO MODE    WASD / STICK  MOVE    SCROLL / TRIGGERS  ZOOM    ENTER / CLICK  SNAP    P / ESC  BACK";

        /// <summary>From the pause menu: the world stays frozen, the HUD hides, and the camera roams free.</summary>
        void SetPhotoMode(bool on)
        {
            _photo = on;
            if (Camera.main != null && Camera.main.TryGetComponent(out CinemachineBrain brain))
                brain.IgnoreTimeScale = on;              // the camera keeps moving while time is stopped
            _photoZoom = _zoom;
            _hud.PhotoMode(on, on ? PhotoHint : null);
            if (!on)
            {
                _cameraTarget.position = PlayerBody != null ? PlayerBody.transform.position : _cameraTarget.position;
                SetLens(OrthoSize * _zoom);
                _hud.ShowPause();
            }
        }

        void SetLens(float size)
        {
            if (_vcam == null)
                return;
            var lens = _vcam.Lens;
            lens.ModeOverride = LensSettings.OverrideModes.Orthographic;
            lens.OrthographicSize = size;
            _vcam.Lens = lens;
        }

        void UpdatePhotoMode()
        {
            if (GameInput.Pause.WasPressedThisFrame() || GameInput.Photo.WasPressedThisFrame())
            {
                SetPhotoMode(false);
                return;
            }
            float dt = Time.unscaledDeltaTime;
            var cam = Camera.main;
            if (cam != null)
            {
                var move = GameInput.Move.ReadValue<Vector2>();
                var right = Flat(cam.transform.right).normalized;
                var fwd = Flat(cam.transform.forward).normalized;
                var pos = _cameraTarget.position + (right * move.x + fwd * move.y) * 45f * _photoZoom * dt;
                // Stay within a few blocks of the car, so the city around stays built.
                var home = PlayerBody != null ? PlayerBody.transform.position : pos;
                _cameraTarget.position = home + Vector3.ClampMagnitude(pos - home, 160f);
            }
            float zoom = 0f;
            if (UnityEngine.InputSystem.Mouse.current != null)
                zoom -= UnityEngine.InputSystem.Mouse.current.scroll.ReadValue().y * 0.0015f;
            if (UnityEngine.InputSystem.Gamepad.current is { } pad)
                zoom += (pad.leftTrigger.ReadValue() - pad.rightTrigger.ReadValue()) * dt * 1.2f;
            _photoZoom = Mathf.Clamp(_photoZoom * (1f + zoom), 0.25f, 2.5f);
            SetLens(OrthoSize * _photoZoom);
            bool click = UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame;
            if (GameInput.Confirm.WasPressedThisFrame() || click)
                StartCoroutine(TakePhoto());
        }

        /// <summary>Saves the frame (no HUD) to Pictures\Escape as a PNG.</summary>
        System.Collections.IEnumerator TakePhoto()
        {
            _hud.PhotoMode(true, null);                 // hint off for the shot
            yield return new WaitForEndOfFrame();
            string path = null;
            Texture2D tex = null;
            try
            {
                tex = ScreenCapture.CaptureScreenshotAsTexture();
                var dir = System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyPictures), "Escape");
                System.IO.Directory.CreateDirectory(dir);
                path = System.IO.Path.Combine(dir, $"Escape_{System.DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}.png");
                System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Photo failed: " + e.Message);
                path = null;
            }
            finally
            {
                if (tex != null)
                    Destroy(tex);
            }
            Sound.Play(Sfx.Click, null, 1f, 0.6f);
            if (_photo)
                _hud.PhotoMode(true, path != null ? "SAVED TO  PICTURES/ESCAPE/" +System.IO.Path.GetFileName(path) + "      P / ESC  BACK" : "COULDN'T SAVE THE PHOTO");
        }

        void Quit()
        {
            Progress.Data.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void UpdateCamera(float dt)
        {
            if (PlayerBody == null)
                return;
            bool showroom = State == GameState.Title;
            // Look ahead in the moving direction and pull back at speed. On the title
            // screen, zoom in on the car and frame it to the right of the menu.
            // Follow what's on screen: the interpolated transform, not the physics position, which
            // only moves at the 60 Hz physics rate and made the camera judder on fast screens.
            // The look-ahead eases in on its own, so drifts and turns don't jerk the view.
            var v = PlayerBody.linearVelocity;
            _lookAhead = Vector3.Lerp(_lookAhead, new Vector3(v.x, 0f, v.z) * 0.12f, 1f - Mathf.Exp(-1.6f * dt));   // a small, slow lead: turns and drifts don't swing the view
            var target = PlayerBody.transform.position + _lookAhead;
            // Fired from the cannon: the view goes up with the car (20 m up it would otherwise be off behind the banners).
            if (Driving != null && Driving.InCannonFlight)
                target += Vector3.up * (Driving.Altitude * 0.9f);
            bool flyover = showroom && _menu != null && _menu.OnHome;
            if (flyover)
            {
                // Home screen: a slow circling fly-over of the streets around the start.
                float a = Time.time * 0.06f;
                target = World.SpawnPosition + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 55f;
            }
            if (showroom && !flyover && Camera.main != null)
                target -= Flat(Camera.main.transform.right).normalized * ShowroomOffset;
            _cameraTarget.position = Vector3.Lerp(_cameraTarget.position, target, 1f - Mathf.Exp(-20f * dt));   // tight, frame-rate independent
            float speedRatio = Mathf.Clamp01(PlayerSpeed / 36f);
            // Isometric (orthographic) view like Escape Road: zoom out at speed, more with
            // nitro or in the air, closer on foot.
            bool boosting = Driving != null && (Driving.NitroActive || Driving.Flying);
            float zoomTarget = flyover ? 0.8f : showroom ? ShowroomZoom
                : Mathf.Lerp(1f, CameraZoomAtSpeed, speedRatio) * (Airborne ? 1.15f : Walker != null ? 0.85f : 1f) * (boosting ? 1.03f : 1f);
            _zoom = Mathf.Lerp(_zoom, zoomTarget, 1f - Mathf.Exp(-0.8f * dt));          // slow, smooth zoom changes
            if (_vcam != null)
            {
                var lens = _vcam.Lens;
                lens.ModeOverride = LensSettings.OverrideModes.Orthographic;
                lens.OrthographicSize = OrthoSize * _zoom;
                _vcam.Lens = lens;
            }
            FadeBlockingBuildings();
        }

        /// <summary>Buildings between the camera and the player turn see-through.</summary>
        void FadeBlockingBuildings()
        {
            var cam = Camera.main;
            if (cam == null || World == null)
                return;
            var from = cam.transform.position;
            var to = PlayerPos + Vector3.up * 1f;
            var dir = to - from;
            _fadeColliders.Clear();
            foreach (var hit in Physics.SphereCastAll(from, FadeRadius, dir.normalized, dir.magnitude, Layers.WallMask, QueryTriggerInteraction.Ignore))
                if (World.CanFade(hit.collider))
                    _fadeColliders.Add(hit.collider);
            World.SetFaded(_fadeColliders);
        }

        readonly List<PoliceCar> _activePolice = new();
        int _activePoliceFrame = -1;

        /// <summary>Working (not wrecked) pursuers. Built once per frame and shared: callers only read it.</summary>
        List<PoliceCar> ActivePolice()
        {
            if (_activePoliceFrame == Time.frameCount)
                return _activePolice;
            _activePoliceFrame = Time.frameCount;
            _activePolice.Clear();
            foreach (Transform t in _police)
                if (t.TryGetComponent(out PoliceCar cop) && !cop.IsWrecked)
                    _activePolice.Add(cop);
            return _activePolice;
        }

        void UpdatePolice(float dt)
        {
            foreach (var cop in ActivePolice())
                if (cop.Unit == PursuitUnit.BountyHunter && Time.time - cop.SpawnedAt > 60f
                    && (!OnScreen(cop.transform.position) || Vector3.Distance(cop.transform.position, PlayerPos) > 70f))
                {
                    _hud.Radio("UNKNOWN: ...TOO HOT FOR US. WE'LL BE BACK.");      // the contract runs out
                    Destroy(cop.gameObject);
                }
                else if (Vector3.Distance(cop.transform.position, PlayerPos) > PoliceDespawnDistance)
                {
                    if (cop.Chief)
                        _chiefOut = false;                  // outran the Chief: he'll be back later
                    Destroy(cop.gameObject);
                }

            UpdateRoadblocks(dt);
            if (_stingers != null && Rules.Police && _stingers.Tick(dt, _wanted, Driving != null && Driving.InCannonFlight ? null : Driving, _effects))
                _hud.Radio("DISPATCH: OFFICER WITH A STINGER AT THE NEXT JUNCTION");
            UpdateSpikeStrips();
            _spawnTimer -= dt;
            _activePoliceFrame = -1;                 // roadblocks may have just spawned units: count them
            var active = ActivePolice();
            int maxPolice = Mathf.Min(18, 1 + Mathf.RoundToInt(_wanted * 1.4f));
            if (_spawnTimer > 0f || active.Count >= maxPolice)
                return;
            // While searching, reinforcements come slower and head for where you were last seen.
            bool searching = !PoliceCar.PlayerSeen;
            _spawnTimer = Mathf.Max(0.7f, 3f - _wanted * 0.25f) * (searching ? 2.5f : 1f);
            var center = PoliceCar.LastKnown;      // reinforcements head for the last sighting
            // On the water only police boats (and helicopters) can reach you.
            bool onWater = World.IsBoatWater(center, 2f);
            var unit = onWater ? (_wanted >= 5 && Random.value < 0.25f ? PursuitUnit.Helicopter : PursuitUnit.Boat) : PickUnit(active);
            if (unit == PursuitUnit.Boat && active.FindAll(c => c.IsBoat).Count >= 1 + _wanted / 2)
                return;
            Vector3? pos = unit switch
            {
                PursuitUnit.Helicopter => center + Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward * 70f,   // flies in from anywhere
                PursuitUnit.Boat => World.RandomWaterPositionNear(center, 60f, 95f),
                _ => FreeRoadSpot(center, 70f, 100f),     // beyond the edge of the (wider) view, and never on top of a car
            };
            if (pos == null)
            {
                if (unit != PursuitUnit.Helicopter && unit != PursuitUnit.Boat)
                    _spawnTimer = 0.25f;                      // every spot was taken: try again in a moment, same pressure
                return;
            }
            var spawned = SpawnPursuer(unit, pos.Value, Quaternion.LookRotation(Flat(center - pos.Value)));
            AnnounceUnit(unit);
            // Once a run, from 4 stars, the Chief comes out personally in a gold cruiser.
            if (unit == PursuitUnit.Police && !_chiefOut && _wanted >= 4 && Random.value < 0.3f)
            {
                _chiefOut = true;
                spawned.MakeChief();
                _hud.Radio("CHIEF: THIS IS THE CHIEF. I'M TAKING THIS ONE MYSELF.");
                _hud.Toast("THE POLICE CHIEF IS OUT!  WRECK THE GOLD CAR: +1000");
                Sound.Play(Sfx.Whoop);
            }
            if (unit == PursuitUnit.Juggernaut)
            {
                _nextBossStars += 6;
                _hud.Toast("BOSS: THE JUGGERNAUT IS COMING!");
            }
        }

        PoliceCar SpawnPursuer(PursuitUnit unit, Vector3 pos, Quaternion rot)
        {
            var pursuer = new GameObject(unit.ToString()).AddComponent<PoliceCar>();
            pursuer.transform.SetParent(_police, false);
            pursuer.Setup(unit, () => PlayerBody, World, 0.92f + Mathf.Min(_wanted, StarsBeforeEscalationCap) * 0.04f);
            pursuer.Teleport(pos, rot);
            pursuer.Wrecked += OnPoliceWrecked;
            return pursuer;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.001f ? v : Vector3.forward;
        }

        /// <summary>Police radio calls the first time each heavier unit joins the chase.</summary>
        void AnnounceUnit(PursuitUnit unit)
        {
            if (!_announcedUnits.Add(unit))
                return;
            string call = unit switch
            {
                PursuitUnit.Swat => "DISPATCH: SWAT TEAM IS ROLLING",
                PursuitUnit.BountyHunter => "UNKNOWN: ...THERE'S A PRICE ON YOUR HEAD. WE'RE COMING FOR IT.",
                PursuitUnit.Humvee => "DISPATCH: THE ARMY HAS BEEN CALLED IN",
                PursuitUnit.Helicopter => "DISPATCH: AIR SUPPORT INBOUND",
                PursuitUnit.Boat => "DISPATCH: HARBOUR PATROL, SUSPECT ON THE WATER",
                PursuitUnit.Tank => "DISPATCH: TANKS DEPLOYED. STOP THAT CAR!",
                PursuitUnit.Juggernaut => "DISPATCH: SEND IN THE JUGGERNAUT!",
                _ => null,
            };
            if (call != null)
            {
                _hud.Radio(call);
                Sound.Play(Sfx.Beep, null, 0.5f, 1.3f);
            }
        }

        const int JuggernautBonus = 1000;
        int _nextBossStars = 8;
        bool _chiefOut;
        float _lastCrashCall = -10f;

        /// <summary>Spike strips: pops the tyres of the player's car if it rolls over one (not when airborne).</summary>
        void UpdateSpikeStrips()
        {
            SpikeStrip.Tidy(PlayerPos, 160f);
            // Over the top of one (a ramp, a bus, the Lowrider's hydraulics): that's worth something, once per strip.
            // It pays when the car is past the strip and still in the air - coming down on it pays nothing.
            if (Driving != null && Driving.Hopping && !Driving.Flying && Driving.Speed > 6f)
            {
                foreach (var strip in SpikeStrip.All)
                {
                    int id = strip.GetHashCode();
                    if (strip.Hits(PlayerPos, 1.2f))
                        _stripsOver.Add(id);
                    else if (_stripsOver.Remove(id) && _stripsCleared.Add(id))
                    {
                        _bonus += 50;
                        Combo(50);
                        _hud.Toast("SPIKES CLEARED!  +50");
                    }
                }
            }
            else
                _stripsOver.Clear();
            if (Driving == null || Driving.Flying || Driving.Hopping || Airborne || Driving.IsBoatHull || Driving.Hidden)
                return;
            foreach (var strip in SpikeStrip.All)
                if (strip.Hits(PlayerPos, 1.2f))
                {
                    Driving.PopTyres(8f);
                    _hud.Toast("SPIKE STRIP! TYRES SHREDDED");
                    strip.Spend();
                    break;
                }
        }

        /// <summary>
        /// Would a spike strip laid here be flown over for free? True within a fast hop of a speed bump (a strip there
        /// is no threat at all: the bump throws the car clean over it, and pays for the jump).
        /// </summary>
        public const float SpikesClearOfBumps = 36f;

        bool BumpCarriesOver(Vector3 p)
        {
            if (_speedBumps != null)
                foreach (var b in _speedBumps.Positions)
                    if (new Vector2(b.x - p.x, b.z - p.z).sqrMagnitude < SpikesClearOfBumps * SpikesClearOfBumps)
                        return true;
            // (A geyser throws the car further still.)
            if (_geysers != null)
                foreach (var g in _geysers.Positions)
                    if (new Vector2(g.x - p.x, g.z - p.z).sqrMagnitude < (Geysers.MaxFlight + 6f) * (Geysers.MaxFlight + 6f))
                        return true;
            return false;
        }

        /// <summary>
        /// From 3 stars, every so often a line of police parks across the road ahead
        /// of the player. Each waits until the player is close, then gives chase.
        /// </summary>
        void UpdateRoadblocks(float dt)
        {
            // (None while the player is being fired from the cannon: one laid across the landing spot mid-flight could not be avoided.)
            if (_wanted < 3 || Driving == null || Driving.InCannonFlight || !PoliceCar.PlayerSeen || (_roadblockTimer -= dt) > 0f)
                return;
            _roadblockTimer = Mathf.Max(12f, 28f - _wanted);
            bool spikes = Random.value < 0.45f;       // sometimes a spike strip instead of cars
            var heading = Flat(Driving.Velocity);
            if (Driving.Speed < 8f)
                return;
            var tile = World.TileOf(PlayerPos + heading.normalized * 70f);
            bool alongX = tile.y % World.Block == 0, alongZ = tile.x % World.Block == 0;
            if (World.TileAt(tile) != Tile.Road || alongX == alongZ || World.IsBridge(tile))
                return;                              // only on a straight stretch, not a junction or bridge
            var center = World.TileCenter(tile);
            var across = alongX ? Vector3.forward : Vector3.right;
            if (_wanted >= 6 && Random.value < 0.35f)
            {
                // Heavy stuff from 6 stars: a line of concrete barriers with one gap to thread.
                int gap = Random.Range(0, 4);
                for (int i = 0; i < 4; i++)
                    if (i != gap && !Physics.CheckBox(center + across * (-5.4f + i * 3.6f) + Vector3.up * 0.6f, new Vector3(1.8f, 0.6f, 1.8f), Quaternion.identity, Layers.CarMask, QueryTriggerInteraction.Ignore))
                        Barrier(center + across * (-5.4f + i * 3.6f), across);   // (never on top of a car)
                _hud.Radio("DISPATCH: CONCRETE BARRIERS GOING UP AHEAD");
                Sound.Play(Sfx.Beep, null, 0.5f, 1.1f);
                return;
            }
            if (spikes && BumpCarriesOver(center))
                spikes = false;                      // (cars across the road instead: a bump would carry the player over a strip)
            if (spikes)
            {
                SpikeStrip.Spawn(center, across, World.TileSize - 2f, _effects);
                _hud.Radio("DISPATCH: SPIKE STRIP DEPLOYED AHEAD");
                Sound.Play(Sfx.Beep, null, 0.5f, 1.3f);
                return;
            }
            var unit = _wanted >= 5 ? PursuitUnit.Swat : PursuitUnit.Police;
            // Nose to tail across the road, with room between them (vans are longer), and never on top of a car:
            // if anything is in one of the three spots, the roadblock waits a moment instead.
            float spacing = unit == PursuitUnit.Swat ? 6.2f : 5f;
            var blockRot = Quaternion.LookRotation(across);
            foreach (float offset in new[] { -spacing, 0f, spacing })
                if (Physics.CheckBox(center + across * offset + Vector3.up * 0.8f, new Vector3(1.3f, 0.6f, 2.9f), blockRot, Layers.CarMask, QueryTriggerInteraction.Ignore))
                {
                    _roadblockTimer = 2f;
                    return;
                }
            foreach (float offset in new[] { -spacing, 0f, spacing })
                SpawnPursuer(unit, center + across * offset, blockRot).MakeRoadblock();
            // From 5 stars the roadblock comes with a spike strip laid out in front of it, for anyone who swerves late.
            bool layered = _wanted >= 5 && Random.value < 0.6f && !BumpCarriesOver(center);
            if (layered)
            {
                var along = alongX ? Vector3.right : Vector3.forward;
                var before = center - along * Mathf.Sign(Vector3.Dot(heading, along)) * 16f;
                var bt = World.TileOf(before);
                bool straight = World.TileAt(bt) == Tile.Road && (bt.x % World.Block == 0) != (bt.y % World.Block == 0) && !World.IsBridge(bt);
                if (!straight)
                    before = center - along * Mathf.Sign(Vector3.Dot(heading, along)) * 7f;   // the near edge of this same tile
                SpikeStrip.Spawn(before, across, World.TileSize - 2f, _effects);
            }
            _hud.Radio(layered ? "DISPATCH: ROADBLOCK AND SPIKES AHEAD - THE SUSPECT WON'T GET THROUGH" : "DISPATCH: ROADBLOCK SET UP AHEAD");
            Sound.Play(Sfx.Beep, null, 0.5f, 1.3f);
        }

        /// <summary>
        /// Who joins the chase next. Police throughout; SWAT vans from 2 stars, army
        /// Humvees from 4, helicopters from 5 and tanks from 6, with more of the heavy
        /// units allowed as the stars keep climbing.
        /// </summary>
        PursuitUnit PickUnit(List<PoliceCar> active)
        {
            // The boss: a Juggernaut at 8 stars, and another every 6 stars after that.
            if (_wanted >= _nextBossStars && Rules.Police && !active.Exists(c => c.Unit == PursuitUnit.Juggernaut))
            {
                return PursuitUnit.Juggernaut;              // counted and announced once it has actually spawned
            }
            int tanks = active.FindAll(c => c.Unit == PursuitUnit.Tank).Count;
            int helis = active.FindAll(c => c.Unit == PursuitUnit.Helicopter).Count;
            var options = new List<(PursuitUnit unit, float weight)> { (PursuitUnit.Police, 1f) };
            if (_wanted >= 2) options.Add((PursuitUnit.Swat, 0.7f));
            if (_wanted >= 4) options.Add((PursuitUnit.Humvee, 0.7f));
            if (_wanted >= 5 && helis < 1 + _wanted / 8) options.Add((PursuitUnit.Helicopter, 0.45f));
            if (_wanted >= 6 && tanks < 1 + _wanted / 6) options.Add((PursuitUnit.Tank, 0.35f));
            // From 10 stars someone has put a price on your head: unmarked black SUVs that never lose you.
            if (_wanted >= 10 && active.FindAll(c => c.Unit == PursuitUnit.BountyHunter).Count < 2) options.Add((PursuitUnit.BountyHunter, 0.3f));
            float total = 0f;
            foreach (var o in options) total += o.weight;
            float roll = Random.value * total;
            foreach (var o in options)
                if ((roll -= o.weight) <= 0f)
                    return o.unit;
            return PursuitUnit.Police;
        }

        /// <summary>The player's vehicle ran out of hearts: it explodes and they're thrown clear on foot.</summary>
        void OnVehicleDestroyed(PlayerCar car)
        {
            Explosion.Spawn(car.transform.position, _effects);
            Effects.Shake(1.2f);
            if (car == _transitionCar)
                StopTransitions();                            // blew up while getting in or out: back on your feet
            if (car != Driving)
                BlastNear(car.transform.position);           // a car going up next to you
            if (car == Driving && State == GameState.Playing)
                Exit(thrown: true);
        }

        /// <summary>
        /// Keeps townspeople on the sidewalks around the player: fewer at night and in
        /// bad weather, removed once far away. Filled straight away at the start of a run.
        /// </summary>
        void UpdatePedestrians()
        {
            if (PlayerBody == null || _people == null)
                return;
            foreach (Transform t in _people)
                if (Vector3.Distance(t.position, PlayerPos) > PedestrianDespawnDistance)
                    Destroy(t.gameObject);
            float density = GraphicsQuality.TrafficDensity * Mathf.Lerp(1f, 0.35f, DayNight.Night) * (1f - Weather.Slow * 0.6f);
            int target = Mathf.RoundToInt(PedestrianCount * density);
            bool filling = !_peopleFilled;
            _peopleFilled = true;
            for (int i = 0; i < (filling ? target : 2) && _people.childCount < target; i++)
            {
                var spot = Pedestrian.RandomSidewalkSpot(World, PlayerPos, filling ? 6f : 38f, 105f);
                if (spot == null || !filling && OnScreen(spot.Value.pos))
                    continue;                                // never pop into view
                Pedestrian.Spawn(World, spot.Value.block, spot.Value.pos, spot.Value.nextCorner, _people);
            }
        }

        static bool OnScreen(Vector3 p)
        {
            var cam = Camera.main;
            if (cam == null)
                return false;
            var v = cam.WorldToViewportPoint(p + Vector3.up);
            return v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.15f;
        }

        /// <summary>Is any vehicle (traffic, police, a parked or driven car) within radius of p? Spawns use it so
        /// nothing ever appears inside another car - with no gravity the physics can't push such a pair apart.</summary>
        bool CarNear(Vector3 p, float radius)
        {
            float r2 = radius * radius;
            bool Close(Vector3 q)
            {
                float dx = q.x - p.x, dz = q.z - p.z;
                return dx * dx + dz * dz < r2;
            }
            foreach (Transform t in _traffic)
                if (Close(t.position)) return true;
            foreach (var cop in PoliceCar.All)
                if (cop != null && !cop.Flies && Close(cop.transform.position)) return true;
            foreach (Transform t in _vehicles)
                if (Close(t.position)) return true;
            // Concrete barriers, parade floats and anything else solid on the car layers that isn't in those lists.
            return Physics.CheckSphere(new Vector3(p.x, 0.6f, p.z), radius, Layers.CarMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>A road spot in the ring around center with no car on it (a few tries), or null.</summary>
        Vector3? FreeRoadSpot(Vector3 center, float min, float max)
        {
            for (int i = 0; i < 6; i++)
            {
                var p = World.RandomRoadPositionNear(center, min, max);
                if (p == null)
                    return null;
                if (!CarNear(p.Value, 8.5f))
                    return p;
            }
            return null;
        }

        void UpdateTraffic()
        {
            if (PlayerBody == null)
                return;
            foreach (Transform t in _traffic)
                // In the showroom, traffic that reaches the turning car quietly leaves so it never jams.
                if (Vector3.Distance(t.position, PlayerPos) > TrafficDespawnDistance
                    || State == GameState.Title && Vector3.Distance(t.position, PlayerPos) < 14f)
                    Destroy(t.gameObject);
            if (_traffic.childCount >= Mathf.RoundToInt(TrafficCount * GraphicsQuality.TrafficDensity * Mathf.Lerp(1f, 0.55f, DayNight.Night)))   // quieter streets at night
                return;
            var pos = World.RandomRoadPositionNear(PlayerPos, 65f, 135f);
            if (pos == null || State != GameState.Title && OnScreen(pos.Value))
                return;                                       // never pop into view
            // 10 m from the tile centre: the car is placed up to 6.2 m out in its lane, and a bus is 7.7 m long.
            if (CarNear(pos.Value, 10f))
                return;                                       // never on top of (or into the back of) another car
            var car = new GameObject("Traffic").AddComponent<TrafficCar>();
            car.transform.SetParent(_traffic, false);
            // From 4 stars a rival gang joins the fun now and then (two at most).
            bool gang = Rules.Police && _wanted >= 4 && TrafficCar.GangCount < 2 && State == GameState.Playing && Random.value < 0.25f;
            // Once in a while, a solid-gold car (one at a time, police runs and Free Roam).
            bool golden = false;
            if (!gang && State == GameState.Playing && TrafficCar.GoldenOne == null && Time.time > _goldenNext
                && (Rules.Police || RunMode == GameMode.FreeRoam) && _testDrive == null)
            {
                golden = Random.value < 0.4f;
                _goldenNext = Time.time + (golden ? Random.Range(150f, 240f) : 60f);
            }
            // The ice-cream van does its rounds in the suburbs (one at a time).
            bool iceCream = !gang && !golden && TrafficCar.IceCreamVan == null && World.DistrictAt(pos.Value) == District.Suburb && Random.value < 0.2f;
            // A fuel tanker now and then (two at most; more of them round the industrial zone).
            bool tanker = !gang && !golden && !iceCream && State == GameState.Playing && TrafficCar.TankerCount < 2
                          && Random.value < (World.DistrictAt(pos.Value) == District.Industrial ? 0.12f : 0.035f);
            // And, rarer, an empty car transporter with its ramps down (one at a time).
            bool transporter = !gang && !golden && !iceCream && !tanker && State == GameState.Playing && TrafficCar.TransporterCount < 1
                               && Random.value < 0.04f;
            // And an armoured cash van every couple of minutes (one at a time; not on a test drive).
            bool cashVan = !gang && !golden && !iceCream && !tanker && !transporter && State == GameState.Playing && TrafficCar.CashVan == null
                           && Time.time > _cashVanNext && _testDrive == null && Random.value < 0.25f;
            // And a fireworks truck now and then (one at a time; not on a test drive).
            bool fireworks = !gang && !golden && !iceCream && !tanker && !transporter && !cashVan && State == GameState.Playing
                             && TrafficCar.FireworksTruck == null && Time.time > _fireworksNext && _testDrive == null && Random.value < 0.25f;
            // And a cement mixer now and then (one at a time; not on a test drive).
            bool mixer = !gang && !golden && !iceCream && !tanker && !transporter && !cashVan && !fireworks && State == GameState.Playing
                         && TrafficCar.CementMixer == null && Time.time > _mixerNext && _testDrive == null && Random.value < 0.25f;
            // And a wedding car now and then (one at a time; not on a test drive).
            bool wedding = !gang && !golden && !iceCream && !tanker && !transporter && !cashVan && !fireworks && !mixer && State == GameState.Playing
                           && TrafficCar.WeddingCar == null && Time.time > _weddingNext && _testDrive == null && Random.value < 0.25f;
            car.Setup(pos.Value, gang, golden, iceCream, tanker, transporter, cashVan, fireworks, mixer, wedding);
            if (wedding)
            {
                _weddingNext = Time.time + Random.Range(120f, 180f);
                if (!_weddingAnnounced)
                {
                    _weddingAnnounced = true;
                    _hud.Radio("CB RADIO: JUST MARRIED UP AHEAD - WHITE CAR, TIN CANS ON STRINGS");
                }
            }
            if (mixer)
            {
                _mixerNext = Time.time + Random.Range(110f, 170f);
                if (!_mixerAnnounced)
                {
                    _mixerAnnounced = true;
                    _hud.Radio("CB RADIO: CEMENT MIXER ON THE ROAD WITH A FULL DRUM");
                }
            }
            if (fireworks)
            {
                _fireworksNext = Time.time + Random.Range(120f, 180f);
                if (!_fireworksAnnounced)
                {
                    _fireworksAnnounced = true;
                    _hud.Radio("CB RADIO: FIREWORKS TRUCK ON THE ROAD. WHATEVER YOU DO, DON'T BUMP IT");
                }
            }
            if (cashVan)
            {
                _cashVanNext = Time.time + Random.Range(110f, 170f);
                if (!_cashVanAnnounced)
                {
                    _cashVanAnnounced = true;
                    _hud.Radio("CB RADIO: ARMOURED CASH VAN ON THE ROAD. THREE GOOD KNOCKS AND THE BACK DOORS GO");
                }
            }
            if (transporter && !_transporterAnnounced)
            {
                _transporterAnnounced = true;
                _hud.Radio("CB RADIO: CAR TRANSPORTER ON THE ROAD WITH ITS RAMPS DOWN. YOU KNOW WHAT TO DO");
            }
            if (tanker && !_tankerAnnounced)
            {
                _tankerAnnounced = true;
                _hud.Radio("CB RADIO: FUEL TANKER ON THE ROAD. ONE GOOD KNOCK AND IT GOES UP - WITH EVERYTHING NEAR IT");
            }
            if (golden)
                _hud.Radio("CB RADIO: SOMEBODY'S CRUISING ROUND IN A SOLID-GOLD CAR. RAM IT!");
            if (gang && TrafficCar.GangCount == 1)
                _hud.Radio("UNIT 6: THE PURPLE GANG IS OUT - THEY'RE RAMMING OUR CARS!");
        }

        void UpdateBust(float dt)
        {
            int near = 0;
            if (Walker != null)
            {
                // On foot you are not busted by being boxed in: officers get out and shoot instead.
                _bustMeter = Mathf.Max(0f, _bustMeter - dt * 1.5f);
                return;
            }
            // Nobody can box in a car that's underground - or one held on the cannon's pad with the fuse burning, or in the air from it.
            if (!Airborne && !(Driving != null && (Driving.Hidden || Driving.InCannonFlight)) && !(_cannon != null && _cannon.Loading) && !(_ufo != null && _ufo.Holding))
            {
                float radius = BustRadius;
                foreach (var cop in ActivePolice())
                    if (!cop.Flies && !cop.Disabled && Vector3.Distance(cop.transform.position, PlayerPos) < radius)   // EMP-dead cars can't arrest you
                        near++;
            }
            bool trapped = Walker != null ? near > 0 : near > 0 && PlayerSpeed < BustSpeed;
            if (trapped)
            {
                _bustMeter += dt * (1f + 0.5f * (near - 1));
                if ((_beepTimer -= dt) <= 0f)
                {
                    _beepTimer = 0.25f;               // warning beeps as the cuffs come out
                    Sound.Play(Sfx.Beep, null, 0.6f, 1f + _bustMeter / BustTime);
                }
            }
            else
                _bustMeter = Mathf.Max(0f, _bustMeter - dt * 1.5f);
            if (_bustMeter >= BustTime * Progress.Skin.BustTime)
                EndRun("BUSTED!");
        }

        void OnPoliceWrecked(PoliceCar cop)
        {
            Explosion.Spawn(cop.transform.position, _effects);
            BlastNear(cop.transform.position);
            if (State != GameState.Playing)
                return;
            _bonus += WreckBonus;
            Combo(WreckBonus);
            if (cop.Unit == PursuitUnit.Swat)
                DropCanister(cop.transform.position);
            if (cop.WreckedInPileUp)
            {
                _bonus += 100;
                _hud.Toast("PILE-UP!  +100");
            }
            _wantedTime += WreckWantedSeconds;
            _run.Wrecks++;
            if (Driving != null && !Driving.Vehicle.MapOnly)
                TrackVehicle(Driving.Vehicle.Id, 0f, 1);
            if (cop.Chief)
            {
                _bonus += 1000;
                _run.Chiefs++;
                _hud.Toast("THE CHIEF IS DOWN!  +1000");
                _hud.Radio("DISPATCH: ...THE CHIEF'S CAR IS TOAST. NOBODY TELL THE MAYOR.");
                Sound.Play(Sfx.Unlock);
            }
            if (cop.Unit == PursuitUnit.Juggernaut)
            {
                _bonus += JuggernautBonus;
                _hud.Toast($"JUGGERNAUT WRECKED!  +{JuggernautBonus}");
                Sound.Play(Sfx.Unlock);
            }
            if (Rules.WreckTimeBonus > 0f)
            {
                _timeLeft += Rules.WreckTimeBonus;
                _lastBeep = 99;                          // the countdown beeps again from 5
                if (_timeLeft > 10f)
                    _timeWarned = false;
                _hud.Toast($"WRECKED! +{Rules.WreckTimeBonus:0}s");
            }

        }
    }
}
