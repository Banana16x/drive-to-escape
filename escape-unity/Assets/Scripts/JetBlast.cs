using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The airliner parked on the sand strip south of the airfield's runway. Every so often its engines
    /// spool up (a rising glow and a whine for two seconds) and then run flat out for a few more: anything
    /// in the corridor behind it is blown down the strip - a free shove for the player, a spin for a
    /// police car. The corridor stays inside the airfield: nothing on the public road is touched.
    /// </summary>
    public class JetBlast : MonoBehaviour
    {
        public const float Length = 27f, HalfWidth = 6.5f, SpoolTime = 2f, BlastTime = 3.5f, MinGap = 16f, MaxGap = 26f;
        public const int BoostBonus = 50;
        const float Push = 42f, TopSpeed = 46f, PlaneLength = 20f;

        public enum Phase { Idle, Spooling, Blasting }

        System.Random _rng;
        Vector3 _tail;                       // where the blast starts (just behind the engines), on the ground
        Vector3 _east = Vector3.right;
        float _timer, _puff;
        bool _playerHit;
        readonly HashSet<int> _flung = new();
        readonly List<Transform> _glows = new();
        Material _glowMat;

        public Phase State { get; private set; } = Phase.Idle;
        public bool Exists { get; private set; }
        /// <summary>The start of the corridor, and the way it blows.</summary>
        public Vector3 Tail => _tail;
        public Vector3 Direction => _east;
        public int Blasts { get; private set; }

        /// <summary>The engines have started to spool up.</summary>
        public event System.Action Spooling;
        /// <summary>The player has been caught in the blast (once per blast).</summary>
        public event System.Action Boosted;
        /// <summary>A police car has been blown away.</summary>
        public event System.Action<PoliceCar> CopFlung;

        /// <summary>
        /// Where the airliner stands on this map: nose to the west on the strip south of the runway. tail: the start of
        /// the blast corridor (it runs east from there). False if the map has no airfield or the strip is taken.
        /// </summary>
        public static bool Place(World world, IEnumerable<Vector3> avoid, out Vector3 centre, out Vector3 tail)
        {
            centre = tail = default;
            if (world.AirportSpot is not { } spot)
                return false;
            var field = spot.pos + new Vector3(9f, 0f, 0f);          // (the jet waits 9 m west of the middle of the block)
            field.y = 0f;
            centre = field + new Vector3(-11.5f, 0f, -14.5f);
            tail = field + new Vector3(-3f, 0f, -14.5f);
            if (World.IsBlocked(centre, 8f) || World.IsBlocked(tail + Vector3.right * 12f, 5f))
                return false;
            if (avoid != null)
                foreach (var p in avoid)
                {
                    // Anything standing on the strip (a ramp, a scrap heap, a hoop) rules it out.
                    float dx = p.x - field.x, dz = p.z - (field.z - 14.5f);
                    if (Mathf.Abs(dx) < 27f && Mathf.Abs(dz) < 10f)
                        return false;
                }
            return true;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            _rng = new System.Random(seed ^ 0x0A12B1A5);
            if (!Place(world, avoid, out var centre, out _tail))
                return;
            world.ClearScenery(centre + Vector3.right * 12f, 26f);
            Build(centre);
            _timer = Mathf.Lerp(8f, MaxGap, (float)_rng.NextDouble());
            Exists = true;
        }

        void Build(Vector3 centre)
        {
            var root = new GameObject("Airliner");
            root.transform.SetParent(transform, false);
            root.transform.position = centre;
            root.layer = World.WallLayer;
            var white = Materials.For(Palette.Hex("F4F4F4"));
            var blue = Materials.For(Palette.Hex("2F6FD8"));
            var dark = Materials.For(Palette.Hex("2A2C33"));
            var grey = Materials.For(Palette.Hex("8A8F98"));
            const float y = 2.6f, d = 3f;
            // Fuselage (nose to the west), a blue cheat line, the nose and the tail cone.
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, y, 0f), new Vector3(d, PlaneLength * 0.5f - 1.5f, d), white, Quaternion.Euler(0f, 0f, 90f));
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, y + 0.1f, 0f), new Vector3(PlaneLength - 3.4f, 0.35f, d * 1.01f), blue, Quaternion.identity);
            Part(root.transform, PrimitiveType.Sphere, new Vector3(-PlaneLength * 0.5f + 1.5f, y, 0f), new Vector3(3.6f, d, d), white, Quaternion.identity);
            Part(root.transform, PrimitiveType.Sphere, new Vector3(PlaneLength * 0.5f - 1.5f, y + 0.3f, 0f), new Vector3(5f, d * 0.8f, d * 0.8f), white, Quaternion.identity);
            Part(root.transform, PrimitiveType.Cube, new Vector3(-PlaneLength * 0.5f + 1.3f, y + 0.5f, 0f), new Vector3(1.2f, 0.6f, 2.2f), dark, Quaternion.identity);      // cockpit glass
            // Wings, swept back, and the tail.
            foreach (float z in new[] { -1f, 1f })
            {
                Part(root.transform, PrimitiveType.Cube, new Vector3(0.5f, y - 0.4f, z * 4.6f), new Vector3(4.2f, 0.3f, 7.4f), white, Quaternion.Euler(0f, z * 18f, 0f));
                Part(root.transform, PrimitiveType.Cube, new Vector3(PlaneLength * 0.5f - 2.2f, y + 0.5f, z * 2.2f), new Vector3(2f, 0.2f, 3.2f), white, Quaternion.Euler(0f, z * 20f, 0f));
                // An engine under each wing, with a glow in its tailpipe.
                var engine = new Vector3(1.2f, y - 1.2f, z * 4.2f);
                Part(root.transform, PrimitiveType.Cylinder, engine, new Vector3(1.5f, 1.5f, 1.5f), grey, Quaternion.Euler(0f, 0f, 90f));
                var nacelle = root.AddComponent<BoxCollider>();           // (solid: it hangs at bonnet height)
                nacelle.center = engine;
                nacelle.size = new Vector3(3.2f, 1.6f, 1.6f);
                Part(root.transform, PrimitiveType.Cylinder, engine + Vector3.left * 1.45f, new Vector3(1.6f, 0.12f, 1.6f), dark, Quaternion.Euler(0f, 0f, 90f));
                var glow = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(glow.GetComponent<Collider>());
                glow.transform.SetParent(root.transform, false);
                glow.transform.localPosition = engine + Vector3.right * 1.55f;
                _glowMat ??= Materials.Glow(new Color(1f, 0.6f, 0.2f, 0.9f));
                var gr = glow.GetComponent<MeshRenderer>();
                gr.sharedMaterial = _glowMat;
                gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                glow.transform.localScale = Vector3.zero;
                _glows.Add(glow.transform);
                // Wheels.
                Part(root.transform, PrimitiveType.Cylinder, new Vector3(1f, 0.55f, z * 1.9f), new Vector3(1.1f, 0.3f, 1.1f), dark, Quaternion.Euler(90f, 0f, 0f));
            }
            Part(root.transform, PrimitiveType.Cube, new Vector3(PlaneLength * 0.5f - 2f, y + 2.4f, 0f), new Vector3(3f, 3.4f, 0.3f), blue, Quaternion.Euler(0f, 0f, -22f));      // fin
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(-PlaneLength * 0.5f + 3.5f, 0.55f, 0f), new Vector3(0.9f, 0.25f, 0.9f), dark, Quaternion.Euler(90f, 0f, 0f));
            Part(root.transform, PrimitiveType.Cube, new Vector3(-PlaneLength * 0.5f + 3.5f, 1.1f, 0f), new Vector3(0.2f, 1.2f, 0.2f), grey, Quaternion.identity);
            foreach (float z in new[] { -1f, 1f })
                Part(root.transform, PrimitiveType.Cube, new Vector3(1f, 1.1f, z * 1.9f), new Vector3(0.25f, 1.2f, 0.25f), grey, Quaternion.identity);
            // Solid: the wheels and legs are what a car would actually hit, so the whole body is boxed in down to the ground.
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.6f, 0f);
            box.size = new Vector3(PlaneLength - 1f, 3.2f, 4.4f);        // (wide enough to take in the main wheels)
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        /// <summary>Is p in the corridor behind the engines?</summary>
        public bool InCorridor(Vector3 p)
        {
            var rel = p - _tail;
            float along = Vector3.Dot(rel, _east), across = rel.z * _east.x - rel.x * _east.z;
            return along > 0f && along < Length && Mathf.Abs(across) < HalfWidth;
        }

        /// <summary>For tests: the engines start spooling up now.</summary>
        public void DebugSpoolNow()
        {
            if (State == Phase.Idle)
                _timer = 0f;
        }

        // --- Exhaust: pale puffs streaming down the corridor (a small pool of spheres sharing one material) ---

        class Puff
        {
            public Transform T;
            public float Age, Life, Size;
            public Vector3 Velocity;
        }

        readonly List<Puff> _puffs = new();
        readonly Stack<Transform> _spare = new();
        Material _exhaust;

        void Exhaust(Vector3 at, Vector3 velocity, float size, float life)
        {
            if (_puffs.Count >= 90)
                return;
            _exhaust ??= Materials.Glow(new Color(0.92f, 0.92f, 0.95f, 0.4f));
            Transform t;
            if (_spare.Count > 0)
            {
                t = _spare.Pop();
                t.gameObject.SetActive(true);
            }
            else
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = _exhaust;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                t = go.transform;
            }
            t.position = at;
            t.localScale = Vector3.one * size * 0.3f;
            _puffs.Add(new Puff { T = t, Life = life, Size = size, Velocity = velocity });
        }

        void UpdateExhaust(float dt)
        {
            for (int i = _puffs.Count - 1; i >= 0; i--)
            {
                var p = _puffs[i];
                p.Age += dt;
                float k = p.Age / p.Life;
                if (k >= 1f)
                {
                    p.T.gameObject.SetActive(false);
                    _spare.Push(p.T);
                    _puffs.RemoveAt(i);
                    continue;
                }
                p.T.position += p.Velocity * dt;
                p.T.localScale = Vector3.one * (p.Size * (0.3f + 0.7f * k) * (k > 0.7f ? (1f - k) / 0.3f : 1f));
            }
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police)
        {
            if (!Exists)
                return;
            UpdateExhaust(dt);
            _timer -= dt;
            float glow = State == Phase.Idle ? 0f : State == Phase.Spooling ? 1f - Mathf.Clamp01(_timer / SpoolTime) : 1f;
            foreach (var g in _glows)
                g.localScale = Vector3.one * (glow * (1.3f + 0.15f * Mathf.Sin(Time.time * 40f)));
            switch (State)
            {
                case Phase.Idle:
                    if (_timer <= 0f)
                    {
                        State = Phase.Spooling;
                        _timer = SpoolTime;
                        Sound.Play(Sfx.BlowOff, _tail, 0.8f, 0.5f);
                        Spooling?.Invoke();
                    }
                    break;

                case Phase.Spooling:
                    if ((_puff -= dt) <= 0f)
                    {
                        _puff = 0.12f;
                        Exhaust(_tail + new Vector3(0f, 1.4f, Random.Range(-4.5f, 4.5f)), _east * 6f, 1.2f, 0.7f);
                    }
                    if (_timer <= 0f)
                    {
                        State = Phase.Blasting;
                        _timer = BlastTime;
                        _playerHit = false;
                        _flung.Clear();
                        Blasts++;
                        Sound.Play(Sfx.Rocket, _tail, 1f, 0.5f);
                        Sound.Play(Sfx.Whoosh, _tail, 1f, 0.5f);
                    }
                    break;

                case Phase.Blasting:
                    if ((_puff -= dt) <= 0f)
                    {
                        _puff = 0.03f;
                        foreach (float z in new[] { -4.2f, 4.2f })
                            Exhaust(_tail + new Vector3(0f, 1.4f, z + Random.Range(-1f, 1f)), _east * Random.Range(28f, 38f) + Vector3.up * Random.Range(-0.5f, 1.5f), Random.Range(2.2f, 3.4f), 0.75f);
                    }
                    // The player: shoved down the strip for as long as they are in it.
                    if (car != null && !car.Flying && !car.Hidden && InCorridor(car.transform.position))
                    {
                        var v = car.Rb.linearVelocity;
                        float along = Vector3.Dot(v, _east);
                        if (along < TopSpeed)
                            car.Rb.linearVelocity = v + _east * Mathf.Min(Push * dt, TopSpeed - along);
                        if (!_playerHit)
                        {
                            _playerHit = true;
                            Effects.Shake(0.5f);
                            Boosted?.Invoke();
                        }
                    }
                    if (police != null)
                        foreach (var cop in police)
                            if (cop != null && !cop.Flies && !cop.IsWrecked && InCorridor(cop.transform.position) && _flung.Add(cop.GetHashCode()))
                            {
                                cop.Knock(_east * 16f + Vector3.forward * Random.Range(-4f, 4f), 1f);
                                CopFlung?.Invoke(cop);
                            }
                    if (_timer <= 0f)
                    {
                        State = Phase.Idle;
                        _timer = Mathf.Lerp(MinGap, MaxGap, (float)_rng.NextDouble());
                    }
                    break;
            }
        }

        void OnDestroy()
        {
            if (_glowMat != null)
                Destroy(_glowMat);
            if (_exhaust != null)
                Destroy(_exhaust);
        }
    }
}
