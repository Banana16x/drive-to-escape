using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// After dark, police searchlights on downtown rooftops sweep pools of light across the
    /// streets. Drive through one and the police know exactly where you are (and the heat goes
    /// up while you're in it). Stay in the shadows. Off in daylight.
    /// </summary>
    public class Searchlights : MonoBehaviour
    {
        const int Count = 5;
        public const float SpotRadius = 5.5f;
        const float Reach = 26f;

        class Lamp
        {
            public Vector3 Head;
            public Transform Beam, Pool;
            public Light Light;
            public float Phase, Speed;
            public Vector3 Spot;
        }

        readonly List<Lamp> _lamps = new();
        float _on;                         // 0..1 fade with nightfall

        public int LampCount => _lamps.Count;
        public IEnumerable<Vector3> Spots { get { foreach (var l in _lamps) yield return l.Spot; } }

        public void Init(World world)
        {
            var beamMat = Materials.Glow(new Color(1f, 0.97f, 0.8f, 0.10f));
            var poolMat = Materials.Glow(new Color(1f, 0.97f, 0.75f, 0.35f));
            for (int tries = 0; tries < 300 && _lamps.Count < Count; tries++)
            {
                int bx = Random.Range(0, World.BlocksPerSide), by = Random.Range(0, World.BlocksPerSide);
                var c = World.BlockCenter(bx, by);
                if (world.DistrictAt(c) != District.Downtown || _lamps.Exists(l => Vector3.Distance(Flat(l.Head), Flat(c)) < 90f))
                    continue;
                // Find a rooftop: drop a ray onto the block and only take a tall building.
                var probe = c + new Vector3(Random.Range(-8f, 8f), 120f, Random.Range(-8f, 8f));
                if (!Physics.Raycast(probe, Vector3.down, out var hit, 200f, 1 << 0, QueryTriggerInteraction.Ignore) || hit.point.y < 9f)
                    continue;
                // The collider is just the building's bounding box: find the real roof under the probe, and only take flat ones.
                if (RoofAt(hit.collider, hit.point) is not { } roof || roof < 9f)
                    continue;
                _lamps.Add(Build(new Vector3(hit.point.x, roof, hit.point.z), beamMat, poolMat));
            }
        }

        /// <summary>Height of a flat roof at p (from the building's mesh), or null if it's sloped or cluttered there.</summary>
        static float? RoofAt(Collider col, Vector3 p)
        {
            var mf = col.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
                return null;
            var t = col.transform;
            float near = float.MinValue, around = float.MinValue;
            foreach (var v in mf.sharedMesh.vertices)
            {
                var w = t.TransformPoint(v);
                float dx = w.x - p.x, dz = w.z - p.z, d2 = dx * dx + dz * dz;
                if (d2 < 9f) around = Mathf.Max(around, w.y);
                if (d2 < 2.25f) near = Mathf.Max(near, w.y);
            }
            if (near == float.MinValue || around - near > 0.6f)
                return null;                                    // a pitched roof, an antenna or a parapet edge: try elsewhere
            return near;
        }

        Lamp Build(Vector3 roof, Material beamMat, Material poolMat)
        {
            var lamp = new Lamp { Head = roof + Vector3.up * 2.6f, Phase = Random.Range(0f, 10f), Speed = Random.Range(0.25f, 0.4f) };
            var mast = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(mast.GetComponent<Collider>());
            mast.transform.SetParent(transform, false);
            mast.transform.position = roof + Vector3.up * 1.2f;
            mast.transform.localScale = new Vector3(0.4f, 2.4f, 0.4f);
            mast.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Steel);
            var head = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(head.GetComponent<Collider>());
            head.transform.SetParent(transform, false);
            head.transform.position = lamp.Head;
            head.transform.localScale = new Vector3(1.1f, 0.4f, 1.1f);
            head.GetComponent<MeshRenderer>().sharedMaterial = Materials.Emissive(Palette.White, 2f);

            var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(beam.GetComponent<Collider>());
            beam.transform.SetParent(transform, false);
            var br = beam.GetComponent<MeshRenderer>();
            br.sharedMaterial = beamMat;
            br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lamp.Beam = beam.transform;

            var pool = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pool.GetComponent<Collider>());
            pool.transform.SetParent(transform, false);
            pool.transform.localScale = new Vector3(SpotRadius * 2f, 0.02f, SpotRadius * 2f);
            var pr = pool.GetComponent<MeshRenderer>();
            pr.sharedMaterial = poolMat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lamp.Pool = pool.transform;

            lamp.Light = new GameObject("Searchlight").AddComponent<Light>();
            lamp.Light.transform.SetParent(transform, false);
            lamp.Light.type = LightType.Spot;
            lamp.Light.color = new Color(1f, 0.96f, 0.82f);
            lamp.Light.range = 80f;
            lamp.Light.spotAngle = 14f;
            lamp.Light.shadows = LightShadows.None;
            return lamp;
        }

        /// <summary>Is p inside a lit pool right now?</summary>
        public bool Contains(Vector3 p)
        {
            if (_on < 0.8f)
                return false;
            foreach (var l in _lamps)
                if (Vector3.Distance(Flat(p), l.Spot) < SpotRadius)
                    return true;
            return false;
        }

        /// <summary>Sweeps the beams every frame (also on the game-over screen), fading with the night.</summary>
        void Update()
        {
            float dt = Time.deltaTime;
            _on = Mathf.MoveTowards(_on, DayNight.Night > 0.5f ? 1f : 0f, dt * 0.5f);
            foreach (var l in _lamps)
            {
                bool show = _on > 0.01f;
                l.Beam.gameObject.SetActive(show);
                l.Pool.gameObject.SetActive(show);
                l.Light.enabled = show;
                if (!show)
                    continue;
                // A slow figure-eight over the streets around the building.
                float t = Time.time * l.Speed + l.Phase;
                var foot = new Vector3(l.Head.x, 0f, l.Head.z);
                l.Spot = foot + new Vector3(Mathf.Sin(t) * Reach, 0f, Mathf.Sin(t * 2f) * Reach * 0.6f);
                l.Pool.position = l.Spot + Vector3.up * (World.Curb + 0.04f);   // above pavements and plazas too
                var toSpot = l.Spot - l.Head;
                l.Beam.position = l.Head + toSpot * 0.5f;
                l.Beam.rotation = Quaternion.FromToRotation(Vector3.up, toSpot);
                l.Beam.localScale = new Vector3(2.2f * _on, toSpot.magnitude * 0.5f, 2.2f * _on);
                l.Light.transform.SetPositionAndRotation(l.Head, Quaternion.LookRotation(toSpot));
                l.Light.intensity = 30f * _on;
            }
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
