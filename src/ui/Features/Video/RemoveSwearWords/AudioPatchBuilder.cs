using System;
using System.Collections.Generic;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

/// <summary>Makes the new audio for one edit from the sound around it.</summary>
public static class AudioPatchBuilder
{
    /// <summary>Short enough not to let a word through, long enough not to click.</summary>
    private const double FadeSeconds = 0.006;

    private const double LevelFrameSeconds = 0.02;
    private const double BeepHertz = 1000;
    private const float MinBeepLevel = 0.03f;
    private const float MaxBeepLevel = 0.25f;

    /// <summary>Speech this far below the clip's loudest sample counts as silence around it.</summary>
    private const float SilenceRatio = 0.02f;

    /// <param name="windowStartFrame">Where the window starts in the whole track.</param>
    /// <param name="background">The window without its speech, or null to leave silence.</param>
    /// <param name="speech">The window's speech, or its whole sound when that is all there is - only its level is used.</param>
    /// <param name="clip">The new mono speech for a replacement.</param>
    public static AudioPatch Build(
        SwearWordEdit edit, PcmFormat format, long windowStartFrame, PcmBuffer? background, PcmBuffer speech, float[]? clip)
    {
        var fade = Math.Max(1, (int)(FadeSeconds * format.SampleRate));
        var start = Math.Max(windowStartFrame, ToFrame(edit.StartSeconds, format));
        var cutFrames = (int)Math.Max(1, ToFrame(edit.EndSeconds, format) - start);

        // Censor the entire word, but keep both fades inside an explicit waveform selection.
        var lead = edit.IsWaveformReplacement ? 0 : (int)Math.Min(fade, start - windowStartFrame);
        var frames = edit.IsWaveformReplacement ? cutFrames : Math.Max(lead + cutFrames + fade, lead + (clip?.Length ?? 0));
        var gain = new float[frames];
        for (var i = 0; i < frames; i++)
        {
            if (edit.IsWaveformReplacement)
            {
                var distance = Math.Min(i + 1, frames - i);
                gain[i] = Math.Max(0f, 1f - (float)distance / Math.Min(fade, (frames + 1) / 2));
                continue;
            }

            var afterCut = i - lead - cutFrames;
            gain[i] = i < lead ? 1f - ((i + 1f) / (lead + 1f)) : afterCut < 0 ? 0f : Math.Min(1f, (afterCut + 1f) / fade);
        }

        var channels = format.Channels;
        var samples = new float[frames * channels];
        var windowOffset = (int)(start - lead - windowStartFrame);
        if (background != null)
        {
            for (var i = 0; i < frames && windowOffset + i < background.Frames; i++)
            {
                for (var channel = 0; channel < channels; channel++)
                {
                    samples[(i * channels) + channel] = background.Samples[((windowOffset + i) * channels) + channel] * (1f - gain[i]);
                }
            }
        }

        if (edit.Action == SwearWordAction.Beep)
        {
            AddBeep(samples, gain, format, GetLevels(speech, format, windowOffset + lead, cutFrames));
        }
        else if (edit.Action == SwearWordAction.Replace && clip is { Length: > 0 })
        {
            var from = (int)Math.Max(0, ToFrame(edit.ReferenceStartSeconds, format) - windowStartFrame);
            var count = (int)Math.Max(1, ToFrame(edit.ReferenceEndSeconds, format) - windowStartFrame - from);
            AddClip(samples, clip, lead, format, GetLevels(speech, format, from, count), edit.IsWaveformReplacement ? gain : null);
        }

        return new AudioPatch(start - lead, samples, gain);
    }

    public static long ToFrame(double seconds, PcmFormat format) => (long)Math.Round(Math.Max(0, seconds) * format.SampleRate);

