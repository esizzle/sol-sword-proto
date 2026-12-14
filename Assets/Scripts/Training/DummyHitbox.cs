using System.Collections;
using UnityEngine;
using Sol.Combat;

namespace Sol.Training
{
    /// <summary>
    /// One body region of the training dummy. Carries a collider and forwards damage to the shared
    /// <see cref="TrainingDummy"/>. Also owns the region's hit flash.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class DummyHitbox : MonoBehaviour, IHitbox
    {
        [SerializeField] BodyRegion region = BodyRegion.Torso;
        [SerializeField] TrainingDummy owner;
        [Tooltip("Renderers that flash when this region is struck. Defaults to the renderer on this object.")]
        [SerializeField] Renderer[] flashRenderers;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        MaterialPropertyBlock _block;
        Coroutine _flash;

        public IDamageable Receiver => owner;
        public BodyRegion Region => region;

        public void Configure(BodyRegion newRegion, TrainingDummy newOwner)
        {
            region = newRegion;
            owner = newOwner;
        }

        void Awake()
        {
            if (owner == null) owner = GetComponentInParent<TrainingDummy>();
            if (flashRenderers == null || flashRenderers.Length == 0)
            {
                var r = GetComponent<Renderer>();
                if (r != null) flashRenderers = new[] { r };
            }
        }

        public void Flash(Color color, float duration)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || flashRenderers == null) return;
            if (_flash != null) StopCoroutine(_flash);
            _flash = StartCoroutine(FlashRoutine(color, duration));
        }

        IEnumerator FlashRoutine(Color color, float duration)
        {
            _block ??= new MaterialPropertyBlock();
            float t = 0f;
            while (t < duration)
            {
                float k = 1f - t / duration;
                k *= k;
                foreach (var r in flashRenderers)
                {
                    if (r == null) continue;
                    var baseColor = r.sharedMaterial != null && r.sharedMaterial.HasProperty(BaseColorId)
                        ? r.sharedMaterial.GetColor(BaseColorId)
                        : Color.gray;
                    r.GetPropertyBlock(_block);
                    _block.SetColor(BaseColorId, Color.Lerp(baseColor, color, k));
                    _block.SetColor(EmissionColorId, color * (k * 2f));
                    r.SetPropertyBlock(_block);
                }
                t += Time.deltaTime;
                yield return null;
            }
            foreach (var r in flashRenderers)
                if (r != null) r.SetPropertyBlock(null);
            _flash = null;
        }
    }
}
