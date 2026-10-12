using UnityEngine;

// Shared by the song screen, gameplay audio and title-screen click sounds.
public static class RhythmGameSettings
{
    public const string MusicKey = "PromptBeat.MusicVolume";
    public const string EffectsKey = "PromptBeat.EffectsVolume";
    public const string LatencyKey = "ManualLatencyOffsetMs";
    private static bool dirty;

    public static float MusicVolume
    {
        get => Read(MusicKey, 1f, 0f, 1f);
        set => Write(MusicKey, value, 0f, 1f);
    }
    public static float EffectsVolume
    {
        get => Read(EffectsKey, 1f, 0f, 1f);
        set => Write(EffectsKey, value, 0f, 1f);
    }
    public static float LatencyMs
    {
        get => Read(LatencyKey, 0f, -250f, 250f);
        set => Write(LatencyKey, value, -250f, 250f);
    }

    private static float Read(string key, float fallback, float min, float max)
    {
        float value = PlayerPrefs.GetFloat(key, fallback);
        return float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);
    }

    private static void Write(string key, float value, float min, float max)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) return;
        PlayerPrefs.SetFloat(key, Mathf.Clamp(value, min, max));
        dirty = true;
    }

    public static void ResetDefaults()
    {
        MusicVolume = EffectsVolume = 1f;
        LatencyMs = 0f;
    }

    public static void Save()
    {
        if (!dirty) return;
        PlayerPrefs.Save();
        dirty = false;
    }
}
