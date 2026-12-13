using UnityEngine;

namespace Outpost.Player
{
    // The gameplay reload timer owns progress. The same clip drives the camera arms,
    // player shadow and VIPER, with the hand constrained to the moving prop in mid-clip.
    internal sealed class ReloadMotion
    {
        readonly AnimationClip clip;
        readonly Transform weapon, magazine, tracks, item, magTrack, support, anchor;
        readonly Vector3 seated, contact;
        readonly Quaternion seatedRotation;
        readonly HandGripPose gripPose;
        float carry, release, strength;

        public ReloadMotion(Transform weapon, Transform magazine, WeaponKind kind)
        {
            this.weapon = weapon;
            this.magazine = magazine;
            seated = magazine.localPosition;
            seatedRotation = magazine.localRotation;
            bool pistol = kind == WeaponKind.Pistol;
            gripPose = pistol ? HandGripPose.PistolLeft : HandGripPose.RifleLeft;
            contact = pistol ? new Vector3(0f, 0.014f, 0f) : new Vector3(0f, -0.018f, -0.008f);
            clip = MotionSampler.Load(kind, "Reload");
            tracks = MotionSampler.Child(weapon, "Reload Tracks");
            item = MotionSampler.Child(tracks, "WeaponMotion");
            magTrack = MotionSampler.Child(tracks, "MagazineMotion");
            support = MotionSampler.Child(tracks, "SupportMotion");
            anchor = MotionSampler.Child(tracks, "HandContact");
        }

        public void CopyRestTo(Transform other) => other.SetLocalPositionAndRotation(seated, seatedRotation);

        public void Reset()
        {
            CopyRestTo(magazine);
            strength = carry = release = 0f;
        }

        public void Sample(float progress, float weight, ref Vector3 position, ref Quaternion rotation)
        {
            if (progress <= 0f || progress >= 1f || weight <= 0f)
            {
                if (strength > 0f) Reset();
                return;
            }
            strength = weight;
            clip.SampleAnimation(tracks.gameObject, progress * clip.length);
            position += rotation * (item.localPosition * weight);
            rotation *= Quaternion.SlerpUnclamped(Quaternion.identity, item.localRotation, weight);
            magazine.SetLocalPositionAndRotation(seated + magTrack.localPosition * weight,
                Quaternion.SlerpUnclamped(Quaternion.identity, magTrack.localRotation, weight) * seatedRotation);
            float reach = Mathf.InverseLerp(0.06f, 0.26f, progress) * (1f - Mathf.InverseLerp(0.73f, 0.93f, progress));
            carry = Mathf.SmoothStep(0f, 1f, reach) * weight;
            // Keep a loose cup through the transfer rather than flashing the flat bind hand.
            release = 2.65f * carry * (1f - carry);
        }

        public void PoseLeft(InsurgentRig rig, Transform grip, Vector3 rest, Vector3 repair = default, float repairWeight = 0f)
        {
            Transform target = grip;
            if (strength > 0f)
            {
                Vector3 center = magazine.TransformPoint(contact);
                anchor.SetPositionAndRotation(Vector3.Lerp(grip.position, center, carry) +
                    weapon.TransformDirection(support.localPosition * strength),
                    Quaternion.Slerp(grip.rotation, magazine.rotation, carry));
                target = anchor;
            }
            rig.PoseSupportHand(target, gripPose, rest, repair, repairWeight, release, carry);
        }
    }
}
