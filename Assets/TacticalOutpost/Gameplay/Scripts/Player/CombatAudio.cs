using UnityEngine;

namespace Outpost.Player
{
    /// <summary>
    /// Procedural tactical combat feedback audio (cached in memory once per session):
    /// crisp hitmarker tick, ballistic headshot crunch, kill-confirm thump, low-ammo bolt click,
    /// and critical-HP cardiac heartbeat.
    /// </summary>
    public static class CombatAudio
    {
        const int Rate = 44100;

        static AudioClip bodyHit;
        static AudioClip headshotHit;
        static AudioClip killConfirm;
        static AudioClip heartbeat;
        static AudioClip lowAmmoTick;

        public static AudioClip BodyHit => bodyHit != null ? bodyHit : bodyHit = BuildBodyHit();
        public static AudioClip HeadshotHit => headshotHit != null ? headshotHit : headshotHit = BuildHeadshotHit();
        public static AudioClip KillConfirm => killConfirm != null ? killConfirm : killConfirm = BuildKillConfirm();
        public static AudioClip Heartbeat => heartbeat != null ? heartbeat : heartbeat = BuildHeartbeat();
        public static AudioClip LowAmmoTick => lowAmmoTick != null ? lowAmmoTick : lowAmmoTick = BuildLowAmmoTick();

        static AudioClip MakeClip(string name, float[] data, float peakTarget = 0.88f)
        {
            float peak = 1e-5f;
            for (int i = 0; i < data.Length; i++)
            {
                float a = Mathf.Abs(data[i]);
                if (a > peak) peak = a;
            }
            float gain = peakTarget / peak;
            for (int i = 0; i < data.Length; i++)
                data[i] = Mathf.Clamp(data[i] * gain, -0.98f, 0.98f);

            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // Deterministic PRNG so synthesized clips are identical across runs and thread-safe.
        static float NextNoise(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return ((state & 0xFFFF) / 32768f) - 1f;
        }

        // Dry, crisp military hitmarker tick (~34ms) — short snap + tight mid-high transient, zero cartoon beep.
        static AudioClip BuildBodyHit()
        {
            int n = Mathf.RoundToInt(0.036f * Rate);
            float[] buf = new float[n];
            uint rng = 0x51A7F3u;
            float hpPrev = 0f, prevIn = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Min(1f, t / 0.0012f) * Mathf.Exp(-115f * t);
                float raw = NextNoise(ref rng);
                float hp = 0.82f * (hpPrev + raw - prevIn);
                hpPrev = hp;
                prevIn = raw;

                float snap = Mathf.Sin(2f * Mathf.PI * 1680f * t) * Mathf.Exp(-140f * t) * 0.55f
                           + Mathf.Sin(2f * Mathf.PI * 2920f * t) * Mathf.Exp(-175f * t) * 0.35f;
                float tick = Mathf.Sin(2f * Mathf.PI * 760f * t) * Mathf.Exp(-110f * t) * 0.30f;
                buf[i] = (snap + tick + hp * 0.48f) * env;
            }
            return MakeClip("Combat_BodyHit", buf, 0.82f);
        }

        // Dry, visceral ballistic headshot crunch (~46ms) — crisp double-transient crack + tight low-mid thwack, zero tonal ping.
        static AudioClip BuildHeadshotHit()
        {
            int n = Mathf.RoundToInt(0.048f * Rate);
            float[] buf = new float[n];
            uint rng = 0x9C421Du;
            float hpPrev = 0f, prevIn = 0f, lp = 0f;
            float thwackPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float attack = Mathf.Min(1f, t / 0.001f);

                // Band-limited dry noise crack (tightened with gentle low-pass so it never hisses or rings)
                float raw = NextNoise(ref rng);
                float hp = 0.78f * (hpPrev + raw - prevIn);
                hpPrev = hp;
                prevIn = raw;
                lp += 0.36f * (hp - lp);

                // Two tightly spaced dry crunch bursts (entry + impact)
                float crackA = lp * Mathf.Exp(-145f * t);
                float crackB = t >= 0.009f ? lp * Mathf.Exp(-165f * (t - 0.009f)) * 0.72f : 0f;

                // Short low-mid ballistic thwack (no high ringing overtones)
                float freqDrop = Mathf.Lerp(320f, 110f, Mathf.Clamp01(t / 0.026f));
                thwackPhase += 2f * Mathf.PI * freqDrop / Rate;
                float thwack = Mathf.Sin(thwackPhase) * Mathf.Exp(-95f * t) * 0.58f;

                buf[i] = (crackA * 0.95f + crackB * 0.80f + thwack) * attack;
            }
            return MakeClip("Combat_HeadshotHit", buf, 0.86f);
        }

