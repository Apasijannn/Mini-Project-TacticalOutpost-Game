using UnityEngine;

namespace Outpost.Player
{
    // All angles are corrections to the Insurgent bind pose, not absolute joint angles.
    // A straight-looking finger can need negative curl because its bind pose is already bent.
    internal readonly struct FingerPose
    {
        public readonly Quaternion proximal, middle, distal;

        public FingerPose(float spread, float first, float second, float third)
        {
            proximal = Quaternion.Euler(0f, -first, spread);
            middle = Quaternion.Euler(0f, -second, 0f);
            distal = Quaternion.Euler(0f, -third, 0f);
        }

        public FingerPose(Vector3 baseAngles, Vector3 middleAngles, Vector3 tipAngles)
        {
            proximal = Quaternion.Euler(baseAngles);
            middle = Quaternion.Euler(middleAngles);
            distal = Quaternion.Euler(tipAngles);
        }
    }

    /// <summary>Immutable grip-space calibration shared by the player and VIPER.</summary>
    public sealed class HandGripPose
    {
        internal readonly Vector3 wristOffset;
        readonly Vector3 pole, upPole, downPole;
        internal readonly Quaternion palmFrame;
        internal readonly float scapulaProtract;
        internal readonly FingerPose index, middle, ring, pinky, thumb;

        // GripL/R are model landmarks, not identical points on the two palms. Store the
        // full offset to the wrist, including lateral displacement across the knuckles.
        HandGripPose(Vector3 wristOffset, Vector3 fingers, Vector3 palm,
            Vector3 pole, Vector3 upPole, Vector3 downPole, float scapulaProtract,
            FingerPose index, FingerPose middle, FingerPose ring, FingerPose pinky, FingerPose thumb)
        {
            this.wristOffset = wristOffset;
            palmFrame = Quaternion.LookRotation(fingers, palm);
            this.pole = pole;
            this.upPole = upPole;
            this.downPole = downPole;
            this.scapulaProtract = scapulaProtract;
            this.index = index;
            this.middle = middle;
            this.ring = ring;
            this.pinky = pinky;
            this.thumb = thumb;
        }

        // Body-space elbow guides (outward, up, forward). Interpolate before projecting
        // onto the IK plane so a vertical look never reverses the elbow hinge.
        internal Vector3 ElbowGuide(float pitch) =>
            Vector3.Lerp(pole, pitch < 0f ? upPole : downPole, Mathf.Abs(pitch));

        public static readonly HandGripPose RifleRight = new HandGripPose(
            new Vector3(0.039f, 0.021f, -0.083f), new Vector3(-0.142f, 0.154f, 0.978f), new Vector3(-0.989f, 0.027f, -0.147f),
            new Vector3(0.52f, -0.34f, -0.43f), new Vector3(0.16f, -1.16f, 0.21f), new Vector3(1.45f, 0.74f, -0.06f), -0.08f,
            index: new FingerPose(18, -10, -15, -18),
            middle: new FingerPose(10, 47, 66, 16),
            ring: new FingerPose(-3, 51, 66, 28),
            pinky: new FingerPose(-13, 50, 70, 34),
            thumb: new FingerPose(new Vector3(-8, -37, -22), new Vector3(3, -11, 34), new Vector3(5, -22, 27)));

        public static readonly HandGripPose RifleLeft = new HandGripPose(
            new Vector3(-0.061f, -0.034f, -0.023f), new Vector3(0.865f, 0.287f, 0.411f), new Vector3(-0.269f, 0.958f, -0.103f),
            new Vector3(0.10f, -0.84f, 0.38f), new Vector3(-0.50f, 0.94f, 1.64f), new Vector3(-0.53f, -1.18f, 0.14f), 0.42f,
            index: new FingerPose(12, 42, 14, -8),
            middle: new FingerPose(6, 51, 4, -5),
            ring: new FingerPose(-6, 54, 2, 3),
            pinky: new FingerPose(-15, 53, 12, 14),
            thumb: new FingerPose(new Vector3(1, -16, 7), new Vector3(0, 11, -1), new Vector3(1, 10, -17)));

        public static readonly HandGripPose PistolRight = new HandGripPose(
            new Vector3(0.030f, -0.005f, -0.054f), new Vector3(-0.078f, 0.057f, 0.995f), new Vector3(-0.996f, 0.029f, -0.080f),
            new Vector3(0.21f, -0.88f, -0.07f), new Vector3(0.10f, -0.90f, 0.71f), new Vector3(0.75f, -0.01f, 0.86f), 0.14f,
            index: new FingerPose(10, -5, -15, -17),
            middle: new FingerPose(6, 48, 66, 18),
            ring: new FingerPose(-4, 47, 69, 29),
            pinky: new FingerPose(-11, 44, 73, 36),
            thumb: new FingerPose(new Vector3(-5, -15, -35), new Vector3(6, -15, 45), new Vector3(1, -4, 27)));

        // The support fingers lie around the other hand, one layer outside its fingertips.
        public static readonly HandGripPose PistolLeft = new HandGripPose(
            new Vector3(-0.032f, -0.021f, -0.077f), new Vector3(0.077f, 0.141f, 0.987f), new Vector3(0.992f, 0.087f, -0.090f),
            new Vector3(0.13f, -0.70f, -0.47f), new Vector3(0.10f, -0.90f, 1.05f), new Vector3(0.50f, -0.02f, 0.61f), 0.30f,
            index: new FingerPose(16, 37, 24, 3),
            middle: new FingerPose(11, 37, 33, 6),
            ring: new FingerPose(-3, 35, 40, 22),
            pinky: new FingerPose(-15, 43, 39, 22),
            thumb: new FingerPose(new Vector3(2, -9, 23), new Vector3(0, -14, 0), new Vector3(0, -1, -3)));
    }
}
