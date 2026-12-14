using System.Collections.Generic;
using UnityEngine;

namespace Sol.Combat
{
    /// <summary>
    /// Abstraction over whatever moves the weapon. The combat controller only tells it which attack/phase/time to
    /// show; hit detection reads the resulting blade transforms. Replace this with an authored-animation or IK
    /// driver later without touching combat or damage code.
    /// </summary>
    public interface ISwordMotion
    {
        /// <summary>Called when an attack begins (or is re-selected during the input grace window).</summary>
        void BeginAttack(AttackData attack);
        /// <summary>Pose the weapon for <paramref name="phase"/> at normalised phase time <paramref name="t"/> (0..1).</summary>
        void Evaluate(AttackData attack, CombatState phase, float t);
        /// <summary>Called every frame while no attack is running.</summary>
        void TickIdle(float deltaTime);
    }

    /// <summary>
    /// Procedural sword animation. Moves the grip (wrist pivot) transform through the poses stored in
    /// <see cref="AttackData"/>, using animation curves for timing and Catmull-Rom splines on both the grip
    /// and the blade tip so swings follow curved arcs while thrusts can stay linear.
    /// </summary>
    [DisallowMultipleComponent]
    public class SwordAnimator : MonoBehaviour, ISwordMotion
    {
        [Tooltip("The grip / wrist pivot that gets animated. Its parent is the sword rig (eye height, follows the view).")]
        [SerializeField] Transform grip;

        [Tooltip("Default resting pose: lower right of the view.")]
        [SerializeField] SwordPose restPose = new SwordPose(new Vector3(0.28f, -0.36f, 0.42f), new Vector3(50f, 0f, 10f));

        [Tooltip("Length used to compute the blade-tip spline for curved trajectories. Roughly the blade length.")]
        [SerializeField, Min(0.1f)] float trajectoryReferenceLength = 1.0f;

        [Tooltip("How quickly the sword settles back into the rest pose when idle (only matters if something moved it).")]
        [SerializeField, Min(0f)] float idleSettleSpeed = 12f;

        [Header("Editor Preview")]
        [Tooltip("Draws this attack's grip (yellow) and tip (red) trajectory when the object is selected.")]
        [SerializeField] AttackData previewAttack;
        [SerializeField, Range(4, 128)] int previewSamples = 48;

        readonly List<SwordPose> _keys = new List<SwordPose>(8);
        SwordPose _attackStartPose;

        public Transform Grip => grip;
        public SwordPose DefaultRestPose => restPose;

        void Reset()
        {
            if (transform.childCount > 0) grip = transform.GetChild(0);
        }

        void Awake()
        {
            if (grip != null) ApplyPose(restPose);
        }

        public SwordPose RestFor(AttackData attack)
        {
            return attack != null && attack.overrideRestPose ? attack.restPose : restPose;
        }

        public void BeginAttack(AttackData attack)
        {
            _attackStartPose = CurrentPose();
        }

        public void Evaluate(AttackData attack, CombatState phase, float t)
        {
            if (grip == null || attack == null) return;
            t = Mathf.Clamp01(t);

            switch (phase)
            {
                case CombatState.WindUp:
                {
                    float u = attack.windUpCurve.Evaluate(t);
                    ApplyPose(SwordPose.Lerp(_attackStartPose, attack.windUpPose, u));
                    break;
                }
                case CombatState.Active:
                {
                    attack.GetActiveKeys(_keys);
                    float u = attack.activeCurve.Evaluate(t);
                    ApplyPose(EvaluatePath(_keys, u, attack.trajectory, trajectoryReferenceLength));
                    break;
                }
                case CombatState.Recovery:
                {
                    _keys.Clear();
                    _keys.Add(attack.strikeEndPose);
                    _keys.Add(attack.recoveryPose);
                    _keys.Add(RestFor(attack));
                    float u = attack.recoveryCurve.Evaluate(t);
                    ApplyPose(EvaluatePath(_keys, u, TrajectoryInterpolation.Curved, trajectoryReferenceLength));
                    break;
                }
                default:
                    ApplyPose(RestFor(attack));
                    break;
            }
        }

