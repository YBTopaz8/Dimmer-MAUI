
using static Dimmer.Charts.Services.GeneralStatsService;

namespace Dimmer.Charts.Services;


public class ArtistStatsService
{
    private readonly IRealmFactory _realmF;
    private readonly Realm _mainThreadRealm;
    private readonly BehaviorSubject<ObjectId?> _currentArtistId = new(null);
    private readonly BehaviorSubject<bool> _isLoading = new(false);

    public void SetArtistId(ObjectId id) => _currentArtistId.OnNext(id);
    public IObservable<bool> IsLoading => _isLoading.AsObservable();

    // 6 Common
    public IObservable<TextStat> TotalTime { get; }
    public IObservable<IReadOnlyList<ChartPoint>> PlaySkipRatio { get; }
    public IObservable<IReadOnlyList<ChartPoint>> TimeOfDayHeatmap { get; }
    public IObservable<IReadOnlyList<ChartPoint>> DayOfWeekHeatmap { get; }
    public IObservable<IReadOnlyList<TrendStat>> MonthlyTrend { get; }
    public IObservable<TextStat> Lifespan { get; }

    // 10 Distinct
    public IObservable<TextStat> LoyaltyIndex { get; }
    public IObservable<TextStat> CatalogCompletion { get; }
    public IObservable<TextStat> OneHitWonderPct { get; }
    public IObservable<TextStat> BingeRecord { get; }
    public IObservable<TextStat> YoYGrowth { get; }
    public IObservable<TextStat> ParetoPrinciple { get; }
    public IObservable<IReadOnlyList<LeaderboardItem>> TopSongs { get; }
    public IObservable<IReadOnlyList<LeaderboardItem>> TopAlbums { get; }
    public IObservable<IReadOnlyList<LeaderboardItem>> DeepCuts { get; }
    public IObservable<IReadOnlyList<ChartPoint>> EraPreference { get; }
    // Add to ArtistStatsService:
    public IObservable<TextStat> CatalogFocus { get; }
    public IObservable<TextStat> FavoriteEra { get; }
    public IObservable<TextStat> FandomVelocity { get; }
    public IObservable<TextStat> ComebackMonth { get; }
    public IObservable<TextStat> GatewayAlbum { get; }
    public IObservable<TextStat> AnchorAlbum { get; }
    public IObservable<TextStat> WeekendBias { get; }
    public IObservable<TextStat> ArtistStatus { get; }
    public ArtistStatsService(IRealmFactory realmF)
    {
        _realmF = realmF;
        _mainThreadRealm = _realmF.GetRealmInstance();

        var snapshotStream = _currentArtistId
                    .Where(id => id.HasValue)
                    .Select(id => id!.Value)
                    .ObserveOn(RxSchedulers.UI)
                    .Select(artId =>
                        _mainThreadRealm.All<DimmerPlayEvent>()
                            .AsObservableChangeSet()
                            .Throttle(TimeSpan.FromMilliseconds(200), RxSchedulers.UI)
                            .Select(_ => artId))
                    .Switch()
                    .Do(_ => _isLoading.OnNext(true))
                    .ObserveOn(RxSchedulers.Background)
                    .Select(id =>
                    {
                        try
                        {
                            using var bgRealm = _realmF.GetRealmInstance();
                            var bgArtist = bgRealm.Find<ArtistModel>(id);
                            var artistSongs = bgArtist?.Songs.ToList() ?? new List<SongModel>();
                            var songIds = artistSongs.Select(s => s.Id).ToHashSet();

                            var artEvents = bgRealm.All<DimmerPlayEvent>()
                                .AsEnumerable()
                                .Where(e => e.SongId.HasValue && songIds.Contains(e.SongId.Value))
                                .OrderBy(e => e.DatePlayed)
                                .ToList();

                            int totPlays = bgRealm.All<DimmerPlayEvent>().Count(e => e.PlayType == 3);
                            return CalculateSnapshot(bgArtist, artistSongs, artEvents, totPlays);
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"[ArtistStatsService] Error: {ex}");
                            return ArtistSnapshot.Empty();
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

        LoyaltyIndex = snapshotStream.Select(s => s.Loyalty).ObserveOn(RxSchedulers.UI);
        CatalogCompletion = snapshotStream.Select(s => s.Catalog).ObserveOn(RxSchedulers.UI);
        OneHitWonderPct = snapshotStream.Select(s => s.OneHit).ObserveOn(RxSchedulers.UI);
        BingeRecord = snapshotStream.Select(s => s.Binge).ObserveOn(RxSchedulers.UI);
        YoYGrowth = snapshotStream.Select(s => s.YoY).ObserveOn(RxSchedulers.UI);
        ParetoPrinciple = snapshotStream.Select(s => s.Pareto).ObserveOn(RxSchedulers.UI);
        TopSongs = snapshotStream.Select(s => s.TopSongs).ObserveOn(RxSchedulers.UI);
        TopAlbums = snapshotStream.Select(s => s.TopAlbums).ObserveOn(RxSchedulers.UI);
        DeepCuts = snapshotStream.Select(s => s.DeepCuts).ObserveOn(RxSchedulers.UI);
        EraPreference = snapshotStream.Select(s => s.Era).ObserveOn(RxSchedulers.UI);

        CatalogFocus = snapshotStream.Select(s => s.FocusStat).ObserveOn(RxSchedulers.UI);
        FavoriteEra = snapshotStream.Select(s => s.FavEraStat).ObserveOn(RxSchedulers.UI);
        FandomVelocity = snapshotStream.Select(s => s.VeloStat).ObserveOn(RxSchedulers.UI);
        ComebackMonth = snapshotStream.Select(s => s.ComebackStat).ObserveOn(RxSchedulers.UI);
        GatewayAlbum = snapshotStream.Select(s => s.GatewayStat).ObserveOn(RxSchedulers.UI);
        AnchorAlbum = snapshotStream.Select(s => s.AnchorStat).ObserveOn(RxSchedulers.UI);
        WeekendBias = snapshotStream.Select(s => s.WeekendStat).ObserveOn(RxSchedulers.UI);
        ArtistStatus = snapshotStream.Select(s => s.SleepingStat).ObserveOn(RxSchedulers.UI);


    }

    private ArtistSnapshot CalculateSnapshot(ArtistModel? artist, List<SongModel> songs, List<DimmerPlayEvent> events, int totLibraryPlays)
    {
        if (artist == null || events.Count == 0) return ArtistSnapshot.Empty();

        var analyzed = PlayEventAnalyzer.Analyze(events);
        var playEvents = analyzed.Plays; // PlayType == 3 ONLY
        if (playEvents.Count == 0) return ArtistSnapshot.Empty();

        var songMap = songs.ToDictionary(s => s.Id);
        int plays = playEvents.Count;

        var loyalty = new TextStat(
            "Loyalty Index",
            totLibraryPlays > 0 ? $"{((double)plays / totLibraryPlays) * 100:F1}%" : "0%",
            "Share of total library plays");

        var playsBySong = playEvents
            .Where(e => e.SongId.HasValue)
            .GroupBy(e => e.SongId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        int uniquePlayed = playsBySong.Count;
        var catalog = new TextStat(
            "Catalog Exploration",
            songs.Count > 0 ? $"{((double)uniquePlayed / songs.Count) * 100:F0}%" : "0%",
            $"{uniquePlayed}/{songs.Count} songs completed");

        var songPlays = playsBySong.Values.OrderByDescending(c => c).ToList();
        int topSongPlays = songPlays.FirstOrDefault();
        var oneHit = new TextStat(
            "Top Song Weight",
            plays > 0 ? $"{((double)topSongPlays / plays) * 100:F1}%" : "0%",
            "Plays from their #1 song");

        var bingeDay = playEvents
            .GroupBy(e => e.DatePlayed.ToLocalTime().Date)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        var binge = new TextStat(
            "Binge Record",
            bingeDay != null ? $"{bingeDay.Count()} plays" : "0",
            bingeDay != null ? bingeDay.Key.ToString("MMM d, yyyy") : "");

        var tStart = new DateTimeOffset(DateTime.Now.Year, 1, 1, 0, 0, 0, DateTimeOffset.Now.Offset);
        int pThisYear = playEvents.Count(e => e.DatePlayed >= tStart);
        int pLastYear = playEvents.Count(e => e.DatePlayed >= tStart.AddYears(-1) && e.DatePlayed < tStart);
        var yoy = new TextStat("YoY Growth", $"{pThisYear} vs {pLastYear}", "Plays this year vs last");

        double paretoPct = songPlays.Count != 0
            ? (double)songPlays.Take(Math.Max(1, (int)(songPlays.Count * 0.2))).Sum() / plays * 100
            : 0;
        var pareto = new TextStat("Pareto (80/20)", $"{paretoPct:F1}%", "Plays from top 20% of songs");

        var topSongsList = songs
            .Select(s => new { S = s, P = playsBySong.GetValueOrDefault(s.Id) })
            .Where(x => x.P > 0)
            .OrderByDescending(x => x.P)
            .Take(10)
            .Select((x, i) => new LeaderboardItem($"#{i + 1}", x.S.Title, $"{x.P} plays", x.S.CoverImagePath))
            .ToList();

        var deepCutsList = songs
            .Select(s => new { S = s, P = playsBySong.GetValueOrDefault(s.Id) })
            .Where(x => x.P > 0)
            .OrderBy(x => x.P)
            .Take(10)
            .Select((x, i) => new LeaderboardItem($"#{i + 1}", x.S.Title, $"{x.P} plays", x.S.CoverImagePath))
            .ToList();

        var topAlbumsList = playEvents
            .Where(e => e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out _))
            .GroupBy(e => songMap[e.SongId!.Value].Album)
            .Where(g => g.Key != null)
            .OrderByDescending(g => g.Count())
            .Take(10)
            .Select((g, i) => new LeaderboardItem($"#{i + 1}", g.Key!.Name, $"{g.Count()} plays", g.Key.ImagePath))
            .ToList();

        var era = playEvents
            .Where(e => e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out var s) && s.ReleaseYear is > 0)
            .Select(e => songMap[e.SongId!.Value].ReleaseYear!.Value)
            .GroupBy(y => (y / 10) * 10)
            .Select(g => new ChartPoint($"{g.Key}s", g.Count()))
            .OrderBy(c => c.Label)
            .ToList();

        int remaining = plays;
        int halfPlays = plays / 2;
        int tracksMaking50Percent = songPlays.Count == 0
            ? 0
            : songPlays.TakeWhile(c => { remaining -= c; return remaining > halfPlays; }).Count() + 1;
        var focusStat = new TextStat("Catalog Focus", $"{tracksMaking50Percent} tracks", "Make up 50% of plays");

        var favEra = playEvents
            .Where(e => e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out var s) && s.ReleaseYear is > 0)
            .Select(e => songMap[e.SongId!.Value].ReleaseYear!.Value)
            .GroupBy(y => (y / 5) * 5)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        var favEraStat = new TextStat("Favorite Era", favEra != null ? $"{favEra.Key}s" : "N/A", "Most played 5-year window");

        var first50 = playEvents.Take(50).ToList();
        var veloStat = new TextStat(
            "Fandom Velocity",
            first50.Count == 50 ? $"{(first50[^1].DatePlayed - first50[0].DatePlayed).TotalDays:F0} days" : "N/A",
            "Time to reach 50 plays");

        var mTrend = CommonStatsHelper.GetRollingMonthlyTrend(analyzed);
        int maxJump = 0;
        string jumpMonth = "";
        for (int i = 1; i < mTrend.Count; i++)
        {
            int jump = mTrend[i].PlayCount - mTrend[i - 1].PlayCount;
            if (jump > maxJump) { maxJump = jump; jumpMonth = mTrend[i].Period; }
        }
        var comebackStat = new TextStat("Comeback Month", maxJump > 0 ? jumpMonth : "N/A", $"Jumped by {maxJump} plays");

        var gatewayEvent = playEvents[0];
        var gatewayAlbum = gatewayEvent.SongId.HasValue && songMap.TryGetValue(gatewayEvent.SongId.Value, out var gwSong)
            ? gwSong.AlbumName
            : "Unknown";
        var gatewayStat = new TextStat("Gateway Album", gatewayAlbum ?? "Unknown", "Your introduction to them");

        var anchor = playEvents
            .Where(e => e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out _))
            .GroupBy(e => songMap[e.SongId!.Value].AlbumName)
            .OrderByDescending(g => g.Sum(e => e.PositionInSeconds))
            .FirstOrDefault();
        var anchorStat = new TextStat("Anchor Album", anchor?.Key ?? "Unknown", "Most total time spent");

