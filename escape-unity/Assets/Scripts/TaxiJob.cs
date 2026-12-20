using System;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Taxi side-jobs: now and then someone at the kerb waves you down (a yellow TAXI?
    /// marker). Pull up next to them and slow right down to pick them up, then get
    /// them to the green drop-off ring across town before the meter runs out. The fare
    /// grows with the distance and the time to spare. Drive off or get out and they leave.
    /// </summary>
    public class TaxiJob : MonoBehaviour
    {
        enum State { Waiting, Hailing, Riding }

        const float FirstHail = 20f, NextHail = 35f, HailFor = 60f, PickupRadius = 7f, DropRadius = 8f;

        public event Action<int> Paid;
        public event Action Failed;

        public string Objective { get; private set; }
        public float Progress01 { get; private set; }
        public Vector3? MarkerPos { get; private set; }
        public string MarkerLabel { get; private set; }
        public bool Hailing => _state == State.Hailing;
        public bool Riding => _state == State.Riding;

        World _world;
        State _state;
        float _timer, _rideTime, _rideTotal;
        Vector3 _pickup, _drop;
        float _tripLength;
        VoxelPerson _fare;
        GameObject _ring, _sign;
        PlayerCar _cab;

        public void Init(World world)
        {
            _world = world;
            _state = State.Waiting;
            _timer = FirstHail;
        }

        /// <summary>One frame. paused: something bigger is going on (a bank job), so no new fares are offered.</summary>
        public void Tick(float dt, Vector3 player, PlayerCar driving, bool paused)
        {
            Objective = null;
            MarkerPos = null;
            switch (_state)
            {
                case State.Waiting:
                    if (!paused && (_timer -= dt) <= 0f)
                    {
                        if (driving != null && !driving.Vehicle.MapOnly && Hail(player))
                            _state = State.Hailing;
                        else
                            _timer = 5f;                         // try again shortly
                    }
                    break;

                case State.Hailing:
                {
                    _fare?.Animate(0f, dt);
                    MarkerPos = _pickup + Vector3.up * 3f;
                    MarkerLabel = "TAXI?";
                    if ((_timer -= dt) <= 0f || paused)
                    {
                        Clear(NextHail);                         // they gave up and walked off
                        break;
                    }
                    if (driving != null && !driving.Flying && Flat(driving.transform.position - _pickup).magnitude < PickupRadius && driving.Speed < 4f)
                        PickUp(driving);
                    break;
                }

                case State.Riding:
                {
                    if (!paused)
                        _rideTime -= dt;                         // the meter stops while a bank job has the banner
                    MarkerPos = _drop + Vector3.up * 3f;
                    MarkerLabel = "DROP-OFF";
                    Objective = $"TAXI: DROP-OFF   {Mathf.CeilToInt(Mathf.Max(0f, _rideTime))}s";
                    Progress01 = Mathf.Clamp01(_rideTime / _rideTotal);
                    if (_ring != null)
                        _ring.transform.localScale = new Vector3(1f + Mathf.Sin(Time.time * 4f) * 0.05f, 1f, 1f + Mathf.Sin(Time.time * 4f) * 0.05f);
                    if (driving != _cab || _rideTime <= 0f)
                    {
                        Failed?.Invoke();
                        Clear(NextHail);
                        break;
                    }
                    if (Flat(driving.transform.position - _drop).magnitude < DropRadius && driving.Speed < 7f)
                    {
                        int fare = Mathf.RoundToInt((80f + _tripLength * 0.6f + _rideTime * 6f) / 5f) * 5;
                        Effects.Sparkle(_drop + Vector3.up, Palette.CashGreen, 40, 3f);
                        Paid?.Invoke(fare);
                        Clear(NextHail);
                    }
                    break;
                }
            }
        }

        bool Hail(Vector3 player)
        {
            for (int tries = 0; tries < 10; tries++)
            {
                var road = _world.RandomRoadPositionNear(player, 50f, 130f);
                if (road == null)
                    continue;
                var tile = World.TileOf(road.Value);
                bool alongX = tile.y % World.Block == 0, alongZ = tile.x % World.Block == 0;
                if (alongX == alongZ || _world.IsBridge(tile) || _world.IsWater(road.Value) || _world.NearRail(road.Value, 8f))
                    continue;
                // On the pavement beside the road.
                var side = alongX ? Vector3.forward : Vector3.right;
                if (UnityEngine.Random.value < 0.5f)
                    side = -side;
                var spot = road.Value + side * 8.8f;
                if (World.IsBlocked(spot, 0.6f) || _world.IsWater(spot))
                    continue;
                _pickup = road.Value + side * 5.4f;           // pull up in the kerb lane
                var go = new GameObject("TaxiFare");
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(spot + Vector3.up * World.Curb, Quaternion.LookRotation(-side));
                _fare = go.AddComponent<VoxelPerson>();
                var outfit = Pedestrian.RandomOutfit();
                _fare.Build(outfit.shirt, null, outfit.trousers, false, outfit.skin, outfit.hair, outfit.look);
                _fare.Panicking = true;                        // both arms waving
                _sign = Sign(spot + Vector3.up * 3.4f, Palette.Accent);
                _timer = HailFor;
                Sound.Play(Sfx.Honk, spot, 0.4f, 1.5f);
                return true;
            }
            return false;
        }

        void PickUp(PlayerCar car)
        {
            _cab = car;
            if (_fare != null)
                Destroy(_fare.gameObject);
            if (_sign != null)
                Destroy(_sign);
            _fare = null;
            Sound.Play(Sfx.Door, car.transform.position, 0.8f);
            Vector3? drop = null;
            for (int tries = 0; tries < 20 && drop == null; tries++)
            {
                var p = _world.RandomRoadPositionNear(_pickup, 220f, 420f);
                if (p == null)
                    continue;
                var t = World.TileOf(p.Value);
                if ((t.x % World.Block == 0) != (t.y % World.Block == 0) && !_world.IsBridge(t) && !_world.IsWater(p.Value))
                    drop = p;
            }
            if (drop == null)
            {
                Clear(NextHail);
                return;
            }
            _drop = drop.Value;
            _tripLength = Flat(_drop - _pickup).magnitude;
            _rideTotal = _rideTime = 15f + _tripLength / 13f;
            _ring = Ring(_drop);
            _state = State.Riding;
        }

        void Clear(float wait)
        {
            if (_fare != null) Destroy(_fare.gameObject);
            if (_sign != null) Destroy(_sign);
            if (_ring != null) Destroy(_ring);
            _fare = null;
            _sign = _ring = null;
            _cab = null;
            _state = State.Waiting;
            _timer = wait;
        }

        GameObject Sign(Vector3 at, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.name = "TaxiSign";
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            go.transform.localScale = new Vector3(1.2f, 0.5f, 0.5f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = Materials.Emissive(c, 2f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        GameObject Ring(Vector3 at)
        {
            var root = new GameObject("DropOff");
            root.transform.SetParent(transform, false);
            root.transform.position = at;
            var mat = Materials.Emissive(Palette.CashGreen, 2f);
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(root.transform, false);
            disc.transform.localPosition = Vector3.up * 0.06f;
            disc.transform.localScale = new Vector3(DropRadius * 2f, 0.03f, DropRadius * 2f);
            disc.GetComponent<MeshRenderer>().sharedMaterial = Materials.GlowShared(new Color(0.3f, 1f, 0.45f, 0.35f));
            var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pillar.GetComponent<Collider>());
            pillar.transform.SetParent(root.transform, false);
            pillar.transform.localPosition = Vector3.up * 15f;
            pillar.transform.localScale = new Vector3(0.6f, 15f, 0.6f);
            var pr = pillar.GetComponent<MeshRenderer>();
            pr.sharedMaterial = mat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return root;
        }

        /// <summary>The waving fare or the drop-off, for the minimap.</summary>
        public Vector3? MapPos => _state == State.Hailing ? _pickup : _state == State.Riding ? _drop : null;

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
