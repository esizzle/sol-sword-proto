using UnityEngine;
using Sol.Combat;

namespace Sol.Player
{
    /// <summary>
    /// Points the sword rig with the view. Yaw comes for free (the rig is a child of the body).
    /// Pitch follows the camera fully at rest (so the sword stays framed) and only partially during attacks,
    /// so e.g. a low sweep still targets the legs when you look slightly down at the opponent.
    /// </summary>
    [DefaultExecutionOrder(-30)]
    public class SwordRigAim : MonoBehaviour
    {
        [SerializeField] PlayerLook look;
        [SerializeField] CombatController combat;
        [Tooltip("Fraction of camera pitch applied to the rig while idle.")]
        [SerializeField, Range(0f, 1f)] float idlePitchFollow = 1f;
        [Tooltip("Fraction of camera pitch applied to the rig during an attack.")]
        [SerializeField, Range(0f, 1f)] float attackPitchFollow = 0.5f;
        [Tooltip("How fast the follow fraction blends between idle and attack values (per second).")]
        [SerializeField, Min(0.01f)] float blendSpeed = 8f;

        float _follow = 1f;

        void Update()
        {
            if (look == null) return;
            bool attacking = combat != null && combat.State != CombatState.Idle;
            float target = attacking ? attackPitchFollow : idlePitchFollow;
            _follow = Mathf.MoveTowards(_follow, target, blendSpeed * Time.deltaTime);
            transform.localRotation = Quaternion.Euler(look.Pitch * _follow, 0f, 0f);
        }
    }
}
