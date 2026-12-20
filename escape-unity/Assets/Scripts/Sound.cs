using System;
using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    public enum Sfx
    {
        Impact, ImpactHeavy, Explosion, Cash, Heart, Quest, Click, Whoosh, Splash, Beep,
        Portal, Zap, Cloak, Ice, Stomp, Rocket, Door, Repair, Ramp, Thud, Unlock, Thunder, Drift, Gunshot, Hurt, Ricochet,
        Pop, Honk, Backfire, BlowOff, AirHorn, Jingle, ClownHorn, Whoop, BoatHorn, RadioChirp, Note,
    }

    public enum EngineSound { Petrol, Diesel, Electric, Jet, Rotor, Boat }

    /// <summary>
    /// All of the game's audio, synthesised in code when the game starts (so every
    /// sound is original and nothing needs licensing): engine loops with gear
    /// changes, sirens, skids, crashes, pickups, ability effects and two chiptune
    /// music loops. One-shots come from a small pool of AudioSources; looping
    /// sounds are attached to the object that makes them. Volumes come from the
    /// player's settings (master, music, effects).
    /// </summary>
    public class Sound : MonoBehaviour
    {
        const int Rate = 22050;
        const int PoolSize = 20;

        public static Sound Instance { get; private set; }

        readonly Dictionary<Sfx, AudioClip> _clips = new();
        readonly Dictionary<EngineSound, AudioClip> _engines = new();
        AudioClip _turbo, _gravel;
        AudioClip _siren, _skid, _menuMusic, _runMusic, _ambience, _rain, _wind, _fire;
        AudioSource[] _pool;
        int _next;
        AudioSource _music, _ambient;
        readonly AudioSource[] _layers = new AudioSource[2];
        AudioClip[] _layerClips;
        // Radio stations: each a song with its own two intensity layers (same tempo and length).
        (string name, AudioClip song, AudioClip[] layers)[] _stations;
        int _station;
        float _intensity;
        readonly Dictionary<Sfx, float> _lastPlayed = new();

        public static float Effects => GraphicsQuality.Settings != null ? GraphicsQuality.Settings.effectsVolume : 1f;
        static float MusicVolume => GraphicsQuality.Settings != null ? GraphicsQuality.Settings.musicVolume : 0.6f;

        public static void Create()
        {
            if (Instance != null)
                return;
            Instance = new GameObject("Sound").AddComponent<Sound>();
            DontDestroyOnLoad(Instance.gameObject);
        }

        void Awake()
        {
            BuildClips();
            _pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("OneShot");
                go.transform.SetParent(transform, false);
                _pool[i] = go.AddComponent<AudioSource>();
                _pool[i].playOnAwake = false;
                _pool[i].ignoreListenerPause = true;      // menu clicks still play while the game is paused
                Configure3D(_pool[i]);
            }
            _music = gameObject.AddComponent<AudioSource>();
            _music.loop = true;
            _music.playOnAwake = false;
            _music.spatialBlend = 0f;
            _music.ignoreListenerPause = true;
            for (int i = 0; i < _layers.Length; i++)
            {
                _layers[i] = gameObject.AddComponent<AudioSource>();
                _layers[i].loop = true;
                _layers[i].playOnAwake = false;
                _layers[i].spatialBlend = 0f;
                _layers[i].ignoreListenerPause = true;
                _layers[i].volume = 0f;
                _layers[i].clip = _layerClips[i];
            }
            _ambient = gameObject.AddComponent<AudioSource>();
            _ambient.loop = true;
            _ambient.clip = _ambience;
            _ambient.spatialBlend = 0f;
            _ambient.ignoreListenerPause = true;
            ApplyVolumes();
        }

        /// <summary>Falls off over a screen or two, so distant crashes are quieter.</summary>
        static void Configure3D(AudioSource s)
        {
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 12f;
            s.maxDistance = 90f;
            s.dopplerLevel = 0f;
        }

        /// <summary>Re-reads the settings; call after the player changes a volume.</summary>
        public static void ApplyVolumes()
        {
            AudioListener.volume = GraphicsQuality.Settings != null ? GraphicsQuality.Settings.masterVolume : 1f;
            if (Instance == null)
                return;
            Instance._music.volume = 0.5f * MusicVolume;
            Instance._ambient.volume = 0.25f * Effects;
        }

        // --- Public API ---

        /// <summary>Plays a one-shot. With a position it is 3D (quieter far away); without, it plays flat.</summary>
        public static void Play(Sfx id, Vector3? at = null, float volume = 1f, float pitch = 1f)
        {
            var s = Instance;
            if (s == null || !s._clips.TryGetValue(id, out var clip))
                return;
            // The same sound many times in one frame (a pile-up) only plays once.
            if (s._lastPlayed.TryGetValue(id, out float last) && Time.unscaledTime - last < 0.04f)
                return;
            s._lastPlayed[id] = Time.unscaledTime;
            var src = s._pool[s._next];
            s._next = (s._next + 1) % PoolSize;
            src.transform.position = at ?? Vector3.zero;
            src.spatialBlend = at.HasValue ? 0.85f : 0f;
            src.pitch = pitch * UnityEngine.Random.Range(0.95f, 1.05f);
            src.volume = Mathf.Clamp01(volume) * Effects;
            src.clip = clip;
            src.Play();
        }

        /// <summary>A looping source on an object (engine, siren, skid). Not playing until you call Play().</summary>
        public static AudioSource AddLoop(GameObject owner, AudioClip clip, bool spatial)
        {
            var src = owner.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.volume = 0f;
            src.spatialBlend = spatial ? 1f : 0f;
            Configure3D(src);
            return src;
        }

        public static AudioClip Engine(EngineSound e) => Instance != null && Instance._engines.TryGetValue(e, out var c) ? c : null;
        public static AudioClip Siren => Instance?._siren;
        public static AudioClip Skid => Instance?._skid;
        public static AudioClip Turbo => Instance?._turbo;
        /// <summary>Tyres scrabbling on sand, dirt or grass: a low gravelly rumble instead of a squeal.</summary>
        public static AudioClip GravelSkid => Instance?._gravel;
        public static AudioClip RainLoop => Instance?._rain;
        public static AudioClip WindLoop => Instance?._wind;
        public static AudioClip FireLoop => Instance?._fire;

        /// <summary>Switches between the calm menu loop and the driving loop.</summary>
        /// <summary>Next radio station (during a run): switches the song and its layers in step. Returns its name.</summary>
        public static string NextStation()
        {
            var s = Instance;
            if (s == null)
                return "";
            s._station = (s._station + 1) % s._stations.Length;
            bool running = s._music.clip != s._menuMusic;
            if (running)
            {
                float intensity = s._intensity;
                s._music.clip = null;                 // force Music() to restart with the new station
                Music(run: true);
                s._intensity = intensity;
            }
            return s._stations[s._station].name;
        }

        public static void Music(bool run)
        {
            var s = Instance;
            if (s == null)
                return;
            var clip = run ? s._stations[s._station].song : s._menuMusic;
            if (s._music.clip != clip)
            {
                s._music.clip = clip;
                s._music.Play();
                for (int i = 0; i < s._layers.Length; i++)
                {
                    var layer = s._layers[i];
                    layer.volume = 0f;
                    if (run)
                        layer.clip = s._stations[s._station].layers[i];
                    if (run)
                    {
                        layer.timeSamples = 0;
                        layer.Play();               // started together, so they stay in step with the song
                    }
                    else
                        layer.Stop();
                }
                s._intensity = 0f;
            }
            if (!s._ambient.isPlaying)
                s._ambient.Play();
        }

        /// <summary>
        /// How hot the chase is, 0..2: extra drum and synth layers fade in over the run
        /// music (layer 1 from 1, layer 2 from 2). Call every frame during a run.
        /// </summary>
        public static void SetIntensity(float level) { if (Instance != null) Instance._intensity = level; }

        void Update()
        {
            if (_music == null || _stations == null || _music.clip != _stations[_station].song)
                return;
            for (int i = 0; i < _layers.Length; i++)
            {
                var layer = _layers[i];
                if (layer == null || layer.clip == null)
                    continue;
                float want = Mathf.Clamp01(_intensity - i) * 0.5f * MusicVolume;
                layer.volume = Mathf.MoveTowards(layer.volume, want, Time.unscaledDeltaTime * 0.25f);
                // Keep locked to the song (they can drift apart after a pause or a hitch).
                if (layer.isPlaying && Mathf.Abs(layer.timeSamples - _music.timeSamples) > Rate / 20)
                    layer.timeSamples = _music.timeSamples % layer.clip.samples;
            }
        }

        // --- Synthesis ---

        void BuildClips()
        {
            var rng = new System.Random(1234);
            float Noise() => (float)rng.NextDouble() * 2f - 1f;

            _clips[Sfx.Impact] = Clip("impact", 0.45f, t =>
                Mathf.Sin(2 * Mathf.PI * 70 * t) * Mathf.Exp(-t * 18) * 0.7f
                + Noise() * Mathf.Exp(-t * 28) * 0.5f
                + (Mathf.Sin(2 * Mathf.PI * 830 * t) + Mathf.Sin(2 * Mathf.PI * 1370 * t)) * Mathf.Exp(-t * 14) * 0.12f);
            _clips[Sfx.ImpactHeavy] = LowPass(Clip("impactHeavy", 0.8f, t =>
                Mathf.Sin(2 * Mathf.PI * 48 * t) * Mathf.Exp(-t * 7) * 0.9f
                + Noise() * Mathf.Exp(-t * 9) * 0.7f
                + (Mathf.Sin(2 * Mathf.PI * 610 * t) + Mathf.Sin(2 * Mathf.PI * 1130 * t)) * Mathf.Exp(-t * 8) * 0.15f), 0.35f);
            _clips[Sfx.Explosion] = LowPass(Clip("explosion", 2.2f, t =>
                Mathf.Min(1f, t * 200f) * (Noise() * Mathf.Exp(-t * 2.4f) + Mathf.Sin(2 * Mathf.PI * 38 * t) * Mathf.Exp(-t * 3f) * 0.8f)), 0.08f);
            _clips[Sfx.Cash] = Clip("cash", 0.32f, t =>
                Square(t < 0.07f ? 988 : 1319, t, 0.5f) * (t < 0.07f ? 0.35f : 0.35f * Mathf.Exp(-(t - 0.07f) * 9)));
            _clips[Sfx.Heart] = Notes("heart", new[] { 523f, 659f, 784f, 1047f }, 0.07f, 0.3f, Triangle);
            _clips[Sfx.Quest] = Notes("quest", new[] { 523f, 659f, 784f, 1047f, 784f, 1047f }, 0.11f, 0.5f, (f, t) => Square(f, t, 0.25f) * 0.6f);
            _clips[Sfx.Unlock] = Notes("unlock", new[] { 392f, 523f, 659f, 784f, 1047f, 1319f }, 0.08f, 0.7f, (f, t) => Square(f, t, 0.25f) * 0.6f);
            _clips[Sfx.Click] = Clip("click", 0.05f, t => Mathf.Sin(2 * Mathf.PI * 1500 * t) * (1 - t / 0.05f) * 0.4f);
            // One clear note with a soft start and a ring to it (the musical crossing plays it at different pitches).
            _clips[Sfx.Note] = Clip("note", 0.42f, t => (Triangle(392f, t) * 0.8f + Mathf.Sin(2 * Mathf.PI * 784f * t) * 0.2f) * 0.34f * Mathf.Min(1f, t * 90f) * (1f - t / 0.42f));
            _clips[Sfx.Beep] = Clip("beep", 0.09f, t => Square(880, t, 0.5f) * 0.25f * (1 - t / 0.09f));
            _clips[Sfx.Whoosh] = Sweep("whoosh", 0.7f, 0.05f, 0.5f, Noise, 0.6f);
            _clips[Sfx.Rocket] = LowPass(Clip("rocket", 1.1f, t =>
                (Noise() * 0.8f + Saw(70, t) * 0.4f) * Mathf.Min(1f, t * 20f) * Mathf.Exp(-t * 1.6f)), 0.25f);
            _clips[Sfx.Splash] = LowPass(Clip("splash", 0.8f, t => Noise() * Mathf.Min(1, t * 80) * Mathf.Exp(-t * 5f) * 0.8f), 0.3f);
            _clips[Sfx.Portal] = Clip("portal", 1.3f, t =>
            {
                float f = 180f + 1400f * t * t;
                return (Mathf.Sin(2 * Mathf.PI * f * t + Mathf.Sin(t * 60f) * 2f) * 0.4f
                        + Mathf.Sin(2 * Mathf.PI * f * 1.5f * t) * 0.15f) * Mathf.Sin(Mathf.PI * t / 1.3f);
            });
            _clips[Sfx.Zap] = Clip("zap", 0.35f, t => Square(1800f - 4500f * t, t, 0.5f) * 0.3f * (1 - t / 0.35f));
            _clips[Sfx.Cloak] = Clip("cloak", 0.8f, t =>
                Mathf.Sin(2 * Mathf.PI * (1200f - 900f * t) * t) * (0.5f + 0.5f * Mathf.Sin(t * 90f)) * 0.35f * (1 - t / 0.8f));
            _clips[Sfx.Ice] = Clip("ice", 0.7f, t =>
                (Mathf.Sin(2 * Mathf.PI * 2637 * t) + Mathf.Sin(2 * Mathf.PI * 3136 * t) * 0.7f + Mathf.Sin(2 * Mathf.PI * 3951 * t) * 0.5f)
                * 0.15f * Mathf.Exp(-t * 5f) + Noise() * 0.1f * Mathf.Exp(-t * 12f));
            _clips[Sfx.Stomp] = LowPass(Clip("stomp", 0.9f, t =>
                Mathf.Sin(2 * Mathf.PI * (60f - 30f * t) * t) * Mathf.Exp(-t * 5f) + Noise() * 0.5f * Mathf.Exp(-t * 8f)), 0.15f);
            _clips[Sfx.Door] = Clip("door", 0.18f, t => (Noise() * 0.4f + Mathf.Sin(2 * Mathf.PI * 140 * t) * 0.6f) * Mathf.Exp(-t * 30f));
            _clips[Sfx.Repair] = Clip("repair", 0.9f, t =>
            {
                float k = t % 0.15f;                          // ratchet clicks, then a ding
                float ratchet = t < 0.6f ? Noise() * Mathf.Exp(-k * 80f) * 0.4f : 0f;
                float ding = t > 0.6f ? Mathf.Sin(2 * Mathf.PI * 1568 * t) * Mathf.Exp(-(t - 0.6f) * 8f) * 0.35f : 0f;
                return ratchet + ding;
            });
            _clips[Sfx.Ramp] = Sweep("ramp", 0.5f, 0.3f, 0.02f, Noise, 0.5f);
            _clips[Sfx.Thud] = Clip("thud", 0.3f, t => (Mathf.Sin(2 * Mathf.PI * 90 * t) * 0.7f + Noise() * 0.3f) * Mathf.Exp(-t * 16f));

            _engines[EngineSound.Petrol] = EngineLoop("engine", 40f, 0.5f, rng);
            _engines[EngineSound.Diesel] = EngineLoop("diesel", 30f, 0.9f, rng);
            _engines[EngineSound.Boat] = EngineLoop("boat", 36f, 0.7f, rng);
            _engines[EngineSound.Electric] = Clip("electric", 1f, t =>
                Mathf.Sin(2 * Mathf.PI * 220 * t) * 0.3f + Mathf.Sin(2 * Mathf.PI * 440 * t) * 0.12f + Mathf.Sin(2 * Mathf.PI * 663 * t) * 0.05f);
            _engines[EngineSound.Jet] = LowPass(Clip("jet", 1f, t => Noise() * 0.6f + Mathf.Sin(2 * Mathf.PI * 880 * t) * 0.08f), 0.2f);
            _engines[EngineSound.Rotor] = LowPass(Clip("rotor", 1f, t =>
                Noise() * (0.25f + 0.75f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(2 * Mathf.PI * 12 * t)), 6f))), 0.12f);

            _siren = SirenLoop();
            _skid = Clip("skid", 1f, t => (Noise() * 0.25f + Mathf.Sin(2 * Mathf.PI * 1100 * t + Mathf.Sin(2 * Mathf.PI * 7 * t) * 3f) * 0.3f));
            // Turbo: a thin rising whistle. Blow-off: a quick "pssh". Backfire: two cracks and a thump.
            _turbo = Clip("turbo", 1f, t => Mathf.Sin(2 * Mathf.PI * 1760 * t) * 0.18f + Mathf.Sin(2 * Mathf.PI * 3520 * t) * 0.05f + Noise() * 0.04f);
            _gravel = LowPass(Clip("gravel", 1f, t => Noise() * 0.6f + (rng.NextDouble() < 0.02 ? Noise() * 1.5f : 0f)), 0.18f);
            // Horns: a big rig's three-note air horn, an ice-cream-van jingle, a squeezed clown
            // horn, a police "whoop", and a deep ship's horn for boats.
            _clips[Sfx.AirHorn] = Clip("airhorn", 1f, t => (Saw(185f, t) + Saw(233f, t) + Saw(277f, t)) * 0.12f * Mathf.Min(1f, t * 30f) * (t > 0.85f ? (1f - t) / 0.15f : 1f));
            _clips[Sfx.Jingle] = Notes("jingle", new[] { 784f, 659f, 784f, 880f, 784f, 659f, 523f, 587f, 659f }, 0.13f, 0.3f, Triangle);
            // (sweeps accumulate phase sample by sample, like the siren, so the pitch really follows the curve)
            float clownPhase = 0f, whoopPhase = 0f;
            _clips[Sfx.ClownHorn] = Clip("clownhorn", 0.45f, t =>
            {
                clownPhase += (420f + 260f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.45f))) / Rate;
                return (clownPhase % 1f < 0.35f ? 1f : -1f) * 0.22f * (t % 0.22f < 0.18f ? 1f : 0f);
            });
            _clips[Sfx.Whoop] = Clip("whoop", 0.7f, t =>
            {
                whoopPhase += (500f + 900f * Mathf.Sin(Mathf.PI * t / 0.7f)) / Rate;
                return Mathf.Sin(2 * Mathf.PI * whoopPhase) * 0.3f;
            });
            _clips[Sfx.BoatHorn] = LowPass(Clip("boathorn", 1.4f, t => (Saw(98f, t) + Saw(147f, t) * 0.6f) * 0.25f * Mathf.Min(1f, t * 8f) * (t > 1.2f ? (1.4f - t) / 0.2f : 1f)), 0.3f);
            // A police-radio chirp: a burst of static and two quick beeps.
            _clips[Sfx.RadioChirp] = LowPass(Clip("radiochirp", 0.22f, t =>
                (t < 0.05f ? Noise() * 0.35f : 0f)
                + (t > 0.05f && t < 0.11f ? Square(1400f, t, 0.5f) * 0.12f : 0f)
                + (t > 0.14f && t < 0.2f ? Square(1850f, t, 0.5f) * 0.12f : 0f)), 0.6f);
            _clips[Sfx.BlowOff] = 
