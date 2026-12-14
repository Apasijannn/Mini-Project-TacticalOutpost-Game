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

        // The thumb base opposes the palm. The two remaining bones share a local
        // hinge in the Insurgent bind pose, so their curls form one continuous arc.
        public FingerPose(Vector3 baseAngles, Vector3 curlAxis, float middleCurl, float tipCurl)
        {
            proximal = Quaternion.Euler(baseAngles);
            middle = Quaternion.AngleAxis(middleCurl, curlAxis);
            distal = Quaternion.AngleAxis(tipCurl, curlAxis);
        }
    }

    /// <summary>Immutable grip-space calibration shared by the player and VIPER.</summary>
    public sealed class HandGripPose
    {
        internal readonly Vector3 wristOffset;
        readonly Vector3 pole, upPole, downPole;
        internal readonly Quaternion palmFrame;
        internal readonly float scapulaProtract, thumbOpposition;
        internal readonly FingerPose index, middle, ring, pinky, thumb;

        // GripL/R are model landmarks, not identical points on the two palms. Store the
        // full offset to the wrist, including lateral displacement across the knuckles.
        HandGripPose(Vector3 wristOffset, Vector3 fingers, Vector3 palm,
            Vector3 pole, Vector3 upPole, Vector3 downPole, float scapulaProtract,
            FingerPose index, FingerPose middle, FingerPose ring, FingerPose pinky, FingerPose thumb,
            float thumbOpposition = 0f)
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
            this.thumbOpposition = thumbOpposition;
        }

        // Body-space elbow guides (outward, up, forward). Interpolate before projecting
        // onto the IK plane so a vertical look never reverses the elbow hinge.
        internal Vector3 ElbowGuide(float pitch) =>
            Vector3.Lerp(pole, pitch < 0f ? upPole : downPole, Mathf.Abs(pitch));

        public static readonly HandGripPose RifleRight = new HandGripPose(
            new Vector3(0.039f, 0.021f, -0.083f), new Vector3(-0.142f, 0.154f, 0.978f), new Vector3(-0.989f, 0.027f, -0.147f),
            new Vector3(0.52f, -0.34f, -0.43f), new Vector3(0.16f, -1.16f, 0.21f), new Vector3(1.45f, 0.74f, -0.06f), -0.08f,
            index: new FingerPose(14, -7, -16, -23),
            middle: new FingerPose(19, 48, 64, 25),
            ring: new FingerPose(-2, 54, 68, 28),
            pinky: new FingerPose(-16, 49, 70, 40),
            thumb: new FingerPose(new Vector3(-8, -36, -20), new Vector3(3, -10, 34), new Vector3(5, -22, 26)));

        public static readonly HandGripPose RifleLeft = new HandGripPose(
            new Vector3(-0.0598f, -0.0371f, -0.0237f), new Vector3(0.8747f, 0.3220f, 0.3623f), new Vector3(-0.3390f, 0.9406f, -0.0174f),
            new Vector3(0.16f, -0.93f, 0.31f), new Vector3(-0.50f, 0.94f, 1.64f), new Vector3(-0.53f, -1.18f, 0.14f), 0.42f,
            index: new FingerPose(17.1f, 32.2f, 31.8f, -7.6f),
            middle: new FingerPose(11.0f, 35.7f, 35.1f, -8.8f),
            ring: new FingerPose(-11.1f, 31.0f, 36.7f, -0.1f),
            pinky: new FingerPose(-31.4f, 22.7f, 39.8f, 22.1f),
            thumb: new FingerPose(new Vector3(-3.6f, -13.0f, -4.0f), new Vector3(0, 1, -.155f), middleCurl: 18.4f, tipCurl: 9.4f),
            thumbOpposition: 7.5f);

        public static readonly HandGripPose PistolRight = new HandGripPose(
            new Vector3(0.030f, -0.005f, -0.054f), new Vector3(-0.078f, 0.057f, 0.995f), new Vector3(-0.996f, 0.029f, -0.080f),
            new Vector3(0.21f, -0.88f, -0.07f), new Vector3(0.10f, -0.90f, 0.71f), new Vector3(0.75f, -0.01f, 0.86f), 0.14f,
            index: new FingerPose(9, -2, -18, -23),
            middle: new FingerPose(21, 52, 64, 21),
            ring: new FingerPose(0, 44, 75, 28),
            pinky: new FingerPose(-16, 40, 76, 43),
            thumb: new FingerPose(new Vector3(-3, -8, -38), new Vector3(5, -14, 51), new Vector3(1, -6, 28)));

        // The support fingers lie around the other hand, one layer outside its fingertips.
        public static readonly HandGripPose PistolLeft = new HandGripPose(
            new Vector3(-0.032f, -0.021f, -0.077f), new Vector3(0.077f, 0.141f, 0.987f), new Vector3(0.992f, 0.087f, -0.090f),
            new Vector3(0.13f, -0.70f, -0.47f), new Vector3(0.10f, -0.90f, 1.05f), new Vector3(0.50f, -0.02f, 0.61f), 0.30f,
            index: new FingerPose(27, 25, 41, 11),
            middle: new FingerPose(13, 39, 44, 10),
            ring: new FingerPose(-5, 37, 48, 19),
            pinky: new FingerPose(-17, 42, 38, 23),
            thumb: new FingerPose(new Vector3(2, -7, 22), new Vector3(0, -14, 2), new Vector3(0, -2, -1)));

        internal static readonly HandGripPose Magazine = new HandGripPose(
            new Vector3(-0.036f,-0.016f,-0.065f), new Vector3(0.14f,0.12f,0.98f), new Vector3(0.98f,0.08f,-0.15f),
            Vector3.down, Vector3.down, Vector3.down, 0f,
            index: new FingerPose(16, 47, 57, 12),
            middle: new FingerPose(6, 49, 63, 23),
            ring: new FingerPose(-3, 52, 60, 31),
            pinky: new FingerPose(-13, 48, 72, 39),
            thumb: new FingerPose(new Vector3(0,-21,5), new Vector3(3,-6,12), new Vector3(0,-8,10)));
    }
}
