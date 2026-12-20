using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Escape
{
    /// <summary>
    /// The in-run HUD, pause overlay and "WANTED" game-over poster, styled after
    /// Escape Road: chunky pixel font, rounded boxed panels, hearts top-left, two rows
    /// of stars top-centre, cash and score top-right, a vertical nitro gauge and a
    /// [SPACE] action button. Built in code as a uGUI Canvas; colours from Palette.
    /// </summary>
    public class Hud : MonoBehaviour
    {
        const int MaxStars = 10;
        const int MaxHeartIcons = 6;

        static TMP_FontAsset _font;
        /// <summary>The game's pixel font (Silkscreen, SIL OFL), or TMP's default if missing.</summary>
        public static TMP_FontAsset Font => _font != null ? _font : _font = Resources.Load<TMP_FontAsset>("Fonts/Silkscreen SDF");

        GameObject _runUi;
        public Minimap Minimap { get; private set; }
        TextMeshProUGUI _cash, _score, _time, _speed, _actionLabel;
        Image[] _stars, _hearts, _heartFills;
        GameObject _bustBox, _nitroBox, _actionButton, _speedBox;
        Image _bustFill, _nitroFill;

        GameObject _pause, _poster;
        TextMeshProUGUI _starsExtra;
        readonly List<(RectTransform root, RectTransform arrow, TextMeshProUGUI label)> _markers = new();
        GameObject _questPanel;
        readonly List<(TextMeshProUGUI text, Image fill)> _questRows = new();
        RectTransform _toast;
        TextMeshProUGUI _toastText;
        float _toastTime = -10f;
        const float ToastDuration = 2.6f;
        TextMeshProUGUI _posterStamp, _posterBody, _posterGrade;
        Image[] _posterStars;

        public void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();             // for the game-over buttons

            _runUi = Stretch("RunUI", transform);

            // Top-left: pause box and hearts.
            var pauseBox = Panel("PauseBox", _runUi.transform, Palette.UiPanel, new Vector2(0, 1), new Vector2(16, -16), new Vector2(52, 52));
            Label("II", pauseBox.transform, 26, Palette.UiText, TextAlignmentOptions.Center).rectTransform.Fill();
            // The pause box is a button too: click it for the pause / home menu.
            pauseBox.GetComponent<Image>().raycastTarget = true;
            var pauseButton = pauseBox.AddComponent<Button>();
            pauseButton.navigation = new Navigation { mode = Navigation.Mode.None };
            pauseButton.onClick.AddListener(() => { Sound.Play(Sfx.Click); PausePressed?.Invoke(); });
            var heartSprite = UiSprites.Heart();
            _hearts = new Image[MaxHeartIcons];
            _heartFills = new Image[MaxHeartIcons];
            for (int i = 0; i < MaxHeartIcons; i++)
            {
                // An empty heart with a red fill on top that drains left to right as the car is damaged.
                _hearts[i] = Icon(heartSprite, _runUi.transform, new Vector2(0, 1), new Vector2(80 + i * 34, -26), new Vector2(30, 28));
                _hearts[i].color = Palette.UiEmpty;
                _heartFills[i] = Icon(heartSprite, _hearts[i].transform, new Vector2(0.5f, 0.5f), new Vector2(-15, -14), new Vector2(30, 28));
                _heartFills[i].type = Image.Type.Filled;
                _heartFills[i].fillMethod = Image.FillMethod.Horizontal;
                _heartFills[i].color = Palette.HeartRed;
            }

            // Top-centre: wanted stars, two rows of five.
            var star = UiSprites.Star();
            _stars = new Image[MaxStars];
            for (int i = 0; i < MaxStars; i++)
            {
                int row = i / 5, col = i % 5;
                _stars[i] = Icon(star, _runUi.transform, new Vector2(0.5f, 1), new Vector2(-100 + col * 40 - 17, -14 - row * 38), new Vector2(34, 34));
            }

            // Top-right: cash and score panels.
            var cashPanel = Panel("Cash", _runUi.transform, Palette.UiPanel, new Vector2(1, 1), new Vector2(-16 - 230, -16), new Vector2(230, 46));
            var dollar = Panel("Dollar", cashPanel.transform, Palette.CashGreen, new Vector2(0, 0.5f), new Vector2(5, -18), new Vector2(42, 36));
            Label("$", dollar.transform, 26, Palette.UiText, TextAlignmentOptions.Center).rectTransform.Fill();
            _cash = Label("0", cashPanel.transform, 26, Palette.UiText, TextAlignmentOptions.Right);
            _cash.rectTransform.Fill(new Vector2(52, 0), new Vector2(-14, 0));
            var scorePanel = Panel("Score", _runUi.transform, Palette.UiPanel, new Vector2(1, 1), new Vector2(-16 - 230, -70), new Vector2(230, 46));
            Label("SCORE", scorePanel.transform, 16, Palette.Accent, TextAlignmentOptions.Left).rectTransform.Fill(new Vector2(14, 0), Vector2.zero);
            _score = Label("0", scorePanel.transform, 26, Palette.UiText, TextAlignmentOptions.Right);
            _score.rectTransform.Fill(new Vector2(90, 0), new Vector2(-14, 0));
            _time = Label("0:00", _runUi.transform, 18, new Color(1, 1, 1, 0.85f), TextAlignmentOptions.Right);
            Place(_time.rectTransform, new Vector2(1, 1), new Vector2(-16 - 230, -124), new Vector2(230, 26));
            _combo = Label("", _runUi.transform, 18, Palette.Accent, TextAlignmentOptions.Left);
            Place(_combo.rectTransform, new Vector2(1, 1), new Vector2(-16 - 230, -124), new Vector2(150, 26));

            // Right edge: vertical nitro gauge.
            _nitroBox = Panel("Nitro", _runUi.transform, Palette.UiPanel, new Vector2(1, 0.5f), new Vector2(-16 - 34, -110), new Vector2(34, 220));
            _nitroFill = Bar(_nitroBox.transform, Palette.Nitro, vertical: true);
            // Labelled underneath, and it pulses when full.
            var n = Label("NITRO", _nitroBox.transform, 11, Palette.Nitro, TextAlignmentOptions.Center);
            Place(n.rectTransform, new Vector2(0.5f, 0), new Vector2(-30, -24), new Vector2(60, 20));

            // Bottom-right: the [SPACE] action button (get out / get in).
            _actionButton = Panel("Action", _runUi.transform, Palette.UiPanel, new Vector2(1, 0), new Vector2(-16 - 190, 16), new Vector2(190, 70));
            var key = Label("[SPACE]", _actionButton.transform, 13, new Color(1, 1, 1, 0.65f), TextAlignmentOptions.Top);
            key.rectTransform.Fill(new Vector2(4, 4), new Vector2(-4, -6));
            _actionLabel = Label("EXIT", _actionButton.transform, 20, Palette.Accent, TextAlignmentOptions.Center);
            _actionLabel.rectTransform.Fill(new Vector2(6, 6), new Vector2(-6, -24));       // below the [SPACE] key label
            _actionLabel.enableAutoSizing = true;
            _actionLabel.fontSizeMin = 9;
            _actionLabel.fontSizeMax = 20;

            // Bottom-left: speed.
            var speedBox = Panel("Speed", _runUi.transform, Palette.UiPanel, new Vector2(0, 0), new Vector2(16, 252), new Vector2(186, 42));   // above the minimap
            _speed = Label("0 KM/H", speedBox.transform, 22, Palette.UiText, TextAlignmentOptions.Center);
            _speed.rectTransform.Fill(new Vector2(8, 0), new Vector2(-8, 0));
            _speedBox = speedBox;

            // Bottom-centre: the busted meter.
            _bustBox = Stretch("Bust", _runUi.transform);
            var bustLabel = Label("BUSTED!", _bustBox.transform, 24, Palette.Danger, TextAlignmentOptions.Bottom);
            Place(bustLabel.rectTransform, new Vector2(0.5f, 0), new Vector2(-180, 96), new Vector2(360, 34));
            var bustBar = Panel("BustBar", _bustBox.transform, Palette.UiPanel, new Vector2(0.5f, 0), new Vector2(-170, 66), new Vector2(340, 26));
            _bustFill = Bar(bustBar.transform, Palette.Danger, vertical: false);

            BuildExtras();
            BuildAbilityAndRadio();
            BuildDriftAndMode();
            Minimap = gameObject.AddComponent<Minimap>();
            Minimap.Build(_runUi.transform, transform);
            BuildPause();
            BuildPoster();
            HideAll();
        }

        // --- Updates ---

        /// <summary>nitro is null on foot; action is "" (hidden), "EXIT" or "GET IN …".</summary>
        public void UpdateRun(float time, int score, int cash, int wanted, float bustRatio, int speedKmh,
            float? nitro, string action, float hearts, int maxHearts, int gear = 0)
        {
            _cash.text = cash.ToString();
            _score.text = score.ToString();
            _time.text = FormatTime(time);
            // Redline: past 250 km/h the readout turns red and throbs.
            bool redline = speedKmh > 250;
            _speed.color = redline ? Color.Lerp(Palette.Danger, Palette.UiText, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 18f)) : Palette.UiText;
            _speed.rectTransform.localScale = Vector3.one * (redline ? 1f + 0.05f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 18f)) : 1f);
            _speed.text = gear > 0 ? $"{speedKmh} KM/H  <size=70%><color=#{ColorUtility.ToHtmlStringRGB(Palette.Accent)}>G{gear}</color></size>" : $"{speedKmh} KM/H";
            for (int i = 0; i < MaxStars; i++)
            {
                // The second row only appears once you pass five stars.
                _stars[i].gameObject.SetActive(wanted > 0 && (i < 5 || wanted > 5));   // no stars in free roam
                _stars[i].color = i < wanted ? Palette.Accent : Palette.UiEmpty;
            }
            // Stars never stop: past ten, a counter shows how many more.
            _starsExtra.gameObject.SetActive(wanted > MaxStars);
            _starsExtra.text = $"+{wanted - MaxStars}";
            for (int i = 0; i < MaxHeartIcons; i++)
            {
                _hearts[i].gameObject.SetActive(i < maxHearts);
                _heartFills[i].fillAmount = Mathf.Clamp01(hearts - i);
            }
            _bustBox.SetActive(bustRatio > 0f);
            _bustFill.fillAmount = Mathf.Clamp01(bustRatio);
            _nitroBox.SetActive(nitro.HasValue);
            _nitroFill.fillAmount = Mathf.Clamp01(nitro ?? 0f);
            // Dim while there isn't enough in the tank to fire, so a press that does nothing reads as "not yet".
            _nitroFill.color = (nitro ?? 0f) >= 0.999f
                ? Color.Lerp(Palette.Nitro, Palette.White, 0.35f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f))
                : (nitro ?? 0f) < PlayerCar.NitroMinToStart ? Color.Lerp(Palette.Nitro, new Color(0.35f, 0.38f, 0.45f), 0.7f)
                : Palette.Nitro;
            _speedBox.SetActive(speedKmh >= 0);
            _actionButton.SetActive(!string.IsNullOrEmpty(action));
            _actionLabel.text = action;
        }

        // --- Extras: star counter, vehicle markers, quest tracker, toast ---

        void BuildExtras()
        {
            _starsExtra = Label("+0", _runUi.transform, 24, Palette.Accent, TextAlignmentOptions.Left);
            Place(_starsExtra.rectTransform, new Vector2(0.5f, 1), new Vector2(110, -88), new Vector2(120, 34));

            // Edge-of-screen arrows pointing at vehicles worth finding.
            var arrow = UiSprites.Arrow();
            for (int i = 0; i < 6; i++)
            {
                var root = new GameObject("Marker", typeof(RectTransform)).GetComponent<RectTransform>();
                root.SetParent(_runUi.transform, false);
                root.anchorMin = root.anchorMax = Vector2.zero;
                root.sizeDelta = new Vector2(40, 40);
                var a = Icon(arrow, root, new Vector2(0.5f, 0.5f), new Vector2(-18, -18), new Vector2(36, 36));
                a.color = Palette.Accent;
                var label = Label("", root, 14, Palette.UiText, TextAlignmentOptions.Center);
                Place(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-60, -44), new Vector2(120, 22));
                root.gameObject.SetActive(false);
                _markers.Add((root, a.rectTransform, label));
            }

            // Quest tracker under the hearts.
            _questPanel = Panel("Quests", _runUi.transform, new Color(Palette.UiPanel.r, Palette.UiPanel.g, Palette.UiPanel.b, 0.85f),
                new Vector2(0, 1), new Vector2(16, -80), new Vector2(320, 158));
            var title = Label("QUESTS", _questPanel.transform, 15, Palette.Accent, TextAlignmentOptions.TopLeft);
            title.rectTransform.Fill(new Vector2(12, 0), new Vector2(-12, -9));
            for (int i = 0; i < Progress.ActiveQuests; i++)
            {
                var text = Label("", _questPanel.transform, 12, Palette.UiText, TextAlignmentOptions.Left);
                Place(text.rectTransform, new Vector2(0, 1), new Vector2(14, -38 - i * 40), new Vector2(292, 20));
                text.enableAutoSizing = true;
                text.fontSizeMin = 8;
                text.fontSizeMax = 13;
                var barBg = Panel("Bar", _questPanel.transform, Palette.UiEmpty, new Vector2(0, 1), new Vector2(14, -60 - i * 40), new Vector2(292, 12));
                var fill = Bar(barBg.transform, Palette.CashGreen, vertical: false);
                fill.rectTransform.Fill(new Vector2(2, 2), new Vector2(-2, -2));
                _questRows.Add((text, fill));
            }

            // "QUEST COMPLETE" pop-up banner.
            var toast = Panel("Toast", transform, Palette.CashGreen, new Vector2(0.5f, 1), new Vector2(-260, -190), new Vector2(520, 64));
            _toast = (RectTransform)toast.transform;
            _toastText = Label("", toast.transform, 24, Palette.UiText, TextAlignmentOptions.Center);
            _toastText.rectTransform.Fill(new Vector2(10, 0), new Vector2(-10, 0));
            toast.SetActive(false);

            // "ACHIEVEMENT UNLOCKED" card: slides in on the right, under the score.
            _achBox = Panel("Achievement", transform, Palette.Hex("231E2E"), new Vector2(1, 1), new Vector2(-16 - 320, -168), new Vector2(320, 62));
            _achHome = ((RectTransform)_achBox.transform).anchoredPosition;
            Panel("Stripe", _achBox.transform, Palette.Accent, new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 62));
            var achTitle = Label("ACHIEVEMENT UNLOCKED", _achBox.transform, 11, Palette.Accent, TextAlignmentOptions.Left);
            Place(achTitle.rectTransform, new Vector2(0, 1), new Vector2(22, -6), new Vector2(290, 18));
            _achName = Label("", _achBox.transform, 18, Palette.UiText, TextAlignmentOptions.Left);
            Place(_achName.rectTransform, new Vector2(0, 0), new Vector2(22, 6), new Vector2(290, 30));
            _achName.enableAutoSizing = true;
            _achName.fontSizeMin = 10;
            _achName.fontSizeMax = 18;
            _achBox.SetActive(false);
        }

        GameObject _achBox;
        TextMeshProUGUI _achName;
        Vector2 _achHome;
        float _achTime = -10f;
        readonly Queue<(string name, int reward)> _achQueue = new();
        const float AchievementTime = 3.6f;

        /// <summary>Queues an "ACHIEVEMENT UNLOCKED" card (one at a time, with a jingle).</summary>
        public void Achievement(string name, int reward) => _achQueue.Enqueue((name, reward));

        void UpdateAchievementCard()
        {
            if (_photoOn)
                return;                                  // waits until photo mode is over
            float a = Time.unscaledTime - _achTime;
            if (a > AchievementTime && _achQueue.Count > 0)
            {
                var (name, reward) = _achQueue.Dequeue();
                _achName.text = $"{name.ToUpperInvariant()}  <color=#{ColorUtility.ToHtmlStringRGB(Palette.CashGreen)}>+${reward}</color>";
                _achTime = Time.unscaledTime;
                a = 0f;
                Sound.Play(Sfx.Unlock, null, 0.8f);
            }
            bool show = a < AchievementTime;
            if (_achBox.activeSelf != show)
                _achBox.SetActive(show);
            if (!show)
                return;
            // Slide in from the right edge with a little overshoot, hold, slide back out.
            float k = a < 0.35f ? 1f - OutBack(a / 0.35f) : a > AchievementTime - 0.3f ? (a - (AchievementTime - 0.3f)) / 0.3f : 0f;
            ((RectTransform)_achBox.transform).anchoredPosition = _achHome + new Vector2(k * 360f, 0f);
        }

        // --- Ability meter, evade bar, police radio, screen flash ---

        GameObject _abilityBox, _evadeBox;
        TextMeshProUGUI _abilityName, _abilityState, _evadeLabel, _radio;
        Image _abilityFill, _evadeFill, _flash;
        float _radioTime = -10f, _flashAlpha;
        GameObject _radioBox;
        readonly Queue<string> _radioQueue = new();
        const float RadioTime = 3.2f;

        void BuildAbilityAndRadio()
        {
            // Bottom-right, beside the [SPACE] button: the vehicle's special power.
            _abilityBox = Panel("Ability", _runUi.transform, Palette.UiPanel, new Vector2(1, 0), new Vector2(-16 - 190 - 12 - 190, 16), new Vector2(190, 70));
            _abilityName = Label("", _abilityBox.transform, 17, Palette.Accent, TextAlignmentOptions.TopLeft);
            _abilityName.rectTransform.Fill(new Vector2(12, 0), new Vector2(-8, -8));
            // Long power names (CHAIN LIGHTNING, WRECKING FLAIL) shrink to one line instead of wrapping into the state text.
            _abilityName.textWrappingMode = TextWrappingModes.NoWrap;
            _abilityName.enableAutoSizing = true;
            _abilityName.fontSizeMin = 10;
            _abilityName.fontSizeMax = 17;
            _abilityState = Label("", _abilityBox.transform, 12, Palette.UiText, TextAlignmentOptions.TopRight);
            _abilityState.rectTransform.Fill(new Vector2(8, 0), new Vector2(-10, -30));
            var bar = Panel("Bar", _abilityBox.transform, Palette.UiEmpty, new Vector2(0, 0), new Vector2(10, 10), new Vector2(170, 16));
            _abilityFill = Bar(bar.transform, Palette.Accent, vertical: false);
            _abilityFill.rectTransform.Fill(new Vector2(2, 2), new Vector2(-2, -2));

            // Under the stars: how close you are to losing the police.
            _evadeBox = Panel("Evade", _runUi.transform, Palette.UiPanel, new Vector2(0.5f, 1), new Vector2(-130, -98), new Vector2(260, 40));
            _evadeLabel = Label("", _evadeBox.transform, 13, Palette.Radio, TextAlignmentOptions.Top);
            _evadeLabel.rectTransform.Fill(Vector2.zero, new Vector2(0, -4));
            var evadeBar = Panel("Bar", _evadeBox.transform, Palette.UiEmpty, new Vector2(0, 0), new Vector2(8, 6), new Vector2(244, 12));
            _evadeFill = Bar(evadeBar.transform, Palette.Radio, vertical: false);
            _evadeFill.rectTransform.Fill(new Vector2(2, 2), new Vector2(-2, -2));

            // Police radio chatter: one line under the stars.
            // Police radio: a boxed banner under the stars; messages queue rather than overwrite.
            _radioBox = Panel("Radio", _runUi.transform, new Color(Palette.UiPanel.r, Palette.UiPanel.g, Palette.UiPanel.b, 0.88f),
                new Vector2(0.5f, 1), new Vector2(-290, -148), new Vector2(580, 36));
            var tag = Panel("RadioTag", _radioBox.transform, Palette.SirenBlue, new Vector2(0, 0.5f), new Vector2(5, -13), new Vector2(64, 26));
            Label("RADIO", tag.transform, 12, Palette.UiText, TextAlignmentOptions.Center).rectTransform.Fill();
            _radio = Label("", _radioBox.transform, 14, Palette.Radio, TextAlignmentOptions.Left);
            _radio.rectTransform.Fill(new Vector2(78, 0), new Vector2(-10, 0));
            _radio.enableAutoSizing = true;
            _radio.fontSizeMin = 9;
            _radio.fontSizeMax = 14;
            _radioBox.SetActive(false);

            // Objective banner (bank jobs): a gold-edged box under the radio with a progress bar.
            _objective = Panel("Objective", _runUi.transform, new Color(0.06f, 0.07f, 0.12f, 0.9f), new Vector2(0.5f, 1), new Vector2(-260, -192), new Vector2(520, 40));
            Panel("Edge", _objective.transform, Palette.Accent, new Vector2(0, 0.5f), new Vector2(0, -20), new Vector2(7, 40));
            _objectiveText = Label("", _objective.transform, 15, Palette.Accent, TextAlignmentOptions.Center);
            _objectiveText.rectTransform.Fill(new Vector2(14, 10), new Vector2(-10, 0));
            _objectiveText.enableAutoSizing = true;
            _objectiveText.fontSizeMin = 9;
            _objectiveText.fontSizeMax = 15;
            var objBar = Panel("Bar", _objective.transform, Palette.UiEmpty, new Vector2(0, 0), new Vector2(14, 4), new Vector2(496, 6));
            _objectiveFill = Panel("Fill", objBar.transform, Palette.Accent, new Vector2(0, 0), Vector2.zero, new Vector2(496, 6)).GetComponent<Image>();
            _objective.SetActive(false);

            // Full-screen flash (time jumps, big hits).
            _flash = new GameObject("Flash", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            _flash.transform.SetParent(transform, false);
            _flash.rectTransform.Fill();
            _flash.raycastTarget = false;
            _flash.color = Color.clear;
        }

        /// <summary>The special power: name, a bar that drains while it runs and refills on cooldown.</summary>
        public void UpdateAbility(VehicleAbility ability) =>
            UpdateAbility(ability?.Name, ability?.Charge ?? 0f, ability != null && ability.Active, ability != null && ability.Ready, ability?.CooldownLeft ?? 0f);

        /// <summary>The power box: a vehicle ability or an on-foot power (null name hides it).</summary>
        public void UpdateAbility(string name, float charge, bool active, bool ready, float cooldownLeft, bool passive = false)
        {
            _abilityBox.SetActive(name != null);
            if (name == null)
                return;
            _abilityName.text = passive ? name : $"[E] {name}";
            _abilityFill.fillAmount = charge;
            if (passive)
            {
                _abilityState.text = "ALWAYS ON";
                _abilityFill.color = Palette.CashGreen;
            }
            else if (active)
            {
                _abilityState.text = "ACTIVE";
                _abilityFill.color = Palette.NeonCyan;
            }
            else if (ready)
            {
                _abilityState.text = "READY";
                _abilityFill.color = Palette.Accent;
            }
            else
            {
                _abilityState.text = $"{Mathf.CeilToInt(cooldownLeft)}s";
                _abilityFill.color = Palette.MenuGrey;
            }
        }

        /// <summary>ratio 0..1 toward losing the police; hidden while they can see you.</summary>
        public void UpdateEvade(float ratio, bool searching)
        {
            _evadeBox.SetActive(searching);
            if (!searching)
                return;
            _evadeLabel.text = "HIDDEN - POLICE SEARCHING";
            _evadeFill.fillAmount = Mathf.Clamp01(ratio);
        }

        TextMeshProUGUI _drift, _freeRoam;
        float _driftBankTime = -10f;

        void BuildDriftAndMode()
        {
            _drift = Label("", _runUi.transform, 28, Palette.Accent, TextAlignmentOptions.Center);
            Place(_drift.rectTransform, new Vector2(0.5f, 0), new Vector2(-250, 136), new Vector2(500, 40));
            _freeRoam = Label("FREE ROAM", _runUi.transform, 30, Palette.Nitro, TextAlignmentOptions.Center);
            Place(_freeRoam.rectTransform, new Vector2(0.5f, 1), new Vector2(-200, -20), new Vector2(400, 40));
            _freeRoam.gameObject.SetActive(false);
        }

        /// <summary>
        /// The mode's title at the top (null = none, the plain chase). Without police it
        /// takes the stars' place in big letters; with police it sits small under them.
        /// The quest panel only shows in modes where quests count.
        /// </summary>
        public void SetMode(string title, bool hasStars, bool showQuests)
        {
            _freeRoam.gameObject.SetActive(title != null);
            if (title != null)
            {
                _freeRoam.text = title;
                // With stars it sits on the right under the clock, clear of the stars, hearts,
                // radio box and map markers on any screen shape.
                _freeRoam.enableAutoSizing = hasStars;
                _freeRoam.fontSizeMin = 11;
                _freeRoam.fontSizeMax = 18;
                _freeRoam.fontSize = hasStars ? 18 : 30;
                _freeRoam.alignment = hasStars ? TextAlignmentOptions.Right : TextAlignmentOptions.Center;
                Place(_freeRoam.rectTransform, hasStars ? new Vector2(1, 1) : new Vector2(0.5f, 1), hasStars ? new Vector2(-16 - 230, -152) : new Vector2(-200, -20), hasStars ? new Vector2(230, 26) : new Vector2(400, 40));
            }
            _questPanel.SetActive(showQuests);
        }

        bool _timeUrgent;

        /// <summary>The last seconds of a timed mode: the clock turns red and pulses.</summary>
        public void SetTimeUrgent(bool urgent)
        {
            if (!urgent && !_timeUrgent)
                return;
            _timeUrgent = urgent;
            _time.color = urgent ? Palette.Danger : new Color(1, 1, 1, 0.85f);
            // Pulse the text size (right-aligned, so it grows leftwards and never off the screen edge).
            _time.fontSize = urgent ? 24f + 4f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f)) : 18f;
        }

        /// <summary>Medal colours: none, bronze, silver, gold.</summary>
        public static Color MedalColor(int medal) => medal switch
        {
            1 => Palette.Hex("B87333"),
            2 => Palette.Hex("C9D1DB"),
            3 => Palette.Accent,
            _ => Palette.MenuGrey,
        };

        /// <summary>The running drift score while sliding; banked shows "+N" for a moment after it ends.</summary>
        public void UpdateDrift(int points, int combo, int banked)
        {
            if (banked > 0)
            {
                _driftBankTime = Time.unscaledTime;
                _drift.text = $"+{banked} DRIFT!";
                _drift.color = Palette.CashGreen;
            }
            else if (points > 0)
            {
                _drift.text = combo > 1 ? $"DRIFT {points}  x{combo}" : $"DRIFT {points}";
                _drift.color = Palette.Accent;
                _driftBankTime = -10f;
            }
            bool showBanked = Time.unscaledTime - _driftBankTime < 1.2f;
            _drift.gameObject.SetActive(points > 0 || showBanked);
            if (showBanked)
                _drift.rectTransform.localScale = Vector3.one * (1f + 0.25f * Mathf.Max(0f, 0.25f - (Time.unscaledTime - _driftBankTime)) * 4f);
            else
                _drift.rectTransform.localScale = Vector3.one * (1f + Mathf.Min(combo - 1, 4) * 0.06f);
        }

        /// <summary>A line of police radio chatter, queued and shown for a few seconds each.</summary>
        public void Radio(string text)
        {
            if (_radioQueue.Count >= 2)
                _radioQueue.Dequeue();                 // never fall far behind: drop the oldest
            _radioQueue.Enqueue(text);
            if (Time.unscaledTime - _radioTime > RadioTime)
                _radioTime = -10f;
        }

        /// <summary>Flashes the whole screen a colour, fading out.</summary>
        public void Flash(Color c, float strength = 0.7f)
        {
            _flash.color = c;
            _flashAlpha = strength;
        }

        /// <summary>
        /// Points arrows at off-screen targets (or labels them in view). Markers that would
        /// land on top of each other merge into one ("JET +1"), so labels never overlap;
        /// edge markers keep clear of the quest panel, minimap and buttons.
        /// </summary>
        public void UpdateMarkers(Camera cam, IReadOnlyList<(Vector3 pos, string label)> targets)
        {
            var canvas = (RectTransform)transform;
            var size = canvas.rect.size;
            var placed = new List<(Vector2 pos, int marker, int extra, string label)>();
            int used = 0;
            for (int i = 0; i < targets.Count && cam != null; i++)
            {
                var vp = cam.WorldToViewportPoint(targets[i].pos);
                var center = new Vector2(0.5f, 0.5f);
                var p = new Vector2(vp.x, vp.y);
                bool onScreen = vp.z > 0f && p.x > 0.08f && p.x < 0.92f && p.y > 0.12f && p.y < 0.84f;
                var dir = (p - center).normalized;
                if (!onScreen)
                {
                    // Clamp to an inner frame in the target's direction.
                    float sx = 0.40f / Mathf.Max(Mathf.Abs(dir.x), 0.001f), sy = 0.34f / Mathf.Max(Mathf.Abs(dir.y), 0.001f);
                    p = center + dir * Mathf.Min(sx, sy);
                }
                else
                    p += new Vector2(0f, 0.07f);           // hover just above the vehicle
                if (p.x < 0.27f && p.y > 0.62f) p.y = 0.62f;             // quest panel
                if (p.x < 0.25f && p.y < 0.55f) p.x = 0.25f;               // minimap and speed (the label hangs below the arrow)
                if (p.x > 0.68f && p.y < 0.2f) p.y = 0.2f;                // action and power buttons
                var px = new Vector2(p.x * size.x, p.y * size.y);
                // Too close to a marker already shown: fold into it.
                int near = placed.FindIndex(m => Vector2.Distance(m.pos, px) < 90f);
                if (near >= 0)
                {
                    var m = placed[near];
                    placed[near] = (m.pos, m.marker, m.extra + 1, m.label);
                    continue;
                }
                if (used >= _markers.Count)
                    break;
                var (root, arrow, _) = _markers[used];
                root.gameObject.SetActive(true);
                root.anchoredPosition = px;
                // Off screen: point toward it. On screen: point down at it.
                arrow.localRotation = Quaternion.Euler(0, 0, onScreen ? 180f : Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
                placed.Add((px, used, 0, targets[i].label));
                used++;
            }
            foreach (var m in placed)
                _markers[m.marker].label.text = m.extra > 0 ? $"{m.label} +{m.extra}" : m.label;
            for (int i = used; i < _markers.Count; i++)
                _markers[i].root.gameObject.SetActive(false);
        }

        TextMeshProUGUI _enterLabel;

        /// <summary>A green "ENTERING..." floating over the vehicle being got into (empty text or no position hides it).</summary>
        public void UpdateEnterLabel(Camera cam, Vector3? worldPos, string text)
        {
            if (_enterLabel == null)
            {
                _enterLabel = Label("", _runUi.transform, 22, new Color(0.35f, 1f, 0.45f), TextAlignmentOptions.Center);
                _enterLabel.rectTransform.anchorMin = _enterLabel.rectTransform.anchorMax = Vector2.zero;
                _enterLabel.rectTransform.sizeDelta = new Vector2(320, 40);
            }
            bool show = cam != null && worldPos.HasValue && !string.IsNullOrEmpty(text);
            _enterLabel.gameObject.SetActive(show);
            if (!show)
                return;
            var vp = cam.WorldToViewportPoint(worldPos.Value);
            var size = ((RectTransform)transform).rect.size;
            _enterLabel.rectTransform.anchoredPosition = new Vector2(vp.x * size.x, vp.y * size.y);
            int dots = 1 + (int)(Time.unscaledTime * 3f) % 3;
            _enterLabel.text = text.TrimEnd('.') + new string('.', dots);
        }

        /// <summary>The active quests with their progress this run (0..1).</summary>
        public void UpdateQuests(IReadOnlyList<(string text, float progress)> quests)
        {
            for (int i = 0; i < _questRows.Count; i++)
            {
                bool show = i < quests.Count;
                _questRows[i].text.gameObject.SetActive(show);
                _questRows[i].fill.transform.parent.gameObject.SetActive(show);
                if (!show)
                    continue;
                bool done = quests[i].progress >= 1f;
                _questRows[i].text.text = (done ? "DONE! " : "") + quests[i].text;
                _questRows[i].text.color = done ? Palette.CashGreen : Palette.UiText;
                _questRows[i].fill.fillAmount = quests[i].progress;
            }
        }

        /// <summary>A short banner that pops in at the top of the screen.</summary>
        TextMeshProUGUI _combo;

        /// <summary>The combo counter by the timer ("COMBO x3"); 0 or 1 hides it. fade: 1 fresh .. 0 about to drop.</summary>
        public void SetCombo(int mult, float fade)
        {
            if (_combo == null)
                return;
            _combo.text = mult >= 2 ? $"COMBO x{mult}" : "";
            _combo.alpha = Mathf.Lerp(0.35f, 1f, fade);
            _combo.rectTransform.localScale = Vector3.one * (1f + 0.15f * Mathf.Clamp01(fade * 4f - 3f));
        }

        readonly Queue<string> _toastQueue = new();

        /// <summary>
        /// A pop-up banner. If one went up less than a second ago, this one waits its turn
        /// (up to 3 waiting) instead of wiping it out.
        /// </summary>
        public void Toast(string text)
        {
            if (_toast.gameObject.activeSelf && (_toastQueue.Count > 0 || Time.unscaledTime - _toastTime < 1.2f))
            {
                if (_toastQueue.Count < 3)
                    _toastQueue.Enqueue(text);         // a full queue drops the newest, never one already waiting
                return;
            }
            ShowToast(text);
        }

        void ShowToast(string text)
        {
            _toastText.text = text;
            _toastTime = Time.unscaledTime;
            _toast.gameObject.SetActive(true);
        }

        void Update()
        {
            // Radio: show each queued message for RadioTime, then the next; a short line shows faster.
            float since = Time.unscaledTime - _radioTime;
            if (since > RadioTime && _radioQueue.Count > 0 && _runUi.activeInHierarchy && !_pause.activeSelf)
            {
                _radio.text = _radioQueue.Dequeue();
                Sound.Play(Sfx.RadioChirp, null, 0.45f);
                _radioTime = Time.unscaledTime;
                since = 0f;
            }
            _radioBox.SetActive(since < RadioTime);
            _radioBox.transform.localScale = new Vector3(1f, Mathf.Clamp01(since * 8f), 1f);
            if (_flashAlpha > 0f)
            {
                _flashAlpha = Mathf.Max(0f, _flashAlpha - Time.unscaledDeltaTime * 1.8f);
                var c = _flash.color;
                c.a = _flashAlpha;
                _flash.color = c;
            }
            UpdateAchievementCard();
            if (!_toast.gameObject.activeSelf)
                return;
            float t = Time.unscaledTime - _toastTime;
            if (t > ToastDuration || t > 1.2f && _toastQueue.Count > 0)
            {
                if (_toastQueue.Count > 0)
                    ShowToast(_toastQueue.Dequeue());       // the next one in line (the current had its moment)
                else
                    _toast.gameObject.SetActive(false);
                return;
            }
            // Pop in with a little overshoot, then shrink away at the end.
            float scale = t < 0.25f ? Mathf.LerpUnclamped(0f, 1f, OutBack(t / 0.25f))
                : t > ToastDuration - 0.2f ? Mathf.Lerp(1f, 0f, (t - (ToastDuration - 0.2f)) / 0.2f) : 1f;
            _toast.localScale = Vector3.one * scale;
        }

        static float OutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
        }

        GameObject _objective;
        TextMeshProUGUI _objectiveText;
        Image _objectiveFill;

        /// <summary>The current objective under the radio (null hides it); progress 0-1 fills the bar.</summary>
        public void SetObjective(string text, float progress)
        {
            bool on = text != null;
            if (_objective.activeSelf != on)
                _objective.SetActive(on);
            if (!on)
                return;
            _objectiveText.text = text;
            _objectiveFill.rectTransform.sizeDelta = new Vector2(496f * Mathf.Clamp01(progress), 6f);
        }

        /// <summary>Drops any queued radio lines (new run, game over, menu).</summary>
        public void ClearRadio()
        {
            _radioQueue.Clear();
            _radioTime = -10f;
            _radioBox.SetActive(false);
        }

        /// <summary>No toasts left over (new run, menus).</summary>
        public void ClearToasts()
        {
            _toastQueue.Clear();
            _toast.gameObject.SetActive(false);
        }

        public void HideAll()
        {
            ClearRadio();
            ClearToasts();
            _runUi.SetActive(false);
            Minimap.CloseFull();
            _pause.SetActive(false);
            _poster.SetActive(false);
        }

        public void ShowRun()
        {
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);   // ENTER mid-run must not press a menu button
            _runUi.SetActive(true);
            _pause.SetActive(false);
            _poster.SetActive(false);
        }

        Button _resume;

        GameObject _photoHint;
        TextMeshProUGUI _photoText;

        /// <summary>Photo mode: everything hidden but a small hint line along the bottom (hidden for the shot itself).</summary>
        public void PhotoMode(bool on, string hint = null)
        {
            if (_photoHint == null)
            {
                _photoHint = Panel("PhotoHint", transform, new Color(0f, 0f, 0f, 0.55f), new Vector2(0.5f, 0), new Vector2(-520, 14), new Vector2(1040, 34));
                _photoText = Label("", _photoHint.transform, 13, Palette.UiText, TextAlignmentOptions.Center);
                _photoText.enableAutoSizing = true;
                _photoText.fontSizeMin = 9;
                _photoText.fontSizeMax = 13;
                _photoText.rectTransform.Fill();
            }
            _photoHint.SetActive(on && hint != null);
            if (hint != null)
                _photoText.text = hint;
            _runUi.SetActive(!on);
            _pause.SetActive(!on);
            _photoOn = on;
            if (on)
            {
                _toast.gameObject.SetActive(false);
                _toastQueue.Clear();
                _achBox.SetActive(false);
            }
        }

        bool _photoOn;

        public void ShowPause()
        {
            _pause.SetActive(true);
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(_resume != null ? _resume.gameObject : null);   // pad / keys work
        }

        /// <summary>The game-over "WANTED" poster: stamp, stars earned, the run's numbers and quests.</summary>
        public void ShowGameOver(string reason, int score, int best, float time, int cash, int stars,
            List<(string text, int reward)> quests, string scoreLabel = "SCORE", int target = 0, string modeTitle = null)
        {
            _runUi.SetActive(false);
            Minimap.CloseFull();
            _pause.SetActive(false);
            _poster.SetActive(true);
            _posterStamp.text = reason.TrimEnd('!');
            _posterStamp.color = reason.StartsWith("ESCAPED") || reason.StartsWith("FINISHED") ? Palette.CashDark : Palette.Danger;   // a good ending gets a green stamp
            for (int i = 0; i < _posterStars.Length; i++)
                _posterStars[i].color = i < stars ? Palette.Accent : new Color(Palette.PosterInk.r, Palette.PosterInk.g, Palette.PosterInk.b, 0.25f);
            // Kept compact so a run with several rewards still fits above the stamp.
            bool record = score >= best && score > 0;
            string header = modeTitle != null || record
                ? $"<size=80%><color=#{ColorUtility.ToHtmlStringRGB(Palette.SirenBlue)}>{modeTitle}{(modeTitle != null && record ? "  -  " : "")}{(record ? "NEW BEST!" : "")}</color></size>\n"
                : "";
            string goal = target > 0 ? $"\n<size=70%>TARGET {target}</size>" : "";
            string body = $"{header}{scoreLabel}  {score}{goal}\nBEST  {best}\n<size=85%>TIME {FormatTime(time)}   CASH +${cash}</size>";
            foreach (var (text, reward) in quests)
                body += reward > 0 ? $"\n<size=60%>{text}  +${reward}</size>" : $"\n<size=60%>{text}</size>";
            _posterBody.text = body;
            // Long reward lists shrink the text rather than running into the stamp.
            _posterBody.enableAutoSizing = true;
            _posterBody.fontSizeMin = 12;
            _posterBody.fontSizeMax = 22;
        }

        RectTransform _posterGraph;

        /// <summary>Shows the driver grade on the poster (null hides it).</summary>
        public void SetPosterGrade(string grade)
        {
            if (_posterGrade == null)
                return;
            var box = _posterGrade.transform.parent.gameObject;
            box.SetActive(grade != null);
            if (grade == null)
                return;
            _posterGrade.text = grade;
            _posterGrade.color = grade switch
            {
                "S" => Palette.Hex("D4A017"),
                "A" => Palette.CashDark,
                "B" => Palette.SirenBlue,
                "C" => Palette.PosterInk,
                _ => Palette.Danger,
            };
        }

        /// <summary>Stars over the run as a row of ink bars on the poster (empty list hides it).</summary>
        public void SetPosterGraph(IReadOnlyList<int> stars)
        {
            if (_posterGraph == null)
                return;
            for (int i = _posterGraph.childCount - 1; i >= 0; i--)
                Destroy(_posterGraph.GetChild(i).gameObject);
            if (stars == null || stars.Count < 2)
                return;
            // At most 60 bars: longer runs are squeezed by taking the peak of each slice.
            int bars = Mathf.Min(60, stars.Count);
            int max = 1;
            foreach (var s in stars)
                max = Mathf.Max(max, s);
            float w = 300f / bars;
            for (int b = 0; b < bars; b++)
            {
                int from = b * stars.Count / bars, to = Mathf.Max(from + 1, (b + 1) * stars.Count / bars);
                int v = 0;
                for (int i = from; i < to && i < stars.Count; i++)
                    v = Mathf.Max(v, stars[i]);
                float h = Mathf.Max(2f, 34f * v / max);
                var bar = Panel("Bar", _posterGraph, new Color(Palette.PosterInk.r, Palette.PosterInk.g, Palette.PosterInk.b, 0.55f), Vector2.zero, new Vector2(b * w, 0), new Vector2(Mathf.Max(1f, w - 1f), h));
                bar.GetComponent<Image>().sprite = UiSprites.White();
                bar.GetComponent<Image>().type = Image.Type.Simple;
            }
        }

        public static string FormatTime(float seconds)
 => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

        // --- Overlays ---

        void BuildPause()
        {
            _pause = Stretch("Pause", transform);
            var dim = _pause.AddComponent<Image>();
            dim.color = Palette.UiDim;
            dim.raycastTarget = false;
            dim.raycastTarget = true;                       // the menu below can't be clicked through
            var box = Panel("PauseBox", _pause.transform, Palette.UiPanel, new Vector2(0.5f, 0.5f), new Vector2(-220, -170), new Vector2(440, 340));
            var title = Label("PAUSED", box.transform, 48, Palette.Accent, TextAlignmentOptions.Top);
            title.rectTransform.Fill(Vector2.zero, new Vector2(0, -20));
            // Clickable buttons (the keys still work): carry on, start this mode again, or go home.
            var photoTip = Label("P  PHOTO MODE", box.transform, 12, new Color(1, 1, 1, 0.55f), TextAlignmentOptions.Bottom);
            photoTip.rectTransform.Fill(new Vector2(0, 10), Vector2.zero);
            _resume = PosterButton("RESUME  [ESC]", Palette.CashGreen, box.transform, new Vector2(-90, 186), () => ResumePressed?.Invoke(), 230);
            PosterButton("RESTART", Palette.MenuBlue, box.transform, new Vector2(-90, 118), () => RestartPressed?.Invoke(), 230);
            PosterButton("HOME  [Q]", Palette.MenuGrey, box.transform, new Vector2(-90, 50), () => HomePressed?.Invoke(), 230);
        }

        void BuildPoster()
        {
            _poster = Stretch("GameOver", transform);
            var dim = _poster.AddComponent<Image>();
            dim.color = Palette.UiDim;
            dim.raycastTarget = false;
            // A slightly tilted parchment poster, like Escape Road's.
            var paper = Panel("Poster", _poster.transform, Palette.Parchment, new Vector2(0.5f, 0.5f), new Vector2(-220, -300), new Vector2(440, 600));
            paper.transform.localRotation = Quaternion.Euler(0, 0, 2.5f);
            var wanted = Label("WANTED", paper.transform, 64, Palette.PosterInk, TextAlignmentOptions.Top);
            wanted.rectTransform.Fill(Vector2.zero, new Vector2(0, -24));
            var star = UiSprites.Star();
            _posterStars = new Image[MaxStars];
            for (int i = 0; i < MaxStars; i++)
            {
                int row = i / 5, col = i % 5;
                _posterStars[i] = Icon(star, paper.transform, new Vector2(0.5f, 1), new Vector2(-95 + col * 38 - 15, -112 - row * 34), new Vector2(30, 30));
            }
            _posterBody = Label("", paper.transform, 22, Palette.PosterInk, TextAlignmentOptions.Top);
            _posterBody.rectTransform.Fill(new Vector2(30, 300), new Vector2(-30, -200));   // the star graph sits just below
            // Red rubber stamp across the middle.
            var stampBox = Panel("Stamp", paper.transform, new Color(Palette.Danger.r, Palette.Danger.g, Palette.Danger.b, 0.15f),
                new Vector2(0.5f, 0.5f), new Vector2(-170, -168), new Vector2(340, 84));   // between the numbers and the buttons
            stampBox.transform.localRotation = Quaternion.Euler(0, 0, -12f);
            _posterStamp = Label("BUSTED", stampBox.transform, 54, Palette.Danger, TextAlignmentOptions.Center);
            // A little ink graph of the stars over the run, just above the buttons.
            _posterGraph = (RectTransform)new GameObject("StarGraph", typeof(RectTransform)).transform;
            _posterGraph.SetParent(paper.transform, false);
            Place(_posterGraph, new Vector2(0.5f, 0), new Vector2(-150, 262), new Vector2(300, 34));
            _posterStamp.rectTransform.Fill();
            // The driver's grade, stamped in the top corner.
            var gradeBox = Panel("Grade", paper.transform, new Color(0f, 0f, 0f, 0f), new Vector2(1, 1), new Vector2(-84, -122), new Vector2(76, 76));
            gradeBox.transform.localRotation = Quaternion.Euler(0, 0, 14f);
            var ring = Icon(UiSprites.Circle(), gradeBox.transform, new Vector2(0.5f, 0.5f), new Vector2(-38, -38), new Vector2(76, 76));
            ring.color = new Color(1f, 1f, 1f, 0.35f);
            _posterGrade = Label("", gradeBox.transform, 56, Palette.PosterInk, TextAlignmentOptions.Center);
            _posterGrade.rectTransform.Fill();
            var gradeCaption = Label("GRADE", gradeBox.transform, 12, Palette.PosterInk, TextAlignmentOptions.Bottom);
            gradeCaption.rectTransform.Fill(new Vector2(0, -16), Vector2.zero);
            gradeBox.SetActive(false);
            // Clickable buttons, with the keys shown on them.
            PosterButton("RETRY  [ENTER]", Palette.CashGreen, paper.transform, new Vector2(-190, 22), () => RetryPressed?.Invoke());
            PosterButton("MENU  [ESC]", Palette.MenuGrey, paper.transform, new Vector2(10, 22), () => MenuPressed?.Invoke());
        }


        /// <summary>The game-over buttons (the keyboard shortcuts still work too).</summary>
        public event System.Action RetryPressed, MenuPressed, ResumePressed, RestartPressed, HomePressed, PausePressed;

        Button PosterButton(string text, Color color, Transform parent, Vector2 offset, System.Action onClick, float width = 180f)
        {
            var go = Panel("Button", parent, Color.white, new Vector2(0.5f, 0), new Vector2(offset.x - (width - 180f) / 2f, offset.y), new Vector2(width, 48));
            var img = go.GetComponent<Image>();
            img.raycastTarget = true;
            var button = go.AddComponent<Button>();
            button.colors = new ColorBlock
            {
                normalColor = color,
                highlightedColor = Color.Lerp(color, Palette.Accent, 0.4f),
                selectedColor = color,
                pressedColor = Palette.Accent,
                disabledColor = Color.gray,
                colorMultiplier = 1f,
                fadeDuration = 0.08f,
            };
            button.onClick.AddListener(() =>
            {
                Sound.Play(Sfx.Click);
                onClick();
            });
            Label(text, go.transform, 14, Palette.UiText, TextAlignmentOptions.Center).rectTransform.Fill();
            return button;
        }
        // --- Widgets ---

        static GameObject Stretch(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            ((RectTransform)go.transform).Fill();
            return go;
        }

        /// <summary>A rounded, outlined, tinted box (9-sliced so corners stay crisp at any size).</summary>
        public static GameObject Panel(string name, Transform parent, Color color, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = UiSprites.RoundedBox();
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            Place((RectTransform)go.transform, anchor, offset, size);
            return go;
        }

        static Image Icon(Sprite sprite, Transform parent, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            var img = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(parent, false);
            img.sprite = sprite;
            img.raycastTarget = false;
            img.preserveAspect = true;
            Place(img.rectTransform, anchor, offset, size);
            return img;
        }

        static Image Bar(Transform parent, Color color, bool vertical)
        {
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            fill.transform.SetParent(parent, false);
            fill.sprite = UiSprites.White();
            fill.type = Image.Type.Filled;
            fill.fillMethod = vertical ? Image.FillMethod.Vertical : Image.FillMethod.Horizontal;
            fill.color = color;
            fill.raycastTarget = false;
            fill.rectTransform.Fill(new Vector2(5, 5), new Vector2(-5, -5));
            return fill;
        }

        public static TextMeshProUGUI Label(string text, Transform parent, float size, Color color, TextAlignmentOptions align)
        {
            var t = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            t.transform.SetParent(parent, false);
            if (Font != null)
                t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.outlineWidth = 0.18f;
            t.outlineColor = Palette.UiOutline;
            return t;
        }

        /// <summary>Anchors a rect at a corner/edge and places it by its bottom-left offset.</summary>
        public static void Place(RectTransform rt, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = offset - new Vector2(0, anchor.y >= 1f ? size.y : 0);
            rt.sizeDelta = size;
        }
    }

    static class RectExtensions
    {
        /// <summary>Stretches to fill the parent, inset by min (left, bottom) and max (right, top) offsets.</summary>
        public static void Fill(this RectTransform rt, Vector2 min = default, Vector2 max = default)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = min;
            rt.offsetMax = max;
        }
    }
}
