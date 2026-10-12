// Editor-only sync practice checks; run in the isolated QA project.
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class CalibrationValidation
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static RhythmGamePrototype game;
    static object Call(string name,params object[] args)=>typeof(RhythmGamePrototype).GetMethod(name,Flags).Invoke(game,args);
    static object Get(string name)=>typeof(RhythmGamePrototype).GetField(name,Flags).GetValue(game);
    static void Set(string name,object value)=>typeof(RhythmGamePrototype).GetField(name,Flags).SetValue(game,value);
    static void Check(bool condition,string message){if(!condition)throw new Exception(message);Debug.Log("[Practice PASS] "+message);}
    public static void Run()
    {
        string key=RhythmGameSettings.LatencyKey;bool existed=PlayerPrefs.HasKey(key);float original=PlayerPrefs.GetFloat(key);
        var root=new GameObject("Sync practice QA");
        try
        {
            game=root.AddComponent<RhythmGamePrototype>();
            Call("OpenCalibration");
            Check(!(bool)Get("syncPracticeActive") && !string.IsNullOrEmpty((string)Get("syncPracticeStatus")),"Missing song keeps settings available and explains selection");
            Call("SetSyncPracticeLatency",83f);
            Check(RhythmGameSettings.LatencyMs==85f&&(float)Get("manualLatencyOffsetMs")==85f,"Live adjustment updates persisted and judgement offsets in five ms steps");
            Call("SetSyncPracticeLatency",999f);Check(RhythmGameSettings.LatencyMs==250f,"Positive adjustment is clamped");
            Call("SetSyncPracticeLatency",-999f);Check(RhythmGameSettings.LatencyMs==-250f,"Negative adjustment is clamped");
            Call("RecordSyncPracticeHit",0.035d);Check((int)Get("syncPracticeHitCount")==0,"Ordinary gameplay cannot alter practice feedback");
            Set("syncPracticeActive",true);Call("RecordSyncPracticeHit",-0.035d);
            Check((int)Get("syncPracticeHitCount")==1&&Mathf.Abs((float)Get("syncPracticeLastErrorMs")+35f)<0.01f,"Actual early hit retains its signed judgement error");
            Call("SetSyncPracticeLatency",0f);Check(float.IsNaN((float)Get("syncPracticeLastErrorMs")),"Changing offset clears stale timing feedback");
            Set("syncPracticeLoading",true);Call("EndSyncPractice");
            Check((bool)Get("syncPracticeActive")&&(bool)Get("syncPracticeExitRequested"),"Leaving during loading waits for the loader instead of leaking into gameplay");
            Call("SuspendSyncPractice");Check((bool)Get("syncPracticePauseAfterLoad"),"Backgrounding during loading pauses playback as soon as loading completes");
            Debug.Log("[Practice Validation] SUCCESS");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            if(existed)PlayerPrefs.SetFloat(key,original);else PlayerPrefs.DeleteKey(key);PlayerPrefs.Save();
        }
    }
}
