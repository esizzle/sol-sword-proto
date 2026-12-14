using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using Sol.Combat;

namespace Sol.Player
{
    /// <summary>
    /// Translates controller / keyboard+mouse input into movement, look and attack requests.
    ///
    /// Attack buttons (default, intensityButtonsAttack = ON): X / LMB = normal attack, B / Left Shift = heavy attack,
    /// Y / Left Ctrl = light attack. Each press starts one attack. With the option OFF, B / Y are modifiers held with RT.
    /// Bindings live in Assets/Input/SolControls.inputactions (actions AttackButton, AttackTrigger, Heavy, Light).
    /// RT is currently unbound; bind it to the AttackTrigger action to make it a normal attack again.
    ///
    /// Attack selection rules:
    /// • One trigger press (rising edge past the press threshold) = one attack. The trigger must fall below the
    ///   release threshold before it can fire again, so holding it never repeats.
    /// • Direction and intensity modifiers may be held before the trigger. They are captured when the attack starts
    ///   and locked for its duration; releasing them mid-attack changes nothing.
    /// • Conflicts: if several directions (or both intensities) are held, the most recently pressed one wins.
    ///   No direction held = Forward; no intensity held = Normal.
    /// • Grace period: a modifier pressed up to <see cref="modifierGracePeriod"/> seconds AFTER the trigger still
    ///   counts, provided the attack is still winding up. The attack is re-selected and its wind-up restarts from the
    ///   sword's current pose (adds at most the grace period to that attack). Plain trigger presses get no delay.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class PlayerInputHandler : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] InputActionAsset actions;
        [SerializeField] string actionMapName = "Player";
        [SerializeField] PlayerMovement movement;
        [SerializeField] PlayerLook look;
        [SerializeField] CombatController combat;

        [Header("Stick Dead Zones (radial, applied to raw stick values)")]
        [SerializeField, Range(0f, 0.9f)] float moveStickInnerDeadZone = 0.15f;
        [SerializeField, Range(0.1f, 1f)] float moveStickOuterDeadZone = 0.95f;
        [SerializeField, Range(0f, 0.9f)] float lookStickInnerDeadZone = 0.12f;
        [SerializeField, Range(0.1f, 1f)] float lookStickOuterDeadZone = 0.95f;

        [Header("Attack Trigger")]
        [Tooltip("Trigger value at which an attack fires.")]
        [SerializeField, Range(0.05f, 1f)] float triggerPressThreshold = 0.6f;
        [Tooltip("Trigger must drop below this value before another attack can fire.")]
        [SerializeField, Range(0f, 0.95f)] float triggerReleaseThreshold = 0.3f;
        [Tooltip("Seconds after the trigger during which a newly pressed modifier still changes the attack.")]
        [SerializeField, Range(0f, 0.2f)] float modifierGracePeriod = 0.06f;

        [Header("Attack Buttons")]
        [Tooltip("ON: B / Left Shift perform a heavy attack and Y / Left Ctrl a light attack on their own; X / LMB is the normal attack. " +
                 "OFF: B and Y are modifiers that must be held while pulling RT.")]
        [SerializeField] bool intensityButtonsAttack = true;

        [Header("Mouse")]
        [SerializeField] bool lockCursorOnStart = true;

        public event Action DebugTogglePressed;

        /// <summary>Selection that would be used if an attack started right now (for the debug UI).</summary>
        public AttackDirection HeldDirection => ResolveDirection();
        public AttackIntensity HeldIntensity => intensityButtonsAttack ? AttackIntensity.Normal : ResolveIntensity();
        public bool IntensityButtonsAttack => intensityButtonsAttack;

        InputActionMap _map;
        InputAction _moveStick, _moveKeys, _lookStick, _lookMouse, _attackTrigger, _attackMouse, _attackButton;
        InputAction _heavy, _light, _dirUp, _dirDown, _dirLeft, _dirRight, _toggleDebug;

        readonly float[] _dirPressTime = new float[5];
        readonly float[] _intensityPressTime = new float[3];
        bool _triggerArmed = true;
        float _attackRequestTime = float.NegativeInfinity;
        AttackIntensity _lockedIntensity;

        public const string DefaultActionsPath = "Assets/Input/SolControls.inputactions";

