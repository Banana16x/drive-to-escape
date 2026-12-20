using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Escape
{
    /// <summary>One prize on a crate's reel: a name, a line under it, a rarity, and a picture (or a colour).</summary>
    public class CrateItem
    {
        public string Name, Sub;
        public Rarity Rarity;
        public Texture Icon;
        public Color Color = Color.white;
    }

    /// <summary>
    /// The crate's opening animation, in the style of a case opening: a long
    /// strip of skin cards races past a centre marker, slows down with ticking, and
    /// stops on the prize (already decided by Progress.Spin), which then glows in its
    /// rarity colour before the reveal. Click (or ESC / ENTER) skips to the end.
    /// </summary>
    public class CaseOpening : MonoBehaviour
    {
        const float CardW = 150f, CardH = 170f, Gap = 10f;
        const float WindowW = 1040f;
        const int Cards = 52, WinIndex = 45;
        const float SpinTime = 6.2f;

        RectTransform _strip;
        RectTransform _winCard;
        Image _winGlow;
        CrateItem _won;
        Func<CrateItem> _filler;
        string _title, _duplicateText;
        bool _duplicate;
        Action _done;
        float _t, _start, _target, _revealT = -1f;
        int _lastTick = -1;
        GameObject _reveal;
        TextMeshProUGUI _hint;
        GameObject _continue;
        /// <summary>Open right now (the menu ignores its own ESC handling meanwhile).</summary>
        public static bool IsOpen { get; private set; }
        void OnEnable() => IsOpen = true;
        void OnDestroy() => IsOpen = false;

        /// <summary>Opens the case on top of the menu canvas. onDone runs when the player closes the reveal.</summary>
        public static void Play(Transform canvas, string title, CrateItem won, bool duplicate, string duplicateText, Func<CrateItem> filler, Action onDone)
        {
            var go = new GameObject("CaseOpening", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvas, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var dim = go.GetComponent<Image>();
            dim.color = new Color(0.04f, 0.05f, 0.08f, 0.92f);
            dim.raycastTarget = true;                    // nothing behind can be clicked meanwhile
            // Nothing in the menu underneath stays selected (ENTER must not press OPEN again).
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
            var c = go.AddComponent<CaseOpening>();
            c._won = won;
            c._title = title;
            c._filler = filler;
            c._duplicateText = duplicateText;
            c._duplicate = duplicate;
            c._done = onDone;
            c.Build();
        }

        void Build()
        {
            var title = Hud.Label(_title, transform, 40, Palette.Accent, TextAlignmentOptions.Center);
            title.rectTransform.anchorMin = new Vector2(0, 1);
            title.rectTransform.anchorMax = new Vector2(1, 1);
            title.rectTransform.pivot = new Vector2(0.5f, 1);
            title.rectTransform.sizeDelta = new Vector2(0, 60);
            title.rectTransform.anchoredPosition = new Vector2(0, -60);

            // The window the strip slides through (masked), with a frame.
            var frame = Hud.Panel("Frame", transform, Palette.UiOutline, new Vector2(0.5f, 0.5f), new Vector2(-WindowW / 2 - 6, -CardH / 2 - 16), new Vector2(WindowW + 12, CardH + 32));
            var window = new GameObject("Window", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            window.transform.SetParent(frame.transform, false);
            var wrt = (RectTransform)window.transform;
            wrt.anchorMin = wrt.anchorMax = new Vector2(0.5f, 0.5f);
            wrt.sizeDelta = new Vector2(WindowW, CardH + 20);
            window.GetComponent<Image>().color = Palette.Hex("15171C");

            var strip = new GameObject("Strip", typeof(RectTransform));
            strip.transform.SetParent(window.transform, false);
            _strip = (RectTransform)strip.transform;
            _strip.anchorMin = _strip.anchorMax = new Vector2(0, 0.5f);
            _strip.pivot = new Vector2(0, 0.5f);
            _strip.sizeDelta = new Vector2(Cards * (CardW + Gap), CardH);

            // Fill the reel with random skins (weighted like the real draw), the prize at WinIndex.
            for (int i = 0; i < Cards; i++)
            {
                var item = i == WinIndex ? _won : _filler();
                var card = Card(item, i);
                if (i == WinIndex)
                    _winCard = card;
            }

            // Centre marker: a yellow line with arrowheads above and below.
            var marker = Hud.Panel("Marker", frame.transform, Palette.Accent, new Vector2(0.5f, 0.5f), new Vector2(-2, -CardH / 2 - 14), new Vector2(4, CardH + 28));
            marker.GetComponent<Image>().raycastTarget = false;
            foreach (float y in new[] { CardH / 2 + 8, -CardH / 2 - 22 })
                Hud.Panel("Tip", frame.transform, Palette.Accent, new Vector2(0.5f, 0.5f), new Vector2(-9, y), new Vector2(18, 14)).GetComponent<Image>().raycastTarget = false;
            _hint = Hud.Label("CLICK TO SKIP", transform, 14, new Color(1, 1, 1, 0.5f), TextAlignmentOptions.Center);
            _hint.rectTransform.anchorMin = new Vector2(0, 0);
            _hint.rectTransform.anchorMax = new Vector2(1, 0);
            _hint.rectTransform.pivot = new Vector2(0.5f, 0);
            _hint.rectTransform.sizeDelta = new Vector2(0, 30);
            _hint.rectTransform.anchoredPosition = new Vector2(0, 40);

            // Start a little to the right of card 0; stop with the prize under the marker, a random
            // distance off centre (so it sometimes looks like it nearly went to the next card).
            _start = WindowW / 2f - CardW;
            float winCentre = WinIndex * (CardW + Gap) + CardW / 2f;
            _target = WindowW / 2f - winCentre + UnityEngine.Random.Range(-CardW * 0.42f, CardW * 0.42f);
            _strip.anchoredPosition = new Vector2(_start, 0);
            Sound.Play(Sfx.Whoosh, null, 0.8f, 0.7f);
        }

        static SkinDef RandomSkin()
        {
            int total = 0;
            foreach (var s in GameData.Skins)
                total += GameData.Weight(s.Rarity);
            int roll = UnityEngine.Random.Range(0, total);
            foreach (var s in GameData.Skins)
                if ((roll -= GameData.Weight(s.Rarity)) < 0)
                    return s;
            return GameData.Skins[0];
        }

        /// <summary>One card: rarity-tinted background, the prize's picture (or colour), its name, a rarity stripe.</summary>
        RectTransform Card(CrateItem item, int index)
        {
            var rarity = GameData.RarityColor(item.Rarity);
            var card = Hud.Panel("Card", _strip, Color.Lerp(Palette.UiPanel, rarity, 0.22f), new Vector2(0, 0.5f), new Vector2(index * (CardW + Gap), -CardH / 2), new Vector2(CardW, CardH));
            card.GetComponent<Image>().raycastTarget = false;
            var glow = Hud.Panel("Glow", card.transform, new Color(rarity.r, rarity.g, rarity.b, 0.18f), new Vector2(0.5f, 0.5f), new Vector2(-CardW / 2 + 6, -CardH / 2 + 30), new Vector2(CardW - 12, CardH - 60));
            glow.GetComponent<Image>().raycastTarget = false;
            if (item.Icon != null)
            {
                // The prize itself, rendered.
                var pic = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
                pic.transform.SetParent(card.transform, false);
                var raw = pic.GetComponent<RawImage>();
                raw.texture = item.Icon;
                raw.raycastTarget = false;
                Hud.Place((RectTransform)pic.transform, new Vector2(0.5f, 0.5f), new Vector2(-62, -40), new Vector2(124, 124));
            }
            else
            {
                var swatch = Hud.Panel("Colour", card.transform, item.Color, new Vector2(0.5f, 0.5f), new Vector2(-34, -14), new Vector2(68, 58));
                swatch.GetComponent<Image>().raycastTarget = false;
            }
            var name = Hud.Label(item.Name.ToUpperInvariant(), card.transform, 13, Palette.UiText, TextAlignmentOptions.Center);
            name.rectTransform.anchorMin = new Vector2(0, 0);
            name.rectTransform.anchorMax = new Vector2(1, 0);
            name.rectTransform.pivot = new Vector2(0.5f, 0);
            name.rectTransform.sizeDelta = new Vector2(-8, 22);
            name.rectTransform.anchoredPosition = new Vector2(0, 12);
            name.enableAutoSizing = true;
            name.fontSizeMin = 8;
            name.fontSizeMax = 13;
            var stripe = Hud.Panel("Rarity", card.transform, rarity, new Vector2(0.5f, 0), new Vector2(-CardW / 2, 0), new Vector2(CardW, 8));
            stripe.GetComponent<Image>().raycastTarget = false;
            if (index == WinIndex)
                _winGlow = glow.GetComponent<Image>();
            return (RectTransform)card.transform;
        }


        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool skip = UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame || GameInput.Pause.WasPressedThisFrame() || GameInput.Confirm.WasPressedThisFrame();
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(_continue);   // keyboard/pad focus stays inside the overlay
            if (_revealT < 0f)
            {
                _t += dt;
                if (skip)
                    _t = SpinTime;
                float k = Mathf.Clamp01(_t / SpinTime);
                float eased = 1f - Mathf.Pow(1f - k, 4f);          // fast start, long slow finish
                float x = Mathf.Lerp(_start, _target, eased);
                _strip.anchoredPosition = new Vector2(x, 0);
                // Tick every time a new card passes the marker; higher pitch near the end.
                int under = Mathf.FloorToInt((WindowW / 2f - x) / (CardW + Gap));
                if (under != _lastTick && k < 1f)
                {
                    _lastTick = under;
                    Sound.Play(Sfx.Click, null, 0.45f, Mathf.Lerp(0.9f, 1.4f, k));
                }
                if (k >= 1f)
                    Stop();
                return;
            }
            // Winner pulses in its rarity colour.
            _revealT += dt;
            float pulse = 0.5f + 0.5f * Mathf.Sin(_revealT * 6f);
            var rc = GameData.RarityColor(_won.Rarity);
            if (_winGlow != null)
                _winGlow.color = new Color(rc.r, rc.g, rc.b, 0.25f + 0.45f * pulse);
            _winCard.localScale = Vector3.one * (1.08f + 0.04f * pulse);
            if (_reveal == null && _revealT > 0.5f)
                ShowReveal();
            else if (_reveal != null && _revealT > 0.9f && GameInput.Pause.WasPressedThisFrame())
                Close();                                    // ENTER / A presses the selected CONTINUE button
        }

        void Stop()
        {
            _revealT = 0f;
            _hint.gameObject.SetActive(false);
            _strip.anchoredPosition = new Vector2(_target, 0);
            Sound.Play(_won.Rarity >= Rarity.Epic ? Sfx.Unlock : Sfx.Cash, null, 1f);
            _winCard.SetAsLastSibling();                       // drawn over its neighbours while it grows
        }

        void ShowReveal()
        {
            var rc = GameData.RarityColor(_won.Rarity);
            string hex = ColorUtility.ToHtmlStringRGB(rc);
            _reveal = Hud.Panel("Reveal", transform, Palette.UiPanel, new Vector2(0.5f, 0.5f), new Vector2(-300, -CardH / 2 - 190), new Vector2(600, 150));
            string head = _duplicate
                ? $"<color=#{hex}>{_won.Rarity.ToString().ToUpperInvariant()}</color>  {_won.Name.ToUpperInvariant()}  (YOU HAVE IT)"
                : $"NEW!  <color=#{hex}>{_won.Rarity.ToString().ToUpperInvariant()}</color>  {_won.Name.ToUpperInvariant()}";
            string body = _duplicate ? _duplicateText : _won.Sub.ToUpperInvariant();
            var text = Hud.Label($"{head}\n<size=70%>{body}</size>", _reveal.transform, 24, Palette.UiText, TextAlignmentOptions.Top);
            text.rectTransform.Fill(new Vector2(16, 56), new Vector2(-16, -14));
            text.enableAutoSizing = true;
            text.fontSizeMin = 12;
            text.fontSizeMax = 24;
            var button = Hud.Panel("Continue", _reveal.transform, Palette.CashGreen, new Vector2(0.5f, 0), new Vector2(-110, 12), new Vector2(220, 40));
            var img = button.GetComponent<Image>();
            img.raycastTarget = true;
            button.AddComponent<Button>().onClick.AddListener(() => { Sound.Play(Sfx.Click); Close(); });
            _continue = button;
            Hud.Label("CONTINUE", button.transform, 18, Palette.UiText, TextAlignmentOptions.Center).rectTransform.Fill();
        }

        bool _closed;

        void Close()
        {
            if (_closed)
                return;
            _closed = true;
            IsOpen = false;
            Destroy(gameObject);
            _done?.Invoke();
        }
    }
}
