using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Flocks of pigeons pecking about in the parks. Drive (or run) into one and the
    /// whole flock bursts up into the sky with a clatter of wings. Pure city life.
    /// </summary>
    public class Pigeons : MonoBehaviour
    {
        const int Flocks = 8, PerFlock = 9;
        const float ScareRadius = 9f;

        class Bird
        {
            public Transform T;
            public Vector3 Vel;
            public float Phase, BaseY;
        }

        class Flock
        {
            public Vector3 Centre;
            public readonly List<Bird> Birds = new();
            public bool Flying;
            public float FlyTime;
        }

        readonly List<Flock> _flocks = new();

        /// <summary>keepClear: things in the parks that a flock must not stand on (they have no walls for it to see).</summary>
        public void Init(World world, IEnumerable<Vector3> keepClear = null)
        {
            var keep = new List<Vector3>();
            if (keepClear != null)
                keep.AddRange(keepClear);
            var parks = world.ParkSpots();
            for (int i = parks.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (parks[i], parks[j]) = (parks[j], parks[i]);
            }
            var grey = Materials.For(Palette.Hex("7C8290"));
            var neck = Materials.For(Palette.Hex("5E8A7E"));
            foreach (var park in parks)
            {
                if (_flocks.Count >= Flocks)
                    break;
                // A path in the park, off-centre so it's away from parked aircraft.
                var c = park + new Vector3(Random.Range(-14f, 14f), 0f, Random.Range(-14f, 14f));
                if (World.IsBlocked(c, 2f) || keep.Exists(k => new Vector2(c.x - k.x, c.z - k.z).magnitude < 10.5f))
                    continue;
                var flock = new Flock { Centre = c };
                for (int b = 0; b < PerFlock; b++)
                {
                    var bird = new GameObject("Pigeon").transform;
                    bird.SetParent(transform, false);
                    bird.position = c + new Vector3(Random.Range(-2.5f, 2.5f), 0.15f, Random.Range(-2.5f, 2.5f));
                    bird.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    Part(bird, new Vector3(0f, 0.12f, 0f), new Vector3(0.22f, 0.18f, 0.34f), grey);
                    Part(bird, new Vector3(0f, 0.25f, 0.14f), new Vector3(0.13f, 0.13f, 0.13f), neck);
                    flock.Birds.Add(new Bird { T = bird, Phase = Random.Range(0f, 6f), BaseY = bird.position.y });
                }
                _flocks.Add(flock);
            }
            AddSeagulls(world);
        }

        /// <summary>Seagulls: a few bigger white flocks on the roads along the waterfront.</summary>
        void AddSeagulls(World world)
        {
            var white = Materials.For(Palette.Hex("F2F2F2"));
            var wing = Materials.For(Palette.Hex("A8AEB8"));
            var beak = Materials.For(Palette.Hex("F2B830"));
            int made = 0;
            for (int tries = 0; tries < 300 && made < 5; tries++)
            {
                var p = world.RandomRoadPositionNear(world.SpawnPosition, 50f, 900f);
                if (p == null || world.IsWater(p.Value) || world.IsBridge(World.TileOf(p.Value)))
                    continue;
                bool shore = false;
                foreach (var dir in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                    if (world.IsWater(p.Value + dir * 14f))
                        shore = true;
                if (!shore || _flocks.Exists(f => Vector3.Distance(f.Centre, p.Value) < 120f))
                    continue;
                var flock = new Flock { Centre = p.Value };
                for (int b = 0; b < PerFlock; b++)
                {
                    var bird = new GameObject("Seagull").transform;
                    bird.SetParent(transform, false);
                    bird.position = p.Value + new Vector3(Random.Range(-3f, 3f), 0.1f, Random.Range(-3f, 3f));
                    bird.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    Part(bird, new Vector3(0f, 0.16f, 0f), new Vector3(0.26f, 0.22f, 0.44f), white);
                    Part(bird, new Vector3(0f, 0.22f, -0.02f), new Vector3(0.34f, 0.06f, 0.3f), wing);
                    Part(bird, new Vector3(0f, 0.3f, 0.2f), new Vector3(0.15f, 0.15f, 0.15f), white);
                    Part(bird, new Vector3(0f, 0.29f, 0.32f), new Vector3(0.06f, 0.05f, 0.12f), beak);
                    flock.Birds.Add(new Bird { T = bird, Phase = Random.Range(0f, 6f), BaseY = bird.position.y });
                }
                _flocks.Add(flock);
                made++;
            }
        }

        static void Part(Transform parent, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void Tick(float dt, Vector3 player)
        {
            for (int f = _flocks.Count - 1; f >= 0; f--)
            {
                var flock = _flocks[f];
                if (!flock.Flying)
                {
                    var d = player - flock.Centre;
                    d.y = 0f;
                    if (d.magnitude < ScareRadius)
                    {
                        flock.Flying = true;
                        foreach (var b in flock.Birds)
                        {
                            var away = b.T.position - player;
                            away.y = 0f;
                            b.Vel = away.normalized * Random.Range(5f, 9f) + Vector3.up * Random.Range(7f, 11f);
                            b.T.rotation = Quaternion.LookRotation(new Vector3(b.Vel.x, 0f, b.Vel.z));
                        }
                        Sound.Play(Sfx.Whoosh, flock.Centre, 0.8f, 2.4f);
                        Effects.Sparkle(flock.Centre + Vector3.up, Palette.White, 12, 2f);
                    }
                    else
                    {
                        // Pecking: little hops and head bobs.
                        foreach (var b in flock.Birds)
                        {
                            b.Phase += dt * 6f;
                            var p = b.T.position;
                            p.y = b.BaseY + Mathf.Max(0f, Mathf.Sin(b.Phase)) * 0.05f;
                            b.T.position = p;
                        }
                    }
                    continue;
                }
                flock.FlyTime += dt;
                foreach (var b in flock.Birds)
                {
                    b.Vel += Vector3.up * 2f * dt;
                    b.T.position += b.Vel * dt;
                    b.T.localScale = new Vector3(1f + Mathf.Abs(Mathf.Sin(Time.time * 30f + b.Phase)) * 0.8f, 1f, 1f);   // flapping
                }
                if (flock.FlyTime > 4f)
                {
                    foreach (var b in flock.Birds)
                        Destroy(b.T.gameObject);
                    _flocks.RemoveAt(f);
                }
            }
        }
    }
}