        void Awake()
        {
#if UNITY_EDITOR
            if (actions == null)
            {
                actions = UnityEditor.AssetDatabase.LoadAssetAtPath<InputActionAsset>(DefaultActionsPath);
                if (actions != null)
                    Debug.LogWarning($"[PlayerInputHandler] Actions field was empty; using {DefaultActionsPath}. Re-run SOL > Build Training Arena to fix the reference.", this);
            }
#endif
            if (actions == null)
            {
                Debug.LogError("[PlayerInputHandler] No InputActionAsset assigned.", this);
                enabled = false;
                return;
            }
            _map = actions.FindActionMap(actionMapName, true);
            _moveStick = _map.FindAction("MoveStick", true);
            _moveKeys = _map.FindAction("MoveKeys", true);
            _lookStick = _map.FindAction("LookStick", true);
            _lookMouse = _map.FindAction("LookMouse", true);
            _attackTrigger = _map.FindAction("AttackTrigger", true);
            _attackMouse = _map.FindAction("AttackMouse", true);
            _attackButton = _map.FindAction("AttackButton", false);
            _heavy = _map.FindAction("Heavy", true);
            _light = _map.FindAction("Light", true);
            _dirUp = _map.FindAction("DirUp", true);
            _dirDown = _map.FindAction("DirDown", true);
            _dirLeft = _map.FindAction("DirLeft", true);
            _dirRight = _map.FindAction("DirRight", true);
            _toggleDebug = _map.FindAction("ToggleDebug", true);

            for (int i = 0; i < _dirPressTime.Length; i++) _dirPressTime[i] = float.NegativeInfinity;
            for (int i = 0; i < _intensityPressTime.Length; i++) _intensityPressTime[i] = float.NegativeInfinity;
        }

#if UNITY_EDITOR
        void Reset()
        {
            if (actions == null)
                actions = UnityEditor.AssetDatabase.LoadAssetAtPath<InputActionAsset>(DefaultActionsPath);
        }
#endif

        void OnEnable()
        {
            _map?.Enable();
            if (lockCursorOnStart) SetCursorLocked(true);
        }

        void OnDisable()
        {
            _map?.Disable();
        }

        void Update()
        {
            if (_map == null) return;
            float now = Time.time;

            // --- Cursor ---
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) SetCursorLocked(false);
            else if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            {
                SetCursorLocked(true);
                return; // the click that re-captures the mouse shouldn't also attack
            }

            // --- Movement ---
            Vector2 stickMove = ApplyRadialDeadZone(ReadRawVector2(_moveStick), moveStickInnerDeadZone, moveStickOuterDeadZone);
            Vector2 keyMove = _moveKeys.ReadValue<Vector2>();
            if (movement != null) movement.MoveInput = Vector2.ClampMagnitude(stickMove + keyMove, 1f);

            // --- Look ---
            if (look != null)
            {
                look.StickLookInput = ApplyRadialDeadZone(ReadRawVector2(_lookStick), lookStickInnerDeadZone, lookStickOuterDeadZone);
                look.MouseLookDelta = Cursor.lockState == CursorLockMode.Locked ? _lookMouse.ReadValue<Vector2>() : Vector2.zero;
            }

            // --- Modifiers (record presses before reading the trigger so same-frame presses count) ---
            bool modifierPressedThisFrame = false;
            modifierPressedThisFrame |= RecordPress(_dirUp, _dirPressTime, (int)AttackDirection.Upper, now);
            modifierPressedThisFrame |= RecordPress(_dirDown, _dirPressTime, (int)AttackDirection.Lower, now);
            modifierPressedThisFrame |= RecordPress(_dirLeft, _dirPressTime, (int)AttackDirection.Left, now);
            modifierPressedThisFrame |= RecordPress(_dirRight, _dirPressTime, (int)AttackDirection.Right, now);
            bool intensityPressed = RecordPress(_heavy, _intensityPressTime, (int)AttackIntensity.Heavy, now);
            intensityPressed |= RecordPress(_light, _intensityPressTime, (int)AttackIntensity.Light, now);
            if (!intensityButtonsAttack) modifierPressedThisFrame |= intensityPressed;

