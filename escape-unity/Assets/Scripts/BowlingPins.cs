using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Giant bowling pins set up in open lots around town, ten in a triangle. Plough into them
    /// and they topple - and knock their neighbours over too. All ten down in one go is a
    /// STRIKE. They're stood back up a minute later.
    /// </summary>
    public class BowlingPins : MonoBehaviour
    {
        const int Sets = 3;
        public const int StrikeBonus = 300, PinBonus = 15;
        const float Spacing = 2.4f, HitRadius = 1.5f, FallTime = 0.55f, ResetAfter = 60f;

        class Pin
        {
            public Transform T;
            public Vector3 Home;
            public float Fall = -1f;           // -1 standing, then 0..FallTime falling
            public Vector3 FallDir;
            public float Delay;                // knocked by a neighbour: falls after this
            public bool Down;
        }

        class Set
        {
            public readonly List<Pin> Pins = new();
            public float Reset;               // >0: counting down to stand them back up
            public float Window;              // a strike counts if all ten go down within this
            public int DownThisGo;
            public Vector3 Centre;
        }

        readonly List<Set> _sets = new();
        public int SetCount => _sets.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var s in _sets) yield return s.Centre; } }

        /// <summary>Fired with (pins knocked this go, strike?) once a go is over.</summary>
        public event System.Action<int, bool> Bowled;

        public const float KeepClear = 30f;

        /// <summary>avoid: things already standing in the parks and squares (most have no walls to be seen by).</summary>
        public void Init(World world, IEnumerable<Vector3> avoid = null)
        {
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            for (int tries = 0; tries < 300 && _sets.Count < Sets; tries++)
            {
                int bx = Random.Range(0, World.BlocksPerSide), by = Random.Range(0, World.BlocksPerSide);
                var c = World.BlockCenter(bx, by);
                c.y = 0f;
                var d = world.DistrictAt(c);
                if (d is not (District.Downtown or District.Suburb or District.Park) || World.IsBlocked(c, 9f) || world.IsWater(c)
                    || world.NearRail(c, 14f) || _sets.Exists(s => Vector3.Distance(s.Centre, c) < 150f)
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < KeepClear))
                    continue;
                _sets.Add(Build(c + Vector3.up * World.Curb, Quaternion.Euler(0f, Random.Range(0, 4) * 90f, 0f) * Vector3.forward));
            }
        }

        Set Build(Vector3 c, Vector3 facing)
        {
            var set = new Set { Centre = c };
            var side = Vector3.Cross(Vector3.up, facing);
            // Rows of 1, 2, 3, 4 pointing at the way in.
            for (int row = 0; row < 4; row++)
            for (int i = 0; i <= row; i++)
            {
                var pos = c + facing * (row * Spacing * 0.87f - 2.6f) + side * ((i - row * 0.5f) * Spacing);
                set.Pins.Add(new Pin { T = BuildPin(pos), Home = pos });
            }
            return set;
        }

        Transform BuildPin(Vector3 at)
        {
            var root = new GameObject("Pin").transform;
            root.SetParent(transform, false);
            root.position = at;
            Part(root, PrimitiveType.Capsule, new Vector3(0f, 1.05f, 0f), new Vector3(1.05f, 1.05f, 1.05f), Palette.White);   // body
            Part(root, PrimitiveType.Sphere, new Vector3(0f, 2.55f, 0f), new Vector3(0.75f, 0.85f, 0.75f), Palette.White);   // head
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 2.05f, 0f), new Vector3(0.62f, 0.07f, 0.62f), Palette.SirenRed);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 1.87f, 0f), new Vector3(0.7f, 0.07f, 0.7f), Palette.SirenRed);
            return root;
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
        }

        public void Tick(float dt, PlayerCar car)
        {
            foreach (var set in _sets)
            {
                if (set.Reset > 0f && (set.Reset -= dt) <= 0f)
                    StandUp(set);
                if (set.Window > 0f && (set.Window -= dt) <= 0f)
                {
                    // That go is over: score it.
                    bool strike = set.DownThisGo >= set.Pins.Count;
                    Bowled?.Invoke(set.DownThisGo, strike);
                    set.DownThisGo = 0;
                }
                foreach (var pin in set.Pins)
                {
                    if (pin.Down)
                        continue;
                    if (pin.Fall >= 0f)
                    {
                        if (pin.Delay > 0f)
                        {
                            pin.Delay -= dt;
                            continue;
                        }
                        pin.Fall += dt;
                        float k = Mathf.Clamp01(pin.Fall / FallTime);
                        pin.T.rotation = Quaternion.AngleAxis(88f * k * k, Vector3.Cross(Vector3.up, pin.FallDir));
                        pin.T.position = pin.Home + pin.FallDir * (k * 0.8f);
                        if (k >= 1f)
                            Landed(set, pin);
                        continue;
                    }
                    if (car == null || car.Flying || car.Hopping || car.Speed < 6f)
                        continue;
                    var d = pin.Home - car.transform.position;
                    d.y = 0f;
                    if (d.magnitude > HitRadius + 0.8f)
                        continue;
                    var dir = (Flat(car.Velocity).normalized + d.normalized * 0.5f).normalized;
                    Knock(set, pin, dir, 0f);
                    Sound.Play(Sfx.Thud, pin.Home, 0.8f, 1.4f);
                }
            }
        }

        void Knock(Set set, Pin pin, Vector3 dir, float delay)
        {
            if (pin.Fall >= 0f || pin.Down)
                return;
            pin.Fall = 0f;
            pin.Delay = delay;
            pin.FallDir = dir;
            if (set.Window <= 0f)
                set.Window = 2.5f;                  // a strike needs all ten knocked inside this
            set.DownThisGo++;                       // counted when it's hit, so a pin still falling as the window shuts still counts
        }

        void Landed(Set set, Pin pin)
        {
            pin.Down = true;
            set.Reset = ResetAfter;
            Sound.Play(Sfx.Impact, pin.T.position, 0.5f, 1.6f);
            // Falling pins take out the ones they land on.
            var tip = pin.Home + pin.FallDir * 2.6f;
            foreach (var other in set.Pins)
            {
                if (other == pin || other.Fall >= 0f || other.Down)
                    continue;
                var gap = other.Home - tip;
                gap.y = 0f;
                if (gap.magnitude < 2.2f || Vector3.Distance(other.Home, pin.Home) < Spacing * 1.05f && Random.value < 0.75f)
                {
                    var away = Flat(other.Home - pin.Home).normalized;
                    Knock(set, other, (away + pin.FallDir).normalized, Random.Range(0f, 0.12f));
                }
            }
        }

        void StandUp(Set set)
        {
            set.DownThisGo = 0;
            set.Window = 0f;
            foreach (var pin in set.Pins)
            {
                pin.Fall = -1f;
                pin.Down = false;
                pin.T.SetPositionAndRotation(pin.Home, Quaternion.identity);
            }
            Effects.Sparkle(set.Centre + Vector3.up * 2f, Palette.White, 20, 4f);
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
