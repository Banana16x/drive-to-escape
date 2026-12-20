using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Old water towers on stilts at the edge of the farm fields. Plough into the legs and
    /// the whole thing topples over onto the road and bursts: +150, and the road is left
    /// flooded for a while - police cars that hit the water aquaplane and spin out.
    /// </summary>
    public class WaterTowers : MonoBehaviour
    {
        const int Wanted = 6;
        const float FallTime = 0.9f;

        class Tower
        {
            public Transform T;
            public Vector3 ToRoad;           // the way it falls
            public float Fall = -1f;         // -1 standing, then 0..FallTime toppling
            public Quaternion From;
            public Vector3 Base;
            public bool Down;
        }

        readonly List<Tower> _towers = new();
        static readonly Color Wood = Palette.Hex("8A5A34"), Tank = Palette.Hex("9AA3AE"), Roof = Palette.Hex("B0483C");

        public void Init(World world)
        {
            for (int tries = 0; tries < 400 && _towers.Count < Wanted; tries++)
            {
                int bx = Random.Range(0, World.BlocksPerSide), by = Random.Range(0, World.BlocksPerSide);
                if (world.DistrictAt(World.BlockCenter(bx, by)) != District.Farm)
                    continue;
                var road = World.TileCenter(new Vector2Int(bx * World.Block + Random.Range(1, 4), by * World.Block));
                var side = Random.value < 0.5f ? Vector3.forward : Vector3.back;
                var spot = road + side * 13f;
                if (world.DistrictAt(spot) != District.Farm || world.TileAt(World.TileOf(road)) != Tile.Road || world.IsBridge(World.TileOf(road)) || World.IsBlocked(spot, 3f)
                    || world.IsWater(spot) || world.NearRail(spot, 8f) || _towers.Exists(t => Vector3.Distance(t.T.position, spot) < 80f))
                    continue;
                _towers.Add(Build(new Vector3(spot.x, 0.05f, spot.z), -side));
            }
        }

        /// <summary>
        /// Takes down (before the run starts) any tower standing within radius of one of these spots. The towers are
        /// put up at random, before the things that are placed from the map seed - which must not move for them - so
        /// it is the tower that gives way.
        /// </summary>
        public int RemoveNear(IEnumerable<Vector3> spots, float radius)
        {
            int removed = 0;
            if (spots == null)
                return 0;
            foreach (var spot in spots)
                for (int i = _towers.Count - 1; i >= 0; i--)
                {
                    var p = _towers[i].T.position;
                    if (new Vector2(p.x - spot.x, p.z - spot.z).sqrMagnitude > radius * radius)
                        continue;
                    Destroy(_towers[i].T.gameObject);
                    _towers.RemoveAt(i);
                    removed++;
                }
            return removed;
        }

        public int Count => _towers.Count;

        Tower Build(Vector3 at, Vector3 toRoad)
        {
            var root = new GameObject("WaterTower").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(at, Quaternion.LookRotation(toRoad));
            // Four splayed wooden legs with a cross brace.
            foreach (var (x, z) in new[] { (-1.4f, -1.4f), (1.4f, -1.4f), (-1.4f, 1.4f), (1.4f, 1.4f) })
                Part(root, PrimitiveType.Cube, new Vector3(x, 3.5f, z), new Vector3(0.3f, 7f, 0.3f), Wood);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 3.5f, -1.4f), new Vector3(2.8f, 0.2f, 0.2f), Wood);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 3.5f, 1.4f), new Vector3(2.8f, 0.2f, 0.2f), Wood);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 7.1f, 0f), new Vector3(3.6f, 0.25f, 3.6f), Wood);   // platform
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 8.8f, 0f), new Vector3(3.2f, 1.6f, 3.2f), Tank);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 10.5f, 0f), new Vector3(2.4f, 0.25f, 2.4f), Roof);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 10.9f, 0f), new Vector3(1.2f, 0.25f, 1.2f), Roof);
            return new Tower { T = root, ToRoad = toRoad };
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
        }

        /// <summary>One frame: returns how many towers the car has just knocked over.</summary>
        public int Tick(PlayerCar car, float dt)
        {
            int hit = 0;
            foreach (var t in _towers)
            {
                if (t.Down || t.T == null)
                    continue;
                if (t.Fall >= 0f)
                {
                    // Topples outward, slow at first then crashing down.
                    t.Fall += dt;
                    float k = Mathf.Clamp01(t.Fall / FallTime);
                    // It tips over its road-side feet (not its middle), so it ends up lying on the road, not sunk into it.
                    var turn = Quaternion.AngleAxis(88f * k * k, Vector3.Cross(Vector3.up, t.ToRoad));
                    var pivot = t.Base + t.ToRoad * 1.4f;
                    t.T.SetPositionAndRotation(pivot + turn * (t.Base - pivot), turn * t.From);
                    if (k >= 1f)
                        Burst(t);
                    continue;
                }
                if (car == null || car.Flying || car.Hopping || car.Hidden || car.Speed < 8f)
                    continue;
                var d = t.T.position - car.transform.position;
                d.y = 0f;
                if (d.magnitude > 3.2f)
                    continue;
                t.Fall = 0f;
                t.From = t.T.rotation;
                t.Base = t.T.position;
                Effects.Debris(t.T.position + Vector3.up * 2f, Wood, 14, car.Velocity * 0.4f + Vector3.up * 4f);
                Sound.Play(Sfx.ImpactHeavy, t.T.position, 1f, 0.6f);
                hit++;
            }
            return hit;
        }

        void Burst(Tower t)
        {
            t.Down = true;
            var tank = t.T.TransformPoint(0f, 8.8f, 0f);
            tank.y = 0f;
            Effects.Splash(tank, 2.5f);
            Effects.Debris(tank + Vector3.up, Tank, 18, Vector3.up * 6f);
            Effects.Sparkle(tank + Vector3.up, Palette.Hex("6FB8F2"), 40, 4f, Vector3.up * 4f);
            Sound.Play(Sfx.Splash, tank, 1f, 0.7f);
            Sound.Play(Sfx.ImpactHeavy, tank, 0.9f, 0.5f);
            // The water floods the road both ways from where the tank landed.
            var along = Vector3.Cross(Vector3.up, t.ToRoad);
            for (int i = -2; i <= 2; i++)
                Hazards.Add(tank + t.ToRoad * 2f + along * i * 3.6f, HazardType.Water, 30f);
            Pedestrian.Scare(tank, 14f);
        }
    }
}
