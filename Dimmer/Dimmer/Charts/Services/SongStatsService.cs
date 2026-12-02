using System;
using System.Collections.Generic;
using System.Reactive.Concurrency;
using System.Text;

namespace Dimmer.Charts.Services;



public class SongStatsService
{
    private readonly IRealmFactory _realmF;
    private readonly Realm _mainThreadRealm;
    private readonly BehaviorSubject<ObjectId?> _currentSongId = new(null);
    private readonly BehaviorSubject<bool> _isLoading = new(false);

    public void SetSongId(ObjectId id) => _currentSongId.OnNext(id);
    public IObservable<bool> IsLoading => _isLoading.AsObservable();

    // 6 Common Outputs
    public IObservable<TextStat> TotalTime { get; }
    public IObservable<IReadOnlyList<ChartPoint>> PlaySkipRatio { get; }
    public IObservable<IReadOnlyList<ChartPoint>> TimeOfDayHeatmap { get; }
    public IObservable<IReadOnlyList<ChartPoint>> DayOfWeekHeatmap { get; }
    public IObservable<IReadOnlyList<TrendStat>> MonthlyTrend { get; }
    public IObservable<IReadOnlyList<TrendStat>> WeeklyTrend { get; }
    public IObservable<TextStat> Lifespan { get; }

    // 10 Distinct Song Outputs
    public IObservable<TextStat> CompletionRate { get; }
    public IObservable<TextStat> AvgListenDuration { get; }
    public IObservable<TextStat> BingeFactor { get; }
    public IObservable<TextStat> Predictability { get; }
    public IObservable<TextStat> EddingtonNumber { get; }
    public IObservable<TextStat> PlayStreak { get; }
    public IObservable<TextStat> TimeToSkip { get; }
    public IObservable<IReadOnlyList<ChartPoint>> ActionRadar { get; }
    public IObservable<IReadOnlyList<ChartPoint>> DropOffHeatmap { get; }
    public IObservable<IReadOnlyList<SongPairing>> PerfectPairings { get; }
    
    

    public IObservable<TextStat> HourOfPower { get; }
    public IObservable<TextStat> SeasonalVibe { get; }
    public IObservable<TextStat> RepeatOffender { get; }
    public IObservable<TextStat> TimeBias { get; }
    public IObservable<TextStat> Resurrection { get; }
    public IObservable<TextStat> NextMilestone { get; }
    public IObservable<TextStat> SkipTrend { get; }
    public IObservable<TextStat> DiscoveryAnniversary { get; }

