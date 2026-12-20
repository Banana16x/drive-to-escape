using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The tin cans off the back of a wedding car: rammed, the strings break and the cans go bouncing and
    /// rolling all over the road behind it. They lie there for a while. A police car that drives over one at
    /// speed gets it under a wheel and is thrown off line for a moment; the player just kicks them about.
    /// Moved by this script, not by physics. One scatter at a time.
    /// </summary>
    public class TinCans : MonoBehaviour
    {
        public const int Cans = 10, TripBonus = 30;
        public const float Lies = 22f, Reach = 1.7f, TripSpeed = 6f;

        class Can
        {
            public Transform T;
            public Vector3 Velocity, Spin;
            public bool Rolling;
        }

        readonly List<Can> _cans = new();
        readonly HashSet<PoliceCar> _tripped = new();
        float _gone = -1f, _clatter;

        public bool Out => Time.time < _gone;
        public int Trips { get; private set; }
        public int Count => _cans.Count;
        public Vector3 CanAt(int i) => _cans[i].T.position;

        /// <summary>A police car has gone over a can (once per police car per scatter).</summary>
        public event System.Action<PoliceCar> Tripped;

        /// <summary>The strings have gone: the cans fly off from here, back along the road.</summary>
        public void Begin(Vector3 from, Vector3 back)
        {
            var silver = Materials.For(Palette.Hex("C9CED6"));
            var label = Materials.For(Palette.Hex("E2483C"));
            back = new Vector3(back.x, 0f, back.z).normalized;
            var side = Vector3.Cross(Vector3.up, back);
            for (int i = 0; i < Cans; i++)
            {
                if (i >= _cans.Count)
                {
                    // Drawn fat (a real tin can could not be seen from the camera): silver, with a red label.
                    var t = new GameObject("TinCan").transform;
                    t.SetParent(transform, false);
                    Part(t, new Vector3(0.62f, 0.42f, 0.62f), silver);
                    Part(t, new Vector3(0.64f, 0.2f, 0.64f), label);
                    _cans.Add(new Can { T = t });
                }
                var c = _cans[i];
                c.T.gameObject.SetActive(true);
                c.T.localScale = Vector3.one;
                c.T.position = new Vector3(from.x, 0.6f, from.z) + side * Random.Range(-0.8f, 0.8f);
                c.Velocity = back * Random.Range(3f, 13f) + side * Random.Range(-5f, 5f) + Vector3.up * Random.Range(3f, 7f);
                c.Spin = Random.insideUnitSphere * 600f;
                c.Rolling = true;
            }
            _gone = Time.time + Lies;
            _tripped.Clear();
            Sound.Play(Sfx.Ricochet, from, 0.8f, 1.3f);
        }

        static void Part(Transform parent, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void Kick(Can c, Vector3 velocity)
        {
            c.Velocity = new Vector3(velocity.x, 0f, velocity.z) * 0.6f + new Vector3(Random.Range(-3f, 3f), Random.Range(3f, 6f), Random.Range(-3f, 3f));
            c.Spin = Random.insideUnitSphere * 700f;
            c.Rolling = true;
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police)
        {
            if (_gone < 0f)
                return;
            float left = _gone - Time.time;
            _clatter -= dt;
            foreach (var c in _cans)
            {
                if (!c.T.gameObject.activeSelf)
                    continue;
                if (left <= 0f)
                {
                    c.T.gameObject.SetActive(false);        // swept up
                    continue;
                }
                if (left < 0.5f)
                    c.T.localScale = Vector3.one * (left / 0.5f);
                if (c.Rolling)
                {
                    // Bouncing, then rolling to a stop on its side.
                    c.Velocity += Vector3.down * (22f * dt);
                    var p = c.T.position + c.Velocity * dt;
                    c.T.Rotate(c.Spin * dt, Space.Self);
                    if (p.y < 0.32f)
                    {
                        p.y = 0.32f;
                        c.Velocity = new Vector3(c.Velocity.x * 0.72f, Mathf.Abs(c.Velocity.y) > 2f ? -c.Velocity.y * 0.4f : 0f, c.Velocity.z * 0.72f);
                        if (c.Velocity.sqrMagnitude < 0.6f)
                        {
                            c.Rolling = false;
                            c.T.rotation = Quaternion.Euler(90f, c.T.eulerAngles.y, 0f);
                        }
                    }
                    c.T.position = p;
                    continue;
                }
                // Lying in the road. The player just sends it flying; a police car at speed trips on it.
                var at = c.T.position;
                if (car != null && !car.Flying && car.Altitude < 1f && car.Speed > 3f
                    && new Vector2(car.transform.position.x - at.x, car.transform.position.z - at.z).sqrMagnitude < Reach * Reach)
                {
                    Kick(c, car.Velocity);
                    if (_clatter <= 0f)
                    {
                        _clatter = 0.15f;
                        Sound.Play(Sfx.Ricochet, at, 0.4f, 1.6f);
                    }
                    continue;
                }
                if (police == null)
                    continue;
                foreach (var cop in police)
                {
                    if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.Speed < TripSpeed
                        || new Vector2(cop.transform.position.x - at.x, cop.transform.position.z - at.z).sqrMagnitude > Reach * Reach)
                        continue;
                    Kick(c, cop.Velocity);
                    Sound.Play(Sfx.Ricochet, at, 0.5f, 1.1f);
                    if (_tripped.Add(cop))
                    {
                        // Under a wheel: off line for a moment.
                        cop.Knock(cop.transform.right * (Random.value < 0.5f ? -5f : 5f), 0.3f);
                        Trips++;
                        Tripped?.Invoke(cop);
                    }
                    break;
                }
            }
        }
    }
}
