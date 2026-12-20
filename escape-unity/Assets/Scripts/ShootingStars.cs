using UnityEngine;

namespace Escape
{
    /// <summary>
    /// At night a shooting star crosses the sky every so often: a bright head with a long glowing tail,
    /// right across the view. Honk while it is up there to make a wish (one wish per star).
    /// </summary>
    [DefaultExecutionOrder(1000)]                 // placed after the camera has moved, so it never lags behind the view
    public class ShootingStars : MonoBehaviour
    {
        public const float AirTime = 3.6f, NightFrom = 0.6f;
        public const float MinGap = 45f, MaxGap = 80f;
        const float Altitude = 24f;

        Transform _star, _head;
        Material _headMat, _tailMat, _wispMat;
        float _t = -1f, _wait, _sparkle, _flare;
        Vector2 _from, _to;
        bool _wished;

        /// <summary>A star is crossing right now.</summary>
        public bool InSky => _t >= 0f;
        /// <summary>A star is up and nobody has wished on it yet.</summary>
        public bool CanWish => InSky && !_wished;
        public int Seen { get; private set; }
        /// <summary>Where it is in the view (0-1 across, 0-1 up).</summary>
        public Vector2 ViewPosition => Vector2.Lerp(_from, _to, Mathf.Clamp01(_t));

        /// <summary>A star has just appeared.</summary>
        public event System.Action Appeared;

        void Awake() => _wait = Random.Range(14f, 30f);          // the first one comes fairly soon after dark

        /// <summary>For tests: the next one comes right now (if it is night).</summary>
        public void DebugStreakNow() => _wait = 0f;

        public void Tick(float dt, bool night)
        {
            if (InSky)
            {
                _t += dt / AirTime;
                if (_t >= 1f)
                    End();
                return;
            }
            if (!night || (_wait -= dt) > 0f)
                return;
            _wait = Random.Range(MinGap, MaxGap);
            Begin();
        }

        /// <summary>The player wishes on the star. True if there was one to wish on (once per star).</summary>
        public bool Wish()
        {
            if (!CanWish)
                return false;
            _wished = true;
            _flare = 1f;
            if (_star != null)
                Effects.Sparkle(_star.position, Palette.Hex("FFF3B0"), 40, 5f);
            return true;
        }

        void Begin()
        {
            // Across the view just above the middle, left to right or right to left, dipping as it goes.
            bool leftToRight = Random.value < 0.5f;
            _from = new Vector2(leftToRight ? 0.03f : 0.97f, 0.64f);
            _to = new Vector2(leftToRight ? 0.97f : 0.03f, 0.51f);
            _t = 0f;
            _wished = false;
            _flare = 0f;
            _star = new GameObject("ShootingStar").transform;
            _star.SetParent(transform, false);
            _headMat = Materials.Glow(new Color(1f, 0.98f, 0.85f, 1f));
            _tailMat = Materials.Glow(new Color(0.8f, 0.9f, 1f, 0.55f));
            _wispMat = Materials.Glow(new Color(0.7f, 0.85f, 1f, 0.28f));
            _head = Part(PrimitiveType.Sphere, Vector3.zero, Vector3.one * 1.5f, _headMat);
            Part(PrimitiveType.Cube, new Vector3(0f, 0f, -7f), new Vector3(0.6f, 0.6f, 14f), _tailMat);
            Part(PrimitiveType.Cube, new Vector3(0f, 0f, -16f), new Vector3(0.28f, 0.28f, 32f), _wispMat);
            Seen++;
            Sound.Play(Sfx.Whoosh, null, 0.35f, 1.9f);
            Place();
            Appeared?.Invoke();
        }

        Transform Part(PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_star, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        void End()
        {
            _t = -1f;
            if (_star != null)
                Destroy(_star.gameObject);
            _star = null;
            foreach (var m in new[] { _headMat, _tailMat, _wispMat })
                if (m != null)
                    Destroy(m);
            _headMat = _tailMat = _wispMat = null;
        }

        void LateUpdate()
        {
            if (!InSky || _star == null)
                return;
            Place();
            // It fades in and out at the ends, twinkles, and flares up when it has been wished on.
            float edge = Mathf.Clamp01(Mathf.Min(_t, 1f - _t) * 7f);
            _flare = Mathf.MoveTowards(_flare, 0f, Time.deltaTime * 1.6f);
            _head.localScale = Vector3.one * (1.5f + 0.25f * Mathf.Sin(Time.time * 30f) + 2.2f * _flare) * edge;
            SetAlpha(_headMat, edge);
            SetAlpha(_tailMat, 0.55f * edge);
            SetAlpha(_wispMat, 0.28f * edge);
            if ((_sparkle -= Time.deltaTime) <= 0f)
            {
                _sparkle = 0.07f;
                Effects.Sparkle(_star.position - _star.forward * 2f, Palette.Hex("DCEBFF"), 1, 0.8f);
            }
        }

        static void SetAlpha(Material m, float a)
        {
            var c = m.color;
            c.a = a;
            m.color = c;
        }

        void Place()
        {
            var cam = Camera.main;
            if (cam == null)
                return;
            var p = OnSky(cam, Vector2.Lerp(_from, _to, _t));
            var ahead = OnSky(cam, Vector2.Lerp(_from, _to, _t + 0.03f));
            _star.position = p;
            if ((ahead - p).sqrMagnitude > 0.0001f)
                _star.rotation = Quaternion.LookRotation(ahead - p);
        }

        /// <summary>The point at star height behind this spot in the view.</summary>
        static Vector3 OnSky(Camera cam, Vector2 view)
        {
            var ray = cam.ViewportPointToRay(new Vector3(view.x, view.y, 0f));
            float t = Mathf.Abs(ray.direction.y) > 0.01f ? (ray.origin.y - Altitude) / -ray.direction.y : 60f;
            return ray.origin + ray.direction * Mathf.Max(5f, t);
        }

        /// <summary>The run is over: whatever is up there goes out.</summary>
        public void Clear() => End();

        void OnDestroy() => End();
    }
}
