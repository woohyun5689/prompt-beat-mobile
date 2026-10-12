using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class SettingsScreenCapture
{
    const string Active = "PromptBeat.SettingsQA.Active";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(1920,1080),
        new Vector2Int(2376,968), new Vector2Int(1080,1080), new Vector2Int(1280,720) };
    static readonly string[] Names = { "song-settings-button", "settings-1920x1080", "settings-wide-safe-area", "settings-square", "settings-desktop" };
    static int profile, phase;
    static double started, ready;
    static string path;
    static RhythmGamePrototype game;
    static SettingsScreenCapture() { if (SessionState.GetBool(Active,false)) EditorApplication.update += Tick; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Preview() { if (SessionState.GetBool(Active,false)) MobileScreenLayout.PreviewInEditor = true; }
    static object Call(string name, params object[] args) => typeof(RhythmGamePrototype).GetMethod(name, Flags).Invoke(game,args);
    static object Get(string name) => typeof(RhythmGamePrototype).GetField(name,Flags).GetValue(game);
    static void Set(string name, object value) => typeof(RhythmGamePrototype).GetField(name,Flags).SetValue(game,value);
    static void SetSize(Vector2Int size) => typeof(MobileAllScenePreview).GetMethod("SetSize",BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,new object[] { size });
    static void Check(bool value, string message) { if (!value) throw new Exception(message); Debug.Log("[Settings Capture PASS] " + message); }
    public static void Run()
    {
        SettingsValidation.Run();
        MobileSongSwipeValidation.Validate();
        SessionState.SetBool(Active,true);
        SetSize(Sizes[0]);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }
    static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if (started == 0) started = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup - started > 240) throw new Exception("Settings capture timed out");
            if (EditorApplication.timeSinceStartup < ready) return;
            if (phase == 0)
            {
                Preview(); SetSize(Sizes[0]);
                SceneManager.LoadScene("SampleScene"); phase = 1; ready = EditorApplication.timeSinceStartup + 3; return;
            }
            if (phase == 1)
            {
                game = UnityEngine.Object.FindFirstObjectByType<RhythmGamePrototype>();
                if (game == null) return;
                Set("songSelectionVisible",true); Set("isLoadingScreenVisible",false);
                Set("songSelectIntroStartTime",Time.unscaledTime - 10f);
                Set("previewMobileInEditor",profile != 4);
                MobileScreenLayout.PreviewInEditor = profile != 4;
                Vector2Int size = Sizes[profile]; SetSize(size);
                MobileScreenLayout.PreviewSafeArea = profile == 2 ? new Rect(96,24,size.x-96,size.y-48) : new Rect(0,0,size.x,size.y);
                phase = 2; ready = EditorApplication.timeSinceStartup + 1; return;
            }
            if (phase == 2)
            {
                if (Screen.width != Sizes[profile].x || Screen.height != Sizes[profile].y)
                { SetSize(Sizes[profile]); ready = EditorApplication.timeSinceStartup + 0.5; return; }
                Call("UpdateMobileLayout");
                Rect content = (Rect)Get("mobileContentGuiRect");
                Rect button = (Rect)Call("GetSettingsButtonRect");
                Check(button.xMin >= 0 && button.yMin >= 0 && button.xMax <= content.width && button.yMax <= content.height,
                    "Settings entry fits safe area at " + Screen.width + "x" + Screen.height);
                if (profile == 0) Call("CloseSettings");
                else if (profile == 1)
                {
                    Vector2 point = button.center + content.position;
                    point.y = Screen.height - point.y;
                    Call("HandleMobilePress",991,point,UnityEngine.InputSystem.LowLevel.InputState.currentTime);
                    Call("HandleMobileRelease",991,point,UnityEngine.InputSystem.LowLevel.InputState.currentTime,false);
                }
                else Call("OpenSettings");
                phase = 3; ready = EditorApplication.timeSinceStartup + 0.6; return;
            }
            if (phase == 3)
            {
                if (profile > 0)
                {
                    Check((bool)Get("settingsVisible"), "Tapping the gear opens the modal");
                    Rect panel = (Rect)Call("GetSettingsPanelRect");
                    Rect content = (Rect)Get("mobileContentGuiRect");
                    Check(panel.xMin >= 0 && panel.yMin >= 0 && panel.xMax <= content.width && panel.yMax <= content.height,
                        "Settings panel stays fully inside the safe area");
                }
                string directory = Path.GetFullPath(Path.Combine(Application.dataPath,"../../settings-matching-preview"));
                Directory.CreateDirectory(directory); path = Path.Combine(directory,Names[profile] + ".png");
                ScreenCapture.CaptureScreenshot(path);
                phase = 4; ready = EditorApplication.timeSinceStartup + 0.8; return;
            }
            if (!File.Exists(path)) return;
            if (++profile == Sizes.Length)
            {
                SessionState.SetBool(Active,false);
                Debug.Log("[Settings Capture] SUCCESS: five screen captures and runtime layout checks");
                EditorApplication.Exit(0); return;
            }
            phase = 1;
        }
        catch (Exception exception)
        {
            SessionState.SetBool(Active,false); Debug.LogException(exception); EditorApplication.Exit(1);
        }
    }
}
