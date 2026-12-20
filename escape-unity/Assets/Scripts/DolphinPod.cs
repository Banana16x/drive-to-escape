using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The dolphin pod: five dolphins swimming a long loop round a stretch of the bay, leaping as they go.
    /// Bring a boat up alongside them and keep it there for a few seconds and they take to it - the whole pod
    /// leaps clean over the boat, one after another, for a prize. Then they go back to their loop. They hurt
    /// nobody and nothing here is solid. Where the loop is comes from the map seed and where the pod is on it
    /// from the run clock, so a daily is the same for everybody.
    /// </summary>
    public class DolphinPod : MonoBehaviour
    {
        public const int Dolphins = 5, LeapBonus = 90;
        public const float Long = 42f, Wide = 22f, Speed = 9f, Near = 10f, MinSpeed = 5f, Hold = 4f, PaysEvery = 40f, FromOthers = 85f, LeapTime = 1.5f, LeapHigh = 4.5f,
            LeapGap = 0.22f, HintRange = 45f;

        class Dolphin
        {
            public Transform T;
            public Vector3 Offset, From, To;         // Offset: where it swims in the pod (x across, z behind the leader)
            public float Back;                      // 1 -> 0: gliding back under water from where it came down to its place in the pod
            public float Phase, Leap = -1f, Delay;   // Leap: seconds into its leap over the boat (< 0: swimming); Delay: still to wait for its turn
        }

        World _world;
        Vector3 _centre, _along, _over;
        float _clock, _beside, _ready, _splash;
        bool _hinted;
        readonly List<Dolphin> _pod = new();

        public bool Exists { get; private set; }
        public Vector3 Centre => _centre;
        /// <summary>The way the long axis of their loop lies.</summary>
        public Vector3 Along => _along;
        /// <summary>Where the leader of the pod is now.</summary>
        public Vector3 Position => PodAt(_centre, _along, _clock);
        /// <summary>How far the boat has got towards winning them over, 0-1.</summary>
        public float Beside => Mathf.Clamp01(_beside / Hold);
        public bool Leaping => _pod.Exists(d => d.Leap >= 0f);
        public int Leaps { get; private set; }
        /// <summary>The run clock they keep time by (tests wind it on).</summary>
        public float Clock { get => _clock; set => _clock = value; }

        /// <summary>The player has come up to the pod in a boat for the first time this run.</summary>
        public event System.Action Met;
        /// <summary>The pod has leapt over the boat (true: this one pays).</summary>
        public event System.Action<bool> LeaptOver;

        /// <summary>How long one lap of the loop takes.</summary>
        public static float LapTime => Mathf.PI * (3f * (Long + Wide) - Mathf.Sqrt((3f * Long + Wide) * (Long + 3f * Wide))) / Speed;

        /// <summary>Where the leader is on the loop (an ellipse lying along along), this long into the run.</summary>
        public static Vector3 PodAt(Vector3 centre, Vector3 along, float clock)
        {
            float a = clock / LapTime * Mathf.PI * 2f;
            return centre + along * (Mathf.Cos(a) * Long) + Vector3.Cross(Vector3.up, along) * (Mathf.Sin(a) * Wide);
        }

        /// <summary>Which way the leader is heading there.</summary>
        public static Vector3 HeadingAt(Vector3 along, float clock)
        {
            float a = clock / LapTime * Mathf.PI * 2f;
            return (along * (-Mathf.Sin(a) * Long) + Vector3.Cross(Vector3.up, along) * (Mathf.Cos(a) * Wide)).normalized;
        }

        /// <summary>Is a boat this far from the pod, going this fast, keeping alongside it?</summary>
        public static bool Alongside(float distance, float speed) => distance < Near && speed >= MinSpeed;

        /// <summary>How high a dolphin is, this far (0-1) through its leap over the boat.</summary>
        public static float LeapAt(float through) => Mathf.Sin(Mathf.Clamp01(through) * Mathf.PI) * LeapHigh;

        /// <summary>
        /// Where their loop is: round the middle of a block of open sea, lying east-west, with open water all the way
        /// round it, far from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 centre, out Vector3 along)
        {
            var rng = new System.Random(seed ^ 0xD01F1);
            centre = default;
            along = Vector3.right;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var spots = new List<Vector3>();
            for (int by = 0; by < World.SeaRows; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < FromOthers))
                        continue;
                    bool open = true;
                    for (int i = 0; i < 16 && open; i++)
                    {
                        var p = PodAt(c, Vector3.right, LapTime * i / 16f);
                        open = world.IsBoatWater(p, 9f) && !world.UnderBridge(p);
                    }
                    if (open)
                        spots.Add(c);
                }
            if (spots.Count == 0)
                return false;
            centre = spots[rng.Next(spots.Count)];
            return true;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            _world = world;
            if (!Place(world, seed, avoid, out _centre, out _along))
                return;
            var back = Materials.For(Palette.Hex("3E4E63"));
            var belly = Materials.For(Palette.Hex("DCE6EE"));
            for (int i = 0; i < Dolphins; i++)
            {
                // A dolphin (drawn big): a long grey body, a pale belly, a beak, a back fin and tail flukes.
                var d = new Dolphin { Phase = i * 1.37f, Offset = new Vector3(i == 0 ? 0f : (i % 2 == 0 ? 1f : -1f) * (1.6f + i * 0.5f), 0f, -i * 2.4f) };
                d.T = new GameObject("Dolphin").transform;
                d.T.SetParent(transform, false);
                Part(d.T, new Vector3(0f, 0f, 0f), new Vector3(1.1f, 1f, 3.6f), back);
                Part(d.T, new Vector3(0f, -0.2f, 0.2f), new Vector3(0.9f, 0.7f, 2.8f), belly);
                Part(d.T, new Vector3(0f, -0.05f, 1.9f), new Vector3(0.4f, 0.35f, 1f), back);
                Part(d.T, new Vector3(0f, 0.6f, -0.2f), new Vector3(0.2f, 0.8f, 0.8f), back).localRotation = Quaternion.Euler(-30f, 0f, 0f);
                Part(d.T, new Vector3(0f, 0f, -1.9f), new Vector3(1.5f, 0.2f, 0.7f), back);
                d.T.localScale = Vector3.one * 1.35f;
                _pod.Add(d);
            }
            Exists = true;
            Swim(0f, float.MaxValue);
        }

        static Transform Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Puts every dolphin that is not leaping over the boat where it swims: in the pod, rising and diving.</summary>
        void Swim(float dt, float away)
        {
            var lead = Position;
            var heading = HeadingAt(_along, _clock);
            var across = Vector3.Cross(Vector3.up, heading);
            foreach (var d in _pod)
            {
                if (d.Leap >= 0f && d.Delay <= 0f)
                    continue;
                // Each one rolls up through the surface and under again in its own time.
                float roll = Mathf.Sin(_clock * 2.6f + d.Phase);
                var p = lead + across * d.Offset.x + heading * d.Offset.z + Vector3.up * (World.SeaLevel - 0.25f + roll * 0.75f);
                if (d.Back > 0f)
                {
                    // Just down from its leap, a way off: back to its place under the water, not in one jump.
                    d.Back = Mathf.Max(0f, d.Back - dt);
                    var slot = p;
                    p = Vector3.Lerp(slot, new Vector3(d.To.x, slot.y, d.To.z), d.Back);
                    p.y = Mathf.Min(slot.y, Mathf.Lerp(slot.y, World.SeaLevel - 1.6f, Mathf.Sin(d.Back * Mathf.PI) + d.Back * 0.5f));
                }
                d.T.SetPositionAndRotation(p, Quaternion.LookRotation(heading) * Quaternion.Euler(-Mathf.Cos(_clock * 2.6f + d.Phase) * 28f, 0f, 0f));
                if (away < 150f && roll > 0.97f && _splash <= 0f)
                    Effects.Splash(new Vector3(p.x, 0f, p.z), 0.6f);
            }
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            _clock += dt;
            _splash = _splash <= 0f ? 0.2f : _splash - dt;
            var lead = Position;
            float away = where.HasValue ? Flat(where.Value - lead).magnitude : float.MaxValue;
            Swim(dt, away);
            // Leaping over the boat: each in turn, up from where it was and down on the far side, then back to the pod.
            foreach (var d in _pod)
            {
                if (d.Leap < 0f)
                    continue;
                if (d.Delay > 0f)
                {
                    // Waiting its turn (still swimming); when it comes, up from wherever it is, over the boat, down the far side.
                    if ((d.Delay -= dt) > 0f)
                        continue;
                    d.From = Flat(d.T.position);
                    var across = Flat(_over - d.From);
                    d.To = _over + (across.sqrMagnitude > 1f ? across.normalized : Vector3.Cross(Vector3.up, HeadingAt(_along, _clock))) * Mathf.Max(5f, across.magnitude);
                    // (Not on to the shore: the far side has to be water too, or it comes down beside the boat.)
                    if (!_world.IsBoatWater(d.To, 2f))
                    {
                        var side = _over + Vector3.Cross(Vector3.up, across.normalized) * 2f;
                        d.To = _world.IsBoatWater(side) ? side : _over;
                    }
                }
                d.Leap += dt;
                float through = d.Leap / LeapTime;
                if (through >= 1f)
                {
                    d.Leap = -1f;
                    d.Back = 1f;
                    Effects.Splash(new Vector3(d.To.x, 0f, d.To.z), 2f);
                    continue;
                }
                var p = Vector3.Lerp(d.From, d.To, through) + Vector3.up * (World.SeaLevel + LeapAt(through));
                var way = Flat(d.To - d.From).normalized;
                d.T.SetPositionAndRotation(p, Quaternion.LookRotation(way) * Quaternion.Euler(-Mathf.Cos(through * Mathf.PI) * 55f, 0f, 0f));
            }
            bool boat = car != null && car.IsBoatHull && !car.Flying && !car.Hidden && !car.Hopping;
            if (boat && !_hinted && away < HintRange)
            {
                _hinted = true;
                Met?.Invoke();
            }
            // Alongside them: they warm to the boat; drop back and they forget it again, slowly.
            bool beside = boat && !Leaping && Alongside(Flat(car.transform.position - lead).magnitude, car.Speed);
            _beside = beside ? _beside + dt : Mathf.Max(0f, _beside - dt * 0.5f);
            if (!beside || _beside < Hold)
                return;
            _beside = 0f;
            Leaps++;
            bool pays = Time.time >= _ready;
            if (pays)
                _ready = Time.time + PaysEvery;
            // Over where the boat will be when they are in the air - one after another, a moment apart.
            _over = Flat(car.transform.position) + Flat(car.Velocity) * (LeapTime * 0.5f);
            if (!_world.IsBoatWater(_over))
                _over = Flat(car.transform.position);        // (heading for the shore or the edge of the map: over where the boat is - that is water)
            int turn = 0;
            foreach (var d in _pod)
            {
                d.Leap = 0f;
                d.Delay = 0.01f + turn++ * LeapGap;
            }
            Sound.Play(Sfx.Splash, lead, 0.9f, 1.2f);
            Sound.Play(Sfx.ClownHorn, lead, 0.5f, 2.6f);        // chatter
            LeaptOver?.Invoke(pays);
        }
    }
}
