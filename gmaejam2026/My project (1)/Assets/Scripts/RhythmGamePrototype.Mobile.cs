using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

public sealed partial class RhythmGamePrototype
{
    [Header("Mobile")]
    [SerializeField] private bool enableMobileControls = true;
    [SerializeField] private bool previewMobileInEditor;

    private InputAction mobileTouchAction;
    private float mobileBackdropScale = -1f;
    private float mobileBackdropAspect;
    private float mobileBackdropViewSize;
    private Vector2 mobileCameraScreen;
    private Rect mobileCameraSafe;

    private void FitMobileCameraAfterResize(float target)
    {
        Vector2 screen = new Vector2(Screen.width, Screen.height);
        Rect safe = MobileScreenLayout.SafeArea;
        if (screen != mobileCameraScreen || safe != mobileCameraSafe)
        {
            // Device rotation and fold/unfold must not briefly crop the play field
            // while the normal song-selection zoom animation catches up.
            gameCamera.orthographicSize = target;
            mobileCameraScreen = screen;
            mobileCameraSafe = safe;
        }
    }

    private void LateUpdate()
    {
        if (!UseMobileLayout || gameCamera == null) return;
        // The strongest hit shake moves the camera by 0.115 world units. Keep
        // extra artwork beyond every display edge during both shakes and zooms.
        const float backgroundOverscan = 0.15f;
        float backgroundScale = Mathf.Max(1f, (gameCamera.orthographicSize + backgroundOverscan) / GameplayCameraSize);
        if (!Mathf.Approximately(backgroundScale, mobileBackdropScale)
            || !Mathf.Approximately(gameCamera.aspect, mobileBackdropAspect)
            || !Mathf.Approximately(gameCamera.orthographicSize, mobileBackdropViewSize))
        {
            mobileBackdropScale = backgroundScale;
            mobileBackdropAspect = gameCamera.aspect;
            mobileBackdropViewSize = gameCamera.orthographicSize;
            foreach (ParallaxLayer layer in parallaxLayers)
            {
                if (layer.FirstTile == null || layer.SecondTile == null) continue;
                SpriteRenderer renderer = layer.FirstTile.GetComponent<SpriteRenderer>();
                if (renderer == null || renderer.sprite == null) continue;
                Vector2 size = renderer.sprite.bounds.size;
                layer.FirstTile.localScale = layer.SecondTile.localScale = Vector3.one * backgroundScale;
                layer.TileWidth = size.x * backgroundScale - 0.01f;
                layer.CenterY = layer.FirstTile.name.StartsWith("BG") ? 0f
                    : (layer.FirstTile.name.StartsWith("MG1") ? 5f - size.y * 0.5f : -5f + size.y * 0.5f) * backgroundScale;
                float left = -gameCamera.orthographicSize * gameCamera.aspect - backgroundOverscan;
                layer.FirstTile.localPosition = new Vector3(left + layer.TileWidth * 0.5f, layer.CenterY, 0f);
                layer.SecondTile.localPosition = layer.FirstTile.localPosition + Vector3.right * layer.TileWidth;
            }
        }

        if (showGameplayCharacter && !songSelectionVisible && !resultScreenVisible && !isLoadingScreenVisible && characterAnimation != null)
            MobileScreenLayout.FitWorldCharacter(gameCamera, characterAnimation.GetComponent<MeshRenderer>(), false, 0.9f);

        if (loadingScreenRoot != null && loadingScreenRoot.activeSelf)
        {
            Transform gradient = loadingScreenRoot.transform.Find("Loading Gradient");
            if (gradient != null)
                gradient.localScale = new Vector3(gameCamera.orthographicSize * gameCamera.aspect * 2.3f / 4f,
                    gameCamera.orthographicSize * 2.2f / 256f, 1f);
        }
    }
    private InputAction mobileTouchPositionAction;
    private InputAction mobileMouseAction;
    private InputAction mobileMousePositionAction;
    private readonly float[] mobileRegionFlashUntil = new float[2];
    private readonly Dictionary<int, MobileGesture> mobileGestures = new Dictionary<int, MobileGesture>();
    private const int MobileMousePointer = -1;
    private sealed class MobileGesture
    {
        public Vector2 Start;
        public int Region;
        public bool Consumed;
    }
    private Rect mobileSafeGuiRect;
    private Rect mobileContentGuiRect;
    private Vector2? mobileMenuPress;
    private MobileSongSelectGesture mobileSongSelectGesture;
    private sealed class MobileSongSelectGesture
    {
        public int Pointer;
        public Vector2 Start;
        public float StartOffset;
        public bool CanSwipe;
        public bool IsDragging;
        public bool SuppressTap;
    }

