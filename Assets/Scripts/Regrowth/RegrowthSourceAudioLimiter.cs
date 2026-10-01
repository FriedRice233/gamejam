using System;
using System.Threading;
using UnityEngine;

// Filter the combined one-shot voices of this AudioSource before their output
// reaches the native mixer. A short delay anticipates each loud transient.
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class RegrowthSourceAudioLimiter : MonoBehaviour
{
    public const float Ceiling = .60f;
    volatile Kernel kernel;
    public long ProcessedBlocks { get { return kernel == null ? 0 : kernel.ProcessedBlocks; } }
    public float PeakInput { get { return kernel == null ? 0 : kernel.PeakInput; } }
    public float PeakOutput { get { return kernel == null ? 0 : kernel.PeakOutput; } }
    public int LookaheadFrames { get { return kernel == null ? 0 : kernel.LookaheadFrames; } }

    void OnEnable()
    {
        Prepare();
        AudioSettings.OnAudioConfigurationChanged += ConfigurationChanged;
    }

    void OnDisable() { AudioSettings.OnAudioConfigurationChanged -= ConfigurationChanged; }
    void ConfigurationChanged(bool deviceWasChanged) { if (isActiveAndEnabled) Prepare(); }
    void Prepare() { kernel = new Kernel(AudioSettings.outputSampleRate); }

    void OnAudioFilterRead(float[] data, int channels)
    {
        // All Unity access and storage allocation happen on the main thread.
        var current = kernel;
        if (current != null) current.Process(data, channels);
    }

    // Pure managed DSP also used by the deterministic editor validation.
    public sealed class Kernel
    {
        const int MaxChannels = 8;
        readonly float[] delayed, peaks;
        readonly long[] peakFrames;
        readonly int capacity;
        readonly float recovery;
        long frameIndex, blocks;
        int head, tail, count, activeChannels;
        float gain = 1f;
        volatile float peakInput, peakOutput;
        public int LookaheadFrames { get; private set; }
        public long ProcessedBlocks { get { return Interlocked.Read(ref blocks); } }
        public float PeakInput { get { return peakInput; } }
        public float PeakOutput { get { return peakOutput; } }

        public Kernel(int sampleRate)
        {
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException("sampleRate");
            LookaheadFrames = Math.Max(1, (int)Math.Round(sampleRate * .002));
            capacity = LookaheadFrames + 1;
            delayed = new float[capacity * MaxChannels];
            peaks = new float[capacity];
            peakFrames = new long[capacity];
            recovery = (float)(1 - Math.Exp(-1 / (sampleRate * .075)));
        }

        public void Process(float[] data, int channels)
        {
            if (data == null) return;
            if (channels < 1 || channels > MaxChannels)
            {
                Array.Clear(data, 0, data.Length);
                return;
            }
            if (channels != activeChannels)
            {
                Array.Clear(delayed, 0, delayed.Length);
                frameIndex = 0; head = tail = count = 0; gain = 1f;
                activeChannels = channels;
            }
            float inMaximum = peakInput, outMaximum = peakOutput;
            int frames = data.Length / channels;
            for (int frame = 0; frame < frames; frame++, frameIndex++)
            {
                int input = frame * channels;
                int storage = (int)(frameIndex % capacity) * MaxChannels;
                float peak = 0;
                for (int c = 0; c < channels; c++)
                {
                    float sample = data[input + c];
                    if (float.IsNaN(sample) || float.IsInfinity(sample)) sample = 0;
                    delayed[storage + c] = sample;
                    float absolute = Math.Abs(sample);
                    if (absolute > peak) peak = absolute;
                }
                if (peak > inMaximum) inMaximum = peak;
                long earliest = frameIndex - LookaheadFrames;

                // Monotonic deque: maximum of the output frame and its entire
                // lookahead window. Each peak enters and leaves only once.
                while (count > 0 && peakFrames[head] < earliest)
                { head = (head + 1) % capacity; count--; }
                while (count > 0)
                {
                    int last = (tail + capacity - 1) % capacity;
                    if (peaks[last] > peak) break;
                    tail = last; count--;
                }
                peaks[tail] = peak; peakFrames[tail] = frameIndex;
                tail = (tail + 1) % capacity; count++;
                float futurePeak = peaks[head];
                float target = futurePeak > Ceiling ? Ceiling / futurePeak : 1f;
                if (target < gain) gain = target;
                else gain += (target - gain) * recovery;

                int outputStorage = earliest < 0 ? -1 : (int)(earliest % capacity) * MaxChannels;
                for (int c = 0; c < channels; c++)
                {
                    float output = outputStorage < 0 ? 0 : delayed[outputStorage + c] * gain;
                    data[input + c] = output;
                    float absolute = Math.Abs(output);
                    if (absolute > outMaximum) outMaximum = absolute;
                }
            }
            for (int i = frames * channels; i < data.Length; i++) data[i] = 0;
            peakInput = inMaximum; peakOutput = outMaximum;
            Interlocked.Increment(ref blocks);
        }
    }
}
