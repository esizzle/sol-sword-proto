using System.Collections.Generic;
using UnityEngine;
using Sol.Combat;

namespace Sol.EditorTools
{
    /// <summary>
    /// Default procedural keyframes for the 15 attacks. Poses are authored as (grip position, blade direction) in
    /// sword-rig space (eye height; +X right, +Y up, +Z forward). The cutting edge is aligned automatically with the
    /// direction the blade tip travels. Intensity variants scale the wind-up and follow-through around the same
    /// strike line so every intensity of a direction targets the same body area.
    /// </summary>
    public static class AttackPresets
    {
        const float BladeLength = 1.0f;

        // Must match SwordAnimator's default rest pose.
        static readonly Vector3 RestGrip = new Vector3(0.28f, -0.36f, 0.42f);
        static readonly Quaternion RestRot = Quaternion.Euler(50f, 0f, 10f);
        static Vector3 RestBlade => RestRot * Vector3.up;

        struct Key
        {
            public Vector3 Grip;
            public Vector3 Blade;
            public Key(Vector3 grip, Vector3 blade) { Grip = grip; Blade = blade.normalized; }
            public Vector3 Tip => Grip + Blade * BladeLength;
            public Key Mirror() => new Key(new Vector3(-Grip.x, Grip.y, Grip.z), new Vector3(-Blade.x, Blade.y, Blade.z));
        }

        class Shape
        {
            public Key WindUp;
            public Key[] Mids;
            public Key End;
            public Key Recovery;
            public TrajectoryInterpolation Trajectory = TrajectoryInterpolation.Curved;
            /// <summary>If set, used as the edge direction for all keys (thrusts); otherwise derived from tip motion.</summary>
            public Vector3? FixedEdge;
        }

