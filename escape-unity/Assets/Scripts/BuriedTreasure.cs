using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Buried treasure, in two parts. A big green bottle with a rolled-up map in it lies at the end of one of
    /// the jetties (a pink dot on the map). Pick it up - in a car or on foot - and an X appears on the map,
    /// somewhere out in the country a long way off; a red cross of planks marks the spot on the ground. Stop
    /// on the X for a couple of seconds to dig, and up comes a chest: points, and cash stacks all round it.
    /// Once a run. Which jetty and where the X is come from the map seed.
    /// </summary>
    public class BuriedTreasure : MonoBehaviour
    {
        public const int ChestBonus = 150, Stacks = 8;
        public const float PickUp = 3.4f, DigRadius = 2.8f, DigTime = 2f, DigSpeed = 1.5f, MinApart = 300f, CashRing = 3.4f, ChestOut = 3.8f;

        Vector3 _bottleAt, _spot;
        Transform _bottle, _cross, _chest;
        float _dig, _puff;

        public bool Exists { get; private set; }
        public Vector3 BottleAt => _bottleAt;
        public Vector3 Spot => _spot;
        /// <summary>The bottle has been picked up: the X is on the map.</summary>
        public bool HaveMap { get; private set; }
        public bool Dug { get; private set; }
        /// <summary>How far the digging has got, 0-1.</summary>
        public float Digging => Mathf.Clamp01(_dig / DigTime);

        /// <summary>The player has picked up the bottle.</summary>
        public event System.Action Found;
        /// <summary>The chest is up: where its cash stacks lie.</summary>
        public event System.Action<List<Vector3>> DugUp;

        /// <summary>
        /// Where cash stack k of the chest lies: round the spot, in three quarters of a ring - the gap is where the
        /// chest comes up (ChestAt).
        /// </summary>
        /// away: the way from whoever dug to the X - the gap (and the chest) is on that side, the far side from them.
        public static Vector3 StackAt(Vector3 spot, int k, Vector3 away) =>
            spot + Quaternion.Euler(0f, Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg + 45f + k * (270f / (Stacks - 1)), 0f) * (Vector3.forward * CashRing);

        /// <summary>
        /// Where the chest comes up: in the gap in the ring of cash, on the far side of the X from whoever dug, and far
        /// enough out that even a long car parked dead on the X is not in it.
        /// </summary>
        public static Vector3 ChestAt(Vector3 spot, Vector3 away) => spot + away * ChestOut;

        /// <summary>The way the chest goes: from the digger through the X (north if they are standing right on it).</summary>
        public static Vector3 AwayFrom(Vector3 spot, Vector3 digger)
        {
            var d = new Vector3(spot.x - digger.x, 0f, spot.z - digger.z);
            return d.sqrMagnitude > 0.04f ? d.normalized : Vector3.forward;
        }

        /// <summary>
        /// Where the two parts are: the bottle at the far end of one of the jetties; the X on open ground in the middle
        /// of a block of desert or farmland, a long way from the bottle, away from the start and from everything in
        /// avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 bottle, out Vector3 spot)
        {
            var rng = new System.Random(seed ^ 0x7EA5E);
            bottle = spot = default;
            var berths = world.DockBerths;
            if (berths.Count < 2)
                return false;
            // (The berths come in pairs, one each side of a jetty, 70% of the way along it.)
            int dock = rng.Next(berths.Count / 2);
            var a = berths[dock * 2];
            var b = berths[dock * 2 + 1];
            bottle = (a.pos + b.pos) * 0.5f + a.rot * Vector3.forward * 3.2f;
            bottle.y = 0f;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var blocks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) is District.Desert or District.Farm)
                        blocks.Add(c);
                }
            for (int i = blocks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (blocks[i], blocks[j]) = (blocks[j], blocks[i]);
            }
            foreach (var c in blocks)
            {
                var p = c + new Vector3(rng.Next(-10, 11), 0f, rng.Next(-10, 11));
                var from = bottle;
                if (Vector3.Distance(p, from) < MinApart || Vector3.Distance(p, start) < 120f || World.IsBlocked(p, ChestOut + 1.7f) || world.NearRail(p, 12f)
                    || world.IsWater(p) || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), p) < 30f))
                    continue;
                spot = p;
                return true;
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out _bottleAt, out _spot))
                return;
            world.ClearScenery(_spot, ChestOut + 2.2f);
            var glass = Materials.GlowShared(new Color(0.3f, 0.8f, 0.45f, 0.8f));
            var cork = Materials.For(Palette.Hex("A8743C"));
            var paper = Materials.For(Palette.Hex("F4EBD0"));
            var red = Materials.For(Palette.Hex("D8322A"));
            var wood = Materials.For(Palette.Hex("7A4A26"));
            var gold = Materials.For(Palette.Hex("F2C230"));
            // The bottle, lying on the planks (drawn big): green glass, a cork, the rolled map inside.
            _bottle = new GameObject("MessageInABottle").transform;
            _bottle.SetParent(transform, false);
            _bottle.position = _bottleAt + Vector3.up * 0.75f;
            Part(_bottle, PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.1f, 1f, 1.1f), glass, 90f);
            Part(_bottle, PrimitiveType.Cylinder, new Vector3(0f, 0f, 1.25f), new Vector3(0.45f, 0.35f, 0.45f), glass, 90f);
            Part(_bottle, PrimitiveType.Cylinder, new Vector3(0f, 0f, 1.7f), new Vector3(0.4f, 0.14f, 0.4f), cork, 90f);
            Part(_bottle, PrimitiveType.Cylinder, new Vector3(0f, 0f, -0.1f), new Vector3(0.45f, 0.7f, 0.45f), paper, 90f);
            // The X (hidden until the map has been found): two red planks crossed on the ground.
            _cross = new GameObject("XMarksTheSpot").transform;
            _cross.SetParent(transform, false);
            _cross.position = _spot + Vector3.up * 0.06f;
            foreach (float yaw in new[] { 45f, -45f })
                Part(_cross, PrimitiveType.Cube, Vector3.zero, new Vector3(0.7f, 0.08f, 4.6f), red, 0f).localRotation = Quaternion.Euler(0f, yaw, 0f);
            _cross.gameObject.SetActive(false);
            // The chest (hidden until it is dug up): banded wood, the lid thrown back, gold to the brim.
            _chest = new GameObject("TreasureChest").transform;
            _chest.SetParent(transform, false);
            // (Where it stands is settled when it is dug up: on the far side of the X from whoever dug.)
            _chest.position = ChestAt(_spot, Vector3.forward);
            Part(_chest, PrimitiveType.Cube, new Vector3(0f, 0.55f, 0f), new Vector3(2f, 1.1f, 1.3f), wood, 0f);
            Part(_chest, PrimitiveType.Cube, new Vector3(0f, 1.12f, 0f), new Vector3(1.8f, 0.2f, 1.1f), gold, 0f);
            Part(_chest, PrimitiveType.Cube, new Vector3(0f, 1.55f, -0.85f), new Vector3(2f, 0.25f, 1.3f), wood, -65f);
            foreach (float x in new[] { -0.7f, 0.7f })
                Part(_chest, PrimitiveType.Cube, new Vector3(x, 0.55f, 0f), new Vector3(0.16f, 1.14f, 1.34f), gold, 0f);
            _chest.gameObject.SetActive(false);
            Exists = true;
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, float tilt)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(tilt, 0f, 0f);
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        /// <summary>where: the player, in a car or on foot. speed: how fast they are going (digging needs them stopped).</summary>
        public void Tick(float dt, Vector3? where, float speed)
        {
            if (!Exists || Dug || !where.HasValue)
                return;
            var p = where.Value;
            if (!HaveMap)
            {
                // The bottle: rocking a little, glinting; picked up by whoever comes right up to it.
                float away = new Vector2(p.x - _bottleAt.x, p.z - _bottleAt.z).magnitude;
                if (away < 120f)
                {
                    _bottle.rotation = Quaternion.Euler(0f, 30f + Mathf.Sin(Time.time * 0.8f) * 12f, Mathf.Sin(Time.time * 1.7f) * 8f);
                    if ((_puff -= dt) <= 0f)
                    {
                        _puff = 1.1f;
                        Effects.Sparkle(_bottleAt + Vector3.up * 1.4f, Palette.White, 3, 1.2f, Vector3.up * 1.5f);
                    }
                }
                if (away < PickUp)
                {
                    HaveMap = true;
                    _bottle.gameObject.SetActive(false);
                    _cross.gameObject.SetActive(true);
                    Sound.Play(Sfx.Quest, null, 0.8f);
                    Effects.Sparkle(_bottleAt + Vector3.up, Palette.Hex("F2C230"), 14, 3f, Vector3.up * 3f);
                    Found?.Invoke();
                }
                return;
            }
            // On the X, and stopped: dig. Move off and the hole fills in again.
            bool onIt = new Vector2(p.x - _spot.x, p.z - _spot.z).sqrMagnitude < DigRadius * DigRadius && speed < DigSpeed;
            _dig = onIt ? _dig + dt : Mathf.Max(0f, _dig - dt * 2f);
            if (onIt && (_puff -= dt) <= 0f)
            {
                _puff = 0.12f;
                Effects.Dust(_spot + new Vector3(Random.Range(-1.5f, 1.5f), 0f, Random.Range(-1.5f, 1.5f)), Vector3.up * 3f);
                Sound.Play(Sfx.Thud, _spot, 0.3f, 1.5f);
            }
            if (_dig < DigTime)
                return;
            Dug = true;
            _cross.gameObject.SetActive(false);
            // The chest: beyond the X from the digger, facing them, the lid fallen open away from them.
            var beyond = AwayFrom(_spot, p);
            _chest.SetPositionAndRotation(ChestAt(_spot, beyond), Quaternion.LookRotation(-beyond));
            _chest.gameObject.SetActive(true);
            Sound.Play(Sfx.Unlock, null, 0.9f);
            Sound.Play(Sfx.Cash, _spot, 0.9f);
            Effects.Sparkle(_spot + Vector3.up * 1.5f, Palette.Hex("F2C230"), 30, 6f, Vector3.up * 5f);
            var stacks = new List<Vector3>();
            for (int k = 0; k < Stacks; k++)
                stacks.Add(StackAt(_spot, k, beyond));
            DugUp?.Invoke(stacks);
        }
    }
}
