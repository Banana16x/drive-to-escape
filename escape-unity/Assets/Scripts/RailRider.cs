using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Rail rider: turn off a level crossing and drive along the railway line itself. While the car is on the
    /// track and moving along it, sparks fly from the wheels and points trickle in, with a bigger prize at
    /// 100, 250 and 500 metres of one unbroken ride (so it pays to stay on, not to hop on and off). The catch
    /// is the train: it uses the same track, and it is faster than most cars. The ride ends at the river
    /// (the rail bridge is no road), when the car leaves the track, or slows right down.
    /// </summary>
    public class RailRider : MonoBehaviour
    {
        public const int Trickle = 5;
        public const float HalfTrack = 1.6f, MinSpeed = 12f, PayEvery = 0.5f, Grace = 0.5f, ToastFrom = 30f;
        public static readonly (float metres, int bonus)[] Milestones = { (100f, 50), (250f, 100), (500f, 200) };

        float _ridden, _pay, _spark, _off, _clack;
        int _next, _teleports = -1;
        Car _watched;

        public bool Riding { get; private set; }
        /// <summary>Metres of the ride under way (0 when not riding).</summary>
        public float Ridden => _ridden;
        public float Longest { get; private set; }

        /// <summary>A ride has begun (ToastFrom metres in).</summary>
        public event System.Action Started;
        /// <summary>Points for staying on.</summary>
        public event System.Action<int> Paid;
        /// <summary>A milestone of one ride: how far, and what it pays.</summary>
        public event System.Action<float, int> Milestone;
        /// <summary>The ride is over (how far it went).</summary>
        public event System.Action<float> Ended;

        /// <summary>Is a car here, going this way, riding the rails?</summary>
        public static bool OnTheRails(World world, Vector3 pos, Vector3 velocity) =>
            world != null && world.HasRail && Mathf.Abs(pos.z - world.RailZ) < HalfTrack
            && Mathf.Abs(velocity.x) >= MinSpeed && Mathf.Abs(velocity.x) > Mathf.Abs(velocity.z) * 2f && !world.IsWater(pos);

        /// <summary>What a ride of this length has paid in milestones.</summary>
        public static int MilestonesFor(float metres)
        {
            int total = 0;
            foreach (var m in Milestones)
                if (metres >= m.metres)
                    total += m.bonus;
            return total;
        }

        void End()
        {
            if (!Riding)
                return;
            Riding = false;
            Longest = Mathf.Max(Longest, _ridden);
            float went = _ridden;
            _ridden = 0f;
            _next = 0;
            Ended?.Invoke(went);
        }

        public void Tick(float dt, PlayerCar car, World world)
        {
            if (car != _watched)
            {
                // (Another car, or none: whatever ride was on is over.)
                End();
                _watched = car;
                _teleports = car != null ? car.TeleportCount : -1;
            }
            bool on = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 0.6f && OnTheRails(world, car.transform.position, car.Velocity);
            if (car != null && car.TeleportCount != _teleports)
            {
                _teleports = car.TeleportCount;
                on = false;
                _off = Grace;                   // (put down on the track by a tunnel or a saucer: that is a new ride)
            }
            if (!on)
            {
                if (Riding && (_off += dt) >= Grace)
                    End();
                return;
            }
            _off = 0f;
            float step = Mathf.Abs(car.Velocity.x) * dt;
            if (!Riding)
            {
                Riding = true;
                _ridden = 0f;
                _next = 0;
                _pay = PayEvery;
            }
            float before = _ridden;
            _ridden += step;
            if (before < ToastFrom && _ridden >= ToastFrom)
                Started?.Invoke();
            if ((_pay -= dt) <= 0f)
            {
                _pay += PayEvery;
                Paid?.Invoke(Trickle);
            }
            while (_next < Milestones.Length && _ridden >= Milestones[_next].metres)
            {
                Milestone?.Invoke(Milestones[_next].metres, Milestones[_next].bonus);
                _next++;
            }
            // Sparks off both rails, and the clack of the sleepers.
            if ((_spark -= dt) <= 0f)
            {
                _spark = 0.05f;
                var back = -car.transform.forward * 1.6f;
                foreach (float side in new[] { -0.75f, 0.75f })
                    Effects.Sparkle(new Vector3(car.transform.position.x, 0.35f, world.RailZ + side) + back, Palette.Hex("FFB040"), 2, 1.2f, -car.Velocity * 0.15f + Vector3.up * 2f);
            }
            if ((_clack -= step) <= 0f)
            {
                _clack = 5.2f;
                Sound.Play(Sfx.Click, car.transform.position, 0.35f, 0.6f);
            }
        }
    }
}
