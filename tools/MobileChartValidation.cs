// Backward-compatible entry point. Copy this and TaikoChartValidation.cs to Assets/Editor.
// The former minimum-gap/color-alternation assertions were replaced by beat-pattern checks.
public static class MobileChartValidation
{
    public static void Run() => TaikoChartValidation.Run();
}