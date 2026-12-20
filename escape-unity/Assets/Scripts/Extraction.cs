using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The getaway: once per run, at 8+ stars, a friendly helicopter radios in and lands
    /// on a green pad 150-300 m away. Get there and stop on the pad within 60 s and you
    /// fly out - the run ends as ESCAPED with a big bonus. Miss it and it leaves.
    /// </summary>
    public class Extraction : MonoBehaviour
    {
        const float Window = 60f, PadRadius = 7f;

        public event System.Action Offered;
        public event System.Action Missed;

        public bool Active { get; private set; }
        public bool Used { get; private set; }
        public Vector3 Pad { get; private set; }
        public float Left { get; private set; }

        Transform _root, _heli, _rotor;
        float _land;

        /// <summary>Offers the extraction (once). False if no spot was found.</summary>
        public bool Offer(World world, Vector3 player)
        {
            if (Used || Active)
                return false;
            for (int tries = 0; tries < 15; tries++)
            {
                var p = world.RandomRoadPositionNear(player, 150f, 300f);
                if (p == null || world.IsWater(p.Value) || world.IsBridge(World.TileOf(p.Value)) || World.IsBlocked(p.Value, 3f))
                    continue;
                Pad = new Vector3(p.Value.x, 0f, p.Value.z);
                Build();
                Active = true;
                Used = true;
                Left = Window;
                _land = 0f;
                Offered?.Invoke();
                return true;
            }
            return false;
        }

        void Build()
        {
            _root = new GameObject("Extraction").transform;
            _root.SetParent(transform, false);
            _root.position = Pad;
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pad.GetComponent<Collider>());
            pad.transform.SetParent(_root, false);
            pad.transform.localPosition = Vector3.up * 0.06f;
            pad.transform.localScale = new Vector3(PadRadius * 2f, 0.03f, PadRadius * 2f);
            pad.GetComponent<MeshRenderer>().sharedMaterial = Materials.GlowShared(new Color(0.3f, 1f, 0.45f, 0.4f));
            var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pillar.GetComponent<Collider>());
            pillar.transform.SetParent(_root, false);
            pillar.transform.localPosition = Vector3.up * 18f;
            pillar.transform.localScale = new Vector3(0.7f, 18f, 0.7f);
            pillar.GetComponent<MeshRenderer>().sharedMaterial = Materials.Emissive(Palette.CashGreen, 2f);
            // The getaway chopper: black with a green stripe, coming down to hover over the pad.
            var (mesh, mats) = VoxelArt.Car(CarKind.Helicopter, Palette.Hex("1E1F24"));
            _heli = new GameObject("GetawayHeli").transform;
            _heli.SetParent(_root, false);
            _heli.localPosition = Vector3.up * 40f;
            _heli.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            _heli.gameObject.AddComponent<MeshRenderer>().sharedMaterials = mats;
            _rotor = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            Destroy(_rotor.GetComponent<Collider>());
            _rotor.SetParent(_heli, false);
            _rotor.localPosition = new Vector3(0f, 3.2f, 0f);
            _rotor.localScale = new Vector3(9f, 0.1f, 0.5f);
            _rotor.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Hex("2A2C33"));
        }

        /// <summary>One frame. Returns true when the player has made it onto the pad.</summary>
        public bool Tick(float dt, PlayerCar driving, Vector3 player, bool onFoot)
        {
            if (!Active)
                return false;
            Left -= dt;
            _land = Mathf.MoveTowards(_land, 1f, dt / 5f);
            _heli.localPosition = Vector3.up * Mathf.Lerp(40f, 4f, Mathf.SmoothStep(0f, 1f, _land)) + Vector3.up * Mathf.Sin(Time.time * 2f) * 0.3f;
            _rotor.localRotation = Quaternion.Euler(0f, Time.time * 1100f, 0f);
            if (Random.value < dt * 10f)
                Effects.Dust(Pad + Random.insideUnitSphere * 6f, Vector3.zero);
            var d = player - Pad;
            d.y = 0f;
            // On foot, stopped in a car, or (aircraft fly all the time) hovering low and slow over the pad.
            bool slow = onFoot || driving != null && (driving.Vehicle.CanFly ? driving.Speed < 25f : !driving.Flying && driving.Speed < 9f);
            if (_land > 0.9f && d.magnitude < PadRadius && slow)
            {
                Active = false;
                return true;
            }
            if (Left <= 0f)
            {
                Active = false;
                Missed?.Invoke();
                Destroy(_root.gameObject, 4f);
            }
            return false;
        }
    }
}
