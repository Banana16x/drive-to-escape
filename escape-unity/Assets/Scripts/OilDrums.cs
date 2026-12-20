using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Oil drums stacked at the roadside in the industrial zone, three to a cluster. Clip one (you or a
    /// police car) and it goes over, rolls off and spills a slick across the nearest lanes. A spill has
    /// no grip at all: police that cross it spin out (points for you), and so does the player.
    /// Where the clusters stand comes from the map's seed.
    /// </summary>
    public class OilDrums : MonoBehaviour
    {
        public const int Clusters = 12, PerCluster = 3, SlipBonus = 50;
        public const float SpillTime = 22f, MinSpacing = 42f;
        const float KerbOut = 7.5f, Reach = 1.9f;

        class Drum
        {
            public Transform T;
            public Vector3 At, ToRoad, Velocity;
            public bool Down;
            public float Roll;
        }

        class Spill
        {
            public Vector3 At;
            public float Until;
            public readonly HashSet<int> Slipped = new();
        }

        readonly List<Drum> _drums = new();
        static readonly Collider[] Hits = new Collider[4];
        readonly List<Spill> _spills = new();

        public int Standing { get { int n = 0; foreach (var d in _drums) if (!d.Down) n++; return n; } }
        public int Total => _drums.Count;
        public int Spills { get; private set; }
        public IEnumerable<Vector3> Positions { get { foreach (var d in _drums) yield return d.At; } }

        /// <summary>A drum has gone over (true = the player did it).</summary>
        public event System.Action<bool> Spilled;
        /// <summary>A police car has spun out on a spill.</summary>
        public event System.Action<PoliceCar> CopSlipped;

        /// <summary>
        /// Where the clusters go: on the shoulder of straight industrial streets (no junctions, bridges or level
        /// crossings), well apart. at: the middle drum. toRoad: from there towards the middle of the road. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 toRoad)> Place(World world, int seed, Vector3 start)
        {
            var rng = new System.Random(seed ^ 0x011D2A11);
            var tiles = new List<Vector2Int>();
            for (int y = 1; y < World.MapTiles - 1; y++)
                for (int x = 1; x < World.MapTiles - 1; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    var t = new Vector2Int(x, y);
                    if (eastWest == northSouth || world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    var c = World.TileCenter(t);
                    if (world.DistrictAt(c) != District.Industrial || world.NearRail(c, 10f) || world.IsWater(c, 9f) || Vector3.Distance(c, start) < 50f)
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<(Vector3, Vector3)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Clusters)
                    break;
                bool eastWest = t.y % World.Block == 0;
                var side = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                var along = eastWest ? Vector3.right : Vector3.forward;
                var p = World.TileCenter(t) + side * KerbOut + along * (((float)rng.NextDouble() - 0.5f) * (World.TileSize - 6f));
                if (World.IsBlocked(p, 1.6f) || spots.Exists(s => Vector3.Distance(s.Item1, p) < MinSpacing))
                    continue;
                spots.Add((p, -side));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start)
        {
            var paints = new[] { Palette.Hex("2F6FD8"), Palette.Hex("C8502A"), Palette.Hex("3F8F5A") };
            var band = Materials.For(Palette.Hex("F2C230"));
            var lid = Materials.For(Palette.Hex("2A2C33"));
            int n = 0;
            foreach (var (at, toRoad) in Place(world, seed, start))
            {
                var along = Vector3.Cross(Vector3.up, toRoad);
                for (int i = 0; i < PerCluster; i++)
                {
                    var p = at + along * ((i - 1) * 1.15f);
                    var root = new GameObject("OilDrum").transform;
                    root.SetParent(transform, false);
                    root.position = p + Vector3.up * 0.75f;
                    Part(root, Vector3.zero, new Vector3(0.95f, 0.65f, 0.95f), Materials.For(paints[(n + i) % paints.Length]));
                    Part(root, Vector3.up * 0.25f, new Vector3(1f, 0.06f, 1f), band);
                    Part(root, Vector3.down * 0.25f, new Vector3(1f, 0.06f, 1f), band);
                    Part(root, Vector3.up * 0.66f, new Vector3(0.8f, 0.02f, 0.8f), lid);
                    _drums.Add(new Drum { T = root, At = p, ToRoad = toRoad });
                }
                n++;
            }
        }

        static void Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static bool Near(Vector3 a, Vector3 b, float r)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz < r * r;
        }

        /// <summary>For tests: where the nearest standing drum to p is.</summary>
        public Vector3? NearestStanding(Vector3 p)
        {
            Drum best = null;
            foreach (var d in _drums)
                if (!d.Down && (best == null || (d.At - p).sqrMagnitude < (best.At - p).sqrMagnitude))
                    best = d;
            return best?.At;
        }

        void Knock(Drum d, Vector3 carVelocity, bool byPlayer)
        {
            d.Down = true;
            carVelocity.y = 0f;
            d.Velocity = Vector3.ClampMagnitude(carVelocity * 0.6f, 12f) + d.ToRoad * 1.5f;
            // Over on its side, lying across the way it is going to roll.
            var roll = d.Velocity.sqrMagnitude > 0.1f ? d.Velocity.normalized : d.ToRoad;
            d.T.rotation = Quaternion.LookRotation(roll) * Quaternion.Euler(0f, 0f, 90f);
            d.T.position = new Vector3(d.T.position.x, 0.5f, d.T.position.z);
            // The slick: three puddles reaching out across the nearest lanes.
            for (int i = 0; i < 3; i++)
            {
                var at = d.At + d.ToRoad * (1.6f + i * 2.3f) + roll * (i * 1.1f);
                at.y = 0f;
                Hazards.Add(at, HazardType.Spill, SpillTime);
                _spills.Add(new Spill { At = at, Until = Time.time + SpillTime });
            }
            Spills++;
            Effects.Debris(d.At + Vector3.up, Palette.Hex("15161C"), 8, roll * 3f + Vector3.up * 3f);
            Sound.Play(Sfx.Thud, d.At, 0.9f, 0.8f);
            Sound.Play(Sfx.Splash, d.At, 0.5f, 0.6f);
            Spilled?.Invoke(byPlayer);
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police)
        {
            foreach (var d in _drums)
            {
                if (d.Down)
                {
                    // Rolling to a stop.
                    if (d.Velocity.sqrMagnitude > 0.04f)
                    {
                        float speed = d.Velocity.magnitude;
                        var next = d.T.position + d.Velocity * dt;
                        if (World.IsBlocked(new Vector3(next.x, 0f, next.z), 0.5f))
                            d.Velocity = -d.Velocity * 0.3f;
                        else
                            d.T.position = next;
                        d.T.Rotate(Vector3.up, speed / 0.47f * Mathf.Rad2Deg * dt, Space.Self);     // (its long axis is local Y)
                        d.Velocity *= Mathf.Exp(-1.6f * dt);
                    }
                    continue;
                }
                if (car != null && !car.Flying && !car.Hidden && car.Altitude < 1f && car.Speed > 3f && Near(d.At, car.transform.position, Reach))
                {
                    Knock(d, car.Velocity, true);
                    continue;
                }
                bool down = false;
                if (police != null)
                    foreach (var cop in police)
                        if (cop != null && !cop.Flies && cop.Speed > 3f && Near(d.At, cop.transform.position, Reach))
                        {
                            Knock(d, cop.Velocity, false);
                            down = true;
                            break;
                        }
                // Traffic pulling over onto the shoulder (for a siren) goes through them too.
                if (!down && car != null && Near(d.At, car.transform.position, 110f))
                {
                    int n = Physics.OverlapSphereNonAlloc(d.At + Vector3.up * 0.75f, 0.6f, Hits, 1 << Layers.Traffic, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < n; k++)
                        if (Hits[k].attachedRigidbody != null && Hits[k].attachedRigidbody.linearVelocity.sqrMagnitude > 9f)
                        {
                            Knock(d, Hits[k].attachedRigidbody.linearVelocity, false);
                            break;
                        }
                }
            }
            // Police on a spill: each car counts once per puddle.
            for (int i = _spills.Count - 1; i >= 0; i--)
            {
                var s = _spills[i];
                if (Time.time > s.Until)
                {
                    _spills.RemoveAt(i);
                    continue;
                }
                if (police == null)
                    continue;
                foreach (var cop in police)
                    if (cop != null && !cop.Flies && !cop.IsWrecked && cop.Speed > 6f && Near(s.At, cop.transform.position, Hazards.Radius)
                        && s.Slipped.Add(cop.GetHashCode()))
                    {
                        // (One spin-out per car per slick, however many of its puddles it crosses.)
                        foreach (var other in _spills)
                            if (Near(other.At, s.At, 8f))
                                other.Slipped.Add(cop.GetHashCode());
                        CopSlipped?.Invoke(cop);
                    }
            }
        }
    }
}
