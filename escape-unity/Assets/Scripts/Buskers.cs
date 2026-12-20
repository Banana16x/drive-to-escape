using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Street performers downtown: a busker with a guitar, music notes floating up, and a
    /// little crowd watching. Come tearing through and everyone scatters, screaming.
    /// </summary>
    public class Buskers : MonoBehaviour
    {
        const int Count = 6, Crowd = 5;

        class Show
        {
            public Vector3 Centre;
            public VoxelPerson Busker;
            public readonly List<VoxelPerson> Watchers = new();
            public bool Scattered;
            public float Time;
        }

        readonly List<Show> _shows = new();
        /// <summary>Where the buskers and their crowds stand.</summary>
        public IEnumerable<Vector3> Positions { get { foreach (var s in _shows) yield return s.Centre; } }

        /// <summary>
        /// Placed from the map's seed (the same map always has them in the same places: other things are told to
        /// keep clear of them, and those must not move between two attempts at one daily).
        /// </summary>
        public void Init(World world, int seed)
        {
            var saved = Random.state;
            Random.InitState(seed ^ 0x0B05CE25);
            try
            {
                PlaceAll(world);
            }
            finally
            {
                Random.state = saved;
            }
        }

        void PlaceAll(World world)
        {
            for (int tries = 0; tries < 400 && _shows.Count < Count; tries++)
            {
                int bx = Random.Range(0, World.BlocksPerSide), by = Random.Range(0, World.BlocksPerSide);
                if (world.DistrictAt(World.BlockCenter(bx, by)) != District.Downtown)
                    continue;
                var road = World.TileCenter(new Vector2Int(bx * World.Block + Random.Range(1, 4), by * World.Block));
                var side = Random.value < 0.5f ? Vector3.forward : Vector3.back;
                var spot = road + side * 9.6f;
                if (world.TileAt(World.TileOf(road)) != Tile.Road || World.IsBlocked(spot, 2f) || world.IsWater(spot)
                    || _shows.Exists(s => Vector3.Distance(s.Centre, spot) < 60f))
                    continue;
                _shows.Add(Build(spot + Vector3.up * World.Curb, -side));
            }
        }

        Show Build(Vector3 at, Vector3 toRoad)
        {
            var show = new Show { Centre = at };
            show.Busker = Person(at, Quaternion.LookRotation(toRoad));
            show.Busker.Talking = true;
            // A guitar: body and neck held across the chest.
            var guitar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(guitar.GetComponent<Collider>());
            guitar.transform.SetParent(show.Busker.transform, false);
            guitar.transform.localPosition = new Vector3(0.05f, 0.95f, 0.25f);
            guitar.transform.localRotation = Quaternion.Euler(0f, 0f, 35f);
            guitar.transform.localScale = new Vector3(0.9f, 0.32f, 0.12f);
            guitar.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Hex("B0652A"));
            for (int i = 0; i < Crowd; i++)
            {
                float a = (-60f + i * 30f) * Mathf.Deg2Rad;
                var dir = Quaternion.LookRotation(toRoad) * new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                var pos = at + dir * 2.6f;
                var watcher = Person(pos, Quaternion.LookRotation(at - pos));
                show.Watchers.Add(watcher);
            }
            return show;
        }

        VoxelPerson Person(Vector3 at, Quaternion rot)
        {
            var go = new GameObject("StreetPerson");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(at, rot);
            var p = go.AddComponent<VoxelPerson>();
            var o = Pedestrian.RandomOutfit();
            p.Build(o.shirt, null, o.trousers, false, o.skin, o.hair, o.look);
            return p;
        }

        public void Tick(float dt, Vector3 player, float playerSpeed)
        {
            foreach (var show in _shows)
            {
                if (show.Busker == null)
                    continue;
                show.Time += dt;
                if (!show.Scattered)
                {
                    show.Busker.Animate(0f, dt);
                    foreach (var w in show.Watchers)
                        w.Animate(0f, dt);
                    if (Random.value < dt * 3f)
                        Effects.Sparkle(show.Centre + Vector3.up * 2f + Random.insideUnitSphere * 0.4f, Palette.Accent, 1, 0.5f, Vector3.up * 1.5f);   // music notes
                    var d = player - show.Centre;
                    d.y = 0f;
                    if (d.magnitude < 9f && playerSpeed > 6f)
                    {
                        show.Scattered = true;
                        show.Time = 0f;
                        Sound.Play(Sfx.Hurt, show.Centre, 0.5f, 1.6f);
                        foreach (var w in show.Watchers)
                            w.Panicking = true;
                        show.Busker.Panicking = true;
                    }
                    continue;
                }
                // Everyone runs off in all directions, then they're gone.
                Run(show.Busker, show.Centre, dt);
                foreach (var w in show.Watchers)
                    Run(w, show.Centre, dt);
                if (show.Time > 4f)
                {
                    Destroy(show.Busker.gameObject);
                    foreach (var w in show.Watchers)
                        Destroy(w.gameObject);
                    show.Busker = null;
                }
            }
        }

        static void Run(VoxelPerson p, Vector3 from, float dt)
        {
            var away = p.transform.position - from;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = Vector3.forward;
            away.Normalize();
            p.transform.position += away * 7f * dt;
            p.transform.rotation = Quaternion.LookRotation(away);
            p.Animate(7f, dt);
        }
    }
}