        int weekendP = playEvents.Count(e =>
        {
            var dow = e.DatePlayed.ToLocalTime().DayOfWeek;
            return dow == DayOfWeek.Saturday || dow == DayOfWeek.Sunday;
        });
        var weekendStat = new TextStat("Weekend Bias", $"{((double)weekendP / plays) * 100:F0}%", "Plays on Sat/Sun");

        var sleepingStat = new TextStat(
            "Status",
            (playEvents[^1].DatePlayed - playEvents[0].DatePlayed).TotalDays > 180 &&
            playEvents.Count(e => e.DatePlayed > DateTimeOffset.UtcNow.AddDays(-30)) > 5
                ? "Revived!"
                : "Active",
            "Recent fandom activity");

        return new ArtistSnapshot(
            focusStat, favEraStat, veloStat, comebackStat, gatewayStat, anchorStat, weekendStat, sleepingStat,
            CommonStatsHelper.GetTotalPlayTime(analyzed),
            CommonStatsHelper.GetPlaySkipRatio(analyzed),
            CommonStatsHelper.GetTimeOfDayHeatmap(analyzed),
            CommonStatsHelper.GetDayOfWeekHeatmap(analyzed),
            mTrend,
            CommonStatsHelper.GetDiscoveryLifespan(events),
            loyalty, catalog, oneHit, binge, yoy, pareto,
            topSongsList, topAlbumsList, deepCutsList, era);
    }
    private record ArtistSnapshot(TextStat FocusStat, TextStat FavEraStat, TextStat VeloStat, TextStat ComebackStat, TextStat GatewayStat, TextStat AnchorStat, TextStat WeekendStat, TextStat SleepingStat, TextStat TotalTime, IReadOnlyList<ChartPoint> PlaySkipRatio, IReadOnlyList<ChartPoint> TimeOfDayHeatmap, IReadOnlyList<ChartPoint> DayOfWeekHeatmap, IReadOnlyList<TrendStat> MonthlyTrend, TextStat Lifespan, TextStat Loyalty, TextStat Catalog, TextStat OneHit, TextStat Binge, TextStat YoY, TextStat Pareto, IReadOnlyList<LeaderboardItem> TopSongs, IReadOnlyList<LeaderboardItem> TopAlbums, IReadOnlyList<LeaderboardItem> DeepCuts, IReadOnlyList<ChartPoint> Era)
    {
        public static ArtistSnapshot Empty()
        {
            return new ArtistSnapshot(FocusStat: new("", ""),FavEraStat: new("", ""),VeloStat: new("", ""),ComebackStat: new("", ""),GatewayStat: new("", ""),AnchorStat: new("", ""),WeekendStat: new("", ""),SleepingStat: new("", ""), TotalTime: new("", ""), PlaySkipRatio: new List<ChartPoint>(), TimeOfDayHeatmap: new List<ChartPoint>(), DayOfWeekHeatmap: new List<ChartPoint>(), MonthlyTrend: new List<TrendStat>(), Lifespan: new("", ""), Loyalty: new("", ""), Catalog: new("", ""), OneHit: new("", ""), Binge: new("", ""), YoY: new("", ""), Pareto: new("", ""), TopSongs: new List<LeaderboardItem>(), TopAlbums: new List<LeaderboardItem>(), DeepCuts: new List<LeaderboardItem>(), Era: new List<ChartPoint>());
        }
    }

    public record ArtistWrappedOptions(
    ObjectId ArtistId,
    DateRangeFilter Filter = DateRangeFilter.AllTime,
    int TopCount = 10,
    bool IncludeIsFavorite = true,
    bool IncludePlayCount = true,
    bool IncludeTopSongs = true,
    bool IncludeTopAlbums = true,
    bool IncludeDeepCuts = true,
    bool IncludeEras = true,
    ObjectId? HeroSongId = null);

    public Task<WrappedCardPayload> BuildArtistWrappedAsync(ArtistWrappedOptions options)
    {
        int topN = Math.Clamp(options.TopCount, 1, 15);

        return Task.Run(() =>
        {
            using var bgRealm = _realmF.GetRealmInstance();
            var artist = bgRealm.Find<ArtistModel>(options.ArtistId);
            var songs = artist?.Songs.ToList() ?? new List<SongModel>();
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

            var rankedSongs = plays
                .GroupBy(e => e.SongId!.Value)
                .OrderByDescending(g => g.Count())
                .Select((g, i) => new { Song = songMap[g.Key], Count = g.Count(), Rank = i + 1 })
                .ToList();

            var sections = new List<WrappedSection>();

            if (options.IncludeTopSongs && rankedSongs.Count > 0)
            {
                sections.Add(new WrappedSection(
                    $"TOP {Math.Min(topN, rankedSongs.Count)} SONGS",
                    rankedSongs.Take(topN)
                        .Select(x => new WrappedEntryItem(x.Rank, x.Song.Title, x.Count, x.Song.IsFavorite, x.Song.CoverImagePath))
                        .ToList()));
            }

            if (options.IncludeTopAlbums)
            {
                var topAlbums = plays
                    .Where(e => songMap[e.SongId!.Value].Album != null)
                    .GroupBy(e => songMap[e.SongId!.Value].Album!.Id)
                    .OrderByDescending(g => g.Count())
                    .Take(topN)
                    .Select((g, i) =>
                    {
                        var alb = songMap[g.First().SongId!.Value].Album!;
                        return new WrappedEntryItem(i + 1, alb.Name, g.Count(), false, alb.ImagePath);
                    })
                    .ToList();

                if (topAlbums.Count > 0)
                    sections.Add(new WrappedSection($"TOP {topAlbums.Count} ALBUMS", topAlbums));
            }

            if (options.IncludeDeepCuts)
            {
                var deepCuts = rankedSongs
                    .OrderBy(x => x.Count)
                    .Take(topN)
                    .Select((x, i) => new WrappedEntryItem(i + 1, x.Song.Title, x.Count, x.Song.IsFavorite, x.Song.CoverImagePath))
                    .ToList();

                if (deepCuts.Count > 0)
                    sections.Add(new WrappedSection($"TOP {deepCuts.Count} DEEP CUTS", deepCuts));
            }

            if (options.IncludeEras)
            {
                var eras = plays
                    .Where(e => songMap[e.SongId!.Value].ReleaseYear is > 0)
                    .GroupBy(e => (songMap[e.SongId!.Value].ReleaseYear!.Value / 10) * 10)
                    .OrderByDescending(g => g.Count())
                    .Take(topN)
                    .Select((g, i) => new WrappedEntryItem(i + 1, $"{g.Key}s", g.Count(), false, null))
                    .ToList();

                if (eras.Count > 0)
                    sections.Add(new WrappedSection("TOP ERAS", eras));
            }

            // Hero Artwork: user-picked Song Y, or Artist image, or #1 song cover
            SongModel? heroSong = options.HeroSongId.HasValue && songMap.TryGetValue(options.HeroSongId.Value, out var picked)
                ? picked
                : null;
            string? heroArt = heroSong?.CoverImagePath
                ?? (!string.IsNullOrEmpty(artist?.ImagePath) ? artist.ImagePath : rankedSongs.FirstOrDefault()?.Song.CoverImagePath);

            return new WrappedCardPayload(
                ScopeTitle: $"ARTIST • {options.Filter.ToString().ToUpperInvariant()}",
                TotalTimeText: totalTime.Value,
                TotalPlays: plays.Count,
                HeroSongTitle: artist?.Name ?? "Artist",
                HeroSongArtist: heroSong != null ? $"Hero: {heroSong.Title}" : $"{songs.Count} Tracks in Library",
                HeroSongIsFavorite: heroSong?.IsFavorite ?? (artist?.IsFavorite ?? false),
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