    public SongStatsService(IRealmFactory realmF)
    {
        _realmF = realmF;
        _mainThreadRealm = _realmF.GetRealmInstance();

        var snapshotStream = _currentSongId
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ObserveOn(RxSchedulers.UI) // Always touch _mainThreadRealm on UI thread
            .Select(songId =>
                _mainThreadRealm.All<DimmerPlayEvent>()
                    .Where(e => e.SongId == songId)
                    .AsObservableChangeSet()
                    .Throttle(TimeSpan.FromMilliseconds(150), RxSchedulers.UI) // Stay on UI thread
                    .Select(_ => songId))
            .Switch()
            .Do(_ => _isLoading.OnNext(true))
            .ObserveOn(RxSchedulers.Background) // Safe hop to background thread
            .Select(id =>
            {
                try
                {
                    using var bgRealm = _realmF.GetRealmInstance();
                    var bgSong = bgRealm.Find<SongModel>(id);
                    var songEvents = bgRealm.All<DimmerPlayEvent>()
                        .Filter("SongId == $0", (QueryArgument)id)
                        .OrderBy(e => e.DatePlayed)
                        .ToList();

                    return CalculateSnapshot(bgSong, songEvents, bgRealm);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[SongStatsService] Error: {ex}");
                    return SongSnapshot.Empty();
                }
            })
            .ObserveOn(RxSchedulers.UI)
            .Do(_ =>
            {
                _isLoading.OnNext(false);
            })
            .Publish()
            .RefCount();
        // Bind Common
        TotalTime = snapshotStream.Select(s => s.TotalTime).ObserveOn(RxSchedulers.UI);
        PlaySkipRatio = snapshotStream.Select(s => s.PlaySkipRatio).ObserveOn(RxSchedulers.UI);
        TimeOfDayHeatmap = snapshotStream.Select(s => s.TimeOfDayHeatmap).ObserveOn(RxSchedulers.UI);
        DayOfWeekHeatmap = snapshotStream.Select(s => s.DayOfWeekHeatmap).ObserveOn(RxSchedulers.UI);
        MonthlyTrend = snapshotStream.Select(s => s.MonthlyTrend).ObserveOn(RxSchedulers.UI);
        WeeklyTrend = snapshotStream.Select(s => s.WeeklyTrend).ObserveOn(RxSchedulers.UI);
        Lifespan = snapshotStream.Select(s => s.Lifespan).ObserveOn(RxSchedulers.UI);

        // Bind Specific
        CompletionRate = snapshotStream.Select(s => s.CompRate).ObserveOn(RxSchedulers.UI);
        AvgListenDuration = snapshotStream.Select(s => s.AvgDuration).ObserveOn(RxSchedulers.UI);
        BingeFactor = snapshotStream.Select(s => s.Binge).ObserveOn(RxSchedulers.UI);
        Predictability = snapshotStream.Select(s => s.Predict).ObserveOn(RxSchedulers.UI);
        EddingtonNumber = snapshotStream.Select(s => s.Eddington).ObserveOn(RxSchedulers.UI);
        PlayStreak = snapshotStream.Select(s => s.Streak).ObserveOn(RxSchedulers.UI);
        TimeToSkip = snapshotStream.Select(s => s.TimeToSkip).ObserveOn(RxSchedulers.UI);
        ActionRadar = snapshotStream.Select(s => s.Radar).ObserveOn(RxSchedulers.UI);
        DropOffHeatmap = snapshotStream.Select(s => s.DropOff).ObserveOn(RxSchedulers.UI);
        PerfectPairings = snapshotStream.Select(s => s.Pairings).ObserveOn(RxSchedulers.UI);
        HourOfPower = snapshotStream.Select(s => s.HourOfPowerStat).ObserveOn(RxSchedulers.UI);
        SeasonalVibe = snapshotStream.Select(s => s.SeasonalStat).ObserveOn(RxSchedulers.UI);
        RepeatOffender = snapshotStream.Select(s => s.RepeatStat).ObserveOn(RxSchedulers.UI);
        TimeBias = snapshotStream.Select(s => s.AmPmStat).ObserveOn(RxSchedulers.UI);
        Resurrection = snapshotStream.Select(s => s.ResFactor).ObserveOn(RxSchedulers.UI);
        NextMilestone = snapshotStream.Select(s => s.MileStoneStat).ObserveOn(RxSchedulers.UI);
        SkipTrend = snapshotStream.Select(s => s.SkipVelStat).ObserveOn(RxSchedulers.UI);
        DiscoveryAnniversary = snapshotStream.Select(s => s.AnnivStat).ObserveOn(RxSchedulers.UI);

    }
    private SongSnapshot CalculateSnapshot(SongModel? song, List<DimmerPlayEvent> events, Realm bgRealm)
    {
        if (song == null || events.Count == 0) return SongSnapshot.Empty();

        var analyzed = PlayEventAnalyzer.Analyze(events);
        var playEvents = analyzed.Plays; // PlayType == 3 ONLY
        int plays = playEvents.Count;
        int starts = analyzed.Starts.Count;
        int skips = analyzed.AllSkips.Count;

        var localHours = playEvents.Select(e => e.DatePlayed.ToLocalTime().Hour).ToList();

        // Completion Rate: Completed (3) / Starts (0)
        var compRate = new TextStat(
            "Completion Rate",
            starts > 0 ? $"{((double)plays / starts) * 100:F1}%" : "0%",
            $"{plays} of {starts} starts completed");

        // Avg Listen Duration (Plays + ExplicitSkips only)
        var avgDurList = analyzed.Plays.Concat(analyzed.ExplicitSkips)
            .Select(e => e.PositionInSeconds)
            .Where(p => p > 0)
            .ToList();
        var avgDur = new TextStat(
            "Avg Listen",
            TimeSpan.FromSeconds(avgDurList.Count > 0 ? avgDurList.Average() : 0).ToString(@"mm\:ss"),
            "Average stop/complete time");

        var bingeGroup = playEvents
            .GroupBy(e => e.DatePlayed.ToLocalTime().Date)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        var binge = new TextStat(
            "Binge Factor",
            bingeGroup != null ? $"{bingeGroup.Count()} plays" : "N/A",
            bingeGroup != null ? $"Peak on {bingeGroup.Key:MMM d, yyyy}" : "No completed days");

        var radar = new List<ChartPoint>
    {
        new("Starts", starts),
        new("Plays", plays),
        new("Skips", skips),
        new("Repeats", events.Count(e => e.PlayType == 6 || e.PlayType == 8))
    };

        var dropOff = analyzed.ExplicitSkips
            .Where(e => e.PositionInSeconds > 0)
            .GroupBy(e => Math.Floor(e.PositionInSeconds / 10) * 10)
            .Select(g => new ChartPoint($"{g.Key}s", g.Count(), g.Key))
            .OrderBy(c => c.XValue)
            .ToList();

        // Eddington Number (Plays only)
        var dailyPlays = playEvents
            .GroupBy(e => e.DatePlayed.ToLocalTime().Date)
            .Select(g => g.Count())
            .OrderByDescending(c => c)
            .ToList();
        int eddington = dailyPlays.Where((count, index) => count >= index + 1).Count();
        var eddStat = new TextStat("Eddington No.", eddington.ToString(), $"Played {eddington}+ times on {eddington}+ days");

        // Play Streak (Plays only)
        int maxStreak = 0, currentStreak = 0;
        DateTime? lastDate = null;
        foreach (var date in playEvents.Select(e => e.DatePlayed.ToLocalTime().Date).Distinct().OrderBy(d => d))
        {
            if (lastDate == null || (date - lastDate.Value).TotalDays == 1) currentStreak++;
            else currentStreak = 1;
            maxStreak = Math.Max(maxStreak, currentStreak);
            lastDate = date;
        }
        var streakStat = new TextStat("Max Play Streak", $"{maxStreak} Days", "Consecutive days played");

        // Time To Skip (Explicit skips)
        var avgPatience = analyzed.ExplicitSkips.Count != 0
            ? TimeSpan.FromSeconds(analyzed.ExplicitSkips.Average(e => e.PositionInSeconds))
            : TimeSpan.Zero;
        var patienceStat = new TextStat("Avg Time-to-Skip", avgPatience.ToString(@"mm\:ss"), "Patience before skipping");

        // Pairings (Next Start/Play within 15 mins)
        Dictionary<ObjectId, int> pairingsDict = new();
        int totalFollowUps = 0;

        var anchorEvents = playEvents.Count > 0 ? playEvents : analyzed.Starts;
        if (anchorEvents.Count > 0)
        {
            var minDate = anchorEvents[0].DatePlayed;
            var maxDate = anchorEvents[^1].DatePlayed.AddMinutes(15);

            var windowEvents = bgRealm.All<DimmerPlayEvent>()
                .Where(e => e.DatePlayed > minDate && e.DatePlayed <= maxDate && (e.PlayType == 0 || e.PlayType == 3))
                .OrderBy(e => e.DatePlayed)
                .AsEnumerable()
                .Select(e => (e.DatePlayed, e.SongId))
                .ToList();

            int w = 0;
            foreach (var ev in anchorEvents)
            {
                var evTime = ev.DatePlayed;
                var limit = evTime.AddMinutes(15);

                while (w < windowEvents.Count && windowEvents[w].DatePlayed <= evTime)
                    w++;

                if (w < windowEvents.Count && windowEvents[w].DatePlayed <= limit)
                {
                    var nextSongId = windowEvents[w].SongId;
                    if (nextSongId.HasValue && nextSongId.Value != song.Id)
                    {
                        pairingsDict[nextSongId.Value] = pairingsDict.GetValueOrDefault(nextSongId.Value) + 1;
                        totalFollowUps++;
                    }
                }
            }
        }

        var pairings = pairingsDict.OrderByDescending(kvp => kvp.Value).Take(10).Select(kvp =>
        {
            var pairedSongInDB = bgRealm.Find<SongModel>(kvp.Key);
            return new SongPairing(
                PairedSongTitle: pairedSongInDB?.Title ?? "Unknown Song",
                TimesPlayedTogether: kvp.Value,
                Context: "Played Next",
                CoverImagePath: pairedSongInDB?.CoverImagePath,
                songTitleDurationKey: pairedSongInDB?.TitleDurationKey,
                songId: kvp.Key,
                isPresentOnDevice: pairedSongInDB != null);
        }).ToList();

        var predict = new TextStat(
            "Predictability",
            totalFollowUps > 0 && pairings.Count != 0
                ? $"{((double)pairings.First().TimesPlayedTogether / totalFollowUps) * 100:F0}%"
                : "N/A",
            "Chance of playing top pair next");

        // Date & Time Metrics (Plays only)
        var hourOfPower = localHours.GroupBy(h => h).OrderByDescending(g => g.Count()).FirstOrDefault();
        var hourOfPowerStat = new TextStat("Hour of Power", hourOfPower != null ? $"{hourOfPower.Key:00}:00" : "N/A", "Most frequent listening hour");

        var seasonPlays = playEvents.GroupBy(e => (e.DatePlayed.ToLocalTime().Month % 12) / 3).OrderByDescending(g => g.Count()).FirstOrDefault();
        string seasonName = seasonPlays?.Key switch { 0 => "Winter", 1 => "Spring", 2 => "Summer", 3 => "Fall", _ => "Unknown" };
        var seasonalStat = new TextStat("Seasonal Vibe", seasonName, "Highest played season");

        // Repeat Offender (Consecutive Plays only, ignores pauses/seeks)
        int maxConsecutive = 0, currentConsecutive = 0;
        for (int i = 1; i < playEvents.Count; i++)
        {
            if ((playEvents[i].DatePlayed - playEvents[i - 1].DatePlayed).TotalMinutes < (song.DurationInSeconds / 60.0) + 2)
                currentConsecutive++;
            else
                currentConsecutive = 0;

            maxConsecutive = Math.Max(maxConsecutive, currentConsecutive);
        }
        var repeatStat = new TextStat("Repeat Offender", playEvents.Count > 0 ? $"{maxConsecutive + 1}x" : "0x", "Most consecutive loops");

        int amPlays = localHours.Count(h => h < 12);
        int pmPlays = localHours.Count - amPlays;
        var amPmStat = new TextStat("Time Bias", localHours.Count == 0 ? "N/A" : (amPlays > pmPlays ? "Early Bird (AM)" : "Night Owl (PM)"), $"{Math.Max(amPlays, pmPlays)} plays");

        var firstPlay = events.Min(e => e.DatePlayed).ToLocalTime();
        var firstBinge = bingeGroup?.Key ?? firstPlay.Date;
        var resFactor = new TextStat("Resurrection", $"{Math.Max(0, (firstBinge - firstPlay.Date).TotalDays):F0} days", "From discovery to peak binge");

        int[] milestones = { 10, 50, 100, 500, 1000, 5000, 10000 };
        int nextMilestone = milestones.FirstOrDefault(m => m > plays);
        var milestoneStat = new TextStat("Next Milestone", nextMilestone > 0 ? $"{plays}/{nextMilestone}" : "Legendary", "Plays to next tier");

        var recentSkips = analyzed.ExplicitSkips.OrderByDescending(e => e.DatePlayed).Take(5).Select(e => e.PositionInSeconds).ToList();
        var oldSkips = analyzed.ExplicitSkips.OrderBy(e => e.DatePlayed).Take(5).Select(e => e.PositionInSeconds).ToList();
        double recentAvg = recentSkips.Count > 0 ? recentSkips.Average() : 0;
        double oldAvg = oldSkips.Count > 0 ? oldSkips.Average() : 0;
        var skipVelStat = analyzed.ExplicitSkips.Count < 6
            ? new TextStat("Skip Trend", "Need 6+ skips", $"Currently {analyzed.ExplicitSkips.Count} explicit skips")
            : new TextStat("Skip Trend", recentAvg >= oldAvg ? "More Patient" : "Less Patient", "Patience trend over time");

        var nextAnni = new DateTimeOffset(DateTime.Now.Year, firstPlay.Month, firstPlay.Day, 0, 0, 0, firstPlay.Offset);
        if (nextAnni < DateTimeOffset.Now) nextAnni = nextAnni.AddYears(1);
        var anniStat = new TextStat("Discovery Anniversary", $"In {(nextAnni - DateTimeOffset.Now).TotalDays:F0} days", firstPlay.ToString("MMM d, yyyy"));

        return new SongSnapshot(
            CommonStatsHelper.GetTotalPlayTime(analyzed), seasonalStat, repeatStat, amPmStat, resFactor,
            CommonStatsHelper.GetPlaySkipRatio(analyzed), milestoneStat, skipVelStat, anniStat,
            CommonStatsHelper.GetTimeOfDayHeatmap(analyzed), CommonStatsHelper.GetDayOfWeekHeatmap(analyzed),
            CommonStatsHelper.GetRollingMonthlyTrend(analyzed), CommonStatsHelper.GetRollingWeeklyTrend(analyzed),
            CommonStatsHelper.GetDiscoveryLifespan(events), compRate, avgDur, binge, predict, eddStat,
            streakStat, patienceStat, radar, dropOff, pairings, hourOfPowerStat);
    }