Sweep("blowoff", 0.35f, 0.7f, 0.08f, Noise, 0.35f);
            _clips[Sfx.Backfire] = LowPass(Clip("backfire", 0.3f, t =>
                Noise() * (Mathf.Exp(-t * 60f) + (t > 0.09f ? Mathf.Exp(-(t - 0.09f) * 70f) * 0.8f : 0f))
                + Mathf.Sin(2 * Mathf.PI * 70 * t) * Mathf.Exp(-t * 18f) * 0.6f), 0.5f);
            _ambience = LowPass(
Clip("ambience", 4f, t => Noise() * (0.6f + 0.4f * Mathf.Sin(2 * Mathf.PI * t / 4f))), 0.02f);
            // Rain: bright hiss with random droplet ticks. Wind: slow-swelling dark noise.
            _rain = LowPass(Clip("rain", 3f, t => Noise() * 0.5f + (rng.NextDouble() < 0.004 ? Noise() * 1.5f : 0f)), 0.55f);
            _wind = LowPass(Clip("wind", 6f, t => Noise() * (0.5f + 0.5f * Mathf.Sin(2 * Mathf.PI * t / 3f) * Mathf.Sin(2 * Mathf.PI * t / 6f))), 0.03f);
            _clips[Sfx.Thunder] = LowPass(Clip("thunder", 3.5f, t =>
                Noise() * Mathf.Min(1f, t * 6f) * Mathf.Exp(-t * 1.1f) * (0.7f + 0.3f * Mathf.Sin(t * 9f))), 0.04f);
            _clips[Sfx.Drift] = Notes("drift", new[] { 784f, 988f, 1175f }, 0.06f, 0.25f, Triangle);
            // Gunshot: a sharp crack and a short boom. Hurt: a low thud with a squeak. Ricochet: a falling whine.
            // Balloon pop: a sharp burst of noise. Clown horn: two squeaky honks ("honk honk").
            _clips[Sfx.Pop] = Clip("pop", 0.2f, t => Noise() * Mathf.Exp(-t * 45f) + Mathf.Sin(2 * Mathf.PI * 900 * t) * 0.3f * Mathf.Exp(-t * 60f));
            _clips[Sfx.Honk] = Clip("honk", 0.5f, t => (t % 0.25f < 0.17f ? 1f : 0f) * (Square(t < 0.25f ? 520f : 440f, t, 0.3f) * 0.25f + Mathf.Sin(2 * Mathf.PI * (t < 0.25f ? 1040f : 880f) * t) * 0.15f));
            _clips[Sfx.Gunshot] = LowPass(Clip("gunshot", 0.45f, t => (Noise() * Mathf.Exp(-t * 40f) + Mathf.Sin(2 * Mathf.PI * 110 * t) * Mathf.Exp(-t * 14f) * 0.6f)), 0.6f);
            _clips[Sfx.Hurt] = Clip("hurt", 0.3f, t => Mathf.Sin(2 * Mathf.PI * (420f - 600f * t) * t) * 0.4f * Mathf.Exp(-t * 8f) + Mathf.Sin(2 * Mathf.PI * 80 * t) * 0.5f * Mathf.Exp(-t * 20f));
            _clips[Sfx.Ricochet] = Clip("ricochet", 0.35f, t => Mathf.Sin(2 * Mathf.PI * (2600f - 3500f * t) * t) * 0.2f * (1 - t / 0.35f));
            // Fire: rumbling noise full of random crackles.
            _fire = LowPass(Clip("fire", 3f, t => Noise() * 0.35f + (rng.NextDouble() < 0.01 ? Noise() * 2f : 0f)), 0.25f);
            _menuMusic = Song("menuMusic", 96f, drums: false, seed: 7);
            _runMusic = Song("runMusic", 132f, drums: true, seed: 3);
            _layerClips = new[] { ChaseLayer("runLayer1", 132f, 1, 11), ChaseLayer("runLayer2", 132f, 2, 12) };
            _stations = new[]
            {
                ("PURSUIT FM", _runMusic, _layerClips),
                ("NIGHT DRIVE 104", Song("nightDrive", 108f, drums: true, seed: 21), new[] { ChaseLayer("nightLayer1", 108f, 1, 31), ChaseLayer("nightLayer2", 108f, 2, 32) }),
                ("TURBO RADIO", Song("turbo", 156f, drums: true, seed: 9), new[] { ChaseLayer("turboLayer1", 156f, 1, 41), ChaseLayer("turboLayer2", 156f, 2, 42) }),
            };
        }

        static float Saw(float f, float t) => 2f * (f * t % 1f) - 1f;
        static float Square(float f, float t, float duty) => f * t % 1f < duty ? 1f : -1f;
        static float Triangle(float f, float t) => 1f - 4f * Mathf.Abs(f * t % 1f - 0.5f);

        static AudioClip Clip(string name, float seconds, Func<float, float> sample)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++)
                data[i] = Mathf.Clamp(sample(i / (float)Rate), -1f, 1f);
            return Make(name, data);
        }

        static AudioClip Make(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>One-pole low-pass filter (alpha 0..1, lower = darker), run in place.</summary>
        static AudioClip LowPass(AudioClip clip, float alpha)
        {
            var data = new float[clip.samples];
            clip.GetData(data, 0);
            float y = 0f, peak = 0.001f;
            for (int i = 0; i < data.Length; i++)
            {
                y += alpha * (data[i] - y);
                data[i] = y;
                peak = Mathf.Max(peak, Mathf.Abs(y));
            }
            // Filtering loses loudness: bring it back up.
            float gain = Mathf.Min(0.9f / peak, 4f);
            for (int i = 0; i < data.Length; i++)
                data[i] *= gain;
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Filtered noise whose brightness sweeps from one cutoff to another, with a swell envelope.</summary>
        static AudioClip Sweep(string name, float seconds, float fromAlpha, float toAlpha, Func<float> noise, float volume)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            float y = 0f;
            for (int i = 0; i < n; i++)
            {
                float k = i / (float)n;
                y += Mathf.Lerp(fromAlpha, toAlpha, k) * (noise() - y);
                data[i] = y * Mathf.Sin(Mathf.PI * k) * volume * 3f;
            }
            return Make(name, data);
        }

        /// <summary>Quick arpeggio; the last note rings out.</summary>
        static AudioClip Notes(string name, float[] freqs, float step, float tail, Func<float, float, float> wave)
        {
            float total = step * (freqs.Length - 1) + tail;
            return Clip(name, total, t =>
            {
                int i = Mathf.Min((int)(t / step), freqs.Length - 1);
                float local = t - i * step;
                float env = i == freqs.Length - 1 ? Mathf.Exp(-local * 4f) : 1f;
                return wave(freqs[i], t) * 0.3f * env;
            });
        }

        /// <summary>
        /// One second of engine at idle: a sawtooth fundamental, a half-speed
        /// "firing" pulse and some combustion noise. Played with a rising pitch for RPM.
        /// rough: 0 = smooth petrol, 1 = clattery diesel.
        /// </summary>
        static AudioClip EngineLoop(string name, float f0, float rough, System.Random rng)
        {
            int n = Rate;               // exactly one second: whole cycles, so it loops cleanly
            var data = new float[n];
            float y = 0f;
            for (int pass = 0; pass < 2; pass++)          // the first pass settles the filter so the loop seam is smooth
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float firing = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(2 * Mathf.PI * f0 * 2f * t)), 3f);
                float s = Saw(f0, t) * 0.45f + Square(f0 * 0.5f, t, 0.5f) * 0.15f
                          + Mathf.Sin(2 * Mathf.PI * f0 * 3f * t) * 0.15f
                          + ((float)rng.NextDouble() * 2f - 1f) * firing * (0.25f + rough * 0.35f);
                y += 0.35f * (s - y);
                if (pass == 1)
                    data[i] = y * 1.3f;
            }
            return Make(name, data);
        }

        /// <summary>A rising and falling "wail" siren, two sweeps long, phase-matched at the seam.</summary>
        static AudioClip SirenLoop()
        {
            const float period = 1.7f;
            int n = Mathf.RoundToInt(period * 2f * Rate);
            var phase = new double[n + 1];
            for (int i = 1; i <= n; i++)
            {
                float t = i / (float)Rate;
                float f = 640f + 560f * (0.5f - 0.5f * Mathf.Cos(2 * Mathf.PI * t / period));
                phase[i] = phase[i - 1] + f / Rate;
            }
            // Stretch the phase very slightly so the loop ends on a whole cycle (no click).
            double scale = Math.Round(phase[n]) / phase[n];
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                double p = phase[i] * scale % 1.0;
                float tri = 1f - 4f * Mathf.Abs((float)p - 0.5f);
                float sq = p < 0.5 ? 1f : -1f;
                data[i] = (tri * 0.7f + sq * 0.12f) * 0.5f;
            }
            return Make("siren", data);
        }

        /// <summary>
        /// A short chiptune loop: bass, an arpeggio and a seeded melody over
        /// Am - F - C - G, with kick / snare / hats when drums is on.
        /// </summary>
        /// <summary>
        /// An intensity layer for the run music, the same length and tempo as the song:
        /// level 1 adds sixteenth hats, extra kicks, claps and a tom fill every 4 bars;
        /// level 2 adds a driving saw bass in eighths, an alarm-like stab and crashes.
        /// </summary>
        static AudioClip ChaseLayer(string name, float bpm, int level, int seed)
        {
            float beat = 60f / bpm;
            const int bars = 8;
            int n = Mathf.RoundToInt(bars * 4 * beat * Rate);
            var data = new float[n];
            var rng = new System.Random(seed);
            int[] roots = { 57, 53, 48, 55 };
            static float Hz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);
            float Noise() => (float)rng.NextDouble() * 2f - 1f;
            void Add(int start, float seconds, Func<float, float> f)
            {
                int len = Mathf.Min(Mathf.RoundToInt(seconds * Rate), n - start);
                for (int i = 0; i < len; i++)
                    data[start + i] += f(i / (float)Rate);
            }
            for (int bar = 0; bar < bars; bar++)
            {
                int root = roots[bar % 4];
                for (int six = 0; six < 16; six++)
                {
                    int start = Mathf.RoundToInt((bar * 4 + six * 0.25f) * beat * Rate);
                    if (level == 1)
                    {
                        Add(start, 0.03f, t => Noise() * (six % 2 == 0 ? 0.08f : 0.05f) * Mathf.Exp(-t * 120f));      // 16th hats
                        if (six is 6 or 14 or 15)
                            Add(start, 0.22f, t => Mathf.Sin(2 * Mathf.PI * (100f - 220f * t) * t) * 0.45f * Mathf.Exp(-t * 16f));   // extra kicks
                        if (six is 4 or 12)
                            for (int c = 0; c < 3; c++)                                                               // a clap: three quick bursts
                                Add(start + Mathf.RoundToInt(c * 0.012f * Rate), 0.12f, t => Noise() * 0.22f * Mathf.Exp(-t * 30f));
                        if (bar % 4 == 3 && six >= 12)                                                                // tom fill into the next phrase
                        {
                            float tomHz = 180f - (six - 12) * 25f;
                            Add(start, 0.18f, t => Mathf.Sin(2 * Mathf.PI * tomHz * t) * 0.35f * Mathf.Exp(-t * 14f));
                        }
                    }
                    else
                    {
                        if (six % 2 == 0)
                        {
                            float bassHz = Hz(root - 24 + (six % 4 == 2 ? 12 : 0));
                            Add(start, beat * 0.45f, t => Saw(bassHz, t) * 0.14f * Mathf.Exp(-t * 6f));          // driving saw bass
                        }
                        if (six == 0)
                        {
                            Add(start, 1.2f, t => Noise() * 0.16f * Mathf.Exp(-t * 3f));                             // crash
                            float stab = Hz(root + 24);
                            Add(start, beat * 0.9f, t => (Square(stab, t, 0.5f) + Square(stab * 1.5f, t, 0.5f)) * 0.05f * Mathf.Exp(-t * 4f));
                        }
                        if (six == 8)                                                                                 // the "alarm": a rising whoop
                            Add(start, beat * 1.5f, t => Square(Hz(root + 19) * (1f + t * 0.5f), t, 0.5f) * 0.035f * Mathf.Min(1f, t * 20f) * Mathf.Exp(-t * 2f));
                    }
                }
            }
            for (int i = 0; i < n; i++)
                data[i] = Mathf.Clamp(data[i], -1f, 1f);
            return Make(name, data);
        }

        static AudioClip Song(string name, float bpm, bool drums, int seed)
        {
            float beat = 60f / bpm;
            const int bars = 8;
            int n = Mathf.RoundToInt(bars * 4 * beat * Rate);
            var data = new float[n];
            var rng = new System.Random(seed);
            // Chord roots (MIDI) and their chord tones.
            int[] roots = { 57, 53, 48, 55 };
            int[][] chords = { new[] { 0, 3, 7 }, new[] { 0, 4, 7 }, new[] { 0, 4, 7 }, new[] { 0, 4, 7 } };
            static float Hz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

            void Add(int start, float seconds, Func<float, float> f)
            {
                int len = Mathf.Min(Mathf.RoundToInt(seconds * Rate), n - start);
                for (int i = 0; i < len; i++)
                    data[start + i] += f(i / (float)Rate);
            }

            for (int bar = 0; bar < bars; bar++)
            {
                int chord = bar % 4;
                int root = roots[chord];
                for (int eighth = 0; eighth < 8; eighth++)
                {
                    int start = Mathf.RoundToInt((bar * 4 + eighth * 0.5f) * beat * Rate);
                    float len = beat * 0.5f;
                    // Bass: root, octave-jumping on the off-beats.
                    float bassHz = Hz(root - 24 + (eighth % 2 == 1 && drums ? 12 : 0));
                    Add(start, len * 0.9f, t => Triangle(bassHz, t) * 0.32f * Mathf.Exp(-t * 2f));
                    // Arpeggio in sixteenths.
                    for (int s = 0; s < 2; s++)
                    {
                        int tone = chords[chord][(eighth * 2 + s) % 3];
                        float arpHz = Hz(root + tone + 12);
                        int st = start + Mathf.RoundToInt(s * len * 0.5f * Rate);
                        Add(st, len * 0.45f, t => Square(arpHz, t, 0.25f) * (drums ? 0.06f : 0.045f) * Mathf.Exp(-t * 10f));
                    }
                    if (drums)
                    {
                        if (eighth % 4 == 0)
                            Add(start, 0.25f, t => Mathf.Sin(2 * Mathf.PI * (110f - 260f * t) * t) * 0.5f * Mathf.Exp(-t * 14f));   // kick
                        if (eighth % 4 == 2)
                            Add(start, 0.18f, t => ((float)rng.NextDouble() * 2 - 1) * 0.25f * Mathf.Exp(-t * 22f));               // snare
                        Add(start, 0.04f, t => ((float)rng.NextDouble() * 2 - 1) * 0.07f * Mathf.Exp(-t * 90f));                  // hat
                    }
                }
                // Melody: a chord tone on most beats, sometimes held for two.
                for (int b = 0; b < 4; b++)
                {
                    if (rng.NextDouble() < 0.25)
                        continue;
                    int tone = chords[chord][rng.Next(3)] + (rng.NextDouble() < 0.3 ? 12 : 0);
                    float melHz = Hz(root + tone + 12);
                    float hold = beat * (rng.NextDouble() < 0.3 ? 1.8f : 0.9f);
                    int start = Mathf.RoundToInt((bar * 4 + b) * beat * Rate);
                    Add(start, hold, t => Square(melHz, t, 0.5f) * 0.07f * Mathf.Min(1f, t * 60f) * Mathf.Exp(-t * 1.5f)
                                          * (1f + 0.02f * Mathf.Sin(t * 30f)));
                }
            }
            float peak = 0.001f;
            foreach (var s in data)
                peak = Mathf.Max(peak, Mathf.Abs(s));
            for (int i = 0; i < n; i++)
                data[i] *= 0.8f / peak;
            return Make(name, data);
        }
    }
}
