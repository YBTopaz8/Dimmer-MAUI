using Realms;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading.Tasks;
namespace Dimmer.Charts.Services;




public class AlbumStatsService
{
    private readonly IRealmFactory _realmF;
    private readonly Realm _mainThreadRealm;
    private readonly BehaviorSubject<ObjectId?> _currentAlbumId = new(null);
    private readonly BehaviorSubject<bool> _isLoading = new(false);

    public void SetAlbumId(ObjectId id) => _currentAlbumId.OnNext(id);
    public IObservable<bool> IsLoading => _isLoading.AsObservable();

    // 6 Common
    public IObservable<TextStat> TotalTime { get; }
    public IObservable<IReadOnlyList<ChartPoint>> PlaySkipRatio { get; }
    public IObservable<IReadOnlyList<ChartPoint>> TimeOfDayHeatmap { get; }
    public IObservable<IReadOnlyList<ChartPoint>> DayOfWeekHeatmap { get; }
    public IObservable<IReadOnlyList<TrendStat>> MonthlyTrend { get; }
    public IObservable<TextStat> Lifespan { get; }

    // 10 Distinct
    public IObservable<TextStat> GoldenRatioTrack { get; }
    public IObservable<TextStat> AlbumCompletionRate { get; }
    public IObservable<TextStat> FrontToBackIndex { get; }
    public IObservable<TextStat> SinglesVsFiller { get; }
    public IObservable<TextStat> ListenThroughRate { get; }
    public IObservable<TextStat> SkippedTrackId { get; }
    public IObservable<TextStat> PeakDiscoveryDay { get; }
    public IObservable<IReadOnlyList<ChartPoint>> PlaysPerTrack { get; }
    public IObservable<IReadOnlyList<ChartPoint>> BpmFlow { get; }
    public IObservable<IReadOnlyList<InsightStat>> Insights { get; }

