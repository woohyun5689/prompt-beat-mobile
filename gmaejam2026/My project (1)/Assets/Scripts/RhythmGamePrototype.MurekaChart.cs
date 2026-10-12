using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class RhythmGamePrototype
{
    [Serializable]
    private sealed class MurekaNoteChart
    {
        public int version;
        public string songName;
        public string chartKey;
        public int sampleRate;
        public long clipSamples;
        public int pcmOffsetSamples;
        public float bpm;
        public long[] beatSamples;
        public MurekaNoteEvent[] notes;
    }

    [Serializable]
    private sealed class MurekaNoteEvent
    {
        public int id;
        public long sample;
        public long endSample;
        public int kind;
        public float strength;
        public string stem;
        public int pitch;
        public int velocity;
    }

    private static readonly Dictionary<string, MurekaNoteChart> murekaChartCache = new Dictionary<string, MurekaNoteChart>();

    private bool TryBuildMurekaChart(out List<NoteSpec> imported)
    {
        imported = null;
        // A newly generated song can reuse a title; only registered local audio
        // may select these exports. Never carry a previous song's chart forward.
        if (currentSongClip == null || generatedSongProvider != "LOCAL") return false;
        SongTimingOverride timing = GetSongTimingOverride(generatedSongLabel);
        if (timing == null || string.IsNullOrEmpty(timing.chartKey)) return false;
        if (!murekaChartCache.TryGetValue(timing.chartKey, out MurekaNoteChart data))
        {
            TextAsset asset = Resources.Load<TextAsset>("MurekaCharts/" + timing.chartKey);
            if (asset == null) return false;
            try { data = JsonUtility.FromJson<MurekaNoteChart>(asset.text); }
            catch (ArgumentException) { return false; }
            finally { Resources.UnloadAsset(asset); }
            if (!ValidMurekaChart(data)) return false;
            murekaChartCache[timing.chartKey] = data;
        }
        if (data.songName != generatedSongLabel || data.chartKey != timing.chartKey
            || Math.Abs(data.clipSamples / (double)data.sampleRate
                - currentSongClip.samples / (double)currentSongClip.frequency) > .005)
        {
            Debug.LogWarning("Mureka MIDI does not match the loaded audio: " + generatedSongLabel);
            return false;
        }

        // Clone analysis so cached waveform analysis is not changed by imported
        // tempo maps. The same MIDI beat clock serves difficulty and metronome.
        SongAnalysis previous = currentSongAnalysis;
        var analysis = new SongAnalysis
        {
            Bpm = data.bpm, BeatDuration = 60f / data.bpm, UsesTimingOverride = true,
            EnvelopeRate = previous != null ? previous.EnvelopeRate : 100f,
            OnsetStrength = previous != null ? previous.OnsetStrength : null,
            EnergyEnvelope = previous != null ? previous.EnergyEnvelope : null,
            BassEnvelope = previous != null ? previous.BassEnvelope : null,
            AttackEnvelope = previous != null ? previous.AttackEnvelope : null
        };
        foreach (long beat in data.beatSamples) analysis.BeatTimes.Add((float)(beat / (double)data.sampleRate));
        analysis.BeatOffset = analysis.BeatTimes[0];
        var candidates = new List<NoteSpec>(data.notes.Length);
        foreach (MurekaNoteEvent note in data.notes)
        {
            // The decoder correction is already baked into sample. Rescale
            // once for the playing clip; never add a BPM or device offset here.
            long sample = (long)Math.Round(note.sample * (double)currentSongClip.frequency / data.sampleRate, MidpointRounding.AwayFromZero);
            if (sample < 0 || sample >= currentSongClip.samples) continue;
            candidates.Add(new NoteSpec(sample, currentSongClip.frequency, (NoteKind)note.kind,
                SingleChartLaneIndex, note.id, note.strength));
        }
        candidates.Sort((a, b) => a.HitSample != b.HitSample ? a.HitSample.CompareTo(b.HitSample) : a.SourceEventId.CompareTo(b.SourceEventId));
        imported = BuildReadableNoteChart(candidates, analysis, selectedDifficulty);
        currentSongAnalysis = analysis;
        generatedBpm = analysis.Bpm;
        return true;
    }

    private static bool ValidMurekaChart(MurekaNoteChart data)
    {
        if (data == null || data.version != 1 || data.sampleRate <= 0 || data.clipSamples <= 0
            || !FiniteAudioValue(data.bpm) || data.bpm < 30 || data.bpm > 300
            || data.beatSamples == null || data.beatSamples.Length < 2 || data.notes == null) return false;
        long previous = -1;
        foreach (long beat in data.beatSamples)
        {
            if (beat <= previous || beat >= data.clipSamples) return false;
            previous = beat;
        }
        var ids = new HashSet<int>();
        foreach (MurekaNoteEvent note in data.notes)
            if (note == null || note.id < 0 || !ids.Add(note.id) || note.sample < 0 || note.sample >= data.clipSamples
                || note.endSample < note.sample || note.endSample > data.clipSamples
                || note.kind < 0 || note.kind > 3 || !FiniteAudioValue(note.strength) || note.strength < 0 || note.strength > 1) return false;
        return true;
    }
}
