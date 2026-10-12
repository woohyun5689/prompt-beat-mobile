using UnityEngine;
using UnityEngine.UI;

public sealed partial class TitleScreenController
{
    private RectTransform mobileTitleContent;
    private Canvas mobileTitleCanvas;

    private void UpdateMobileTitleLayout()
    {
        if (!MobileScreenLayout.Enabled || logo == null) return;
        if (mobileTitleContent == null)
        {
            mobileTitleCanvas = logo.GetComponentInParent<Canvas>();
            if (mobileTitleCanvas == null) return;
            mobileTitleContent = new GameObject("Mobile Safe Title", typeof(RectTransform)).GetComponent<RectTransform>();
            mobileTitleContent.SetParent(mobileTitleCanvas.transform, false);
            mobileTitleContent.anchorMin = mobileTitleContent.anchorMax = mobileTitleContent.pivot = new Vector2(0.5f, 0.5f);
            mobileTitleContent.sizeDelta = new Vector2(1920f, 1080f);
            MoveTitleElement(logo);
            foreach (RectTransform item in logoEffectTransforms) MoveTitleElement(item);
            logo.SetAsLastSibling();
            foreach (RectTransform item in logoSparkleTransforms) MoveTitleElement(item);
            if (touchPromptGroup != null) MoveTitleElement(touchPromptGroup.transform as RectTransform);
            foreach (var item in logoBurstParticles) MoveTitleElement(item.Rect);
            if (startFlashImage != null) startFlashImage.transform.SetAsLastSibling();
        }

        Rect safe = MobileScreenLayout.CenteredSafeArea(MobileScreenLayout.SafeArea, new Vector2(Screen.width, Screen.height));
        float canvasScale = Mathf.Max(0.0001f, mobileTitleCanvas.scaleFactor);
        mobileTitleContent.localScale = Vector3.one * MobileScreenLayout.FitScale(safe.size / canvasScale, mobileTitleContent.sizeDelta);
        if (background != null)
        {
            AspectRatioFitter fitter = background.GetComponent<AspectRatioFitter>();
            if (fitter != null) fitter.enabled = false;
            background.anchorMin = background.anchorMax = new Vector2(0.5f, 0.5f);
            Vector2 canvasSize = ((RectTransform)mobileTitleCanvas.transform).rect.size;
            // Cover the full canvas even at the furthest parallax displacement.
            background.sizeDelta = MobileScreenLayout.CoverSize(new Vector2(1920f, 1080f),
                canvasSize + new Vector2(Mathf.Abs(backgroundParallaxAmount.x), Mathf.Abs(backgroundParallaxAmount.y)) * 2f);
        }
    }

    private void MoveTitleElement(RectTransform item)
    {
        if (item == null || item.parent == mobileTitleContent) return;
        Vector2 position = item.anchoredPosition;
        Vector3 scale = item.localScale;
        item.SetParent(mobileTitleContent, false);
        item.anchoredPosition = position;
        item.localScale = scale;
    }
}
