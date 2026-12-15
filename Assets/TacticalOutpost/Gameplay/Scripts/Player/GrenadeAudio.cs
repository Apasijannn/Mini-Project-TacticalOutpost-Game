using UnityEngine;

namespace Outpost.Player
{
    /// <summary>
    /// Subtle non-tonal foley & custom 3D rolloff curve for grenade handling and surface bounces.
    /// Zero sine pings, chimes, or synthetic blast layers — detonations use real recorded explosion audio.
    /// </summary>
    internal static class GrenadeAudio
    {
        static AudioClip pinPull;
        static AudioClip pinCancel;
        static AudioClip throwWhoosh;
        static AudioClip[] bounceHard;
        static AudioClip[] bounceMetal;
        static AudioClip[] bounceSoft;

        internal static readonly AnimationCurve BlastRolloff = new AnimationCurve(
            new Keyframe(0f, 1f, 0f, -0.45f),
            new Keyframe(0.18f, 0.88f, -1.0f, -1.0f),
            new Keyframe(0.45f, 0.52f, -1.1f, -1.1f),
            new Keyframe(0.75f, 0.18f, -0.75f, -0.75f),
            new Keyframe(1f, 0f, 0f, 0f));

        internal static AudioClip PinPull => pinPull ? pinPull : (pinPull = BuildPinPull());
        internal static AudioClip PinCancel => pinCancel ? pinCancel : (pinCancel = BuildPinCancel());
        internal static AudioClip ThrowSpoon => throwWhoosh ? throwWhoosh : (throwWhoosh = BuildThrowWhoosh());
        internal static AudioClip BounceHard => PickVariant(ref bounceHard, 3, i => BuildBounceConcrete(i));
        internal static AudioClip BounceMetal => PickVariant(ref bounceMetal, 2, i => BuildBounceMetal(i));
        internal static AudioClip BounceSoft => PickVariant(ref bounceSoft, 2, i => BuildBounceSoft(i));

        static AudioClip PickVariant(ref AudioClip[] bank, int count, System.Func<int, AudioClip> builder)
        {
            if (bank == null || bank.Length != count)
            {
                bank = new AudioClip[count];
                for (int i = 0; i < count; i++) bank[i] = builder(i);
            }
            return bank[Random.Range(0, bank.Length)];
        }

