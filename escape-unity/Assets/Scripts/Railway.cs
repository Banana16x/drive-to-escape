using System;
using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A railway straight across the city (east-west), with level crossings at every
    /// north-south road. Every minute or so a long freight train thunders through:
    /// crossing barriers drop and lights flash a few seconds ahead, traffic waits, and
    /// anything still on the tracks (police included, and you) gets smashed aside.
    /// </summary>
    public class Railway : MonoBehaviour
    {
        public static Railway Instance { get; private set; }

        const float Speed = 34f, CarLength = 9.5f, Warn = 3.5f, Gauge = 0.75f;
        const int Wagons = 6;

        class Crossing
        {
            public float X;
            public Transform ArmA, ArmB;
            public Renderer[] Lamps;
            public float Down;            // 0 up, 1 down
        }

        World _world;
        float _z;
        Func<PlayerCar> _driving;
        Func<OnFootPlayer> _walker;
        /// <summary>Raised with how many police a train wrecked (GameManager pays a bonus).</summary>
        public event Action<int> Smashed;

        readonly List<Crossing> _crossings = new();
        readonly List<Transform> _train = new();
        readonly HashSet<Car> _hitThisPass = new();
        bool _walkerHit;
        float _trainX, _dir, _next;
        bool _running, _hornedNear;
        int _kills;
        Mesh _trackMesh;
        Material _lampOn, _lampOff;

        public void Init(World world, Func<PlayerCar> driving, Func<OnFootPlayer> walker)
        {
            Instance = this;
            _world = world;
            _driving = driving;
            _walker = walker;
            _next = 15f;
            if (!world.HasRail)
                return;
            _z = world.RailZ;
            _lampOn = Materials.Emissive(Palette.SirenRed, 3f);
            _lampOff = Materials.For(Palette.Hex("3A1A1A"));
            BuildTrack();
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            if (_trackMesh != null)
                Destroy(_trackMesh);
        }

        // --- Track and crossings ---

        void BuildTrack()
        {
            var mb = new MeshBuilder();
            float end = World.MapSize;
            var ballast = Palette.Hex("6E6458");
            var sleeper = Palette.Hex("5A3D26");
            var rail = Palette.Hex("B8BEC8");
            var deck = Palette.Hex("3A3F46");
            for (float x = 0f; x < end; x += 4f)
            {
                var p = new Vector3(x + 2f, 0f, _z);
                bool water = _world.IsWater(p);
                bool road = _world.TileAt(World.TileOf(p)) == Tile.Road;
                if (water)
                {
                    // A bridge deck with a pillar every 12 m.
                    Voxel.AddBox(mb, MinMax(new Vector3(x, -0.6f, _z - 2.6f), new Vector3(x + 4f, 0.1f, _z + 2.6f)), deck);
                    if (Mathf.RoundToInt(x) % 12 == 0)
                        Voxel.AddBox(mb, MinMax(new Vector3(x + 1.2f, -5f, _z - 1.2f), new Vector3(x + 2.8f, -0.6f, _z + 1.2f)), deck);
                }
                else if (!road)
                    Voxel.AddBox(mb, MinMax(new Vector3(x, 0.02f, _z - 2.3f), new Vector3(x + 4f, 0.16f, _z + 2.3f)), ballast);   // above the kerb-high lot ground
                if (!road)
                    for (float s = 0.2f; s < 4f; s += 1.3f)
                        Voxel.AddBox(mb, MinMax(new Vector3(x + s, 0.16f, _z - 1.6f), new Vector3(x + s + 0.5f, 0.24f, _z + 1.6f)), sleeper);
            }
            // The two rails, the whole way across (flush with the road at the crossings).
            foreach (float side in new[] { -Gauge, Gauge })
                Voxel.AddBox(mb, MinMax(new Vector3(0f, 0.2f, _z + side - 0.12f), new Vector3(end, 0.32f, _z + side + 0.12f)), rail);
            var (mesh, mats) = mb.Commit("Railway");
            _trackMesh = mesh;
            var go = new GameObject("Tracks");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // A level crossing at every north-south road the line crosses.
            for (int i = 0; i * World.Block < World.MapTiles; i++)
            {
                var tile = new Vector2Int(i * World.Block, World.TileOf(new Vector3(0f, 0f, _z)).y);
                if (_world.TileAt(tile) != Tile.Road || _world.IsWater(World.TileCenter(tile)))
                    continue;
                _crossings.Add(BuildCrossing(World.TileCenter(tile).x));
            }
        }

        Crossing BuildCrossing(float x)
        {
            var c = new Crossing { X = x };
            float half = World.TileSize / 2f;
            c.ArmA = Arm(new Vector3(x - half + 0.5f, 0f, _z - 5f), +1f);
            c.ArmB = Arm(new Vector3(x + half - 0.5f, 0f, _z + 5f), -1f);
            var lamps = new List<Renderer>();
            foreach (var (px, pz) in new[] { (x - half - 0.8f, _z - 5.5f), (x + half + 0.8f, _z + 5.5f) })
            {
                var post = Cube(new Vector3(px, 1.6f, pz), new Vector3(0.25f, 3.2f, 0.25f), Materials.For(Palette.Hex("2A2C33")));
                post.SetParent(transform, true);
                foreach (float off in new[] { -0.45f, 0.45f })
                    lamps.Add(Cube(new Vector3(px + off, 3.1f, pz), new Vector3(0.4f, 0.4f, 0.4f), _lampOff).GetComponent<Renderer>());
            }
            c.Lamps = lamps.ToArray();
            return c;
        }

        /// <summary>A red-and-white barrier arm from a post at the road edge, pointing across (sign = +x or -x).</summary>
        Transform Arm(Vector3 at, float sign)
        {
            var pivot = new GameObject("Barrier").transform;
            pivot.SetParent(transform, false);
            pivot.position = at + Vector3.up * 1.1f;
            var red = Materials.For(Palette.SirenRed);
            var white = Materials.For(Palette.White);
            for (int i = 0; i < 7; i++)
            {
                var seg = Cube(Vector3.zero, new Vector3(1f, 0.22f, 0.22f), i % 2 == 0 ? red : white);
                seg.SetParent(pivot, false);
                seg.localPosition = new Vector3(sign * (i + 0.5f), 0f, 0f);
            }
            Cube(at + Vector3.up * 0.55f, new Vector3(0.35f, 1.1f, 0.35f), Materials.For(Palette.Hex("2A2C33"))).SetParent(transform, true);
            pivot.localRotation = Quaternion.Euler(0f, 0f, sign * 80f);   // up
            return pivot;
        }

        Transform Cube(Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, true);           // cleaned up with the run
            go.transform.position = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return go.transform;
        }

        static Bounds MinMax(Vector3 a, Vector3 b)
        {
            var bb = new Bounds();
            bb.SetMinMax(Vector3.Min(a, b), Vector3.Max(a, b));
            return bb;
        }

        // --- Trains ---

        void Update()
        {
            if (!_world || !_world.HasRail)
                return;
            float dt = Time.deltaTime;
            if (!_running && (_next -= dt) <= 0f)
                StartTrain();
            if (_running)
                MoveTrain(dt);
            WatchForBeat(dt);
            UpdateCrossings(dt);
        }

        void StartTrain()
        {
            _running = true;
            _dir = UnityEngine.Random.value < 0.5f ? 1f : -1f;
            _trainX = _dir > 0f ? -80f : World.MapSize + 80f;
            _hitThisPass.Clear();
            _beatThisTrain = false;
            _beatPending = -1f;
            _walkerHit = false;
            _kills = 0;
            _hornedNear = false;
            for (int i = 0; i <= Wagons; i++)
                _train.Add(i == 0 ? Locomotive() : Wagon());
        }

        // --- Beating the train: over the line just ahead of it ---

        public const float BeatWindow = 2.5f;
        /// <summary>The player crossed the track this many seconds ahead of the locomotive and got away with it.</summary>
        public event Action<float> Beaten;
        float _lastSide, _beatPending = -1f, _beatBy, _farSide, _beatFrom;
        PlayerCar _beatCar, _sideCar;
        int _sideTeleports;
        bool _beatThisTrain;

        /// <summary>What a crossing this far ahead of the train is worth: the closer, the more.</summary>
        /// <summary>Is the train passing over this spot right now (give or take margin)?</summary>
        public bool TrainOver(Vector3 p, float margin)
        {
            if (!_running || _train.Count == 0 || Mathf.Abs(p.z - _z) > 2f + margin)
                return false;
            float head = _trainX + _dir * CarLength * 0.5f, tail = _trainX - _dir * (_train.Count - 0.5f) * CarLength;
            return p.x > Mathf.Min(head, tail) - margin && p.x < Mathf.Max(head, tail) + margin;
        }

        public static int BeatBonus(float secondsAhead) => secondsAhead < 0.7f ? 300 : secondsAhead < 1.4f ? 200 : 100;

        /// <summary>How long until the locomotive reaches x (negative once it has gone by).</summary>
        public float SecondsUntilTrain(float x) => _running ? (x - (_trainX + _dir * CarLength * 0.5f)) * _dir / Speed : float.PositiveInfinity;     // (to its nose, not its middle)

        void WatchForBeat(float dt)
        {
            var car = _driving?.Invoke();
            if (car == null)
            {
                _lastSide = 0f;
                _beatPending = -1f;
                return;
            }
            // A close call only counts once the car is clear and still in one piece.
            if (_beatPending >= 0f && (_beatPending -= dt) < 0f)
            {
                // (Clear of the line, and on the far side of it from where the car came from: a car that weaves over the
                // middle of the track and goes back the way it came has not crossed anything.)
                float off = car.transform.position.z - _z;
                if (car == _beatCar && !_hitThisPass.Contains(car) && Mathf.Abs(off) > 3.5f && Mathf.Sign(off) == -_beatFrom)
                {
                    _beatThisTrain = true;
                    Beaten?.Invoke(_beatBy);
                }
                _beatCar = null;
            }
            float dz = car.transform.position.z - _z;
            float side = Mathf.Sign(dz);
            // (Put down on the other side of the line by a tunnel, a cannon or a saucer - or a different car: that is
            // not driving across in front of the train.)
            bool jumped = car != _sideCar || car.TeleportCount != _sideTeleports;
            _sideCar = car;
            _sideTeleports = car.TeleportCount;
            if (jumped)
                _farSide = 0f;
            // Over the line, on the ground (a jump over the train is no close call), with the train still on its way here.
            if (!jumped && _lastSide != 0f && side != _lastSide && _farSide != 0f && _running && !_beatThisTrain && _beatPending < 0f && !car.Flying && !car.Hopping
                && !_world.IsWater(car.transform.position))
            {
                float ahead = SecondsUntilTrain(car.transform.position.x);
                if (ahead > 0f && ahead <= BeatWindow)
                {
                    _beatBy = ahead;
                    _beatCar = car;
                    _beatFrom = _farSide;
                    _beatPending = ahead + 0.35f;       // judged just after the locomotive has gone through
                }
            }
            if (Mathf.Abs(dz) > 3.5f)
                _farSide = side;            // the side the car was last well clear of the line on
            _lastSide = side;
        }

        void MoveTrain(float dt)
        {
            _trainX += _dir * Speed * dt;
            for (int i = 0; i < _train.Count; i++)
            {
                var t = _train[i];
                t.position = new Vector3(_trainX - _dir * i * CarLength, 0f, _z);
                t.rotation = Quaternion.LookRotation(new Vector3(_dir, 0f, 0f));
                Smash(t.position);
            }
            var player = _driving?.Invoke();
            var p = player != null ? player.transform.position : _walker?.Invoke() is { } w ? w.transform.position : (Vector3?)null;
            if (!_hornedNear && p != null && Vector3.Distance(p.Value, _train[0].position) < 90f)
            {
                _hornedNear = true;
                Sound.Play(Sfx.Honk, _train[0].position, 1f, 0.45f);    // a deep train horn
            }
            float tail = _trainX - _dir * _train.Count * CarLength;
            if (_dir > 0f ? tail > World.MapSize + 80f : tail < -80f)
            {
                foreach (var t in _train)
                    Destroy(t.gameObject);
                _train.Clear();
                _running = false;
                _next = UnityEngine.Random.Range(35f, 70f);
                if (_kills > 0)
                    Smashed?.Invoke(_kills);
            }
        }

        static readonly Collider[] Hits = new Collider[32];

        void Smash(Vector3 at)
        {
            int n = Physics.OverlapBoxNonAlloc(at + Vector3.up * 1.5f, new Vector3(CarLength / 2f, 1.6f, 2f), Hits, Quaternion.identity, Layers.CarMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var rb = Hits[i].attachedRigidbody;
                // Boats passing under a rail bridge are out of the train's way.
                if (rb == null || !rb.TryGetComponent<Car>(out var car) || _world.IsWater(rb.position) || !_hitThisPass.Add(car))
                    continue;
                var side = new Vector3(0f, 0f, Mathf.Sign(rb.position.z - _z + 0.01f));
                var fling = side * 22f + new Vector3(_dir * 14f, 0f, 0f);
                switch (car)
                {
                    case PoliceCar cop when !cop.Flies:
                        bool tough = cop.Unit is PursuitUnit.Tank or PursuitUnit.Juggernaut;
                        bool wasWrecked = cop.IsWrecked;
                        cop.Knock(fling, tough ? 12f : 999f);
                        if (!wasWrecked && cop.IsWrecked)
                            _kills++;
                        break;
                    case TrafficCar traffic:
                        traffic.Rb.linearVelocity = fling;
                        if (traffic.CanCatchFire)
                            traffic.BurnOut();
                        break;
                    case PlayerCar pc when pc == _driving?.Invoke() && !pc.Flying && !pc.Hopping:   // parked ones are left alone
                        pc.Hit(2f);                                   // two hearts and a long way sideways
                        pc.Rb.linearVelocity = fling;
                        break;
                }
                Effects.Impact(rb.position + Vector3.up, side, 30f, true);
                Sound.Play(Sfx.ImpactHeavy, rb.position, 1f, 0.7f);
            }
            var walker = _walker?.Invoke();
            if (walker != null && !_walkerHit && Mathf.Abs(walker.transform.position.z - _z) < 2.2f && Mathf.Abs(walker.transform.position.x - at.x) < CarLength / 2f)
            {
                // Knocked sideways off the track (once per train), not along it under the next wagon.
                _walkerHit = true;
                walker.TakeHit(new Vector3(walker.transform.position.x, 0f, _z - Mathf.Sign(walker.transform.position.z - _z + 0.01f)));
            }
        }

        void UpdateCrossings(float dt)
        {
            float blink = Time.time % 0.8f;
            foreach (var c in _crossings)
            {
                // Down while the train is close to (or over) this crossing.
                bool down = false;
                if (_running && _train.Count > 0)
                {
                    float head = _trainX, tail = _trainX - _dir * _train.Count * CarLength;
                    float lo = Mathf.Min(head, tail) - (_dir < 0f ? Speed * Warn : 6f);
                    float hi = Mathf.Max(head, tail) + (_dir > 0f ? Speed * Warn : 6f);
                    down = c.X > lo && c.X < hi;
                }
                c.Down = Mathf.MoveTowards(c.Down, down ? 1f : 0f, dt * 1.6f);
                c.ArmA.localRotation = Quaternion.Euler(0f, 0f, 80f * (1f - c.Down));
                c.ArmB.localRotation = Quaternion.Euler(0f, 0f, -80f * (1f - c.Down));
                for (int i = 0; i < c.Lamps.Length; i++)
                    c.Lamps[i].sharedMaterial = down && (blink < 0.4f) == (i % 2 == 0) ? _lampOn : _lampOff;
            }
        }

        /// <summary>Traffic: should a car here, heading that way, wait at a closed crossing?</summary>
        public static bool ShouldStop(Vector3 pos, Vector3 forward)
        {
            var r = Instance;
            if (r == null || !r._running)
                return false;
            float toRail = r._z - pos.z;
            if (Mathf.Abs(toRail) < 4f || Mathf.Abs(toRail) > 18f || forward.z * Mathf.Sign(toRail) < 0.5f)
                return false;
            foreach (var c in r._crossings)
                if (c.Down > 0.3f && Mathf.Abs(c.X - pos.x) < 9f)
                    return true;
            return false;
        }

        // --- Rolling stock (simple voxel blocks) ---

        Transform Locomotive()
        {
            var root = new GameObject("Locomotive").transform;
            root.SetParent(transform, false);
            var body = Palette.Hex("C0392B");
            var dark = Palette.Hex("2A2C33");
            Part(root, new Vector3(0f, 0.6f, 0f), new Vector3(3f, 0.8f, 9f), dark);                 // chassis
            Part(root, new Vector3(0f, 2.2f, -0.6f), new Vector3(2.8f, 2.6f, 7f), body);           // hood
            Part(root, new Vector3(0f, 2.6f, 3.4f), new Vector3(3f, 3.4f, 2.2f), body);            // cab
            Part(root, new Vector3(0f, 3.1f, 4.55f), new Vector3(2.4f, 1f, 0.12f), Palette.Glass);  // windscreen
            Part(root, new Vector3(0f, 1.2f, 4.55f), new Vector3(3f, 0.5f, 0.2f), Palette.Accent);  // stripe
            Part(root, new Vector3(0f, 1.9f, 4.6f), new Vector3(0.6f, 0.4f, 0.1f), Palette.Headlight);
            return root;
        }

        Transform Wagon()
        {
            var root = new GameObject("Wagon").transform;
            root.SetParent(transform, false);
            Part(root, new Vector3(0f, 0.7f, 0f), new Vector3(3f, 0.6f, 9f), Palette.Hex("3A3F46"));
            var box = VoxelProps.Container(UnityEngine.Random.Range(0, VoxelProps.ContainerColorCount));
            var c = new GameObject("Container");
            c.transform.SetParent(root, false);
            c.transform.localPosition = new Vector3(0f, 1f, 0f);
            c.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            c.transform.localScale = new Vector3(1.25f, 1.1f, 1f);
            c.AddComponent<MeshFilter>().sharedMesh = box.Item1;
            c.AddComponent<MeshRenderer>().sharedMaterials = box.Item2;
            return root;
        }

        static void Part(Transform parent, Vector3 pos, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(color);
        }
    }
}
