using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The ghost train: after dark, every so often, a pale glowing train - an engine with a lantern and four
    /// coaches, all of it see-through - comes down a street where there never were any tracks, floating just
    /// above the road, straight across the map and through whatever is in its way. It hurts nothing. Drive
    /// through it and it is a fright and a prize; a police car it passes through is spooked and stalls. Which
    /// street it haunts comes from the map seed and when it runs from the run clock.
    /// </summary>
    public class GhostTrain : MonoBehaviour
    {
        public const int Coaches = 5, FrightBonus = 100, SpookBonus = 30;
        public const float Period = 80f, Speed = 30f, CoachLength = 9.5f, HalfWidth = 2.2f, RunOff = 60f, SpookFor = 2f;

        Vector3 _from, _dir;
        float _offset, _clock, _head = float.NaN;      // _head: how far along the street the engine's nose is (NaN: not running)
        bool _frightened, _back;
        Transform _train;
        readonly HashSet<PoliceCar> _spooked = new();

        public bool Exists { get; private set; }
        public bool Running => !float.IsNaN(_head);
        /// <summary>Where the street it haunts begins, and the way it runs along it.</summary>
        public Vector3 From => _from;
        public Vector3 Direction => _dir;
        public int Runs { get; private set; }
        /// <summary>The run clock it keeps time by (tests wind it on).</summary>
        public float Clock { get => _clock; set => _clock = value; }
        public float Offset => _offset;
        /// <summary>Where the engine's nose is right now (only while running).</summary>
        public Vector3 Nose => _from + _dir * (_back ? World.MapSize - _head : _head);

        /// <summary>The player has driven through it.</summary>
        public event System.Action Fright;
        /// <summary>It has passed through a police car.</summary>
        public event System.Action<PoliceCar> Spooked;

        /// <summary>Is it due to set off between these two moments on the run clock? (Once every Period, from offset on.)</summary>
        public static bool DueBetween(float before, float now, float offset) =>
            now >= offset && (before < offset || Mathf.Floor((now - offset) / Period) > Mathf.Floor((before - offset) / Period));

        /// <summary>
        /// Is a point this far behind the engine's nose (along the street) and this far to the side of the street's
        /// middle inside the train?
        /// </summary>
        public static bool Inside(float behindNose, float aside) => behindNose > -1f && behindNose < Coaches * CoachLength + 1f && Mathf.Abs(aside) < HalfWidth;

        /// <summary>
        /// Which street: one of the lines the roads run on right across the map, not at its edge - and one that really
        /// is mostly road (a line out in the open sea or down the middle of the river is no street: nobody could ever
        /// meet the train there). Seeded, with when it first runs.
        /// </summary>
        public static void Place(World world, int seed, out Vector3 from, out Vector3 dir, out float offset)
        {
            var rng = new System.Random(seed ^ 0x6057);
            offset = 25f + (float)rng.NextDouble() * (Period - 25f);
            var lines = new List<(bool eastWest, int line)>();
            for (int k = 1; k < World.BlocksPerSide; k++)
            {
                lines.Add((true, k * World.Block));
                lines.Add((false, k * World.Block));
            }
            for (int i = lines.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (lines[i], lines[j]) = (lines[j], lines[i]);
            }
            var best = lines[0];
            int most = -1;
            foreach (var l in lines)
            {
                int road = 0;
                for (int t = 0; t < World.MapTiles; t++)
                    if (world != null && world.TileAt(l.eastWest ? new Vector2Int(t, l.line) : new Vector2Int(l.line, t)) == Tile.Road)
                        road++;
                if (road > most)
                {
                    most = road;
                    best = l;
                }
                if (road * 10 >= World.MapTiles * 7)
                    break;                          // the first in the shuffle that is seven-tenths road will do
            }
            var c = World.TileCenter(best.eastWest ? new Vector2Int(0, best.line) : new Vector2Int(best.line, 0));
            from = best.eastWest ? new Vector3(0f, 0f, c.z) : new Vector3(c.x, 0f, 0f);
            dir = best.eastWest ? Vector3.right : Vector3.forward;
        }

        public void Init(World world, int seed)
        {
            Place(world, seed, out _from, out _dir, out _offset);
            var body = Materials.GlowShared(new Color(0.62f, 1f, 0.95f, 0.34f));
            var bright = Materials.GlowShared(new Color(0.85f, 1f, 1f, 0.7f));
            _train = new GameObject("GhostTrain").transform;
            _train.SetParent(transform, false);
            for (int k = 0; k < Coaches; k++)
            {
                // The engine first (a boiler, a cab, a funnel, a lantern), then the coaches with their lit windows.
                float z = -(k + 0.5f) * CoachLength;
                if (k == 0)
                {
                    Part(_train, PrimitiveType.Cylinder, new Vector3(0f, 2f, z + 1.2f), new Vector3(2.6f, 3f, 2.6f), body, 90f);
                    Part(_train, PrimitiveType.Cube, new Vector3(0f, 2.4f, z - 3f), new Vector3(3.2f, 3.6f, 2.6f), body, 0f);
                    Part(_train, PrimitiveType.Cylinder, new Vector3(0f, 4f, z + 3f), new Vector3(0.9f, 0.8f, 0.9f), body, 0f);
                    Part(_train, PrimitiveType.Sphere, new Vector3(0f, 2.2f, z + 4.5f), new Vector3(1.1f, 1.1f, 1.1f), bright, 0f);
                }
                else
                {
                    Part(_train, PrimitiveType.Cube, new Vector3(0f, 2.3f, z), new Vector3(3.2f, 3.2f, CoachLength - 0.8f), body, 0f);
                    for (int w = 0; w < 4; w++)
                        foreach (float x in new[] { -1f, 1f })
                            Part(_train, PrimitiveType.Cube, new Vector3(x * 1.62f, 2.7f, z - 3f + w * 2f), new Vector3(0.06f, 0.9f, 1.2f), bright, 0f);
                }
            }
            _train.gameObject.SetActive(false);
            Exists = true;
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, float tilt)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(tilt, 0f, 0f);
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            float before = _clock;
            _clock += dt;
            if (!Running)
            {
                // Its time has come round - but it only walks after dark.
                if (!DueBetween(before, _clock, _offset) || DayNight.Night <= 0.5f)
                    return;
                _head = -RunOff;
                _back = Runs % 2 == 1;          // down the street one time, back up it the next
                _frightened = false;
                _spooked.Clear();
                Runs++;
                _train.gameObject.SetActive(true);
            }
            _head += Speed * dt;
            var way = _back ? -_dir : _dir;
            var nose = Nose;
            _train.SetPositionAndRotation(nose + Vector3.up * (0.35f + Mathf.Sin(Time.time * 2f) * 0.12f), Quaternion.LookRotation(way));
            if (_head > World.MapSize + RunOff + Coaches * CoachLength)
            {
                _head = float.NaN;
                _train.gameObject.SetActive(false);
                return;
            }
            float away = where.HasValue ? Mathf.Abs(Vector3.Dot(where.Value - nose, Vector3.Cross(Vector3.up, way))) + Mathf.Max(0f, Vector3.Dot(where.Value - nose, way)) : float.MaxValue;
            if (away < 150f && Random.value < dt * 1.2f)
                Sound.Play(Sfx.BoatHorn, nose, 0.5f, 1.9f);        // a thin far-off whistle
            // The player through it: a fright, once a run of the train.
            if (car != null && !_frightened && !car.Hidden)
            {
                var rel = car.transform.position - nose;
                if (Inside(Vector3.Dot(rel, -way), Vector3.Dot(rel, Vector3.Cross(Vector3.up, way))) && car.Altitude < 4f)
                {
                    _frightened = true;
                    Effects.Shake(0.5f);
                    Sound.Play(Sfx.BoatHorn, null, 0.8f, 1.6f);
                    Sound.Play(Sfx.Whoosh, null, 0.9f, 0.5f);
                    Effects.Sparkle(car.transform.position + Vector3.up, new Color(0.7f, 1f, 0.95f), 18, 5f, Vector3.up * 3f);
                    Fright?.Invoke();
                }
            }
            if (police == null)
                return;
            foreach (var cop in police)
            {
                if (cop == null || cop.Flies || cop.IsWrecked || _spooked.Contains(cop))
                    continue;
                var rel = cop.transform.position - nose;
                if (!Inside(Vector3.Dot(rel, -way), Vector3.Dot(rel, Vector3.Cross(Vector3.up, way))))
                    continue;
                _spooked.Add(cop);
                cop.Disable(SpookFor);
                Spooked?.Invoke(cop);
            }
        }
    }
}
