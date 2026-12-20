using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Speed cameras on poles beside the long straights. Blast past one over 100 km/h and
    /// it flashes: you score your speed in points ("SPEED TRAP 212 KM/H"). Each camera
    /// remembers its best this run; the career best is saved.
    /// </summary>
    public class SpeedTraps : MonoBehaviour
    {
        const int Count = 10;
        const float MinKmh = 100f, LaneReach = 8.5f, Spacing = 220f;

        class Trap
        {
            public Vector3 Pos, Along;           // camera spot (road centre line) and the road direction
            public Light Flash;
            public float Cooldown, LastSide;
            public int Best;
        }

        readonly List<Trap> _traps = new();

        public IEnumerable<Vector3> Positions
        {
            get
            {
                foreach (var t in _traps)
                    yield return t.Pos;
            }
        }

        public void Init(World world, IEnumerable<Vector3> avoid)
        {
            var avoidList = new List<Vector3>(avoid);
            var spots = new List<(Vector3 c, Vector3 along)>();
            for (int by = 0; by < World.BlocksPerSide; by++)
            for (int bx = 0; bx < World.BlocksPerSide; bx++)
            {
                spots.Add((World.TileCenter(new Vector2Int(bx * World.Block + 3, by * World.Block)), Vector3.right));
                spots.Add((World.TileCenter(new Vector2Int(bx * World.Block, by * World.Block + 3)), Vector3.forward));
            }
            for (int i = spots.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (spots[i], spots[j]) = (spots[j], spots[i]);
            }
            foreach (var (c, along) in spots)
            {
                if (_traps.Count >= Count)
                    break;
                var tile = World.TileOf(c);
                if (world.TileAt(tile) != Tile.Road || world.IsBridge(tile) || world.IsWater(c) || world.NearRail(c, 10f)
                    || Vector3.Distance(c, world.SpawnPosition) < 60f)
                    continue;
                if (_traps.Exists(t => Vector3.Distance(t.Pos, c) < Spacing) || avoidList.Exists(a => Vector3.Distance(a, c) < 40f))
                    continue;
                var side = Vector3.Cross(Vector3.up, along);
                var pole = c + side * 8.6f;                     // on the pavement edge
                if (World.IsBlocked(pole, 0.6f) || world.IsWater(pole))
                    continue;
                _traps.Add(Build(c, along, pole));
            }
        }

        Trap Build(Vector3 c, Vector3 along, Vector3 pole)
        {
            var root = new GameObject("SpeedTrap").transform;
            root.SetParent(transform, false);
            root.position = pole + Vector3.up * World.Curb;
            root.rotation = Quaternion.LookRotation(-along);      // the lens looks back up the road
            Box(root, new Vector3(0f, 1.8f, 0f), new Vector3(0.22f, 3.6f, 0.22f), Palette.Hex("8A8F98"));
            Box(root, new Vector3(0f, 3.75f, 0f), new Vector3(0.7f, 0.6f, 1f), Palette.Hex("F2C230"));
            Box(root, new Vector3(0f, 3.75f, 0.52f), new Vector3(0.36f, 0.36f, 0.1f), Palette.Hex("1E1F24"));
            Box(root, new Vector3(0f, 2.9f, 0f), new Vector3(0.5f, 0.5f, 0.08f), Palette.White);     // the sign
            var flash = new GameObject("Flash").AddComponent<Light>();
            flash.transform.SetParent(root, false);
            flash.transform.localPosition = new Vector3(0f, 3.8f, 0.8f);
            flash.type = LightType.Point;
            flash.range = 18f;
            flash.color = Color.white;
            flash.intensity = 0f;
            flash.shadows = LightShadows.None;
            return new Trap { Pos = c, Along = along, Flash = flash, LastSide = 0f };
        }

        static void Box(Transform parent, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
        }

        /// <summary>
        /// One frame. Returns the speed (km/h) when the car has just flashed a camera, else 0.
        /// isBest is set when it beats that camera's best this run.
        /// </summary>
        public int Tick(PlayerCar car, float kmh, float dt, out bool isBest)
        {
            isBest = false;
            int fired = 0;
            foreach (var t in _traps)
            {
                t.Cooldown -= dt;
                if (t.Flash.intensity > 0f)
                    t.Flash.intensity = Mathf.Max(0f, t.Flash.intensity - dt * 120f);
                if (car == null || car.Flying)
                {
                    t.LastSide = 0f;
                    continue;
                }
                var d = car.transform.position - t.Pos;
                d.y = 0f;
                float side = Vector3.Dot(d, t.Along);
                float lateral = Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, t.Along)));
                bool crossed = t.LastSide != 0f && Mathf.Sign(side) != Mathf.Sign(t.LastSide) && Mathf.Abs(side) < 12f;
                t.LastSide = lateral < LaneReach && Mathf.Abs(side) < 30f ? side : 0f;
                if (!crossed || lateral > LaneReach || kmh < MinKmh || t.Cooldown > 0f)
                    continue;
                t.Cooldown = 3f;
                t.Flash.intensity = 40f;
                fired = Mathf.RoundToInt(kmh);
                if (fired > t.Best)
                {
                    isBest = t.Best > 0;
                    t.Best = fired;
                }
                Sound.Play(Sfx.Click, t.Pos, 1f, 1.8f);
            }
            return fired;
        }
    }
}
