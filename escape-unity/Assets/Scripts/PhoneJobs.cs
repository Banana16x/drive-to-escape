using System;
using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Phone-booth jobs. A few red phone booths stand on the pavements; now and then the one
    /// nearest you starts ringing. Pull up beside it (or walk up) to answer: a voice gives you a
    /// quick job against the clock - smash things, hit jump ramps, thread near misses, reach a
    /// marker across town, or shake the police - and pays cash when it's done.
    /// </summary>
    public class PhoneJobs : MonoBehaviour
    {
        public enum JobKind { Smash, Jumps, NearMisses, Reach, Evade }

        const int BoothCount = 6;
        const float FirstRing = 30f, NextRing = 25f, RingFor = 50f, AnswerRadius = 7f;

        class Booth
        {
            public Vector3 At;
            public Light Lamp;
            public Transform Handset;
        }

        enum State { Quiet, Ringing, Working }

        public event Action<int, string> Paid;      // cash, what the job was
        public event Action<string> Failed;
        public event Action<string> Started;        // the job, as told on the phone

        /// <summary>Banner text while a job is on (null otherwise) and how much of its time is left (0..1).</summary>
        public string Objective { get; private set; }
        public float Progress01 { get; private set; }
        /// <summary>Something to point the player at: the ringing booth, or the job's marker.</summary>
        public Vector3? MarkerPos { get; private set; }
        public string MarkerLabel { get; private set; }
        public bool Ringing => _state == State.Ringing;
        public bool Working => _state == State.Working;
        public JobKind Kind => _kind;
        public int BoothTotal => _booths.Count;
        public Vector3? RingingBooth => _state == State.Ringing ? _booths[_ringing].At : null;

        World _world;
        readonly List<Booth> _booths = new();
        State _state;
        float _timer = FirstRing, _beep, _total;
        int _ringing = -1, _need, _startCount, _pay;
        JobKind _kind;
        Vector3 _goal;
        GameObject _goalRing;

        public void Init(World world)
        {
            _world = world;
            for (int tries = 0; tries < 500 && _booths.Count < BoothCount; tries++)
            {
                int bx = UnityEngine.Random.Range(0, World.BlocksPerSide), by = UnityEngine.Random.Range(0, World.BlocksPerSide);
                if (world.DistrictAt(World.BlockCenter(bx, by)) is not (District.Downtown or District.Suburb or District.Industrial))
                    continue;
                var tile = new Vector2Int(bx * World.Block + UnityEngine.Random.Range(1, 4), by * World.Block);
                var road = World.TileCenter(tile);
                var side = UnityEngine.Random.value < 0.5f ? Vector3.forward : Vector3.back;
                var spot = road + side * 9.7f;
                spot.y = 0f;
                // (The pavement on the far side belongs to the next block: check where the booth actually stands.)
                if (world.DistrictAt(spot) is not (District.Downtown or District.Suburb or District.Industrial))
                    continue;
                if (world.TileAt(tile) != Tile.Road || world.IsBridge(tile) || World.IsBlocked(spot, 1.4f) || world.IsWater(spot)
                    || world.NearRail(spot, 6f) || _booths.Exists(b => Vector3.Distance(b.At, spot) < 170f))
                    continue;
                _booths.Add(Build(spot + Vector3.up * World.Curb, -side));
            }
        }

        Booth Build(Vector3 at, Vector3 toRoad)
        {
            var root = new GameObject("PhoneBooth").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(at, Quaternion.LookRotation(toRoad));
            var red = Palette.Hex("D8322A");
            // Four corner posts, glass all round, a roof with a white sign band, and the phone inside.
            foreach (var (x, z) in new[] { (-0.55f, -0.55f), (0.55f, -0.55f), (-0.55f, 0.55f), (0.55f, 0.55f) })
                Part(root, new Vector3(x, 1.25f, z), new Vector3(0.14f, 2.5f, 0.14f), Materials.For(red));
            Part(root, new Vector3(0f, 1.25f, 0f), new Vector3(1.05f, 2.1f, 1.05f), Materials.GlowShared(new Color(0.6f, 0.85f, 1f, 0.28f)));
            Part(root, new Vector3(0f, 2.6f, 0f), new Vector3(1.4f, 0.22f, 1.4f), Materials.For(red));
            Part(root, new Vector3(0f, 2.36f, 0f), new Vector3(1.3f, 0.26f, 1.3f), Materials.For(Palette.White));
            Part(root, new Vector3(0f, 0.08f, 0f), new Vector3(1.3f, 0.16f, 1.3f), Materials.For(Palette.Hex("2A2C33")));
            Part(root, new Vector3(0f, 1.3f, -0.38f), new Vector3(0.4f, 0.6f, 0.16f), Materials.For(Palette.Hex("2A2C33")));
            var handset = Part(root, new Vector3(0f, 3.5f, 0f), new Vector3(0.9f, 0.32f, 0.32f), Materials.Emissive(Palette.Accent, 2.4f));
            handset.SetActive(false);
            var lamp = new GameObject("BoothLamp").AddComponent<Light>();
            lamp.transform.SetParent(root, false);
            lamp.transform.localPosition = Vector3.up * 3f;
            lamp.type = LightType.Point;
            lamp.range = 9f;
            lamp.color = Palette.Accent;
            lamp.shadows = LightShadows.None;
            lamp.intensity = 0f;
            return new Booth { At = new Vector3(at.x, 0f, at.z), Lamp = lamp, Handset = handset.transform };
        }

        static GameObject Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>For tests: make the booth nearest to p ring now.</summary>
        public bool DebugRing(Vector3 p) => _state == State.Quiet && Ring(p, 0f, 9999f);

        /// <summary>For tests: answer the ringing phone with this job.</summary>
        public void DebugAnswer(JobKind kind, RunStats run, bool police, int stars) => Answer(_booths[_ringing].At, run, police, stars, kind);

        /// <summary>
        /// One frame. paused: something bigger has the banner (a bank job, a street race, a taxi fare) -
        /// no new calls come in and a job's clock stands still.
        /// </summary>
        public void Tick(float dt, Vector3 player, float speed, bool flying, RunStats run, bool police, int stars, bool paused)
        {
            Objective = null;
            MarkerPos = null;
            switch (_state)
            {
                case State.Quiet:
                    if (!paused && (_timer -= dt) <= 0f)
                        _timer = Ring(player, 35f, 260f) ? RingFor : 8f;
                    break;

                case State.Ringing:
                {
                    var b = _booths[_ringing];
                    // Ring ring... ring ring: the lamp flashes and a handset bobs over the booth.
                    bool on = Time.time % 2.2f < 0.9f && Time.time % 0.3f < 0.15f;
                    b.Lamp.intensity = on ? 4f : 0.6f;
                    b.Handset.localPosition = new Vector3(0f, 3.5f + Mathf.Sin(Time.time * 5f) * 0.18f, 0f);
                    b.Handset.Rotate(0f, 140f * dt, 0f);
                    float d = Flat(player - b.At).magnitude;
                    if ((_beep -= dt) <= 0f && d < 55f)
                    {
                        _beep = 2.2f;
                        Sound.Play(Sfx.Beep, b.At, 0.7f, 1.5f);
                        Sound.Play(Sfx.Beep, b.At, 0.5f, 1.9f);
                    }
                    MarkerPos = b.At + Vector3.up * 3.5f;
                    MarkerLabel = "PHONE";
                    if ((_timer -= dt) <= 0f || paused)
                    {
                        Hush(NextRing);                         // nobody picked up
                        break;
                    }
                    if (!flying && d < AnswerRadius && speed < 5f)
                        Answer(b.At, run, police, stars, null);
                    break;
                }

                case State.Working:
                {
                    if (!paused)
                        _timer -= dt;
                    int done = Count(run) - _startCount;
                    bool complete;
                    string what;
                    switch (_kind)
                    {
                        case JobKind.Reach:
                            complete = Flat(player - _goal).magnitude < 9f;
                            what = "GET TO THE MARKER";
                            MarkerPos = _goal + Vector3.up * 3f;
                            MarkerLabel = "JOB";
                            if (_goalRing != null)
                                _goalRing.transform.Rotate(0f, 60f * dt, 0f);
                            break;
                        case JobKind.Evade:
                            complete = done >= 1;
                            what = "LOSE THE POLICE";
                            break;
                        default:
                            complete = done >= _need;
                            what = $"{Verb(_kind)}  {Mathf.Min(done, _need)}/{_need}";
                            break;
                    }
                    Objective = $"JOB: {what}   {Mathf.CeilToInt(Mathf.Max(0f, _timer))}s";
                    Progress01 = Mathf.Clamp01(_timer / _total);
                    if (complete)
                    {
                        Paid?.Invoke(_pay, Describe(_kind, _need));
                        Hush(NextRing);
                    }
                    else if (_timer <= 0f)
                    {
                        Failed?.Invoke(Describe(_kind, _need));
                        Hush(NextRing);
                    }
                    break;
                }
            }
        }

        bool Ring(Vector3 player, float min, float max)
        {
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < _booths.Count; i++)
            {
                float d = Flat(_booths[i].At - player).magnitude;
                if (d >= min && d <= max && d < bestD)
                {
                    best = i;
                    bestD = d;
                }
            }
            if (best < 0)
                return false;
            _ringing = best;
            _state = State.Ringing;
            _timer = RingFor;
            _beep = 0f;
            _booths[best].Handset.gameObject.SetActive(true);
            return true;
        }

        void Answer(Vector3 booth, RunStats run, bool police, int stars, JobKind? forced)
        {
            Quieten();
            // What's on offer depends on what's going on: shaking the police only makes sense in a chase.
            var kinds = new List<JobKind> { JobKind.Smash, JobKind.Jumps, JobKind.NearMisses, JobKind.Reach };
            if (police && stars >= 2)
                kinds.Add(JobKind.Evade);
            _kind = forced ?? kinds[UnityEngine.Random.Range(0, kinds.Count)];
            _need = _kind switch { JobKind.Smash => 6, JobKind.Jumps => 2, JobKind.NearMisses => 3, _ => 1 };
            _total = _kind switch { JobKind.Smash => 60f, JobKind.Jumps => 70f, JobKind.NearMisses => 60f, JobKind.Evade => 90f, _ => 45f };
            _pay = _kind switch { JobKind.Smash => 150, JobKind.Jumps => 200, JobKind.NearMisses => 200, JobKind.Evade => 300, _ => 150 };
            if (_kind == JobKind.Reach)
            {
                Vector3? goal = null;
                for (int tries = 0; tries < 20 && goal == null; tries++)
                {
                    var p = _world.RandomRoadPositionNear(booth, 260f, 420f);
                    if (p == null)
                        continue;
                    var t = World.TileOf(p.Value);
                    if ((t.x % World.Block == 0) != (t.y % World.Block == 0) && !_world.IsBridge(t) && !_world.IsWater(p.Value))
                        goal = p;
                }
                if (goal == null)
                    _kind = JobKind.Smash;                      // nowhere to send you: smash things instead
                else
                {
                    _goal = new Vector3(goal.Value.x, 0f, goal.Value.z);
                    float trip = Flat(_goal - booth).magnitude;
                    _total = 12f + trip / 16f;                  // tight, but a clean drive makes it
                    _pay = Mathf.RoundToInt((100f + trip * 0.35f) / 10f) * 10;
                    _goalRing = GoalRing(_goal);
                }
            }
            _timer = _total;
            _startCount = Count(run);
            _state = State.Working;
            Sound.Play(Sfx.Click, booth, 1f, 0.8f);
            Started?.Invoke(Describe(_kind, _need));
        }

        int Count(RunStats run) => run == null ? 0 : _kind switch
        {
            JobKind.Smash => run.Smashed,
            JobKind.Jumps => run.Jumps,
            JobKind.NearMisses => run.NearMisses,
            JobKind.Evade => run.Evades,
            _ => 0,
        };

        static string Verb(JobKind k) => k switch { JobKind.Smash => "SMASH THINGS", JobKind.Jumps => "HIT JUMP RAMPS", JobKind.NearMisses => "NEAR MISSES", _ => "" };

        public static string Describe(JobKind k, int need) => k switch
        {
            JobKind.Smash => $"SMASH {need} THINGS",
            JobKind.Jumps => $"HIT {need} JUMP RAMPS",
            JobKind.NearMisses => $"{need} NEAR MISSES",
            JobKind.Evade => "LOSE THE POLICE",
            _ => "GET TO THE MARKER",
        };

        void Quieten()
        {
            if (_ringing >= 0 && _ringing < _booths.Count)
            {
                _booths[_ringing].Lamp.intensity = 0f;
                _booths[_ringing].Handset.gameObject.SetActive(false);
            }
        }

        void Hush(float wait)
        {
            Quieten();
            if (_goalRing != null)
                Destroy(_goalRing);
            _goalRing = null;
            _ringing = -1;
            _state = State.Quiet;
            _timer = wait;
        }

        GameObject GoalRing(Vector3 at)
        {
            var root = new GameObject("JobMarker");
            root.transform.SetParent(transform, false);
            root.transform.position = at;
            var mat = Materials.Emissive(Palette.Accent, 2f);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6f;
                var seg = Part(root.transform, new Vector3(Mathf.Cos(a) * 7f, 0.15f, Mathf.Sin(a) * 7f), new Vector3(2.4f, 0.2f, 0.5f), mat);
                seg.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg + 90f, 0f);
            }
            Part(root.transform, new Vector3(0f, 4f, 0f), new Vector3(0.5f, 8f, 0.5f), Materials.GlowShared(new Color(1f, 0.85f, 0.25f, 0.35f)));
            return root;
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
