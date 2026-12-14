using System.Collections.Generic;
using UnityEngine;

namespace Sol.Combat
{
    /// <summary>The set of attacks a combatant can perform, looked up by direction and intensity.</summary>
    [CreateAssetMenu(menuName = "SOL/Combat/Attack Library", fileName = "AttackLibrary")]
    public class AttackLibrary : ScriptableObject
    {
        [SerializeField] List<AttackData> attacks = new List<AttackData>();

        readonly Dictionary<(AttackDirection, AttackIntensity), AttackData> _lookup =
            new Dictionary<(AttackDirection, AttackIntensity), AttackData>();

        public IReadOnlyList<AttackData> Attacks => attacks;

        public void SetAttacks(IEnumerable<AttackData> newAttacks)
        {
            attacks = new List<AttackData>(newAttacks);
            _lookup.Clear();
        }

        public AttackData Get(AttackDirection direction, AttackIntensity intensity)
        {
            if (_lookup.Count == 0) Rebuild();
            _lookup.TryGetValue((direction, intensity), out var data);
            return data;
        }

        void OnEnable() => _lookup.Clear();
        void OnValidate() => _lookup.Clear();

        void Rebuild()
        {
            _lookup.Clear();
            foreach (var a in attacks)
            {
                if (a == null) continue;
                var key = (a.direction, a.intensity);
                if (_lookup.ContainsKey(key))
                    Debug.LogWarning($"[AttackLibrary] Duplicate attack for {a.intensity} {a.direction}: {a.name}", this);
                else
                    _lookup.Add(key, a);
            }
        }
    }
}
