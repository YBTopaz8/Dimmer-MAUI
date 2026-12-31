using System.Diagnostics;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using DynamicData;
using Realms;

namespace Dimmer.Charts.Services;

public enum DateRangeFilter
{
    AllTime,
    Today,
    Last7Days,
    Last15Days,
    Last30Days,
    Last90Days,
    Last365Days
}

public class GeneralStatsService
{
    private readonly IRealmFactory _realmF;
    private readonly Realm _mainThreadRealm;
    private readonly BehaviorSubject<DateRangeFilter> _dateFilter = new(DateRangeFilter.AllTime);
    private readonly BehaviorSubject<bool> _isLoading = new(false);

    public void SetDateFilter(DateRangeFilter filter) => _dateFilter.OnNext(filter);
    public IObservable<bool> IsLoading => _isLoading.AsObservable();

    // 6 Common
    public IObservable<TextStat> TotalTime { get; }
    public IObservable<IReadOnlyList<ChartPoint>> PlaySkipRatio { get; }
    public IObservable<IReadOnlyList<ChartPoint>> TimeOfDayHeatmap { get; }
    public IObservable<IReadOnlyList<ChartPoint>> DayOfWeekHeatmap { get; }
    public IObservable<IReadOnlyList<TrendStat>> MonthlyTrend { get; }
    public IObservable<TextStat> Lifespan { get; }

    // 7 Core Distinct
    public IObservable<TextStat> IntrovertExtrovertScore { get; }
    public IObservable<TextStat> SkipToCompletionRatio { get; }
    public IObservable<TextStat> CenterOfGravityYear { get; }
    public IObservable<TextStat> ParetoPrinciple { get; }
    public IObservable<TextStat> PrimaryDecade { get; }
    public IObservable<TextStat> Adventurousness { get; }
    public IObservable<TextStat> LibraryChurn { get; }

    // 8 Library Character & Health Metrics (Previously hidden!)
    public IObservable<TextStat> StalenessIndex { get; }
    public IObservable<TextStat> CoreAnchor { get; }
    public IObservable<TextStat> FlowDisruptor { get; }
    public IObservable<TextStat> BpmRange { get; }
    public IObservable<TextStat> InstrumentalRatio { get; }
    public IObservable<TextStat> DefiningEra { get; }
    public IObservable<TextStat> LibraryScale { get; }
    public IObservable<TextStat> AvgTrackLength { get; }

    // Leaderboards & Health
    public IObservable<IReadOnlyList<LeaderboardItem>> TopSongs { get; }
    public IObservable<IReadOnlyList<LeaderboardItem>> TopArtists { get; }
    public IObservable<IReadOnlyList<LeaderboardItem>> MusicalTrinity { get; }
    public IObservable<IReadOnlyList<LeaderboardItem>> ForgottenGems { get; }
    public IObservable<IReadOnlyList<LeaderboardItem>> FibonacciArtists { get; }
    public IObservable<IReadOnlyList<HealthIssue>> LibraryHealth { get; }

