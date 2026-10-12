using UnityEngine;

// Shared by the title, loading and rhythm scenes. Backgrounds use the whole
// display; foreground artwork and input stay inside the device's safe area.
public static class MobileScreenLayout
{
#if UNITY_EDITOR
    public static bool PreviewInEditor;
    public static Rect? PreviewSafeArea;
#endif
    public static bool Enabled
    {
        get
        {
#if UNITY_EDITOR
            if (Application.isEditor && PreviewInEditor) return true;
#endif
            return Application.isMobilePlatform;
        }
    }

    public static Rect SafeArea
    {
        get
        {
            Rect area = Screen.safeArea;
#if UNITY_EDITOR
            if (PreviewSafeArea.HasValue) area = PreviewSafeArea.Value;
#endif
            return SanitizeSafeArea(area, new Vector2(Screen.width, Screen.height));
        }
    }

    public static Rect SanitizeSafeArea(Rect area, Vector2 screen)
    {
        float left = Mathf.Clamp(area.xMin, 0f, screen.x);
        float bottom = Mathf.Clamp(area.yMin, 0f, screen.y);
        float right = Mathf.Clamp(area.xMax, 0f, screen.x);
        float top = Mathf.Clamp(area.yMax, 0f, screen.y);
        return right > left && top > bottom
            ? Rect.MinMaxRect(left, bottom, right, top)
            : new Rect(Vector2.zero, screen);
    }

    public static Rect CenteredSafeArea(Rect area, Vector2 screen)
    {
        float x = Mathf.Max(area.xMin, screen.x - area.xMax);
        float y = Mathf.Max(area.yMin, screen.y - area.yMax);
        return new Rect(x, y, Mathf.Max(1f, screen.x - x * 2f), Mathf.Max(1f, screen.y - y * 2f));
    }

    public static float FitScale(Vector2 available, Vector2 design)
        => Mathf.Min(available.x / design.x, available.y / design.y);

    public static Vector2 CoverSize(Vector2 design, Vector2 available)
        => design * Mathf.Max(available.x / design.x, available.y / design.y);

    public static float GameplayCameraSize(Vector2 screen, Rect safe)
    {
        Rect centered = CenteredSafeArea(safe, screen);
        return Mathf.Max(5f * screen.y / centered.height, (5f * 16f / 9f) * screen.y / centered.width);
    }

    public static Rect WorldSafeArea(Camera camera)
    {
        Rect safe = SafeArea;
        Vector3 lower = camera.ScreenToWorldPoint(new Vector3(safe.xMin, safe.yMin, -camera.transform.position.z));
        Vector3 upper = camera.ScreenToWorldPoint(new Vector3(safe.xMax, safe.yMax, -camera.transform.position.z));
        return Rect.MinMaxRect(lower.x, lower.y, upper.x, upper.y);
    }

    public static void FitWorldCharacter(Camera camera, Renderer renderer, bool anchor, float maximumFraction = 0.65f)
    {
        if (camera == null || renderer == null || renderer.bounds.size.sqrMagnitude < 0.0001f) return;
        Rect safe = WorldSafeArea(camera);
        float margin = Mathf.Min(safe.width, safe.height) * 0.025f;
        safe = Rect.MinMaxRect(safe.xMin + margin, safe.yMin + margin, safe.xMax - margin, safe.yMax - margin);
        Bounds bounds = renderer.bounds;
        float fit = Mathf.Min(1f, safe.width * maximumFraction / bounds.size.x, safe.height * maximumFraction / bounds.size.y);
        if (fit < 1f)
        {
            renderer.transform.localScale *= fit;
            bounds = renderer.bounds;
        }
        Vector3 delta = Vector3.zero;
        delta.x = anchor ? safe.xMax - bounds.max.x
            : Mathf.Clamp(bounds.center.x, safe.xMin + bounds.extents.x, safe.xMax - bounds.extents.x) - bounds.center.x;
        delta.y = anchor ? safe.yMin - bounds.min.y
            : Mathf.Clamp(bounds.center.y, safe.yMin + bounds.extents.y, safe.yMax - bounds.extents.y) - bounds.center.y;
        renderer.transform.position += delta;
    }
}
