using System.Collections.Generic;
using UnityEngine;

namespace Sol.Combat
{
    /// <summary>A contact between the blade and a hitbox found during a sweep.</summary>
    public struct WeaponHit
    {
        public IHitbox Hitbox;
        public Collider Collider;
        public Vector3 Point;
        public Vector3 Normal;
        /// <summary>0..1 position of the contact within the sweep that found it (for ordering).</summary>
        public float SweepTime;
    }

    /// <summary>
    /// Swept blade collision. While active, every <see cref="Sweep"/> call interpolates the blade between its pose
    /// at the previous sweep and its current pose (position lerp + rotation slerp, so arcs are respected), in as many
    /// sub-steps as needed to keep tip travel and rotation per sub-step small, and sphere-casts several points along
    /// the blade between consecutive sub-steps. This makes detection follow the visible trajectory regardless of
    /// frame rate or swing speed.
    /// </summary>
    [DisallowMultipleComponent]
    public class SwordHitDetection : MonoBehaviour
    {
        [Header("Blade")]
        [Tooltip("Point at the base of the blade (just above the guard).")]
        [SerializeField] Transform bladeBase;
        [Tooltip("Point at the tip of the blade.")]
        [SerializeField] Transform bladeTip;
        [Tooltip("Colliders under this root are ignored (the wielder). Defaults to the topmost parent.")]
        [SerializeField] Transform ownerRoot;

        [Header("Sampling")]
        [Tooltip("Number of sample points along the blade (base and tip included).")]
        [SerializeField, Range(2, 16)] int bladeSamples = 7;
        [Tooltip("Radius of each swept sphere. Roughly half the blade width.")]
        [SerializeField, Min(0.001f)] float castRadius = 0.03f;
        [Tooltip("Maximum distance the tip may travel per sub-step.")]
        [SerializeField, Min(0.005f)] float maxTipTravelPerStep = 0.04f;
        [Tooltip("Maximum blade rotation per sub-step, in degrees.")]
        [SerializeField, Range(0.5f, 45f)] float maxAnglePerStep = 3f;
        [SerializeField, Range(1, 256)] int maxSubSteps = 96;
        [SerializeField] LayerMask hitMask = ~0;
        [SerializeField] QueryTriggerInteraction triggerInteraction = QueryTriggerInteraction.Collide;

        [Header("Gizmos")]
        [SerializeField] bool drawGizmos = true;
        [Tooltip("How long sampled blade positions and contacts stay visible, in seconds.")]
        [SerializeField, Min(0f)] float gizmoPersistence = 2f;

        readonly RaycastHit[] _castBuffer = new RaycastHit[32];
        readonly Collider[] _overlapBuffer = new Collider[32];
        readonly Dictionary<IDamageable, WeaponHit> _bestPerReceiver = new Dictionary<IDamageable, WeaponHit>();

        Vector3 _localBase, _localTip;
        Vector3 _prevPos;
        Quaternion _prevRot;
        bool _active;

        struct GizmoLine { public Vector3 A, B; public float Time; public bool Active; }
        struct GizmoHit { public Vector3 Point; public float Time; }
        readonly List<GizmoLine> _gizmoLines = new List<GizmoLine>(2048);
        readonly List<GizmoHit> _gizmoHits = new List<GizmoHit>(32);

        public bool IsActive => _active;
        public Transform BladeBase => bladeBase;
        public Transform BladeTip => bladeTip;

        void Awake()
        {
            if (ownerRoot == null) ownerRoot = transform.root;
        }

        public void SetOwner(Transform owner) => ownerRoot = owner;

        /// <summary>Start a damage window. The current blade pose becomes the start of the first sweep.</summary>
        public void BeginActive(List<WeaponHit> results)
        {
            if (ownerRoot == null) ownerRoot = transform.root;
            _localBase = transform.InverseTransformPoint(bladeBase.position);
            _localTip = transform.InverseTransformPoint(bladeTip.position);
            _prevPos = transform.position;
            _prevRot = transform.rotation;
            _active = true;

            // Catch a blade that already overlaps something at the very start of the active phase.
            results.Clear();
            _bestPerReceiver.Clear();
            OverlapAt(_prevPos, _prevRot, 0f);
            Flush(results);
        }

        /// <summary>Sweep from the previous pose to the blade's current pose. Hits are returned in contact order.</summary>
        public void Sweep(List<WeaponHit> results)
        {
            results.Clear();
            if (!_active) return;

            Vector3 curPos = transform.position;
            Quaternion curRot = transform.rotation;

            Vector3 prevTip = _prevPos + _prevRot * _localTip;
            Vector3 curTip = curPos + curRot * _localTip;
            Vector3 prevBase = _prevPos + _prevRot * _localBase;
            Vector3 curBase = curPos + curRot * _localBase;

            float travel = Mathf.Max(Vector3.Distance(prevTip, curTip), Vector3.Distance(prevBase, curBase));
            float angle = Quaternion.Angle(_prevRot, curRot);
            int steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(travel / maxTipTravelPerStep, angle / maxAnglePerStep)),
                1, maxSubSteps);

            _bestPerReceiver.Clear();
            Vector3 stepPrevPos = _prevPos;
            Quaternion stepPrevRot = _prevRot;
            int samples = Mathf.Max(2, bladeSamples);

