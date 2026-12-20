using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Scrapyards out in the desert: a stepped pile of crushed cars that works as a huge ramp.
    /// Hit the low end fast and you're flung over the top (+400). Come at it too slowly, or from
    /// the wrong side, and you just bounce off the scrap. Police who follow you in pile into it.
    /// </summary>
    public class Junkyards : MonoBehaviour
    {
        const int Count = 2, Steps = 6;
        const float StepLength = 2.6f, StepHeight = 0.78f, HalfWidth = 4f, MinSpeed = 13f;
        public const int JumpBonus = 400;
        /// <summary>The longest the jump carries you: onto the road beyond the lot, never into the next block or the sea.</summary>
        const float MaxFlight = 38f;

        class Yard
        {
            public Vector3 Centre, Dir;            // the middle of the pile, and the way you drive up it
            public float Ready;
        }

        readonly List<Yard> _yards = new();
        readonly Dictionary<PoliceCar, float> _crashed = new();
        float _tooSlowAt = -10f;

        public int YardCount => _yards.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var y in _yards) yield return y.Centre; } }
        public Vector3 Centre(int i) => _yards[i].Centre;
        public Vector3 Direction(int i) => _yards[i].Dir;
        /// <summary>Where the pile starts (its low end) and ends, measured along Direction from Centre.</summary>
        public static float Front => -Steps * StepLength * 0.5f;
        public static float Back => Steps * StepLength * 0.5f;

        /// <summary>The player has just been launched off the pile (with their speed).</summary>
        public event System.Action<float> Jumped;
        /// <summary>The player drove at the pile too slowly (or into its side) and bounced off.</summary>
        public event System.Action Bounced;
        /// <summary>A police car ploughed into the scrap.</summary>
        public event System.Action<PoliceCar> CopCrashed;

        /// <summary>ramps: jump ramps (never buried under a heap). keepClear: other things standing in the lots (stunt hoops).</summary>
        /// <summary>
        /// Placed from the map's seed: the jump pays, and other things are told to keep clear of the heaps, so a
        /// daily must have them in the same lots every attempt.
        /// </summary>
        public void Init(World world, int seed, IEnumerable<Vector3> ramps, IEnumerable<Vector3> keepClear = null)
        {
            var saved = Random.state;
            Random.InitState(seed ^ 0x05C2A9);
            try
            {
                PlaceAll(world, ramps, keepClear);
            }
            finally
            {
                Random.state = saved;
            }
        }

        void PlaceAll(World world, IEnumerable<Vector3> ramps, IEnumerable<Vector3> keepClear)
        {
            var rampList = new List<Vector3>();
            if (ramps != null)
                rampList.AddRange(ramps);
            _keepClear.Clear();
            if (keepClear != null)
                _keepClear.AddRange(keepClear);
            for (int tries = 0; tries < 400 && _yards.Count < Count; tries++)
            {
                int bx = Random.Range(0, World.BlocksPerSide), by = Random.Range(0, World.BlocksPerSide);
                var c = World.BlockCenter(bx, by);
                c.y = 0f;
                if (world.DistrictAt(c) != District.Desert || World.IsBlocked(c, 13f) || world.IsWater(c) || world.NearRail(c, 20f)
                    || _yards.Exists(y => Vector3.Distance(y.Centre, c) < 200f))
                    continue;
                // Whichever way round fits this lot (a ramp in one corner needn't rule the whole lot out).
                int first = Random.Range(0, 4);
                for (int k = 0; k < 4; k++)
                {
                    var dir = Quaternion.Euler(0f, (first + k) * 90f, 0f) * Vector3.forward;
                    if (!Fits(world, c, dir, rampList))
                        continue;
                    Build(c, dir);
                    _yards.Add(new Yard { Centre = c, Dir = dir });
                    break;
                }
            }
        }

        /// <summary>Room for the run-up, a clear landing on dry land, and no jump ramp buried under the heap.</summary>
        static readonly List<Vector3> _keepClear = new();

        static bool Fits(World world, Vector3 c, Vector3 dir, List<Vector3> ramps)
        {
            foreach (var k in _keepClear)
            {
                var rel = k - c;
                float al = Vector3.Dot(rel, dir), ac = Vector3.Dot(rel, Vector3.Cross(Vector3.up, dir));
                if (al > Front - 6.6f && al < Back + 5.6f && ac > -13.6f && ac < 16.6f)    // the heap's box, padded by a hoop's width
                    return false;
            }
            if (World.IsBlocked(c - dir * 16f, 4f) || World.IsBlocked(c + dir * 20f, 5f) || World.IsBlocked(c + dir * 30f, 3f)
                || world.SegmentCrossesWater(c, c + dir * (MaxFlight + 6f)))        // (off the map counts as water too)
                return false;
            var side = Vector3.Cross(Vector3.up, dir);
            foreach (var r in ramps)
            {
                var rel = r - c;
                float al = Vector3.Dot(rel, dir), ac = Vector3.Dot(rel, side);
                if (al > Front - 4f && al < Back + 3f && ac > -11f && ac < 14f)   // the heap, the tyres and the crusher
                    return false;
            }
            return true;
        }

        void Build(Vector3 c, Vector3 dir)
        {
            var root = new GameObject("Junkyard").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(c, Quaternion.LookRotation(dir));
            // Crushed cars, pancaked flat and stacked in steps: one layer at the front, six at the back.
            for (int s = 0; s < Steps; s++)
            {
                float z = Front + (s + 0.5f) * StepLength;
                for (int layer = 0; layer <= s; layer++)
                    foreach (float x in new[] { -2.5f, 0f, 2.5f })
                    {
                        var paint = Color.Lerp(Palette.Traffic[Random.Range(0, Palette.Traffic.Length)], Palette.Hex("6B4A2E"), Random.Range(0.25f, 0.6f));   // faded and rusty
                        var block = Part(root, PrimitiveType.Cube, new Vector3(x + Random.Range(-0.15f, 0.15f), (layer + 0.5f) * StepHeight, z + Random.Range(-0.12f, 0.12f)),
                            new Vector3(2.3f, StepHeight - 0.06f, StepLength - 0.15f), paint);
                        block.transform.localRotation = Quaternion.Euler(0f, Random.Range(-4f, 4f), 0f);
                        // A dark strip where the windows used to be.
                        Part(block.transform, PrimitiveType.Cube, new Vector3(0f, 0.1f, 0f), new Vector3(1.02f, 0.4f, 0.55f), Palette.Hex("2A2C33"));
                    }
            }
            // Loose tyres, a pile of scrap panels and the crusher beside the heap.
            for (int i = 0; i < 7; i++)
            {
                var at = new Vector3(Random.value < 0.5f ? Random.Range(-8f, -5f) : Random.Range(5f, 8f), 0.2f, Random.Range(Front, Back));
                var tyre = Part(root, PrimitiveType.Cylinder, at, new Vector3(1f, 0.18f, 1f), Palette.Tire);
                tyre.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 180f), 0f);
            }
            var steel = Palette.Hex("5A5F6A");
            foreach (float x in new[] { -1.9f, 1.9f })
                Part(root, PrimitiveType.Cube, new Vector3(9.5f + x, 2.2f, 0f), new Vector3(0.5f, 4.4f, 3.4f), steel);
            Part(root, PrimitiveType.Cube, new Vector3(9.5f, 4.6f, 0f), new Vector3(4.6f, 0.6f, 3.6f), steel);
            Part(root, PrimitiveType.Cube, new Vector3(9.5f, 2.7f, 0f), new Vector3(3.2f, 0.5f, 3.1f), Palette.Hex("F2B230"));        // the press plate
            Part(root, PrimitiveType.Cube, new Vector3(9.5f, 0.5f, 0f), new Vector3(3.2f, 1f, 3.1f), Palette.Hex("8A3A2A"));          // a freshly made cube
            // An arrow of old tyres painted yellow on the ground, pointing up the heap.
            for (int i = 0; i < 4; i++)
                Part(root, PrimitiveType.Cube, new Vector3(0f, 0.04f, Front - 3f - i * 2.2f), new Vector3(1.6f - i * 0.25f, 0.05f, 0.9f), Palette.Hex("F2C230"));
        }

        static GameObject Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            // Children of a scaled block are given their size relative to it.
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
            return go;
        }

        public void Tick(float dt, PlayerCar car, IEnumerable<PoliceCar> police)
        {
            foreach (var y in _yards)
            {
                var side = Vector3.Cross(Vector3.up, y.Dir);
                if (car != null && !car.Flying && !car.Hopping && !car.Hidden)
                {
                    var rel = car.transform.position - y.Centre;
                    float along = Vector3.Dot(rel, y.Dir), across = Vector3.Dot(rel, side);
                    if (along > Front - 1f && along < Back + 0.5f && Mathf.Abs(across) < HalfWidth)
                    {
                        float speedIn = Vector3.Dot(car.Velocity, y.Dir);
                        if (along < Front + 3f && speedIn >= MinSpeed && Time.time > y.Ready)
                        {
                            // Up the steps and over the top: the faster you hit it, the further you fly.
                            y.Ready = Time.time + 3f;
                            float speed = Mathf.Max(speedIn, 20f);
                            car.Launch(y.Dir * speed, 6.2f + speed * 0.06f, Mathf.Min(1.25f + speed * 0.011f, MaxFlight / speed));
                            Jumped?.Invoke(speedIn);
                        }
                        else
                        {
                            // It's a heap of solid scrap: off you bounce, back the way you came (or out of its side).
                            var outward = along < Front + 3f && Mathf.Abs(across) < HalfWidth - 1f ? -y.Dir
                                : (side * Mathf.Sign(across) + (along > 0f ? y.Dir : -y.Dir) * 0.3f).normalized;
                            car.Rb.linearVelocity = outward * Mathf.Max(5f, car.Speed * 0.4f);
                            if (Time.time > _tooSlowAt + 2f)
                            {
                                _tooSlowAt = Time.time;
                                Effects.Debris(car.transform.position + Vector3.up * 0.6f, Palette.Hex("6B4A2E"), 8, outward * 4f + Vector3.up * 2f);
                                Sound.Play(Sfx.Impact, car.transform.position, 0.8f, 0.8f);
                                Bounced?.Invoke();
                            }
                        }
                    }
                }
                // Police don't jump: they plough into the heap.
                foreach (var cop in police)
                {
                    if (cop == null || cop.IsWrecked || cop.Flies || cop.IsBoat)
                        continue;
                    var rel = cop.transform.position - y.Centre;
                    float along = Vector3.Dot(rel, y.Dir), across = Vector3.Dot(rel, side);
                    if (along < Front - 0.5f || along > Back + 0.5f || Mathf.Abs(across) > HalfWidth)
                        continue;
                    if (_crashed.TryGetValue(cop, out float until) && Time.time < until)
                        continue;
                    _crashed[cop] = Time.time + 1.5f;
                    var back = (-cop.Velocity.normalized + side * Mathf.Sign(across) * 0.4f).normalized;
                    if (back.sqrMagnitude < 0.01f)
                        back = -y.Dir;
                    cop.Knock(back * 9f - cop.Velocity, Mathf.Max(1.5f, cop.Speed * 0.12f));
                    Effects.Debris(cop.transform.position + Vector3.up, Palette.Hex("6B4A2E"), 14, Vector3.up * 4f);
                    Sound.Play(Sfx.ImpactHeavy, cop.transform.position, 0.9f, 0.8f);
                    CopCrashed?.Invoke(cop);
                }
            }
            if (_crashed.Count > 32)
                _crashed.Clear();
        }
    }
}
