using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Wet cement across the road: what comes out of the back of a cement mixer the player has rammed. It
    /// pours out behind the lorry a slab at a time and lies there for a while, grey and deep. Anything that
    /// drives into it bogs down like in mud - police cars most of all - and the player's tyres lay grey
    /// tracks for a few seconds after. One spill at a time: a new one takes over the watching.
    /// </summary>
    public class CementSpill : MonoBehaviour
    {
        public const int Slabs = 6, StuckBonus = 40;
        public const float Lies = 25f, SlabGap = 2.8f, PourEvery = 0.22f, PourDelay = 0.7f, TracksFor = 6f;

        static readonly Color Grey = Palette.Hex("9AA0A6");
        /// <summary>Its tyre tracks are laid apart from the paint spill's stripes (channel 0), so that neither breaks the other.</summary>
        const int TrackChannel = 1;

        Vector3 _from, _back;
        int _poured = Slabs;
        float _pour, _gone, _tracksUntil;
        Car _tracked;
        readonly HashSet<PoliceCar> _stuck = new();

        public bool Wet => Time.time < _gone;

        /// <summary>The cement is washed off the tyres (a sprinkler): no more grey tracks. True if there was any.</summary>
        public bool WashOff()
        {
            bool was = _tracked != null && Time.time < _tracksUntil;
            _tracksUntil = 0f;
            return was;
        }
        public int Poured => _poured;

        /// <summary>The player has driven into it (once per spill).</summary>
        public event System.Action Driven;
        /// <summary>A police car has driven into it (once per police car per spill).</summary>
        public event System.Action<PoliceCar> Stuck;

        /// <summary>Where slab i of a spill lies: from the back of the lorry, on back along the road.</summary>
        public static Vector3 SlabAt(Vector3 from, Vector3 back, int i) => from + back * (1.4f + i * SlabGap);

        /// <summary>A lorry has been rammed: its load pours out from here, back along the road.</summary>
        public void Begin(Vector3 from, Vector3 back)
        {
            _from = new Vector3(from.x, 0f, from.z);
            _back = new Vector3(back.x, 0f, back.z).normalized;
            _poured = 0;
            _pour = PourDelay;
            _gone = Time.time + PourDelay + Slabs * PourEvery + Lies;
            _stuck.Clear();
            _driven = false;
        }

        bool _driven;

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, World world)
        {
            // Pouring: a slab at a time, each a little further back.
            if (_poured < Slabs && (_pour -= dt) <= 0f)
            {
                _pour = PourEvery;
                var at = SlabAt(_from, _back, _poured);
                _poured++;
                if (world == null || !world.IsWater(at))
                {
                    Hazards.Add(at, HazardType.Cement, _gone - Time.time);
                    Effects.Dust(at, Vector3.up * 1.5f);
                    Sound.Play(Sfx.Splash, at, 0.5f, 0.55f);
                }
            }
            bool grounded = car != null && !car.Flying && !car.Hopping && !car.Hidden && !car.IsBoatHull;
            if (grounded && Wet && Hazards.At(car.transform.position) == HazardType.Cement)
            {
                _tracksUntil = Time.time + TracksFor;
                if (_tracked != null && _tracked != car)
                    Effects.EndPaint(_tracked, TrackChannel);
                _tracked = car;
                if (!_driven)
                {
                    _driven = true;
                    Driven?.Invoke();
                }
                if (Random.value < dt * 14f)
                    Effects.Debris(car.transform.position + Vector3.up * 0.2f, Grey, 1, -car.Velocity * 0.2f + Vector3.up * 3f);
            }
            // Grey tracks off the rear tyres for a few seconds after.
            if (_tracked != null)
            {
                if (car != _tracked || Time.time >= _tracksUntil)
                {
                    Effects.EndPaint(_tracked, TrackChannel);
                    _tracked = null;
                }
                else if (grounded && car.Speed > 1f)
                {
                    float rearZ = car.Size.extents.z * 0.6f, halfTrack = Mathf.Min(car.Size.extents.x, 1.6f) * 0.6f;
                    var rear = car.transform.position - car.transform.forward * rearZ;
                    Effects.Paint(car, rear - car.transform.right * halfTrack, rear + car.transform.right * halfTrack, Grey, TrackChannel);
                }
                else
                    Effects.EndPaint(_tracked, TrackChannel);
            }
            if (!Wet || police == null)
                return;
            foreach (var cop in police)
                if (cop != null && !cop.Flies && !cop.IsWrecked && !_stuck.Contains(cop) && Hazards.At(cop.transform.position) == HazardType.Cement)
                {
                    _stuck.Add(cop);
                    Stuck?.Invoke(cop);
                }
        }
    }
}