    public IObservable<TextStat> SideAVsSideB { get; }
    public IObservable<TextStat> TheCloser { get; }
    public IObservable<TextStat> AlbumPatience { get; }
    public IObservable<TextStat> ConsumptionVelocity { get; }
    public IObservable<TextStat> InterludeSurvival { get; }
    public IObservable<TextStat> AlbumVibe { get; }
    public IObservable<TextStat> CoreTrio { get; }
    public IObservable<TextStat> IntroSkipRate { get; }
    public AlbumStatsService(IRealmFactory realmF)
    {
        _realmF = realmF;
        _mainThreadRealm = _realmF.GetRealmInstance();

        var snapshotStream = _currentAlbumId
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ObserveOn(RxSchedulers.UI)
            .Select(albId =>
                _mainThreadRealm.All<DimmerPlayEvent>()
                    .AsObservableChangeSet()
                    .Throttle(TimeSpan.FromMilliseconds(200), RxSchedulers.UI)
                    .Select(_ => albId))
            .Switch()
            .Do(_ => _isLoading.OnNext(true))
            .ObserveOn(RxSchedulers.Background)
            .Select(id =>
            {
                try
                {
                    using var bgRealm = _realmF.GetRealmInstance();
                    var album = bgRealm.Find<AlbumModel>(id);
                    var songs = album?.SongsInAlbum?.ToList() ?? new List<SongModel>();
                    var songIds = songs.Select(s => s.Id).ToHashSet();

                    var evs = bgRealm.All<DimmerPlayEvent>()
                        .AsEnumerable()
                        .Where(e => e.SongId.HasValue && songIds.Contains(e.SongId.Value))
                        .OrderBy(e => e.DatePlayed)
                        .ToList();

                    return CalculateSnapshot(album, songs, evs);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[AlbumStatsService] Error: {ex}");
                    return AlbumSnapshot.Empty();
                }
            })
            .ObserveOn(RxSchedulers.UI)
            .Do(_ => _isLoading.OnNext(false))
            .Publish()
            .RefCount();

        TotalTime = snapshotStream.Select(s => s.TotalTime).ObserveOn(RxSchedulers.UI);
        PlaySkipRatio = snapshotStream.Select(s => s.PlaySkipRatio).ObserveOn(RxSchedulers.UI);
        TimeOfDayHeatmap = snapshotStream.Select(s => s.TimeOfDayHeatmap).ObserveOn(RxSchedulers.UI);
        DayOfWeekHeatmap = snapshotStream.Select(s => s.DayOfWeekHeatmap).ObserveOn(RxSchedulers.UI);
        MonthlyTrend = snapshotStream.Select(s => s.MonthlyTrend).ObserveOn(RxSchedulers.UI);
        Lifespan = snapshotStream.Select(s => s.Lifespan).ObserveOn(RxSchedulers.UI);

        GoldenRatioTrack = snapshotStream.Select(s => s.Golden).ObserveOn(RxSchedulers.UI);
        AlbumCompletionRate = snapshotStream.Select(s => s.CompRate).ObserveOn(RxSchedulers.UI);
        FrontToBackIndex = snapshotStream.Select(s => s.FrontToBack).ObserveOn(RxSchedulers.UI);
        SinglesVsFiller = snapshotStream.Select(s => s.SinglesFiller).ObserveOn(RxSchedulers.UI);
        ListenThroughRate = snapshotStream.Select(s => s.LTR).ObserveOn(RxSchedulers.UI);
        SkippedTrackId = snapshotStream.Select(s => s.Skipped).ObserveOn(RxSchedulers.UI);
        PeakDiscoveryDay = snapshotStream.Select(s => s.PeakDay).ObserveOn(RxSchedulers.UI);
        PlaysPerTrack = snapshotStream.Select(s => s.PlaysCurve).ObserveOn(RxSchedulers.UI);
        BpmFlow = snapshotStream.Select(s => s.BpmFlow).ObserveOn(RxSchedulers.UI);
        Insights = snapshotStream.Select(s => s.Insights).ObserveOn(RxSchedulers.UI);

        SideAVsSideB = snapshotStream.Select(s => s.SideStat).ObserveOn(RxSchedulers.UI);
        TheCloser = snapshotStream.Select(s => s.CloserStat).ObserveOn(RxSchedulers.UI);
        AlbumPatience = snapshotStream.Select(s => s.PatienceStat).ObserveOn(RxSchedulers.UI);
        ConsumptionVelocity = snapshotStream.Select(s => s.VeloStat).ObserveOn(RxSchedulers.UI);
        InterludeSurvival = snapshotStream.Select(s => s.InterludeStat).ObserveOn(RxSchedulers.UI);
        AlbumVibe = snapshotStream.Select(s => s.RestStat).ObserveOn(RxSchedulers.UI);
        CoreTrio = snapshotStream.Select(s => s.TrioStat).ObserveOn(RxSchedulers.UI);
        IntroSkipRate = snapshotStream.Select(s => s.IntroStat).ObserveOn(RxSchedulers.UI);
    }

