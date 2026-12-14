using UnityEngine;

namespace Sol.Player
{
    /// <summary>
    /// Very simple procedural right arm: a forearm stretched from a fixed elbow-ish anchor to the grip, plus a hand
    /// at the grip. Purely visual; no colliders.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class FirstPersonArm : MonoBehaviour
    {
        [SerializeField] Transform grip;
        [SerializeField] Transform forearm;
        [SerializeField] Transform hand;
        [Tooltip("Elbow anchor in the rig's local space.")]
        [SerializeField] Vector3 elbowAnchor = new Vector3(0.32f, -0.55f, 0.05f);
        [Tooltip("How far the elbow is pulled toward the grip (keeps the forearm a plausible length).")]
        [SerializeField, Range(0f, 1f)] float elbowFollow = 0.45f;
        [SerializeField, Min(0.01f)] float forearmThickness = 0.07f;
        [SerializeField, Min(0.05f)] float maxForearmLength = 0.38f;

        void LateUpdate()
        {
            if (grip == null || forearm == null) return;
            Transform space = transform;
            Vector3 gripLocal = space.InverseTransformPoint(grip.position);
            Vector3 elbow = Vector3.Lerp(elbowAnchor, gripLocal, elbowFollow);
            Vector3 dir = gripLocal - elbow;
            float len = Mathf.Min(dir.magnitude, maxForearmLength);
            if (len < 1e-4f) return;
            Vector3 n = dir.normalized;
            Vector3 start = gripLocal - n * len;

            forearm.localPosition = (start + gripLocal) * 0.5f;
            forearm.localRotation = Quaternion.FromToRotation(Vector3.up, n);
            // Unity cylinder primitive is 2 units tall.
            forearm.localScale = new Vector3(forearmThickness, len * 0.5f, forearmThickness);

            if (hand != null)
            {
                hand.position = grip.position;
                hand.rotation = grip.rotation;
            }
        }
    }
}
