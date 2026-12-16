using System.Collections.Generic;
using UnityEngine;

namespace Outpost.Final
{
    /// <summary>
    /// Transforms raw voice recordings in Resources/SurvivalRadio into authentic tactical military radio comms
    /// (AN/PRC-152 / NATO VHF-UHF character): steep narrowband bandpass, AGC + asymmetric transducer overdrive,
    /// band-limited carrier static/crackle, and realistic PTT key-up / squelch-tail bursts.
    /// Processes clips non-destructively in memory and caches the result per key/profile.
    /// </summary>
    internal static class TacticalRadioAudio
    {
        static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();
        static AudioClip opsCue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Cache.Clear();
            opsCue = null;
        }

        internal static AudioClip GetProcessed(string key, string source)
        {
            if (string.IsNullOrEmpty(key)) return GetOpsCue();

            bool isViper = string.Equals(source, "VIPER", System.StringComparison.OrdinalIgnoreCase);
            bool urgent = key == "down" || key == "critical" || key == "boss";
            string cacheKey = $"{(isViper ? "V" : "C")}_{(urgent ? "U" : "N")}_{key}";

            if (Cache.TryGetValue(cacheKey, out var cached) && cached != null)
                return cached;

            var raw = Resources.Load<AudioClip>("SurvivalRadio/" + key);
            if (raw == null) return GetOpsCue();

            if (raw.loadState != AudioDataLoadState.Loaded)
                raw.LoadAudioData();

            int rawSamples = raw.samples;
            int channels = Mathf.Max(1, raw.channels);
            int sr = Mathf.Max(8000, raw.frequency);
            if (rawSamples <= 0) return raw;

            var interleaved = new float[rawSamples * channels];
            if (!raw.GetData(interleaved, 0))
                return raw;

            // Downmix to mono & find active speech bounds to trim excessive dead silence before/after speech.
            var mono = new float[rawSamples];
            float rawPeak = 0f;
            for (int i = 0; i < rawSamples; i++)
            {
                float sum = 0f;
                for (int c = 0; c < channels; c++) sum += interleaved[i * channels + c];
                float v = sum / channels;
                mono[i] = v;
                float av = Mathf.Abs(v);
                if (av > rawPeak) rawPeak = av;
            }
            if (rawPeak < 1e-4f) return raw;

            float trimThresh = rawPeak * 0.025f;
            int start = 0, end = rawSamples - 1;
            while (start < rawSamples - 1 && Mathf.Abs(mono[start]) < trimThresh) start++;
            while (end > start && Mathf.Abs(mono[end]) < trimThresh) end--;
            start = Mathf.Max(0, start - (int)(sr * 0.025f));
            end = Mathf.Min(rawSamples - 1, end + (int)(sr * 0.045f));
            int voiceLen = Mathf.Max(1, end - start + 1);

            // Frame with PTT open squelch (prefix) and carrier drop squelch tail (suffix).
            int preLen = Mathf.RoundToInt(sr * (isViper ? 0.088f : 0.115f));
            int postLen = Mathf.RoundToInt(sr * (isViper ? 0.115f : 0.135f));
            int totalLen = preLen + voiceLen + postLen;
            var outBuf = new float[totalLen];

            // Copy trimmed voice segment into working array & pre-normalize for predictable compressor threshold.
            var voiceBuf = new float[voiceLen];
            float invPeak = 1f / rawPeak;
            for (int i = 0; i < voiceLen; i++)
                voiceBuf[i] = mono[start + i] * invPeak;

            // 1) Steep military narrowband VHF/UHF bandpass (removes all bass boom & airy highs).
            //    COMMAND: tighter HQ radio (480 Hz - 2700 Hz + strong 1550 Hz presence).
            //    VIPER:   combat headset boom mic (390 Hz - 3050 Hz + 1720 Hz clarity).
            float hpFreq = isViper ? 390f : 480f;
            float lpFreq = isViper ? 3050f : 2700f;
            float midFreq = isViper ? 1720f : 1550f;
            float midGainDb = isViper ? 5.2f : 6.4f;

            var hp1 = Biquad.HighPass(sr, hpFreq, 0.72f);
            var hp2 = Biquad.HighPass(sr, hpFreq, 0.90f);
            var lp1 = Biquad.LowPass(sr, lpFreq, 0.72f);
            var lp2 = Biquad.LowPass(sr, lpFreq, 0.90f);
            var presence = Biquad.Peaking(sr, midFreq, 1.35f, midGainDb);

            // 2) Post-saturation cleanup bandpass so overdrive harmonics stay authentically inside radio bandwidth.
            var postHp = Biquad.HighPass(sr, isViper ? 340f : 420f, 0.75f);
            var postLp = Biquad.LowPass(sr, isViper ? 3250f : 2900f, 0.80f);

            // 3) Band-limited noise filters for realistic VHF carrier hiss & field static.
            var hissHp = Biquad.HighPass(sr, 520f, 0.707f);
            var hissLp = Biquad.LowPass(sr, 3150f, 0.707f);

            // Fast-attack / medium-release radio AGC + asymmetric mic saturation.
            float env = 0.08f;
            float att = Mathf.Exp(-1f / (sr * 0.0045f));
            float rel = Mathf.Exp(-1f / (sr * 0.085f));
            float drive = urgent ? 3.45f : isViper ? 2.65f : 2.35f;
            float hissLevel = urgent ? 0.062f : isViper ? 0.042f : 0.030f;

            uint rng = (uint)(key.GetHashCode() ^ (isViper ? 0x51A7F3u : 0x2C91B7u)) | 1u;
            int dropoutLeft = 0;

            for (int i = 0; i < voiceLen; i++)
            {
                float x = voiceBuf[i];
                x = hp1.Process(x);
                x = hp2.Process(x);
                x = lp1.Process(x);
                x = lp2.Process(x);
                x = presence.Process(x);

                // Automatic Gain Control (AGC) keeps every syllable crisp & broadcast-loud over gunfire.
                float ax = Mathf.Abs(x);
                env = ax > env ? (att * env + (1f - att) * ax) : (rel * env + (1f - rel) * ax);
                float gain = Mathf.Clamp(0.32f / (env + 0.065f), 0.75f, 3.8f);
                float driven = x * gain;

                // Subtle asymmetric carbon-mic / radio-modulator saturation.
                float sat = (float)System.Math.Tanh((driven + 0.09f * driven * driven) * drive) / (float)System.Math.Tanh(drive);
                sat = postHp.Process(sat);
                sat = postLp.Process(sat);

                // Occasional tiny RF signal breakup when VIPER is down/critical.
                if (urgent && dropoutLeft <= 0)
                {
                    rng = NextRng(rng);
                    if ((rng & 0xFFFFu) < 22u) dropoutLeft = Mathf.RoundToInt(sr * 0.016f);
                }
                float sigGate = 1f;
                if (dropoutLeft > 0)
                {
                    dropoutLeft--;
                    sigGate = 0.28f;
                }

                // Band-limited radio carrier hiss + sparse RF crackle ticks.
                rng = NextRng(rng);
                float white = (rng >> 16) / 32768f - 1f;
                float hiss = hissLp.Process(hissHp.Process(white));
                rng = NextRng(rng);
                float crackle = ((rng & 0xFFFU) < (urgent ? 18u : 5u)) ? (((rng >> 16) / 32768f - 1f) * (urgent ? 0.26f : 0.12f)) : 0f;

                // Gently duck static floor during loud syllables; let carrier bed breathe between words.
                float duck = Mathf.Lerp(1.0f, 0.42f, Mathf.Clamp01(env * 3.2f));
                float fadeEdges = Mathf.Clamp01(i / (sr * 0.010f)) * Mathf.Clamp01((voiceLen - 1 - i) / (sr * 0.015f));

                outBuf[preLen + i] = sat * sigGate * fadeEdges * 0.92f + (hiss * hissLevel * duck + crackle) * 0.85f;
            }

            // 4) Synthesize PTT open burst (prefix) — headset click + bandpass squelch + subtle HQ channel sync (COMMAND only).
            var pttHp = Biquad.HighPass(sr, 680f, 0.75f);
            var pttLp = Biquad.LowPass(sr, 3300f, 0.85f);
            for (int i = 0; i < preLen; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)preLen;
                rng = NextRng(rng);
                float white = (rng >> 16) / 32768f - 1f;
                float sqNoise = pttLp.Process(pttHp.Process(white));

                // Dry mechanical PTT switch snap at t=0..5ms.
                float mechClick = Mathf.Sin(2f * Mathf.PI * 1950f * t) * Mathf.Exp(-t * 820f) * 0.42f
                                + white * Mathf.Exp(-t * 1100f) * 0.34f;

                // Squelch open rush ("kshhk!") peaking quickly and settling into the carrier hiss bed.
                float burstEnv = Mathf.Clamp01(t / 0.004f) * (0.28f * Mathf.Exp(-t * 34f) + 0.045f);
                float sample = mechClick + sqNoise * burstEnv;

                // COMMAND HQ encrypted comms key-up double-pip (dry, serious, low-level — zero gamey chime).
                if (!isViper && t >= 0.014f && t < 0.068f)
                {
                    float tc = t - 0.014f;
                    float f = tc < 0.024f ? 1480f : 1860f;
                    float localT = tc < 0.024f ? tc : (tc - 0.024f);
                    float pipLen = tc < 0.024f ? 0.022f : 0.026f;
                    if (localT < pipLen)
                    {
                        float pEnv = Mathf.Clamp01(localT / 0.002f) * Mathf.Clamp01((pipLen - localT) / 0.004f);
                        float tone = Mathf.Sin(2f * Mathf.PI * f * localT) * 0.80f + Mathf.Sin(2f * Mathf.PI * f * 2f * localT) * 0.12f;
                        sample += (float)System.Math.Tanh(tone * 1.4f) * pEnv * 0.14f;
                    }
                }

                // Smooth crossfade into voice segment at end of prefix.
                if (u > 0.85f) sample *= Mathf.Lerp(1f, 0.55f, (u - 0.85f) / 0.15f);
                outBuf[i] = sample;
            }