    private bool CanUseSongSelectionTouch => songSelectionVisible
        && !isLoadingScreenVisible && !resultScreenVisible && !isGamePaused
        && !isMurekaPromptWindowVisible && !isEditingPrompt && !settingsVisible && !syncPracticeActive;

    private void ConfigureMobileRuntime()
    {
        if (Application.isMobilePlatform)
        {
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
        }
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) SuspendSyncPractice();
        if (paused) RhythmGameSettings.Save();
        if (paused && Application.isMobilePlatform)
        {
            mobileMenuPress = null;
            ResetMobileGestures();
            PauseGame();
            if (songPreviewSource != null)
            {
                songPreviewSource.Stop();
            }
        }
    }

    private bool UseMobileLayout => enableMobileControls
        && (MobileScreenLayout.Enabled || (Application.isEditor && previewMobileInEditor));
    private bool ShowMobileTouchRegions => UseMobileLayout
        && !songSelectionVisible && !resultScreenVisible && !isLoadingScreenVisible && !isGamePaused;
    private float GuiWidth => UseMobileLayout ? mobileContentGuiRect.width : Screen.width;
    private float GuiHeight => UseMobileLayout ? mobileContentGuiRect.height : Screen.height;
    private float GuiScale => UseMobileLayout
        ? Mathf.Max(0.1f, Mathf.Min(GuiWidth / 1280f, GuiHeight / 720f))
        : Mathf.Clamp(Screen.height / 720f, 0.72f, 1.35f);

    private void UpdateMobileLayout()
    {
        Rect safe = UseMobileLayout ? MobileScreenLayout.SafeArea : new Rect(0f, 0f, Screen.width, Screen.height);
        if (safe.width <= 0f || safe.height <= 0f)
        {
            safe = new Rect(0f, 0f, Screen.width, Screen.height);
        }

        // Screen coordinates start at the bottom; IMGUI starts at the top.
        Rect nextSafeRect = new Rect(safe.x, Screen.height - safe.yMax, safe.width, safe.height);
        if (mobileSafeGuiRect != nextSafeRect || !UseMobileLayout)
        {
            ResetMobileGestures();
        }
        if (!CanReceiveRhythmInput()) mobileGestures.Clear();
        if (!CanUseSongSelectionTouch) mobileSongSelectGesture = null;
        mobileSafeGuiRect = nextSafeRect;
        mobileContentGuiRect = GetMobileContentGuiRect(mobileSafeGuiRect, Screen.width, songSelectionVisible || resultScreenVisible || isGamePaused);

        if (gameCamera != null)
        {
            // The world fills the display; only interactive UI uses the safe area.
            gameCamera.rect = new Rect(0f, 0f, 1f, 1f);
        }
    }

    private static Rect GetMobileContentGuiRect(Rect safe, int screenWidth, bool centerHorizontally)
    {
        if (!centerHorizontally)
            return safe;

        // An asymmetric camera cutout must not shift the song carousel off-center.
        float inset = Mathf.Max(safe.xMin, screenWidth - safe.xMax);
        return new Rect(inset, safe.y, Mathf.Max(1f, screenWidth - inset * 2f), safe.height);
    }

    private static Rect GetMobileSongSelectHeaderRect(int screenWidth, float fit)
    {
        return new Rect((screenWidth - 600f * fit) * 0.5f, 0f, 600f * fit, 84f * fit);
    }

    private void OnGUI()
    {
        UpdateMobileLayout();
        if (!UseMobileLayout)
        {
            DrawGameGui();
            return;
        }

        if (resultScreenVisible && !isLoadingScreenVisible)
        {
            EnsureGuiStyles();
            DrawResultScoreBackdrop(new Rect(0f, 0f, Screen.width, Screen.height), Mathf.Min(GuiWidth / 1920f, GuiHeight / 1080f));
        }
        else if (songSelectionVisible && !isLoadingScreenVisible)
        {
            // The header art has an open upper edge and belongs against the display top.
            EnsureGuiStyles();
            EnsureSongSelectUiTextures();
            DrawSongSelectBackdrop(new Rect(0f, 0f, Screen.width, Screen.height));
            float fit = GetSongSelectFit(GuiWidth, GuiHeight, true);
            Rect titleRect = GetMobileSongSelectHeaderRect(Screen.width, fit);
            titleRect.y = mobileSafeGuiRect.y;
            if (uiSelectMusicTitle != null)
                GUI.DrawTexture(titleRect, uiSelectMusicTitle, ScaleMode.StretchToFill);
            else
            {
                DrawNeonPanel(titleRect, new Color(0.12f, 0.02f, 0.22f, 0.96f), GoodColor, fit);
                GUI.Label(titleRect, "SELECT MUSIC", CreateSongSelectStyle(36f, fit,
                    TextAnchor.MiddleCenter, FontStyle.Bold, WhiteColor));
            }
        }

        if (isGamePaused && !isLoadingScreenVisible)
            DrawRect(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.30f, 0.05f, 0.27f, 0.62f));

        if (settingsVisible && songSelectionVisible && !isLoadingScreenVisible)
            DrawSettingsSafeAreaDim();

        GUI.BeginGroup(mobileContentGuiRect);
        try
        {
            if (ShowMobileTouchRegions)
            {
                DrawMobileTouchRegions();
            }
            DrawGameGui();
        }
        finally
        {
            GUI.EndGroup();
            if (Event.current.type == EventType.Repaint)
            {
                mobileMenuPress = null;
            }
        }
    }

    private void DrawMobileTouchRegions()
    {
        float halfWidth = GuiWidth * 0.5f;
        float scale = GuiScale;
        GUIStyle label = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = Mathf.Max(12, Mathf.RoundToInt(18f * scale))
        };
        for (int i = 0; i < 2; i++)
        {
            Color color = i == 0 ? BadColor : GoodColor;
            float opacity = Time.unscaledTime < mobileRegionFlashUntil[i] ? 0.12f : 0.025f;
            DrawRect(new Rect(i * halfWidth, 0f, halfWidth, GuiHeight), new Color(color.r, color.g, color.b, opacity));
            label.normal.textColor = Color.Lerp(color, Color.white, 0.55f);
            GUI.Label(new Rect(i * halfWidth, GuiHeight - 100f * scale, halfWidth, 30f * scale),
                i == 0 ? "빨강 · 터치 / 롱노트 밀기" : "파랑 · 터치 / 롱노트 밀기", label);
        }
        DrawRect(new Rect(halfWidth - scale * 0.5f, 130f * scale, scale,
            Mathf.Max(0f, GuiHeight - 245f * scale)), new Color(1f, 1f, 1f, 0.16f));
    }

    private void SetupMobileInputActions()
    {
        // PassThrough dispatches every finger independently, including simultaneous presses.
        mobileTouchAction = new InputAction("Mobile Touch", InputActionType.PassThrough, "<Touchscreen>/touch*/press");
        mobileTouchAction.performed += OnMobileTouch;
        mobileTouchAction.Enable();
        mobileTouchPositionAction = new InputAction("Mobile Swipe", InputActionType.PassThrough, "<Touchscreen>/touch*/position");
        mobileTouchPositionAction.performed += OnMobileTouchPosition;
        mobileTouchPositionAction.Enable();
        mobileMouseAction = new InputAction("Mobile Preview Click", InputActionType.PassThrough, "<Mouse>/leftButton");
        mobileMouseAction.performed += OnMobilePreviewClick;
        mobileMouseAction.Enable();
        mobileMousePositionAction = new InputAction("Mobile Preview Swipe", InputActionType.PassThrough, "<Mouse>/position");
        mobileMousePositionAction.performed += OnMobilePreviewPosition;
        mobileMousePositionAction.Enable();
    }

    private void OnMobileTouch(InputAction.CallbackContext context)
    {
        if (context.control.parent is TouchControl touch)
        {
            int pointer = touch.touchId.ReadValue();
            if (context.ReadValue<float>() > 0.5f)
            {
                // TouchPressControl is backed by phase: Began -> Moved can
                // dispatch again while still pressed. Do not restart a swipe.
                if (touch.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Began)
                    HandleMobilePress(pointer, touch.position.ReadValue(), context.time);
            }
            else
            {
                HandleMobileRelease(pointer, touch.position.ReadValue(), context.time,
                    touch.phase.ReadValue() != UnityEngine.InputSystem.TouchPhase.Ended);
            }
        }
    }

    private void OnMobileTouchPosition(InputAction.CallbackContext context)
    {
        if (context.control.parent is TouchControl touch && touch.press.isPressed)
            HandleMobileMove(touch.touchId.ReadValue(), touch.position.ReadValue(), context.time);
    }

    private void OnMobilePreviewClick(InputAction.CallbackContext context)
    {
        if (Application.isEditor && previewMobileInEditor && Mouse.current != null)
        {
            if (context.ReadValue<float>() > 0.5f)
                HandleMobilePress(MobileMousePointer, Mouse.current.position.ReadValue(), context.time);
            else
            {
                HandleMobileRelease(MobileMousePointer, Mouse.current.position.ReadValue(), context.time, false);
            }
        }
    }

    private void OnMobilePreviewPosition(InputAction.CallbackContext context)
    {
        if (Application.isEditor && previewMobileInEditor && Mouse.current != null && Mouse.current.leftButton.isPressed)
            HandleMobileMove(MobileMousePointer, context.ReadValue<Vector2>(), context.time);
    }

    private int GetMobileRegion(Vector2 guiPosition)
    {
        if (!mobileContentGuiRect.Contains(guiPosition)) return -1;
        return guiPosition.x < mobileContentGuiRect.center.x ? 0 : 1;
    }

    private void HandleMobilePress(int pointer, Vector2 screenPosition, double inputTime)
    {
        if (!UseMobileLayout)
        {
            return;
        }

        UpdateMobileLayout();
        mobileGestures.Remove(pointer);
        Vector2 guiPosition = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
        int region = GetMobileRegion(guiPosition);
        if (region < 0) return;

        Vector2 localPosition = guiPosition - mobileContentGuiRect.position;
        if (BeginSyncPracticeControlTouch(pointer, localPosition)) return;
        if (settingsVisible)
        {
            BeginSettingsTouch(pointer, localPosition, inputTime);
            return;
        }
        if (CanUseSongSelectionTouch)
        {
            // Queue menu taps on release, so a drag cannot also press an arrow or PLAY.
            if (mobileSongSelectGesture == null)
            {
                float fit = GetSongSelectFit(GuiWidth, GuiHeight, true);
                float offsetY = (GuiHeight - 941f * fit) * 0.5f;
                Rect carouselArea = new Rect(0f, offsetY + 100f * fit, GuiWidth, 484f * fit);
                mobileSongSelectGesture = new MobileSongSelectGesture
                {
                    Pointer = pointer, Start = guiPosition,
                    CanSwipe = localSongs.Count > 1 && !isLoadingLocalSong && carouselArea.Contains(localPosition)
                };
                mobileMenuPress = null;
            }
            return;
        }
        if (!ShowMobileTouchRegions || (!syncPracticeActive && GetPauseButtonRect(GuiScale, IntroProgress(
            Mathf.Max(0f, Time.unscaledTime - gameplayIntroStartTime), 0.38f, 0.42f)).Contains(localPosition)))
        {
            mobileMenuPress = guiPosition;
            return;
        }

        if (!CanReceiveRhythmInput()) return;
        var gesture = new MobileGesture { Start = guiPosition, Region = region };
        mobileGestures[pointer] = gesture;
        double songTime = ConvertInputTimeToJudgeSongTime(inputTime);
        Note target = FindMobileNote(region, songTime);
        // A long note waits for movement. Its initial touch must not consume a
        // nearby tap, and a successful tap cannot also become a long-note hit.
        if (target != null && !IsWheelNote(target.Kind))
        {
            gesture.Consumed = true;
            JudgeMobileNote(target, songTime, region);
        }
    }

    private void HandleMobileMove(int pointer, Vector2 screenPosition, double inputTime)
    {
        if (!UseMobileLayout)
        {
            ResetMobileGestures();
            return;
        }
        UpdateMobileLayout();
        if (MoveSyncPracticeControlTouch(pointer, new Vector2(screenPosition.x, Screen.height - screenPosition.y) - mobileContentGuiRect.position)) return;
        if (settingsVisible)
        {
            MoveSettingsTouch(pointer, new Vector2(screenPosition.x, Screen.height - screenPosition.y) - mobileContentGuiRect.position);
            return;
        }
        if (CanUseSongSelectionTouch)
        {
            UpdateMobileSongSelectDrag(pointer, screenPosition);
            return;
        }
        if (!CanReceiveRhythmInput())
        {
            ResetMobileGestures();
            return;
        }
        if (!mobileGestures.TryGetValue(pointer, out MobileGesture gesture) || gesture.Consumed) return;
        Vector2 guiPosition = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
        // Keep the whole gesture in its original color region, even with two fingers.
        if (GetMobileRegion(guiPosition) != gesture.Region)
        {
            mobileGestures.Remove(pointer);
            return;
        }
        float threshold = Mathf.Max(12f, mobileContentGuiRect.height * 0.035f);
        if ((guiPosition - gesture.Start).sqrMagnitude < threshold * threshold) return;
        gesture.Consumed = true;
        double songTime = ConvertInputTimeToJudgeSongTime(inputTime);
        Note target = FindMobileNote(gesture.Region, songTime);
        if (target != null && IsWheelNote(target.Kind))
            JudgeMobileNote(target, songTime, gesture.Region);
    }

    private void UpdateMobileSongSelectDrag(int pointer, Vector2 screenPosition)
    {
        MobileSongSelectGesture gesture = mobileSongSelectGesture;
        if (gesture == null || gesture.Pointer != pointer) return;
        Vector2 guiPosition = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
        Vector2 delta = guiPosition - gesture.Start;
        float tolerance = Mathf.Max(10f, GuiHeight * 0.012f);
        if (delta.sqrMagnitude <= tolerance * tolerance) return;
        gesture.SuppressTap = true;
        if (!gesture.CanSwipe || isLoadingLocalSong) return;
        if (!gesture.IsDragging && Mathf.Abs(delta.y) > Mathf.Abs(delta.x))
        {
            gesture.CanSwipe = false;
            return;
        }
        if (!gesture.IsDragging)
        {
            gesture.StartOffset = songCarouselOffset;
            songCarouselVelocity = 0f;
        }
        gesture.IsDragging = true;
        float step = GetSongCarouselStep(GuiWidth, GetSongSelectFit(GuiWidth, GuiHeight, true), true);
        songCarouselOffset = Mathf.Clamp(gesture.StartOffset - delta.x / Mathf.Max(1f, step), -0.95f, 0.95f);
    }

    private void HandleMobileRelease(int pointer, Vector2 screenPosition, double inputTime, bool canceled)
    {
        if (EndSyncPracticeControlTouch(pointer, new Vector2(screenPosition.x, Screen.height - screenPosition.y) - mobileContentGuiRect.position, canceled)) return;
        if (settingsVisible)
        {
            EndSettingsTouch(pointer, new Vector2(screenPosition.x, Screen.height - screenPosition.y) - mobileContentGuiRect.position, canceled);
            return;
        }
        if (!canceled) HandleMobileMove(pointer, screenPosition, inputTime);
        MobileSongSelectGesture gesture = mobileSongSelectGesture;
        if (gesture != null && gesture.Pointer == pointer)
        {
            mobileSongSelectGesture = null;
            if (!canceled && UseMobileLayout && CanUseSongSelectionTouch)
            {
                Vector2 guiPosition = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
                Vector2 delta = guiPosition - gesture.Start;
                float threshold = Mathf.Max(36f, GuiHeight * 0.08f);
                if (gesture.IsDragging && gesture.CanSwipe && localSongs.Count > 1 && !isLoadingLocalSong
                    && Mathf.Abs(delta.x) >= threshold && Mathf.Abs(delta.x) > Mathf.Abs(delta.y) * 1.2f)
                {
                    if (Application.isPlaying) PlayUiClickSound();
                    SelectSongOffset(delta.x < 0f ? 1 : -1);
                }
                else if (!gesture.SuppressTap && mobileContentGuiRect.Contains(guiPosition))
                {
                    mobileMenuPress = guiPosition;
                }
            }
        }
        mobileGestures.Remove(pointer);
    }

    private Note FindMobileNote(int region, double songTime)
    {
        Note closest = null;
        double bestDelta = double.MaxValue;
        foreach (Note note in notes)
        {
            bool red = note.Kind == NoteKind.BadTap || note.Kind == NoteKind.BadWheelDown;
            if (note.Judged || red != (region == 0)) continue;
            double delta = System.Math.Abs(songTime - note.HitSongTime);
            if (delta <= GetMissInputWindow(note.Kind) && delta < bestDelta)
            {
                closest = note;
                bestDelta = delta;
            }
        }
        return closest;
    }

    private void JudgeMobileNote(Note note, double songTime, int region)
    {
        mobileRegionFlashUntil[region] = Time.unscaledTime + 0.1f;
        if (System.Math.Abs(songTime - note.HitSongTime) <= GetHitWindow(note.Kind))
            ApplyHit(note, songTime);
        else
            ApplyMiss(note);
    }

    private void ResetMobileGestures()
    {
        mobileGestures.Clear();
        mobileSongSelectGesture = null;
        ResetSettingsPointer();
        syncPracticePointer = null;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
        {
            SuspendSyncPractice();
            RhythmGameSettings.Save();
            if (settingsVisible) GUIUtility.hotControl = 0;
            mobileMenuPress = null;
            ResetMobileGestures();
        }
    }

    private bool GameGuiButton(Rect rect, string text)
    {
        return GameGuiButton(rect, new GUIContent(text), GUI.skin.button);
    }

    private bool GameGuiButton(Rect rect, GUIContent content, GUIStyle style)
    {
        bool clicked = GUI.Button(rect, content, style);
        if (!UseMobileLayout)
        {
            return clicked;
        }

        // Runtime IMGUI receives no touch events with Input System-only handling.
        // Convert the queued touch through the current GUI group and animation matrix.
        if (GUI.enabled && Event.current.type == EventType.Repaint && mobileMenuPress.HasValue
            && rect.Contains(GUIUtility.ScreenToGUIPoint(mobileMenuPress.Value)))
        {
            mobileMenuPress = null;
            return true;
        }

        return false;
    }

    private void DisposeMobileInputActions()
    {
        ResetMobileGestures();
        if (mobileTouchAction != null)
        {
            mobileTouchAction.performed -= OnMobileTouch;
            mobileTouchAction.Dispose();
        }
        if (mobileMouseAction != null)
        {
            mobileMouseAction.performed -= OnMobilePreviewClick;
            mobileMouseAction.Dispose();
        }
        if (mobileTouchPositionAction != null)
        {
            mobileTouchPositionAction.performed -= OnMobileTouchPosition;
            mobileTouchPositionAction.Dispose();
        }
        if (mobileMousePositionAction != null)
        {
            mobileMousePositionAction.performed -= OnMobilePreviewPosition;
            mobileMousePositionAction.Dispose();
        }
    }
}
