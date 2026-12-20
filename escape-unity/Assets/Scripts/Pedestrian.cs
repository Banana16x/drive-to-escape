using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A townsperson. Walks the sidewalk loop around a town block, sometimes crosses
    /// at a corner's crosswalk (waits for a gap in traffic, and for the red light
    /// downtown), and stops to chat with people they meet. Dives out of the way of a
    /// car heading straight at them, runs away screaming from speeding cars, gunfire
    /// and explosions, and gets knocked flat (then gets up and runs) if hit.
    /// GameManager spawns them around the player and removes them when far away.
    /// </summary>
    public class Pedestrian : MonoBehaviour
    {
        public static readonly List<Pedestrian> All = new();

        /// <summary>Walk this far in from the lot edge: the inner half of the sidewalk, clear of the hydrants and bins on the kerb side.</summary>
        public const float PathInset = 1.5f;
        static float Ring => World.Lot / 2f - PathInset;   // half-size of the square sidewalk loop
        const float RunSpeed = 7.5f;
        const float DangerCheckInterval = 0.15f;
        const float MaxCrossWait = 12f;
        static readonly Vector2[] Corners = { new(-1, -1), new(1, -1), new(1, 1), new(-1, 1) };

        static readonly Color[] Shirts =
        {
            Palette.Hex("E0503C"), Palette.Hex("3C7FE0"), Palette.Hex("F2C230"), Palette.Hex("4FB35A"),
            Palette.Hex("F2F2F2"), Palette.Hex("9A5BD1"), Palette.Hex("F08A3C"), Palette.Hex("2FB8B0"),
            Palette.Hex("E86BA8"), Palette.Hex("5A5A66"),
        };
        static readonly Color[] Trousers =
        {
            Palette.Hex("2E3A5C"), Palette.Hex("3B3B3B"), Palette.Hex("8C6A44"), Palette.Hex("4A5E7A"), Palette.Hex("D9CFB8"),
        };
        static readonly Color[] Skins =
        {
            Palette.Hex("F1C9A5"), Palette.Hex("E8B48A"), Palette.Hex("C68B5E"), Palette.Hex("8D5A3B"), Palette.Hex("5E3A26"),
        };
        static readonly Color[] Hairs =
        {
            Palette.Hex("1E1712"), Palette.Hex("3A2A1F"), Palette.Hex("7A4A26"), Palette.Hex("D9B35E"), Palette.Hex("A8A8A8"),
            Palette.Hex("A8452A"),
        };

        enum State { Walk, WaitToCross, Cross, Chat, Dive, Down, Flee, Return }

        public bool IsDown => _state == State.Down;
        /// <summary>On the road (crossing, or fled into it): traffic stops for them.</summary>
        public bool OnRoad { get; private set; }

        VoxelPerson _person;
        World _world;
        State _state;
        Vector2Int _block;
        int _corner, _turn;
        Vector3 _goal;
        Vector2Int _crossBlock;
        int _crossCorner;
        bool _crossAlongX;            // crossing in the X direction (over a north-south road)
        Vector2Int _junction;
        float _walkSpeed, _timer, _speed, _dangerTimer, _chatCooldown, _diveCooldown;
        Vector3 _fleeFrom, _diveFrom, _diveTo, _flyVelocity;
        float _height;                // above the ground while flying through the air
        Pedestrian _chatPartner;

        /// <summary>
        /// A fixed wardrobe of outfits (clothes, skin, hair, hats, glasses, backpacks), so the
        /// meshes built for townspeople stay a bounded set however long the game runs.
        /// </summary>
        static readonly (Color shirt, Color trousers, Color skin, Color hair, CharacterLook look)[] Outfits = MakeOutfits(48);

        /// <summary>A random townsperson's outfit (taxi fares use these).</summary>
        public static (Color shirt, Color trousers, Color skin, Color hair, CharacterLook look) RandomOutfit() => Outfits[Random.Range(0, Outfits.Length)];

        static (Color, Color, Color, Color, CharacterLook)[] MakeOutfits(int count)
        {
            var rng = new System.Random(20261203);
            T Pick<T>(T[] list) => list[rng.Next(list.Length)];
            var result = new (Color, Color, Color, Color, CharacterLook)[count];
            for (int i = 0; i < count; i++)
            {
                double h = rng.NextDouble(), s = rng.NextDouble();
                var look = new CharacterLook
                {
                    Hat = h < 0.18 ? HatKind.Cap : h < 0.27 ? HatKind.Beanie : h < 0.30 ? HatKind.Cowboy : HatKind.None,
                    HatColor = Pick(Shirts),
                    Hair = s < 0.5 ? HairStyle.Short : s < 0.7 ? HairStyle.Long : s < 0.82 ? HairStyle.Spiky : s < 0.95 ? HairStyle.Bald : HairStyle.Mohawk,
                    Glasses = rng.NextDouble() < 0.15,
                    Backpack = rng.NextDouble() < 0.18,
                    BackpackColor = Pick(Shirts),
                };
                result[i] = (Pick(Shirts), Pick(Trousers), Pick(Skins), Pick(Hairs), look);
            }
            return result;
        }

        // --- Spawning ---

        static bool IsTownBlock(World world, int bx, int by)
        {
            if (bx < 0 || by < 0 || bx >= World.BlocksPerSide || by >= World.BlocksPerSide)
                return false;
            var d = world.DistrictAt(World.BlockCenter(bx, by));
            return d is District.Downtown or District.Suburb or District.Park;
        }

        static Vector3 CornerPoint(Vector2Int block, int corner)
        {
            var c = World.BlockCenter(block.x, block.y);
            return c + new Vector3(Corners[corner].x, 0f, Corners[corner].y) * Ring + Vector3.up * 0.05f;
        }

        /// <summary>
        /// A random point on a town block's sidewalk between minDist and maxDist from
        /// center, or null if there's no town around.
        /// </summary>
        public static (Vector2Int block, Vector3 pos, int nextCorner)? RandomSidewalkSpot(World world, Vector3 center, float minDist, float maxDist)
        {
            float blockSize = World.Block * World.TileSize;
            int range = Mathf.CeilToInt(maxDist / blockSize) + 1;
            int cbx = Mathf.FloorToInt(center.x / blockSize), cby = Mathf.FloorToInt(center.z / blockSize);
            for (int attempt = 0; attempt < 12; attempt++)
            {
                var b = new Vector2Int(cbx + Random.Range(-range, range + 1), cby + Random.Range(-range, range + 1));
                if (!IsTownBlock(world, b.x, b.y))
                    continue;
                int side = Random.Range(0, 4);
                var a = CornerPoint(b, side);
                var z = CornerPoint(b, (side + 1) % 4);
                var p = Vector3.Lerp(a, z, Random.value);
                float d = Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(center.x, 0f, center.z));
                if (d < minDist || d > maxDist || World.IsBlocked(p, 0.3f))
                    continue;
                return (b, p, (side + 1) % 4);
            }
            return null;
        }

        public static Pedestrian Spawn(World world, Vector2Int block, Vector3 pos, int nextCorner, Transform parent)
        {
            var go = new GameObject("Pedestrian");
            go.transform.SetParent(parent, false);
            var ped = go.AddComponent<Pedestrian>();
            ped._world = world;
            ped._block = block;
            ped._turn = Random.value < 0.5f ? 1 : -1;
            // Walking clockwise, the corner ahead is the other end of the side we're on.
            ped._corner = ped._turn > 0 ? nextCorner : (nextCorner + 3) % 4;
            ped._walkSpeed = Random.Range(1.9f, 2.9f);
            ped._dangerTimer = Random.value * DangerCheckInterval;
            ped._chatCooldown = Random.Range(3f, 15f);
            go.transform.position = pos;
            ped._person = go.AddComponent<VoxelPerson>();
            var o = Outfits[Random.Range(0, Outfits.Length)];
            ped._person.Build(o.shirt, null, o.trousers, skin: o.skin, hair: o.hair, look: o.look);
            if (Random.value < 0.12f)
                go.transform.localScale = Vector3.one * 0.78f;     // a kid
            var trigger = go.AddComponent<CapsuleCollider>();
            trigger.isTrigger = true;
            trigger.radius = 0.45f;
            trigger.height = 1.8f;
            trigger.center = Vector3.up * 0.9f;
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            ped.Walk();
            go.transform.rotation = Quaternion.LookRotation(Flat(ped._goal - pos).normalized + Vector3.forward * 0.0001f);
            return ped;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>Everyone within radius of a gunshot or explosion runs away from it.</summary>
        public static void Scare(Vector3 at, float radius)
        {
            foreach (var p in All)
                if (p._state != State.Down && p._state != State.Dive && Flat(p.transform.position - at).sqrMagnitude < radius * radius)
                    p.StartFlee(at, Random.Range(3.5f, 6f));
        }

        // --- Behaviour ---

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;
            _chatCooldown -= dt;
            _diveCooldown -= dt;
            if (_state is not (State.Down or State.Dive) && (_dangerTimer -= dt) <= 0f)
            {
                _dangerTimer = DangerCheckInterval;
                CheckDanger();
            }
            var before = transform.position;
            switch (_state)
            {
                case State.Walk: TickWalk(dt); break;
                case State.WaitToCross: TickWaitToCross(dt); break;
                case State.Cross:
                    if (MoveTo(_goal, _walkSpeed * 1.35f, dt))
                    {
                        _block = _crossBlock;
                        _corner = _crossCorner;
                        NextCorner();
                    }
                    break;
                case State.Chat: TickChat(dt); break;
                case State.Dive: TickDive(dt); break;
                case State.Down: TickDown(dt); break;
                case State.Flee: TickFlee(dt); break;
                case State.Return:
                    if (MoveTo(_goal, _walkSpeed * 1.4f, dt))
                        Walk();
                    break;
            }
            if (_state is State.Walk or State.Cross or State.Return or State.Flee)
                Separate(dt);
            _speed = Flat(transform.position - before).magnitude / dt;
            OnRoad = _world != null && _world.TileAt(World.TileOf(transform.position)) == Tile.Road;
            _person.Panicking = _state == State.Flee;
            _person.Talking = _state == State.Chat;
            _person.Animate(_state == State.Down ? 0f : _speed, dt);
        }

        void Walk()
        {
            _state = State.Walk;
            _goal = CornerPoint(_block, _corner);
        }

        void NextCorner()
        {
            if (Random.value < 0.08f)
                _turn = -_turn;                                // changed their mind
            _corner = (_corner + _turn + 4) % 4;
            Walk();
        }

        void TickWalk(float dt)
        {
            if (MoveTo(_goal, _walkSpeed, dt))
            {
                if (Random.value < 0.35f && TryStartCrossing())
                    return;
                NextCorner();
                return;
            }
            if (_chatCooldown <= 0f)
            {
                _chatCooldown = Random.Range(4f, 8f);
                TryStartChat();
            }
        }

        /// <summary>At a corner: cross to the next block if there's town (and a plain road) over there.</summary>
        bool TryStartCrossing()
        {
            var off = Corners[_corner];
            int sx = (int)off.x, sz = (int)off.y;
            bool alongX = Random.value < 0.5f;
            for (int i = 0; i < 2; i++, alongX = !alongX)
            {
                var nb = alongX ? _block + new Vector2Int(sx, 0) : _block + new Vector2Int(0, sz);
                if (!IsTownBlock(_world, nb.x, nb.y))
                    continue;
                int targetCorner = System.Array.IndexOf(Corners, alongX ? new Vector2(-sx, sz) : new Vector2(sx, -sz));
                var to = CornerPoint(nb, targetCorner);
                var mid = (transform.position + to) * 0.5f;
                var midTile = World.TileOf(mid);
                if (_world.TileAt(midTile) != Tile.Road || _world.IsBridge(midTile))
                    continue;
                _crossAlongX = alongX;
                _crossBlock = nb;
                _crossCorner = targetCorner;
                _goal = to;
                // The junction whose lights govern this crosswalk.
                _junction = alongX
                    ? new Vector2Int(midTile.x, (_block.y + (sz > 0 ? 1 : 0)) * World.Block)
                    : new Vector2Int((_block.x + (sx > 0 ? 1 : 0)) * World.Block, midTile.y);
                _state = State.WaitToCross;
                _timer = 0f;
                return true;
            }
            return false;
        }

        void TickWaitToCross(float dt)
        {
            _timer += dt;
            Face(_goal - transform.position, dt);
            if (_timer > MaxCrossWait)
            {
                NextCorner();                                  // gave up, walk on instead
                return;
            }
            if (_timer < 0.6f)
                return;                                        // look both ways first
            // Downtown: wait for the cars crossing our path to have a red light.
            // Crossing in X means stepping over a road whose cars drive along Z.
            if (StreetProps.HasLights(_junction) && StreetProps.Green(!_crossAlongX))
                return;
            if (CarsNear((transform.position + _goal) * 0.5f, 13f, 2f))
                return;
            _state = State.Cross;
        }

        static readonly Collider[] Hits = new Collider[24];

        /// <summary>Any car moving faster than minSpeed within radius of p?</summary>
        static bool CarsNear(Vector3 p, float radius, float minSpeed)
        {
            int n = Physics.OverlapSphereNonAlloc(p + Vector3.up, radius, Hits, Layers.CarMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var rb = Hits[i].attachedRigidbody;
                if (rb != null && !rb.isKinematic && rb.linearVelocity.sqrMagnitude > minSpeed * minSpeed && rb.TryGetComponent<Car>(out _))
                    return true;
            }
            return false;
        }

        void TryStartChat()
        {
            if (Random.value > 0.3f)
                return;
            foreach (var other in All)
            {
                if (other == this || other._state != State.Walk)
                    continue;
                if (Flat(other.transform.position - transform.position).sqrMagnitude > 3f * 3f)
                    continue;
                float time = Random.Range(3f, 7f);
                StartChat(other, time);
                other.StartChat(this, time);
                return;
            }
        }

        void StartChat(Pedestrian partner, float time)
        {
            _state = State.Chat;
            _chatPartner = partner;
            _timer = time;
            _chatCooldown = Random.Range(15f, 30f);
        }

        void TickChat(float dt)
        {
            if (_chatPartner != null)
                Face(_chatPartner.transform.position - transform.position, dt);
            if ((_timer -= dt) <= 0f || _chatPartner == null || _chatPartner._state != State.Chat)
            {
                LeaveChat();
                Walk();
            }
        }

        /// <summary>
        /// Looks at nearby cars: one coming straight at us fast gets a dive out of the
        /// way (usually); one speeding past close by sends us running.
        /// </summary>
        void CheckDanger()
        {
            var pos = transform.position;
            int n = Physics.OverlapSphereNonAlloc(pos + Vector3.up, 18f, Hits, Layers.CarMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var rb = Hits[i].attachedRigidbody;
                if (rb == null || rb.isKinematic)
                    continue;
                var v = Flat(rb.linearVelocity);
                if (v.sqrMagnitude < 7f * 7f || !rb.TryGetComponent<Car>(out _))
                    continue;                                     // only vehicles (not the player running past)
                float speed = v.magnitude;
                if (speed < 7f)
                    continue;
                var rel = Flat(pos - rb.position);
                var dir = v / speed;
                float ahead = Vector3.Dot(rel, dir);
                float side = Vector3.Cross(dir, rel).y;              // + = to the car's right
                if (ahead > 0f && ahead < speed * 0.75f + 3f && Mathf.Abs(side) < 2.6f && _diveCooldown <= 0f)
                {
                    _diveCooldown = 2f;
                    if (Random.value < 0.8f)                          // most people make it
                    {
                        StartDive(dir, side);
                        return;
                    }
                }
                // Ordinary traffic going by is normal; the player, a cop with sirens or anything really fast is scary.
                bool scary = speed > 19f || rb.TryGetComponent<PlayerCar>(out _) || rb.TryGetComponent<PoliceCar>(out var cop) && cop.HasSirens;
                if (_state != State.Flee && scary && rel.magnitude < 10f && speed > 11f)
                {
                    StartFlee(rb.position, Random.Range(2.5f, 4.5f));
                    return;
                }
            }
        }

        void StartDive(Vector3 carDir, float side)
        {
            var away = Vector3.Cross(Vector3.up, carDir) * (side >= 0f ? 1f : -1f);   // to whichever side we're already on
            LeaveChat();
            _state = State.Dive;
            _timer = 0f;
            _diveFrom = transform.position;
            _diveTo = transform.position + away * 3.2f;
            if (World.IsBlocked(_diveTo, 0.3f) || _world != null && _world.IsWater(_diveTo))
                _diveTo = transform.position + away * 1.2f;
            transform.rotation = Quaternion.LookRotation(away);
            _person.KnockDown();                                     // flops flat, then gets up
            Sound.Play(Sfx.Whoosh, transform.position, 0.35f, Random.Range(1.2f, 1.5f));
        }

        void TickDive(float dt)
        {
            _timer += dt;
            float t = Mathf.Clamp01(_timer / 0.35f);
            var p = Vector3.Lerp(_diveFrom, _diveTo, 1f - (1f - t) * (1f - t));
            p.y = _diveFrom.y + Mathf.Sin(t * Mathf.PI) * 0.5f;
            transform.position = p;
            if (_timer > 1.1f)
                StartFlee(_diveFrom - (_diveTo - _diveFrom), Random.Range(2f, 3.5f));
        }

        /// <summary>Ends a chat for both people (only if the partner is still talking to us).</summary>
        void LeaveChat()
        {
            if (_chatPartner == null)
                return;
            if (_chatPartner._chatPartner == this)
                _chatPartner._chatPartner = null;
            _chatPartner = null;
        }

        void StartFlee(Vector3 from, float time)
        {
            LeaveChat();
            bool wasCalm = _state != State.Flee;
            _fleeProbe = 0f;
            _state = State.Flee;
            _fleeFrom = from;
            _timer = wasCalm ? time : Mathf.Max(_timer, time);
            if (wasCalm && Random.value < 0.3f)
                Sound.Play(Sfx.Hurt, transform.position, 0.25f, Random.Range(1.6f, 2.1f));   // a yelp
        }

        void TickFlee(float dt)
        {
            if ((_timer -= dt) <= 0f)
            {
                ReturnToSidewalk();
                return;
            }
            var away = Flat(transform.position - _fleeFrom);
            if (away.sqrMagnitude < 0.01f)
                away = transform.forward;
            away.Normalize();
            // Steer round walls and water: try straight away, then angled off either side.
            // Re-checked a few times a second, not every frame.
            if ((_fleeProbe -= dt) <= 0f)
            {
                _fleeProbe = 0.2f;
                _fleeDir = Vector3.zero;
                bool inWater = _world != null && _world.IsWater(transform.position);
                for (int i = 0; i < FleeAngles.Length; i++)
                {
                    var dir = Quaternion.Euler(0f, FleeAngles[i], 0f) * away;
                    var next = transform.position + dir * 1.2f;
                    // Already in the water (thrown there): any way out is fine.
                    if (!World.IsBlocked(next, 0.3f) && (_world == null || inWater || !_world.IsWater(next)))
                    {
                        _fleeDir = dir;
                        break;
                    }
                }
            }
            if (_fleeDir != Vector3.zero)
                MoveTo(transform.position + _fleeDir * 5f, RunSpeed, dt);
        }

        static readonly float[] FleeAngles = { 0f, 50f, -50f, 100f, -100f, 150f, -150f };
        Vector3 _fleeDir;
        float _fleeProbe;

        /// <summary>Back to the nearest town sidewalk loop, then walking again.</summary>
        void ReturnToSidewalk()
        {
            float blockSize = World.Block * World.TileSize;
            var pos = transform.position;
            int bx = Mathf.FloorToInt(pos.x / blockSize), by = Mathf.FloorToInt(pos.z / blockSize);
            float best = float.MaxValue;
            Vector3 bestPoint = default;
            Vector2Int bestBlock = default;
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (!IsTownBlock(_world, bx + dx, by + dy))
                    continue;
                var c = World.BlockCenter(bx + dx, by + dy);
                var local = Flat(pos - c);
                float r = Ring;
                local.x = Mathf.Clamp(local.x, -r, r);
                local.z = Mathf.Clamp(local.z, -r, r);
                // Push the point out to the loop itself (it may be inside the block).
                if (Mathf.Abs(local.x) < r && Mathf.Abs(local.z) < r)
                {
                    if (r - Mathf.Abs(local.x) < r - Mathf.Abs(local.z)) local.x = Mathf.Sign(local.x) * r;
                    else local.z = Mathf.Sign(local.z) * r;
                }
                var p = c + local + Vector3.up * 0.05f;
                float d = Flat(p - pos).sqrMagnitude;
                if (d < best && (_world == null || !_world.SegmentCrossesWater(pos, p)))
                {
                    best = d;
                    bestPoint = p;
                    bestBlock = new Vector2Int(bx + dx, by + dy);
                }
            }
            if (best == float.MaxValue)
            {
                Destroy(gameObject);                           // ran off out of town: gone
                return;
            }
            _block = bestBlock;
            // Head for the nearest corner afterwards.
            var cc = World.BlockCenter(bestBlock.x, bestBlock.y);
            var lp = bestPoint - cc;
            _corner = System.Array.IndexOf(Corners, new Vector2(lp.x >= 0f ? 1 : -1, lp.z >= 0f ? 1 : -1));
            _state = State.Return;
            _goal = bestPoint;
        }

        // --- Getting hit ---

        void OnTriggerEnter(Collider other)
        {
            var rb = other.attachedRigidbody;
            if (_state == State.Down || rb == null || rb.isKinematic || !rb.TryGetComponent<Car>(out _)
                || rb.gameObject.layer == Layers.Ghost || rb.gameObject.layer == Layers.Flying)
                return;
            var v = Flat(rb.linearVelocity);
            if (v.magnitude < 5f)
            {
                // A gentle nudge from a slow car: just step aside.
                transform.position += Flat(transform.position - rb.position).normalized * 0.6f;
                return;
            }
            _state = State.Down;
            _timer = 2.6f;
            LeaveChat();
            var away = Flat(transform.position - rb.position).normalized;
            _flyVelocity = v * 0.45f + away * 3f;
            _flyVelocity.y = Mathf.Min(9f, 3f + v.magnitude * 0.25f);
            _height = 0f;
            transform.rotation = Quaternion.LookRotation(away.sqrMagnitude > 0.01f ? -away : -transform.forward);
            _person.Panicking = false;
            _person.KnockDown(stayDown: true);
            Sound.Play(Sfx.Thud, transform.position, 0.8f);
            Effects.Impact(transform.position + Vector3.up, away, 6f, false);
        }

        void TickDown(float dt)
        {
            // Thrown through the air, then lying flat for a moment.
            if (_flyVelocity.y > -50f && (_height > 0f || _flyVelocity.y > 0f))
            {
                _flyVelocity.y -= 30f * dt;
                var step = Flat(_flyVelocity) * dt;
                if (World.IsBlocked(transform.position + step, 0.3f) || _world != null && _world.IsWater(transform.position + step))
                    _flyVelocity.x = _flyVelocity.z = step.x = step.z = 0f;   // stopped by a wall
                transform.position += step;
                _height = Mathf.Max(0f, _height + _flyVelocity.y * dt);
                if (_height <= 0f)
                    _flyVelocity = Vector3.zero;
                var p = transform.position;
                p.y = 0.05f + _height;
                transform.position = p;
            }
            if ((_timer -= dt) <= 0f)
            {
                _person.GetUp();
                StartFlee(transform.position - transform.forward, Random.Range(3f, 5f));
            }
        }

        // --- Moving ---

        /// <summary>Walks toward goal; true once there.</summary>
        bool MoveTo(Vector3 goal, float speed, float dt)
        {
            var to = Flat(goal - transform.position);
            float dist = to.magnitude;
            if (dist < 0.15f)
                return true;
            var p = transform.position + to / dist * Mathf.Min(speed * dt, dist);
            p.y = 0.05f;
            transform.position = p;
            Face(to, dt);
            return false;
        }

        void Face(Vector3 dir, float dt)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 540f * dt);
        }

        /// <summary>Gently steps around other people instead of walking through them.</summary>
        void Separate(float dt)
        {
            var pos = transform.position;
            var push = Vector3.zero;
            foreach (var o in All)
            {
                if (o == this)
                    continue;
                var d = Flat(pos - o.transform.position);
                float sq = d.sqrMagnitude;
                if (sq < 0.8f * 0.8f && sq > 0.0001f)
                    push += d / Mathf.Sqrt(sq) * (0.8f - Mathf.Sqrt(sq));
            }
            if (push != Vector3.zero)
                transform.position += Vector3.ClampMagnitude(push, 1f) * dt * 3f;
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
