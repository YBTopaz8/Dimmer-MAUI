namespace Dimmer.Charts.Services;

public static class PlayEventAnalyzer
{
    public sealed record AnalyzedEvents(
        List<DimmerPlayEvent> Plays,         // PlayType == 3 only
        List<DimmerPlayEvent> Starts,        // PlayType == 0
        List<DimmerPlayEvent> ExplicitSkips, // PlayType == 5
        List<DimmerPlayEvent> DeducedSkips,  // PlayType == 0 followed by PlayType == 0
        List<DimmerPlayEvent> AllSkips       // ExplicitSkips + DeducedSkips
    );

    /// <summary>
    /// Input MUST be ordered chronologically by DatePlayed.
    /// </summary>
    public static AnalyzedEvents Analyze(IReadOnlyList<DimmerPlayEvent> chronologicalEvents)
    {
        var plays = new List<DimmerPlayEvent>();
        var starts = new List<DimmerPlayEvent>();
        var explicitSkips = new List<DimmerPlayEvent>();
        var deducedSkips = new List<DimmerPlayEvent>();
        var lifecycle = new List<DimmerPlayEvent>();

        foreach (var e in chronologicalEvents)
        {
            if (e.PlayType == 3)
            {
                plays.Add(e);
                lifecycle.Add(e);
            }
            else if (e.PlayType == 0)
            {
                starts.Add(e);
                lifecycle.Add(e);
            }
            else if (e.PlayType == 5)
            {
                explicitSkips.Add(e);
                lifecycle.Add(e);
            }
        }

        // Ignore pauses/seeks/resumes between lifecycle events;
        // if a Start (0) is followed by another Start (0) (never reached 3 or 5), it's a deduced skip.
        for (int i = 0; i < lifecycle.Count - 1; i++)
        {
            if (lifecycle[i].PlayType == 0 && lifecycle[i + 1].PlayType == 0)
            {
                deducedSkips.Add(lifecycle[i]);
            }
        }

        var allSkips = new List<DimmerPlayEvent>(explicitSkips.Count + deducedSkips.Count);
        allSkips.AddRange(explicitSkips);
        allSkips.AddRange(deducedSkips);

        return new AnalyzedEvents(plays, starts, explicitSkips, deducedSkips, allSkips);
    }
}