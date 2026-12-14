using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sol.Combat
{
    /// <summary>
    /// Attack state machine: Idle → WindUp → Active → Recovery → Idle.
    /// Input-agnostic: a player input handler or an AI calls <see cref="TryStartAttack"/>.
    /// Drives an <see cref="ISwordMotion"/> for visuals and a <see cref="SwordHitDetection"/> for contact,
    /// and applies damage to each receiver at most once per attack.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public class CombatController : MonoBehaviour
    {
        [SerializeField] AttackLibrary attackLibrary;
        [Tooltip("Component implementing ISwordMotion (e.g. SwordAnimator).")]
        [SerializeField] MonoBehaviour swordMotion;
        [SerializeField] SwordHitDetection hitDetection;
        [Tooltip("Reported as the instigator of damage. Defaults to this GameObject.")]
        [SerializeField] GameObject instigator;
        [SerializeField] bool logAttacks;

        public event Action<CombatState> StateChanged;
        public event Action<AttackData> AttackStarted;
        /// <summary>Raised when an attack's active phase ends. bool = whether it connected with anything.</summary>
        public event Action<AttackData, bool> AttackResolved;
        public event Action<DamageInfo> HitLanded;

        public CombatState State { get; private set; } = CombatState.Idle;
        public AttackData CurrentAttack { get; private set; }
        public AttackData LastAttack { get; private set; }
        /// <summary>Normalised (0..1) progress through the current phase.</summary>
        public float PhaseProgress => _phaseDuration > 0f ? Mathf.Clamp01(_phaseTime / _phaseDuration) : 0f;
        public float TimeSinceAttackStart => CurrentAttack != null ? Time.time - _attackStartTime : float.PositiveInfinity;
        public AttackLibrary Library => attackLibrary;

        ISwordMotion _motionCache;
        ISwordMotion _motion => _motionCache ??= swordMotion as ISwordMotion;
        float _phaseTime;
        float _phaseDuration;
        float _attackStartTime;
        int _attackSerial;
        bool _connected;
        readonly HashSet<IDamageable> _damagedThisAttack = new HashSet<IDamageable>();
        readonly List<WeaponHit> _hits = new List<WeaponHit>(8);

        void Awake()
        {
            if (_motion == null && swordMotion != null)
                Debug.LogError($"[CombatController] {swordMotion.GetType().Name} does not implement ISwordMotion.", this);
            if (instigator == null) instigator = gameObject;
        }

        public void Configure(AttackLibrary library, MonoBehaviour motion, SwordHitDetection detection)
        {
            attackLibrary = library;
            swordMotion = motion;
            hitDetection = detection;
            _motionCache = motion as ISwordMotion;
        }

        /// <summary>Begin an attack if idle. Direction and intensity are locked for the attack's duration.</summary>
        public bool TryStartAttack(AttackDirection direction, AttackIntensity intensity)
        {
            if (State != CombatState.Idle) return false;
            AttackData attack = Resolve(direction, intensity);
            if (attack == null) return false;

            _attackSerial++;
            _attackStartTime = Time.time;
            _connected = false;
            _damagedThisAttack.Clear();
            CurrentAttack = attack;
            LastAttack = attack;
            _motion?.BeginAttack(attack);
            EnterState(CombatState.WindUp);
            AttackStarted?.Invoke(attack);
            if (logAttacks) Debug.Log($"[Combat] Start {attack.DisplayName}", this);
            return true;
        }

        /// <summary>
        /// Swap the attack being wound up (used for the input grace period when a modifier arrives just after the
        /// trigger). Only allowed during wind-up; the wind-up restarts from the sword's current pose.
        /// </summary>
        public bool TryReselectAttack(AttackDirection direction, AttackIntensity intensity)
        {
            if (State != CombatState.WindUp || CurrentAttack == null) return false;
            if (CurrentAttack.direction == direction && CurrentAttack.intensity == intensity) return false;
            AttackData attack = Resolve(direction, intensity);
            if (attack == null) return false;

            CurrentAttack = attack;
            LastAttack = attack;
            _motion?.BeginAttack(attack);
            EnterState(CombatState.WindUp);
            AttackStarted?.Invoke(attack);
            if (logAttacks) Debug.Log($"[Combat] Re-selected {attack.DisplayName}", this);
            return true;
        }

        AttackData Resolve(AttackDirection direction, AttackIntensity intensity)
        {
            if (attackLibrary == null)
            {
                Debug.LogWarning("[CombatController] No AttackLibrary assigned.", this);
                return null;
            }
            AttackData attack = attackLibrary.Get(direction, intensity);
            if (attack == null)
                Debug.LogWarning($"[CombatController] No attack defined for {intensity} {direction}.", this);
            return attack;
        }

        void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>Advance the state machine by <paramref name="dt"/> seconds. Called from Update; public for tests.</summary>
        public void Tick(float dt)
        {
            if (State == CombatState.Idle)
            {
                _motion?.TickIdle(dt);
                return;
            }

            // Advance through phases, splitting the frame at phase boundaries so that the active window is
            // swept exactly up to its final pose even when a long frame crosses a boundary.
            int guard = 0;
            while (dt > 0f && State != CombatState.Idle && guard++ < 8)
            {
                float step = Mathf.Min(dt, _phaseDuration - _phaseTime);
                _phaseTime += step;
                dt -= step;

                _motion?.Evaluate(CurrentAttack, State, PhaseProgress);
                if (State == CombatState.Active && hitDetection != null)
                {
                    hitDetection.Sweep(_hits);
                    ProcessHits();
                }

                if (_phaseTime >= _phaseDuration - 1e-6f) AdvancePhase();
            }
        }

        void AdvancePhase()
        {
            switch (State)
            {
                case CombatState.WindUp:
                    EnterState(CombatState.Active);
                    if (hitDetection != null)
                    {
                        hitDetection.BeginActive(_hits);
                        ProcessHits();
                    }
                    break;
                case CombatState.Active:
                    hitDetection?.EndActive();
                    AttackResolved?.Invoke(CurrentAttack, _connected);
                    if (logAttacks && !_connected) Debug.Log($"[Combat] {CurrentAttack.DisplayName} missed", this);
                    EnterState(CombatState.Recovery);
                    break;
                case CombatState.Recovery:
                    _motion?.Evaluate(CurrentAttack, CombatState.Recovery, 1f);
                    CurrentAttack = null;
                    EnterState(CombatState.Idle);
                    break;
            }
        }

        void EnterState(CombatState state)
        {
            State = state;
            _phaseTime = 0f;
            _phaseDuration = CurrentAttack != null ? CurrentAttack.GetPhaseDuration(state) : 0f;
            StateChanged?.Invoke(state);
        }

        void ProcessHits()
        {
            for (int i = 0; i < _hits.Count; i++)
            {
                WeaponHit hit = _hits[i];
                IDamageable receiver = hit.Hitbox.Receiver;
                if (!_damagedThisAttack.Add(receiver)) continue; // once per receiver per attack

                var info = new DamageInfo(CurrentAttack.damage, CurrentAttack.direction, CurrentAttack.intensity,
                    CurrentAttack.DisplayName, _attackSerial, hit.Hitbox.Region, hit.Point, hit.Normal,
                    instigator != null ? instigator : gameObject,
                    Time.time);
                _connected = true;
                receiver.ApplyDamage(info);
                HitLanded?.Invoke(info);
                if (logAttacks) Debug.Log($"[Combat] HIT {info}", this);
            }
        }

        void OnDisable()
        {
            hitDetection?.EndActive();
        }
    }
}
