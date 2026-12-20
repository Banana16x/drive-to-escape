using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>What's inside a power-up crate (decided when it's picked up).</summary>
    public enum PowerUpKind { Nitro, Shield, Emp, Magnet, OilSlick, CashBonus, Snowballs }

    /// <summary>
    /// Glowing "?" crates on the roads around the player, like Escape Road's pickups.
    /// Driving through one gives a random power-up; GameManager applies it. A few are
    /// kept nearby at a time, further out than the cash so they're worth heading for.
    /// </summary>
    public class PowerUps : MonoBehaviour
    {
        const float DespawnDistance = 160f;
        const float MinDistance = 62f, MaxDistance = 135f;

        World _world;
        readonly List<Transform> _items = new();
        (Mesh mesh, Material[] materials) _model;

        public void Init(World world)
        {
            _world = world;
            _model = VoxelArt.PowerBox();
        }

        /// <summary>Keeps count crates within reach of center; drops ones left far behind.</summary>
        public void Maintain(Vector3 center, int count)
        {
            for (int i = _items.Count - 1; i >= 0; i--)
                if (Vector3.Distance(_items[i].position, center) > DespawnDistance)
                    Remove(i);
            for (int attempts = 0; _items.Count < count && attempts < count * 2; attempts++)
            {
                var p = _world.RandomRoadPositionNear(center, MinDistance, MaxDistance);
                if (p == null)
                    continue;
                var item = new GameObject("PowerUp");
                item.transform.SetParent(transform, false);
                item.transform.position = p.Value + Vector3.up * 1.2f;
                item.transform.localScale = Vector3.one * 1.5f;            // big enough to spot from a distance
                item.AddComponent<MeshFilter>().sharedMesh = _model.mesh;
                item.AddComponent<MeshRenderer>().sharedMaterials = _model.materials;
                _items.Add(item.transform);
            }
        }

        /// <summary>Picks up a crate within radius of p (ignoring height). Returns false if there's none.</summary>
        public bool CollectNear(Vector3 p, float radius, out Vector3 at)
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                var c = _items[i].position;
                if (new Vector2(c.x - p.x, c.z - p.z).magnitude < radius)
                {
                    at = c;
                    Remove(i);
                    return true;
                }
            }
            at = default;
            return false;
        }

        /// <summary>Positions of the crates (for the minimap).</summary>
        public IEnumerable<Vector3> Positions
        {
            get
            {
                foreach (var t in _items)
                    yield return t.position;
            }
        }

        /// <summary>A random prize. Without police there's no EMP or snowballs in the draw.</summary>
        public static PowerUpKind Roll(bool police)
        {
            while (true)
            {
                var k = (PowerUpKind)Random.Range(0, System.Enum.GetValues(typeof(PowerUpKind)).Length);
                if (police || k is not (PowerUpKind.Emp or PowerUpKind.Snowballs))
                    return k;
            }
        }

        public static string Name(PowerUpKind k) => k switch
        {
            PowerUpKind.Nitro => "FULL NITRO!",
            PowerUpKind.Shield => "SHIELD! NO DAMAGE FOR 8s",
            PowerUpKind.Emp => "EMP! POLICE CARS KNOCKED OUT",
            PowerUpKind.Magnet => "CASH MAGNET! 12s",
            PowerUpKind.OilSlick => "OIL SLICK! LOSE THEM ON THE CORNERS",
            PowerUpKind.Snowballs => "SNOWBALL VOLLEY! 6 SHOTS AT THE COPS",
            _ => "CASH BONUS!",
        };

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
                // Tumble slowly and bob, so it reads as something to grab.
                c.rotation = Quaternion.Euler(15f, t * 120f, 0f);
                var p = c.position;
                p.y = 1.6f + Mathf.Sin(t * 3f + p.x) * 0.2f;
                c.position = p;
            }
        }
    }
}
