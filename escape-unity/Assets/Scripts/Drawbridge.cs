using UnityEngine;

namespace Escape
{
    /// <summary>
    /// One of the river bridges is a drawbridge. Every minute and a half or so the red lights
    /// flash, traffic stops, and the middle section splits and lifts. Hit it fast and the raised
    /// leaves are a ramp: you leap the gap (+500). Too slow and it stops you. Police who don't
    /// stop in time go into the river.
    /// </summary>
    public class Drawbridge : MonoBehaviour
    {
        public const float JumpSpeed = 16f;
        public const int JumpBonus = 500;
        /// <summary>How far past the hinge cars wait (half a car length, so no nose pokes over the rising leaf).</summary>
        const float Clear = 3.2f;
        const float Half = World.TileSize / 2f, MaxAngle = 62f, LiftTime = 2.5f, Warning = 4f, UpTime = 9f;

        public enum Phase { Down, Warning, Raising, Up, Lowering }

        static Drawbridge _instance;
        Vector3 _gap;                         // centre of the opening section
        Transform _left, _right, _water;
        GameObject[] _lamps;
        Light _flash;
        float _timer, _angle;
        public Phase State { get; private set; } = Phase.Down;
        public bool Exists { get; private set; }
        public Vector3 Gap => _gap;
        /// <summary>Open enough that you can't just drive over.</summary>
        public bool Open => _angle > 12f;

        /// <summary>The run's events, for the game to react to.</summary>
        public event System.Action Warned, Jumped, Blocked;

