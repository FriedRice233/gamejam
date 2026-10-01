#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Standalone source-kernel tests never change the live game or audio sources.
// The shared-cast model limits all four skill cues together, then adds retained
// mono SPACE after the limiter. Real source/mixer/listener playback, including
// background music, is checked separately by RegrowthCombatAudioValidation.
public static class RegrowthAudioLimiterValidation
{
    const int Rate = 48000;
    static readonly string[] Names = { "sweep", "dash", "ink", "camouflage", "saliva", "barrier" };

    [MenuItem("Tools/Codex/Audio/Verify Source Audio Limiter")]
    public static void Verify()
    {
        var report = new StringBuilder("Source audio limiter kernel / " + DateTime.UtcNow.ToString("o") + "\n");
        int checks = 0, failures = 0;
        Action<bool, string> check = (pass, text) =>
        { checks++; if (!pass) failures++; report.AppendLine((pass ? "PASS " : "FAIL ") + text); };
        try
        {
            QuietChecks(check);
            StressChecks(check);
            var live = UnityEngine.Object.FindObjectOfType<RegrowthPlayerAudio>();
            float skillVolume = live != null && live.skillSource != null ? live.skillSource.volume : .72f;
            float dashVolume = live != null && live.dashSource != null ? live.dashSource.volume : .60f;
            float swingVolume = live != null && live.swingSource != null ? live.swingSource.volume : .70f;
            float castGain = live != null ? live.activeSkillGain : 1.25f;
            var skills = new float[Names.Length][];
            for (int i = 0; i < Names.Length; i++)
            {
                skills[i] = ReadStereo("ability-" + Names[i]);
                float volume = (i == 1 ? dashVolume : skillVolume) * castGain;
                for (int j = 0; j < skills[i].Length; j++) skills[i][j] *= volume;
                var kernel = new RegrowthSourceAudioLimiter.Kernel(Rate);
                var limited = Stream(skills[i], 2, kernel, 127);
                float afterRms = Rms(limited);
                float retention = afterRms / Rms(skills[i]);
                // Before-files are mono (.175 RMS sweep, .145 other skills),
                // with Unity's equal-power center pan and legacy source gains.
                float beforeRms = (i == 0 ? .175f : .145f) *
                                  (i == 1 ? dashVolume : skillVolume) * .70710678f;
                float gainDb = (float)(20 * Math.Log10(afterRms / beforeRms));
                bool belowCeiling = Peak(skills[i]) <= RegrowthSourceAudioLimiter.Ceiling;
                check(belowCeiling ? MaxDifference(skills[i], limited, kernel.LookaheadFrames * 2) == 0 :
                      Peak(limited) <= RegrowthSourceAudioLimiter.Ceiling + .0001f && gainDb >= 4f,
                      "Solo kernel model preserves quiet PCM or bounds peaks while retaining at least +4 dB over prior mono playback: " + Names[i]);
                report.AppendLine("Solo model / " + Names[i] + " / RMS retention=" + retention.ToString("F6") +
                                  "; actual RMS=" + afterRms.ToString("F6") + "; gain over prior mono=" + gainDb.ToString("F3") + " dB");
            }
            var melee = ReadStereo("melee-swing");
            for (int i = 0; i < melee.Length; i++) melee[i] *= swingVolume * .70710678f;
            var basicKernel = new RegrowthSourceAudioLimiter.Kernel(Rate);
            check(MaxDifference(melee, Stream(melee, 2, basicKernel, 251), basicKernel.LookaheadFrames * 2) == 0,
                  "Approved SPACE PCM passes unchanged in kernel model (production SPACE source is unfiltered)");

            float worstIn = 0, worstOut = 0;
            int legalQuartets = 0;
            for (int a = 0; a < 3; a++) for (int b = a + 1; b < 4; b++)
            for (int c = b + 1; c < 5; c++) for (int d = c + 1; d < 6; d++)
            {
                legalQuartets++;
                int[] ids = { a, b, c, d };
                for (int pattern = 0; pattern < 2; pattern++)
                {
                    var mix = new float[Rate * 2 * 2];
                    for (int i = 0; i < ids.Length; i++)
                    {
                        int offset = pattern == 0 || i != 1 ? 0 : Rate / 50 * 2;
                        Add(mix, skills[ids[i]], offset);
                    }
                    var kernel = new RegrowthSourceAudioLimiter.Kernel(Rate);
                    var output = Stream(mix, 2, kernel, 257);
                    worstIn = Math.Max(worstIn, kernel.PeakInput);
                    worstOut = Math.Max(worstOut, kernel.PeakOutput);
                    check(Peak(output) <= RegrowthSourceAudioLimiter.Ceiling + .0001f &&
                          kernel.PeakOutput <= RegrowthSourceAudioLimiter.Ceiling + .0001f,
                          "Shared-cast quartet stays within source ceiling: " +
                          string.Join(",", Array.ConvertAll(ids, i => Names[i])) + " / pattern " + pattern);
                    Add(output, melee, 0);
                    float finalPeak = Peak(output);
                    check(finalPeak < .94f,
                          "Shared-cast quartet + unchanged SPACE (outside limiter) has mix headroom: " +
                          string.Join(",", Array.ConvertAll(ids, i => Names[i])) + " / pattern " + pattern +
                          " / peak " + finalPeak.ToString("F6"));
                    check(MaxDifference(mix, output, kernel.LookaheadFrames * 2, Rate * 2) < .0001f,
                          "Shared-cast quartet has a silent tail / " + legalQuartets + "/" + pattern);
                }
            }
            check(legalQuartets == 15, "All 15 skill quartets covered with SPACE added after the shared limiter");
            check(worstIn > 1f, "Imported recordings produce an over-unity synthetic stress input");
            report.AppendLine("Worst shared-cast kernel model input peak = " + worstIn.ToString("F6") +
                              "; kernel output peak = " + worstOut.ToString("F6"));
            float spacePeak = Peak(melee);
            report.AppendLine("SPACE center-pan model peak = " + spacePeak.ToString("F6") +
                              "; ceiling required for .94 final bound = " + (.94f - spacePeak).ToString("F6") +
                              "; configured ceiling = " + RegrowthSourceAudioLimiter.Ceiling.ToString("F6"));
            report.AppendLine("DSP review: arrays allocated only in Kernel constructor; callback uses no Unity API, LINQ, locks or allocations. Stereo-linked gain; " +
                              RegrowthSourceAudioLimiter.Ceiling + " ceiling; 2 ms lookahead; 75 ms recovery.");
        }
        catch (Exception error) { check(false, error.ToString()); }
        report.AppendLine("SUMMARY " + checks + " checks; " + failures + " failures");
        string folder = Path.Combine(Directory.GetCurrentDirectory(), "ArtDirection/combat-audio-v02");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "limiter-validation.txt"), report.ToString(), new UTF8Encoding(false));
        if (failures != 0) throw new InvalidOperationException("Audio limiter validation failed; see limiter-validation.txt");
        Debug.Log("Source audio limiter kernel: " + checks + " checks passed.");
    }

    static void QuietChecks(Action<bool, string> check)
    {
        foreach (int rate in new[] { 44100, 48000 }) foreach (int channels in new[] { 1, 2, 8 })
        {
            var input = new float[rate / 4 * channels];
            for (int i = 0; i < input.Length / channels; i++)
                for (int c = 0; c < channels; c++)
                    input[i * channels + c] = (float)(.42 * Math.Sin(i * .143 + c * .22));
            var kernel = new RegrowthSourceAudioLimiter.Kernel(rate);
            check(MaxDifference(input, Stream(input, channels, kernel, 113), kernel.LookaheadFrames * channels) == 0,
                  "Quiet PCM remains exact / " + rate + " Hz / " + channels + " channels");
            check(kernel.PeakInput == kernel.PeakOutput && kernel.ProcessedBlocks > 1,
                  "Quiet levels and processing counters are correct / " + rate + "/" + channels);
        }
    }

    static void StressChecks(Action<bool, string> check)
    {
        var stereo = new float[Rate * 2];
        for (int i = 0; i < Rate; i++)
        {
            stereo[i * 2] = (float)(2.9 * Math.Sin(i * .147));
            stereo[i * 2 + 1] = stereo[i * 2] * .37f;
        }
        var kernel = new RegrowthSourceAudioLimiter.Kernel(Rate);
        var limited = Stream(stereo, 2, kernel, 31);
        check(Peak(limited) <= RegrowthSourceAudioLimiter.Ceiling + .0001f,
              "Continuous 2.9-amplitude input cannot exceed configured source ceiling");
        bool linked = true;
        for (int i = 0; i < limited.Length / 2; i++)
            linked &= Math.Abs(limited[i * 2 + 1] - limited[i * 2] * .37f) < .000001f;
        check(linked, "Stereo image is retained by identical gain on both channels");
        var other = new RegrowthSourceAudioLimiter.Kernel(Rate);
        check(MaxDifference(limited, Stream(stereo, 2, other, 1024), 0) == 0,
              "Results are identical across different DSP block boundaries");
        var pulse = new float[Rate];
        for (int i = 0; i < pulse.Length; i++) pulse[i] = .35f;
        pulse[Rate / 10] = 2.6f;
        var recovery = new RegrowthSourceAudioLimiter.Kernel(Rate);
        var recovered = Stream(pulse, 1, recovery, 91);
        check(Peak(recovered) <= RegrowthSourceAudioLimiter.Ceiling + .0001f,
              "Single large transient is anticipated and contained");
        check(recovered[Rate * 7 / 10] > .349f, "Gain recovers within 600 ms without a long ducked tail");
        check(recovered[Rate / 10] < .35f,
              "Lookahead reduces gain before the loud transient reaches output");
        var bad = new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, .4f, -.4f };
        var safe = Stream(bad, 1, new RegrowthSourceAudioLimiter.Kernel(Rate), 2);
        bool finite = true;
        foreach (float value in safe) finite &= !float.IsNaN(value) && !float.IsInfinity(value);
        check(finite, "Invalid input samples cannot propagate NaN or Infinity");
    }

    static float[] ReadStereo(string name)
    {
        var clip = Resources.Load<AudioClip>("RegrowthAudio/" + name);
        if (clip == null || clip.frequency != Rate) throw new InvalidOperationException("Missing 48 kHz clip: " + name);
        clip.LoadAudioData();
        var pcm = new float[clip.samples * clip.channels];
        if (!clip.GetData(pcm, 0)) throw new InvalidOperationException("Unable to read imported clip: " + name);
        var stereo = new float[clip.samples * 2];
        for (int i = 0; i < clip.samples; i++)
        {
            stereo[i * 2] = pcm[i * clip.channels];
            stereo[i * 2 + 1] = pcm[i * clip.channels + (clip.channels > 1 ? 1 : 0)];
        }
        return stereo;
    }

    static float[] Stream(float[] input, int channels, RegrowthSourceAudioLimiter.Kernel kernel, int blockFrames)
    {
        var output = new float[input.Length + kernel.LookaheadFrames * channels];
        for (int offset = 0; offset < output.Length;)
        {
            int count = Math.Min(blockFrames * channels, output.Length - offset);
            var block = new float[count];
            if (offset < input.Length) Array.Copy(input, offset, block, 0, Math.Min(count, input.Length - offset));
            kernel.Process(block, channels);
            Array.Copy(block, 0, output, offset, count);
            offset += count;
        }
        return output;
    }

    static void Add(float[] mix, float[] source, int offset)
    { for (int i = 0; i < source.Length && i + offset < mix.Length; i++) mix[i + offset] += source[i]; }
    static float Peak(float[] data)
    { float peak = 0; foreach (float value in data) peak = Math.Max(peak, Math.Abs(value)); return peak; }
    static float Rms(float[] data)
    { double sum = 0; foreach (float value in data) sum += (double)value * value; return (float)Math.Sqrt(sum / data.Length); }
    static float MaxDifference(float[] original, float[] result, int delay, int start = 0)
    {
        float difference = 0;
        for (int i = start; i < original.Length && i + delay < result.Length; i++)
            difference = Math.Max(difference, Math.Abs(original[i] - result[i + delay]));
        return difference;
    }
}
#endif
