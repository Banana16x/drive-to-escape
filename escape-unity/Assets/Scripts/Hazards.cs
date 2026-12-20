using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    // (Spill: oil from a knocked-over drum. Like Oil for the police, but it has no grip for the player either.)
    // (Mud: churned ground by a farm gate. Little grip and a low top speed for the player; the police crawl.)
    public enum HazardType { None, Ice, Fire, Oil, Water, Spill, Mud, Cement }

    /// <summary>
    /// Patches of ice and fire left on the road by the Frostbite and Hellfire cars.
    /// Pursuers that drive over ice lose grip and spin out; fire burns them. Lives
    /// on the run's Effects object, so a new run starts clean.
    /// </summary>
    public class Hazards : MonoBehaviour
    {
        public const float Radius = 2.4f;

        struct Patch
        {
            public Vector3 Pos;
            public float Until;
            public HazardType Type;
            public GameObject Visual;
        }

        static Hazards _instance;
        readonly List<Patch> _patches = new();
        static Material _iceMat, _fireMat, _oilMat, _waterMat, _mudMat, _cementMat;

        public static void ResetCache() => _iceMat = _fireMat = _oilMat = _waterMat = _mudMat = _cementMat = null;

        static Hazards Instance
        {
            get
            {
                // (While a new run is being built the last run's hazards are still there, waiting to be destroyed at the
                // end of the frame: anything laid down now - mud by the farm gates - must go to the NEW run's.)
                if (Effects.Instance != null && (_instance == null || _instance.gameObject != Effects.Instance.gameObject))
                    _instance = Effects.Instance.gameObject.TryGetComponent<Hazards>(out var mine) ? mine : Effects.Instance.gameObject.AddComponent<Hazards>();
                return _instance;
            }
        }

        public static void Add(Vector3 pos, HazardType type, float lifetime)
        {
            var h = Instance;
            if (h == null)
                return;
            pos.y = 0f;
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(visual.GetComponent<Collider>());
            visual.name = type + "Patch";
            visual.transform.SetParent(h.transform, false);
            visual.transform.SetPositionAndRotation(pos + Vector3.up * 0.03f, Quaternion.Euler(0f, Random.Range(0f, 90f), 0f));
            visual.transform.localScale = new Vector3(Radius * 1.6f, 0.04f, Radius * 1.6f);
            var r = visual.GetComponent<MeshRenderer>();
            r.sharedMaterial = type switch
            {
                HazardType.Ice => _iceMat ??= Materials.Glow(Palette.Ice),
                HazardType.Oil or HazardType.Spill => _oilMat ??= Materials.For(Palette.Hex("15161C")),   // a black oil puddle
                HazardType.Mud => _mudMat ??= Materials.For(Palette.Hex("5A4028")),
                HazardType.Cement => _cementMat ??= Materials.For(Palette.Hex("9AA0A6")),      // wet cement out of a mixer: a grey slab
                HazardType.Water => _waterMat ??= Materials.Glow(new Color(0.35f, 0.65f, 1f, 0.6f)),   // a flood from a burst water tower
                _ => _fireMat ??= Materials.Glow(new Color(1f, 0.45f, 0.1f, 0.55f)),
            };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (type == HazardType.Mud)
                r.enabled = false;                       // (MudPatches draws its own mud, to the shape of the patch)
            h._patches.Add(new Patch { Pos = pos, Until = Time.time + lifetime, Type = type, Visual = visual });
        }

        /// <summary>What a car standing at p is driving through.</summary>
        public static HazardType At(Vector3 p)
        {
            if (_instance == null)
                return HazardType.None;
            // Mud never goes away, so it must not hide what is laid over it: fire, ice or oil on a mud patch wins.
            var found = HazardType.None;
            foreach (var patch in _instance._patches)
            {
                float dx = patch.Pos.x - p.x, dz = patch.Pos.z - p.z;
                if (dx * dx + dz * dz >= Radius * Radius)
                    continue;
                if (patch.Type != HazardType.Mud)
                    return patch.Type;
                found = HazardType.Mud;
            }
            return found;
        }

        void Update()
        {
            float now = Time.time;
            for (int i = _patches.Count - 1; i >= 0; i--)
            {
                var patch = _patches[i];
                float left = patch.Until - now;
                if (left <= 0f)
                {
                    Destroy(patch.Visual);
                    _patches.RemoveAt(i);
                    continue;
                }
                // Shrink away over the last second.
                float s = Mathf.Clamp01(left) * Radius * 1.6f;
                patch.Visual.transform.localScale = new Vector3(s, 0.04f, s);
                if (patch.Type == HazardType.Fire && Random.value < 0.6f)
                    Effects.Fire(patch.Pos + new Vector3(Random.Range(-1.5f, 1.5f), 0.2f, Random.Range(-1.5f, 1.5f)), Vector3.zero);
                else if (patch.Type == HazardType.Ice && Random.value < 0.05f)
                    Effects.Sparkle(patch.Pos + Vector3.up * 0.3f, Palette.IceCrystal, 1, 0.5f);
                else if (patch.Type == HazardType.Water && Random.value < 0.04f)
                    Effects.Sparkle(patch.Pos + Vector3.up * 0.2f, Palette.Hex("A8D8FF"), 1, 1.5f);
            }
        }

        void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }
    }
}
