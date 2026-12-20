using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// From 9 stars the police helicopters carry nets. Every so often one is dropped on where you're
    /// heading: a red ring on the road shows where it will land. Swerve out of the ring and it misses
    /// (+100). Still inside when it lands and the car is tangled: it crawls for two seconds.
    /// </summary>
    public class HeliNets : MonoBehaviour
    {
        public const int FromStars = 9, DodgeBonus = 100;
        public const float Radius = 4.6f, FallTime = 1.7f, Tangle = 2f;
        // (Lead = FallTime: a car that holds its line and speed is dead centre when it lands.)
        const float Lead = FallTime, CrawlSpeed = 5f;

        Transform _net, _ring;
        Material _ringMat;
        Vector3 _from, _target;
        float _fall = -1f, _cooldown = 6f, _tangledUntil, _groundUntil;
        PlayerCar _tangled, _aimedAt;

        /// <summary>How a net ended up. Missed: nobody was there to catch or to dodge (the driver got out, hid or changed cars).</summary>
        public enum Result { Caught, Dodged, SlidOff, Missed }

        public bool Falling => _fall >= 0f;
        public bool Tangled => _tangled != null && Time.time < _tangledUntil;
        public Vector3 Target => _target;
        public int Dropped { get; private set; }

        /// <summary>A net has just been let go (for the radio).</summary>
        public event System.Action Released;
        /// <summary>It landed: see Result.</summary>
        public event System.Action<Result> Landed;

        /// <summary>Where a net let go now comes down: where the car will be when it lands, if it holds its line and speed.</summary>
        public static Vector3 Aim(Vector3 carPos, Vector3 carVelocity)
        {
            var p = carPos + carVelocity * Lead;
            p.y = 0f;
            return p;
        }

        /// <summary>Is a car at carPos under a net landing on target?</summary>
        public static bool Covers(Vector3 target, Vector3 carPos)
        {
            carPos.y = target.y;
            return Vector3.Distance(carPos, target) < Radius;
        }

        /// <summary>For tests: the next helicopter in range drops one straight away.</summary>
        public void DebugDropNow() => _cooldown = 0f;

        /// <summary>immune: the player can't be netted right now (shield up) - the net still falls, but slides off.</summary>
        public void Tick(float dt, int wanted, PlayerCar car, IReadOnlyList<PoliceCar> police, bool immune)
        {
            if (_ring != null)
            {
                var c = _ringMat.color;
                c.a = 0.35f + 0.3f * Mathf.Sin(Time.time * 12f);
                _ringMat.color = c;
            }
            // A net on the ground (or over the car) is cleared away after a moment.
            if (_net != null && !Falling)
            {
                if (Tangled && _tangled != null)
                {
                    // Draped over the car, dragging it down to a crawl.
                    _net.position = _tangled.transform.position + Vector3.up * 1.3f;
                    var v = _tangled.Rb.linearVelocity;
                    if (v.magnitude > CrawlSpeed)
                        _tangled.Rb.linearVelocity = v.normalized * Mathf.MoveTowards(v.magnitude, CrawlSpeed, 70f * dt);
                }
                else if (Time.time > _groundUntil)
                {
                    Destroy(_net.gameObject);
                    _net = null;
                    _tangled = null;
                }
            }
            if (Falling)
            {
                _fall += dt;
                float k = Mathf.Clamp01(_fall / FallTime);
                _net.position = Vector3.Lerp(_from, _target + Vector3.up * 0.25f, k * k);      // it gathers speed on the way down
                _net.Rotate(0f, 90f * dt, 0f);
                _net.localScale = Vector3.one * Mathf.Lerp(0.45f, 1f, k);                       // and spreads open
                if (k >= 1f)
                    Land(car, immune);
                return;
            }
            // (No drop on a car the police cannot see: cloaked, or they have been sent after a decoy.)
            if (wanted < FromStars || car == null || car.Flying || car.IsBoatHull || car.Hidden || PoliceCar.Blind || !PoliceCar.PlayerSeen
                || _net != null || (_cooldown -= dt) > 0f)
                return;
            // A helicopter close enough to make the drop?
            PoliceCar heli = null;
            foreach (var cop in police)
                if (cop != null && cop.Flies && !cop.IsWrecked && Vector3.Distance(cop.transform.position, car.transform.position) < 55f)
                {
                    heli = cop;
                    break;
                }
            if (heli == null || car.Speed < 8f)
            {
                _cooldown = 1f;
                return;
            }
            _cooldown = Random.Range(9f, 14f);
            Release(heli.transform.position + Vector3.up * 7f, car);
        }

        void Release(Vector3 from, PlayerCar car)
        {
            // Aimed at where the car will be when it lands, if it holds its line.
            _from = from;
            _target = Aim(car.transform.position, car.Velocity);
            _aimedAt = car;
            _net = BuildNet();
            _net.position = _from;
            _fall = 0f;
            _ringMat = Materials.Glow(new Color(1f, 0.2f, 0.15f, 0.5f));
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(transform, false);
            ring.transform.position = _target + Vector3.up * 0.05f;
            ring.transform.localScale = new Vector3(Radius * 2f, 0.02f, Radius * 2f);
            var r = ring.GetComponent<MeshRenderer>();
            r.sharedMaterial = _ringMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ring = ring.transform;
            Dropped++;
            Sound.Play(Sfx.Whoosh, null, 0.7f, 0.7f);
            Released?.Invoke();
        }

        Transform BuildNet()
        {
            var root = new GameObject("Net").transform;
            root.SetParent(transform, false);
            var rope = Materials.For(Palette.Hex("D9C48A"));         // pale rope: it has to show up against dark tarmac
            float size = Radius * 2f;
            for (int i = 0; i <= 6; i++)
            {
                float o = -size * 0.5f + i * size / 6f;
                Strand(root, new Vector3(o, 0f, 0f), new Vector3(0.12f, 0.12f, size), rope);
                Strand(root, new Vector3(0f, 0f, o), new Vector3(size, 0.12f, 0.12f), rope);
            }
            // Weights at the corners.
            foreach (var (x, z) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) })
            {
                var w = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(w.GetComponent<Collider>());
                w.transform.SetParent(root, false);
                w.transform.localPosition = new Vector3(x, 0f, z) * (size * 0.5f);
                w.transform.localScale = Vector3.one * 0.6f;
                w.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Hex("8A8F98"));
            }
            return root;
        }

        static void Strand(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Land(PlayerCar car, bool immune)
        {
            _fall = -1f;
            if (_ring != null)
                Destroy(_ring.gameObject);
            _ring = null;
            if (_ringMat != null)
                Destroy(_ringMat);
            _ringMat = null;
            // Only the car it was dropped on counts, and only with its driver still in it, on the road and in plain
            // sight: getting out, hiding or changing cars while it falls is neither a catch nor a dodge.
            bool there = car != null && car == _aimedAt && !car.Flying && !car.Hidden;
            bool under = there && !car.Hopping && Covers(_target, car.transform.position);
            bool caught = under && !immune && !PoliceCar.Blind;
            var result = caught ? Result.Caught : under ? Result.SlidOff : there ? Result.Dodged : Result.Missed;   // (a hop over it is a dodge)
            _aimedAt = null;
            Effects.Dust(_target, Vector3.up);
            Sound.Play(Sfx.Thud, _target, 0.8f, caught ? 0.7f : 1.1f);
            _groundUntil = Time.time + 3f;
            if (caught)
            {
                _tangled = car;
                _tangledUntil = Time.time + Tangle;
                _groundUntil = _tangledUntil + 0.6f;
            }
            Landed?.Invoke(result);
        }

        void OnDestroy()
        {
            if (_ringMat != null)
                Destroy(_ringMat);
        }
    }
}
