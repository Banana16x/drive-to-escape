using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Earthquake cracks: a few places where, every so often, the ground shakes and the road splits open from
    /// kerb to kerb - a dark jagged gap with the tarmac heaved up either side - and stays open for a while
    /// before it grinds shut again. The pavement either side is whole: go round, or be in the air over it.
    /// A car that drives into it drops a wheel in and sticks: the player for a moment, a police car for much
    /// longer. Traffic waits. Where the cracks are comes from the map seed and when they open from the run
    /// clock, so a daily is the same for everybody.
    /// </summary>
    public class EarthquakeCracks : MonoBehaviour
    {
        public const int Sites = 3, StuckBonus = 60, HopBonus = 40;
        public const float MinApart = 250f, Period = 90f, Open = 25f, Warning = 2.5f, HalfGap = 1.3f, HalfWide = 8f, PlayerStuck = 1.2f, PoliceStuck = 6f;

        class Crack
        {
            public Vector3 At, Along, Side;
            public float Offset, Stuck = -1f, Ready, LastAlong = float.NaN, Rumble;
            public Transform Gap;
            public bool IsOpen, Hopped;
            public PlayerCar StuckCar;
            public readonly HashSet<PoliceCar> Paid = new();                // the police cars this opening has paid for
            public readonly Dictionary<PoliceCar, float> Held = new();      // when each is let go
            public readonly Dictionary<PoliceCar, float> Spared = new();    // not caught again before this
        }

        readonly List<Crack> _cracks = new();
        static EarthquakeCracks _live;
        float _clock;

        public int Count => _cracks.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var c in _cracks) yield return c.At; } }
        public Vector3 Position(int i) => _cracks[i].At;
        public Vector3 Direction(int i) => _cracks[i].Along;
        public bool IsOpenNow(int i) => _cracks[i].IsOpen;
        public float Until(int i) => UntilOpen(_clock, _cracks[i].Offset);
        /// <summary>The run clock the quakes keep time by (tests wind it on).</summary>
        public float Clock { get => _clock; set => _clock = value; }

        /// <summary>The ground has opened near the player.</summary>
        public event System.Action Quake;
        /// <summary>The player has dropped a wheel into one.</summary>
        public event System.Action PlayerIn;
        /// <summary>The player has gone over one in the air.</summary>
        public event System.Action Hopped;
        /// <summary>A police car has dropped a wheel into one.</summary>
        public event System.Action<PoliceCar> PoliceIn;

        /// <summary>Is a crack with this offset open at this time on the run clock?</summary>
        public static bool IsOpenAt(float clock, float offset) => clock >= offset && Mathf.Repeat(clock - offset, Period) < Open;

        public static float UntilOpen(float clock, float offset)
        {
            if (clock < offset)
                return offset - clock;
            float into = Mathf.Repeat(clock - offset, Period);
            return into < Open ? 0f : Period - into;
        }

        /// <summary>Is a point this far along the road from the crack's line, and this far across from the road's middle, in the gap?</summary>
        public static bool InGap(float along, float across) => Mathf.Abs(along) < HalfGap && Mathf.Abs(across) < HalfWide;

        /// <summary>
        /// Where the cracks are: across a straight stretch of road (not a junction or a bridge, not by the railway),
        /// far from the start, from each other and from everything in avoid. Seeded, with when each opens.
        /// </summary>
        public static List<(Vector3 at, Vector3 along, float offset)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0xC2ACC);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    var t = new Vector2Int(x, y);
                    if (eastWest == northSouth || world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    var c = World.TileCenter(t);
                    if (world.NearRail(c, 24f) || Vector3.Distance(c, start) < 100f || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 40f))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<(Vector3, Vector3, float)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Sites)
                    break;
                var c = World.TileCenter(t);
                c.y = 0f;
                if (spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart))
                    continue;
                spots.Add((c, t.y % World.Block == 0 ? Vector3.right : Vector3.forward, 15f + (float)rng.NextDouble() * (Period - 15f)));
            }
            return spots;
        }

        /// <summary>For the traffic: is there an open crack in the road just ahead of a car at pos heading forward?</summary>
        public static bool ShouldStop(Vector3 pos, Vector3 forward)
        {
            if (_live == null)
                return false;
            foreach (var c in _live._cracks)
            {
                if (!c.IsOpen || Mathf.Abs(Vector3.Dot(forward, c.Along)) < 0.7f)
                    continue;
                var rel = c.At - pos;
                if (Mathf.Abs(Vector3.Dot(rel, c.Side)) > HalfWide + 1f)
                    continue;
                float ahead = Vector3.Dot(rel, forward);
                if (ahead > 4f && ahead < 20f)
                    return true;
            }
            return false;
        }

        void OnDestroy()
        {
            if (_live == this)
                _live = null;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            _live = this;
            var dark = Materials.For(Palette.Hex("0E0F12"));
            var slab = Materials.For(Palette.Hex("4A4D55"));
            foreach (var (at, along, offset) in Place(world, seed, start, avoid))
            {
                var c = new Crack { At = at, Along = along, Side = Vector3.Cross(Vector3.up, along), Offset = offset };
                c.Gap = new GameObject("EarthquakeCrack").transform;
                c.Gap.SetParent(transform, false);
                c.Gap.SetPositionAndRotation(at, Quaternion.LookRotation(along));       // local x runs across the road
                // The gap: a jagged black strip from kerb to kerb, slabs of tarmac heaved up along both lips.
                for (int k = 0; k < 8; k++)
                {
                    float x = -HalfWide + 1f + k * 2f, jog = (k % 2 == 0 ? 0.35f : -0.35f) + (k % 3 - 1) * 0.15f;
                    Part(c.Gap, new Vector3(x, 0.03f, jog), new Vector3(2.15f, 0.05f, HalfGap * 2f - 0.5f + (k % 3) * 0.3f), dark, 0f, k % 2 == 0 ? 9f : -9f);
                    foreach (float lip in new[] { -1f, 1f })
                        Part(c.Gap, new Vector3(x, 0.16f, jog + lip * (HalfGap + 0.25f)), new Vector3(1.9f, 0.2f, 0.9f), slab, lip * (14f + k % 3 * 6f), (k * 37 % 30) - 15f);
                }
                c.Gap.gameObject.SetActive(false);
                _cracks.Add(c);
            }
        }

        static void Part(Transform parent, Vector3 local, Vector3 size, Material mat, float tilt, float yaw)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(tilt, yaw, 0f);
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            _clock += dt;
            foreach (var c in _cracks)
            {
                float away = where.HasValue ? new Vector2(where.Value.x - c.At.x, where.Value.z - c.At.z).magnitude : float.MaxValue;
                bool open = IsOpenAt(_clock, c.Offset);
                float until = UntilOpen(_clock, c.Offset);
                // The warning: the ground growls and shakes for a moment before it goes.
                if (!open && until < Warning && away < 150f && (c.Rumble -= dt) <= 0f)
                {
                    c.Rumble = 0.5f;
                    Sound.Play(Sfx.Thunder, c.At, 0.5f, 0.45f);
                    Effects.Shake(Mathf.Lerp(0.5f, 0.15f, away / 150f));
                }
                if (open != c.IsOpen)
                {
                    c.IsOpen = open;
                    c.Gap.gameObject.SetActive(open);
                    c.Hopped = false;
                    if (away < 150f)
                    {
                        Sound.Play(Sfx.ImpactHeavy, c.At, 1f, 0.5f);
                        Effects.Dust(c.At, Vector3.up * 3f);
                        Effects.Dust(c.At + c.Side * 4f, Vector3.up * 3f);
                        Effects.Dust(c.At - c.Side * 4f, Vector3.up * 3f);
                        if (open)
                        {
                            Effects.Shake(0.6f);
                            Quake?.Invoke();
                        }
                    }
                    if (!open)
                    {
                        // Shut again: whoever was stuck is let go.
                        foreach (var cop in c.Held.Keys)
                            if (cop != null)
                                cop.Lifted = 0f;
                        c.Held.Clear();
                        c.Paid.Clear();
                        c.Stuck = -1f;
                    }
                }
                if (!open)
                {
                    c.LastAlong = float.NaN;
                    continue;
                }
                // (It opens with a snap: a slit that widens to the full gap in half a second.)
                float into = Mathf.Repeat(_clock - c.Offset, Period);
                c.Gap.localScale = new Vector3(1f, 1f, Mathf.Clamp(into / 0.5f, 0.15f, 1f));
                // The player: over it in the air, or a wheel in it.
                if (car != null && !car.Flying && !car.Hidden && !car.IsBoatHull)
                {
                    var rel = car.transform.position - c.At;
                    float along = Vector3.Dot(rel, c.Along), across = Vector3.Dot(rel, c.Side);
                    bool up = car.Hopping || car.Altitude > 0.5f;
                    // (Only the car that is in the gap is stuck: one the player has got out of, or changed for another, is not.)
                    if (c.Stuck >= 0f && (car != c.StuckCar || !InGap(along, across)))
                        c.Stuck = -1f;
                    if (c.Stuck >= 0f)
                    {
                        // Stuck: wheels spinning, then out with a lurch.
                        c.Stuck += dt;
                        car.Rb.linearVelocity = Vector3.zero;
                        if (Random.value < dt * 20f)
                            Effects.Dust(car.transform.position, Vector3.up * 2f);
                        if (c.Stuck >= PlayerStuck)
                        {
                            c.Stuck = -1f;
                            c.Ready = Time.time + 2.5f;
                            car.Hop(0.7f, 0.45f);
                            car.Rb.linearVelocity = car.transform.forward * 7f;
                        }
                    }
                    else if (!up && InGap(along, across) && Time.time >= c.Ready)
                    {
                        c.Stuck = 0f;
                        c.StuckCar = car;
                        Sound.Play(Sfx.ImpactHeavy, car.transform.position, 0.8f, 0.9f);
                        Effects.Shake(0.4f);
                        PlayerIn?.Invoke();
                    }
                    // (Not the lurch that gets a stuck car out: that is no jump.)
                    else if (up && Time.time >= c.Ready && Mathf.Abs(across) < HalfWide && !float.IsNaN(c.LastAlong) && Mathf.Sign(along) != Mathf.Sign(c.LastAlong) && !c.Hopped)
                    {
                        c.Hopped = true;
                        Hopped?.Invoke();
                    }
                    c.LastAlong = Mathf.Abs(along) < 30f ? along : float.NaN;
                }
                else
                {
                    c.LastAlong = float.NaN;
                    c.Stuck = -1f;
                }
                // The police: a wheel in, and there it stays for a good while.
                if (police == null)
                    continue;
                foreach (var cop in police)
                {
                    if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked)
                        continue;
                    if (c.Held.TryGetValue(cop, out float letGo))
                    {
                        if (Time.time < letGo)
                        {
                            cop.Rb.linearVelocity = Vector3.zero;
                            continue;
                        }
                        // Out again, on the far side.
                        c.Held.Remove(cop);
                        c.Spared[cop] = Time.time + 4f;
                        cop.Lifted = 0f;
                        // (Past the gap ALONG THE ROAD, the way it was heading - not along its own nose, which may point
                        // down the crack and land it straight back in.)
                        var out_ = cop.transform.position - c.At;
                        float heading = Vector3.Dot(cop.transform.forward, c.Along);
                        float way = Mathf.Abs(heading) > 0.2f ? Mathf.Sign(heading) : Vector3.Dot(out_, c.Along) >= 0f ? 1f : -1f;
                        cop.Teleport(c.At + c.Along * (way * (HalfGap + 2.4f)) + c.Side * Vector3.Dot(out_, c.Side) + Vector3.up * out_.y, cop.transform.rotation);
                        continue;
                    }
                    var rel = cop.transform.position - c.At;
                    if (!InGap(Vector3.Dot(rel, c.Along), Vector3.Dot(rel, c.Side)) || c.Spared.TryGetValue(cop, out float spared) && Time.time < spared)
                        continue;
                    c.Held[cop] = Time.time + PoliceStuck;
                    cop.Disable(PoliceStuck);
                    cop.Lifted = -0.45f;
                    Sound.Play(Sfx.ImpactHeavy, cop.transform.position, 0.7f, 1f);
                    Effects.Dust(cop.transform.position, Vector3.up * 2f);
                    if (c.Paid.Add(cop))                // (once per police car per opening)
                        PoliceIn?.Invoke(cop);
                }
            }
        }
    }
}