    private AlbumSnapshot CalculateSnapshot(AlbumModel? album, List<SongModel> songs, List<DimmerPlayEvent> events)
    {
        if (album == null || songs.Count == 0) return AlbumSnapshot.Empty();

        int plays = events.Count(e => e.PlayType == 0);
        int comps = events.Count(e => e.PlayType == 3);

        // 1. Golden Ratio
        double totalDur = songs.Sum(s => s.DurationInSeconds);
        double grTime = totalDur / 1.61803398875;
        double cum = 0;
        string grTrack = "Unknown";
        var orderedSongs = songs.OrderBy(x => x.TrackNumber ?? 0).ToList();
        foreach (var s in orderedSongs)
        {
            cum += s.DurationInSeconds;
            if (cum >= grTime) { grTrack = s.Title; break; }
        }
        var golden = new TextStat("Golden Ratio Track", grTrack, "The aesthetic center");

        // 2. Completion Rate
        var compRate = new TextStat("Album Completion", plays > 0 ? $"{((double)comps / plays) * 100:F0}%" : "0%", $"{comps}/{plays} completes");

        // 3. Front to back
        int f2b = events
            .GroupBy(e => e.DatePlayed.ToLocalTime().Date)
            .Count(g => g.Select(e => e.SongId).Distinct().Count() >= songs.Count * 0.8);
        var front2Back = new TextStat("Front-To-Back Listens", f2b.ToString(), "Days >= 80% heard");

        // 4. Singles vs Filler
        var tp = orderedSongs
            .Select(s => new { Plays = events.Count(e => e.SongId == s.Id && e.PlayType == 0), Label = s.Title })
            .OrderByDescending(c => c.Plays)
            .ToList();
        int top2 = tp.Take(2).Sum(x => x.Plays);
        int rest = tp.Skip(2).Sum(x => x.Plays);
        var singlesFill = new TextStat("Singles vs Rest", $"{top2} vs {rest}", "Top 2 tracks vs remainder");

        // 5. Listen Through Rate
        double avgLtr = songs.Count != 0 ? songs.Average(s => s.ListenThroughRate) : 0;
        var ltr = new TextStat("Avg Listen-Through", $"{avgLtr:F1}%", "Track retention");

        // 6. Most Skipped
        var skipTrack = orderedSongs
            .OrderByDescending(s => events.Count(e => e.SongId == s.Id && e.PlayType == 5))
            .FirstOrDefault();
        var skipped = new TextStat("Most Skipped", skipTrack != null ? skipTrack.Title : "N/A", "Highest skip count");

        // 7. Peak Day
        var peak = events
            .GroupBy(e => e.DatePlayed.ToLocalTime().Date)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        var peakDay = new TextStat("Peak Discovery", peak != null ? peak.Key.ToString("MMM d, yyyy") : "N/A", peak != null ? $"{peak.Count()} events" : "");

        // Charts
        var curve = orderedSongs
            .Select(s => new ChartPoint($"Trk {s.TrackNumber ?? 0}", events.Count(e => e.SongId == s.Id && e.PlayType == 0)))
            .ToList();
        var bpmFlow = orderedSongs
            .Select(s => new ChartPoint(s.Title, s.BPM ?? 0))
            .ToList();

        // Insights
        var insights = new List<InsightStat>();
        if (album.TrackTotal > 0 && songs.Count != album.TrackTotal)
            insights.Add(new InsightStat("Incomplete Album", $"You have {songs.Count} tracks, but the official album has {album.TrackTotal}.", "⚠️"));

        // Side A vs Side B (fixed: filtered to PlayType == 0)
        int midPoint = (int)Math.Ceiling(songs.Count / 2.0);
        var sideAIds = orderedSongs.Where(s => (s.TrackNumber ?? 0) <= midPoint).Select(s => s.Id).ToHashSet();
        int sideAPlays = events.Count(e => e.PlayType == 0 && e.SongId.HasValue && sideAIds.Contains(e.SongId.Value));
        int sideBPlays = Math.Max(0, plays - sideAPlays);
        var sideStat = new TextStat("Side A vs Side B", $"{sideAPlays} / {sideBPlays}", "1st half vs 2nd half plays");

        // The Closer
        var firstTrack = orderedSongs.FirstOrDefault();
        var lastTrack = orderedSongs.LastOrDefault();
        int t1Plays = events.Count(e => e.SongId == firstTrack?.Id && e.PlayType == 0);
        int tNPlays = events.Count(e => e.SongId == lastTrack?.Id && e.PlayType == 0);
        var closerStat = new TextStat("The Closer Metric", t1Plays > 0 ? $"{((double)tNPlays / t1Plays) * 100:F0}%" : "0%", "Track N vs Track 1 plays");

        // Patience Index
        var albumSkips = events.Where(e => e.PlayType == 5).ToList();
        var patienceStat = new TextStat(
            "Album Patience",
            albumSkips.Count != 0 ? TimeSpan.FromSeconds(albumSkips.Average(e => e.PositionInSeconds)).ToString(@"mm\:ss") : "Infinite",
            "Avg time before a skip");

        // Consumption Velocity (events are sorted chronologically)
        var completedIds = events.Where(e => e.PlayType == 3 && e.SongId.HasValue).Select(e => e.SongId!.Value).Distinct().ToHashSet();
        var veloStat = new TextStat(
            "Consumption Velocity",
            completedIds.Count == songs.Count && events.Count > 0
                ? $"{(events.Last(e => e.SongId.HasValue && completedIds.Contains(e.SongId.Value)).DatePlayed - events[0].DatePlayed).TotalDays:F1} days"
                : "Incomplete",
            $"{completedIds.Count}/{songs.Count} tracks completed");

        // Interlude Survival
        var shortSongs = songs.Where(s => s.DurationInSeconds < 120).Select(s => s.Id).ToHashSet();
        int shortSkips = events.Count(e => e.SongId.HasValue && shortSongs.Contains(e.SongId.Value) && e.PlayType == 5);
        var interludeStat = new TextStat("Interlude Survival", shortSongs.Count != 0 ? $"{shortSkips} skips" : "No short tracks", "Skips on tracks < 2m");

        // Album Vibe
        var restDay = events.GroupBy(e => e.DatePlayed.ToLocalTime().DayOfWeek).OrderByDescending(g => g.Count()).FirstOrDefault();
        var restStat = new TextStat("Album Vibe", restDay != null ? restDay.Key.ToString() : "N/A", "Most popular day");

        // Core Trio
        var coreTrio = tp.Take(3).Select(c => c.Label).ToList();
        var trioStat = new TextStat("The Core Trio", coreTrio.Count > 0 ? string.Join(", ", coreTrio) : "N/A", "Top 3 pillars of this album");

        // Intro Skip Rate
        int t1Skips = events.Count(e => e.SongId == firstTrack?.Id && e.PlayType == 5);
        var introStat = new TextStat("Track 1 Skips", t1Plays > 0 ? $"{((double)t1Skips / t1Plays) * 100:F0}%" : "0%", "Skip rate of opener");

        return new AlbumSnapshot(
            SideStat: sideStat,
            CloserStat: closerStat,
            PatienceStat: patienceStat,
            VeloStat: veloStat,
            InterludeStat: interludeStat,
            RestStat: restStat,
            TrioStat: trioStat,
            IntroStat: introStat,
            TotalTime: CommonStatsHelper.GetTotalPlayTime(events),
            PlaySkipRatio: CommonStatsHelper.GetPlaySkipRatio(events),
            TimeOfDayHeatmap: CommonStatsHelper.GetTimeOfDayHeatmap(events),
            DayOfWeekHeatmap: CommonStatsHelper.GetDayOfWeekHeatmap(events),
            MonthlyTrend: CommonStatsHelper.GetRollingMonthlyTrend(events),
            Lifespan: CommonStatsHelper.GetDiscoveryLifespan(events),
            Golden: golden,
            CompRate: compRate,
            FrontToBack: front2Back,
            SinglesFiller: singlesFill,
            LTR: ltr,
            Skipped: skipped,
            PeakDay: peakDay,
            PlaysCurve: curve,
            BpmFlow: bpmFlow,
            Insights: insights);
    }
    private record AlbumSnapshot(TextStat SideStat, TextStat CloserStat, TextStat PatienceStat, TextStat VeloStat, TextStat InterludeStat, TextStat RestStat, TextStat TrioStat, TextStat IntroStat , TextStat TotalTime, IReadOnlyList<ChartPoint> PlaySkipRatio, IReadOnlyList<ChartPoint> TimeOfDayHeatmap, IReadOnlyList<ChartPoint> DayOfWeekHeatmap, IReadOnlyList<TrendStat> MonthlyTrend, TextStat Lifespan, TextStat Golden, TextStat CompRate, TextStat FrontToBack, TextStat SinglesFiller, TextStat LTR, TextStat Skipped, TextStat PeakDay, IReadOnlyList<ChartPoint> PlaysCurve, IReadOnlyList<ChartPoint> BpmFlow, IReadOnlyList<InsightStat> Insights)
    { public static AlbumSnapshot Empty() => new AlbumSnapshot(SideStat: new("", ""), CloserStat: new("", ""), PatienceStat: new("", ""), VeloStat: new("", ""), InterludeStat: new("", ""), RestStat: new("", ""), TrioStat: new("", ""), IntroStat: new("", ""), TotalTime: new("", ""), PlaySkipRatio: new List<ChartPoint>(), TimeOfDayHeatmap: new List<ChartPoint>(), DayOfWeekHeatmap: new List<ChartPoint>(), MonthlyTrend: new List<TrendStat>(), Lifespan: new("", ""), Golden: new("", ""), CompRate: new("", ""), FrontToBack: new("", ""), SinglesFiller: new("", ""), LTR: new("", ""), Skipped: new("", ""), PeakDay: new("", ""), PlaysCurve: new List<ChartPoint>(), BpmFlow: new List<ChartPoint>(), Insights: new List<InsightStat>()); }
}