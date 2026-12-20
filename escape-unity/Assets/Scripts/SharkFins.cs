using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Jump the shark: a grey fin circling in the river a little way beyond each water ramp. Take the ramp
    /// fast enough to fly right over it and that is "JUMPED THE SHARK!". Come up short and it is just a
    /// shark: it ducks under a boat that drives over it and hurts nobody. Which side of each ramp it keeps
    /// to comes from the map seed.
    /// </summary>
    public class SharkFins : MonoBehaviour
    {
        public const int JumpBonus = 200;
        public const float Beyond = 13f, Circle = 3f, Swims = 2.4f, Over = 5.5f, MinHeight = 1f, Rest = 20f;

        class Shark
        {
            public Vector3 Home;
            public Transform Fin;
            public float Angle, Under, LastZ = float.NaN, Ready, Leap;
        }

        readonly List<Shark> _sharks = new();

        public int Count => _sharks.Count;
        public int Jumps { get; private set; }
        public Vector3 Home(int i) => _sharks[i].Home;

        /// <summary>The player has flown over one.</summary>
        public event System.Action Jumped;

        /// <summary>Where the shark of each ramp circles: Beyond metres up or down the river from it. Seeded.</summary>
        public static List<Vector3> Place(IEnumerable<Vector3> ramps, int seed)
        {
            var rng = new System.Random(seed ^ 0x5AA2C);
            var spots = new List<Vector3>();
            if (ramps != null)
                foreach (var r in ramps)
                    spots.Add(new Vector3(r.x, 0f, r.z + (rng.Next(2) == 0 ? -Beyond : Beyond)));
            return spots;
        }

        public void Init(IEnumerable<Vector3> ramps, int seed)
        {
            var grey = Materials.For(Palette.Hex("39424C"));       // (dark, and drawn more than twice life size: a true-to-life fin could not be seen on the water)
            var pale = Materials.For(Palette.Hex("8C99A6"));
            foreach (var home in Place(ramps, seed))
            {
                var s = new Shark { Home = home, Angle = _sharks.Count * 2.1f };
                s.Fin = new GameObject("SharkFin").transform;
                s.Fin.SetParent(transform, false);
                s.Fin.localScale = Vector3.one * 2.3f;
                // The fin: a tall swept blade and a little of the back it stands on.
                Part(s.Fin, new Vector3(0f, 0.75f, -0.1f), new Vector3(0.3f, 1.5f, 0.9f), grey, 18f);
                Part(s.Fin, new Vector3(0f, 0.35f, 0.35f), new Vector3(0.32f, 0.8f, 0.7f), grey, 40f);
                Part(s.Fin, new Vector3(0f, -0.1f, 0f), new Vector3(0.9f, 0.3f, 2.6f), pale, 0f);
                _sharks.Add(s);
            }
        }

        static void Part(Transform parent, Vector3 local, Vector3 size, Material mat, float sweep)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(-sweep, 0f, 0f);
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void Tick(float dt, PlayerCar car)
        {
            foreach (var s in _sharks)
            {
                // Round and round; under when a boat is on top of it; a leap after being jumped.
                s.Angle += dt * Swims / Circle;
                var at = s.Home + new Vector3(Mathf.Cos(s.Angle), 0f, Mathf.Sin(s.Angle)) * Circle;
                bool boatOnIt = car != null && !car.Hopping && !car.Flying
                                && new Vector2(car.transform.position.x - at.x, car.transform.position.z - at.z).sqrMagnitude < 7f * 7f;
                s.Under = Mathf.MoveTowards(s.Under, boatOnIt ? 1f : 0f, dt * 3f);
                s.Leap = Mathf.Max(0f, s.Leap - dt * 1.6f);
                float y = World.SeaLevel + 0.05f - s.Under * 2f + Mathf.Sin(s.Leap * Mathf.PI) * 1.4f;
                s.Fin.SetPositionAndRotation(new Vector3(at.x, y, at.z), Quaternion.LookRotation(new Vector3(-Mathf.Sin(s.Angle), 0f, Mathf.Cos(s.Angle))));
                if (s.Under < 0.5f && Random.value < dt * 2f)
                    Effects.Splash(at, 0.4f);
                // Flown over: in the air, across the line it swims on, close enough above it.
                bool flying = car != null && car.Hopping && !car.Flying && !car.Hidden;
                float z = flying ? car.transform.position.z - s.Home.z : float.NaN;
                if (flying && !float.IsNaN(s.LastZ) && Mathf.Sign(z) != Mathf.Sign(s.LastZ) && Time.time >= s.Ready
                    && Mathf.Abs(car.transform.position.x - s.Home.x) < Over && car.Altitude >= MinHeight)
                {
                    s.Ready = Time.time + Rest;
                    s.Leap = 1f;
                    Jumps++;
                    Effects.Splash(at, 1.6f);
                    Sound.Play(Sfx.Splash, at, 0.8f, 0.8f);
                    Jumped?.Invoke();
                }
                s.LastZ = z;
            }
        }
    }
}
