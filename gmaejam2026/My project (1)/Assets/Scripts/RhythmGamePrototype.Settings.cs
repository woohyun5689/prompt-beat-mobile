using UnityEngine;

public sealed partial class RhythmGamePrototype
{
    private bool settingsVisible;
    private Texture2D settingsGearTexture;
    private int? settingsPointer;
    private int settingsDragRow = -1;
    private Vector2 settingsPressPosition;
    private bool settingsTapCanceled;
    private static readonly Color SettingsInk = new Color(0.28f, 0.17f, 0.38f);
    private static readonly Color SettingsAccent = new Color(0.65f, 0.35f, 0.88f);
    private static readonly Color SettingsWindowAccent = new Color(0.96f, 0.24f, 0.76f);
    private static readonly Color SettingsHint = new Color(0.84f, 0.77f, 0.94f);
    private static readonly Color SettingsScrim = new Color(0.18f, 0.04f, 0.24f, 0.62f);

    private void ApplyAudioSettings()
    {
        float music = RhythmGameSettings.MusicVolume;
        float effects = RhythmGameSettings.EffectsVolume;
        if (musicSource != null) musicSource.volume = 0.72f * music;
        if (songPreviewSource != null) songPreviewSource.volume = SongPreviewVolume * music;
        if (hitSoundSource != null) hitSoundSource.volume = effects;
        if (longScratchSoundSource != null) longScratchSoundSource.volume = effects;
        if (metronomeSource != null) metronomeSource.volume = 0.9f * effects;
    }

    private void OpenSettings()
    {
        settingsVisible = true;
        mobileMenuPress = null;
        ResetMobileGestures();
    }

    private void CloseSettings()
    {
        settingsVisible = false;
        GUIUtility.hotControl = 0;
        mobileMenuPress = null;
        ResetMobileGestures();
        RhythmGameSettings.Save();
    }

    private Rect GetSettingsButtonRect()
    {
        float size = Mathf.Clamp(72f * GuiScale, 48f, 100f);
        float margin = 16f * GuiScale;
        return new Rect(GuiWidth - size - margin, margin, size, size);
    }

    private void DrawSettingsEntry()
    {
        Rect rect = GetSettingsButtonRect();
        if (settingsGearTexture == null)
            settingsGearTexture = Resources.Load<Texture2D>("UI/settings_gear_gradient");
        bool previousEnabled = GUI.enabled;
        GUI.enabled = previousEnabled && !settingsVisible && !syncPracticeActive && !isMurekaPromptWindowVisible && !isLoadingLocalSong;
        if (settingsGearTexture != null)
        {
            // The approved PNG includes generous transparent margins; crop those in UV space.
            GUI.DrawTextureWithTexCoords(rect, settingsGearTexture, new Rect(0.17f, 0.16f, 0.66f, 0.66f), true);
        }
        else GUI.Label(rect, "설정", CreateSongSelectStyle(22f, GuiScale, TextAnchor.MiddleCenter, FontStyle.Bold, Color.white));
        if (GameGuiButton(rect, new GUIContent("", "설정"), GUIStyle.none))
        {
            PlayUiClickSound();
            OpenSettings();
        }
        GUI.enabled = previousEnabled;
    }

    private Rect GetSettingsPanelRect()
    {
        float scale = Mathf.Min(1.35f, (GuiWidth - 32f) / 760f, (GuiHeight - 32f) / 580f);
        return new Rect((GuiWidth - 760f * scale) * 0.5f, (GuiHeight - 580f * scale) * 0.5f,
            760f * scale, 580f * scale);
    }

    private Rect SettingsRect(float x, float y, float width, float height)
    {
        Rect panel = GetSettingsPanelRect();
        float scale = panel.width / 760f;
        return new Rect(panel.x + x * scale, panel.y + y * scale, width * scale, height * scale);
    }

    private Rect GetSettingsSliderRect(int row)
    {
        return SettingsRect(118f, GetSettingsSliderY(row), 524f, 48f);
    }

    private float GetSettingsSliderY(int row) => row == 0 ? 177f : row == 1 ? 302f : 412f;

