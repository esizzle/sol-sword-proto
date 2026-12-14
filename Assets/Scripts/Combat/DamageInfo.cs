using UnityEngine;
using Sol.Training;

namespace Sol.Combat
{
    /// <summary>Everything known about a single successful hit.</summary>
    public readonly struct DamageInfo
    {
        public readonly float Amount;
        public readonly AttackDirection Direction;
        public readonly AttackIntensity Intensity;
        public readonly string AttackName;
        public readonly int AttackSerial;
        public readonly BodyRegion Region;
        public readonly Vector3 Point;
        public readonly Vector3 Normal;
        public readonly GameObject Instigator;
        public readonly float Time;

        public DamageInfo(float amount, AttackDirection direction, AttackIntensity intensity, string attackName,
            int attackSerial, BodyRegion region, Vector3 point, Vector3 normal, GameObject instigator, float time)
        {
            Amount = amount;
            Direction = direction;
            Intensity = intensity;
            AttackName = attackName;
            AttackSerial = attackSerial;
            Region = region;
            Point = point;
            Normal = normal;
            Instigator = instigator;
            Time = time;
        }

        public override string ToString()
        {
            return $"{Intensity} {Direction} ({AttackName}) -> {Region} for {Amount:0.#}";
        }
    }

    /// <summary>
    /// Global notification hub for damage that has been applied. Receivers raise it after applying damage so that
    /// presentation (damage numbers, logs, audio...) stays decoupled from both the attacker and the receiver.
    /// </summary>
    public static class DamageEvents
    {
        public static event System.Action<IDamageable, DamageInfo> DamageApplied;

        public static void Raise(IDamageable receiver, in DamageInfo info)
        {
            DamageApplied?.Invoke(receiver, info);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            DamageApplied = null;
        }
    }
}
