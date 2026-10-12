// Compatibility entry point. Copy MusicalChartValidation.cs into Assets/Editor too.
// The replacement suite validates actual PCM for every song, not just seeded motifs.
public static class TaikoChartValidation
{
    public static void Run() => MusicalChartValidation.Run();
}
