using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A police dog (3+ stars, player on foot): jumps out of a police car with the
    /// officer and sprints after you, a little faster than you run, so you have to
    /// sprint, dodge or get back in a car. A bite knocks you back like a hit. It tires
    /// after a while. Clip it with a car and it yelps and bolts (it's fine).
    /// </summary>
    public class K9Dog : MonoBehaviour
    {
        const float ChaseSpeed = 17f, TiredSpeed = 10f, FreshFor = 12f, BiteRange = 1.3f, BiteCooldown = 2.8f;

        public PoliceCar Car { get; private set; }
        public bool Gone { get; private set; }

        Transform _body, _head, _tail;
        Transform[] _legs;
        World _world;
        float _age, _biteTimer, _phase, _flee = -1f, _returning;
        Vector3 _fleeDir;

        public static K9Dog Spawn(PoliceCar car, Vector3 at, World world, Transform parent)
        {
            var go = new GameObject("K9");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(at, car.transform.rotation);
            go.transform.localScale = Vector3.one * 1.3f;
            var dog = go.AddComponent<K9Dog>();
            dog.Car = car;
            dog._world = world;
            dog.Build();
            return dog;
        }

        void Build()
        {
            var tan = Palette.Hex("B9843F");
            var black = Palette.Hex("24201C");
            _body = Part(transform, new Vector3(0f, 0.62f, 0f), new Vector3(0.42f, 0.38f, 1.05f), tan);
            Part(_body, new Vector3(0f, 0.32f, -0.05f), new Vector3(1.02f, 0.4f, 0.75f), black);              // the black saddle
            _head = Part(transform, new Vector3(0f, 0.92f, 0.62f), new Vector3(0.34f, 0.32f, 0.36f), tan);
            Part(_head, new Vector3(0f, -0.2f, 0.75f), new Vector3(0.6f, 0.5f, 0.7f), black);               // muzzle
            foreach (float x in new[] { -0.3f, 0.3f })
                Part(_head, new Vector3(x, 0.75f, -0.1f), new Vector3(0.28f, 0.6f, 0.2f), black);            // ears up
            Part(_head, new Vector3(0f, -0.65f, -0.2f), new Vector3(1.05f, 0.22f, 0.3f), Palette.SirenBlue); // a blue police collar
            _tail = Part(transform, new Vector3(0f, 0.75f, -0.62f), new Vector3(0.1f, 0.1f, 0.4f), black);
            _legs = new Transform[4];
            int i = 0;
            foreach (var (x, z) in new[] { (-0.14f, 0.38f), (0.14f, 0.38f), (-0.14f, -0.38f), (0.14f, -0.38f) })
            {
                var pivot = new GameObject("Leg").transform;
                pivot.SetParent(transform, false);
                pivot.localPosition = new Vector3(x, 0.5f, z);
                Part(pivot, new Vector3(0f, -0.25f, 0f), new Vector3(0.11f, 0.5f, 0.11f), tan);
                _legs[i++] = pivot;
            }
        }

        static Transform Part(Transform parent, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
            return go.transform;
        }

        /// <summary>
        /// One frame. target: the player on foot (null when they're driving: back to the car).
        /// Returns true on the frame it bites.
        /// </summary>
        public bool Tick(Vector3? target, PlayerCar driving, float dt)
        {
            if (Gone)
                return false;
            _age += dt;
            _biteTimer -= dt;
            // Clipped by the player's car: a yelp, and it runs off out of the chase.
            if (_flee < 0f && driving != null && driving.Speed > 4f && Flat(driving.transform.position - transform.position).magnitude < 1.9f)
            {
                _flee = 0f;
                _fleeDir = Flat(transform.position - driving.transform.position).normalized;
                Sound.Play(Sfx.Hurt, transform.position, 0.6f, 1.9f);
                Effects.Dust(transform.position, driving.Velocity * 0.3f);
            }
            if (_flee >= 0f)
            {
                _flee += dt;
                Move(transform.position + _fleeDir * 10f, 0f, 20f, dt);
                if (_flee > 2.5f)
                    Leave();
                return false;
            }
            if (target == null)
            {
                // The chase is off: back to the car and in.
                if (Car == null || Car.IsWrecked)
                {
                    Leave();
                    return false;
                }
                // Back in through the door - or, if the car has driven off, it gives up and trots away.
                _returning += dt;
                if (Move(Car.DoorStandPoint, 0.5f, ChaseSpeed, dt) < 0.6f || _returning > 6f
                    || Flat(Car.transform.position - transform.position).magnitude > 30f)
                    Leave();
                return false;
            }
            _returning = 0f;
            float speed = _age < FreshFor ? ChaseSpeed : TiredSpeed;
            float dist = Move(target.Value, BiteRange * 0.8f, _biteTimer > 0f ? speed * 0.4f : speed, dt);
            if (dist <= BiteRange && _biteTimer <= 0f)
            {
                _biteTimer = BiteCooldown;
                Sound.Play(Sfx.Thud, transform.position, 0.8f, 1.6f);
                return true;
            }
            return false;
        }

        /// <summary>Runs toward goal, stopping stopAt short of it; returns the distance left.</summary>
        float Move(Vector3 goal, float stopAt, float speed, float dt)
        {
            var to = Flat(goal - transform.position);
            float dist = to.magnitude;
            var step = dist > stopAt ? to.normalized * Mathf.Min(speed * dt, dist - stopAt) : Vector3.zero;
            var ahead = transform.position + step + to.normalized * 0.4f;
            if (step != Vector3.zero && (World.IsBlocked(ahead, 0.3f) || _world != null && _world.IsWater(ahead)))
            {
                // Blocked: try sliding round the obstacle sideways.
                var side = Vector3.Cross(Vector3.up, to.normalized) * speed * dt;
                step = !World.IsBlocked(transform.position + side, 0.3f) && (_world == null || !_world.IsWater(transform.position + side)) ? side : Vector3.zero;
            }
            transform.position += step;
            if (dist > 0.1f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 900f * dt);
            // Gallop: legs in pairs, a body bob, a wagging tail.
            float moving = Mathf.Clamp01(step.magnitude / Mathf.Max(dt, 0.0001f) / 6f);
            _phase += dt * (4f + 14f * moving);
            for (int i = 0; i < _legs.Length; i++)
                _legs[i].localRotation = Quaternion.Euler(Mathf.Sin(_phase + (i < 2 ? 0f : Mathf.PI)) * 45f * moving, 0f, 0f);
            _body.localPosition = new Vector3(0f, 0.62f + Mathf.Abs(Mathf.Sin(_phase)) * 0.08f * moving, 0f);
            _tail.localRotation = Quaternion.Euler(-30f, Mathf.Sin(Time.time * 14f) * 35f, 0f);
            return Flat(goal - transform.position).magnitude;
        }

        void Leave()
        {
            Gone = true;
            Destroy(gameObject);
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
