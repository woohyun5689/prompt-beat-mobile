// Capture the real scene in an isolated Unity editor, without altering the user's open editor.
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class MobileSevenCardPreview
{
    private const string Active = "PromptBeat.SevenCardPreview.Active";
    private const string Output = "PromptBeat.SevenCardPreview.Output";
    private static double readyAt;
    private static bool configured;
    private static bool requested;
    private static EditorWindow gameView;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static MobileSevenCardPreview()
    {
        if (SessionState.GetBool(Active, false)) EditorApplication.update += Tick;
    }

    public static void Run()
    {
        Type viewType = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
        gameView = EditorWindow.GetWindow(viewType);
        Type sizesType = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSizes");
        object sizes = typeof(ScriptableSingleton<>).MakeGenericType(sizesType)
            .GetProperty("instance", BindingFlags.Public | BindingFlags.Static).GetValue(null);
        object groupType = sizesType.GetProperty("currentGroupType", Instance).GetValue(sizes);
        object group = sizesType.GetMethod("GetGroup", Instance).Invoke(sizes, new[] { groupType });
        Type sizeType = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSize");
        Type modeType = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSizeType");
        object size = Activator.CreateInstance(sizeType, Instance, null,
            new[] { Enum.Parse(modeType, "FixedResolution"), (object)2376, 968, "Seven cards mobile QA" }, null);
        group.GetType().GetMethod("AddCustomSize", Instance).Invoke(group, new[] { size });
        int count = (int)group.GetType().GetMethod("GetTotalCount", Instance).Invoke(group, null);
        viewType.GetProperty("selectedSizeIndex", Instance).SetValue(gameView, count - 1);
        string output = Path.GetFullPath(Path.Combine(Application.dataPath,
            "../../mobile-layout/song-select-seven-cards-2376x968.png"));
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        if (File.Exists(output)) File.Delete(output);
        SessionState.SetString(Output, output);
        SessionState.SetBool(Active, true);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if (!configured)
            {
                var game = UnityEngine.Object.FindFirstObjectByType<RhythmGamePrototype>();
                if (game == null) return;
                Type type = typeof(RhythmGamePrototype);
                type.GetField("previewMobileInEditor", Instance).SetValue(game, true);
                type.GetField("songSelectionVisible", Instance).SetValue(game, true);
                type.GetField("songSelectIntroStartTime", Instance).SetValue(game, -100f);
                readyAt = EditorApplication.timeSinceStartup + 5f;
                configured = true;
            }
            if (EditorApplication.timeSinceStartup < readyAt) return;
            if (!requested)
            {
                ScreenCapture.CaptureScreenshot(SessionState.GetString(Output, ""));
                requested = true;
                Debug.Log("[Seven Card Preview] Capture requested " + Screen.width + "x" + Screen.height);
                readyAt = EditorApplication.timeSinceStartup + 2f;
                return;
            }
            string path = SessionState.GetString(Output, "");
            if (!File.Exists(path)) return;
            Debug.Log("[Seven Card Preview] SUCCESS: " + path);
            SessionState.SetBool(Active, false);
            EditorApplication.update -= Tick;
            EditorApplication.Exit(0);
        }
        catch (Exception exception)
        {
            SessionState.SetBool(Active, false);
            Debug.LogException(exception);
            EditorApplication.Exit(1);
        }
    }
}
