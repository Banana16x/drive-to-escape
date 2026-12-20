using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The river ferry: a flat car deck that shuttles between two road ends where there is no bridge.
    /// Drive on while it's at the bank, the gates close and it carries you across - cars, people,
    /// anything on the deck goes with it. The police have to go the long way round.
    /// </summary>
    [DefaultExecutionOrder(1000)]                         // its FixedUpdate runs after the cars have set their own speeds
    public class Ferry : MonoBehaviour
    {
        public const float Length = 14f, Width = 11f;
        const float Speed = 9f, Wait = 7f, BoardedWait = 1.2f;

        public enum Phase { AtWest, ToEast, AtEast, ToWest }

        static Ferry _instance;
        Rigidbody _body;
        BoxCollider _gateWest, _gateEast;
        Transform _barWest, _barEast;
        Vector3 _west, _east;                    // the deck's centre when docked at each bank
        float _t, _timer, _aboard, _wake;        // _t: 0 at the west bank .. 1 at the east
        static readonly Collider[] _hits = new Collider[24];
        readonly List<Rigidbody> _riders = new();
        Rigidbody _walker;
        readonly List<(Rigidbody rb, Vector3 carry)> _carried = new();
        Vector3 _lastShown;

        /// <summary>How far the deck moved on screen this frame: things that are not physics bodies (officers, dogs) ride along by this.</summary>
        public Vector3 FrameDelta { get; private set; }

        /// <summary>The space the ferry takes up on the water (hull, rails and gates), with some room: no boat is put there.</summary>
        public static bool BlocksBoat(Vector3 p, float pad = 1.5f)
        {
            var f = _instance;
            if (f == null || f._body == null)
                return false;
            var d = p - f._body.position;
            return Mathf.Abs(d.x) < Length * 0.5f + 0.6f + pad && Mathf.Abs(d.z) < Width * 0.5f + 0.7f + pad;
        }

        /// <summary>The old run's ferry must not be seen while the next map is being built (its object is only destroyed at the end of the frame).</summary>
        public static void ClearInstance() => _instance = null;

        public Phase State { get; private set; } = Phase.AtWest;
        public Vector3 Position => _body != null ? _body.position : Vector3.zero;
        public bool Moving => State is Phase.ToEast or Phase.ToWest;
        /// <summary>How many crossings it has carried the player on (tests, and the first-ride radio call).</summary>
        public int PlayerCrossings { get; private set; }
        bool _playerRode;

        /// <summary>Is p on the ferry's deck? (Standing on the deck is not being in the water.)</summary>
        public static bool DeckAt(Vector3 p)
        {
            var f = _instance;
            if (f == null || f._body == null)
                return false;
            var d = p - f._body.position;
            return Mathf.Abs(d.x) < Length * 0.5f + 0.4f && Mathf.Abs(d.z) < Width * 0.5f;
        }

        /// <summary>west / east: the middle of the junction tiles on each bank that the ferry runs between.</summary>
        public void Init(Vector3 west, Vector3 east)
        {
            float half = World.TileSize * 0.5f;
            _west = new Vector3(west.x + half + Length * 0.5f + 0.15f, 0f, west.z);
            _east = new Vector3(east.x - half - Length * 0.5f - 0.15f, 0f, east.z);
            var go = new GameObject("FerryDeck");
            go.transform.SetParent(transform, false);
            go.transform.position = _west;
            _body = go.AddComponent<Rigidbody>();
            _body.isKinematic = true;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            var root = go.transform;
            var steel = Materials.For(Palette.Hex("5A6472"));
            var dark = Materials.For(Palette.Hex("2A2C33"));
            var white = Materials.For(Palette.Hex("EDEFF2"));
            var yellow = Materials.For(Palette.Hex("F2C230"));
            // Hull and deck (the deck's top is level with the road).
            Part(root, new Vector3(0f, -0.9f, 0f), new Vector3(Length + 1.2f, 1.6f, Width + 1.4f), steel);
            Part(root, new Vector3(0f, -0.06f, 0f), new Vector3(Length, 0.16f, Width), dark);
            for (int i = -2; i <= 2; i++)                              // lane arrows
                Part(root, new Vector3(i * 2.4f, 0.03f, 0f), new Vector3(1.2f, 0.02f, 0.25f), yellow);
            // Solid rails down both sides, and a wheelhouse outside one of them.
            foreach (float z in new[] { -1f, 1f })
            {
                Part(root, new Vector3(0f, 0.5f, z * (Width * 0.5f + 0.1f)), new Vector3(Length, 1f, 0.3f), white);
                var rail = go.AddComponent<BoxCollider>();
                rail.center = new Vector3(0f, 0.75f, z * (Width * 0.5f + 0.1f));
                rail.size = new Vector3(Length + 0.6f, 1.5f, 0.4f);
            }
            Part(root, new Vector3(-1.5f, 1.9f, Width * 0.5f + 1.2f), new Vector3(4f, 2.6f, 1.8f), white);
            Part(root, new Vector3(-1.5f, 2.4f, Width * 0.5f + 1.2f), new Vector3(4.05f, 0.8f, 1.85f), dark);
            Part(root, new Vector3(-0.2f, 4f, Width * 0.5f + 1.2f), new Vector3(0.9f, 1.8f, 0.9f), Materials.For(Palette.Hex("D8322A")));
            // A gate at each end: shut whenever the ferry isn't sitting at that bank.
            (_gateWest, _barWest) = Gate(go, root, -1f);
            (_gateEast, _barEast) = Gate(go, root, 1f);
            go.layer = World.WallLayer;                                // rails and gates are walls
            _instance = this;
            _timer = Wait;
            _lastShown = _west;
            SetGates();
            StartCoroutine(AfterPhysics());
        }

        (BoxCollider, Transform) Gate(GameObject go, Transform root, float side)
        {
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(side * (Length * 0.5f + 0.1f), 0.75f, 0f);
            col.size = new Vector3(0.4f, 1.5f, Width);
            // The bar is hinged at one end: it lifts when the gate opens.
            var hinge = new GameObject("Gate").transform;
            hinge.SetParent(root, false);
            hinge.localPosition = new Vector3(side * (Length * 0.5f + 0.1f), 0.9f, -Width * 0.5f);
            var bar = Part(hinge, new Vector3(0f, 0f, Width * 0.5f), new Vector3(0.25f, 0.25f, Width), Materials.For(Palette.Hex("D8322A")));
            for (int i = 0; i < 4; i++)
                Part(bar.transform, new Vector3(0f, 0f, -0.375f + i * 0.25f), new Vector3(1.05f, 1.05f, 0.1f), Materials.For(Palette.White));
            return (col, hinge);
        }

        static GameObject Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        void OnDisable()
        {
            if (_instance == this)
                _instance = null;
        }

        /// <summary>After each physics step: take the deck's speed back off the riders, so their own driving only ever sees their speed on the deck.</summary>
        System.Collections.IEnumerator AfterPhysics()
        {
            var wait = new WaitForFixedUpdate();
            while (true)
            {
                yield return wait;
                foreach (var (rb, carry) in _carried)
                    if (rb != null && !rb.isKinematic)
                        rb.linearVelocity -= carry;
                _carried.Clear();
            }
        }

        void SetGates()
        {
            _gateWest.enabled = State != Phase.AtWest;
            _gateEast.enabled = State != Phase.AtEast;
        }

        /// <summary>One frame. player: the player's body (car or on foot), so someone walking on is carried too.</summary>
        public void Tick(float dt, Rigidbody player)
        {
            _walker = player;
            FrameDelta = _body.transform.position - _lastShown;
            _lastShown = _body.transform.position;
            // Gate bars swing up when open.
            _barWest.localRotation = Quaternion.RotateTowards(_barWest.localRotation, Quaternion.Euler(_gateWest.enabled ? 0f : -80f, 0f, 0f), 160f * dt);
            _barEast.localRotation = Quaternion.RotateTowards(_barEast.localRotation, Quaternion.Euler(_gateEast.enabled ? 0f : -80f, 0f, 0f), 160f * dt);
            bool playerAboard = player != null && DeckAt(player.position);
            if (Moving)
            {
                if ((_wake -= dt) <= 0f)
                {
                    _wake = 0.12f;
                    float stern = State == Phase.ToEast ? -1f : 1f;
                    Effects.Splash(_body.position + new Vector3(stern * (Length * 0.5f + 1f), 0f, Random.Range(-Width * 0.4f, Width * 0.4f)), 1.5f);
                }
                _playerRode |= playerAboard;
                return;
            }
            // Docked: wait a while for passengers; once someone is properly aboard it leaves promptly.
            _timer -= dt;
            bool fullyAboard = playerAboard && Mathf.Abs(player.position.x - _body.position.x) < Length * 0.5f - 2.2f;
            _aboard = fullyAboard ? _aboard + dt : 0f;
            if (_aboard > BoardedWait || _timer <= 0f && !GateBusy())
                Depart();
        }

        /// <summary>Something halfway through the open gate: hold on (a few seconds at most).</summary>
        bool GateBusy()
        {
            if (_timer < -6f)
                return false;
            float side = State == Phase.AtWest ? -1f : 1f;
            var at = _body.position + new Vector3(side * (Length * 0.5f), 0.8f, 0f);
            return Physics.CheckBox(at, new Vector3(2.4f, 0.7f, Width * 0.5f - 0.3f), Quaternion.identity, Layers.CarMask, QueryTriggerInteraction.Ignore);
        }

        void Depart()
        {
            State = State == Phase.AtWest ? Phase.ToEast : Phase.ToWest;
            _aboard = 0f;
            _playerRode = false;
            SetGates();
            Sound.Play(Sfx.BoatHorn, _body.position, 0.9f, 0.9f);
        }

        void FixedUpdate()
        {
            if (_body == null || !Moving)
                return;
            float span = Vector3.Distance(_west, _east);
            _t = Mathf.MoveTowards(_t, State == Phase.ToEast ? 1f : 0f, Speed * Time.fixedDeltaTime / span);
            var target = Vector3.Lerp(_west, _east, _t);
            var delta = target - _body.position;
            // Everything on the deck goes with it (there's no friction to carry it otherwise).
            _riders.Clear();
            int n = Physics.OverlapBoxNonAlloc(_body.position + Vector3.up, new Vector3(Length * 0.5f, 1.5f, Width * 0.5f - 0.2f), _hits, Quaternion.identity, Layers.CarMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var rb = _hits[i].attachedRigidbody;
                if (rb != null && rb != _body && !_riders.Contains(rb))        // wrecks (kinematic) ride along too
                    _riders.Add(rb);
            }
            if (_walker != null && !_riders.Contains(_walker) && DeckAt(_walker.position))
                _riders.Add(_walker);
            // Moving bodies are carried by speed (it keeps them as smooth as the deck); it comes off again after the step.
            var carry = delta / Time.fixedDeltaTime;
            foreach (var rb in _riders)
            {
                if (rb.isKinematic)
                    rb.position += delta;
                else
                {
                    rb.linearVelocity += carry;
                    _carried.Add((rb, carry));
                }
            }
            _body.MovePosition(target);
            if (_t <= 0f || _t >= 1f)
            {
                State = _t >= 1f ? Phase.AtEast : Phase.AtWest;
                _timer = Wait;
                // Whoever just arrived is not boarding: no quick departure until they have stepped off (or someone new gets on).
                _aboard = float.NegativeInfinity;
                if (_playerRode)
                    PlayerCrossings++;
                _playerRode = false;
                SetGates();
                Sound.Play(Sfx.Thud, _body.position, 0.7f, 0.7f);
            }
        }
    }
}
