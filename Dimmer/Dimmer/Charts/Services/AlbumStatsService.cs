using Realms;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading.Tasks;
using static Dimmer.Charts.Services.GeneralStatsService;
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
            .Do(_ =>
            {
                _isLoading.OnNext(true);
            })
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
            .Do(_ =>
            {
                _isLoading.OnNext(false);
            })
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
        if (album == null || songs.Count == 0 || events.Count == 0) return AlbumSnapshot.Empty();

        var analyzed = PlayEventAnalyzer.Analyze(events);
        int plays = analyzed.Plays.Count;   // PlayType == 3 ONLY
        int starts = analyzed.Starts.Count; // PlayType == 0

        var playsBySong = analyzed.Plays
            .Where(e => e.SongId.HasValue)
            .GroupBy(e => e.SongId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var skipsBySong = analyzed.AllSkips
            .Where(e => e.SongId.HasValue)
            .GroupBy(e => e.SongId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var startsBySong = analyzed.Starts
            .Where(e => e.SongId.HasValue)
            .GroupBy(e => e.SongId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var orderedSongs = songs.OrderBy(x => x.TrackNumber ?? 0).ToList();

        // 1. Golden Ratio
        double totalDur = songs.Sum(s => s.DurationInSeconds);
        double grTime = totalDur / 1.61803398875;
        double cum = 0;
        string grTrack = "Unknown";
        foreach (var s in orderedSongs)
        {
            cum += s.DurationInSeconds;
            if (cum >= grTime) { grTrack = s.Title; break; }
        }
        var golden = new TextStat("Golden Ratio Track", grTrack, "The aesthetic center");

        // 2. Album Completion (Completed Plays / Starts)
        var compRate = new TextStat(
            "Album Completion",
            starts > 0 ? $"{((double)plays / starts) * 100:F0}%" : "0%",
            $"{plays}/{starts} completed");

        // 3. Front to back (Days where >= 80% of album tracks had PlayType == 3)
        int f2b = analyzed.Plays
            .GroupBy(e => e.DatePlayed.ToLocalTime().Date)
            .Count(g => g.Select(e => e.SongId).Distinct().Count() >= songs.Count * 0.8);
        var front2Back = new TextStat("Front-To-Back Listens", f2b.ToString(), "Days >= 80% completed");

        // 4. Singles vs Filler (Plays only)
        var tp = orderedSongs
            .Select(s => new { Plays = playsBySong.GetValueOrDefault(s.Id), Label = s.Title })
            .OrderByDescending(c => c.Plays)
            .ToList();
        int top2 = tp.Take(2).Sum(x => x.Plays);
        int rest = tp.Skip(2).Sum(x => x.Plays);
        var singlesFill = new TextStat("Singles vs Rest", $"{top2} vs {rest}", "Top 2 tracks vs remainder");

        // 5. Listen Through Rate
        double avgLtr = songs.Count != 0 ? songs.Average(s => s.ListenThroughRate) : 0;
        var ltr = new TextStat("Avg Listen-Through", $"{avgLtr:F1}%", "Track retention");

        // 6. Most Skipped (Explicit + Deduced skips)
        var skipTrack = orderedSongs
            .OrderByDescending(s => skipsBySong.GetValueOrDefault(s.Id))
            .FirstOrDefault();
        int topSkipCount = skipTrack != null ? skipsBySong.GetValueOrDefault(skipTrack.Id) : 0;
        var skipped = new TextStat(
            "Most Skipped",
            topSkipCount > 0 ? skipTrack!.Title : "None",
            topSkipCount > 0 ? $"{topSkipCount} skips" : "Zero skips");

        // 7. Peak Discovery Day (Plays only)
        var peak = analyzed.Plays
            .GroupBy(e => e.DatePlayed.ToLocalTime().Date)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        var peakDay = new TextStat(
            "Peak Discovery",
            peak != null ? peak.Key.ToString("MMM d, yyyy") : "N/A",
            peak != null ? $"{peak.Count()} plays" : "");

        // Charts
        var curve = orderedSongs
            .Select(s => new ChartPoint($"Trk {s.TrackNumber ?? 0}", playsBySong.GetValueOrDefault(s.Id)))
            .ToList();
        var bpmFlow = orderedSongs
            .Select(s => new ChartPoint(s.Title, s.BPM ?? 0))
            .ToList();

        // Insights
        var insights = new List<InsightStat>();
        if (album.TrackTotal > 0 && songs.Count != album.TrackTotal)
            insights.Add(new InsightStat("Incomplete Album", $"You have {songs.Count} tracks, but the official album has {album.TrackTotal}.", "⚠️"));

        // Side A vs Side B (Plays only)
        int midPoint = (int)Math.Ceiling(songs.Count / 2.0);
        var sideAIds = orderedSongs.Where(s => (s.TrackNumber ?? 0) <= midPoint).Select(s => s.Id).ToHashSet();
        int sideAPlays = analyzed.Plays.Count(e => e.SongId.HasValue && sideAIds.Contains(e.SongId.Value));
        int sideBPlays = Math.Max(0, plays - sideAPlays);
        var sideStat = new TextStat("Side A vs Side B", $"{sideAPlays} / {sideBPlays}", "1st half vs 2nd half plays");

        // The Closer (Plays only)
        var firstTrack = orderedSongs.FirstOrDefault();
        var lastTrack = orderedSongs.LastOrDefault();
        int t1Plays = firstTrack != null ? playsBySong.GetValueOrDefault(firstTrack.Id) : 0;
        int tNPlays = lastTrack != null ? playsBySong.GetValueOrDefault(lastTrack.Id) : 0;
        var closerStat = new TextStat("The Closer Metric", t1Plays > 0 ? $"{((double)tNPlays / t1Plays) * 100:F0}%" : "0%", "Track N vs Track 1 plays");

        // Patience Index (Explicit skips have real PositionInSeconds)
        var patienceStat = new TextStat(
            "Album Patience",
            analyzed.ExplicitSkips.Count != 0
                ? TimeSpan.FromSeconds(analyzed.ExplicitSkips.Average(e => e.PositionInSeconds)).ToString(@"mm\:ss")
                : "Infinite",
            "Avg time before a skip");

        // Consumption Velocity
        var completedIds = analyzed.Plays
            .Where(e => e.SongId.HasValue)
            .Select(e => e.SongId!.Value)
            .Distinct()
            .ToHashSet();
        var veloStat = new TextStat(
            "Consumption Velocity",
            completedIds.Count == songs.Count && analyzed.Plays.Count > 0
                ? $"{(analyzed.Plays[^1].DatePlayed - events[0].DatePlayed).TotalDays:F1} days"
                : "Incomplete",
            $"{completedIds.Count}/{songs.Count} tracks completed");

        // Interlude Survival (Explicit + Deduced skips on tracks < 2m)
        var shortSongs = songs.Where(s => s.DurationInSeconds < 120).Select(s => s.Id).ToHashSet();
        int shortSkips = shortSongs.Sum(id => skipsBySong.GetValueOrDefault(id));
        var interludeStat = new TextStat("Interlude Survival", shortSongs.Count != 0 ? $"{shortSkips} skips" : "No short tracks", "Skips on tracks < 2m");

        // Album Vibe (Plays only)
        var restDay = analyzed.Plays
            .GroupBy(e => e.DatePlayed.ToLocalTime().DayOfWeek)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        var restStat = new TextStat("Album Vibe", restDay != null ? restDay.Key.ToString() : "N/A", "Most popular day");

        // Core Trio (Top 3 by Plays)
        var coreTrio = tp.Take(3).Select(c => c.Label).ToList();
        var trioStat = new TextStat("The Core Trio", coreTrio.Count > 0 ? string.Join(", ", coreTrio) : "N/A", "Top 3 pillars of this album");

        // Track 1 Skips (Explicit + Deduced skips / Starts)
        int t1Skips = firstTrack != null ? skipsBySong.GetValueOrDefault(firstTrack.Id) : 0;
        int t1Starts = firstTrack != null ? startsBySong.GetValueOrDefault(firstTrack.Id) : 0;
        var introStat = new TextStat("Track 1 Skips", t1Starts > 0 ? $"{((double)t1Skips / t1Starts) * 100:F0}%" : "0%", "Skip rate of opener");

        return new AlbumSnapshot(
            SideStat: sideStat,
            CloserStat: closerStat,
            PatienceStat: patienceStat,
            VeloStat: veloStat,
            InterludeStat: interludeStat,
            RestStat: restStat,
            TrioStat: trioStat,
            IntroStat: introStat,
            TotalTime: CommonStatsHelper.GetTotalPlayTime(analyzed),
            PlaySkipRatio: CommonStatsHelper.GetPlaySkipRatio(analyzed),
            TimeOfDayHeatmap: CommonStatsHelper.GetTimeOfDayHeatmap(analyzed),
            DayOfWeekHeatmap: CommonStatsHelper.GetDayOfWeekHeatmap(analyzed),
            MonthlyTrend: CommonStatsHelper.GetRollingMonthlyTrend(analyzed),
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

    public record AlbumWrappedOptions(
    ObjectId AlbumId,
    DateRangeFilter Filter = DateRangeFilter.AllTime,
    int TopCount = 10,
    bool IncludeIsFavorite = true,
    bool IncludePlayCount = true,
    bool IncludeTopTracks = true,
    bool IncludeMostSkipped = true,
    bool IncludeArtists = true,
    bool IncludePacingStats = true,
    ObjectId? HeroSongId = null);

    public Task<WrappedCardPayload> BuildAlbumWrappedAsync(AlbumWrappedOptions options)
    {
        int topN = Math.Clamp(options.TopCount, 1, 15);

        return Task.Run(() =>
        {
            using var bgRealm = _realmF.GetRealmInstance();
            var album = bgRealm.Find<AlbumModel>(options.AlbumId);
            var songs = album?.SongsInAlbum?.ToList() ?? new List<SongModel>();
            var songMap = songs.ToDictionary(s => s.Id);
            var songIds = songMap.Keys.ToHashSet();

            var nowLocal = DateTimeOffset.Now;
            var cutoff = options.Filter switch
            {
                DateRangeFilter.Today => new DateTimeOffset(nowLocal.Date, nowLocal.Offset),
                DateRangeFilter.Last7Days => nowLocal.AddDays(-7),
                DateRangeFilter.Last15Days => nowLocal.AddDays(-15),
                DateRangeFilter.Last30Days => nowLocal.AddDays(-30),
                DateRangeFilter.Last90Days => nowLocal.AddDays(-90),
                DateRangeFilter.Last365Days => nowLocal.AddYears(-1),
                _ => DateTimeOffset.MinValue
            };

            var periodEvents = bgRealm.All<DimmerPlayEvent>()
                .AsEnumerable()
                .Where(e =>
                    e.SongId.HasValue &&
                    songIds.Contains(e.SongId.Value) &&
                    (cutoff == DateTimeOffset.MinValue || e.DatePlayed >= cutoff))
                .OrderBy(e => e.DatePlayed)
                .ToList();

            var analyzed = PlayEventAnalyzer.Analyze(periodEvents);
            var plays = analyzed.Plays; // PlayType == 3 ONLY
            var totalTime = CommonStatsHelper.GetTotalPlayTime(analyzed);

            var playsBySong = plays
                .GroupBy(e => e.SongId!.Value)
                .ToDictionary(g => g.Key, g => g.Count());

            var skipsBySong = analyzed.AllSkips
                .Where(e => e.SongId.HasValue)
                .GroupBy(e => e.SongId!.Value)
                .ToDictionary(g => g.Key, g => g.Count());

            var sections = new List<WrappedSection>();

            if (options.IncludeTopTracks)
            {
                var topTracks = songs
                    .Select(s => new { Song = s, Count = playsBySong.GetValueOrDefault(s.Id) })
                    .Where(x => x.Count > 0)
                    .OrderByDescending(x => x.Count)
                    .Take(topN)
                    .Select((x, i) => new WrappedEntryItem(i + 1, x.Song.Title, x.Count, x.Song.IsFavorite, x.Song.CoverImagePath))
                    .ToList();

                if (topTracks.Count > 0)
                    sections.Add(new WrappedSection($"TOP {topTracks.Count} TRACKS", topTracks));
            }

            if (options.IncludeMostSkipped)
            {
                var mostSkipped = songs
                    .Select(s => new { Song = s, Skips = skipsBySong.GetValueOrDefault(s.Id) })
                    .Where(x => x.Skips > 0)
                    .OrderByDescending(x => x.Skips)
                    .Take(topN)
                    .Select((x, i) => new WrappedEntryItem(i + 1, x.Song.Title, x.Skips, x.Song.IsFavorite, x.Song.CoverImagePath, $"{x.Skips} skips"))
                    .ToList();

                if (mostSkipped.Count > 0)
                    sections.Add(new WrappedSection("MOST SKIPPED", mostSkipped, ForceShowRightText: true));
            }

            if (options.IncludeArtists)
            {
                var artistEntries = plays
                    .Where(e => songMap[e.SongId!.Value].Artist != null)
                    .GroupBy(e => songMap[e.SongId!.Value].Artist!.Id)
                    .OrderByDescending(g => g.Count())
                    .Take(topN)
                    .Select((g, i) =>
                    {
                        var art = songMap[g.First().SongId!.Value].Artist!;
                        return new WrappedEntryItem(i + 1, art.Name, g.Count(), art.IsFavorite, art.ImagePath);
                    })
                    .ToList();

                if (artistEntries.Count > 0)
                    sections.Add(new WrappedSection("ALBUM ARTISTS", artistEntries));
            }

            if (options.IncludePacingStats)
            {
                var orderedSongs = songs.OrderBy(s => s.TrackNumber ?? 0).ToList();
                double totalDur = orderedSongs.Sum(s => s.DurationInSeconds);
                double grTime = totalDur / 1.61803398875;
                double cum = 0;
                string grTrack = "N/A";
                foreach (var s in orderedSongs) { cum += s.DurationInSeconds; if (cum >= grTime) { grTrack = s.Title; break; } }

                int mid = (int)Math.Ceiling(orderedSongs.Count / 2.0);
                var sideAIds = orderedSongs.Where(s => (s.TrackNumber ?? 0) <= mid).Select(s => s.Id).ToHashSet();
                int sideA = plays.Count(e => sideAIds.Contains(e.SongId!.Value));
                int sideB = Math.Max(0, plays.Count - sideA);

                int starts = analyzed.Starts.Count;
                string compPct = starts > 0 ? $"{((double)plays.Count / starts) * 100:F0}%" : "0%";

                int t1 = orderedSongs.FirstOrDefault() is { } f ? playsBySong.GetValueOrDefault(f.Id) : 0;
                int tN = orderedSongs.LastOrDefault() is { } l ? playsBySong.GetValueOrDefault(l.Id) : 0;
                string closerPct = t1 > 0 ? $"{((double)tN / t1) * 100:F0}%" : "0%";

                var pacingItems = new List<WrappedEntryItem>
            {
                new(1, "Golden Ratio", 0, false, null, grTrack),
                new(2, "Completion", 0, false, null, compPct),
                new(3, "Side A / Side B", 0, false, null, $"{sideA} / {sideB}"),
                new(4, "The Closer", 0, false, null, closerPct)
            };
                sections.Add(new WrappedSection("ALBUM PACING", pacingItems, ForceShowRightText: true));
            }

            SongModel? heroSong = options.HeroSongId.HasValue && songMap.TryGetValue(options.HeroSongId.Value, out var picked)
                ? picked
                : null;
            string? heroArt = heroSong?.CoverImagePath ?? album?.ImagePath;

            return new WrappedCardPayload(
                ScopeTitle: $"ALBUM • {options.Filter.ToString().ToUpperInvariant()}",
                TotalTimeText: totalTime.Value,
                TotalPlays: plays.Count,
                HeroSongTitle: album?.Name ?? "Album",
                HeroSongArtist: heroSong != null ? $"Hero: {heroSong.Title}" : $"{songs.Count} Tracks",
                HeroSongIsFavorite: heroSong?.IsFavorite ?? false,
                HeroArtworkPath: heroArt,
                Options: new WrappedBuilderOptions(options.Filter, topN, options.IncludeIsFavorite, options.IncludePlayCount),
                TopSongs: Array.Empty<WrappedEntryItem>(),
                TopArtists: Array.Empty<WrappedEntryItem>(),
                TopAlbums: Array.Empty<WrappedEntryItem>(),
                TopGenres: Array.Empty<WrappedEntryItem>(),
                CustomSections: sections);
        });
    }
}