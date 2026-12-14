using System.Collections.Generic;
using UnityEngine;

namespace Sol.Combat
{
    public enum TrajectoryInterpolation
    {
        /// <summary>Straight segments between keys. Good for thrusts.</summary>
        Linear = 0,
        /// <summary>Smooth Catmull-Rom spline through the grip and blade-tip positions. Good for swings.</summary>
        Curved = 1
    }

    /// <summary>
    /// One concrete attack (a direction + intensity combination). Holds damage, timing and the procedural
    /// animation keys. Every one of the 15 combinations is its own asset, so each can be tuned independently.
    ///
    /// Timeline:  rest ──WindUp──▶ windUpPose ──Active (strikePath…)──▶ strikeEndPose ──Recovery──▶ recoveryPose ─▶ rest
    /// </summary>
    [CreateAssetMenu(menuName = "SOL/Combat/Attack Data", fileName = "Attack_")]
    public class AttackData : ScriptableObject
    {
        [Header("Identity")]
        public AttackDirection direction = AttackDirection.Forward;
        public AttackIntensity intensity = AttackIntensity.Normal;
        [Tooltip("Optional display name. Defaults to the asset name.")]
        public string displayName;

        [Header("Damage")]
        [Min(0f)] public float damage = 30f;

        [Header("Timing (seconds)")]
        [Min(0.01f)] public float windUpDuration = 0.20f;
        [Min(0.01f)] public float activeDuration = 0.18f;
        [Min(0.01f)] public float recoveryDuration = 0.30f;

        [Header("Poses (sword rig space: +X right, +Y up, +Z forward, metres / degrees)")]
        [Tooltip("If enabled, this attack starts from and returns to its own rest pose instead of the sword's default rest pose.")]
        public bool overrideRestPose;
        public SwordPose restPose;
        [Tooltip("Where the sword is cocked at the end of the wind-up (start of the active phase).")]
        public SwordPose windUpPose;
        [Tooltip("Intermediate points the sword passes through during the active phase.")]
        public List<SwordPose> strikePath = new List<SwordPose>();
        [Tooltip("Where the strike ends (end of the active phase).")]
        public SwordPose strikeEndPose;
        [Tooltip("Follow-through / settle pose passed through during recovery on the way back to rest.")]
        public SwordPose recoveryPose;

        [Header("Motion")]
        public TrajectoryInterpolation trajectory = TrajectoryInterpolation.Curved;
        [Tooltip("Maps normalised wind-up time to normalised progress towards the wind-up pose.")]
        public AnimationCurve windUpCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [Tooltip("Maps normalised active time to normalised progress along the strike path.")]
        public AnimationCurve activeCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        [Tooltip("Maps normalised recovery time to normalised progress back to rest.")]
        public AnimationCurve recoveryCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
        public float TotalDuration => windUpDuration + activeDuration + recoveryDuration;

        public float GetPhaseDuration(CombatState state)
        {
            switch (state)
            {
                case CombatState.WindUp: return windUpDuration;
                case CombatState.Active: return activeDuration;
                case CombatState.Recovery: return recoveryDuration;
                default: return 0f;
            }
        }

        /// <summary>Fills <paramref name="keys"/> with the active-phase keys: windUp, strikePath..., strikeEnd.</summary>
        public void GetActiveKeys(List<SwordPose> keys)
        {
            keys.Clear();
            keys.Add(windUpPose);
            if (strikePath != null) keys.AddRange(strikePath);
            keys.Add(strikeEndPose);
        }
    }
}
