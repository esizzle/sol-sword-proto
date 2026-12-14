namespace Sol.Combat
{
    /// <summary>Anything that can receive damage (training dummy, future enemies, the player...).</summary>
    public interface IDamageable
    {
        void ApplyDamage(in DamageInfo info);
    }

    /// <summary>
    /// A collider-bearing piece of a damageable (e.g. a body region). Several hitboxes can share one receiver;
    /// the combat system guarantees each attack damages a given receiver at most once.
    /// </summary>
    public interface IHitbox
    {
        IDamageable Receiver { get; }
        Sol.Training.BodyRegion Region { get; }
    }
}