            // 5) Synthesize PTT close squelch tail (suffix) — classic VHF "kshht!" burst + abrupt carrier cut + release click.
            var endHp = Biquad.HighPass(sr, 760f, 0.8f);
            var endLp = Biquad.LowPass(sr, 3350f, 0.85f);
            float cutPoint = isViper ? 0.072f : 0.092f;
            for (int i = 0; i < postLen; i++)
            {
                float t = i / (float)sr;
                rng = NextRng(rng);
                float white = (rng >> 16) / 32768f - 1f;
                float sq = endLp.Process(endHp.Process(white));

                float sample = 0f;
                if (t < cutPoint)
                {
                    // Short dry HQ roger-out pip (COMMAND only) before squelch burst closes.
                    if (!isViper && t >= 0.008f && t < 0.028f)
                    {
                        float tr = t - 0.008f;
                        float rEnv = Mathf.Clamp01(tr / 0.002f) * Mathf.Clamp01((0.020f - tr) / 0.004f);
                        sample += Mathf.Sin(2f * Mathf.PI * 1240f * tr) * rEnv * 0.11f;
                    }

                    // Rising-then-snapped VHF squelch burst ("kshht!").
                    float burstStart = isViper ? 0.006f : 0.024f;
                    float tailBed = hissLevel * 0.9f;
                    if (t >= burstStart)
                    {
                        float tb = t - burstStart;
                        float bDur = Mathf.Max(0.015f, cutPoint - burstStart);
                        float bShape = Mathf.Clamp01(tb / 0.005f) * Mathf.Clamp01((bDur - tb) / 0.005f);
                        sample += sq * (tailBed + 0.30f * bShape * Mathf.Exp(-tb * 14f));
                    }
                    else
                    {
                        sample += sq * tailBed;
                    }
                }
                else
                {
                    // Tiny mechanical PTT release click right as carrier cuts out.
                    float tc = t - cutPoint;
                    if (tc < 0.012f)
                        sample += (Mathf.Sin(2f * Mathf.PI * 1420f * tc) * 0.24f + white * 0.22f) * Mathf.Exp(-tc * 680f);
                }
                outBuf[preLen + voiceLen + i] = sample;
            }

