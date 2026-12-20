using UnityEngine;

namespace Escape
{
    /// <summary>
    /// From 7 stars: an officer on foot waits on the corner just before a junction ahead of
    /// you. As you come in, they hurl a spinning spike chain (a "stinger") across the half of
    /// the road you're driving on - swerve into the other half to dodge it. Hits are handled
    /// like any spike strip. One officer at a time.
    /// </summary>
    public class StingerCops : MonoBehaviour
    {
        const float ThrowDistance = 34f, SlideTime = 0.45f;

        World _world;
        float _timer = 8f, _life;
        VoxelPerson _officer;
        Vector3 _road, _dir, _side;          // centre of the approach tile, the way you come in, the officer's side
        Transform _chain;
        Vector3 _chainFrom, _chainTo;
        float _slide = -1f;

        /// <summary>Thrown chains so far this run (for tests).</summary>
        public int Thrown { get; private set; }
        public bool Waiting => _officer != null && _slide < 0f;

        public void Init(World world) => _world = world;

        /// <summary>One frame; true when an officer has just taken up position (for the radio).</summary>
        public bool Tick(float dt, int wanted, PlayerCar car, Transform effects)
        {
            if (_chain != null)
            {
                // The chain spins across the road, then lies there as a spike strip.
                _slide += dt;
                float k = Mathf.Clamp01(_slide / SlideTime);
                _chain.position = Vector3.Lerp(_chainFrom, _chainTo, k) + Vector3.up * (0.4f + Mathf.Sin(k * Mathf.PI) * 0.6f);
                _chain.Rotate(0f, 900f * dt, 0f);
                if (k >= 1f)
                {
                    var across = Vector3.Cross(Vector3.up, _dir);
                    SpikeStrip.Spawn(new Vector3(_chainTo.x, 0f, _chainTo.z), across, 7.4f, effects);
                    Sound.Play(Sfx.Thud, _chainTo, 0.6f, 1.6f);
                    Destroy(_chain.gameObject);
                    _chain = null;
                }
            }
            if (_officer != null)
            {
                _life -= dt;
                var player = car != null ? car.transform.position : _road;
                // (never while a chain is still in the air - it lands first)
                if (_chain == null && (_life <= 0f || Vector3.Distance(player, _road) > 160f))
                {
                    Destroy(_officer.gameObject);
                    _officer = null;
                    _slide = -1f;
                    return false;
                }
                _officer.Animate(0f, dt);
                if (_slide < 0f && _chain == null && car != null && !car.Flying && !car.Hopping)
                {
                    // Coming in towards the junction, close enough: throw.
                    float ahead = Vector3.Dot(_road - player, _dir);
                    if (ahead > 4f && ahead < ThrowDistance && Vector3.Dot(car.Velocity, _dir) > 6f
                        && Mathf.Abs(Vector3.Dot(player - _road, Vector3.Cross(Vector3.up, _dir))) < 9f)
                        Throw(player);
                }
                return false;
            }
            if (wanted < 7 || car == null || car.Flying || car.IsBoatHull || (_timer -= dt) > 0f)
                return false;
            _timer = Random.Range(14f, 22f);
            return TryPlace(car);
        }

        bool TryPlace(PlayerCar car)
        {
            var v = car.Velocity;
            v.y = 0f;
            if (v.magnitude < 10f)
                return false;
            var step = Mathf.Abs(v.x) > Mathf.Abs(v.z) ? new Vector2Int(v.x > 0f ? 1 : -1, 0) : new Vector2Int(0, v.z > 0f ? 1 : -1);
            var t = World.TileOf(car.transform.position);
            if (_world.TileAt(t) != Tile.Road)
                return false;
            for (int i = 3; i <= 7; i++)
            {
                var j = t + step * i;
                if (j.x % World.Block != 0 || j.y % World.Block != 0)
                    continue;
                var approach = j - step;
                if (_world.TileAt(j) != Tile.Road || _world.TileAt(approach) != Tile.Road || _world.IsBridge(approach))
                    return false;
                _road = World.TileCenter(approach);
                _road.y = 0f;
                _dir = new Vector3(step.x, 0f, step.y);
                var across = Vector3.Cross(Vector3.up, _dir);
                _side = Random.value < 0.5f ? across : -across;
                var stand = _road + _side * 9.6f + Vector3.up * World.Curb;
                if (World.IsBlocked(stand, 0.6f) || _world.IsWater(stand))
                    return false;
                var go = new GameObject("StingerCop");
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(stand, Quaternion.LookRotation(-_dir));
                _officer = go.AddComponent<VoxelPerson>();
                _officer.Build(Palette.Hex("2B4A8F"), Palette.Hex("1B2A4F"), Palette.Hex("1B2A4F"));
                _life = 25f;
                _slide = -1f;
                return true;
            }
            return false;
        }

        void Throw(Vector3 player)
        {
            var across = Vector3.Cross(Vector3.up, _dir);
            float lane = Vector3.Dot(player - _road, across) >= 0f ? 1f : -1f;   // whichever half you're in
            _chainFrom = _officer.transform.position + Vector3.up * 1f;
            _chainTo = _road + across * lane * 3.8f;
            _officer.transform.rotation = Quaternion.LookRotation(Flat(_chainTo - _officer.transform.position));
            _chain = new GameObject("Stinger").transform;
            _chain.SetParent(transform, false);
            _chain.position = _chainFrom;
            for (int i = 0; i < 6; i++)
            {
                var link = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(link.GetComponent<Collider>());
                link.transform.SetParent(_chain, false);
                float a = i * 60f * Mathf.Deg2Rad;
                link.transform.localPosition = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.6f;
                link.transform.localRotation = Quaternion.Euler(0f, -i * 60f, 45f);
                link.transform.localScale = new Vector3(0.18f, 0.35f, 0.18f);
                link.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Steel);
            }
            _slide = 0f;
            Thrown++;
            Sound.Play(Sfx.Whoosh, _chainFrom, 0.8f, 1.4f);
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0.0001f, v.z);
    }
}
