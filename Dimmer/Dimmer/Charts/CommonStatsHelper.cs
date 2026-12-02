using Dimmer.Charts.Services;

namespace Dimmer.Charts;

public static class CommonStatsHelper
{
    // Helper: keeps existing callers working if they pass raw events
    private static PlayEventAnalyzer.AnalyzedEvents EnsureAnalyzed(IReadOnlyList<DimmerPlayEvent> events)
        => PlayEventAnalyzer.Analyze(events.OrderBy(e => e.DatePlayed).ToList());

    // 1. Time of Day Heatmap (Plays only)
    public static IReadOnlyList<ChartPoint> GetTimeOfDayHeatmap(IReadOnlyList<DimmerPlayEvent> events)
        => GetTimeOfDayHeatmap(EnsureAnalyzed(events));

    public static IReadOnlyList<ChartPoint> GetTimeOfDayHeatmap(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        return analyzed.Plays
            .GroupBy(e => e.DatePlayed.ToLocalTime().Hour)
            .Select(g => new ChartPoint($"{g.Key:00}:00", g.Count(), g.Key))
            .OrderBy(c => c.XValue)
            .ToList();
    }

    // 2. Day of Week Heatmap (Plays only)
    public static IReadOnlyList<ChartPoint> GetDayOfWeekHeatmap(IReadOnlyList<DimmerPlayEvent> events)
        => GetDayOfWeekHeatmap(EnsureAnalyzed(events));

    public static IReadOnlyList<ChartPoint> GetDayOfWeekHeatmap(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        return analyzed.Plays
            .GroupBy(e => e.DatePlayed.ToLocalTime().DayOfWeek)
            .Select(g => new ChartPoint(g.Key.ToString()[..3], g.Count(), (int)g.Key))
            .OrderBy(c => c.XValue)
            .ToList();
    }

    // 3. 14-Day Rolling Daily Trend (Plays only)
    public static IReadOnlyList<TrendStat> GetRollingDailyTrend(IReadOnlyList<DimmerPlayEvent> events)
        => GetRollingDailyTrend(EnsureAnalyzed(events));

    public static IReadOnlyList<TrendStat> GetRollingDailyTrend(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        var todayLocal = DateTimeOffset.Now.Date;
        var countsByDate = analyzed.Plays
            .GroupBy(e => e.DatePlayed.ToLocalTime().Date)
            .ToDictionary(g => g.Key, g => g.Count());

        var trend = new List<TrendStat>(14);
        for (int i = 0; i < 14; i++)
        {
            var day = todayLocal.AddDays(-(13 - i));
            int cur = countsByDate.GetValueOrDefault(day);
            int prev = countsByDate.GetValueOrDefault(day.AddDays(-1));
            trend.Add(new TrendStat(day.ToString("MMM dd"), cur, cur - prev));
        }
        return trend;
    }

    // 4. 12-Week Rolling Weekly Trend (Plays only)
    public static IReadOnlyList<TrendStat> GetRollingWeeklyTrend(IReadOnlyList<DimmerPlayEvent> events)
        => GetRollingWeeklyTrend(EnsureAnalyzed(events));

    public static IReadOnlyList<TrendStat> GetRollingWeeklyTrend(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        var nowLocal = DateTimeOffset.Now;
        var todayStart = new DateTimeOffset(nowLocal.Date, nowLocal.Offset);
        var trend = new List<TrendStat>(12);

        for (int i = 0; i < 12; i++)
        {
            var start = todayStart.AddDays(-(7 * (11 - i)));
            var end = start.AddDays(7);
            var prevStart = start.AddDays(-7);

            int cur = analyzed.Plays.Count(e => e.DatePlayed.ToLocalTime() >= start && e.DatePlayed.ToLocalTime() < end);
            int prev = analyzed.Plays.Count(e => e.DatePlayed.ToLocalTime() >= prevStart && e.DatePlayed.ToLocalTime() < start);
            trend.Add(new TrendStat($"Wk {start:MMM d}", cur, cur - prev));
        }
        return trend;
    }

    // 5. 12-Month Calendar-Aligned Rolling Trend (Plays only)
    public static IReadOnlyList<TrendStat> GetRollingMonthlyTrend(IReadOnlyList<DimmerPlayEvent> events)
        => GetRollingMonthlyTrend(EnsureAnalyzed(events));

