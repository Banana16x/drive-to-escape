using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// December only: the city dresses up. A huge decorated tree with a glowing star in a
    /// park near the start, strings of coloured bulbs across the streets that twinkle,
    /// and gift boxes scattered around town - drive or walk into one for cash.
    /// </summary>
    public class Holiday : MonoBehaviour
    {
        /// <summary>Where the big tree stands (it has no collider: other park things must keep clear of it themselves).</summary>
        public Vector3? TreePosition { get; private set; }

        public const int Gifts = 12, GiftCash = 100;
        const int Strings = 26;

        public static bool Season => System.DateTime.Now.Month == 12;

        public event System.Action<Vector3> GiftFound;

        readonly List<Transform> _gifts = new();
        readonly List<Material> _bulbs = new();
        static readonly Color[] BulbColours = { Palette.Hex("FF3B3B"), Palette.Hex("3BFF6B"), Palette.Hex("FFD23B"), Palette.Hex("3BB8FF"), Palette.Hex("FF5AD9") };

        public IEnumerable<Transform> GiftBoxes => _gifts;

        public void Init(World world, int giftsAlreadyFound)
        {
            foreach (var c in BulbColours)
            {
                var m = new Material(Materials.Emissive(c, 2.5f)) { name = "Bulb" };
                _bulbs.Add(m);
            }
            var parks = world.ParkSpots();
            if (parks.Count > 0)
            {
                parks.Sort((a, b) => Vector3.Distance(a, world.SpawnPosition).CompareTo(Vector3.Distance(b, world.SpawnPosition)));
                TreePosition = parks[0] + new Vector3(13f, 0f, 13f);   // a corner of the park: the middle is where a helicopter parks
                Tree(TreePosition.Value);
            }
            // Bulb strings hung across straight streets.
            for (int i = 0, tries = 0; i < Strings && tries < 400; tries++)
            {
                var road = world.RandomRoadPositionNear(world.SpawnPosition, 20f, 700f);
                if (road == null)
                    continue;
                var t = World.TileOf(road.Value);
                bool alongX = t.y % World.Block == 0, alongZ = t.x % World.Block == 0;
                if (alongX == alongZ || world.IsBridge(t) || world.IsWater(road.Value) || world.NearRail(road.Value, 8f))
                    continue;
                StringAcross(road.Value, alongX ? Vector3.forward : Vector3.right);
                i++;
            }
            for (int i = giftsAlreadyFound, tries = 0; i < Gifts && tries < 300; tries++)
            {
                var p = world.RandomRoadPositionNear(world.SpawnPosition, 30f, 650f);
                if (p == null || world.IsWater(p.Value) || World.IsBlocked(p.Value, 1f) || _gifts.Exists(g => Vector3.Distance(g.position, p.Value) < 60f))
                    continue;
                _gifts.Add(Gift(p.Value + new Vector3(Random.Range(-4f, 4f), 0f, Random.Range(-4f, 4f))));
                i++;
            }
        }

        void OnDestroy()
        {
            foreach (var m in _bulbs)
                if (m != null)
                    Destroy(m);
        }

        void Tree(Vector3 at)
        {
            var root = new GameObject("HolidayTree").transform;
            root.SetParent(transform, false);
            root.position = at + Vector3.up * 0.05f;
            var green = Palette.Hex("1F7A3A");
            Box(root, new Vector3(0f, 1f, 0f), new Vector3(1.4f, 2f, 1.4f), Palette.Hex("6A4426"), null);        // trunk
            for (int layer = 0; layer < 6; layer++)
            {
                float w = 10f - layer * 1.6f, y = 2.4f + layer * 2.1f;
                Box(root, new Vector3(0f, y, 0f), new Vector3(w, 2.2f, w), green, null);
                // Baubles round the edge of each tier.
                for (int k = 0; k < 8; k++)
                {
                    float a = (k + layer * 0.5f) / 8f * Mathf.PI * 2f;
                    Box(root, new Vector3(Mathf.Cos(a) * w * 0.52f, y - 0.6f, Mathf.Sin(a) * w * 0.52f), Vector3.one * 0.6f, Color.white, _bulbs[(k + layer) % _bulbs.Count]);
                }
            }
            Box(root, new Vector3(0f, 15.6f, 0f), new Vector3(1.6f, 1.6f, 0.4f), Color.white, Materials.Emissive(Palette.Hex("FFD23B"), 4f)).localRotation = Quaternion.Euler(0f, 0f, 45f);
            var light = new GameObject("TreeLight").AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.localPosition = Vector3.up * 8f;
            light.type = LightType.Point;
            light.range = 22f;
            light.intensity = 3f;
            light.color = Palette.Hex("FFE6A0");
            light.shadows = LightShadows.None;
        }

        void StringAcross(Vector3 centre, Vector3 across)
        {
            var root = new GameObject("BulbString").transform;
            root.SetParent(transform, false);
            root.position = centre;
            const int bulbs = 13;
            for (int i = 0; i < bulbs; i++)
            {
                float u = i / (bulbs - 1f) * 2f - 1f;                  // -1..1 across the road
                float sag = (1f - u * u) * 1.2f;
                var p = across * u * 8.4f + Vector3.up * (6.5f - sag);
                Box(root, p, Vector3.one * 0.35f, Color.white, _bulbs[i % _bulbs.Count]);
            }
        }

        Transform Gift(Vector3 at)
        {
            var root = new GameObject("Gift").transform;
            root.SetParent(transform, false);
            root.position = at + Vector3.up * 0.1f;
            var wrap = BulbColours[Random.Range(0, BulbColours.Length)];
            Box(root, new Vector3(0f, 0.55f, 0f), new Vector3(1.1f, 1.1f, 1.1f), wrap, null);
            Box(root, new Vector3(0f, 0.55f, 0f), new Vector3(1.15f, 1.15f, 0.25f), Palette.Hex("FFD23B"), null);   // ribbon
            Box(root, new Vector3(0f, 0.55f, 0f), new Vector3(0.25f, 1.15f, 1.15f), Palette.Hex("FFD23B"), null);
            Box(root, new Vector3(0f, 1.25f, 0f), new Vector3(0.5f, 0.3f, 0.5f), Palette.Hex("FFD23B"), null);        // bow
            return root;
        }

        static Transform Box(Transform parent, Vector3 pos, Vector3 size, Color c, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat != null ? mat : Materials.For(c);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        public void Tick(Vector3 player, bool airborne)
        {
            // Twinkle: each bulb colour pulses on its own beat.
            for (int i = 0; i < _bulbs.Count; i++)
            {
                float k = 0.4f + 0.6f * Mathf.Clamp01(Mathf.Sin(Time.time * 2.2f + i * 1.3f) * 0.5f + 0.5f);
                _bulbs[i].SetColor("_EmissionColor", BulbColours[i].linear * (1f + 3f * k));
            }
            for (int i = _gifts.Count - 1; i >= 0; i--)
            {
                var g = _gifts[i];
                g.Rotate(0f, 60f * Time.deltaTime, 0f);
                var d = g.position - player;
                d.y = 0f;
                if (airborne || d.magnitude > 2.6f)
                    continue;
                Effects.Sparkle(g.position + Vector3.up, BulbColours[i % BulbColours.Length], 30, 3f);
                GiftFound?.Invoke(g.position);
                Destroy(g.gameObject);
                _gifts.RemoveAt(i);
            }
        }
    }
}