        static Shape ShapeFor(AttackDirection dir)
        {
            switch (dir)
            {
                case AttackDirection.Forward:
                    return new Shape
                    {
                        Trajectory = TrajectoryInterpolation.Linear,
                        FixedEdge = Vector3.right,
                        WindUp = new Key(new Vector3(0.20f, -0.30f, 0.02f), new Vector3(0.05f, 0.15f, 1f)),
                        Mids = new[]
                        {
                            new Key(new Vector3(0.10f, -0.28f, 0.38f), new Vector3(0.02f, 0.06f, 1f)),
                            new Key(new Vector3(0.05f, -0.28f, 0.55f), new Vector3(0.0f, 0.03f, 1f)),
                        },
                        End = new Key(new Vector3(0.02f, -0.28f, 0.68f), new Vector3(0f, 0.02f, 1f)),
                        Recovery = new Key(new Vector3(0.20f, -0.33f, 0.40f), new Vector3(-0.1f, 0.6f, 0.8f)),
                    };

                case AttackDirection.Upper: // overhead, travelling DOWN onto the head
                    return new Shape
                    {
                        WindUp = new Key(new Vector3(0.18f, 0.22f, 0.00f), new Vector3(0.15f, 0.55f, -0.8f)),
                        Mids = new[]
                        {
                            new Key(new Vector3(0.10f, 0.32f, 0.28f), new Vector3(0f, 1f, 0.15f)),
                            new Key(new Vector3(0.04f, 0.12f, 0.52f), new Vector3(0f, 0.35f, 1f)),
                            new Key(new Vector3(0.00f, -0.10f, 0.55f), new Vector3(0f, -0.3f, 1f)),
                        },
                        End = new Key(new Vector3(0.00f, -0.32f, 0.42f), new Vector3(0f, -0.85f, 0.5f)),
                        Recovery = new Key(new Vector3(0.22f, -0.40f, 0.35f), new Vector3(0.1f, 0.4f, 0.9f)),
                    };

                case AttackDirection.Lower: // low sweep across the legs, right to left
                    return new Shape
                    {
                        WindUp = new Key(new Vector3(0.40f, -0.40f, 0.08f), new Vector3(0.75f, -0.25f, -0.6f)),
                        Mids = new[]
                        {
                            new Key(new Vector3(0.32f, -0.62f, 0.38f), new Vector3(0.85f, -0.45f, 0.35f)),
                            new Key(new Vector3(0.08f, -0.70f, 0.55f), new Vector3(0.1f, -0.55f, 0.85f)),
                            new Key(new Vector3(-0.22f, -0.66f, 0.42f), new Vector3(-0.75f, -0.5f, 0.5f)),
                        },
                        End = new Key(new Vector3(-0.32f, -0.55f, 0.22f), new Vector3(-0.85f, -0.35f, -0.25f)),
                        Recovery = new Key(new Vector3(0.15f, -0.45f, 0.35f), new Vector3(0.2f, 0.4f, 0.9f)),
                    };

                case AttackDirection.Left: // starts on the player's left, travels right (backhand)
                    return new Shape
                    {
                        WindUp = new Key(new Vector3(-0.28f, -0.05f, 0.12f), new Vector3(-0.85f, 0.3f, -0.4f)),
                        Mids = new[]
                        {
                            new Key(new Vector3(-0.25f, -0.18f, 0.40f), new Vector3(-0.75f, 0.0f, 0.65f)),
                            new Key(new Vector3(0.00f, -0.25f, 0.58f), new Vector3(0f, -0.05f, 1f)),
                            new Key(new Vector3(0.25f, -0.25f, 0.40f), new Vector3(0.8f, -0.08f, 0.6f)),
                        },
                        End = new Key(new Vector3(0.36f, -0.25f, 0.15f), new Vector3(0.85f, -0.12f, -0.5f)),
                        Recovery = new Key(new Vector3(0.25f, -0.38f, 0.38f), new Vector3(0.05f, 0.55f, 0.8f)),
                    };

                default: // Right: starts on the player's right, travels left (forehand) — mirror of Left
                {
                    var l = ShapeFor(AttackDirection.Left);
                    return new Shape
                    {
                        WindUp = l.WindUp.Mirror(),
                        Mids = System.Array.ConvertAll(l.Mids, k => k.Mirror()),
                        End = l.End.Mirror(),
                        // Recover toward the right-side rest rather than mirroring the recovery.
                        Recovery = new Key(new Vector3(0.10f, -0.38f, 0.40f), new Vector3(-0.15f, 0.55f, 0.8f)),
                    };
                }
            }
        }

        struct IntensityProfile
        {
            public float Damage, WindUp, Active, Recovery;
            public float WindUpScale;      // how far the wind-up pose sits from rest (1 = authored)
            public float FollowThrough;    // how far past the last mid the strike ends (1 = authored)
            public AnimationCurve WindUpCurve, ActiveCurve, RecoveryCurve;
        }

        static IntensityProfile ProfileFor(AttackIntensity i)
        {
            switch (i)
            {
                case AttackIntensity.Light:
                    return new IntensityProfile
                    {
                        Damage = 15f, WindUp = 0.10f, Active = 0.12f, Recovery = 0.18f,
                        WindUpScale = 0.6f, FollowThrough = 0.5f,
                        WindUpCurve = new AnimationCurve(new Keyframe(0, 0, 0, 2f), new Keyframe(1, 1, 0, 0)),
                        ActiveCurve = AnimationCurve.Linear(0, 0, 1, 1),
                        RecoveryCurve = AnimationCurve.EaseInOut(0, 0, 1, 1),
                    };
                case AttackIntensity.Heavy:
                    return new IntensityProfile
                    {
                        Damage = 60f, WindUp = 0.45f, Active = 0.25f, Recovery = 0.55f,
                        WindUpScale = 1.3f, FollowThrough = 1.3f,
                        WindUpCurve = new AnimationCurve(new Keyframe(0, 0, 0, 0), new Keyframe(0.55f, 0.8f, 1.4f, 1.4f), new Keyframe(1, 1, 0, 0)),
                        ActiveCurve = new AnimationCurve(new Keyframe(0, 0, 0, 0.3f), new Keyframe(1, 1, 1.9f, 0)),
                        RecoveryCurve = new AnimationCurve(new Keyframe(0, 0, 0, 0), new Keyframe(0.35f, 0.2f, 0.9f, 0.9f), new Keyframe(1, 1, 0, 0)),
                    };
                default:
                    return new IntensityProfile
                    {
                        Damage = 30f, WindUp = 0.20f, Active = 0.18f, Recovery = 0.30f,
                        WindUpScale = 1f, FollowThrough = 1f,
                        WindUpCurve = AnimationCurve.EaseInOut(0, 0, 1, 1),
                        ActiveCurve = new AnimationCurve(new Keyframe(0, 0, 0, 0.7f), new Keyframe(1, 1, 1.3f, 0)),
                        RecoveryCurve = AnimationCurve.EaseInOut(0, 0, 1, 1),
                    };
            }
        }

