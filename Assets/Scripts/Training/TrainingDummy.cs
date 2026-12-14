using System;
using System.Collections.Generic;
using UnityEngine;
using Sol.Combat;

namespace Sol.Training
{
    /// <summary>Record of a single hit on the dummy, kept for debugging.</summary>
    [Serializable]
    public struct DummyHitRecord
    {
        public float time;
        public string attack;
        public AttackDirection direction;
        public AttackIntensity intensity;
        public BodyRegion region;
        public float damage;
        public Vector3 point;

        public override string ToString() =>
            $"{time,7:0.00}s  {intensity,-6} {direction,-7} -> {region,-8} {damage,5:0.#}";
    }

    /// <summary>
    /// Stationary training dummy with infinite health. All body-region hitboxes forward to this receiver.
    /// </summary>
    public class TrainingDummy : MonoBehaviour, IDamageable
    {
        [Header("Feedback")]
        [SerializeField] Color flashColor = new Color(1f, 0.35f, 0.1f);
        [SerializeField, Min(0.01f)] float flashDuration = 0.18f;

        [Header("Debug")]
        [SerializeField, Min(1)] int maxRecords = 50;
        [SerializeField] bool logHits = true;
        [SerializeField] List<DummyHitRecord> recentHits = new List<DummyHitRecord>();

        public event Action<DamageInfo> Damaged;

        public float TotalDamageTaken { get; private set; }
        public int HitsTaken { get; private set; }
        public IReadOnlyList<DummyHitRecord> RecentHits => recentHits;

        DummyHitbox[] _hitboxes;

        void Awake()
        {
            _hitboxes = GetComponentsInChildren<DummyHitbox>(true);
        }

        public void ApplyDamage(in DamageInfo info)
        {
            // Infinite health: track the damage but never die.
            TotalDamageTaken += info.Amount;
            HitsTaken++;

            var record = new DummyHitRecord
            {
                time = Time.time, attack = info.AttackName, direction = info.Direction, intensity = info.Intensity,
                region = info.Region, damage = info.Amount, point = info.Point
            };
            recentHits.Add(record);
            if (recentHits.Count > maxRecords) recentHits.RemoveRange(0, recentHits.Count - maxRecords);
            if (logHits) Debug.Log($"[TrainingDummy] {record}", this);

            if (_hitboxes == null) _hitboxes = GetComponentsInChildren<DummyHitbox>(true);
            foreach (var hb in _hitboxes)
                if (hb.Region == info.Region) hb.Flash(flashColor, flashDuration);

            Damaged?.Invoke(info);
            DamageEvents.Raise(this, info);
        }

        [ContextMenu("Reset Stats")]
        public void ResetStats()
        {
            TotalDamageTaken = 0f;
            HitsTaken = 0;
            recentHits.Clear();
        }
    }
}