            // --- Attack trigger with hysteresis ---
            bool triggerPressed = false;
            float trigger = _attackTrigger.ReadValue<float>();
            if (_triggerArmed && trigger >= triggerPressThreshold)
            {
                triggerPressed = true;
                _triggerArmed = false;
            }
            else if (!_triggerArmed && trigger <= triggerReleaseThreshold)
            {
                _triggerArmed = true;
            }
            bool cursorLocked = Cursor.lockState == CursorLockMode.Locked;
            if (_attackMouse.WasPressedThisFrame() && cursorLocked) triggerPressed = true;
            if (_attackButton != null && _attackButton.WasPressedThisFrame()) triggerPressed = true;

            // Decide whether an attack starts this frame, and at which intensity.
            bool startAttack = false;
            AttackIntensity intensity = AttackIntensity.Normal;
            if (intensityButtonsAttack)
            {
                // Intensity buttons attack on their own; if both arrive in one frame, heavy wins.
                if (_heavy.WasPressedThisFrame()) { startAttack = true; intensity = AttackIntensity.Heavy; }
                else if (_light.WasPressedThisFrame()) { startAttack = true; intensity = AttackIntensity.Light; }
                else if (triggerPressed) { startAttack = true; intensity = AttackIntensity.Normal; }
            }
            else if (triggerPressed)
            {
                startAttack = true;
                intensity = ResolveIntensity();
            }

            if (combat != null)
            {
                if (startAttack)
                {
                    if (combat.TryStartAttack(ResolveDirection(), intensity))
                    {
                        _attackRequestTime = now;
                        _lockedIntensity = intensity;
                    }
                }
                else if (modifierPressedThisFrame && now - _attackRequestTime <= modifierGracePeriod &&
                         combat.State == CombatState.WindUp)
                {
                    // Grace period: a direction (or, in modifier mode, an intensity) pressed just after the attack
                    // button still counts.
                    combat.TryReselectAttack(ResolveDirection(), intensityButtonsAttack ? _lockedIntensity : ResolveIntensity());
                }
            }

            if (_toggleDebug.WasPressedThisFrame()) DebugTogglePressed?.Invoke();
        }

        static bool RecordPress(InputAction action, float[] times, int index, float now)
        {
            if (!action.WasPressedThisFrame()) return false;
            times[index] = now;
            return true;
        }

        AttackDirection ResolveDirection()
        {
            AttackDirection best = AttackDirection.Forward;
            float bestTime = float.NegativeInfinity;
            Check(_dirUp, AttackDirection.Upper);
            Check(_dirDown, AttackDirection.Lower);
            Check(_dirLeft, AttackDirection.Left);
            Check(_dirRight, AttackDirection.Right);
            return best;

            void Check(InputAction a, AttackDirection d)
            {
                if (a == null || !a.IsPressed()) return;
                float t = _dirPressTime[(int)d];
                if (t >= bestTime) { bestTime = t; best = d; }
            }
        }

        AttackIntensity ResolveIntensity()
        {
            if (_heavy == null) return AttackIntensity.Normal;
            bool heavy = _heavy.IsPressed();
            bool light = _light.IsPressed();
            if (heavy && light)
                return _intensityPressTime[(int)AttackIntensity.Heavy] >= _intensityPressTime[(int)AttackIntensity.Light]
                    ? AttackIntensity.Heavy
                    : AttackIntensity.Light;
            if (heavy) return AttackIntensity.Heavy;
            if (light) return AttackIntensity.Light;
            return AttackIntensity.Normal;
        }

        /// <summary>Reads stick values bypassing the Input System's default dead-zone so ours is the only one.</summary>
        static Vector2 ReadRawVector2(InputAction action)
        {
            Vector2 best = Vector2.zero;
            var controls = action.controls;
            for (int i = 0; i < controls.Count; i++)
            {
                if (controls[i] is InputControl<Vector2> v2 && v2.device.enabled)
                {
                    Vector2 v = v2.ReadUnprocessedValue();
                    if (v.sqrMagnitude > best.sqrMagnitude) best = v;
                }
            }
            return best;
        }

        static Vector2 ApplyRadialDeadZone(Vector2 v, float inner, float outer)
        {
            float mag = v.magnitude;
            if (mag <= inner) return Vector2.zero;
            float scaled = Mathf.InverseLerp(inner, Mathf.Max(outer, inner + 0.01f), mag);
            return v / mag * Mathf.Clamp01(scaled);
        }

        static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
