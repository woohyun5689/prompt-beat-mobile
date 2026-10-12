using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

public static class AndroidApkBuilder
{
    [MenuItem("Tools/Rhythm/Build Android Test APK")]
    public static void BuildTestApk()
    {
        BuildApk("PromptBeat-Mobile-Test.apk");
    }

    [MenuItem("Tools/Rhythm/Build Taiko Long Note APK")]
    public static void BuildTaikoApk()
    {
        PlayerSettings.bundleVersion = "1.1.0";
        PlayerSettings.Android.bundleVersionCode = 2;
        BuildApk("PromptBeat-Taiko-LongNote.apk");
    }

    [MenuItem("Tools/Rhythm/Build Settings APK")]
    public static void BuildSettingsApk()
    {
        PlayerSettings.bundleVersion = "1.2.0";
        PlayerSettings.Android.bundleVersionCode = 3;
        BuildApk("PromptBeat-Mobile-Settings.apk");
    }

    [MenuItem("Tools/Rhythm/Build Musical Taiko APK")]
    public static void BuildMusicalTaikoApk()
    {
        PlayerSettings.bundleVersion = "1.3.0";
        PlayerSettings.Android.bundleVersionCode = 4;
        BuildApk("PromptBeat-Musical-Taiko.apk");
    }

    [MenuItem("Tools/Rhythm/Build Balanced Long Notes APK")]
    public static void BuildBalancedLongNotesApk()
    {
        PlayerSettings.bundleVersion = "1.3.1";
        PlayerSettings.Android.bundleVersionCode = 5;
        BuildApk("PromptBeat-Balanced-LongNotes.apk");
    }

    [MenuItem("Tools/Rhythm/Build Unified Note Speed APK")]
    public static void BuildUnifiedNoteSpeedApk()
    {
        PlayerSettings.bundleVersion = "1.3.2";
        PlayerSettings.Android.bundleVersionCode = 6;
        BuildApk("PromptBeat-Unified-NoteSpeed.apk");
    }

    [MenuItem("Tools/Rhythm/Build Enhanced Charts APK")]
    public static void BuildEnhancedChartsApk()
    {
        PlayerSettings.bundleVersion = "1.4.0";
        PlayerSettings.Android.bundleVersionCode = 7;
        BuildApk("PromptBeat-Enhanced-Charts.apk");
    }

    [MenuItem("Tools/Rhythm/Build Audio Only Charts APK")]
    public static void BuildAudioOnlyChartsApk()
    {
        PlayerSettings.bundleVersion = "1.5.0";
        PlayerSettings.Android.bundleVersionCode = 8;
        BuildApk("PromptBeat-Audio-Only-Charts.apk");
    }

    [MenuItem("Tools/Rhythm/Build Mureka MIDI Charts APK")]
    public static void BuildMurekaMidiChartsApk()
    {
        PlayerSettings.bundleVersion = "1.6.0";
        PlayerSettings.Android.bundleVersionCode = 9;
        BuildApk("PromptBeat-Mureka-MIDI-Synced.apk");
    }

    private static void BuildApk(string fileName)
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
        {
            throw new BuildFailedException("Install Android Build Support for this Unity Editor.");
        }

        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        if (scenes.Length == 0 || scenes.Any(scene => !File.Exists(scene)))
        {
            throw new BuildFailedException("The enabled build scenes must exist.");
        }

        PlayerSettings.productName = "Prompt Beat";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.promptbeat.mobile");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Minimal);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        PlayerSettings.Android.useCustomKeystore = false;
        PlayerSettings.Android.splitApplicationBinary = false;
        PlayerSettings.Android.startInFullscreen = true;
        PlayerSettings.Android.renderOutsideSafeArea = true;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
        EditorUserBuildSettings.buildAppBundle = false;
        EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        string outputPath = Path.Combine(projectRoot, "Builds", "Android", fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
        AssetDatabase.SaveAssets();

        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outputPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.Development | BuildOptions.CompressWithLz4HC
        });

        if (report.summary.result != BuildResult.Succeeded)
        {
            throw new BuildFailedException("Android APK build failed: " + report.summary.result);
        }

        Debug.Log("[Android APK] SUCCESS: " + outputPath + " (" + report.summary.totalSize + " bytes)");
    }
}
