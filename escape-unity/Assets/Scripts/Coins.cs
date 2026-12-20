using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Spinning, bobbing pickups scattered on roads around the player: green cash
    /// stacks, or (with another model) health hearts. Keeps a set number nearby.
    /// </summary>
    public class Coins : MonoBehaviour
    {
        public const int Value = 25;
        const float DespawnDistance = 150f;

        World _world;
        readonly List<Transform> _items = new();
        Mesh _mesh;
        Material[] _materials;
        float _minDist, _maxDist;

        /// <summary>Green cash stacks.</summary>
        public void Init(World world)
        {
            var cash = VoxelArt.CashStack();
            Init(world, cash.mesh, cash.materials, 62f, 125f);   // just off screen at the wider camera
        }

        /// <summary>Any model, spawned between minDist and maxDist from the player.</summary>
        public void Init(World world, Mesh mesh, Material[] materials, float minDist, float maxDist)
        {
            _world = world;
            _mesh = mesh;
            _materials = materials;
            _minDist = minDist;
            _maxDist = maxDist;
        }

        public void Maintain(Vector3 center, int count)
        {
            for (int i = _items.Count - 1; i >= 0; i--)
                if (Vector3.Distance(_items[i].position, center) > DespawnDistance)
                    Remove(i);
            for (int attempts = 0; _items.Count < count && attempts < count * 2; attempts++)
            {
                var p = _world.RandomRoadPositionNear(center, _minDist, _maxDist);
                if (p == null)
                    continue;
                var item = new GameObject("Pickup");
                item.transform.SetParent(transform, false);
                item.transform.position = p.Value + Vector3.up;
                item.transform.localScale = Vector3.one * 0.9f;
                item.AddComponent<MeshFilter>().sharedMesh = _mesh;
                item.AddComponent<MeshRenderer>().sharedMaterials = _materials;
                _items.Add(item.transform);
            }
        }

        /// <summary>Removes the farthest pickups until at most count remain.</summary>
        public void Trim(Vector3 center, int count)
        {
            _items.RemoveAll(t => t == null);
            if (_items.Count <= count)
                return;
            _items.Sort((a, b) => Vector3.Distance(a.position, center).CompareTo(Vector3.Distance(b.position, center)));
            for (int i = _items.Count - 1; i >= count; i--)
                Remove(i);
        }

        /// <summary>Puts one pickup down right here (something has spilled it).</summary>
        public void AddAt(Vector3 at)
        {
            var item = new GameObject("Pickup");
            item.transform.SetParent(transform, false);
            item.transform.position = new Vector3(at.x, 1f, at.z);
            item.transform.localScale = Vector3.one * 0.9f;
            item.AddComponent<MeshFilter>().sharedMesh = _mesh;
            item.AddComponent<MeshRenderer>().sharedMaterials = _materials;
            _items.Add(item.transform);
        }

        public int Count => _items.Count;

        /// <summary>Removes pickups within radius of p (ignoring height) and returns how many.</summary>
        public int CollectNear(Vector3 p, float radius)
        {
            int n = 0;
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                var c = _items[i].position;
                if (new Vector2(c.x - p.x, c.z - p.z).magnitude < radius)
                {
                    Remove(i);
                    n++;
                }
            }
            return n;
        }

        void Remove(int i)
        {
            Destroy(_items[i].gameObject);
            _items.RemoveAt(i);
        }

        void Update()
        {
            float t = Time.time;
            foreach (var c in _items)
            {
                // Spin around the vertical axis and bob up and down.
                c.rotation = Quaternion.Euler(0f, t * 170f, 0f);
                var p = c.position;
                p.y = 1f + Mathf.Sin(t * 4f + p.x) * 0.15f;
                c.position = p;
            }
        }
    }
}