            for (int s = 1; s <= steps; s++)
            {
                float f = s / (float)steps;
                Vector3 stepPos = Vector3.Lerp(_prevPos, curPos, f);
                Quaternion stepRot = Quaternion.Slerp(_prevRot, curRot, f);

                for (int i = 0; i < samples; i++)
                {
                    float a = i / (float)(samples - 1);
                    Vector3 local = Vector3.Lerp(_localBase, _localTip, a);
                    Vector3 from = stepPrevPos + stepPrevRot * local;
                    Vector3 to = stepPos + stepRot * local;
                    CastSegment(from, to, (s - 1) / (float)steps, 1f / steps);
                }

                if (drawGizmos)
                    _gizmoLines.Add(new GizmoLine
                    {
                        A = stepPos + stepRot * _localBase, B = stepPos + stepRot * _localTip, Time = Time.time,
                        Active = true
                    });

                stepPrevPos = stepPos;
                stepPrevRot = stepRot;
            }

            _prevPos = curPos;
            _prevRot = curRot;
            Flush(results);
        }

        public void EndActive()
        {
            _active = false;
        }

        void CastSegment(Vector3 from, Vector3 to, float timeOffset, float timeScale)
        {
            Vector3 delta = to - from;
            float dist = delta.magnitude;
            if (dist < 1e-5f)
            {
                int count = Physics.OverlapSphereNonAlloc(to, castRadius, _overlapBuffer, hitMask, triggerInteraction);
                for (int i = 0; i < count; i++)
                    Consider(_overlapBuffer[i], _overlapBuffer[i].ClosestPoint(to), (to - _overlapBuffer[i].bounds.center).normalized, timeOffset);
                return;
            }

            Vector3 dir = delta / dist;
            int hits = Physics.SphereCastNonAlloc(from, castRadius, dir, _castBuffer, dist, hitMask, triggerInteraction);
            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = _castBuffer[i];
                Vector3 point = h.point;
                Vector3 normal = h.normal;
                // A cast that starts inside a collider reports distance 0 and a zero point.
                if (h.distance <= 0f && point == Vector3.zero)
                {
                    point = h.collider.ClosestPoint(from);
                    normal = -dir;
                }
                Consider(h.collider, point, normal, timeOffset + timeScale * (h.distance / dist));
            }
        }

        void OverlapAt(Vector3 pos, Quaternion rot, float time)
        {
            Vector3 a = pos + rot * _localBase;
            Vector3 b = pos + rot * _localTip;
            int count = Physics.OverlapCapsuleNonAlloc(a, b, castRadius, _overlapBuffer, hitMask, triggerInteraction);
            for (int i = 0; i < count; i++)
            {
                Collider c = _overlapBuffer[i];
                Vector3 mid = (a + b) * 0.5f;
                Consider(c, c.ClosestPoint(mid), (mid - c.bounds.center).normalized, time);
            }
        }

        void Consider(Collider col, Vector3 point, Vector3 normal, float time)
        {
            if (col == null) return;
            if (ownerRoot != null && col.transform.IsChildOf(ownerRoot)) return;

            IHitbox hitbox = col.GetComponentInParent<IHitbox>();
            if (hitbox == null || hitbox.Receiver == null) return;

            if (_bestPerReceiver.TryGetValue(hitbox.Receiver, out var existing) && existing.SweepTime <= time) return;
            _bestPerReceiver[hitbox.Receiver] = new WeaponHit
            {
                Hitbox = hitbox, Collider = col, Point = point, Normal = normal, SweepTime = time
            };
        }

        void Flush(List<WeaponHit> results)
        {
            foreach (var kv in _bestPerReceiver) results.Add(kv.Value);
            results.Sort((x, y) => x.SweepTime.CompareTo(y.SweepTime));
            if (drawGizmos)
                foreach (var r in results) _gizmoHits.Add(new GizmoHit { Point = r.Point, Time = Time.time });
            _bestPerReceiver.Clear();
        }

        void LateUpdate()
        {
            if (!drawGizmos) return;
            float cutoff = Time.time - gizmoPersistence;
            _gizmoLines.RemoveAll(l => l.Time < cutoff);
            _gizmoHits.RemoveAll(h => h.Time < cutoff);
            if (_gizmoLines.Count > 4000) _gizmoLines.RemoveRange(0, _gizmoLines.Count - 4000);
        }

        void OnDrawGizmos()
        {
            if (!drawGizmos) return;

            if (bladeBase != null && bladeTip != null)
            {
                Gizmos.color = _active ? Color.red : new Color(1f, 0.6f, 0.1f, 0.6f);
                int samples = Mathf.Max(2, bladeSamples);
                for (int i = 0; i < samples; i++)
                {
                    Vector3 p = Vector3.Lerp(bladeBase.position, bladeTip.position, i / (float)(samples - 1));
                    Gizmos.DrawWireSphere(p, castRadius);
                }
            }

            if (!Application.isPlaying) return;
            float now = Time.time;
            foreach (var l in _gizmoLines)
            {
                float age = gizmoPersistence > 0f ? Mathf.Clamp01((now - l.Time) / gizmoPersistence) : 0f;
                Gizmos.color = new Color(1f, 0.85f, 0.2f, 1f - age);
                Gizmos.DrawLine(l.A, l.B);
            }
            foreach (var h in _gizmoHits)
            {
                Gizmos.color = Color.magenta;
                Gizmos.DrawSphere(h.Point, 0.04f);
            }
        }
    }
}
