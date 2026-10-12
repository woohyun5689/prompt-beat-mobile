// Unity Editor validation only; does not create an APK.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class AudioOnlyChartValidation
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static readonly Type G = typeof(RhythmGamePrototype), A = G.GetNestedType("SongAnalysis", F);
    static readonly string[] Songs = { "검은 파도", "나쁜 예감", "네온 심장", "눈꽃 왈츠", "다도 명상", "달빛 탱고", "달의 정원", "불협화음", "안테나", "프롬프트 비트 메인곡" };
    static int checks;
    static object captured;
    static object Get(object o, string n) => o.GetType().GetField(n, F).GetValue(o);
    static void Put(object o, string n, object v) => o.GetType().GetField(n, F).SetValue(o, v);
    static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    static void Capture<T>(T value) { captured = value; }
    static IList Build(object analysis, int rate = 48000, long samples = 480000)
        => (IList)G.GetMethod("BuildAudioOnlyChart", F).Invoke(null, new object[] { analysis, rate, samples });
    static object Difficulty(string name) => Enum.Parse(G.GetNestedType("RhythmDifficulty", F), name);
    static IList Readable(object analysis, string difficulty, int rate = 48000, long samples = 480000)
        => (IList)G.GetMethod("BuildReadableAudioChart", F).Invoke(null, new object[] { analysis, rate, samples, Difficulty(difficulty) });
    static readonly Dictionary<string, Vector2> RenderedBounds = new Dictionary<string, Vector2>();
    static string EventKey(object note) => Get(note, "HitSample") + ":" + Get(note, "Kind").ToString().StartsWith("Good");
    static string Signature(IList notes)
    {
        var text = new StringBuilder();
        foreach (object note in notes) text.Append(Get(note, "HitSample")).Append(':').Append(Get(note, "Kind")).Append(';');
        return text.ToString();
    }
    static float[] Constant(float value) { var data = new float[1000]; for (int i = 0; i < data.Length; i++) data[i] = value; return data; }
    static object Analysis(float[] onset, float[] energy, float bass = .8f, float treble = .2f)
    {
        object analysis = Activator.CreateInstance(A);
        Put(analysis, "EnvelopeRate", 100f); Put(analysis, "OnsetStrength", onset); Put(analysis, "EnergyEnvelope", energy);
        Put(analysis, "BassEnvelope", Constant(bass)); Put(analysis, "AttackEnvelope", Constant(treble));
        Put(analysis, "Bpm", 120f); Put(analysis, "BeatDuration", .5f);
        return analysis;
    }
    static int CountLongs(IList notes)
    {
        int count = 0; foreach (object note in notes) if (Get(note, "Kind").ToString().Contains("Wheel")) count++; return count;
    }
    static void Fixtures()
    {
        Check(Build(null).Count == 0, "Missing audio fabricated notes");
        Check(Build(Analysis(Constant(0), Constant(0))).Count == 0, "Silence fabricated notes");
        float[] pulses = Constant(0);
        for (int i = 0; i < 20; i++) pulses[103 + 3 * i] = .7f;
        object analysis = Analysis(pulses, Constant(.8f));
        IList notes = Build(analysis);
        Check(notes.Count == 20, "Fast attacks were thinned");
        for (int i = 0; i < notes.Count; i++)
        {
            Check((long)Get(notes[i], "HitSample") == (103 + 3 * i) * 480L, "Attack was moved to a beat grid");
            Check(Get(notes[i], "Kind").ToString() == "BadTap", "Red run was capped or color share imposed");
        }
        Put(analysis, "BassEnvelope", Constant(.1f)); Put(analysis, "AttackEnvelope", Constant(.9f));
        foreach (object note in Build(analysis)) Check(Get(note, "Kind").ToString() == "GoodTap", "Blue share was capped");
        Check(CountLongs(notes) == 0, "Forced minimum long quota");

        pulses = Constant(0);
        for (int i = 0; i < 10; i++) pulses[100 + 30 * i] = .95f;
        analysis = Analysis(pulses, Constant(.8f));
        notes = Build(analysis);
        Check(notes.Count == 10 && CountLongs(notes) == 10, "Long quota, cooldown or clearance removed acoustic events");
        float[] shortEnergy = Constant(0);
        for (int i = 0; i < 10; i++) shortEnergy[100 + 30 * i] = .8f;
        Check(CountLongs(Build(Analysis(pulses, shortEnergy))) == 0, "Short attacks became sustained accents");

        pulses = Constant(0); pulses[137] = pulses[138] = pulses[139] = 1f;
        notes = Build(Analysis(pulses, Constant(.8f)));
        Check(notes.Count == 1 && (long)Get(notes[0], "HitSample") == 137 * 480L, "Clipped peak duplicate or shifted");
        pulses[137] = pulses[138] = pulses[139] = 0;
        pulses[0] = pulses[999] = .7f;
        notes = Build(Analysis(pulses, Constant(.8f)));
        Check(notes.Count == 2, "Audio boundaries lost events");
        Check(Build(Analysis(pulses, Constant(.8f)), 48000, 1000).Count == 1, "Out-of-clip event");
        pulses[0] = float.NaN; pulses[999] = float.PositiveInfinity;
        Check(Build(Analysis(pulses, Constant(.8f))).Count == 0, "Invalid audio values became notes");
        analysis = Analysis(Constant(0), Constant(.8f)); Put(analysis, "EnvelopeRate", 0f);
        Check(Build(analysis).Count == 0, "Invalid envelope rate");
    }
    static void RuntimeChecks(RhythmGamePrototype game)
    {
        G.GetMethod("LoadSongTimingManifest", F).Invoke(game, null);
        var resources = (IList)Get(game, "resourceSongNames");
        foreach (string song in Songs) Check(resources.Contains(song), song + " missing from packaged catalog");
        G.GetMethod("LoadLocalSongs", F).Invoke(game, null);
        var catalog = (IList)Get(game, "localSongs");
        Check(catalog.Count == 10, "Catalog changed after removing saved-chart loading");
        foreach (object entry in catalog) Check(Array.IndexOf(Songs, (string)Get(entry, "Name")) >= 0, "Unexpected catalog song");

        var clip = AudioClip.Create("Audio-only lifecycle fixture", 480000, 1, 48000, false);
        float[] pulses = Constant(0);
        for (int i = 0; i < 20; i++) pulses[103 + i * 3] = .7f;
        Put(game, "currentSongClip", clip); Put(game, "generatedSongLength", 10f);
        Put(game, "currentSongAnalysis", Analysis(pulses, Constant(.8f)));
        Put(game, "selectedDifficulty", Difficulty("Normal"));
        IList expected = Readable(Get(game, "currentSongAnalysis"), "Normal");
        Put(game, "previewMobileInEditor", true);
        var root = new GameObject("Audio-only fixture notes"); Put(game, "notesRoot", root.transform);
        G.GetMethod("RebuildAudioOnlyChart", F).Invoke(game, null);
        G.GetMethod("RestartChart", F).Invoke(game, null);
        var rendered = (IList)Get(game, "notes");
        Check(rendered.Count == expected.Count && rendered.Count < 20, "Restart did not use readable selection");
        for (int i = 0; i < rendered.Count; i++)
        {
            Check(Math.Abs((double)Get(rendered[i], "HitSongTime") - (double)Get(expected[i], "PreciseTime")) < .000001, "Restart shifted acoustic timing");
            Check(Get(rendered[i], "Kind").ToString() == "BadTap", "Restart rebalanced colors");
        }
        // Destroy test visuals explicitly because this test runs in Edit mode.
        UnityEngine.Object.DestroyImmediate(root); rendered.Clear();
        Put(game, "currentSongAnalysis", null);
        G.GetMethod("RebuildAudioOnlyChart", F).Invoke(game, null);
        G.GetMethod("RestartChart", F).Invoke(game, null);
        Check(((IList)Get(game, "chart")).Count == 0 && (float)Get(game, "chartDuration") == 10f, "Empty audio injected fallback or lost duration");
        Put(game, "songSelectionVisible", false); Put(game, "isLoadingLocalSong", true);
        Put(game, "songStartDspTime", AudioSettings.dspTime - 20);
        G.GetMethod("UpdateNotes", F).Invoke(game, null);
        Check(!(bool)Get(game, "chartFinished"), "Loading an empty chart prematurely showed results");
        Put(game, "isLoadingLocalSong", false);
        G.GetMethod("UpdateNotes", F).Invoke(game, null);
        Check((bool)Get(game, "chartFinished") && (bool)Get(game, "resultScreenVisible"), "Empty audio never completed");
        var camera = (Camera)Get(game, "resultCharacterCamera");
        if (camera != null) camera.targetTexture = null;
        var texture = (RenderTexture)Get(game, "resultCharacterTexture");
        if (texture != null) { texture.Release(); UnityEngine.Object.DestroyImmediate(texture); }
        var resultRoot = (GameObject)Get(game, "resultCharacterRoot");
        if (resultRoot != null) UnityEngine.Object.DestroyImmediate(resultRoot);
        Put(game, "resultCharacterTexture", null); Put(game, "resultCharacterRoot", null);
        Put(game, "resultCharacter", null); Put(game, "resultCharacterCamera", null);
        Put(game, "currentSongClip", null); UnityEngine.Object.DestroyImmediate(clip);
    }
    static void SpacingChecks(RhythmGamePrototype game)
    {
        G.GetMethod("LoadUiSheetAssets", F).Invoke(null, null);
        var root = new GameObject("Spacing visual measurements");
        Put(game, "notesRoot", root.transform); Put(game, "previewMobileInEditor", true);
        Type kindType = G.GetNestedType("NoteKind", F);
        foreach (string kind in Enum.GetNames(kindType))
        {
            G.GetMethod("CreateNote", F).Invoke(game, new object[] { Enum.Parse(kindType, kind), 1, 1d, false });
            var spawned = (IList)Get(game, "notes");
            var visual = (GameObject)Get(spawned[spawned.Count - 1], "Root");
            visual.SetActive(true); visual.transform.position = Vector3.zero;
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            foreach (SpriteRenderer renderer in visual.GetComponentsInChildren<SpriteRenderer>())
            {
                if (renderer.sprite == null) continue;
                left = Math.Min(left, renderer.bounds.min.x); right = Math.Max(right, renderer.bounds.max.x);
            }
            Check(!float.IsInfinity(left), kind + " visual missing");
            RenderedBounds[kind] = new Vector2(left, right);
        }
        foreach (string difficulty in new[] { "Easy", "Normal", "Hard" })
            foreach (string earlier in Enum.GetNames(kindType))
                foreach (string later in Enum.GetNames(kindType))
                {
                    double gap = (double)G.GetMethod("ReadableNoteGap", F).Invoke(null,
                        new object[] { Enum.Parse(kindType, earlier), Enum.Parse(kindType, later), Difficulty(difficulty) });
                    Check(gap * 7.9375 + RenderedBounds[later].x - RenderedBounds[earlier].y >= .1599,
                        difficulty + " " + earlier + "/" + later + " rendered sprites overlap");
                }
        UnityEngine.Object.DestroyImmediate(root); ((IList)Get(game, "notes")).Clear();
        float[] pulses = Constant(0); pulses[100] = .35f; pulses[106] = 1f; pulses[200] = .7f;
        object analysis = Analysis(pulses, Constant(.8f));
        IList picked = Readable(analysis, "Normal");
        bool strong = false, weak = false;
        foreach (object note in picked) { strong |= (long)Get(note, "HitSample") == 106 * 480L; weak |= (long)Get(note, "HitSample") == 100 * 480L; }
        Check(strong && !weak, "Nearby weak attack displaced the stronger one");
        Check(Readable(null, "Normal").Count == 0, "Readable chart fabricated audio");
        foreach (string difficulty in new[] { "Easy", "Normal", "Hard" })
        {
            int frames = difficulty == "Easy" ? 45 : difficulty == "Normal" ? 34 : 24;
            pulses = Constant(0); pulses[100] = pulses[100 + frames] = .7f;
            analysis = Analysis(pulses, Constant(.8f), .1f, .9f);
            foreach (int rate in new[] { 44100, 48000 })
            {
                IList raw = Build(analysis, rate, rate * 10L);
                IList spaced = (IList)G.GetMethod("SelectReadableAudioNotes", F).Invoke(null, new object[] { raw, analysis, Difficulty(difficulty) });
                Check(spaced.Count == 2, difficulty + " exact gap boundary rejected");
            }
        }
    }
    static void DifficultyChecks()
    {
        float[] pulses = Constant(0);
        for (int beat = 1; beat <= 8; beat++)
            for (int quarter = 0; quarter < 4; quarter++) pulses[beat * 100 + quarter * 25] = .7f;
        object analysis = Analysis(pulses, Constant(.8f), .1f, .9f);
        Put(analysis, "BeatDuration", 1f); Put(analysis, "Bpm", 60f);
        IList easy = Readable(analysis, "Easy"), normal = Readable(analysis, "Normal"), hard = Readable(analysis, "Hard");
        Check(easy.Count < normal.Count && normal.Count < hard.Count, "Difficulty did not change musical detail");
        foreach (object note in easy)
            Check(Math.Abs((double)Get(note, "PreciseTime") - Math.Round((double)Get(note, "PreciseTime"))) < .001, "Easy retained subdivision");
        bool normalOffbeat = false, hardDetail = false;
        foreach (object note in normal) normalOffbeat |= Math.Abs((double)Get(note, "PreciseTime") % 1 - .5) < .001;
        foreach (object note in hard) hardDetail |= Math.Abs((double)Get(note, "PreciseTime") % .5 - .25) < .001;
        Check(normalOffbeat && hardDetail, "Normal/Hard subdivisions absent");
        // BPM affects classification, not timing. Actual attacks stay in place.
        Put(analysis, "BeatOffset", .25f);
        Check(Signature(Readable(analysis, "Easy")) != Signature(easy), "Easy ignores musical phase");

        pulses = Constant(0);
        for (int i = 1; i <= 9; i++) pulses[i * 100] = .95f;
        analysis = Analysis(pulses, Constant(.8f), .1f, .9f); Put(analysis, "BeatDuration", 1f);
        easy = Readable(analysis, "Easy"); normal = Readable(analysis, "Normal"); hard = Readable(analysis, "Hard");
        Check(CountLongs(easy) < CountLongs(normal) && CountLongs(normal) < CountLongs(hard), "Swipe burden does not increase by difficulty");
    }
    public static void RunCatalog()
    {
        try
        {
            Fixtures();
            var game = new GameObject("Audio-only chart QA").AddComponent<RhythmGamePrototype>();
            SpacingChecks(game);
            DifficultyChecks();
            RuntimeChecks(game);
            var report = new StringBuilder("song,difficulty,rawNotes,notes,redPercent,bluePercent,longs,averageNPS,minimumGapSeconds,mainPulses,halfBeats,fineDetails,maxFastRun\n");
            foreach (string song in Songs)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/Music/" + song + ".mp3");
                Check(clip != null, song + " missing audio"); clip.LoadAudioData();
                captured = null;
                Delegate callback = Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(A), typeof(AudioOnlyChartValidation).GetMethod("Capture", F).MakeGenericMethod(A));
                var routine = (IEnumerator)G.GetMethod("AnalyzeSongRoutine", F).Invoke(game, new object[] { clip, callback });
                while (routine.MoveNext()) { }
                Check(captured != null, song + " analysis failed");
                G.GetMethod("ApplySongTimingOverride", F).Invoke(game, new object[] { song, captured, clip.length });
                IList expected = Build(captured, clip.frequency, clip.samples);
                string signature = Signature(expected);
                Check(expected.Count > 0, song + " empty chart");
                Check(signature == Signature(Build(captured, clip.frequency, clip.samples)), song + " nondeterministic");
                var rawEvents = new HashSet<string>();
                var rawLongs = new HashSet<long>();
                foreach (object note in expected)
                {
                    rawEvents.Add(EventKey(note));
                    if (Get(note, "Kind").ToString().Contains("Wheel")) rawLongs.Add((long)Get(note, "HitSample"));
                }
                var previousEvents = new HashSet<string>();
                int previousCount = 0, previousLongs = 0;
                // The actual rebuild path must match the pure detector for all
                // difficulties and must clear previous song notes.
                Put(game, "currentSongClip", clip); Put(game, "currentSongAnalysis", captured);
                foreach (string difficulty in new[] { "Easy", "Normal", "Hard" })
                {
                    Put(game, "generatedSongLabel", difficulty == "Normal" ? "unknown song" : song);
                    Put(game, "selectedDifficulty", Difficulty(difficulty));
                    G.GetMethod("RebuildAudioOnlyChart", F).Invoke(game, null);
                    IList chart = (IList)Get(game, "chart");
                    Check(Signature(chart) == Signature(Readable(captured, difficulty, clip.frequency, clip.samples)), song + " stale chart after difficulty switch");
                    Check(chart.Count > 0 && chart.Count < expected.Count, song + " no readable filtering");
                    var currentEvents = new HashSet<string>();
                    int blue = 0; double minimumGap = double.PositiveInfinity; long previous = -1;
                    string previousKind = null;
                    int[] levels = new int[3]; int fastRun = 0, maxFastRun = 0, pulseRun = 0;
                    double lastLong = double.NegativeInfinity;
                    foreach (object note in chart)
                    {
                        long sample = (long)Get(note, "HitSample");
                        Check(sample > previous && sample < clip.samples, song + " invalid sample ordering/bounds");
                        Check((int)Get(note, "SampleRate") == clip.frequency, song + " wrong sample rate");
                        string kind = Get(note, "Kind").ToString(), key = EventKey(note);
                        Check(rawEvents.Contains(key), song + " moved/recolored an audio event"); currentEvents.Add(key);
                        int level = (int)G.GetMethod("AudioRhythmLevel", F).Invoke(null, new object[] { captured, Get(note, "PreciseTime") }); levels[level]++;
                        if (difficulty == "Easy") Check(level == 0, song + " Easy retained detail");
                        double time = (double)Get(note, "PreciseTime");
                        if (kind.Contains("Wheel"))
                        {
                            Check(rawLongs.Contains(sample), song + " invented long note");
                            Check(time - lastLong >= (difficulty == "Easy" ? 8 : difficulty == "Normal" ? 4 : 1.5) - .000001, song + " swipe cooldown");
                            lastLong = time;
                        }
                        fastRun = previous >= 0 && (sample - previous) / (double)clip.frequency < .42 ? fastRun + 1 : 1;
                        maxFastRun = Math.Max(maxFastRun, fastRun);
                        pulseRun = previous >= 0 && (sample - previous) / (double)clip.frequency <= (float)Get(captured, "BeatDuration") * 1.45 ? pulseRun + 1 : 1;
                        if (difficulty == "Easy") Check(pulseRun <= 3, song + " Easy has no breathing beat");
                        if (previous >= 0)
                        {
                            double gap = (sample - previous) / (double)clip.frequency;
                            minimumGap = Math.Min(minimumGap, gap);
                            Check(gap >= (difficulty == "Easy" ? .45 : difficulty == "Normal" ? .34 : .24) - .000001, song + " minimum difficulty gap");
                            Check(gap * 7.9375 + RenderedBounds[kind].x - RenderedBounds[previousKind].y >= .1599, song + " visible overlap");
                        }
                        if (Get(note, "Kind").ToString().StartsWith("Good")) blue++;
                        previous = sample; previousKind = kind;
                    }
                    Check(previousEvents.IsSubsetOf(currentEvents), song + " inverted difficulty selection"); previousEvents = currentEvents;
                    Check(chart.Count > previousCount, song + " equal/inverted difficulty note count"); previousCount = chart.Count;
                    Check(CountLongs(chart) >= previousLongs, song + " inverted long difficulty"); previousLongs = CountLongs(chart);
                    Check(maxFastRun <= (difficulty == "Easy" ? 1 : difficulty == "Normal" ? 3 : 6), song + " oversized difficulty burst");
                    double bluePercent = 100.0 * blue / chart.Count;
                    report.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4:F2},{5:F2},{6},{7:F2},{8:F4},{9},{10},{11},{12}\n", song, difficulty,
                        expected.Count, chart.Count, 100 - bluePercent, bluePercent, CountLongs(chart), chart.Count / (double)clip.length, minimumGap, levels[0], levels[1], levels[2], maxFastRun);
                }
                Debug.Log("[Audio-only QA] " + song + ": difficulty charts verified from " + expected.Count + " raw candidates");
                clip.UnloadAudioData(); Resources.UnloadAsset(clip);
            }
            Put(game, "currentSongAnalysis", null);
            G.GetMethod("RebuildAudioOnlyChart", F).Invoke(game, null);
            Check(((IList)Get(game, "chart")).Count == 0, "Analysis failure left previous chart or invented a fallback");
            File.WriteAllText(Path.Combine(Application.dataPath, "../difficulty-audio-chart-report.csv"), report.ToString());
            Debug.Log("[Audio-only QA] SUCCESS 10 songs / 30 charts, " + checks + " checks");
            EditorApplication.Exit(0);
        }
        catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
    }
}
