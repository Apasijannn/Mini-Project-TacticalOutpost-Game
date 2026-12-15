using UnityEngine;

namespace Outpost.Player
{
    /// <summary>
    /// Realistic grenade handling foley, surface-aware bounces, close-range concussion ring,
    /// and custom 3D explosion rolloff curve. Zero tonal pin/spoon pings or debris chimes.
    /// </summary>
    internal static class GrenadeAudio
    {
        static AudioClip pinPull;
        static AudioClip pinCancel;
        static AudioClip throwWhoosh;
        static AudioClip[] bounceHard;
        static AudioClip[] bounceMetal;
        static AudioClip[] bounceSoft;
        static AudioClip concussion;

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
        internal static AudioClip Concussion => concussion ? concussion : (concussion = BuildConcussion());

        static AudioClip PickVariant(ref AudioClip[] bank, int count, System.Func<int, AudioClip> builder)
        {
            if (bank == null || bank.Length != count)
            {
                bank = new AudioClip[count];
                for (int i = 0; i < count; i++) bank[i] = builder(i);
            }
            return bank[Random.Range(0, bank.Length)];
        }

        static AudioClip BuildPinPull()
        {
            const int sr = 22050;
            int n = (int)(sr * 0.24f);
            var s = new float[n];
            uint seed = 1337u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float noise = NextNoise(ref seed);
                // Metallic ring scrape (0..0.11s) + sharp cotter-pin pop (0.12..0.22s)
                float scrape = Mathf.Clamp01(1f - Mathf.Abs(t - 0.055f) / 0.055f);
                float scrapeSig = (Mathf.Sin(2f * Mathf.PI * 3400f * t) * 0.35f + noise * 0.25f) * scrape * 0.32f;
                float popT = Mathf.Max(0f, t - 0.115f);
                float popEnv = t >= 0.115f ? Mathf.Exp(-popT * 42f) : 0f;
                float popSig = (Mathf.Sin(2f * Mathf.PI * 2650f * popT) * 0.55f
                    + Mathf.Sin(2f * Mathf.PI * 4820f * popT) * 0.35f
                    + noise * 0.3f) * popEnv * 0.65f;
                s[i] = Mathf.Clamp((scrapeSig + popSig) * (1f - u * 0.2f), -1f, 1f);
            }
            return MakeClip("Grenade pin pull", s, sr, 0f);
        }