        // Decisive low-mid kill-confirm thump + dry tactile snap (~95ms, zero tonal ping).
        static AudioClip BuildKillConfirm()
        {
            int n = Mathf.RoundToInt(0.098f * Rate);
            float[] buf = new float[n];
            uint rng = 0x7A2E41u;
            float hpPrev = 0f, prevIn = 0f, lp = 0f;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float attack = Mathf.Min(1f, t / 0.003f);
                float f = Mathf.Lerp(150f, 62f, Mathf.Clamp01(t / 0.060f));
                phase += 2f * Mathf.PI * f / Rate;
                float thump = (Mathf.Sin(phase) + 0.22f * Mathf.Sin(phase * 2f)) * Mathf.Exp(-31f * t);

                float raw = NextNoise(ref rng);
                float hp = 0.76f * (hpPrev + raw - prevIn);
                hpPrev = hp;
                prevIn = raw;
                lp += 0.30f * (hp - lp);
                float snap = lp * Mathf.Exp(-190f * t) * 0.36f;

                buf[i] = (thump * 0.88f + snap) * attack;
            }
            return MakeClip("Combat_KillConfirm", buf, 0.84f);
        }

        // Organic low-pass cardiac lub-dub pulse (~220ms) for critical HP (<28%).
        static AudioClip BuildHeartbeat()
        {
            int n = Mathf.RoundToInt(0.240f * Rate);
            float[] buf = new float[n];
            float lp = 0f;
            const float lpAlpha = 0.045f; // smooth ~315 Hz low-pass
            float p1 = 0f, p2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float sample = 0f;

                // Lub
                if (t < 0.11f)
                {
                    float f = Mathf.Lerp(66f, 40f, t / 0.11f);
                    p1 += 2f * Mathf.PI * f / Rate;
                    float env = Mathf.Min(1f, t / 0.016f) * Mathf.Exp(-27f * t);
                    sample += (Mathf.Sin(p1) + 0.32f * Mathf.Sin(p1 * 2f)) * env;
                }

                // Dub
                if (t >= 0.105f)
                {
                    float dt = t - 0.105f;
                    float f = Mathf.Lerp(78f, 48f, Mathf.Clamp01(dt / 0.09f));
                    p2 += 2f * Mathf.PI * f / Rate;
                    float env = Mathf.Min(1f, dt / 0.012f) * Mathf.Exp(-38f * dt);
                    sample += (Mathf.Sin(p2) + 0.24f * Mathf.Sin(p2 * 2f)) * env * 0.70f;
                }

                lp += lpAlpha * (sample - lp);
                buf[i] = lp;
            }
            return MakeClip("Combat_Heartbeat", buf, 0.85f);
        }

        // Subtle dry metallic follower/bolt click when firing the final rounds of a magazine (~28ms).
        static AudioClip BuildLowAmmoTick()
        {
            int n = Mathf.RoundToInt(0.028f * Rate);
            float[] buf = new float[n];
            uint rng = 0x3D19B7u;
            float hpPrev = 0f, prevIn = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Min(1f, t / 0.0008f) * Mathf.Exp(-145f * t);
                float raw = NextNoise(ref rng);
                float hp = 0.84f * (hpPrev + raw - prevIn);
                hpPrev = hp;
                prevIn = raw;
                float metal = Mathf.Sin(2f * Mathf.PI * 3150f * t) * 0.55f
                            + Mathf.Sin(2f * Mathf.PI * 4820f * t) * 0.35f;
                buf[i] = (metal + hp * 0.35f) * env;
            }
            return MakeClip("Combat_LowAmmoTick", buf, 0.80f);
        }
    }
}