    private record SongSnapshot(TextStat TotalTime,TextStat SeasonalStat, TextStat RepeatStat, TextStat AmPmStat, TextStat ResFactor, IReadOnlyList<ChartPoint> PlaySkipRatio,TextStat MileStoneStat,TextStat SkipVelStat,TextStat AnnivStat, IReadOnlyList<ChartPoint> TimeOfDayHeatmap, IReadOnlyList<ChartPoint> DayOfWeekHeatmap, IReadOnlyList<TrendStat> MonthlyTrend,  IReadOnlyList<TrendStat> WeeklyTrend, TextStat Lifespan, TextStat CompRate, TextStat AvgDuration, TextStat Binge, TextStat Predict, TextStat Eddington, TextStat Streak, TextStat TimeToSkip, IReadOnlyList<ChartPoint> Radar, IReadOnlyList<ChartPoint> DropOff, IReadOnlyList<SongPairing> Pairings, TextStat HourOfPowerStat)
    {
        public static SongSnapshot Empty()
        {
            return new SongSnapshot(TotalTime: new TextStat("", ""), SeasonalStat: new TextStat("", ""), RepeatStat: new TextStat("", ""), AmPmStat: new TextStat("", ""), ResFactor: new TextStat("", ""), PlaySkipRatio: new List<ChartPoint>(), MileStoneStat: new TextStat("", ""), SkipVelStat: new TextStat("", ""), AnnivStat: new TextStat("", ""), TimeOfDayHeatmap: new List<ChartPoint>(), DayOfWeekHeatmap: new List<ChartPoint>(), MonthlyTrend: new List<TrendStat>(), WeeklyTrend: new List<TrendStat>(), Lifespan: new TextStat("", ""), CompRate: new TextStat("", ""), AvgDuration: new TextStat("", ""), Binge: new TextStat("", ""), Predict: new TextStat("", ""), Eddington: new TextStat("", ""), Streak: new TextStat("", ""), TimeToSkip: new TextStat("", ""), Radar: new List<ChartPoint>(), DropOff: new List<ChartPoint>(), Pairings: new List<SongPairing>(), HourOfPowerStat: new TextStat("", ""));
        }
    }
}