            // Final clean peak normalization to -1 dBFS so COMMAND & VIPER sit loud & crisp in combat.
            float outPeak = 0f;
            for (int i = 0; i < totalLen; i++)
            {
                float av = Mathf.Abs(outBuf[i]);
                if (av > outPeak) outPeak = av;
            }
            if (outPeak > 1e-4f)
            {
                float scale = 0.88f / outPeak;
                for (int i = 0; i < totalLen; i++)
                    outBuf[i] = Mathf.Clamp(outBuf[i] * scale, -1f, 1f);
            }

            var processed = AudioClip.Create("Radio_" + cacheKey, totalLen, 1, sr, false);
            processed.SetData(outBuf, 0);
            Cache[cacheKey] = processed;
            return processed;
        }

        // Short tactical encrypted comms squelch cue (~115ms) for text-only OPS alerts or unvoiced radio updates.
        internal static AudioClip GetOpsCue()
        {
            if (opsCue != null) return opsCue;
            const int sr = 22050;
            const float dur = 0.115f;
            int n = Mathf.RoundToInt(sr * dur);
            var buf = new float[n];
            var hp = Biquad.HighPass(sr, 700f, 0.8f);
            var lp = Biquad.LowPass(sr, 3200f, 0.8f);
            uint rng = 0x7A3D19u;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng = NextRng(rng);
                float white = (rng >> 16) / 32768f - 1f;
                float sq = lp.Process(hp.Process(white));

                float click = white * Mathf.Exp(-t * 950f) * 0.25f;
                float burst = sq * Mathf.Clamp01(t / 0.004f) * Mathf.Clamp01((dur - t) / 0.012f) * Mathf.Exp(-t * 16f) * 0.28f;
                float pip = 0f;
                if (t >= 0.012f && t < 0.056f)
                {
                    float tp = t - 0.012f;
                    float f = tp < 0.020f ? 1560f : 1940f;
                    float lt = tp < 0.020f ? tp : (tp - 0.020f);
                    float env = Mathf.Clamp01(lt / 0.002f) * Mathf.Exp(-lt * 85f);
                    pip = (float)System.Math.Tanh(Mathf.Sin(2f * Mathf.PI * f * lt) * 1.3f) * env * 0.22f;
                }
                buf[i] = Mathf.Clamp(click + burst + pip, -1f, 1f);
            }

            opsCue = AudioClip.Create("Radio_OpsCue", n, 1, sr, false);
            opsCue.SetData(buf, 0);
            return opsCue;
        }

        static uint NextRng(uint s) => unchecked(s * 1664525u + 1013904223u);

        struct Biquad
        {
            float b0, b1, b2, a1, a2, z1, z2;

            public float Process(float x)
            {
                float y = b0 * x + z1;
                z1 = b1 * x - a1 * y + z2;
                z2 = b2 * x - a2 * y;
                return y;
            }

            public static Biquad HighPass(float sr, float freq, float q)
            {
                float w0 = 2f * Mathf.PI * Mathf.Clamp(freq, 20f, sr * 0.45f) / sr;
                float cos = Mathf.Cos(w0), sin = Mathf.Sin(w0);
                float alpha = sin / (2f * q);
                float a0 = 1f + alpha;
                return new Biquad
                {
                    b0 = ((1f + cos) * 0.5f) / a0,
                    b1 = -(1f + cos) / a0,
                    b2 = ((1f + cos) * 0.5f) / a0,
                    a1 = (-2f * cos) / a0,
                    a2 = (1f - alpha) / a0
                };
            }

            public static Biquad LowPass(float sr, float freq, float q)
            {
                float w0 = 2f * Mathf.PI * Mathf.Clamp(freq, 20f, sr * 0.45f) / sr;
                float cos = Mathf.Cos(w0), sin = Mathf.Sin(w0);
                float alpha = sin / (2f * q);
                float a0 = 1f + alpha;
                return new Biquad
                {
                    b0 = ((1f - cos) * 0.5f) / a0,
                    b1 = (1f - cos) / a0,
                    b2 = ((1f - cos) * 0.5f) / a0,
                    a1 = (-2f * cos) / a0,
                    a2 = (1f - alpha) / a0
                };
            }

            public static Biquad Peaking(float sr, float freq, float q, float gainDb)
            {
                float a = Mathf.Pow(10f, gainDb / 40f);
                float w0 = 2f * Mathf.PI * Mathf.Clamp(freq, 20f, sr * 0.45f) / sr;
                float cos = Mathf.Cos(w0), sin = Mathf.Sin(w0);
                float alpha = sin / (2f * q);
                float a0 = 1f + alpha / a;
                return new Biquad
                {
                    b0 = (1f + alpha * a) / a0,
                    b1 = (-2f * cos) / a0,
                    b2 = (1f - alpha * a) / a0,
                    a1 = (-2f * cos) / a0,
                    a2 = (1f - alpha / a) / a0
                };
            }
        }
    }
}
