using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class RhythmGamePrototype
{
    private const float NoteHeadScale = 1.22f;
    private const float LongBodyScale = .94f;
    private const float NoteVisualClearance = .16f;

    private static Quaternion LongBodyRotation(NoteKind kind)
        => Quaternion.Euler(0, 0, kind == NoteKind.BadWheelDown ? -135f : -45f);

    private static List<NoteSpec> BuildReadableAudioChart(SongAnalysis analysis, int sampleRate, long totalSamples, RhythmDifficulty difficulty)
    {
        var notes = BuildAudioOnlyChart(analysis, sampleRate, totalSamples);
        return BuildReadableNoteChart(notes, analysis, difficulty);
    }

    private static List<NoteSpec> BuildReadableNoteChart(List<NoteSpec> notes, SongAnalysis analysis, RhythmDifficulty difficulty)
    {
        LoadUiSheetAssets();
        // Nested stages preserve musical anchors across difficulties. Easier
        // stages can omit attacks or simplify a swipe to a tap of the same color.
        notes = BuildAudioDifficultyStage(notes, analysis, RhythmDifficulty.Hard);
        if (difficulty != RhythmDifficulty.Hard)
            notes = BuildAudioDifficultyStage(notes, analysis, RhythmDifficulty.Normal);
        if (difficulty == RhythmDifficulty.Easy)
            notes = BuildAudioDifficultyStage(notes, analysis, RhythmDifficulty.Easy);
        return notes;
    }

    private static List<NoteSpec> SelectReadableAudioNotes(List<NoteSpec> source, SongAnalysis analysis, RhythmDifficulty difficulty)
    {
        var priority = new List<NoteSpec>(source);
        if (source.Count == 0) return priority;
        var gaps = new long[4, 4];
        for (int a = 0; a < 4; a++)
            for (int b = 0; b < 4; b++)
                // Ignore sub-millionth-sample floating error at exact boundaries
                // (e.g. 0.34 seconds); all real fractional samples still round up.
                gaps[a, b] = (long)Math.Ceiling(ReadableNoteGap((NoteKind)a, (NoteKind)b, difficulty) * source[0].SampleRate - 1e-7);
        priority.Sort((a, b) =>
        {
            int strength = ReadableMusicalPriority(analysis, b).CompareTo(ReadableMusicalPriority(analysis, a));
            if (strength != 0) return strength;
            int time = a.HitSample.CompareTo(b.HitSample);
            return time != 0 ? time : a.SourceEventId.CompareTo(b.SourceEventId);
        });
        var chosen = new List<NoteSpec>();
        foreach (NoteSpec note in priority)
        {
            int lo = 0, hi = chosen.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (chosen[mid].HitSample < note.HitSample) lo = mid + 1;
                else hi = mid;
            }
            if (lo > 0 && !ReadablePairFits(chosen[lo - 1], note, gaps)) continue;
            if (lo < chosen.Count && !ReadablePairFits(note, chosen[lo], gaps)) continue;
            chosen.Insert(lo, note);
        }
        return chosen;
    }

    private static float ReadableAttackStrength(SongAnalysis analysis, NoteSpec note)
    {
        if (note.SourceEventId >= 0) return note.SourceStrength;
        int frame = (int)Math.Round(note.PreciseTime * analysis.EnvelopeRate);
        return AudioEnvelopeAt(analysis.OnsetStrength, frame) * .8f + AudioEnvelopeAt(analysis.EnergyEnvelope, frame) * .2f;
    }

    private static float ReadableMusicalPriority(SongAnalysis analysis, NoteSpec note)
    {
        int level = AudioRhythmLevel(analysis, note.PreciseTime);
        return ReadableAttackStrength(analysis, note) + (level == 0 ? .5f : level == 1 ? .15f : 0);
    }

    private static bool ReadablePairFits(NoteSpec earlier, NoteSpec later, long[,] gaps)
    {
        // Round UP in the PCM timebase: rounding must never shorten clearance.
        return later.HitSample - earlier.HitSample >= gaps[(int)earlier.Kind, (int)later.Kind];
    }

    private static double ReadableNoteGap(NoteKind earlier, NoteKind later, RhythmDifficulty difficulty)
    {
        double floor = difficulty == RhythmDifficulty.Easy ? .45 : difficulty == RhythmDifficulty.Normal ? .34 : .24;
        Vector2 left = NoteHorizontalBounds(earlier), right = NoteHorizontalBounds(later);
        double visualGap = (left.y - right.x + NoteVisualClearance) / NoteSpeed;
        if (IsWheelNote(earlier)) floor = Math.Max(floor, difficulty == RhythmDifficulty.Easy ? .60 : difficulty == RhythmDifficulty.Normal ? .48 : .40);
        if (IsWheelNote(later)) floor = Math.Max(floor, difficulty == RhythmDifficulty.Easy ? .50 : difficulty == RhythmDifficulty.Normal ? .38 : .28);
        return Math.Max(floor, visualGap);
    }

    // Conservative X bounds of every possible sprite for this kind. Include
    // rotation, off-center long pivots, and the red glitch's moving pixels.
    private static Vector2 NoteHorizontalBounds(NoteKind kind)
    {
        bool red = kind == NoteKind.BadTap || kind == NoteKind.BadWheelDown;
        bool wheel = IsWheelNote(kind);
        Sprite[] sprites = wheel ? new[] { red ? redLongSprite : blueLongSprite } : red ? redTapSprites : blueTapSprites;
        float minimum = float.PositiveInfinity, maximum = float.NegativeInfinity;
        Quaternion rotation = wheel ? LongBodyRotation(kind) : Quaternion.identity;
        float scale = wheel ? LongBodyScale : NoteHeadScale;
        if (sprites != null)
            foreach (Sprite sprite in sprites)
            {
                if (sprite == null) continue;
                Bounds bounds = sprite.bounds;
                foreach (float x in new[] { bounds.min.x, bounds.max.x })
                    foreach (float y in new[] { bounds.min.y, bounds.max.y })
                    {
                        float transformed = (rotation * new Vector3(x * scale, y * scale, 0)).x;
                        minimum = Mathf.Min(minimum, transformed); maximum = Mathf.Max(maximum, transformed);
                    }
            }
        if (float.IsInfinity(minimum)) { minimum = -.8f; maximum = wheel ? 2.75f : .8f; }
        if (red)
        {
            minimum -= .30f; maximum += .30f;
            if (!wheel) { minimum = Mathf.Min(minimum, -1.16f); maximum = Mathf.Max(maximum, 1.16f); }
        }
        return new Vector2(minimum, maximum);
    }
}
