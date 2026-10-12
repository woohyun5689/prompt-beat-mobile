// Editor-only screenshots from the isolated project; never builds an APK.
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class MobileSixScreenCapture
{
    const string Active = "PromptBeat.SixScreenCapture.Active";
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly string[] Names = { "01-title", "02-loading", "03-song-select", "04-gameplay", "05-failure", "06-complete" };
    static readonly Vector2Int Size = new Vector2Int(2376,968);
    static int state;
    static int phase;
    static int retries;
    static double readyAt;
    static double startedAt;
    static string path;
    static MobileSixScreenCapture() { if (SessionState.GetBool(Active,false)) EditorApplication.update += Tick; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void EnablePreview()
    {
        if (!SessionState.GetBool(Active,false)) return;
        MobileScreenLayout.PreviewInEditor = true;
        MobileScreenLayout.PreviewSafeArea = new Rect(96,0,2280,968);
    }

    static void SetSize() => typeof(MobileAllScenePreview).GetMethod("SetSize",BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,new object[] { Size });
    static void Set(object instance,string name,object value) => instance.GetType().GetField(name,Instance).SetValue(instance,value);
    static object Get(object instance,string name) => instance.GetType().GetField(name,Instance).GetValue(instance);
    static object Call(object instance,string name,params object[] args) => instance.GetType().GetMethod(name,Instance).Invoke(instance,args);
    public static void Run()
    {
        SessionState.SetBool(Active,true);
        SetSize();
        EditorSceneManager.OpenScene("Assets/Scenes/TitleScene.unity");
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static int ReferenceSong(RhythmGamePrototype game)
    {
        IList songs = (IList)Get(game,"localSongs");
        for (int i=0;i<songs.Count;i++)
        {
            string name = (string)Get(songs[i],"Name");
            if (name.Contains("메인곡") || name.Contains("프롬프트")) return i;
        }
        return 0;
    }

    static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if (startedAt == 0) startedAt = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup-startedAt > 300) throw new Exception("Six screen capture timed out");
            if (phase == 0)
            {
                EnablePreview(); SetSize(); retries=0;
                SceneManager.LoadScene(state == 0 ? "TitleScene" : state == 1 ? "LoadingScene" : "SampleScene");
                phase=1; readyAt=EditorApplication.timeSinceStartup+0.15; return;
            }
            if (EditorApplication.timeSinceStartup < readyAt) return;
            if (phase == 1)
            {
                if (state == 0)
                {
                    var title = UnityEngine.Object.FindFirstObjectByType<TitleScreenController>();
                    if (title == null) return;
                    title.StopAllCoroutines(); Set(title,"startRequested",true);
                }
                else if (state == 1)
                {
                    var loading = UnityEngine.Object.FindFirstObjectByType<TitleLoadingSceneController>();
                    if (loading == null) return;
                    loading.StopAllCoroutines();
                }
                else
                {
                    var game = UnityEngine.Object.FindFirstObjectByType<RhythmGamePrototype>();
                    if (game == null) return;
                    game.StopAllCoroutines();
                    int song = ReferenceSong(game);
                    Set(game,"selectedLocalSongIndex",song);
                    Set(game,"songSelectIntroStartTime",-100f);
                    if (state == 3)
                    {
                        Set(game,"autoPlayEnabled",true);
                        Call(game,"PlayLocalSong",song);
                    }
                    else if (state >= 4)
                    {
                        Set(game,"songSelectionVisible",false);
                        IList songs=(IList)Get(game,"localSongs");
                        Set(game,"generatedSongLabel",(string)Get(songs[song],"Name"));
                        bool fail=state==4;
                        Set(game,"chartFailed",fail);
                        Set(game,"perfectCount",fail?12:184);
                        Set(game,"greatCount",fail?4:32);
                        Set(game,"goodCount",fail?6:8);
                        Set(game,"missCount",fail?30:3);
                        Set(game,"bestCombo",fail?18:126);
                        Call(game,"ShowResultScoreScene");
                        string rank=Call(game,"CalculateResultRank").ToString();
                        if (rank != (fail?"D":"S")) throw new Exception("Incorrect result test rank: "+rank);
                    }
                }
                phase=2; readyAt=EditorApplication.timeSinceStartup+4; return;
            }
            if (phase == 2)
            {
                if (Screen.width != Size.x || Screen.height != Size.y)
                {
                    if (retries++ >= 3) throw new Exception("Screenshot resolution differs: "+Screen.width+"x"+Screen.height);
                    SetSize(); readyAt=EditorApplication.timeSinceStartup+2; return;
                }
                if (state == 0)
                {
                    var title=UnityEngine.Object.FindFirstObjectByType<TitleScreenController>();
                    title.enabled=false; Set(title,"startRequested",false); Call(title,"AnimateTitle");
                }
                if (state == 3)
                {
                    var game=UnityEngine.Object.FindFirstObjectByType<RhythmGamePrototype>();
                    if ((bool)Get(game,"isLoadingLocalSong") || (bool)Get(game,"isLoadingScreenVisible")
                        || (bool)Get(game,"songSelectionVisible") || (double)Call(game,"GetJudgeSongTime") < 14)
                    { readyAt=EditorApplication.timeSinceStartup+0.4; return; }
                    int visible=0;
                    foreach (object note in (IList)Get(game,"notes"))
                    {
                        GameObject root=(GameObject)Get(note,"Root");
                        if (root != null && root.activeInHierarchy) visible++;
                    }
                    if (visible < 2 && (double)Call(game,"GetJudgeSongTime") < 30)
                    { readyAt=EditorApplication.timeSinceStartup+0.1; return; }
                    Debug.Log("[Six Screens] Actual local song playing; visible notes="+visible);
                }
                string directory=Path.GetFullPath(Path.Combine(Application.dataPath,"../../mobile-layout/six-screens"));
                Directory.CreateDirectory(directory);
                path=Path.Combine(directory,Names[state]+".png");
                if (File.Exists(path)) File.Delete(path);
                ScreenCapture.CaptureScreenshot(path);
                phase=3; readyAt=EditorApplication.timeSinceStartup+0.8; return;
            }
            if (!File.Exists(path)) return;
            Debug.Log("[Six Screens PASS] "+Names[state]+" "+Screen.width+"x"+Screen.height);
            state++;
            if (state == Names.Length)
            {
                SessionState.SetBool(Active,false);
                Debug.Log("[Six Screens] SUCCESS: six real Unity screenshots (failure/completion use test results)");
                EditorApplication.Exit(0); return;
            }
            phase=0;
        }
        catch (Exception exception)
        { SessionState.SetBool(Active,false); Debug.LogException(exception); EditorApplication.Exit(1); }
    }
}