    public GeneralStatsService(IRealmFactory realmF)
    {
        _realmF = realmF;
        _mainThreadRealm = _realmF.GetRealmInstance();

        var dbChangeSignal = _mainThreadRealm.All<DimmerPlayEvent>()
            .AsObservableChangeSet()
            .ObserveOn(RxSchedulers.UI)
            .Select(_ => true);

        var snapshotStream = Observable.CombineLatest(dbChangeSignal, _dateFilter, (_, f) => f)
            .Throttle(TimeSpan.FromMilliseconds(350), RxSchedulers.UI)
            .Do(_ => _isLoading.OnNext(true))
            .ObserveOn(TaskPoolScheduler.Default)
            .Select(filter =>
            {
                try
                {
                    using var bgRealm = _realmF.GetRealmInstance();
                    return CalculateSnapshot(bgRealm, filter);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[GeneralStatsService] Error: {ex}");
                    return GeneralSnapshot.Empty();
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

        IntrovertExtrovertScore = snapshotStream.Select(s => s.IntroExtro).ObserveOn(RxSchedulers.UI);
        SkipToCompletionRatio = snapshotStream.Select(s => s.SkipRatio).ObserveOn(RxSchedulers.UI);
        CenterOfGravityYear = snapshotStream.Select(s => s.CenterYear).ObserveOn(RxSchedulers.UI);
        ParetoPrinciple = snapshotStream.Select(s => s.Pareto).ObserveOn(RxSchedulers.UI);
        PrimaryDecade = snapshotStream.Select(s => s.PrimaryDecade).ObserveOn(RxSchedulers.UI);
        Adventurousness = snapshotStream.Select(s => s.Adventurous).ObserveOn(RxSchedulers.UI);
        LibraryChurn = snapshotStream.Select(s => s.Churn).ObserveOn(RxSchedulers.UI);

        StalenessIndex = snapshotStream.Select(s => s.StaleStat).ObserveOn(RxSchedulers.UI);
        CoreAnchor = snapshotStream.Select(s => s.AnchorStat).ObserveOn(RxSchedulers.UI);
        FlowDisruptor = snapshotStream.Select(s => s.DisruptorStat).ObserveOn(RxSchedulers.UI);
        BpmRange = snapshotStream.Select(s => s.Bpm).ObserveOn(RxSchedulers.UI);
        InstrumentalRatio = snapshotStream.Select(s => s.InstrumentalStat).ObserveOn(RxSchedulers.UI);
        DefiningEra = snapshotStream.Select(s => s.DecadeStat).ObserveOn(RxSchedulers.UI);
        LibraryScale = snapshotStream.Select(s => s.SizeStat).ObserveOn(RxSchedulers.UI);
        AvgTrackLength = snapshotStream.Select(s => s.AvgLengthStat).ObserveOn(RxSchedulers.UI);

        TopSongs = snapshotStream.Select(s => s.TopSongs).ObserveOn(RxSchedulers.UI);
        TopArtists = snapshotStream.Select(s => s.TopArtists).ObserveOn(RxSchedulers.UI);
        MusicalTrinity = snapshotStream.Select(s => s.Trinity).ObserveOn(RxSchedulers.UI);
        ForgottenGems = snapshotStream.Select(s => s.ForgottenGems).ObserveOn(RxSchedulers.UI);
        FibonacciArtists = snapshotStream.Select(s => s.Fibonacci).ObserveOn(RxSchedulers.UI);
        LibraryHealth = snapshotStream.Select(s => s.Health).ObserveOn(RxSchedulers.UI);
    }

    private GeneralSnapshot CalculateSnapshot(Realm bgRealm, DateRangeFilter filter)
    {
        var nowLocal = DateTimeOffset.Now;
        var cutoff = filter switch
        {
            DateRangeFilter.Today => new DateTimeOffset(nowLocal.Date, nowLocal.Offset),
            DateRangeFilter.Last7Days => nowLocal.AddDays(-7),
            DateRangeFilter.Last15Days => nowLocal.AddDays(-15),
            DateRangeFilter.Last30Days => nowLocal.AddDays(-30),
            DateRangeFilter.Last90Days => nowLocal.AddDays(-90),
            DateRangeFilter.Last365Days => nowLocal.AddYears(-1),
            _ => DateTimeOffset.MinValue
        };

        var allEvents = bgRealm.All<DimmerPlayEvent>().OrderBy(e => e.DatePlayed).ToList();
        var periodEvents = cutoff == DateTimeOffset.MinValue
            ? allEvents
            : allEvents.Where(e => (e.EventDate) >= cutoff).ToList();

        var allAnalyzed = PlayEventAnalyzer.Analyze(allEvents);
        var periodAnalyzed = PlayEventAnalyzer.Analyze(periodEvents);

        var allSongs = bgRealm.All<SongModel>().ToList();
        var songMap = allSongs.ToDictionary(s => s.Id);

        var allPlayCountBySong = allAnalyzed.Plays
            .Where(e => e.SongId.HasValue)
            .GroupBy(e => e.SongId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var allSkipCountBySong = allAnalyzed.AllSkips
            .Where(e => e.SongId.HasValue)
            .GroupBy(e => e.SongId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        // 1 & 2. Introvert & SkipRatio
        int introvert = allSongs.Count(s => s.DurationInSeconds > 300 || !s.HasLyrics);
        var introExtro = new TextStat(
            "Listener Vibe",
            allSongs.Count > 0 ? $"{((double)introvert / allSongs.Count) * 100:F0}% Introvert" : "N/A",
            "Long (>5m) or instrumental tracks");

        double skips = periodAnalyzed.AllSkips.Count;
        double plays = periodAnalyzed.Plays.Count;
        var skipRatio = new TextStat(
            "Skip-to-Complete",
            plays > 0 ? $"{skips / plays:F2}" : "0.00",
            $"{skips:F0} skips vs {plays:F0} plays");

        // 3 & 4. Center of Gravity & Primary Decade (Plays only)
        var years = periodAnalyzed.Plays
            .Where(e => e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out var s) && s.ReleaseYear is > 0)
            .Select(e => songMap[e.SongId!.Value].ReleaseYear!.Value)
            .ToList();

        var centerYear = new TextStat(
            "Center of Gravity",
            years.Count != 0 ? Math.Round(years.Average()).ToString() : "N/A",
            "Weighted average release year played");

        var decade = years.Select(y => (y / 10) * 10)
            .GroupBy(d => d)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        var primDecade = new TextStat(
            "Primary Decade",
            decade != null ? $"{decade.Key}s" : "N/A",
            decade != null ? $"{decade.Count()} plays in this era" : "");

        // 5. Pareto (80/20, Plays only)
        var artPlays = periodAnalyzed.Plays
            .Where(e => e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out var s) && s.Artist != null)
            .GroupBy(e => songMap[e.SongId!.Value].Artist!.Id)
            .Select(g => g.Count())
            .OrderByDescending(c => c)
            .ToList();
        double pPct = artPlays.Count != 0
            ? (double)artPlays.Take(Math.Max(1, (int)(artPlays.Count * 0.2))).Sum() / artPlays.Sum() * 100
            : 0;
        var pareto = new TextStat("Pareto (80/20)", $"{pPct:F1}%", "Plays from top 20% of artists");

        // 6 & 7. Adventurousness & Churn (Plays only)
        var adv = new TextStat(
            "Adventurousness",
            $"{allPlayCountBySong.Count(kv => kv.Value == 1)} tracks",
            "Songs completed exactly once");
        var churn = new TextStat(
            "Library Churn",
            $"+{allSongs.Count(s => s.DateCreated > DateTimeOffset.UtcNow.AddDays(-30))}",
            "Songs added in last 30 days");

        // Leaderboards (Plays only)
        var topSongs = periodAnalyzed.Plays
            .Where(e => e.SongId.HasValue && songMap.ContainsKey(e.SongId.Value))
            .GroupBy(e => e.SongId!.Value)
            .OrderByDescending(g => g.Count())
            .Take(10)
            .Select((g, i) =>
            {
                var song = songMap[g.Key];
                return new LeaderboardItem($"#{i + 1}", song.Title, $"{g.Count()} plays", song.CoverImagePath);
            })
            .ToList();

        var topArtistsObj = periodAnalyzed.Plays
            .Where(e => e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out var s) && s.Artist != null)
            .GroupBy(e => songMap[e.SongId!.Value].Artist!.Id)
            .OrderByDescending(g => g.Count())
            .Take(10)
            .ToList();

        var topArt = topArtistsObj
            .Select((g, i) =>
            {
                var artist = songMap[g.First().SongId!.Value].Artist!;
                return new LeaderboardItem($"#{i + 1}", artist.Name, $"{g.Count()} plays", artist.ImagePath);
            })
            .ToList();

        var trinity = topArt
            .Take(3)
            .Select((a, i) => new LeaderboardItem($"Pillar {i + 1}", a.Name, a.SubValue, a.ImagePath))
            .ToList();

        var sixMonthsAgo = DateTimeOffset.UtcNow.AddMonths(-6);
        var lastPlayBySong = allAnalyzed.Plays
            .Where(e => e.SongId.HasValue)
            .GroupBy(e => e.SongId!.Value)
            .ToDictionary(g => g.Key, g => g.Max(p => p.DatePlayed));

        var forgot = allSongs
            .Where(s => allPlayCountBySong.GetValueOrDefault(s.Id) > 10 &&
                        lastPlayBySong.TryGetValue(s.Id, out var lp) && lp < sixMonthsAgo)
            .OrderByDescending(s => allPlayCountBySong.GetValueOrDefault(s.Id))
            .Take(10)
            .Select((s, i) => new LeaderboardItem($"#{i + 1}", s.Title, $"{allPlayCountBySong[s.Id]} past plays", s.CoverImagePath))
            .ToList();

        var fibs = new HashSet<int> { 1, 2, 3, 5, 8, 13, 21, 34, 55, 89, 144, 233, 377, 610 };
        var startD = allAnalyzed.Plays.Count != 0 ? allAnalyzed.Plays[0].DatePlayed : DateTimeOffset.UtcNow;
        var fibArt = allAnalyzed.Plays
            .Where(e => e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out var s) && s.Artist != null)
            .GroupBy(e => songMap[e.SongId!.Value].Artist!.Id)
            .Select(g => new
            {
                Artist = songMap[g.First().SongId!.Value].Artist!,
                Day = (int)(g.Min(e => e.DatePlayed) - startD).TotalDays
            })
            .Where(x => fibs.Contains(x.Day))
            .OrderBy(x => x.Day)
            .Select((x, i) => new LeaderboardItem($"#{i + 1}", x.Artist.Name, $"Discovered Day {x.Day}", x.Artist.ImagePath))
            .ToList();

        // 8 Library Character Stats (Plays & Skips)
        var thirtyDaysAgo = DateTimeOffset.UtcNow.AddDays(-30);
        var oldSongIds = allSongs.Where(s => s.DateCreated < thirtyDaysAgo).Select(s => s.Id).ToHashSet();
        int oldPlays = allAnalyzed.Plays.Count(e => e.SongId.HasValue && oldSongIds.Contains(e.SongId.Value));
        var staleStat = new TextStat(
            "Staleness Index",
            allAnalyzed.Plays.Count > 0 ? $"{((double)oldPlays / allAnalyzed.Plays.Count) * 100:F0}%" : "0%",
            "Plays of tracks added >30d ago");

        var anchor = allSongs
            .OrderBy(s => s.DateCreated)
            .ThenByDescending(s => allPlayCountBySong.GetValueOrDefault(s.Id))
            .FirstOrDefault();
        var anchorStat = new TextStat("The Anchor", anchor?.Title ?? "N/A", "Oldest foundational track");

        var disruptor = allSongs
            .OrderByDescending(s => allSkipCountBySong.GetValueOrDefault(s.Id))
            .FirstOrDefault();
        var disruptorStat = new TextStat(
            "Flow Disruptor",
            disruptor?.Title ?? "N/A",
            disruptor != null ? $"{allSkipCountBySong.GetValueOrDefault(disruptor.Id)} total skips" : "");

        var bpms = allSongs.Where(s => s.BPM is > 0).Select(s => s.BPM!.Value).ToList();
        var bpmStat = new TextStat("BPM Range", bpms.Count > 0 ? $"{bpms.Min():F0} – {bpms.Max():F0}" : "N/A", "Tempo spread across library");

        int inst = allSongs.Count(s => s.IsInstrumental == true || !s.HasLyrics);
        var instStat = new TextStat("Instrumental Ratio", allSongs.Count > 0 ? $"{((double)inst / allSongs.Count) * 100:F0}%" : "0%", "Tracks without lyrics");

        var topLibDecade = allSongs
            .Where(s => s.ReleaseYear is > 0)
            .GroupBy(s => (s.ReleaseYear!.Value / 10) * 10)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        var decadeStat = new TextStat("Library Defining Era", topLibDecade != null ? $"{topLibDecade.Key}s" : "N/A", topLibDecade != null ? $"{topLibDecade.Count()} tracks stored" : "");

        string scaleLabel = allSongs.Count < 100 ? "Boutique" : allSongs.Count < 1000 ? "Curated" : "Archive";
        var sizeStat = new TextStat("Library Scale", scaleLabel, $"{allSongs.Count} total tracks");

        var avgLenStat = new TextStat(
            "Avg Track Length",
            allSongs.Count > 0 ? TimeSpan.FromSeconds(allSongs.Sum(s => s.DurationInSeconds) / allSongs.Count).ToString(@"mm\:ss") : "00:00",
            "Mean duration per file");

        // Library Health
        var health = new List<HealthIssue>();
        int noCover = allSongs.Count(s => string.IsNullOrEmpty(s.CoverImagePath));
        if (noCover > 0) health.Add(new HealthIssue("Missing Artwork", $"{noCover} tracks have no embedded/cached cover art.", 2));

        int noLyrics = allSongs.Count(s => !s.HasLyrics && s.IsInstrumental != true);
        if (noLyrics > 0) health.Add(new HealthIssue("Missing Lyrics", $"{noLyrics} vocal tracks have no synced or plain lyrics.", 1));

        int noYear = allSongs.Count(s => s.ReleaseYear is null or <= 0);
        if (noYear > 0) health.Add(new HealthIssue("Missing Release Year", $"{noYear} tracks are missing a ReleaseYear tag.", 1));

        int zeroDur = allSongs.Count(s => s.DurationInSeconds <= 0);
        if (zeroDur > 0) health.Add(new HealthIssue("Corrupt / 0s Duration", $"{zeroDur} tracks report 0s duration.", 3));

        int dupKeys = allSongs
            .Where(s => !string.IsNullOrEmpty(s.TitleDurationKey))
            .GroupBy(s => s.TitleDurationKey!, StringComparer.OrdinalIgnoreCase)
            .Count(g => g.Count() > 1);
        if (dupKeys > 0) health.Add(new HealthIssue("Duplicate Keys", $"{dupKeys} TitleDurationKey collisions detected.", 2));

        return new GeneralSnapshot(
            staleStat, anchorStat, disruptorStat, bpmStat, instStat, decadeStat, sizeStat, avgLenStat,
            CommonStatsHelper.GetTotalPlayTime(periodAnalyzed),
            CommonStatsHelper.GetPlaySkipRatio(periodAnalyzed),
            CommonStatsHelper.GetTimeOfDayHeatmap(periodAnalyzed),
            CommonStatsHelper.GetDayOfWeekHeatmap(periodAnalyzed),
            CommonStatsHelper.GetRollingMonthlyTrend(periodAnalyzed),
            CommonStatsHelper.GetDiscoveryLifespan(periodEvents),
            introExtro, skipRatio, centerYear, pareto, primDecade, adv, churn,
            topSongs, topArt, trinity, forgot, fibArt, health);
    }

    public Task<WrappedCardPayload> BuildCustomWrappedAsync(WrappedBuilderOptions options)
    {
        int topN = Math.Clamp(options.TopCount, 1, 15);

        return Task.Run(() =>
        {
            using var bgRealm = _realmF.GetRealmInstance();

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

            var customSet = options.CustomSongIds is { Count: > 0 }
                ? options.CustomSongIds.ToHashSet()
                : null;

            var allSongs = bgRealm.All<SongModel>()
                .AsEnumerable()
                .Where(s => customSet == null || customSet.Contains(s.Id))
                .ToList();
            var songMap = allSongs.ToDictionary(s => s.Id);

            var periodEvents = bgRealm.All<DimmerPlayEvent>()
                .AsEnumerable()
                .Where(e =>
                    e.SongId.HasValue &&
                    songMap.ContainsKey(e.SongId.Value) &&
                    (cutoff == DateTimeOffset.MinValue || (e.EventDate) >= cutoff))
                .OrderBy(e => e.DatePlayed)
                .ToList();

            var analyzed = PlayEventAnalyzer.Analyze(periodEvents);
            var playEvents = analyzed.Plays; // PlayType == 3 ONLY (no double counting!)
            var totalTime = CommonStatsHelper.GetTotalPlayTime(analyzed);

            var rankedSongs = playEvents
                .GroupBy(e => e.SongId!.Value)
                .OrderByDescending(g => g.Count())
                .Select((g, idx) => new { Song = songMap[g.Key], Count = g.Count(), Rank = idx + 1 })
                .ToList();

            var topSongs = options.IncludeSongs
                ? rankedSongs.Take(topN)
                    .Select(x => new WrappedEntryItem(x.Rank, x.Song.Title, x.Count, x.Song.IsFavorite, x.Song.CoverImagePath))
                    .ToList()
                : new List<WrappedEntryItem>();

            var topArtists = options.IncludeArtists
                ? playEvents
                    .Where(e => songMap[e.SongId!.Value].Artist != null)
                    .GroupBy(e => songMap[e.SongId!.Value].Artist!.Id)
                    .OrderByDescending(g => g.Count())
                    .Take(topN)
                    .Select((g, idx) =>
                    {
                        var art = songMap[g.First().SongId!.Value].Artist!;
                        return new WrappedEntryItem(idx + 1, art.Name, g.Count(), art.IsFavorite, art.ImagePath);
                    })
                    .ToList()
                : new List<WrappedEntryItem>();

            var topAlbums = options.IncludeAlbums
                ? playEvents
                    .Where(e => songMap[e.SongId!.Value].Album != null)
                    .GroupBy(e => songMap[e.SongId!.Value].Album!.Id)
                    .OrderByDescending(g => g.Count())
                    .Take(topN)
                    .Select((g, idx) =>
                    {
                        var alb = songMap[g.First().SongId!.Value].Album!;
                        return new WrappedEntryItem(idx + 1, alb.Name, g.Count(), false, alb.ImagePath);
                    })
                    .ToList()
                : new List<WrappedEntryItem>();

            var topGenres = options.IncludeGenres
                ? playEvents
                    .Where(e => !string.IsNullOrWhiteSpace(songMap[e.SongId!.Value].GenreName))
                    .GroupBy(e => songMap[e.SongId!.Value].GenreName!, StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(g => g.Count())
                    .Take(topN)
                    .Select((g, idx) => new WrappedEntryItem(idx + 1, g.Key, g.Count(), false, null))
                    .ToList()
                : new List<WrappedEntryItem>();

            SongModel? heroSong = null;
            if (options.HeroSongId.HasValue && songMap.TryGetValue(options.HeroSongId.Value, out var chosen))
                heroSong = chosen;
            heroSong ??= rankedSongs.FirstOrDefault()?.Song ?? allSongs.FirstOrDefault();
            string scopeTitle = options.Filter switch
            {
                DateRangeFilter.Today => "TODAY",
                DateRangeFilter.Last7Days => "LAST 7 DAYS",
                DateRangeFilter.Last15Days => "LAST 15 DAYS",
                DateRangeFilter.Last30Days => "LAST 30 DAYS",
                DateRangeFilter.Last90Days => "LAST 90 DAYS",
                DateRangeFilter.Last365Days => "LAST YEAR",
                _ => "ALL TIME"
            };
            return new WrappedCardPayload(
                ScopeTitle: scopeTitle  ,
                TotalTimeText: totalTime.Value,
                TotalPlays: playEvents.Count,
                HeroSongTitle: heroSong?.Title ?? "My Dimmer Library",
                HeroSongArtist: heroSong?.OtherArtistsName ?? heroSong?.ArtistName ?? "",
                HeroSongIsFavorite: heroSong?.IsFavorite ?? false,
                HeroArtworkPath: heroSong?.CoverImagePath,
                Options: options,
                TopSongs: topSongs,
                TopArtists: topArtists,
                TopAlbums: topAlbums,
                TopGenres: topGenres);
        });
    }
    private record GeneralSnapshot(
        TextStat StaleStat,
        TextStat AnchorStat,
        TextStat DisruptorStat,
        TextStat Bpm,
        TextStat InstrumentalStat,
        TextStat DecadeStat,
        TextStat SizeStat,
        TextStat AvgLengthStat,
        TextStat TotalTime,
        IReadOnlyList<ChartPoint> PlaySkipRatio,
        IReadOnlyList<ChartPoint> TimeOfDayHeatmap,
        IReadOnlyList<ChartPoint> DayOfWeekHeatmap,
        IReadOnlyList<TrendStat> MonthlyTrend,
        TextStat Lifespan,
        TextStat IntroExtro,
        TextStat SkipRatio,
        TextStat CenterYear,
        TextStat Pareto,
        TextStat PrimaryDecade,
        TextStat Adventurous,
        TextStat Churn,
        IReadOnlyList<LeaderboardItem> TopSongs,
        IReadOnlyList<LeaderboardItem> TopArtists,
        IReadOnlyList<LeaderboardItem> Trinity,
        IReadOnlyList<LeaderboardItem> ForgottenGems,
        IReadOnlyList<LeaderboardItem> Fibonacci,
        IReadOnlyList<HealthIssue> Health)
    {
        public static GeneralSnapshot Empty() => new(
            new("", ""), new("", ""), new("", ""), new("", ""), new("", ""), new("", ""), new("", ""), new("", ""),
            new("", ""), new List<ChartPoint>(), new List<ChartPoint>(), new List<ChartPoint>(), new List<TrendStat>(),
            new("", ""), new("", ""), new("", ""), new("", ""), new("", ""), new("", ""), new("", ""), new("", ""),
            new List<LeaderboardItem>(), new List<LeaderboardItem>(), new List<LeaderboardItem>(), new List<LeaderboardItem>(),
            new List<LeaderboardItem>(), new List<HealthIssue>());
    }
    public record WrappedSection(
    string Header,
    IReadOnlyList<WrappedEntryItem> Items,
    bool ForceShowRightText = false);
    public record WrappedEntryItem(
    int Rank,
    string Name,
    int PlayCount,
    bool IsFavorite,
    string? ImagePath,
    string? RightValueText = null);
    public record WrappedBuilderOptions(
        DateRangeFilter Filter,
        int TopCount = 10,
        bool IncludeIsFavorite = true,
        bool IncludePlayCount = true,
        bool IncludeSongs = true,
        bool IncludeArtists = true,
        bool IncludeAlbums = true,
        bool IncludeGenres = true,
        ObjectId? HeroSongId = null,
        IReadOnlyList<ObjectId>? CustomSongIds = null); // Ready for your future custom-song-list feature!

    public record WrappedCardPayload(
    string ScopeTitle,
    string TotalTimeText,
    int TotalPlays,
    string HeroSongTitle,
    string HeroSongArtist,
    bool HeroSongIsFavorite,
    string? HeroArtworkPath,
    WrappedBuilderOptions Options,
    IReadOnlyList<WrappedEntryItem> TopSongs,
    IReadOnlyList<WrappedEntryItem> TopArtists,
    IReadOnlyList<WrappedEntryItem> TopAlbums,
    IReadOnlyList<WrappedEntryItem> TopGenres,
    IReadOnlyList<WrappedSection>? CustomSections = null);

}
