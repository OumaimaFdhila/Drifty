using System;
using UnityEngine;

namespace Drifty
{
    public enum CarSoundPreset
    {
        Sports = 0,
        MuscleV8 = 1,
        TurboSuper = 2,
        HeavyTruck = 3,
        Custom = 4
    }

    /// <summary>
    /// Per-car sound parameters so different vehicles in the roster have distinct engine
    /// and tire-screech voices, plus dynamic boost pitch/volume scaling.
    /// </summary>
    [Serializable]
    public struct CarSoundProfile
    {
        [Tooltip("Fundamental engine frequency in Hz (lower = deep V8/truck, higher = sporty/turbo).")]
        public float baseFrequencyHz;
        [Range(0f, 1f)]
        [Tooltip("Adds warm upper harmonics / exhaust growl.")]
        public float harmonicRichness;
        [Range(0f, 0.8f)]
        [Tooltip("Cylinder firing pulse / lope depth.")]
        public float rumbleDepth;
        [Tooltip("Cylinder pulse rate in Hz.")]
        public float rumbleRateHz;
        [Range(0f, 0.5f)]
        [Tooltip("Smooth low-passed exhaust air/rasp amount.")]
        public float exhaustGrit;

        [Header("Speed & Boost Pitch")]
        public float minEnginePitch;
        public float maxEnginePitch;
        [Tooltip("Extra pitch added when the car gets a speed boost.")]
        public float boostPitchBonus;
        [Tooltip("Extra volume multiplier when boosting.")]
        public float boostVolumeBonus;

        [Header("Drift Tire Screech")]
        [Tooltip("Base resonant frequency of the tire squeal (Hz).")]
        public float driftSquealHz;
        [Range(0f, 1f)]
        public float driftNoiseMix;
        public float minDriftPitch;
        public float maxDriftPitch;

        public static CarSoundProfile FromPreset(CarSoundPreset preset)
        {
            return preset switch
            {
                CarSoundPreset.MuscleV8 => new CarSoundProfile
                {
                    baseFrequencyHz = 62f,
                    harmonicRichness = 0.82f,
                    rumbleDepth = 0.40f,
                    rumbleRateHz = 14f,
                    exhaustGrit = 0.16f,
                    minEnginePitch = 0.72f,
                    maxEnginePitch = 1.65f,
                    boostPitchBonus = 0.42f,
                    boostVolumeBonus = 0.25f,
                    driftSquealHz = 960f,
                    driftNoiseMix = 0.65f,
                    minDriftPitch = 0.88f,
                    maxDriftPitch = 1.24f
                },
                CarSoundPreset.TurboSuper => new CarSoundProfile
                {
                    baseFrequencyHz = 132f,
                    harmonicRichness = 0.62f,
                    rumbleDepth = 0.16f,
                    rumbleRateHz = 26f,
                    exhaustGrit = 0.10f,
                    minEnginePitch = 0.85f,
                    maxEnginePitch = 2.10f,
                    boostPitchBonus = 0.55f,
                    boostVolumeBonus = 0.28f,
                    driftSquealHz = 1180f,
                    driftNoiseMix = 0.55f,
                    minDriftPitch = 0.95f,
                    maxDriftPitch = 1.32f
                },
                CarSoundPreset.HeavyTruck => new CarSoundProfile
                {
                    baseFrequencyHz = 46f,
                    harmonicRichness = 0.72f,
                    rumbleDepth = 0.48f,
                    rumbleRateHz = 10f,
                    exhaustGrit = 0.20f,
                    minEnginePitch = 0.68f,
                    maxEnginePitch = 1.45f,
                    boostPitchBonus = 0.35f,
                    boostVolumeBonus = 0.20f,
                    driftSquealHz = 780f,
                    driftNoiseMix = 0.72f,
                    minDriftPitch = 0.82f,
                    maxDriftPitch = 1.15f
                },
                _ => new CarSoundProfile // Sports default
                {
                    baseFrequencyHz = 96f,
                    harmonicRichness = 0.70f,
                    rumbleDepth = 0.24f,
                    rumbleRateHz = 20f,
                    exhaustGrit = 0.12f,
                    minEnginePitch = 0.78f,
                    maxEnginePitch = 1.85f,
                    boostPitchBonus = 0.48f,
                    boostVolumeBonus = 0.25f,
                    driftSquealHz = 1040f,
                    driftNoiseMix = 0.62f,
                    minDriftPitch = 0.92f,
                    maxDriftPitch = 1.28f
                }
            };
        }
    }

    /// <summary>
    /// Synthesizes clean, click-free, alias-free 44.1 kHz mono AudioClips at runtime (~88 KB per 1s clip).
    /// Tonal oscillators use exact integer cycle counts and noise layers use separate overlap-add
    /// crossfading so there is zero phase cancellation or 1-second loop thump.
    /// </summary>
    public static class ProceduralCarAudio
    {
        private const int SampleRate = 44100;
        private const float TwoPi = Mathf.PI * 2f;

