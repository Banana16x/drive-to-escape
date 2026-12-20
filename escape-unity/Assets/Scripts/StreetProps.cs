using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The things around the map you interact with: knock-over street furniture
    /// (cones, barriers, bins, fire hydrants that burst, fences), construction
    /// zones, jump ramps in open lots, "Gas &amp; Repair" stations that fix and refuel
    /// the car, and traffic lights at downtown junctions that civilian traffic
    /// obeys. Built once per run on top of the generated World.
    /// </summary>
    public class StreetProps : MonoBehaviour
    {
        const float RepairCooldown = 25f;
        const float RepairRadius = 3.4f;
        public const float LightCycle = 16f;           // seconds for both directions to get a green
        const int RepairStations = 12;

        static readonly HashSet<Vector2Int> LitJunctions = new();
        Material _lampX, _lampZ;
        int _lightPhase = -1;
        static readonly Dictionary<string, (Mesh, Material[])> Meshes = new();

        public static void ResetCache() => Meshes.Clear();

        /// <summary>Raised whenever the player knocks something over.</summary>
        public static event System.Action Smashed;

        readonly List<(Vector3 pos, Vector3 dir)> _ramps = new();
        readonly List<Station> _stations = new();
        World _world;
        System.Random _rng;

        class Station
        {
            public Vector3 Pos;
            public float ReadyAt;
            public MeshRenderer Pad;
            public Light Glow;
            public Transform[] Pumps;
            public bool Blown;
        }

        public const float PumpRebuild = 120f;

        /// <summary>
        /// A car hit a fuel pump at speed: the station is knocked out (pumps gone, pad dark)
        /// for PumpRebuild seconds and the pump's position comes back for the explosion.
        /// </summary>
        public Vector3? HitPump(Vector3 p, float speed)
        {
            if (speed < 12f)
                return null;
            foreach (var s in _stations)
            {
                if (s.Blown || s.Pumps == null)
                    continue;
                foreach (var pump in s.Pumps)
                {
                    var d = pump.position - p;
                    d.y = 0f;
                    if (d.magnitude > 2.2f)
                        continue;
                    s.Blown = true;
                    s.ReadyAt = Time.time + PumpRebuild;
                    s.Pad.sharedMaterials = Model("padused").Item2;
                    s.Glow.enabled = false;
                    foreach (var other in s.Pumps)
                        other.gameObject.SetActive(false);
                    return pump.position;
                }
            }
            return null;
        }

        readonly List<Vector3> _breakables = new();

        /// <summary>Where the hydrants, bins, cones and the rest of the breakable street furniture stand (seeded).</summary>
        public IReadOnlyList<Vector3> BreakablePositions => _breakables;

        public IEnumerable<Vector3> StationPositions
        {
            get { foreach (var s in _stations) yield return s.Pos; }
        }

        public void Build(World world, int seed)
        {
            _world = world;
            _rng = new System.Random(seed);
            LitJunctions.Clear();
            _breakables.Clear();
            var candidates = new List<(Vector3 center, Vector3 dir)>();
            for (int by = 0; by < World.BlocksPerSide; by++)
            for (int bx = 0; bx < World.BlocksPerSide; bx++)
            {
                var c = BlockCenter(bx, by);
                var d = world.DistrictAt(c);
                switch (d)
                {
                    case District.Downtown:
                    case District.Suburb:
                        StreetFurniture(c, d);
                        foreach (var dir in Sides)
                            candidates.Add((c, dir));
                        break;
                    case District.Park:
                        if (_rng.NextDouble() < 0.5) Ramp(ParkRampSpot(c), RandomAxis());
                        break;
                    case District.Desert:
                        if (!world.IsAirport(c) && _rng.NextDouble() < 0.45) Ramp(ClearSpot(c, 14f), RandomAxis());
                        break;
                    case District.Farm:
                        Fences(c);
                        if (_rng.NextDouble() < 0.25) Ramp(ClearSpot(c, 14f), RandomAxis());
                        break;
                }
                if (d != District.Water && !world.IsAirport(c) && _rng.NextDouble() < 0.07)
                    Construction(c, Sides[_rng.Next(4)]);
            }
            BuildTrafficLights(world);
            PlaceStations(candidates, world.SpawnPosition);
            MarkStuntRamps();
        }

        // --- Stunt jumps: three ramps each run get a gold star sign and a big one-off payout ---

        readonly List<Transform> _rampObjects = new();
        readonly List<(int index, GameObject sign)> _stunts = new();
        public const int StuntsPerRun = 3;

        void MarkStuntRamps()
        {
            _stunts.Clear();
            var order = new List<int>();
            for (int i = 0; i < _ramps.Count; i++)
                order.Add(i);
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            for (int k = 0; k < order.Count && _stunts.Count < StuntsPerRun; k++)
            {
                int i = order[k];
                if (_stunts.Exists(s => Vector3.Distance(_ramps[s.index].pos, _ramps[i].pos) < 150f))
                    continue;
                var sign = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(sign.GetComponent<Collider>());
                sign.name = "StuntSign";
                sign.transform.SetParent(_rampObjects[i], false);
                sign.transform.localPosition = new Vector3(0f, 3.6f, -1.5f);
                sign.transform.localScale = new Vector3(1.6f, 1.6f, 0.2f);
                sign.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);       // a gold diamond
                var r = sign.GetComponent<MeshRenderer>();
                r.sharedMaterial = Materials.Emissive(Palette.Hex("FFC83A"), 1.6f);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _stunts.Add((i, sign));
            }
        }

        /// <summary>Unused stunt-jump ramps (for the minimap).</summary>
        public IEnumerable<Vector3> StuntPositions
        {
            get { foreach (var s in _stunts) yield return _ramps[s.index].pos; }
        }

        /// <summary>On an unused stunt ramp, heading up it? Uses it up (once per run).</summary>
        public bool TryStunt(Vector3 pos, Vector3 forward)
        {
            for (int k = 0; k < _stunts.Count; k++)
            {
                var (p, dir) = _ramps[_stunts[k].index];
                var to = pos - p;
                to.y = 0f;
                float along = Vector3.Dot(to, dir);
                float across = Vector3.Dot(to, new Vector3(dir.z, 0f, -dir.x));
                if (along > -1.5f && along < 2.4f && Mathf.Abs(across) < 2.2f && Vector3.Dot(forward, dir) > 0.6f)
                {
                    if (_stunts[k].sign != null)
                        Destroy(_stunts[k].sign);
                    _stunts.RemoveAt(k);
                    return true;
                }
            }
            return false;
        }

        static readonly Vector3[] Sides = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };

        static Vector3 BlockCenter(int bx, int by) =>
            new((bx * World.Block + 1) * World.TileSize + World.Lot / 2f, 0f, (by * World.Block + 1) * World.TileSize + World.Lot / 2f);

        Vector3 RandomOffset(float half) => new(Lerp(-half, half), 0f, Lerp(-half, half));
        float Lerp(float a, float b) => Mathf.Lerp(a, b, (float)_rng.NextDouble());
        Vector3 RandomAxis() => Sides[_rng.Next(4)];

        /// <summary>Somewhere in the park, but out of the middle where the jets and UFOs wait.</summary>
        Vector3 ParkRampSpot(Vector3 c)
        {
            var o = RandomOffset(16f);
            if (Mathf.Abs(o.x) < 9f && Mathf.Abs(o.z) < 9f)
                o.x = (o.x < 0f ? -1f : 1f) * Lerp(10f, 16f);
            return c + o;
        }

        /// <summary>A random spot in the lot that isn't inside a mesa, shack or barn (a few tries).</summary>
        Vector3 ClearSpot(Vector3 c, float half)
        {
            var p = c + RandomOffset(half);
            for (int i = 0; i < 8 && World.IsBlocked(p, 4f); i++)
                p = c + RandomOffset(half);
            return p;
        }

        // --- Street furniture ---

        /// <summary>Hydrants, bins and cones along the sidewalk at the edge of a town block.</summary>
        void StreetFurniture(Vector3 c, District d)
        {
            const float edge = World.Lot / 2f - 0.9f;
            foreach (var side in Sides)
            {
                var along = new Vector3(side.z, 0f, side.x);
                int n = _rng.Next(0, d == District.Downtown ? 4 : 3);
                for (int i = 0; i < n; i++)
                {
                    // (Not at the very middle of a suburban block's side: that is where the duck family's puddles may be.)
                    float t = Lerp(-17f, 17f);
                    if (d == District.Suburb && Mathf.Abs(t) < 3.5f)
                        t = t < 0f ? -3.5f : 3.5f;
                    var p = c + side * edge + along * t + Vector3.up * World.Curb;
                    double roll = _rng.NextDouble();
                    if (roll < 0.35) PlaceBreakable(Model("hydrant"), p, BreakKind.Hydrant);
                    else if (roll < 0.75) PlaceBreakable(Model("bin"), p, BreakKind.Light);
                    else PlaceBreakable(Model("cone"), p, BreakKind.Light);
                }
            }
        }

        /// <summary>Wooden fence sections along one or two edges of a farm field.</summary>
        void Fences(Vector3 c)
        {
            const float edge = World.Lot / 2f - 0.8f;
            int sides = _rng.Next(1, 3);
            for (int s = 0; s < sides; s++)
            {
                var side = Sides[_rng.Next(4)];
                var along = new Vector3(side.z, 0f, side.x);
                var rot = Quaternion.LookRotation(side);
                for (float t = -18f; t <= 18f; t += 3.2f)
                    PlaceBreakable(Model("fence"), c + side * edge + along * t, BreakKind.Fence, rot);
            }
        }

        /// <summary>Roadworks on one lane next to a block: a line of cones, striped barriers and a sign.</summary>
        void Construction(Vector3 c, Vector3 side)
        {
            // The road beside this block edge, in its outer lane on our side.
            var along = new Vector3(side.z, 0f, side.x);
            var laneCenter = c + side * (World.Lot / 2f + World.TileSize / 2f - 5.4f);
            var rot = Quaternion.LookRotation(along);
            if (_world.TileAt(World.TileOf(laneCenter)) != Tile.Road)
                return;                                      // that road is under water here
            for (float t = -12f; t <= 12f; t += 3f)
                PlaceBreakable(Model("cone"), laneCenter + along * t + side * 1.6f, BreakKind.Light);
            PlaceBreakable(Model("barrier"), laneCenter - along * 13.5f, BreakKind.Barrier, rot);
            PlaceBreakable(Model("barrier"), laneCenter + along * 13.5f, BreakKind.Barrier, rot);
            PlaceBreakable(Model("roadsign"), laneCenter + along * -9f - side * 0.5f, BreakKind.Light, rot);
        }

        enum BreakKind { Light, Barrier, Fence, Hydrant }

        void PlaceBreakable((Mesh mesh, Material[] mats) model, Vector3 pos, BreakKind kind, Quaternion? rot = null)
        {
            if (_world != null && _world.NearRail(pos, 1f))
                return;                                       // keep the tracks clear
            var go = new GameObject(model.mesh.name);
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(pos, rot ?? Quaternion.Euler(0f, _rng.Next(4) * 90f, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = model.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = model.mats;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            go.AddComponent<Breakable>().Kind = kind;
            _breakables.Add(pos);
        }

        /// <summary>
        /// A prop that a vehicle knocks flying: its trigger turns it into a physics
        /// object thrown along with the car. Hydrants burst into a fountain.
        /// </summary>
        class Breakable : MonoBehaviour
        {
            public BreakKind Kind;
            bool _broken;
            float _fountain;

            void OnTriggerEnter(Collider other)
            {
                var rb = other.attachedRigidbody;
                if (_broken || rb == null || rb.linearVelocity.magnitude < 3f)
                    return;
                if (!rb.TryGetComponent<Car>(out _) && !rb.TryGetComponent<OnFootPlayer>(out _))
                    return;
                _broken = true;
                var box = GetComponent<BoxCollider>();
                box.isTrigger = false;
                gameObject.layer = Layers.Debris;
                var body = gameObject.AddComponent<Rigidbody>();
                body.mass = Kind == BreakKind.Barrier ? 0.6f : 0.2f;
                body.linearVelocity = rb.linearVelocity * 1.1f + Vector3.up * Random.Range(4f, 7f);
                body.angularVelocity = Random.insideUnitSphere * 9f;
                if (Kind is BreakKind.Barrier or BreakKind.Fence)
                {
                    rb.linearVelocity *= 0.92f;       // a little drag from ploughing through
                    Effects.Impact(transform.position + Vector3.up * 0.6f, -rb.linearVelocity.normalized, 9f, false);
                }
                Sound.Play(Kind == BreakKind.Barrier ? Sfx.Impact : Sfx.Thud, transform.position, 0.7f);
                if (Kind == BreakKind.Hydrant)
                {
                    _fountain = Geyser;
                    Sound.Play(Sfx.Splash, transform.position, 0.8f);
                    FountainAt = transform.position;
                    // The gushing water floods the kerb lane: police that drive into it aquaplane.
                    var flow = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).normalized;
                    Hazards.Add(FountainAt, HazardType.Water, Geyser);
                    Hazards.Add(FountainAt + flow * 3.5f, HazardType.Water, Geyser);
                }
                if (rb.TryGetComponent<PlayerCar>(out _) || rb.TryGetComponent<OnFootPlayer>(out _))
                    Smashed?.Invoke();
                Destroy(gameObject, Kind == BreakKind.Hydrant ? Geyser + 0.5f : 6f);
            }

            Vector3 FountainAt;
            const float Geyser = 8f;

            void Update()
            {
                if (_fountain <= 0f)
                    return;
                _fountain -= Time.deltaTime;
                Effects.Splash(FountainAt + Vector3.up * 0.8f, 10f);
                if (Random.value < Time.deltaTime * 10f)
                    Effects.Sparkle(FountainAt + Vector3.up * 3.5f + Random.insideUnitSphere, Palette.Hex("A8D8FF"), 3, 1.5f, Vector3.up * 6f);   // a tall jet of water
            }
        }

        // --- Ramps ---

        void Ramp(Vector3 pos, Vector3 dir)
        {
            if (_world != null && _world.NearRail(pos, 3f))
                return;
            var go = new GameObject("Ramp");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(pos + Vector3.up * 0.05f, Quaternion.LookRotation(dir));
            var (mesh, mats) = Model("ramp");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            _ramps.Add((pos, dir));
            _rampObjects.Add(go.transform);
        }

        /// <summary>A ramp put down by another feature: it jumps like any other (and is never a stunt ramp).</summary>
        public void AddRamp(Vector3 pos, Vector3 dir) => Ramp(pos, dir);

        /// <summary>True if a car here, heading this way, is driving up a ramp.</summary>
        public bool OnRamp(Vector3 pos, Vector3 forward)
        {
            foreach (var (p, dir) in _ramps)
            {
                var to = pos - p;
                to.y = 0f;
                float along = Vector3.Dot(to, dir);
                float across = Vector3.Dot(to, new Vector3(dir.z, 0f, -dir.x));
                if (along > -1.5f && along < 2.4f && Mathf.Abs(across) < 2.2f && Vector3.Dot(forward, dir) > 0.6f)
                    return true;
            }
            return false;
        }

        /// <summary>Ramps near p (for the HUD minimap-style hints and tests).</summary>
        public int RampCount => _ramps.Count;

        /// <summary>Every ramp with the way it launches you.</summary>
        public IReadOnlyList<(Vector3 pos, Vector3 dir)> Ramps => _ramps;

        public IEnumerable<Vector3> RampPositions
        {
            get { foreach (var (p, _) in _ramps) yield return p; }
        }

        // --- Gas & Repair ---

        void PlaceStations(List<(Vector3 center, Vector3 dir)> candidates, Vector3 spawn)
        {
            // One near the start so the player learns what it is, the rest spread at random.
            candidates.Sort((a, b) => Vector3.Distance(a.center, spawn).CompareTo(Vector3.Distance(b.center, spawn)));
            var chosen = new List<(Vector3, Vector3)>();
            if (candidates.Count > 4)
                chosen.Add(candidates[4 + _rng.Next(Mathf.Min(8, candidates.Count - 4))]);
            while (chosen.Count < RepairStations && candidates.Count > 0)
            {
                var pick = candidates[_rng.Next(candidates.Count)];
                bool farEnough = true;
                // Not on a car park (the pad and pumps would sit on the parked cars).
                if (_world.InParkingLot(pick.center + pick.dir * (World.Lot / 2f - 3.6f), 5f))
                {
                    candidates.Remove(pick);
                    continue;
                }
                foreach (var (c, _) in chosen)
                    if (Vector3.Distance(c, pick.center) < World.TileSize * World.Block * 2.5f)
                        farEnough = false;
                if (farEnough)
                    chosen.Add(pick);
                candidates.Remove(pick);
            }
            foreach (var (c, dir) in chosen)
                BuildStation(c + dir * (World.Lot / 2f - 3.6f), dir);
        }

        /// <summary>A glowing pad by the road with two fuel pumps and a wrench sign behind it.</summary>
        void BuildStation(Vector3 pos, Vector3 facing)
        {
            if (_world != null && _world.NearRail(pos, 6f))
                return;
            var root = new GameObject("GasAndRepair").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(pos + Vector3.up * World.Curb, Quaternion.LookRotation(facing));
            var pad = Place(Model("pad"), root, Vector3.zero);
            var pumpA = Place(Model("pump"), root, new Vector3(-3.2f, 0f, -1.2f)).transform;
            var pumpB = Place(Model("pump"), root, new Vector3(3.2f, 0f, -1.2f)).transform;
            Place(Model("wrenchsign"), root, new Vector3(0f, 0f, -3.4f));
            var glow = new GameObject("PadLight").AddComponent<Light>();
            glow.transform.SetParent(root, false);
            glow.transform.localPosition = Vector3.up * 2f;
            glow.type = LightType.Point;
            glow.color = Palette.RepairGreen;
            glow.range = 9f;
            glow.intensity = 4f;
            glow.shadows = LightShadows.None;
            _stations.Add(new Station { Pos = root.position, Pad = pad, Glow = glow, Pumps = new[] { pumpA, pumpB } });
        }

        static MeshRenderer Place((Mesh mesh, Material[] mats) model, Transform parent, Vector3 local)
        {
            var go = new GameObject(model.mesh.name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.AddComponent<MeshFilter>().sharedMesh = model.mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = model.mats;
            return r;
        }

        /// <summary>If p is on a ready station pad, uses it up (it recharges) and returns true.</summary>
        public bool TryRepair(Vector3 p)
        {
            foreach (var s in _stations)
            {
                if (Time.time < s.ReadyAt)
                    continue;
                var d = s.Pos - p;
                d.y = 0f;
                if (d.magnitude > RepairRadius)
                    continue;
                s.ReadyAt = Time.time + RepairCooldown;
                s.Pad.sharedMaterials = Model("padused").Item2;
                s.Glow.enabled = false;
                return true;
            }
            return false;
        }

        // --- Traffic lights ---

        public static bool HasLights(Vector2Int junction) => LitJunctions.Contains(junction);

        /// <summary>Is the light showing red (not amber, not green) for traffic travelling along X (else along Z)?</summary>
        public static bool Red(bool alongX) => RedAt(Time.time, alongX);

        /// <summary>The same, at a given moment on the game clock.</summary>
        public static bool RedAt(float time, bool alongX)
        {
            float t = Mathf.Repeat(time, LightCycle);
            return alongX ? t >= LightCycle / 2f : t < LightCycle / 2f;
        }

        /// <summary>Is the light green for traffic travelling along X (else along Z)? All junctions run in sync.</summary>
        public static bool Green(bool alongX)
        {
            float t = Time.time % LightCycle;
            return alongX ? t < LightCycle / 2f - 1.5f : t >= LightCycle / 2f && t < LightCycle - 1.5f;
        }

        void BuildTrafficLights(World world)
        {
            _lampX = new Material(Materials.Emissive(Palette.LightGreen, 2.5f)) { name = "LampX" };
            _lampZ = new Material(Materials.Emissive(Palette.LightRed, 2.5f)) { name = "LampZ" };
            _lightPhase = -1;
            for (int iy = 0; iy < World.MapTiles; iy += World.Block)
            for (int ix = 0; ix < World.MapTiles; ix += World.Block)
            {
                var junction = new Vector2Int(ix, iy);
                var center = World.TileCenter(junction);
                // Only junctions that touch downtown get lights.
                bool downtown = false;
                foreach (var o in new[] { new Vector3(1, 0, 1), new Vector3(-1, 0, 1), new Vector3(1, 0, -1), new Vector3(-1, 0, -1) })
                    if (world.DistrictAt(center + o * (World.TileSize * 1.5f)) == District.Downtown)
                        downtown = true;
                if (!downtown)
                    continue;
                LitJunctions.Add(junction);
                // Two poles on opposite corners; each shows both directions' lights.
                foreach (var corner in new[] { new Vector3(1, 0, -1), new Vector3(-1, 0, 1) })
                {
                    var foot = center + corner * (World.TileSize / 2f + 0.7f) + Vector3.up * World.Curb;
                    if (world.IsWater(foot))
                        continue;                            // that corner is in the river
                    var pole = Place(Model("lightpole"), transform, Vector3.zero);
                    pole.transform.position = foot;
                    Lamp(foot + new Vector3(0f, 3.4f, 0f) + Vector3.right * 0.35f * -corner.x, _lampZ);
                    Lamp(foot + new Vector3(0f, 3.4f, 0f) + Vector3.forward * 0.35f * -corner.z, _lampX);
                }
            }
        }

        void Lamp(Vector3 pos, Material mat)
        {
            var lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(lamp.GetComponent<Collider>());
            lamp.name = "TrafficLamp";
            lamp.transform.SetParent(transform, false);
            lamp.transform.position = pos;
            lamp.transform.localScale = Vector3.one * 0.45f;
            var r = lamp.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Update()
        {
            // Lamps: shared materials, so every junction changes together.
            float t = Time.time % LightCycle;
            int phase = t < LightCycle / 2f - 1.5f ? 0 : t < LightCycle / 2f ? 1 : t < LightCycle - 1.5f ? 2 : 3;
            if (phase != _lightPhase && _lampX != null)
            {
                _lightPhase = phase;
                SetLamp(_lampX, phase == 0 ? Palette.LightGreen : phase == 1 ? Palette.LightAmber : Palette.LightRed);
                SetLamp(_lampZ, phase == 2 ? Palette.LightGreen : phase == 3 ? Palette.LightAmber : Palette.LightRed);
            }
            foreach (var s in _stations)
                if (!s.Glow.enabled && Time.time >= s.ReadyAt)
                {
                    s.Glow.enabled = true;
                    s.Pad.sharedMaterials = Model("pad").Item2;
                    if (s.Blown)
                    {
                        s.Blown = false;                       // rebuilt
                        foreach (var pump in s.Pumps)
                            pump.gameObject.SetActive(true);
                    }
                }
        }

        static void SetLamp(Material m, Color c)
        {
            m.SetColor("_BaseColor", c);
            m.SetColor("_EmissionColor", c.linear * 2.5f);
        }

        // --- Models ---

        static (Mesh, Material[]) Model(string name)
        {
            if (Meshes.TryGetValue(name, out var m))
                return m;
            var v = new Dictionary<Vector3Int, Color>();
            float voxel = 0.2f;
            static Vector3Int V(int x, int y, int z) => new(x, y, z);
            switch (name)
            {
                case "cone":
                    Voxel.Fill(v, V(0, 0, 0), V(2, 0, 2), Palette.Cone);
                    Voxel.Fill(v, V(1, 1, 1), V(1, 3, 1), Palette.Cone);
                    v[V(1, 2, 1)] = Palette.White;
                    break;
                case "hydrant":
                    Voxel.Fill(v, V(0, 0, 0), V(2, 3, 2), Palette.Hydrant);
                    Voxel.Fill(v, V(-1, 2, 1), V(3, 2, 1), Palette.Hydrant);
                    v[V(1, 4, 1)] = Palette.Hub;
                    break;
                case "bin":
                    Voxel.Fill(v, V(0, 0, 0), V(2, 4, 2), Palette.BinGreen);
                    Voxel.Fill(v, V(0, 5, 0), V(2, 5, 2), Palette.Bumper);
                    break;
                case "barrier":
                    for (int x = 0; x < 14; x++)
                        Voxel.Fill(v, V(x, 2, 0), V(x, 3, 0), (x / 2) % 2 == 0 ? Palette.Hydrant : Palette.White);
                    Voxel.Fill(v, V(0, 0, 0), V(0, 1, 0), Palette.Bumper);
                    Voxel.Fill(v, V(13, 0, 0), V(13, 1, 0), Palette.Bumper);
                    v[V(0, 4, 0)] = Palette.LightAmber;
                    v[V(13, 4, 0)] = Palette.LightAmber;
                    break;
                case "roadsign":
                    Voxel.Fill(v, V(2, 0, 0), V(2, 4, 0), Palette.Hub);
                    for (int y = 0; y < 5; y++)                             // orange diamond "men at work"
                    for (int x = 0; x < 5; x++)
                        if (Mathf.Abs(x - 2) + Mathf.Abs(y - 2) <= 2)
                            v[V(x, 5 + y, 0)] = Palette.Cone;
                    v[V(2, 7, -1)] = Palette.Bumper;
                    break;
                case "fence":
                    Voxel.Fill(v, V(0, 0, 0), V(0, 5, 0), Palette.Wood);
                    Voxel.Fill(v, V(15, 0, 0), V(15, 5, 0), Palette.Wood);
                    Voxel.Fill(v, V(0, 2, 0), V(15, 2, 0), Palette.Wood);
                    Voxel.Fill(v, V(0, 4, 0), V(15, 4, 0), Palette.Wood);
                    break;
                case "ramp":
                    // A wedge 3.2 wide and 4.4 long rising to 1.2, with yellow chevrons on top.
                    voxel = 0.4f;
                    for (int z = 0; z < 11; z++)
                    {
                        int h = z * 3 / 10;
                        for (int x = 0; x < 8; x++)
                        {
                            Voxel.Fill(v, V(x, 0, z), V(x, h, z), Palette.Hub);
                            if (Mathf.Abs(x - 3.5f) + 1 == z % 4 + 1 || (x == 3 || x == 4) && z % 4 == 0)
                                v[V(x, h, z)] = Palette.Accent;
                        }
                    }
                    Voxel.Fill(v, V(0, 0, 11), V(7, 3, 11), Palette.Bumper);
                    break;
                case "pad":
                case "padused":
                    voxel = 0.4f;
                    var glow = name == "pad" ? Palette.RepairGreen : Palette.Hub;
                    Voxel.Fill(v, V(0, 0, 0), V(13, 0, 13), Palette.Bumper);
                    for (int i = 0; i < 14; i++)
                    {
                        v[V(i, 0, 0)] = glow; v[V(i, 0, 13)] = glow;
                        v[V(0, 0, i)] = glow; v[V(13, 0, i)] = glow;
                    }
                    Voxel.Fill(v, V(6, 0, 3), V(7, 0, 10), glow);            // a big "+"
                    Voxel.Fill(v, V(3, 0, 6), V(10, 0, 7), glow);
                    break;
                case "pump":
                    voxel = 0.25f;
                    Voxel.Fill(v, V(0, 0, 0), V(3, 0, 2), Palette.Hub);
                    Voxel.Fill(v, V(0, 1, 0), V(3, 7, 2), Palette.Hydrant);
                    Voxel.Fill(v, V(1, 5, 3), V(2, 6, 3), Palette.Glass);     // display
                    v[V(4, 4, 1)] = Palette.Bumper;                            // nozzle
                    v[V(4, 3, 1)] = Palette.Bumper;
                    break;
                case "wrenchsign":
                    voxel = 0.25f;
                    Voxel.Fill(v, V(0, 0, 0), V(0, 11, 0), Palette.Hub);
                    Voxel.Fill(v, V(12, 0, 0), V(12, 11, 0), Palette.Hub);
                    Voxel.Fill(v, V(0, 12, 0), V(12, 18, 0), Palette.MenuBlue);
                    Voxel.Fill(v, V(3, 15, -1), V(9, 15, -1), Palette.White);   // wrench handle
                    Voxel.Fill(v, V(2, 14, -1), V(2, 16, -1), Palette.White);   // jaws
                    Voxel.Fill(v, V(10, 14, -1), V(10, 16, -1), Palette.White);
                    v[V(1, 14, -1)] = Palette.White; v[V(1, 16, -1)] = Palette.White;
                    v[V(11, 14, -1)] = Palette.White; v[V(11, 16, -1)] = Palette.White;
                    break;
                default: // "lightpole"
                    voxel = 0.25f;
                    Voxel.Fill(v, V(-1, 0, -1), V(1, 0, 1), Palette.LampPole);
                    Voxel.Fill(v, V(0, 1, 0), V(0, 15, 0), Palette.LampPole);
                    Voxel.Fill(v, V(-1, 12, -1), V(1, 15, 1), Palette.Bumper);   // housing the lamps sit on
                    break;
            }
            Meshes[name] = m = Voxel.Build(v, voxel).Commit("prop_" + name,
                c => c == Palette.RepairGreen || c == Palette.LightAmber ? Materials.Emissive(c, 2f) : Materials.For(c));
            return m;
        }

        void OnDestroy()
        {
            if (_lampX != null) Destroy(_lampX);
            if (_lampZ != null) Destroy(_lampZ);
        }
    }
}
