namespace Sol.Combat
{
    /// <summary>
    /// Intended target area of an attack, relative to the attacker's orientation.
    /// "Upper" means the attack targets the head (an overhead strike travelling downwards),
    /// not that the sword travels upwards.
    /// </summary>
    public enum AttackDirection
    {
        Forward = 0,
        Upper = 1,
        Lower = 2,
        Left = 3,
        Right = 4
    }
}
