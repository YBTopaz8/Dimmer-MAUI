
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

                            int totPlays = bgRealm.All<DimmerPlayEvent>().Count();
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

        var songMap = songs.ToDictionary(s => s.Id);
        int plays = events.Count(e => e.PlayType == 3);

        var loyalty = new TextStat(
            "Loyalty Index",
            totLibraryPlays > 0 ? $"{((double)plays / totLibraryPlays) * 100:F1}%" : "0%",
            "Share of total library plays");

        int uniquePlayed = events.Select(e => e.SongId).Distinct().Count();
        var catalog = new TextStat(
            "Catalog Exploration",
            songs.Count > 0 ? $"{((double)uniquePlayed / songs.Count) * 100:F0}%" : "0%",
            $"{uniquePlayed}/{songs.Count} songs played");

        var topSongPlays = events.GroupBy(e => e.SongId).Select(g => g.Count()).OrderByDescending(c => c).FirstOrDefault();
        var oneHit = new TextStat(
            "Top Song Weight",
            plays > 0 ? $"{((double)topSongPlays / plays) * 100:F1}%" : "0%",
            "Plays from their #1 song");

        var bingeDay = events
            .Where(e => e.PlayType == 3)
            .GroupBy(e => e.DatePlayed.ToLocalTime().Date)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        var binge = new TextStat(
            "Binge Record",
            bingeDay != null ? $"{bingeDay.Count()} plays" : "0",
            bingeDay != null ? bingeDay.Key.ToString("MMM d, yyyy") : "");

        var tStart = new DateTimeOffset(DateTime.UtcNow.Year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        int pThisYear = events.Count(e => e.DatePlayed >= tStart);
        int pLastYear = events.Count(e => e.DatePlayed >= tStart.AddYears(-1) && e.DatePlayed < tStart);
        var yoy = new TextStat("YoY Growth", $"{pThisYear} vs {pLastYear}", "Plays this year vs last");

        var songPlays = events
            .GroupBy(e => e.SongId)
            .Select(g => g.Count())
            .OrderByDescending(c => c)
            .ToList();
        double paretoPct = songPlays.Count != 0
            ? (double)songPlays.Take(Math.Max(1, (int)(songPlays.Count * 0.2))).Sum() / songPlays.Sum() * 100
            : 0;
        var pareto = new TextStat("Pareto (80/20)", $"{paretoPct:F1}%", "Plays from top 20% of songs");

        var playsBySong = events
            .Where(e => e.PlayType == 3 && e.SongId.HasValue)
            .GroupBy(e => e.SongId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var topSongsList = songs
            .Select(s => new { S = s, P = playsBySong.GetValueOrDefault(s.Id) })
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

        var topAlbumsList = events
            .Where(e => e.PlayType == 3 && e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out _))
            .GroupBy(e => songMap[e.SongId!.Value].Album)
            .Where(g => g.Key != null)
            .OrderByDescending(g => g.Count())
            .Take(10)
            .Select((g, i) => new LeaderboardItem($"#{i + 1}", g.Key!.Name, $"{g.Count()} plays", g.Key.ImagePath))
            .ToList();

        var era = events
            .Where(e => e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out _))
            .Select(e => songMap[e.SongId!.Value].ReleaseYear)
            .Where(y => y.HasValue)
            .GroupBy(y => (y!.Value / 10) * 10)
            .Select(g => new ChartPoint($"{g.Key}s", g.Count()))
            .OrderBy(c => c.Label)
            .ToList();

        // Fixed Catalog Focus (does not mutate `plays`)
        int remaining = plays;
        int halfPlays = plays / 2;
        int tracksMaking50Percent = songPlays.Count == 0
            ? 0
            : songPlays.TakeWhile(c => { remaining -= c; return remaining > halfPlays; }).Count() + 1;
        var focusStat = new TextStat("Catalog Focus", $"{tracksMaking50Percent} tracks", "Make up 50% of plays");

        var favEra = events
            .Where(e => e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out _))
            .Select(e => songMap[e.SongId!.Value].ReleaseYear)
            .Where(y => y.HasValue)
            .GroupBy(y => (y!.Value / 5) * 5)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        var favEraStat = new TextStat("Favorite Era", favEra != null ? $"{favEra.Key}s" : "N/A", "Most played 5-year window");

        var first50 = events.Take(50).ToList();
        var veloStat = new TextStat(
            "Fandom Velocity",
            first50.Count == 50 ? $"{(first50[^1].DatePlayed - first50[0].DatePlayed).TotalDays:F0} days" : "N/A",
            "Time to reach 50 plays");

        var mTrend = CommonStatsHelper.GetRollingMonthlyTrend(events);
        int maxJump = 0;
        string jumpMonth = "";
        for (int i = 1; i < mTrend.Count; i++)
        {
            int jump = mTrend[i].PlayCount - mTrend[i - 1].PlayCount;
            if (jump > maxJump) { maxJump = jump; jumpMonth = mTrend[i].Period; }
        }
        var comebackStat = new TextStat("Comeback Month", maxJump > 0 ? jumpMonth : "N/A", $"Jumped by {maxJump} plays");

        var gatewayEvent = events[0];
        var gatewayAlbum = gatewayEvent.SongId.HasValue && songMap.TryGetValue(gatewayEvent.SongId.Value, out var gwSong)
            ? gwSong.AlbumName
            : "Unknown";
        var gatewayStat = new TextStat("Gateway Album", gatewayAlbum ?? "Unknown", "Your introduction to them");

        var anchor = events
            .Where(e => e.SongId.HasValue && songMap.TryGetValue(e.SongId.Value, out _))
            .GroupBy(e => songMap[e.SongId!.Value].AlbumName)
            .OrderByDescending(g => g.Sum(e => e.PositionInSeconds))
            .FirstOrDefault();
        var anchorStat = new TextStat("Anchor Album", anchor?.Key ?? "Unknown", "Most total time spent");

        int weekendP = events.Count(e =>
        {
            var dow = e.DatePlayed.ToLocalTime().DayOfWeek;
            return dow == DayOfWeek.Saturday || dow == DayOfWeek.Sunday;
        });
        var weekendStat = new TextStat("Weekend Bias", $"{((double)weekendP / events.Count) * 100:F0}%", "Plays on Sat/Sun");

        var sleepingStat = new TextStat(
            "Status",
            (events[^1].DatePlayed - events[0].DatePlayed).TotalDays > 180 &&
            events.Count(e => e.DatePlayed > DateTimeOffset.UtcNow.AddDays(-30)) > 5
                ? "Revived!"
                : "Active",
            "Recent fandom activity");

        return new ArtistSnapshot(
            focusStat, favEraStat, veloStat, comebackStat, gatewayStat, anchorStat, weekendStat, sleepingStat,
            CommonStatsHelper.GetTotalPlayTime(events),
            CommonStatsHelper.GetPlaySkipRatio(events),
            CommonStatsHelper.GetTimeOfDayHeatmap(events),
            CommonStatsHelper.GetDayOfWeekHeatmap(events),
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
}