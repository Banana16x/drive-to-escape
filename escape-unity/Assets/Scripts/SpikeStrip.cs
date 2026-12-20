using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A police spike strip laid across the road ahead of the player. Driving over it
    /// (not jumping or flying) pops the tyres: half a heart and a slow, sparking car
    /// for a few seconds. Police know where it is and aren't affected. One use only;
    /// it's pulled in after a while or when left far behind.
    /// </summary>
    public class SpikeStrip : MonoBehaviour
    {
        public static readonly List<SpikeStrip> All = new();
        const float Lifetime = 40f;
        const float HalfDepth = 0.45f;     // how far either side of the strip's line a tyre catches it

        Vector3 _a, _b;
        float _until;

        public static SpikeStrip Spawn(Vector3 center, Vector3 across, float length, Transform parent)
        {
            var go = new GameObject("SpikeStrip");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(center + Vector3.up * 0.02f, Quaternion.LookRotation(Vector3.Cross(Vector3.up, across)));
            var strip = go.AddComponent<SpikeStrip>();
            strip._a = center - across * length * 0.5f;
            strip._b = center + across * length * 0.5f;
            strip._until = Time.time + Lifetime;
            var model = VoxelArt.SpikeStrip(Mathf.RoundToInt(length / 0.2f));
            go.AddComponent<MeshFilter>().sharedMesh = model.mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = model.materials;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return strip;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>Is a car at p (of this half-width) over the strip?</summary>
        public bool Hits(Vector3 p, float halfWidth)
        {
            var ab = _b - _a;
            ab.y = 0f;
            var ap = p - _a;
            ap.y = 0f;
            float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / ab.sqrMagnitude);
            var closest = _a + ab * t;
            closest.y = p.y = 0f;
            return Vector3.Distance(p, closest) < HalfDepth + halfWidth;
        }

        /// <summary>Done its job: a burst of sparks and it's gone.</summary>
        public void Spend()
        {
            Effects.Sparkle(transform.position + Vector3.up * 0.3f, Palette.Accent, 16, 2f);
            Destroy(gameObject);
        }

        /// <summary>Removes strips that are old or far from p.</summary>
        public static void Tidy(Vector3 p, float maxDistance)
        {
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var s = All[i];
                if (Time.time > s._until || Vector3.Distance(s.transform.position, p) > maxDistance)
                    Destroy(s.gameObject);
            }
        }
    }
}
