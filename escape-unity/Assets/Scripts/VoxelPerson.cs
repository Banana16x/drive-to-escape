using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A voxel person's body and procedural animation, shared by the player on foot
    /// and the police officers: torso and head, two legs and two arms on pivots. Tell
    /// it how fast the person is moving each frame and it animates: stride matched to
    /// speed (no foot sliding), a lean into a sprint, a bob, idle breathing, swimming,
    /// a seated pose (getting in and out of cars), aiming a pistol, and being knocked flat.
    /// </summary>
    public class VoxelPerson : MonoBehaviour
    {
        public const float HipHeight = 4 * VoxelArt.CharacterVoxel;          // legs are 4 voxels long
        const float ShoulderHeight = 8 * VoxelArt.CharacterVoxel;
        public const float RunSpeedForAnimation = 15f;
        const float SprintSpeedForAnimation = 21f;

        Transform _model, _torso, _legL, _legR, _armL, _armR, _gun;
        float _phase, _lean, _swimDepth, _knock;

        /// <summary>0 = standing, 1 = sitting in a car seat (knees up, lowered).</summary>
        public float Crouch { get; set; }
        public bool Swimming { get; set; }
        /// <summary>Pistol raised and pointed forward (officers).</summary>
        public bool Aiming { get; set; }
        /// <summary>Arms waving over the head (a panicking pedestrian).</summary>
        public bool Panicking { get; set; }
        /// <summary>Talking with someone: one hand gestures now and then.</summary>
        public bool Talking { get; set; }

        public void Build(Color shirt, Color? hat = null, Color? pants = null, bool armed = false, Color? skin = null, Color? hair = null, CharacterLook look = default)
        {
            var (body, leg, arm) = VoxelArt.Character(shirt, hat, pants, skin, hair, look);
            _model = new GameObject("Model").transform;
            _model.SetParent(transform, false);
            _torso = new GameObject("Torso").transform;
            _torso.SetParent(_model, false);
            _torso.localPosition = new Vector3(0f, HipHeight, 0f);
            Part(body, _torso, Vector3.zero);
            _legL = Joint(leg, _model, new Vector3(-VoxelArt.CharacterVoxel, HipHeight, 0f));
            _legR = Joint(leg, _model, new Vector3(VoxelArt.CharacterVoxel, HipHeight, 0f));
            // Arms hang from the shoulders on the torso, so they follow its lean and bob.
            _armL = Joint(arm, _torso, new Vector3(-3.5f * VoxelArt.CharacterVoxel, ShoulderHeight - HipHeight, 0f));
            _armR = Joint(arm, _torso, new Vector3(3.5f * VoxelArt.CharacterVoxel, ShoulderHeight - HipHeight, 0f));
            if (armed)
            {
                // A small black pistol in the right hand.
                var gun = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(gun.GetComponent<Collider>());
                gun.name = "Pistol";
                gun.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Palette.PoliceDark);
                _gun = gun.transform;
                _gun.SetParent(_armR, false);
                // Barrel along the arm (its -Y), so it points where the arm points.
                _gun.localPosition = new Vector3(0f, -HipHeight - 0.08f, 0.06f);
                _gun.localScale = new Vector3(0.1f, 0.3f, 0.12f);
            }
        }

        static Transform Joint((Mesh, Material[]) model, Transform parent, Vector3 pivot)
        {
            var joint = new GameObject("Joint").transform;
            joint.SetParent(parent, false);
            joint.localPosition = pivot;
            Part(model, joint, new Vector3(0f, -HipHeight, 0f));
            return joint;
        }

        static void Part((Mesh mesh, Material[] mats) model, Transform parent, Vector3 pos)
        {
            var go = new GameObject(model.mesh.name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = model.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = model.mats;
        }

        public void SetVisible(bool visible) => _model.gameObject.SetActive(visible);

        /// <summary>Swaps the clothes (a disguise): rebuilds the body with a new shirt and look, keeping the pose state.</summary>
        public void Restyle(Color shirt, CharacterLook look, Color? pants = null)
        {
            bool visible = _model == null || _model.gameObject.activeSelf;   // stay hidden if hidden (sitting in a car)
            if (_model != null)
                Destroy(_model.gameObject);
            _gun = null;
            Build(shirt, null, pants, false, null, null, look);
            SetVisible(visible);
        }

        /// <summary>Muzzle of the pistol, for shot tracers (or the right hand if unarmed).</summary>
        public Vector3 Muzzle => _gun != null ? _gun.TransformPoint(new Vector3(0f, -0.6f, 0f)) : _armR.position;

        /// <summary>Knocked flat: falls backwards and gets up over a second, or stays down (out of the fight).</summary>
        public void KnockDown(bool stayDown = false)
        {
            _knock = 1f;
            _stayDown |= stayDown;
        }

        bool _stayDown;

        /// <summary>Gets back up after being knocked down with stayDown.</summary>
        public void GetUp() => _stayDown = false;

        /// <summary>Animates one frame for a person moving at speed (world units per second).</summary>
        public void Animate(float speed, float dt)
        {
            _swimDepth = Mathf.Lerp(_swimDepth, Swimming ? -1.4f * VoxelArt.CharacterVoxel / 0.22f : 0f, Mathf.Clamp01(dt * 6f));
            float moving = Mathf.Clamp01(speed / 3f);
            float stride = HipHeight * 2.2f;                  // one leg cycle per ~2.2 leg lengths travelled
            _phase += Swimming ? 6f * dt : speed * dt / stride * Mathf.PI * 2f;
            float sprint = Mathf.InverseLerp(RunSpeedForAnimation, SprintSpeedForAnimation, speed);
            float swing = Mathf.Sin(_phase) * Mathf.Lerp(28f, 52f, sprint) * moving;

            // Body: bob twice per stride, lean into speed, breathe when still.
            float bob = moving > 0.05f ? Mathf.Abs(Mathf.Sin(_phase)) * 0.1f * moving : Mathf.Sin(Time.time * 2.2f) * 0.015f;
            _lean = Mathf.Lerp(_lean, moving * (6f + 10f * sprint), Mathf.Clamp01(dt * 8f));
            float sit = Mathf.Clamp01(Crouch);
            if (!_stayDown)
                _knock = Mathf.Max(0f, _knock - dt * 0.9f);
            float down = Mathf.Clamp01(_knock * 1.6f);         // flat for a moment, then rises
            _model.localPosition = new Vector3(0f, _swimDepth + bob * (1f - sit) - sit * HipHeight * 0.55f, 0f);
            _model.localRotation = Quaternion.Euler(-80f * down, 0f, 0f);
            _torso.localRotation = Quaternion.Euler(_lean * (1f - sit), 0f, 0f);

            if (sit > 0.01f)
            {
                // Seated: thighs forward, hands on the wheel.
                _legL.localRotation = _legR.localRotation = Quaternion.Euler(-80f * sit, 0f, 0f);
                _armL.localRotation = _armR.localRotation = Quaternion.Euler(-60f * sit, 0f, 0f);
            }
            else if (Swimming)
            {
                _legL.localRotation = Quaternion.Euler(swing * 0.5f, 0f, 0f);
                _legR.localRotation = Quaternion.Euler(-swing * 0.5f, 0f, 0f);
                _armL.localRotation = Quaternion.Euler(_phase * Mathf.Rad2Deg, 0f, 0f);
                _armR.localRotation = Quaternion.Euler(_phase * Mathf.Rad2Deg + 180f, 0f, 0f);
            }
            else
            {
                _legL.localRotation = Quaternion.Euler(swing, 0f, 0f);
                _legR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
                // Arms swing opposite the legs; an aiming officer holds the pistol out straight.
                _armL.localRotation = Quaternion.Euler(-swing * 1.1f - 8f * moving, 0f, 0f);
                _armR.localRotation = Aiming ? Quaternion.Euler(-90f, 0f, 0f) : Quaternion.Euler(swing * 1.1f - 8f * moving, 0f, 0f);
                if (Panicking)
                {
                    // Both arms flailing over the head.
                    float flail = Mathf.Sin(Time.time * 18f + _phase) * 25f;
                    _armL.localRotation = Quaternion.Euler(0f, 0f, -150f + flail);
                    _armR.localRotation = Quaternion.Euler(0f, 0f, 150f + flail);
                }
                else if (Talking && moving < 0.05f)
                    _armR.localRotation = Quaternion.Euler(-40f - Mathf.Max(0f, Mathf.Sin(Time.time * 3f + transform.position.x)) * 50f, 0f, 0f);
            }
        }
    }
}
