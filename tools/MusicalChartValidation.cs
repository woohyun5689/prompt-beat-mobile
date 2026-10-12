// Run in the isolated Unity project: -executeMethod MusicalChartValidation.Run
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class MusicalChartValidation
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static readonly Type G = typeof(RhythmGamePrototype);
    static readonly Type S = G.GetNestedType("NoteSpec", F), K = G.GetNestedType("NoteKind", F), A = G.GetNestedType("SongAnalysis", F);
    static RhythmGamePrototype game;
    static object analysis;
    static int checks, charts, notes, longs, thirds, sixteenths;
    static readonly HashSet<string> BalancedCatalog = new HashSet<string>
    { "검은 파도", "나쁜 예감", "네온 심장", "눈꽃 왈츠", "다도 명상", "달빛 탱고", "달의 정원", "불협화음", "안테나", "프롬프트 비트 메인곡" };
    [Serializable] class Manifest { public Entry[] songs; }
    [Serializable] class Entry { public string name; public string chartKey; }
    static object Get(object o, string n) => o.GetType().GetField(n, F).GetValue(o);
    static void Put(object o, string n, object v) => o.GetType().GetField(n, F).SetValue(o, v);
    static void Check(bool v, string message) { if (!v) throw new Exception(message); checks++; }
    static double Time(object n) => (double)Get(n, "PreciseTime");
    static bool Long(object n) => Get(n, "Kind").ToString().Contains("Wheel");
    static IList NewList() => (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(S));
    static object Note(double t, string kind = "BadTap") => Activator.CreateInstance(S, new object[] { (long)Math.Round(t * 48000), 48000, Enum.Parse(K, kind), 1 });
    static IList Build(IList source, int difficulty)
    {
        Put(game, "selectedDifficulty", Enum.ToObject(G.GetNestedType("RhythmDifficulty", F), difficulty));
        return (IList)G.GetMethod("BuildTaikoChart", F).Invoke(game, new object[] { source });
    }
    static string Signature(IList list)
    {
        var s = new StringBuilder();
        foreach (object n in list) s.Append(Get(n, "HitSample")).Append(':').Append(Get(n, "Kind")).Append(';');
        return s.ToString();
    }
    static void Capture<T>(T value) { analysis = value; }
    static void Verify(IList source, IList result, int diff, string name)
    {
        double gap = diff == 0 ? .21 : diff == 1 ? .12 : .085;
        double lead = diff == 0 ? .40 : diff == 1 ? .30 : .24;
        double recovery = diff == 0 ? .55 : diff == 1 ? .42 : .34;
        Check(Signature(result) == Signature(Build(source, diff)), name + " nondeterministic");
        object profile = G.GetMethod("ResolveMusicalSongProfile", F).Invoke(game, new object[] { Get(game, "generatedSongLabel") });
        int burstLimit = profile == null ? (diff == 0 ? 3 : diff == 1 ? 5 : 7)
            : (int)Get(((Array)Get(profile, "difficulties")).GetValue(diff), "burstLimit");
        double lastLong = double.NegativeInfinity;
        int sameHandRun = 0, fastRun = 0;
        foreach (object n in result)
        {
            int i = result.IndexOf(n); double t = Time(n);
            Check(t >= Time(source[0]) - .0001 && t <= Time(source[source.Count - 1]) + .0001, name + " outside source");
            Check(i == 0 || t - Time(result[i - 1]) >= gap - .0001, name + " tap gap");
            fastRun = i > 0 && t - Time(result[i - 1]) < .23 ? fastRun + 1 : 1;
            Check(fastRun <= burstLimit, name + " exceeded song burst limit");
            sameHandRun = i > 0 && t - Time(result[i - 1]) < .23
                && Get(n, "Kind").ToString().StartsWith("Good") == Get(result[i - 1], "Kind").ToString().StartsWith("Good") ? sameHandRun + 1 : 1;
            Check(sameHandRun <= (diff == 2 ? 4 : 3), name + " unbounded one-hand burst");
            Check((int)Get(n, "SampleRate") > 0 && (long)Get(n, "HitSample") >= 0, name + " samples");
            if (Long(n))
            {
                longs++;
                Check(t - lastLong >= (diff == 0 ? 6 : diff == 1 ? 4 : 2.5) - .0001, name + " consecutive swipe burden");
                lastLong = t;
                Check(i == 0 || t - Time(result[i - 1]) >= lead - .0001, name + " swipe approach");
                Check(i + 1 == result.Count || Time(result[i + 1]) - t >= recovery - .0001, name + " swipe recovery");
            }
        }
        notes += result.Count; charts++;
    }
    static object Synthetic(float[] onset, float[] energy, float[] bass = null, float[] treble = null)
    {
        object a = Activator.CreateInstance(A);
        Put(a, "EnvelopeRate", 100f); Put(a, "OnsetStrength", onset); Put(a, "EnergyEnvelope", energy);
        Put(a, "BassEnvelope", bass); Put(a, "AttackEnvelope", treble);
        Put(a, "BeatOffset", 1f); Put(a, "BeatDuration", .6f); Put(a, "Bpm", 100f);
        IList beats = (IList)Get(a, "BeatTimes"); for (int i = 0; i < 20; i++) beats.Add(1f + .6f * i);
        Put(game, "currentSongAnalysis", a); Put(game, "generatedBpm", 100f); return a;
    }
    static float[] Constant(float value) { var a = new float[1400]; for (int i = 0; i < a.Length; i++) a[i] = value; return a; }
    static bool At(IList result, double t) { foreach (object n in result) if (Math.Abs(Time(n) - t) < .012) return true; return false; }
    static double BlueRatio(IList notes)
    {
        int blue = 0;
        foreach (object n in notes) if (Get(n, "Kind").ToString().StartsWith("Good")) blue++;
        return blue / (double)Math.Max(1, notes.Count);
    }
    static void Fixtures()
    {
        Put(game, "generatedSongLabel", "validation-unregistered-song");
        Check(G.GetMethod("ResolveMusicalSongProfile", F).Invoke(game, new object[] { "validation-unregistered-song" }) == null,
            "Unknown song inherited a profile");
        IList source = NewList(); for (int i = 0; i < 17; i++) source.Add(Note(1 + .6 * i));
        float[] onset = Constant(0f), energy = Constant(.8f);
        for (int i = 0; i < 17; i++) onset[100 + i * 60] = .8f;
        Synthetic(onset, energy, Constant(.9f), Constant(.2f));
        IList plain = Build(source, 2);
        Check(plain.Count == 17, "Plain pulse count " + plain.Count + " " + Signature(plain));
        Check(BlueRatio(plain) > .3 && BlueRatio(plain) < .51, "Bass phrase color balance");
        onset[130] = .95f; onset[115] = .9f; onset[145] = .9f;
        IList decorated = Build(source, 2);
        Check(At(decorated, 1.15) && At(decorated, 1.3), "Supported sixteenths absent");
        Check(Signature(plain) != Signature(decorated), "Changed audio did not change chart");
        Check(!At(Build(source, 0), 1.15), "Easy sixteenth");
        Synthetic(onset, energy, Constant(.1f), Constant(.95f));
        Check(BlueRatio(Build(source, 2)) > .3 && BlueRatio(Build(source, 2)) < .51, "Treble flooded blue notes");
        onset[115] = onset[130] = onset[145] = 0; onset[120] = onset[140] = .95f;
        IList triplet = Build(source, 2);
        Check(At(triplet, 1.2) && At(triplet, 1.4) && !At(triplet, 1.3), "Triplet evidence ignored");
        onset[120] = onset[140] = 0;
        for (int i = 300; i < 600; i++) energy[i] = onset[i] = 0;
        foreach (object n in Build(source, 2)) Check(Time(n) < 3 || Time(n) > 5.97, "Filled silent break");
        Synthetic(Constant(0), Constant(0));
        Check(Build(source, 2).Count == 0, "Silent audio fabricated notes");
        foreach (string song in BalancedCatalog)
        {
            Put(game, "generatedSongLabel", song);
            object profile = G.GetMethod("ResolveMusicalSongProfile", F).Invoke(game, new object[] { song });
            Check(profile != null, song + " missing profile");
            Check((string)Get(profile, "songName") == song, song + " wrong profile");
            Check(ReferenceEquals(profile, G.GetMethod("ResolveMusicalSongProfile", F).Invoke(game, new object[] { "  " + song + "  " })),
                song + " profile normalization");
            foreach (int d in new[] { 0, 1, 2 }) Check(Build(source, d).Count == 0, song + " profile filled silence");
        }
        float[] cleanPulses = Constant(0);
        for (int i = 0; i < 17; i++) cleanPulses[100 + i * 60] = .8f;
        Synthetic(cleanPulses, Constant(.8f));
        foreach (string song in BalancedCatalog)
        {
            Put(game, "generatedSongLabel", song);
            foreach (int d in new[] { 0, 1, 2 })
                foreach (object note in Build(source, d))
                    Check(Math.Abs((Time(note) - 1) / .6 - Math.Round((Time(note) - 1) / .6)) < .001,
                        song + " profile invented an unsupported subdivision");
        }
        Put(game, "generatedSongLabel", "validation-unregistered-song");
        Put(game, "currentSongAnalysis", null);
        foreach (int d in new[] { 0, 1, 2 }) Verify(source, Build(source, d), d, "fallback");
        IList one = NewList(); one.Add(Note(1.37)); Check(Build(one, 2).Count == 1, "Isolated fallback");
        IList sparse = NewList(); sparse.Add(Note(1)); sparse.Add(Note(20));
        Check(Build(sparse, 2).Count == 2, "Sparse fallback filled rest");
    }
    public static void Run() => RunInternal(false);
    public static void RunCatalog() => RunInternal(true);
    private static void RunInternal(bool catalogOnly)
    {
        try
        {
            game = new GameObject("Musical QA").AddComponent<RhythmGamePrototype>();
            Fixtures();
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(Application.dataPath, "Resources/Music/bpm_manifest.json")));
            var report = new StringBuilder("song,difficulty,source,notes,longs,averageNPS,bluePercent,mixedTriples,fastPairs\n");
            int songsChecked = 0;
            foreach (Entry entry in manifest.songs)
            {
                if (catalogOnly && !BalancedCatalog.Contains(entry.name)) continue;
                songsChecked++;
                string jsonPath = Path.Combine(Application.dataPath, "Resources/NoteCharts/" + entry.chartKey + ".json");
                object json = JsonUtility.FromJson(File.ReadAllText(jsonPath), G.GetNestedType("JsonSongNoteChart", F));
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/Music/" + entry.name + ".mp3");
                Check(clip != null, entry.name + " missing audio"); clip.LoadAudioData();
                analysis = null;
                Delegate callback = Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(A), typeof(MusicalChartValidation).GetMethod("Capture", F).MakeGenericMethod(A));
                var routine = (IEnumerator)G.GetMethod("AnalyzeSongRoutine", F).Invoke(game, new object[] { clip, callback });
                while (routine.MoveNext()) { }
                Check(analysis != null, entry.name + " no PCM analysis");
                G.GetMethod("ApplyJsonTimingToAnalysis", F).Invoke(null, new[] { json, analysis, (object)clip.frequency });
                Put(game, "currentSongAnalysis", analysis); Put(game, "generatedBpm", Get(json, "bpm"));
                Put(game, "generatedSongLabel", entry.name);
                object songProfile = G.GetMethod("ResolveMusicalSongProfile", F).Invoke(game, new object[] { entry.name });
                Check((songProfile != null) == BalancedCatalog.Contains(entry.name), entry.name + " profile coverage");
                if (songProfile != null) Check((string)Get(songProfile, "chartKey") == entry.chartKey, entry.name + " profile/chart mismatch");
                int previousCount = 0;
                double previousRatio = 0;
                foreach (object chart in (IEnumerable)Get(json, "charts"))
                {
                    string diff = (string)Get(chart, "difficulty"); int d = diff.ToLowerInvariant() == "easy" ? 0 : diff.ToLowerInvariant() == "normal" ? 1 : 2;
                    IList source = NewList(); int rate = (int)Get(json, "sampleRate");
                    foreach (object n in (IEnumerable)Get(chart, "notes")) source.Add(Activator.CreateInstance(S,
                        new object[] { (long)Get(n, "hitSample"), rate, Enum.Parse(K, (string)Get(n, "kind")), (int)Get(n, "laneIndex") }));
                    string original = Signature(source); IList result = Build(source, d); int before = longs;
                    if (songProfile != null)
                    {
                        // Ensure the selected song changes actual output, and
                        // a previous song/fallback cannot poison the selection.
                        Put(game, "generatedSongLabel", "validation-unregistered-song");
                        Check(Signature(Build(source, d)) != Signature(result), entry.name + "/" + diff + " profile did not affect chart");
                        Put(game, "generatedSongLabel", entry.name);
                        Check(Signature(Build(source, d)) == Signature(result), entry.name + " stale profile after switching songs");
                    }
                    Check(result.Count > 0, entry.name + " empty"); Verify(source, result, d, entry.name + "/" + diff);
                    Check(original == Signature(source), "Modified source");
                    Check(result.Count >= previousCount, entry.name + " inverted difficulty density"); previousCount = result.Count;
                    if (BalancedCatalog.Contains(entry.name))
                    {
                        double ratio = (longs - before) / (double)result.Count;
                        double target = d == 0 ? .03 : d == 1 ? .04 : .05;
                        Check(longs > before, entry.name + "/" + diff + " missing long notes");
                        Check(Math.Abs(ratio - target) <= .007, entry.name + "/" + diff + " long ratio " + ratio);
                        Check(ratio > previousRatio, entry.name + " inverted swipe difficulty"); previousRatio = ratio;
                    }
                    IList beats = (IList)Get(analysis, "BeatTimes"); int anchor = 0;
                    foreach (object n in result)
                    {
                        double time = Time(n); while (anchor + 1 < beats.Count && (float)beats[anchor + 1] < time - .0001) anchor++;
                        if (anchor + 1 >= beats.Count) continue;
                        double fraction = (time - (float)beats[anchor]) / ((float)beats[anchor + 1] - (float)beats[anchor]);
                        bool quarter = Math.Abs(fraction * 4 - Math.Round(fraction * 4)) < .003;
                        bool third = Math.Abs(fraction * 3 - Math.Round(fraction * 3)) < .003;
                        Check(quarter || third, "Off calibrated musical grid");
                        if (!quarter) thirds++;
                        if (quarter && Math.Abs(fraction * 2 - Math.Round(fraction * 2)) > .01) sixteenths++;
                    }
                    int blue = 0, mixed = 0, fast = 0;
                    for (int n = 0; n < result.Count; n++)
                    {
                        bool isBlue = Get(result[n], "Kind").ToString().StartsWith("Good");
                        if (isBlue) blue++;
                        if (n > 0 && Time(result[n]) - Time(result[n - 1]) < .23) fast++;
                        if (n > 1 && Time(result[n]) - Time(result[n - 2]) < .7)
                        {
                            bool previous = Get(result[n - 1], "Kind").ToString().StartsWith("Good");
                            bool earlier = Get(result[n - 2], "Kind").ToString().StartsWith("Good");
                            if (isBlue != previous || isBlue != earlier) mixed++;
                        }
                    }
                    if (BalancedCatalog.Contains(entry.name))
                    {
                        Check(blue / (double)result.Count >= .35 && blue / (double)result.Count <= .50, entry.name + " blue share");
                        if (d > 0) Check(mixed > result.Count * .25, entry.name + " lacks mixed drum figures");
                    }
                    report.Append(entry.name).Append(',').Append(diff).Append(',').Append(source.Count).Append(',').Append(result.Count)
                        .Append(',').Append(longs - before).Append(',').Append((result.Count / clip.length).ToString("F2")).Append(',').Append((100.0 * blue / result.Count).ToString("F2")).Append(',').Append(mixed).Append(',').Append(fast).Append('\n');
                }
                clip.UnloadAudioData(); Resources.UnloadAsset(clip);
                Debug.Log("[Music QA] " + entry.name + " complete");
            }
            Check(longs > 0 && sixteenths > 0, "Missing longs or supported subdivisions");
            File.WriteAllText(Path.Combine(Application.dataPath, catalogOnly ? "../catalog-musical-chart-report.csv" : "../musical-chart-report.csv"), report.ToString());
            Debug.Log($"[Music QA] SUCCESS {songsChecked} songs, {charts} charts, {checks} checks, {notes} notes, {longs} longs, {sixteenths} sixteenths, {thirds} triplets");
            EditorApplication.Exit(0);
        }
        catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
    }
}
