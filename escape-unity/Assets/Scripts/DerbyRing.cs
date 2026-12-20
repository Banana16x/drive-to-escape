using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The demolition derby: a ring of stacked tyres out in the desert with one gateway. Drive in and
    /// the gate drops behind you: 60 seconds against four bangers that only want to ram you. Every one
    /// you see wrecked pays cash, and lasting the full minute pays a prize on top.
    /// </summary>
    public class DerbyRing : MonoBehaviour
    {
        public const float Radius = 19f, Duration = 60f;
        public const int WreckCash = 75, SurvivalCash = 250;
        const int Segments = 30, Bangers = 4;
        const float Cooldown = 60f;

        public enum Phase { Open, Running, Resting }

        World _world;
        Vector3 _centre, _gateDir;
        GameObject _gate;
        readonly List<DerbyCar> _cars = new();
        float _timer, _respawn;
        int _wrecks;

        public Phase State { get; private set; } = Phase.Open;
        public bool Exists { get; private set; }
        public Vector3 Centre => _centre;
        /// <summary>Just outside the gateway, on the line through it.</summary>
        public Vector3 GateOutside => _centre + _gateDir * (Radius + 8f);
        public int Wrecks => _wrecks;
        public int CarsInRing => _cars.Count;
        public string Objective => State == Phase.Running ? $"DERBY!  WRECKS {_wrecks}   {Mathf.CeilToInt(Mathf.Max(0f, _timer))}s" : null;
        public float Progress01 => Mathf.Clamp01(_timer / Duration);

        /// <summary>The gate has dropped and the bangers are in.</summary>
        public event System.Action Started;
        /// <summary>A banger has been wrecked (the running count).</summary>
        public event System.Action<int> Wrecked;
        /// <summary>It's over: did you last the minute, and how many were wrecked.</summary>
        public event System.Action<bool, int> Finished;

        /// <summary>avoid: things already standing in the desert lots (ramps, scrap heaps, hoops) to keep well clear of.</summary>
        public void Init(World world, IEnumerable<Vector3> avoid)
        {
            _world = world;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            for (int tries = 0; tries < 400 && !Exists; tries++)
            {
                int bx = Random.Range(0, World.BlocksPerSide), by = Random.Range(0, World.BlocksPerSide);
                var c = World.BlockCenter(bx, by);
                c.y = 0f;
                if (world.DistrictAt(c) != District.Desert || World.IsBlocked(c, Radius + 2f) || world.IsWater(c) || world.NearRail(c, Radius + 8f)
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < Radius + 9f))
                    continue;
                _centre = c;
                world.ClearScenery(c, Radius + 1.5f);          // no cactus on the chequered patch
                _gateDir = Quaternion.Euler(0f, Random.Range(0, 4) * 90f, 0f) * Vector3.forward;
                Build();
                Exists = true;
            }
        }

        void Build()
        {
            var root = new GameObject("DerbyWall");
            root.transform.SetParent(transform, false);
            root.transform.position = _centre;
            root.layer = World.WallLayer;
            var tyre = Materials.For(Palette.Tire);
            var paint = Materials.For(Palette.Hex("F2C230"));
            float gateAngle = Mathf.Atan2(_gateDir.x, _gateDir.z);
            float seg = 2f * Mathf.PI * Radius / Segments;
            for (int i = 0; i < Segments; i++)
            {
                float a = gateAngle + (i + 0.5f) * Mathf.PI * 2f / Segments;
                bool gateway = i == 0 || i == Segments - 1;         // the two segments either side of the gate line stay open
                var at = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Radius;
                var rot = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f);
                if (gateway)
                {
                    // A tall yellow post marks each side of the gateway: at the edge of the opening, hard up against
                    // the first stack of tyres, and as solid as it looks.
                    float edge = gateAngle + (i == 0 ? 1f : -1f) * Mathf.PI * 2f / Segments;
                    var postAt = new Vector3(Mathf.Sin(edge), 0f, Mathf.Cos(edge)) * Radius;
                    Part(root.transform, PrimitiveType.Cube, postAt + Vector3.up * 2.2f, new Vector3(0.5f, 4.4f, 0.5f), paint, Quaternion.Euler(0f, edge * Mathf.Rad2Deg, 0f));
                    var post = root.AddComponent<BoxCollider>();
                    post.center = postAt + Vector3.up * 0.9f;
                    post.size = new Vector3(0.7f, 1.8f, 0.7f);
                    continue;
                }
                var col = root.AddComponent<BoxCollider>();
                col.center = at + Vector3.up * 0.9f;
                col.size = new Vector3(Mathf.Abs(Mathf.Cos(a)) * seg + Mathf.Abs(Mathf.Sin(a)) * 1.6f + 0.6f, 1.8f, Mathf.Abs(Mathf.Sin(a)) * seg + Mathf.Abs(Mathf.Cos(a)) * 1.6f + 0.6f);
                // Three tyres stacked, every other stack with a yellow one on top.
                for (int k = 0; k < 3; k++)
                    Part(root.transform, PrimitiveType.Cylinder, at + Vector3.up * (0.3f + k * 0.56f), new Vector3(seg * 0.98f, 0.28f, 1.9f), k == 2 && i % 2 == 0 ? paint : tyre, rot);
            }
            // The gate: a striped bar across the gateway, with its own collider, dropped while a derby is on.
            _gate = new GameObject("DerbyGate");
            _gate.transform.SetParent(transform, false);
            _gate.transform.SetPositionAndRotation(_centre + _gateDir * Radius, Quaternion.LookRotation(_gateDir));
            _gate.layer = World.WallLayer;
            _gate.AddComponent<BoxCollider>().size = new Vector3(seg * 2f - 0.5f, 2f, 1f);     // (between the posts)
            var bar = Part(_gate.transform, PrimitiveType.Cube, Vector3.up * 0.9f, new Vector3(seg * 2f - 0.5f, 0.5f, 0.4f), Materials.For(Palette.Hex("D8322A")), Quaternion.identity, true);
            for (int s = 0; s < 4; s++)
                Part(bar.transform, PrimitiveType.Cube, new Vector3(-0.375f + s * 0.25f, 0f, 0f), new Vector3(0.1f, 1.05f, 1.05f), Materials.For(Palette.White), Quaternion.identity, true);
            _gate.SetActive(false);
            // A chequered patch in the middle.
            for (int x = -2; x < 2; x++)
                for (int z = -2; z < 2; z++)
                    if ((x + z) % 2 == 0)
                        Part(root.transform, PrimitiveType.Cube, new Vector3(x + 0.5f, 0.03f, z + 0.5f) * 2f, new Vector3(2f, 0.03f, 2f), Materials.For(Palette.White), Quaternion.identity);
        }

        static GameObject Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot, bool keepScale = false)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        bool Inside(Vector3 p, float margin)
        {
            var d = p - _centre;
            d.y = 0f;
            return d.magnitude < Radius - margin;
        }

        /// <summary>busy: something else is going on (a bank job, a race, a fare...) - the gate stays up.</summary>
        public void Tick(float dt, PlayerCar car, bool busy = false)
        {
            if (!Exists)
                return;
            switch (State)
            {
                case Phase.Open:
                    if (!busy && car != null && !car.Flying && !car.Hopping && Inside(car.transform.position, 5f))
                        Begin(car);
                    break;

                case Phase.Running:
                    _timer -= dt;
                    // Out of the car, or the car's gone, or somehow outside: that's the end of it.
                    if (car == null || car.IsDestroyed || !Inside(car.transform.position, -3f))
                    {
                        End(false);
                        break;
                    }
                    if (_timer <= 0f)
                    {
                        End(true);
                        break;
                    }
                    // Keep four in the ring: a fresh banger rolls in a moment after one is wrecked.
                    int alive = 0;
                    foreach (var c in _cars)
                        if (c != null && !c.Wrecked)
                            alive++;
                    if (alive < Bangers && (_respawn -= dt) <= 0f)
                    {
                        _respawn = 2.5f;
                        SpawnBanger(car);
                    }
                    break;

                case Phase.Resting:
                    if ((_timer -= dt) <= 0f)
                        State = Phase.Open;
                    break;
            }
        }

        void Begin(PlayerCar car)
        {
            State = Phase.Running;
            _timer = Duration;
            _wrecks = 0;
            _respawn = 0.6f;
            _gate.SetActive(true);
            for (int i = 0; i < Bangers; i++)
                SpawnBanger(car);
            Sound.Play(Sfx.AirHorn, _centre, 1f, 0.9f);
            Started?.Invoke();
        }

        void SpawnBanger(PlayerCar car)
        {
            // Somewhere round the far side of the ring from the player, not on top of another car.
            var away = _centre - car.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 1f)
                away = -_gateDir;
            away.Normalize();
            for (int tries = 0; tries < 12; tries++)
            {
                var dir = Quaternion.Euler(0f, Random.Range(-75f, 75f), 0f) * away;
                var p = _centre + dir * Random.Range(Radius * 0.45f, Radius - 4.5f);
                if (Physics.CheckSphere(p + Vector3.up * 0.8f, 3.2f, Layers.CarMask, QueryTriggerInteraction.Ignore)
                    || Vector3.Distance(p, car.transform.position) < 12f)
                    continue;
                var go = new GameObject("Banger");
                go.transform.SetParent(transform, false);
                var banger = go.AddComponent<DerbyCar>();
                var look = car.transform.position - p;
                look.y = 0f;
                banger.Setup(p + Vector3.up * 0.5f, Quaternion.LookRotation(look.sqrMagnitude > 0.01f ? look : -dir), _centre, Radius, () => car != null ? car.transform : null);
                banger.Died += dead =>
                {
                    if (State != Phase.Running)
                        return;
                    _wrecks++;
                    Wrecked?.Invoke(_wrecks);
                    Destroy(dead.gameObject, 6f);                 // the wreck is cleared away after a bit
                };
                _cars.Add(banger);
                Effects.Dust(p, Vector3.up);
                return;
            }
        }

        void End(bool survived)
        {
            State = Phase.Resting;
            _timer = Cooldown;
            _gate.SetActive(false);
            foreach (var c in _cars)
                if (c != null)
                {
                    Effects.Sparkle(c.transform.position + Vector3.up, Palette.Accent, 12, 2f);
                    Destroy(c.gameObject, c.Wrecked ? 3f : 0.3f);
                }
            _cars.Clear();
            Finished?.Invoke(survived, _wrecks);
        }
    }
}