        public void Init(World world)
        {
            _instance = this;
            // Pick a random bridge and use its middle section.
            var options = new System.Collections.Generic.List<Vector2Int>();
            for (int y = 0; y < World.MapTiles; y += World.Block)
            for (int x = 2; x < World.MapTiles; x += World.Block)
            {
                var t = new Vector2Int(x, y);
                if (world.IsBridge(t) && world.IsBridge(t + Vector2Int.left) && world.IsBridge(t + Vector2Int.right))
                    options.Add(t);
            }
            if (options.Count == 0)
                return;
            Exists = true;
            _gap = World.TileCenter(options[Random.Range(0, options.Count)]);
            _gap.y = 0f;
            _left = Leaf(-1f);
            _right = Leaf(1f);
            var water = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(water.GetComponent<Collider>());
            water.transform.SetParent(transform, false);
            water.transform.position = _gap + Vector3.up * 0.03f;
            water.transform.localScale = new Vector3(World.TileSize - 0.2f, 0.02f, World.TileSize - 1.2f);
            water.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Sea);
            _water = water.transform;
            _water.gameObject.SetActive(false);
            // Red warning lamps on posts at both ends, both sides.
            _lamps = new GameObject[4];
            int i = 0;
            foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
            {
                var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(post.GetComponent<Collider>());
                post.transform.SetParent(transform, false);
                post.transform.position = _gap + new Vector3(sx * (Half + 1f), 1.2f, sz * (Half - 0.3f));
                post.transform.localScale = new Vector3(0.25f, 2.4f, 0.25f);
                post.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Hex("2A2C33"));
                var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(lamp.GetComponent<Collider>());
                lamp.transform.SetParent(transform, false);
                lamp.transform.position = post.transform.position + Vector3.up * 1.4f;
                lamp.transform.localScale = Vector3.one * 0.55f;
                lamp.GetComponent<MeshRenderer>().sharedMaterial = Materials.Emissive(Palette.SirenRed, 3f);
                lamp.SetActive(false);
                _lamps[i++] = lamp;
            }
            _flash = new GameObject("BridgeFlash").AddComponent<Light>();
            _flash.transform.SetParent(transform, false);
            _flash.transform.position = _gap + Vector3.up * 4f;
            _flash.type = LightType.Point;
            _flash.range = 26f;
            _flash.color = Palette.SirenRed;
            _flash.shadows = LightShadows.None;
            _flash.intensity = 0f;
            _timer = Random.Range(40f, 70f);
        }

        Transform Leaf(float side)
        {
            // A hinge at the outer edge of the middle section; the deck reaches in to the middle.
            var hinge = new GameObject("Leaf").transform;
            hinge.SetParent(transform, false);
            hinge.position = _gap + new Vector3(side * Half, 0.02f, 0f);
            var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(deck.GetComponent<Collider>());
            deck.transform.SetParent(hinge, false);
            deck.transform.localPosition = new Vector3(-side * (Half / 2f - 0.05f), -0.2f, 0f);
            deck.transform.localScale = new Vector3(Half - 0.1f, 0.4f, World.TileSize - 1.2f);
            deck.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.RoadAsphalt);
            var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(stripe.GetComponent<Collider>());
            stripe.transform.SetParent(hinge, false);
            stripe.transform.localPosition = new Vector3(-side * (Half - 0.4f), 0.01f, 0f);
            stripe.transform.localScale = new Vector3(0.6f, 0.04f, World.TileSize - 1.2f);
            stripe.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Hex("F2C230"));
            hinge.gameObject.SetActive(false);                   // the real road shows until it starts to lift
            return hinge;
        }

        /// <summary>For tests: start the warning now.</summary>
        public void DebugOpenNow()
        {
            if (Exists && State == Phase.Down)
                _timer = 0f;
        }

        /// <summary>Traffic waits at the lights while the bridge is (about to be) up.</summary>
        public static bool ShouldStop(Vector3 pos, Vector3 forward)
        {
            var b = _instance;
            if (b == null || !b.Exists || b.State == Phase.Down)
                return false;
            var to = b._gap - pos;
            if (Mathf.Abs(to.z) > Half || Mathf.Abs(to.x) < Half + Clear || Mathf.Abs(to.x) > Half + 24f)
                return false;
            return forward.x * Mathf.Sign(to.x) > 0.5f;
        }

        /// <summary>One frame. Returns how many police cars just drove into the river.</summary>
        public int Tick(float dt, PlayerCar car, Vector3 player, System.Collections.Generic.IEnumerable<PoliceCar> police)
        {
            _scanTimer -= dt;
            _blockedCooldown -= dt;
            if (!Exists)
                return 0;
            switch (State)
            {
                case Phase.Down:
                    if ((_timer -= dt) <= 0f)
                    {
                        State = Phase.Warning;
                        _timer = Warning;
                        _giveUp = 12f;
                        Warned?.Invoke();
                    }
                    break;
                case Phase.Warning:
                    // Only lifts once nobody is on the opening section.
                    if ((_giveUp -= dt) <= 0f)
                    {
                        // Something's parked on it: forget it this time.
                        State = Phase.Down;
                        _timer = Random.Range(40f, 60f);
                        break;
                    }
                    if ((_timer -= dt) <= 0f && !Occupied(player))
                    {
                        State = Phase.Raising;
                        _left.gameObject.SetActive(true);
                        _right.gameObject.SetActive(true);
                        _water.gameObject.SetActive(true);
                    }
                    break;
                case Phase.Raising:
                    _angle = Mathf.MoveTowards(_angle, MaxAngle, MaxAngle / LiftTime * dt);
                    if (_angle >= MaxAngle)
                    {
                        State = Phase.Up;
                        _timer = UpTime;
                    }
                    break;
                case Phase.Up:
                    if ((_timer -= dt) <= 0f)
                        State = Phase.Lowering;
                    break;
                case Phase.Lowering:
                    _angle = Mathf.MoveTowards(_angle, 0f, MaxAngle / LiftTime * dt);
                    if (_angle <= 0f)
                    {
                        State = Phase.Down;
                        _timer = Random.Range(70f, 100f);
                        _left.gameObject.SetActive(false);
                        _right.gameObject.SetActive(false);
                        _water.gameObject.SetActive(false);
                    }
                    break;
            }
            _left.localRotation = Quaternion.Euler(0f, 0f, _angle);      // each leaf tips its inner end up
            _right.localRotation = Quaternion.Euler(0f, 0f, -_angle);
            bool blink = State != Phase.Down && Time.time % 0.7f < 0.35f;
            for (int i = 0; i < _lamps.Length; i++)
                _lamps[i].SetActive(State != Phase.Down && (blink ^ (i % 2 == 0)));
            _flash.intensity = blink ? 3f : 0f;
            if (_angle > 0f)
                HandlePlayer(car);                      // from the first moment it moves, not only once it's well up
            if (!Open)
                return 0;
            SinkTraffic();
            int sunk = 0;
            foreach (var cop in police)
            {
                if (cop == null || cop.IsWrecked || cop.Flies || cop.IsBoat)
                    continue;
                var d = cop.transform.position - _gap;
                if (Mathf.Abs(d.x) > Half - 1f || Mathf.Abs(d.z) > Half)
                    continue;
                cop.TakeDamage(999f);
                Effects.Splash(cop.transform.position, 2f);
                Sound.Play(Sfx.Splash, cop.transform.position, 1f, 0.8f);
                sunk++;
            }
            return sunk;
        }

        void HandlePlayer(PlayerCar car)
        {
            if (car == null || car.Flying || car.Hopping || car.IsBoatHull)
                return;
            var p = car.transform.position;
            var d = p - _gap;
            if (Mathf.Abs(d.z) > Half || Mathf.Abs(d.x) > Half + Clear - 0.1f)
                return;
            float side = Mathf.Sign(d.x);
            var v = car.Velocity;
            float toward = -v.x * side;               // speed in towards the opening
            if (toward > JumpSpeed && _angle > 20f)
            {
                // Up the raised leaf and over the gap, landing on the far side.
                float speed = Mathf.Max(toward, 24f);
                var dir = new Vector3(-side, 0f, 0f);
                car.Launch(dir * speed, 4.5f, (World.TileSize + 10f) / speed);
                Jumped?.Invoke();
                return;
            }
            // Too slow (or not heading in): the raised leaf stops you at the edge.
            car.Rb.position = new Vector3(_gap.x + side * (Half + Clear), p.y, p.z);
            if (v.x * side < 0f)
                car.Rb.linearVelocity = new Vector3(0f, 0f, v.z);     // the inward part of the speed is gone
            if (_blockedCooldown <= 0f)
            {
                _blockedCooldown = 2f;
                Blocked?.Invoke();
            }
        }

        float _scanTimer, _blockedCooldown, _giveUp;
        TrafficCar[] _traffic = System.Array.Empty<TrafficCar>();
        PlayerCar[] _parked = System.Array.Empty<PlayerCar>();

        bool OnSection(Vector3 p) => Mathf.Abs(p.x - _gap.x) < Half + Clear && Mathf.Abs(p.z - _gap.z) < Half;

        /// <summary>A few times a second: who's around (a scene scan is too slow for every frame).</summary>
        void Scan()
        {
            if (_scanTimer > 0f)
                return;
            _scanTimer = 0.3f;
            _traffic = FindObjectsByType<TrafficCar>(FindObjectsSortMode.None);
            _parked = FindObjectsByType<PlayerCar>(FindObjectsSortMode.None);
        }

        /// <summary>The player (driving or on foot), a parked car of theirs, or live traffic on the section.</summary>
        bool Occupied(Vector3 player)
        {
            if (OnSection(player))
                return true;
            Scan();
            foreach (var t in _traffic)
                if (t != null && OnSection(t.transform.position))
                    return true;                            // (a wreck there too: it gives up after a while)
            foreach (var c in _parked)
                if (c != null && !c.IsDestroyed && OnSection(c.transform.position))
                    return true;
            return false;
        }

        /// <summary>Any traffic that ends up on the open section (it spawned there, or didn't stop) drops into the river.</summary>
        void SinkTraffic()
        {
            Scan();
            foreach (var t in _traffic)
            {
                if (t == null || Mathf.Abs(t.transform.position.x - _gap.x) > Half - 1f || Mathf.Abs(t.transform.position.z - _gap.z) > Half)
                    continue;
                Effects.Splash(t.transform.position, 1.6f);
                Sound.Play(Sfx.Splash, t.transform.position, 0.7f, 0.9f);
                Destroy(t.gameObject);
            }
        }

        void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }
    }
}
