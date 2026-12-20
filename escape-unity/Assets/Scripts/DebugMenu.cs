using System;
using TMPro;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;

namespace Escape
{
    /// <summary>
    /// Developer tools, only in the Editor and development builds. F1 opens a panel
    /// of buttons (stars, cash, spawn police units, swap to any vehicle, heal, god
    /// mode, weather, recharge ability); F2 toggles a telemetry readout: frame rate
    /// and memory, the car's speed / gear / slip / grip, the pursuit state and how
    /// many cars are alive.
    /// </summary>
    public class DebugMenu : MonoBehaviour
    {
        GameManager _game;
        GameObject _panel;
        RectTransform _buttons;
        TextMeshProUGUI _telemetry;
        float _fps = 60f;
        int _vehicleIndex;

        public static bool Allowed => Application.isEditor || Debug.isDebugBuild;

        public void Build(GameManager game)
        {
            _game = game;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            _panel = Hud.Panel("DebugPanel", transform, new Color(0.08f, 0.09f, 0.13f, 0.92f), new Vector2(0, 0.5f), new Vector2(330, -300), new Vector2(250, 600));
            _panel.GetComponent<Image>().raycastTarget = true;
            Hud.Label("DEBUG  (F1)", _panel.transform, 16, Palette.Danger, TextAlignmentOptions.Top).rectTransform.Fill(Vector2.zero, new Vector2(0, -8));
            var grid = new GameObject("Buttons", typeof(RectTransform), typeof(VerticalLayoutGroup));
            grid.transform.SetParent(_panel.transform, false);
            _buttons = (RectTransform)grid.transform;
            _buttons.Fill(new Vector2(10, 10), new Vector2(-10, -34));
            var layout = grid.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 4;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;

            Button("+1 STAR", () => _game.DebugAddStars(1));
            Button("-1 STAR", () => _game.DebugAddStars(-1));
            Button("+$1000", () => _game.DebugAddCash(1000));
            foreach (PursuitUnit unit in Enum.GetValues(typeof(PursuitUnit)))
            {
                var u = unit;
                Button($"SPAWN {u.ToString().ToUpperInvariant()}", () => _game.DebugSpawn(u));
            }
            Button("NEXT VEHICLE", () =>
            {
                _vehicleIndex = (_vehicleIndex + 1) % GameData.Vehicles.Length;
                _game.DebugSwapVehicle(GameData.Vehicles[_vehicleIndex]);
            });
            Button("HEAL + NITRO", () => _game.DebugHeal());
            Button("GOD MODE ON/OFF", () => _game.DebugGodMode = !_game.DebugGodMode);
            Button("RECHARGE POWER", () => _game.DebugRechargeAbility());
            Button("NEXT WEATHER", () =>
            {
                var next = (WeatherKind)(((int)Weather.Current + 1) % Enum.GetValues(typeof(WeatherKind)).Length);
                Weather.Instance?.Set(next);
            });
            Button("LOSE POLICE NOW", () => PoliceCar.LoseTrack(_game.PlayerBody != null ? _game.PlayerBody.position + Vector3.right * 200f : Vector3.zero, 12f));
            _panel.SetActive(false);

            _telemetry = Hud.Label("", transform, 12, Palette.UiText, TextAlignmentOptions.TopRight);
            Hud.Place(_telemetry.rectTransform, new Vector2(1, 1), new Vector2(-470, -150), new Vector2(400, 330));
            _telemetry.gameObject.SetActive(false);
        }

        void Button(string text, Action onClick)
        {
            var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button), typeof(LayoutElement));
            go.transform.SetParent(_buttons, false);
            go.GetComponent<LayoutElement>().preferredHeight = 30;
            var img = go.GetComponent<Image>();
            img.sprite = UiSprites.RoundedBox();
            img.type = Image.Type.Sliced;
            img.color = Palette.MenuGrey;
            go.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(() =>
            {
                Sound.Play(Sfx.Click);
                onClick();
            });
            Hud.Label(text, go.transform, 12, Palette.UiText, TextAlignmentOptions.Center).rectTransform.Fill();
        }

        void Update()
        {
            if (GameInput.DebugMenu.WasPressedThisFrame())
                _panel.SetActive(!_panel.activeSelf);
            if (GameInput.Telemetry.WasPressedThisFrame())
                _telemetry.gameObject.SetActive(!_telemetry.gameObject.activeSelf);
            if (Time.unscaledDeltaTime > 0f)
                _fps = Mathf.Lerp(_fps, 1f / Time.unscaledDeltaTime, 0.05f);
            if (_telemetry.gameObject.activeSelf)
                _telemetry.text = _game.Telemetry(_fps, Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f));
        }
    }
}