    public static IReadOnlyList<TrendStat> GetRollingMonthlyTrend(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        var nowLocal = DateTimeOffset.Now;
        var currentMonthStart = new DateTimeOffset(nowLocal.Year, nowLocal.Month, 1, 0, 0, 0, nowLocal.Offset);
        var trend = new List<TrendStat>(12);

        for (int i = 0; i < 12; i++)
        {
            var start = currentMonthStart.AddMonths(-(11 - i));
            var end = start.AddMonths(1);
            var prevStart = start.AddMonths(-1);

            int cur = analyzed.Plays.Count(e => e.DatePlayed.ToLocalTime() >= start && e.DatePlayed.ToLocalTime() < end);
            int prev = analyzed.Plays.Count(e => e.DatePlayed.ToLocalTime() >= prevStart && e.DatePlayed.ToLocalTime() < start);
            trend.Add(new TrendStat(start.ToString("MMM yy"), cur, cur - prev));
        }
        return trend;
    }

    // 6. Play (3) vs Skip (5 + deduced 0->0) Ratio
    public static IReadOnlyList<ChartPoint> GetPlaySkipRatio(IReadOnlyList<DimmerPlayEvent> events)
        => GetPlaySkipRatio(EnsureAnalyzed(events));

    public static IReadOnlyList<ChartPoint> GetPlaySkipRatio(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        return new List<ChartPoint>
        {
            new("Completed", analyzed.Plays.Count),
            new("Skipped", analyzed.AllSkips.Count)
        };
    }

    // 7. Total Listening Time (sum Plays + ExplicitSkips only, never Pauses/Seeks/Starts)
    public static TextStat GetTotalPlayTime(IReadOnlyList<DimmerPlayEvent> events)
        => GetTotalPlayTime(EnsureAnalyzed(events));

    public static TextStat GetTotalPlayTime(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        double totalSecs = analyzed.Plays.Sum(e => Math.Max(0, e.PositionInSeconds))
                         + analyzed.ExplicitSkips.Sum(e => Math.Max(0, e.PositionInSeconds));

        if (totalSecs <= 0)
            return new TextStat("Total Time", "0m 0s", "No listening time yet");

        var ts = TimeSpan.FromSeconds(totalSecs);

        if (ts.TotalDays >= 1)
        {
            return new TextStat(
                "Total Time",
                $"{(int)ts.TotalDays}d {ts.Hours}h",
                $"{ts.Minutes}m {ts.Seconds}s");
        }

        if (ts.TotalHours >= 1)
        {
            return new TextStat(
                "Total Time",
                $"{ts.Hours}h {ts.Minutes}m",
                $"{(int)ts.TotalMinutes} mins total");
        }

        return new TextStat(
            "Total Time",
            $"{ts.Minutes}m {ts.Seconds}s",
            $"{totalSecs:F0} seconds total");
    }

    // 8. Discovery & Lifespan
    public static TextStat GetDiscoveryLifespan(IReadOnlyList<DimmerPlayEvent> events)
    {
        if (events.Count == 0) return new TextStat("Lifespan", "N/A");
        var first = events.Min(e => e.DatePlayed).ToLocalTime();
        var last = events.Max(e => e.DatePlayed).ToLocalTime();
        var days = (last - first).TotalDays;
        return new TextStat("Lifespan", $"{Math.Max(1, Math.Round(days))} days", $"Discovered {first:MMM d, yyyy}");
    }

    // 9. Weekend vs Weekday (Plays only)
    public static TextStat GetWeekendVsWeekday(IReadOnlyList<DimmerPlayEvent> events)
        => GetWeekendVsWeekday(EnsureAnalyzed(events));

    public static TextStat GetWeekendVsWeekday(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        var plays = analyzed.Plays;
        if (plays.Count == 0) return new TextStat("Listening Habits", "N/A");

        int weekend = plays.Count(e =>
        {
            var dow = e.DatePlayed.ToLocalTime().DayOfWeek;
            return dow == DayOfWeek.Saturday || dow == DayOfWeek.Sunday;
        });
        int weekday = plays.Count - weekend;

        string label = weekend > weekday ? "Weekend Warrior" : "Weekday Worker";
        double pct = weekend > weekday ? ((double)weekend / plays.Count) * 100 : ((double)weekday / plays.Count) * 100;
        return new TextStat("When You Listen", label, $"{pct:F0}% of plays");
    }

    // 10. Average Plays Per Active Day (Plays only)
    public static TextStat GetAveragePlaysPerActiveDay(IReadOnlyList<DimmerPlayEvent> events)
        => GetAveragePlaysPerActiveDay(EnsureAnalyzed(events));