        public static void Fill(AttackData data, AttackDirection dir, AttackIntensity intensity)
        {
            Shape s = ShapeFor(dir);
            IntensityProfile p = ProfileFor(intensity);

            Key windUp = new Key(
                Vector3.LerpUnclamped(RestGrip, s.WindUp.Grip, p.WindUpScale),
                Vector3.SlerpUnclamped(RestBlade, s.WindUp.Blade, p.WindUpScale));
            Key lastMid = s.Mids[s.Mids.Length - 1];
            Key end = new Key(
                Vector3.LerpUnclamped(lastMid.Grip, s.End.Grip, p.FollowThrough),
                Vector3.SlerpUnclamped(lastMid.Blade, s.End.Blade, p.FollowThrough));

            var keys = new List<Key> { windUp };
            keys.AddRange(s.Mids);
            keys.Add(end);

            var poses = new List<SwordPose>(keys.Count);
            for (int k = 0; k < keys.Count; k++)
            {
                Vector3 edge;
                if (s.FixedEdge.HasValue) edge = s.FixedEdge.Value;
                else
                {
                    Vector3 prev = keys[Mathf.Max(k - 1, 0)].Tip;
                    Vector3 next = keys[Mathf.Min(k + 1, keys.Count - 1)].Tip;
                    edge = next - prev;
                }
                poses.Add(ToPose(keys[k], edge));
            }

            data.direction = dir;
            data.intensity = intensity;
            data.displayName = $"{intensity} {dir}";
            data.damage = p.Damage;
            data.windUpDuration = p.WindUp;
            data.activeDuration = p.Active;
            data.recoveryDuration = p.Recovery;
            data.overrideRestPose = false;
            data.restPose = new SwordPose(RestGrip, RestRot);
            data.windUpPose = poses[0];
            data.strikePath = poses.GetRange(1, poses.Count - 2);
            data.strikeEndPose = poses[poses.Count - 1];
            Vector3 recEdge = s.FixedEdge ?? (s.Recovery.Tip - end.Tip);
            data.recoveryPose = ToPose(s.Recovery, recEdge);
            data.trajectory = s.Trajectory;
            data.windUpCurve = p.WindUpCurve;
            data.activeCurve = p.ActiveCurve;
            data.recoveryCurve = p.RecoveryCurve;
        }

        /// <summary>Builds a pose whose local +Y is the blade and local +X the cutting edge.</summary>
        static SwordPose ToPose(Key k, Vector3 edgeHint)
        {
            Vector3 y = k.Blade;
            Vector3 e = edgeHint - Vector3.Dot(edgeHint, y) * y;
            if (e.sqrMagnitude < 1e-6f)
            {
                e = Vector3.Cross(y, Vector3.forward);
                if (e.sqrMagnitude < 1e-6f) e = Vector3.Cross(y, Vector3.up);
            }
            e.Normalize();
            Vector3 z = Vector3.Cross(e, y);
            return new SwordPose(k.Grip, Quaternion.LookRotation(z, y));
        }
    }
}