    private static void SettingsFill(Rect rect, Color color, float radius)
    {
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, radius);
    }

    private void SettingsLabel(float x, float y, float width, float height, string text,
        float size, Color color, TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        GUI.Label(SettingsRect(x, y, width, height), text, CreateSongSelectStyle(size,
            GetSettingsPanelRect().width / 760f, alignment, FontStyle.Bold, color));
    }

    private bool SettingsButton(float x, float y, float width, float height, string text, bool primary = false)
    {
        Rect rect = SettingsRect(x, y, width, height);
        float scale = GetSettingsPanelRect().width / 760f;
        Texture2D texture = primary ? uiLevelSelectButton : uiLevelButton;
        if (texture != null) DrawSettingsPillTexture(rect, texture);
        else SettingsFill(rect, primary ? SettingsWindowAccent : Color.white, 20f * scale);
        if (text == "−" || text == "+")
        {
            DrawRect(new Rect(rect.center.x - 6f * scale, rect.center.y - 1.5f * scale, 12f * scale, 3f * scale), SettingsInk);
            if (text == "+") DrawRect(new Rect(rect.center.x - 1.5f * scale, rect.center.y - 6f * scale, 3f * scale, 12f * scale), SettingsInk);
        }
        else GUI.Label(rect, text, CreateSongSelectStyle(21f, scale, TextAnchor.MiddleCenter,
            FontStyle.Bold, primary ? Color.white : SettingsInk));
        return GameGuiButton(rect, GUIContent.none, GUIStyle.none);
    }

    private static void DrawSettingsPillTexture(Rect rect, Texture2D texture)
    {
        // Only stretch the pill horizontally, retaining its original continuous vertical shading.
        float u = 0.25f;
        float edge = Mathf.Min(rect.width * 0.5f, rect.height * texture.width / texture.height * u);
        float x0 = Mathf.Round(rect.x), x1 = Mathf.Round(rect.x + edge);
        float x2 = Mathf.Round(rect.xMax - edge), x3 = Mathf.Round(rect.xMax);
        GUI.DrawTextureWithTexCoords(new Rect(x0, rect.y, x1 - x0, rect.height), texture, new Rect(0, 0, u, 1));
        if (x2 > x1) GUI.DrawTextureWithTexCoords(new Rect(x1, rect.y, x2 - x1, rect.height), texture, new Rect(u, 0, 1f - 2f * u, 1));
        GUI.DrawTextureWithTexCoords(new Rect(x2, rect.y, x3 - x2, rect.height), texture, new Rect(1f - u, 0, u, 1));
    }

    // Keep the original artwork's corners and bevels when fitting a taller panel or wider pill.
    private static void DrawSettingsSlicedTexture(Rect rect, Texture2D texture, float sourceBorder, float border)
    {
        float edge = Mathf.Min(border, rect.width * 0.5f, rect.height * 0.5f);
        float u = Mathf.Min(sourceBorder / texture.width, 0.49f);
        float v = Mathf.Min(sourceBorder / texture.height, 0.49f);
        for (int row = 0; row < 3; row++)
        {
            float y = row == 0 ? rect.y : row == 1 ? rect.y + edge : rect.yMax - edge;
            float height = row == 1 ? rect.height - edge * 2f : edge;
            float uvY = row == 0 ? 1f - v : row == 1 ? v : 0f;
            float uvHeight = row == 1 ? 1f - v * 2f : v;
            for (int column = 0; column < 3; column++)
            {
                float x = column == 0 ? rect.x : column == 1 ? rect.x + edge : rect.xMax - edge;
                float width = column == 1 ? rect.width - edge * 2f : edge;
                float uvX = column == 0 ? 0f : column == 1 ? u : 1f - u;
                float uvWidth = column == 1 ? 1f - u * 2f : u;
                if (width > 0f && height > 0f)
                    GUI.DrawTextureWithTexCoords(Rect.MinMaxRect(Mathf.Round(x), Mathf.Round(y), Mathf.Round(x + width), Mathf.Round(y + height)), texture,
                        new Rect(uvX, uvY, uvWidth, uvHeight), true);
            }
        }
    }

    private void DrawSettingsWindow()
    {
        EnsureSongSelectUiTextures();
        EnsurePauseUiTextures();
        DrawRect(new Rect(0f, 0f, GuiWidth, GuiHeight), SettingsScrim);
        Rect panel = GetSettingsPanelRect();
        float scale = panel.width / 760f;
        if (uiPauseBoard != null)
        {
            SettingsFill(new Rect(panel.x + 10f * scale, panel.y + 10f * scale, panel.width - 20f * scale, panel.height - 20f * scale),
                new Color(0.12f, 0.025f, 0.20f, 0.97f), 24f * scale);
            DrawSettingsSlicedTexture(panel, uiPauseBoard, 44f, 34f * scale);
        }
        else DrawRoundedNeonPanel(panel, new Color(0.12f, 0.025f, 0.20f), SettingsWindowAccent, scale);
        DrawOutlinedLabel(SettingsRect(110, 26, 540, 46), "환경 설정",
            CreateSongSelectStyle(34f, scale, TextAnchor.MiddleCenter, FontStyle.Bold, Color.white),
            new Color(0.62f, 0.12f, 0.66f), 2f * scale);
        SettingsLabel(40, 78, 680, 28, string.IsNullOrEmpty(syncPracticeStatus) ? "나에게 맞는 리듬으로 조절해 보세요" : syncPracticeStatus,
            18, SettingsHint, TextAnchor.MiddleCenter);
        Rect closeRect = SettingsRect(666, 26, 58, 48);
        if (uiPauseReturn != null) GUI.DrawTexture(closeRect, uiPauseReturn, ScaleMode.ScaleToFit);
        else SettingsLabel(666, 26, 58, 48, "닫기", 18, Color.white, TextAnchor.MiddleCenter);
        if (GameGuiButton(closeRect, new GUIContent("", "설정 닫기"), GUIStyle.none))
        {
            PlayUiClickSound(); CloseSettings(); return;
        }

        DrawSettingsRow(0, "판정 싱크", manualLatencyOffsetMs.ToString("+0;-0;0") + " ms", 133f);
        if (SettingsButton(285, 130, 225, 40, "플레이하며 맞추기"))
        {
            OpenCalibration();
            return;
        }
        SettingsLabel(40, 228, 680, 28, "− 빠르게  /  + 늦게 판정  ·  5 ms씩 조절", 17, SettingsHint);
        DrawSettingsRow(1, "배경음 볼륨", Mathf.RoundToInt(RhythmGameSettings.MusicVolume * 100f) + "%", 263f);
        SettingsLabel(40, 350, 680, 24, "곡 미리듣기와 플레이 음악", 16, SettingsHint);
        DrawSettingsRow(2, "효과음 볼륨", Mathf.RoundToInt(RhythmGameSettings.EffectsVolume * 100f) + "%", 376f);
        if (SettingsButton(40, 470, 172, 40, "효과음 듣기")) PlayUiClickSound();
        SettingsLabel(228, 470, 488, 40, "변경한 설정은 자동으로 저장됩니다", 16, SettingsHint);
        if (SettingsButton(40, 526, 188, 40, "기본값 복원"))
        {
            RhythmGameSettings.ResetDefaults();
            manualLatencyOffsetMs = RhythmGameSettings.LatencyMs;
            ApplyAudioSettings(); RhythmGameSettings.Save(); PlayUiClickSound();
        }
        if (SettingsButton(536, 522, 184, 44, "완료", true))
        {
            PlayUiClickSound(); CloseSettings();
        }
    }

    private void DrawSettingsSafeAreaDim()
    {
        // The panel lives in the safe-area group, but the scrim must reach the display edges.
        Rect content = mobileContentGuiRect;
        Color scrim = SettingsScrim;
        DrawRect(new Rect(0f, 0f, Screen.width, content.yMin), scrim);
        DrawRect(new Rect(0f, content.yMax, Screen.width, Screen.height - content.yMax), scrim);
        DrawRect(new Rect(0f, content.yMin, content.xMin, content.height), scrim);
        DrawRect(new Rect(content.xMax, content.yMin, Screen.width - content.xMax, content.height), scrim);
    }

    private void DrawSettingsRow(int row, string label, string valueLabel, float y)
    {
        float scale = GetSettingsPanelRect().width / 760f;
        SettingsLabel(40, y, 240, 36, label, 24, Color.white);
        SettingsLabel(530, y, 190, 36, valueLabel, 25, new Color(1f, 0.91f, 0.35f), TextAnchor.MiddleRight);
        Rect slider = GetSettingsSliderRect(row);
        float value = GetSettingsNormalizedValue(row);
        if (!UseMobileLayout)
        {
            int id = GUIUtility.GetControlID(0x5170 + row, FocusType.Passive, slider);
            Event e = Event.current;
            if (GUI.enabled && e.type == EventType.MouseDown && e.button == 0 && slider.Contains(e.mousePosition))
            {
                GUIUtility.hotControl = id;
                SetSettingsSliderPosition(row, e.mousePosition); e.Use();
            }
            else if (e.type == EventType.MouseDrag && GUIUtility.hotControl == id)
            {
                SetSettingsSliderPosition(row, e.mousePosition); e.Use();
            }
            else if (e.type == EventType.MouseUp && GUIUtility.hotControl == id)
            {
                GUIUtility.hotControl = 0; RhythmGameSettings.Save(); e.Use();
            }
            value = GetSettingsNormalizedValue(row);
        }
        Rect track = new Rect(slider.x, slider.center.y - 6f * scale, slider.width, 12f * scale);
        SettingsFill(new Rect(track.x - 2f * scale, track.y - 2f * scale, track.width + 4f * scale, track.height + 4f * scale),
            new Color(0.68f, 0.40f, 0.77f), 8f * scale);
        SettingsFill(track, new Color(0.09f, 0.015f, 0.15f), 6f * scale);
        if (value > 0f) SettingsFill(new Rect(track.x, track.y, track.width * value, track.height), SettingsWindowAccent, 6f * scale);
        if (row == 0) SettingsFill(new Rect(track.center.x - scale, track.y - 5f * scale, 2f * scale, 22f * scale), Color.white, scale);
        Vector2 thumb = new Vector2(slider.x + value * slider.width, slider.center.y);
        SettingsFill(new Rect(thumb.x - 15f * scale, thumb.y - 15f * scale, 30f * scale, 30f * scale), SettingsWindowAccent, 15f * scale);
        SettingsFill(new Rect(thumb.x - 11f * scale, thumb.y - 11f * scale, 22f * scale, 22f * scale), Color.white, 11f * scale);
        float buttonY = GetSettingsSliderY(row);
        if (SettingsButton(40, buttonY, 52, 48, "−")) StepSettingsValue(row, -1);
        if (SettingsButton(668, buttonY, 52, 48, "+")) StepSettingsValue(row, 1);
    }

    private float GetSettingsNormalizedValue(int row)
    {
        return row == 0 ? Mathf.InverseLerp(-250f, 250f, manualLatencyOffsetMs)
            : row == 1 ? RhythmGameSettings.MusicVolume : RhythmGameSettings.EffectsVolume;
    }

    private void SetSettingsValue(int row, float normalized)
    {
        normalized = Mathf.Clamp01(normalized);
        if (row == 0)
        {
            RhythmGameSettings.LatencyMs = Mathf.Round(Mathf.Lerp(-250f, 250f, normalized) / 5f) * 5f;
            manualLatencyOffsetMs = RhythmGameSettings.LatencyMs;
        }
        else
        {
            float volume = Mathf.Round(normalized * 100f) / 100f;
            if (row == 1) RhythmGameSettings.MusicVolume = volume;
            else RhythmGameSettings.EffectsVolume = volume;
            ApplyAudioSettings();
        }
    }

    private void StepSettingsValue(int row, int direction)
    {
        SetSettingsValue(row, GetSettingsNormalizedValue(row) + direction * (row == 0 ? 0.01f : 0.05f));
        RhythmGameSettings.Save();
        PlayUiClickSound();
    }

    private void SetSettingsSliderPosition(int row, Vector2 localPosition)
    {
        Rect rect = GetSettingsSliderRect(row);
        SetSettingsValue(row, Mathf.InverseLerp(rect.xMin, rect.xMax, localPosition.x));
    }

    private void BeginSettingsTouch(int pointer, Vector2 localPosition, double inputTime)
    {
        if (settingsPointer.HasValue) return;
        settingsPointer = pointer;
        settingsPressPosition = localPosition;
        settingsTapCanceled = false;
        settingsDragRow = -1;
        mobileMenuPress = null;
        for (int row = 0; row < 3; row++)
        {
            if (!GetSettingsSliderRect(row).Contains(localPosition)) continue;
            settingsDragRow = row;
            SetSettingsSliderPosition(row, localPosition);
            break;
        }
    }

    private void MoveSettingsTouch(int pointer, Vector2 localPosition)
    {
        if (settingsPointer != pointer) return;
        if ((localPosition - settingsPressPosition).sqrMagnitude > Mathf.Pow(Mathf.Max(10f, GuiHeight * 0.012f), 2f))
            settingsTapCanceled = true;
        if (settingsDragRow >= 0) SetSettingsSliderPosition(settingsDragRow, localPosition);
    }

    private void EndSettingsTouch(int pointer, Vector2 localPosition, bool canceled)
    {
        if (settingsPointer != pointer) return;
        if (!canceled) MoveSettingsTouch(pointer, localPosition);
        if (!canceled && settingsDragRow < 0 && !settingsTapCanceled)
            mobileMenuPress = localPosition + mobileContentGuiRect.position;
        ResetSettingsPointer();
        RhythmGameSettings.Save();
    }

    private void ResetSettingsPointer()
    {
        settingsPointer = null;
        settingsDragRow = -1;
    }
}
