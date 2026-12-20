using System;
using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The bank job: a tip-off marks a downtown vault (a gold ring with a light pillar).
    /// Hold still in the ring to crack it (stars jump, the police know where you are),
    /// then carry the cash bags on your roof to a hideout garage across town. Hard crashes
    /// knock bags off (drive back over them). The hideout only opens when no police are
    /// close. Busted or wrecked before you get there: the loot is gone with the run.
    /// GameManager ticks it and applies the results (stars, cash, HUD).
    /// </summary>
    public class HeistJob : MonoBehaviour
    {
        enum State { Waiting, Offered, Cracking, Carrying }

        const float FirstOffer = 25f, NextOffer = 20f;
        const float RingRadius = 6f, CrackTime = 4f, CrackMaxKmh = 8f;
        const float HideoutClear = 35f, HideoutForceOpen = 30f, BagPickup = 2.8f, BagLife = 20f;
        public const int MaxBags = 5;

        public event Action Offered, Cracked;
        public event Action<int> Banked;

        /// <summary>The banner line (null when there's no job on).</summary>
        public string Objective { get; private set; }
        public float Progress01 { get; private set; }
        public int Loot { get; private set; }
        /// <summary>Where the edge-of-screen marker should point (null when idle).</summary>
        public Vector3? MarkerPos { get; private set; }
        public string MarkerLabel { get; private set; }

        World _world;
        State _state = State.Waiting;
        float _timer, _crack, _carryTime, _beep;
        Vector3 _bank, _hideout;
        GameObject _bankRing, _hideRing;
        Renderer _hideRingRenderer;
        readonly List<Transform> _roofBags = new();
        readonly List<(Transform bag, int value, float until, float pickable)> _dropped = new();
        Transform _carrier;
        float _carrierTop;
        (Mesh mesh, Material[] mats) _bagModel;
        Material _gold, _green, _red;

        public void Init(World world)
        {
            _world = world;
            _timer = FirstOffer;
            _bagModel = VoxelArt.CashStack();
            _gold = Materials.Glow(new Color(1f, 0.8f, 0.2f, 0.55f));
            _green = Materials.Glow(new Color(0.3f, 1f, 0.45f, 0.55f));
            _red = Materials.Glow(new Color(1f, 0.25f, 0.2f, 0.55f));
        }

        /// <summary>Minimap: the vault (gold) or the hideout (green) while a job is on.</summary>
        public IEnumerable<(Vector3 pos, bool hideout)> Positions
        {
            get
            {
                if (_state is State.Offered or State.Cracking)
                    yield return (_bank, false);
                if (_state == State.Carrying)
                    yield return (_hideout, true);
            }
        }

        public void Tick(float dt, float runTime, Vector3 player, float speedKmh, bool onFoot, Transform carrier, float carrierTop, bool policeNear, Func<Vector3, float, bool> anyCopWithin)
        {
            _carrier = carrier;
            _carrierTop = carrierTop;
            switch (_state)
            {
                case State.Waiting:
                    Objective = null;
                    MarkerPos = null;
                    if ((_timer -= dt) <= 0f && runTime >= FirstOffer)
                        TryOffer(player);
                    break;
                case State.Offered:
                case State.Cracking:
                    MarkerPos = _bank + Vector3.up * 3f;
                    MarkerLabel = "BANK";
                    bool inside = Flat(player - _bank).magnitude < RingRadius && (onFoot || speedKmh < CrackMaxKmh);
                    if (inside)
                    {
                        _state = State.Cracking;
                        _crack += dt;
                        // The alarm beeps faster as the vault gives.
                        if ((_beep -= dt) <= 0f)
                        {
                            _beep = Mathf.Lerp(0.5f, 0.12f, _crack / CrackTime);
                            Sound.Play(Sfx.Beep, _bank, 0.6f, 1f + _crack / CrackTime);
                        }
                    }
                    Progress01 = Mathf.Clamp01(_crack / CrackTime);
                    Objective = _state == State.Cracking && inside ? "CRACKING THE VAULT... STAY IN THE RING" : "BANK JOB: PARK IN THE GOLD RING DOWNTOWN";
                    Spin(_bankRing, dt);
                    if (_crack >= CrackTime)
                        CrackOpen();
                    break;
                case State.Carrying:
                    _carryTime += dt;
                    MarkerPos = _hideout + Vector3.up * 3f;
                    MarkerLabel = "HIDEOUT";
                    bool clear = !anyCopWithin(_hideout, HideoutClear) || _carryTime > HideoutForceOpen;
                    _hideRingRenderer.sharedMaterial = clear ? _green : _red;
                    Spin(_hideRing, dt);
                    Progress01 = 1f;
                    Objective = clear
                        ? $"LOOT ${Loot}: GET TO THE HIDEOUT"
                        : $"LOOT ${Loot}: HIDEOUT IS HOT - SHAKE THE COPS NEARBY";
                    if (clear && Flat(player - _hideout).magnitude < RingRadius)
                        Bank();
                    break;
            }
            CollectDropped(player);
        }

        void TryOffer(Vector3 player)
        {
            if (FindSpot(player, d => d == District.Downtown, 120f, 300f, out _bank))
            {
                _state = State.Offered;
                _crack = 0f;
                _bankRing = Ring(_bank, _gold, out _);
                Offered?.Invoke();
            }
            else
                _timer = 5f;                                          // nowhere suitable just now: try again soon
        }

        void CrackOpen()
        {
            Destroy(_bankRing);
            Loot = 0;
            _carryTime = 0f;
            Cracked?.Invoke();                                        // GameManager adds stars and sets Loot
            if (!FindSpot(_bank, d => d is District.Suburb or District.Farm or District.Industrial, 220f, 520f, out _hideout)
                && !FindSpot(_bank, d => d != District.Water && d != District.Downtown, 150f, 700f, out _hideout))
                _hideout = _bank;                                     // (never happens on a normal map)
            _hideRing = Ring(_hideout, _green, out _hideRingRenderer);
            _state = State.Carrying;
            Effects.Shake(0.5f);
            Sound.Play(Sfx.ImpactHeavy, _bank, 1f, 0.7f);
            Effects.Sparkle(_bank + Vector3.up, Palette.Accent, 50, 5f);
        }

        /// <summary>GameManager sets how much was in the vault; the bags appear on the roof.</summary>
        public void SetLoot(int amount)
        {
            Loot = amount;
            RebuildBags();
        }

        void Bank()
        {
            int amount = Loot;
            Destroy(_hideRing);
            ClearBags();
            Loot = 0;
            _state = State.Waiting;
            _timer = NextOffer;
            Objective = null;
            MarkerPos = null;
            Effects.Sparkle(_hideout + Vector3.up, Palette.Accent, 60, 5f);
            Sound.Play(Sfx.Door, _hideout, 1f, 0.7f);
            Sound.Play(Sfx.Unlock);
            Banked?.Invoke(amount);
        }

        /// <summary>A hard crash knocks a bag off the roof onto the road (10% of the loot).</summary>
        public void OnCrash(float impact, Vector3 at)
        {
            if (_state != State.Carrying || impact <= 14f || Loot <= 50)
                return;
            int value = Mathf.Max(50, Loot / 10);
            Loot -= value;
            var bag = MakeBag("DroppedBag");
            // Flung onto the road a few metres away: you have to drive back for it.
            var spot = at;
            for (int tries = 0; tries < 8; tries++)
            {
                var c = at + Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward * UnityEngine.Random.Range(5f, 8f);
                if (_world.TileAt(World.TileOf(c)) == Tile.Road && !World.IsBlocked(c, 0.8f) && !_world.IsWater(c))
                {
                    spot = c;
                    break;
                }
            }
            spot.y = 0.6f;
            bag.position = spot;
            _dropped.Add((bag, value, Time.time + BagLife, Time.time + 1f));
            RebuildBags();
            Sound.Play(Sfx.Cash, at, 0.8f, 0.7f);
        }

        void CollectDropped(Vector3 player)
        {
            for (int i = _dropped.Count - 1; i >= 0; i--)
            {
                var (bag, value, until, pickable) = _dropped[i];
                if (bag == null)
                {
                    _dropped.RemoveAt(i);
                    continue;
                }
                bag.rotation = Quaternion.Euler(0f, Time.time * 150f, 0f);
                bool pick = _state == State.Carrying && Time.time >= pickable && Flat(player - bag.position).magnitude < BagPickup;
                if (pick || Time.time > until)
                {
                    if (pick)
                    {
                        Loot += value;
                        RebuildBags();
                        Sound.Play(Sfx.Cash, bag.position);
                    }
                    Destroy(bag.gameObject);
                    _dropped.RemoveAt(i);
                }
            }
        }

        void LateUpdate()
        {
            // The bags ride on whatever is carrying the player (car roof or their back).
            if (_carrier == null)
                return;
            for (int i = 0; i < _roofBags.Count; i++)
            {
                var b = _roofBags[i];
                b.position = _carrier.position + Vector3.up * (_carrierTop + 0.38f * i) + _carrier.right * ((i % 2) * 0.5f - 0.25f);
                b.rotation = _carrier.rotation;
            }
        }

        void RebuildBags()
        {
            int want = Mathf.Clamp(Mathf.CeilToInt(Loot / 250f), Loot > 0 ? 1 : 0, MaxBags);
            while (_roofBags.Count < want)
                _roofBags.Add(MakeBag("RoofBag"));
            while (_roofBags.Count > want)
            {
                Destroy(_roofBags[^1].gameObject);
                _roofBags.RemoveAt(_roofBags.Count - 1);
            }
        }

        void ClearBags()
        {
            foreach (var b in _roofBags)
                if (b != null)
                    Destroy(b.gameObject);
            _roofBags.Clear();
        }

        Transform MakeBag(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * 0.9f;
            go.AddComponent<MeshFilter>().sharedMesh = _bagModel.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = _bagModel.mats;
            return go.transform;
        }

        /// <summary>A glowing ring on the road with a tall light pillar you can see over the rooftops.</summary>
        GameObject Ring(Vector3 at, Material mat, out Renderer ringRenderer)
        {
            var root = new GameObject("JobMarker");
            root.transform.SetParent(transform, false);
            root.transform.position = at;
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(root.transform, false);
            disc.transform.localPosition = Vector3.up * 0.06f;
            disc.transform.localScale = new Vector3(RingRadius * 2f, 0.03f, RingRadius * 2f);
            ringRenderer = disc.GetComponent<MeshRenderer>();
            ringRenderer.sharedMaterial = mat;
            ringRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pillar.GetComponent<Collider>());
            pillar.transform.SetParent(root.transform, false);
            pillar.transform.localPosition = Vector3.up * 15f;
            pillar.transform.localScale = new Vector3(0.7f, 15f, 0.7f);
            var pr = pillar.GetComponent<MeshRenderer>();
            pr.sharedMaterial = mat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return root;
        }

        static void Spin(GameObject ring, float dt)
        {
            if (ring == null)
                return;
            float s = 1f + Mathf.Sin(Time.time * 4f) * 0.05f;
            ring.transform.localScale = new Vector3(s, 1f, s);
        }

        /// <summary>A mid-block road tile (never a junction or bridge) in a matching district, minDist-maxDist from origin.</summary>
        bool FindSpot(Vector3 origin, Func<District, bool> districtOk, float minDist, float maxDist, out Vector3 spot)
        {
            var options = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
            for (int bx = 0; bx < World.BlocksPerSide; bx++)
            {
                if (!districtOk(_world.DistrictAt(World.BlockCenter(bx, by))))
                    continue;
                var tile = new Vector2Int(bx * World.Block + 2, by * World.Block);
                if (_world.TileAt(tile) != Tile.Road || _world.IsBridge(tile))
                    continue;
                var p = World.TileCenter(tile);
                float d = Flat(p - origin).magnitude;
                if (d >= minDist && d <= maxDist && !_world.IsWater(p))
                    options.Add(p);
            }
            spot = options.Count > 0 ? options[UnityEngine.Random.Range(0, options.Count)] : default;
            return options.Count > 0;
        }

        void OnDestroy()
        {
            foreach (var m in new[] { _gold, _green, _red })
                if (m != null)
                    Destroy(m);
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
