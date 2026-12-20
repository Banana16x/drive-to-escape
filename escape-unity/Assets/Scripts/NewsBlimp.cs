using TMPro;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The Channel 7 news blimp. Once a chase is worth reporting (2 stars) it drifts in and hangs in
    /// the corner of the view, covering it live: an LED board under the gondola shows your wanted
    /// stars and a scrolling "BREAKING" ticker about where you are, what you're driving and how
    /// many units are after you. It leaves again if the heat dies down.
    /// </summary>
    [DefaultExecutionOrder(1000)]                         // after the camera has moved this frame, so it never trails it
    public class NewsBlimp : MonoBehaviour
    {
        public const int FromStars = 2;
        // Above the tallest thing the city builds (7 floors x 2 m + roof clutter is about 16 m): the board hangs
        // 7 m under the hull, so nothing ever cuts through it. A taller building type means a higher blimp.
        const float Altitude = 25f;
        const float BoardWidth = 15.2f, BoardHeight = 3.5f;
        const int Pips = 10, Window = 16;                // LED stars, and how many ticker letters fit

        Transform _root, _hull, _board;
        TextMeshPro _ticker, _live, _name;
        MeshRenderer[] _pips;
        Material _pipOn, _pipOff;
        string _headline = "", _story = "", _shown = "";
        readonly char[] _letters = new char[Window];
        float _scroll, _away = 1f;                       // 1 = parked off screen, 0 = on station
        int _stars, _lastStart = -1;
        bool _onAir;

        public bool OnAir => _onAir;
        public string Headline => _headline;
        public string TickerText => _shown;
        public Vector3 Position => _root != null ? _root.position : Vector3.zero;
        /// <summary>+1 when the nose points screen-left (arriving / on station), -1 when it has turned to leave.</summary>
        public float Heading => _hull != null ? _hull.localScale.x : 1f;

        void Awake()
        {
            _root = new GameObject("Blimp").transform;
            _root.SetParent(transform, false);
            // The hull is its own child so it can be turned round: nose first on the way in, nose first on the way out.
            _hull = new GameObject("Hull").transform;
            _hull.SetParent(_root, false);
            var white = Materials.For(Palette.Hex("F4F4F4"));
            var red = Materials.For(Palette.Hex("D8322A"));
            var dark = Materials.For(Palette.Hex("15161C"));
            // Hull (nose towards -x), a red band round it, three tail fins and the gondola.
            Part(PrimitiveType.Sphere, Vector3.zero, new Vector3(15f, 4.4f, 4.4f), white, _hull);
            Part(PrimitiveType.Sphere, Vector3.zero, new Vector3(4.2f, 4.48f, 4.48f), red, _hull);
            Part(PrimitiveType.Cube, new Vector3(6.7f, 1.5f, 0f), new Vector3(2.2f, 1.9f, 0.25f), red, _hull);
            Part(PrimitiveType.Cube, new Vector3(6.7f, -1.5f, 0f), new Vector3(2.2f, 1.9f, 0.25f), red, _hull);
            Part(PrimitiveType.Cube, new Vector3(6.7f, 0f, 0f), new Vector3(2.2f, 0.25f, 4f), red, _hull);
            Part(PrimitiveType.Cube, new Vector3(-0.6f, -2.5f, 0f), new Vector3(3.2f, 0.9f, 1.4f), dark, _hull);
            // (Not under the hull: it must never be mirrored, or it would read backwards.)
            _name = Text("NEWS 7", 13f, Palette.Hex("15161C"), new Vector3(-4.4f, 0.1f, -2.25f), _root);
            _name.fontStyle = FontStyles.Bold;

            // The LED board hangs under the gondola on two struts.
            _board = new GameObject("Board").transform;
            _board.SetParent(_root, false);
            _board.localPosition = new Vector3(0f, -5.3f, 0f);
            foreach (float x in new[] { -5.5f, 5.5f })
                Part(PrimitiveType.Cube, new Vector3(x, -3.1f, 0f), new Vector3(0.14f, 1.6f, 0.14f), dark, _root);
            Part(PrimitiveType.Cube, Vector3.zero, new Vector3(BoardWidth + 0.5f, BoardHeight + 0.5f, 0.3f), Materials.For(Palette.Hex("2A2C33")), _board);
            Part(PrimitiveType.Cube, new Vector3(0f, 0f, -0.05f), new Vector3(BoardWidth, BoardHeight, 0.3f), dark, _board);
            _pipOn = Materials.Emissive(Palette.Accent, 2.2f);
            _pipOff = Materials.For(Palette.Hex("3A3320"));
            _pips = new MeshRenderer[Pips];
            for (int i = 0; i < Pips; i++)
            {
                var pip = Part(PrimitiveType.Cube, new Vector3(-2.6f + i * 1.0f, 0.85f, -0.24f), new Vector3(0.56f, 0.56f, 0.06f), _pipOff, _board);
                pip.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);      // little LED diamonds
                _pips[i] = pip.GetComponent<MeshRenderer>();
            }
            _live = Text("LIVE", 10f, Palette.Hex("FF4A3C"), new Vector3(-5.6f, 0.85f, -0.26f), _board);
            _ticker = Text("", 12.5f, Palette.Hex("FFB23C"), new Vector3(0f, -0.75f, -0.26f), _board);
            _root.gameObject.SetActive(false);
        }

        static GameObject Part(PrimitiveType type, Vector3 pos, Vector3 size, Material mat, Transform parent)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // no giant shadow sliding over the chase
            return go;
        }

        static TextMeshPro Text(string s, float size, Color c, Vector3 pos, Transform parent)
        {
            var t = new GameObject("Text").AddComponent<TextMeshPro>();
            t.transform.SetParent(parent, false);
            t.transform.localPosition = pos;
            if (Hud.Font != null)
                t.font = Hud.Font;
            t.text = s;
            t.fontSize = size;
            t.color = c;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.rectTransform.sizeDelta = new Vector2(BoardWidth, 1.8f);
            return t;
        }

        /// <summary>
        /// The game tells the newsroom what's going on (every frame of a police run). where is a ready
        /// phrase ("DOWNTOWN", "IN THE DESERT"), suspect likewise ("DRIVING AN SUV", "ON FOOT").
        /// </summary>
        public void Report(int stars, bool seen, string where, string suspect, int units)
        {
            _stars = stars;
            _onAir = stars >= FromStars;
            string story = !seen ? "POLICE HAVE LOST THE SUSPECT"
                : stars >= 10 ? "THE ARMY HAS BEEN CALLED IN"
                : stars >= 6 ? "HEAVY UNITS JOIN THE CHASE"
                : "POLICE CHASE";
            string place = string.IsNullOrEmpty(where) ? "" : " " + where;
            string pursuit = units <= 0 ? "NO UNITS IN SIGHT" : units == 1 ? "1 UNIT IN PURSUIT" : $"{units} UNITS IN PURSUIT";
            SetHeadline($"BREAKING: {story}{place}  ***  SUSPECT {suspect}  ***  {pursuit}  ***  ", story);
        }

        /// <summary>The story's over: one last headline stays on the board.</summary>
        public void SignOff(string how) => SetHeadline($"BREAKING: {how}  ***  MORE AT ELEVEN  ***  ", "SIGNOFF:" + how);

        /// <summary>
        /// Only a new story (the suspect is lost, the heat goes up a tier, the run ends) starts the ticker
        /// again from the top. Details changing - the district, the car, the number of units - just carry
        /// on scrolling, or a busy chase would never get past "BREAKING: POLICE".
        /// </summary>
        void SetHeadline(string text, string story)
        {
            if (text == _headline)
                return;
            if (story != _story || _headline.Length == 0)
            {
                _scroll = 0f;
                _story = story;
            }
            else
                _scroll %= text.Length;
            _headline = text;
            _lastStart = -1;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null)
                return;
            _away = Mathf.MoveTowards(_away, _onAir ? 0f : 1f, Time.deltaTime * 0.35f);
            bool show = _away < 0.999f;
            if (show != _root.gameObject.activeSelf)
                _root.gameObject.SetActive(show);
            if (!show)
                return;
            // Locked to its spot in the view (no spring: at chase speed a lagging blimp slid across the HUD),
            // sliding in and out from the side on an eased curve, with a lazy sway.
            float fly = Mathf.SmoothStep(0f, 1f, _away);
            _root.position = Station(cam) + cam.transform.right * (70f * fly)
                             + new Vector3(Mathf.Sin(Time.time * 0.5f), Mathf.Sin(Time.time * 0.8f) * 0.5f, Mathf.Cos(Time.time * 0.37f)) * 0.8f;
            // Broadside to the camera, and the board square on to it so the ticker reads straight.
            var right = cam.transform.right;
            right.y = 0f;
            _root.rotation = Quaternion.LookRotation(Vector3.Cross(right.normalized, Vector3.up), Vector3.up);
            _board.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
            // Nose first: it comes in from the right pointing left, and turns round to leave.
            float heading = _onAir ? 1f : -1f;
            _hull.localScale = new Vector3(heading, 1f, 1f);
            _name.transform.localPosition = new Vector3(-4.4f * heading, 0.1f, -2.25f);

            for (int i = 0; i < Pips; i++)
                _pips[i].sharedMaterial = i < _stars ? _pipOn : _pipOff;
            _live.alpha = Time.time % 1f < 0.6f ? 1f : 0.15f;                         // the LIVE light blinks
            if (_headline.Length == 0)
                return;
            _scroll += Time.deltaTime * 9f;                                           // letters per second
            int start = (int)_scroll % _headline.Length;
            if (start == _lastStart)
                return;
            _lastStart = start;
            for (int i = 0; i < Window; i++)
                _letters[i] = _headline[(start + i) % _headline.Length];
            _ticker.SetCharArray(_letters, 0, Window);
            _shown = new string(_letters);
        }

        /// <summary>The world point (at blimp height) that shows up at the top right of the view,
        /// in the free strip between the wanted stars and the cash box.</summary>
        static Vector3 Station(Camera cam)
        {
            var ray = cam.ViewportPointToRay(new Vector3(0.69f, 0.93f, 0f));
            float t = Mathf.Abs(ray.direction.y) > 0.01f ? (ray.origin.y - Altitude) / -ray.direction.y : 60f;
            return ray.origin + ray.direction * Mathf.Max(5f, t);
        }
    }
}
