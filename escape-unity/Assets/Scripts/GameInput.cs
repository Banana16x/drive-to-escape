using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Escape
{
    /// <summary>All player controls, keyboard and gamepad, defined in one place.</summary>
    public static class GameInput
    {
        public static InputAction Steer { get; private set; }
        public static InputAction Brake { get; private set; }
        public static InputAction Handbrake { get; private set; }
        public static InputAction Nitro { get; private set; }
        public static InputAction Pause { get; private set; }
        public static InputAction Confirm { get; private set; }
        public static InputAction Quit { get; private set; }
        public static InputAction Interact { get; private set; }   // exit / enter a vehicle
        public static InputAction Move { get; private set; }       // on foot
        public static InputAction Ability { get; private set; }    // the special vehicle power
        public static InputAction Map { get; private set; }        // full world map
        public static InputAction Accelerate { get; private set; } // W: the gas pedal in manual driving
        public static InputAction DebugMenu { get; private set; }  // developer tools (editor and dev builds)
        public static InputAction Telemetry { get; private set; }
        public static InputAction Horn { get; private set; }
        public static InputAction Photo { get; private set; }
        public static InputAction Radio { get; private set; }      // R in a run: next radio station      // P while paused: photo mode       // H: traffic moves over, people jump

        static bool _ready;

        public static void Init()
        {
            if (_ready)
            {
                // Statics survive between editor play sessions (no domain reload), but leaving
                // Play disables every action: switch them back on.
                EnableAll();
                return;
            }
            _ready = true;

            Steer = new InputAction("Steer", InputActionType.Value);
            Steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
            Steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/leftArrow").With("Positive", "<Keyboard>/rightArrow");
            Steer.AddBinding("<Gamepad>/leftStick/x").WithProcessor("axisDeadzone(min=0.15)");

            Brake = Button("Brake", "<Keyboard>/s", "<Keyboard>/downArrow", "<Gamepad>/leftTrigger");
            Handbrake = Button("Handbrake", "<Keyboard>/leftCtrl", "<Gamepad>/rightShoulder");
            Interact = Button("Interact", "<Keyboard>/space", "<Gamepad>/buttonNorth");
            Ability = Button("Ability", "<Keyboard>/e", "<Mouse>/rightButton", "<Gamepad>/buttonEast");
            Map = Button("Map", "<Keyboard>/m", "<Keyboard>/tab", "<Gamepad>/dpad/up");
            Accelerate = Button("Accelerate", "<Keyboard>/w", "<Keyboard>/upArrow", "<Gamepad>/rightTrigger");   // a pedal, not the steering stick
            DebugMenu = Button("DebugMenu", "<Keyboard>/f1");
            Telemetry = Button("Telemetry", "<Keyboard>/f2");
            Horn = Button("Horn", "<Keyboard>/h", "<Gamepad>/leftStickPress");
            Radio = Button("Radio", "<Keyboard>/r", "<Gamepad>/dpad/right");
            Photo = Button("Photo", "<Keyboard>/p", "<Gamepad>/rightStickPress");   // not the d-pad: that moves through the pause menu

            // On foot: move relative to the camera.
            Move = new InputAction("Move", InputActionType.Value);
            Move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            Move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            Move.AddBinding("<Gamepad>/leftStick").WithProcessor("stickDeadzone");
            Nitro = Button("Nitro", "<Keyboard>/leftShift", "<Keyboard>/rightShift", "<Gamepad>/buttonWest");
            Pause = Button("Pause", "<Keyboard>/escape", "<Gamepad>/start");
            Confirm = Button("Confirm", "<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Keyboard>/r", "<Gamepad>/buttonSouth");
            Quit = Button("Quit", "<Keyboard>/q", "<Gamepad>/select");

            LoadBindings();
            EnableAll();
        }

        static void EnableAll()
        {
            foreach (var a in new[] { Steer, Brake, Handbrake, Nitro, Pause, Confirm, Quit, Interact, Move, Ability, Map, DebugMenu, Telemetry, Accelerate, Horn, Photo, Radio })
                a.Enable();
        }

        // --- Rebinding (Settings > Controls) ---

        /// <summary>A rebindable keyboard control: its label, action and which binding of it is the key.</summary>
        public readonly struct Rebindable
        {
            public readonly string Label;
            public readonly InputAction Action;
            public readonly int Index;
            public Rebindable(string label, InputAction action, int index) { Label = label; Action = action; Index = index; }
            public string Key => Action.GetBindingDisplayString(Index).ToUpperInvariant();
        }

        /// <summary>The keyboard controls players can change (the first keyboard binding of each).</summary>
        public static Rebindable[] Rebindables()
        {
            Init();
            return new[]
            {
                new Rebindable("Steer left", Steer, 1),        // the A/D composite: 0 = composite, 1 = negative, 2 = positive
                new Rebindable("Steer right", Steer, 2),
                new Rebindable("Brake / reverse", Brake, FirstKey(Brake)),
                new Rebindable("Gas (manual driving)", Accelerate, FirstKey(Accelerate)),
                new Rebindable("Drift", Handbrake, FirstKey(Handbrake)),
                new Rebindable("Nitro", Nitro, FirstKey(Nitro)),
                new Rebindable("Vehicle power", Ability, FirstKey(Ability)),
                new Rebindable("Get in / out", Interact, FirstKey(Interact)),
                new Rebindable("Horn", Horn, FirstKey(Horn)),
                new Rebindable("Map", Map, FirstKey(Map)),
            };
        }

        static int FirstKey(InputAction a)
        {
            for (int i = 0; i < a.bindings.Count; i++)
                if (!a.bindings[i].isComposite && !a.bindings[i].isPartOfComposite && a.bindings[i].path.StartsWith("<Keyboard>"))
                    return i;
            return 0;
        }

        const string BindingsKey = "Escape.Bindings.v2";

        static InputAction[] Rebound => new[] { Steer, Brake, Accelerate, Handbrake, Nitro, Ability, Interact, Horn, Map };

        /// <summary>Waits for the next key press and binds it (ESC cancels). done(true) once it's set.</summary>
        public static void Rebind(Rebindable r, System.Action<bool> done)
        {
            bool wasEnabled = r.Action.enabled;
            r.Action.Disable();
            _op = r.Action.PerformInteractiveRebinding(r.Index)
                .WithControlsExcluding("<Mouse>")
                .WithControlsExcluding("<Gamepad>")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnComplete(op =>
                {
                    op.Dispose();
                    _op = null;
                    if (wasEnabled) r.Action.Enable();
                    SaveBindings();
                    done?.Invoke(true);
                })
                .OnCancel(op =>
                {
                    op.Dispose();
                    _op = null;
                    if (wasEnabled) r.Action.Enable();
                    done?.Invoke(false);
                })
                .Start();
        }

        static InputActionRebindingExtensions.RebindingOperation _op;

        /// <summary>Abandons a rebind in progress (the menu screen was left).</summary>
        public static void CancelRebind() => _op?.Cancel();

        public static void ResetBindings()
        {
            foreach (var a in Rebound)
                a.RemoveAllBindingOverrides();
            PlayerPrefs.DeleteKey(BindingsKey);
            PlayerPrefs.Save();
        }

        // Saved as "action|bindingIndex|path" lines: binding ids are new GUIDs on every launch
        // (the actions are built in code), so Unity's own JSON format can't find them again.
        static void SaveBindings()
        {
            var lines = new System.Collections.Generic.List<string>();
            foreach (var a in Rebound)
                for (int i = 0; i < a.bindings.Count; i++)
                    if (!string.IsNullOrEmpty(a.bindings[i].overridePath))
                        lines.Add(a.name + "|" + i + "|" + a.bindings[i].overridePath);
            PlayerPrefs.SetString(BindingsKey, string.Join("\n", lines));
            PlayerPrefs.Save();
        }

        static void LoadBindings()
        {
            var saved = PlayerPrefs.GetString(BindingsKey, "");
            if (string.IsNullOrEmpty(saved))
                return;
            foreach (var line in saved.Split('\n'))
            {
                var bits = line.Split('|');
                if (bits.Length != 3 || !int.TryParse(bits[1], out int index))
                    continue;
                var action = System.Array.Find(Rebound, a => a.name == bits[0]);
                if (action != null && index >= 0 && index < action.bindings.Count)
                    action.ApplyBindingOverride(index, bits[2]);
            }
        }

        /// <summary>
        /// Mouse steering: while the left button is held (and not over a menu), the point
        /// on the ground under the cursor. The car steers toward it; on foot you run to it.
        /// </summary>
        public static bool MouseTarget(out Vector3 point)
        {
            point = default;
            var mouse = Mouse.current;
            var cam = Camera.main;
            if (mouse == null || cam == null || !mouse.leftButton.isPressed)
                return false;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return false;
            var ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance))
                return false;
            point = ray.GetPoint(distance);
            return true;
        }

        static InputAction Button(string name, params string[] bindings)
        {
            var a = new InputAction(name, InputActionType.Button);
            foreach (var b in bindings)
                a.AddBinding(b);
            return a;
        }
    }
}
