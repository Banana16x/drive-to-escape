using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Escape
{
    public enum MapIcon { Player, Police, Air, LastSeen, Vehicle, Repair, Ramp, PowerUp, Heist, Hideout, Meteor, Mascot, Checkpoint, Tornado, Wash, Taxi, Hideout2 }

    /// <summary>
    /// The round minimap (bottom-left) and the full world map (M / Tab). Both draw the
    /// World's map texture turned 45° so roads run the same way as on screen, with
    /// icons for the player, police, where the police last saw you, vehicles to
    /// take and Gas &amp; Repair stations.
    /// </summary>
    public class Minimap : MonoBehaviour
    {
        const float MiniSize = 220f;          // bigger (user: the map was too small)
        const float MiniRange = 110f;         // world units from the centre to the minimap edge
        const float FullSize = 600f;
        const float CameraYaw = 45f;          // the game camera looks along world (+1, 0, +1)

        class View
        {
            public RectTransform Root, Rotator;
            public RawImage Map;
            public float Scale;               // UI pixels per world unit
            public readonly List<Image> Icons = new();
        }

        View _mini, _full;
        RectTransform _fullRoot;
        Texture2D _texture;

        TextMeshProUGUI _radar;

        public bool FullOpen => _fullRoot != null && _fullRoot.gameObject.activeSelf;

        public void Build(Transform runUi, Transform overlay)
        {
            // Minimap: a circle masked view, bottom-left.
            var frame = Hud.Panel("Minimap", runUi, Palette.UiOutline, new Vector2(0, 0), new Vector2(16, 16), new Vector2(MiniSize + 14, MiniSize + 14));
            frame.GetComponent<Image>().sprite = UiSprites.Circle();
            frame.GetComponent<Image>().type = Image.Type.Simple;
            _mini = MakeView(frame.transform, MiniSize, MiniSize / 2f / MiniRange, circle: true);

            // Full map: a big square in the middle of the screen.
            var dim = new GameObject("WorldMap", typeof(RectTransform), typeof(Image));
            dim.transform.SetParent(overlay, false);
            _fullRoot = (RectTransform)dim.transform;
            _fullRoot.Fill();
            dim.GetComponent<Image>().color = Palette.UiDim;
            dim.GetComponent<Image>().raycastTarget = false;
            var box = Hud.Panel("Frame", dim.transform, Palette.UiPanel, new Vector2(0.5f, 0.5f), new Vector2(-FullSize / 2f - 10, -FullSize / 2f - 10), new Vector2(FullSize + 20, FullSize + 20));
            // The whole island, turned 45°, fits inside the square.
            _full = MakeView(box.transform, FullSize, FullSize / (World.MapSize * 1.42f), circle: false);
            var title = Hud.Label("MAP", box.transform, 26, Palette.Accent, TextAlignmentOptions.TopLeft);
            title.rectTransform.Fill(new Vector2(18, 0), new Vector2(0, -12));
            _radar = Hud.Label("", box.transform, 14, Palette.UiText, TextAlignmentOptions.TopRight);
            _radar.rectTransform.Fill(new Vector2(0, 0), new Vector2(-18, -14));
            var legend = Hud.Label(
                $"<color=#{Hex(Palette.Accent)}>YOU</color>   <color=#{Hex(Palette.Danger)}>POLICE</color>   <color=#{Hex(Palette.Radio)}>LAST SEEN</color>   " +
                $"<color=#{Hex(Palette.Nitro)}>VEHICLES</color>   <color=#{Hex(Palette.RepairGreen)}>REPAIR</color>   <color=#{Hex(Palette.Cone)}>RAMPS</color>\nM / TAB  CLOSE",
                box.transform, 12, Palette.UiText, TextAlignmentOptions.Bottom);
            legend.rectTransform.Fill(new Vector2(10, 12), new Vector2(-10, 0));
            dim.SetActive(false);
        }

        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        /// <summary>Weather radar in the map's corner: what it's doing now, and what's rolling in.</summary>
        void UpdateRadar()
        {
            var w = Weather.Instance;
            string text = $"<color=#{Hex(Palette.Accent)}>WEATHER RADAR</color>\nNOW: {Coloured(Weather.Current)}";
            var f = w != null ? w.Forecast : null;
            if (f == null)
                text += "\nNEXT: NO CHANGE";
            else
            {
                var (kind, secs) = f.Value;
                int s = Mathf.CeilToInt(secs);
                text += $"\nNEXT: {Coloured(kind)} IN {s / 60}:{s % 60:00}";
                // A storm or sandstorm close by: the warning blinks.
                if (secs < 15f && kind is WeatherKind.Storm or WeatherKind.Sandstorm or WeatherKind.Snow && Time.unscaledTime % 0.8f < 0.5f)
                    text += $"\n<color=#{Hex(Palette.Danger)}>INCOMING!</color>";
            }
            _radar.text = text;
        }

        static string Coloured(WeatherKind k)
        {
            var (name, c) = k switch
            {
                WeatherKind.Rain => ("RAIN", Palette.Hex("6FA8F2")),
                WeatherKind.Storm => ("STORM", Palette.Hex("B58CF2")),
                WeatherKind.Fog => ("FOG", Palette.Hex("C8CCD4")),
                WeatherKind.Snow => ("SNOW", Palette.White),
                WeatherKind.Sandstorm => ("SANDSTORM", Palette.Hex("E2A85A")),
                _ => ("CLEAR", Palette.Hex("F2D230")),
            };
            return $"<color=#{Hex(c)}>{name}</color>";
        }

        View MakeView(Transform parent, float size, float scale, bool circle)
        {
            var v = new View { Scale = scale };
            var maskGo = new GameObject("Mask", typeof(RectTransform), typeof(Image), typeof(Mask));
            maskGo.transform.SetParent(parent, false);
            v.Root = (RectTransform)maskGo.transform;
            v.Root.anchorMin = v.Root.anchorMax = v.Root.pivot = new Vector2(0.5f, 0.5f);
            v.Root.sizeDelta = new Vector2(size, size);
            var maskImage = maskGo.GetComponent<Image>();
            maskImage.sprite = circle ? UiSprites.Circle() : UiSprites.White();
            maskImage.raycastTarget = false;
            maskGo.GetComponent<Mask>().showMaskGraphic = false;

            v.Rotator = new GameObject("Rotator", typeof(RectTransform)).GetComponent<RectTransform>();
            v.Rotator.SetParent(v.Root, false);
            v.Rotator.anchorMin = v.Rotator.anchorMax = v.Rotator.pivot = new Vector2(0.5f, 0.5f);
            v.Rotator.sizeDelta = Vector2.zero;
            v.Rotator.localRotation = Quaternion.Euler(0f, 0f, CameraYaw);

            v.Map = new GameObject("Map", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            v.Map.transform.SetParent(v.Rotator, false);
            v.Map.rectTransform.anchorMin = v.Map.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            v.Map.rectTransform.pivot = Vector2.zero;
            v.Map.rectTransform.sizeDelta = Vector2.one * World.MapSize * scale;
            v.Map.raycastTarget = false;
            return v;
        }

        /// <summary>Sets the map picture for a new world.</summary>
        public void SetWorld(World world)
        {
            if (_texture != null)
                Destroy(_texture);
            _texture = world.BuildMapTexture();
            _mini.Map.texture = _texture;
            _full.Map.texture = _texture;
        }

        public void ToggleFull() => _fullRoot.gameObject.SetActive(!_fullRoot.gameObject.activeSelf);
        public void CloseFull() => _fullRoot.gameObject.SetActive(false);

        /// <summary>Recentres on the player and redraws the icons.</summary>
        public void Refresh(Vector3 player, float yaw, IReadOnlyList<(Vector3 pos, MapIcon icon)> icons)
        {
            Draw(_mini, player, player, yaw, icons, 1f);
            if (FullOpen)
                UpdateRadar();
            if (FullOpen)
                Draw(_full, new Vector3(World.MapSize / 2f, 0f, World.MapSize / 2f), player, yaw, icons, 0.85f);
        }

        void Draw(View v, Vector3 center, Vector3 player, float yaw, IReadOnlyList<(Vector3 pos, MapIcon icon)> icons, float iconScale)
        {
            v.Map.rectTransform.anchoredPosition = new Vector2(-center.x, -center.z) * v.Scale;
            int used = 0;
            Place(v, used++, player - center, MapIcon.Player, yaw, iconScale);
            foreach (var (pos, icon) in icons)
            {
                var offset = pos - center;
                // The minimap only shows what's inside its circle.
                if (v == _mini && new Vector2(offset.x, offset.z).magnitude > MiniRange * 0.95f)
                    continue;
                Place(v, used++, offset, icon, 0f, iconScale);
            }
            for (int i = used; i < v.Icons.Count; i++)
                v.Icons[i].gameObject.SetActive(false);
            v.Icons[0].transform.SetAsLastSibling();          // the player is drawn on top
        }

        void Place(View v, int index, Vector3 offset, MapIcon icon, float yaw, float iconScale)
        {
            while (v.Icons.Count <= index)
            {
                var img = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                img.transform.SetParent(v.Rotator, false);
                img.raycastTarget = false;
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                v.Icons.Add(img);
            }
            var image = v.Icons[index];
            image.gameObject.SetActive(true);
            image.rectTransform.anchoredPosition = new Vector2(offset.x, offset.z) * v.Scale;
            bool flash = Time.unscaledTime % 0.5f < 0.25f;
            (Sprite sprite, Color color, float size) look = icon switch
            {
                MapIcon.Player => (UiSprites.Arrow(), Palette.Accent, 26f),
                MapIcon.Police => (UiSprites.Circle(), flash ? Palette.Danger : Palette.SirenBlue, 14f),
                MapIcon.Air => (UiSprites.Circle(), flash ? Palette.Danger : Palette.SirenBlue, 18f),
                MapIcon.LastSeen => (UiSprites.Circle(), new Color(Palette.Radio.r, Palette.Radio.g, Palette.Radio.b, 0.55f), 26f),
                MapIcon.Vehicle => (UiSprites.Circle(), Palette.Nitro, 11f),
                MapIcon.Repair => (UiSprites.Circle(), Palette.RepairGreen, 14f),
                MapIcon.PowerUp => (UiSprites.Circle(), Palette.Hex("F2A230"), 12f),
                MapIcon.Heist => (UiSprites.Circle(), flash ? Palette.Accent : Palette.White, 22f),
                MapIcon.Meteor => (UiSprites.Circle(), flash ? Palette.Danger : Palette.Fire, 16f),
                MapIcon.Taxi => (UiSprites.Circle(), flash ? Palette.Accent : Palette.CashGreen, 20f),
                MapIcon.Hideout2 => (UiSprites.Circle(), Palette.Hex("6BFF7A"), 13f),
                MapIcon.Wash => (UiSprites.Circle(), Palette.Hex("4AA8FF"), 13f),
                MapIcon.Tornado => (UiSprites.Circle(), flash ? Palette.Danger : Palette.Hex("A6A39D"), 24f),
                MapIcon.Checkpoint => (UiSprites.Circle(), flash ? Palette.Accent : Palette.White, 20f),
                MapIcon.Mascot => (UiSprites.Circle(), Palette.Hex("FF7EB6"), 13f),
                MapIcon.Hideout => (UiSprites.Circle(), flash ? Palette.RepairGreen : Palette.White, 22f),
                _ => (UiSprites.Circle(), Palette.Cone, 8f),
            };
            image.sprite = look.sprite;
            image.color = look.color;
            image.rectTransform.sizeDelta = Vector2.one * look.size * iconScale;
            // Arrow sprites point up (world +Z here); Unity yaw turns clockwise, UI rotation counter-clockwise.
            image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -yaw);
        }

        void OnDestroy()
        {
            if (_texture != null)
                Destroy(_texture);
        }
    }
}