        // Subtle dry mechanical ring slide + brief muted snap (no high sine ping).
        static AudioClip BuildPinPull()
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * 0.16f);
            var s = new float[n];
            uint seed = 1337u;
            float lpLow = 0f, lpMid = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)(n - 1);
                float white = NextNoise(ref seed);
                lpLow += (white - lpLow) * 0.08f;
                lpMid += (white - lpMid) * 0.32f;
                float band = lpMid - lpLow;

                // Brief dry ring slide (0..0.075s)
                float slideEnv = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.075f)) * (t < 0.075f ? 1f : 0f);
                float slide = band * slideEnv * 0.24f;

                // Subtle dry cotter-pin release click at 0.085s (pure filtered transient, zero tone)
                float click = 0f;
                if (t >= 0.085f)
                {
                    float dt = t - 0.085f;
                    click = (band * 0.72f + lpLow * 0.45f) * Mathf.Exp(-dt * 260f) * 0.55f;
                }

                float tail = Mathf.Clamp01((1f - u) / 0.15f);
                s[i] = Mathf.Clamp((slide + click) * tail, -0.95f, 0.95f);
            }
            return MakeClip("Grenade pin pull", s, sr);
        }

        // Brief muted mechanical re-seat click (no sine tone).
        static AudioClip BuildPinCancel()
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * 0.075f);
            var s = new float[n];
            uint seed = 2029u;
            float lpLow = 0f, lpMid = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float white = NextNoise(ref seed);
                lpLow += (white - lpLow) * 0.09f;
                lpMid += (white - lpMid) * 0.28f;
                float env = Mathf.Clamp01(t / 0.002f) * Mathf.Exp(-t * 140f);
                s[i] = Mathf.Clamp(((lpMid - lpLow) * 0.55f + lpLow * 0.45f) * env * 0.42f, -0.95f, 0.95f);
            }
            return MakeClip("Grenade pin cancel", s, sr);
        }

        // Pure airy overhand arm whoosh (zero metallic ping).
        static AudioClip BuildThrowWhoosh()
        {
            const int sr = 44100;
            int n = Mathf.RoundToInt(sr * 0.22f);
            var s = new float[n];
            uint seed = 4159u;
            float lpLow = 0f, lpAir = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float white = NextNoise(ref seed);
                lpLow += (white - lpLow) * 0.045f;
                lpAir += (white - lpAir) * 0.13f;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.20f)) * (t < 0.20f ? 1f : 0f);
                float whoosh = (lpAir * 0.72f + (lpAir - lpLow) * 0.35f) * env * 0.62f;
                s[i] = Mathf.Clamp(whoosh, -0.95f, 0.95f);
            }
            return MakeClip("Grenade throw whoosh", s, sr);
        }

        // Dry, muted cast-iron knock on concrete/asphalt (pure filtered impact noise + damped low body, zero sine ping/crunch).
        static AudioClip BuildBounceConcrete(int variant)
        {
            const int sr = 44100;
            const float dur = 0.048f;
            int n = Mathf.RoundToInt(sr * dur);
            var s = new float[n];
            uint seed = unchecked((uint)(14891 + variant * 7919));
            float lpLow = 0f, lpMid = 0f, lpHigh = 0f;
            float alphaMid = 0.20f + variant * 0.03f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)(n - 1);
                float attack = Mathf.Clamp01(t / 0.0008f);
                float tail = Mathf.Clamp01((1f - u) / 0.22f);

                float white = NextNoise(ref seed);
                lpLow += (white - lpLow) * 0.055f;
                lpMid += (white - lpMid) * alphaMid;
                lpHigh += (white - lpHigh) * 0.42f;

                float body = lpLow * Mathf.Exp(-t * 175f) * 1.15f;
                float knock = (lpMid - lpLow) * Mathf.Exp(-t * 280f) * 0.92f;
                float tap = (lpHigh - lpMid) * Mathf.Exp(-t * 480f) * 0.42f;
                s[i] = (float)System.Math.Tanh((body + knock + tap) * attack * tail * 0.95f);
            }
            return MakeClip("Grenade bounce concrete " + variant, s, sr);
        }

        // Dry hollow knock on metal container/vehicle (slightly sharper mid body, strictly non-tonal, zero chime).
        static AudioClip BuildBounceMetal(int variant)
        {
            const int sr = 44100;
            const float dur = 0.058f;
            int n = Mathf.RoundToInt(sr * dur);
            var s = new float[n];
            uint seed = unchecked((uint)(42317 + variant * 5381));
            float lpLow = 0f, lpMid = 0f, lpHigh = 0f;
            float alphaMid = variant == 0 ? 0.26f : 0.31f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)(n - 1);
                float attack = Mathf.Clamp01(t / 0.0006f);
                float tail = Mathf.Clamp01((1f - u) / 0.22f);

                float white = NextNoise(ref seed);
                lpLow += (white - lpLow) * 0.075f;
                lpMid += (white - lpMid) * alphaMid;
                lpHigh += (white - lpHigh) * 0.52f;

                float thump = lpLow * Mathf.Exp(-t * 135f) * 1.05f;
                float clunk = (lpMid - lpLow) * Mathf.Exp(-t * 195f) * 0.88f;
                float strike = (lpHigh - lpMid) * Mathf.Exp(-t * 420f) * 0.52f;
                s[i] = (float)System.Math.Tanh((thump + clunk + strike) * attack * tail * 0.95f);
            }
            return MakeClip("Grenade bounce metal " + variant, s, sr);
        }

        // Heavy damped thud on dirt/grass/soil.
        static AudioClip BuildBounceSoft(int variant)
        {
            const int sr = 44100;
            const float dur = 0.056f;
            int n = Mathf.RoundToInt(sr * dur);
            var s = new float[n];
            uint seed = unchecked((uint)(91813 + variant * 3571));
            float lpLow = 0f, lpMid = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)(n - 1);
                float attack = Mathf.Clamp01(t / 0.0014f);
                float tail = Mathf.Clamp01((1f - u) / 0.25f);

                float white = NextNoise(ref seed);
                lpLow += (white - lpLow) * 0.048f;
                lpMid += (white - lpMid) * 0.18f;

                float thud = lpLow * Mathf.Exp(-t * 145f) * 1.45f;
                float soil = (lpMid - lpLow) * Mathf.Exp(-t * 210f) * 0.55f;
                s[i] = (float)System.Math.Tanh((thud + soil) * attack * tail * 1.05f);
            }
            return MakeClip("Grenade bounce soft " + variant, s, sr);
        }

        static float NextNoise(ref uint seed)
        {
            seed = unchecked(seed * 1664525u + 1013904223u);
            return (seed >> 16) / 32768f - 1f;
        }

        static AudioClip MakeClip(string name, float[] samples, int sr)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
