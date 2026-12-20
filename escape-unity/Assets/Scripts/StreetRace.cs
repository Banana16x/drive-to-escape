using System;
using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Street races: now and then a rival in a flashy sports car pulls up, flashing its
    /// lights ("RACE?" marker). Pull up next to it to accept; after a 3-2-1 it tears off
    /// towards a chequered finish gate across town. Beat it there for cash. The rival
    /// follows the city's route-finding at a steady pace and can't be rammed (it's a
    /// show-off, not a fighter).
    /// </summary>
    public class StreetRace : MonoBehaviour
    {
        enum State { Waiting, Offered, Countdown, Racing }

        const float FirstOffer = 70f, NextOffer = 80f, OfferFor = 25f, AcceptRange = 9f;
        const float RivalSpeed = 31f, TimeLimit = 75f, FinishRadius = 9f;

        public event Action<int> Won;
        public event Action Lost;
        public event Action Started;
        public event Action Offered;

        public string Objective { get; private set; }
        public float Progress01 { get; private set; }
        public Vector3? MarkerPos { get; private set; }
        public string MarkerLabel { get; private set; }
        public bool Busy => _state is State.Countdown or State.Racing;
        /// <summary>Anything going on (an offer counts): taxis hold off.</summary>
        public bool Pending => _state != State.Waiting;
        public bool Counting => _state == State.Countdown;
        public Vector3? MapPos => _state == State.Racing || _state == State.Countdown ? _finish : _state == State.Offered ? _rival.position : null;

        World _world;
        State _state;
        float _timer, _accept, _raceTime;
        Transform _rival;
        GameObject _gate;
        Light _flash;
        readonly List<Vector3> _path = new();
        int _next;
        Vector3 _finish;
        float _length;

        public void Init(World world)
        {
            _world = world;
            _state = State.Waiting;
            _timer = FirstOffer;
        }

        /// <summary>One frame. busy: another job is running (no new offers).</summary>
        public void Tick(float dt, PlayerCar driving, bool busy)
        {
            Objective = null;
            MarkerPos = null;
            switch (_state)
            {
                case State.Waiting:
                    if (!busy && driving != null && !driving.Flying && !driving.Vehicle.MapOnly && (_timer -= dt) <= 0f)
                    {
                        if (!Offer(driving))
                            _timer = 10f;
                    }
                    break;

                case State.Offered:
                {
                    // Headlights flashing: "you want some?"
                    _flash.intensity = Time.time % 0.5f < 0.25f ? 8f : 0f;
                    MarkerPos = _rival.position + Vector3.up * 3f;
                    MarkerLabel = "RACE?";
                    if ((_timer -= dt) <= 0f || busy || driving == null)
                    {
                        Clear(NextOffer);
                        break;
                    }
                    bool alongside = Flat(driving.transform.position - _rival.position).magnitude < AcceptRange && driving.Speed < 8f;
                    _accept = alongside ? _accept + dt : 0f;
                    if (_accept > 0.6f)
                        Accept(driving);
                    break;
                }

                case State.Countdown:
                {
                    _timer -= dt;
                    int n = Mathf.CeilToInt(_timer);
                    Objective = n > 0 ? $"STREET RACE   {n}..." : "GO!";
                    Progress01 = 1f;
                    MarkerPos = _finish + Vector3.up * 4f;
                    MarkerLabel = "FINISH";
                    _flash.intensity = 0f;
                    if (_timer <= 0f)
                    {
                        _state = State.Racing;
                        _raceTime = TimeLimit;
                        Started?.Invoke();
                    }
                    break;
                }

                case State.Racing:
                {
                    _raceTime -= dt;
                    MarkerPos = _finish + Vector3.up * 4f;
                    MarkerLabel = "FINISH";
                    float rivalLeft = DriveRival(dt);
                    float playerLeft = driving != null ? Flat(_finish - driving.transform.position).magnitude : float.MaxValue;
                    bool ahead = playerLeft < rivalLeft;
                    Objective = $"STREET RACE   {(ahead ? "1ST" : "2ND")}   {Mathf.CeilToInt(Mathf.Max(0f, _raceTime))}s";
                    Progress01 = Mathf.Clamp01(1f - playerLeft / Mathf.Max(1f, _length));
                    if (driving != null && playerLeft < FinishRadius)
                    {
                        int prize = Mathf.RoundToInt((200f + _length * 0.5f) / 25f) * 25;
                        Effects.Sparkle(_finish + Vector3.up * 2f, Palette.Accent, 60, 5f);
                        Won?.Invoke(prize);
                        Clear(NextOffer);
                    }
                    else if (rivalLeft < FinishRadius || _raceTime <= 0f || driving == null)
                    {
                        Lost?.Invoke();
                        Clear(NextOffer);
                    }
                    break;
                }
            }
        }

        bool Offer(PlayerCar driving)
        {
            var at = driving.transform.position + driving.transform.forward * 22f;
            var tile = World.TileOf(at);
            if (_world.TileAt(tile) != Tile.Road || _world.IsWater(at) || _world.IsBridge(tile))
                return false;
            _rival = BuildRival(World.TileCenter(tile), driving.transform.rotation);
            _state = State.Offered;
            _timer = OfferFor;
            _accept = 0f;
            Sound.Play(Sfx.Honk, _rival.position, 0.8f, 1.3f);
            Offered?.Invoke();
            return true;
        }

        void Accept(PlayerCar driving)
        {
            // A finish 450-650 m away, reachable by road.
            for (int tries = 0; tries < 12; tries++)
            {
                var p = _world.RandomRoadPositionNear(_rival.position, 450f, 650f);
                if (p == null || _world.IsWater(p.Value) || _world.IsBridge(World.TileOf(p.Value)))
                    continue;
                var path = _world.FindPath(_rival.position, p.Value);
                // FindPath gives up after a budget and returns the closest it got: only accept a route
                // that really reaches the finish, or the rival would cut through buildings to it.
                if (path.Count < 4 || Flat(path[path.Count - 1] - p.Value).magnitude > 8f)
                    continue;
                _finish = p.Value;
                _path.Clear();
                _path.AddRange(path);
                _path.Add(_finish);
                _next = 0;
                _length = Flat(_finish - _rival.position).magnitude;
                _gate = Gate(_finish);
                _state = State.Countdown;
                _timer = 3f;
                Sound.Play(Sfx.Beep, null, 0.8f, 1.2f);
                return;
            }
            Clear(NextOffer);
        }

        /// <summary>Moves the rival along its route; returns its distance to the finish.</summary>
        float DriveRival(float dt)
        {
            float move = RivalSpeed * dt;
            while (move > 0f && _next < _path.Count)
            {
                var to = Flat(_path[_next] - _rival.position);
                float d = to.magnitude;
                if (d <= move)
                {
                    _rival.position = new Vector3(_path[_next].x, 0f, _path[_next].z);
                    move -= d;
                    _next++;
                    continue;
                }
                _rival.position += to / d * move;
                _rival.rotation = Quaternion.RotateTowards(_rival.rotation, Quaternion.LookRotation(to), 360f * dt);
                move = 0f;
            }
            if (UnityEngine.Random.value < dt * 8f)
                Effects.Dust(_rival.position - _rival.forward * 2f, -_rival.forward * 6f);
            return Flat(_finish - _rival.position).magnitude;
        }

        Transform BuildRival(Vector3 at, Quaternion rot)
        {
            var go = new GameObject("Rival");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(at, rot);
            var (mesh, mats) = VoxelArt.Car(CarKind.Sports, Palette.Hex("FF3FD2"), PaintFinish.Pearl);
            var model = new GameObject("Model");
            model.transform.SetParent(go.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            model.AddComponent<MeshRenderer>().sharedMaterials = mats;
            _flash = new GameObject("Headlights").AddComponent<Light>();
            _flash.transform.SetParent(go.transform, false);
            _flash.transform.localPosition = new Vector3(0f, 0.8f, 2.6f);
            _flash.type = LightType.Point;
            _flash.range = 10f;
            _flash.color = Palette.Headlight;
            _flash.intensity = 0f;
            _flash.shadows = LightShadows.None;
            return go.transform;
        }

        GameObject Gate(Vector3 at)
        {
            var root = new GameObject("FinishGate");
            root.transform.SetParent(transform, false);
            root.transform.position = at;
            for (int i = 0; i < 12; i++)
            {
                float x = -6.6f + i * 1.2f;
                foreach (int row in new[] { 0, 1 })
                {
                    var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(b.GetComponent<Collider>());
                    b.transform.SetParent(root.transform, false);
                    b.transform.localPosition = new Vector3(x, 6.2f + row * 1.2f, 0f);
                    b.transform.localScale = new Vector3(1.2f, 1.2f, 0.4f);
                    b.GetComponent<MeshRenderer>().sharedMaterial = Materials.For((i + row) % 2 == 0 ? Palette.White : Palette.Hex("1E1F24"));
                }
            }
            foreach (float x in new[] { -7.4f, 7.4f })
            {
                var pole = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(pole.GetComponent<Collider>());
                pole.transform.SetParent(root.transform, false);
                pole.transform.localPosition = new Vector3(x, 3.4f, 0f);
                pole.transform.localScale = new Vector3(0.4f, 6.8f, 0.4f);
                pole.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.Hex("C9D1DB"));
            }
            root.transform.rotation = Quaternion.LookRotation(Flat(at - _rival.position).sqrMagnitude > 1f ? Flat(at - _rival.position) : Vector3.forward);
            return root;
        }

        void Clear(float wait)
        {
            if (_rival != null) Destroy(_rival.gameObject);
            if (_gate != null) Destroy(_gate);
            _rival = null;
            _gate = null;
            _state = State.Waiting;
            _timer = wait;
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
