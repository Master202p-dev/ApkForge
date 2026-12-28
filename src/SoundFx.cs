using System;
using System.IO;
using System.Media;
using System.Threading;

namespace ApkForge
{
    /// <summary>
    /// Whisper-quiet, non-intrusive procedural UI sound synthesizer (pure in-memory PCM WAV, zero external files).
    /// Soft damped sine/triangle envelopes at gentle volume (~10-15% peak) — never harsh or loud.
    /// </summary>
    public static class SoundFx
    {
        public static volatile bool Enabled = true;

        private static byte[] _wavTap;
        private static byte[] _wavSave;
        private static byte[] _wavBuildOk;
        private static byte[] _wavError;
        private static readonly object _initLock = new object();
        private static bool _initialized;

        private static void EnsureInit()
        {
            if (_initialized) return;
            lock (_initLock)
            {
                if (_initialized) return;
                // 1. Subtle glass tap (34 ms, quiet damped droplet 640Hz -> 490Hz)
                _wavTap = SynthesizeTone(0.036, 0.10, delegate(double t, double dur)
                {
                    double env = Math.Exp(-t * 95.0) * Math.Sin(Math.Min(1.0, t / 0.003) * Math.PI * 0.5);
                    double freq = 640.0 - 150.0 * (t / dur);
                    return Math.Sin(2.0 * Math.PI * freq * t) * env;
                });

                // 2. Soft save / version bump (90 ms, gentle fifth pluck C5 -> G5)
                _wavSave = SynthesizeTone(0.095, 0.11, delegate(double t, double dur)
                {
                    double s1 = Math.Sin(2.0 * Math.PI * 523.25 * t) * Math.Exp(-t * 42.0) * SmoothAttack(t, 0.004);
                    double t2 = t - 0.032;
                    double s2 = t2 > 0 ? Math.Sin(2.0 * Math.PI * 783.99 * t2) * Math.Exp(-t2 * 38.0) * SmoothAttack(t2, 0.004) : 0.0;
                    return (s1 * 0.65 + s2 * 0.75);
                });

                // 3. Warm emerald completion chord (320 ms, quiet soft marimba arpeggio C5 -> E5 -> G5 -> C6)
                _wavBuildOk = SynthesizeTone(0.34, 0.13, delegate(double t, double dur)
                {
                    double[] freqs = new double[] { 523.25, 659.25, 783.99, 1046.50 };
                    double[] starts = new double[] { 0.00, 0.055, 0.110, 0.165 };
                    double sum = 0.0;
                    for (int i = 0; i < freqs.Length; i++)
                    {
                        double lt = t - starts[i];
                        if (lt <= 0) continue;
                        double env = Math.Exp(-lt * 14.0) * SmoothAttack(lt, 0.006);
                        double wave = Math.Sin(2.0 * Math.PI * freqs[i] * lt) * 0.82
                                    + Math.Sin(2.0 * Math.PI * (freqs[i] * 2.0) * lt) * 0.14;
                        sum += wave * env;
                    }
                    return sum * 0.42;
                });

                // 4. Muted soft error (150 ms, gentle low double pulse 230Hz -> 185Hz)
                _wavError = SynthesizeTone(0.16, 0.11, delegate(double t, double dur)
                {
                    double s1 = Math.Sin(2.0 * Math.PI * 230.0 * t) * Math.Exp(-t * 32.0) * SmoothAttack(t, 0.005);
                    double t2 = t - 0.065;
                    double s2 = t2 > 0 ? Math.Sin(2.0 * Math.PI * 185.0 * t2) * Math.Exp(-t2 * 28.0) * SmoothAttack(t2, 0.005) : 0.0;
                    return (s1 + s2) * 0.7;
                });

                _initialized = true;
            }
        }

        public static void PlayTap() { PlayAsync(0); }
        public static void PlaySave() { PlayAsync(1); }
        public static void PlayBuildSuccess() { PlayAsync(2); }
        public static void PlayError() { PlayAsync(3); }

        private static void PlayAsync(int kind)
        {
            if (!Enabled) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    EnsureInit();
                    byte[] wav = kind == 0 ? _wavTap : (kind == 1 ? _wavSave : (kind == 2 ? _wavBuildOk : _wavError));
                    if (wav == null) return;
                    using (MemoryStream ms = new MemoryStream(wav, false))
                    using (SoundPlayer sp = new SoundPlayer(ms))
                    {
                        sp.PlaySync();
                    }
                }
                catch { }
            });
        }

        private static double SmoothAttack(double t, double attackSec)
        {
            if (t <= 0) return 0.0;
            if (t >= attackSec) return 1.0;
            return t / attackSec;
        }

        private static byte[] SynthesizeTone(double durationSec, double gain, Func<double, double, double> sampleFn)
        {
            const int sampleRate = 44100;
            int numSamples = (int)(sampleRate * durationSec);
            int dataBytes = numSamples * 2;
            using (MemoryStream ms = new MemoryStream(44 + dataBytes))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                // Standard 16-bit mono PCM WAV header
                bw.Write(new char[] { 'R', 'I', 'F', 'F' });
                bw.Write(36 + dataBytes);
                bw.Write(new char[] { 'W', 'A', 'V', 'E' });
                bw.Write(new char[] { 'f', 'm', 't', ' ' });
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // Mono
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(new char[] { 'd', 'a', 't', 'a' });
                bw.Write(dataBytes);

                for (int i = 0; i < numSamples; i++)
                {
                    double t = (double)i / sampleRate;
                    double fadeOut = (numSamples - i < 220) ? ((double)(numSamples - i) / 220.0) : 1.0;
                    double v = sampleFn(t, durationSec) * gain * fadeOut;
                    if (v > 1.0) v = 1.0;
                    else if (v < -1.0) v = -1.0;
                    bw.Write((short)Math.Round(v * 32767.0));
                }
                bw.Flush();
                return ms.ToArray();
            }
        }
    }
}
