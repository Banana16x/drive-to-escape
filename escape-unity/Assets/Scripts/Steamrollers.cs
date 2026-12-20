using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Roadworks: a coned-off outer lane with a heavy yellow steamroller trundling slowly up and
    /// down it. It's solid, it stops for you and for traffic (which pulls round it) - but a police
    /// car that gets in front of the drum is rolled flat. Lure them into it.
    /// </summary>
    public class Steamrollers : MonoBehaviour
    {
        const int Count = 3;
        const float Speed = 2.2f, Lane = 5.4f, DrumReach = 3.4f, HalfWidth = 1.5f;
        public const int FlattenBonus = 200;

        class Site
        {
            public Vector3 From, To;          // the two ends of the roller's run (lane centre)
            public Vector3 Dir;               // From -> To
            public Rigidbody Roller;
            public Transform Drum, RearDrum;
            public Light Beacon;
            public float Along;               // distance from From
            public int Sign = 1;              // +1 towards To, -1 back again
            public float Held;
        }

        static readonly List<Vector3> _centres = new();
        /// <summary>The middle of each roadworks site (other street events keep clear of them).</summary>
        public static IReadOnlyList<Vector3> Centres => _centres;

        static readonly List<(Vector3 start, Vector3 dir, float length)> _closed = new();

        /// <summary>
        /// Is a car at pos, driving along roadDir, beside or coming up to a coned-off kerb lane on its side
        /// of the road? Traffic keeps to the inner lane there (and doesn't pull over into the roadworks).
        /// </summary>
        public static bool LaneClosed(Vector3 pos, Vector3 roadDir)
        {
            foreach (var (start, dir, length) in _closed)
            {
                if (Vector3.Dot(roadDir, dir) < 0.7f)
                    continue;                                    // only traffic going the closed lane's way
                var rel = pos - start;
                float along = Vector3.Dot(rel, dir);
                float side = Vector3.Dot(rel, Vector3.Cross(Vector3.up, dir));   // 0 = the closed lane, about -3.6 = the inner lane
                if (along > -30f && along < length + 4f && side > -6f && side < 3f)
                    return true;
            }
            return false;
        }

        readonly List<Site> _sites = new();
        static readonly Collider[] _hits = new Collider[12];
        public int SiteCount => _sites.Count;
        public Vector3 RollerPosition(int i) => _sites[i].Roller.position;
        public Vector3 RollerHeading(int i) => _sites[i].Dir * _sites[i].Sign;

        /// <summary>A police car has just been rolled flat (at this spot).</summary>
        public event System.Action<Vector3> Flattened;

        /// <summary>Placed from the world seed, so a daily challenge's map has the same roadworks on every attempt.</summary>
        public void Init(World world, Vector3 keepClearOf, int seed)
        {
            var rng = new System.Random(seed ^ 0x57EA3);
            // (Cleared here, not in OnDestroy: the previous run's object is destroyed AFTER the new run has built its sites.)
            _centres.Clear();
            _closed.Clear();
            var yellow = Palette.Hex("F2B230");
            for (int tries = 0; tries < 500 && _sites.Count < Count; tries++)
            {
                int bx = rng.Next(1, World.BlocksPerSide), by = rng.Next(1, World.BlocksPerSide);
                bool alongX = rng.Next(2) == 0;
                // The three straight tiles between two junctions.
                var first = alongX ? new Vector2Int(bx * World.Block + 1, by * World.Block) : new Vector2Int(bx * World.Block, by * World.Block + 1);
                var step = alongX ? Vector2Int.right : Vector2Int.up;
                bool ok = true;
                for (int k = 0; k < World.Block - 1 && ok; k++)
                {
                    var t = first + step * k;
                    ok = world.TileAt(t) == Tile.Road && !world.IsBridge(t) && !world.NearRail(World.TileCenter(t), 12f);
                }
                if (!ok)
                    continue;
                var dir = new Vector3(step.x, 0f, step.y);
                var right = Vector3.Cross(Vector3.up, dir);                    // the kerb lane for traffic heading along dir
                var start = World.TileCenter(first) - dir * (World.TileSize / 2f) + right * Lane;
                start.y = 0f;
                float length = (World.Block - 1) * World.TileSize;
                var from = start + dir * 7f;
                var to = start + dir * (length - 7f);
                var mid = (from + to) * 0.5f;
                if (world.DistrictAt(mid) is District.Water or District.Desert || Vector3.Distance(mid, keepClearOf) < 90f
                    || _centres.Exists(c => Vector3.Distance(c, mid) < 220f)
                    || Physics.CheckBox(mid + Vector3.up, new Vector3(2f, 1f, length / 2f), Quaternion.LookRotation(dir), Layers.WallMask, QueryTriggerInteraction.Ignore))   // (world geometry only: cars come and go)
                    continue;
                var site = new Site { From = from, To = to, Dir = dir, Along = 4f + (float)rng.NextDouble() * ((to - from).magnitude - 8f) };
                Cones(start, dir, right, length);
                BuildRoller(site, yellow);
                _sites.Add(site);
                _centres.Add(mid);
                _closed.Add((start, dir, length));
            }
        }

        void Cones(Vector3 start, Vector3 dir, Vector3 right, float length)
        {
            var orange = Materials.For(Palette.Cone);
            var white = Materials.For(Palette.White);
            void Cone(Vector3 at)
            {
                Part(transform, PrimitiveType.Cube, at + Vector3.up * 0.05f, new Vector3(0.5f, 0.08f, 0.5f), orange, Quaternion.identity);
                Part(transform, PrimitiveType.Cylinder, at + Vector3.up * 0.4f, new Vector3(0.28f, 0.35f, 0.28f), orange, Quaternion.identity);
                Part(transform, PrimitiveType.Cylinder, at + Vector3.up * 0.45f, new Vector3(0.3f, 0.08f, 0.3f), white, Quaternion.identity);
            }
            // A line of cones between this lane and the next, and a slanted row closing each end.
            for (float a = 2f; a <= length - 2f; a += 4f)
                Cone(start + dir * a - right * 1.9f);
            for (int i = 0; i < 4; i++)
            {
                Cone(start + dir * (2f - i * 0.9f) + right * (-1.9f + (i + 1) * 0.95f));
                Cone(start + dir * (length - 2f + i * 0.9f) + right * (-1.9f + (i + 1) * 0.95f));
            }
            // Striped boards at both ends.
            foreach (float a in new[] { -2.5f, length + 2.5f })
            {
                var board = Part(transform, PrimitiveType.Cube, start + dir * a + Vector3.up * 0.9f, new Vector3(2.6f, 0.5f, 0.12f), white, Quaternion.LookRotation(dir));
                for (int s = -1; s <= 1; s += 2)
                    Part(board.transform, PrimitiveType.Cube, Vector3.zero, new Vector3(0.22f, 1.02f, 1.1f), Materials.For(Palette.SirenRed), Quaternion.identity).transform.localPosition = new Vector3(s * 0.25f, 0f, 0f);
                foreach (float x in new[] { -1.1f, 1.1f })
                    Part(transform, PrimitiveType.Cube, start + dir * a + Vector3.Cross(Vector3.up, dir) * x + Vector3.up * 0.35f, new Vector3(0.12f, 0.7f, 0.12f), Materials.For(Palette.Hex("2A2C33")), Quaternion.identity);
            }
        }

        void BuildRoller(Site site, Color yellow)
        {
            var go = new GameObject("Steamroller");
            go.layer = Layers.Traffic;                          // solid to cars; traffic sees it and pulls round
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(site.From + site.Dir * site.Along, Quaternion.LookRotation(site.Dir));
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.1f, 0f);
            box.size = new Vector3(2.6f, 2.2f, 5.4f);
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            site.Roller = rb;
            var body = Materials.For(yellow);
            var dark = Materials.For(Palette.Hex("2A2C33"));
            var steel = Materials.For(Palette.Hex("8A8F98"));
            Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 1.25f, -0.5f), new Vector3(2.2f, 1.1f, 2.6f), body, Quaternion.identity, true);     // engine deck
            Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 2.35f, -0.9f), new Vector3(1.8f, 1.1f, 1.5f), body, Quaternion.identity, true);     // cab
            Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 2.4f, -0.9f), new Vector3(1.84f, 0.6f, 1.2f), dark, Quaternion.identity, true);     // windows
            Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 1.5f, 1.4f), new Vector3(2.4f, 0.25f, 1.6f), body, Quaternion.identity, true);      // yoke over the drum
            site.Drum = Part(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.95f, 1.6f), new Vector3(1.9f, 1.25f, 1.9f), steel, Quaternion.Euler(0f, 0f, 90f), true).transform;
            site.RearDrum = Part(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.8f, -1.6f), new Vector3(1.6f, 1.15f, 1.6f), steel, Quaternion.Euler(0f, 0f, 90f), true).transform;
            site.Beacon = new GameObject("Beacon").AddComponent<Light>();
            site.Beacon.transform.SetParent(go.transform, false);
            site.Beacon.transform.localPosition = new Vector3(0f, 3.2f, -0.9f);
            site.Beacon.type = LightType.Point;
            site.Beacon.range = 9f;
            site.Beacon.color = Palette.Hex("F2A230");
            site.Beacon.shadows = LightShadows.None;
            Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 3.0f, -0.9f), new Vector3(0.3f, 0.2f, 0.3f), Materials.Emissive(Palette.Hex("F2A230"), 2f), Quaternion.identity, true);
        }

        static GameObject Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 size, Material mat, Quaternion rot, bool local = false)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            if (local)
            {
                go.transform.localPosition = pos;
                go.transform.localRotation = rot;
            }
            else
                go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        public void Tick(float dt)
        {
            foreach (var s in _sites)
            {
                if (s.Roller == null)
                    continue;
                s.Beacon.intensity = Time.time % 0.8f < 0.4f ? 3f : 0f;
                float run = (s.To - s.From).magnitude;
                var heading = s.Dir * s.Sign;
                // What's right in front of the leading drum? Police get rolled flat; anything else it waits for.
                var probe = s.Roller.position + heading * DrumReach + Vector3.up * 0.9f;
                int n = Physics.OverlapBoxNonAlloc(probe, new Vector3(HalfWidth, 0.8f, 0.9f), _hits, Quaternion.LookRotation(heading), Layers.CarMask, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int i = 0; i < n; i++)
                {
                    var rb = _hits[i].attachedRigidbody;
                    if (rb == null || rb == s.Roller)
                        continue;
                    if (rb.TryGetComponent(out PoliceCar cop))
                    {
                        if (cop.IsWrecked || cop.Flies || cop.IsBoat)
                            continue;                           // (a flat wreck is no obstacle: it drives on over it)
                        if (cop.Unit is PursuitUnit.Tank or PursuitUnit.Juggernaut)
                        {
                            blocked = true;                     // too heavy to roll flat (no free boss kill): the roller waits
                            continue;
                        }
                        Flatten(cop);
                        continue;
                    }
                    blocked = true;
                }
                if (blocked)
                {
                    // Held up for a while by something that isn't moving: go back the other way instead.
                    if ((s.Held += dt) > 6f)
                    {
                        s.Held = 0f;
                        s.Sign = -s.Sign;
                    }
                    continue;
                }
                s.Held = 0f;
                s.Along += s.Sign * Speed * dt;
                if (s.Along >= run || s.Along <= 0f)
                {
                    s.Along = Mathf.Clamp(s.Along, 0f, run);
                    s.Sign = -s.Sign;                           // rollers just reverse: no turning round
                }
                float spin = s.Sign * Speed * dt / 0.95f * Mathf.Rad2Deg;
                s.Drum.Rotate(0f, -spin, 0f, Space.Self);
                s.RearDrum.Rotate(0f, -spin * 1.2f, 0f, Space.Self);
            }
        }

        void FixedUpdate()
        {
            foreach (var s in _sites)
                if (s.Roller != null)
                    s.Roller.MovePosition(s.From + s.Dir * s.Along);
        }

        void Flatten(PoliceCar cop)
        {
            var at = cop.transform.position;
            cop.TakeDamage(999f);
            // Squashed: wide, long and very, very low.
            if (cop.ModelTransform != null)
            {
                var sc = cop.ModelTransform.localScale;
                cop.ModelTransform.localScale = new Vector3(sc.x * 1.25f, sc.y * 0.14f, sc.z * 1.15f);
            }
            Effects.Debris(at + Vector3.up * 0.5f, Palette.Hex("8A8F98"), 18, Vector3.up * 3f);
            Effects.Shake(0.35f);
            Sound.Play(Sfx.ImpactHeavy, at, 1f, 0.45f);
            Sound.Play(Sfx.Thud, at, 1f, 0.6f);
            Flattened?.Invoke(at);
        }
    }
}
