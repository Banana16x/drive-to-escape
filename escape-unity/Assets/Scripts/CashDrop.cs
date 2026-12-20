using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Every couple of minutes a cargo plane drones over the city and kicks out a crate of cash
    /// on a parachute. A glowing ring on the road shows where it'll land: get there first. Catch
    /// it before it touches down for double. Left alone it's gone after 25 s.
    /// </summary>
    public class CashDrop : MonoBehaviour
    {
        public const int BaseCash = 300;
        const float PlaneHeight = 38f, PlaneSpeed = 45f, FallSpeed = 4.2f, LandedLife = 25f;

        World _world;
        float _timer;
        Transform _plane, _crate, _chute, _ring;
        Vector3 _planeDir, _landing;
        float _planeTravel, _landedFor;
        bool _dropped;

        /// <summary>Where the crate will land (for the map), while there is one.</summary>
        public Vector3? MapPos => _crate != null || _plane != null && !_dropped ? _landing : null;
        /// <summary>Fired when the crate leaves the plane (for the radio).</summary>
        public event System.Action Dropped;

        public void Init(World world)
        {
            _world = world;
            _timer = Random.Range(50f, 80f);
        }

        /// <summary>For tests: start a drop right now.</summary>
        public void DebugDropNow() => _timer = 0f;

        /// <summary>One frame. Returns the cash grabbed (0 most frames) and whether it was caught in the air.</summary>
        public (int cash, bool caught) Tick(float dt, PlayerCar car, Vector3 player)
        {
            if (_plane != null)
                FlyPlane(dt);
            if (_crate != null)
                return UpdateCrate(dt, car, player);
            if (_plane == null && (_timer -= dt) <= 0f)
            {
                _timer = Random.Range(90f, 150f);
                Launch(player);
            }
            return (0, false);
        }

        void Launch(Vector3 player)
        {
            var spot = _world.RandomRoadPositionNear(player, 50f, 90f);
            if (spot == null)
            {
                _timer = 5f;
                return;
            }
            _landing = new Vector3(spot.Value.x, 0f, spot.Value.z);
            _planeDir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            _planeTravel = 0f;
            _dropped = false;
            _plane = new GameObject("CargoPlane").transform;
            _plane.SetParent(transform, false);
            var (mesh, mats) = VoxelArt.Car(CarKind.Plane, Palette.Hex("6E7B5A"));
            var model = new GameObject("Model");
            model.transform.SetParent(_plane, false);
            model.transform.localScale = Vector3.one * 2.2f;
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            model.AddComponent<MeshRenderer>().sharedMaterials = mats;
            _plane.SetPositionAndRotation(_landing - _planeDir * 160f + Vector3.up * PlaneHeight, Quaternion.LookRotation(_planeDir));
            Sound.Play(Sfx.Whoosh, null, 0.6f, 0.5f);
        }

        void FlyPlane(float dt)
        {
            _plane.position += _planeDir * PlaneSpeed * dt;
            _planeTravel += PlaneSpeed * dt;
            if (!_dropped && _planeTravel >= 160f)
            {
                _dropped = true;
                BuildCrate();
                Dropped?.Invoke();
            }
            if (_planeTravel > 340f)
            {
                Destroy(_plane.gameObject);
                _plane = null;
            }
        }

        void BuildCrate()
        {
            _crate = new GameObject("CashCrate").transform;
            _crate.SetParent(transform, false);
            _crate.position = _landing + Vector3.up * (PlaneHeight - 3f);
            Box(_crate, new Vector3(0f, 0.6f, 0f), new Vector3(1.4f, 1.2f, 1.4f), Palette.Wood);
            Box(_crate, new Vector3(0f, 0.6f, 0f), new Vector3(1.5f, 0.25f, 1.5f), Palette.CashGreen);   // a green band: it's the money
            _chute = new GameObject("Chute").transform;
            _chute.SetParent(_crate, false);
            _chute.localPosition = Vector3.up * 4.2f;
            for (int i = 0; i < 4; i++)
                Box(_chute, new Vector3(-1.5f + i, 0f, 0f), new Vector3(1f, 0.3f, 3f), i % 2 == 0 ? Palette.Danger : Palette.White, 0f, (i - 1.5f) * -8f);
            foreach (var (x, z) in new[] { (-1.3f, -1.2f), (1.3f, -1.2f), (-1.3f, 1.2f), (1.3f, 1.2f) })
            {
                var line = Box(_chute, new Vector3(x * 0.5f, -1.6f, z * 0.5f), new Vector3(0.05f, 3.2f, 0.05f), Palette.White, z * -10f, x * 10f);
                line.name = "Line";
            }
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(transform, false);
            _ring = disc.transform;
            _ring.GetComponent<MeshRenderer>().sharedMaterial = Materials.Glow(new Color(1f, 0.85f, 0.25f, 0.5f));
            _ring.position = _landing + Vector3.up * 0.04f;
            _landedFor = 0f;
        }

        (int, bool) UpdateCrate(float dt, PlayerCar car, Vector3 player)
        {
            bool landed = _crate.position.y <= 0.01f;
            if (!landed)
            {
                _crate.position = new Vector3(_landing.x, Mathf.Max(0f, _crate.position.y - FallSpeed * dt), _landing.z);
                _crate.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.7f) * 6f, Time.time * 20f, 0f);   // swaying under the chute
                if (_crate.position.y <= 0.01f)
                {
                    _crate.rotation = Quaternion.Euler(0f, _crate.eulerAngles.y, 0f);
                    Destroy(_chute.gameObject);                 // the chute collapses
                    Effects.Debris(_crate.position + Vector3.up, Palette.Danger, 8, Vector3.up * 2f);
                    Sound.Play(Sfx.Thud, _crate.position, 0.8f, 0.9f);
                }
            }
            else if ((_landedFor += dt) > LandedLife)
            {
                Effects.Sparkle(_crate.position + Vector3.up, Palette.White, 12, 1.5f);
                Clear();
                return (0, false);
            }
            if (_ring != null)
            {
                float s = 4.5f + Mathf.Sin(Time.time * 6f) * 0.4f;
                _ring.localScale = new Vector3(s, 0.02f, s);
            }
            // On foot works too; aircraft can't scoop it up (like every other pickup).
            if (car != null && (car.Hidden || car.Flying))
                return (0, false);
            var d = (car != null ? car.transform.position : player) - _crate.position;
            float flat = new Vector2(d.x, d.z).magnitude;
            if (flat > 3f)
                return (0, false);
            // Still in the air: only a hop (Space) up into it catches it - for double.
            if (!landed && (car == null || !car.Hopping || _crate.position.y > 3.5f))
                return (0, false);
            bool caught = !landed;
            Effects.Sparkle(_crate.position + Vector3.up, Palette.CashGreen, 40, 3f, Vector3.up * 3f);
            Clear();
            return (caught ? BaseCash * 2 : BaseCash, caught);
        }

        void Clear()
        {
            if (_crate != null) Destroy(_crate.gameObject);
            if (_ring != null) Destroy(_ring.gameObject);
            _crate = _ring = _chute = null;
        }

        static GameObject Box(Transform parent, Vector3 pos, Vector3 size, Color c, float rx = 0f, float rz = 0f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(rx, 0f, rz);
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
            return go;
        }
    }
}
