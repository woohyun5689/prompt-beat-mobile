// Test-only: installed in Assets/Editor of the isolated validation project.
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class MobileAllScenePreview
{
    const string Active = "PromptBeat.AllSceneQA.Active";
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(2376,968),
        new Vector2Int(1440,1080), new Vector2Int(1080,1080), new Vector2Int(2560,720) };
    static readonly string[] States = { "title", "loading", "song", "gameplay", "pause", "result", "overlay" };
    static int profile;
    static int state;
    static int phase;
    static double readyAt;
    static string path;
    static double startedAt;
    static int resolutionRetries;
    static MobileAllScenePreview() { if (SessionState.GetBool(Active,false)) EditorApplication.update += Tick; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void EnablePreview() { if (SessionState.GetBool(Active,false)) MobileScreenLayout.PreviewInEditor = true; }

    public static void Run()
    {
        SessionState.SetBool("PromptBeat.AllSceneQA.TitlesOnly",false);
        StartPreview();
    }

    public static void RunTitles()
    {
        SessionState.SetBool("PromptBeat.AllSceneQA.TitlesOnly",true);
        StartPreview();
    }

    static void StartPreview()
    {
        SessionState.SetBool(Active,true);
        SetSize(Sizes[0]);
        EditorSceneManager.OpenScene("Assets/Scenes/TitleScene.unity");
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static void SetSize(Vector2Int size)
    {
        Type viewType = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
        EditorWindow view = EditorWindow.GetWindow(viewType);
        Type sizesType = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSizes");
        object sizes = typeof(ScriptableSingleton<>).MakeGenericType(sizesType)
            .GetProperty("instance", BindingFlags.Public | BindingFlags.Static).GetValue(null);
        object groupType = sizesType.GetProperty("currentGroupType",Instance).GetValue(sizes);
        object group = sizesType.GetMethod("GetGroup",Instance).Invoke(sizes,new[] { groupType });
        Type sizeType = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSize");
        Type modeType = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSizeType");
        object entry = Activator.CreateInstance(sizeType,Instance,null,
            new[] { Enum.Parse(modeType,"FixedResolution"),(object)size.x,size.y,"All scenes mobile QA" },null);
        group.GetType().GetMethod("AddCustomSize",Instance).Invoke(group,new[] { entry });
        int count = (int)group.GetType().GetMethod("GetTotalCount",Instance).Invoke(group,null);
        viewType.GetProperty("selectedSizeIndex",Instance).SetValue(view,count-1);
        view.Repaint();
    }

    static void Set(object instance,string field,object value) => instance.GetType().GetField(field,Instance).SetValue(instance,value);
    static void Call(object instance,string method,params object[] values) => instance.GetType().GetMethod(method,Instance).Invoke(instance,values);
    static void Check(bool condition,string message) { if (!condition) throw new Exception(message); }
    static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if (startedAt == 0) startedAt = EditorApplication.timeSinceStartup;
            Check(EditorApplication.timeSinceStartup-startedAt < 600,"Preview timed out");
            if (phase == 0)
            {
                MobileScreenLayout.PreviewInEditor = true;
                SetSize(Sizes[profile]);
                Vector2Int size = Sizes[profile];
                MobileScreenLayout.PreviewSafeArea = profile == 1 ? new Rect(96,24,size.x-96,size.y-48)
                    : profile == 2 ? new Rect(0,24,size.x-48,size.y-48) : new Rect(0,0,size.x,size.y);
                SceneManager.LoadScene(state == 0 ? "TitleScene" : state == 1 ? "LoadingScene" : "SampleScene");
                phase = 1;
                resolutionRetries = 0;
                readyAt = EditorApplication.timeSinceStartup + 0.15;
                return;
            }
            if (EditorApplication.timeSinceStartup < readyAt) return;
            if (phase == 1)
            {
                if (state == 0)
                {
                    var title = UnityEngine.Object.FindFirstObjectByType<TitleScreenController>();
                    if (title == null) return;
                    title.StopAllCoroutines();
                    Set(title,"startRequested",true);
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
                    Set(game,"songSelectionVisible",state == 2);
                    Set(game,"songSelectIntroStartTime",-100f);
                    Set(game,"gameplayIntroStartTime",-100f);
                    if (state == 4) Set(game,"isGamePaused",true);
                    if (state == 5) Call(game,"ShowResultScoreScene");
                    if (state == 6)
                    {
                        Call(game,"ShowLoadingScreen");
                        game.StopAllCoroutines();
                        Call(game,"SetLoadingScreenAlpha",1f);
                    }
                }
                phase = 2;
                readyAt = EditorApplication.timeSinceStartup + 4;
                return;
            }
            if (phase == 2)
            {
                if (Screen.width != Sizes[profile].x || Screen.height != Sizes[profile].y)
                {
                    Check(resolutionRetries++ < 3,"Actual render resolution differs: " + Screen.width + "x" + Screen.height
                        + " expected " + Sizes[profile]);
                    SetSize(Sizes[profile]);
                    readyAt = EditorApplication.timeSinceStartup + 2;
                    return;
                }
                Check(Camera.main.rect == new Rect(0,0,1,1),"Main camera leaves a display band");
                if (state == 0)
                {
                    RectTransform root = GameObject.Find("Mobile Safe Title").GetComponent<RectTransform>();
                    Vector3[] corners = new Vector3[4]; root.GetWorldCorners(corners);
                    Rect safe = MobileScreenLayout.SafeArea;
                    Check(corners[0].x >= safe.xMin-1 && corners[2].x <= safe.xMax+1
                        && corners[0].y >= safe.yMin-1 && corners[2].y <= safe.yMax+1,"Title root exceeds safe area");
                    var title = UnityEngine.Object.FindFirstObjectByType<TitleScreenController>();
                    // Synthetic batch-mode input can start the title. Capture the
                    // normal prompt as well as the animated logo and full backdrop.
                    title.enabled = false;
                    Set(title,"startRequested",false);
                    Call(title,"AnimateTitle");
                    var prompt = (CanvasGroup)typeof(TitleScreenController).GetField("touchPromptGroup",Instance).GetValue(title);
                    ((RectTransform)prompt.transform).GetWorldCorners(corners);
                    Check(corners[0].x >= safe.xMin-1 && corners[2].x <= safe.xMax+1
                        && corners[0].y >= safe.yMin-1 && corners[2].y <= safe.yMax+1,"Title touch prompt exceeds safe area");
                }
                if (state == 1 || state == 6)
                {
                    Bounds body = GameObject.Find("Loading Screen Character").GetComponent<MeshRenderer>().bounds;
                    Rect safe = MobileScreenLayout.WorldSafeArea(Camera.main);
                    Check(body.min.x >= safe.xMin-0.02f && body.max.x <= safe.xMax+0.02f
                        && body.min.y >= safe.yMin-0.02f && body.max.y <= safe.yMax+0.02f,"Loading body clipped by safe area");
                }
                if (state == 3 || state == 4)
                {
                    Rect safe = MobileScreenLayout.WorldSafeArea(Camera.main);
                    Check(safe.xMin <= -8.8888f && safe.xMax >= 8.8888f && safe.yMin <= -5 && safe.yMax >= 5,"Gameplay design cropped");
                    var bg = GameObject.Find("BG A").GetComponent<SpriteRenderer>().bounds;
                    Check(bg.max.y >= Camera.main.orthographicSize-0.01f && bg.min.y <= -Camera.main.orthographicSize+0.01f,"Background does not fill height");
                    Bounds other = GameObject.Find("BG B").GetComponent<SpriteRenderer>().bounds;
                    float halfWidth = Camera.main.orthographicSize * Camera.main.aspect;
                    Check(Mathf.Min(bg.min.x,other.min.x) <= -halfWidth+0.01f
                        && Mathf.Max(bg.max.x,other.max.x) >= halfWidth-0.01f,"Background does not fill width after camera transition");
                    Check(bg.min.y <= -Camera.main.orthographicSize-0.115f
                        && bg.max.y >= Camera.main.orthographicSize+0.115f
                        && Mathf.Min(bg.min.x,other.min.x) <= -halfWidth-0.115f
                        && Mathf.Max(bg.max.x,other.max.x) >= halfWidth+0.115f,
                        "Background overscan does not cover the strongest hit shake");
                    Bounds body = GameObject.Find("Rhythm Runner Character").GetComponent<MeshRenderer>().bounds;
                    Check(body.min.x >= safe.xMin-0.02f && body.max.x <= safe.xMax+0.02f
                        && body.min.y >= safe.yMin-0.02f && body.max.y <= safe.yMax+0.02f,"Runner character clipped by safe area");
                }
                string directory = Path.GetFullPath(Path.Combine(Application.dataPath,"../../mobile-layout/all-scenes"));
                Directory.CreateDirectory(directory);
                path = Path.Combine(directory,States[state]+"-"+Screen.width+"x"+Screen.height+".png");
                if (File.Exists(path)) File.Delete(path);
                ScreenCapture.CaptureScreenshot(path);
                phase = 3; readyAt = EditorApplication.timeSinceStartup+0.8;
                return;
            }
            if (!File.Exists(path)) return;
            Debug.Log("[All Scene Preview PASS] "+States[state]+" "+Screen.width+"x"+Screen.height);
            state++;
            if (state == States.Length || SessionState.GetBool("PromptBeat.AllSceneQA.TitlesOnly",false)) { state = 0; profile++; }
            if (profile == Sizes.Length)
            {
                SessionState.SetBool(Active,false);
                Debug.Log("[All Scene Preview] SUCCESS: 35 scene/aspect captures with runtime layout checks");
                EditorApplication.Exit(0); return;
            }
            phase = 0;
        }
        catch (Exception exception)
        {
            SessionState.SetBool(Active,false); Debug.LogException(exception); EditorApplication.Exit(1);
        }
    }
}
