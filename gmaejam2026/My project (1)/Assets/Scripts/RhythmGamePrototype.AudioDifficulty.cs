using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class RhythmGamePrototype
{
    // Beat proximity classifies an existing attack; it never moves that attack.
    // 0 = main pulse, 1 = half-beat, 2 = finer or syncopated detail.
    private static int AudioRhythmLevel(SongAnalysis analysis, double time)
    {
        double period = analysis.BeatDuration;
        if (period <= 0 || !FiniteAudioValue(analysis.BeatDuration)) return 0;
        double start = analysis.BeatOffset;
        var beats = analysis.BeatTimes;
        if (beats.Count >= 2)
        {
            int lo = 0, hi = beats.Count - 1;
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) / 2;
                if (beats[mid] <= time) lo = mid; else hi = mid;
            }
            start = beats[lo];
            double measured = beats[lo + 1] - start;
            if (measured > 0) period = measured;
        }
        double beat = (time - start) / period;
        if (Math.Abs(beat - Math.Round(beat)) * period <= Math.Min(.06, period * .12) + .000001) return 0;
        if (Math.Abs(beat * 2 - Math.Round(beat * 2)) * period * .5 <= Math.Min(.055, period * .10) + .000001) return 1;
        return 2;
    }

    private static List<NoteSpec> SelectAudioDifficulty(List<NoteSpec> source, SongAnalysis analysis, RhythmDifficulty difficulty)
    {
        var result = new List<NoteSpec>();
        double lastLong = double.NegativeInfinity;
        foreach (NoteSpec note in source)
        {
            float strength = ReadableAttackStrength(analysis, note);
            int level = AudioRhythmLevel(analysis, note.PreciseTime);
            if (difficulty == RhythmDifficulty.Easy && (level != 0 || strength < .55f)) continue;
            if (difficulty == RhythmDifficulty.Normal && (strength < .38f || level == 2 && strength < .82f)) continue;
            if (difficulty == RhythmDifficulty.Hard && strength < .18f) continue;

            NoteKind kind = note.Kind;
            if (IsWheelNote(kind))
            {
                float threshold = difficulty == RhythmDifficulty.Easy ? .90f : difficulty == RhythmDifficulty.Normal ? .82f : .18f;
                double cooldown = difficulty == RhythmDifficulty.Easy ? 8 : difficulty == RhythmDifficulty.Normal ? 4 : 1.5;
                int maxLevel = difficulty == RhythmDifficulty.Easy ? 0 : difficulty == RhythmDifficulty.Normal ? 1 : 2;
                if (strength < threshold || level > maxLevel || note.PreciseTime - lastLong < cooldown)
                    kind = kind == NoteKind.GoodWheelUp ? NoteKind.GoodTap : NoteKind.BadTap;
                else lastLong = note.PreciseTime;
            }
            result.Add(new NoteSpec(note.HitSample, note.SampleRate, kind, note.LaneIndex, note.SourceEventId, note.SourceStrength));
        }
        return result;
    }

    private static List<NoteSpec> LimitAudioFastRuns(List<NoteSpec> source, SongAnalysis analysis, RhythmDifficulty difficulty)
    {
        int limit = difficulty == RhythmDifficulty.Hard ? 6 : difficulty == RhythmDifficulty.Normal ? 3 : 1;
        var result = new List<NoteSpec>();
        int run = 0, pulseRun = 0;
        foreach (NoteSpec note in source)
        {
            double gap = result.Count > 0 ? note.PreciseTime - result[result.Count - 1].PreciseTime : double.PositiveInfinity;
            // Easy teaches short groups of main pulses, with a breathing beat
            // after three consecutive pulses. Existing musical rests reset it.
            bool pulseContinues = gap <= analysis.BeatDuration * 1.45;
            if (difficulty == RhythmDifficulty.Easy && pulseContinues && pulseRun >= 3) continue;
            bool fast = gap < .42;
            if (fast && run >= limit) continue;
            run = fast ? run + 1 : 1;
            pulseRun = pulseContinues ? pulseRun + 1 : 1;
            result.Add(note);
        }
        return result;
    }

    private static List<NoteSpec> BuildAudioDifficultyStage(List<NoteSpec> source, SongAnalysis analysis, RhythmDifficulty difficulty)
    {
        var selected = SelectAudioDifficulty(source, analysis, difficulty);
        selected = SelectReadableAudioNotes(selected, analysis, difficulty);
        return LimitAudioFastRuns(selected, analysis, difficulty);
    }
}
