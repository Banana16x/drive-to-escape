using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Every few minutes a street parade - colourful floats with drummers riding on top and
    /// confetti flying - marches slowly along a street near you for about a minute. The floats
    /// are solid: traffic waits for it, and police who try to chase you through it get stuck.
    /// </summary>
    public class Parade : MonoBehaviour
    {
        const int Floats = 4;
        const float Speed = 1.3f, Spacing = 11f, Length = 6f, Width = 11f;

        static Parade _instance;
        World _world;
        float _timer;
        readonly List<(Rigidbody body, VoxelPerson[] riders)> _floats = new();
        Vector3 _start, _dir;
        float _travel, _run;

        public bool Active => _floats.Count > 0;
        /// <summary>The middle of the parade (for the map), while it's on.</summary>
        public Vector3? MapPos => Active && _floats[0].body != null ? _floats[_floats.Count / 2].body.position : null;
        public event System.Action<Vector3> Started;

        static readonly Color[] FloatColours =
        {
            Palette.Hex("E2483C"), Palette.Hex("F2A230"), Palette.Hex("3C9CE2"), Palette.Hex("9B4FD8"), Palette.Hex("2FBF71"), Palette.Hex("F25AA8"),
        };

        public void Init(World world)
        {
            _instance = this;
            _world = world;
            _timer = Random.Range(60f, 100f);
        }

        void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        /// <summary>For tests: start one near p now.</summary>
        public bool DebugStart(Vector3 p) => Begin(p);

        public void Tick(float dt, Vector3 player)
        {
            if (!Active)
            {
                if ((_timer -= dt) <= 0f)
                    _timer = Begin(player) ? Random.Range(150f, 220f) : 10f;
                return;
            }
            // It only moves on while the way ahead (and the spot the next float rolls in at) is clear.
            if (!WayBlocked())
                _travel += Speed * dt;
            _run -= dt;
            for (int i = 0; i < _floats.Count; i++)
            {
                var (body, riders) = _floats[i];
                if (body == null || !body.gameObject.activeSelf)
                    continue;
                foreach (var r in riders)
                {
                    r.Animate(2.5f, dt);                        // drumming / dancing on the spot
                    r.transform.localRotation = Quaternion.Euler(0f, Mathf.Sin(Time.time * 3f + i) * 25f, 0f);
                }
                if (Random.value < dt * 6f)
                    Effects.Sparkle(body.position + Vector3.up * 4f + Random.insideUnitSphere * 2f,
                        FloatColours[Random.Range(0, FloatColours.Length)], 2, 2f, Vector3.up * 2f);
            }
            // Done once the last float has left the street (or after a hard limit if it got stuck).
            if (_travel - (Floats - 1) * Spacing > StreetLength - Length / 2f || _run <= 0f)
                End();
        }

        static float StreetLength => (World.Block - 1) * World.TileSize;

        float Along(int i) => _travel - i * Spacing;

        /// <summary>Floats are only out in the street between its two ends: they roll in at one and leave at the other.</summary>
        bool InStreet(float along) => along >= Length / 2f - 0.01f && along <= StreetLength - Length / 2f;

        bool WayBlocked()
        {
            var rot = Quaternion.LookRotation(_dir);
            for (int i = 0; i < _floats.Count; i++)
            {
                float a = Along(i);
                // The leading float in the street: is anything right in front of it?
                if (InStreet(a) && (i == 0 || !InStreet(Along(i - 1)))
                    && Physics.CheckBox(_start + _dir * (a + Length / 2f + 2f) + Vector3.up, new Vector3(Width / 2f - 0.3f, 0.8f, 1.5f), rot, Layers.CarMask, QueryTriggerInteraction.Ignore))
                    return true;
                // About to roll in: is its spot clear?
                if (!InStreet(a) && a < Length / 2f && a + 0.5f >= Length / 2f
                    && Physics.CheckBox(_start + _dir * (Length / 2f) + Vector3.up, new Vector3(Width / 2f, 0.8f, Length / 2f + 0.3f), rot, Layers.CarMask, QueryTriggerInteraction.Ignore))
                    return true;
            }
            return false;
        }

        void FixedUpdate()
        {
            for (int i = 0; i < _floats.Count; i++)
            {
                var body = _floats[i].body;
                if (body == null)
                    continue;
                bool show = InStreet(Along(i));
                if (show != body.gameObject.activeSelf)
                {
                    var at = _start + _dir * Mathf.Clamp(Along(i), Length / 2f, StreetLength - Length / 2f) + Vector3.up * 1.3f;
                    body.position = at;
                    body.transform.position = at;
                    body.gameObject.SetActive(show);
                    Effects.Sparkle(at + Vector3.up * 2f, Palette.Accent, 14, 3f, Vector3.up * 2f);   // confetti as it rolls in / out
                }
                if (show)
                    body.MovePosition(_start + _dir * Along(i) + Vector3.up * 1.3f);
            }
        }

        bool Begin(Vector3 player)
        {
            for (int tries = 0; tries < 20; tries++)
            {
                var spot = _world.RandomRoadPositionNear(player, 60f, 120f);
                if (spot == null)
                    continue;
                var t = World.TileOf(spot.Value);
                bool alongX = t.y % World.Block == 0, alongZ = t.x % World.Block == 0;
                if (alongX == alongZ)
                    continue;
                // The start of this block's straight stretch, marching towards the other end.
                var step = alongX ? Vector2Int.right : Vector2Int.up;
                var first = alongX ? new Vector2Int(t.x - t.x % World.Block + 1, t.y) : new Vector2Int(t.x, t.y - t.y % World.Block + 1);
                bool ok = true;
                for (int k = 0; k < World.Block - 1 && ok; k++)
                {
                    var tile = first + step * k;
                    ok = _world.TileAt(tile) == Tile.Road && !_world.IsBridge(tile) && !_world.NearRail(World.TileCenter(tile), 10f);
                }
                if (!ok)
                    continue;
                // Not down a street with roadworks: the floats would be stuck behind the steamroller.
                var streetMid = World.TileCenter(first + step);
                bool roadworks = false;
                foreach (var site in Steamrollers.Centres)
                    roadworks |= Vector3.Distance(new Vector3(site.x, 0f, site.z), new Vector3(streetMid.x, 0f, streetMid.z)) < 40f;
                if (roadworks)
                    continue;
                if (Random.value < 0.5f)
                {
                    first += step * (World.Block - 2);
                    step = -step;
                }
                _dir = new Vector3(step.x, 0f, step.y);
                _start = World.TileCenter(first) - _dir * (World.TileSize / 2f);
                _start.y = 0f;
                if (Physics.CheckBox(_start + _dir * (Length / 2f) + Vector3.up, new Vector3(Width / 2f, 1f, Length / 2f + 0.5f), Quaternion.LookRotation(_dir), Layers.CarMask))
                    continue;                                    // the first float rolls in here: don't start it on top of a car
                _travel = Length / 2f;                            // the head rolls in first, the rest follow it in
                _run = 120f;                                      // a hard limit in case it gets held up for ages
                for (int i = 0; i < Floats; i++)
                    _floats.Add(BuildFloat(i));
                for (int i = 1; i < _floats.Count; i++)
                    _floats[i].body.gameObject.SetActive(false);   // waiting to roll in
                Started?.Invoke(_start + _dir * 20f);
                return true;
            }
            return false;
        }

        (Rigidbody, VoxelPerson[]) BuildFloat(int i)
        {
            var colour = FloatColours[Random.Range(0, FloatColours.Length)];
            // An unscaled root with the collider, so the riders and decorations keep their proportions.
            var go = new GameObject("ParadeFloat");
            go.layer = Layers.Traffic;                           // solid to cars, like a barrier
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(_start + _dir * (_travel - i * Spacing) + Vector3.up * 1.3f, Quaternion.LookRotation(_dir));
            go.AddComponent<BoxCollider>().size = new Vector3(Width, 2.6f, Length);
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            Deco(go.transform, PrimitiveType.Cube, Vector3.zero, new Vector3(Width, 2.6f, Length), colour);
            Deco(go.transform, PrimitiveType.Cube, new Vector3(0f, -0.9f, 0f), new Vector3(Width + 0.1f, 0.4f, Length + 0.1f), Palette.White);   // skirt
            foreach (float x in new[] { -Width * 0.42f, Width * 0.42f })
            {
                Deco(go.transform, PrimitiveType.Cube, new Vector3(x, 2.9f, 0f), new Vector3(0.12f, 3.2f, 0.12f), Palette.White);
                Deco(go.transform, PrimitiveType.Sphere, new Vector3(x, 4.8f, 0f), new Vector3(1.3f, 1.6f, 1.3f), FloatColours[Random.Range(0, FloatColours.Length)]);
            }
            var riders = new VoxelPerson[3];
            for (int r = 0; r < riders.Length; r++)
            {
                var person = new GameObject("Drummer");
                person.transform.SetParent(go.transform, false);
                person.transform.localPosition = new Vector3(-3f + r * 3f, 1.3f, 0f);
                var p = person.AddComponent<VoxelPerson>();
                var o = Pedestrian.RandomOutfit();
                p.Build(o.shirt, Palette.White, o.trousers, false, o.skin, o.hair, o.look);
                p.Talking = true;
                riders[r] = p;
            }
            return (rb, riders);
        }

        static void Deco(Transform parent, PrimitiveType type, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
        }

        void End()
        {
            foreach (var (body, _) in _floats)
                if (body != null)
                {
                    Effects.Sparkle(body.position + Vector3.up * 3f, Palette.Accent, 20, 3f, Vector3.up * 3f);
                    Destroy(body.gameObject);
                }
            _floats.Clear();
        }

        /// <summary>Traffic heading into the parade's street waits for it to pass.</summary>
        public static bool ShouldStop(Vector3 pos, Vector3 forward)
        {
            var p = _instance;
            if (p == null || !p.Active)
                return false;
            foreach (var (body, _) in p._floats)
            {
                if (body == null)
                    continue;
                if (!body.gameObject.activeSelf || Vector3.Dot(forward, p._dir) < -0.5f)
                    continue;                                    // head-on: it backs off and goes round by itself
                var to = body.position - pos;
                to.y = 0f;
                if (to.magnitude < 16f && Vector3.Dot(forward, to.normalized) > 0.6f)
                    return true;
            }
            return false;
        }
    }
}
