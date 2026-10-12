// Run in the isolated build project's Assets/Editor before producing the APK.
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class MobileLayoutValidation
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Type Game = typeof(RhythmGamePrototype);
    private static int checks;

    private static T Call<T>(string name, params object[] args) =>
        (T)Game.GetMethod(name, Static).Invoke(null, args);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }

    private static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.02f;

    private static void Scenario(string name, int width, int height, Rect safe)
    {
        Rect content = Call<Rect>("GetMobileContentGuiRect", safe, width, true);
        Check(Near(content.center.x, width * 0.5f), name + ": carousel centers on physical display");
        Check(content.xMin >= safe.xMin && content.xMax <= safe.xMax,
            name + ": interactive controls avoid both cutout orientations");
        Check(content.y == safe.y && content.height == safe.height, name + ": vertical safe area retained");
        Check(Call<Rect>("GetMobileContentGuiRect", safe, width, false) == safe,
            name + ": gameplay retains existing touch coordinate system");

        float fit = Call<float>("GetSongSelectFit", content.width, content.height, true);
        float horizontal = content.width / 1672f;
        float offsetY = (content.height - 941f * fit) * 0.5f;
        Rect header = Call<Rect>("GetMobileSongSelectHeaderRect", width, fit);
        Check(header.yMin == 0f && Near(header.center.x, width * 0.5f),
            name + ": title docks to top and display center");
        Check(header.xMin >= 0f && header.xMax <= width && header.yMax <= height,
            name + ": title remains entirely visible");
        Rect leftArrow = Call<Rect>("GetSongSelectArrowRect", -1, fit, horizontal, 0f, offsetY, true);
        Rect rightArrow = Call<Rect>("GetSongSelectArrowRect", 1, fit, horizontal, 0f, offsetY, true);
        int visible = 0;
        Rect previousCard = Rect.zero;
        foreach (int slot in Call<int[]>("GetSongCarouselSlots", true))
        {
            float alpha = Call<float>("GetSongCarouselAlpha", Mathf.Abs(slot), true);
            if (alpha <= 0.01f) continue;
            visible++;
            Rect design = Call<Rect>("GetSongCarouselDesignRect", (float)slot, true);
            Rect card = Call<Rect>("GetSongCarouselRect", design, fit, horizontal, 0f, offsetY, true);
            Check(card.xMin >= 0f && card.xMax <= content.width
                && card.yMin - 7f * fit >= 0f && card.yMax + 7f * fit <= content.height,
                name + ": visible card remains inside safe content, including idle bobbing " + slot);
            Check(alpha >= 0.65f, name + ": outer preview remains visible " + slot);
            Check(Near(card.width / card.height, design.width / design.height),
                name + ": card artwork proportions retained " + slot);
            Rect bobbingBounds = new Rect(card.x, card.y - 7f * fit, card.width, card.height + 14f * fit);
            Check(!bobbingBounds.Overlaps(leftArrow) && !bobbingBounds.Overlaps(rightArrow),
                name + ": card does not cover an arrow " + slot);
            if (visible > 1) Check(previousCard.xMax < card.xMin, name + ": adjacent cards keep a gap " + slot);
            if (slot == 0)
                Check(Near(card.center.x, content.width * 0.5f) && Near(card.width, 532f * fit),
                    name + ": selected card remains centered and full-sized");
            previousCard = card;
        }
        Check(visible == 7, name + ": exactly seven cards are visible at rest");
        Check(Call<float>("GetSongCarouselAlpha", 4f, true) == 0f,
            name + ": transition buffers are invisible at rest");
        Check(Call<float>("GetSongCarouselAlpha", 3.5f, true) > 0f,
            name + ": buffer fades in while swiping");
        Rect focusedDesign = Call<Rect>("GetSongCarouselDesignRect", 0f, true);
        Rect neighboringDesign = Call<Rect>("GetSongCarouselDesignRect", 1f, true);
        Rect focused = Call<Rect>("GetSongCarouselRect", focusedDesign, fit, horizontal, 0f, offsetY, true);
        Rect neighboring = Call<Rect>("GetSongCarouselRect", neighboringDesign, fit, horizontal, 0f, offsetY, true);
        Check(Near(Call<float>("GetSongCarouselStep", content.width, fit, true), neighboring.center.x - focused.center.x),
            name + ": gesture follows the new card spacing");
        Check(Near((neighboring.xMin - focused.xMax) / fit, 114f),
            name + ": central card gap matches reference screenshot regardless of aspect ratio");
        Rect[] artwork = { new Rect(352f, 598f, 982f, 206f), new Rect(1340f, 812f, 316f, 112f) };
        foreach (Rect design in artwork)
        {
            Rect actual = Call<Rect>("FitSongSelectRect", design, fit, horizontal, 0f, offsetY);
            Check(actual.xMin >= 0f && actual.xMax <= content.width
                && actual.yMin >= 0f && actual.yMax <= content.height,
                name + ": visible card/panel/button fits content " + design);
            Check(Near(actual.width / actual.height, design.width / design.height),
                name + ": artwork proportions preserved " + design);
        }
        Check(leftArrow.xMin >= 0f && rightArrow.xMax <= content.width && rightArrow.yMax <= content.height,
            name + ": arrows remain inside safe content");
        float groupOffset = (content.width - 1672f * fit) * 0.5f;
        Rect lastDifficulty = Rect.zero;
        foreach (float x in new[] { 504f, 730f, 956f })
        {
            Rect button = Call<Rect>("FitSongSelectRect", new Rect(x, 812f, 212f, 112f),
                fit, fit, groupOffset, offsetY);
            Check(button.xMin >= 0f && button.xMax <= content.width && button.yMax <= content.height,
                name + ": difficulty buttons fit viewport");
            if (lastDifficulty.width > 0f)
                Check(button.xMin > lastDifficulty.xMax, name + ": difficulty buttons do not overlap");
            lastDifficulty = button;
        }
        Rect play = Call<Rect>("FitSongSelectRect", artwork[1], fit, horizontal, 0f, offsetY);
        Check(play.xMin > lastDifficulty.xMax, name + ": PLAY stays clear of difficulty buttons");
        Debug.Log("[Mobile Layout PASS] " + name);
    }

    public static void ValidateAndBuild()
    {
        Run(true);
    }

    public static void ValidateOnly()
    {
        Run(false);
    }

    private static void Run(bool build)
    {
        try
        {
            Scenario("Device screenshot / left cutout", 2376, 968, new Rect(96, 0, 2280, 968));
            Scenario("Device screenshot / right cutout", 2376, 968, new Rect(0, 0, 2280, 968));
            Scenario("16:9", 1920, 1080, new Rect(0, 0, 1920, 1080));
            Scenario("20:9", 2400, 1080, new Rect(0, 0, 2400, 1080));
            Scenario("Tablet 4:3", 1440, 1080, new Rect(0, 0, 1440, 1080));
            Scenario("Top/bottom safe insets", 2376, 968, new Rect(96, 24, 2280, 920));
            Scenario("18:9", 2160, 1080, new Rect(64, 0, 2096, 1080));
            Scenario("22:9", 2640, 1080, new Rect(0, 16, 2560, 1048));
            Scenario("32:9", 2560, 720, new Rect(0, 0, 2560, 720));
            Scenario("Foldable 1:1", 1080, 1080, new Rect(0, 24, 1080, 1032));
            Scenario("3:2", 1620, 1080, new Rect(0, 0, 1620, 1080));
            Scenario("Small 16:9", 640, 360, new Rect(24, 0, 616, 360));

            foreach (Vector2 screen in new[] { new Vector2(640,360), new Vector2(1920,1080),
                new Vector2(2376,968), new Vector2(1440,1080), new Vector2(1080,1080), new Vector2(2560,720) })
            {
                foreach (bool rightCutout in new[] { false, true })
                {
                    Rect safe = new Rect(rightCutout ? 0 : 24, 12, screen.x-24, screen.y-24);
                    Rect centered = MobileScreenLayout.CenteredSafeArea(safe, screen);
                    Check(centered.xMin >= safe.xMin && centered.xMax <= safe.xMax
                        && centered.yMin >= safe.yMin && centered.yMax <= safe.yMax,
                        "Centered design avoids all cutouts " + screen);
                    float cameraSize = MobileScreenLayout.GameplayCameraSize(screen,safe);
                    Check(cameraSize * centered.width / screen.y >= 5f * 16f / 9f - 0.001f
                        && cameraSize * centered.height / screen.y >= 5f-0.001f,
                        "Gameplay design fits safe camera at " + screen);
                    float fit = MobileScreenLayout.FitScale(centered.size,new Vector2(1920,1080));
                    Vector2 designSize = new Vector2(1920,1080) * fit;
                    Check(designSize.x <= centered.width+0.01f && designSize.y <= centered.height+0.01f,
                        "Title and result reference canvas fit safe area at " + screen);
                    Vector2 cover = MobileScreenLayout.CoverSize(new Vector2(1920,1080),screen+new Vector2(24,14));
                    Check(cover.x >= screen.x+24-0.01f && cover.y >= screen.y+14-0.01f,
                        "Title background covers parallax displacement at " + screen);
                    Check(Near(cover.x/cover.y,1920f/1080f),"Background art keeps its aspect ratio");
                    float pauseScale = Mathf.Min(centered.width/1280f,centered.height/720f);
                    Check(560f*pauseScale+80f*pauseScale <= centered.width
                        && (560f*191f/629f+300f*108f/296f+16f)*pauseScale < centered.height,
                        "Pause board, title and touch areas fit at " + screen);
                }
            }
            Check(MobileScreenLayout.SanitizeSafeArea(Rect.zero,new Vector2(1920,1080)) == new Rect(0,0,1920,1080),
                "Invalid safe area falls back to full screen");
            Check(!PlayerSettings.allowedAutorotateToPortrait && !PlayerSettings.allowedAutorotateToPortraitUpsideDown
                && PlayerSettings.allowedAutorotateToLandscapeLeft && PlayerSettings.allowedAutorotateToLandscapeRight,
                "Mobile retains landscape in both directions");

            GameObject go = new GameObject("Layout validation");
            try
            {
                var game = go.AddComponent<RhythmGamePrototype>();
                var camera = go.AddComponent<Camera>();
                camera.rect = new Rect(0.1f, 0f, 0.9f, 1f);
                Game.GetField("previewMobileInEditor", Instance).SetValue(game, true);
                Game.GetField("gameCamera", Instance).SetValue(game, camera);
                Game.GetMethod("UpdateMobileLayout", Instance).Invoke(game, null);
                Check(camera.rect == new Rect(0f, 0f, 1f, 1f), "Background camera fills whole display");
                Game.GetField("previewMobileInEditor", Instance).SetValue(game, false);
                Game.GetMethod("UpdateMobileLayout", Instance).Invoke(game, null);
                Check(camera.rect == new Rect(0f, 0f, 1f, 1f), "Desktop retains full camera viewport");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }

            float desktopFit = Call<float>("GetSongSelectFit", 1920f, 1080f, false);
            Check(Near(desktopFit, Mathf.Min(1920f / 1672f, 1080f / 941f)),
                "Desktop scaling retains existing layout");
            Check(Call<Rect>("GetSongCarouselDesignRect", -1f, false) == new Rect(196f, 310f, 260f, 224f)
                && Call<Rect>("GetSongCarouselDesignRect", 1f, false) == new Rect(1216f, 310f, 260f, 224f),
                "Desktop carousel anchors retain existing layout");
            Debug.Log("[Mobile Layout] SUCCESS: " + checks + " checks");
            if (build) AndroidApkBuilder.BuildTestApk();
            else EditorApplication.Exit(0);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorApplication.Exit(1);
        }
    }
}