        public static AudioClip CreateEngineLoopClip(CarSoundProfile profile, string clipName = "ProceduralEngineLoop")
        {
            int sampleCount = SampleRate; // 1.0s exact
            float snappedBaseFreq = Mathf.Max(20f, Mathf.Round(Mathf.Clamp(profile.baseFrequencyHz, 30f, 300f)));
            float rumbleHz = Mathf.Max(2f, Mathf.Round(profile.rumbleRateHz));

            // Pre-generate seamless filtered exhaust noise separately so tonal phase is never distorted
            float[] exhaustNoise = GenerateSeamlessFilteredNoise(sampleCount, 1337, lowPassCutoffHz: 520f, highPassCutoffHz: 80f);
            float[] samples = new float[sampleCount];

            float richness = Mathf.Clamp01(profile.harmonicRichness);
            float grit = Mathf.Clamp01(profile.exhaustGrit);
            float rumble = Mathf.Clamp(profile.rumbleDepth, 0f, 0.8f);

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)SampleRate;
                float phase = t * snappedBaseFreq * TwoPi;

                // Pure integer-cycle harmonics (naturally 100% seamless at t=0 and t=1)
                float wave = Mathf.Sin(phase) * 0.52f
                           + Mathf.Sin(phase * 2f) * (0.28f * richness)
                           + Mathf.Sin(phase * 3f) * (0.14f * richness)
                           + Mathf.Sin(phase * 4f) * (0.06f * richness);

                // Gentle warm saturation (soft enough to avoid harsh high-frequency aliasing)
                wave = (float)Math.Tanh(wave * (1.15f + richness * 0.45f));

                // Smooth integer-cycle cylinder pulse modulation
                float pulse = 1f - rumble * (0.5f + 0.5f * Mathf.Sin(t * rumbleHz * TwoPi));

                float sample = wave * pulse + exhaustNoise[i] * grit;
                samples[i] = Mathf.Clamp(sample * 0.52f, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public static AudioClip CreateDriftScreechClip(CarSoundProfile profile, string clipName = "ProceduralDriftLoop")
        {
            int sampleCount = SampleRate; // 1.0s exact
            float f1 = Mathf.Round(Mathf.Clamp(profile.driftSquealHz, 550f, 1700f));
            float f2 = Mathf.Round(f1 * 1.18f);

            // Band-passed rubber-on-asphalt scrub noise (100% seamless loop, zero seam click)
            float[] asphaltNoise = GenerateSeamlessFilteredNoise(sampleCount, 4242, lowPassCutoffHz: 2600f, highPassCutoffHz: 650f);
            float[] samples = new float[sampleCount];

            float noiseMix = Mathf.Clamp01(profile.driftNoiseMix);

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)SampleRate;

                // Smooth integer-cycle tire resonance with gentle 5 Hz FM shimmer (no harsh clipping)
                float fm = Mathf.Sin(t * 5f * TwoPi) * 0.18f;
                float squeal = Mathf.Sin(t * f1 * TwoPi + fm) * 0.58f
                             + Mathf.Sin(t * f2 * TwoPi - fm * 0.7f) * 0.32f;

                // Subtle 9 Hz road-texture amplitude flutter
                float texture = 0.85f + 0.15f * Mathf.Sin(t * 9f * TwoPi);

                float combined = Mathf.Lerp(squeal, asphaltNoise[i] * 1.35f, noiseMix) * texture;
                samples[i] = Mathf.Clamp(combined * 0.48f, -0.92f, 0.92f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>
        /// Generates a band-passed noise loop with an overlap-add cosine crossfade over an extra tail
        /// so the noise wraps seamlessly with zero click or rhythmic volume dip.
        /// </summary>
        private static float[] GenerateSeamlessFilteredNoise(int sampleCount, int seed, float lowPassCutoffHz, float highPassCutoffHz)
        {
            int fadeLen = Mathf.Min(4096, sampleCount / 4);
            int totalLen = sampleCount + fadeLen;
            float[] raw = new float[totalLen];

            System.Random rng = new System.Random(seed);

            float lpAlpha = 1f - Mathf.Exp(-TwoPi * lowPassCutoffHz / SampleRate);
            float hpAlpha = 1f - Mathf.Exp(-TwoPi * highPassCutoffHz / SampleRate);

            float lp1 = 0f;
            float lp2 = 0f;
            float hp = 0f;

            // Warm up filters so t=0 has no startup transient
            for (int w = 0; w < 512; w++)
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 += lpAlpha * (n - lp1);
                lp2 += lpAlpha * (lp1 - lp2);
                hp += hpAlpha * (lp2 - hp);
            }

            for (int i = 0; i < totalLen; i++)
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 += lpAlpha * (n - lp1);
                lp2 += lpAlpha * (lp1 - lp2);
                hp += hpAlpha * (lp2 - hp);
                raw[i] = lp2 - hp;
            }

            // Equal-power cosine overlap-add of the extra tail onto the start of the loop
            float[] output = new float[sampleCount];
            Array.Copy(raw, 0, output, 0, sampleCount);

            for (int i = 0; i < fadeLen; i++)
            {
                float angle = (i / (float)fadeLen) * (Mathf.PI * 0.5f);
                float fadeIn = Mathf.Sin(angle);
                float fadeOut = Mathf.Cos(angle);
                output[i] = raw[i] * fadeIn + raw[sampleCount + i] * fadeOut;
            }

            return output;
        }
    }
}
