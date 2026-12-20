using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Escape
{
    /// <summary>
    /// Title-screen menus — main, garage, skin machine, quests, stats, settings —
    /// built as a uGUI panel on the left, so the live game scene (with the selected
    /// car turning on its spot) stays visible as the backdrop. The garage adds a
    /// details card on the right with stat bars, a comparison against the equipped
    /// car and a two-step buy button. Works with mouse, keyboard and gamepad.
    /// </summary>
    public class MenuUI : MonoBehaviour
    {
        enum Screen { Main, Garage, Skins, Quests, Stats, Settings, Modes, Outfits, Controls, Wanted, HowTo }

        /// <summary>On the home screen right now (the game shows a city fly-over behind it, no car).</summary>
        public bool OnHome => isActiveAndEnabled && _screen == Screen.Main;
        SkinDef _confirmSkin;
        enum GarageSort { Price, Speed, Rarity }
        enum GarageFilter { All, Owned, Locked }

        static readonly Color ButtonColor = Palette.MenuBlue;
        static readonly Color PanelColor = new(0.06f, 0.07f, 0.12f, 0.9f);

        public event Action<VehicleDef> TestDrivePressed;
        public event Action PlayPressed, DailyChallengePressed, WeeklyChallengePressed, QuitPressed, LoadoutChanged;
        public event Action<GameMode> ModePressed;
        /// <summary>The garage selection changed: show this vehicle in the scene (without equipping it).</summary>
        public event Action<VehicleDef> PreviewVehicle;

        Progress _progress;
        RectTransform _panel, _details, _home;
        Screen _screen;
        TextMeshProUGUI _status;
        string _statusText = "";
        VehicleDef _selected, _confirming;
        GarageSort _sort;
        GarageFilter _filter;
        float _pop;

        public void Build(Progress progress)
        {
            _progress = progress;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 1f;               // always 720 high: the menus fit on ultrawide screens too
            gameObject.AddComponent<GraphicRaycaster>();

            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                DontDestroyOnLoad(es);
            }

            _panel = Column("MenuPanel", 560, new Vector2(0, 0.5f), new RectOffset(36, 36, 28, 28), 9);
            _details = Column("Details", 360, new Vector2(1, 0.5f), new RectOffset(24, 24, 22, 22), 8);
            _details.anchorMin = _details.anchorMax = new Vector2(1, 0.5f);
            _details.pivot = new Vector2(1, 0.5f);
            _details.sizeDelta = new Vector2(360, 640);
            _details.anchoredPosition = new Vector2(-24, 0);
            _details.gameObject.SetActive(false);
            var home = new GameObject("Home", typeof(RectTransform));
            home.transform.SetParent(transform, false);
            _home = (RectTransform)home.transform;
            _home.anchorMin = Vector2.zero;
            _home.anchorMax = Vector2.one;
            _home.offsetMin = _home.offsetMax = Vector2.zero;
        }

        /// <summary>A rounded panel that stacks its children vertically.</summary>
        RectTransform Column(string name, float width, Vector2 pivot, RectOffset padding, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(pivot.x, 0);
            rt.anchorMax = new Vector2(pivot.x, 1);
            rt.pivot = pivot;
            rt.sizeDelta = new Vector2(width, -36);                 // a floating card, clear of the screen edges
            rt.anchoredPosition = new Vector2(pivot.x < 0.5f ? 24 : -24, 0);
            var image = go.GetComponent<Image>();
            image.sprite = UiSprites.RoundedBox();
            image.type = Image.Type.Sliced;
            image.color = PanelColor;
            var layout = go.GetComponent<VerticalLayoutGroup>();
            layout.padding = padding;
            layout.spacing = spacing;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            return rt;
        }

        public void Show()
        {
            gameObject.SetActive(true);
            _statusText = "";
            ShowScreen(Screen.Main);
        }

        /// <summary>Straight back to the garage with this car selected (after a test drive).</summary>
        public void ShowGarage(VehicleDef v, string status)
        {
            gameObject.SetActive(true);
            _selected = v;
            _statusText = status;
            ShowScreen(Screen.Garage);
            PreviewVehicle?.Invoke(v);
        }

        public void Hide() => gameObject.SetActive(false);

        bool _caseClosedThisFrame;

        void LateUpdate() => _caseClosedThisFrame = false;

        void Update()
        {
            // Escape / Start backs out of a sub-screen.
            if (_screen != Screen.Main && !CaseOpening.IsOpen && !_caseClosedThisFrame && !_rebinding && Time.frameCount > _rebindEndFrame + 1
                && GameInput.Pause.WasPressedThisFrame())
                ShowScreen(_screen == Screen.Controls ? Screen.Settings : Screen.Main);
            // The details card pops when something is unlocked.
            if (_pop > 0f)
            {
                _pop = Mathf.Max(0f, _pop - Time.unscaledDeltaTime * 2.5f);
                _details.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(_pop * Mathf.PI));
            }
        }

        void ShowScreen(Screen screen)
        {
            if (_rebinding && screen != Screen.Controls)
            {
                GameInput.CancelRebind();               // left mid-rebind: abandon it, the key stays as it was
                _rebinding = false;
            }
            if (_screen == Screen.Garage && screen != Screen.Garage)
            {
                LoadoutChanged?.Invoke();         // back to showing the equipped car
                _selected = _confirming = null;
            }
            // A settings button redraws this same screen: keep the highlight on the button that was
            // pressed instead of jumping back to the first one.
            int keep = -1;
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (screen == Screen.Settings && _screen == Screen.Settings && selected != null)
                keep = _built.FindIndex(b => b != null && b.gameObject == selected);
            _built.Clear();
            _screen = screen;
            Clear(_panel);
            Clear(_home);
            // The home screen is full-screen; every other screen uses the side panel.
            _home.gameObject.SetActive(screen == Screen.Main);
            _panel.gameObject.SetActive(screen != Screen.Main);
            _details.gameObject.SetActive(screen == Screen.Garage);
            Button first = null;
            var data = _progress.Data;
            if (screen != Screen.Outfits)
                _confirmSkin = null;

            switch (screen)
            {
                case Screen.Main:
                    first = BuildHome();
                    break;


                case Screen.Garage:
                    first = BuildGarage();
                    break;

                case Screen.Modes:
                {
                    Label("MODES", 44, Palette.Accent, 52);
                    var (won, total) = _progress.MedalCount();
                    Label($"MEDALS  {won}/{total}    PAY  ${GameModes.MedalRewards[0]} / ${GameModes.MedalRewards[1]} / ${GameModes.MedalRewards[2]}", 14, Palette.UiText, 22);
                    foreach (var m in GameModes.All)
                    {
                        var rules = m;
                        int medal = _progress.MedalOf(m);
                        string info = m.HasMedals
                            ? $"{m.Blurb}\nBEST {_progress.BestFor(m)}   {(medal > 0 ? GameModes.MedalNames[medal] : "NO MEDAL")}   ({m.Bronze} / {m.Silver} / {m.Gold})"
                            : m.Blurb;
                        var b = MenuButton($"{m.Name.ToUpperInvariant()}\n<size=55%>{info}</size>", () => ModePressed?.Invoke(rules.Mode), 20, GameModes.All.Length > 6 ? 58 : 66,
                            color: m.HasMedals && medal > 0 ? Color.Lerp(ButtonColor, Hud.MedalColor(medal), 0.45f) : ButtonColor);
                        first ??= b;
                    }
                    break;
                }

                case Screen.Skins:
                {
                    // The CAR CRATE: special cars with their own shapes and powers, odds out in the open.
                    Label("CAR CRATE", 40, Palette.Accent, 46);
                    Label($"CASH ${data.cash}    CRATE ${GameData.SpinCost}    REPEAT +${GameData.DuplicateRefund}", 14, Palette.UiText, 22);
                    var pool = Progress.CratePool();
                    var odds = new List<string>();
                    foreach (Rarity r in Enum.GetValues(typeof(Rarity)))
                    {
                        float pct = 0f;
                        foreach (var v in pool)
                            if (v.Rarity == r)
                                pct += Progress.CrateChance(v) * 100f;
                        if (pct > 0f)
                            odds.Add($"<color=#{ColorUtility.ToHtmlStringRGB(GameData.RarityColor(r))}>{r.ToString().ToUpperInvariant()} {pct:0.#}%</color>");
                    }
                    Label("ODDS:  " + string.Join("   ", odds), 12, Palette.UiText, 20).alignment = TextAlignmentOptions.Center;
                    first = MenuButton(data.freeSpins > 0 ? $"OPEN CRATE  (FREE x{data.freeSpins})" : $"OPEN CRATE  (${GameData.SpinCost})", () =>
                    {
                        var result = _progress.OpenCrate();
                        if (result == null)
                        {
                            _statusText = $"Need ${GameData.SpinCost - _progress.Data.cash} more cash.";
                            ShowScreen(Screen.Skins);
                            return;
                        }
                        var (car, dup) = result.Value;
                        string rc = ColorUtility.ToHtmlStringRGB(GameData.RarityColor(car.Rarity));
                        _statusText = dup
                            ? $"<color=#{rc}>{car.Name}</color> again - +${GameData.DuplicateRefund} back"
                            : $"NEW CAR! <color=#{rc}>{car.Name}</color> - equip it in the garage";
                        CaseOpening.Play(transform, "CAR CRATE", CrateItemFor(car), dup, $"DUPLICATE: +${GameData.DuplicateRefund} BACK",
                            () => CrateItemFor(Progress.RollCrate()), () =>
                            {
                                _caseClosedThisFrame = true;
                                if (!dup)
                                    AnnounceAchievements();
                                ShowScreen(Screen.Skins);
                            });
                    }, 24, 52, color: Palette.SkinPurple, solid: true);
                    _status = Label(_statusText, 15, Palette.UiText, 22);
                    var grid = Grid(new Vector2(236, 40), 2, 8);
                    foreach (var v in pool)
                    {
                        var vehicle = v;
                        bool owned = _progress.Owns(v);
                        var rcol = GameData.RarityColor(v.Rarity);
                        string label = $"{v.Name.ToUpperInvariant()}  <size=75%>{Progress.CrateChance(v) * 100f:0.#}%</size>\n<size=62%>{GameData.AbilityName(v.Ability)}{(owned ? "  -  OWNED" : "")}</size>";
                        var b = MenuButton(label, () =>
                        {
                            if (_progress.Owns(vehicle))
                                Buy(vehicle);                       // owned: equip it
                            else
                                _statusText = $"{vehicle.Name}: {vehicle.Blurb}";
                            if (_screen == Screen.Skins)
                                ShowScreen(Screen.Skins);
                        }, 14, 40, grid, owned ? Color.Lerp(ButtonColor, rcol, 0.45f) : Palette.MenuGrey);
                        b.GetComponentInChildren<TextMeshProUGUI>().color = owned ? Palette.UiText : rcol;
                    }
                    break;
                }

                case Screen.Outfits:
                {
                    // Outfits are bought outright (price by rarity); click an owned one to wear it.
                    Label("OUTFITS", 40, Palette.Accent, 46);
                    Label($"CASH  ${data.cash}      Wear an outfit for its perk (and its power on foot)", 14, Palette.UiText, 22);
                    _status = Label(_statusText, 15, Palette.UiText, 22);
                    var grid = Grid(new Vector2(236, 50), 2, 7);
                    foreach (var s in GameData.Skins)
                    {
                        var skin = s;
                        bool owned = _progress.Owns(s);
                        int price = GameData.SkinPrice(s.Rarity);
                        string mark = data.skin == s.Id ? "  (ON)" : "";
                        string label = owned ? $"{s.Name}{mark}\n<size=62%>{s.Perk}</size>"
                            : _confirmSkin == s ? $"CONFIRM: ${price}?\n<size=62%>{s.Name}</size>"
                            : $"{s.Name}  <size=75%>${price}</size>\n<size=62%>{s.Perk}</size>";
                        var b = MenuButton(label, () =>
                        {
                            if (_progress.Owns(skin))
                            {
                                _progress.Equip(skin);
                                _statusText = $"{skin.Name} on!";
                                LoadoutChanged?.Invoke();
                            }
                            else if (_confirmSkin != skin)
                            {
                                if (_progress.Data.cash < GameData.SkinPrice(skin.Rarity))
                                    _statusText = $"Need ${GameData.SkinPrice(skin.Rarity) - _progress.Data.cash} more cash.";
                                else
                                    _confirmSkin = skin;                // second click buys
                            }
                            else if (_progress.BuySkin(skin))
                            {
                                _confirmSkin = null;
                                _statusText = $"NEW OUTFIT: {skin.Name}!";
                                Sound.Play(Sfx.Unlock);
                                LoadoutChanged?.Invoke();
                                AnnounceAchievements();
                            }
                            ShowScreen(Screen.Outfits);
                        }, 15, 50, grid, owned ? s.Body : _confirmSkin == s ? Palette.Danger : ButtonColor);
                        var txt = b.GetComponentInChildren<TextMeshProUGUI>();
                        txt.color = owned ? Palette.UiText : GameData.RarityColor(s.Rarity);
                        txt.enableAutoSizing = true;
                        txt.fontSizeMin = 9;
                        txt.fontSizeMax = 15;
                    }
                    break;
                }

                case Screen.Stats:

                {
                    Label("STATS", 44, Palette.Accent, 52);
                    string Line(string name, string value) => $"{name}<pos=62%><color=#{ColorUtility.ToHtmlStringRGB(Palette.Accent)}>{value}</color>";
                    var stats = Label(string.Join("\n", new[]
                    {
                        Line("Runs", data.runs.ToString()),
                        Line("Best score", data.bestScore.ToString()),
                        Line("Longest escape", Hud.FormatTime(data.bestTime)),
                        Line("Most stars", data.bestStars.ToString()),
                        Line("Top speed", $"{Mathf.RoundToInt(data.topSpeedKmh)} km/h"),
                        Line("Distance driven", $"{data.totalDistance / 1000f:0.0} km"),
                        Line("Police wrecked", data.totalWrecks.ToString()),
                        Line("Times you lost them", data.evades.ToString()),
                        Line("Ramp jumps", $"{data.jumps}  (stunt jumps {data.stuntJumps})"),
                        Line("Things smashed", data.smashed.ToString()),
                        Line("Cash earned", $"${data.totalCashEarned}"),
                        Line("Level", $"{data.level}  ({data.xp}/{Progress.XpForLevel(data.level)} XP)"),
                        Line("Game complete", $"{_progress.CompletionPercent}%"),
                        Line("Fastest speed trap", data.speedTrapBest > 0 ? $"{data.speedTrapBest} km/h" : "-"),
                        Line("Golden gnomes", $"{data.gnomes}/{Gnomes.Total}"),
                        Line("Medals", $"{_progress.MedalCount().won}/{_progress.MedalCount().total}"),
                        Line("Daily challenges won", $"{data.dailyChallengesWon}  (streak {_progress.CurrentDailyStreak})"),
                    }), 12, Palette.UiText, 282);
                    stats.alignment = TextAlignmentOptions.TopLeft;
                    Label($"ACHIEVEMENTS  {data.achievements.Count}/{GameData.Achievements.Length}", 18, Palette.Accent, 26);
                    var list = Grid(new Vector2(113, 22), 4, Mathf.CeilToInt(GameData.Achievements.Length / 4f));
                    foreach (var a in GameData.Achievements)
                    {
                        bool got = _progress.HasAchievement(a);
                        var cell = Hud.Panel("Achievement", list, got ? Palette.CashDark : Palette.UiEmpty, Vector2.zero, Vector2.zero, Vector2.zero);
                        var t = Hud.Label(got ? $"{a.Name}" : $"{a.Description}  <color=#{ColorUtility.ToHtmlStringRGB(Palette.Accent)}>${a.Reward}</color>",
                            cell.transform, 10, got ? Palette.UiText : new Color(1, 1, 1, 0.7f), TextAlignmentOptions.Center);
                        t.rectTransform.Fill(new Vector2(6, 0), new Vector2(-6, 0));
                        t.enableAutoSizing = true;
                        t.fontSizeMin = 7;
                        t.fontSizeMax = 11;
                    }
                    break;
                }

                case Screen.Settings:
                {
                    Label("SETTINGS", 44, Palette.Accent, 52);
                    var s = GraphicsQuality.Settings;
                    // Each button applies only what it changed. (Re-applying everything re-set the display
                    // mode too, which made a fullscreen screen blink on every click - FPS, VSync, volume...)
                    void Apply(Action how)
                    {
                        s.Save();
                        how?.Invoke();
                        ShowScreen(Screen.Settings);
                    }
                    void Changed() => Apply(() => { GraphicsQuality.Apply(); Sound.ApplyVolumes(); });
                    first = MenuButton($"Quality:  {s.preset}", () =>
                    {
                        s.preset = (QualityPreset)(((int)s.preset + 1) % 4);
                        Changed();
                    }, 20, 40);
                    MenuButton($"Display:  {GraphicsQuality.Describe(s.screenMode)}", () =>
                    {
                        s.screenMode = s.screenMode switch
                        {
                            FullScreenMode.FullScreenWindow => FullScreenMode.ExclusiveFullScreen,
                            FullScreenMode.ExclusiveFullScreen => FullScreenMode.Windowed,
                            _ => FullScreenMode.FullScreenWindow,
                        };
                        Apply(GraphicsQuality.ApplyDisplay);
                    }, 20, 40);
                    string res = s.width > 0 ? $"{s.width} x {s.height}" : "Native";
                    MenuButton($"Resolution:  {res}", () =>
                    {
                        // Cycle through the monitor's resolutions, then back to native.
                        var list = UnityEngine.Screen.resolutions;
                        int idx = Array.FindIndex(list, r => r.width == s.width && r.height == s.height);
                        if (idx + 1 < list.Length && list.Length > 0)
                        {
                            s.width = list[idx + 1].width;
                            s.height = list[idx + 1].height;
                        }
                        else
                            s.width = s.height = 0;
                        Apply(GraphicsQuality.ApplyDisplay);
                    }, 20, 40);
                    var sync = Row(40);
                    MenuButton($"VSync: {(s.vsync ? "On" : "Off")}", () => { s.vsync = !s.vsync; Apply(GraphicsQuality.ApplyFrameRate); }, 17, 40, sync);
                    string fps = s.fpsLimit == 0 ? "Max" : s.fpsLimit.ToString();
                    MenuButton($"FPS: {(s.vsync ? "VSync" : fps)}", () =>
                    {
                        int i = Array.IndexOf(GraphicsQuality.FpsLimits, s.fpsLimit);
                        s.fpsLimit = GraphicsQuality.FpsLimits[(i + 1) % GraphicsQuality.FpsLimits.Length];
                        Apply(GraphicsQuality.ApplyFrameRate);
                    }, 17, 40, sync);
                    var look = Row(40);
                    MenuButton($"Blur: {(s.motionBlur ? "On" : "Off")}", () => { s.motionBlur = !s.motionBlur; Apply(GraphicsQuality.ApplyCameraAndPost); }, 17, 40, look);
                    MenuButton($"Time: {s.timeOfDay}", () =>
                    {
                        s.timeOfDay = (TimeOfDayMode)(((int)s.timeOfDay + 1) % 4);
                        FindAnyObjectByType<DayNight>()?.SetMode(s.timeOfDay);
                        Apply(null);
                    }, 17, 40, look);
                    MenuButton($"Driving:  {(s.manualDrive ? "Manual (W = gas)" : "Auto (car drives itself)")}", () => { s.manualDrive = !s.manualDrive; Apply(null); }, 17, 36);
                    var wrow = Row(36);
                    MenuButton($"Weather:  {s.weather}", () =>
                    {
                        s.weather = (WeatherMode)(((int)s.weather + 1) % System.Enum.GetValues(typeof(WeatherMode)).Length);
                        Weather.Instance?.SetMode(s.weather);
                        Apply(null);
                    }, 17, 36, wrow);
                    MenuButton("Controls...", () => ShowScreen(Screen.Controls), 17, 36, wrow);
                    VolumeRow("MASTER", () => s.masterVolume, v => s.masterVolume = v, () => Apply(Sound.ApplyVolumes));
                    VolumeRow("MUSIC", () => s.musicVolume, v => s.musicVolume = v, () => Apply(Sound.ApplyVolumes));
                    VolumeRow("EFFECTS", () => s.effectsVolume, v => s.effectsVolume = v, () => Apply(Sound.ApplyVolumes));
                    break;
                }

                case Screen.Controls:
                {
                    Label("CONTROLS", 44, Palette.Accent, 52);
                    Label(_rebinding ? "PRESS A KEY...   (ESC TO CANCEL)" : "Click a control, then press the new key.", 14, _rebinding ? Palette.Accent : Palette.UiText, 22);
                    foreach (var r in GameInput.Rebindables())
                    {
                        var control = r;
                        var b = MenuButton($"{control.Label}<pos=65%>{control.Key}", () =>
                        {
                            if (_rebinding)
                                return;
                            _rebinding = true;
                            Sound.Play(Sfx.Click);
                            ShowScreen(Screen.Controls);
                            GameInput.Rebind(control, ok =>
                            {
                                _rebinding = false;
                                _rebindEndFrame = Time.frameCount;
                                _statusText = ok ? $"{control.Label}: {control.Key}" : "Unchanged.";
                                if (_screen == Screen.Controls && isActiveAndEnabled)
                                    ShowScreen(Screen.Controls);
                            });
                        }, 15, 28);
                        b.GetComponentInChildren<TMPro.TextMeshProUGUI>().alignment = TextAlignmentOptions.Left;
                        first ??= b;
                    }
                    MenuButton("Reset to defaults", () =>
                    {
                        GameInput.ResetBindings();
                        _statusText = "Controls reset.";
                        ShowScreen(Screen.Controls);
                    }, 15, 28);
                    break;
                }

                case Screen.Wanted:
                {
                    // Your own WANTED poster, from your best runs so far.
                    var paper = new GameObject("Poster", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                    paper.transform.SetParent(_panel, false);
                    var pimg = paper.GetComponent<Image>();
                    pimg.sprite = UiSprites.RoundedBox();
                    pimg.type = Image.Type.Sliced;
                    pimg.color = Palette.Parchment;
                    paper.GetComponent<LayoutElement>().preferredHeight = 400;
                    var col = paper.AddComponent<VerticalLayoutGroup>();
                    col.padding = new RectOffset(20, 20, 14, 14);
                    col.spacing = 4;
                    col.childControlWidth = col.childControlHeight = true;
                    col.childForceExpandWidth = true;
                    col.childForceExpandHeight = false;
                    TextMeshProUGUI Ink(string text, float size, float height, Color? c = null)
                    {
                        var t = Hud.Label(text, paper.transform, size, c ?? Palette.PosterInk, TextAlignmentOptions.Center);
                        t.outlineWidth = 0f;
                        t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
                        return t;
                    }
                    Ink("WANTED", 58, 64);
                    Ink("FOR CAR THEFT, RECKLESS DRIVING\nAND EMBARRASSING THE POLICE", 11, 30);
                    var skin = _progress.Skin;
                    Ink($"\"{skin.Name.ToUpperInvariant()}\"", 22, 30, Palette.Hex("8A2E1E"));
                    Ink($"LEVEL {data.level} DRIVER IN A {_progress.Vehicle.Name.ToUpperInvariant()}", 12, 18);
                    string stars = new string('*', Mathf.Clamp(data.bestStars, 0, 12));
                    Ink(data.bestStars > 0 ? $"<color=#C98A1E>{stars}</color>  {data.bestStars} STARS" : "NO STARS YET", 18, 26);
                    Ink($"BEST SCORE  {data.bestScore}\nLONGEST ESCAPE  {Hud.FormatTime(data.bestTime)}\nPOLICE CARS WRECKED  {data.totalWrecks}\nTOP SPEED  {Mathf.RoundToInt(data.topSpeedKmh)} KM/H\nTIMES THEY LOST YOU  {data.evades}", 14, 104);
                    int bounty = Mathf.Max(1000, Mathf.RoundToInt((data.bestScore * 5 + data.totalWrecks * 250 + data.bestStars * 2000) / 500f) * 500);
                    Ink($"REWARD  ${bounty:N0}", 30, 40, Palette.Hex("8A2E1E"));
                    break;
                }

                case Screen.HowTo:
                {
                    Label("HOW TO PLAY", 40, Palette.Accent, 46);
                    string Accent(string s) => $"<color=#{ColorUtility.ToHtmlStringRGB(Palette.Accent)}>{s}</color>";
                    var text = Label(string.Join("\n", new[]
                    {
                        Accent("ESCAPE THE POLICE") + " as long as you can. Stars climb while they see you; hide for 10 s to lose them. Boxed in = BUSTED, no hearts = WASTED.",
                        Accent("KEYS") + "  A/D steer, S brake, CTRL drift, SHIFT nitro, E power, H horn, SPACE get in/out of any vehicle, ESC pause (P = photo), M map.",
                        Accent("PICK UP") + "  cash, hearts, power-up crates. " + Accent("USE") + "  ramps, gold stunt ramps, boost pads, speed cameras, green repair pads, car washes (-1 star), hideout garages (-2 stars).",
                        Accent("CHAOS") + "  ram fuel pumps, lead cops under trains, meteors, tornadoes and lightning, wreck the Chief's gold car (+1000).",
                        Accent("SIDE JOBS") + "  bank jobs (gold ring), taxi fares (yellow sign), street races (pink rival), 30 golden gnomes.",
                        Accent("SPEND") + "  cash on cars, paint and outfits. The CAR CRATE has cars with powers. TEST DRIVE any car in the garage.",
                    }), 11, Palette.UiText, 400);
                    text.alignment = TextAlignmentOptions.TopLeft;
                    text.enableAutoSizing = true;
                    text.fontSizeMin = 7;
                    text.fontSizeMax = 13;
                    text.paragraphSpacing = 8f;
                    break;
                }

                case Screen.Quests:
                    Label("QUESTS", 48, Palette.Accent, 60);
                    Label("Finish them in any run to earn cash.", 20, Palette.UiText, 30);
                    foreach (var q in data.quests)
                        Label($"- {_progress.QuestText(q)}   <color=#{ColorUtility.ToHtmlStringRGB(Palette.Accent)}>+${q.reward}</color>", 22, Palette.UiText, 44);
                    Label($"Quests completed: {data.questsCompleted}", 18, new Color(1, 1, 1, 0.6f), 30);
                    break;
            }

            if (screen != Screen.Main)
            {
                if (screen is not (Screen.Skins or Screen.Garage))
                    _status = Label(_statusText, 18, Palette.UiText, 26);
                var back = MenuButton("BACK", () => ShowScreen(screen == Screen.Controls ? Screen.Settings : Screen.Main), 22, 44);
                first ??= back;
            }
            if (keep >= 0 && keep < _built.Count)
                first = _built[keep];
            if (first != null)
                EventSystem.current?.SetSelectedGameObject(first.gameObject);
        }

        /// <summary>The buttons of the screen being shown, in the order they were made.</summary>
        readonly List<Button> _built = new();

        bool _rebinding;
        int _rebindEndFrame = -10;

        // --- Garage ---

        Button BuildGarage()
        {
            var data = _progress.Data;
            _selected ??= _progress.Vehicle;
            Label("GARAGE", 40, Palette.Accent, 46);
            CashRow(data.cash, data.bestScore);
            var tools = Row(34);
            MenuButton($"SORT: {_sort}", () => { _sort = (GarageSort)(((int)_sort + 1) % 3); ShowScreen(Screen.Garage); }, 14, 34, tools, Palette.MenuGrey);
            MenuButton($"SHOW: {_filter}", () => { _filter = (GarageFilter)(((int)_filter + 1) % 3); ShowScreen(Screen.Garage); }, 14, 34, tools, Palette.MenuGrey);

            var list = new List<VehicleDef>();
            foreach (var v in GameData.Vehicles)
            {
                if (v.MapOnly)
                    continue;     // found parked around the city instead
                bool owned = _progress.Owns(v);
                if (_filter == GarageFilter.Owned && !owned || _filter == GarageFilter.Locked && owned)
                    continue;
                list.Add(v);
            }
            list.Sort((a, b) => _sort switch
            {
                GarageSort.Speed => b.Speed.CompareTo(a.Speed),
                GarageSort.Rarity => b.Rarity != a.Rarity ? b.Rarity.CompareTo(a.Rarity) : a.Price.CompareTo(b.Price),
                _ => a.Price.CompareTo(b.Price),
            });

            Button first = null;
            var cards = Grid(new Vector2(156, 44), 3, 7);
            foreach (var v in list)
            {
                var vehicle = v;
                string state = data.vehicle == v.Id ? "EQUIPPED" : _progress.Owns(v) ? "OWNED" : v.InCrate ? "CAR CRATE" : $"${v.Price}";
                var paint = _progress.PaintFor(v) ?? v.Paint ?? (v.Model == CarKind.Police ? Palette.PoliceDark : _progress.Skin.Body);
                bool selected = _selected == v;
                var b = MenuButton($"{v.Name.ToUpperInvariant()}\n<size=75%>{state}</size>", () =>
                {
                    _selected = vehicle;
                    _confirming = null;
                    _statusText = "";
                    PreviewVehicle?.Invoke(vehicle);
                    ShowScreen(Screen.Garage);
                }, 12, 44, cards, Color.Lerp(paint, Palette.UiPanel, selected ? 0.3f : 0.62f));
                // Rarity shows as the name colour; the selected card gets a gold outline.
                b.GetComponentInChildren<TextMeshProUGUI>().color = v.Rarity == Rarity.Common ? Palette.UiText : GameData.RarityColor(v.Rarity);
                if (selected)
                {
                    var outline = b.gameObject.AddComponent<Outline>();
                    outline.effectColor = Palette.Accent;
                    outline.effectDistance = new Vector2(3, -3);
                    first = b;
                }
            }
            if (list.Count == 0)
                Label("Nothing here yet.", 16, Palette.UiText, 30);
            _status = Label(_statusText, 15, Palette.Accent, 24);
            _status.alignment = TextAlignmentOptions.Center;
            BuildDetails(_selected);
            return first;
        }

        /// <summary>The right-hand card: the selected vehicle's stats against the equipped one, and buy / equip.</summary>
        void BuildDetails(VehicleDef v)
        {
            Clear(_details);
            var equipped = _progress.Vehicle;
            var name = Label(v.Name.ToUpperInvariant(), 26, Palette.Accent, 32, _details);
            name.alignment = TextAlignmentOptions.Center;
            var rarity = Label(v.Rarity.ToString().ToUpperInvariant(), 13, GameData.RarityColor(v.Rarity), 18, _details);
            rarity.alignment = TextAlignmentOptions.Center;
            var blurb = Label(v.Blurb, 13, Palette.UiText, 52, _details);
            blurb.alignment = TextAlignmentOptions.Center;
            blurb.textWrappingMode = TextWrappingModes.Normal;

            StatBar("SPEED", v.Speed, equipped.Speed, 0.8f, 1.3f);
            StatBar("ACCEL", v.Accel, equipped.Accel, 0.75f, 1.3f);
            StatBar("HANDLING", v.Handling, equipped.Handling, 0.7f, 1.35f);
            StatBar("TOUGHNESS", v.Hearts, equipped.Hearts, 2f, 8f);
            StatBar("WEIGHT", v.Mass, equipped.Mass, 1f, 5f);
            if (v != equipped)
                Label("<color=#FFFFFF>|</color> = your current car", 10, new Color(1, 1, 1, 0.55f), 14, _details).alignment = TextAlignmentOptions.Center;
            string power = v.Ability != AbilityType.None ? $"POWER [E]: {GameData.AbilityName(v.Ability)}" : v.Bulldozer ? "WRECKS POLICE ON CONTACT" : "NO SPECIAL POWER";
            var powerLabel = Label(power.ToUpperInvariant(), 13, v.Ability != AbilityType.None ? Palette.NeonCyan : new Color(1, 1, 1, 0.6f), 22, _details);
            powerLabel.alignment = TextAlignmentOptions.Center;
            Label($"PAINT: {(_progress.FinishFor(v) ?? v.Finish).ToString().ToUpperInvariant()}   HEARTS: {v.Hearts}", 11, new Color(1, 1, 1, 0.6f), 16, _details).alignment = TextAlignmentOptions.Center;
            if (!v.MapOnly)
            {
                // Mastery: drive it and wreck police in it to earn bronze, silver and gold.
                int tier = _progress.MasteryTier(v), mxp = _progress.MasteryXpOf(v);
                string next = tier < Progress.MasteryXp.Length ? $"  {mxp}/{Progress.MasteryXp[tier]} XP" : "  MAXED";
                if (_progress.Owns(v) && Progress.Paintable(v))
                {
                    PaintRow(v);
                    SmokeRow();
                }
                var mastery = Label($"MASTERY: {(tier > 0 ? GameModes.MedalNames[tier] : "NONE")}{next}", 12, Hud.MedalColor(tier == 0 ? 0 : tier), 18, _details);
                mastery.alignment = TextAlignmentOptions.Center;
            }

            var data = _progress.Data;
            if (!_progress.Owns(v))
                MenuButton("TEST DRIVE  (30 s)", () => TestDrivePressed?.Invoke(v), 15, 30, _details, Palette.Hex("2FB8B0"), layout: true);
            if (data.vehicle == v.Id)
                MenuButton("EQUIPPED", () => { }, 22, 50, _details, Palette.MenuGrey, layout: true);
            else if (_progress.Owns(v))
                MenuButton("EQUIP", () => Buy(v), 24, 50, _details, Palette.CashGreen, layout: true, solid: true);
            else if (v.InCrate)
                MenuButton("WIN IT IN THE CAR CRATE", () => ShowScreen(Screen.Skins), 18, 50, _details, Palette.SkinPurple, layout: true);
            else if (_confirming == v)
                MenuButton($"CONFIRM: SPEND ${v.Price}?", () => Buy(v), 17, 50, _details, Palette.Danger, layout: true);
            else
            {
                bool afford = data.cash >= v.Price;
                MenuButton($"BUY  ${v.Price}", () =>
                {
                    if (_progress.Data.cash < v.Price)
                    {
                        Sound.Play(Sfx.Beep, null, 0.6f, 0.7f);
                        return;
                    }
                    _confirming = v;
                    ShowScreen(Screen.Garage);
                }, 24, 50, _details, afford ? Palette.CashGreen : Palette.MenuGrey, layout: true, solid: afford);
                var need = Label(afford ? "Click again to confirm." : $"Need ${v.Price - data.cash} more. Earn cash in runs, quests and daily rewards.",
                    11, new Color(1, 1, 1, 0.7f), 30, _details);
                need.alignment = TextAlignmentOptions.Center;
                need.textWrappingMode = TextWrappingModes.Normal;
            }
        }

        void Buy(VehicleDef v)
        {
            bool wasOwned = _progress.Owns(v);
            if (!_progress.BuyOrEquip(v))
                return;
            _confirming = null;
            if (!wasOwned)
            {
                _statusText = $"UNLOCKED: {v.Name}!";
                Sound.Play(Sfx.Unlock);
                _pop = 1f;
                AnnounceAchievements();
            }
            else
                _statusText = $"{v.Name} equipped!";
            ShowScreen(Screen.Garage);
            PreviewVehicle?.Invoke(v);
        }

        void AnnounceAchievements()
        {
            foreach (var a in _progress.CheckAchievements(null))
                _statusText += $"  ACHIEVEMENT: {a.Name} +${a.Reward}";
        }

        /// <summary>A labelled bar, 0..1 between lo and hi, with a tick at the equipped car's value.</summary>
        void StatBar(string label, float value, float compare, float lo, float hi)
        {
            var row = new GameObject("Stat", typeof(RectTransform), typeof(LayoutElement));
            row.transform.SetParent(_details, false);
            row.GetComponent<LayoutElement>().preferredHeight = 24;
            Hud.Label(label, row.transform, 12, Palette.UiText, TextAlignmentOptions.Left).rectTransform.Fill(Vector2.zero, new Vector2(-190, 0));
            var bg = Hud.Panel("Bar", row.transform, Palette.UiEmpty, Vector2.zero, Vector2.zero, Vector2.zero);
            ((RectTransform)bg.transform).Fill(new Vector2(120, 3), new Vector2(0, -3));
            float k = Mathf.Clamp01((value - lo) / (hi - lo));
            float c = Mathf.Clamp01((compare - lo) / (hi - lo));
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            fill.transform.SetParent(bg.transform, false);
            fill.sprite = UiSprites.White();
            fill.color = value > compare + 0.001f ? Palette.CashGreen : value < compare - 0.001f ? Palette.Danger : Palette.Nitro;
            fill.raycastTarget = false;
            var frt = fill.rectTransform;
            frt.anchorMin = new Vector2(0, 0);
            frt.anchorMax = new Vector2(Mathf.Max(0.04f, k), 1);
            frt.offsetMin = new Vector2(3, 3);
            frt.offsetMax = new Vector2(-1, -3);
            var tick = new GameObject("Equipped", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            tick.transform.SetParent(bg.transform, false);
            tick.sprite = UiSprites.White();
            tick.raycastTarget = false;
            var trt = tick.rectTransform;
            trt.anchorMin = new Vector2(c, 0);
            trt.anchorMax = new Vector2(c, 1);
            trt.sizeDelta = new Vector2(3, 0);
            trt.anchoredPosition = Vector2.zero;
        }

        /// <summary>Garage paint shop: a strip of colour swatches and a finish button for an owned car.</summary>
        /// <summary>Tyre smoke colour (shared by every car): a strip of eight swatches.</summary>
        void SmokeRow()
        {
            var title = Label($"TYRE SMOKE   ${Progress.SmokeCost}", 11, Palette.Accent, 16, _details);
            title.alignment = TextAlignmentOptions.Center;
            var go = new GameObject("Smoke", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(_details, false);
            var grid = go.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(34, 16);
            grid.spacing = new Vector2(4, 4);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 8;
            grid.childAlignment = TextAnchor.MiddleCenter;
            go.GetComponent<LayoutElement>().preferredHeight = 20;
            var current = _progress.SmokeTint ?? Progress.SmokeColors[0];
            foreach (var c in Progress.SmokeColors)
            {
                var colour = c;
                var sw = new GameObject("Puff", typeof(RectTransform), typeof(Image), typeof(Button));
                sw.transform.SetParent(go.transform, false);
                var img = sw.GetComponent<Image>();
                img.sprite = UiSprites.Circle();
                img.preserveAspect = true;
                img.color = colour;
                if (ColorUtility.ToHtmlStringRGB(current) == ColorUtility.ToHtmlStringRGB(colour))
                    sw.transform.localScale = Vector3.one * 1.25f;
                sw.GetComponent<Button>().onClick.AddListener(() =>
                {
                    Sound.Play(Sfx.Click);
                    if (ColorUtility.ToHtmlStringRGB(current) == ColorUtility.ToHtmlStringRGB(colour))
                        _statusText = "That's your tyre smoke already.";
                    else
                        _statusText = _progress.BuySmoke(colour) ? "New tyre smoke!" : $"Tyre smoke costs ${Progress.SmokeCost}.";
                    ShowScreen(Screen.Garage);
                });
            }
        }

        void PaintRow(VehicleDef v)
        {
            var title = Label($"PAINT SHOP   ${Progress.PaintCost} / FINISH ${Progress.FinishCost}", 11, Palette.Accent, 16, _details);
            title.alignment = TextAlignmentOptions.Center;
            var go = new GameObject("Swatches", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(_details, false);
            var grid = go.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(34, 20);
            grid.spacing = new Vector2(4, 4);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 8;
            grid.childAlignment = TextAnchor.MiddleCenter;
            go.GetComponent<LayoutElement>().preferredHeight = 46;
            var current = _progress.PaintFor(v) ?? v.Paint;
            foreach (var c in Progress.ShopColors)
            {
                var colour = c;
                var sw = new GameObject("Swatch", typeof(RectTransform), typeof(Image), typeof(Button));
                sw.transform.SetParent(go.transform, false);
                var img = sw.GetComponent<Image>();
                img.sprite = UiSprites.RoundedBox();
                img.type = Image.Type.Sliced;
                img.color = colour;
                bool on = current is { } cur && ColorUtility.ToHtmlStringRGB(cur) == ColorUtility.ToHtmlStringRGB(colour);
                if (on)
                    sw.transform.localScale = Vector3.one * 1.15f;
                sw.GetComponent<Button>().onClick.AddListener(() =>
                {
                    Sound.Play(Sfx.Click);
                    if (_progress.BuyPaint(v, colour))
                    {
                        _statusText = $"{v.Name} repainted!";
                        Sound.Play(Sfx.Repair);
                        PreviewVehicle?.Invoke(v);
                    }
                    else
                        _statusText = $"A paint job costs ${Progress.PaintCost}.";
                    ShowScreen(Screen.Garage);
                });
            }
            var finish = _progress.FinishFor(v) ?? v.Finish;
            var next = (PaintFinish)(((int)finish + 1) % Enum.GetValues(typeof(PaintFinish)).Length);
            MenuButton($"FINISH: {finish.ToString().ToUpperInvariant()}  >  {next.ToString().ToUpperInvariant()}  (${Progress.FinishCost})", () =>
            {
                if (_progress.BuyFinish(v, next))
                {
                    _statusText = $"{v.Name}: {next} finish!";
                    Sound.Play(Sfx.Repair);
                    PreviewVehicle?.Invoke(v);
                }
                else
                    _statusText = $"A new finish costs ${Progress.FinishCost}.";
                ShowScreen(Screen.Garage);
            }, 12, 28, _details, Palette.Hex("9A5BD1"), layout: true);
        }

        /// <summary>Seven dots for the daily-reward week: filled for days claimed, a ring on today's.</summary>
        static void StreakDots(Transform parent, int claimed, int today)
        {
            for (int d = 1; d <= GameData.DailyRewards.Length; d++)
            {
                bool got = d <= claimed, now = d == today;
                var dot = Hud.Panel("Day", parent, got ? Palette.Accent : now ? Palette.White : new Color(1f, 1f, 1f, 0.25f),
                    new Vector2(1, 0.5f), new Vector2(-142 + (d - 1) * 19, -7), new Vector2(14, 14));
                dot.GetComponent<Image>().sprite = UiSprites.Circle();
                dot.GetComponent<Image>().type = Image.Type.Simple;
                if (d == GameData.DailyRewards.Length)
                    dot.transform.localScale = Vector3.one * 1.25f;          // day 7: the big one
            }
        }

        // --- Home screen ---

        /// <summary>An empty rect placed by anchor + bottom-left offset + size, optionally stacking its children.</summary>
        RectTransform Holder(RectTransform parent, Vector2 anchor, Vector2 pos, Vector2 size, bool vertical = false, float spacing = 10f)
        {
            var go = new GameObject("Holder", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            if (vertical)
            {
                var v = go.AddComponent<VerticalLayoutGroup>();
                v.spacing = spacing;
                v.childControlHeight = v.childControlWidth = true;
                v.childForceExpandHeight = false;
                v.childForceExpandWidth = true;
            }
            return rt;
        }

        /// <summary>A button that fills its holder.</summary>
        Button FillButton(string text, Action click, float size, Color color, RectTransform holder)
        {
            var b = MenuButton(text, click, size, 0f, holder, color, solid: true);
            var rt = (RectTransform)b.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return b;
        }

        /// <summary>
        /// The home screen: big title, the player panel (cash, level, progress) top-right,
        /// a navigation column on the left, the showroom car in the middle, and a huge
        /// PLAY NOW with the daily reward and the daily challenge either side of it.
        /// </summary>
        Button BuildHome()
        {
            var data = _progress.Data;
            // Background: the city fly-over, darkened on the left behind the menu and along the bottom.
            var shade = new GameObject("Shade", typeof(RectTransform), typeof(RawImage));
            shade.transform.SetParent(_home, false);
            ((RectTransform)shade.transform).Fill();
            var shadeImg = shade.GetComponent<RawImage>();
            shadeImg.texture = SideShade();
            shadeImg.raycastTarget = false;

            // The logo: big, tilted, with a hard drop shadow and a yellow ribbon.
            foreach (var (offset, color) in new[] { (new Vector2(7, -7), new Color(0, 0, 0, 0.55f)), (Vector2.zero, Palette.Accent) })
            {
                var logo = Hud.Label("ESCAPE", _home, 132, color, TextAlignmentOptions.TopLeft);
                logo.outlineWidth = offset == Vector2.zero ? 0.25f : 0f;
                logo.outlineColor = Palette.UiOutline;
                Place(logo.rectTransform, new Vector2(0, 1), new Vector2(56 + offset.x, -34 + offset.y), new Vector2(700, 150));
                logo.rectTransform.localRotation = Quaternion.Euler(0, 0, 4f);
            }
            var ribbon = Hud.Panel("Ribbon", _home, Palette.Accent, new Vector2(0, 1), new Vector2(72, -180), new Vector2(300, 38));
            ribbon.transform.localRotation = Quaternion.Euler(0, 0, 4f);
            Hud.Label("POLICE CHASE", ribbon.transform, 22, Palette.UiOutline, TextAlignmentOptions.Center).rectTransform.Fill();

            // The menu list: wide bars with a coloured stripe that slide out when you point at them.
            var items = new (string label, string note, Color accent, Action click)[]
            {
                ("MODES", GameModes.All.Length + " WAYS TO PLAY", Palette.Hex("2FB8B0"), () => ShowScreen(Screen.Modes)),
                ("GARAGE", OwnedCount() + (OwnedCount() == 1 ? " CAR" : " CARS"), Palette.Hex("3C7FE0"), () => ShowScreen(Screen.Garage)),
                ("CAR CRATE", "$" + GameData.SpinCost + (data.freeSpins > 0 ? "  FREE x" + data.freeSpins : ""), Palette.Hex("9A5BD1"), () => ShowScreen(Screen.Skins)),
                ("OUTFITS", data.ownedSkins.Count + "/" + GameData.Skins.Length, Palette.Hex("E86BA8"), () => ShowScreen(Screen.Outfits)),
                ("QUESTS", data.quests.Count + " ACTIVE", Palette.Hex("F2C230"), () => ShowScreen(Screen.Quests)),
                ("STATS", _progress.CompletionPercent + "% DONE", Palette.Hex("8A93A6"), () => ShowScreen(Screen.Stats)),
                ("WANTED", "YOUR POSTER", Palette.Hex("C98A3C"), () => ShowScreen(Screen.Wanted)),
                ("HOW TO PLAY", "", Palette.Hex("2FBF71"), () => ShowScreen(Screen.HowTo)),
                ("SETTINGS", "", Palette.Hex("8A93A6"), () => ShowScreen(Screen.Settings)),
                ("QUIT", "", Palette.Hex("E0503C"), () => QuitPressed?.Invoke()),
            };
            for (int i = 0; i < items.Length; i++)
                ListButton(items[i].label, items[i].note, items[i].accent, items[i].click, new Vector2(56, -228 - i * 44), new Vector2(380, 39));

            // Top-right: cash and level chips, the daily reward, today's challenge.
            Chip(new Vector2(-440, -24), new Vector2(196, 48), Palette.CashGreen, "$", data.cash.ToString());
            var lvl = Hud.Panel("Level", _home, PanelColor, new Vector2(1, 1), new Vector2(-234, -24), new Vector2(210, 48));
            Place(Hud.Label("LVL " + data.level, lvl.transform, 18, Palette.Accent, TextAlignmentOptions.Left).rectTransform, new Vector2(0, 1), new Vector2(12, -6), new Vector2(90, 24));
            var xp = Hud.Panel("Xp", lvl.transform, Palette.UiEmpty, new Vector2(0, 0), new Vector2(12, 9), new Vector2(186, 9));
            Hud.Panel("Fill", xp.transform, Palette.Nitro, new Vector2(0, 0), Vector2.zero, new Vector2(186f * _progress.LevelProgress, 9));
            Place(Hud.Label(_progress.CompletionPercent + "%", lvl.transform, 12, new Color(1, 1, 1, 0.6f), TextAlignmentOptions.Right).rectTransform, new Vector2(1, 1), new Vector2(-70, -8), new Vector2(60, 20));

            var daily = DailyChallenge.For(DateTime.Now);
            bool done = _progress.DailyChallengeDone(daily);
            var dc = Card(new Vector2(-440, -86), new Vector2(416, 86), done ? Palette.MenuGrey : Palette.Hex("E2483C"), () => DailyChallengePressed?.Invoke());
            Place(Hud.Label(done ? "DAILY CHALLENGE  DONE  (STREAK " + _progress.CurrentDailyStreak + ")" : "DAILY CHALLENGE   $" + _progress.DailyChallengeReward(daily),
                dc.transform, 18, done ? Palette.UiText : Palette.Accent, TextAlignmentOptions.Left).rectTransform, new Vector2(0, 1), new Vector2(20, -10), new Vector2(390, 26));
            var dd = Hud.Label(daily.Describe(), dc.transform, 12, new Color(1, 1, 1, 0.8f), TextAlignmentOptions.TopLeft);
            dd.enableAutoSizing = true;
            dd.fontSizeMin = 9;
            dd.fontSizeMax = 12;
            Place(dd.rectTransform, new Vector2(0, 1), new Vector2(20, -40), new Vector2(386, 40));
            // The weekly challenge: harder, always with a twist, a big payout and a free crate.
            var weekly = DailyChallenge.ForWeek(DateTime.Now);
            bool weekDone = _progress.DailyChallengeDone(weekly);
            var wc = Card(new Vector2(-440, -180), new Vector2(416, 56), weekDone ? Palette.MenuGrey : Palette.Hex("8E5CD8"), () => WeeklyChallengePressed?.Invoke());
            Place(Hud.Label(weekDone ? "WEEKLY CHALLENGE  DONE - BACK NEXT WEEK" : $"WEEKLY CHALLENGE   ${DailyChallenge.WeeklyReward} + CRATE",
                wc.transform, 14, weekDone ? Palette.UiText : Palette.Accent, TextAlignmentOptions.Left).rectTransform, new Vector2(0, 1), new Vector2(20, -8), new Vector2(390, 22));
            var wd = Hud.Label(weekly.Describe(), wc.transform, 11, new Color(1, 1, 1, 0.8f), TextAlignmentOptions.TopLeft);
            wd.enableAutoSizing = true;
            wd.fontSizeMin = 8;
            wd.fontSizeMax = 11;
            Place(wd.rectTransform, new Vector2(0, 1), new Vector2(20, -30), new Vector2(386, 22));
            if (_progress.DailyAvailable)
            {
                var claim = Card(new Vector2(-440, -244), new Vector2(416, 44), Palette.Hex("D89A1E"), () =>
                {
                    int got = _progress.ClaimDaily();
                    Sound.Play(Sfx.Unlock);
                    _statusText = "+$" + got + "! Come back tomorrow for day " + (_progress.Data.dailyStreak % GameData.DailyRewards.Length + 1) + ".";
                    ShowScreen(Screen.Main);
                }, pulse: 0.015f);
                var cl = Hud.Label("CLAIM DAY " + _progress.NextDailyDay + ":  $" + _progress.NextDailyReward, claim.transform, 15, Palette.UiText, TextAlignmentOptions.Left);
                cl.rectTransform.Fill(new Vector2(18, 0), new Vector2(-150, 0));
                StreakDots(claim.transform, _progress.NextDailyDay - 1, _progress.NextDailyDay);
            }
            else
            {
                // Already claimed: the week so far, and tomorrow's prize.
                var claimedCard = Hud.Panel("DailyDone", _home, PanelColor, new Vector2(1, 1), new Vector2(-440, -244), new Vector2(416, 44));
                int next = _progress.Data.dailyStreak % GameData.DailyRewards.Length;
                var dl = Hud.Label("TOMORROW: $" + GameData.DailyRewards[next], claimedCard.transform, 13, new Color(1, 1, 1, 0.75f), TextAlignmentOptions.Left);
                dl.rectTransform.Fill(new Vector2(18, 0), new Vector2(-150, 0));
                StreakDots(claimedCard.transform, _progress.Data.dailyStreak, 0);
            }

            // Bottom-right: your ride (a rendered picture of the equipped car) and the big PLAY NOW.
            var ride = Hud.Panel("Ride", _home, PanelColor, new Vector2(1, 0), new Vector2(-440, 64), new Vector2(416, 360));
            Place(Hud.Label("YOUR RIDE", ride.transform, 16, new Color(1, 1, 1, 0.6f), TextAlignmentOptions.Left).rectTransform, new Vector2(0, 1), new Vector2(18, -12), new Vector2(200, 22));
            var pic = new GameObject("Car", typeof(RectTransform), typeof(RawImage));
            pic.transform.SetParent(ride.transform, false);
            var raw = pic.GetComponent<RawImage>();
            raw.texture = VehicleThumbnails.Get(_progress.Vehicle, _progress.PaintFor(_progress.Vehicle), _progress.FinishFor(_progress.Vehicle));
            raw.raycastTarget = false;
            Hud.Place((RectTransform)pic.transform, new Vector2(0.5f, 1), new Vector2(-105, -24), new Vector2(210, 170));
            var carName = Hud.Label(_progress.Vehicle.Name.ToUpperInvariant(), ride.transform, 24, Palette.UiText, TextAlignmentOptions.Center);
            Place(carName.rectTransform, new Vector2(0, 1), new Vector2(10, -196), new Vector2(396, 30));
            string power = _progress.Vehicle.Ability != AbilityType.None ? "POWER: " + GameData.AbilityName(_progress.Vehicle.Ability) + "   -   " : "";
            var sub = Hud.Label(power + "OUTFIT: " + _progress.Skin.Name.ToUpperInvariant(), ride.transform, 12, Palette.Nitro, TextAlignmentOptions.Center);
            Place(sub.rectTransform, new Vector2(0, 1), new Vector2(10, -226), new Vector2(396, 20));
            var playHolder = Holder((RectTransform)ride.transform, new Vector2(0.5f, 0), new Vector2(-188, 16), new Vector2(376, 92));
            var play = FillButton("PLAY NOW", () => PlayPressed?.Invoke(), 52, Palette.CashGreen, playHolder);
            var fx = play.gameObject.AddComponent<UiHover>();
            fx.Slide = Vector2.zero;
            fx.Grow = 0.05f;
            fx.Pulse = 0.018f;

            _status = Hud.Label(_statusText, _home, 16, Palette.Accent, TextAlignmentOptions.Center);
            Place(_status.rectTransform, new Vector2(0.5f, 0), new Vector2(-300, 34), new Vector2(600, 26));
            var help = Hud.Label("A/D STEER   S BRAKE   CTRL DRIFT   SHIFT NITRO   E POWER   H HORN   R RADIO   SPACE GET IN/OUT   ESC PAUSE", _home, 11, new Color(1, 1, 1, 0.45f), TextAlignmentOptions.Left);
            Place(help.rectTransform, new Vector2(0, 0), new Vector2(56, 14), new Vector2(900, 20));
            return play;
        }

        int OwnedCount()
        {
            int n = 0;
            foreach (var v in GameData.Vehicles)
                if (!v.MapOnly && _progress.Owns(v))
                    n++;
            return n;
        }

        static Texture2D _sideShade;

        /// <summary>Dark on the left (behind the menu) fading to clear by the middle, plus a darker bottom edge.</summary>
        static Texture2D SideShade()
        {
            if (_sideShade != null)
                return _sideShade;
            const int w = 128, h = 64;
            _sideShade = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "MenuShade" };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float left = Mathf.Clamp01(1f - x / (w * 0.55f));
                float bottom = Mathf.Clamp01(1f - y / (h * 0.25f));
                float a = Mathf.Max(0.82f * left * left * (3f - 2f * left), 0.6f * bottom) + 0.12f;
                px[y * w + x] = new Color32(8, 10, 20, (byte)(255 * Mathf.Clamp01(a)));
            }
            _sideShade.SetPixels32(px);
            _sideShade.Apply();
            return _sideShade;
        }

        /// <summary>One entry of the home menu list: a dark bar, coloured stripe, big label, small note on the right.</summary>
        void ListButton(string label, string note, Color accent, Action click, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_home, false);
            Place((RectTransform)go.transform, new Vector2(0, 1), pos, size);
            var bg = go.GetComponent<Image>();
            bg.sprite = UiSprites.RoundedBox();
            bg.type = Image.Type.Sliced;
            var button = go.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                Sound.Play(Sfx.Click);
                click();
            });
            var stripe = Hud.Panel("Stripe", go.transform, accent, new Vector2(0, 0.5f), new Vector2(0, -size.y / 2), new Vector2(8, size.y));
            var text = Hud.Label(label, go.transform, 24, Palette.UiText, TextAlignmentOptions.Left);
            text.rectTransform.Fill(new Vector2(24, 0), Vector2.zero);
            if (!string.IsNullOrEmpty(note))
            {
                var small = Hud.Label(note, go.transform, 12, new Color(accent.r, accent.g, accent.b, 0.9f), TextAlignmentOptions.Right);
                small.rectTransform.Fill(Vector2.zero, new Vector2(-14, 0));
            }
            var fx = go.AddComponent<UiHover>();
            fx.Accent = stripe.GetComponent<Image>();
            fx.Background = bg;
            fx.BackgroundNormal = new Color(0.06f, 0.07f, 0.12f, 0.62f);
            fx.BackgroundHot = Color.Lerp(new Color(0.06f, 0.07f, 0.12f, 0.9f), accent, 0.35f);
            bg.color = fx.BackgroundNormal;
        }

        /// <summary>A clickable card anchored top/bottom-right with a coloured stripe on the left.</summary>
        GameObject Card(Vector2 pos, Vector2 size, Color accent, Action click, float pulse = 0f)
        {
            var go = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_home, false);
            Place((RectTransform)go.transform, new Vector2(1, 1), pos, size);
            var bg = go.GetComponent<Image>();
            bg.sprite = UiSprites.RoundedBox();
            bg.type = Image.Type.Sliced;
            var button = go.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                Sound.Play(Sfx.Click);
                click();
            });
            var stripe = Hud.Panel("Stripe", go.transform, accent, new Vector2(0, 0.5f), new Vector2(0, -size.y / 2), new Vector2(8, size.y));
            var fx = go.AddComponent<UiHover>();
            fx.Slide = new Vector2(-6f, 0f);
            fx.Grow = 0.02f;
            fx.Pulse = pulse;
            fx.Accent = stripe.GetComponent<Image>();
            fx.Background = bg;
            fx.BackgroundNormal = new Color(0.06f, 0.07f, 0.12f, 0.8f);
            fx.BackgroundHot = Color.Lerp(new Color(0.06f, 0.07f, 0.12f, 0.92f), accent, 0.3f);
            bg.color = fx.BackgroundNormal;
            return go;
        }

        /// <summary>A small currency chip top-right: coloured icon box, value.</summary>
        void Chip(Vector2 pos, Vector2 size, Color iconColor, string icon, string value)
        {
            var chip = Hud.Panel("Chip", _home, PanelColor, new Vector2(1, 1), pos, size);
            var box = Hud.Panel("Icon", chip.transform, iconColor, new Vector2(0, 0.5f), new Vector2(6, -18), new Vector2(36, 36));
            Hud.Label(icon, box.transform, 22, Palette.UiText, TextAlignmentOptions.Center).rectTransform.Fill();
            Hud.Label(value, chip.transform, 24, Palette.UiText, TextAlignmentOptions.Right).rectTransform.Fill(new Vector2(48, 0), new Vector2(-12, 0));
        }



        /// <summary>Same rule as the HUD: pos is the bottom-left corner, or the top-left for top-anchored rects.</summary>
        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size) => Hud.Place(rt, anchor, pos, size);

        /// <summary>A crate car as a reel card: its name, its power, its rarity and a rendered picture.</summary>
        static CrateItem CrateItemFor(VehicleDef v) => new()
        {
            Name = v.Name,
            Sub = "POWER [E]: " + GameData.AbilityName(v.Ability) + "  -  " + v.Blurb,
            Rarity = v.Rarity,
            Icon = VehicleThumbnails.Get(v),
            Color = v.Paint ?? Palette.Player,
        };

        // --- Widgets ---

        static void Clear(RectTransform rt)
        {
            foreach (Transform child in rt)
                Destroy(child.gameObject);
        }

        /// <summary>"- MUSIC 50% +": steps of 10%.</summary>
        void VolumeRow(string name, Func<float> get, Action<float> set, Action changed)
        {
            var row = Row(40);
            MenuButton("-", () => { set(Mathf.Clamp01(Mathf.Round(get() * 10f - 1f) / 10f)); changed(); }, 22, 40, row, Palette.MenuGrey);
            var label = Hud.Panel("Volume", row, Palette.UiPanel, Vector2.zero, Vector2.zero, Vector2.zero);
            label.AddComponent<LayoutElement>().flexibleWidth = 3;
            Hud.Label($"{name}  {Mathf.RoundToInt(get() * 100f)}%", label.transform, 16, Palette.UiText, TextAlignmentOptions.Center).rectTransform.Fill();
            MenuButton("+", () => { set(Mathf.Clamp01(Mathf.Round(get() * 10f + 1f) / 10f)); changed(); }, 22, 40, row, Palette.MenuGrey);
        }

        TextMeshProUGUI Label(string text, float size, Color color, float height, RectTransform parent = null)
        {
            var t = new GameObject("Label").AddComponent<TextMeshProUGUI>();
            t.transform.SetParent(parent != null ? parent : _panel, false);
            t.text = text;
            t.fontSize = size;
            t.color = color;
            if (Hud.Font != null)
                t.font = Hud.Font;
            t.alignment = TextAlignmentOptions.Left;
            t.raycastTarget = false;
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return t;
        }

        /// <summary>A grid of cells, columns wide and rows deep.</summary>
        RectTransform Grid(Vector2 cell, int columns, int rows)
        {
            var go = new GameObject("Grid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(_panel, false);
            var grid = go.GetComponent<GridLayoutGroup>();
            grid.cellSize = cell;
            grid.spacing = new Vector2(8, 8);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columns;
            go.GetComponent<LayoutElement>().preferredHeight = rows * (cell.y + 8);
            return (RectTransform)go.transform;
        }

        /// <summary>A horizontal row that shares its width equally between its buttons.</summary>
        RectTransform Row(float height)
        {
            var go = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(_panel, false);
            var row = go.GetComponent<HorizontalLayoutGroup>();
            row.spacing = 10;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = true;
            go.GetComponent<LayoutElement>().preferredHeight = height;
            return (RectTransform)go.transform;
        }

        /// <summary>The HUD-style cash box (green $ panel) plus the best score.</summary>
        void CashRow(int cash, int best)
        {
            var row = Row(46);
            var cashBox = Hud.Panel("Cash", row, Palette.UiPanel, Vector2.zero, Vector2.zero, Vector2.zero);
            var dollar = Hud.Panel("Dollar", cashBox.transform, Palette.CashGreen, new Vector2(0, 0.5f), new Vector2(5, -18), new Vector2(42, 36));
            Hud.Label("$", dollar.transform, 24, Palette.UiText, TextAlignmentOptions.Center).rectTransform.Fill();
            Hud.Label(cash.ToString(), cashBox.transform, 24, Palette.UiText, TextAlignmentOptions.Right).rectTransform.Fill(new Vector2(52, 0), new Vector2(-12, 0));
            var bestBox = Hud.Panel("Best", row, Palette.UiPanel, Vector2.zero, Vector2.zero, Vector2.zero);
            Hud.Label("BEST", bestBox.transform, 14, Palette.Accent, TextAlignmentOptions.Left).rectTransform.Fill(new Vector2(12, 0), Vector2.zero);
            Hud.Label(best.ToString(), bestBox.transform, 24, Palette.UiText, TextAlignmentOptions.Right).rectTransform.Fill(new Vector2(60, 0), new Vector2(-12, 0));
        }

        /// <summary>Player level with an XP bar, and how much of the game is complete.</summary>
        void LevelRow()
        {
            var data = _progress.Data;
            var row = Row(26);
            var box = Hud.Panel("Level", row, Palette.UiPanel, Vector2.zero, Vector2.zero, Vector2.zero);
            Hud.Label($"LVL {data.level}", box.transform, 14, Palette.Accent, TextAlignmentOptions.Left).rectTransform.Fill(new Vector2(10, 0), Vector2.zero);
            // Just the bar here (the exact XP is on the Stats screen), so nothing overlaps it.
            const float barWidth = 136f;
            var barBg = Hud.Panel("XpBar", box.transform, Palette.UiEmpty, new Vector2(0, 0.5f), new Vector2(84, -5), new Vector2(barWidth, 10));
            var fill = Hud.Panel("XpFill", barBg.transform, Palette.Nitro, new Vector2(0, 0.5f), new Vector2(0, -5), new Vector2(barWidth * _progress.LevelProgress, 10));
            fill.GetComponent<Image>().raycastTarget = false;
            var done = Hud.Panel("Complete", row, Palette.UiPanel, Vector2.zero, Vector2.zero, Vector2.zero);
            Hud.Label($"COMPLETE  {_progress.CompletionPercent}%", done.transform, 14, Palette.UiText, TextAlignmentOptions.Center).rectTransform.Fill();
        }

        Button MenuButton(string text, Action onClick, float size = 26, float height = 52,
            Transform parent = null, Color? color = null, bool layout = false, bool solid = false)
        {
            var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent ?? _panel, false);
            var img = go.GetComponent<Image>();
            img.sprite = UiSprites.RoundedBox();
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            var button = go.GetComponent<Button>();
            var baseColor = color ?? ButtonColor;
            // The lobby style: a dark bar with a stripe in the button's colour (solid = a filled
            // colour button, for the big calls to action).
            var normal = solid ? baseColor : Color.Lerp(new Color(0.07f, 0.08f, 0.13f, 0.88f), baseColor, 0.18f);
            button.colors = new ColorBlock
            {
                normalColor = normal,
                highlightedColor = solid ? Color.Lerp(baseColor, Color.white, 0.22f) : Color.Lerp(normal, baseColor, 0.55f),
                selectedColor = solid ? Color.Lerp(baseColor, Color.white, 0.15f) : Color.Lerp(normal, baseColor, 0.7f),
                pressedColor = Palette.Accent,
                disabledColor = new Color(0.3f, 0.3f, 0.3f, 0.5f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f,
            };
            button.onClick.AddListener(() =>
            {
                Sound.Play(Sfx.Click);
                onClick();
            });
            if (parent == null || layout)
                go.AddComponent<LayoutElement>().preferredHeight = height;
            if (!solid)
            {
                var stripe = Hud.Panel("Stripe", go.transform, baseColor, new Vector2(0, 0.5f), new Vector2(0, -2000), new Vector2(7, 4000));
                var srt = (RectTransform)stripe.transform;
                srt.anchorMin = new Vector2(0, 0);
                srt.anchorMax = new Vector2(0, 1);
                srt.offsetMin = new Vector2(0, 2);
                srt.offsetMax = new Vector2(7, -2);
            }
            var juice = go.AddComponent<UiHover>();
            juice.Slide = Vector2.zero;                     // inside layout groups only the scale moves
            juice.Grow = 0.03f;

            var t = new GameObject("Text").AddComponent<TextMeshProUGUI>();
            t.transform.SetParent(go.transform, false);
            t.text = text;
            t.fontSize = size;
            if (Hud.Font != null)
                t.font = Hud.Font;
            t.color = Palette.UiText;
            t.alignment = TextAlignmentOptions.Center;
            t.outlineWidth = 0.18f;
            t.outlineColor = Palette.UiOutline;
            t.raycastTarget = false;
            var rt = t.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(8, 2);
            rt.offsetMax = new Vector2(-8, -2);
            _built.Add(button);
            return button;
        }
    }
}