    public static TextStat GetAveragePlaysPerActiveDay(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        var plays = analyzed.Plays;
        if (plays.Count == 0) return new TextStat("Daily Intensity", "0 plays/day");

        int uniqueDays = plays.Select(e => e.DatePlayed.ToLocalTime().Date).Distinct().Count();
        double avg = (double)plays.Count / uniqueDays;
        return new TextStat("Daily Intensity", $"{avg:F1} plays", "On days you actually listen");
    }

    // 11. Longest Drought (Plays only)
    public static TextStat GetLongestDrought(IReadOnlyList<DimmerPlayEvent> events)
        => GetLongestDrought(EnsureAnalyzed(events));

    public static TextStat GetLongestDrought(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        var plays = analyzed.Plays;
        if (plays.Count < 2) return new TextStat("Longest Break", "N/A", "Not enough data");

        var orderedDates = plays.Select(e => e.DatePlayed).OrderBy(d => d).ToList();
        double maxDroughtDays = 0;

        for (int i = 1; i < orderedDates.Count; i++)
        {
            var diff = (orderedDates[i] - orderedDates[i - 1]).TotalDays;
            if (diff > maxDroughtDays) maxDroughtDays = diff;
        }

        return new TextStat("Longest Break", $"{Math.Round(maxDroughtDays)} days", "Maximum gap between plays");
    }

    // 12. Consistency Score (Plays only)
    public static TextStat GetConsistencyScore(IReadOnlyList<DimmerPlayEvent> events)
        => GetConsistencyScore(EnsureAnalyzed(events));

    public static TextStat GetConsistencyScore(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        var plays = analyzed.Plays;
        if (plays.Count == 0) return new TextStat("Consistency Score", "0%");

        var first = plays.Min(e => e.DatePlayed).ToLocalTime().Date;
        var today = DateTimeOffset.Now.Date;
        var lifespanDays = Math.Max(1, (today - first).TotalDays + 1);

        var activeDays = plays.Select(e => e.DatePlayed.ToLocalTime().Date).Distinct().Count();
        double pct = (activeDays / lifespanDays) * 100;

        return new TextStat("Consistency Score", $"{pct:F1}%", "Days active since discovery");
    }

    // 13. Max Session Duration (Plays + ExplicitSkips)
    public static TextStat GetMaxSessionDuration(IReadOnlyList<DimmerPlayEvent> events)
        => GetMaxSessionDuration(EnsureAnalyzed(events));

    public static TextStat GetMaxSessionDuration(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        var ordered = analyzed.Plays.Concat(analyzed.ExplicitSkips).OrderBy(e => e.DatePlayed).ToList();
        if (ordered.Count == 0) return new TextStat("Longest Session", "0m");

        double maxSessionSecs = 0;
        double currentSessionSecs = Math.Max(0, ordered[0].PositionInSeconds);

        for (int i = 1; i < ordered.Count; i++)
        {
            if ((ordered[i].DatePlayed - ordered[i - 1].DatePlayed).TotalMinutes <= 30)
                currentSessionSecs += Math.Max(0, ordered[i].PositionInSeconds);
            else
            {
                maxSessionSecs = Math.Max(maxSessionSecs, currentSessionSecs);
                currentSessionSecs = Math.Max(0, ordered[i].PositionInSeconds);
            }
        }
        maxSessionSecs = Math.Max(maxSessionSecs, currentSessionSecs);

        var ts = TimeSpan.FromSeconds(maxSessionSecs);
        return new TextStat(
            "Longest Session",
            ts.TotalHours >= 1 ? $"{(int)ts.TotalHours}h {ts.Minutes}m" : $"{ts.Minutes}m {ts.Seconds}s",
            "Continuous listening");
    }

    // 14. Peak Binge Intensity (Plays only)
    public static TextStat GetPeakBingeIntensity(IReadOnlyList<DimmerPlayEvent> events)
         => GetPeakBingeIntensity(EnsureAnalyzed(events));

    public static TextStat GetPeakBingeIntensity(PlayEventAnalyzer.AnalyzedEvents analyzed)
    {
        var plays = analyzed.Plays;
        if (plays.Count == 0) return new TextStat("Peak Binge", "0 plays");

        var maxDay = plays.GroupBy(e => e.DatePlayed.ToLocalTime().Date)
                          .OrderByDescending(g => g.Count())
                          .FirstOrDefault();

        return new TextStat("Peak Binge", $"{maxDay?.Count() ?? 0} plays", maxDay?.Key.ToString("MMM d, yyyy") ?? "");
    }
}