using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed partial class RhythmGamePrototype
{
    private bool syncPracticeActive;
    private bool syncPracticeLoading;
    private bool syncPracticePauseAfterLoad;
    private bool syncPracticeExitRequested;
    private bool syncPracticePreviousAutoPlay;
    private bool syncPracticePreviousMetronome;
    private float syncPracticeLastErrorMs = float.NaN;
    private int syncPracticeHitCount;
    private string syncPracticeStatus = string.Empty;
    private int? syncPracticePointer;
    private Vector2 syncPracticePressPosition;
    private bool syncPracticeTapCanceled;

    private void OpenCalibration()
    {
        if (syncPracticeActive || isLoadingLocalSong) return;
        if (selectedLocalSongIndex < 0 || selectedLocalSongIndex >= localSongs.Count || localSongs[selectedLocalSongIndex] == null)
        {
            syncPracticeStatus = "먼저 플레이할 곡을 선택해 주세요";
            return;
        }
        syncPracticeActive = true;
        syncPracticeLoading = true;
        syncPracticePauseAfterLoad = false;
        syncPracticeExitRequested = false;
        syncPracticePreviousAutoPlay = autoPlayEnabled;
        syncPracticePreviousMetronome = metronomeEnabled;
        autoPlayEnabled = false;
        metronomeEnabled = false;
        syncPracticeLastErrorMs = float.NaN;
        syncPracticeHitCount = 0;
        syncPracticeStatus = string.Empty;
        settingsVisible = false;
        mobileMenuPress = null;
        ResetMobileGestures();
        GUIUtility.hotControl = 0;
        RhythmGameSettings.Save();
        AudioClip selectedClip = GetExistingSongClip(localSongs[selectedLocalSongIndex]);
        StopSongPreview(selectedClip);
        StartCoroutine(LoadSyncPracticeSong(selectedLocalSongIndex));
    }

    private IEnumerator LoadSyncPracticeSong(int index)
    {
        // Reuse the actual song, difficulty, chart, audio, note and judgement paths.
        yield return PlayLocalSongRoutine(index);
        syncPracticeLoading = false;
        if (!syncPracticeActive) yield break;
        if (syncPracticeExitRequested || songSelectionVisible)
        {
            bool failed = songSelectionVisible && !syncPracticeExitRequested;
            EndSyncPractice();
            if (failed) syncPracticeStatus = "곡을 불러오지 못했어요. 다른 곡으로 다시 시도해 주세요";
        }
        else if (syncPracticePauseAfterLoad) PauseGame();
    }

    private void EndSyncPractice()
    {
        if (!syncPracticeActive) return;
        if (syncPracticeLoading || isLoadingLocalSong)
        {
            syncPracticeExitRequested = true;
            return; // Let the loader finish releasing its resources before returning.
        }
        syncPracticeActive = false;
        syncPracticeExitRequested = false;
        autoPlayEnabled = syncPracticePreviousAutoPlay;
        metronomeEnabled = syncPracticePreviousMetronome;
        if (hitSoundSource != null) hitSoundSource.Stop();
        if (longScratchSoundSource != null) longScratchSoundSource.Stop();
        ReturnToSongSelectionFromPause();
        RhythmGameSettings.Save();
        OpenSettings();
    }

    private void RestartSyncPractice()
    {
        if (!syncPracticeActive || syncPracticeLoading || isLoadingLocalSong || isLoadingScreenVisible) return;
        syncPracticeLastErrorMs = float.NaN;
        syncPracticeHitCount = 0;
        if (hitSoundSource != null) hitSoundSource.Stop();
        if (longScratchSoundSource != null) longScratchSoundSource.Stop();
        RestartChart();
    }

    private void RecordSyncPracticeHit(double errorSeconds)
    {
        if (!syncPracticeActive) return;
        syncPracticeLastErrorMs = (float)(errorSeconds * 1000d);
        syncPracticeHitCount++;
    }

    private void SetSyncPracticeLatency(float milliseconds)
    {
        RhythmGameSettings.LatencyMs = Mathf.Round(milliseconds / 5f) * 5f;
        manualLatencyOffsetMs = RhythmGameSettings.LatencyMs;
        syncPracticeLastErrorMs = float.NaN;
        RhythmGameSettings.Save();
    }

    private void ReadSyncPracticeInput(Keyboard keyboard)
    {
        if (keyboard != null)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (syncPracticeLoading || isLoadingLocalSong || isLoadingScreenVisible) EndSyncPractice();
                else if (isGamePaused) ResumeGame(); else PauseGame();
            }
            if (keyboard.f10Key.wasPressedThisFrame) SetSyncPracticeLatency(manualLatencyOffsetMs - 5f);
            if (keyboard.f11Key.wasPressedThisFrame) SetSyncPracticeLatency(manualLatencyOffsetMs + 5f);
        }
        if (CanReceiveRhythmInput()) ReadWheelInput(0f, GetJudgeSongTime());
    }

    private Rect GetSyncPracticePanelRect()
    {
        float scale = Mathf.Min(GuiScale, (GuiWidth - 24f) / 660f);
        return new Rect((GuiWidth - 660f * scale) * 0.5f, 124f * GuiScale, 660f * scale, 56f * scale);
    }

    private Rect SyncPracticeRect(float x, float y, float width, float height)
    {
        Rect panel = GetSyncPracticePanelRect();
        float scale = panel.width / 660f;
        return new Rect(panel.x + x * scale, panel.y + y * scale, width * scale, height * scale);
    }

    private bool SyncPracticeButton(float x, float width, string label, bool primary = false)
    {
        Rect rect = SyncPracticeRect(x, 6f, width, 44f);
        float scale = GetSyncPracticePanelRect().width / 660f;
        SettingsFill(rect, primary ? SettingsAccent : new Color(0.91f, 0.87f, 0.96f, 0.72f), 8f * scale);
        GUI.Label(rect, label, CreateSongSelectStyle(18f, scale, TextAnchor.MiddleCenter, FontStyle.Bold,
            primary ? Color.white : SettingsInk));
        return GameGuiButton(rect, GUIContent.none, GUIStyle.none);
    }

    private void DrawSyncPracticeControls()
    {
        Rect panel = GetSyncPracticePanelRect();
        float scale = panel.width / 660f;
        SettingsFill(panel, new Color(0.985f, 0.975f, 1f, 0.91f), 12f * scale);
        if (syncPracticeLoading || isLoadingLocalSong || isLoadingScreenVisible)
        {
            GUI.Label(SyncPracticeRect(16, 6, 530, 44), syncPracticeExitRequested ? "불러온 뒤 설정으로 돌아갑니다" : "싱크 테스트 준비 중…",
                CreateSongSelectStyle(18f, scale, TextAnchor.MiddleLeft, FontStyle.Normal, SettingsInk));
            if (SyncPracticeButton(560, 84, "돌아가기", true)) EndSyncPractice();
            return;
        }
        GUI.Label(SyncPracticeRect(14, 6, 132, 44), "싱크 " + manualLatencyOffsetMs.ToString("+0;-0;0") + " ms",
            CreateSongSelectStyle(18f, scale, TextAnchor.MiddleLeft, FontStyle.Bold, SettingsAccent));
        string feedback = "노트 입력 대기";
        if (!float.IsNaN(syncPracticeLastErrorMs))
            feedback = Mathf.Abs(syncPracticeLastErrorMs) <= 20f ? "정확 " + syncPracticeLastErrorMs.ToString("+0;-0;0") + " ms"
                : Mathf.Abs(syncPracticeLastErrorMs).ToString("0") + " ms " + (syncPracticeLastErrorMs > 0 ? "늦음" : "빠름");
        if (isGamePaused) feedback = isResumePending ? "재개 준비 중" : "일시정지";
        GUI.Label(SyncPracticeRect(260, 6, 148, 44), feedback,
            CreateSongSelectStyle(15f, scale, TextAnchor.MiddleCenter, FontStyle.Normal, SettingsInk));
        if (SyncPracticeButton(154, 44, "−5")) SetSyncPracticeLatency(manualLatencyOffsetMs - 5f);
        if (SyncPracticeButton(204, 44, "+5")) SetSyncPracticeLatency(manualLatencyOffsetMs + 5f);
        if (SyncPracticeButton(416, 64, "처음")) RestartSyncPractice();
        if (SyncPracticeButton(488, 64, isGamePaused ? "재개" : "정지"))
        {
            if (isGamePaused) ResumeGame(); else PauseGame();
        }
        if (SyncPracticeButton(560, 84, "완료", true)) EndSyncPractice();
    }

    private bool BeginSyncPracticeControlTouch(int pointer, Vector2 localPosition)
    {
        if (!syncPracticeActive || !GetSyncPracticePanelRect().Contains(localPosition)) return false;
        if (!syncPracticePointer.HasValue)
        {
            syncPracticePointer = pointer;
            syncPracticePressPosition = localPosition;
            syncPracticeTapCanceled = false;
            mobileMenuPress = null;
        }
        return true;
    }

    private void SuspendSyncPractice()
    {
        if (!syncPracticeActive) return;
        if (syncPracticeLoading || isLoadingLocalSong) syncPracticePauseAfterLoad = true;
        else PauseGame();
    }

    private bool MoveSyncPracticeControlTouch(int pointer, Vector2 localPosition)
    {
        if (syncPracticePointer != pointer) return false;
        if ((localPosition - syncPracticePressPosition).sqrMagnitude > Mathf.Pow(Mathf.Max(10f, GuiHeight * 0.012f), 2))
            syncPracticeTapCanceled = true;
        return true;
    }

    private bool EndSyncPracticeControlTouch(int pointer, Vector2 localPosition, bool canceled)
    {
        if (syncPracticePointer != pointer) return false;
        MoveSyncPracticeControlTouch(pointer, localPosition);
        if (!canceled && !syncPracticeTapCanceled && GetSyncPracticePanelRect().Contains(localPosition))
            mobileMenuPress = localPosition + mobileContentGuiRect.position;
        syncPracticePointer = null;
        return true;
    }
}