        static AudioClip BuildPinCancel()
        {
            const int sr = 22050;
            int n = (int)(sr * 0.14f);
            var s = new float[n];
            uint seed = 2029u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 36f);
                float sig = (Mathf.Sin(2f * Mathf.PI * 1950f * t) * 0.5f + NextNoise(ref seed) * 0.35f) * env * 0.42f;
                s[i] = Mathf.Clamp(sig, -1f, 1f);
            }
            return MakeClip("Grenade pin cancel", s, sr, 0f);
        }

        static AudioClip BuildThrowWhoosh()
        {
            const int sr = 22050;
            int n = (int)(sr * 0.28f);
            var s = new float[n];
            uint seed = 4159u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float noise = NextNoise(ref seed);
                lp += (noise - lp) * 0.14f;
                // Airy arm whoosh (0..0.18s)
                float whooshEnv = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.18f));
                float whoosh = lp * whooshEnv * 0.65f;
                // High metallic spoon release ping (starts at 0.05s)
                float pingT = Mathf.Max(0f, t - 0.05f);
                float pingEnv = t >= 0.05f ? Mathf.Exp(-pingT * 24f) : 0f;
                float ping = (Mathf.Sin(2f * Mathf.PI * 3920f * pingT) * 0.55f
                    + Mathf.Sin(2f * Mathf.PI * 6180f * pingT) * 0.30f) * pingEnv * 0.48f;
                s[i] = Mathf.Clamp(whoosh + ping, -1f, 1f);
            }
            return MakeClip("Grenade throw and spoon", s, sr, 0f);
        }

        // Audible, dry heavy cast-iron MK2 clack on concrete/asphalt (crisp stone impact + tightly damped iron knock, zero boing/chime).
        static AudioClip BuildBounceConcrete(int variant)
        {
            const int sr = 44100;
            const float dur = 0.068f;
            int n = Mathf.RoundToInt(sr * dur);
            var s = new float[n];
            uint seed = unchecked((uint)(14891 + variant * 7919));
            float lp1 = 0f, lp2 = 0f;

            // Tightly damped non-harmonic cast-iron body modes (decay in ~10-14ms so it reads as raw iron clack, never a note).
            float shift = 1f + (variant - 1) * 0.065f;
            float[] modes = { 1540f * shift, 2290f * shift, 3170f * shift, 4190f * shift, 5480f * shift, 6940f * shift };
            float[] decays = { 235f, 265f, 305f, 350f, 410f, 480f };
            float[] phases = new float[modes.Length];
            for (int m = 0; m < modes.Length; m++) phases[m] = (NextNoise(ref seed) + 1f) * Mathf.PI;

            float microDelay = 0.011f + variant * 0.0035f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)(n - 1);
                float attack = Mathf.Clamp01(t / 0.0005f);
                float tail = Mathf.Clamp01((1f - u) / 0.18f);

                float white = NextNoise(ref seed);
                lp1 += (white - lp1) * 0.14f;
                lp2 += (white - lp2) * 0.52f;

                float stoneCrack = (lp2 - lp1) * Mathf.Exp(-t * 340f) * 0.95f + (white - lp2) * Mathf.Exp(-t * 520f) * 0.55f;
                float massThud = (Mathf.Sin(2f * Mathf.PI * (96f + variant * 11f) * t) * 0.52f + lp1 * 0.90f) * Mathf.Exp(-t * 215f) * 0.72f;

                float iron = 0f;
                for (int m = 0; m < modes.Length; m++)
                    iron += Mathf.Sin(2f * Mathf.PI * modes[m] * t + phases[m]) * Mathf.Exp(-t * decays[m]);
                iron *= 0.14f;

                float chatter = 0f;
                if (t >= microDelay)
                {
                    float tc = t - microDelay;
                    chatter = (white - lp1) * Mathf.Exp(-tc * 340f) * 0.30f;
                }

                s[i] = (stoneCrack + massThud + iron + chatter) * attack * tail;
            }
            return MakeClip("Grenade bounce concrete " + variant, s, sr, 0.92f);
        }

        // Hollow steel container / vehicle clank: sharp iron strike + brief damped sheet-metal body resonance.
        static AudioClip BuildBounceMetal(int variant)
        {
            const int sr = 44100;
            const float dur = 0.088f;
            int n = Mathf.RoundToInt(sr * dur);
            var s = new float[n];
            uint seed = unchecked((uint)(42317 + variant * 5381));
            float lp = 0f;

            float shift = variant == 0 ? 1f : 1.09f;
            float[] modes = { 435f * shift, 718f * shift, 1185f * shift, 1940f * shift, 2890f * shift, 4310f * shift };
            float[] amps  = { 0.24f, 0.25f, 0.20f, 0.16f, 0.13f, 0.10f };
            float[] decs  = { 95f, 115f, 140f, 180f, 230f, 300f };
            float[] phases = new float[modes.Length];
            for (int m = 0; m < modes.Length; m++) phases[m] = (NextNoise(ref seed) + 1f) * Mathf.PI;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)(n - 1);
                float attack = Mathf.Clamp01(t / 0.0004f);
                float tail = Mathf.Clamp01((1f - u) / 0.22f);

                float white = NextNoise(ref seed);
                lp += (white - lp) * 0.25f;

                float strike = (white - lp) * Mathf.Exp(-t * 460f) * 0.78f + lp * Mathf.Exp(-t * 195f) * 0.50f;
                float clank = 0f;
                for (int m = 0; m < modes.Length; m++)
                    clank += Mathf.Sin(2f * Mathf.PI * modes[m] * t + phases[m]) * amps[m] * Mathf.Exp(-t * decs[m]);

                s[i] = (strike + clank * 0.75f) * attack * tail;
            }
            return MakeClip("Grenade bounce metal " + variant, s, sr, 0.92f);
        }

        // Heavy damped thud on dirt/grass/soil.
        static AudioClip BuildBounceSoft(int variant)
        {
            const int sr = 44100;
            const float dur = 0.064f;
            int n = Mathf.RoundToInt(sr * dur);
            var s = new float[n];
            uint seed = unchecked((uint)(91813 + variant * 3571));
            float lpLow = 0f, lpMid = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)(n - 1);
                float attack = Mathf.Clamp01(t / 0.0012f);
                float tail = Mathf.Clamp01((1f - u) / 0.22f);

                float white = NextNoise(ref seed);
                lpLow += (white - lpLow) * 0.055f;
                lpMid += (white - lpMid) * 0.24f;

                float thud = (Mathf.Sin(2f * Mathf.PI * (74f + variant * 8f) * t) * 0.42f + lpLow * 1.45f) * Mathf.Exp(-t * 145f);
                float soil = (lpMid - lpLow) * Mathf.Exp(-t * 190f) * 0.72f;
                s[i] = (thud + soil) * attack * tail;
            }
            return MakeClip("Grenade bounce soft " + variant, s, sr, 0.90f);
        }

        /// <summary>
        /// Close-range air-pressure concussion rush + fading high-frequency ear ring when grenade detonates nearby.
        /// </summary>
        static AudioClip BuildConcussion()
        {
            const int sr = 22050;
            const float dur = 1.9f;
            int n = (int)(sr * dur);
            var s = new float[n];
            uint seed = 77101u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float noise = NextNoise(ref seed);
                lp += (noise - lp) * 0.03f;

                float thud = lp * Mathf.Exp(-t * 6.5f) * 1.2f;
                float ringEnv = Mathf.Clamp01(t / 0.08f) * Mathf.Pow(Mathf.Clamp01(1f - t / dur), 1.6f);
                float ring = (Mathf.Sin(2f * Mathf.PI * 3650f * t) * 0.72f
                    + Mathf.Sin(2f * Mathf.PI * 4120f * t) * 0.28f) * ringEnv * 0.26f;
                s[i] = Mathf.Clamp(thud + ring, -1f, 1f);
            }
            return MakeClip("Grenade concussion", s, sr, 0f);
        }

        static float NextNoise(ref uint seed)
        {
            seed = unchecked(seed * 1664525u + 1013904223u);
            return (seed >> 16) / 32768f - 1f;
        }

        static AudioClip MakeClip(string name, float[] samples, int sr, float normalizePeak)
        {
            if (normalizePeak > 0f)
            {
                float peak = 1e-5f;
                for (int i = 0; i < samples.Length; i++)
                {
                    float a = Mathf.Abs(samples[i]);
                    if (a > peak) peak = a;
                }
                float gain = normalizePeak / peak;
                for (int i = 0; i < samples.Length; i++)
                    samples[i] = Mathf.Clamp(samples[i] * gain, -0.98f, 0.98f);
            }
            var clip = AudioClip.Create(name, samples.Length, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
