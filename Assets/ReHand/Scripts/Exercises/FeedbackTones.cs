using UnityEngine;

namespace ReHand.Exercises
{
    /// <summary>
    /// Small generated sounds so the exercises give audio feedback before real sound assets are added.
    /// Assign real AudioClips in the Inspector to replace them.
    /// </summary>
    public static class FeedbackTones
    {
        private const int SampleRate = 44100;

        /// <summary>Two rising notes.</summary>
        public static AudioClip Success() => Notes("rehand_success", new[] { 660f, 990f }, 0.14f, 0.35f);

        /// <summary>One soft low note.</summary>
        public static AudioClip Miss() => Notes("rehand_miss", new[] { 220f }, 0.35f, 0.25f);

        /// <summary>Very short tick, for buttons.</summary>
        public static AudioClip Click() => Notes("rehand_click", new[] { 1400f }, 0.03f, 0.4f);

        /// <summary>Short filtered noise, like a sip.</summary>
        public static AudioClip Sip()
        {
            int n = (int)(SampleRate * 0.45f);
            var data = new float[n];
            var rng = new System.Random(7);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.08f * (white - lp);
                float env = Mathf.Sin(Mathf.PI * t) * (0.6f + 0.4f * Mathf.Sin(t * 40f));
                data[i] = lp * env * 0.8f;
            }
            return Make("rehand_sip", data);
        }

        /// <summary>Soft running water. Loops without a click.</summary>
        public static AudioClip Water()
        {
            int n = SampleRate * 2, blend = SampleRate / 5;
            var noise = new float[n + blend];
            var rng = new System.Random(11);
            float fast = 0f, slow = 0f;
            for (int i = 0; i < noise.Length; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                fast += 0.25f * (white - fast);
                slow += 0.02f * (white - slow);
                noise[i] = (fast - slow) * 0.35f;
            }
            // The end fades into the part before the start.
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float k = Mathf.Clamp01((i - (n - blend)) / (float)blend);
                data[i] = noise[i + blend] * (1f - k) + (k > 0f ? noise[i - (n - blend)] * k : 0f);
            }
            return Make("rehand_water", data);
        }

        private static AudioClip Notes(string name, float[] freqs, float noteSeconds, float volume)
        {
            int per = (int)(SampleRate * noteSeconds);
            var data = new float[per * freqs.Length];
            for (int k = 0; k < freqs.Length; k++)
            {
                for (int i = 0; i < per; i++)
                {
                    float t = (float)i / SampleRate;
                    float env = Mathf.Exp(-4f * i / per) * Mathf.Clamp01(i / 200f);
                    data[k * per + i] = Mathf.Sin(2f * Mathf.PI * freqs[k] * t) * env * volume;
                }
            }
            return Make(name, data);
        }

        private static AudioClip Make(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
