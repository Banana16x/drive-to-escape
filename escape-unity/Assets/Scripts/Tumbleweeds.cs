using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Tumbleweeds out in the desert: balls of dry twigs bowling along on the wind, across the roads and
    /// the sand. Drive through one and it bursts into twigs (a few points and a tick on the combo); a
    /// police car bursts them too. They only exist near the player, and only in the desert.
    /// </summary>
    public class Tumbleweeds : MonoBehaviour
    {
        public const int Max = 7, Bonus = 10;
        const float SpawnEvery = 1.3f, FarAway = 120f, Lifetime = 28f;

        class Weed
        {
            public Transform T;
            public float Radius, Speed, Age, Phase;
        }

        World _world;
        readonly List<Weed> _weeds = new();
        Vector3 _wind = Vector3.right;
        float _spawn;

        public int Count => _weeds.Count;
        public int Smashes { get; private set; }
        /// <summary>The way they are all rolling this run.</summary>
        public Vector3 Wind => _wind;

        /// <summary>The player has driven through one (where).</summary>
        public event System.Action<Vector3> Smashed;

        public void Init(World world)
        {
            _world = world;
            _wind = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
        }

        /// <summary>Open desert: somewhere a tumbleweed can be.</summary>
        bool Open(Vector3 p) => _world.DistrictAt(p) == District.Desert && !_world.IsWater(p, 1f) && !World.IsBlocked(p, 1.2f);

        /// <summary>For tests: one appears right here, rolling with the wind.</summary>
        public void DebugSpawnAt(Vector3 at) => Add(at);

        void Add(Vector3 at)
        {
            float radius = Random.Range(0.9f, 1.5f);
            var root = new GameObject("Tumbleweed").transform;
            root.SetParent(transform, false);
            root.position = new Vector3(at.x, radius, at.z);
            // A ball of twigs: thin sticks through the middle at every angle, round a pale core.
            var twig = Materials.For(Palette.Hex("B89A5E"));
            var dark = Materials.For(Palette.Hex("8C7242"));
            Part(root, PrimitiveType.Sphere, Vector3.one * radius * 1.25f, Quaternion.identity, Materials.For(Palette.Hex("C9AE74")));
            for (int i = 0; i < 9; i++)
                Part(root, PrimitiveType.Cube, new Vector3(0.09f, 0.09f, radius * 2.1f), Random.rotation, i % 2 == 0 ? twig : dark);
            _weeds.Add(new Weed { T = root, Radius = radius, Speed = Random.Range(5f, 9f), Phase = Random.Range(0f, 6f) });
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 size, Quaternion rot, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        void Burst(int i, bool twigs)
        {
            var w = _weeds[i];
            if (twigs)
            {
                Effects.Debris(w.T.position, Palette.Hex("B89A5E"), 10, _wind * 3f + Vector3.up * 4f);
                Effects.Dust(w.T.position, Vector3.up);
                Sound.Play(Sfx.Pop, w.T.position, 0.5f, 0.7f);
            }
            Destroy(w.T.gameObject);
            _weeds.RemoveAt(i);
        }

        static bool Touching(Vector3 weed, float radius, Vector3 car, float reach)
        {
            float dx = weed.x - car.x, dz = weed.z - car.z, r = radius + reach;
            return dx * dx + dz * dz < r * r;
        }

        public void Tick(float dt, PlayerCar car, Vector3 player, IReadOnlyList<PoliceCar> police)
        {
            // New ones blow in from upwind, off to either side of where the player is - but only out in the desert.
            if ((_spawn -= dt) <= 0f)
            {
                _spawn = SpawnEvery;
                if (_weeds.Count < Max && _world.DistrictAt(player) == District.Desert)
                {
                    var side = Vector3.Cross(Vector3.up, _wind);
                    var at = player - _wind * Random.Range(35f, 75f) + side * Random.Range(-50f, 50f);
                    if (Open(at))
                        Add(at);
                }
            }
            for (int i = _weeds.Count - 1; i >= 0; i--)
            {
                var w = _weeds[i];
                w.Age += dt;
                // Rolling and bouncing along on the wind.
                var p = w.T.position + _wind * (w.Speed * dt);
                p.y = w.Radius + Mathf.Abs(Mathf.Sin(w.Age * 3.2f + w.Phase)) * 0.7f;
                w.T.position = p;
                w.T.Rotate(Vector3.Cross(Vector3.up, _wind), w.Speed / w.Radius * Mathf.Rad2Deg * dt, Space.World);
                var ground = new Vector3(p.x, 0f, p.z);
                // Blown out of the desert, into something solid, or just too far off: gone.
                if (w.Age > Lifetime || !Open(ground) || (ground - new Vector3(player.x, 0f, player.z)).sqrMagnitude > FarAway * FarAway)
                {
                    Burst(i, false);
                    continue;
                }
                if (car != null && !car.Flying && !car.Hidden && car.Altitude < 1.5f && Touching(p, w.Radius, car.transform.position, 1.5f))
                {
                    Smashes++;
                    Burst(i, true);
                    Smashed?.Invoke(ground);
                    continue;
                }
                if (police != null)
                    foreach (var cop in police)
                        if (cop != null && !cop.Flies && Touching(p, w.Radius, cop.transform.position, 1.5f))
                        {
                            Burst(i, true);
                            break;
                        }
            }
        }
    }
}
