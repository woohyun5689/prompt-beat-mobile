// Editor-only tests: use the actual input callbacks and game state in an isolated project.
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class MobileSongSwipeValidation
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Type Game = typeof(RhythmGamePrototype);
    private static RhythmGamePrototype game;
    private static Touchscreen touchscreen;
    private static int checks;
    private static object Call(string name, params object[] args) => Game.GetMethod(name, Flags).Invoke(game, args);
    private static void Set(string name, object value) => Game.GetField(name, Flags).SetValue(game, value);
    private static object Get(string name) => Game.GetField(name, Flags).GetValue(game);
    private static int Index => (int)Get("selectedLocalSongIndex");
    private static float Offset => (float)Get("songCarouselOffset");
    private static double Now => InputState.currentTime;
    private static Vector2 Start;
    private static Vector2 LeftEnd;
    private static Vector2 RightEnd;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
        Debug.Log("[Song Swipe PASS] " + message);
    }

    private static void Reset()
    {
        Call("ResetMobileGestures");
        Set("songSelectionVisible", true);
        Set("isLoadingScreenVisible", false);
        Set("isLoadingLocalSong", false);
        Set("isGamePaused", false);
        Set("resultScreenVisible", false);
        Set("isMurekaPromptWindowVisible", false);
        Set("isEditingPrompt", false);
        Set("previewMobileInEditor", true);
        Set("selectedLocalSongIndex", 0);
        Set("songCarouselOffset", 0f);
        Set("songCarouselVelocity", 0f);
        Set("mobileMenuPress", null);
        Call("UpdateMobileLayout");
    }

    private static void Press(int pointer, Vector2 position) => Call("HandleMobilePress", pointer, position, Now);
    private static void Move(int pointer, Vector2 position) => Call("HandleMobileMove", pointer, position, Now);
    private static void Release(int pointer, Vector2 position, bool canceled = false) =>
        Call("HandleMobileRelease", pointer, position, Now, canceled);

    private static void Touch(int pointer, UnityEngine.InputSystem.TouchPhase phase, Vector2 position)
    {
        InputSystem.QueueStateEvent(touchscreen, new TouchState { touchId = pointer, phase = phase, position = position });
        typeof(InputSystem).GetMethod("Update", BindingFlags.Static | BindingFlags.NonPublic,
            null, new[] { typeof(InputUpdateType) }, null).Invoke(null, new object[] { InputUpdateType.Dynamic });
    }

    public static void Validate()
    {
        GameObject root = new GameObject("Song swipe validation");
        try
        {
            game = root.AddComponent<RhythmGamePrototype>();
            Type entryType = Game.GetNestedType("LocalSongEntry", BindingFlags.NonPublic);
            IList songs = (IList)Get("localSongs");
            for (int i = 0; i < 3; i++)
            {
                object entry = Activator.CreateInstance(entryType);
                entryType.GetField("Name", Flags).SetValue(entry, "Validation song " + i);
                songs.Add(entry);
            }
            Reset();
            Rect content = (Rect)Get("mobileContentGuiRect");
            float fit = (float)Game.GetMethod("GetSongSelectFit", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { content.width, content.height, true });
            float offsetY = (content.height - 941f * fit) * 0.5f;
            Start = new Vector2(content.center.x, Screen.height - content.y - offsetY - 350f * fit);
            LeftEnd = Start + Vector2.left * (content.width * 0.16f);
            RightEnd = Start + Vector2.right * (content.width * 0.16f);

            Press(1, Start);
            Check(Get("mobileMenuPress") == null && Get("mobileSongSelectGesture") != null,
                "Menu touch waits for release before activating a button");
            Move(1, LeftEnd);
            Check(Index == 0 && Offset > 0f, "Left drag follows finger without selecting early");
            float dragOffset = Offset;
            Call("UpdateMobileLayout"); Call("UpdateSongCarousel");
            Check(Get("mobileSongSelectGesture") != null && Offset == dragOffset,
                "Layout and spring updates preserve the active drag");
            Release(1, LeftEnd);
            Check(Index == 1 && Mathf.Abs(Offset - (dragOffset - 1f)) < 0.001f,
                "Left swipe selects next song with a continuous card animation");
            Check(Get("mobileMenuPress") == null && Get("mobileSongSelectGesture") == null,
                "Completed swipe clears pointer and never queues a button tap");
            Release(1, LeftEnd);
            Check(Index == 1, "One gesture changes only one song");

            Reset(); Set("songCarouselOffset", 0.8f); Press(1, Start);
            Set("songCarouselOffset", 0.2f); Move(1, LeftEnd);
            Check(Mathf.Abs(Offset - (0.2f + dragOffset)) < 0.001f,
                "Starting a new drag during settling does not jump back to the press-time offset");
            Release(1, LeftEnd);

            Reset(); Press(2, Start); Move(2, RightEnd); Release(2, RightEnd);
            Check(Index == 2, "Right swipe selects previous song and wraps at the first song");
            Reset(); Set("selectedLocalSongIndex", 2); Press(3, Start); Release(3, LeftEnd);
            Check(Index == 0, "Fast swipe includes final release position and wraps at the last song");

            Reset(); Vector2 shortEnd = Start + Vector2.left * (content.height * 0.03f);
            Press(4, Start); Move(4, shortEnd); Release(4, shortEnd);
            Check(Index == 0 && Get("mobileMenuPress") == null, "Short drag returns without selecting or clicking");
            Reset(); Vector2 verticalEnd = Start + Vector2.up * (content.height * 0.2f);
            Press(5, Start); Move(5, verticalEnd); Release(5, verticalEnd);
            Check(Index == 0 && Get("mobileMenuPress") == null, "Vertical motion does not change songs or activate controls");
            Reset(); Press(6, Start); Move(6, LeftEnd); Release(6, LeftEnd, true);
            Check(Index == 0 && Get("mobileSongSelectGesture") == null && Get("mobileMenuPress") == null,
                "Canceled drag does not select or queue a tap");

            Reset(); Press(7, Start); Release(7, Start + Vector2.right * 2f);
            Check(Index == 0 && Get("mobileMenuPress") != null,
                "A tap with finger jitter still queues normal menu input on release");
            Reset(); Vector2 bottom = new Vector2(Start.x, Screen.height - content.y - offsetY - 868f * fit);
            Press(8, bottom); Move(8, bottom + Vector2.left * content.width * 0.24f);
            Release(8, bottom + Vector2.left * content.width * 0.24f);
            Check(Index == 0 && Get("mobileMenuPress") == null,
                "Dragging across the PLAY/difficulty row does not swipe or accidentally click");
            Reset(); Set("isLoadingLocalSong", true); Press(9, Start); Release(9, LeftEnd);
            Check(Index == 0, "Loading a song blocks carousel gestures");
            Reset(); Set("isMurekaPromptWindowVisible", true); Press(10, Start); Release(10, LeftEnd);
            Check(Index == 0 && Get("mobileSongSelectGesture") == null, "Prompt overlay blocks carousel gestures");
            Reset(); Press(11, Start); Press(12, Start); Release(12, RightEnd);
            Check(Index == 0 && Get("mobileSongSelectGesture") != null, "Second finger cannot take over the drag");
            Release(11, LeftEnd);
            Check(Index == 1, "Primary finger alone commits the swipe");
            Reset(); Press(13, Start); Move(13, LeftEnd); Call("OnApplicationFocus", false); Release(13, LeftEnd);
            Check(Index == 0 && Get("mobileSongSelectGesture") == null, "Focus loss cancels unfinished menu gestures");
            Reset(); Set("previewMobileInEditor", false); Press(14, Start); Release(14, LeftEnd);
            Check(Index == 0, "Desktop input retains its existing behavior");

            Reset(); var manager = typeof(InputSystem).GetField("s_Manager", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            manager.GetType().GetProperty("runPlayerUpdatesInEditMode").SetValue(manager, true);
            touchscreen = InputSystem.AddDevice<Touchscreen>();
            Call("SetupMobileInputActions");
            Touch(20, UnityEngine.InputSystem.TouchPhase.Began, Start);
            Touch(20, UnityEngine.InputSystem.TouchPhase.Moved, LeftEnd);
            Check(Index == 0 && Offset > 0f, "Real Input System move callback updates drag without resetting its start");
            Touch(20, UnityEngine.InputSystem.TouchPhase.Ended, LeftEnd);
            Check(Index == 1 && Get("mobileMenuPress") == null, "Real touch release advances exactly one song");
            Reset(); Touch(21, UnityEngine.InputSystem.TouchPhase.Began, Start);
            Touch(21, UnityEngine.InputSystem.TouchPhase.Ended, RightEnd);
            Check(Index == 2, "Real fast swipe uses release coordinates");
            Reset(); Touch(22, UnityEngine.InputSystem.TouchPhase.Began, Start);
            Touch(22, UnityEngine.InputSystem.TouchPhase.Moved, LeftEnd);
            Touch(22, UnityEngine.InputSystem.TouchPhase.Canceled, LeftEnd);
            Check(Index == 0 && Get("mobileSongSelectGesture") == null, "Real canceled touch never commits selection");
            Reset(); Touch(23, UnityEngine.InputSystem.TouchPhase.Began, Start);
            Touch(23, UnityEngine.InputSystem.TouchPhase.Ended, Start);
            Check(Get("mobileMenuPress") != null && Index == 0, "Real menu tap queues normal button input");
            Debug.Log("[Song Swipe Validation] SUCCESS: " + checks + " checks");
        }
        finally
        {
            Call("DisposeMobileInputActions");
            if (touchscreen != null) InputSystem.RemoveDevice(touchscreen);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    public static void ValidateAndRunTouchTests()
    {
        try
        {
            Validate();
            MobileTouchValidation.Run();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorApplication.Exit(1);
        }
    }
}
