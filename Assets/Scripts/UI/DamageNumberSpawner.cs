using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Sol.Combat;

namespace Sol.UI
{
    /// <summary>Spawns pooled floating damage numbers at impact points for every damage event.</summary>
    public class DamageNumberSpawner : MonoBehaviour
    {
        [SerializeField] DamageNumber prefab;
        [Tooltip("Camera the numbers face. Defaults to Camera.main.")]
        [SerializeField] Camera viewCamera;
        [SerializeField, Min(1)] int initialPoolSize = 12;

        [Header("Colours by intensity")]
        [SerializeField] Color lightColor = Color.white;
        [SerializeField] Color normalColor = new Color(1f, 0.9f, 0.15f);
        [SerializeField] Color heavyColor = new Color(1f, 0.15f, 0.1f);

        [Header("Placement")]
        [Tooltip("Pulls the number slightly toward the camera so it isn't hidden inside the target.")]
        [SerializeField] float towardCameraOffset = 0.15f;
        [SerializeField] float randomJitter = 0.05f;

        readonly Stack<DamageNumber> _pool = new Stack<DamageNumber>();

        void Awake()
        {
            if (viewCamera == null) viewCamera = Camera.main;
#if UNITY_EDITOR
            if (prefab == null)
            {
                var go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/DamageNumber.prefab");
                if (go != null) prefab = go.GetComponent<DamageNumber>();
            }
#endif
            if (prefab == null)
            {
                Debug.LogWarning("[DamageNumberSpawner] No DamageNumber prefab assigned; using a built-in fallback. " +
                                 "Re-run SOL > Build Training Arena to restore the prefab reference.", this);
                prefab = CreateFallbackTemplate();
            }
            for (int i = 0; i < initialPoolSize; i++) _pool.Push(Create());
        }

        void OnEnable() => DamageEvents.DamageApplied += OnDamageApplied;
        void OnDisable() => DamageEvents.DamageApplied -= OnDamageApplied;

        DamageNumber CreateFallbackTemplate()
        {
            var go = new GameObject("DamageNumber (fallback template)");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.fontSize = 3f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.rectTransform.sizeDelta = new Vector2(2f, 0.6f);
            return go.AddComponent<DamageNumber>();
        }

        DamageNumber Create()
        {
            var n = Instantiate(prefab, transform);
            n.gameObject.SetActive(false);
            return n;
        }

        void OnDamageApplied(IDamageable receiver, DamageInfo info)
        {
            if (prefab == null) return;
            if (viewCamera == null) viewCamera = Camera.main;
            Transform cam = viewCamera != null ? viewCamera.transform : null;

            Vector3 pos = info.Point;
            if (cam != null) pos += (cam.position - pos).normalized * towardCameraOffset;
            pos += Random.insideUnitSphere * randomJitter;

            var n = _pool.Count > 0 ? _pool.Pop() : Create();
            n.Show(Mathf.RoundToInt(info.Amount).ToString(), ColorFor(info.Intensity), pos, cam, Return);
        }

        void Return(DamageNumber n) => _pool.Push(n);

        public Color ColorFor(AttackIntensity intensity)
        {
            switch (intensity)
            {
                case AttackIntensity.Light: return lightColor;
                case AttackIntensity.Heavy: return heavyColor;
                default: return normalColor;
            }
        }
    }
}
