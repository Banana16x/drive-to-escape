using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Lowrider: hydraulics. A tap bounces the whole car off the road - a short, low hop on a short
    /// cooldown. It clears spike strips, nets and bumpers, makes everyone on the pavement jump, and a
    /// bounce that carries the car clean over another car is worth showing off.
    /// </summary>
    public class HydraulicsAbility : VehicleAbility
    {
        public const float HopHeight = 1.7f, HopTime = 0.6f, Recharge = 2.4f, ScareRadius = 11f;
        public const int ClearBonus = 75;
        /// <summary>How high the car has to be for something underneath to count as jumped over.</summary>
        public const float MinClearHeight = 0.9f;

        public override string Name => "HYDRAULICS";
        public override float Cooldown => Recharge;
        public override float Duration => HopTime;          // "active" for as long as the car is off the ground

        /// <summary>A bounce has just carried the car clean over another car (true = a police car).</summary>
        public static event System.Action<bool> ClearedCar;

        static readonly Collider[] Hits = new Collider[12];
        // Each car only counts once: no bouncing back and forth over the same parked wreck for money.
        readonly System.Collections.Generic.HashSet<int> _counted = new();
        bool _overCar, _overCop;

        protected override bool CanStart() => !Car.Hopping && !Car.Flying && !Car.IsBoatHull && !Car.Hidden;

        protected override void Begin()
        {
            _overCar = _overCop = false;
            Car.Hop(HopHeight, HopTime);
            Car.Bump(-3f);                                   // the springs kick up first
            Pedestrian.Scare(Car.transform.position, ScareRadius);
            Sound.Play(Sfx.Pop, Car.transform.position, 0.9f, 0.6f);
            Sound.Play(Sfx.Whoosh, null, 0.5f, 1.5f);
            Effects.Dust(Car.transform.position, Vector3.up);
        }

        // The cars passed over on this bounce (they only count, and are only used up, if it comes down clear).
        readonly System.Collections.Generic.List<int> _under = new();

        /// <summary>Is another car on top of where this one is standing?</summary>
        bool CarUnderneath(System.Action<Rigidbody> each = null)
        {
            bool any = false;
            int n = Physics.OverlapSphereNonAlloc(Car.transform.position, 1.1f, Hits, Layers.CarMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var other = Hits[i].attachedRigidbody;
                if (other == null || other == Car.Rb)
                    continue;
                any = true;
                each?.Invoke(other);
            }
            return any;
        }

        protected override void Tick(float dt)
        {
            // Anything on wheels right underneath while we're properly up (not just scraping past on the way off the ground)?
            if (Car.Altitude < MinClearHeight || Car.Speed < 6f)
                return;
            CarUnderneath(other =>
            {
                int id = other.GetHashCode();
                if (_counted.Contains(id) || _under.Contains(id))
                    return;
                _under.Add(id);
                _overCar = true;
                _overCop |= other.GetComponent<PoliceCar>() != null;
            });
        }

        protected override void End(bool interrupted)
        {
            // It only counts if the car comes down on open road: landing inside the other car is not clearing it.
            if (!interrupted && _overCar && !CarUnderneath())
            {
                foreach (int id in _under)
                    _counted.Add(id);
                ClearedCar?.Invoke(_overCop);
            }
            _under.Clear();
            _overCar = _overCop = false;
        }
    }
}
