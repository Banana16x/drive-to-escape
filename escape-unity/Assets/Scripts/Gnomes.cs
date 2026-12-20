using System;
using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Golden gnomes: 30 to find over your whole career. Each run hides a few on
    /// lawns, lots and parks (never on the road, never shown on the minimap); they
    /// glint now and then. Drive or walk into one to bag it.
    /// </summary>
    public class Gnomes : MonoBehaviour
    {
        public const int Total = 30, PerRun = 4, Reward = 250, MilestoneEvery = 10, MilestoneReward = 1000;
        const float PickupRadius = 2.6f;

        readonly List<Transform> _gnomes = new();

        /// <summary>A gnome was picked up (its position).</summary>
        public event Action<Vector3> Found;

        /// <summary>keepClear: places with no colliders that would hide a gnome inside them (the drive-in, the junkyard heaps), with a radius each.</summary>
        public void Init(World world, int alreadyFound, System.Collections.Generic.IEnumerable<(Vector3 at, float radius)> keepClear = null)
        {
            int count = Mathf.Min(PerRun, Total - alreadyFound);
            for (int tries = 0; tries < 400 && _gnomes.Count < count; tries++)
            {
                int bx = UnityEngine.Random.Range(0, World.BlocksPerSide), by = UnityEngine.Random.Range(0, World.BlocksPerSide);
                var d = world.DistrictAt(World.BlockCenter(bx, by));
                if (d is District.Water or District.Farm)
                    continue;                       // farm crop rows would bury it
                var p = World.BlockCenter(bx, by) + new Vector3(UnityEngine.Random.Range(-20f, 20f), 0f, UnityEngine.Random.Range(-20f, 20f));
                if (world.TileAt(World.TileOf(p)) == Tile.Road || world.IsWater(p) || world.NearRail(p, 4f) || World.IsBlocked(p, 1.5f)
                    || world.IsAirport(p) || Physics.CheckSphere(p + Vector3.up, 2.5f, Layers.CarMask, QueryTriggerInteraction.Ignore))
                    continue;
                bool hidden = false;
                if (keepClear != null)
                    foreach (var (at, radius) in keepClear)
                        hidden |= Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(at.x, 0f, at.z)) < radius;
                if (hidden)
                    continue;                              // not inside the drive-in's booth or a junkyard heap
                bool spaced = true;
                foreach (var g in _gnomes)
                    if (Vector3.Distance(g.position, p) < 200f)
                        spaced = false;
                if (!spaced)
                    continue;
                _gnomes.Add(Build(p + Vector3.up * (d == District.Desert ? 0.05f : World.Curb)));   // desert lots sit lower than kerbs
            }
        }

        Transform Build(Vector3 at)
        {
            var root = new GameObject("GoldenGnome").transform;
            root.SetParent(transform, false);
            root.position = at;
            root.rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            root.localScale = Vector3.one * 1.5f;
            var gold = Materials.Emissive(Palette.Hex("FFC92E"), 0.9f);
            var beard = Materials.Emissive(Palette.Hex("FFF4D0"), 0.7f);
            Part(root, new Vector3(0f, 0.35f, 0f), new Vector3(0.7f, 0.7f, 0.6f), gold);          // body
            Part(root, new Vector3(0f, 0.85f, 0f), new Vector3(0.5f, 0.4f, 0.45f), gold);         // head
            Part(root, new Vector3(0f, 0.72f, 0.2f), new Vector3(0.42f, 0.42f, 0.12f), beard);    // beard
            Part(root, new Vector3(0f, 1.15f, 0f), new Vector3(0.56f, 0.2f, 0.5f), gold);         // hat brim
            Part(root, new Vector3(0f, 1.35f, -0.03f), new Vector3(0.38f, 0.22f, 0.34f), gold);
            Part(root, new Vector3(0f, 1.53f, -0.08f), new Vector3(0.2f, 0.18f, 0.18f), gold);    // hat tip
            return root;
        }

        static void Part(Transform parent, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        /// <summary>One frame: glints, and picks up any gnome the player reaches.</summary>
        public void Tick(Vector3 player, bool airborne)
        {
            for (int i = _gnomes.Count - 1; i >= 0; i--)
            {
                var g = _gnomes[i];
                // A slow turn and, every couple of seconds, a glint you can spot from the road.
                g.Rotate(0f, 40f * Time.deltaTime, 0f);
                if (Mathf.Repeat(Time.time + i * 0.7f, 2.4f) < Time.deltaTime)
                    Effects.Sparkle(g.position + Vector3.up * 1.2f, Palette.Accent, 6, 1.2f);
                var d = g.position - player;
                d.y = 0f;
                if (d.magnitude > PickupRadius || airborne)
                    continue;
                Effects.Sparkle(g.position + Vector3.up, Palette.Accent, 40, 4f);
                Found?.Invoke(g.position);
                Destroy(g.gameObject);
                _gnomes.RemoveAt(i);
            }
        }

        public IReadOnlyList<Transform> Hidden => _gnomes;
    }
}
