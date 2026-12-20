using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Civilian car: drives in the right-hand lane from intersection to intersection,
    /// picks a random way at each one, stops at red lights downtown, brakes for
    /// anything in front of it, and pulls over to the outer lane and slows down when
    /// a police car with its siren on comes close. A hard enough crash disables it.
    /// </summary>
    public class TrafficCar : Car
    {
        static readonly float[] Lanes = { 1.8f, 5.4f };   // inner and outer lane, right of the centre line
        const float LookAhead = 9f;
        const float ArriveDistance = 3f;
        const float StopLineDistance = 13f;   // how far before the junction centre cars wait at a red light
        const float SirenDistance = 16f;
        const float DisableImpact = 22f;
        static readonly Vector2Int[] Directions = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };
        // What drives where: taxis and buses downtown, family cars in the suburbs, pickups out of town.
        static readonly CarKind[] DowntownKinds =
        {
            CarKind.Taxi, CarKind.Taxi, CarKind.Sedan, CarKind.Sedan, CarKind.Hatchback,
            CarKind.Van, CarKind.Bus, CarKind.Bus, CarKind.Suv, CarKind.Sedan,
        };
        static readonly CarKind[] SuburbKinds =
        {
            CarKind.Sedan, CarKind.Hatchback, CarKind.Suv, CarKind.Suv, CarKind.Pickup,
            CarKind.Van, CarKind.Sedan, CarKind.Hatchback, CarKind.Taxi,
        };
        static readonly CarKind[] RuralKinds =
        {
            CarKind.Pickup, CarKind.Pickup, CarKind.Pickup, CarKind.Suv, CarKind.Van, CarKind.Sedan,
        };

        Vector2Int _dir;
        Vector2Int _target;      // next intersection tile
        float _lane, _homeLane;
        float _cruise;
        bool _disabled, _burnt;
        public override bool CanCatchFire => !_burnt;
        /// <summary>Crashed out or burnt: just a wreck in the road.</summary>
        public bool Wrecked => _disabled || _burnt;
        float _smokeTimer;

        void Awake()
        {
            _lane = _homeLane = Lanes[Random.Range(0, Lanes.Length)];
            _cruise = Random.Range(11f, 16f);          // some drivers are in more of a hurry
            maxSpeed = _cruise;
        }

        /// <summary>Places the car on the road tile at pos, heading for the next intersection.</summary>
        public void Setup(Vector3 pos) => Setup(pos, false);

        /// <summary>A rival gang car: a purple muscle car that rams any police car it sees.</summary>
        public bool Gang { get; private set; }
        public static int GangCount;
        /// <summary>Set by the game each frame: gangs only pick fights during a police run.</summary>
        public static bool GangActive;
        bool _gangCounted;

        void GangGone()
        {
            if (_gangCounted)
                GangCount = Mathf.Max(0, GangCount - 1);
            _gangCounted = false;
        }

        /// <summary>After a ram the car is off its route: pick the road it's on and carry on to the next junction.</summary>
        void ReRoute()
        {
            var t = World.TileOf(transform.position);
            if (CurrentWorld == null)
                return;
            if (CurrentWorld.TileAt(t) != Tile.Road)
            {
                // Ploughed off the road: head back to the nearest junction and carry on from there.
                int top = (World.MapTiles - 1) / World.Block * World.Block;
                var j = new Vector2Int(Mathf.Clamp(Mathf.RoundToInt(t.x / (float)World.Block) * World.Block, 0, top),
                                       Mathf.Clamp(Mathf.RoundToInt(t.y / (float)World.Block) * World.Block, 0, top));
                if (CurrentWorld.TileAt(j) != Tile.Road)
                {
                    _disabled = true;                  // nowhere sensible to go: it gives up there
                    GangGone();
                    return;
                }
                var to = j - t;
                _dir = Mathf.Abs(to.x) >= Mathf.Abs(to.y) ? new Vector2Int(to.x >= 0 ? 1 : -1, 0) : new Vector2Int(0, to.y >= 0 ? 1 : -1);
                _target = j;
                return;
            }
            bool alongX = t.y % World.Block == 0 && t.x % World.Block != 0 || t.x % World.Block == 0 && t.y % World.Block == 0 && Mathf.Abs(transform.forward.x) > Mathf.Abs(transform.forward.z);
            int sign = alongX ? (transform.forward.x >= 0f ? 1 : -1) : (transform.forward.z >= 0f ? 1 : -1);
            _dir = alongX ? new Vector2Int(sign, 0) : new Vector2Int(0, sign);
            if (t.x % World.Block == 0 && t.y % World.Block == 0)
            {
                // On a junction: choose a real road out of it (never into the sea or off the map).
                _target = t;
                PickNextDirection();
                return;
            }
            var next = t + _dir;
            for (int i = 0; i < World.Block * 2 && (next.x % World.Block != 0 || next.y % World.Block != 0); i++)
                next += _dir;
            _target = next;
        }
        float _ramTimer, _ramCooldown;
        PoliceCar _ramTarget;

        /// <summary>The rare solid-gold car (one at a time), or null.</summary>
        public static TrafficCar GoldenOne { get; private set; }
        /// <summary>The player rammed the gold car.</summary>
        public static event System.Action<TrafficCar> GoldenRammed;
        public bool Golden { get; private set; }
        /// <summary>A fuel tanker: one hard knock (or a fire) and it goes up, taking everything near it along.</summary>
        public bool Tanker { get; private set; }
        public static int TankerCount;
        /// <summary>A tanker has been hit hard enough to blow (the game lights the fuse).</summary>
        public static event System.Action<TrafficCar> TankerHit;
        bool _tankerCounted, _blown;

        void Blow()
        {
            if (!Tanker || _blown)
                return;
            _blown = true;
            _disabled = true;                            // the driver bails: it rolls to a stop while the fuse burns
            TankerGone();
            TankerHit?.Invoke(this);
        }

        void TankerGone()
        {
            if (_tankerCounted)
                TankerCount = Mathf.Max(0, TankerCount - 1);
            _tankerCounted = false;
        }

        /// <summary>
        /// A tanker lorry built from its own parts (the bus underneath only lends its size, wheels and
        /// lights): a dark chassis, a blue cab at the front and a long steel tank with red bands.
        /// </summary>
        void TankerBody()
        {
            HideBody();
            var b = ModelBounds;
            float back = b.min.z, front = b.max.z, w = b.size.x;
            var dark = Palette.Hex("2A2C33");
            const float cabLen = 1.9f, d = 2.5f;
            Prop(PrimitiveType.Cube, new Vector3(0f, 0.75f, b.center.z), new Vector3(w * 0.9f, 0.45f, b.size.z * 0.98f), dark);                 // chassis
            Prop(PrimitiveType.Cube, new Vector3(0f, 1.85f, front - cabLen * 0.5f), new Vector3(w * 0.92f, 1.9f, cabLen), Palette.Hex("3A5F8A"));   // cab
            Prop(PrimitiveType.Cube, new Vector3(0f, 2.3f, front - 0.03f), new Vector3(w * 0.8f, 0.7f, 0.12f), dark);                            // windscreen
            Prop(PrimitiveType.Cube, new Vector3(0f, 2.3f, front - cabLen * 0.45f), new Vector3(w * 0.95f, 0.6f, cabLen * 0.55f), dark);          // side windows
            float tankLen = b.size.z - cabLen - 0.5f;
            var mid = new Vector3(0f, 0.98f + d * 0.5f, back + 0.15f + tankLen * 0.5f);
            var along = Quaternion.Euler(90f, 0f, 0f);
            Prop(PrimitiveType.Cylinder, mid, new Vector3(d, tankLen * 0.5f, d), Palette.Hex("C8CCD4"), along);
            foreach (float z in new[] { -0.33f, 0f, 0.33f })
                Prop(PrimitiveType.Cylinder, mid + Vector3.forward * (z * tankLen), new Vector3(d * 1.04f, 0.1f, d * 1.04f), Palette.Hex("D8322A"), along);
            Prop(PrimitiveType.Cube, mid + Vector3.up * (d * 0.5f), new Vector3(0.5f, 0.12f, tankLen * 0.8f), dark);                             // walkway on top
            Prop(PrimitiveType.Cube, new Vector3(0f, mid.y, back + 0.1f), new Vector3(0.95f, 0.95f, 0.08f), Palette.Hex("F2A230"), Quaternion.Euler(0f, 0f, 45f));   // hazard plate
        }

        /// <summary>A car transporter: an empty one with its loading ramps down - a ramp on wheels.</summary>
        public bool Transporter { get; private set; }
        public static int TransporterCount;
        bool _transporterCounted;
        /// <summary>Tankers and transporters are dressed in their own parts over a hidden body: they can't be taken as a car.</summary>
        public bool BuiltFromParts => Tanker || Transporter || IsCashVan || IsFireworks || IsMixer || IsWedding;

        void TransporterGone()
        {
            if (_transporterCounted)
                TransporterCount = Mathf.Max(0, TransporterCount - 1);
            _transporterCounted = false;
        }

        /// <summary>
        /// The transporter's own body: a red cab, a dark chassis, and one long sloping deck that climbs from
        /// the tail up over the cab, with yellow side rails and two loading ramps let down onto the road behind.
        /// </summary>
        void TransporterBody()
        {
            HideBody();
            var b = ModelBounds;
            float back = b.min.z, front = b.max.z, w = b.size.x;
            var dark = Palette.Hex("2A2C33");
            var steel = Palette.Hex("8A8F98");
            const float cabLen = 1.9f, low = 1f, high = 3.1f;
            Prop(PrimitiveType.Cube, new Vector3(0f, 0.75f, b.center.z), new Vector3(w * 0.9f, 0.45f, b.size.z * 0.98f), dark);                  // chassis
            Prop(PrimitiveType.Cube, new Vector3(0f, 1.85f, front - cabLen * 0.5f), new Vector3(w * 0.92f, 1.9f, cabLen), Palette.Hex("C83A2E"));    // cab
            Prop(PrimitiveType.Cube, new Vector3(0f, 2.3f, front - 0.03f), new Vector3(w * 0.8f, 0.7f, 0.12f), dark);                             // windscreen
            // The deck: tail (low) to over the cab (high).
            float run = b.size.z - 0.3f, rise = high - low;
            float deckLen = Mathf.Sqrt(run * run + rise * rise);
            var tilt = Quaternion.Euler(-Mathf.Atan2(rise, run) * Mathf.Rad2Deg, 0f, 0f);       // nose up towards the front
            var mid = new Vector3(0f, (low + high) * 0.5f, back + run * 0.5f);
            Prop(PrimitiveType.Cube, mid, new Vector3(w * 0.82f, 0.16f, deckLen), steel, tilt);
            foreach (float x in new[] { -1f, 1f })
                Prop(PrimitiveType.Cube, mid + new Vector3(x * w * 0.43f, 0.22f, 0f), new Vector3(0.14f, 0.3f, deckLen), Palette.Hex("F2C230"), tilt);
            // Posts holding the deck up along its length.
            for (int i = 1; i <= 3; i++)
            {
                float k = i / 4f, z = back + run * k, top = low + rise * k;
                foreach (float x in new[] { -1f, 1f })
                    Prop(PrimitiveType.Cube, new Vector3(x * w * 0.4f, (0.98f + top) * 0.5f, z), new Vector3(0.14f, top - 0.98f, 0.14f), dark);
            }
            // Two loading ramps let down from the tail onto the road.
            const float flapRun = 2.4f;
            float flapLen = Mathf.Sqrt(flapRun * flapRun + low * low);
            var flapTilt = Quaternion.Euler(-Mathf.Atan2(low, flapRun) * Mathf.Rad2Deg, 0f, 0f);
            foreach (float x in new[] { -0.75f, 0.75f })
                Prop(PrimitiveType.Cube, new Vector3(x, low * 0.5f + 0.03f, back - flapRun * 0.5f), new Vector3(0.75f, 0.1f, flapLen), steel, flapTilt);
        }

        /// <summary>The armoured cash van (one at a time), or null. Three good knocks from the player and its doors burst.</summary>
        public static TrafficCar CashVan { get; private set; }
        public const int CashVanHits = 3, CashVanStacks = 14;
        const float CashVanImpact = 5f, CashVanTrailGap = 4.5f;
        public bool IsCashVan { get; private set; }
        /// <summary>Knocks taken from the player so far (the doors go at CashVanHits).</summary>
        public int VanHits { get; private set; }
        public bool VanOpen => VanHits >= CashVanHits;
        /// <summary>The player has knocked the cash van (the van, how many knocks so far).</summary>
        public static event System.Action<TrafficCar, int> CashVanHit;
        /// <summary>A cash stack has fallen out of the back of the van, here.</summary>
        public static event System.Action<Vector3> CashSpilled;
        int _stacksLeft;
        float _vanHitCooldown;
        Vector3 _lastSpill;

        /// <summary>The spot just behind the back doors.</summary>
        Vector3 VanTail => transform.position - transform.forward * (ModelBounds.extents.z + 1.2f);

        void SpillStack(Vector3 at)
        {
            if (_stacksLeft <= 0)
                return;
            _stacksLeft--;
            _lastSpill = transform.position;
            CashSpilled?.Invoke(at);
        }

        void UpdateCashVan(float dt)
        {
            if (!VanOpen || _stacksLeft <= 0)
                return;
            // Still rolling: a stack drops out every few metres. Stopped for good: the rest tumbles out where it stands.
            if (_disabled || _burnt)
            {
                while (_stacksLeft > 0)
                    SpillStack(VanTail + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(1f, 4.5f));
            }
            else if ((transform.position - _lastSpill).sqrMagnitude > CashVanTrailGap * CashVanTrailGap)
                SpillStack(VanTail);
        }

        /// <summary>A knock from the player: dents, then on the third the back doors burst open and the cash starts falling out.</summary>
        void KnockCashVan()
        {
            if (VanOpen || Time.time < _vanHitCooldown)
                return;
            _vanHitCooldown = Time.time + 0.7f;         // (one crash is one knock, however many times it bounces)
            VanHits++;
            Effects.Debris(VanTail + Vector3.up, Palette.Hex("5A6B5A"), 8, Vector3.up * 4f);
            Sound.Play(Sfx.ImpactHeavy, transform.position, 0.9f, 1.2f);
            if (VanOpen)
            {
                // The doors swing out and the first armful lands in the road.
                _stacksLeft = CashVanStacks;
                foreach (var door in _vanDoors)
                    if (door != null)
                        door.localRotation = Quaternion.Euler(0f, door.localPosition.x < 0f ? 110f : -110f, 0f);    // out and back, clear of the opening
                for (int i = 0; i < 4; i++)
                    SpillStack(VanTail + transform.right * Random.Range(-1.6f, 1.6f) - transform.forward * Random.Range(0f, 2.5f));
                maxSpeed = _cruise *= 1.3f;              // the driver floors it
                Sound.Play(Sfx.Cash, null, 1f, 0.9f);
            }
            CashVanHit?.Invoke(this, VanHits);
        }

        readonly List<Transform> _vanDoors = new();

        /// <summary>The cash van's extras on top of a plain van: armour plates, a gold stripe, a barred window and two back doors that can swing open.</summary>
        void CashVanBody()
        {
            var b = ModelBounds;
            float back = b.min.z, front = b.max.z, w = b.size.x, top = b.max.y;
            var armour = Palette.Hex("4A5A4A");
            var gold = Palette.Hex("E8B923");
            foreach (float x in new[] { -1f, 1f })
            {
                Prop(PrimitiveType.Cube, new Vector3(x * (w * 0.5f + 0.03f), top * 0.5f, b.center.z - 0.4f), new Vector3(0.08f, top * 0.55f, b.size.z * 0.6f), armour);    // side plates
                Prop(PrimitiveType.Cube, new Vector3(x * (w * 0.5f + 0.08f), top * 0.42f, b.center.z - 0.4f), new Vector3(0.05f, 0.22f, b.size.z * 0.6f), gold);            // gold stripe
            }
            Prop(PrimitiveType.Cube, new Vector3(0f, top + 0.12f, b.center.z - 0.5f), new Vector3(0.9f, 0.24f, 0.9f), armour);                                         // roof hatch
            Prop(PrimitiveType.Cylinder, new Vector3(0f, top + 0.3f, b.center.z - 0.5f), new Vector3(0.35f, 0.08f, 0.35f), Palette.Hex("F2A230"));                      // beacon
            // Two back doors, each hinged on its outer edge.
            foreach (float x in new[] { -1f, 1f })
            {
                var hinge = new GameObject("VanDoor").transform;
                hinge.SetParent(Model, false);
                hinge.localPosition = new Vector3(x * w * 0.45f, top * 0.5f, back - 0.06f);
                var door = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(door.GetComponent<Collider>());
                door.transform.SetParent(hinge, false);
                door.transform.localPosition = new Vector3(-x * w * 0.22f, 0f, 0f);
                door.transform.localScale = new Vector3(w * 0.44f, top * 0.7f, 0.1f);
                door.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(armour);
                _props.Add(door.GetComponent<MeshRenderer>());
                var handle = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(handle.GetComponent<Collider>());
                handle.transform.SetParent(hinge, false);
                handle.transform.localPosition = new Vector3(-x * w * 0.38f, 0f, -0.08f);
                handle.transform.localScale = new Vector3(0.08f, 0.35f, 0.06f);
                handle.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(gold);
                _props.Add(handle.GetComponent<MeshRenderer>());
                _vanDoors.Add(hinge);
            }
        }

        /// <summary>The fireworks truck (one at a time), or null. One proper knock from the player and its load goes up.</summary>
        public static TrafficCar FireworksTruck { get; private set; }
        public const float FireworksImpact = 5f, DazzleRange = 32f;
        public bool IsFireworks { get; private set; }
        /// <summary>The load has been set off.</summary>
        public bool FireworksLit { get; private set; }
        /// <summary>The player has set the fireworks truck off.</summary>
        public static event System.Action<TrafficCar> FireworksWentUp;
        Vector3 _crate;

        /// <summary>The player has knocked it: the crate catches, the driver bails, and the show starts.</summary>
        void LightFireworks()
        {
            if (FireworksLit)
                return;
            FireworksLit = true;
            _disabled = true;                            // it rolls to a stop while the rockets go up
            if (FireworksTruck == this)
                FireworksTruck = null;                   // spent: the next one may come
            gameObject.AddComponent<FireworkShow>().Begin(_crate);
            Effects.Fire(transform.TransformPoint(_crate), Vector3.up * 4f, 8, 0.9f);
            Sound.Play(Sfx.Explosion, transform.position, 0.6f, 1.4f);
            FireworksWentUp?.Invoke(this);
        }

        /// <summary>The fireworks truck's load on the back of a pickup: a striped crate with rockets sticking out of it and a warning diamond.</summary>
        void FireworksBody()
        {
            var b = ModelBounds;
            float back = b.min.z, w = b.size.x, bed = b.max.y * 0.55f;
            _crate = new Vector3(0f, bed + 0.9f, back + 1.3f);
            Prop(PrimitiveType.Cube, new Vector3(0f, bed + 0.45f, back + 1.3f), new Vector3(w * 0.8f, 0.9f, 2f), Palette.Hex("D8322A"));
            foreach (float z in new[] { -0.6f, 0f, 0.6f })
                Prop(PrimitiveType.Cube, new Vector3(0f, bed + 0.45f, back + 1.3f + z), new Vector3(w * 0.82f, 0.92f, 0.22f), Palette.Hex("FFE04A"));
            // Rockets: sticks with coloured heads, leaning every which way.
            var heads = new[] { Palette.Hex("FF4FE0"), Palette.Hex("4AF0FF"), Palette.Hex("6BFF7A"), Palette.Hex("FFE04A"), Palette.Hex("FF6B4A"), Palette.Hex("B58CFF") };
            for (int i = 0; i < 6; i++)
            {
                float x = (i % 3 - 1) * w * 0.24f, z = back + 0.8f + i / 3 * 1f;
                var lean = Quaternion.Euler((i % 2 == 0 ? 10f : -8f), 0f, (i % 3 - 1) * 12f);
                Prop(PrimitiveType.Cube, new Vector3(x, bed + 1.25f, z), new Vector3(0.08f, 0.9f, 0.08f), Palette.Hex("C9B37A"), lean);
                Prop(PrimitiveType.Cylinder, new Vector3(x, bed + 1.85f, z) + lean * Vector3.up * 0.1f, new Vector3(0.26f, 0.3f, 0.26f), heads[i], lean);
            }
            foreach (float x in new[] { -1f, 1f })
                Prop(PrimitiveType.Cube, new Vector3(x * (w * 0.5f + 0.03f), bed * 0.9f, back + 1.3f), new Vector3(0.05f, 0.6f, 0.6f), Palette.Hex("F2A230"), Quaternion.Euler(45f, 0f, 0f));
        }

        /// <summary>The cement mixer (one at a time), or null. One proper knock from the player and its load pours out behind it.</summary>
        public static TrafficCar CementMixer { get; private set; }
        public const float MixerImpact = 5f;
        public bool IsMixer { get; private set; }
        /// <summary>Its load is on the road.</summary>
        public bool MixerSpilled { get; private set; }
        /// <summary>The player has rammed the cement mixer: where its chute is, and the way back along the road from there.</summary>
        public static event System.Action<Vector3, Vector3> CementSpilled;

        /// <summary>The player has knocked it: the drum lets go, the driver pulls up, and the road behind turns grey.</summary>
        void SpillCement()
        {
            if (MixerSpilled)
                return;
            MixerSpilled = true;
            _disabled = true;                            // it rolls to a stop
            if (CementMixer == this)
                CementMixer = null;                      // spent: the next one may come
            Sound.Play(Sfx.ImpactHeavy, transform.position, 0.7f, 0.8f);
            CementSpilled?.Invoke(transform.TransformPoint(new Vector3(0f, 0f, ModelBounds.min.z - 0.4f)), -transform.forward);
        }

        /// <summary>The mixer on the back of a pickup: a fat drum tilted up towards the back, banded orange, on a grey cradle, with a chute behind.</summary>
        void MixerBody()
        {
            var b = ModelBounds;
            float back = b.min.z, w = b.size.x, bed = b.max.y * 0.55f;
            var tilt = Quaternion.Euler(-78f, 0f, 0f);       // (a cylinder stands on end: laid along the lorry, its back end a little higher)
            var c = new Vector3(0f, bed + 1.2f, back + 1.4f);
            Prop(PrimitiveType.Cylinder, c, new Vector3(w * 0.95f, 1.15f, w * 0.95f), Palette.Hex("E8E4DA"), tilt);
            foreach (float s in new[] { -0.6f, 0f, 0.6f })
                Prop(PrimitiveType.Cylinder, c + tilt * Vector3.up * s, new Vector3(w * 0.98f, 0.14f, w * 0.98f), Palette.Hex("F28A1E"), tilt);
            Prop(PrimitiveType.Cube, new Vector3(0f, bed + 0.25f, back + 1.4f), new Vector3(w * 0.7f, 0.5f, 2.3f), Palette.Hex("6E747C"));
            Prop(PrimitiveType.Cube, new Vector3(0f, bed + 0.6f, back - 0.1f), new Vector3(0.5f, 0.12f, 1.2f), Palette.Hex("6E747C"), Quaternion.Euler(-35f, 0f, 0f));
        }

        /// <summary>The wedding car (one at a time), or null. One proper knock from the player and its tin cans are all over the road.</summary>
        public static TrafficCar WeddingCar { get; private set; }
        public const float WeddingImpact = 5f;
        public bool IsWedding { get; private set; }
        /// <summary>The cans are off their strings.</summary>
        public bool CansLoose { get; private set; }
        /// <summary>The player has rammed the wedding car: where its back bumper is, and the way back along the road from there.</summary>
        public static event System.Action<Vector3, Vector3> CansScattered;
        int _trailFrom, _trailTo;

        /// <summary>The player has knocked it: the strings break. (The happy couple drive on.)</summary>
        void ScatterCans()
        {
            if (CansLoose)
                return;
            CansLoose = true;
            for (int i = _trailFrom; i < _trailTo && i < _props.Count; i++)
                if (_props[i] != null)
                    _props[i].enabled = false;           // (the cans it was towing are the ones now in the road)
            if (WeddingCar == this)
                WeddingCar = null;                       // the next one may come
            CansScattered?.Invoke(transform.TransformPoint(new Vector3(0f, 0f, ModelBounds.min.z - 0.6f)), -transform.forward);
        }

        /// <summary>The wedding car: white, pink ribbons in a V down the bonnet, a big bow on the roof, and tin cans on strings behind.</summary>
        void WeddingBody()
        {
            var b = ModelBounds;
            float back = b.min.z, front = b.max.z, top = b.max.y, hood = b.max.y * 0.62f;
            var pink = Palette.Hex("FF8FC0");
            foreach (float s in new[] { -1f, 1f })
            {
                Prop(PrimitiveType.Cube, new Vector3(s * 0.38f, hood + 0.04f, front - 1.05f), new Vector3(0.14f, 0.05f, 1.7f), pink, Quaternion.Euler(0f, s * 24f, 0f));
                Prop(PrimitiveType.Sphere, new Vector3(s * 0.34f, top + 0.22f, 0f), new Vector3(0.6f, 0.42f, 0.36f), pink);
            }
            Prop(PrimitiveType.Sphere, new Vector3(0f, top + 0.2f, 0f), new Vector3(0.26f, 0.26f, 0.26f), Palette.White);
            // The cans it tows: four strings off the back bumper, a can at the end of each.
            _trailFrom = _props.Count;
            for (int i = 0; i < 4; i++)
            {
                float x = (i - 1.5f) * 0.45f, len = 1.5f + i % 2 * 0.5f;
                Prop(PrimitiveType.Cube, new Vector3(x, 0.32f, back - len * 0.5f), new Vector3(0.04f, 0.04f, len), Palette.Hex("3A4252"), Quaternion.Euler(-14f, 0f, 0f));
                Prop(PrimitiveType.Cylinder, new Vector3(x, 0.2f, back - len - 0.15f), new Vector3(0.5f, 0.32f, 0.5f), Palette.Hex("C9CED6"), Quaternion.Euler(90f, i * 30f, 0f));
            }
            _trailTo = _props.Count;
        }

        /// <summary>The ice-cream van doing its rounds (one at a time), or null.</summary>
        public static TrafficCar IceCreamVan { get; private set; }
        float _jingle;

        public void Setup(Vector3 pos, bool gang, bool golden = false, bool iceCream = false, bool tanker = false, bool transporter = false, bool cashVan = false, bool fireworks = false, bool mixer = false, bool wedding = false)
        {
            var kinds = (CurrentWorld != null ? CurrentWorld.DistrictAt(pos) : District.Suburb) switch
            {
                District.Downtown => DowntownKinds,
                District.Desert or District.Farm or District.Industrial => RuralKinds,
                _ => SuburbKinds,
            };
            var kind = kinds[Random.Range(0, kinds.Length)];
            var paint = Palette.Traffic[Random.Range(0, Palette.Traffic.Length)];
            // Now and then an ambulance or a fire engine on a call, sirens going.
            Emergency = !gang && !golden && !iceCream && !tanker && !transporter && !cashVan && !fireworks && !mixer && !wedding && Emergencies.Count < 2 && Random.value < 0.04f;
            Gang = gang;
            if (gang)
            {
                kind = CarKind.Muscle;
                paint = Palette.Hex("6A2FB0");
                GangCount++;
                _gangCounted = true;
            }
            if (Emergency)
            {
                bool fire = Random.value < 0.4f;
                kind = fire ? CarKind.Bus : CarKind.Van;
                paint = fire ? Palette.Hex("D8322A") : Palette.Hex("F4F4F4");
            }
            if (golden)
            {
                kind = CarKind.Sports;
                paint = Palette.Hex("D4A017");    // deeper than taxi yellow
                Golden = true;
                GoldenOne = this;
            }
            if (iceCream)
            {
                kind = CarKind.Van;
                paint = Palette.Hex("F7B8D2");                 // strawberry pink
                IceCreamVan = this;
            }
            if (wedding)
            {
                kind = CarKind.Sedan;
                paint = Palette.Hex("F6F4EE");                 // wedding white
                IsWedding = true;
                WeddingCar = this;
            }
            if (mixer)
            {
                kind = CarKind.Pickup;
                paint = Palette.Hex("E8E4DA");                 // builders' off-white
                IsMixer = true;
                CementMixer = this;
            }
            if (fireworks)
            {
                kind = CarKind.Pickup;
                paint = Palette.Hex("2A2E4A");                 // midnight blue
                IsFireworks = true;
                FireworksTruck = this;
            }
            if (cashVan)
            {
                kind = CarKind.Van;
                paint = Palette.Hex("5A6B5A");                 // armoured grey-green
                IsCashVan = true;
                CashVan = this;
            }
            if (transporter)
            {
                kind = CarKind.Bus;                          // (a bus-length body underneath, like the tanker)
                paint = Palette.Hex("C83A2E");
                Transporter = true;
                TransporterCount++;
                _transporterCounted = true;
            }
            if (tanker)
            {
                kind = CarKind.Bus;                          // the longest body there is: the cab is all that shows
                paint = Palette.Hex("3A5F8A");
                Tanker = true;
                TankerCount++;
                _tankerCounted = true;
            }
            Build(kind, paint, Layers.Traffic, mass: kind == CarKind.Bus ? 2.5f : cashVan ? 2f : 0.9f);
            LeavesMarks = false;
            if (Emergency)
                StartEmergency(kind == CarKind.Bus);
            if (kind == CarKind.Bus && !Emergency)
                maxSpeed = _cruise *= 0.8f;            // buses take it easy
            if (gang)
                maxSpeed = _cruise = 22f;
            if (golden)
                maxSpeed = _cruise *= 1.25f;            // it's in a hurry
            if (tanker)
                TankerBody();
            if (transporter)
                TransporterBody();
            if (cashVan)
                CashVanBody();
            if (fireworks)
                FireworksBody();
            if (mixer)
                MixerBody();
            if (wedding)
                WeddingBody();
            if (iceCream)
            {
                maxSpeed = _cruise *= 0.75f;            // it potters along
                IceCreamCone();
            }
            var t = World.TileOf(pos);
            bool alongX = t.y % World.Block == 0;      // on an east-west road
            int sign = Random.value < 0.5f ? 1 : -1;
            _dir = alongX ? new Vector2Int(sign, 0) : new Vector2Int(0, sign);
            var next = t;
            while (next.x % World.Block != 0 || next.y % World.Block != 0)
                next += _dir;
            _target = next;
            Teleport(World.TileCenter(t) + Right() * _lane,
                Quaternion.LookRotation(new Vector3(_dir.x, 0f, _dir.y)));
        }

        Vector3 Right() => Vector3.Cross(Vector3.up, new Vector3(_dir.x, 0f, _dir.y));
        Vector3 LanePoint(Vector2Int t) => World.TileCenter(t) + Right() * _lane;

        /// <summary>Gang AI: spot a police car close by and floor it straight into its side. True while ramming.</summary>
        bool UpdateGang(float dt)
        {
            _ramCooldown -= dt;
            if (!GangActive)
            {
                if (_ramTimer != 0f)
                    ReRoute();
                _ramTimer = 0f;
                return false;
            }
            if (_ramTimer > 0f && _ramTarget != null && !_ramTarget.IsWrecked)
            {
                _ramTimer -= dt;
                var to = _ramTarget.transform.position - transform.position;
                to.y = 0f;
                var want = to.normalized * 26f;
                Rb.linearVelocity = Vector3.MoveTowards(Rb.linearVelocity, new Vector3(want.x, Rb.linearVelocity.y, want.z), 40f * dt);
                if (to.sqrMagnitude > 1f)
                    Rb.MoveRotation(Quaternion.RotateTowards(Rb.rotation, Quaternion.LookRotation(to), 300f * dt));
                Throttle = 1f;
                SteerInput = 0f;
                return true;
            }
            if (_ramTimer != 0f)
                ReRoute();                             // the ram ended (or its target is gone)
            _ramTimer = 0f;
            if (_ramCooldown > 0f)
                return false;
            foreach (var cop in PoliceCar.All)
                if (!cop.IsWrecked && !cop.Flies && !cop.IsBoat && Vector3.Distance(cop.transform.position, transform.position) < 22f)
                {
                    _ramTarget = cop;
                    _ramTimer = 2.5f;
                    _ramCooldown = 6f;
                    Sound.Play(Sfx.Honk, transform.position, 0.8f, 0.7f);
                    return true;
                }
            return false;
        }

        protected override void UpdateControls(float dt)
        {
            if (_disabled)
            {
                Throttle = 0f;
                SteerInput = 0f;
                HandbrakeOn = true;
                return;
            }
            if (Gang && UpdateGang(dt))
                return;
            // Sirens close by: move over to the outer lane and slow right down.
            bool yielding = !Emergency && !Gang && SirenNearby();      // an ambulance on a call doesn't pull over
            // Roadworks ahead on this side: everyone keeps to the inner lane (and nobody pulls over into the cones).
            bool roadworks = Steamrollers.LaneClosed(transform.position, new Vector3(_dir.x, 0f, _dir.y));
            _lane = Mathf.MoveTowards(_lane, roadworks ? Lanes[0] : yielding ? Lanes[1] + 0.8f : _homeLane, dt * 2f);
            float cruise = (yielding ? _cruise * 0.35f : _cruise) * (1f - Weather.Slow);

            if (Vector3.Distance(transform.position, LanePoint(_target)) < ArriveDistance)
                PickNextDirection();
            // Aim at the lane line a short way ahead (not the far junction), so lane changes
            // and pulling round obstacles actually turn the wheel.
            var aim = LanePoint(_target);
            var roadDir = new Vector3(_dir.x, 0f, _dir.y);
            float toJunction = Vector3.Dot(aim - transform.position, roadDir);
            float lookAhead = _laneChangeTimer > 0f ? 7f : 12f;     // sharper while changing lane
            if (toJunction > lookAhead + 2f)
                aim -= roadDir * (toJunction - lookAhead);
            var toAim = aim - transform.position;
            toAim.y = 0f;
            float angle = Vector3.SignedAngle(transform.forward, toAim, Vector3.up) * Mathf.Deg2Rad;
            SteerInput = Mathf.Clamp(angle * 2f, -1f, 1f);
            Throttle = ForwardSpeed < cruise ? 1f : 0f;
            if (Mathf.Abs(angle) > 0.5f && ForwardSpeed > 7f)
                Throttle = -0.5f;       // slow for the turn
            if (_reverseTimer > 0f)
            {
                // Backing out of a jam: slowly, wheels turned, stopping for anything behind.
                _reverseTimer -= dt;
                SteerInput = _reverseSteer;
                Throttle = ForwardSpeed > -3f ? -0.5f : 0f;
                if (SomethingBehind())
                {
                    _reverseTimer = 0f;
                    Throttle = 0f;
                }
                return;
            }
            _laneCooldown -= dt;
            _laneChangeTimer -= dt;
            if (_laneChangeTimer > 0f && Mathf.Abs(LateralOffset() - _homeLane) < 0.4f)
                _laneChangeTimer = 0f;                   // made it into the new lane
            bool person = PersonInPath(transform.forward, 3f + Mathf.Max(0f, ForwardSpeed) * 0.6f);
            // While pulling into the other lane, look down that lane instead of at what we're passing.
            float probeShift = _laneChangeTimer > 0f ? _homeLane - LateralOffset() : 0f;
            bool carAhead = CarAhead(probeShift, out bool jam);
            bool blocked = carAhead || person;
            // Held up by a wreck, a parked car, the player or the police (not just queueing
            // behind moving traffic or a red light): pull into the other lane if it's clear,
            // and back up to get round it if that doesn't work.
            _blockedTime = jam && !person && ForwardSpeed < 2f ? _blockedTime + dt : 0f;
            if (_blockedTime > 1.2f && _laneCooldown <= 0f && _laneChangeTimer <= 0f)
                TryChangeLane();
            if (_blockedTime > 6f)
            {
                _blockedTime = 0f;
                _reverseTimer = 1.6f;
                _reverseSteer = Random.value < 0.5f ? -0.7f : 0.7f;
            }
            if (blocked || !Emergency && RedLightAhead() || Railway.ShouldStop(transform.position, transform.forward)   // closed level crossing
                || Drawbridge.ShouldStop(transform.position, transform.forward)                           // or the drawbridge going up
                || Parade.ShouldStop(transform.position, transform.forward)                               // or a parade going by
                || CattleCrossing.ShouldStop(transform.position, transform.forward)                       // or cows in the road
                || DynamitePlungers.ShouldStop(transform.position, transform.forward)                     // or a rockslide across it
                || GlassCarriers.ShouldStop(transform.position, transform.forward)                        // or two people with a sheet of glass
                || EarthquakeCracks.ShouldStop(transform.position, transform.forward))                    // or the road split open
                Throttle = ForwardSpeed > 0.5f ? -1f : 0f;
            else if (_laneChangeTimer > 0f && ForwardSpeed < 3f)
                Throttle = 0.6f;                         // creep out into the other lane
            // Stuck behind something that isn't going to move by itself: lean on the horn.
            _stuckTime = (jam || person) && ForwardSpeed < 1f ? _stuckTime + dt : 0f;
            // Pressing on but going nowhere (nose against something): back off and try again.
            _noProgress = Throttle > 0.1f && ForwardSpeed < 0.5f ? _noProgress + dt : 0f;
            if (_noProgress > 1.5f)
            {
                _noProgress = 0f;
                _reverseTimer = 1.2f;
                _reverseSteer = Random.value < 0.5f ? -0.7f : 0.7f;
            }
            _honkCooldown -= dt;
            if ((_stuckTime > 2.5f || person && ForwardSpeed < 3f && Random.value < dt * 0.4f) && _honkCooldown <= 0f)
                Honk();
        }

        static Vector3 _hornAt;
        static float _hornUntil;

        /// <summary>The player leant on the horn at p: cars close by move over for a few seconds.</summary>
        public static void HornAt(Vector3 p)
        {
            _hornAt = p;
            _hornUntil = Time.time + 2.5f;
        }

        /// <summary>An ambulance or fire engine on a call: fast, ignores red lights, and traffic pulls over for it.</summary>
        public bool Emergency { get; private set; }
        public static readonly List<TrafficCar> Emergencies = new();
        Light _beacon;
        AudioSource _emergencySiren;

        void StartEmergency(bool fireEngine)
        {
            Emergencies.Add(this);
            maxSpeed = _cruise = fireEngine ? 18f : 20f;
            _beacon = new GameObject("Beacon").AddComponent<Light>();
            _beacon.transform.SetParent(transform, false);
            _beacon.transform.localPosition = Vector3.up * 2.6f;
            _beacon.type = LightType.Point;
            _beacon.range = 9f;
            _beacon.shadows = LightShadows.None;
            _emergencySiren = Sound.AddLoop(gameObject, Sound.Siren, spatial: true);
            if (_emergencySiren != null)
                _emergencySiren.dopplerLevel = 0.7f;
            if (_emergencySiren != null && _emergencySiren.clip != null)
            {
                _emergencySiren.volume = 0.35f * Sound.Effects;
                _emergencySiren.pitch = fireEngine ? 0.8f : 1.25f;
                _emergencySiren.time = Random.Range(0f, _emergencySiren.clip.length);
                _emergencySiren.Play();
            }
        }

        void LateUpdate()
        {
            if (_beacon == null)
                return;
            bool on = !_disabled && !_burnt;
            _beacon.enabled = on;
            _beacon.color = Time.time % 0.4f < 0.2f ? Palette.SirenRed : Color.white;
            _beacon.intensity = on ? 5f + DayNight.Night * 10f : 0f;
            if (_emergencySiren != null && !on && _emergencySiren.isPlaying)
                _emergencySiren.Stop();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            GangGone();
            if (GoldenOne == this)
                GoldenOne = null;
            if (IceCreamVan == this)
                IceCreamVan = null;
            if (CashVan == this)
                CashVan = null;
            if (FireworksTruck == this)
                FireworksTruck = null;
            if (CementMixer == this)
                CementMixer = null;
            if (WeddingCar == this)
                WeddingCar = null;
            TankerGone();
            TransporterGone();
            Emergencies.Remove(this);
        }

        /// <summary>A giant cone on the roof: wafer cone, three scoops.</summary>
        void IceCreamCone()
        {
            var top = Vector3.up * (ModelBounds.max.y + 0.1f);
            Prop(PrimitiveType.Cylinder, top + Vector3.up * 0.45f, new Vector3(0.5f, 0.45f, 0.5f), Palette.Hex("D9A35B"));
            Prop(PrimitiveType.Sphere, top + Vector3.up * 1.05f, Vector3.one * 0.8f, Palette.Hex("FFF3D6"));
            Prop(PrimitiveType.Sphere, top + new Vector3(0f, 1.6f, 0f), Vector3.one * 0.7f, Palette.Hex("F28AB2"));
            Prop(PrimitiveType.Sphere, top + new Vector3(0f, 2.05f, 0f), Vector3.one * 0.55f, Palette.Hex("7A4A2E"));
        }

        readonly System.Collections.Generic.List<MeshRenderer> _props = new();

        void LoseGold()
        {
            Golden = false;
            if (GoldenOne == this)
                GoldenOne = null;
        }

        void Prop(PrimitiveType type, Vector3 local, Vector3 size, Color c, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(Model, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
            _props.Add(go.GetComponent<MeshRenderer>());
        }

        bool SirenNearby()
        {
            foreach (var e in Emergencies)
                if (e != this && e != null && !e._burnt && !e._disabled && (e.transform.position - transform.position).sqrMagnitude < SirenDistance * SirenDistance * 1.5f)
                    return true;
            // (the clamp ignores a stale honk left over from an earlier play session: statics survive, Time.time restarts)
            if (Time.time < _hornUntil && _hornUntil - Time.time <= 2.5f && (_hornAt - transform.position).sqrMagnitude < 28f * 28f)
                return true;
            foreach (var cop in PoliceCar.All)
                if (cop.HasSirens && !cop.IsWrecked
                    && (cop.transform.position - transform.position).sqrMagnitude < SirenDistance * SirenDistance)
                    return true;
            return false;
        }

        /// <summary>Waiting at the stop line of a junction whose light is red for our direction.</summary>
        bool RedLightAhead()
        {
            if (!StreetProps.HasLights(_target))
                return false;
            var center = World.TileCenter(_target);
            var to = center - transform.position;
            to.y = 0f;
            float ahead = Vector3.Dot(to, new Vector3(_dir.x, 0f, _dir.y));
            return ahead > StopLineDistance - 2f && ahead < StopLineDistance + 3f && !StreetProps.Green(_dir.x != 0);
        }

        void PickNextDirection()
        {
            var options = new System.Collections.Generic.List<Vector2Int>();
            foreach (var d in Directions)
            {
                if (d == -_dir)
                    continue;           // no U-turns
                var next = _target + d * World.Block;
                // Only real roads: never down a stretch that runs into the sea or the river.
                if (next.x >= 0 && next.y >= 0 && next.x < World.MapTiles && next.y < World.MapTiles
                    && (CurrentWorld == null || CurrentWorld.TileAt(_target + d * (World.Block / 2)) == Tile.Road && CurrentWorld.TileAt(next) == Tile.Road))
                    options.Add(d);
            }
            if (options.Count == 0)
                options.Add(-_dir);
            // Half the time keep going straight (if possible), otherwise pick any way.
            if (!(options.Contains(_dir) && Random.value < 0.5f))
                _dir = options[Random.Range(0, options.Count)];
            _target += _dir * World.Block;
        }

        float _stuckTime, _honkCooldown;
        float _blockedTime, _reverseTimer, _reverseSteer, _laneCooldown, _laneChangeTimer, _noProgress;

        /// <summary>How far right of the road's centre line the car really is.</summary>
        float LateralOffset() => Vector3.Dot(transform.position - World.TileCenter(_target), Right());

        /// <summary>Moves over to the other lane if nothing is in it alongside or just ahead.</summary>
        bool TryChangeLane()
        {
            _laneCooldown = 2f;
            float cur = LateralOffset();
            float other = Mathf.Abs(cur - Lanes[0]) < Mathf.Abs(cur - Lanes[1]) ? Lanes[1] : Lanes[0];
            var beside = transform.position + Right() * (other - cur) + Vector3.up * 0.8f;
            if (Physics.CheckSphere(beside, 1.6f, Layers.CarMask, QueryTriggerInteraction.Ignore)
                || Physics.CheckSphere(beside - transform.forward * 4f, 1.6f, Layers.CarMask, QueryTriggerInteraction.Ignore)
                || Physics.Raycast(beside, transform.forward, LookAhead, Layers.CarMask, QueryTriggerInteraction.Ignore))
                return false;
            _lane = cur;                                // steer smoothly from where we really are
            _homeLane = other;
            _laneChangeTimer = 5f;                      // committed until we get there (or give up)
            return true;
        }

        /// <summary>Reversing: a car, wall or person close behind, or the kerb.</summary>
        bool SomethingBehind()
        {
            var back = -transform.forward;
            var rear = transform.position + back * (ModelBounds.extents.z + 0.3f);
            if (Physics.SphereCast(transform.position + Vector3.up * 0.6f, 0.9f, back, out var hit, ModelBounds.extents.z + 4f, Layers.CarMask | Layers.WallMask, QueryTriggerInteraction.Ignore)
                && hit.rigidbody != Body)
                return true;
            if (CurrentWorld != null && CurrentWorld.TileAt(World.TileOf(rear + back * 1.5f)) != Tile.Road)
                return true;
            return PersonInPath(back, 4f);
        }

        void Honk()

        {
            _honkCooldown = Random.Range(4f, 9f);
            _stuckTime = 0f;
            Sound.Play(Sfx.Honk, transform.position, 0.45f, Random.Range(0.8f, 1.15f));
        }

        /// <summary>Someone on the road in front of the car (fwd = forward) or behind it: crossing, fled, or lying there.</summary>
        bool PersonInPath(Vector3 fwd, float range)
        {
            var front = transform.position + fwd * ModelBounds.extents.z;
            foreach (var p in Pedestrian.All)
            {
                if (!p.OnRoad && !p.IsDown)
                    continue;
                var rel = p.transform.position - front;
                rel.y = 0f;
                float ahead = Vector3.Dot(rel, fwd);
                if (ahead > -0.5f && ahead < range && Mathf.Abs(Vector3.Dot(rel, transform.right)) < 2f)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// A car in the way ahead (probe shifted sideways by shift). jam is true when it
        /// won't clear by itself: a wreck, a parked car, the player or the police, rather
        /// than ordinary traffic that moves off when the queue does.
        /// </summary>
        static readonly Collider[] _insideHits = new Collider[8];
        const float TankerImpact = 11f;

        bool CarAhead(float shift, out bool jam)
        {
            jam = false;
            // A sphere swept from the middle of the car: a plain ray from the bumper misses a car
            // we are already touching (casts ignore colliders they start inside, which also skips our own).
            var from = transform.position + Vector3.up * 0.6f + Right() * shift;
            // Already inside another car (it was shoved into us, or we into it)? The sweep below can't see
            // that one, so the car behind would keep pushing and the two stay stuck together. Whoever is
            // behind waits until the one in front has pulled clear.
            int inside = Physics.OverlapSphereNonAlloc(from + transform.forward * (ModelBounds.extents.z * 0.5f), 0.9f, _insideHits, Layers.CarMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < inside; i++)
            {
                var o = _insideHits[i].attachedRigidbody;
                if (o == null || o == Body)
                    continue;
                float ahead = Vector3.Dot(o.position - Body.position, transform.forward);
                // Dead level (spawned in the very same spot): one of the two gives way.
                if (ahead < -0.3f || ahead <= 0.3f && Body.GetHashCode() > o.GetHashCode())
                    continue;
                jam = !o.TryGetComponent<TrafficCar>(out var inner) || inner._disabled;
                return true;
            }
            if (!Physics.SphereCast(from, 0.9f, transform.forward, out var hit, ModelBounds.extents.z + 0.3f + LookAhead, Layers.CarMask, QueryTriggerInteraction.Ignore)
                || hit.rigidbody == Body)
                return false;
            var rb = hit.rigidbody;
            jam = rb == null || !rb.TryGetComponent<TrafficCar>(out var other) || other._disabled;
            return true;
        }

        /// <summary>Burned out: a blackened wreck that stays put, smoking.</summary>
        public void BurnOut()
        {
            Blow();                                      // a burning tanker goes up too (and sets off the next one)
            _disabled = _burnt = true;
            _ramTimer = 0f;
            GangGone();
            LoseGold();                                  // a burnt-out shell isn't gold any more
            Destroy(gameObject, 15f);                    // the burnt shell clears away after a while
            MapBodyMaterials(_ => Materials.For(Palette.Burnt));
            var burnt = Materials.For(Palette.Burnt);
            foreach (var r in _props)
                if (r != null)
                    r.sharedMaterial = burnt;            // the ice-cream cone chars too
        }

        protected override void OnImpact(Collision collision, float impact)
        {
            // A fuel tanker takes one good knock - from you, the police, anybody.
            if (Tanker && impact > TankerImpact && collision.rigidbody != null)
                Blow();
            // A gang ram lands hard on a police car.
            if (Gang && !_disabled && _ramTimer > 0f && impact > 6f && collision.rigidbody != null && collision.rigidbody.TryGetComponent(out PoliceCar rammed))
            {
                rammed.Knock((rammed.transform.position - transform.position).normalized * 10f, 2.5f);
                _ramTimer = 0f;
                ReRoute();
            }
            // The fireworks truck: one proper knock from the player and up it goes.
            if (IsFireworks && !_burnt && impact > FireworksImpact && collision.rigidbody != null && collision.rigidbody.GetComponent<PlayerCar>() != null)
                LightFireworks();
            // The cement mixer: the same, and its load is on the road.
            if (IsMixer && !_burnt && impact > MixerImpact && collision.rigidbody != null && collision.rigidbody.GetComponent<PlayerCar>() != null)
                SpillCement();
            // The wedding car: the same, and its cans are loose.
            if (IsWedding && !_burnt && impact > WeddingImpact && collision.rigidbody != null && collision.rigidbody.GetComponent<PlayerCar>() != null)
                ScatterCans();
            // The cash van: three proper knocks from the player.
            if (IsCashVan && !_burnt && impact > CashVanImpact && collision.rigidbody != null && collision.rigidbody.GetComponent<PlayerCar>() != null)
                KnockCashVan();
            // The gold car: any proper knock from the player and it's yours.
            if (Golden && !_burnt && impact > 3f && collision.rigidbody != null && collision.rigidbody.GetComponent<PlayerCar>() != null)
            {
                LoseGold();
                Effects.Sparkle(transform.position + Vector3.up, Palette.Accent, 60, 3f, Vector3.up * 5f);
                Effects.Debris(transform.position + Vector3.up, Palette.Hex("F2C230"), 20, Vector3.up * 6f);
                GoldenRammed?.Invoke(this);
            }
            // Bumped by the player: an angry honk (unless it was a wreck-level crash).
            if (!_disabled && impact < DisableImpact && collision.rigidbody != null && collision.rigidbody.GetComponent<PlayerCar>() != null && _honkCooldown <= 0f)
                Honk();
            if (impact > DisableImpact)
            {
                _disabled = true;       // wrecked: it stays where it stopped, smoking
                _ramTimer = 0f;
                GangGone();
            }
        }

        protected override void Update()
        {
            base.Update();
            if (IsCashVan)
                UpdateCashVan(Time.deltaTime);
            if (WeddingCar == this && Wrecked)
                WeddingCar = null;                       // wrecked before it was rammed: the next one may come
            if (CementMixer == this && Wrecked)
                CementMixer = null;                      // wrecked before it was rammed: the next one may come
            if (FireworksTruck == this && Wrecked)
                FireworksTruck = null;                   // wrecked by someone else before it went up: the next one may come
            if (CashVan == this && (Wrecked && !VanOpen || VanOpen && _stacksLeft <= 0))
                CashVan = null;                          // emptied, or wrecked before anyone got it open: the next one may come
            if (IceCreamVan == this && Wrecked)
                IceCreamVan = null;                      // a dead van isn't doing its rounds: free the slot (and its map icon)
            if (IceCreamVan == this && !_disabled && (_jingle -= Time.deltaTime) <= 0f)
            {
                _jingle = 3.5f;
                Sound.Play(Sfx.Jingle, transform.position, 0.45f, 1.5f);   // the chimes
            }
            if (Golden && Random.value < Time.deltaTime * 8f)
                Effects.Sparkle(transform.position + Vector3.up * 1.2f + Random.insideUnitSphere * 1.2f, Palette.Accent, 1, 0.4f);
            if (_disabled && (_smokeTimer -= Time.deltaTime) <= 0f)
            {
                _smokeTimer = 0.12f;
                Effects.DamageSmoke(transform.position + transform.forward * ModelBounds.extents.z * 0.6f + Vector3.up * ModelBounds.max.y);
            }
        }
    }
}
