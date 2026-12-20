using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The lighthouse: a tall red-and-white tower on the shore at the edge of the bay. By day it is a landmark.
    /// After dark its lamp is lit and a long beam sweeps round over the water every ten seconds - and a boat
    /// caught in the beam is seen by everybody: the police know exactly where it is, however well it had lost
    /// them. Keep out of the light, or time the run across the bay between sweeps. Where it stands comes from
    /// the map seed.
    /// </summary>
    public class Lighthouse : MonoBehaviour
    {
        public const float Tall = 17f, Range = 95f, MinRange = 12f, HalfBeam = 7f, TurnRate = 36f, BodyRadius = 2.5f, KeepClear = 20f;

        Vector3 _at;
        Transform _beam;
        GameObject _lampOn;
        float _angle;

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>The way the beam points right now (degrees round from north).</summary>
        public float Angle { get => _angle; set => _angle = value; }
        public bool Lit => Exists && DayNight.Night > 0.5f;

        /// <summary>
        /// Is p in a beam from 'from' pointing angle degrees round from north? (A little is added for the size of a
        /// boat: nearer the tower the beam is narrow, and half a hull in it is caught.)
        /// </summary>
        public static bool InBeam(Vector3 from, float angle, Vector3 p)
        {
            var rel = new Vector3(p.x - from.x, 0f, p.z - from.z);
            float dist = rel.magnitude;
            if (dist < MinRange || dist > Range)
                return false;
            var dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            return Vector3.Angle(dir, rel) <= HalfBeam + Mathf.Atan2(BodyRadius, dist) * Mathf.Rad2Deg;
        }

        /// <summary>Has the beam got a boat here? (Only after dark, and only on the water: it sweeps over the land without effect.)</summary>
        public bool Catches(Vector3 p, World world) => Lit && world != null && world.IsWater(p) && InBeam(_at, _angle, p);

        /// <summary>
        /// Where it stands: at the seaward edge of a block of land in the first row above the sea, on clear ground, with
        /// nothing from avoid within KeepClear metres (a lock-up on the coast road has no walls for the ground test to
        /// find, and stands just where the tower would). Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at)
        {
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var rng = new System.Random(seed ^ 0x116471);
            var columns = new List<int>();
            for (int bx = 0; bx < World.BlocksPerSide; bx++)
                columns.Add(bx);
            for (int i = columns.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (columns[i], columns[j]) = (columns[j], columns[i]);
            }
            foreach (int bx in columns)
            {
                var land = World.BlockCenter(bx, World.SeaRows);
                var sea = World.BlockCenter(bx, World.SeaRows - 1);
                if (world.DistrictAt(land) == District.Water || world.DistrictAt(sea) != District.Water)
                    continue;
                var p = land + Vector3.back * (World.Lot * 0.5f - 4.5f);
                p.y = 0f;
                if (World.IsBlocked(p, 3.6f) || world.NearRail(p, 10f) || world.IsWater(p)
                    || keep.Exists(k => new Vector2(k.x - p.x, k.z - p.z).sqrMagnitude < KeepClear * KeepClear))
                    continue;
                at = p;
                return true;
            }
            at = default;
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at))
                return;
            world.ClearScenery(_at, 5f);
            var white = Materials.For(Palette.White);
            var red = Materials.For(Palette.Hex("D8322A"));
            var dark = Materials.For(Palette.Hex("2A2D34"));
            var glass = Materials.For(Palette.Hex("F2E6A0"));
            var root = new GameObject("Lighthouse").transform;
            root.SetParent(transform, false);
            root.position = _at;
            // The tower: five bands, red and white, narrowing to the gallery; the lamp room and its cap on top (the foot is solid).
            for (int k = 0; k < 5; k++)
            {
                float w = 4.4f - k * 0.45f, h = (Tall - 3f) / 5f;
                Part(root, PrimitiveType.Cylinder, new Vector3(0f, h * (k + 0.5f), 0f), new Vector3(w, h * 0.5f, w), k % 2 == 0 ? white : red);
            }
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, Tall - 2.9f, 0f), new Vector3(4.2f, 0.12f, 4.2f), dark);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, Tall - 1.9f, 0f), new Vector3(2.4f, 0.9f, 2.4f), glass);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, Tall - 0.7f, 0f), new Vector3(2.9f, 0.3f, 2.9f), red);
            var box = root.gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 3f, 0f);
            box.size = new Vector3(3.6f, 6f, 3.6f);
            // The lamp when lit, and the beam: a long narrow fan of light lying just over the water (the land hides it).
            _lampOn = Part(root, PrimitiveType.Sphere, new Vector3(0f, Tall - 1.9f, 0f), new Vector3(2.9f, 2.2f, 2.9f), Materials.Emissive(Palette.Hex("FFF2A8"), 2.4f)).gameObject;
            _beam = new GameObject("Beam").transform;
            _beam.SetParent(root, false);
            _beam.localPosition = new Vector3(0f, World.SeaLevel + 0.35f, 0f);
            var light = Materials.GlowShared(new Color(1f, 0.96f, 0.7f, 0.3f));
            const int pieces = 14;
            for (int k = 0; k < pieces; k++)
            {
                float r0 = Mathf.Lerp(MinRange, Range, k / (float)pieces), r1 = Mathf.Lerp(MinRange, Range, (k + 1) / (float)pieces), mid = (r0 + r1) * 0.5f;
                Part(_beam, PrimitiveType.Cube, new Vector3(0f, 0f, mid), new Vector3(2f * mid * Mathf.Tan(HalfBeam * Mathf.Deg2Rad), 0.05f, r1 - r0), light);
            }
            Exists = true;
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        public void Tick(float dt)
        {
            if (!Exists)
                return;
            // (It turns by day too, unlit, so that where it points at any moment of a run does not depend on the light.)
            _angle = Mathf.Repeat(_angle + TurnRate * dt, 360f);
            bool lit = Lit;
            if (_lampOn.activeSelf != lit)
            {
                _lampOn.SetActive(lit);
                _beam.gameObject.SetActive(lit);
            }
            if (lit)
                _beam.localRotation = Quaternion.Euler(0f, _angle, 0f);
        }
    }
}
