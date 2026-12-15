using UnityEngine;

namespace Outpost.Player
{
    /// <summary>
    /// Procedural metallic foley & custom 3D rolloff curves for grenade pin pull,
    /// throw/spoon pop, surface bounces, and detonation audio.
    /// </summary>
    internal static class GrenadeAudio
    {
        static AudioClip pinPull;
        static AudioClip pinCancel;
        static AudioClip throwSpoon;
        static AudioClip bounceHard;
        static AudioClip bounceSoft;

        internal static readonly AnimationCurve BlastRolloff = new AnimationCurve(
            new Keyframe(0f, 1f, 0f, -1.5f),
            new Keyframe(0.14f, 0.62f, -2.5f, -2.5f),
            new Keyframe(0.40f, 0.22f, -0.85f, -0.85f),
            new Keyframe(0.75f, 0.04f, -0.22f, -0.22f),
            new Keyframe(1f, 0f, 0f, 0f));

        internal static AudioClip PinPull => pinPull ? pinPull : (pinPull = BuildPinPull());
        internal static AudioClip PinCancel => pinCancel ? pinCancel : (pinCancel = BuildPinCancel());
        internal static AudioClip ThrowSpoon => throwSpoon ? throwSpoon : (throwSpoon = BuildThrowSpoon());
        internal static AudioClip BounceHard => bounceHard ? bounceHard : (bounceHard = BuildBounce(true));
        internal static AudioClip BounceSoft => bounceSoft ? bounceSoft : (bounceSoft = BuildBounce(false));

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
            return MakeClip("Grenade pin pull", s, sr);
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
            return MakeClip("Grenade pin cancel", s, sr);
        }

        static AudioClip BuildThrowSpoon()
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
            return MakeClip("Grenade throw and spoon", s, sr);
        }

        static AudioClip BuildBounce(bool hard)
        {
            const int sr = 22050;
            int n = (int)(sr * (hard ? 0.13f : 0.11f));
            var s = new float[n];
            uint seed = hard ? 8821u : 9917u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float noise = NextNoise(ref seed);
                lp += (noise - lp) * (hard ? 0.25f : 0.08f);
                float thud = Mathf.Sin(2f * Mathf.PI * (hard ? 260f : 135f) * t) * Mathf.Exp(-t * (hard ? 48f : 38f)) * (hard ? 0.45f : 0.65f);
                float clink = hard
                    ? (Mathf.Sin(2f * Mathf.PI * 1980f * t) * 0.40f + Mathf.Sin(2f * Mathf.PI * 3310f * t) * 0.26f) * Mathf.Exp(-t * 34f)
                    : 0f;
                float grit = lp * Mathf.Exp(-t * 50f) * (hard ? 0.30f : 0.45f);
                s[i] = Mathf.Clamp(thud + clink + grit, -1f, 1f);
            }
            return MakeClip(hard ? "Grenade bounce hard" : "Grenade bounce soft", s, sr);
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
