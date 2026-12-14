using UnityEngine;

namespace Sol.Player
{
    /// <summary>Ground movement with acceleration, deceleration and gravity on a CharacterController.</summary>
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(-40)]
    public class PlayerMovement : MonoBehaviour
    {
        [Header("Speed")]
        [SerializeField, Min(0f)] float moveSpeed = 4.5f;
        [Tooltip("How quickly the player reaches the target speed (m/s²).")]
        [SerializeField, Min(0f)] float acceleration = 30f;
        [Tooltip("How quickly the player stops when input is released (m/s²).")]
        [SerializeField, Min(0f)] float deceleration = 40f;

        [Header("Gravity")]
        [SerializeField] float gravity = -20f;
        [Tooltip("Small downward speed applied while grounded to keep the controller snapped to the floor.")]
        [SerializeField] float groundedStickSpeed = -2f;

        CharacterController _controller;
        Vector3 _horizontalVelocity;
        float _verticalVelocity;

        /// <summary>Desired movement in local space (x = strafe, y = forward), magnitude 0..1.</summary>
        public Vector2 MoveInput { get; set; }
        public Vector3 Velocity => _horizontalVelocity + Vector3.up * _verticalVelocity;

        void Awake()
        {
            _controller = GetComponent<CharacterController>();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            Vector2 input = Vector2.ClampMagnitude(MoveInput, 1f);
            Vector3 target = (transform.right * input.x + transform.forward * input.y) * moveSpeed;

            float rate = target.sqrMagnitude > 0.0001f ? acceleration : deceleration;
            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, target, rate * dt);

            if (_controller.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = groundedStickSpeed;
            else
                _verticalVelocity += gravity * dt;

            _controller.Move((_horizontalVelocity + Vector3.up * _verticalVelocity) * dt);
        }
    }
}