        public void TickIdle(float deltaTime)
        {
            if (grip == null) return;
            float k = 1f - Mathf.Exp(-idleSettleSpeed * deltaTime);
            ApplyPose(SwordPose.Lerp(CurrentPose(), restPose, k));
        }

        SwordPose CurrentPose() => new SwordPose(grip.localPosition, grip.localRotation);

        void ApplyPose(SwordPose pose)
        {
            grip.localPosition = pose.position;
            grip.localRotation = pose.Rotation;
        }

        /// <summary>Evaluates a multi-key path at normalised progress u (0..1). Keys are spaced uniformly in u.</summary>
        public static SwordPose EvaluatePath(List<SwordPose> keys, float u, TrajectoryInterpolation mode, float bladeLength)
        {
            int n = keys.Count;
            if (n == 0) return default;
            if (n == 1) return keys[0];

            int segments = n - 1;
            float x = Mathf.Clamp01(u) * segments;
            int i = Mathf.Min(Mathf.FloorToInt(x), segments - 1);
            float f = x - i;

            SwordPose k1 = keys[i];
            SwordPose k2 = keys[i + 1];

            if (mode == TrajectoryInterpolation.Linear)
                return SwordPose.Lerp(k1, k2, f);

            SwordPose k0 = keys[Mathf.Max(i - 1, 0)];
            SwordPose k3 = keys[Mathf.Min(i + 2, n - 1)];

            Vector3 gripPos = CatmullRom(k0.position, k1.position, k2.position, k3.position, f);
            Vector3 tipPos = CatmullRom(Tip(k0, bladeLength), Tip(k1, bladeLength), Tip(k2, bladeLength),
                Tip(k3, bladeLength), f);

            // Base orientation from slerp (gives the roll/edge alignment), then swing it so the blade points
            // exactly along the spline-derived grip->tip direction. This keeps the tip on a smooth arc.
            Quaternion rot = Quaternion.Slerp(k1.Rotation, k2.Rotation, f);
            Vector3 bladeDir = tipPos - gripPos;
            if (bladeDir.sqrMagnitude > 1e-6f)
                rot = Quaternion.FromToRotation(rot * Vector3.up, bladeDir.normalized) * rot;

            return new SwordPose(gripPos, rot);
        }

        static Vector3 Tip(SwordPose p, float length) => p.position + p.Rotation * (Vector3.up * length);

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                           (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        void OnDrawGizmosSelected()
        {
            if (previewAttack == null || grip == null || grip.parent == null) return;
            Transform space = grip.parent;
            var keys = new List<SwordPose>();

            void DrawPhase(List<SwordPose> k, TrajectoryInterpolation mode, Color gripColor, Color tipColor)
            {
                Vector3 prevGrip = default, prevTip = default;
                for (int s = 0; s <= previewSamples; s++)
                {
                    var pose = EvaluatePath(k, s / (float)previewSamples, mode, trajectoryReferenceLength);
                    Vector3 g = space.TransformPoint(pose.position);
                    Vector3 tip = space.TransformPoint(Tip(pose, trajectoryReferenceLength));
                    if (s > 0)
                    {
                        Gizmos.color = gripColor; Gizmos.DrawLine(prevGrip, g);
                        Gizmos.color = tipColor; Gizmos.DrawLine(prevTip, tip);
                    }
                    if (s % 8 == 0) { Gizmos.color = new Color(1f, 1f, 1f, 0.25f); Gizmos.DrawLine(g, tip); }
                    prevGrip = g; prevTip = tip;
                }
            }

            keys.Add(RestFor(previewAttack)); keys.Add(previewAttack.windUpPose);
            DrawPhase(keys, TrajectoryInterpolation.Linear, new Color(0.5f, 0.5f, 0.5f), new Color(0.6f, 0.6f, 1f));
            previewAttack.GetActiveKeys(keys);
            DrawPhase(keys, previewAttack.trajectory, Color.yellow, Color.red);
            keys.Clear(); keys.Add(previewAttack.strikeEndPose); keys.Add(previewAttack.recoveryPose); keys.Add(RestFor(previewAttack));
            DrawPhase(keys, TrajectoryInterpolation.Curved, new Color(0.4f, 0.4f, 0.4f), new Color(0.3f, 0.8f, 0.3f));
        }
    }
}
