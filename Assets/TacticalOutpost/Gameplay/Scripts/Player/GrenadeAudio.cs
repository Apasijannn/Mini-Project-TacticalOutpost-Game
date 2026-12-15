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
        static AudioClip blastPunch;
        static AudioClip concussion;

        internal static readonly AnimationCurve BlastRolloff = new AnimationCurve(
            new Keyframe(0f, 1f, 0f, -0.45f),
            new Keyframe(0.18f, 0.88f, -1.0f, -1.0f),
            new Keyframe(0.45f, 0.52f, -1.1f, -1.1f),
            new Keyframe(0.75f, 0.18f, -0.75f, -0.75f),
            new Keyframe(1f, 0f, 0f, 0f));

        internal static AudioClip PinPull => pinPull ? pinPull : (pinPull = BuildPinPull());
        internal static AudioClip PinCancel => pinCancel ? pinCancel : (pinCancel = BuildPinCancel());
        internal static AudioClip ThrowSpoon => throwSpoon ? throwSpoon : (throwSpoon = BuildThrowSpoon());
        internal static AudioClip BounceHard => bounceHard ? bounceHard : (bounceHard = BuildBounce(true));
        internal static AudioClip BounceSoft => bounceSoft ? bounceSoft : (bounceSoft = BuildBounce(false));
        internal static AudioClip BlastPunch => blastPunch ? blastPunch : (blastPunch = BuildBlastPunch());
        internal static AudioClip Concussion => concussion ? concussion : (concussion = BuildConcussion());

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

        /// <summary>
        /// High-impact layered frag crack + deep sub-bass pressure wave + shrapnel whizz + falling debris rain.
        /// Layered simultaneously on top of the main explosion sample so every frag detonation hits hard.
        /// </summary>
        static AudioClip BuildBlastPunch()
        {
            const int sr = 44100;
            const float dur = 1.85f;
            int n = (int)(sr * dur);
            var s = new float[n];
            uint seed = 51923u;
            float lpLow = 0f, lpMid = 0f, phase = 0f;

            // Pre-generate scattered falling debris / concrete gravel impact times (0.28s .. 1.70s).
            const int debrisHits = 26;
            var hitTimes = new float[debrisHits];
            var hitFreqs = new float[debrisHits];
            var hitAmps = new float[debrisHits];
            for (int d = 0; d < debrisHits; d++)
            {
                float r0 = (NextNoise(ref seed) + 1f) * 0.5f;
                float r1 = (NextNoise(ref seed) + 1f) * 0.5f;
                float r2 = (NextNoise(ref seed) + 1f) * 0.5f;
                hitTimes[d] = 0.28f + Mathf.Pow(r0, 1.35f) * 1.40f;
                hitFreqs[d] = 420f + r1 * 1850f;
                hitAmps[d] = (0.10f + r2 * 0.22f) * (1f - r0 * 0.45f);
            }

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float noise = NextNoise(ref seed);
                lpLow += (noise - lpLow) * 0.045f;
                lpMid += (noise - lpMid) * 0.22f;

                // 1) Razor-sharp supersonic frag crack (0..0.045s)
                float crackEnv = Mathf.Exp(-t * 68f);
                float crack = (noise * 0.95f + Mathf.Sin(2f * Mathf.PI * 1450f * t) * 0.30f) * crackEnv * 0.92f;

                // 2) Chest-thumping sub-bass shockwave sweep (118 Hz -> 29 Hz over 0.55s)
                float subFreq = Mathf.Lerp(29f, 118f, Mathf.Exp(-t * 8.5f));
                phase += 2f * Mathf.PI * subFreq / sr;
                float subEnv = Mathf.Min(1f, t / 0.006f) * Mathf.Exp(-t * 4.4f);
                float sub = (Mathf.Sin(phase) * 0.85f + Mathf.Sin(phase * 2f) * 0.25f) * subEnv * 0.88f;

                // 3) Roaring blast body rumble + shrapnel air rip (0..0.9s)
                float roarEnv = Mathf.Min(1f, t / 0.015f) * Mathf.Exp(-t * 3.1f);
                float roar = lpLow * roarEnv * 1.35f;
                float shrapEnv = t > 0.025f ? Mathf.Exp(-(t - 0.025f) * 8.2f) : 0f;
                float shrap = (lpMid - lpLow) * shrapEnv * 0.65f
                    + Mathf.Sin(2f * Mathf.PI * (3100f - t * 2400f) * t) * shrapEnv * 0.14f;

                // 4) Falling concrete / metal debris patter
                float debris = 0f;
                if (t >= 0.27f)
                {
                    for (int d = 0; d < debrisHits; d++)
                    {
                        float dt = t - hitTimes[d];
                        if (dt >= 0f && dt < 0.055f)
                        {
                            float de = Mathf.Exp(-dt * 95f);
                            debris += (Mathf.Sin(2f * Mathf.PI * hitFreqs[d] * dt) * 0.55f + noise * 0.45f) * de * hitAmps[d];
                        }
                    }
                }

                // Soft-clip saturation so the punch hits maximally loud without harsh digital clipping.
                float mix = crack + sub + roar + shrap + debris;
                s[i] = (float)System.Math.Tanh(mix * 1.15f);
            }
            return MakeClip("Grenade blast punch", s, sr);
        }

        /// <summary>
        /// Close-range air-pressure concussion rush + subtle fading high-frequency ear ring.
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

                // Deep pressure thud (0..0.35s)
                float thud = lp * Mathf.Exp(-t * 6.5f) * 1.2f;
                // Subtle non-piercing ear-ring (fades in 0.08s then decays smoothly over 1.8s)
                float ringEnv = Mathf.Clamp01(t / 0.08f) * Mathf.Pow(Mathf.Clamp01(1f - t / dur), 1.6f);
                float ring = (Mathf.Sin(2f * Mathf.PI * 3650f * t) * 0.72f
                    + Mathf.Sin(2f * Mathf.PI * 4120f * t) * 0.28f) * ringEnv * 0.26f;
                s[i] = Mathf.Clamp(thud + ring, -1f, 1f);
            }
            return MakeClip("Grenade concussion", s, sr);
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
