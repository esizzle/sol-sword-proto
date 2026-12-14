using TMPro;
using UnityEngine;

namespace Sol.UI
{
    /// <summary>World-space floating damage text: faces the camera, rises and fades out.</summary>
    [RequireComponent(typeof(TextMeshPro))]
    public class DamageNumber : MonoBehaviour
    {
        [SerializeField, Min(0.05f)] float lifetime = 1f;
        [SerializeField] float riseSpeed = 0.6f;
        [Tooltip("Scale over normalised lifetime (small pop at spawn).")]
        [SerializeField] AnimationCurve scaleOverLife = new AnimationCurve(
            new Keyframe(0f, 0.6f), new Keyframe(0.08f, 1.2f), new Keyframe(0.2f, 1f), new Keyframe(1f, 0.9f));
        [Tooltip("Alpha over normalised lifetime.")]
        [SerializeField] AnimationCurve alphaOverLife = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.6f, 1f), new Keyframe(1f, 0f));

        TextMeshPro _text;
        Transform _camera;
        Color _color;
        float _age;
        Vector3 _baseScale;
        System.Action<DamageNumber> _onFinished;

        bool _initialised;

        void Awake() => Init();

        void Init()
        {
            if (_initialised) return;
            _initialised = true;
            _text = GetComponent<TextMeshPro>();
            _baseScale = transform.localScale;
        }

        public void Show(string text, Color color, Vector3 position, Transform cameraTransform,
            System.Action<DamageNumber> onFinished)
        {
            Init();
            _text.text = text;
            _color = color;
            _text.color = color;
            _camera = cameraTransform;
            _onFinished = onFinished;
            _age = 0f;
            transform.position = position;
            gameObject.SetActive(true);
            Face();
        }

        void LateUpdate()
        {
            _age += Time.deltaTime;
            float t = _age / lifetime;
            if (t >= 1f)
            {
                gameObject.SetActive(false);
                _onFinished?.Invoke(this);
                return;
            }

            transform.position += Vector3.up * (riseSpeed * Time.deltaTime);
            transform.localScale = _baseScale * scaleOverLife.Evaluate(t);
            Color c = _color;
            c.a = _color.a * alphaOverLife.Evaluate(t);
            _text.color = c;
            Face();
        }

        void Face()
        {
            if (_camera == null) return;
            // Text faces the viewer: its forward points away from the camera.
            transform.rotation = Quaternion.LookRotation(transform.position - _camera.position, _camera.up);
        }
    }
}
