// Run in an isolated Unity Editor project containing the game's compiled assembly,
// Spine runtime assemblies, Input System 1.19.0 and UGUI 2.0.0:
// Unity -batchmode -projectPath <validation-project> -executeMethod MobileTouchValidation.Run
// This file belongs in Assets/Editor in that project, not the game's runtime build.
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class MobileTouchValidation
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Type GameType = typeof(RhythmGamePrototype);
    static readonly Type NoteType = GameType.GetNestedType("Note", BindingFlags.NonPublic);
    static RhythmGamePrototype game;
    static Touchscreen screen;
    static int checks;
    static object Call(string name, params object[] args) => GameType.GetMethod(name, Flags).Invoke(game, args);
    static void Set(string name, object value) => GameType.GetField(name, Flags).SetValue(game, value);
    static object Get(string name) => GameType.GetField(name, Flags).GetValue(game);
    static double Now => InputState.currentTime;
    static Vector2 Left => new Vector2(Screen.width * 0.25f, Screen.height * 0.5f);
    static Vector2 Right => new Vector2(Screen.width * 0.75f, Screen.height * 0.5f);
    static IDictionary Gestures => (IDictionary)Get("mobileGestures");
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Debug.Log("[Mobile Touch PASS] " + message);
        checks++;
    }
    static object Note(string kind, double offset = 0)
    {
        object note = Activator.CreateInstance(NoteType);
        var field = NoteType.GetField("Kind", Flags);
        field.SetValue(note, Enum.Parse(field.FieldType, kind));
        NoteType.GetField("HitSongTime", Flags).SetValue(note, (double)Call("GetJudgeSongTime") + offset);
        ((IList)Get("notes")).Add(note);
        return note;
    }
    static bool Judged(object note) => (bool)NoteType.GetField("Judged", Flags).GetValue(note);
    static void Reset()
    {
        ((IList)Get("notes")).Clear();
        Call("ResetMobileGestures");
        Set("mobileMenuPress", null);
        Set("isGamePaused", false);
        Set("songSelectionVisible", false);
        Set("currentHealth", 1f);
    }
    static void Touch(int id, UnityEngine.InputSystem.TouchPhase phase, Vector2 position)
    {
        InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, phase = phase, position = position });
        // The default edit-mode update deliberately suppresses action callbacks.
        typeof(InputSystem).GetMethod("Update", BindingFlags.Static | BindingFlags.NonPublic,
            null, new[] { typeof(InputUpdateType) }, null).Invoke(null, new object[] { InputUpdateType.Dynamic });
    }
    public static void Run()
    {
        try
        {
            // Edit mode avoids starting the song loader; real judgement and Input
            // System callbacks still execute on the actual game component.
            game = new GameObject("Mobile Input Validation").AddComponent<RhythmGamePrototype>();
            Set("previewMobileInEditor", true);
            Set("songSelectionVisible", false);
            Set("gameplayIntroStartTime", -100f);
            Call("UpdateMobileLayout");
            var safe = (Rect)Get("mobileSafeGuiRect");
            Check((Rect)Get("mobileContentGuiRect") == safe, "Gameplay uses full safe-area height, without button strip");
            Check((int)Call("GetMobileRegion", new Vector2(safe.x + 1, safe.center.y)) == 0, "Left region is red");
            Check((int)Call("GetMobileRegion", new Vector2(safe.xMax - 1, safe.center.y)) == 1, "Right region is blue");
            Check((int)Call("GetMobileRegion", new Vector2(safe.center.x, safe.center.y)) == 1, "Center boundary belongs to one region");
            Check((int)Call("GetMobileRegion", new Vector2(safe.x - 1, safe.center.y)) == -1, "Outside safe area is ignored");

            var red = Note("BadTap"); var blue = Note("GoodTap");
            Call("HandleMobilePress", 1, Left, Now);
            Check(Judged(red) && !Judged(blue), "Left tap judges only red, even with simultaneous blue");
            Call("HandleMobilePress", 2, Right, Now);
            Check(Judged(blue), "Right tap judges blue independently");

            Reset(); var longRed = Note("BadWheelDown"); var laterTap = Note("BadTap", 0.1);
            Call("HandleMobilePress", 1, Left, Now);
            Check(!Judged(longRed) && !Judged(laterTap), "Long-note touch waits for swipe without eating adjacent tap");
            Call("HandleMobileMove", 1, Left + Vector2.up * 2, Now);
            Check(!Judged(longRed), "Finger jitter is not a swipe");
            Call("HandleMobileMove", 1, Left + Vector2.up * (Screen.height * 0.1f), Now);
            Check(Judged(longRed), "Red long note accepts upward swipe in left region");
            var nextLong = Note("BadWheelDown");
            Call("HandleMobileMove", 1, Left + Vector2.right * 60, Now);
            Check(!Judged(nextLong), "One gesture cannot judge multiple notes");

            Reset(); var longBlue = Note("GoodWheelUp");
            Call("HandleMobilePress", 2, Right, Now);
            Call("HandleMobileMove", 2, Right + Vector2.down * (Screen.height * 0.1f), Now);
            Check(Judged(longBlue), "Blue long note accepts downward swipe in right region");

            Reset(); longRed = Note("BadWheelDown"); longBlue = Note("GoodWheelUp");
            Call("HandleMobilePress", 1, Left, Now);
            Call("HandleMobileMove", 1, Right, Now);
            Check(!Judged(longRed) && !Judged(longBlue) && Gestures.Count == 0, "Crossing center cancels gesture without judging either color");
            Call("HandleMobilePress", 1, Left, Now);
            Set("isGamePaused", true);
            Call("HandleMobileMove", 1, Left + Vector2.up * 80, Now);
            Check(!Judged(longRed) && Gestures.Count == 0, "Paused game clears active gestures");

            Reset();
            var rect = (Rect)Call("GetPauseButtonRect", (float)GameType.GetProperty("GuiScale", Flags).GetValue(game), 1f);
            var pause = new Vector2(safe.x + rect.center.x, Screen.height - safe.y - rect.center.y);
            blue = Note("GoodTap");
            Call("HandleMobilePress", 1, pause, Now);
            Check(!Judged(blue) && Get("mobileMenuPress") != null && Gestures.Count == 0, "Pause button queues UI input without judging a note");

            Reset();
            var manager = typeof(InputSystem).GetField("s_Manager", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            manager.GetType().GetProperty("runPlayerUpdatesInEditMode").SetValue(manager, true);
            screen = InputSystem.AddDevice<Touchscreen>();
            Call("SetupMobileInputActions");
            longRed = Note("BadWheelDown"); longBlue = Note("GoodWheelUp");
            Touch(10, UnityEngine.InputSystem.TouchPhase.Began, Left);
            Touch(11, UnityEngine.InputSystem.TouchPhase.Began, Right);
            Check(Gestures.Count == 2, "Input System tracks two simultaneous fingers");
            Touch(10, UnityEngine.InputSystem.TouchPhase.Moved, Left + Vector2.right * (Screen.width * 0.05f));
            Touch(11, UnityEngine.InputSystem.TouchPhase.Moved, Right + Vector2.left * (Screen.width * 0.05f));
            Check(Judged(longRed) && Judged(longBlue), "Real touch position callbacks judge both horizontal swipes");
            Touch(10, UnityEngine.InputSystem.TouchPhase.Ended, Left);
            Touch(11, UnityEngine.InputSystem.TouchPhase.Canceled, Right);
            Check(Gestures.Count == 0, "Ended and canceled touches release pointer state");

            Reset(); longRed = Note("BadWheelDown");
            Touch(12, UnityEngine.InputSystem.TouchPhase.Began, Left);
            Touch(12, UnityEngine.InputSystem.TouchPhase.Ended, Left + Vector2.up * (Screen.height * 0.1f));
            Check(Judged(longRed), "Fast swipe includes final release position");

            Reset(); longRed = Note("BadWheelDown");
            Touch(13, UnityEngine.InputSystem.TouchPhase.Began, Left);
            Touch(13, UnityEngine.InputSystem.TouchPhase.Canceled, Left + Vector2.up * (Screen.height * 0.1f));
            Check(!Judged(longRed) && Gestures.Count == 0, "Canceled swipe never judges a note");

            Reset(); red = Note("BadTap");
            Touch(14, UnityEngine.InputSystem.TouchPhase.Began, Left);
            laterTap = Note("BadTap");
            Touch(14, UnityEngine.InputSystem.TouchPhase.Moved, Left + Vector2.up * (Screen.height * 0.1f));
            Check(Judged(red) && !Judged(laterTap), "Touch phase change does not repeat tap judgement");
            Touch(14, UnityEngine.InputSystem.TouchPhase.Ended, Left);

            Debug.Log("[Mobile Touch Validation] SUCCESS: " + checks + " checks");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }
}
