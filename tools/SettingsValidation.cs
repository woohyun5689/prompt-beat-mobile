// Editor-only validation; copied into the isolated QA project, never shipped.
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class SettingsValidation
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static RhythmGamePrototype game;
    static int checks;
    static object Call(string name, params object[] values) => typeof(RhythmGamePrototype).GetMethod(name, Flags).Invoke(game, values);
    static object Get(string name) => typeof(RhythmGamePrototype).GetField(name, Flags).GetValue(game);
    static void Set(string name, object value) => typeof(RhythmGamePrototype).GetField(name, Flags).SetValue(game, value);
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++; Debug.Log("[Settings PASS] " + message);
    }
    static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.0001f;
    static Vector2 ScreenPoint(Vector2 local)
    {
        Rect content = (Rect)Get("mobileContentGuiRect");
        return new Vector2(local.x + content.x, Screen.height - content.y - local.y);
    }
    static void Touch(int id, UnityEngine.InputSystem.TouchPhase phase, Vector2 point, Touchscreen device)
    {
        InputSystem.QueueStateEvent(device, new TouchState { touchId = id, phase = phase, position = point });
        typeof(InputSystem).GetMethod("Update", BindingFlags.Static | BindingFlags.NonPublic, null,
            new[] { typeof(InputUpdateType) }, null).Invoke(null, new object[] { InputUpdateType.Dynamic });
    }

    public static void Run()
    {
        string[] keys = { RhythmGameSettings.MusicKey, RhythmGameSettings.EffectsKey, RhythmGameSettings.LatencyKey };
        bool[] existed = Array.ConvertAll(keys, PlayerPrefs.HasKey);
        float[] original = Array.ConvertAll(keys, key => PlayerPrefs.GetFloat(key));
        GameObject root = new GameObject("Settings QA");
        Touchscreen touch = null;
        Keyboard keyboard = null;
        try
        {
            game = root.AddComponent<RhythmGamePrototype>();
            foreach (string key in keys) PlayerPrefs.DeleteKey(key);
            Check(Near(RhythmGameSettings.MusicVolume, 1f) && Near(RhythmGameSettings.EffectsVolume, 1f)
                && Near(RhythmGameSettings.LatencyMs, 0f), "First launch preserves the previous audio mix and neutral sync");
            RhythmGameSettings.LatencyMs = 85f;
            RhythmGameSettings.MusicVolume = 0.4f;
            RhythmGameSettings.EffectsVolume = 0.25f;
            RhythmGameSettings.Save();
            Call("SetupAudio");
            Check(Near((float)Get("manualLatencyOffsetMs"), 85f), "Audio startup restores saved latency instead of deleting it");
            Check(Near(((AudioSource)Get("musicSource")).volume, 0.72f * 0.4f), "Gameplay music uses the music setting");
            Check(Near(((AudioSource)Get("songPreviewSource")).volume, 0.34f * 0.4f),
                "Song preview uses its original gain multiplied by the music setting");
            Check(Near(((AudioSource)Get("hitSoundSource")).volume, 0.25f)
                && Near(((AudioSource)Get("longScratchSoundSource")).volume, 0.25f)
                && Near(((AudioSource)Get("metronomeSource")).volume, 0.225f), "Tap, long note and metronome effects share the effects gain");
            Call("SetSettingsValue", 1, 0f);
            Check(((AudioSource)Get("musicSource")).volume == 0f && ((AudioSource)Get("songPreviewSource")).volume == 0f
                && Near(((AudioSource)Get("hitSoundSource")).volume, 0.25f), "Music mute affects both music sources without muting effects");
            Call("SetSettingsValue", 2, 0f);
            Check(((AudioSource)Get("hitSoundSource")).volume == 0f && ((AudioSource)Get("longScratchSoundSource")).volume == 0f,
                "Effects can be completely muted");
            Call("SetSettingsValue", 0, 0.5f);
            Call("StepSettingsValue", 0, 1);
            Check(Near((float)Get("manualLatencyOffsetMs"), 5f), "Sync plus increments by exactly 5 ms");
            Call("SetSettingsValue", 0, 2f);
            Call("StepSettingsValue", 0, 1);
            Check(Near((float)Get("manualLatencyOffsetMs"), 250f), "Positive sync is bounded at 250 ms");
            Call("SetSettingsValue", 0, -1f);
            Check(Near((float)Get("manualLatencyOffsetMs"), -250f), "Negative sync is bounded at -250 ms");
            Set("manualLatencyOffsetMs", 0f);
            double before = (double)Call("GetJudgeSongTime");
            Set("manualLatencyOffsetMs", 100f);
            double after = (double)Call("GetJudgeSongTime");
            Check(Math.Abs((before - after) - 0.1d) < 0.025d, "Positive 100 ms moves the actual judgement clock later by 100 ms");

            Set("previewMobileInEditor", true);
            Set("songSelectionVisible", true);
            Call("UpdateMobileLayout");
            Call("OpenSettings");
            Check(!(bool)typeof(RhythmGamePrototype).GetProperty("CanUseSongSelectionTouch", Flags).GetValue(game),
                "Modal blocks song carousel input");
            Rect slider = (Rect)Call("GetSettingsSliderRect", 1);
            var manager = typeof(InputSystem).GetField("s_Manager", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            manager.GetType().GetProperty("runPlayerUpdatesInEditMode").SetValue(manager, true);
            keyboard = InputSystem.AddDevice<Keyboard>();
            Set("autoPlayEnabled", false);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F1, Key.Enter, Key.RightArrow));
            typeof(InputSystem).GetMethod("Update", BindingFlags.Static | BindingFlags.NonPublic, null,
                new[] { typeof(InputUpdateType) }, null).Invoke(null, new object[] { InputUpdateType.Dynamic });
            Call("ReadInput");
            Check(!(bool)Get("autoPlayEnabled") && (bool)Get("songSelectionVisible") && !(bool)Get("isLoadingLocalSong"),
                "Settings modal blocks gameplay shortcuts and song-start keyboard input");
            touch = InputSystem.AddDevice<Touchscreen>();
            Call("SetupMobileInputActions");
            Touch(51, UnityEngine.InputSystem.TouchPhase.Began, ScreenPoint(new Vector2(slider.x, slider.center.y)), touch);
            Touch(51, UnityEngine.InputSystem.TouchPhase.Moved, ScreenPoint(new Vector2(slider.xMax, slider.center.y)), touch);
            Check(Near(RhythmGameSettings.MusicVolume, 1f), "Real Input System touch drag changes volume continuously");
            Touch(52, UnityEngine.InputSystem.TouchPhase.Began, ScreenPoint(slider.position), touch);
            Touch(52, UnityEngine.InputSystem.TouchPhase.Ended, ScreenPoint(slider.position), touch);
            Check(Near(RhythmGameSettings.MusicVolume, 1f), "Second finger cannot take over a slider drag");
            Touch(51, UnityEngine.InputSystem.TouchPhase.Ended, ScreenPoint(new Vector2(slider.xMax + 100f, slider.center.y)), touch);
            Check(Get("mobileMenuPress") == null && Get("settingsPointer") == null
                && Near(RhythmGameSettings.MusicVolume, 1f), "Slider release outside its bounds clamps and never queues a background click");
            Vector2 button = ((Rect)Call("SettingsRect", 536f, 522f, 184f, 44f)).center;
            Touch(53, UnityEngine.InputSystem.TouchPhase.Began, ScreenPoint(button), touch);
            Touch(53, UnityEngine.InputSystem.TouchPhase.Canceled, ScreenPoint(button), touch);
            Check(Get("mobileMenuPress") == null && Get("settingsPointer") == null, "Canceled settings touch cannot activate a button");
            Touch(54, UnityEngine.InputSystem.TouchPhase.Began, ScreenPoint(slider.center), touch);
            Call("OnApplicationFocus", false);
            Check(Get("settingsPointer") == null, "Focus loss releases slider ownership and saves settings");
            Call("SetSettingsValue", 2, 0.37f);
            Call("SetSettingsValue", 0, 0.64f);
            Call("CloseSettings");
            Call("OpenSettings");
            Check(Near(RhythmGameSettings.EffectsVolume, 0.37f) && Near(RhythmGameSettings.LatencyMs, 70f),
                "Close and reopen retains effects and sync values");
            Check(PlayerPrefs.HasKey(RhythmGameSettings.MusicKey) && PlayerPrefs.HasKey(RhythmGameSettings.LatencyKey),
                "Changes are persisted through PlayerPrefs");
            Call("CloseSettings");
            Check((bool)typeof(RhythmGamePrototype).GetProperty("CanUseSongSelectionTouch", Flags).GetValue(game),
                "Closing the modal restores carousel input");
            Call("OpenSettings");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            typeof(InputSystem).GetMethod("Update", BindingFlags.Static | BindingFlags.NonPublic, null,
                new[] { typeof(InputUpdateType) }, null).Invoke(null, new object[] { InputUpdateType.Dynamic });
            Call("ReadInput");
            Check(!(bool)Get("settingsVisible"), "Escape / Android back closes the modal");
            RhythmGameSettings.ResetDefaults(); Call("ApplyAudioSettings");
            Check(Near(RhythmGameSettings.LatencyMs, 0f) && Near(((AudioSource)Get("musicSource")).volume, 0.72f)
                && Near(((AudioSource)Get("hitSoundSource")).volume, 1f), "Restore defaults restores the original mix and neutral sync");
            Debug.Log("[Settings Validation] SUCCESS: " + checks + " checks");
        }
        finally
        {
            if (game != null) Call("DisposeMobileInputActions");
            if (touch != null) InputSystem.RemoveDevice(touch);
            if (keyboard != null) InputSystem.RemoveDevice(keyboard);
            UnityEngine.Object.DestroyImmediate(root);
            for (int i = 0; i < keys.Length; i++)
                if (existed[i]) PlayerPrefs.SetFloat(keys[i], original[i]); else PlayerPrefs.DeleteKey(keys[i]);
            PlayerPrefs.Save();
        }
    }
}
