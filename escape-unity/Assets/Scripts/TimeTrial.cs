using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Time Trial: a course of glowing checkpoint rings across the city. Drive through
    /// them in order; each one adds time to the clock. Clear all of them and the time
    /// still left is a bonus. Only the next ring (bright, with a light pillar) and the
    /// one after (dim) are shown.
    /// </summary>
    public class TimeTrial : MonoBehaviour
    {
        public const int Checkpoints = 12, PointsPerCheckpoint = 500, PointsPerSecondLeft = 100;
        public const float TimeBonus = 8f;
        const float Radius = 7f, MinGap = 110f, MaxGap = 210f;

        readonly List<Vector3> _course = new();
        GameObject _next, _after;
        World _world;

        /// <summary>Checkpoints cleared so far.</summary>
        public int Cleared { get; private set; }
        public bool Finished => Cleared >= _course.Count && _course.Count > 0;
        public int Total => _course.Count;
        public Vector3? NextPos => Finished ? null : _course[Cleared];
        public float LegProgress01 => _course.Count == 0 ? 0f : Cleared / (float)_course.Count;

        /// <summary>Lays out a fresh course starting near `from`.</summary>
        public void Init(World world, Vector3 from)
        {
            _world = world;
            _course.Clear();
            Cleared = 0;
            var at = from;
            var heading = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            for (int i = 0; i < Checkpoints; i++)
            {
                Vector3? best = null;
                float bestScore = float.MinValue;
                // A few candidates; prefer ones that keep the course flowing forward and inside the map.
                for (int tries = 0; tries < 14; tries++)
                {
                    var p = world.RandomRoadPositionNear(at, MinGap, MaxGap);
                    if (p == null || world.IsWater(p.Value) || world.NearRail(p.Value, 6f))
                        continue;
                    var dir = (p.Value - at).normalized;
                    float score = Vector3.Dot(dir, heading) + Random.Range(-0.6f, 0.6f);
                    foreach (var c in _course)
                        if (Vector3.Distance(c, p.Value) < MinGap * 0.8f)
                            score -= 3f;            // don't double back over an earlier ring
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = p;
                    }
                }
                if (best == null)
                    break;
                heading = Vector3.Slerp(heading, (best.Value - at).normalized, 0.6f).normalized;
                at = best.Value;
                _course.Add(at);
            }
            ShowRings();
        }

        /// <summary>One frame. True when the player just went through the next checkpoint.</summary>
        public bool Tick(Vector3 player)
        {
            Pulse(_next, 1f);
            Pulse(_after, 0.6f);
            if (Finished)
                return false;
            var d = _course[Cleared] - player;
            d.y = 0f;
            if (d.magnitude > Radius)
                return false;
            Effects.Sparkle(_course[Cleared] + Vector3.up * 2f, Palette.Accent, 40, 5f);
            Cleared++;
            ShowRings();
            return true;
        }

        void ShowRings()
        {
            if (_next != null) Destroy(_next);
            if (_after != null) Destroy(_after);
            _next = _after = null;
            if (Cleared < _course.Count)
                _next = Ring(_course[Cleared], Materials.Emissive(Palette.Accent, 2.5f), true, Cleared == _course.Count - 1);
            if (Cleared + 1 < _course.Count)
                _after = Ring(_course[Cleared + 1], Materials.Emissive(Palette.Hex("6A6F7A"), 0.6f), false, false);
        }

        GameObject Ring(Vector3 at, Material mat, bool pillar, bool last)
        {
            var root = new GameObject("Checkpoint");
            root.transform.SetParent(transform, false);
            root.transform.position = at;
            // A hoop of 16 glowing blocks standing across the road, facing the player's approach.
            for (int i = 0; i < 16; i++)
            {
                float a = i / 16f * Mathf.PI * 2f;
                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(block.GetComponent<Collider>());
                block.transform.SetParent(root.transform, false);
                block.transform.localPosition = new Vector3(Mathf.Cos(a) * Radius, Radius * 0.75f + Mathf.Sin(a) * Radius * 0.75f, 0f);
                block.transform.localScale = Vector3.one * 1.1f;
                var r = block.GetComponent<MeshRenderer>();
                r.sharedMaterial = last && i % 2 == 0 ? Materials.Emissive(Palette.White, 2.5f) : mat;     // chequered finish
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (pillar)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(p.GetComponent<Collider>());
                p.transform.SetParent(root.transform, false);
                p.transform.localPosition = Vector3.up * 20f;
                p.transform.localScale = new Vector3(0.6f, 20f, 0.6f);
                var pr = p.GetComponent<MeshRenderer>();
                pr.sharedMaterial = mat;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return root;
        }

        void Pulse(GameObject ring, float strength)
        {
            if (ring == null)
                return;
            // Turn the hoop to face the camera-ish view of the road it sits on, and breathe.
            ring.transform.Rotate(0f, 30f * Time.deltaTime * strength, 0f);
            float s = 1f + Mathf.Sin(Time.time * 5f) * 0.04f * strength;
            ring.transform.localScale = Vector3.one * s;
        }

        /// <summary>Course positions after the current one (for the minimap).</summary>
        public IEnumerable<Vector3> Upcoming()
        {
            for (int i = Cleared; i < _course.Count && i < Cleared + 2; i++)
                yield return _course[i];
        }
    }
}
