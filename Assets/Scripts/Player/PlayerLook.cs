using UnityEngine;

namespace Sol.Player
{
    /// <summary>First-person camera: yaw rotates the body, pitch rotates the camera pivot.</summary>
    [DefaultExecutionOrder(-50)]
    public class PlayerLook : MonoBehaviour
    {
        [SerializeField] Transform cameraPivot;
        [SerializeField] Camera playerCamera;

        [Header("Camera")]
        [SerializeField, Range(40f, 120f)] float fieldOfView = 75f;
        [SerializeField, Range(0f, 89f)] float maxPitch = 80f;
        [SerializeField] bool invertY;

        [Header("Controller")]
        [Tooltip("Horizontal turn speed at full stick deflection, degrees per second.")]
        [SerializeField, Min(0f)] float stickYawSpeed = 200f;
        [Tooltip("Vertical turn speed at full stick deflection, degrees per second.")]
        [SerializeField, Min(0f)] float stickPitchSpeed = 140f;
        [Tooltip("Response curve exponent. 1 = linear; higher = finer control near the centre.")]
        [SerializeField, Range(1f, 4f)] float stickResponseExponent = 2f;
        [Tooltip("Time (s) for stick turning to ramp up to full speed. 0 = instant.")]
        [SerializeField, Min(0f)] float stickAccelerationTime = 0.08f;

        [Header("Mouse")]
        [Tooltip("Degrees per mouse count.")]
        [SerializeField, Min(0f)] float mouseSensitivity = 0.1f;

        float _pitch;
        Vector2 _smoothedStick;

        /// <summary>Stick input with dead zones already applied, -1..1 per axis.</summary>
        public Vector2 StickLookInput { get; set; }
        /// <summary>Raw mouse delta accumulated for this frame.</summary>
        public Vector2 MouseLookDelta { get; set; }
        /// <summary>Current camera pitch in degrees (positive = looking down).</summary>
        public float Pitch => _pitch;
        public Camera Camera => playerCamera;

        void Start()
        {
            ApplyFov();
        }

        void OnValidate()
        {
            ApplyFov();
        }

        void ApplyFov()
        {
            if (playerCamera != null) playerCamera.fieldOfView = fieldOfView;
        }

        void Update()
        {
            float dt = Time.deltaTime;

            Vector2 stick = StickLookInput;
            Vector2 shaped = new Vector2(Shape(stick.x), Shape(stick.y));
            if (stickAccelerationTime > 0f)
            {
                float k = 1f - Mathf.Exp(-dt / stickAccelerationTime);
                // Ramp up smoothly, but stop immediately when the stick is released.
                _smoothedStick = shaped.sqrMagnitude < 1e-6f ? Vector2.zero : Vector2.Lerp(_smoothedStick, shaped, k);
            }
            else _smoothedStick = shaped;

            float yaw = _smoothedStick.x * stickYawSpeed * dt + MouseLookDelta.x * mouseSensitivity;
            float pitchDelta = _smoothedStick.y * stickPitchSpeed * dt + MouseLookDelta.y * mouseSensitivity;
            MouseLookDelta = Vector2.zero;

            transform.Rotate(0f, yaw, 0f, Space.Self);
            _pitch = Mathf.Clamp(_pitch + (invertY ? pitchDelta : -pitchDelta), -maxPitch, maxPitch);
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);

            if (playerCamera != null && !Mathf.Approximately(playerCamera.fieldOfView, fieldOfView)) ApplyFov();
        }

        float Shape(float v) => Mathf.Sign(v) * Mathf.Pow(Mathf.Abs(v), stickResponseExponent);
    }
}
