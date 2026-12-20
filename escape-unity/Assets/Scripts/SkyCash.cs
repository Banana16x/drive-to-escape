using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Cash floating high in the air past some of the jump ramps - right where you'd be at the top
    /// of a fast jump. You can only get it by flying off the ramp through it. Comes back a minute
    /// after you take it.
    /// </summary>
    public class SkyCash : MonoBehaviour
    {
        public const int Value = 75;
        const int MaxStacks = 25;
        const float Along = 13f, Height = 3.2f, Reach = 2.8f, Respawn = 60f;

        class Stack
        {
            public Vector3 Pos;
            public Transform T;
            public float Back;          // when it reappears after being taken (0 = there now)
        }

        readonly List<Stack> _stacks = new();
        public int Count => _stacks.Count;
        /// <summary>Every stack's spot, taken or not (so nothing else is put there).</summary>
        public IEnumerable<Vector3> AllPositions { get { foreach (var s in _stacks) yield return s.Pos; } }
        public IEnumerable<Vector3> Positions { get { foreach (var s in _stacks) if (s.Back <= 0f) yield return s.Pos; } }

        /// <summary>Laid out from the world seed (the same on every attempt at a daily challenge).</summary>
        public void Init(StreetProps props, World world, int seed)
        {
            var rng = new System.Random(seed ^ 0x5CA5);
            // A couple of dozen, spread over random ramps across the map.
            var ramps = new List<(Vector3 pos, Vector3 dir)>(props.Ramps);
            for (int i = ramps.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (ramps[i], ramps[j]) = (ramps[j], ramps[i]);
            }
            foreach (var (pos, dir) in ramps)
            {
                if (_stacks.Count >= MaxStacks)
                    break;
                var spot = new Vector3(pos.x, 0f, pos.z) + dir * Along;
                if (World.IsBlocked(spot, 1.2f) || world.IsWater(spot))
                    continue;
                var root = new GameObject("SkyCash").transform;
                root.SetParent(transform, false);
                root.position = spot + Vector3.up * Height;
                var mat = Materials.Emissive(Palette.CashGreen, 2.4f);
                for (int i = 0; i < 3; i++)
                {
                    var bill = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(bill.GetComponent<Collider>());
                    bill.transform.SetParent(root, false);
                    bill.transform.localPosition = new Vector3(0f, i * 0.4f, 0f);
                    bill.transform.localRotation = Quaternion.Euler(0f, i * 25f, 0f);
                    bill.transform.localScale = new Vector3(2f, 0.32f, 1.05f);
                    bill.GetComponent<MeshRenderer>().sharedMaterial = mat;
                }
                _stacks.Add(new Stack { Pos = spot, T = root });
            }
        }

        /// <summary>One frame; returns how many stacks were grabbed in the air.</summary>
        public int Tick(float dt, PlayerCar car)
        {
            int got = 0;
            foreach (var s in _stacks)
            {
                if (s.Back > 0f)
                {
                    if ((s.Back -= dt) <= 0f)
                        s.T.gameObject.SetActive(true);
                    continue;
                }
                s.T.Rotate(0f, 90f * dt, 0f);
                s.T.position = s.Pos + Vector3.up * (Height + Mathf.Sin(Time.time * 2f + s.Pos.x) * 0.25f);
                if (Random.value < dt * 2f)
                    Effects.Sparkle(s.T.position + Random.insideUnitSphere * 0.6f, Palette.Accent, 1, 0.3f);
                if (car == null || !car.Hopping || car.Altitude < Height - 1.4f)
                    continue;                                  // only from the air
                var d = car.transform.position - s.Pos;
                d.y = 0f;
                if (d.magnitude > Reach)
                    continue;
                Effects.Sparkle(s.T.position, Palette.CashGreen, 30, 2f, car.Velocity * 0.3f);
                s.T.gameObject.SetActive(false);
                s.Back = Respawn;
                got++;
            }
            return got;
        }
    }
}