    /// <summary>The clip without the silence around it.</summary>
    public static float[] Trim(float[] clip, int sampleRate)
    {
        var peak = clip.Length == 0 ? 0 : clip.Max(Math.Abs);
        var first = Array.FindIndex(clip, p => Math.Abs(p) > peak * SilenceRatio);
        if (first < 0)
        {
            return Array.Empty<float>();
        }

        var last = Array.FindLastIndex(clip, p => Math.Abs(p) > peak * SilenceRatio);
        var margin = sampleRate / 100;
        return clip[Math.Max(0, first - margin)..Math.Min(clip.Length, last + margin)];
    }

    /// <summary>
    /// How loud the voice is in each channel, so what replaces it comes from the same place. Only
    /// the loud parts count, as the pauses between the words say nothing about the voice.
    /// </summary>
    internal static float[] GetLevels(PcmBuffer buffer, PcmFormat format, int fromFrame, int frameCount)
    {
        var levels = new float[format.Channels];
        foreach (var channel in format.GetChannelGroups().SelectMany(p => p))
        {
            levels[channel] = GetActiveLevel(buffer.Samples, format.Channels, channel, format.SampleRate, fromFrame, frameCount);
        }

        return levels;
    }

    private static float GetActiveLevel(float[] samples, int channels, int channel, int sampleRate, int fromFrame, int frameCount)
    {
        var step = Math.Max(1, (int)(LevelFrameSeconds * sampleRate));
        var end = Math.Min(samples.Length / channels, fromFrame + frameCount);
        var energies = new List<double>();
        for (var from = Math.Max(0, fromFrame); from < end; from += step)
        {
            var to = Math.Min(end, from + step);
            double sum = 0;
            for (var i = from; i < to; i++)
            {
                var sample = samples[(i * channels) + channel];
                sum += sample * sample;
            }

            energies.Add(sum / (to - from));
        }

        if (energies.Count == 0)
        {
            return 0;
        }

        var threshold = energies.Max() / 100; // 20 dB below the loudest part
        return (float)Math.Sqrt(energies.Where(p => p >= threshold).Average());
    }

    private static void AddBeep(float[] samples, float[] gain, PcmFormat format, float[] levels)
    {
        var loudest = levels.Max();
        if (loudest <= 0)
        {
            foreach (var channel in format.GetVoiceChannels())
            {
                levels[channel] = MinBeepLevel;
            }

            loudest = MinBeepLevel;
        }

        // As loud as the voice, but neither inaudible nor painful.
        var scale = Math.Clamp(loudest, MinBeepLevel, MaxBeepLevel) / loudest * MathF.Sqrt(2);
        for (var i = 0; i < gain.Length; i++)
        {
            var value = (float)Math.Sin(2 * Math.PI * BeepHertz * i / format.SampleRate) * (1f - gain[i]) * scale;
            for (var channel = 0; channel < levels.Length; channel++)
            {
                samples[(i * levels.Length) + channel] += value * levels[channel];
            }
        }
    }

    private static void AddClip(float[] samples, float[] clip, int offset, PcmFormat format, float[] levels, float[]? originalGain)
    {
        var clipLevel = GetActiveLevel(clip, 1, 0, format.SampleRate, 0, clip.Length);
        if (clipLevel <= 0)
        {
            return;
        }

        if (levels.Max() <= 0)
        {
            foreach (var channel in format.GetVoiceChannels())
            {
                levels[channel] = clipLevel;
            }
        }

        var peak = clip.Max(Math.Abs) / clipLevel * levels.Max();
        var scale = (peak > 0.98f ? 0.98f / peak : 1f) / clipLevel;
        var length = Math.Min(clip.Length, samples.Length / levels.Length - offset);
        for (var i = 0; i < length; i++)
        {
            var sample = clip[i] * scale * (1f - (originalGain?[offset + i] ?? 0f));
            for (var channel = 0; channel < levels.Length; channel++)
            {
                samples[((offset + i) * levels.Length) + channel] += sample * levels[channel];
            }
        }
    }
}
