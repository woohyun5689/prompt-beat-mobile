// Run in the isolated Unity project; never changes the source music.
using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class MurekaChartValidation
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static readonly Type G = typeof(RhythmGamePrototype);
    static int checks;
    static object Get(object o, string field) => o.GetType().GetField(field, F).GetValue(o);
    static void Set(object o, string field, object value) => o.GetType().GetField(field, F).SetValue(o, value);
    static object Call(object o, string name, params object[] args) => G.GetMethod(name, F).Invoke(o, args);
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
    static object Difficulty(string name) => Enum.Parse(G.GetNestedType("RhythmDifficulty", F), name);
    static HashSet<int> Ids(IList notes) { var ids = new HashSet<int>(); foreach (object n in notes) ids.Add((int)Get(n, "SourceEventId")); return ids; }
    static string Signature(IList notes) { var s = new StringBuilder(); foreach (object n in notes) s.Append(Get(n, "HitSample")).Append(':').Append(Get(n, "Kind")).Append(':').Append(Get(n, "SourceEventId")).Append(';'); return s.ToString(); }

    public static void Run()
    {
        var root = new GameObject("Mureka chart validation");
        try
        {
            var game = root.AddComponent<RhythmGamePrototype>();
            foreach (string method in new[] { "Fixtures", "DifficultyChecks" })
                typeof(AudioOnlyChartValidation).GetMethod(method, F).Invoke(null, null);
            foreach (string method in new[] { "SpacingChecks", "RuntimeChecks" })
                typeof(AudioOnlyChartValidation).GetMethod(method, F).Invoke(null, new object[] { game });
            Call(game, "LoadSongTimingManifest");
            Call(game, "LoadLocalSongs");
            var localSongs = (IList)Get(game, "localSongs");
            Check(localSongs.Count == 10, "Catalog count changed");
            foreach (object entry in localSongs) Check(Array.IndexOf(Songs, (string)Get(entry, "Name")) >= 0, "Unexpected catalog song");
            var report = new StringBuilder("song,difficulty,notes,red,blue,swipes,firstSeconds,lastSeconds,minGapSeconds\n");
            string exportFolder = Path.GetFullPath("../mureka-sync/selected");
            Directory.CreateDirectory(exportFolder);
            foreach (string song in Songs)
            {
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/Music/" + song + ".mp3");
                Set(game, "currentSongClip", clip); Set(game, "generatedSongLabel", song); Set(game, "generatedSongProvider", "LOCAL");
                Set(game, "generatedSongLength", clip.length); Set(game, "currentSongAnalysis", null);
                Set(game, "manualLatencyOffsetMs", 35f);
                object timing = Call(game, "GetSongTimingOverride", song);
                string key = (string)Get(timing, "chartKey");
                Type dataType = G.GetNestedType("MurekaNoteChart", F);
                object data = JsonUtility.FromJson(Resources.Load<TextAsset>("MurekaCharts/" + key).text, dataType);
                Check((bool)Call(null, "ValidMurekaChart", data), "Invalid source " + song);
                var sources = new Dictionary<int, object>();
                foreach (object e in (IList)Get(data, "notes")) sources.Add((int)Get(e, "id"), e);
                HashSet<int> harderIds = null;
                int harderCount = int.MaxValue;
                foreach (string difficulty in new[] { "Hard", "Normal", "Easy" })
                {
                    Set(game, "selectedDifficulty", Difficulty(difficulty));
                    Call(game, "RebuildAudioOnlyChart");
                    var chart = (IList)Get(game, "chart");
                    Check(chart.Count > 30 && chart.Count < harderCount, "Missing difficulty progression: " + song + " " + difficulty);
                    var ids = Ids(chart);
                    Check(ids.Count == chart.Count && !ids.Contains(-1), "Not all notes are unique MIDI events");
                    if (harderIds != null) Check(ids.IsSubsetOf(harderIds), "Easier chart changed its anchors");
                    harderIds = ids; harderCount = chart.Count;
                    double minimum = double.PositiveInfinity;
                    int red = 0, swipes = 0;
                    var selected = new StringBuilder("id,sample,kind,stem,pitch,strength\n");
                    for (int i = 0; i < chart.Count; i++)
                    {
                        object note = chart[i], source = sources[(int)Get(note, "SourceEventId")];
                        long sample = (long)Get(note, "HitSample");
                        Check(sample == (long)Get(source, "sample"), "MIDI timing changed");
                        Check(sample >= 0 && sample < clip.samples, "Out of bounds note");
                        int kind = (int)Get(source, "kind");
                        int actual = Convert.ToInt32(Get(note, "Kind"));
                        Check(kind%2 == actual%2, "Instrument color changed");
                        if (actual%2 == 0) red++; if (actual >= 2) swipes++;
                        if (i > 0)
                        {
                            double gap = (sample - (long)Get(chart[i-1], "HitSample"))/(double)clip.frequency;
                            double required = (double)Call(null, "ReadableNoteGap", Get(chart[i-1], "Kind"), Get(note, "Kind"), Difficulty(difficulty));
                            Check(gap + 1e-9 >= required, "Notes overlap or leave insufficient recovery time");
                            minimum = Math.Min(minimum, gap);
                        }
                        selected.AppendLine(string.Join(",", Get(note, "SourceEventId"), sample, actual, Get(source, "stem"), Get(source, "pitch"), Get(source, "strength")));
                    }
                    File.WriteAllText(Path.Combine(exportFolder, key + "_" + difficulty + ".csv"), selected.ToString());
                    Check((float)Get(game, "manualLatencyOffsetMs") == 35f, "Chart import overwrote device calibration");
                    string signature = Signature(chart);
                    Call(game, "RebuildAudioOnlyChart");
                    Check(signature == Signature((IList)Get(game, "chart")), "Rebuild changed the chart");
                    report.AppendLine(string.Join(",", song, difficulty, chart.Count, red, chart.Count-red, swipes,
                        Get(chart[0], "PreciseTime"), Get(chart[chart.Count-1], "PreciseTime"), minimum));
                }
                // Restart uses exact sample-derived times without another correction.
                var visuals = new GameObject("MIDI replay notes"); Set(game, "notesRoot", visuals.transform);
                // Runtime destroys the previous synthesized hit clip with Destroy;
                // clean it explicitly in this Edit-mode fixture instead.
                var oldHit = (AudioClip)Get(game, "hitSoundClip");
                if (oldHit != null) UnityEngine.Object.DestroyImmediate(oldHit);
                Set(game, "hitSoundClip", null);
                Call(game, "RestartChart");
                IList played = (IList)Get(game, "notes"), expected = (IList)Get(game, "chart");
                Check(played.Count == expected.Count, "Replay lost notes");
                for (int i = 0; i < played.Count; i++)
                    Check(Math.Abs((double)Get(played[i], "HitSongTime") - (double)Get(expected[i], "PreciseTime")) < 1e-9, "Replay applied offset twice");
                UnityEngine.Object.DestroyImmediate(visuals); played.Clear();
                // A resampled clip must preserve time within half a target sample.
                var resampled = AudioClip.Create(song, (int)Math.Round(clip.samples*48000d/clip.frequency), 1, 48000, false);
                Set(game, "currentSongClip", resampled); Call(game, "RebuildAudioOnlyChart");
                foreach (object note in (IList)Get(game, "chart"))
                {
                    object source = sources[(int)Get(note, "SourceEventId")];
                    double sourceTime = (long)Get(source, "sample")/(double)(int)Get(data, "sampleRate");
                    Check(Math.Abs(sourceTime-(double)Get(note, "PreciseTime")) <= .5001/48000, "Resampling shifted MIDI timing");
                }
                Set(game, "generatedSongProvider", "MUREKA"); Set(game, "currentSongAnalysis", null);
                Call(game, "RebuildAudioOnlyChart");
                Check(((IList)Get(game, "chart")).Count == 0, "Generated song reused a local MIDI chart");
                Set(game, "generatedSongProvider", "LOCAL"); Set(game, "generatedSongLabel", "Unknown");
                Call(game, "RebuildAudioOnlyChart");
                Check(((IList)Get(game, "chart")).Count == 0, "Unknown song reused previous chart");
                Set(game, "generatedSongLabel", song);
                var wrongClip = AudioClip.Create(song, 48000, 1, 48000, false);
                Set(game, "currentSongClip", wrongClip); Call(game, "RebuildAudioOnlyChart");
                Check(((IList)Get(game, "chart")).Count == 0, "Mismatched audio reused MIDI");
                UnityEngine.Object.DestroyImmediate(wrongClip);
                Set(game, "currentSongClip", null); UnityEngine.Object.DestroyImmediate(resampled);
                Set(data, "sampleRate", 0); Check(!(bool)Call(null, "ValidMurekaChart", data), "Invalid sample rate accepted");
            }
            File.WriteAllText("../mureka-sync/game-chart-validation.csv", report.ToString());
            Debug.Log("MUREKA_CHART_VALIDATION_OK checks=" + checks + " songs=10 difficulties=30");
            UnityEngine.Object.DestroyImmediate(root);
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); UnityEngine.Object.DestroyImmediate(root); EditorApplication.Exit(1); }
    }
    public static readonly string[] Songs = { "검은 파도", "나쁜 예감", "네온 심장", "눈꽃 왈츠", "다도 명상", "달빛 탱고", "달의 정원", "불협화음", "안테나", "프롬프트 비트 메인곡" };
    [Serializable] public class ClipInfo { public string name; public string file; public int sampleRate; public int samples; }
    [Serializable] public class Manifest { public ClipInfo[] clips; }

    public static void ExportPcm()
    {
        try
        {
            string output = Path.GetFullPath("../mureka-sync/pcm");
            Directory.CreateDirectory(output);
            var clips = new ClipInfo[Songs.Length];
            var export = typeof(UnityNoteChartPcmExporter).GetMethod("ExportClipMonoFloat", BindingFlags.NonPublic | BindingFlags.Static);
            for (int i = 0; i < Songs.Length; i++)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/Music/" + Songs[i] + ".mp3");
                if (clip == null || !clip.LoadAudioData()) throw new Exception("Missing PCM: " + Songs[i]);
                string file = "clip_" + i + ".f32";
                export.Invoke(null, new object[] { clip, Path.Combine(output, file) });
                clips[i] = new ClipInfo { name = Songs[i], file = file, sampleRate = clip.frequency, samples = clip.samples };
                clip.UnloadAudioData();
            }
            File.WriteAllText(Path.Combine(output, "manifest.json"), JsonUtility.ToJson(new Manifest { clips = clips }, true));
            Debug.Log("MUREKA_PCM_EXPORT_OK: " + clips.Length);
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
