using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The show a fireworks truck puts on when its load goes up: for a few seconds rockets streak up
    /// out of the crate, one after another, and burst high overhead in a different colour each time.
    /// Purely for the eyes and ears - what it does to the police is the game's business.
    /// </summary>
    public class FireworkShow : MonoBehaviour
    {
        public const float Duration = 5f;
        const float Every = 0.16f;

        static readonly Color[] Colours =
        {
            Palette.Hex("FF4FE0"), Palette.Hex("4AF0FF"), Palette.Hex("FFE04A"), Palette.Hex("6BFF7A"), Palette.Hex("FF6B4A"), Palette.Hex("B58CFF"),
        };

        class Rocket
        {
            public Transform T;
            public Vector3 Velocity;
            public float Fuse, Trail, Flash;
            public bool Burst;
            public Color Colour;
        }

        readonly List<Rocket> _rockets = new();
        readonly Stack<Transform> _spare = new();
        Material _glow, _flash;
        float _left, _next;
        int _fired;

        public bool Running => _left > 0f || _rockets.Count > 0;
        public int Fired => _fired;

        /// <summary>Lights the lot. from: the crate, in the truck's own space.</summary>
        public void Begin(Vector3 from)
        {
            _from = from;
            _left = Duration;
            _next = 0f;
        }

        Vector3 _from;

        void Launch()
        {
            _glow ??= Materials.Glow(new Color(1f, 0.95f, 0.7f, 1f));
            Transform t;
            if (_spare.Count > 0)
            {
                t = _spare.Pop();
                t.gameObject.SetActive(true);
                t.GetComponent<MeshRenderer>().sharedMaterial = _glow;
                t.localScale = Vector3.one * 0.45f;
            }
            else
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(go.GetComponent<Collider>());
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = _glow;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.transform.localScale = Vector3.one * 0.45f;
                t = go.transform;
            }
            // (Rockets belong to the world, not the truck: they keep going if it rolls on.)
            t.SetParent(transform.parent, true);
            t.position = transform.TransformPoint(_from);
            var colour = Colours[_fired % Colours.Length];
            _rockets.Add(new Rocket
            {
                T = t,
                Velocity = new Vector3(Random.Range(-7f, 7f), Random.Range(15f, 20f), Random.Range(-7f, 7f)),
                Fuse = Random.Range(0.4f, 0.65f),
                Colour = colour,
            });
            _fired++;
            Sound.Play(Sfx.Whoosh, t.position, 0.45f, Random.Range(1.5f, 2.1f));
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (_left > 0f)
            {
                _left -= dt;
                if ((_next -= dt) <= 0f)
                {
                    _next = Every;
                    Launch();
                }
            }
            for (int i = _rockets.Count - 1; i >= 0; i--)
            {
                var r = _rockets[i];
                if (r.Burst)
                {
                    // The flash: a pale ball that swells and is gone in a fifth of a second.
                    r.Flash += dt / 0.2f;
                    r.T.localScale = Vector3.one * Mathf.Lerp(1.5f, 7f, r.Flash);
                    if (r.Flash >= 1f)
                    {
                        r.T.gameObject.SetActive(false);
                        _spare.Push(r.T);
                        _rockets.RemoveAt(i);
                    }
                    continue;
                }
                r.T.position += r.Velocity * dt;
                r.Velocity += Vector3.down * (6f * dt);
                if ((r.Trail -= dt) <= 0f)
                {
                    r.Trail = 0.04f;
                    Effects.Sparkle(r.T.position, Palette.Hex("FFE9A8"), 1, 0.3f, Vector3.down * 2f);
                }
                if ((r.Fuse -= dt) > 0f)
                    continue;
                // Bang: a ball of coloured sparks, and a smaller white heart to it.
                Effects.Sparkle(r.T.position, r.Colour, 70, 14f);
                Effects.Sparkle(r.T.position, r.Colour, 30, 6f, Vector3.down * 3f);
                Effects.Sparkle(r.T.position, Palette.White, 14, 4f);
                Sound.Play(Sfx.Pop, r.T.position, 0.9f, Random.Range(0.6f, 1f));
                _flash ??= Materials.Glow(new Color(1f, 0.97f, 0.85f, 0.3f));
                r.T.GetComponent<MeshRenderer>().sharedMaterial = _flash;
                r.Burst = true;
            }
        }

        void OnDestroy()
        {
            foreach (var r in _rockets)
                if (r.T != null)
                    Destroy(r.T.gameObject);
            foreach (var t in _spare)
                if (t != null)
                    Destroy(t.gameObject);
            if (_glow != null)
                Destroy(_glow);
            if (_flash != null)
                Destroy(_flash);
        }
    }
}
