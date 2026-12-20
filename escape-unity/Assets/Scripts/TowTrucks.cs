using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// City life: a yellow tow truck with a flashing amber beacon comes for wrecked police
    /// cars near you, hooks the burnt-out shell on and drags it away. One at a time.
    /// </summary>
    public class TowTrucks : MonoBehaviour
    {
        const float Speed = 14f;

        enum State { Idle, Coming, Leaving }

        World _world;
        State _state;
        float _timer = 6f, _leaveTime;
        Transform _truck;
        Light _beacon;
        PoliceCar _wreck;
        readonly List<Vector3> _path = new();
        int _next;

        public void Init(World world) => _world = world;

        public void Tick(float dt, Vector3 player)
        {
            switch (_state)
            {
                case State.Idle:
                    if ((_timer -= dt) > 0f)
                        return;
                    _timer = 6f;
                    foreach (var cop in PoliceCar.All)
                        if (cop != null && cop.IsWrecked && !cop.BeingTowed && !cop.IsBoat && !cop.Flies
                            && Vector3.Distance(cop.transform.position, player) < 70f && Dispatch(cop))
                            break;
                    break;

                case State.Coming:
                    // The wreck is gone - or it's taking far too long to get there (held up): give up and go.
                    if (_wreck == null || (_comingFor += dt) > 45f)
                    {
                        _wreck = null;
                        Leave();
                        return;
                    }
                    bool pathDone = Drive(dt);
                    var gap = Flat(_wreck.transform.position - _truck.position);
                    if (pathDone && gap.magnitude >= 6f)
                    {
                        // The last few metres: straight up to the wreck.
                        _truck.position += gap.normalized * Speed * dt;
                        _truck.rotation = Quaternion.RotateTowards(_truck.rotation, Quaternion.LookRotation(gap), 240f * dt);
                    }
                    if (gap.magnitude < 6f)
                    {
                        // Hook it on and head off. The shell is just scenery now: no collider, no interpolation fighting us.
                        _wreck.BeingTowed = true;
                        _wreck.Rb.interpolation = RigidbodyInterpolation.None;
                        foreach (var col in _wreck.GetComponentsInChildren<Collider>())
                            col.enabled = false;
                        Sound.Play(Sfx.Thud, _truck.position, 0.7f, 0.8f);
                        Leave();
                    }
                    break;

                case State.Leaving:
                    Drive(dt);
                    if (_wreck != null)
                    {
                        _wreck.transform.position = _truck.position - _truck.forward * 5.5f;
                        _wreck.transform.rotation = Quaternion.Slerp(_wreck.transform.rotation, _truck.rotation * Quaternion.Euler(-8f, 0f, 0f), dt * 4f);
                    }
                    bool done = _next >= _path.Count;
                    if ((_leaveTime -= dt) <= 0f || done && !Visible(_truck.position))
                    {
                        if (_wreck != null && _wreck.BeingTowed)
                            Destroy(_wreck.gameObject);
                        Destroy(_truck.gameObject);
                        _truck = null;
                        _wreck = null;
                        _state = State.Idle;
                    }
                    break;
            }
            if (_beacon != null)
                _beacon.intensity = Time.time % 0.6f < 0.3f ? 4f : 0f;
        }

        bool Dispatch(PoliceCar cop)
        {
            var start = _world.RandomRoadPositionNear(cop.transform.position, 40f, 60f);
            if (start == null)
                return false;
            var path = _world.FindPath(start.Value, cop.transform.position);
            if (path.Count < 2 || Vector3.Distance(Flat(path[path.Count - 1]), Flat(cop.transform.position)) > 8f)
                return false;
            _wreck = cop;
            cop.KeepWreck();                        // don't vanish before the truck gets there
            _truck = Build(start.Value);
            _path.Clear();
            _path.AddRange(path);
            _next = 0;
            _state = State.Coming;
            _comingFor = 0f;
            _held = 0f;
            return true;
        }

        void Leave()
        {
            _state = State.Leaving;
            _leaveTime = 30f;                     // gone once it's off screen (or after 30 s)
            var away = _world.RandomRoadPositionNear(_truck.position, 120f, 170f);
            _path.Clear();
            if (away != null)
                _path.AddRange(_world.FindPath(_truck.position, away.Value));
            _next = 0;
        }

        /// <summary>Follows the path; true once at its end.</summary>
        bool Drive(float dt)
        {
            // It queues like everyone else: with a car right in front it waits (a few seconds at most, so
            // it can never be stuck for good) instead of driving straight through it.
            if (CarInFront())
            {
                _held += dt;
                if (_held < 5f)
                    return _next >= _path.Count;
            }
            else
                _held = 0f;
            float move = Speed * dt;
            while (move > 0f && _next < _path.Count)
            {
                var to = Flat(_path[_next] - _truck.position);
                float d = to.magnitude;
                if (d <= move)
                {
                    _truck.position = new Vector3(_path[_next].x, 0f, _path[_next].z);
                    move -= d;
                    _next++;
                    continue;
                }
                _truck.position += to / d * move;
                _truck.rotation = Quaternion.RotateTowards(_truck.rotation, Quaternion.LookRotation(to), 240f * dt);
                move = 0f;
            }
            return _next >= _path.Count;
        }

        float _held, _comingFor;
        static readonly Collider[] _ahead = new Collider[8];

        bool CarInFront()
        {
            var at = _truck.position + _truck.forward * 5.5f + Vector3.up * 0.8f;
            int n = Physics.OverlapBoxNonAlloc(at, new Vector3(1.2f, 0.6f, 2.5f), _ahead, _truck.rotation, Layers.CarMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var rb = _ahead[i].attachedRigidbody;
                if (rb != null && (_wreck == null || rb != _wreck.Rb))     // the wreck it's coming for doesn't count
                    return true;
            }
            return false;
        }

        Transform Build(Vector3 at)
        {
            var go = new GameObject("TowTruck");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(at.x, 0f, at.z);
            var (mesh, mats) = VoxelArt.Car(CarKind.TowTruck, Palette.Hex("F2C230"));
            var model = new GameObject("Model");
            model.transform.SetParent(go.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            model.AddComponent<MeshRenderer>().sharedMaterials = mats;
            _beacon = new GameObject("Beacon").AddComponent<Light>();
            _beacon.transform.SetParent(go.transform, false);
            _beacon.transform.localPosition = Vector3.up * 2.6f;
            _beacon.type = LightType.Point;
            _beacon.range = 8f;
            _beacon.color = Palette.Hex("F2A230");
            _beacon.shadows = LightShadows.None;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        static bool Visible(Vector3 p)
        {
            var cam = Camera.main;
            if (cam == null)
                return false;
            var v = cam.WorldToViewportPoint(p);
            return v.z > 0f && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f;
        }
    }
}
