using System;
using System.Collections.Generic;

namespace BeatBrain
{
    // One fixed grid per local tape. Measure positive energy changes in 5 ms windows.
    internal sealed class TapeTempo
    {
        const int Rate = 200;
        readonly int frequency, channels;
        readonly List<double> onsets = new List<double>(60 * Rate);
        int remainder, samples;
        double energy, previous, bass;

        internal TapeTempo(int frequency, int channels)
        {
            this.frequency = frequency;
            this.channels = channels;
        }

        internal void Push(float[] pcm)
        {
            for (int i = 0; i < pcm.Length; i += channels)
            {
                double mono = 0;
                for (int ch = 0; ch < channels; ch++) mono += pcm[i + ch];
                mono /= channels;
                bass += .035 * (mono - bass);
                energy += mono * mono + bass * bass * 4;
                samples++;
                remainder += Rate;
                if (remainder < frequency) continue;
                remainder -= frequency;
                double level = Math.Sqrt(energy / samples);
                onsets.Add(Math.Max(0, level - previous));
                previous = level;
                energy = samples = 0;
            }
        }

        internal (double bpm, double offset) Estimate()
        {
            int n = onsets.Count;
            if (n < 8 * Rate) return (0, 0);
            var pulse = new double[n];
            double strength = 0;
            for (int i = 2; i < n - 2; i++)
            {
                pulse[i] = onsets[i] + .7 * (onsets[i - 1] + onsets[i + 1])
                    + .3 * (onsets[i - 2] + onsets[i + 2]);
                strength += pulse[i] * pulse[i];
            }
            if (strength < .001) return (0, 0);

            // Compare several multiples to keep an isolated fill from dominating the estimate.
            var correlation = new double[4 * Rate + 2];
            for (int lag = 60; lag < correlation.Length; lag++)
                for (int i = lag; i < n; i++) correlation[lag] += pulse[i] * pulse[i - lag];
            double best = 0, period = 0;
            var scores = new double[Rate + 1];
            for (int p = 60; p <= Rate; p++)
            {
                double value = correlation[p] + .65 * correlation[p * 2] + .4 * correlation[p * 3] + .3 * correlation[p * 4];
                scores[p] = value;
                if (value <= best) continue;
                best = value;
                period = p;
            }
            if (best < strength * .28) return (0, 0);

            // Integer lags can make every second or third pulse look more regular than the beat.
            for (int divisor = 3; divisor >= 2; divisor--)
            {
                int half = (int)Math.Round(period / divisor);
                if (half >= 60 && scores[half] >= best * (divisor == 3 ? .85 : .79)) { period = half; break; }
            }

            // Refine fractional BPM over the whole minute, then locate the strongest beat phase.
            double center = 60 * Rate / period, bpm = 0, offset = 0;
            var bins = new double[Rate + 1];
            best = 0;
            for (int step = -200; step <= 200; step++)
            {
                double candidate = center + step * .01;
                if (candidate < 60 || candidate > 200) continue;
                double interval = 60 * Rate / candidate;
                Array.Clear(bins, 0, bins.Length);
                int count = (int)Math.Round(interval);
                double phase = 0;
                for (int i = 0; i < n; i++)
                {
                    int bin = (int)phase;
                    double part = phase - bin;
                    bins[bin] += pulse[i] * (1 - part);
                    bins[bin + 1 >= count ? 0 : bin + 1] += pulse[i] * part;
                    phase += count / interval;
                    if (phase >= count) phase -= count;
                }
                for (int i = 0; i < count; i++)
                {
                    double score = bins[i];
                    if (score <= best) continue;
                    best = score;
                    bpm = candidate;
                    offset = (i > count * .5 ? i - count : i) * interval / (count * Rate);
                }
            }
            return (Math.Round(bpm, 2), Math.Round(offset, 3));
        }
    }
}
