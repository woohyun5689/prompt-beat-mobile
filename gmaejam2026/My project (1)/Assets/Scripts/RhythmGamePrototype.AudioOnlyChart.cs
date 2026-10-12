using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class RhythmGamePrototype
{
    private void RebuildAudioOnlyChart()
    {
        chart.Clear();
        if (TryBuildMurekaChart(out List<NoteSpec> imported))
        {
            chart.AddRange(imported);
            generatedSongWarning = chart.Count == 0 ? "No playable MIDI events were found." : string.Empty;
            return;
        }
        if (currentSongAnalysis != null) generatedBpm = currentSongAnalysis.Bpm;
        if (currentSongClip != null)
            chart.AddRange(BuildReadableAudioChart(currentSongAnalysis, currentSongClip.frequency, currentSongClip.samples, selectedDifficulty));
        generatedSongWarning = chart.Count == 0 ? "No audible attacks were detected." : string.Empty;
    }

    // Raw audio candidates. Detection thresholds below reject
    // acoustic noise/classify sound shape; there are no gameplay quotas,
    // song/difficulty presets, beat snapping or patterns in this detector.
    // BuildReadableAudioChart then selects events with visible separation.
    private static List<NoteSpec> BuildAudioOnlyChart(SongAnalysis analysis, int sampleRate, long totalSamples)
    {
        var result = new List<NoteSpec>();
        if (!IsAnalysisUsable(analysis) || !FiniteAudioValue(analysis.EnvelopeRate)
            || sampleRate <= 0 || totalSamples <= 0) return result;
        int count = Math.Min(analysis.OnsetStrength.Length, analysis.EnergyEnvelope.Length);
        int radius = Math.Max(1, (int)Math.Round(analysis.EnvelopeRate * .12));
        for (int i = 0; i < count; i++)
        {
            float onset = AudioEnvelopeAt(analysis.OnsetStrength, i);
            float energy = AudioEnvelopeAt(analysis.EnergyEnvelope, i);
            if (onset < .10f || energy < .045f || onset <= AudioEnvelopeAt(analysis.OnsetStrength, i - 1)) continue;
            // Normalization can clip a peak into a plateau. Count it once at
            // its first frame, preserving the measured attack time.
            int plateauEnd = i;
            while (plateauEnd + 1 < count && AudioEnvelopeAt(analysis.OnsetStrength, plateauEnd + 1) == onset) plateauEnd++;
            if (plateauEnd + 1 < count && onset < AudioEnvelopeAt(analysis.OnsetStrength, plateauEnd + 1))
            { i = plateauEnd; continue; }

            double sum = 0, squares = 0;
            int neighbours = 0;
            for (int j = Math.Max(0, i - radius); j <= Math.Min(count - 1, plateauEnd + radius); j++)
            {
                if (j >= i && j <= plateauEnd) continue;
                float value = AudioEnvelopeAt(analysis.OnsetStrength, j);
                sum += value; squares += value * value; neighbours++;
            }
            double mean = neighbours == 0 ? 0 : sum / neighbours;
            double deviation = neighbours == 0 ? 0 : Math.Sqrt(Math.Max(0, squares / neighbours - mean * mean));
            int peak = i;
            i = plateauEnd;
            if (onset <= mean + deviation * .5) continue;
            long sample = (long)Math.Round(peak * (double)sampleRate / analysis.EnvelopeRate, MidpointRounding.AwayFromZero);
            if (sample >= totalSamples) break;
            if (result.Count > 0 && sample <= result[result.Count - 1].HitSample) continue;

            // Low-frequency energy maps to red; sharper transient energy to
            // blue. Neither color has a target share or same-color run cap.
            bool blue = AudioEnvelopeAt(analysis.AttackEnvelope, peak) > AudioEnvelopeAt(analysis.BassEnvelope, peak);
            bool sustainedAccent = IsAudioSustainedAccent(analysis, peak, onset, energy, count);
            NoteKind kind = blue ? (sustainedAccent ? NoteKind.GoodWheelUp : NoteKind.GoodTap)
                : (sustainedAccent ? NoteKind.BadWheelDown : NoteKind.BadTap);
            result.Add(new NoteSpec(sample, sampleRate, kind, SingleChartLaneIndex));
        }
        return result;
    }

    private static bool IsAudioSustainedAccent(SongAnalysis analysis, int peak, float onset, float energy, int count)
    {
        // Map a strong attack with an audible sustained tail to the existing
        // swipe-long input. It does not become a hold note, and no surrounding
        // notes are removed to make room for it.
        if (onset < .85f) return false;
        int first = peak + Math.Max(1, (int)Math.Ceiling(analysis.EnvelopeRate * .04));
        int last = peak + Math.Max(1, (int)Math.Ceiling(analysis.EnvelopeRate * .18));
        if (last >= count) return false;
        double tailEnergy = 0;
        for (int i = first; i <= last; i++)
        {
            if (AudioEnvelopeAt(analysis.OnsetStrength, i) >= onset * .5f) return false;
            tailEnergy += AudioEnvelopeAt(analysis.EnergyEnvelope, i);
        }
        return tailEnergy / (last - first + 1) >= energy * .75;
    }

    private static bool FiniteAudioValue(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static float AudioEnvelopeAt(float[] envelope, int index)
    {
        if (envelope == null || index < 0 || index >= envelope.Length || !FiniteAudioValue(envelope[index])) return 0;
        return Math.Max(0, envelope[index]);
    }
}
