using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A police surveillance drone (7+ stars): a small, fast quadcopter that flies to
    /// the player and hovers overhead with flashing lights and a spotlight. While one
    /// is close and not blinded (smoke, cloak, disguise), the police always know where
    /// you are. It can't be rammed; an EMP knocks it out of the sky. After a while its
    /// battery runs low and it flies off.
    /// </summary>
    public class PoliceDrone : MonoBehaviour
    {
        const float Height = 7f, Speed = 38f, WatchRadius = 22f, Battery = 40f;

        public bool Watching { get; private set; }
        public bool Gone { get; private set; }

        Transform _body, _red, _blue;
        Transform[] _rotors;
        Light _spot;
        float _age, _fall = -1f;
        Vector3 _vel, _leaveDir;

        public static PoliceDrone Spawn(Vector3 at, Transform parent)
        {
            var go = new GameObject("PoliceDrone");
            go.transform.SetParent(parent, false);
            go.transform.position = at + Vector3.up * Height;
            go.transform.localScale = Vector3.one * 1.8f;
            var d = go.AddComponent<PoliceDrone>();
            d.Build();
            return d;
        }

        void Build()
        {
            _body = Part(transform, Vector3.zero, new Vector3(0.9f, 0.3f, 0.9f), Palette.PoliceDark);
            Part(transform, new Vector3(0f, 0.18f, 0f), new Vector3(0.5f, 0.1f, 0.5f), Palette.White);
            _rotors = new Transform[4];
            int i = 0;
            foreach (var (x, z) in new[] { (-0.75f, -0.75f), (0.75f, -0.75f), (-0.75f, 0.75f), (0.75f, 0.75f) })
            {
                Part(transform, new Vector3(x * 0.6f, 0f, z * 0.6f), new Vector3(0.12f, 0.08f, 0.9f), Palette.PoliceDark).localRotation = Quaternion.Euler(0f, x * z > 0f ? 45f : -45f, 0f);
                _rotors[i++] = Part(transform, new Vector3(x, 0.12f, z), new Vector3(0.7f, 0.03f, 0.08f), Palette.Steel);
            }
            _red = Part(transform, new Vector3(-0.3f, -0.2f, 0f), new Vector3(0.18f, 0.12f, 0.18f), Palette.SirenRed);
            _blue = Part(transform, new Vector3(0.3f, -0.2f, 0f), new Vector3(0.18f, 0.12f, 0.18f), Palette.SirenBlue);
            _spot = new GameObject("Spot").AddComponent<Light>();
            _spot.transform.SetParent(transform, false);
            _spot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _spot.type = LightType.Spot;
            _spot.spotAngle = 45f;
            _spot.range = 16f;
            _spot.color = Palette.Headlight;
            _spot.intensity = 0f;
            _spot.shadows = LightShadows.None;
        }

        static Transform Part(Transform parent, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
            return go.transform;
        }

        /// <summary>Hit by an EMP: the rotors stop and it drops.</summary>
        public void KnockOut()
        {
            if (_fall >= 0f || Gone)
                return;
            _fall = 0f;
            Watching = false;
            Effects.Sparkle(transform.position, Palette.NeonCyan, 20, 2f);
        }

        /// <summary>One frame. Follows the player and reports whether it can see them.</summary>
        public void Tick(Vector3 player, float dt)
        {
            if (Gone)
                return;
            _age += dt;
            if (_fall >= 0f)
            {
                // Falling out of the sky, then a small bang.
                _fall += dt;
                transform.position += Vector3.down * (4f + _fall * 14f) * dt;
                transform.Rotate(200f * dt, 0f, 150f * dt);
                if (transform.position.y < 0.3f)
                    Crash();
                return;
            }
            Vector3 goal;
            if (_age > Battery)
            {
                // Low battery: off it goes, climbing away.
                if (_leaveDir == Vector3.zero)
                    _leaveDir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                goal = transform.position + _leaveDir * 30f + Vector3.up * 3f;
                if (_age > Battery + 6f)
                {
                    Gone = true;
                    Destroy(gameObject);
                    return;
                }
            }
            else
                // Smoke, cloak or disguise: it loses you too, and hunts round the last sighting.
                goal = (PoliceCar.Blind ? PoliceCar.LastKnown : player) + Vector3.up * Height + new Vector3(Mathf.Sin(_age * 1.3f), 0f, Mathf.Cos(_age * 1.1f)) * 3f;
            var want = Vector3.ClampMagnitude((goal - transform.position) * 2.5f, Speed);
            _vel = Vector3.MoveTowards(_vel, want, 60f * dt);
            transform.position += _vel * dt;
            // Tilt into its movement, spin the rotors, flash the lights.
            transform.rotation = Quaternion.Euler(_vel.z * 0.6f, 0f, -_vel.x * 0.6f);
            foreach (var r in _rotors)
                r.localRotation = Quaternion.Euler(0f, _age * 2200f, 0f);
            bool redOn = Time.time % 0.4f < 0.2f;
            _red.gameObject.SetActive(redOn);
            _blue.gameObject.SetActive(!redOn);
            var flat = player - transform.position;
            flat.y = 0f;
            Watching = _age <= Battery && flat.magnitude < WatchRadius && !PoliceCar.Blind;
            _spot.intensity = Watching ? 25f * Mathf.Max(0.3f, DayNight.Night) : 0f;
            _spot.transform.rotation = Quaternion.LookRotation(player - _spot.transform.position);
        }

        void Crash()
        {
            Gone = true;
            Effects.Debris(transform.position, Palette.PoliceDark, 10, Vector3.up * 4f);
            Effects.Fire(transform.position, Vector3.up, 6, 1f);
            Sound.Play(Sfx.Pop, transform.position, 1f, 0.6f);
            Destroy(gameObject);
        }
    }
}
