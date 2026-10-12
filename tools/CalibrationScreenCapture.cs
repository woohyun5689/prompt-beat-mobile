// Live actual-song playback, touch control, lifecycle and screenshot validation.
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem.LowLevel;

[InitializeOnLoad]
public static class CalibrationScreenCapture
{
    const string Active="PromptBeat.PracticeQA.Active";
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static readonly Vector2Int[] Sizes={new Vector2Int(1920,1080),new Vector2Int(2376,968),new Vector2Int(1080,1080),new Vector2Int(1280,720)};
    static readonly string[] Names={"sync-practice-mobile","sync-practice-wide","sync-practice-square","sync-practice-desktop"};
    static int profile,phase;static double started,ready;static string path;static RhythmGamePrototype game;
    static bool hit; static float offset;static int hits;
    static CalibrationScreenCapture(){if(SessionState.GetBool(Active,false))EditorApplication.update+=Tick;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Preview(){if(SessionState.GetBool(Active,false))MobileScreenLayout.PreviewInEditor=true;}
    static object Call(string name,params object[] args)=>typeof(RhythmGamePrototype).GetMethod(name,Flags).Invoke(game,args);
    static object Get(string name)=>typeof(RhythmGamePrototype).GetField(name,Flags).GetValue(game);
    static void Set(string name,object value)=>typeof(RhythmGamePrototype).GetField(name,Flags).SetValue(game,value);
    static object NoteGet(object note,string name)=>note.GetType().GetField(name,Flags).GetValue(note);
    static void SetSize(Vector2Int size)=>typeof(MobileAllScenePreview).GetMethod("SetSize",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{size});
    static void Check(bool condition,string message){if(!condition)throw new Exception(message);Debug.Log("[Practice Capture PASS] "+message);}
    static Vector2 ScreenPoint(Vector2 point){Rect c=(Rect)Get("mobileContentGuiRect");return new Vector2(point.x+c.x,Screen.height-point.y-c.y);}
    static void Tap(Vector2 local)
    {
        Vector2 point=ScreenPoint(local);double now=InputState.currentTime;
        Call("HandleMobilePress",811,point,now);Call("HandleMobileRelease",811,point,now,false);
    }
    static void Button(float x,float width)=>Tap(((Rect)Call("SyncPracticeRect",x,6f,width,44f)).center);
    public static void Run()
    {
        CalibrationValidation.Run();SettingsValidation.Run();
        SessionState.SetBool("PracticeQA.HadLatency",PlayerPrefs.HasKey(RhythmGameSettings.LatencyKey));
        SessionState.SetFloat("PracticeQA.Latency",PlayerPrefs.GetFloat(RhythmGameSettings.LatencyKey));
        SessionState.SetBool(Active,true);SetSize(Sizes[0]);EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        EditorApplication.update-=Tick;EditorApplication.update+=Tick;EditorApplication.EnterPlaymode();
    }
    static void Finish(int code)
    {
        if(game!=null){if((bool)Get("syncPracticeActive"))Call("EndSyncPractice");Call("CloseSettings");}
        if(SessionState.GetBool("PracticeQA.HadLatency",false))PlayerPrefs.SetFloat(RhythmGameSettings.LatencyKey,SessionState.GetFloat("PracticeQA.Latency",0));
        else PlayerPrefs.DeleteKey(RhythmGameSettings.LatencyKey);
        PlayerPrefs.Save();SessionState.SetBool(Active,false);EditorApplication.Exit(code);
    }
    static void Tick()
    {
        try
        {
            if(!EditorApplication.isPlaying||EditorApplication.isCompiling)return;
            if(started==0)started=EditorApplication.timeSinceStartup;
            if(EditorApplication.timeSinceStartup-started>240)throw new Exception("Practice QA timed out at phase "+phase);
            if(EditorApplication.timeSinceStartup<ready)return;
            if(phase==0){Preview();SceneManager.LoadScene("SampleScene");phase=1;ready=EditorApplication.timeSinceStartup+3;return;}
            if(phase==1)
            {
                game=UnityEngine.Object.FindFirstObjectByType<RhythmGamePrototype>();if(game==null)return;
                if((bool)Get("isLoadingScreenVisible"))return;
                Set("previewMobileInEditor",true);Call("UpdateMobileLayout");
                Set("autoPlayEnabled",true);Call("OpenSettings");
                Tap(((Rect)Call("SettingsRect",285f,130f,225f,40f)).center);
                phase=2;ready=EditorApplication.timeSinceStartup+0.5;return;
            }
            if(phase==2)
            {
                Check((bool)Get("syncPracticeActive"),"Settings button opens actual song practice via touch");
                phase=3;return;
            }
            if(phase==3)
            {
                if((bool)Get("syncPracticeLoading")||(bool)Get("isLoadingScreenVisible"))return;
                Check(!(bool)Get("songSelectionVisible")&&!(bool)Get("autoPlayEnabled"),"Practice shows gameplay and disables autoplay");
                Check(Get("currentSongClip")!=null&&((AudioSource)Get("musicSource")).clip==(AudioClip)Get("currentSongClip"),"Practice uses the actual selected audio clip");
                Check(((IList)Get("notes")).Count>0,"Practice loads the actual difficulty chart");
                Call("SetSyncPracticeLatency",0f);hit=false;phase=4;return;
            }
            if(phase==4)
            {
                double time=(double)Call("GetJudgeSongTime");
                foreach(object note in (IList)Get("notes"))
                {
                    if((bool)NoteGet(note,"Judged"))continue;
                    string kind=NoteGet(note,"Kind").ToString();if(kind!="GoodTap"&&kind!="BadTap")continue;
                    double target=(double)NoteGet(note,"HitSongTime");
                    if(Math.Abs(target-time)<0.055d)
                    {
                        Rect content=(Rect)Get("mobileContentGuiRect");int before=(int)Get("syncPracticeHitCount");
                        Tap(new Vector2(content.width*(kind=="BadTap"?0.25f:0.75f),content.height*0.65f));
                        if((int)Get("syncPracticeHitCount")>before){hit=true;break;}
                    }
                }
                if(!hit)return;
                Check(!float.IsNaN((float)Get("syncPracticeLastErrorMs")),"Real mobile note input produces live timing feedback");
                hits=(int)Get("syncPracticeHitCount");offset=(float)Get("manualLatencyOffsetMs");Button(204,44);
                phase=5;ready=EditorApplication.timeSinceStartup+0.2;return;
            }
            if(phase==5)
            {
                Check((float)Get("manualLatencyOffsetMs")==offset+5&&RhythmGameSettings.LatencyMs==offset+5,"Touch plus-five updates gameplay and saved setting immediately");
                Check((int)Get("syncPracticeHitCount")==hits,"Sync control touch cannot hit a gameplay note");
                Set("currentHealth",0.01f);
                foreach(object note in (IList)Get("notes")){if(!(bool)NoteGet(note,"Judged")){Call("ApplyMiss",note);break;}}
                Check((float)Get("currentHealth")==0.01f&&!(bool)Get("chartFinished"),"A miss at near-zero health cannot end practice");
                Button(488,64);phase=6;ready=EditorApplication.timeSinceStartup+0.2;return;
            }
            if(phase==6)
            {
                Check((bool)Get("isGamePaused")&&!((AudioSource)Get("musicSource")).isPlaying,"Practice pause touch stops actual audio");
                Button(488,64);phase=7;ready=EditorApplication.timeSinceStartup+4;return;
            }
            if(phase==7)
            {
                Check(!(bool)Get("isGamePaused")&&((AudioSource)Get("musicSource")).isPlaying,"Practice resume continues actual playback");
                Call("ShowResultScoreScene");
                Check((bool)Get("syncPracticeActive")&&!(bool)Get("resultScreenVisible")&&!(bool)Get("chartFinished"),"End of chart restarts practice instead of opening results");
                phase=8;ready=EditorApplication.timeSinceStartup+15;return;
            }
            if(phase==8)
            {
                SetSize(Sizes[profile]);Set("previewMobileInEditor",profile!=3);MobileScreenLayout.PreviewInEditor=profile!=3;
                Vector2Int size=Sizes[profile];MobileScreenLayout.PreviewSafeArea=profile==1?new Rect(96,24,size.x-96,size.y-48):new Rect(0,0,size.x,size.y);
                phase=9;ready=EditorApplication.timeSinceStartup+1;return;
            }
            if(phase==9)
            {
                if(Screen.width!=Sizes[profile].x||Screen.height!=Sizes[profile].y){SetSize(Sizes[profile]);ready=EditorApplication.timeSinceStartup+0.5;return;}
                Call("UpdateMobileLayout");Rect panel=(Rect)Call("GetSyncPracticePanelRect");
                Check(panel.xMin>=0&&panel.xMax<=Screen.width&&panel.yMin>=0&&panel.yMax<Screen.height*0.5f,"Practice controls fit above the gameplay lane: "+Names[profile]);
                string directory=Path.GetFullPath(Path.Combine(Application.dataPath,"../../sync-practice-compact-preview"));Directory.CreateDirectory(directory);
                path=Path.Combine(directory,Names[profile]+".png");ScreenCapture.CaptureScreenshot(path);
                phase=10;ready=EditorApplication.timeSinceStartup+0.8;return;
            }
            if(phase==10)
            {
                if(!File.Exists(path))return;
                if(++profile<Sizes.Length){phase=8;return;}
                Set("previewMobileInEditor",true);MobileScreenLayout.PreviewInEditor=true;Call("UpdateMobileLayout");
                Button(560,84);phase=11;ready=EditorApplication.timeSinceStartup+0.4;return;
            }
            if(phase==11)
            {
                Check(!(bool)Get("syncPracticeActive")&&(bool)Get("songSelectionVisible")&&(bool)Get("settingsVisible"),"Save-and-return touch restores settings on song selection");
                Check((bool)Get("autoPlayEnabled"),"Leaving practice restores previous autoplay preference");
                Check(!((AudioSource)Get("musicSource")).isPlaying,"Leaving practice stops gameplay music");
                Debug.Log("[Practice Capture] SUCCESS: actual song, mobile input, controls, lifecycle and four layouts");Finish(0);
            }
        }
        catch(Exception exception){Debug.LogException(exception);Finish(1);}
    }
}
