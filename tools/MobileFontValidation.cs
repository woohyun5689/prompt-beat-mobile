// Editor-only QA: copy into the isolated project's Assets/Editor folder.
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class MobileFontValidation
{
    const string Active = "PromptBeat.FontQA.Active";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(1280,720),
        new Vector2Int(2376,968), new Vector2Int(1280,720) };
    static int profile, phase;
    static double ready, started;
    static string path;
    static RhythmGamePrototype game;
    static MobileFontValidation() { if (SessionState.GetBool(Active,false)) EditorApplication.update += Tick; }
    static object Call(string name, params object[] args) => typeof(RhythmGamePrototype).GetMethod(name,Flags).Invoke(game,args);
    static void Set(string name, object value) => typeof(RhythmGamePrototype).GetField(name,Flags).SetValue(game,value);
    static void Check(bool success, string message) { if (!success) throw new Exception(message); }
    static void SetSize(Vector2Int size) => typeof(MobileAllScenePreview).GetMethod("SetSize",Flags).Invoke(null,new object[] { size });
    public static void Run()
    {
        var importer = (TrueTypeFontImporter)AssetImporter.GetAtPath("Assets/Resources/Fonts/Hakgyoansim_Dunggeunmiso_B.otf");
        Check(importer.fontRenderingMode == FontRenderingMode.HintedSmooth, "Font must use hinted smoothing");
        Check(importer.includeFontData, "Font must be embedded in the player");
        SessionState.SetBool(Active,true);
        SetSize(Sizes[0]);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }
    static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if (started == 0) started = EditorApplication.timeSinceStartup;
            Check(EditorApplication.timeSinceStartup - started < 180, "Font QA timed out");
            if (EditorApplication.timeSinceStartup < ready) return;
            if (phase == 0)
            {
                game = UnityEngine.Object.FindFirstObjectByType<RhythmGamePrototype>();
                if (game == null) { UnityEngine.SceneManagement.SceneManager.LoadScene("SampleScene"); ready = EditorApplication.timeSinceStartup + 2; return; }
                MobileScreenLayout.PreviewInEditor = true;
                Set("previewMobileInEditor",true);
                Set("songSelectionVisible",true); Set("isLoadingScreenVisible",false);
                Set("songSelectIntroStartTime",Time.unscaledTime-10);
                var songs = (IList)typeof(RhythmGamePrototype).GetField("localSongs",Flags).GetValue(game);
                Check(songs.Count == 10, "Expected ten development songs");
                int main = -1;
                for (int i=0; i<songs.Count; i++)
                    if ((string)songs[i].GetType().GetField("Name",Flags).GetValue(songs[i]) == "프롬프트 비트 메인곡") main=i;
                Check(main >= 0, "Main theme must remain available");
                Set("selectedLocalSongIndex",main);
                game.gameObject.AddComponent<MobileFontGuiChecks>();
                phase=1;
            }
            if (phase == 1)
            {
                SetSize(Sizes[profile]);
                var size=Sizes[profile];
                MobileScreenLayout.PreviewSafeArea = profile == 2
                    ? new Rect(96,24,size.x-96,size.y-48) : new Rect(0,0,size.x,size.y);
                Call(profile == 3 ? "OpenSettings" : "CloseSettings");
                phase=2; ready=EditorApplication.timeSinceStartup+2; return;
            }
            if (phase == 2)
            {
                Check(Screen.width==Sizes[profile].x && Screen.height==Sizes[profile].y,"Screen size mismatch");
                string directory=Path.GetFullPath(Path.Combine(Application.dataPath,"../../mobile-font-preview"));
                Directory.CreateDirectory(directory);
                path=Path.Combine(directory,"font-"+profile+"-"+Screen.width+"x"+Screen.height+".png");
                ScreenCapture.CaptureScreenshot(path);
                phase=3; ready=EditorApplication.timeSinceStartup+1; return;
            }
            if (!File.Exists(path)) return;
            if (++profile < Sizes.Length) { phase=1; return; }
            Check(MobileFontGuiChecks.Completed,"GUI font checks did not run");
            SessionState.SetBool(Active,false);
            Debug.Log("[Font QA] SUCCESS: glyph coverage, native-size fitting, 10-song catalog, four captures");
            EditorApplication.Exit(0);
        }
        catch(Exception e) { SessionState.SetBool(Active,false); Debug.LogException(e); EditorApplication.Exit(1); }
    }
}

public class MobileFontGuiChecks : MonoBehaviour
{
    public static bool Completed;
    void OnGUI()
    {
        if (Completed || UnityEngine.Event.current.type != EventType.Repaint) return;
        try
        {
            const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
            var font=Resources.Load<Font>("Fonts/Hakgyoansim_Dunggeunmiso_B");
            GUI.skin.label.font=font;
            string[] titles={"프롬프트 비트 메인곡","안테나","불협화음","검은 파도"};
            foreach(string title in titles)
            foreach(float scale in new[]{0.667f,1f,1.35f})
            for(int step=0;step<=20;step++)
            {
                float selection=step/20f;
                Rect card=new Rect(37.35f,91.73f,Mathf.Lerp(108,532,selection)*scale,Mathf.Lerp(94,468,selection)*scale);
                Rect rect=(Rect)typeof(RhythmGamePrototype).GetMethod("GetSongCardLabelRect",flags).Invoke(null,new object[]{card});
                var style=(GUIStyle)typeof(RhythmGamePrototype).GetMethod("CreateSongCardLabelStyle",flags).Invoke(null,new object[]{rect,title,selection,scale});
                Vector2 size=style.CalcSize(new GUIContent(title));
                if(size.x>rect.width+0.01f || size.y>rect.height+0.01f) throw new Exception("Title clipped: "+title);
                if(style.fontStyle!=FontStyle.Normal || style.wordWrap) throw new Exception("Unexpected title raster style");
                foreach(char c in title) if(c!=' ' && !font.HasCharacter(c)) throw new Exception("Missing glyph: "+c);
            }
            Completed=true;
            Debug.Log("[Font QA] PASS: 252 native-size title layouts and Korean glyph coverage");
        }
        catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
