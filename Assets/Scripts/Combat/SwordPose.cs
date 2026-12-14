using System;
using UnityEngine;

namespace Sol.Combat
{
    /// <summary>
    /// A pose of the sword grip (wrist pivot) in the local space of the sword rig.
    /// The rig sits at eye height: +X right, +Y up, +Z forward. The blade extends along the grip's local +Y.
    /// </summary>
    [Serializable]
    public struct SwordPose
    {
        public Vector3 position;
        public Vector3 eulerRotation;

        public SwordPose(Vector3 position, Vector3 eulerRotation)
        {
            this.position = position;
            this.eulerRotation = eulerRotation;
        }

        public SwordPose(Vector3 position, Quaternion rotation)
        {
            this.position = position;
            eulerRotation = rotation.eulerAngles;
        }

        public Quaternion Rotation => Quaternion.Euler(eulerRotation);

        public static SwordPose Lerp(SwordPose a, SwordPose b, float t)
        {
            return new SwordPose(Vector3.LerpUnclamped(a.position, b.position, t),
                Quaternion.SlerpUnclamped(a.Rotation, b.Rotation, t));
        }
    }
}
