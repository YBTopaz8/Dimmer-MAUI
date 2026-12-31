global using CommunityToolkit.Diagnostics;

global using Dimmer.DimmerLive.ParseStatics;
global using Dimmer.DimmerSearch.TQL.RealmSection;
global using Dimmer.Hoarder;
global using Dimmer.Interfaces;
global using Dimmer.Interfaces.Services.Interfaces.FileProcessing.FileProcessorUtils;
global using Dimmer.Resources.Localization;
global using Dimmer.UIUtils;
global using Dimmer.Utils;
global using Dimmer.ViewModel.TQL;

global using DynamicData.Binding;

global using Hqub.Lastfm.Entities;

global using Microsoft.Extensions.Logging.Abstractions;

global using Parse.LiveQuery;

global using System.ComponentModel;
global using System.IO;
global using System.Linq;
global using System.Security.Cryptography;
global using System.Text.Json.Serialization;
global using System.Text.RegularExpressions;
using Dimmer.DimmerAudio;


using EventHandler = System.EventHandler;


namespace Dimmer.ViewModel;

public partial class BaseViewModel : ObservableObject, IDisposable
{
    [ObservableProperty]
    public partial TimeSpan CurrentTrackPosition { get; set; }
    private IDuplicateFinderService _duplicateFinderService;

    public readonly Guid InstanceId = Guid.NewGuid();

    private ILastfmService lastfmService;
    public ILastfmService LastfmService => lastfmService;
    private DimmerBackupService BackupService;
    public BaseViewModel(
    DimmerBackupService backupService,
        IDimmerStateService dimmerStateService,
        MusicDataService musicDataService,
        IAppInitializerService appInitializerService,
        IDimmerAudioService audioServ,
        ISettingsService settingsService,
        ILyricsMetadataService lyricsMetadataService,
        SubscriptionManager subsManager,
        LyricsMgtFlow lyricsMgtFlow,
        ICoverArtService coverArtService,
        IFolderMgtService folderMgtService,
        IRepository<SongModel> _songRepo,
        IDuplicateFinderService duplicateFinderService,
        IRepository<ArtistModel> artistRepo,
        IRepository<AlbumModel> albumModel,
        IRepository<GenreModel> genreModel,
        IDialogueService dialogueService,
        IRepository<PlaylistModel> PlaylistRepo,
        IRealmFactory RealmFact,
        IFolderMonitorService FolderServ,
        ILibraryScannerService LibScannerService,
        IRepository<DimmerPlayEvent> DimmerPlayEventRepo,
        BaseAppFlow BaseAppClass,
        ILastfmService lastFMServ,

        ILogger<BaseViewModel> logger)
    {
        BackupService = backupService;
        lastfmService = lastFMServ;
        //_hoarderService = hService;
        _stateService = dimmerStateService ?? throw new ArgumentNullException(nameof(dimmerStateService));
        _dialogueService = dialogueService ?? throw new ArgumentNullException(nameof(dialogueService));
        this._musicDataService = musicDataService;
        this.appInitializerService = appInitializerService;
        _subsMgr = subsManager ?? new SubscriptionManager();
        _folderMgtService = folderMgtService;
        this.songRepo = _songRepo;
        _lyricsMetadataService = lyricsMetadataService ?? throw new ArgumentNullException(nameof(lyricsMetadataService));
        this.artistRepo = artistRepo;
        _coverArtService = coverArtService ?? throw new ArgumentNullException(nameof(coverArtService));
        this.albumRepo = albumModel;
        this.genreRepo = genreModel;
        _lyricsMgtFlow = lyricsMgtFlow;
        _logger = logger ?? NullLogger<BaseViewModel>.Instance;
        this._audioService = audioServ;

        dimmerPlayEventRepo ??= DimmerPlayEventRepo;
        _playlistRepo = PlaylistRepo;

        _duplicateFinderService = duplicateFinderService;
        libScannerService = LibScannerService;

        CurrentPlayingSongView = new();
        BaseAppFlow = BaseAppClass;

        RealmFactory = RealmFact;




        _searchQuerySubject = new BehaviorSubject<string>("");

        SearchResults = new ReadOnlyObservableCollection<SongModelView>(_searchResultsInternal);


    }


    public BehaviorSubject<string> _searchQuerySubject;

    public virtual void UpdateIsSearchResultEmpty(bool isSearchResultEmpty)
    {

    }
    private readonly BehaviorSubject<IVirtualRequest> _historyRequest =
    new(new VirtualRequest(0, 150));
    public void UpdateHistoryVirtualRange(int startIndex, int size)
    {
        _historyRequest.OnNext(new VirtualRequest(startIndex, size));
    }
    private Realm? _historyRealm;
    private static readonly IComparer<DimmerPlayEventView> _eventComparer = SortExpressionComparer<DimmerPlayEventView>.Descending(p => p.EventDate);


    [ObservableProperty]
    public partial bool IsPlayEventsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsSearchResultEmpty { get; set; }


    [ObservableProperty]
    public partial bool IsBackGrounded { get; set; }

    async partial void OnIsSearchResultEmptyChanging(bool oldValue, bool newValue)
    {

    }
    async partial void OnIsBackGroundedChanging(bool oldValue, bool newValue)
    {
        if (newValue)
        {
            await OnAppClosingAsync();
        }
    }
    private readonly BehaviorSubject<PageRequest> _pagingController = new(new PageRequest(0, 50));

    public BehaviorSubject<IComparer<ArtistModelView>> ArtistSortSubject { get; } =
        new BehaviorSubject<IComparer<ArtistModelView>>(SortExpressionComparer<ArtistModelView>.Ascending(x => x.Name));
    public void SetupArtistPipeline()
    {
        if (IsArtistInitialized) return;
        IsLoading = true;
        // Get Realm instance
        var _realm = RealmFactory.GetRealmInstance();

        var totalItems = _realm.All<ArtistModel>().Count();

        // Build the reactive pipeline
        var pipeline = _realm.All<ArtistModel>()

            .AsObservableChangeSet()
            .Transform(artistInDB =>
                {
                    var artMV = artistInDB.ToArtistModelView()!;
                    artMV.ImagePath ??= artistInDB.Songs?
                                    .AsEnumerable().FirstOrDefault(x => !string.IsNullOrEmpty(x.CoverImagePath))?
                                    .CoverImagePath ?? string.Empty;
                    return artMV;
                }
            )
             .AutoRefresh(artist => artist.ImagePath)
             .AutoRefresh(artist => artist.TotalCompletedPlays)
             .AutoRefresh(artist => artist.TotalSongsByArtist)
        .AutoRefresh(artist => artist.TotalAlbumsByArtist)
             .AutoRefresh(artist => artist.Name)

           .Sort(ArtistSortSubject)
            .ObserveOn(RxSchedulers.UI)
            .Bind(out _artistCollection)
            .DisposeMany()

            .Subscribe(changes =>
            {
                IsLoading = false;

                OnPropertyChanged(nameof(ArtistsCollection));
            });

        pipeline.DisposeWith(CompositeDisposables);
        IsArtistInitialized = true;
    }
    [ObservableProperty]
    public partial bool IsPlaylistInitialized { get; set; }
    public void SetupPlaylistPipeline()
    {
        if (IsPlaylistInitialized) return;
        var _realm = RealmFactory.GetRealmInstance();
        var totalItems = _realm.All<PlaylistModel>().Count();

        var pipeline = _realm.All<PlaylistModel>()
            .OrderBy(p => p.DateCreated)
            .AsObservableChangeSet()
            .Transform(pl =>
            {
                return pl.ToPlaylistModelView()!;
            })
            .ObserveOn(RxSchedulers.UI)
            .Bind(out _playlistsCollection)
            .DisposeMany()
            .Subscribe(changes =>
            {
                IsLoading = false;

                OnPropertyChanged(nameof(PlaylistsCollection));
            }).DisposeWith(CompositeDisposables);

        IsPlaylistInitialized = true;
    }


    // Filter and Sort subjects (exposed for UI to update)
    private readonly BehaviorSubject<Func<AlbumModelView, bool>> _albumFilterSubject
        = new(album => true); // Default: no filter

    private readonly BehaviorSubject<IComparer<AlbumModelView>> _albumSortSubject
        = new(SortExpressionComparer<AlbumModelView>.Ascending(a => a.Name)); // Default sort

    public void SetupAlbumPipeline()
    {
        if (IsAlbumInitialized) return;
        // Get Realm instance
        var _realm = RealmFactory.GetRealmInstance();

        var totalItems = _realm.All<AlbumModel>().Count();

        // Build the reactive pipeline
        var pipeline = _realm.All<AlbumModel>()
            .OrderBy(p => p.Name)
            .AsObservableChangeSet()
            .Transform(album =>
            {
                var albumMV = album.ToAlbumModelView()!;
                albumMV.ImagePath = album.SongsInAlbum?
                .AsEnumerable().FirstOrDefault(x => !string.IsNullOrEmpty(x.CoverImagePath))?
                .CoverImagePath;
                return albumMV;
            })
            .Filter(_albumFilterSubject)
            //.Sort(comparer: _albumSortSubject.Value)

            .ObserveOn(RxSchedulers.UI)
            .Bind(out _albumsCollection)
            .DisposeMany()
           .Do(_ =>
           {
               IsLoading = false;
               IsAlbumInitialized = true;
           }) // Set false when first batch arrives
            .Subscribe(
                onNext: _ => { },
                onError: ex =>
                {
                    _logger.LogError(ex, "Album pipeline failed");
                })
            .DisposeWith(CompositeDisposables);

        pipeline.DisposeWith(CompositeDisposables);

    }

    /// <summary>
    /// Update the album filter. Call from UI (e.g., search text changed).
    /// </summary>
    public void UpdateAlbumFilter(string? searchText)
    {
        var query = (searchText ?? string.Empty).Trim();
        _albumFilterSubject.OnNext(album =>
            string.IsNullOrEmpty(query) ||
            (album.Name?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
    }

    /// <summary>
    /// Update the album sort order. Call from UI (e.g., sort radio buttons).
    /// </summary>
    public void UpdateAlbumSort(AlbumSortBy sortBy)
    {
        var comparer = sortBy switch
        {
            AlbumSortBy.NameAscending =>
                SortExpressionComparer<AlbumModelView>.Ascending(a => a.Name),
            AlbumSortBy.NameDescending =>
                SortExpressionComparer<AlbumModelView>.Descending(a => a.Name),
            AlbumSortBy.YearAscending =>
                SortExpressionComparer<AlbumModelView>.Ascending(a => a.ReleaseYear),
            AlbumSortBy.YearDescending =>
                SortExpressionComparer<AlbumModelView>.Descending(a => a.ReleaseYear),
            _ => SortExpressionComparer<AlbumModelView>.Ascending(a => a.Name)
        };

        _albumSortSubject.OnNext(comparer);
    }
    private void SetupHistoryPipeline()
    {
        // Get Realm instance
        var _realm = RealmFactory.GetRealmInstance();

        var totalItems = _realm.All<DimmerPlayEvent>().Count();
        TotalPages = (int)Math.Ceiling((double)totalItems / 50);
        UpdatePageStatus();

        // Build the reactive pipeline
        var pipeline = _realm.All<DimmerPlayEvent>()
            .OrderByDescending(p => p.EventDate)
            .AsObservableChangeSet()
            .Filter(x => x.SongId != null) // Optional: filter out invalid events
                                           //.Sort(SortExpressionComparer<DimmerPlayEvent>.Descending(x => x.EventDate))
                                           //.Page(_pagingController) 
            .Transform(playEvent => playEvent.ToDimmerPlayEventView()!)
            .ObserveOn(RxSchedulers.UI)
            .Bind(out _dimmerEventsCollection)
            .DisposeMany()

            .Subscribe(changes =>
            {
                IsLoading = false;

                OnPropertyChanged(nameof(DimmerEventsCollection));
            });

        pipeline.DisposeWith(CompositeDisposables);
    }



    [RelayCommand]
    public void NextEvtPage()
    {
        if (CurrentPager >= TotalPages) return;

        CurrentPager++;
        UpdatePageStatus();

        // Calculate new window: Start Index, Size
        int startIndex = (CurrentPager - 1) * PAGE_SIZE;

        // Push new request to pipeline
        _historyRequest.OnNext(new VirtualRequest(startIndex, PAGE_SIZE));
    }

    [RelayCommand]
    public void PrevEvtPage()
    {
        if (CurrentPager <= 1) return;

        CurrentPager--;
        UpdatePageStatus();

        int startIndex = (CurrentPager - 1) * PAGE_SIZE;
        _historyRequest.OnNext(new VirtualRequest(startIndex, PAGE_SIZE));
    }
    private const int PAGE_SIZE = 50; // Keep this small and snappy
    private int _totalItemsCount = 0;


    private bool _isPipelineActive = false;




    private void UpdatePageStatus()
    {
        PageStatusString = $"Page {CurrentPager} of {TotalPages}";
        CanGoNext = CurrentPager < TotalPages;
        CanGoPrev = CurrentPager > 1;
    }
    [ObservableProperty] public partial int CurrentPager { get; set; } = 1;
    [ObservableProperty] public partial int TotalPages { get; set; } = 0;
    [ObservableProperty] public partial string PageStatusString { get; set; } = "Page 1";
    [ObservableProperty] public partial bool CanGoNext { get; set; }
    [ObservableProperty] public partial bool CanGoPrev { get; set; }
    [ObservableProperty] public partial bool IsLoading { get; set; }


    public void ActivateHistory()
    {
        if (_isPipelineActive) return;

        using var tmpRealm = RealmFactory.GetRealmInstance();
        _totalItemsCount = tmpRealm.All<DimmerPlayEvent>().Count();
        TotalPages = (int)Math.Ceiling((double)_totalItemsCount / PAGE_SIZE);


        // Now that we are called from the View, RxSchedulers.UI will be valid
        SetupHistoryPipeline();
        _isPipelineActive = true;
    }
    [ObservableProperty]
    public partial ObservableCollection<string> AutocompleteSuggestions { get; set; } = new();

    [ObservableProperty]
    public partial bool IsAutocompleteVisible { get; set; }
    private void FixMissingEventRelationship(ObjectId eventId, ObjectId songId)
    {
        Task.Run(async () =>
        {
            try
            {
                using var realm = RealmFactory.GetRealmInstance();
                var realmSong = realm.Find<SongModel>(songId);
                var realmEvent = realm.Find<DimmerPlayEvent>(eventId);

                if (realmSong != null && realmEvent != null)
                {
                    // In Realm, you don't add to a Backlink. 
                    // You add the Event to the Song's PlayHistory.
                    if (!realmSong.PlayHistory.Contains(realmEvent))
                    {
                        await realm.WriteAsync(() =>
                        {
                            realmSong.PlayHistory.Add(realmEvent);
                        });
                        _logger.LogInformation($"Healed relationship between Song {songId} and Event {eventId}");
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to heal Realm relationship");
            }
        });
    }

    public virtual void ShowAchievementNotificationToUI(AchievementRule ruleUnlocked)
    {

    }



    public void UpdateAlbumSearch(string text)
    {

        var q = (text ?? string.Empty).Trim();
        // Debounce caller side (UI) or ensure caller throttles updates.
        _albumFilterSubject.OnNext(a =>
            string.IsNullOrEmpty(q) ||
            (a.Name?.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0));

    }

    public async Task InitializeAllVMCoreComponents()
    {
        //return;
        IsFirstBoot = true;

        if (IsInitialized) return;

        var startTime = DateTime.Now;

        // subscribe to realm's directChanges for certain models to keep in sync


        if (Preferences.Get("Dimmer_PendingPostRestoreStats", false))
        {
            Preferences.Remove("Dimmer_PendingPostRestoreStats");
            //var redoStats = new StatsRecalculator(RealmFactory, _logger);
            //_ = redoStats.RecalculateAllStatisticsAsync();
        }

        _backgroundCachingCts = new();

        Debug.WriteLine($"{DateTime.Now}: Starting InitializeAllVMCoreComponentsAsync...");


        Debug.WriteLine(DateTime.Now + "start start bg task");

        try
        {
            using (var db = RealmFactory.GetRealmInstance())
            {
                var usrs = db.All<UserModel>().FirstOrDefaultNullSafe();

                await db.WriteAsync(() =>
                {

                    var usr = usrs ?? new UserModel
                    {
                        Id = ObjectId.GenerateNewId(),
                        UserDateCreated = DateTimeOffset.UtcNow,
                        IsNew = true,
                    };



                    usr.DeviceFormFactor ??= DeviceInfo.Current.DeviceType.ToString();
                    usr.DeviceManufacturer ??= DeviceInfo.Current.Manufacturer.ToString();
                    usr.DeviceModel ??= DeviceInfo.Current.Model.ToString();
                    usr.DeviceName ??= DeviceInfo.Current.Name.ToString();
                    usr.DeviceVersion ??= DeviceInfo.Current.VersionString;

                    db.Add(usr, update: true); // update: true handles both Add and Update logic safely

                    CurrentUserLocal = usr.ToUserModelView()!;
                });
            }

            await OnAppOpeningAsync();

            LoadLastTenPlayedSongsFromDBToPlayBackQueue();
            if (string.IsNullOrEmpty(CurrentPlayingSongView.CoverImagePath))
            {
                var songInDb = RealmFactory.GetRealmInstance().Find<SongModel>(CurrentPlayingSongView.Id);
                if (songInDb is not null)
                {
                    if (!string.IsNullOrEmpty(songInDb.Album.ImagePath))
                    {
                        CurrentPlayingSongView.CoverImagePath = songInDb.Album.ImagePath;

                    }

                    CurrentPlayingSongView.CoverImagePath = songInDb.Album.SongsInAlbum?.FirstOrDefault(c => !string.IsNullOrEmpty(c.CoverImagePath))?.CoverImagePath ?? string.Empty;
                }
            }

            //await Task.Delay(1500);
            //await EnsureAllCoverArtCachedForSongsAsync(_backgroundCachingCts.Token);
            //await this.LoadAllSongsLyricsFromOnlineAsync(_backgroundCachingCts);
        }
        catch (OperationCanceledException er)
        {
            _logger.LogInformation("Background cover art caching was cancelled." + er.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during background initialization and cover art caching.");
        }




        SearchResultsHolder.Connect()
            //.SortAndBind
            .ObserveOn(RxSchedulers.UI)
            .Bind(_searchResultsInternal)
            .Subscribe(x =>
            {

                IsTqlBusy = false;

            })
            .DisposeWith(CompositeDisposables);






        Debug.WriteLine(DateTime.Now + "start connect pb source");
        PlaybackQueueSource.Connect()
            .ObserveOn(RxSchedulers.UI)
            .Bind(out _playbackQueue)
            .Subscribe(
                x =>
                {
                    //OnPropertyChanged(nameof(PlaybackQueue)); // Manually notify that the collection has changed
                })

            .DisposeWith(CompositeDisposables);


        _logger.LogInformation(string.Format("{0}: Calculating ranks using RQL sorting...", DateTime.Now));


        MyDeviceId = LoadOrGenerateDeviceId();


        //SetupArtistPipeline();
        //SetupAlbumPipeline();
        SubscribeToStateServiceEvents();
        SubscribeToAudioServiceEvents();
        SubscribeToLyricsFlow();


        Debug.WriteLine($"{DateTime.Now}: Subscriptions to services set up.");


        var endTime = DateTime.Now;
        var duration = endTime - startTime;

        // Initialize background caching with proper error handling and cancellation support
        // Dispose existing token if it exists (e.g., if this method is called multiple times)
        _backgroundCachingCts?.Cancel();
        _backgroundCachingCts?.Dispose();
        _backgroundCachingCts = new CancellationTokenSource();

        _ = Task.Run(async () =>
        {

            await HeavierBackGroundLoadings(FolderPaths);
        });
        this.WhenPropertyChanged(
          nameof(this.IsBackGrounded),
          isBG => (this.IsBackGrounded))
          .ObserveOn(RxSchedulers.UI)
          .Subscribe(
              async isBg =>
              {
                  Debug.WriteLine($"Class A's BaseViewModel instance: {this.GetHashCode()}");
                  if (isBg)
                  {
                      Debug.WriteLine("Backgrounded");
                  }

              });

        IsInitialized = true;
        Debug.WriteLine(
                  $"{DateTime.Now}: Finished InitializeAllVMCoreComponentsAsync in {duration.TotalSeconds} seconds.");

        return;
    }

    /// <summary>
    /// Subscribes to general state changes from the IStateService.
    /// </summary>
    /// 
    private void SubscribeToStateServiceEvents()
    {
        _subsMgr.Add(_stateService.CurrentSong
            .DistinctUntilChanged()
            .ObserveOn(RxSchedulers.UI)
            .Subscribe(
                    newSong =>
                    {
                        if (newSong is null || newSong.TitleDurationKey == null) return;
                        CurrentPlayingSongView = newSong;
                    }));

        _subsMgr.Add(
            _stateService.IsShuffleActive
                .Subscribe(
                    isShuffle => IsShuffleActive = isShuffle,
                    ex => _logger.LogError(ex, "Error in IsShuffleActive subscription")));

        _subsMgr.Add(
            _stateService.DeviceVolume
                .Subscribe(
                    volume => DeviceVolumeLevel = volume,
                    ex => _logger.LogError(ex, "Error in DeviceVolume subscription")));


        var playbackStateObservable = _stateService.CurrentPlayBackState.Publish().RefCount();

        _subsMgr.Add(
            playbackStateObservable
            .Where(s => s.State == DimmerUtilityEnum.FolderScanCompleted)
            .ObserveOn(RxSchedulers.UI)
                .Subscribe(OnFolderScanCompleted, ex => _logger.LogError(ex, "Error on FolderScanCompleted."))

            .DisposeWith(CompositeDisposables));

        _subsMgr.Add(
            playbackStateObservable
            .Where(s => s.State == DimmerUtilityEnum.FolderScanStarted)
            .ObserveOn(RxSchedulers.UI)
                .Subscribe(OnFolderScanStarted, ex => _logger.LogError(ex, "Error on             .Where(s => s.State == DimmerUtilityEnum.FolderScanStarted)\r\n."))

            .DisposeWith(CompositeDisposables));

        _subsMgr.Add(
            _stateService.LatestDeviceLog
                .Where(s => s is not null)
                .Subscribe(
                    obv =>
                    {
                        SetLatestDeviceLog(obv);
                    })
            .DisposeWith(CompositeDisposables))
            ;
    }

    private void SubscribeToLyricsFlow()
    {
        _subsMgr.Add(
            _lyricsMgtFlow.CurrentLyric.ObserveOn(RxSchedulers.UI)
            .Subscribe(line =>
            {
                if (line is null) return;
                if (CurrentPlayingSongView is null) return;
                CurrentPlayingSongView.HasSyncedLyrics = true;
                Debug.WriteLine(line.Text);
                CurrentLine = line;
            }));
        _subsMgr.Add(

            _lyricsMgtFlow.IsLoadingLyrics
            .ObserveOn(RxSchedulers.UI)
                .Subscribe(isLoading =>
                {
                    IsLoadingLyrics = isLoading;
                }));

        _subsMgr.Add(
            _lyricsMgtFlow.IsSearchingLyrics
            .ObserveOn(RxSchedulers.UI)
            .Subscribe(isSearching =>
            {
                IsSearchingLyrics = isSearching;
            }));


        _lyricsMgtFlow.AllSyncLyrics
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(lines =>
                {
                    AllLines?.Clear();

                    if (lines.Count >= 1)
                    {

                        AllLines = lines.ToObservableCollection();
                        return;
                    }
                    else
                    {
                        AllLines = new ObservableCollection<LyricPhraseModelView>();
                        LyricPhraseModelView defaultLyricForNoneInSong = new()
                        {
                            Text = "No Lyric Found For this song",
                            TimestampStart = 0,
                            TimeStampMs = 0,
                            IsLyricSynced = false
                        };
                        AllLines.Add(defaultLyricForNoneInSong);


                    }
                });
        CurrentPlayingSongView.HasSyncedLyrics = false;



        _subsMgr.Add(
            _lyricsMgtFlow.PreviousLyric
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(
                    line =>
                    {
                        PreviousLine = line;
                        if (PreviousLine is not null)
                        {
                            PreviousLine.TextColor = Colors.DarkSlateBlue;
                            PreviousLine.NowPlayingLyricsFontSize = 12;
                        }
                    }));

        _subsMgr.Add(
            _lyricsMgtFlow.NextLyric
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(
                    line =>
                    {
                        // if next line is empty we toggle IsNextLineEmpty to true
                        IsNextLineEmpty = string.IsNullOrWhiteSpace(line?.Text);

                        NextLine = line;
                    }));
    }
    private void SubscribeToAudioServiceEvents()
    {
        // 1. Current Song (Replaces the clunky Task.Run / IsPlaying start check)

        //_subsMgr.Add(
        //    _audioService.FavoriteRequestedObs.obs
        //    );
        _subsMgr.Add(
            _audioService.CurrentSongObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(song =>
                {
                    if (song is null) return;
                    if (CurrentPlayingSongView?.TitleDurationKey != song.TitleDurationKey)
                    {
                        CurrentPlayingSongView = song;
                    }
                },
                ex => _logger.LogError(ex, "Error in CurrentSongObs subscription")));

        _subsMgr.Add(
            _audioService.PitchObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(pitch =>
                {

                    CurrentPitch = Convert.ToSingle(pitch);

                },
                ex => _logger.LogError(ex, "Error in CurrentSongObs subscription")));


        _subsMgr.Add(
            _audioService.SpeedObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(speed =>
                {
                    CurrentSpeed = Convert.ToSingle(speed);
                },
                ex => _logger.LogError(ex, "Error in CurrentSongObs subscription")));

        _subsMgr.Add(
           _audioService.PeakLevelsObs
        .ObserveOn(RxSchedulers.UI)
        .Subscribe(peaks =>
        {
            // Update Text (e.g. "-12.4 dB")
            LeftVuDb = $"{peaks.Left:F1} dB";
            RightVuDb = $"{peaks.Right:F1} dB";

            // The Progress Bar needs a value between 0.0 and 1.0. 
            // The engine gives us -60dB (silent) to 0dB (loudest).
            // This math converts that range into a clean percentage.
            LeftVuLevel = Math.Clamp((peaks.Left + 60.0) / 60.0, 0.0, 1.0);
            RightVuLevel = Math.Clamp((peaks.Right + 60.0) / 60.0, 0.0, 1.0);
        })
            );

        // 2. Playback State (Handles IsPlayingChanged AND PlaybackStateChanged)
        _subsMgr.Add(
            _audioService.PlaybackStateObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(async state =>
                {
                    IsDimmerPlaying = (state == DimmerPlaybackState.Playing);

                    // Recreate the EventArgs so your existing HandlePlaybackStateChange method works perfectly
                    var args = new PlaybackEventArgs(CurrentPlayingSongView)
                    {
                        EventType = state,
                        IsPlaying = IsDimmerPlaying
                    };

                    await HandlePlaybackStateChange(args);
                },
                ex => _logger.LogError(ex, "Error in PlaybackStateObs subscription")));

        // 3. Play Ended
        _subsMgr.Add(
            _audioService.PlayEndedObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(
                    async _ => await OnPlaybackEnded(),
                    ex => _logger.LogError(ex, "Error in PlayEndedObs subscription")));

        // 4. Seek Completed
        _subsMgr.Add(
            _audioService.SeekCompletedObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(
                    pos => OnSeekCompleted(pos),
                    ex => _logger.LogError(ex, "Error in SeekCompletedObs subscription")));

        // 5. Position Changed
        _subsMgr.Add(
            _audioService.PositionObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(posInSec =>
                {
                    if (IsSliderBeingDragged) return;
                    OnPositionChanged(posInSec);
                    CurrentTrackPosition = TimeSpan.FromSeconds(posInSec);
                },
                ex => _logger.LogError(ex, "Error in PositionObs subscription")));

        // 6. Error Occurred
        _subsMgr.Add(
            _audioService.ErrorObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(async ex =>
                {
                    var args = new PlaybackEventArgs(CurrentPlayingSongView)
                    {
                        EventType = DimmerPlaybackState.Error
                    };
                    await OnPlayBackErrorOccured(args);
                },
                ex => _logger.LogError(ex, "Error in ErrorObs subscription")));

        // 7. Media Key: Next
        _subsMgr.Add(
            _audioService.NextRequestedObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(
                    async _ => await NextTrackAsync(),
                    ex => _logger.LogError(ex, "Error in NextRequestedObs subscription")));

        // 8. Media Key: Previous
        _subsMgr.Add(
            _audioService.PreviousRequestedObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(
                    async _ => await PreviousTrackAsync(),
                    ex => _logger.LogError(ex, "Error in PreviousRequestedObs subscription")));

        // 9. Media Key: Favorite (from Android Notification)
        _subsMgr.Add(
            _audioService.FavoriteRequestedObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(
                    async song =>
                    {
                        await AddFavoriteRatingToSongAsync(song);
                    },
                    ex => _logger.LogError(ex, "Error in FavoriteRequestedObs subscription")));
        // 10. Set Current AudioDevice:
        _subsMgr.Add(
            _audioService.CurrentDeviceObs
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(
                    async device =>
                    {
                        SelectedAudioDevice = device;
                    },
                    ex => _logger.LogError(ex, "Error in FavoriteRequestedObs subscription")));
        _subsMgr.Add(
            _audioService.PlayPauseToggleRequested
                .ObserveOn(RxSchedulers.UI)
                .Subscribe(
                    async song =>
                    {
                        await this.PlayPauseToggleAsync();
                    },
                    ex => _logger.LogError(ex, "Error in FavoriteRequestedObs subscription")));
        InitializeEqBands();
    }
    public void StartTQLPipeLine()
    {
        if (IsTQLInitialized) return;

        IsFirstBoot = true;

        _facetGenerationTrigger
              .ObserveOn(RxSchedulers.Background)
              .Select(songIds => Observable.FromAsync(async ct =>
              {
                  var songsForFacet = await GetOrderedSongsFromIdsAsync(songIds.AsEnumerable());
                  if (ct.IsCancellationRequested || songsForFacet is null)
                      return null;

                  return FacetEngine.GenerateFacets(songsForFacet);
              }))
              .Switch()
              .ObserveOn(RxSchedulers.UI)
              .Subscribe(facets =>
              {
                  if (facets != null)
                  {
                      ActiveArtistFacets = facets.Artists.Count > 1 ? facets.Artists : new List<FacetItem>();
                      ActiveAlbumFacets = facets.Albums.Count > 1 ? facets.Albums : new List<FacetItem>();
                      ActiveGenreFacets = facets.Genres.Count > 1 ? facets.Genres : new List<FacetItem>();
                      HasAlbumFacets = facets.Albums.Count > 1;
                      HasArtistsFacets = facets.Artists.Count > 1;
                  }
                  else
                  {
                      ActiveArtistFacets = new List<FacetItem>();
                      ActiveAlbumFacets = new List<FacetItem>();
                      ActiveGenreFacets = new List<FacetItem>();
                      HasAlbumFacets = false;
                      HasArtistsFacets = false;
                  }
              },
              ex => _logger.LogError(ex, "Facet generation failed"))
              .DisposeWith(CompositeDisposables);




        var searchStream = _searchQuerySubject
       .Throttle(TimeSpan.FromMilliseconds(250), RxSchedulers.Background)
       .DistinctUntilChanged()
        .ObserveOn(RxSchedulers.UI)
       .Do(query =>
       {
           IsTqlBusy = true;

           TQLUserSearchErrorMessage = string.Empty; // Clear old errors!
           Debug.WriteLine($"[UI] Query updated: {query}");
       })
       .ObserveOn(RxSchedulers.Background)
       .Select(query =>
       {
           return Observable.FromAsync(ct => Task.Run(async () => await PerformSearchBackgroundAsync(query, ct), ct));
       })

       .Switch() // Now switching between observables that already target UI
       .ObserveOn(RxSchedulers.UI)
       .Subscribe(result =>
       {

           ApplySearchResults(result);

       },
       ex =>
       {
           Debug.WriteLine($"[Error] {ex.Message}");
           _logger.LogError(ex, "Search pipeline crashed");
           TQLUserSearchErrorMessage = "Engine Error: " + ex.Message;
           IsTqlBusy = false;
       })
       .DisposeWith(CompositeDisposables);
        IsTQLInitialized = true;
    }
    [ObservableProperty] public partial IReadOnlyList<FacetItem> ActiveArtistFacets { get; set; }
    [ObservableProperty] public partial IReadOnlyList<FacetItem> ActiveAlbumFacets { get; set; }
    [ObservableProperty] public partial bool HasAlbumFacets { get; set; }
    [ObservableProperty] public partial bool HasArtistsFacets { get; set; }
    [ObservableProperty] public partial IReadOnlyList<FacetItem> ActiveGenreFacets { get; set; }


    private void ApplySearchResults(SearchResult? result)
    {
        if (result == null) return;

        // 1. Handle Syntax Errors & Trigger Autocomplete
        if (!string.IsNullOrEmpty(result.ErrorMessage))
        {
            TQLUserSearchErrorMessage = result.ErrorMessage;
            //SearchResultsHolder.Edit(innerCache => innerCache.Clear());
            ActiveArtistFacets = new List<FacetItem>();
            ActiveAlbumFacets = new List<FacetItem>();
            ActiveGenreFacets = new List<FacetItem>();
            HasAlbumFacets = false;
            HasArtistsFacets = false;
            // Wire up Autocomplete if the error implies a missing value
            if (result.ErrorMessage.Contains("Expected a value") || result.ErrorMessage.Contains("Unknown field"))
            {

            }
            return;
        }

        TQLUserSearchErrorMessage = string.Empty;



        // 3. Update the UI List (Instantly fast now!)
        if (result.Results != null)
        {
            SearchResultsHolder.EditDiff(result.Results);
            IsSearchResultEmpty = result.Results.Count == 0;
            UpdateIsSearchResultEmpty(IsSearchResultEmpty);
        }

        // 4. EXECUTE COMMANDS
        if (result.CommandToExecute != null && result.CommandToExecute is not NoAction)
        {
            ExecuteTqlCommand(result.CommandToExecute);
        }

        IsTqlBusy = false;
    }

    private async Task<SearchResult?> PerformSearchBackgroundAsync(string queryText, CancellationToken ct)
    {
        using var realmm = RealmFactory.GetRealmInstance();


        if (string.IsNullOrWhiteSpace(queryText))
        {
            var allSongs = realmm.All<SongModel>().OrderByDescending(s => s.DateCreated).ToList();

            var ids = allSongs.Select(x => x.Id).ToList().AsReadOnly();
            _facetGenerationTrigger.OnNext(ids);

            var songsForFacet = await GetOrderedSongsFromIdsAsync(ids);
            SearchResult searchR;
            RxSchedulers.UI.ScheduleTo(() => IsLibraryEmpty = allSongs.Count == 0);



            searchR = new SearchResult
            {
                Results = songsForFacet,
                Facets = null
            };

            //}
            return searchR;
        }

        // 1. NLP & Parse
        var nlpResult = NaturalLanguageProcessor.Process(queryText);
        var plan = MetaParser.Parse(nlpResult);

        if (plan.ErrorMessage != null)
            return new SearchResult { ErrorMessage = plan.ErrorMessage, Plan = plan };

        try
        {
            // 2. Fast Realm RQL Filter WITH NATIVE SORTING
            string finalRql = plan.RqlFilter;
            bool didRealmSort = false;

            if (plan.SortDescriptions.Count > 0)
            {
                // Realm syntax requires: SORT(Property ASC, OtherProperty DESC)
                var sortParts = plan.SortDescriptions.Select(
                    desc => $"{desc.PropertyName} {(desc.Direction == TQLSortDirection.Ascending ? "ASC" : "DESC")}");

                finalRql += $" SORT({string.Join(", ", sortParts)})";
                didRealmSort = true;
            }

            // ONE single, ultra-fast native database query. No Reflection required!
            var query = realmm.All<SongModel>().Filter(finalRql);

            if (ct.IsCancellationRequested) return null;

            // 4. Materialize to RAM
            IEnumerable<SongModel> intermediateList = query.ToList();
            if (ct.IsCancellationRequested) return null;

            // 5. Memory Sort (Only if Realm couldn't)
            if (!didRealmSort && plan.SortDescriptions.Count > 0)
            {


                var firstSort = plan.SortDescriptions[0];
                var orderedList = firstSort.Direction == TQLSortDirection.Ascending
                    ? intermediateList.OrderBy(x => SemanticQueryHelpers.GetComparableProp(x, firstSort.PropertyName))
                    : intermediateList.OrderByDescending(x => SemanticQueryHelpers.GetComparableProp(x, firstSort.PropertyName));

                for (int i = 1; i < plan.SortDescriptions.Count; i++)
                {
                    var sort = plan.SortDescriptions[i];
                    orderedList = sort.Direction == TQLSortDirection.Ascending
                        ? orderedList.ThenBy(x => SemanticQueryHelpers.GetComparableProp(x, sort.PropertyName))
                        : orderedList.ThenByDescending(x => SemanticQueryHelpers.GetComparableProp(x, sort.PropertyName));
                }
                intermediateList = orderedList;
            }

            // 6. In-Memory Predicates, Shuffle, Limits
            if (plan.InMemoryPredicate != null)
                intermediateList = intermediateList.Where(x => plan.InMemoryPredicate(x));

            if (plan.Shuffle != null)
            {
                if (plan.Shuffle.IsBiased && plan.Shuffle.BiasField != null)
                {
                    var grouped = intermediateList
                        .GroupBy(s => SemanticQueryHelpers.GetComparableProp(s, plan.Shuffle.BiasField.PropertyName));

                    var orderedGroups = plan.Shuffle.BiasDirection == TQLSortDirection.Descending
                        ? grouped.OrderBy(g => g.Key is null).ThenByDescending(g => g.Key)
                        : grouped.OrderBy(g => g.Key is null).ThenBy(g => g.Key);

                    intermediateList = orderedGroups.SelectMany(g => g.OrderBy(_ => Random.Shared.Next()));
                }
                else
                {
                    intermediateList = intermediateList.OrderBy(_ => Random.Shared.Next());
                }

                if (plan.Shuffle.Count < int.MaxValue)
                    intermediateList = intermediateList.Take(plan.Shuffle.Count);
            }

            if (plan.Limiter != null)
            {
                if (plan.Limiter.Type == LimiterType.First)
                    intermediateList = intermediateList.Take(plan.Limiter.Count);
                else if (plan.Limiter.Type == LimiterType.Last)
                    intermediateList = intermediateList.TakeLast(plan.Limiter.Count);
            }

            if (ct.IsCancellationRequested) return null;

            // 7. Materialize final list and Map to ViewModels ON THE BACKGROUND THREAD
            var realizedFinalList = intermediateList.Where(x => !x.IsHidden).ToList();

            ReadOnlyCollection<ObjectId>? nextList = realizedFinalList.Select(x => x.Id).ToList().AsReadOnly();

            _facetGenerationTrigger.OnNext(nextList);

            var viewModels = realizedFinalList.Select(x => x.ToSongModelView()!).ToList();



            // Change this at the bottom of PerformSearchBackground:
            ICommandAction? commandAction = null;
            if (plan.CommandNode != null)
            {
                commandAction = new CommandEvaluator().Evaluate(plan.CommandNode, viewModels);
            }
            return new SearchResult
            {
                Plan = plan,
                Results = viewModels,

                CommandToExecute = commandAction // Pass the action up to the UI!
            };
        }
        catch (Exception ex)
        {
            return new SearchResult { ErrorMessage = ex.Message, Plan = plan };
        }


    }
    private readonly Subject<IReadOnlyList<ObjectId>> _facetGenerationTrigger = new();
    [RelayCommand]
    public void ExcludeFacet(FacetItem facet)
    {
        var newQuery = TQlStaticMethods.InjectFilterClause(CurrentTqlQueryUI, "exclude", facet.FieldAlias, facet.Value);

        // If CurrentTqlQueryUI is bound Two-Way in XAML, setting this will AUTOMATICALLY 
        // push to the subject. Do not call _searchQuerySubject.OnNext() here!
        CurrentTqlQueryUI = newQuery;
    }

    [RelayCommand]
    public void IncludeFacet(FacetItem facet)
    {
        var newQuery = TQlStaticMethods.InjectFilterClause(CurrentTqlQueryUI, "include", facet.FieldAlias, facet.Value);
        CurrentTqlQueryUI = newQuery;
    }
    private void ExecuteTqlCommand(ICommandAction action)
    {
        switch (action)
        {
            case ReplaceQueueAction rep:

                //_playbackQueue.Clear();
                //_playbackQueue.AddRange(rep.Songs);

                // _audioService.Play(_playbackQueue.First()); 
                break;

            case AddToNextAction next:
                // Insert after currently playing song
                break;

            case SavePlaylistAction save:
                // Save the playlist to the DB
                Debug.WriteLine($"[TQL Command] Saved playlist: {save.Name} with {save.Songs.Count} songs.");
                // var newPlaylist = new PlaylistModel { Name = save.Name ... }
                break;

            case ScrollToPlayingAction _:
                // Trigger an event to make the UI scroll to the current song
                break;

            case UnrecognizedCommandAction unrec:
                TQLUserSearchErrorMessage = $"Unknown command: {unrec.CommandName}";
                break;
        }
    }
    [ObservableProperty] public partial bool CanSkipPage { get; set; }
    [ObservableProperty] public partial bool IsFirstBoot { get; set; }
    public async Task CleanDatabaseOnBootAsync()
    {
        _logger.LogInformation("Database Self-Healing: Starting integrity check...");
        using var realm = RealmFactory.GetRealmInstance();

        // We fetch duplicate groupings first to see if we even need to open a write transaction.
        var duplicateGenres = realm.All<GenreModel>().ToList()
            .GroupBy(g => g.Name?.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1 && !string.IsNullOrEmpty(g.Key)).ToList();

        var duplicateArtists = realm.All<ArtistModel>().ToList()
            .GroupBy(a => a.Name?.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1 && !string.IsNullOrEmpty(g.Key)).ToList();

        var duplicateAlbums = realm.All<AlbumModel>().ToList()
            .GroupBy(a => $"{(a.Name ?? "").Trim()}|{(a.Artist?.Name ?? "").Trim()}", StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).ToList();

        var duplicateSongs = realm.All<SongModel>().ToList()
            .GroupBy(s => s.TitleDurationKey?.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1 && !string.IsNullOrEmpty(g.Key)).ToList();

        bool needsClean = duplicateGenres.Count != 0 || duplicateArtists.Count != 0 || duplicateAlbums.Count != 0 || duplicateSongs.Count != 0;

        if (!needsClean)
        {
            _logger.LogInformation("Database Self-Healing: Integrity check passed. No duplicates found.");
            return;
        }

        _logger.LogWarning("Database Self-Healing: Discovered integrity anomalies. Commencing write repair...");

        await realm.WriteAsync(() =>
        {
            // ==========================================
            // PHASE 1: DEDUPLICATE GENRES
            // ==========================================
            foreach (var group in duplicateGenres)
            {
                var bestGenre = group.First(); // Keep the oldest/first
                var duplicates = group.Where(g => g.Id != bestGenre.Id).ToList();

                foreach (var duplicate in duplicates)
                {
                    var songsToUpdate = duplicate.Songs.ToList(); // Materialize
                    foreach (var song in songsToUpdate)
                    {
                        song.Genre = bestGenre;
                    }
                    realm.Remove(duplicate);
                }
            }

            // ==========================================
            // PHASE 2: DEDUPLICATE ARTISTS
            // ==========================================
            foreach (var group in duplicateArtists)
            {
                var bestArtist = group
                    .OrderByDescending(a => !string.IsNullOrWhiteSpace(a.Bio))
                    .ThenByDescending(a => !string.IsNullOrWhiteSpace(a.ImagePath))
                    .ThenByDescending(a => a.TotalCompletedPlays)
                    .ThenBy(a => a.DateCreated ?? DateTimeOffset.MaxValue).First();

                var duplicates = group.Where(a => a.Id != bestArtist.Id).ToList();

                foreach (var duplicate in duplicates)
                {
                    var songsToUpdate = duplicate.Songs.ToList();
                    foreach (var song in songsToUpdate)
                    {
                        if (song.Artist != null && song.Artist.Id == duplicate.Id)
                            song.Artist = bestArtist;

                        if (song.ArtistToSong.Contains(duplicate))
                            song.ArtistToSong.Remove(duplicate);
                        if (!song.ArtistToSong.Contains(bestArtist))
                            song.ArtistToSong.Add(bestArtist);
                    }

                    var albumsToUpdate = duplicate.Albums.ToList();
                    foreach (var album in albumsToUpdate)
                    {
                        if (album.Artist != null && album.Artist.Id == duplicate.Id)
                            album.Artist = bestArtist;

                        if (album.Artists.Contains(duplicate))
                            album.Artists.Remove(duplicate);
                        if (!album.Artists.Contains(bestArtist))
                            album.Artists.Add(bestArtist);
                    }

                    bestArtist.TotalCompletedPlays += duplicate.TotalCompletedPlays;
                    bestArtist.TotalSkipCount += duplicate.TotalSkipCount;
                    realm.Remove(duplicate);
                }
                bestArtist.TotalSongsByArtist = bestArtist.Songs.Count();
                bestArtist.TotalAlbumsByArtist = bestArtist.Albums.Count();
            }

            // ==========================================
            // PHASE 3: DEDUPLICATE ALBUMS
            // ==========================================
            foreach (var group in duplicateAlbums)
            {
                var bestAlbum = group
                    .OrderByDescending(a => !string.IsNullOrWhiteSpace(a.ImagePath) && a.ImagePath != "musicalbum.png")
                    .ThenByDescending(a => a.TotalCompletedPlays)
                    .ThenBy(a => a.SongsInAlbum?.Count() ?? 0).First();

                var duplicates = group.Where(a => a.Id != bestAlbum.Id).ToList();

                foreach (var duplicate in duplicates)
                {
                    if (duplicate.SongsInAlbum != null)
                    {
                        var songsInAlbum = duplicate.SongsInAlbum.ToList();
                        foreach (var song in songsInAlbum)
                        {
                            song.Album = bestAlbum;
                        }
                    }

                    bestAlbum.TotalCompletedPlays += duplicate.TotalCompletedPlays;
                    bestAlbum.TotalSkipCount += duplicate.TotalSkipCount;
                    bestAlbum.TotalPlayDurationSeconds += duplicate.TotalPlayDurationSeconds;

                    realm.Remove(duplicate);
                }
            }

            // ==========================================
            // PHASE 4: DEDUPLICATE SONGS (The Leaves)
            // ==========================================
            foreach (var group in duplicateSongs)
            {
                // Choose the best file (usually the one with actual sync lyrics, higher play counts, or largest file size)
                var bestSong = group
                    .OrderByDescending(s => s.HasSyncedLyrics)
                    .ThenByDescending(s => s.HasLyrics)
                    .ThenByDescending(s => s.PlayCount)
                    .ThenByDescending(s => s.FileSize).First();

                var duplicates = group.Where(s => s.Id != bestSong.Id).ToList();

                foreach (var duplicate in duplicates)
                {
                    // 1. Merge Lyrics if best song didn't have any
                    if (string.IsNullOrWhiteSpace(bestSong.UnSyncLyrics) && !string.IsNullOrWhiteSpace(duplicate.UnSyncLyrics))
                    {
                        bestSong.UnSyncLyrics = duplicate.UnSyncLyrics;
                        bestSong.HasLyrics = true;
                    }
                    if (!bestSong.EmbeddedSync.Any() && duplicate.EmbeddedSync.Any())
                    {
                        foreach (var line in duplicate.EmbeddedSync)
                        {
                            bestSong.EmbeddedSync.Add(new SyncLyrics(line.TimestampMs, line.Text));
                        }
                        bestSong.HasSyncedLyrics = true;
                    }

                    // 2. Merge User Notes
                    foreach (var note in duplicate.UserNotes)
                    {
                        bestSong.UserNotes.Add(note);
                    }

                    // 3. Merge PlayHistory events
                    foreach (var history in duplicate.PlayHistory)
                    {
                        bestSong.PlayHistory.Add(history);
                    }

                    // 4. Merge Playlist allocations
                    //var playlistsToUpdate = duplicate.PlaylistsHavingSong.ToList();
                    //foreach (var playlist in playlistsToUpdate)
                    //{
                    //    if (playlist.SongsInPlaylist.Contains(duplicate))
                    //    {
                    //        playlist.SongsInPlaylist.Remove(duplicate);
                    //    }
                    //    if (!playlist.SongsInPlaylist.Contains(bestSong))
                    //    {
                    //        playlist.SongsInPlaylist.Add(bestSong);
                    //    }
                    //}

                    // 5. Consolidate play metrics
                    bestSong.PlayCount += duplicate.PlayCount;
                    bestSong.PlayCompletedCount += duplicate.PlayCompletedCount;
                    bestSong.SkipCount += duplicate.SkipCount;
                    bestSong.PauseCount += duplicate.PauseCount;
                    bestSong.ResumeCount += duplicate.ResumeCount;
                    bestSong.SeekCount += duplicate.SeekCount;
                    bestSong.RepeatCount += duplicate.RepeatCount;
                    bestSong.TotalPlayDurationSeconds += duplicate.TotalPlayDurationSeconds;

                    // Sync play history boundaries
                    if (duplicate.LastPlayed > bestSong.LastPlayed)
                        bestSong.LastPlayed = duplicate.LastPlayed;
                    if (duplicate.FirstPlayed < bestSong.FirstPlayed && duplicate.FirstPlayed != default)
                        bestSong.FirstPlayed = duplicate.FirstPlayed;

                    // 6. Delete the duplicate song
                    realm.Remove(duplicate);
                }
            }
        });

        _logger.LogInformation("Database Self-Healing: Completed successfully. Database is now in a 100% unique state.");
    }
    private async Task HeavierBackGroundLoadings(IEnumerable<string>? folders)
    {
        try
        {
            // 1. Set up watchers immediately (this is now fast)
            //await _folderMgtService.StartWatchingConfiguredFoldersAsync();

            var redoStats = new StatsRecalculator(RealmFactory, _logger);

            await CleanDatabaseOnBootAsync();
            await redoStats.RecalculateAllStatisticsAsync();



            _logger.LogInformation("Finished calculating SearchableText.");



            //await this.FindDuplicatesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex.Message, ex);
        }
    }

    private readonly SerialDisposable _historyDisposable = new SerialDisposable();

    [RelayCommand] void Dump() => Debug.WriteLine($"VM: {InstanceId}");
    [ObservableProperty]
    public partial bool IsAppToDate { get; set; }

    private SourceList<DuplicateSetViewModel> _duplicateSource = new();


    private ReadOnlyObservableCollection<DuplicateSetViewModel> _duplicateSets;


    public ReadOnlyObservableCollection<DuplicateSetViewModel> DuplicateSets => _duplicateSets;

    [ObservableProperty]
    public partial bool IsInitialized { get; set; }

    [ObservableProperty]
    public partial bool IsTQLInitialized { get; set; }

    [ObservableProperty]
    public partial bool IsArtistInitialized { get; set; }

    [ObservableProperty]
    public partial bool IsAlbumInitialized { get; set; }

    [ObservableProperty]
    public partial bool IsAchievementNotificationVisible { get; set; }
    /// <summary>
    /// Contains all long-running, non-essential initialization tasks that can be performed in the background without
    /// blocking the UI.
    /// </summary>
    public async Task PerformBackgroundInitializationAsync()
    {
        try
        {
            //await ValidateLibraryAsync();
            _logger.LogInformation("Starting background initialization tasks...");

            // Task 1: Check for App Updates (Network I/O)
            //var appUpdateObj = await ParseStatics.CheckForAppUpdatesAsync();
            //if (appUpdateObj is not null)
            //{
            //    // When the background task completes, update UI properties on the main thread.
            //    RxSchedulers.UI.Schedule(() =>
            //    {
            //        AppUpdateObj = appUpdateObj;
            //        IsAppToDate = false;
            //        _stateService.SetCurrentLogMsg(new AppLogModel
            //        {
            //            Log = $"Update available: {appUpdateObj.title}",
            //        });
            //    });
            //}





        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "A fatal error occurred during background initialization.");
        }
    }

    public virtual void ShowAllSongsWindowActivate()
    {

    }
    [ObservableProperty]
    public partial CompleteBackupData? PickedUpBackup { get; set; }

    [RelayCommand]
    public void SearchToTQL(string? searchText)
    {
        if (string.IsNullOrEmpty(searchText))
        {
            CurrentTqlQuery = string.Empty;
            searchText = TQlStaticMethods.PresetQueries.DescAdded();
        }
        if (string.IsNullOrEmpty(searchText))
            return;

        string processedNewText = NaturalLanguageProcessor.Process(searchText);


        if ((searchText.StartsWith("and ", StringComparison.OrdinalIgnoreCase) ||
                searchText.StartsWith("with ", StringComparison.OrdinalIgnoreCase)) &&
            !string.IsNullOrWhiteSpace(searchText))
        {
            CurrentTqlQueryUI = $"{searchText} {processedNewText}";
        }
        else
        {
            if (CurrentTqlQuery == processedNewText) return;
            CurrentTqlQueryUI = processedNewText;
        }


        _searchQuerySubject.OnNext(processedNewText);

    }




    partial void OnCurrentTqlQueryChanged(string oldValue, string newValue)
    {
        CurrentPlaybackQuery = newValue;

    }


    public event EventHandler? AddNextEvent;




    private async Task HandleCommandAction(ICommandAction action)
    {
        if (action is null)
            return;

        // Use pattern matching to execute the correct logic
        switch (action)
        {
            case SavePlaylistAction spa:
                // Your actual implementation here
                Debug.WriteLine($"Action: Save playlist '{spa.Name}' with {spa.Songs.Count} songs.");
                await AddToPlaylistAsync(spa.Name, spa.Songs.ToList(), CurrentTqlQuery);
                ShowNotification($"Playlist '{spa.Name}' saved.")
                    .FireAndForget(
                        ex =>
                        {
                            _logger.LogError(ex, "Failed to show notification");
                        });
                break;

            case AddToNextAction ana:
                Debug.WriteLine($"Action: Add {ana.Songs.Count} songs to next in queue.");

                AddToNext();


                //_= ShowNotification($"Added {ana.Songs.Count} songs to the queue.");
                break;

            case AddToEndAction aea:
                Debug.WriteLine($"Action: Add {aea.Songs.Count} songs to end of queue.");
                //Application.Current.Windows[0].

                PlaybackQueueSource.AddRange(aea.Songs);
                //_= ShowNotification($"Added {aea.Songs.Count} songs to the end of the queue.");
                break;

            case DeleteAllAction daa:
                Debug.WriteLine($"Action: Delete all {daa.Songs.Count} songs in result set.");
                //_musicDataService.AddNoteToSong(daa.Songs);
                break;

            case DeleteDuplicateAction dda:
                Debug.WriteLine($"Action: Delete duplicates from {dda.Songs.Count} songs.");
                // var duplicates = _duplicateFinderService.FindDuplicates(dda.Songs);
                // await _musicDataService.DeleteSongsAsync(duplicates);
                break;

            case UnrecognizedCommandAction uca:
                TQLUserSearchErrorMessage = $"Unknown command: '{uca.CommandName}'";
                break;
            case AddToPositionAction apa:
                Debug.WriteLine($"Action: Add {apa.Songs.Count} songs to queue at position {apa.Position}.");
                int safeIndex = Math.Clamp(apa.Position, 0, PlaybackQueueSource.Count);
                PlaybackQueueSource.InsertRange(apa.Songs, safeIndex);

                //_= ShowNotification($"Added {apa.Songs.Count} songs to the queue.");
                break;

            case ViewAlbumAction vaa:
                // This requires more complex logic. You need to get the album from the search results.
                var distinctAlbums = SearchResultsHolder.Items
                    .Where(s => !string.IsNullOrEmpty(s.AlbumName))
                    .GroupBy(s => s.AlbumName)
                    .Select(g => g.Key)
                    .ToList();

                if (vaa.AlbumIndex < distinctAlbums.Count)
                {
                    var albumToView = distinctAlbums[vaa.AlbumIndex];
                    Debug.WriteLine($"Action: View album '{albumToView}'.");
                    // Now, set the search query to show only this album
                    _searchQuerySubject.OnNext(TQlStaticMethods.PresetQueries.ByAlbum(albumToView));
                }
                break;

            case ScrollToPlayingAction:
                Debug.WriteLine("Action: Scroll to currently playing song.");
                // Your UI logic to find and scroll to the CurrentPlayingSongView would go here.
                // This is often done by telling the ListView/DataGrid to scroll an item into view.
                break;

            case AddIndexedToQueueAction aia:
                // Filter the search results based on the provided indices.
                var songsToAdd = aia.SearchResults.Where((song, index) => aia.Indices.Contains(index)).ToList();

                if (songsToAdd.Count == 0)
                    break;

                Debug.WriteLine($"Action: Add {songsToAdd.Count} indexed songs to '{aia.Position}'.");

                switch (aia.Position)
                {
                    case "next":
                        PlaybackQueueSource.InsertRange(songsToAdd, nextIndexToAddIn);
                        //_= ShowNotification($"Added {songsToAdd.Count} songs to next in queue.");
                        break;
                    case "end":
                        PlaybackQueueSource.AddRange(songsToAdd);
                        //_= ShowNotification($"Added {songsToAdd.Count} songs to the end of the queue.");
                        break;
                    default:
                        // Try to parse a number for "addto" behavior.
                        if (int.TryParse(aia.Position, out int pos))
                        {
                            PlaybackQueueSource.InsertRange(songsToAdd, Math.Max(0, pos - 1));
                            //_= ShowNotification($"Added {songsToAdd.Count} songs to queue at position {pos}.");
                        }
                        else
                        {
                            TQLUserSearchErrorMessage = $"Unknown position for addall: '{aia.Position}'";
                        }
                        break;
                }
                break;

            case NoAction:
                // Command was valid but resulted in no operation (e.g., save with no name).
                // You might want to show a subtle error message.
                TQLUserSearchErrorMessage = "Command requires additional parameters.";
                break;
        }
    }

    private async Task<List<SongModelView?>?> GetOrderedSongsFromIdsAsync(IEnumerable<ObjectId> songIdsToFetch)
    {
        var ids = songIdsToFetch?.ToList() ?? new List<ObjectId>();
        if (ids.Count == 0)
            return new List<SongModelView>();


        string rql = "Id IN {" + string.Join(", ", ids.Select((_, i) => $"${i}")) + "}";


        QueryArgument[] args = ids.Select(id => (QueryArgument)id).ToArray();


        var songsFromDb = await songRepo.QueryWithRQLAsync(rql, args);


        var songMap = songsFromDb.ToDictionary(s => s.Id);
        var orderedSongs = ids
            .Select(id => songMap.TryGetValue(id, out var song) ? song.ToSongModelView() : null)
            .Where(s => s != null)

            .ToList();

        return orderedSongs;
    }






    #region app cycle 
    public async Task OnAppClosingAsync()
    {
        var realmm = RealmFactory.GetRealmInstance();
        var appModel = realmm.All<AppStateModel>().ToList();
        if (appModel is not null && appModel.Count > 0)
        {
            var appmodel = appModel[0];
            await realmm.WriteAsync(
                 () =>
                 {
                     appmodel.LastKnownQuery = CurrentTqlQuery;
                     appmodel.LastKnownPlaybackQuery = CurrentPlaybackQuery;
                     appmodel.LastKnownPlaybackQueueIndex = _currentPlayinSongIndexInPlaybackQueue;
                     appmodel.LastKnownShuffleState = IsShuffleActive;
                     appmodel.LastKnownRepeatState = (int)CurrentRepeatMode;
                     appmodel.LastKnownPosition = CurrentTrackPositionSeconds;
                     appmodel.CurrentSongId = CurrentPlayingSongView.Id.ToString();
                     //appmodel.ScrobbleToLastFM = ScrobbleToLastFM;
                     appmodel.KeepScreenOnDuringLyrics = KeepScreenOnDuringLyrics;
                 });
            realmm.Add(appmodel, true);
        }
        else
        {
            var newAppModel = new AppStateModel
            {
                LastKnownQuery = CurrentTqlQuery,
                LastKnownPlaybackQuery = CurrentPlaybackQuery,
                LastKnownPlaybackQueueIndex = _currentPlayinSongIndexInPlaybackQueue,
                LastKnownShuffleState = IsShuffleActive,
                LastKnownRepeatState = (int)CurrentRepeatMode,
                LastKnownPosition = CurrentTrackPositionSeconds,
                CurrentSongId = CurrentPlayingSongView.Id.ToString(),
                //VolumeLevelPreference = _audioService.Volume,
                IsDarkModePreference = Application.Current?.UserAppTheme == AppTheme.Dark,
                RepeatModePreference = (int)CurrentRepeatMode,

                ShuffleStatePreference = IsShuffleActive,
                IsStickToTop = IsStickToTop,
                //ScrobbleToLastFM = ScrobbleToLastFM,
                KeepScreenOnDuringLyrics = true,
                CurrentTheme = Application.Current?.UserAppTheme.ToString() ?? "Unspecified",
                CurrentLanguage = CultureInfo.CurrentCulture.TwoLetterISOLanguageName,
                CurrentCountry = RegionInfo.CurrentRegion.TwoLetterISORegionName,
            };
            await realmm.WriteAsync(
                  () =>
                  {
                      realmm.Add(newAppModel);
                  });

        }
    }

    [ObservableProperty]
    public partial AppStateModel CurrentAppState { get; set; }

    [ObservableProperty]
    public partial bool OpenMediaUIOnNotificationTap { get; set; }
    public async Task OnAppOpeningAsync()
    {
        try
        {
            var realm = RealmFactory.GetRealmInstance();
            // Use FirstOrDefault() to be safer and slightly more efficient than .ToList()
            var CurrentAppState = realm.All<AppStateModel>().FirstOrDefaultNullSafe();

            // get last dimmerevent

            //await LoadLastPlaybackSession();
            var lastAppEvent = realm.All<DimmerPlayEvent>().LastOrDefaultNullSafe();
            if (CurrentAppState != null && CurrentAppState.Id != ObjectId.Empty)
            {

                if (CurrentAppState.LastKnownPlaybackQuery is not null)
                {
                    var removeCOmmandFromLastSaved = CurrentAppState.LastKnownPlaybackQuery.Replace(">>addnext!", "");

                    removeCOmmandFromLastSaved = Regex.Replace(
                        removeCOmmandFromLastSaved,
                        @">>addto:\d+!",
                        "",
                        RegexOptions.IgnoreCase);
                    removeCOmmandFromLastSaved = Regex.Replace(
                        removeCOmmandFromLastSaved,
                        @">>addto:end!",
                        "",
                        RegexOptions.IgnoreCase);
                    CurrentTqlQuery = removeCOmmandFromLastSaved;
                    removeCOmmandFromLastSaved = Regex.Replace(
                        removeCOmmandFromLastSaved,
                        @">>addnext!",
                        "",
                        RegexOptions.IgnoreCase);
                    CurrentPlaybackQuery = removeCOmmandFromLastSaved;
                }

                _currentPlayinSongIndexInPlaybackQueue = CurrentAppState.LastKnownPlaybackQueueIndex;
                IsShuffleActive = CurrentAppState.ShuffleStatePreference;
                CurrentRepeatMode = (RepeatMode)CurrentAppState.LastKnownRepeatState;
                OpenMediaUIOnNotificationTap = CurrentAppState.OpenMediaUIOnNotificationTap;
                CurrentTrackPositionSeconds = CurrentAppState.LastKnownPosition;
                DeviceVolumeLevel = CurrentAppState.VolumeLevelPreference;
                IsDarkModeOn = CurrentAppState.IsDarkModePreference;
                //ScrobbleToLastFM = appModel.ScrobbleToLastFM;
                KeepScreenOnDuringLyrics = CurrentAppState.KeepScreenOnDuringLyrics;
                // --- REPLACED: Logic to load the last played song ---
                if (!string.IsNullOrEmpty(CurrentAppState.CurrentSongId) &&
                    ObjectId.TryParse(CurrentAppState.CurrentSongId, out var songId))
                {
                    SongModel? songModel = new();
                    if (songId == ObjectId.Empty)
                    {

                        songModel = realm.All<DimmerPlayEvent>().LastOrDefaultNullSafe()?.SongsLinkingToThisEvent.FirstOrDefaultNullSafe();
                    }

                    if (songModel != null && !string.IsNullOrEmpty(songModel.TitleDurationKey))
                    {

                        CurrentPlayingSongView = songModel.ToSongModelView()!;
                    }
                    else
                    {
                        // Step 3: Handle the case where the song was deleted since the last session.
                        _logger.LogWarning(
                            "Last played song with ID {SongId} not found in the database. It may have been deleted.",
                            songId);

                    }
                }
                else
                {
                    // Handles cases where no song was playing, or the ID was invalid.
                    CurrentPlayingSongView = new();
                }



            }
            else
            {
                var newAppModel = new AppStateModel
                {
                    Id = ObjectId.GenerateNewId(),
                    LastKnownQuery = CurrentTqlQuery,
                    LastKnownPlaybackQuery = CurrentPlaybackQuery,
                    LastKnownPlaybackQueueIndex = _currentPlayinSongIndexInPlaybackQueue,
                    LastKnownShuffleState = IsShuffleActive,
                    LastKnownRepeatState = (int)CurrentRepeatMode,
                    LastKnownPosition = CurrentTrackPositionSeconds,
                    CurrentSongId = CurrentPlayingSongView.Id.ToString(),
                    VolumeLevelPreference = 1,
                    IsDarkModePreference = Application.Current?.UserAppTheme == AppTheme.Dark,
                    RepeatModePreference = (int)CurrentRepeatMode,
                    ShuffleStatePreference = IsShuffleActive,
                    IsStickToTop = IsStickToTop,
                    ScrobbleToLastFM = true,
                    CurrentTheme = Application.Current?.UserAppTheme.ToString() ?? "Unspecified",
                    CurrentLanguage = CultureInfo.CurrentCulture.TwoLetterISOLanguageName,
                    CurrentCountry = RegionInfo.CurrentRegion.TwoLetterISORegionName,
                };

                await realm.WriteAsync(() =>
                 {
                     realm.Add(newAppModel);
                 });

                if (lastAppEvent is not null)
                {
                    var lastSong = lastAppEvent.SongsLinkingToThisEvent.ToList().FirstOrDefault();
                    if (lastSong != null)
                    {
                        try
                        {
                            SongModelView safeSongView = lastSong.ToSongModelView()!;
                            RxSchedulers.UI.ScheduleTo(() =>
                            {

                                CurrentPlayingSongView = safeSongView;

                            });
                        }
                        catch (Exception ex)
                        {

                            Debug.WriteLine(ex.Message);
                        }


                    }
                    else
                    {
                    }
                    RxSchedulers.UI.ScheduleTo(() =>
                    {

                        IsDarkModeOn = Application.Current?.PlatformAppTheme == AppTheme.Dark;

                    });
                }

            }
        }

        catch (Exception ex)
        {
            Debug.WriteLine(ex.Message);
        }
    }

    //called to trigger toggling
    public virtual void ToggleDimmerTheme()
    {

    }



    public virtual CurrentAppTheme GetCurrentAppTheme()
    {
        return CurrentTheme;
    }
    [ObservableProperty]
    public partial CurrentAppTheme CurrentTheme { get; set; }
    [RelayCommand]
    public void ToggleAppTheme()
    {



        //save to db for next boot
        using var realm = RealmFactory.GetRealmInstance();
        realm.Write(
            () =>
            {
                var setting = realm.All<AppStateModel>().LastOrDefaultNullSafe();

                if (setting != null)
                {
                    setting.IsDarkModePreference = CurrentTheme == CurrentAppTheme.Dark;
                    setting.AppTheme = (int)CurrentTheme;
                }
                else
                {
                    setting = new AppStateModel
                    {
                        IsDarkModePreference = Application.Current?.UserAppTheme == AppTheme.Dark
                    };
                }

                realm.Add(setting);

            });
        IsDarkModeOn = Application.Current?.UserAppTheme == AppTheme.Dark;
    }


    private async Task ShowNotification(string v) { await Shell.Current.DisplayAlertAsync("Notification", v, "OK"); }
    #endregion



    [RelayCommand]
    private async Task LoadLastPlaybackSession()
    {
        var existingPlaylist = _playlistRepo.FirstOrDefaultWithRQL("PlaylistName == $0", LastSessionPlaylistName);
        if (existingPlaylist?.SongsIdsInPlaylist == null)
        {
            _logger.LogInformation("No previous playback session found.");
            return;
        }

        var restoredQueue = await GetOrderedSongsFromIdsAsync(existingPlaylist.SongsIdsInPlaylist);
        if (restoredQueue?.Count == 0)
        {
            _logger.LogWarning(
                "Previous playback session playlist was found but its songs could not be located in the database.");
            return;
        }

        PlaybackQueueSource.Edit(
            updater =>
            {
                updater.Clear();
                updater.AddRange(restoredQueue);
            });

        CurrentPlaybackQuery = existingPlaylist.QueryText;


    }

    [RelayCommand]
    public async Task PlayPlaylist(PlaylistModelView? playlist)
    {
        if (playlist?.SongsIdsInPlaylist == null || !playlist.SongsIdsInPlaylist.Any())
        {
            _logger.LogWarning("PlayPlaylist called with a null or empty playlist.");
            return;
        }

        var songsInPlaylist = await GetOrderedSongsFromIdsAsync(playlist.SongsIdsInPlaylist);
        if (songsInPlaylist?.Count == 0)
        {
            _logger.LogWarning("Could not find any songs in the database for the selected playlist.");
            return;
        }

        var contextQuery = $"playlist:\"{playlist.PlaylistName}\"";
        await StartNewPlaybackQueue(songsInPlaylist, 0, contextQuery);
    }

    public ObservableCollection<PlaybackRule> Rules { get; } = new();

    //public RuleBasedPlaybackManager PlaybackManager { get; }

    #region private fields

    public SourceList<SongModelView> SearchResultsHolder { get; } = new();
    public ReadOnlyObservableCollection<SongModelView> SearchResults { get; }
    private readonly ObservableCollectionExtended<SongModelView> _searchResultsInternal = new();
    private ReadOnlyObservableCollection<DimmerPlayEventView> _dimmerEventsCollection;

    public ReadOnlyObservableCollection<DimmerPlayEventView> DimmerEventsCollection => _dimmerEventsCollection;
    private ReadOnlyObservableCollection<ArtistModelView> _artistCollection;

    public ReadOnlyObservableCollection<ArtistModelView> ArtistsCollection => _artistCollection;

    private ReadOnlyObservableCollection<AlbumModelView> _albumsCollection;

    public ReadOnlyObservableCollection<PlaylistModelView> PlaylistsCollection => _playlistsCollection;

    private ReadOnlyObservableCollection<PlaylistModelView> _playlistsCollection;

    public ReadOnlyObservableCollection<AlbumModelView> AlbumsCollection => _albumsCollection;
    private readonly CommandEvaluator commandEvaluator = new();
    #endregion

    #region private and protected fields
    protected CompositeDisposable CompositeDisposables { get; } = new CompositeDisposable();

    private ICoverArtService _coverArtService;

    private readonly MusicDataService _musicDataService;
    private IAppInitializerService appInitializerService;
    private IHoarderService _hoarderService;
    public IDimmerStateService StateService => _stateService;
    protected IDimmerStateService _stateService;
    public SubscriptionManager SubsManager => _subsMgr;
    protected SubscriptionManager _subsMgr;
    protected IFolderMgtService _folderMgtService;
    private IRepository<SongModel> songRepo;
    private IRepository<ArtistModel> artistRepo;
    private IRepository<PlaylistModel> _playlistRepo;
    private IRepository<AlbumModel> albumRepo;

    private IRepository<GenreModel> genreRepo;
    private IRepository<DimmerPlayEvent> dimmerPlayEventRepo;
    public LyricsMgtFlow _lyricsMgtFlow;
    private MusicRelationshipService musicRelationshipService;
    private MusicArtistryService musicArtistryService;
    private MusicStatsService musicStatsService;
    protected ILogger<BaseViewModel> _logger;
    private IDimmerAudioService _audioService;
    public IDimmerAudioService AudioService => _audioService;
    private ILibraryScannerService libScannerService;

    // Cancellation token for background cover art caching to prevent memory issues on Android
    private CancellationTokenSource? _backgroundCachingCts;



    #endregion


    /// <summary>
    /// Sanitizes the play events in the database by removing duplicate "skipped" events that were logged erroneously
    /// within a short time frame for the same song.
    /// </summary>
    /// <returns>A Task representing the asynchronous operation.</returns>
    public async Task SanitizeSkippedEventsAsync()
    {
        _logger.LogInformation("Starting sanitization of skipped play events...");

        try
        {
            var _realm = RealmFactory.GetRealmInstance();


            var allSkippedEvents =
                _realm.All<DimmerPlayEvent>().Where(e => e.PlayType == 5).ToList();

            if (allSkippedEvents is null || allSkippedEvents.Count == 0)
            {
                _logger.LogInformation("No skipped events found to sanitize.");
                return;
            }


            var skippedEventsBySong = allSkippedEvents
                .Where(e => e.SongId.HasValue)
                .GroupBy(e => e.SongId.Value)
                .ToDictionary(g => g.Key, g => g.OrderBy(e => e.DatePlayed).ToList());

            var eventsToRemove = new List<DimmerPlayEvent>();


            foreach (var songGroup in skippedEventsBySong.Values)
            {
                for (int i = 0; i < songGroup.Count - 1; i++)
                {
                    var currentEvent = songGroup[i];
                    var nextEvent = songGroup[i + 1];


                    if ((nextEvent.DatePlayed - currentEvent.DatePlayed).TotalMinutes < 5)
                    {
                        eventsToRemove.Add(nextEvent);
                    }
                }
            }


            if (eventsToRemove.Count != 0)
            {
                _logger.LogInformation("Found {Count} duplicate skipped events to remove.", eventsToRemove.Count);
                await _realm.WriteAsync(
                    () =>
                    {
                        foreach (var eventToRemove in eventsToRemove)
                        {
                            _realm.Remove(eventToRemove);
                        }
                    });
                _logger.LogInformation("Successfully removed duplicate skipped events.");
            }
            else
            {
                _logger.LogInformation("No duplicate skipped events found to remove.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred during the sanitization of skipped events.");
        }
    }


    private ParseClient ParseClientInstance => ParseClient.Instance;

    public string MyDeviceId { get; set; }


    [RelayCommand]
    public async Task OpenFileInOtherApp(SongModelView? songToView)
    {
        if (songToView is null || string.IsNullOrEmpty(songToView.FilePath))
        {
            await Shell.Current.DisplayAlertAsync("Error", "No song selected or file path is empty.", "OK");
            return;
        }
        try
        {
            var fileUri = new Uri(songToView.FilePath);
            if (fileUri.IsFile)
            {
                await Launcher.Default.OpenAsync(fileUri);
            }
            else
            {
                await Shell.Current.DisplayAlertAsync("Error", "The selected song's file path is not valid.", "OK");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to open file in folder for song: {SongTitle}", songToView.Title);
            await Shell.Current
                .DisplayAlertAsync("Error", "Failed to open file in folder. Please check the file path.", "OK");
        }
    }

    private string LoadOrGenerateDeviceId()
    {
        return DeviceInfo.Name +
            "-" +
            DeviceInfo.Manufacturer +
            "-" +
            DeviceInfo.Model +
            "-" +
            DeviceInfo.VersionString +
            "-" +
            DeviceInfo.Platform.ToString() +
            "-" +
            DeviceInfo.Idiom.ToString() +
            "-" +
            CurrentAppVersion +
            "-" +
            CurrentAppStage +
            "-" +
            DeviceInfo.DeviceType.ToString();
    }


    public ObservableCollection<IQueryComponentViewModel> UIQueryComponents { get; } = new();


    [RelayCommand]
    public void SmolHold() { SearchToTQL("Len:<=2:00"); }

    [RelayCommand]
    public void Randomize() { SearchToTQL("random"); }

    private int _currentPlayinSongIndexInPlaybackQueue = -1;
    [RelayCommand]
    public void BigHold() { SearchToTQL("Len:<=3:00"); }

    [RelayCommand]
    public void ResetSearch()
    {
        _searchQuerySubject.OnNext("random");
        CurrentTqlQuery = "random";
    }

    private SourceList<DimmerPlayEventView> _playEventSource = new();
    private readonly CompositeDisposable _disposables = new();


    public ILyricsMetadataService LyricsMetadataService => _lyricsMetadataService;
    private ILyricsMetadataService _lyricsMetadataService;


    public readonly SourceList<SongModelView> PlaybackQueueSource = new();
    private ReadOnlyObservableCollection<SongModelView> _playbackQueue;

    public ReadOnlyObservableCollection<SongModelView> PlaybackQueue => _playbackQueue;

    [ObservableProperty]
    public partial ObservableCollection<LyricPhraseModelView>? AllLines { get; set; }

    [ObservableProperty]
    public partial LyricPhraseModelView? PreviousLine { get; set; }

    [ObservableProperty]
    public partial LyricPhraseModelView? CurrentLine { get; set; }

    [ObservableProperty]
    public partial bool IsNowPlayingQueueExpanded { get; set; }

    [ObservableProperty]
    public partial double? ProgressOpacity { get; set; } = 0.6;

    [ObservableProperty]
    public partial LyricPhraseModelView? NextLine { get; set; }


    [ObservableProperty]
    public partial ObservableCollection<PlaylistModelView> AllPlaylists { get; set; } = new();


    [ObservableProperty]
    public partial CollectionStatsSummary? SummaryStatsForAllSongs { get; set; }

    [ObservableProperty] public partial int? CurrentTotalSongsOnDisplay { get; set; }

    [ObservableProperty] public partial int CurrentSortOrderInt { get; set; }

    [ObservableProperty] public partial string? CurrentSortProperty { get; set; } = "Title";

    [ObservableProperty] public partial SortOrder CurrentSortOrder { get; set; } = SortOrder.Asc;

    [ObservableProperty] public partial ObservableCollection<AudioOutputDevice>? AvailableDevices { get; set; }
    [ObservableProperty] public partial ObservableCollection<string>? ActionNames { get; set; }
    [ObservableProperty]
    public partial ObservableCollection<SongAct>? SongActionNames { get; set; } = new()
    {
        new SongAct() {Name="Action1"},
        new SongAct() {Name="Action2"},
        new SongAct() {Name="Action3"},
        new SongAct() {Name="Action4"},

    };


    public class SongAct
    {
        public string? Name { get; set; }
    }
    #region audio device management

    [ObservableProperty] public partial AudioOutputDevice? SelectedAudioDevice { get; set; }
    partial void OnSelectedAudioDeviceChanged(AudioOutputDevice? oldValue, AudioOutputDevice? newValue)
    {
        if (newValue is not null)
        {

            _audioService.SetPreferredOutputDevice(newValue);
        }
    }
    [ObservableProperty] public partial string? SelectedSortingMode { get; set; }

    [ObservableProperty] public partial bool IsAscending { get; set; }



    [ObservableProperty]
    public partial bool IsDimmerPlaying { get; set; }

    partial void OnIsDimmerPlayingChanged(bool oldValue, bool newValue)
    {
        UpdateDimmerPlayingState();
    }
    public virtual void UpdateDimmerPlayingState()
    {
        // This method can be overridden in platform-specific ViewModels to trigger UI updates when playback state changes.
    }
    [ObservableProperty]
    public partial bool IsTqlBusy { get; set; }

    partial void OnIsTqlBusyChanged(bool oldValue, bool newValue)
    {
        if (newValue)
        {
            //Debugger.Break();
        }
    }


    [ObservableProperty]
    public partial bool IsShuffleActive { get; set; }

    [ObservableProperty]
    public partial RepeatMode CurrentRepeatMode { get; set; }

    [ObservableProperty]
    public partial double CurrentTrackPositionSeconds { get; set; }

    [ObservableProperty]
    public partial string CurrentTrackPositionSecondsTxt { get; set; }

    [ObservableProperty]
    public partial double SliderPosition { get; set; }

    partial void OnCurrentTrackPositionSecondsChanged(double oldValue, double newValue)
    {
        // a
    }

    [ObservableProperty]
    public partial double CurrentTrackDurationSeconds { get; set; } = 1;

    [ObservableProperty]
    public partial double CurrentTrackPositionPercentage { get; set; }

    [ObservableProperty]
    public partial double CurrentTrackPositionOverOne { get; set; }

    [ObservableProperty]
    public partial double DeviceVolumeLevel { get; set; }

    partial void OnDeviceVolumeLevelChanged(double oldValue, double newValue)
    {
        double newVolume = Math.Clamp(newValue, 0.0, 1.0);
        _logger.LogDebug("AudioEngine: UI Requesting SetVolume to {Volume}", newVolume);

        _audioService.Volume = newVolume;
    }

    [ObservableProperty]
    public partial string AppTitle { get; set; } = "Dimmer";

    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    [ObservableProperty]
    public partial bool IsVisualizerEnabled { get; set; }
    partial void OnIsVisualizerEnabledChanged(bool value)
    {
        if (value) _audioService.StartVisualizer();
        else _audioService.StopVisualizer();
    }

    [ObservableProperty]
    public partial string LeftVuDb { get; set; } = "-60.0 dB";

    [ObservableProperty]
    public partial double LeftVuLevel { get; set; } = 0.0;




    [ObservableProperty]
    public partial double RightVuLevel { get; set; } = 0.0;

    [ObservableProperty]
    public partial string RightVuDb { get; set; } = "-60.0 dB";
    [RelayCommand]
    private void ToggleMute()
    {
        IsMuted = !IsMuted;
        _audioService.MuteDevice(IsMuted);
    }

    CancellationTokenSource? _folderPickCTS;
    [ObservableProperty]
    public partial string? SelectedAmbienceName { get; set; }
    [RelayCommand]
    private async Task PickAmbienceFile()
    {
        try
        {
            // Define audio file types
            var customFileType = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
        {
            { DevicePlatform.iOS, new[] { "public.audio" } },
            { DevicePlatform.Android, new[] { "audio/*" } },
            { DevicePlatform.WinUI, new[] { ".mp3", ".wav", ".flac", ".ogg" } }
        });

            var result = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Select Ambience Audio File",
                FileTypes = customFileType
            });

            if (result != null)
            {
                SelectedAmbienceName = result.FileName;

                // Send the file to the audio engine
                await _audioService.InitializeAmbienceAsync(result.FullPath);

                // Auto-enable it so the user hears it immediately
                IsAmbienceEnabled = true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to pick ambience file: {ex.Message}");
        }
    }
    [RelayCommand]
    private async Task ExportRemix()
    {
        await _folderPickCTS?.CancelAsync();
        _folderPickCTS ??= new();

        // Pick the folder where they want to save it
        var pathToExport = await FolderPicker.Default.PickAsync(_folderPickCTS.Token);

        if (pathToExport != null && pathToExport.IsSuccessful)
        {

            string fileName = $"Dimmer_Remix_{DateTime.Now:yyyyMMdd_HHmmss}.wav";
            string fullFilePath = Path.Combine(pathToExport.Folder.Path, fileName);

            _logger.LogInformation("Exporting mix to: {Path}", fullFilePath);

            // Start streaming the master bus to disk
            _audioService.ExportRemixToDisk(fullFilePath);

            // TODO: Show a Toast/Snackbar saying "Recording Started..."
        }
    }

    [RelayCommand]
    private void StopExportingRemix()
    {
        _audioService.StopExport();
        // TODO: Show a Toast/Snackbar saying "Remix Saved successfully!"
    }

    [ObservableProperty]
    public partial double CrossfadeBalance { get; set; } = 0.5;
    partial void OnCrossfadeBalanceChanged(double value)
    => _audioService.SetDjCrossFade(value);
    public static string CurrentAppVersion = "2.0.5";
    public static string CurrentAppStage = "Beta";

    [ObservableProperty]
    public partial Syncfusion.Maui.Toolkit.Chips.SfChip SelectedPlaybackModeChip { get; set; }

    partial void OnSelectedPlaybackModeChipChanged(Syncfusion.Maui.Toolkit.Chips.SfChip oldValue, Syncfusion.Maui.Toolkit.Chips.SfChip newValue)
    {

        //switch ()
        //{
        //    case ""
        //    default:
        //        break;
        //}
    }
    [ObservableProperty]
    public partial int SelectedPlaybackModeIndex { get; set; }

    [ObservableProperty]
    public partial double CurrentSpeed { get; set; } = 1;

    [ObservableProperty]
    public partial double CurrentPitch { get; set; } = 0;


    partial void OnSelectedPlaybackModeIndexChanged(int value)
    {

        _audioService.SetPlaybackMode((PlaybackModeEnum)value);
    }
    [RelayCommand]
    public void SetPlayBackFromEnum(PlaybackModeEnum selectedMode)
    {

        _audioService.SetPlaybackMode(selectedMode);
    }
    [RelayCommand]
    private void SetLoopPointA()
    {
        _audioService.SetLoopPointA();
    }
    [RelayCommand]
    private void SetLoopPointB()
    {

        _audioService.SetLoopPointB();
    }
    [RelayCommand]
    private void ClearAbLoop()
    {

        _audioService.ClearAbLoop();
    }
    [RelayCommand]
    private void ResetPitchAndSpeed()
    {

        _audioService.SetPlaybackMode(PlaybackModeEnum.Normal);
    }

    [ObservableProperty]
    public partial bool IsSmartMasterEnabled { get; set; }
    partial void OnIsSmartMasterEnabledChanged(bool value)
    {
        _audioService.EnableSmartMaster(value);

    }
    partial void OnEqBand0Changed(double value) => _audioService.ChangeEqBand(0, (float)value);
    partial void OnEqBand1Changed(double value) => _audioService.ChangeEqBand(1, (float)value);
    partial void OnEqBand2Changed(double value) => _audioService.ChangeEqBand(2, (float)value);
    partial void OnEqBand3Changed(double value) => _audioService.ChangeEqBand(3, (float)value);
    partial void OnEqBand4Changed(double value) => _audioService.ChangeEqBand(4, (float)value);
    partial void OnEqBand5Changed(double value) => _audioService.ChangeEqBand(5, (float)value);
    partial void OnEqBand6Changed(double value) => _audioService.ChangeEqBand(6, (float)value);
    partial void OnEqBand7Changed(double value) => _audioService.ChangeEqBand(7, (float)value);
    partial void OnEqBand8Changed(double value) => _audioService.ChangeEqBand(8, (float)value);
    partial void OnEqBand9Changed(double value) => _audioService.ChangeEqBand(9, (float)value);
    [ObservableProperty] public partial double EqBand0 { get; set; }
    [ObservableProperty] public partial double EqBand1 { get; set; }
    [ObservableProperty] public partial double EqBand2 { get; set; }
    [ObservableProperty] public partial double EqBand3 { get; set; }
    [ObservableProperty] public partial double EqBand4 { get; set; }
    [ObservableProperty] public partial double EqBand5 { get; set; }
    [ObservableProperty] public partial double EqBand6 { get; set; }
    [ObservableProperty] public partial double EqBand7 { get; set; }
    [ObservableProperty] public partial double EqBand8 { get; set; }
    [ObservableProperty] public partial double EqBand9 { get; set; }
    [ObservableProperty] public partial CompressorPreset CurrentCompressorPreset { get; set; }


    [ObservableProperty]
    public partial bool ShowAdvancedEq { get; set; }
    partial void OnShowAdvancedEqChanged(bool value)
    {
        OnPropertyChanged(nameof(VisibleEqBands));
    }
    public ObservableCollection<EqBandViewModel> AllEqBands { get; } = new();
    public IEnumerable<EqBandViewModel> VisibleEqBands =>
    ShowAdvancedEq ? AllEqBands : AllEqBands.Where(b => b.IsBasic);
    private void InitializeEqBands()
    {
        // A standard 30-band ISO frequency list
        string[] freqs = {
        "25", "31", "40", "50", "63", "80", "100", "125", "160", "200",
        "250", "315", "400", "500", "630", "800", "1k", "1.25k", "1.6k", "2k",
        "2.5k", "3.15k", "4k", "5k", "6.3k", "8k", "10k", "12.5k", "16k", "20k"
    };

        // The indexes of the 10 "Basic" bands (approximate 10-band ISO spacing)
        int[] basicIndexes = { 1, 4, 7, 10, 13, 16, 19, 22, 25, 28 };

        for (int i = 0; i < 30; i++)
        {
            bool isBasic = basicIndexes.Contains(i);
            AllEqBands.Add(new EqBandViewModel(i, freqs[i], isBasic, (index, gain) =>
            {
                _audioService.ChangeEqBand(index, (float)gain);
            }));
        }
    }
    [RelayCommand]
    public void ChangeCompressorEffect(CompressorPreset selectedPreset)
    {
        _audioService.EnableCompressor(true, selectedPreset);
    }

    [ObservableProperty]
    public partial bool IsCompressorEnabled { get; set; }

    partial void OnIsCompressorEnabledChanged(bool value)
    {
        _audioService.EnableCompressor(value);
    }

    [ObservableProperty]
    public partial bool IsAmbienceEnabled { get; set; }

    [ObservableProperty]
    public partial double AmbienceVolume { get; set; }
    partial void OnAmbienceVolumeChanged(double value)
    => _audioService.AmbienceVolume = value;
    partial void OnIsAmbienceEnabledChanged(bool value)
    {
        _audioService.ToggleAmbience(value);
    }


    [ObservableProperty]
    public partial bool IsEqEnabled { get; set; }
    partial void OnIsEqEnabledChanged(bool value)
    {
        _audioService.EnableEqualizer(value);
    }
    [RelayCommand]
    public async Task LoadAllAudioDevices()
    {
        var devices = await _audioService.GetAllAudioDevicesAsync();
        AvailableDevices = new ObservableCollection<AudioOutputDevice>(devices);
        //SelectedAudioDevice = AudioDevices.FirstOrDefault(d => d.IsSource) ?? AudioDevices.FirstOrDefault();
        //if (SelectedAudioDevice != null)
        //{
        //    _audioService.SetPreferredOutputDevice(SelectedAudioDevice);
        //}
    }

    [RelayCommand]
    public void GetCurrentAudioDevice()
    {
        var currentDevice = _audioService.GetCurrentAudioOutputDevice();
        SelectedAudioDevice = currentDevice;
    }
    [RelayCommand]
    public async Task SetPreferredAudioDevice(AudioOutputDevice device)
    {
        if (device == null)
            return;
        _audioService.SetPreferredOutputDevice(device);
        SelectedAudioDevice = device;
        await LoadAllAudioDevices();
    }
    #endregion

    [ObservableProperty]
    public partial SongModelView CurrentPlayingSongView { get; set; }



    [ObservableProperty]
    public partial SongModelView? NextSongInCarousel { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<SongModelView> CarouselItems { get; set; } = new();

    [ObservableProperty]
    public partial SongModelView EditableSongView { get; set; }

    [ObservableProperty]
    public partial string? CurrentNoteToSave { get; set; }



    private IDialogueService _dialogueService;



    [RelayCommand]
    private void LogoutFromLastfm() { lastfmService.Logout(); }






    [ObservableProperty]
    public partial bool IsMainViewVisible { get; set; } = true;

    [ObservableProperty]
    public partial CurrentPage CurrentPageEnum { get; set; }

    partial void OnCurrentPageEnumChanged(CurrentPage oldValue, CurrentPage newValue)
    {
        OnCurrentPageChanged();
    }

    public virtual void OnCurrentPageChanged()
    {

    }

    [ObservableProperty]
    public partial Page? CurrentMAUIPage { get; set; }
    partial void OnCurrentMAUIPageChanged(Page? oldValue, Page? newValue)
    {
        if (newValue is not null)
        {
            newValue.BindingContext = this;
        }
    }

    [ObservableProperty]
    public partial SongModelView? SelectedSong { get; set; }

    [ObservableProperty]
    public partial bool IsSearchingOnLastFM { get; set; }

    [ObservableProperty]
    public partial Hqub.Lastfm.Entities.Track? InfoFromLastFM { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<LyricPhraseModelView>? SelectedSongLyricsObsCol { get; set; }

    async partial void OnSelectedSongChanging(SongModelView? oldValue, SongModelView? newValue)
    {
        if (newValue is not null)
        {
            var realm = RealmFactory.GetRealmInstance();
            var songInDb = realm.Find<SongModel>(newValue.Id);
            if (songInDb is not null)
            {

                if (!string.IsNullOrEmpty(songInDb.SyncLyrics))
                {
                    SelectedSongLyricsObsCol = LyricsMgtFlow.GetListLyricsCol(songInDb.SyncLyrics).ToObservableCollection();
                }
                else if (SelectedSongLyricsObsCol?.Count >= 1)
                {
                    SelectedSongLyricsObsCol?.Clear();
                }
                if (!songInDb.PlayHistory.Any())
                {
                    newValue.PlayEvents = new();
                    return;
                }



            }
        }
    }

    async partial void OnSelectedSongChanged(SongModelView? oldValue, SongModelView? newValue)
    {

        if (newValue is not null)
        {
            SelectedSecondDominantColor = await ImageFilterUtils.GetDominantMauiColorAsync(newValue.CoverImagePath);

            if (SelectedSecondDominantColor is not null)
                NotifySelectedSecondDomColorChange(SelectedSecondDominantColor.Red, SelectedSecondDominantColor.Green, SelectedSecondDominantColor.Blue, SelectedSecondDominantColor.Alpha);
        }

    }

    public virtual void NotifySelectedSecondDomColorChange(float red, float green, float blue, float alpha)
    {

    }
    [ObservableProperty]
    public partial Color? SelectedSecondDominantColor { get; set; }

    [ObservableProperty]
    public partial byte[]? SelectedSecondSongCoverBytes { get; set; } = Array.Empty<byte>();

    /// <summary>
    /// Updates a single song's artist. It intelligently handles whether the new artist already exists or needs to be
    /// created in the database.
    /// </summary>
    /// <param name="songToUpdate">The Song View Model from the UI.</param>
    /// <param name="newArtistName">The desired name of the new artist.</param>


    public async Task UpdateSongArtist(SongModelView songToUpdate, string newArtistName)
    {
        if (songToUpdate == null || string.IsNullOrWhiteSpace(newArtistName))
            return;

        // Let's assume the user can enter multiple artists separated by a semicolon
        var artistNames = newArtistName.Split(';', StringSplitOptions.RemoveEmptyEntries);

        await _musicDataService.UpdateSongArtists(songToUpdate.Id, artistNames);

        // Now, update the local ViewModel for immediate UI feedback
        songToUpdate.ArtistName = string.Join(" | ", artistNames);
    }

    public async Task UpdateSongNoteWithGivenNoteModelView(SongModelView songModelView, UserNoteModelView uNote)
    {
        var realm = RealmFactory.GetRealmInstance();
        var dbSong = realm.Find<SongModel>(songModelView.Id);
        if (dbSong == null)
            return;
        var specificNoteById = dbSong.UserNotes.FirstOrDefault(x => x.Id == uNote.Id);
        if (specificNoteById == null)
            return;
        await realm.WriteAsync(
            () =>
            {
                specificNoteById.UserMessageText = uNote.UserMessageText;
            });
    }

    public async Task RemoveSongNoteById(SongModelView song, UserNoteModelView uNote)
    {
        var realm = RealmFactory.GetRealmInstance();
        var dbSong = realm.Find<SongModel>(song.Id);
        if (dbSong == null)
            return;
        var specificNoteById = dbSong.UserNotes.FirstOrDefault(x => x.Id == uNote.Id);
        if (specificNoteById == null)
            return;
        await realm.WriteAsync(
            () =>
            {
                realm.Remove(specificNoteById);
            });

    }


    public async Task SaveUserNoteToSong(SongModelView songObject, string uNote)
    {

        try
        {
            var addedNote = await _musicDataService.AddNoteToSong(songObject.Id, uNote);

            if (addedNote != null)
            {
                RxSchedulers.UI.ScheduleTo(() =>
                {
                    songObject.UserNoteAggregatedCol ??= new();
                    songObject.UserNoteAggregatedCol.Add(new
                                        UserNoteModelView()
                    { UserMessageText = uNote });
                });

                _logger.LogInformation("Successfully added user note for song: {SongTitle}", songObject.Title);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save user note for song {SongId}", songObject.Id);
        }
    }

    [RelayCommand]
    public async Task PickSongImageFromFolderAsync()
    {
        var result = await FilePicker.Default
            .PickAsync(
                new PickOptions { PickerTitle = "Select an image for the song", FileTypes = FilePickerFileType.Images, });
        if (result is null)
        {
            _logger.LogWarning("No image file was selected.");
            return;
        }
        var file = result.FullPath;
        if (string.IsNullOrEmpty(file))
        {
            _logger.LogWarning("Selected file path is empty.");
            return;
        }


        if (SelectedSong is null)
        {
            _logger.LogWarning("No song is currently selected to update the image.");
            return;
        }
        try
        {
            SelectedSong.CoverImagePath = file;

            var realm = RealmFactory.GetRealmInstance();
            await realm.WriteAsync(
                () =>
                {
                    var existingSong = realm.Find<SongModel>(SelectedSong.Id);
                    if (existingSong is null)
                    {
                        _logger.LogWarning(
                            "Selected song with ID {SongId} not found in Realm database.",
                            SelectedSong.Id);
                        return;
                    }

                    existingSong.CoverImagePath = file;


                    realm.Add(existingSong, update: true);
                });
            _logger.LogInformation("Successfully updated cover image for song '{Title}'", SelectedSong.Title);

        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update cover image for song '{Title}'", SelectedSong?.Title);
        }
    }

    [ObservableProperty]

    public partial bool IsSearching { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<LrcLibSearchResult>? AllLyricsResultsLrcLib { get; set; }

    [ObservableProperty]
    public partial SongModelView SelectedSongOnPage { get; set; }


    [ObservableProperty]
    public partial bool IsLoadingSongs { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingDashoard { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingArtistDashoard { get; set; }

    [ObservableProperty]
    public partial int SettingsPageIndex { get; set; } = 0;

    [ObservableProperty]
    public partial int ShellTabIndex { get; set; } = 0;

    async partial void OnShellTabIndexChanged(int oldValue, int newValue)
    {
        switch (newValue)
        {
            case 0:

                break;

            case 1:
                await LoadAllAudioDevices();

                break;
            default:
                break;
        }
    }


    [ObservableProperty]
    public partial ObservableCollection<string> FolderPaths { get; set; } = new();
    partial void OnFolderPathsChanged(ObservableCollection<string> oldValue, ObservableCollection<string> newValue)
    {

    }

    [ObservableProperty]
    public partial AchievementRule UnlockedAch { get; set; }

    [ObservableProperty]
    public partial string AchievementSecondMessage { get; set; }
    public BaseAppFlow BaseAppFlow;





    #region public partials
    [ObservableProperty]
    public partial UserModelView CurrentUserLocal { get; set; }

    [ObservableProperty]
    public partial string? LatestScanningLog { get; set; }

    [ObservableProperty]
    public partial AppLogEntryView? LatestAppLog { get; set; }


    [ObservableProperty]
    public partial bool IsStickToTop { get; set; }

    [ObservableProperty]
    public partial bool IsConnected { get; set; }


    [ObservableProperty] public partial AlbumModelView? SelectedAlbum { get; private set; }

    [ObservableProperty] public partial ObservableCollection<ArtistModelView>? SelectedAlbumArtists { get; set; }

    [ObservableProperty] public partial ArtistModelView? SelectedArtist { get; private set; }

    [ObservableProperty] public partial PlaylistModelView? SelectedPlaylist { get; set; }

    [ObservableProperty] public partial ObservableCollection<PlaylistModelView>? AllPlaylistsFromDBView { get; set; }

    [ObservableProperty] public partial ObservableCollection<ArtistModelView>? SelectedSongArtists { get; set; }

    [ObservableProperty] public partial ObservableCollection<SongModelView>? SelectedArtistAlbums { get; set; }

    [ObservableProperty] public partial CollectionStatsSummary? ArtistCurrentColStats { get; private set; }

    [ObservableProperty] public partial CollectionStatsSummary? AlbumCurrentColStats { get; private set; }
    #endregion


    public string QueryBeforePlay { get; private set; }

    public IRealmFactory RealmFactory;


    [ObservableProperty]
    public partial int MaxDeviceVolumeLevel { get; set; }








    [ObservableProperty]
    public partial ObservableCollection<string> SortByFieldNameCollection { get; set; } = new() { "None", "Title", "Artist Name", "Album Name", "Genre Name", "Duration", "Dims", "Last Played", "Last Added" };

    [ObservableProperty]
    public partial ObservableCollection<string> SortByDirectionCollection { get; set; } = new() { "None", "Asc", "Desc" };



    [ObservableProperty]
    public partial string CurrentCoverImagePath { get; set; }

    public virtual async Task UpdateSongSpecificUi(SongModelView? song)
    {
        try
        {
            if (song is null)
            {
                CurrentTrackDurationSeconds = 1;
                CurrentPlayingSongView?.IsCurrentPlayingHighlight = false;
                return;
            }

            AppTitle = $"{CurrentAppVersion} - {CurrentAppStage}";

            CurrentTrackDurationSeconds = song.DurationInSeconds > 0 ? song.DurationInSeconds : 1;

            var lp = new Progress<CoverProcessingProgress>(progress =>
            {
                // Update the progress value as a double (0.0 to 1.0)
                CoverProgressValue = progress.TotalCount > 0
                    ? (double)progress.ProcessedCount / progress.TotalCount
                    : 0;

                CoverProgressText = $"Processing lyrics: {progress.ProcessedCount}/{progress.TotalCount} ({progress.CurrentFile})";



            });
            IsAppLoadingCovers = true;


        }
        catch (Exception ex)
        {
            _logger.LogError(ex, ex.Message);
        }
    }

    private static readonly HttpClient httpClient = new();

    /// <summary>
    /// A robust, multi-stage process to load cover art. It prioritizes existing paths, checks for cached files, and
    /// only extracts from the audio file as a last resort, caching the result for future use.
    /// </summary>
    public async Task<string> LoadAndCacheCoverArtAsync(SongModelView song,
        IProgress<CoverProcessingProgress>? progress, int totalCount, int processedCount)
    {

        int currentProcessed;
        if (song.CoverImagePath == "musicnote1.png" || song.CoverImagePath == "musicnotess.png")
        {
            song.CoverImagePath = string.Empty;
        }

        if (!string.IsNullOrEmpty(song.CoverImagePath))
        {
            if (TaggingUtils.FileExists(song.CoverImagePath))
            {// Report progress in a thread-safe way.
                currentProcessed = Interlocked.Increment(ref processedCount);
                progress?.Report(new CoverProcessingProgress
                {
                    ProcessedCount = currentProcessed,
                    TotalCount = totalCount,
                    CurrentFile = Path.GetFileName(song.FilePath),
                    FoundCover = true
                });
                return string.Empty;
            }
        }


        string? finalImagePath = null;
        PictureInfo? embeddedPicture = null;
        try
        {
            if (!TaggingUtils.FileExists(song.FilePath))
            {// Report progress in a thread-safe way.
                currentProcessed = Interlocked.Increment(ref processedCount);
                progress?.Report(new CoverProcessingProgress
                {
                    ProcessedCount = currentProcessed,
                    TotalCount = totalCount,
                    CurrentFile = Path.GetFileName(song.FilePath),
                    FoundCover = false
                });
                return string.Empty;
            }

            embeddedPicture = EmbeddedArtValidator.GetValidEmbeddedPicture(song.FilePath);
            if (embeddedPicture != null)
            {
                finalImagePath = await _coverArtService.SaveOrGetCoverImageAsync(song.Id, song.FilePath, embeddedPicture);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed reading embedded art: {FilePath}", song.FilePath);
            // Report progress in a thread-safe way.
            currentProcessed = Interlocked.Increment(ref processedCount);
            progress?.Report(new CoverProcessingProgress
            {
                ProcessedCount = currentProcessed,
                TotalCount = totalCount,
                CurrentFile = Path.GetFileName(song.FilePath),
                FoundCover = false
            });
            return string.Empty;
        }

        if (embeddedPicture is null && Connectivity.NetworkAccess == NetworkAccess.Internet)
        {

            _logger.LogTrace("No embedded cover art found in audio file: {FilePath}", song.FilePath);
            //Trying lastfm
            var cleanTitle = TaggingUtils.CleanTitle(song.FilePath, song.Title, song.AlbumName, song.ArtistName);
            var cleanArtist = TaggingUtils.CleanArtist(song.FilePath, song.ArtistName, song.Title);

            var lastfmTrack = await lastfmService.GetTrackInfoAsync(cleanArtist.First(), cleanTitle);
            if (lastfmTrack is not null && !lastfmTrack.IsNull)
            {
                if (lastfmTrack.Album is not null && lastfmTrack.Album?.Images is not null)
                {
                    var imgs = lastfmTrack.Album.Images;
                    if (imgs is not null && imgs.Count > 0 && !string.IsNullOrEmpty(imgs.LastOrDefault()?.Url))
                    {
                        var imageUrl = imgs.LastOrDefault()?.Url;

                        try
                        {

                            var imageBytes = await httpClient.GetByteArrayAsync(imageUrl);
                            embeddedPicture = PictureInfo.fromBinaryData(imageBytes);
                            _logger.LogTrace(
                                "Fetched cover art from Last.fm for {Title} by {Artist}",
                                song.Title,
                                song.ArtistName);
                            finalImagePath = await _coverArtService.SaveOrGetCoverImageAsync(song.Id, song.FilePath, embeddedPicture);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(
                                ex,
                                "Failed to fetch or save cover art from Last.fm for {Title} by {Artist}",
                                song.Title,
                                song.ArtistName);
                        }
                    }
                }


            }
        }

        if (finalImagePath is null)
        {

            var pickedSong = RealmFactory.GetRealmInstance()
                .All<SongModel>()
                .Where(x => x.AlbumName == song.AlbumName)
                .Where(x => !string.IsNullOrEmpty(x.CoverImagePath))
                .FirstOrDefaultNullSafe();
            if (pickedSong is not null)
            {
                embeddedPicture = EmbeddedArtValidator.GetValidEmbeddedPicture(pickedSong.FilePath);
                if (embeddedPicture != null)
                {
                    finalImagePath = await _coverArtService.SaveOrGetCoverImageAsync(song.Id, song.FilePath, embeddedPicture);
                    // Report progress in a thread-safe way.
                    currentProcessed = Interlocked.Increment(ref processedCount);
                    progress?.Report(new CoverProcessingProgress
                    {
                        ProcessedCount = currentProcessed,
                        TotalCount = totalCount,
                        CurrentFile = Path.GetFileName(song.FilePath),
                        FoundCover = true
                    });
                }
            }
        }


        if (finalImagePath == null)
        {
            _logger.LogTrace("No cover art found or could be saved for {FilePath}", song.FilePath);
            finalImagePath = "musicnotess.png";
        }


        try
        {


            _logger.LogTrace("Loaded cover art from new/cached path: {ImagePath}", finalImagePath);


            if (song.CoverImagePath != finalImagePath)
            {
                // Report progress in a thread-safe way.
                currentProcessed = Interlocked.Increment(ref processedCount);
                progress?.Report(new CoverProcessingProgress
                {
                    ProcessedCount = currentProcessed,
                    TotalCount = totalCount,
                    CurrentFile = Path.GetFileName(song.FilePath),
                    FoundCover = true
                });
                return finalImagePath;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load or update cover art from final path: {ImagePath}", finalImagePath);
        }
        // Report progress in a thread-safe way.
        currentProcessed = Interlocked.Increment(ref processedCount);
        progress?.Report(new CoverProcessingProgress
        {
            ProcessedCount = currentProcessed,
            TotalCount = totalCount,
            CurrentFile = Path.GetFileName(song.FilePath),
            FoundCover = false
        });
        return string.Empty;
    }
    [ObservableProperty]
    public partial bool IsSliderBeingDragged { get; set; }

    [ObservableProperty]
    public partial double CoverProgressValue { get; set; }

    [ObservableProperty]
    public partial string CoverProgressText { get; set; }

    [ObservableProperty]
    public partial IProgress<CoverProcessingProgress> ProgressCoverArtLoad { get; set; }
    [RelayCommand]
    public async Task EnsureAllCoverArtCachedForSongsAsync(CancellationToken cancellationToken = default)
    {

        try
        {

            // 1. Get the TOTAL count safely using a short-lived Realm instance
            int totalCount = 0;
            List<ObjectId> songsToProcessIds = new();

            using (var realm = RealmFactory.GetRealmInstance())
            {
                var query = realm.All<SongModel>()
                                 .Where(s => string.IsNullOrEmpty(s.CoverImagePath));

                songsToProcessIds = query.AsEnumerable().Select(s => s.Id).ToList();
                totalCount = songsToProcessIds.Count;
            }

            if (totalCount == 0) return;

            int processedCount = 0;

            // Use lower parallelism on Android to reduce memory pressure
            var maxParallelism = 2;

            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = maxParallelism,
                CancellationToken = cancellationToken
            };
            var batches = songsToProcessIds.Chunk(20);

            await Parallel.ForEachAsync(batches, parallelOptions, async (batchOfIds, ct) =>
            {
                List<SongModelView> songsInBatch = new();
                using (var batchRealm = RealmFactory.GetRealmInstance())
                {
                    foreach (var songId in batchOfIds)
                    {
                        var songModel = batchRealm.Find<SongModel>(songId);
                        if (songModel != null)
                        {
                            songsInBatch.Add(songModel.ToSongModelView()!);
                        }
                    }
                }

                var lp = new Progress<CoverProcessingProgress>(progress =>
                {
                    RxSchedulers.UI.ScheduleTo(() =>
                    {
                        // Update the progress value as a double (0.0 to 1.0)
                        CoverProgressValue = progress.TotalCount > 0
                        ? (double)progress.ProcessedCount / progress.TotalCount
                        : 0;

                        CoverProgressText = $"Processing lyrics: {progress.ProcessedCount}/{progress.TotalCount} ({progress.CurrentFile})";

                    });

                });
                RxSchedulers.UI.ScheduleTo(() =>
                {

                    IsAppLoadingCovers = true;
                });
                foreach (var songView in songsInBatch)
                {
                    // Check cancellation before processing each song
                    ct.ThrowIfCancellationRequested();

                    bool needsProcessing = string.IsNullOrEmpty(songView.CoverImagePath)
                                           || !TaggingUtils.FileExists(songView.CoverImagePath);

                    if (needsProcessing)
                    {

                        var coverImagePath = await LoadAndCacheCoverArtAsync(songView, lp, totalCount, processedCount);
                        RxSchedulers.UI.ScheduleTo(() =>
                        {
                            var songInRes = SearchResults.FirstOrDefault(x => x.Id == songView.Id);
                            songInRes?.CoverImagePath = coverImagePath;
                        });
                        int current = Interlocked.Increment(ref processedCount);

                        if (current % 10 == 0 || current == totalCount)
                        {

                            _stateService.SetCurrentLogMsg(
                            $"Caching covers: [{current}/{totalCount}] - {songView.Title}", DimmerLogLevel.Info
                        );

                        }
                    }

                }
            });

            songsToProcessIds.Clear();

            _stateService.SetCurrentLogMsg("Cover art check complete.", Data.Models.DimmerLogLevel.Info);

            RxSchedulers.UI.ScheduleTo(() =>
            {

                IsAppLoadingCovers = false;
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex.Message);
        }
    }

    #region Playback Event Handlers

    private async Task OnPlaybackResumed(PlaybackEventArgs args)
    {
        if (args.AudioServiceCurrentPlayingSongView is null)
        {
            _logger.LogWarning("OnPlaybackPaused was called but the event had no song context.");
            return;
        }

        CurrentPlayingSongView.IsCurrentPlayingHighlight = true;
        _logger.LogInformation("AudioService confirmed: Playback resumed for '{Title}'", args.AudioServiceCurrentPlayingSongView.Title);
        CurrentPlayingSongView = await BaseAppFlow.UpdateDatabaseWithPlayEvent(

             args.AudioServiceCurrentPlayingSongView,
             StatesMapper.Map(DimmerPlaybackState.Resumed),
             CurrentTrackPositionSeconds);
    }

    private async Task OnPlaybackEnded()
    {
        _logger.LogInformation(
            "AudioService confirmed: Playback ended for '{Title}'",
            CurrentPlayingSongView?.Title ?? "N/A");
        if (CurrentPlayingSongView == null)
        {
            return;
        }

        CurrentPlayingSongView.IsCurrentPlayingHighlight = false;

        var dbOutputSong = await BaseAppFlow.UpdateDatabaseWithPlayEvent(

            CurrentPlayingSongView,
            StatesMapper.Map(DimmerPlaybackState.PlayCompleted),
            CurrentTrackDurationSeconds);
        if (dbOutputSong != null)
        {
            // 2. MAGIC: Replace the old song in the main list with the updated one!
            SearchResultsHolder.Edit(x =>
            {
                var ind = x.IndexOf(CurrentPlayingSongView);
                if (ind != -1)
                {
                    x.ReplaceOrAdd(CurrentPlayingSongView, dbOutputSong);
                }
            });

            // (Optional) Update it in the PlaybackQueue if it's there
            var queueIndex = PlaybackQueueSource.Items.IndexOf(CurrentPlayingSongView);
            if (queueIndex >= 0) PlaybackQueueSource.ReplaceAt(queueIndex, dbOutputSong);

            CurrentPlayingSongView = dbOutputSong;
        }
        CurrentTrackPositionSeconds = 0;
        CurrentTrackPositionPercentage = 0;
        IsProgrammaticSeek = false;
        await NextTrackAsync();
    }

    [RelayCommand]
    public async Task CleanseDBOfDupeEvents()
    {
        var realm = RealmFactory.GetRealmInstance();

        await realm.WriteAsync(
            () =>
            {
                var allSongs = realm.All<SongModel>();
                var songEventPairs = allSongs.ToDictionary(
                    song => song.Id,
                    song => song.PlayHistory.OrderBy(e => e.EventDate).ToList());

                // now cleanse each song's events
                var eventsToRemove = new List<DimmerPlayEvent>();
                foreach (var eventList in songEventPairs.Values)
                {
                    for (int i = 0; i < eventList.Count - 1; i++)
                    {
                        var currentEvent = eventList[i];
                        var nextEvent = eventList[i + 1];
                        // Check for duplicate "Played" events within 10 minutes
                        if (currentEvent.PlayType == 1 &&
                            nextEvent.PlayType == 1 &&
                            (nextEvent.EventDate - currentEvent.EventDate).TotalMinutes < 10)
                        {
                            eventsToRemove.Add(nextEvent);
                        }
                        // Check for duplicate "Skipped" events within 5 minutes
                        if (currentEvent.PlayType == 5 &&
                            nextEvent.PlayType == 5 &&
                            (nextEvent.EventDate - currentEvent.EventDate).TotalMinutes < 5)
                        {
                            eventsToRemove.Add(nextEvent);
                        }
                        // Check for duplicate "Paused" events within 5 minutes
                        if (currentEvent.PlayType == 3 &&
                            nextEvent.PlayType == 3 &&
                            (nextEvent.EventDate - currentEvent.EventDate).TotalMinutes < 5)
                        {
                            eventsToRemove.Add(nextEvent);
                        }
                        // Check for duplicate "Resumed" events within 5 minutes
                        if (currentEvent.PlayType == 4 &&
                            nextEvent.PlayType == 4 &&
                            (nextEvent.EventDate - currentEvent.EventDate).TotalMinutes < 5)
                        {
                            eventsToRemove.Add(nextEvent);
                        }
                    }
                }

                foreach (var evt in eventsToRemove)
                {
                    realm.Remove(evt);
                }

                // handle case where events are not linked to any song
                var orphanedEvents = realm.All<DimmerPlayEvent>().Where(e => e.SongId == null);
                // Optionally log or inspect these orphaned events before deletion

                var orphanCount = orphanedEvents.Count();
                if (orphanCount > 0)
                {
                    _logger.LogInformation(
                        "Found {Count} orphaned play events not linked to any song. Removing them.",
                        orphanCount);
                }


                foreach (var orphan in orphanedEvents)
                {
                    realm.Remove(orphan);
                }
                eventsToRemove.AddRange(orphanedEvents);


                foreach (var eventToRemove in orphanedEvents)
                {
                    realm.Remove(eventToRemove);
                }

                _logger.LogInformation("Removed {Count} duplicate play events from the database.", eventsToRemove.Count);
            });


    }


    [ObservableProperty]
    public partial bool IsUserDraggingSlider { get; set; }

    private async void OnSeekCompleted(double newPosition)
    {
        try
        {
            if (CurrentPlayingSongView.TitleDurationKey is null) return;
            _logger.LogInformation("AudioService confirmed: Seek completed to {Position}s.", newPosition);
            CurrentPlayingSongView = await BaseAppFlow.UpdateDatabaseWithPlayEvent(

                CurrentPlayingSongView,
                StatesMapper.Map(DimmerPlaybackState.Seeked),
                newPosition);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex.Message);
        }
    }

    [RelayCommand]
    private void SliderValueChanged()
    {
        // This command is triggered by the user releasing the drag (DragCompleted)
        // or tapping on the slider track.
        if (!IsUserDraggingSlider) // This ensures it only seeks on tap, not during drag
        {
            SeekTrackPositionAsync(CurrentTrackPositionSeconds);
        }
    }

    private void OnPositionChanged(double positionSeconds)
    {
        CurrentTrackPositionSeconds = positionSeconds;
        CurrentTrackPositionPercentage = (CurrentTrackDurationSeconds > 0
                ? (positionSeconds / CurrentTrackDurationSeconds)
                : 0) *
            100;
        CurrentTrackPositionOverOne = 1 / (CurrentTrackPositionPercentage * 100);
        CurrentTrackPositionSecondsTxt = string.Format("{0:mm\\:ss}", TimeSpan.FromSeconds(CurrentTrackPositionSeconds));
        IsProgrammaticSeek = false;
    }

    protected virtual async Task OnPlaybackStarted(PlaybackEventArgs args)
    {
        if (args.AudioServiceCurrentPlayingSongView is null)
        {
            _logger.LogWarning("OnPlaybackPaused was called but the event had no song context.");
            return;
        }
        _currentPlayinSongIndexInPlaybackQueue = PlaybackQueue.IndexOf(args.AudioServiceCurrentPlayingSongView);
        CurrentPlayingSongView.IsCurrentPlayingHighlight = false;
        CurrentLine = null;
        PreviousLine = null;
        NextLine = null;

        CurrentPlayingSongView = args.AudioServiceCurrentPlayingSongView;
        SongToScrobble = CurrentPlayingSongView;
        CurrentPlayingSongView.IsCurrentPlayingHighlight = true;


        _logger.LogInformation("AudioService confirmed: Playback started for '{Title}'", args.AudioServiceCurrentPlayingSongView.Title);
        await BaseAppFlow.UpdateDatabaseWithPlayEvent(

            args.AudioServiceCurrentPlayingSongView,
            StatesMapper.Map(DimmerPlaybackState.Playing),
            0);
        await UpdateSongSpecificUi(CurrentPlayingSongView);

    }
    #endregion

    public async Task LogListenEvent()
    {
        SongModelView song = CurrentPlayingSongView;
        string deviceUName = string.Empty;
        if (ParseClientInstance is null)
        {
            return;
        }


        var listenEvent = new ParseObject("ListenEvent")
        {
            //["user"] = _authService.CurrentUser,
            ["deviceUName"] = deviceUName,
            ["songTitle"] = song.Title,
            ["artistName"] = song.ArtistName,
            ["albumName"] = song.AlbumName,
            ["genreName"] = song.GenreName
        };

        try
        {
            // Fire and forget. The client's job is done.
            await listenEvent.SaveAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to log listen event to the server.");
            // The client can continue to function. The social feature just missed one event.
        }
    }

    #region Current Playing Song and Color Management



    async partial void OnCurrentPlayingSongViewChanging(SongModelView oldValue, SongModelView newValue)
    {

        if (oldValue is not null)
            oldValue.IsCurrentPlayingHighlight = false;
        if (newValue is null)
        {
            return;
        }
        if (oldValue?.TitleDurationKey == newValue!.TitleDurationKey) return;
        if (string.IsNullOrWhiteSpace(newValue.CoverImagePath))
        {
            newValue.CoverImagePath = string.Empty;
        }
        OnPropertyChanged(nameof(CurrentPlayingSongView));
        await ProcessSongChangeAsync(newValue);
        RefreshCurrentDominantAndContrastingColor(newValue);
    }

    public void RefreshCurrentDominantAndContrastingColor(SongModelView? newValue)
    {
        if (string.IsNullOrWhiteSpace(newValue?.CoverImagePath))
            return;

        RxSchedulers.Background.ScheduleTo(async () =>
        {
            var col = await ImageFilterUtils.GetDominantMauiColorAsync(newValue.CoverImagePath);

            RxSchedulers.UI.ScheduleTo(() => CurrentPlaySongDominantColor = col);

            var SKCurrentPlaySongContrastingTextColor = ImageFilterUtils.GetContrastingTextColor(newValue.CoverImagePath);
            RxSchedulers.UI.ScheduleTo(() =>
            {

                CurrentPlaySongContrastingTextColor = Color.FromRgb(
                            SKCurrentPlaySongContrastingTextColor.Red,
                            SKCurrentPlaySongContrastingTextColor.Green,
                            SKCurrentPlaySongContrastingTextColor.Blue
                );
            });
        });
    }
    public SongModelView? OldSongValue { get; internal set; }
    async partial void OnCurrentPlayingSongViewChanged(SongModelView oldValue, SongModelView newValue)
    {
        if (newValue is null)
        {
            Debugger.Break();
        }
        if (oldValue is not null && oldValue.TitleDurationKey is null || newValue.TitleDurationKey is null)
            return;
        OldSongValue = oldValue;

    }
    [ObservableProperty]
    public partial bool IsShowScanLoadingActivityIndicator { get; set; }
    private void OnFolderScanCompleted(PlaybackStateInfo stateInfo)
    {
        //ReloadFolderPaths();
        _stateService.SetCurrentLogMsg("Folder scan completed. Refreshing UI.", Data.Models.DimmerLogLevel.Info);
        _logger.LogInformation("Folder scan completed. Refreshing UI.");

        IsAppScanning = false;
        //IsShowScanLoadingActivityIndicator = true;
        SearchToTQL("desc added");

        //IsShowScanLoadingActivityIndicator = false;

        _ = EnsureAllCoverArtCachedForSongsAsync();


        _logger.LogInformation("Scan completed, but no new songs were passed to the UI.");

    }

    [RelayCommand]
    private void ReloadFolderPaths()
    {
        var realmm = RealmFactory.GetRealmInstance();

        var appModel = realmm.All<AppStateModel>().ToList();
        if (appModel is not null && appModel.Count > 0)
        {
            var appmodel = appModel[0];
            if (appmodel is null) return;

            RxSchedulers.UI.ScheduleTo(() => { FolderPaths.Clear();
                IsLibraryEmpty = false;
                FolderPaths.AddRange(appmodel.UserMusicFolders.Select(x => x.ReadableFolderPath));
                OnPropertyChanged(nameof(this.FolderPaths));
            });
        }
    }

    protected virtual async Task ProcessSongChangeAsync(SongModelView value)
    {
        value.IsCurrentPlayingHighlight = true;

    }

    #endregion

    #region Playback Commands (User Intent)


    public void LoadLastTenPlayedSongsFromDBToPlayBackQueue()
    {
        if (PlaybackQueue is not null && PlaybackQueue.Count > 0)
            return;

        using (var realm = RealmFactory.GetRealmInstance())
        {

            // Last 10 events that have at least one linked song
            var lastTenEvents = realm.All<DimmerPlayEvent>()
                .Where(e => e.PlayType == 3 && e.SongsLinkingToThisEvent.Any())
                .OrderByDescending(e => e.EventDate)
                .ToList()
                .DistinctBy(x => x.SongId)
                .Take(50).ToList();

            foreach (var evt in lastTenEvents)
            {
                var song = evt.SongsLinkingToThisEvent.ToList().FirstOrDefault();
                if (song is null) continue;

                SongModelView songView = song.ToSongModelView()!;
                RxSchedulers.UI.ScheduleTo(() =>
                {
                    PlaybackQueueSource.Add(songView);
                });
            }
        }
    }

    #region DashBoard Region
    [RelayCommand]
    public async Task LoadDashboardAsync()
    {
        var realm = RealmFactory.GetRealmInstance();
        IsLoadingDashoard = true;

        DashPeriod = $"From {StatsReportStartDate.Date.ToShortDateString()} - {StatsReportEndDate.Date.ToShortDateString()}";
        realm = RealmFactory.GetRealmInstance();
        // Phase 1: Data Preparation
        var scrobblesInPeriod = realm.All<DimmerPlayEvent>()

            .ToList();
        var allSongs = realm.All<SongModel>()

            .AsEnumerable()

            .Select(s => new SongModel
            {
                Id = s.Id,
                Title = s.Title,
                Artist = s.Artist,
                Album = s.Album,
                Genre = s.Genre,
                DurationInSeconds = s.DurationInSeconds,
                ReleaseYear = s.ReleaseYear,
                FirstPlayed = s.FirstPlayed,
                CoverImagePath = s.CoverImagePath,
                FileFormat = s.FileFormat,
                FilePath = s.FilePath,
                OtherArtistsName = s.OtherArtistsName,
                AlbumName = s.AlbumName,
                TrackNumber = s.TrackNumber,
                ArtistName = s.ArtistName,


            }).ToList();
        var allDimmsForSong = scrobblesInPeriod.AsEnumerable().Select(x => x.ToDimmerPlayEventView());
        _reportGenerator = new ListeningReportGenerator(allSongs, allDimmsForSong, _logger, RealmFactory);
        if (!await _reportGenerator.GenerateReportAsync(StatsReportStartDate, StatsReportEndDate))
            return;

        // --- Summary cards ---
        TotalSongs = _reportGenerator.GetUniqueTracks()?.Count ?? 0;
        TotalDimms = _reportGenerator.GetTotalScrobbles()?.Count ?? 0;
        TopArtist = _reportGenerator.GetTopArtists()?.FirstOrDefault()?.ArtistName ?? "-";
        TopAlbum = _reportGenerator.GetTopAlbums()?.FirstOrDefault()?.AlbumName ?? "-";
        TopGenre = _reportGenerator.GetVariance()?.DoubleValue.ToString() ?? "-"; // placeholder, use tags later
        TopPlayTime = $"{_reportGenerator.GetTotalListeningTime()?.DoubleValue:F1}h";

        // --- Collections ---
        TopTrackDashBoard = _reportGenerator.GetTopTracks()?.ToObservableCollection();

        IsLoadingArtistDashoard = true;
        var tArtist = _reportGenerator.GetTopArtists()?.ToObservableCollection();
        if (tArtist is not null)
        {
            foreach (var art in tArtist)
            {
                if (art.SongArtist is null) continue;
                art.SongArtist.ImagePath ??= await lastfmService.GetMaxResArtistImageLink(art.SongArtist.Name);
            }
            TopArtistsDash = tArtist;
        }
        IsLoadingArtistDashoard = false;
        //TopAlbumsDash = new ObservableCollection<AlbumModelView>(
        //    _reportGenerator.GetTopAlbums()?.Select(a => a.SongAlbum!) ?? []);

        IsLoadingDashoard = false;
    }



    [ObservableProperty] public partial int TotalSongs { get; set; }
    [ObservableProperty] public partial string DashPeriod { get; set; }
    [ObservableProperty] public partial int TotalDimms { get; set; }
    [ObservableProperty] public partial string TopArtist { get; set; } = string.Empty;
    [ObservableProperty] public partial string TopAlbum { get; set; } = string.Empty;
    [ObservableProperty] public partial string TopGenre { get; set; } = string.Empty;
    [ObservableProperty] public partial string TopPlayTime { get; set; } = string.Empty;

    [ObservableProperty] public partial ObservableCollection<DimmerStats?>? TopTrackDashBoard { get; set; } = new();
    [ObservableProperty] public partial ObservableCollection<DimmerStats?>? TopArtistsDash { get; set; } = new();
    [ObservableProperty] public partial ObservableCollection<DimmerStats?>? TopAlbumsDash { get; set; } = new();

    #endregion

    #region Queue Manipulation Commands

    /// <summary>
    /// Add list of songs to next playing
    /// </summary>
    /// <param name="songs"></param>
    [RelayCommand]
    public void AddToNext(IEnumerable<SongModelView>? songs = null)
    {

        songs ??= _searchResultsInternal;
        if (CurrentPlayingSongView.Title == null)
        {
            PlaybackQueueSource.AddRange(songs);
            return;
        }

        var CurrentSongIndex = _playbackQueue.IndexOf(CurrentPlayingSongView);
        PlaybackQueueSource.InsertRange(songs, CurrentSongIndex + 1);
    }

    [RelayCommand]
    public void RemoveRemainingSongsFromQueue()
    {
        if (_currentPlayinSongIndexInPlaybackQueue < 0 || _currentPlayinSongIndexInPlaybackQueue >= PlaybackQueueSource.Items.Count - 1)
            return;
        int itemsToRemove = PlaybackQueueSource.Items.Count - (_currentPlayinSongIndexInPlaybackQueue + 1);
        for (int i = 0; i < itemsToRemove; i++)
        {
            PlaybackQueueSource.RemoveAt(PlaybackQueueSource.Items.Count - 1);
        }
    }


    [RelayCommand]
    public void GroupSongsInQueueByArtist()
    {
        if (PlaybackQueueSource.Items.Count < 2)
            return;
        var grouped = PlaybackQueueSource.Items
            .OrderBy(s => s.ArtistName)
            .ThenBy(s => s.AlbumName)
            .ThenBy(s => s.DiscNumber)
            .ThenBy(s => s.TrackNumber)
            .ToList();
        PlaybackQueueSource.Clear();
        PlaybackQueueSource.AddRange(grouped);
    }


    [RelayCommand]
    public void GroupSongsInQueueByGenre()
    {
        if (PlaybackQueueSource.Items.Count < 2)
            return;
        var grouped = PlaybackQueueSource.Items
            .OrderBy(s => s.GenreName)
            .ThenBy(s => s.ArtistName)
            .ThenBy(s => s.AlbumName)
            .ThenBy(s => s.DiscNumber)
            .ThenBy(s => s.TrackNumber);
        PlaybackQueueSource.Clear();
        PlaybackQueueSource.AddRange(grouped);
    }

    [RelayCommand]
    public void GroupSongsInQueueByAlbum()
    {
        if (PlaybackQueueSource.Items.Count < 2)
            return;
        var grouped = PlaybackQueueSource.Items
            .OrderBy(s => s.AlbumName)
            .ThenBy(s => s.DiscNumber)
            .ThenBy(s => s.TrackNumber);
        PlaybackQueueSource.Clear();
        PlaybackQueueSource.AddRange(grouped);
    }

    [RelayCommand]
    public void OrderQueueByTitle()
    {
        var isCurrentAscending = IsAscending;
        if (PlaybackQueueSource.Items.Count < 2)
            return;
        var ordered = IsAscending
            ? PlaybackQueueSource.Items.OrderBy(s => s.Title)
            : PlaybackQueueSource.Items.OrderByDescending(s => s.Title);
        PlaybackQueueSource.Clear();
        PlaybackQueueSource.AddRange(ordered);
        IsAscending = !IsAscending;
    }

    [RelayCommand]
    public void OrderQueueByArtist()
    {
        if (PlaybackQueueSource.Items.Count < 2)
            return;
        var ordered = IsAscending
            ? PlaybackQueueSource.Items.OrderBy(s => s.ArtistName)
            : PlaybackQueueSource.Items.OrderByDescending(s => s.ArtistName);
        PlaybackQueueSource.Clear();
        PlaybackQueueSource.AddRange(ordered);
        IsAscending = !IsAscending;
    }

    [RelayCommand]
    public void OrderQueueByAlbum()
    {
        if (PlaybackQueueSource.Items.Count < 2)
            return;
        var ordered = IsAscending
            ? PlaybackQueueSource.Items.OrderBy(s => s.AlbumName)
            : PlaybackQueueSource.Items.OrderByDescending(s => s.AlbumName);
        PlaybackQueueSource.Edit(
               updater =>
               {
                   updater.Clear();
                   updater.AddRange(ordered);
               });


        IsAscending = !IsAscending;
    }


    [RelayCommand]
    public async Task RemoveFromQueue(SongModelView? song)
    {
        if (song == null || !PlaybackQueueSource.Items.Contains(song))
            return;
        int songIndex = PlaybackQueueSource.Items.IndexOf(song);
        PlaybackQueueSource.RemoveAt(songIndex);
        if (songIndex < _currentPlayinSongIndexInPlaybackQueue)
        {
            _currentPlayinSongIndexInPlaybackQueue--;
        }
        else if (songIndex == _currentPlayinSongIndexInPlaybackQueue)
        {
            if (_audioService.IsPlaying)
            {
                _audioService.Stop();
            }
            if (PlaybackQueueSource.Items.Count > 0)
            {
                if (_currentPlayinSongIndexInPlaybackQueue >= PlaybackQueueSource.Items.Count)
                {
                    _currentPlayinSongIndexInPlaybackQueue = 0;
                }
                _ = PlaySongAtIndexAsync(_currentPlayinSongIndexInPlaybackQueue);
            }
            else
            {
                _currentPlayinSongIndexInPlaybackQueue = -1;
                await UpdateSongSpecificUi(null);
            }
        }
        //RemoveFromQueueEvent?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    public async Task ClearQueue()
    {
        if (_audioService.IsPlaying)
        {
            _audioService.Stop();
        }
        PlaybackQueueSource.Clear();
        _currentPlayinSongIndexInPlaybackQueue = -1;
        await UpdateSongSpecificUi(null);
        //ClearQueueEvent?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    public async Task RemoveManyFromQueue(IEnumerable<SongModelView> songs)
    {
        if (songs == null || !songs.Any())
            return;
        var songsList = songs;
        foreach (var song in songsList)
        {
            if (PlaybackQueueSource.Items.Contains(song))
            {
                int songIndex = PlaybackQueueSource.Items.IndexOf(song);
                PlaybackQueueSource.RemoveAt(songIndex);
                if (songIndex < _currentPlayinSongIndexInPlaybackQueue)
                {
                    _currentPlayinSongIndexInPlaybackQueue--;
                }
                else if (songIndex == _currentPlayinSongIndexInPlaybackQueue)
                {
                    if (_audioService.IsPlaying)
                    {
                        _audioService.Stop();
                    }
                    if (PlaybackQueueSource.Items.Count > 0)
                    {
                        if (_currentPlayinSongIndexInPlaybackQueue >= PlaybackQueueSource.Items.Count)
                        {
                            _currentPlayinSongIndexInPlaybackQueue = 0;
                        }
                        _ = PlaySongAtIndexAsync(_currentPlayinSongIndexInPlaybackQueue);
                    }
                    else
                    {
                        _currentPlayinSongIndexInPlaybackQueue = -1;
                        await UpdateSongSpecificUi(null);
                    }
                }
            }
        }
    }
    #endregion

    /// <summary>
    /// Used to let me know where to slot in the "AddToNext" song 
    /// </summary>
    int nextIndexToAddIn;
    /// <summary>
    /// The single, core method responsible for playing a song. Handles all validation, audio service interaction, and
    /// UI updates.
    /// </summary>
    /// <param name="songToPlay">The song to attempt to play.</param>
    /// <returns>True if playback started successfully, otherwise false.</returns>
    private async Task<bool> PlayInternalAsync(SongModelView? songToPlay)
    {

        try
        {
            // A. Stop current playback and clear UI if the new song is null.
            if (songToPlay == null)
            {
                if (_audioService.IsPlaying)
                {
                    _audioService.Stop();
                }
                await UpdateSongSpecificUi(null);
                return false;
            }

            // B. Validate the song file path.
            if (string.IsNullOrEmpty(songToPlay.FilePath) ||
                    !TaggingUtils.FileExists(songToPlay.FilePath))
            {
                _logger.LogError("Song file not found for '{Title}'.", songToPlay.Title);
                return false; // Playback failed
            }

            // C. Stop any currently playing audio.
            if (_audioService.IsPlaying)
            {
                _audioService.Stop();
            }

            // D. Determine the start position. Reset if it's a new song.
            double startPosition = 0;
            if (songToPlay.TitleDurationKey == CurrentPlayingSongView?.TitleDurationKey)
            {
                startPosition = CurrentTrackPositionSeconds;
            }

            // E. Initialize the audio service with the new track.
            await _audioService.InitializeAsync(songToPlay, startPosition);


            nextIndexToAddIn = _currentPlayinSongIndexInPlaybackQueue + 1;
            return true; // Playback started successfully
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to play song '{Title}'.", songToPlay?.Title);
            return false; // Playback failed
        }
    }

    [ObservableProperty]
    public partial CurrentPage CurrentPagePlayingSong { get; set; }

    [RelayCommand]
    private async Task PlayFromSearchResultsAsync(SongModelView? songToPlay)
    {
        if (songToPlay == null)
            return;

        // We pass the full search results as the source for the new queue.
        await PlaySongAsync(songToPlay, Utilities.Enums.CurrentPage.AllSongsListPage, _searchResultsInternal);
    }

    public async Task PlaySongAsync(
        SongModelView? songToPlay,
        CurrentPage curPage = CurrentPage.AllSongsListPage,
        IEnumerable<SongModelView>? songs = null)
    {
        try
        {

            if (songToPlay == null)
                return;



            Debug.WriteLine("PlaySong invoked for: " + songToPlay.Title);

            if (await PromptIfSongFileMissingAsync(songToPlay))
                return;

            var sourceList = new List<SongModelView>();
            int startIndex = -1;

            switch (curPage)
            {
                case Utilities.Enums.CurrentPage.AllSongsListPage:
                    {
                        var songSource = (songs ?? _searchResultsInternal).ToList();
                        startIndex = songSource.FindIndex(s => s.Id == songToPlay.Id);

                        if (startIndex == -1)
                        {
                            _logger.LogWarning("Song '{Title}' not in current source. Playing it alone.", songToPlay.Title);
                            sourceList.Add(songToPlay);
                            startIndex = 0;
                        }
                        else
                        {
                            const int songsToTakeBefore = 500;
                            const int songsToTakeAfter = 500;
                            const int totalQueueSize = songsToTakeBefore + 1 + songsToTakeAfter;

                            int sliceStart = Math.Max(0, startIndex - songsToTakeBefore);
                            sourceList = songSource.Skip(sliceStart).Take(totalQueueSize).ToList();

                            // The start index is now relative to this new, smaller list.
                            startIndex = sourceList.IndexOf(songToPlay);
                        }

                        break;
                    }

                case Utilities.Enums.CurrentPage.HomePage:
                    if (songs is null)
                    {
                        sourceList = _playbackQueue.ToList();
                        startIndex = sourceList.IndexOf(songToPlay);

                        if (startIndex == -1)
                        {
                            _logger.LogWarning("Song '{Title}' not in current queue. Playing it alone.", songToPlay.Title);
                            sourceList = new List<SongModelView> { songToPlay };
                            startIndex = 0;
                        }
                    }
                    else
                    {
                        sourceList = songs.ToList();
                        startIndex = sourceList.IndexOf(songToPlay);
                        if (startIndex == -1)
                        {
                            _logger.LogWarning("Song '{Title}' not in provided source. Playing it alone.", songToPlay.Title);
                            sourceList = new List<SongModelView> { songToPlay };
                            startIndex = 0;
                        }
                    }


                    break;
                default:
                    if (songs is null) return;
                    sourceList = songs.ToList();
                    startIndex = sourceList.IndexOf(songToPlay);
                    if (startIndex == -1)
                    {
                        _logger.LogWarning("Song '{Title}' not in provided source. Playing it alone.", songToPlay.Title);
                        sourceList = new List<SongModelView> { songToPlay };
                        startIndex = 0;
                    }
                    break;
            }


            Debug.WriteLine(
                    "Starting new playback queue with " + sourceList.Count + " songs, starting at index " + startIndex);

            _currentPlayinSongIndexInPlaybackQueue = startIndex;
            if (startIndex == -1)
            {
                _logger.LogWarning("Song not found in current source. Playing standalone.");
                await PlayInternalAsync(songToPlay);
                _currentPlayinSongIndexInPlaybackQueue = startIndex;
                return; // prevent invalid queue creation
            }

            await StartNewPlaybackQueue(sourceList, startIndex, CurrentTqlQuery);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex.Message, ex);
        }
    }
    /// <summary>
    /// Plays a song from a specific context, like an album or a user-created playlist. This creates a new, smaller
    /// queue containing only the songs from that specific collection.
    /// </summary>
    [RelayCommand]
    private async Task PlayFromSpecificCollectionAsync(SongModelView? songToPlay)
    {
        try
        {


            if (songToPlay == null)
                return;

            // Example for playing from a specific album's song list.
            // You would have a similar property for a selected playlist's songs.
            await PlaySongAsync(songToPlay, CurrentPage.SpecificAlbumPage, _searchResultsInternal);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex.Message, ex);
        }
    }


    private async Task StartNewPlaybackQueue(IEnumerable<SongModelView?>? songs, int startIndex, string contextQuery)
    {
        List<SongModelView> initialSongList = songs.ToList();
        if (initialSongList.Count == 0 || startIndex < 0 || startIndex >= initialSongList.Count)
        {
            _logger.LogError("Could not start playback. Invalid songs list or start index.");

            PlaybackQueueSource.Clear();

            await PlayInternalAsync(null); // Stop playback

            return;
        }


        List<SongModelView> finalQueue;
        int finalStartIndex;


        if (IsShuffleActive)
        {
            var songToStartWith = initialSongList[startIndex];
            var otherSongs = initialSongList.Where(s => s.Id != songToStartWith.Id);

            // The collection expression is fine for creating a temporary List<T>
            finalQueue = [songToStartWith, .. otherSongs.OrderBy(x => _random.Next())];
            finalStartIndex = 0;
        }
        else
        {
            finalQueue = initialSongList;
            finalStartIndex = startIndex;
        }
        if (CurrentPagePlayingSong != CurrentPage.HomePage)
        {

            PlaybackQueueSource.Edit(
                updater =>
                {
                    updater.Clear();
                    updater.AddRange(finalQueue);
                });

        }

        // Update context and clear history for the new session
        CurrentPlaybackQuery = contextQuery;
        SavePlaybackContext(CurrentPlaybackQuery);


        // Now, attempt to play the first song in the newly created queue.
        // We can safely read from the public _playbackQueue now, as it has been updated by the source.
        var songToPlay = finalQueue[finalStartIndex];

        if (!await PlayInternalAsync(songToPlay))
        {
            return;
            //await NextTrackAsync();
        }
    }

    private async Task PlaySongAtIndexAsync(int index, int direction = 1)
    {
        // If playback fails (e.g., file deleted), skip to the following track in the same direction.
        // Each song is tried at most once, so a queue full of missing files can't loop forever.
        int attemptsLeft = _playbackQueue?.Count ?? 0;
        while (attemptsLeft-- > 0 && index >= 0 && index < _playbackQueue.Count)
        {
            if (await PlayInternalAsync(_playbackQueue[index]))
                return;

            int nextIndex = GetNextIndexInQueue(direction, index);
            if (nextIndex == index) // Repeat one: there is nothing else to try
                break;
            index = nextIndex;
        }

        _logger.LogInformation("Playback stopped: no playable song at or after index {Index}.", index);
        await PlayInternalAsync(null); // Stop playback
    }

    private int GetNextIndexInQueue(int direction) =>
        GetNextIndexInQueue(direction, _currentPlayinSongIndexInPlaybackQueue);

    private int GetNextIndexInQueue(int direction, int fromIndex)
    {
        if (_playbackQueue.Count == 0)
            return -1;

        if (CurrentRepeatMode == RepeatMode.One)
        {
            return fromIndex;
        }

        int nextIndex = fromIndex + direction;


        if (nextIndex >= _playbackQueue.Count)
        {
            return CurrentRepeatMode == RepeatMode.All ? 0 : -1;
        }

        if (nextIndex < 0)
        {
            return CurrentRepeatMode == RepeatMode.All ? _playbackQueue.Count - 1 : -1;
        }


        return nextIndex;
    }


    /// <summary>
    /// Jumps to a song that is already in the Now Playing queue. This does NOT create a new queue; it just changes the
    /// current track index.
    /// </summary>

    public async Task JumpToSongInQueueAsync(SongModelView? songToPlay = null, int songIndex = -1)
    {
        if (songToPlay == null && songIndex != -1)
            return;

        int index = songIndex != -1 ? songIndex : PlaybackQueue.IndexOf(songToPlay!);
        if (index != -1)
        {
            if (index >= 0 && index < PlaybackQueue.Count && await PromptIfSongFileMissingAsync(PlaybackQueue[index]))
                return;

            await PlaySongAtIndexAsync(index);
        }
        else
        {
            // Fallback: If for some reason the song isn't in the queue,
            // add it next and play it.
            _logger.LogWarning(
                "Song '{Title}' was not found in the current queue. Adding it to play next.",
                songToPlay.Title);
            // You would need an "Add Next" method here.
            // For now, let's just play it as a single-song queue.
            await PlaySongAsync(songToPlay, CurrentPage.NowPlayingPage, new List<SongModelView> { songToPlay });
        }
    }

    [RelayCommand]
    public void ToggleShuffle()
    {
        IsShuffleActive = !IsShuffleActive;
        _logger.LogInformation("Shuffle mode toggled to: {ShuffleState}", IsShuffleActive);

        if (IsShuffleActive && _playbackQueue.Any() && _currentPlayinSongIndexInPlaybackQueue >= 0)
        {
            var playedPart = _playbackQueue.Take(_currentPlayinSongIndexInPlaybackQueue + 1).ToList();


            var upcomingPart = _playbackQueue.Skip(_currentPlayinSongIndexInPlaybackQueue + 1).ToList();


            var shuffledUpcoming = upcomingPart.OrderBy(x => _random.Next()).ToList();


            var newQueue = new List<SongModelView>();
            newQueue.AddRange(playedPart);
            newQueue.AddRange(shuffledUpcoming);


            PlaybackQueueSource.Edit(
                updater =>
                {
                    updater.Clear();
                    updater.AddRange(newQueue);
                });
        }
    }
    #endregion

    [RelayCommand]
    public async Task PlayPauseToggleAsync()
    {
        if (!_audioService.IsPlaying && CurrentPlayingSongView?.Title == null)
        {
            var firstSong = _searchResultsInternal.FirstOrDefault();
            if (firstSong != null)
            {
                await PlaySongAsync(firstSong);
            }
            return;
        }


        if (_audioService.IsPlaying)
        {
            await _audioService.PauseAsync();
        }
        else
        {
            if (_audioService.CurrentTrackMetadata is null)
            {
                if (await PromptIfSongFileMissingAsync(CurrentPlayingSongView))
                    return;

                await _audioService.InitializeAsync(CurrentPlayingSongView, CurrentTrackPositionSeconds);
                return;
            }
            await _audioService.PlayAsync(CurrentTrackPositionSeconds);
        }
    }



    [RelayCommand]
    public async Task NextTrackAsync(bool IsSkipYes = true)
    {
        if (
            CurrentPlayingSongView != null && (CurrentTrackPositionPercentage < 90 || IsSkipYes))
        {
            await BaseAppFlow.UpdateDatabaseWithPlayEvent(

                CurrentPlayingSongView,
                StatesMapper.Map(DimmerPlaybackState.Skipped),
                CurrentTrackPositionSeconds);


        }
        else if (CurrentPlayingSongView?.TitleDurationKey != null && (CurrentTrackPositionPercentage >= 90 || !IsSkipYes))
        {
            await BaseAppFlow.UpdateDatabaseWithPlayEvent(

                CurrentPlayingSongView,
                StatesMapper.Map(DimmerPlaybackState.PlayCompleted));
            ScrobbleNextSongToLastFM = true;

            _stateService.SetCurrentLogMsg("Ended automatically", Data.Models.DimmerLogLevel.Info);

        }


        int nextIndex = GetNextIndexInQueue(1);


        bool hasLooped = (_currentPlayinSongIndexInPlaybackQueue == _playbackQueue.Count - 1) && nextIndex == 0;


        if (hasLooped && IsShuffleActive && CurrentRepeatMode == RepeatMode.All)
        {
            _logger.LogInformation("End of shuffled queue reached. Reshuffling for Repeat All.");

            var songsToReshuffle = _playbackQueue.ToList();

            await StartNewPlaybackQueue(songsToReshuffle, 0, CurrentPlaybackQuery);
            return;
        }

        await PlaySongAtIndexAsync(nextIndex);
    }

    public async Task PrepareNextTrackAsync(SongModelView nextSong)
    {

        var NextSongIndex = GetNextIndexInQueue(1);
        var nextSongInQueue = _playbackQueue[NextSongIndex];
        //await _audioService.SendNextSong(nextSongInQueue);

    }

    [RelayCommand]
    private void AddNewPlaybackRule()
    { this.Rules.Add(new PlaybackRule { Priority = this.Rules.Count + 1, Query = "any:" }); }

    [RelayCommand]
    private void RemovePlaybackRule(PlaybackRule rule)
    {
        if (rule != null)
        {
            this.Rules.Remove(rule);
        }
    }
    [ObservableProperty]
    public partial bool ScrobblePreviousSongToLastFM { get; set; }
    [ObservableProperty]
    public partial bool ScrobbleNextSongToLastFM { get; set; }

    [RelayCommand]
    public async Task PreviousTrackAsync(bool SkipToPreviousDirectly = false)
    {
        if (_audioService.CurrentPosition > 15 && !SkipToPreviousDirectly)
        {
            await _audioService.SeekAsync(0);
            await BaseAppFlow.UpdateDatabaseWithPlayEvent(

                  CurrentPlayingSongView,
                  StatesMapper.Map(DimmerPlaybackState.RestartSong),
                  CurrentTrackPositionSeconds);
            return;
        }
        if (IsDimmerPlaying && CurrentPlayingSongView != null)
        {
            await BaseAppFlow.UpdateDatabaseWithPlayEvent(

                  CurrentPlayingSongView,
                  StatesMapper.Map(DimmerPlaybackState.Skipped),
                  CurrentTrackPositionSeconds);
        }
        if (IsDimmerPlaying && SongToScrobble != null)
        {
            ScrobblePreviousSongToLastFM = true;
        }
        var prevIndex = GetNextIndexInQueue(-1);
        await PlaySongAtIndexAsync(prevIndex, direction: -1);
    }

    #region Private Playback Helper Methods

    private const string LastSessionPlaylistName = "__dimmerSessionPlayback";


    private void SavePlaybackContext(string query)
    {
        // --- FIX #1: Query by the CONSTANT name ---
        var existingPlaylist = _playlistRepo.FirstOrDefaultWithRQL("PlaylistName == $0", LastSessionPlaylistName);

        // Now, 'existingPlaylist' will correctly find the single "Last Session" playlist if it exists.

        if (existingPlaylist != null)
        {
            // This playlist already exists, so we update it.
            _logger.LogInformation("Found existing session playlist. Updating it.");

            _playlistRepo.Update(
                existingPlaylist.Id,
                playlistInDb =>
                {
                    // Update the properties
                    playlistInDb.LastPlayedDate = DateTimeOffset.UtcNow;
                    playlistInDb.QueryText = query; // Update the query text

                    // Clear the old song list and add the new one
                    playlistInDb.SongsIdsInPlaylist.Clear();
                    foreach (var song in _playbackQueue)
                    {
                        playlistInDb.SongsIdsInPlaylist.Add(song.Id);
                    }

                    // You might want to add a new event or clear and add one.
                    // Let's assume you add a new one each time context is saved.
                    playlistInDb.PlayHistory.Add(new PlaylistEvent());
                });
        }
        else
        {
            // The playlist doesn't exist, so we create it for the first time.
            _logger.LogInformation("No existing session playlist found. Creating a new one.");

            var contextPlaylist = new PlaylistModel
            {
                // Id will be generated by the repo if not provided
                PlaylistName = LastSessionPlaylistName, // The constant name
                IsSmartPlaylist = !string.IsNullOrEmpty(query),
                QueryText = query,
                DateCreated = DateTimeOffset.UtcNow,
                LastPlayedDate = DateTimeOffset.UtcNow,
            };

            contextPlaylist.PlayHistory.Add(new PlaylistEvent());

            foreach (var song in _playbackQueue)
            {
                contextPlaylist.SongsIdsInPlaylist.Add(song.Id);
            }

            // Use Create, not Upsert, as we've already established it's a new entity.
            _playlistRepo.Create(contextPlaylist);
        }

        QueryBeforePlay = query;
        _logger.LogInformation("Saved playback context for query: \"{query}\"", query);
    }


    [RelayCommand]
    public void ToggleRepeatMode()
    {
        CurrentRepeatMode = (RepeatMode)(((int)CurrentRepeatMode + 1) % Enum.GetNames<RepeatMode>().Length);


        _logger.LogInformation("Repeat mode toggled to: {RepeatMode}", CurrentRepeatMode);
    }

    [RelayCommand]
    private void PlaySongFromPlaylist(PlaylistSongContext context)
    {
        return;
        if (context?.Playlist == null || context.SongToPlay == null || !context.Playlist.SongsIdsInPlaylist.Any())
        {
            _logger.LogWarning("PlaySongFromPlaylist called with invalid context.");
            return;
        }

        var playlist = context.Playlist;
        var songToPlay = context.SongToPlay;
    }

    public record PlaylistSongContext(PlaylistModelView Playlist, SongModelView SongToPlay);
    #endregion
    [RelayCommand]
    private void ClearUpcomingSongs()
    {
        if (!_playbackQueue.Any())
            return;

        var numberToKeep = _currentPlayinSongIndexInPlaybackQueue + 1;
        if (numberToKeep < PlaybackQueueSource.Count)
        {
            PlaybackQueueSource.RemoveRange(numberToKeep, PlaybackQueueSource.Count - numberToKeep);
        }

        _logger.LogInformation("Cleared all upcoming songs in the queue.");
    }

    [RelayCommand]
    public void MoveSongInQueue(Tuple<int, int> fromToIndices)
    {
        int fromIndex = fromToIndices.Item1;
        int toIndex = fromToIndices.Item2;

        if (fromIndex < 0 ||
            fromIndex >= PlaybackQueueSource.Count ||
            toIndex < 0 ||
            toIndex >= PlaybackQueueSource.Count)
            return;

        // Use the built-in Move method for efficient reordering
        var songToMove = PlaybackQueueSource.Items[fromIndex];
        PlaybackQueueSource.RemoveAt(fromIndex);
        PlaybackQueueSource.Insert(toIndex, songToMove);

        // Important: Update the current playing index if it was affected by the move
        if (_currentPlayinSongIndexInPlaybackQueue == fromIndex)
        {
            _currentPlayinSongIndexInPlaybackQueue = toIndex;
        }
        else if (fromIndex < _currentPlayinSongIndexInPlaybackQueue && toIndex >= _currentPlayinSongIndexInPlaybackQueue)
        {
            _currentPlayinSongIndexInPlaybackQueue--;
        }
        else if (fromIndex > _currentPlayinSongIndexInPlaybackQueue && toIndex <= _currentPlayinSongIndexInPlaybackQueue)
        {
            _currentPlayinSongIndexInPlaybackQueue++;
        }
    }

    public void MoveSongInQueue(int oldIndex, int newIndex)
    {
        if (oldIndex < 0 ||
            oldIndex >= _playbackQueue.Count ||
            newIndex < 0 ||
            newIndex >= _playbackQueue.Count ||
            oldIndex == newIndex)
        {
            return;
        }

        PlaybackQueueSource.Move(oldIndex, newIndex);

        // Update current playing index if affected by the move
        if (_currentPlayinSongIndexInPlaybackQueue == oldIndex)
        {
            _currentPlayinSongIndexInPlaybackQueue = newIndex;
        }
        else if (oldIndex < _currentPlayinSongIndexInPlaybackQueue && newIndex >= _currentPlayinSongIndexInPlaybackQueue)
        {
            _currentPlayinSongIndexInPlaybackQueue--;
        }
        else if (oldIndex > _currentPlayinSongIndexInPlaybackQueue && newIndex <= _currentPlayinSongIndexInPlaybackQueue)
        {
            _currentPlayinSongIndexInPlaybackQueue++;
        }

        _logger.LogInformation("Moved song from index {Old} to {New}", oldIndex, newIndex);
    }

    [ObservableProperty]
    public partial bool IsSleepTimerActive { get; set; }

    private IDisposable? _sleepTimerSubscription;

    [RelayCommand]
    public void SetSleepTimer(TimeSpan duration)
    {
        _sleepTimerSubscription?.Dispose();

        if (duration <= TimeSpan.Zero)
        {
            IsSleepTimerActive = false;
            _logger.LogInformation("Sleep timer cancelled.");
            return;
        }

        IsSleepTimerActive = true;
        _logger.LogInformation("Sleep timer set for {Duration}.", duration);

        _sleepTimerSubscription = Observable.Timer(duration, RxSchedulers.UI)
            .Subscribe(
                _ =>
                {
                    _logger.LogInformation("Sleep timer expired. Pausing playback.");
                    if (IsDimmerPlaying)
                    {
                        _audioService.PauseAsync();
                    }
                    IsSleepTimerActive = false;
                });
    }


    /// <summary>
    /// Inserts a single song to play immediately after the current one. If the queue is empty, it starts playback with
    /// this song.
    /// </summary>
    [RelayCommand]
    public void SetAsNextToPlayInQueue(SongModelView? song)
    {
        if (song == null)
            return;

        PlaybackQueueSource.Insert(_currentPlayinSongIndexInPlaybackQueue + 1, song);
    }

    /// <summary>
    /// Inserts a list of songs to play immediately after the current one. If the queue is empty, it starts playback
    /// with this new list.
    /// </summary>
    public async Task PlayNextSongsImmediatelyAsync(IEnumerable<SongModelView>? songs)
    {
        if (songs == null || !songs.Any())
            return;

        var distinctSongs = songs.Distinct().ToList();


        if (!_playbackQueue.Any() || CurrentPlayingSongView.Title == null)
        {
            if (_audioService.IsPlaying)
                _audioService.Stop();

            PlaybackQueueSource.Edit(
                updater =>
                {
                    updater.Clear();
                    updater.AddRange(distinctSongs);
                });

            _currentPlayinSongIndexInPlaybackQueue = 0;
            await PlaySongAtIndexAsync(_currentPlayinSongIndexInPlaybackQueue);
            return;
        }


        var insertIndex = _currentPlayinSongIndexInPlaybackQueue + 1;
        PlaybackQueueSource.InsertRange(distinctSongs, insertIndex);

        _logger.LogInformation("Added {Count} song(s) to play next.", distinctSongs.Count());
    }

    /// <summary>
    /// Adds a single song to the end of the current playback queue. If the queue is empty, it starts playback with this
    /// song.
    /// </summary>
    [RelayCommand]
    public void AddToQueue(SongModelView? song)
    {
        if (song == null)
            return;


        AddListOfSongsToQueueEnd(new List<SongModelView> { song });
    }

    /// <summary>
    /// Adds a list of songs to the end of the current playback queue. If the queue is empty, it starts playback with
    /// this new list.
    /// </summary>

    [RelayCommand]
    public void AddListOfSongsToQueueEnd(IEnumerable<SongModelView>? songs)
    {
        if (songs == null || !songs.Any())
            return;

        PlaybackQueueSource.AddRange(songs.Distinct());
    }

    /// <summary>
    /// Plays a song based on the specified action, implementing smart queue management.
    /// This is the main entry point for all song playback interactions.
    /// </summary>
    /// <param name="songToPlay">The song to play</param>
    /// <param name="action">The playback action that determines queue behavior</param>
    /// <param name="context">Optional: The collection context (album, playlist, search results) from which the song was selected</param>
    public async Task PlaySongWithActionAsync(
        SongModelView? songToPlay,
        PlaybackAction action,
        IEnumerable<SongModelView>? context = null)
    {
        if (songToPlay == null)
            return;

        try
        {
            switch (action)
            {
                case PlaybackAction.PlayNext:
                    await PlaySongNextAsync(songToPlay);
                    AddToQueue(songToPlay);
                    break;

                case PlaybackAction.PlayNow:
                    await PlaySongNowAsync(songToPlay, context);
                    break;

                case PlaybackAction.AddToQueue:
                    AddToQueue(songToPlay);
                    break;

                case PlaybackAction.JumpInQueue:
                    await JumpToSongInQueueAsync(songToPlay);
                    break;

                case PlaybackAction.ReplaceQueue:
                    await PlaySongAsync(songToPlay, CurrentPage.AllSongsListPage, context);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error playing song with action {Action}", action);
        }
    }

    /// <summary>
    /// Adds a song to play immediately after the current song without interrupting playback.
    /// If nothing is playing, starts playback with the song's context.
    /// If the song is already in the queue, jumps to it instead.
    /// </summary>
    private async Task PlaySongNextAsync(SongModelView songToPlay)
    {
        // Check if the song is already in the current queue
        int existingIndex = -1;
        for (int i = 0; i < _playbackQueue.Count; i++)
        {
            if (_playbackQueue[i].Id == songToPlay.Id)
            {
                existingIndex = i;
                break;
            }
        }

        if (existingIndex != -1 && _playbackQueue.Count > 0)
        {
            // Song is already in queue, jump to it instead of adding again
            _logger.LogInformation("Song '{Title}' already in queue, jumping to position {Index}", songToPlay.Title, existingIndex);
            await JumpToSongInQueueAsync(songToPlay);
            return;
        }

        // Check if playback is active
        if (!_audioService.IsPlaying || _playbackQueue.Count == 0)
        {
            // Nothing playing, start playback normally with this song's context
            await PlaySongAsync(songToPlay, CurrentPage.AllSongsListPage, new List<SongModelView> { songToPlay });
            return;
        }

        // Insert after current song
        SetAsNextToPlayInQueue(songToPlay);
        _logger.LogInformation("Added '{Title}' to play next", songToPlay.Title);

        // Show feedback to user (this will be handled by UI layer through events or properties)
        OnSongAddedToQueue?.Invoke(this, $"Added {songToPlay.Title} to play next");
    }

    /// <summary>
    /// Stops current playback, clears queue, and plays the selected song with its context.
    /// This is typically triggered by long-press or explicit "PlayAsync Now" action.
    /// </summary>
    private async Task PlaySongNowAsync(SongModelView songToPlay, IEnumerable<SongModelView>? context)
    {
        // Build context if not provided
        var contextSongs = context?.ToList() ?? new List<SongModelView> { songToPlay };

        // Stop current playback
        if (_audioService.IsPlaying)
        {
            _audioService.Stop();
        }

        // Find the song in the context
        int startIndex = contextSongs.FindIndex(s => s.Id == songToPlay.Id);
        if (startIndex == -1)
        {
            // Song not in context, create a single-song context
            contextSongs = new List<SongModelView> { songToPlay };
            startIndex = 0;
        }

        // Clear and rebuild queue
        await StartNewPlaybackQueue(contextSongs, startIndex, CurrentTqlQuery);

        _logger.LogInformation("Playing '{Title}' now, queue cleared and rebuilt", songToPlay.Title);
        OnSongPlayingNow?.Invoke(this, $"Playing {songToPlay.Title}");
    }

    /// <summary>
    /// Event fired when a song is added to the queue (for UI feedback like toasts/snackbars)
    /// </summary>
    public event EventHandler<string>? OnSongAddedToQueue;

    /// <summary>
    /// Event fired when a song starts playing now (for UI feedback)
    /// </summary>
    public event EventHandler<string>? OnSongPlayingNow;


    /// <summary>
    /// A new helper method to route playback state changes to the correct handler. This is the target of our main
    /// PlaybackStateChanged subscription.
    /// </summary>
    public SongModelView? SongToScrobble;

    protected virtual async Task HandlePlaybackStateChange(PlaybackEventArgs args)
    {
        PlayType? state = StatesMapper.Map(args.EventType);

        switch (state)
        {
            case PlayType.Play:
                await OnPlaybackStarted(args);
                LoadAllAudioDevices();
                break;

            case PlayType.Resume:
                await OnPlaybackResumed(args);
                LoadAllAudioDevices();
                break;

            case PlayType.Pause:
                //OnPlaybackPaused(args);
                break;
        }
    }

    private void OnFolderScanStarted(PlaybackStateInfo info)
    {
        _stateService.SetCurrentLogMsg("Folder scan Started", DimmerLogLevel.Success);


        IsAppScanning = true;
    }


    private async Task OnPlayBackErrorOccured(PlaybackEventArgs x)
    {
        _logger.LogError(message: x.EventType.ToString());
    }

    private void SetLatestDeviceLog(AppLogEntryView model)
    {
        RxSchedulers.UI.ScheduleTo(() =>
        {
            LatestAppLog = model;
            LatestScanningLog = model.Message;
            _logger.LogInformation("Device Log: {Log}", model.Message);

        });
    }
    public virtual void SetlatestDevicelog()
    {
    }

    [ObservableProperty] public partial string CurrentPlaybackQuery { get; set; }

    [ObservableProperty]
    public partial bool IsAppScanning { get; set; }

    [ObservableProperty]
    public partial bool IsAppLoadingCovers { get; set; }

    private Random _random = new();

    public bool IsProgrammaticSeek;
    [RelayCommand]
    public async Task SeekTrackPositionAsync(double positionSeconds)
    {
        _logger.LogDebug("SeekTrackPositionAsync called by UI to: {PositionSeconds}s", positionSeconds);

        await _audioService.SeekAsync(positionSeconds);
    }

    [RelayCommand]
    public void SetNormalPitch()
    {
        AudioService.SetPitchAndSpeed(0f, 1.0f);
        AudioService.EnableReverb(false);


    }

    [RelayCommand]
    public void SetNightCore()
    {
        // "Nightcore" Mode (Fast & High Pitch)
        AudioService.SetPitchAndSpeed(3f, 1.25f);

        AudioService.EnableReverb(false);
    }
    [RelayCommand]
    public void ToggleEqualizer()
    {
        IsEqualizerEnabled = !IsEqualizerEnabled;

        AudioService.EnableEqualizer(IsEqualizerEnabled);

    }

    [ObservableProperty]
    public partial bool IsEqualizerEnabled { get; set; }

    [RelayCommand]
    public void SetSlowed()
    {
        _audioService.SetPlaybackMode(PlaybackModeEnum.Slowed);

    }

    public async Task RequestSeekPercentage(double percentage)
    {
        if (CurrentTrackDurationSeconds > 0)
        {
            double targetSeconds = percentage * CurrentTrackDurationSeconds;
            await SeekTrackPositionAsync(targetSeconds);
        }
    }


    public void SetVolumeLevel(double newVolume)
    {
        newVolume = Math.Clamp(newVolume, 0.0, 1.0);
        _audioService.SetVolume(newVolume);
        _logger.LogDebug("SetVolumeLevel called by UI to: {Volume}", newVolume);
    }

    [RelayCommand]
    public void IncreaseVolumeLevel() { SetVolumeLevel(DeviceVolumeLevel + 0.05); }

    [RelayCommand]
    public void DecreaseVolumeLevel() { SetVolumeLevel(DeviceVolumeLevel - 0.05); }


    public void SetSelectedArtist(ArtistModelView? artist, bool IncludeSongsInAlbum = false)
    {
        if (artist is null)
        {
            return;
        };
        SelectedArtist = artist;
        if (artist.SongsByArtist is null || artist.SongsByArtist?.Count < 1)
            SelectedArtist.RefreshAlbumAndSongsFromDB(RealmFactory, IncludeSongsInAlbum: IncludeSongsInAlbum);
    }
    public async Task<bool> SelectedArtistAndNavtoPage(SongModelView? song)
    {
        song ??= CurrentPlayingSongView;
        if (song is null)
        {
            return false;
        }

        var allArts = song.OtherArtistsName.Split(", ");

        _logger.LogTrace("SelectedArtistAndNavtoPage called with song: {SongTitle}", song.Title);
        var result = await Shell.Current.DisplayActionSheetAsync("Select Action", "Cancel", null, allArts);
        if (result == "Cancel" || string.IsNullOrEmpty(result))
            return false;


        var realm = RealmFactory.GetRealmInstance();
        var artDb = realm.All<ArtistModel>().ToList().FirstOrDefault(x => x.Name == result);

        DeviceStaticUtils.SelectedArtistOne = artDb.ToArtistModelView();


        return true;
    }



    [RelayCommand]
    public void LoadInSongsAndEvents()
    {
        //Task.Run(() => libService.LoadInSongsAndEvents());
    }

    [RelayCommand]
    protected void AddMusicFolderByPassingToService(string folderPath)
    {
        _logger.LogInformation("User requested to add music folder.");
        _stateService.SetCurrentState(new PlaybackStateInfo(DimmerUtilityEnum.FolderAdded, folderPath, null, null));
        IsAppScanning = true;
        _ = Task.Run(() => _folderMgtService.AddFolderToWatchListAndScan(folderPath));
    }

    [ObservableProperty]
    public partial ObservableCollection<PlaylistModelView> Playlists { get; set; } = new();

    [RelayCommand]
    public void SetSelectedPlaylist(PlaylistModelView playlist)
    {

        var playlistsFromDb = _playlistRepo.GetById(playlist.Id);

        SelectedPlaylist = playlistsFromDb?.ToPlaylistModelView();
        var realm = RealmFactory.GetRealmInstance();
        foreach (var songId in SelectedPlaylist.SongsIdsInPlaylist)
        {
            SelectedPlaylist.SongsInPlaylist ??= new();

            var songView = realm.Find<SongModel>(songId).ToSongModelView();

            SelectedPlaylist.SongsInPlaylist.Add(songView);
        }
    }


    [ObservableProperty]
    public partial Dictionary<SongModel, List<DimmerPlayEvent>>? SongToEventsDict { get; set; }


    public void UpdatePlaylistDescription(PlaylistModelView? playlist, string newDescription)
    {
        if (playlist == null)
            return;
        _playlistRepo.Update(
            playlist.Id,
            pl =>
            {
                pl.Description = newDescription;
            });
        var songIdInPl = playlist.SongsIdsInPlaylist?.ToList();
        if (songIdInPl == null || songIdInPl.Count > 0)
            return;
        foreach (var songId in songIdInPl)
        {
            var songInDb = songRepo.GetById(songId);

            if (songInDb == null)
                continue;

            songInDb.UserNotes.Add(new UserNoteModel() { UserMessageText = newDescription, });
        }


    }


    [RelayCommand]
    public void DeletePlaylist(PlaylistModelView? playlist)
    {
        if (playlist == null)
            return;
        _playlistRepo.Delete(playlist.ToPlaylistModel());
        Playlists.Remove(playlist);
    }

    public void RenamePlaylist(ObjectId plId, string newName)
    {
        var pl = _playlistRepo.GetById(plId);
        if (pl == null)
            return;
        pl.PlaylistName = newName;

        _playlistRepo.Update(
            plId,
            pl =>
            {
                pl.PlaylistName = newName;
            });
    }


    [RelayCommand]
    public async Task ReScanMusicFolderByPassingToService(string folderPath)
    {
        var uniqueFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        _logger.LogInformation("User requested to add music folder.");


        await _folderMgtService.ReScanFolder(folderPath);

        _stateService.SetCurrentState(new PlaybackStateInfo(DimmerUtilityEnum.FolderReScanned, folderPath, null, null));
    }

    public void AddMusicFoldersByPassingToService(List<string> folderPaths)
    {
        _logger.LogInformation("User requested to add music folder.");
        _folderMgtService.AddManyFoldersToWatchListAndScan(folderPaths);
    }

    public void ViewAlbumDetails(AlbumModelView albumView)
    {
        SelectedAlbum = albumView;
        SearchToTQL(TQlStaticMethods.SetQuotedSearch("album", albumView.Name));
    }

    [ObservableProperty]
    public partial bool IsNextLineEmpty { get; set; }


    [RelayCommand]
    public async Task RetroactivelyLinkArtists()
    {
        await Shell.Current
            .DisplayAlertAsync(
                "Process Started",
                "Starting to link artists for all songs. This may take a moment. The app might be a bit slow.",
                "OK");

        var stopwatch = new Stopwatch();
        stopwatch.Start();

        await Task.Run(
            () =>
            {
                if (RealmFactory is null)
                {
                    _logger.LogError("RealmFactory is not available.");
                    return;
                }
                var realm = RealmFactory.GetRealmInstance();
                if (realm is null)
                {
                    _logger.LogError("Failed to get Realm instance.");
                    return;
                }


                _logger.LogInformation("Searching for songs with unlinked artists...");
                var songsToFix = realm.All<SongModel>().Filter("ArtistToSong.@count == 0").ToList();

                if (songsToFix.Count == 0)
                {
                    _logger.LogInformation(
                        "No songs found that require artist linking. Database is already up-to-date!");

                    RxSchedulers.UI.ScheduleTo(
                        async () =>
                        {
                            await Shell.Current
                                .DisplayAlertAsync(
                                    "All Done!",
                                    "No songs needed fixing. Everything is already linked correctly.",
                                    "OK");
                        });
                    return;
                }

                _logger.LogInformation("Found {SongCount} songs to process.", songsToFix.Count);


                var allArtistNames = songsToFix
                .Select(s => s.ArtistName)
                    .Concat(
                        songsToFix.SelectMany(
                                s => (s.OtherArtistsName ?? "").Split(
                                    new[] { ", " },
                                    StringSplitOptions.RemoveEmptyEntries)))
                    .Where(name => !string.IsNullOrEmpty(name))
                    .Distinct()
                    .ToList();

                _logger.LogInformation(
                    "Found {ArtistCount} unique artist names to look up in the database.",
                    allArtistNames.Count);


                var artistClauses = Enumerable.Range(0, allArtistNames.Count).Select(i => $"Name == ${i}");
                var artistQueryString = string.Join(" OR ", artistClauses);
                var artistQueryArgs = allArtistNames.Select(name => (QueryArgument)name).ToArray();

                var artistsFromDb = realm.All<ArtistModel>()
                    .Filter(artistQueryString, artistQueryArgs)
                    .ToDictionary(a => a.Name);

                _logger.LogInformation(
                    "Successfully fetched {ArtistCount} matching Artist objects from the database.",
                    artistsFromDb.Count);


                _logger.LogInformation("Beginning database write transaction to link artists...");
                realm.Write(
                    () =>
                    {
                        foreach (var song in songsToFix)
                        {
                            var namesForThisSong = new List<string> { song.ArtistName }.Concat(
                                (song.OtherArtistsName ?? "").Split(
                                    new[] { ", " },
                                    StringSplitOptions.RemoveEmptyEntries))
                                .Where(name => !string.IsNullOrEmpty(name))
                                .Distinct();


                            song.ArtistToSong.Clear();

                            foreach (var artistName in namesForThisSong)
                            {
                                if (artistsFromDb.TryGetValue(artistName, out var artistModel))
                                {
                                    song.ArtistToSong.Add(artistModel);
                                }
                                else
                                {
                                    _logger.LogWarning(
                                        "Could not find artist '{ArtistName}' in the database to link to song '{SongTitle}'.",
                                        artistName,
                                        song.Title);
                                }
                            }
                        }
                    });

                stopwatch.Stop();
                _logger.LogInformation(
                    "Successfully linked artists for {SongCount} songs in {ElapsedMilliseconds} ms.",
                    songsToFix.Count,
                    stopwatch.ElapsedMilliseconds);


                RxSchedulers.UI.ScheduleTo(
                    async () =>
                    {
                        await Shell.Current
                            .DisplayAlertAsync(
                                "Success!",
                                $"Successfully updated {songsToFix.Count} songs in {stopwatch.Elapsed.TotalSeconds:F2} seconds.",
                                "Awesome!");
                    });
            });
    }



    [RelayCommand]
    public void LoadAllAlbumsFromOurDatabase()
    {
        var db = RealmFactory.GetRealmInstance();
        var allAlbs = db.All<AlbumModel>().ToList().OrderBy(a => a.Name).ToList();
        AllAlbumsInDb?.Clear();
        AllAlbumsInDb = new ObservableCollection<AlbumModelView>();
        foreach (var alb in allAlbs)
        {

            AllAlbumsInDb.Add(alb.ToAlbumModelView());
        }
        _logger.LogInformation("Loaded {AlbumCount} albums from the database.", AllAlbumsInDb.Count);
    }


    [ObservableProperty]
    public partial ObservableCollection<AlbumModelView>? AllAlbumsInDb { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<ArtistModelView>? AllArtistsInDb { get; set; }

    [ObservableProperty]
    public partial DimmerStats? SongListeningStreak { get; set; }

    [ObservableProperty]
    public partial DimmerStats? SongEvergreenScore { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats>? SongWeekdayVsWeekend { get; set; }



    [RelayCommand]
    public async Task LoadStatsForSpecificSong(SongModelView? song)
    {
        song ??= SelectedSong;
        if (song is null) return;

        var realm = RealmFactory.GetRealmInstance();
        // Phase 1: Data Preparation
        var scrobblesInPeriod = realm.Find<SongModel>(song.Id)?.PlayHistory
            //.Where(p => p.EventDate >= startDate && p.EventDate < endDate &&
            //            (p.PlayType == (int)PlayType.PlayAsync || p.PlayType == (int)PlayType.Completed))
            //.OrderBy(p => p.EventDate) // Important for sequential analysis
            .ToList();
        var allSongs = realm.All<SongModel>().ToList();
        var allDimmsForSong = scrobblesInPeriod?.AsEnumerable().Select(x => x.ToDimmerPlayEventView());
        _reportGenerator = new ListeningReportGenerator(allSongs, allDimmsForSong, _logger, RealmFactory);

    }


    [ObservableProperty]
    public partial DateTimeOffset StatsReportEndDate { get; set; }
    [ObservableProperty]
    public partial DateTimeOffset StatsReportStartDate { get; set; }
    [RelayCommand]
    private async Task GenerateWeeklyReportAsync()
    {
        // clear all the stats first
        ClearSingleSongStats();

        IsLoading = true;
        try
        {
            // Define the period for a weekly report ending today
            StatsReportEndDate = DateTimeOffset.UtcNow.Date.AddDays(1); // To include all of today
            StatsReportStartDate = StatsReportEndDate.AddDays(-7);


            var reportData = await _reportGenerator.GenerateReportAsync(StatsReportStartDate, StatsReportEndDate);
            if (reportData)
            {
                // Find each stat by its title and assign it to the correct property.
                // Use FirstOrDefault to avoid exceptions if a stat isn't generated.
                TotalScrobblesStat = _reportGenerator.GetTotalScrobbles();

                TopTracks = _reportGenerator.GetTopTracks();
                TopArtists = _reportGenerator.GetTopArtists();
                TopAlbums = _reportGenerator.GetTopAlbums();

                ListeningClockData = _reportGenerator.GetListeningClock();

                MusicByDecadeData = _reportGenerator.GetMusicByDecade();


                // --- Unique Count Cards (NEW) ---
                UniqueTracksStat = _reportGenerator.GetUniqueTracks();
                UniqueArtistsStat = _reportGenerator.GetUniqueArtists();
                UniqueAlbumsStat = _reportGenerator.GetUniqueAlbums();

                // --- Listening Fingerprint (NEW) ---
                ConsistencyStat = _reportGenerator.GetConsistence();
                DiscoveryRateStat = _reportGenerator.GetDiscoveryRate();
                VarianceStat = _reportGenerator.GetVariance();
                ConcentrationStat = _reportGenerator.GetConcentration();
                ReplayRateStat = _reportGenerator.GetReplayRate();

                // --- Quick Facts (NEW) ---
                TotalListeningTimeStat = _reportGenerator.GetTotalListeningTime();
                AverageScrobblesPerDayStat = _reportGenerator.GetAverageScrobblesDay();
                MostActiveDayStat = _reportGenerator.GetMostActiveDay();

                // --- Advanced Plots (NEW) ---
                ListeningConcentrationStat = _reportGenerator.GetListeningConcentration();
                EddingtonNumberStat = _reportGenerator.GetMusicEddingtonNumber();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to generate weekly report.");
            // Handle error, maybe show a message to the user
        }
        finally
        {
            IsLoading = false;
        }
    }

    #region Main Cards & Charts
    [ObservableProperty]
    public partial DimmerStats? TotalScrobblesStat { get; set; }

    [ObservableProperty]
    public partial DimmerStats? ListeningClockData { get; set; }

    [ObservableProperty]
    public partial DimmerStats? MusicByDecadeData { get; set; }

    [ObservableProperty]
    public partial DimmerStats? TopTagsEvolutionData { get; set; }
    #endregion

    #region Top Lists
    [ObservableProperty]
    public partial List<DimmerStats>? TopTracks { get; set; }

    [ObservableProperty]
    public partial List<DimmerStats>? TopArtists { get; set; }

    [ObservableProperty]
    public partial List<DimmerStats>? TopAlbums { get; set; }
    #endregion

    #region Unique Count Cards
    [ObservableProperty]
    public partial DimmerStats? UniqueTracksStat { get; set; }

    [ObservableProperty]
    public partial DimmerStats? UniqueArtistsStat { get; set; }

    [ObservableProperty]
    public partial DimmerStats? UniqueAlbumsStat { get; set; }
    #endregion

    #region Listening Fingerprint
    [ObservableProperty]
    public partial DimmerStats? ConsistencyStat { get; set; }

    [ObservableProperty]
    public partial DimmerStats? DiscoveryRateStat { get; set; }

    [ObservableProperty]
    public partial DimmerStats? VarianceStat { get; set; }

    [ObservableProperty]
    public partial DimmerStats? ConcentrationStat { get; set; }

    [ObservableProperty]
    public partial DimmerStats? ReplayRateStat { get; set; }
    #endregion

    #region Quick Facts
    [ObservableProperty]
    public partial DimmerStats? TotalListeningTimeStat { get; set; }

    [ObservableProperty]
    public partial DimmerStats? AverageScrobblesPerDayStat { get; set; }

    [ObservableProperty]
    public partial DimmerStats? MostActiveDayStat { get; set; }
    #endregion

    #region Advanced Plots
    [ObservableProperty]
    public partial DimmerStats? ListeningConcentrationStat { get; set; } // Pareto

    [ObservableProperty]
    public partial DimmerStats? EddingtonNumberStat { get; set; }
    #endregion

    private ListeningReportGenerator _reportGenerator;

    [ObservableProperty]
    public partial List<DimmerStats> ReportData { get; set; }



    private void ClearSingleSongStats()
    {
        SongPlayTypeDistribution = null;
        SongPlayDistributionByHour = null;
        SongPlayHistoryOverTime = null;
        SongDropOffPoints = null;
        SongWeeklyOHLC = null;
        SongBingeFactor = null;
        SongAverageListenThrough = null;
        TotalScrobblesStat = null;

        TopTracks = null;
        TopArtists = null;
        TopAlbums = null;

        ListeningClockData = null;

        MusicByDecadeData = null;
        TopTagsEvolutionData = null;


        // --- Unique Count Cards (NEW) ---
        UniqueTracksStat = null;
        UniqueArtistsStat = null;
        UniqueAlbumsStat = null;

        // --- Listening Fingerprint (NEW) ---
        ConsistencyStat = null;
        DiscoveryRateStat = null;
        VarianceStat = null;
        ConcentrationStat = null;
        ReplayRateStat = null;

        // --- Quick Facts (NEW) ---
        TotalListeningTimeStat = null;
        AverageScrobblesPerDayStat = null;
        MostActiveDayStat = null;

        // --- Advanced Plots (NEW) ---
        ListeningConcentrationStat = null;
        EddingtonNumberStat = null;


        SongListeningStreak = null;
    }


    [RelayCommand]
    public async Task UpdateFolderPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return;
        _logger.LogInformation("Requesting to update folder path: {Path}", path);

        // update in observable collection
        var index = FolderPaths.IndexOf(path);
        if (index >= 0)
        {
            FolderPaths[index] = path;
        }

        await _folderMgtService.UpdateFolderInWatchListAsync(path);

    }

    [RelayCommand]
    public void DeleteFolderPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return;
        _logger.LogInformation("Requesting to delete folder path: {Path}", path);
        FolderPaths.Remove(path);
        _folderMgtService.RemoveFolderFromWatchListAsync(path);


        ReloadFolderPaths();
    }


    [RelayCommand]
    public void RateSong(int newRating)
    {


    }

    [RelayCommand]
    public void ToggleArtistAsFavorite(ArtistModelView artist)
    {
        artist.IsFavorite = !artist.IsFavorite;
        BaseAppFlow.UpsertArtist(artist.ToArtistModel()!);
    }


    [RelayCommand]
    public void ToggleAlbumAsFavorite(AlbumModelView album)
    {
        album.IsFavorite = !album.IsFavorite;
        BaseAppFlow.UpsertAlbum(album.ToAlbumModel());
    }

    [RelayCommand]
    public async Task RemoveSongFromFavoriteAsync(SongModelView concernedSong)
    {
        try
        {
            concernedSong.IsFavorite = false;
            concernedSong.ManualFavoriteCount = 0;
            concernedSong.NumberOfTimesFaved = 0;

            var realm = RealmFactory.GetRealmInstance();
            var song = realm.Find<SongModel>(concernedSong.Id);
            if (song is not null)
            {
                await realm.WriteAsync(() =>
                {
                    song.IsFavorite = false;
                    song.ManualFavoriteCount = 0;
                    song.NumberOfTimesFaved = 0;
                });
                await lastfmService.UnloveTrackAsync(concernedSong);
            }

        }
        catch (Exception ex)
        {

            _logger.LogError(ex, ex.Message);
        }
    }

    [RelayCommand]
    public async Task AddFavoriteRatingToSongAsync(SongModelView songModel)
    {
        if (songModel is null || songModel.Id == ObjectId.Empty)
        {
            _logger.LogWarning("AddFavoriteRatingToSong called with invalid parameters.");
            return;
        }

        try
        {
            // mark locally for UI
            songModel.IsFavorite = true;

            // record event (favorited)
            await BaseAppFlow.UpdateDatabaseWithPlayEvent(
                songModel,
                StatesMapper.Map(DimmerPlaybackState.Favorited),
                CurrentTrackPositionSeconds);


            songModel.ManualFavoriteCount++;


            songModel.NumberOfTimesFaved =
                songModel.ManualFavoriteCount + (songModel.PlayCompletedCount / 4);



            var realm = RealmFactory.GetRealmInstance();
            var song = realm.Find<SongModel>(songModel.Id);
            if (song is not null)
            {
                await realm.WriteAsync(() =>
                {
                    song.IsFavorite = songModel.IsFavorite;
                    song.ManualFavoriteCount = songModel.ManualFavoriteCount;
                    song.NumberOfTimesFaved = songModel.NumberOfTimesFaved;
                });
            }

            // network side effect only once per manual first love
            if (songModel.ManualFavoriteCount == 1)
            {
                await lastfmService.LoveTrackAsync(songModel);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to favorite {SongTitle}", songModel.Title);
        }
    }


    /// <summary>
    /// Creates a Playlist with given name and songs to it
    /// </summary>
    /// <param name="playlistName"></param>
    /// <param name="songsToAdd"></param>
    /// <param name="PlQuery"></param>
    /// <returns></returns>
    public async Task AddToPlaylistAsync(string playlistName, IEnumerable<SongModelView> songsToAdd, string PlQuery)
    {
        if (string.IsNullOrEmpty(playlistName) || songsToAdd == null || !songsToAdd.Any())
        {
            _logger.LogWarning("AddToPlaylistAsync called with invalid parameters.");
            return;
        }

        _logger.LogInformation(
            "Attempting to add {Count} songs to playlist '{PlaylistName}'.",
            songsToAdd.Count(),
            playlistName);


        var matchingPlaylists = _playlistRepo.Query(p => p.PlaylistName == playlistName);
        var targetPlaylist = matchingPlaylists.FirstOrDefault();


        if (targetPlaylist == null)
        {
            _logger.LogInformation(
                "Playlist '{PlaylistName}' not found. Creating it as a new manual playlist.",
                playlistName);
            var newPlaylistModel = new PlaylistModel { PlaylistName = playlistName, IsSmartPlaylist = false };
            var realm = RealmFactory.GetRealmInstance();
            await realm.WriteAsync(
                async () =>
                {
                    newPlaylistModel.Id = ObjectId.GenerateNewId();
                    newPlaylistModel.DateCreated = DateTimeOffset.UtcNow;
                    newPlaylistModel.LastPlayedDate = DateTimeOffset.UtcNow;
                    newPlaylistModel.QueryText = PlQuery;
                    var songIds = songsToAdd.Select(s => s.Id).Distinct();
                    newPlaylistModel.SongsIdsInPlaylist.AddRange(songIds);


                    var pl = realm.Add(newPlaylistModel, true);

                    foreach (var id in songIds)
                    {
                        var songInDb = realm.Find<SongModel>(id);
                        songInDb.PlaylistsHavingSong.Add(pl);
                    }

                });
            foreach (var song in songsToAdd)
            {
                await SaveUserNoteToSong(song, playlistName);


            }
            return;
        }


        if (targetPlaylist.IsSmartPlaylist)
        {
            _logger.LogWarning(
                "Cannot manually add songs to the smart playlist '{PlaylistName}'. Change its query instead.",
                playlistName);

            return;
        }


        var songIdsToAdd = songsToAdd.Select(s => s.Id).ToHashSet();

        var _realm = RealmFactory.GetRealmInstance();
        await _realm.WriteAsync(() =>
        {

            foreach (var id in songIdsToAdd)
            {
                var songInDb = _realm.Find<SongModel>(id);
                songInDb.PlaylistsHavingSong.Add(targetPlaylist);
            }

        });
        var pl = _playlistRepo.Update(
             targetPlaylist.Id,
             livePlaylist =>
             {
                 int songsAddedCount = 0;
                 foreach (var songId in songIdsToAdd)
                 {
                     if (!livePlaylist.SongsIdsInPlaylist.Contains(songId))
                     {
                         livePlaylist.SongsIdsInPlaylist.Add(songId);
                         songsAddedCount++;
                     }

                 }
                 _logger.LogInformation(
                     "Successfully added {Count} new songs to manual playlist '{PlaylistName}'.",
                     songsAddedCount,
                     playlistName);
             });
    }

    private bool _disposed = false;


    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        if (disposing)
        {
            // Cancel background caching operations
            _backgroundCachingCts?.Cancel();
            _backgroundCachingCts?.Dispose();
            _backgroundCachingCts = null;


            _playEventSource.Dispose();

            _subsMgr.Dispose();
            CompositeDisposables.Dispose();

        }

        _disposed = true;
    }

    public virtual void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
        _historyDisposable.Dispose();
        CompositeDisposables?.Dispose();


        _historyRealm?.Dispose();
        _historyRealm = null;


    }

    public void RaisePropertyChanging(System.ComponentModel.PropertyChangingEventArgs args)
    { OnPropertyChanging(args); }

    public void RaisePropertyChanged(PropertyChangedEventArgs args) { OnPropertyChanged(args); }

    [ObservableProperty]
    public partial double ArtistLoyaltyIndex { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<ArtistModelView> MyCoreArtists { get; set; }

    [ObservableProperty]
    public partial (DateTimeOffset Date, int PlayCount) ArtistBingeScore { get; set; }

    [ObservableProperty]
    public partial SongModelView SongThatHookedMeOnAnArtist { get; set; }


    public ReadOnlyObservableCollection<DimmerPlayEventView> PlayEventsByTimeChartData { get; private set; }


    public ReadOnlyObservableCollection<DimmerPlayEventView> PlaysByDurationChartData { get; private set; }


    [ObservableProperty]
    public partial ObservableCollection<DimmerStats>? SongPlayTypeDistribution { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats>? SongPlayDistributionByHour { get; set; }

    [ObservableProperty]
    public partial DimmerStats SongBingeFactor { get; set; }

    [ObservableProperty]
    public partial DimmerStats SongAverageListenThrough { get; set; }

    [ObservableProperty]
    public partial DimmerStats SongsFirstImpression { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats>? SongPlayHistoryOverTime { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats>? SongDropOffPoints { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats>? SongWeeklyOHLC { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats>? TopSongsLastMonth { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats>? MostSkippedSongs { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats>? ArtistsByHighestSkipRate { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats> TopBurnoutSongs { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats> TopRediscoveredSongs { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats> TopArtistsByVariety { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats> TopGenresByListeningTime { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats> OverallListeningByDayOfWeek { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats> DailyListeningVolume { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats> DeviceUsageByTopArtists { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats> GenrePopularityOverTime { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats> DailyListeningTimeRange { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats> SongProfileBubbleChart { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DimmerStats> DailyListeningRoutineOHLC { get; set; }

    [ObservableProperty]
    public partial double LyricsProgressValue { get; set; }

    [ObservableProperty]
    public partial string LyricsProgressText { get; set; }




    public async Task LoadAllSongsLyricsFromOnlineAsync(CancellationTokenSource _lyricsCts)
    {
        var lp = new Progress<LyricsProcessingProgress>(progress =>
        {
            // Update the progress value as a double (0.0 to 1.0)
            LyricsProgressValue = progress.TotalCount > 0
                ? (double)progress.ProcessedCount / progress.TotalCount
                : 0;

            LyricsProgressText = $"Processing lyrics: {progress.ProcessedCount}/{progress.TotalCount} ({progress.CurrentFile})";

            LatestAppLog = new AppLogEntryView()
            {
                Message = LyricsProgressText,
                ProgressValue = progress.ProcessedCount,
                ProgressTotal = progress.TotalCount
            };
        });

        await SongDataProcessor.ProcessLyricsAsync(
            this,
            RealmFactory,
            _lyricsMetadataService,
            lp,
            _lyricsCts.Token);
    }




    public record QueryComponents(
            Func<SongModelView, bool>? Predicate,
            IComparer<SongModelView> Comparer,
            LimiterClause? Limiter);


    [ObservableProperty]
    public partial bool IsFindingDuplicates { get; set; }

    [ObservableProperty]
    public partial bool UseTitleCriteria { get; set; } = true;

    [ObservableProperty]
    public partial bool UseArtistCriteria { get; set; }

    [ObservableProperty]
    public partial bool UseAlbumCriteria { get; set; }

    [ObservableProperty]
    public partial bool UseDurationCriteria { get; set; } = true;

    [ObservableProperty]
    public partial bool UseFileSizeCriteria { get; set; } = true;

    private CancellationTokenSource _findDuplicatesCts;
    [RelayCommand]
    public async Task FindDuplicatesForSongAsync(SongModelView song)
    {
        if (song == null) return;

        // For simplicity, you might use a predefined criteria or pop a small dialog
        // to let the user choose the criteria for this specific search.
        var criteria = DuplicateCriteria.Title | DuplicateCriteria.Artist | DuplicateCriteria.Duration;

        IsBusy = true;
        try
        {
            // This call is fast, so Task.Run might be optional but is still good practice.
            var result = await Task.Run(() => _duplicateFinderService.FindDuplicatesForSong(song, criteria));

            if (result.DuplicateSets.Count == 0)
            {
                if (CurrentPageEnum == CurrentPage.SingleSongPage)
                {
                    _stateService.SetCurrentLogMsg(
                         $"No duplicates found for '{song.Title}'.", DimmerLogLevel.Info);
                }
                return;
            }
            IsDuplicateFound = true;
            _duplicateSource.Clear();
            _duplicateSource.AddRange(result.DuplicateSets);

            await Task.Delay(4000);
            IsDuplicateFound = false;
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogInformation($"Duplicate find operation was canceled. {ex.Message}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to find duplicates.");
            // Optionally, display an error message to the user
            _stateService.SetCurrentLogMsg(
            $"Error when searching duplicates for {song.Title} {Environment.NewLine}Error: {ex.Message}",
            DimmerLogLevel.Info);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void SaveUpdatedActionForDuplicate(DuplicateItemViewModel dItemVM)
    {
        _duplicateSource.Edit(innerList =>
        {
            var dupSetVM = _duplicateSource.Items.FirstOrDefault(x => x.Items.Contains(dItemVM));
            var ind = dupSetVM?.Items.FirstOrDefault(item => item.Id == dItemVM.Id);

            dupSetVM?.Items?.Replace(ind, dItemVM);
            innerList?.Replace(dupSetVM, dupSetVM);

        });
    }

    [RelayCommand]
    private async Task FindDuplicatesAsync()
    {
        var criteria = DuplicateCriteria.None;
        if (UseTitleCriteria)
            criteria |= DuplicateCriteria.Title;
        if (UseArtistCriteria)
            criteria |= DuplicateCriteria.Artist;
        if (UseAlbumCriteria)
            criteria |= DuplicateCriteria.Album;
        if (UseDurationCriteria)
            criteria |= DuplicateCriteria.Duration;
        if (UseFileSizeCriteria)
            criteria |= DuplicateCriteria.FileSize;


        if (criteria == DuplicateCriteria.None)
        {
            await Shell.Current
                .DisplayAlertAsync("No Criteria", "Please select at least one field to check for duplicates.", "OK");
            return;
        }

        IsFindingDuplicates = true;
        _findDuplicatesCts = new CancellationTokenSource();
        try
        {
            var progress = new Progress<string>(
            message =>
            {
                LatestAppLog?.Message = message;
            });

            // 2. Call the new flexible service method
            DuplicateSearchResult? result = await Task.Run(() => _duplicateFinderService.FindDuplicates(criteria, progress));
            //DuplicateSearchResult? result = _duplicateFinderService.FindDuplicates(criteria, progress);
            if (result.DuplicateSets.Count > 0)
            {
                IsDuplicateFound = true;

                _duplicateSource.Edit(innerList =>
                {
                    innerList.Clear();
                    innerList.AddRange(result.DuplicateSets);
                });
            }
            else
            {
                IsDuplicateFound = false;
                _duplicateSource.Edit(innerList =>
                {
                    innerList.Clear();

                });
            }

        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Duplicate find operation was canceled.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to find duplicates.");
            // Optionally, display an error message to the user
            await Shell.Current.DisplayAlertAsync("Error", "An unexpected error occurred while searching for duplicates.", "OK");
        }



    }

    [ObservableProperty]
    public partial bool IsDuplicateFound { get; set; }

    [ObservableProperty]
    public partial bool IsAboutToConsolidateDupes { get; set; }
    [RelayCommand]
    private void CancelFindDuplicates()
    {
        _findDuplicatesCts?.Cancel();
    }
    [RelayCommand]
    public void ClearDuplicateResults() { _duplicateSource.Clear(); }

    [RelayCommand]
    public async Task ApplyDuplicateActionsAsync()
    {
        var setsWithDeletions = DuplicateSets
       .Where(set => set.Items.Any(item => item.Action == DuplicateAction.Delete))
            .ToList();

        var itemsToDelete = setsWithDeletions
            .SelectMany(set => set.Items)
            .Where(item => item.Action == DuplicateAction.Delete)
            .ToList();

        if (itemsToDelete.Count == 0)
            return;

        var deletedCount = await _duplicateFinderService.ResolveDuplicatesAsync(itemsToDelete);
        _logger.LogInformation("Successfully resolved duplicates, deleting {Count} items.", deletedCount);
        _duplicateSource.RemoveMany(setsWithDeletions);

        await ShowNotification($"{deletedCount} duplicate songs have been removed.");

        //var itemsToDelete = DuplicateSets
        //    .SelectMany(set => set.Items)
        //    .Where(item => item.Action == DuplicateAction.Delete)
        //    .ToList();

        //if (itemsToDelete.Count==0)
        //    return;

        //var deletedCount = await _duplicateFinderService.ResolveDuplicatesAsync(itemsToDelete);
        //_logger.LogInformation("Successfully resolved duplicates, deleting {Count} items.", deletedCount);


        //_searchQuerySubject.OnNext(CurrentTqlQuery);

        //// Clear the local list of duplicate sets
        //await ShowNotification($"{deletedCount} duplicate songs have been removed.");
    }


    [ObservableProperty]
    public partial bool IsCheckingFilePresence { get; set; }

    [ObservableProperty]
    public partial LibraryValidationResult? ValidationResult { get; set; }
    [RelayCommand]
    private async Task ValidateLibraryAsync()
    {
        if (IsCheckingFilePresence)
            return;

        IsCheckingFilePresence = true;
        _logger.LogInformation("Starting library validation...");


        try
        {
            // --- MODIFIED: Query fresh data directly from the repository ---
            var allSongsFromDb = await songRepo.GetAllAsync();
            ValidationResult = await Task.Run(
                () => _duplicateFinderService.ValidateMultipleFilesPresenceAsync(
                    allSongsFromDb.AsEnumerable().Select(x => x.ToSongModelView()!)!));

            if (ValidationResult.MissingCount == 0)
            {
                _logger.LogInformation("Library validation complete. No missing files found.");
                return;
            }

            _logger.LogInformation(
                "Found {Count} songs with missing files. Removing from database.",
                ValidationResult.MissingCount);

            var missingIds = ValidationResult.MissingSongs.Select(s => s.Id).ToHashSet();
            await songRepo.DeleteManyAsync(missingIds); // Assuming your repo has a DeleteManyAsync

            var allSongs = await songRepo.GetAllAsync();
            Debug.WriteLine(allSongs.Count);
            // --- REPLACED: Refresh the UI by re-running the current search ---
            _searchQuerySubject.OnNext(CurrentTqlQuery);
            await ShowNotification($"{ValidationResult.MissingCount} missing songs removed from library.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred during library validation.");
        }
        finally
        {
            IsCheckingFilePresence = false;
        }
    }

    [RelayCommand]
    public async Task RefreshSongMissingMetaDataWithSourceAsFile(SongModelView? song)
    {
        if (song is null)
            return;

        await ApplyGenreToSongsAsync();
    }

    [RelayCommand]
    private async Task ReconcileLibraryAsync()
    {
        if (IsReconcilingLibrary)
            return;

        IsReconcilingLibrary = true;
        _logger.LogInformation("Starting library reconciliation...");


        await ApplyGenreToSongsAsync();
        try
        {
            var allSongs = await songRepo.GetAllAsync();
            if (allSongs == null || allSongs.Count == 0)
            {
                _logger.LogInformation("No songs found in the library. Nothing to reconcile.");
                return;
            }
            _logger.LogInformation("Found {Count} songs in the library to reconcile.", allSongs.Count);
            var songItems = allSongs.AsEnumerable().Select(x => x.ToSongModelView());
            var result = await Task.Run(() => _duplicateFinderService.ReconcileLibraryAsync(songItems));

            if (result.MigratedCount == 0 && result.UnresolvedCount == 0)
            {
                _logger.LogInformation("Reconciliation complete. Library is already in a perfect state.");
                return;
            }


            await ApplyGenreToSongsAsync();
            var songsToRemove = new List<SongModelView>();


            songsToRemove.AddRange(result.UnresolvedMissingSongs);


            songsToRemove.AddRange(result.MigratedSongs.Select(m => m.From));


            songsToRemove.AddRange(result.MigratedSongs.Select(m => m.To));


            var songsToAdd = result.MigratedSongs.Select(m => m.To).ToList();


            await ApplyGenreToSongsAsync();

            _logger.LogInformation(
                "UI updated. Removed {RemoveCount} entries, added back {AddCount} updated entries.",
                songsToRemove.Count,
                songsToAdd.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred during library reconciliation.");
        }
        finally
        {
            IsReconcilingLibrary = false;
        }
    }

    /// <summary>
    /// When the song's file is gone, tells the user and lets them decide whether to also drop its data.
    /// </summary>
    /// <returns>True if the file is missing and the song can't be played.</returns>
    private async Task<bool> PromptIfSongFileMissingAsync(SongModelView song)
    {
        if (TaggingUtils.FileExists(song.FilePath))
            return false;

        _logger.LogWarning("Song file not found for '{Title}'.", song.Title);
        try
        {
            var message = $"""
                The file for this song was moved or deleted, so it can't be played.

                Title: {song.Title}
                Artist: {song.OtherArtistsName}
                Album: {song.AlbumName}
                Plays: {song.PlayCount}
                Skips: {song.SkipCount}
                Favorite: {(song.IsFavorite ? "Yes" : "No")}

                Remove it and its data from your library?
                """;

            if (await _dialogueService.ShowConfirmationAsync("Song file not found", message, "Remove", "Keep"))
                await ValidateSongAsync(song);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to handle the missing file of '{Title}'.", song.Title);
        }
        return true;
    }

    [RelayCommand]
    private async Task ValidateSongAsync(SongModelView song)
    {
        if (IsCheckingFilePresence)
            return;

        IsCheckingFilePresence = true;
        _logger.LogInformation("Starting library validation...");


        try
        {
            var validationResult = await _duplicateFinderService.ValidateMultipleFilesPresenceAsync(
                new List<SongModelView> { song });

            if (validationResult.MissingCount == 0)
            {
                _logger.LogInformation("Song validation complete. File is present.");
                await ShowNotification("Song file is present.");
                return;
            }

            _logger.LogInformation("Song file is missing. Removing from database.");

            await songRepo.DeleteAsync(song.Id); // Assuming your repo has a DeleteAsync(id)

            SearchResultsHolder.Remove(song);

            _searchQuerySubject.OnNext(CurrentTqlQuery);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred during library validation.");
        }
        finally
        {
            IsCheckingFilePresence = false;
        }
    }



    #region Search Lyrics Online
    [ObservableProperty]
    public partial string LyricsAlbumNameSearch { get; set; }

    [ObservableProperty]
    public partial string LyricsTrackNameSearch { get; set; }

    [ObservableProperty]
    public partial string LyricsArtistNameSearch { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<LrcLibLyrics> LyricsSearchResults { get; set; } = new();

    [ObservableProperty]
    public partial bool HasLyricsSearchResults { get; set; }

    [ObservableProperty]
    public partial bool IsLyricsSearchBusy { get; set; }

    [ObservableProperty]
    public partial bool IsLyricsFound { get; set; }

    [ObservableProperty]
    public partial bool IsReconcilingLibrary { get; set; }


    [RelayCommand]
    public async Task SearchLyricsAndLoadLyricsIfFoundAsync(bool LoadIfFound = true)
    {
        if (SelectedSong == null)
            return;
        IsLyricsFound = false;
        IsLyricsSearchBusy = true;
        LyricsSearchResults.Clear();

        try
        {
            string query = ReadySearchViewAndProduceSearchText();//ILyricsMetadataService _lyricsMetadataService = IPlatformApplication.Current!.Services.GetService<ILyricsMetadataService>()!;
            CancellationTokenSource cts = new();

            IEnumerable<LrcLibLyrics>? results = await _lyricsMetadataService.SearchLyricsAsync(
                LyricsTrackNameSearch,
                LyricsArtistNameSearch,
                LyricsAlbumNameSearch,
                cts.Token);
            if (results == null)
            {
                IsLyricsSearchBusy = false;
                IsLyricsFound = false;
                LyricsSearchResults.Clear();
                _logger.LogInformation("No lyrics results returned from search for query: {Query}", query);
                return;
            }

            IsLyricsSearchBusy = false;
            IsLyricsFound = true;
            foreach (var result in results)
            {

                LyricsSearchResults.Add(result);
            }

            _logger.LogInformation(
                "Successfully fetched {Count} lyrics search results for '{Query}'",
                LyricsSearchResults.Count,
                query);

            if (LyricsSearchResults.Count == 0)
            {
                _logger.LogInformation("No lyrics found for the search query: {Query}", query);

                HasLyricsSearchResults = false;
                LyricsSearchResults.Clear();
                //await Shell.Current
                //    .DisplayAlertAsync("No Results", "No lyrics found for the specified search criteria.", "OK");
            }
            else
            {
                HasLyricsSearchResults = true;
                _logger.LogInformation(
                    "Found {Count} lyrics results for query: {Query}",
                    LyricsSearchResults.Count,
                    query);
                if (LoadIfFound && SelectedSong.TitleDurationKey == CurrentPlayingSongView.TitleDurationKey)
                {
                    _lyricsMgtFlow.LoadLyrics(LyricsSearchResults.First().SyncedLyrics);
                }

            }


        }
        catch (Exception ex)
        {
            HasLyricsSearchResults = false;
            _logger.LogError(ex, "Failed to search for lyrics online.");

        }
        finally
        {
        }
    }

    public string ReadySearchViewAndProduceSearchText()
    {
        if (SelectedSong is null)
            return string.Empty;

        // 1. Process locally (don't set class properties)
        if (string.IsNullOrEmpty(LyricsTrackNameSearch))
        {
            LyricsTrackNameSearch = CleanSongTitle(SelectedSong.Title ?? string.Empty);
        }
        if (string.IsNullOrEmpty(LyricsArtistNameSearch))
        {
            LyricsArtistNameSearch = GetPrimaryArtist(SelectedSong.ArtistName ?? string.Empty);
        }
        // Album is often "noise" for lyric searches. Only include it if it's very specific.
        // Ideally, for lyrics, Artist + Title is usually the strongest query.
        if (string.IsNullOrEmpty(LyricsAlbumNameSearch))
        {
            var album = SelectedSong.AlbumName ?? string.Empty;
            LyricsAlbumNameSearch = !IsGenericAlbumName(album) ? album : string.Empty;
        }
        // 2. Build the list, filtering out empties immediately
        var searchParts = new List<string>();

        if (!string.IsNullOrWhiteSpace(LyricsTrackNameSearch)) searchParts.Add(LyricsTrackNameSearch);
        if (!string.IsNullOrWhiteSpace(LyricsArtistNameSearch)) searchParts.Add(LyricsArtistNameSearch);

        return string.Join(" ", searchParts).Trim();
    }
    public void CleanLyricsSearchProps()
    {
        LyricsTrackNameSearch = string.Empty;
        LyricsArtistNameSearch = string.Empty;
        LyricsAlbumNameSearch = string.Empty;
    }

    public void AutoFillSearchFields()
    {
        IsLyricsFound = false;
        IsSearchingLyrics = false;
        IsSearching = false;
        if (SelectedSong is null) return;

        // Now we explicitly update the UI properties because the user ASKED for it
        LyricsTrackNameSearch = CleanSongTitle(SelectedSong.Title);
        LyricsArtistNameSearch = GetPrimaryArtist(SelectedSong.OtherArtistsName);

        var rawAlbum = SelectedSong.AlbumName;
        LyricsAlbumNameSearch = !IsGenericAlbumName(rawAlbum) ? rawAlbum : string.Empty;
    }

    // Then your search method just reads the properties, which might have been manually edited
    public string GetCurrentSearchText()
    {
        return $"{LyricsTrackNameSearch} {LyricsArtistNameSearch} {LyricsAlbumNameSearch}".Trim();
    }
    #region Helper Methods for Sanitation

    private string CleanSongTitle(string title)
    {
        if (string.IsNullOrEmpty(title)) return string.Empty;

        // Regex to remove things like "(Remastered 2009)", "[Live]", "(2011 Mix)"
        // This looks for content in brackets/parentheses that contains digits or specific keywords
        // You can relax this if you want to keep "(Live)"
        string clean = System.Text.RegularExpressions.Regex.Replace(title,
            @"\s*[\(\[].*?(remaster|mix|version|deluxe|edit|edition).*?[\)\]]",
            "",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        return clean.Trim();
    }

    private string GetPrimaryArtist(string artistRaw)
    {
        if (string.IsNullOrEmpty(artistRaw)) return string.Empty;

        // Common separators in tagging standards + "feat" variations
        string[] separators = { "|", ";", ",", " feat ", " feat. ", " ft ", " ft. ", " with " };

        var parts = artistRaw.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // Return the first valid part
        return parts.FirstOrDefault() ?? artistRaw;
    }

    private bool IsGenericAlbumName(string album)
    {
        if (string.IsNullOrWhiteSpace(album)) return true;

        var lower = album.ToLowerInvariant().Trim();
        return lower == "unknown album" ||
               lower == "unknown" ||
               lower.Contains("greatest hits") || // Often causes wrong lyrics match
               lower == "single";
    }

    #endregion

    [RelayCommand]
    private async Task SelectLyricsAsync(LrcLibLyrics? selectedResult)
    {
        if (SelectedSong == null || selectedResult == null || string.IsNullOrWhiteSpace(selectedResult.SyncedLyrics))
        {
            return;
        }

        try
        {
            IsBusy = true;
            _lyricsMgtFlow.LoadLyrics(selectedResult.SyncedLyrics);


            var lyricsInfo = new LyricsInfo();
            lyricsInfo.Parse(selectedResult.SyncedLyrics);


            await _lyricsMetadataService.SaveLyricsForSongAsync(
                SelectedSong.Id,
                false,
                selectedResult.PlainLyrics,
                selectedResult.SyncedLyrics);


            SelectedSong.SyncLyrics = selectedResult.SyncedLyrics;
            SelectedSong.UnSyncLyrics = selectedResult.PlainLyrics;

            SelectedSong.HasSyncedLyrics = !string.IsNullOrEmpty(selectedResult.SyncedLyrics) && selectedResult.SyncedLyrics.Length > 10;
            SelectedSong.HasLyrics = SelectedSong.HasSyncedLyrics || (!string.IsNullOrEmpty(selectedResult.PlainLyrics) && selectedResult.PlainLyrics.Length > 10);
            _logger.LogInformation("Lyrics selected and saved for song '{SongTitle}'", SelectedSong.Title);

            OnPropertyChanged(nameof(SelectedSong));
            LyricsSearchResults.Clear();

        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to select and save lyrics.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UnlinkLyricsAsync()
    {
        if (SelectedSong == null)
            return;


        bool confirm = await Shell.Current
            .DisplayAlertAsync(
                "Unlink Lyrics",
                "Are > sure > want to unlink the lyrics from this song? This will remove all synced lyrics.",
                "Yes, Unlink",
                "Cancel");

        if (!confirm)
            return;


        var emptyLyricsInfo = new LyricsInfo();
        await _lyricsMetadataService.SaveLyricsForSongAsync(SelectedSong.Id, false, string.Empty, string.Empty);


        SelectedSong.SyncLyrics = string.Empty;
        SelectedSong.UnSyncLyrics = string.Empty;
        SelectedSong.HasLyrics = false;


        _lyricsMgtFlow.LoadLyrics(string.Empty);
    }

    [RelayCommand]
    public async Task ApplyNewSongEdits(SongModelView src)
    {
        if (src == null)
            return;
        _logger.LogInformation("Applying edits to song '{SongTitle}'", src.Title);
        var realm = RealmFactory.GetRealmInstance();

        var songInDb = realm.Find<SongModel>(src.Id);

        if (songInDb == null)
        {
            _logger.LogWarning("Song with ID {SongId} not found in database.", src.Id);
            return;
        }
        await realm.WriteAsync(() =>
        {
            // Update fields
            songInDb.Id = src.Id;
            songInDb.Title = src.Title;
            songInDb.FilePath = src.FilePath;
            songInDb.DurationInSeconds = src.DurationInSeconds;
            songInDb.IsHidden = src.IsHidden;
            songInDb.ReleaseYear = src.ReleaseYear;
            songInDb.NumberOfTimesFaved = src.NumberOfTimesFaved;
            songInDb.ManualFavoriteCount = src.ManualFavoriteCount;
            songInDb.TrackNumber = Convert.ToInt32(src.TrackNumber);
            songInDb.FileFormat = src.FileFormat;
            songInDb.Lyricist = src.Lyricist;
            songInDb.Composer = src.Composer;
            songInDb.Conductor = src.Conductor;
            songInDb.Description = src.Description;
            songInDb.Language = src.Language;
            songInDb.DiscNumber = Convert.ToInt32(src.DiscNumber);
            songInDb.DiscTotal = Convert.ToInt32(src.DiscTotal);
            songInDb.FileSize = src.FileSize;
            songInDb.BitRate = src.BitRate;
            songInDb.Rating = src.Rating;
            songInDb.HasLyrics = src.HasLyrics;
            songInDb.HasSyncedLyrics = src.HasSyncedLyrics;
            songInDb.IsInstrumental = src.IsInstrumental;
            songInDb.SyncLyrics = src.SyncLyrics;
            songInDb.CoverImagePath = src.CoverImagePath;
            songInDb.TrackTotal = Convert.ToInt32(src.TrackTotal);
            songInDb.SampleRate = src.SampleRate;
            songInDb.Encoder = src.Encoder;
            songInDb.BitDepth = src.BitDepth;
            songInDb.NbOfChannels = src.NbOfChannels;
            songInDb.UnSyncLyrics = src.UnSyncLyrics;
            songInDb.IsFavorite = src.IsFavorite;
            songInDb.Achievement = src.Achievement;
            songInDb.IsFileExists = src.IsFileExists;
            songInDb.LastDateUpdated = src.LastDateUpdated;
            songInDb.DateCreated = src.DateCreated;
            songInDb.DeviceName = src.DeviceName;
            songInDb.DeviceFormFactor = src.DeviceFormFactor;
            songInDb.DeviceModel = src.DeviceModel;
            songInDb.DeviceManufacturer = src.DeviceManufacturer;
            songInDb.DeviceVersion = src.DeviceVersion;
            songInDb.UserIDOnline = src.UserIDOnline;
            songInDb.IsNew = src.IsNew;
            //songInDb.BPM = float.Parse(src.BPM);
            songInDb.SetTitleAndDuration(src.Title, src.DurationInSeconds);
            songInDb.SongTypeValue = src.SongTypeValue;
            songInDb.ParentSongId = src.ParentSongId;
            songInDb.SegmentStartTime = src.SegmentStartTime;
            songInDb.SegmentEndTime = src.SegmentEndTime;
            songInDb.SegmentEndBehaviorValue = src.SegmentEndBehaviorValue;
            songInDb.CoverArtHash = src.CoverArtHash;
            // SearchableText is computed in ViewModel usually; or mapped here if saved
            // UserNoteAggregatedText is computed

            // --- Statistics ---
            songInDb.PlayCount = src.PlayCount;
            songInDb.PlayCompletedCount = src.PlayCompletedCount;
            songInDb.SkipCount = src.SkipCount;
            songInDb.ListenThroughRate = src.ListenThroughRate;
            songInDb.SkipRate = src.SkipRate;
            songInDb.FirstPlayed = src.FirstPlayed;
            songInDb.PopularityScore = src.PopularityScore;
            songInDb.GlobalRank = src.GlobalRank;
            songInDb.RankInAlbum = src.RankInAlbum;
            songInDb.RankInArtist = src.RankInArtist;
            songInDb.PauseCount = src.PauseCount;
            songInDb.ResumeCount = src.ResumeCount;
            songInDb.SeekCount = src.SeekCount;
            songInDb.LastPlayEventType = src.LastPlayEventType;
            songInDb.PlayStreakDays = src.PlayStreakDays;
            songInDb.EddingtonNumber = src.EddingtonNumber;
            songInDb.EngagementScore = src.EngagementScore;
            songInDb.TotalPlayDurationSeconds = src.TotalPlayDurationSeconds;
            songInDb.RepeatCount = src.RepeatCount;
            songInDb.PreviousCount = src.PreviousCount;
            songInDb.RestartCount = src.RestartCount;
            songInDb.DiscoveryDate = src.DiscoveryDate;

            // --- Custom Mappings (From your AutoMapper config) ---
            songInDb.ArtistName = src.ArtistName;
            songInDb.OtherArtistsName = src.OtherArtistsName;
            songInDb.AlbumName = src.AlbumName;
            songInDb.GenreName = src.Genre?.Name ?? string.Empty;

            foreach (var artView in src.ArtistToSong)
            {
                if (artView is not null)
                {
                    var art = realm.Find<ArtistModel>(artView.Id);

                    if (!songInDb.Album.Artists.Any(a => a.Id == artView.Id))
                        songInDb.Album.Artists.Add(art);

                }
            }
            songInDb.Album = realm.All<AlbumModel>().FirstOrDefault(x => x.Name == src.AlbumName)!;


        });
        //MasterListContext.SetSearchQuery(MasterListContext.CurrentTqlQuery);
    }
    #endregion

    public void SetSelectedAlbum(AlbumModelView? album)
    {
        if (album is not null)
        {
            if(album.Id == SelectedAlbum.Id)
            {
                return; 
            }

            album.RefreshArtistsAndSongsFromDB(RealmFactory);
            SelectedAlbum = album;

        }
        else if (SelectedSong is not null && SelectedSong.Album is not null)
        {

            SelectedSong.Album.RefreshArtistsAndSongsFromDB(RealmFactory);
            SelectedAlbum = SelectedSong.Album;

        }
    }

    #region lyrics editing region
    [RelayCommand]
    public void DuplicateAndTimestampLastLine()
    {
        if (!IsLyricEditorActive || LyricsInEditor == null) return;


        int previousIndex = _currentLineIndexToTimestamp - 1;

        if (previousIndex < 0 || previousIndex >= LyricsInEditor.Count)
            return;

        var lineToCopy = LyricsInEditor[previousIndex];

        // Create the new repeated line
        var newLine = new LyricEditingLineViewModel
        {
            Text = lineToCopy.Text,
            IsRepeated = true,
            SectionType = lineToCopy.SectionType,
            BelongsToSection = lineToCopy.BelongsToSection,
            Timestamp = "[--:--.--]",
            IsTimed = false,
            IsCurrentLine = true
        };

        LyricsInEditor.Insert(_currentLineIndexToTimestamp, newLine);

        TimestampCurrentLyricLine(newLine);

    }
    [RelayCommand]
    private void LoadLyricsForEditing(LrcLibLyrics? selectedResult)
    {
        if (selectedResult == null || selectedResult.SyncedLyrics is null) return;

        // Logic to populate the editor without saving to DB yet
        StartLyricsEditingSession(selectedResult.SyncedLyrics);
    }

    /// <summary>
    /// Takes plain text, splits it into lines, and prepares the editor UI.
    /// </summary>
    /// 
    [RelayCommand]
    public void StartLyricsEditingSession(string plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
            return;

        var rawLines = plainText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .ToList();

        if (rawLines.Count == 0)
            return;

        var processedLines = new List<LyricEditingLineViewModel>();
        LyricEditingLineViewModel? lastSectionHeader = null;
        int i = 0;

        while (i < rawLines.Count)
        {
            string line = rawLines[i];

            // --- [1] Detect SECTION HEADERS ----------------------------------
            if (line.StartsWith("[") && line.EndsWith("]"))
            {
                string sectionName = line.Trim('[', ']');
                processedLines.Add(new LyricEditingLineViewModel
                {
                    Text = sectionName,
                    IsSectionHeader = true,
                    SectionType = GetUniversalSectionType(sectionName)
                });
                lastSectionHeader = processedLines.Last();
                i++;
                continue;
            }

            // --- [2] Detect LINE-LEVEL repeats (e.g. "Não te percas ... x2") ----
            if (Regex.IsMatch(line, @"x\d+$"))
            {
                var match = Regex.Match(line, @"x(\d+)$");
                if (match.Success && processedLines.Count > 0)
                {
                    int repeatCount = int.Parse(match.Groups[1].Value);
                    var lastLine = processedLines.LastOrDefault(l => !l.IsSectionHeader);
                    if (lastLine != null)
                    {
                        for (int j = 1; j < repeatCount; j++)
                            processedLines.Add(new LyricEditingLineViewModel
                            {
                                Text = lastLine.Text,
                                IsRepeated = true,
                                BelongsToSection = lastSectionHeader?.SectionType
                            });
                    }
                }
                i++;
                continue;
            }

            // --- [3] Detect [RepeatStart] ... [RepeatEnd xN] ---
            if (line.Equals("[RepeatStart]", StringComparison.OrdinalIgnoreCase))
            {
                int start = i + 1;
                int end = -1;
                int repeatCount = 1;

                for (int j = start; j < rawLines.Count; j++)
                {
                    if (Regex.IsMatch(rawLines[j], @"^\[RepeatEnd(?:\s+x(\d+))?\]$", RegexOptions.IgnoreCase))
                    {
                        end = j - 1;

                        var match = Regex.Match(rawLines[j], @"x(\d+)", RegexOptions.IgnoreCase);
                        if (match.Success)
                            repeatCount = int.Parse(match.Groups[1].Value);
                        break;
                    }
                }

                if (end != -1)
                {
                    var block = rawLines.Skip(start).Take(end - start + 1).ToList();
                    for (int r = 0; r < repeatCount; r++)
                    {
                        foreach (var bl in block)
                        {
                            processedLines.Add(new LyricEditingLineViewModel
                            {
                                Text = bl,
                                BelongsToSection = lastSectionHeader?.SectionType,
                                IsRepeated = r > 0
                            });
                        }
                    }

                    i = end + 2;
                    continue;
                }
            }

            // --- [4] Normal lyric line -----------------------------------------
            processedLines.Add(new LyricEditingLineViewModel
            {
                Text = line,
                BelongsToSection = lastSectionHeader?.SectionType
            });

            i++;
        }

        LyricsInEditor = new ObservableCollection<LyricEditingLineViewModel>(processedLines);
        _currentLineIndexToTimestamp = 0;
        if (LyricsInEditor.Any())
            LyricsInEditor[0].IsCurrentLine = true;

        IsLyricEditorActive = true;
        _logger.LogInformation("Started lyrics editing session with {Count} lines.", LyricsInEditor.Count);
    }
    private string GetUniversalSectionType(string name)
    {
        string n = name.ToLowerInvariant();

        string[] intro = { "intro", "entrada", "introduction", "ouverture" };
        string[] verse = { "verse", "couplet", "estrofe", "estrofa", "strofa" };
        string[] prechorus = { "pre-chorus", "prechorus", "pré-refrain", "pré-chorus", "precor", "pré-coro" };
        string[] chorus = { "chorus", "refrain", "coro", "refrao", "ritornello" };
        string[] bridge = { "bridge", "pont", "ponte" };
        string[] outro = { "outro", "finale", "conclusion" };
        string[] instrumental = { "instrumental", "interlude", "solo" };

        if (intro.Any(c => name.Contains(c, StringComparison.OrdinalIgnoreCase))) return "Intro";
        if (verse.Any(c => name.Contains(c, StringComparison.OrdinalIgnoreCase))) return "Verse";
        if (prechorus.Any(c => name.Contains(c, StringComparison.OrdinalIgnoreCase))) return "Pre-Chorus";

        if (chorus.Any(c => name.Contains(c, StringComparison.OrdinalIgnoreCase))) return "Chorus";


        if (bridge.Any(c => name.Contains(c, StringComparison.OrdinalIgnoreCase))) return "Bridge";
        if (outro.Any(c => name.Contains(c, StringComparison.OrdinalIgnoreCase))) return "Outro";
        if (instrumental.Any(c => name.Contains(c, StringComparison.OrdinalIgnoreCase))) return "Instrumental";

        return "Generic";
    }

    async partial void OnIsLyricEditorActiveChanged(bool oldValue, bool newValue)
    {
        if (newValue)
        {
            IsTimestampingInProgress = true;

        }
        else
        {
            IsTimestampingInProgress = false;
        }

    }

    [ObservableProperty]
    public partial bool IsTimestampingInProgress { get; set; }

    [ObservableProperty]
    public partial string CurrentSongPlainLyricsEdit { get; set; }

    [ObservableProperty]
    public partial List<LrcLibLyrics>? ListOfPlainLyricsFromLrcLib { get; set; }

    /// <summary>
    /// This is the main action button. It grabs the current playback time and applies it to the current lyric line.
    /// </summary>
    [RelayCommand]
    public void TimestampCurrentLyricLine(LyricEditingLineViewModel lyricIndex)
    {
        _currentLineIndexToTimestamp = LyricsInEditor.IndexOf(lyricIndex);

        if (!IsLyricEditorActive || _currentLineIndexToTimestamp >= LyricsInEditor.Count)
        {
            return;
        }
        if (lyricIndex.IsSectionHeader || lyricIndex.SectionType == "Generic")
            return;

        double adjustedPosition = Math.Max(0, _audioService.CurrentPosition - 0.25);
        var currentTime = TimeSpan.FromSeconds(adjustedPosition);
        var timestampString = currentTime.ToString(@"mm\:ss\.ff");


        LyricEditingLineViewModel? currentLine = lyricIndex;
        currentLine.Timestamp = $"[{timestampString}]";
        currentLine.IsTimed = true;
        currentLine.IsCurrentLine = false;


        if (_currentLineIndexToTimestamp < LyricsInEditor.Count)
        {
            LyricsInEditor[_currentLineIndexToTimestamp].IsCurrentLine = true;
        }
        else
        {
            _logger.LogInformation("All lyric lines have been timestamped.");
        }
    }


    public void SaveLyricEditedByUserBeforeTimestamping(LyricEditingLineViewModel lyricIndex, string newText)
    {
        if (!IsLyricEditorActive)
        {
            return;
        }
        var line = lyricIndex;
        line.Text = newText;
    }


    [RelayCommand]
    public void DeleteTimestampFromLine(LyricEditingLineViewModel lyricIndex)
    {
        if (!IsLyricEditorActive)
        {
            return;
        }

        var line = lyricIndex;
        LyricsInEditor.Remove(line);
        line.Timestamp = string.Empty;
        line.IsTimed = false;
        line.IsCurrentLine = false;
    }
    [ObservableProperty]
    public partial int SingleSongPageTabIndex { get; set; }


    [RelayCommand]
    public async Task ContributeToLrcLib()
    {
        CancellationTokenSource cts = new();
        if (SelectedSong == null)
            return;
        if (string.IsNullOrWhiteSpace(SelectedSong.SyncLyrics))
        {
            var ress = await Shell.Current.DisplayAlertAsync("No Lyrics", "Do You wish to synchronize and contribute?", "Yes", "Cancel");
            if (!ress) return;

            SingleSongPageTabIndex = 1;

            ListOfPlainLyricsFromLrcLib = await _lyricsMetadataService.GetAllPlainLyricsOnlineAsync(SelectedSong, cts.Token);
            if (ListOfPlainLyricsFromLrcLib is not null)
            {

                if (ListOfPlainLyricsFromLrcLib.Count == 1)
                {
                    var plainLyr = ListOfPlainLyricsFromLrcLib[0].PlainLyrics;
                    if (!string.IsNullOrEmpty(plainLyr))
                    {
                        CurrentSongPlainLyricsEdit = plainLyr;
                    }
                }
            }

            return;
        }
        var syncedLyrics = SelectedSong.SyncLyrics;
        var plainLyrics = SelectedSong.UnSyncLyrics;
        //ensure plain lyrics does not have timestamps

        var timestampPattern = new Regex(@"\[\d{2}:\d{2}(?:\.\d{2})?\]");

        plainLyrics = timestampPattern.Replace(plainLyrics ?? string.Empty, string.Empty).Trim();


        LrcLibPublishRequest newRequest = new LrcLibPublishRequest
        {
            TrackName = SelectedSong.Title,
            ArtistName = SelectedSong.ArtistName,
            AlbumName = SelectedSong.AlbumName ?? string.Empty,
            Duration = (int)SelectedSong.DurationInSeconds,
            PlainLyrics = plainLyrics ?? string.Empty,
            SyncedLyrics = syncedLyrics ?? string.Empty
        };
        CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromMinutes(2));

        var res = await _lyricsMetadataService.PublishLyricsAsync(newRequest, cancellationTokenSource.Token);
        if (res)
        {
            await _dialogueService.ShowAlertAsync(
                "Thank you!",
                "Your contribution has been submitted to the LRC library. It may take some time for it to be reviewed and published.",
                "OK");
        }
        else
        {
            await _dialogueService.ShowAlertAsync(
                "Submission Failed",
                "There was an error submitting your lyrics. Please try again later.",
                "OK");
        }
    }

    /// <summary>
    /// Builds the final LRC content from the editor and saves it using the existing service.
    /// </summary>
    [RelayCommand]
    public async Task SaveTimestampedLyrics(string plainLyrics)
    {
        if (!IsLyricEditorActive || !LyricsInEditor.Any())
            return;

        var songToUpdate = CurrentPlayingSongView;
        if (songToUpdate == null)
            return;

        var stringBuilder = new StringBuilder();
        foreach (var line in LyricsInEditor.Where(l => l.IsTimed))
        {
            stringBuilder.AppendLine($"{line.Timestamp}{line.Text}");
        }

        var finalLrcContent = stringBuilder.ToString();

        _logger.LogInformation("Saving newly timestamped lyrics for '{Title}'", songToUpdate.Title);

        await _lyricsMetadataService.SaveLyricsForSongAsync(
            songToUpdate.Id,
            false,
            plainLyrics,
            finalLrcContent);

        await Clipboard.Default.SetTextAsync(finalLrcContent);

        IsLyricEditorActive = false;
        LyricsInEditor.Clear();
        // offer to save file Next to MusicFile as .lrc 
        var userSaveChoice = await _dialogueService.ShowConfirmationAsync(
            "Lyrics Saved",
            "The timestamped lyrics have been saved to the database and copied to your clipboard. Would you like to save a copy as an .lrc file next to the music file?",
            "Yes, Save .lrc",
            "No, Thanks");
        if (!userSaveChoice)
        {
            return;
        }
        else
        {
            try
            {
                var musicFilePath = songToUpdate.FilePath;
                var lrcFilePath = Path.ChangeExtension(musicFilePath, ".lrc");
                await File.WriteAllTextAsync(lrcFilePath, finalLrcContent);
                _logger.LogInformation("Saved .lrc file to '{LrcPath}'", lrcFilePath);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save .lrc file.");
                await _dialogueService.ShowAlertAsync("Error", "Failed to save .lrc file.", "OK");
            }
        }
    }

    [RelayCommand]
    private void CancelLyricsEditingSession()
    {
        IsLyricEditorActive = false;
        LyricsInEditor?.Clear();
        _logger.LogInformation("Lyrics editing session cancelled.");
    }

    [RelayCommand]
    public async Task PasteLyricsFromClipboard()
    {
        try
        {
            var clipboardText = await Clipboard.Default.GetTextAsync();
            if (!string.IsNullOrWhiteSpace(clipboardText))
            {
                StartLyricsEditingSession(clipboardText);
                _logger.LogInformation("Pasted lyrics from clipboard.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to paste lyrics from clipboard.");
        }
    }

    [RelayCommand]
    public void RepeatLine(LyricEditingLineViewModel lineToRepeat)
    {
        if (!IsLyricEditorActive || LyricsInEditor == null || lineToRepeat == null) return;

        var indexOfLine = LyricsInEditor.IndexOf(lineToRepeat);
        if (indexOfLine < 0) return;

        var newLine = new LyricEditingLineViewModel
        {
            Text = lineToRepeat.Text,
            IsRepeated = true,
            SectionType = lineToRepeat.SectionType,
            BelongsToSection = lineToRepeat.BelongsToSection,
            Timestamp = "[--:--.--]",
            IsTimed = false,
            IsCurrentLine = false
        };

        LyricsInEditor.Insert(indexOfLine + 1, newLine);
        _logger.LogInformation("Repeated line: {Text}", lineToRepeat.Text);
    }

    [RelayCommand]
    public void DeleteSelectedLines(IEnumerable<LyricEditingLineViewModel> selectedLines)
    {
        if (!IsLyricEditorActive || LyricsInEditor == null || selectedLines == null) return;

        var linesToDelete = selectedLines.ToList();
        foreach (var line in linesToDelete)
        {
            LyricsInEditor.Remove(line);
        }
        _logger.LogInformation("Deleted {Count} lines.", linesToDelete.Count);
    }

    [RelayCommand]
    public void RepeatSelectedLines(IEnumerable<LyricEditingLineViewModel> selectedLines)
    {
        if (!IsLyricEditorActive || LyricsInEditor == null || selectedLines == null) return;

        var linesToRepeat = selectedLines.ToList();
        if (linesToRepeat.Count == 0) return;

        // Find the index of the last selected line (using index access for efficiency)
        var lastLineIndex = LyricsInEditor.IndexOf(linesToRepeat[linesToRepeat.Count - 1]);
        if (lastLineIndex < 0) return;

        // Insert repeated lines after the last selected line
        int insertIndex = lastLineIndex + 1;
        foreach (var line in linesToRepeat)
        {
            var newLine = new LyricEditingLineViewModel
            {
                Text = line.Text,
                IsRepeated = true,
                SectionType = line.SectionType,
                BelongsToSection = line.BelongsToSection,
                Timestamp = "[--:--.--]",
                IsTimed = false,
                IsCurrentLine = false
            };
            LyricsInEditor.Insert(insertIndex++, newLine);
        }
        _logger.LogInformation("Repeated {Count} lines.", linesToRepeat.Count);
    }
    [RelayCommand]
    public async Task SkipBackward5s()
    {
        double newPos = Math.Max(0, _audioService.CurrentPosition - 5.0);
        await _audioService.SeekAsync(newPos);
    }

    [RelayCommand]
    public async Task SkipForward5s()
    {
        double newPos = Math.Min(CurrentPlayingSongView.DurationInSeconds, _audioService.CurrentPosition + 5.0);
        await _audioService.SeekAsync(newPos);
    }
    public async Task LoadPlainLyricsFromFile(string PickedPath)
    {
        var fileContent = await File.ReadAllTextAsync(PickedPath);
        StartLyricsEditingSession(fileContent);
    }

    [RelayCommand]
    public async Task LoadSyncLyricsFromLrcFileOnly()
    {
        var res = await FilePicker.PickAsync(
            new PickOptions
            {
                FileTypes =
                    new FilePickerFileType(
                            new Dictionary<DevicePlatform, IEnumerable<string>>
                            {
                    { DevicePlatform.iOS, new[] { "public.lrc" } },
                    { DevicePlatform.Android, new[] { "text/x-lrc", "application/octet-stream" } },
                    { DevicePlatform.WinUI, new[] { ".lrc" } },
                    { DevicePlatform.Tizen, new[] { "*/*" } },
                    { DevicePlatform.MacCatalyst, new[] { "public.lrc" } },
                            }),
                PickerTitle = "Select an LRC file with synced lyrics"
            });
        if (res == null)
            return;
        var fileContent = await File.ReadAllTextAsync(res.FullPath);

        if (SelectedSong is null) return;
        var parsedLyrics = await _lyricsMetadataService.SaveLyricsForSongAsync(
            SelectedSong.Id,
            false,
            string.Empty,
            fileContent);
        if (!parsedLyrics)
        {
            await _dialogueService.ShowAlertAsync(
                "No synced lyrics found in the selected LRC file.",
                "Invalid LRC",
                "OK");
            return;
        }
    }
    #endregion


    public async Task AssignSongToAlbumAsync((SongModelView? Song, string Name) context)
    {
        if (context.Song == null || context.Name == null)
            return;
        _logger.LogInformation(
            "Assigning song '{SongTitle}' to album '{AlbumName}'",
            context.Song.Title,
            context.Name);
        await _musicDataService.UpdateSongAlbum(
            context.Song.Id, context.Name,
            context.Song.OtherArtistsName);

    }

    public async Task<SongModelView?> AssignArtistToSongAsync(ObjectId songId, IEnumerable<string>? artistNames)
    {
        if (songId == ObjectId.Empty || artistNames == null || !artistNames.Any())
            return null;
        _logger.LogInformation(
            "Assigning artists '{ArtistNames}' to song ID '{SongId}'",
            string.Join(", ", artistNames),
            songId);
        await _musicDataService.UpdateSongArtists(songId, artistNames);
        if (songId == SelectedSong?.Id)
        {
            // Refresh selected song
            SelectedSong = songRepo.GetById(songId).ToSongModelView();
        } else
            if (songId == CurrentPlayingSongView.Id)
            {
                // Refresh selected song
                CurrentPlayingSongView = songRepo.GetById(songId).ToSongModelView();
            }
        var updatedSong = songRepo.GetById(songId).ToSongModelView();
        return updatedSong;
    }

    public async Task AssignSongToGenreAsync((SongModelView Song, GenreModelView TargetGenre) context)
    {
        if (context.Song == null || context.TargetGenre == null)
            return;
        _logger.LogInformation(
            "Assigning song '{SongTitle}' to genre '{GenreName}'",
            context.Song.Title,
            context.TargetGenre.Name);
        await _musicDataService.UpdateSongGenre(
            context.Song.Id,
            context.TargetGenre.Name);
    }


    /// <summary>
    /// Quickly assigns a single song to an existing artist. This is a lightweight "move" operation.
    /// </summary>
    /// <param name="context">A tuple containing the Song to change and the target Artist.</param>

    public async Task AssignSongToArtistAsync((SongModelView Song, ArtistModelView TargetArtist) context)
    {
        if (context.Song == null || context.TargetArtist == null)
            return;

        _logger.LogInformation(
            "Assigning song '{SongTitle}' to artist '{ArtistName}'",
            context.Song.Title,
            context.TargetArtist.Name);


        await songRepo.UpdateAsync(
            context.Song.Id,
            songInDb =>
            {
                var artistInDb = artistRepo.GetById(context.TargetArtist.Id);
                if (artistInDb == null)
                    return;


                songInDb.ArtistToSong.Clear();
                songInDb.ArtistToSong.Add(artistInDb);
                songInDb.Artist = artistInDb;
                songInDb.ArtistName = artistInDb.Name;
            });


        var updatedSong = songRepo.GetById(context.Song.Id).ToSongModelView();
        //MasterListContext.SetSearchQuery(MasterListContext.CurrentTqlQuery);
        //CurrentViewContext.SetSearchQuery(CurrentViewContext.CurrentTqlQuery);
        // Maybe even show a notification
        await ShowNotification("Artist updated successfully!");
    }


    [RelayCommand]
    private async Task CreateArtistAndAssignSongsAsync()
    {
        var songsToAssign = _searchResultsInternal;
        if (songsToAssign == null || !songsToAssign.Any())
            return;


        string? newArtistName = await Shell.Current
            .DisplayPromptAsync("Create New Artist", "Enter the name for the new artist:");

        if (string.IsNullOrWhiteSpace(newArtistName))
            return;

        _logger.LogInformation(
            "Creating new artist '{ArtistName}' and assigning {Count} songs.",
            newArtistName,
            songsToAssign.Count);


        var newArtist = new ArtistModel { Name = newArtistName };
        var createdArtist = artistRepo.Create(newArtist);


        var songIds = songsToAssign.Select(s => s.Id).ToList();
        foreach (var songId in songIds)
        {
            songRepo.Update(
                songId,
                songInDb =>
                {
                    songInDb.ArtistToSong.Clear();
                    songInDb.ArtistToSong.Add(createdArtist);
                    songInDb.Artist = createdArtist;
                    songInDb.ArtistName = createdArtist.Name;
                });
        }


        //var updatedSongs = SongMapper.ToSongViewList(songRepo.Query(s => songIds.Contains(s.Id)));
    }




    [RelayCommand]
    private async Task GroupSongsIntoAlbumAsync()
    {
        var songsToAlbumize = _searchResultsInternal;
        if (songsToAlbumize == null || !songsToAlbumize.Any())
            return;


        string? albumName = await Shell.Current.DisplayPromptAsync("Group into Album", "Enter the album name:");
        if (string.IsNullOrWhiteSpace(albumName))
            return;


        string? albumArtistName = await Shell.Current
            .DisplayPromptAsync(
                "Group into Album",
                "Enter the album artist name:",
                initialValue: songsToAlbumize.First().ArtistName);
        if (string.IsNullOrWhiteSpace(albumArtistName))
            return;


        var albumArtist = artistRepo.Query(a => a.Name == albumArtistName).FirstOrDefault() ??
            artistRepo.Create(new ArtistModel { Name = albumArtistName });
        var album = albumRepo.Query(a => a.Name == albumName).FirstOrDefault() ??
            albumRepo.Create(new AlbumModel { Name = albumName, Artist = albumArtist });


        var songIds = songsToAlbumize.Select(s => s.Id).ToList();
        songRepo.UpdateMany(
            songIds,
            songInDb =>
            {
                songInDb.Album = album;
                songInDb.AlbumName = album.Name;
                songInDb.OtherArtistsName = albumArtist.Name;
            });


        //var updatedSongs = songRepo.Query(s => songIds.Contains(s.Id));
    }



    [RelayCommand]
    private async Task ApplyGenreToSongsAsync()
    {
        var songsToGenre = _searchResultsInternal;
        if (songsToGenre == null || !songsToGenre.Any())
            return;

        string? genreName = await Shell.Current.DisplayPromptAsync("Apply Genre", "Enter the genre to apply:");
        if (string.IsNullOrWhiteSpace(genreName))
            return;

        var realm = RealmFactory.GetRealmInstance(); // Use a local realm instance for the transaction
        var songIds = songsToGenre.Select(s => s.Id).ToList();

        await realm.WriteAsync(
            () =>
            {
                //search realm using RQL directly. its fast and safe
                //var RQL


                var genre = realm.All<GenreModel>().ToList().FirstOrDefault(g => g.Name == genreName) ??
                    new GenreModel { Name = genreName };

                var songsInDb = realm.All<SongModel>().Where(s => songIds.Contains(s.Id));
                foreach (var songInDb in songsInDb)
                {
                    songInDb.Genre = genre;
                    songInDb.GenreName = genre.Name;
                }
            });

        // --- REPLACED: Refresh the UI by re-running the current search ---
        _searchQuerySubject.OnNext(CurrentTqlQuery);
        await ShowNotification($"Genre '{genreName}' applied to {songsToGenre.Count} songs.");
    }


    [RelayCommand]
    private async Task ApplyTagsToSongsAsync()
    {
        var songsToTag = _searchResultsInternal;
        if (songsToTag == null || !songsToTag.Any())
            return;

        string? tagsInput = await Shell.Current.DisplayPromptAsync("Apply Tags", "Enter tags, separated by commas:");
        if (string.IsNullOrWhiteSpace(tagsInput))
            return;

        var tagNames = tagsInput.Split(',', ';').Select(t => t.Trim()).Where(t => !string.IsNullOrEmpty(t)).ToList();
        var songIds = songsToTag.Select(s => s.Id).ToList();

        songRepo.UpdateMany(
            songIds,
            songInDb =>
            {
                foreach (var tagName in tagNames)
                {
                    if (!songInDb.Tags.Any(t => t.Name.Equals(tagName, StringComparison.OrdinalIgnoreCase)))
                    {
                        songInDb.Tags.Add(new TagModel { Name = tagName });
                    }
                }
            });


        _searchQuerySubject.OnNext(CurrentTqlQuery);
        await ShowNotification($"Tags applied to {songsToTag.Count} songs.");
    }


    /// <summary>
    /// A "power method" that adds a new filter clause to the current search query.
    /// </summary>
    /// <param name="clause">The TQL clause to add, e.g., "fav:true" or "year:>2000".</param>
    public void AddFilterToSearch(string clause)
    {
        var currentQuery = _searchQuerySubject.Value.Trim();
        if (string.IsNullOrWhiteSpace(currentQuery))
        {
            _searchQuerySubject.OnNext(clause);
        }
        else
        {
            _searchQuerySubject.OnNext($"{currentQuery} and {clause}");
        }
    }

    /// <summary>
    /// A "power method" that completely replaces the sort directives in the current query.
    /// </summary>
    /// <param name="sortClause">The TQL sort clause, e.g., "asc artist" or "desc year".</param>
    public void SetSortForSearch(string sortClause)
    {
        var currentQuery = _searchQuerySubject.Value;


        var queryWithoutDirectives = Regex.Replace(
            currentQuery,
            @"(asc|desc|random|shuffle|first|last)\s*\w*\s*",
            "",
            RegexOptions.IgnoreCase)
            .Trim();

        _searchQuerySubject.OnNext($"{queryWithoutDirectives} {sortClause}");
    }

    public void UpdateQueryWithClause(string tqlClause, bool isExclusion)
    {
        if (string.IsNullOrWhiteSpace(tqlClause))
            return;


        var currentQuery = CurrentTqlQuery.Trim();
        string newQuery;

        // The clause from the UI might contain spaces, so if we're appending it,
        // it's safest to wrap it in parentheses to ensure it's treated as a single unit.
        // e.g., "year:>2000 add (artist:\"Red Hot Chili Peppers\")"
        string clauseUnit = tqlClause.Contains(' ') ? $"({tqlClause})" : tqlClause;

        // Case 1: The search box is empty, or just a non-filter keyword.
        // In this case, the new clause becomes the entire query. We don't use 'add' or 'exclude'.
        if (string.IsNullOrWhiteSpace(currentQuery) || currentQuery.Equals("random", StringComparison.OrdinalIgnoreCase))
        {
            // If the first action is an exclusion, it's implicitly "everything BUT this".
            // Your parser handles "not (...)" correctly at the start of a query.
            newQuery = isExclusion ? $"not {clauseUnit}" : clauseUnit;
        }
        // Case 2: There is an existing query to modify.
        else
        {
            // Use the powerful TQL keywords your parser understands.
            string connector = isExclusion ? "exclude" : "add";
            newQuery = $"{currentQuery} {connector} {clauseUnit}";
        }

        // Update the property and trigger the search pipeline
        CurrentTqlQuery = newQuery;
        _searchQuerySubject.OnNext(CurrentTqlQuery);
    }

    public ObservableCollection<ActiveFilterViewModel> ActiveFilters { get; } = new();

    [ObservableProperty]
    public partial bool IsFirmSearchEnabled { get; set; }


    /// <summary>
    /// The main command for adding a new filter. This is the heart of the Lego system. It's smart and knows how to ask
    /// the user for input based on the field type.
    /// </summary>
    /// <param name="tqlField">The TQL field to add (e.g., "title", "fav", "year").</param>
    [RelayCommand]
    private async Task AddFilterAsync(string tqlField)
    {
        if (string.IsNullOrWhiteSpace(tqlField) || !FieldRegistry.FieldsByAlias.TryGetValue(tqlField, out var fieldDef))
        {
            return;
        }


        if (fieldDef.Type == FieldType.Boolean && ActiveFilters.Any(f => f.Field == tqlField))
        {
            _logger.LogWarning("Cannot add duplicate unique filter: {Field}", tqlField);
            return;
        }

        string? tqlClause = null;
        string? displayText = null;


        switch (fieldDef.Type)
        {
            case FieldType.Text:
                string? value = await Shell.Current
                    .DisplayPromptAsync($"Filter by {fieldDef.PrimaryName}", "Enter the text to search for:");
                if (!string.IsNullOrWhiteSpace(value))
                {
                    string formattedValue = value.Contains(' ') ? $"\"{value}\"" : value;
                    tqlClause = $"{tqlField}:{formattedValue}";
                    displayText = $"{fieldDef.PrimaryName}: {value}";
                }
                break;

            case FieldType.Boolean:

                tqlClause = $"{tqlField}:true";
                displayText = fieldDef.Description;
                break;

            case FieldType.Numeric:
            case FieldType.Duration:

                string? numValue = await Shell.Current
                    .DisplayPromptAsync($"Filter by {fieldDef.PrimaryName}", "Enter the value (e.g., >2000 or 3:30):");
                if (!string.IsNullOrWhiteSpace(numValue))
                {
                    tqlClause = $"{tqlField}:{numValue}";
                    displayText = $"{fieldDef.PrimaryName} {numValue}";
                }
                break;

            case FieldType.Date:


                string? dateValue = await Shell.Current
                    .DisplayPromptAsync(
                        $"Filter by {fieldDef.PrimaryName}",
                        "Enter a date or range (e.g., today, last month, 2023-12-25):");
                if (!string.IsNullOrWhiteSpace(dateValue))
                {
                    tqlClause = $"{tqlField}:{dateValue}";
                    displayText = $"{fieldDef.PrimaryName}: {dateValue}";
                }
                break;
        }


        if (tqlClause != null && displayText != null)
        {
            ActiveFilters.Add(new ActiveFilterViewModel(tqlField, displayText, tqlClause, RemoveFilter));
        }
    }

    /// <summary>
    /// This is the callback method that the RemoveCommand on each chip will call.
    /// </summary>
    private void RemoveFilter(ActiveFilterViewModel filterToRemove)
    {
        if (filterToRemove != null)
        {
            ActiveFilters.Remove(filterToRemove);
        }
    }

    [ObservableProperty] public partial bool IsCreatingSegment { get; set; }

    [ObservableProperty] public partial double NewSegmentStart { get; set; }

    [ObservableProperty] public partial double NewSegmentEnd { get; set; }

    [ObservableProperty] public partial string? NewSegmentName { get; set; }

    [RelayCommand]
    private void BeginCreateSegment()
    {
        if (CurrentPlayingSongView == null)
            return;
        NewSegmentStart = CurrentTrackPositionSeconds;
        NewSegmentEnd = NewSegmentStart + 30;
        NewSegmentName = $"{CurrentPlayingSongView.Title} (Clip)";
        IsCreatingSegment = true;
    }

    [RelayCommand] private void SetSegmentStartFromCurrent() => NewSegmentStart = CurrentTrackPositionSeconds;

    [RelayCommand] private void SetSegmentEndFromCurrent() => NewSegmentEnd = CurrentTrackPositionSeconds;

    [RelayCommand] private void CancelCreateSegment() => IsCreatingSegment = false;

    [RelayCommand]
    private void SaveNewSegment()
    {
        if (CurrentPlayingSongView == null || string.IsNullOrWhiteSpace(NewSegmentName))
            return;

        var segmentModel = new SongModel
        {
            Id = ObjectId.GenerateNewId(),
            SongType = SongType.Segment,
            Title = NewSegmentName,
            ParentSongId = CurrentPlayingSongView.Id,
            FilePath = CurrentPlayingSongView.FilePath,
            ArtistName = CurrentPlayingSongView.ArtistName,
            AlbumName = CurrentPlayingSongView.AlbumName,
            SegmentStartTime = NewSegmentStart,
            SegmentEndTime = NewSegmentEnd,
            SegmentEndBehavior = SegmentEndBehavior.LoopSegment,
            DurationInSeconds = NewSegmentEnd - NewSegmentStart,
        };

        var createdSegmentModel = songRepo.Create(segmentModel);
        var createdSegmentView = createdSegmentModel.ToSongModelView();

        IsCreatingSegment = false;
    }





    /// <summary>
    /// Deletes the source files and database entries for a list of selected songs after user confirmation.
    /// </summary>
    [RelayCommand]
    public async Task DeleteSongs(IEnumerable<SongModelView> songsToDelete)
    {
        if (songsToDelete == null || !songsToDelete.Any())
            return;
        await PerformFileOperationAsync(songsToDelete, string.Empty, FileOperation.Delete);
    }

    /// <summary>
    /// Deletes the source files and database entries for a selected song after user confirmation.
    /// </summary>
    [RelayCommand]
    public async Task DeleteSongAsync(SongModelView songToDelete)
    {
        if (songToDelete == null )
            return;
        await PerformFileOperationAsync(new List<SongModelView>() { songToDelete }, string.Empty, FileOperation.Delete);
    }

    /// <summary>
    /// Copies the source files for a list of songs to a new folder.
    /// </summary>

    public async Task CopySongs(IEnumerable<SongModelView> songsToCopy, string destinationPath)
    {
        if (songsToCopy == null || !songsToCopy.Any() || string.IsNullOrWhiteSpace(destinationPath))
            return;


        await PerformFileOperationAsync(songsToCopy, destinationPath, FileOperation.Copy);
    }

    /// <summary>
    /// Moves the source files for a list of songs to a new folder and updates their paths in the database.
    /// </summary>

    public async Task MoveSongs(IEnumerable<SongModelView> songsToMove, string destinationPath)
    {
        if (songsToMove == null || !songsToMove.Any() || string.IsNullOrWhiteSpace(destinationPath))
            return;

        await PerformFileOperationAsync(songsToMove, destinationPath, FileOperation.Move);
    }


    /// <summary>
    /// Flags a song as "hidden". This requires a change to >r core filtering logic to be effective.
    /// </summary>
    /// <param name="songToBlacklist">The song to hide from the library.</param>
    [RelayCommand]
    public async Task BlacklistSong(SongModelView songToBlacklist)
    {
        if (songToBlacklist == null)
            return;

        using var realm = RealmFactory.GetRealmInstance();

        await realm.WriteAsync(
            () =>
            {
                var songInDb = realm.Find<SongModel>(songToBlacklist.Id);
                if (songInDb != null)
                {
                    songInDb.IsHidden = true;
                }
            });
        //SearchResultsHolder.Edit(Updater =>
        //{
        //    updater.
        //    updater.AddRange(PlaybackQueue);
        //});

        await Shell.Current.DisplayAlertAsync("Success", $"{songToBlacklist.Title} by {songToBlacklist.ArtistName} Blacklisted","Okay",FlowDirection.LeftToRight);
        _logger.LogInformation("Blacklisted song '{Title}'. It will be hidden from view.", songToBlacklist.Title);
    }


    public enum FileOperation
    {
        Copy,
        Move,
        Delete
    }

    /// <summary>
    /// Private helper to handle the logic for copying, moving, or deleting song files and updating the database.
    /// </summary>
    public async Task PerformFileOperationAsync(
        IEnumerable<SongModelView> songs,
        string destinationPath,
        FileOperation operation)
    {
        if (operation != FileOperation.Delete && !Directory.Exists(destinationPath))
        {
            _logger.LogError("File operation failed: Destination path '{Path}' does not exist.", destinationPath);
            return;
        }

        List<ObjectId> processedSongIds = new();

        foreach (var song in songs)
        {
            try
            {
                string sourcePath = song.FilePath;
                if (!TaggingUtils.FileExists(sourcePath))
                {
                    _logger.LogWarning(
                        "Skipping file operation for '{Title}' because source file was not found at '{Path}'.",
                        song.Title,
                        sourcePath);
                    continue;
                }

                if (operation == FileOperation.Delete)
                {
                    //var isDeleted = TaggingUtils.DeletePlatformFile(sourcePath);
                    //File.Delete(sourcePath);
                    if (PlaybackQueue.Contains(song))
                    {
                        PlaybackQueueSource.Remove(song);
                    }
                }
                else
                {
                    string destFileName = Path.Combine(destinationPath, Path.GetFileName(sourcePath));
                    if (operation == FileOperation.Copy)
                    {
                        File.Copy(sourcePath, destFileName, overwrite: true);
                    }
                    else
                    {
                        File.Move(sourcePath, destFileName, overwrite: true);
                    }
                }

                processedSongIds.Add(song.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to perform '{Operation}' for song '{Title}'.", operation, song.Title);
            }
        }


        if (processedSongIds.Count == 0)
            return;

        using var realm = RealmFactory.GetRealmInstance();
        await realm.WriteAsync(
            () =>
            {
                foreach (var songId in processedSongIds)
                {
                    var songInDb = realm.Find<SongModel>(songId);
                    if (songInDb == null)
                        continue;

                    if (operation == FileOperation.Delete)
                    {
                        realm.Remove(songInDb);
                    }
                    else if (operation == FileOperation.Move)
                    {
                        songInDb.FilePath = Path.Combine(destinationPath, Path.GetFileName(songInDb.FilePath));
                    }
                }
            });


        if (operation == FileOperation.Delete)
        {
            _searchQuerySubject.OnNext(CurrentTqlQuery);
        }
        else if (operation == FileOperation.Move)
        {
            foreach (var song in songs.Where(s => processedSongIds.Contains(s.Id)))
            {
                song.FilePath = Path.Combine(destinationPath, Path.GetFileName(song.FilePath));
            }
        }

        _logger.LogInformation(
            "Successfully completed file operation '{Operation}' for {Count} songs.",
            operation,
            processedSongIds.Count);
    }

    [ObservableProperty]
    public partial ObservableCollection<LyricEditingLineViewModel> LyricsInEditor { get; set; }

    [ObservableProperty]
    public partial bool IsLyricEditorActive { get; set; }

    public int _currentLineIndexToTimestamp = 0;

    public enum PlaylistEditMode
    {
        Add,
        Remove
    }

    [ObservableProperty]
    public partial PlaylistEditMode CurrentEditMode { get; set; } = PlaylistEditMode.Add;

    [ObservableProperty]
    public partial string CurrentTqlQuery { get; set; } = "";

    [ObservableProperty]
    public partial string CurrentTqlQueryUI { get; set; } = "";
    partial void OnCurrentTqlQueryChanged(string value)
    {
        CurrentTqlQueryUI = value;
    }
    [ObservableProperty]
    public partial string? TQLUserSearchErrorMessage { get; set; }

    [ObservableProperty]
    public partial string NLPQuery { get; set; }

    [ObservableProperty]
    public partial string InvalidField { get; set; }

    [ObservableProperty]
    public partial string? NewFieldSuggestion { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInCommandMode))]
    public partial IQueryNode TQLParsedCommand { get; set; }

    public bool IsInCommandMode => TQLParsedCommand is not null;

    [RelayCommand]
    private void HandleSongTap(SongModelView tappedSong)
    {
        if (tappedSong is null)
            return;
        string songTitleQueryPart = $"\"{tappedSong.Title}\"";


        string newQuerySegment;
        if (CurrentEditMode == PlaylistEditMode.Add)
        {
            newQuerySegment = $" include title:{songTitleQueryPart}";
        }
        else
        {
            newQuerySegment = $" exclude title:{songTitleQueryPart}";
        }


        var newFullQuery = $"{CurrentTqlQuery}{newQuerySegment}".Trim();


        CurrentTqlQuery = newFullQuery;


        _searchQuerySubject.OnNext(newFullQuery);
    }



    [ObservableProperty]
    public partial string? SelectedFile { get; set; }

    [ObservableProperty]
    public partial bool IsRestoreDone { get; set; }


    [RelayCommand]
    private void ToggleEditMode()
    { CurrentEditMode = (CurrentEditMode == PlaylistEditMode.Add) ? PlaylistEditMode.Remove : PlaylistEditMode.Add; }

    /// <summary>
    /// Plays a song that has just been transferred from another device, and immediately seeks to the correct starting
    /// position. This ensures a seamless handover.
    /// </summary>
    /// <param name="transferredSong">The SongModelView representing the downloaded file.</param>
    /// <param name="startPositionSeconds">The position to seek to.</param>
    public async Task PlayTransferredSongAsync(SongModelView transferredSong, double startPositionSeconds)
    {
        if (transferredSong == null)
            return;

        // We don't add the transferred song to the main queue, we just play it directly.
        // Or, you could decide to insert it. For now, let's play it as a one-off.

        // Stop any current playback
        if (_audioService.IsPlaying)
        {
            _audioService.Stop();
        }

        _logger.LogInformation(
            "Playing transferred song '{Title}' and seeking to {Position}s.",
            transferredSong.Title,
            startPositionSeconds);

        // Set the current song so the UI updates
        CurrentPlayingSongView = transferredSong;

        // Load and play the new file
        await _audioService.InitializeAsync(transferredSong, startPositionSeconds);

        // Now, seek to the correct position
        if (startPositionSeconds > 0 && startPositionSeconds < transferredSong.DurationInSeconds)
        {
            await _audioService.SeekAsync(startPositionSeconds);
        }
    }

    [ObservableProperty]
    public partial bool IsDarkModeOn { get; set; }



    [ObservableProperty]
    public partial bool KeepScreenOnDuringLyrics { get; set; } = true;

    public ObservableCollection<string> QueryChips { get; } = new();

    // We still need a command to handle removing a chip.
    [RelayCommand]
    private void RemoveQueryChip(string chipText)
    {
        if (string.IsNullOrEmpty(chipText))
            return;

        QueryChips.Remove(chipText);

        // After removing a chip, we need to rebuild the full query string
        // and re-run the search.
        string newFullQuery = string.Join(" ", QueryChips);
        _searchQuerySubject.OnNext(newFullQuery);
    }

    /// <summary>
    /// Public method to explicitly trigger a search with a full query string. Used by the "chip" system when a query is
    /// finalized.
    /// </summary>
    public void TriggerSearch(string fullQuery)
    {
        // Update the main query property first
        CurrentTqlQuery = fullQuery;
        // Then push the value into the reactive pipeline
        _searchQuerySubject.OnNext(fullQuery);
    }

    public async Task ApplyCurrentImageToMainArtist(SongModelView? selectedSong)
    {
        if (selectedSong is null)
        {
            if (SelectedSong is null)
            {
                SelectedSong = CurrentPlayingSongView;
            }
            else
            {
                //SelectedSong = SongColView.SelectedItem as SongModelView;
            }
        }
        else
        {
            SelectedSong = selectedSong;
        }

        var realm = RealmFactory.GetRealmInstance();
        await realm.WriteAsync(
            () =>
            {
                var songInDb = realm.Find<SongModel>(selectedSong.Id);
                if (songInDb is null)
                {
                    return;
                }
                var album = songInDb.Album;
                var songArtist = songInDb.Artist;
                if (album is null || songArtist is null)
                {
                    return;
                }

                songArtist.ImagePath = songInDb.CoverImagePath;

                // save changes

                realm.Add(songArtist, update: true);
            });
    }

    [RelayCommand]
    public async Task PickAndApplyImageToSong(SongModelView? selectedSong)
    {
        if (selectedSong is null)
        {
            if (SelectedSong is null)
            {
                SelectedSong = CurrentPlayingSongView;
            }
            else
            {
                //SelectedSong = SongColView.SelectedItem as SongModelView;
            }
        }
        else
        {
            SelectedSong = selectedSong;
        }
        if (SelectedSong is null)
        {
            return;
        }
        var result = await FilePicker.Default
            .PickAsync(new PickOptions { PickerTitle = "Select an image", FileTypes = FilePickerFileType.Images, });
        if (result is null)
        {
            return;
        }


        var realm = RealmFactory.GetRealmInstance();
        await realm.WriteAsync(
            () =>
            {
                var songInDb = realm.Find<SongModel>(selectedSong.Id);
                if (songInDb is null)
                {
                    return;
                }

                songInDb.CoverImagePath = result.FullPath;

                // save changes

                realm.Add(songInDb, update: true);
            });
    }

    [RelayCommand]
    public async Task AssignImageToSong(SongModelView? selectedSong)
    {
        if (selectedSong is null)
        {
            if (SelectedSong is null)
            {
                SelectedSong = CurrentPlayingSongView;
            }
            else
            {
                //SelectedSong = SongColView.SelectedItem as SongModelView;
            }
        }
        else
        {
            SelectedSong = selectedSong;
        }
        if (SelectedSong is null)
        {
            return;
        }


        var realm = RealmFactory.GetRealmInstance();
        await realm.WriteAsync(
            () =>
            {
                var songInDb = realm.Find<SongModel>(selectedSong.Id);
                if (songInDb is null)
                {
                    return;
                }

                songInDb.CoverImagePath = selectedSong.CoverImagePath;

                // save changes

                realm.Add(songInDb, update: true);
            });
    }

    [RelayCommand]
    public async Task AssignImageToArtist(ArtistModelView? selectedArtist)
    {
        if (selectedArtist is null)
        {
            return;
        }


        var realm = RealmFactory.GetRealmInstance();
        await realm.WriteAsync(
            () =>
            {
                var artistInDB = realm.Find<ArtistModel>(selectedArtist.Id);
                if (artistInDB is null)
                {
                    return;
                }

                artistInDB.ImagePath = selectedArtist.ImagePath;

                // save changes

                realm.Add(artistInDB, update: true);
            });
    }

    [RelayCommand]
    public async Task AssignImageToAlbum(AlbumModelView? selectedAlbum)
    {
        if (selectedAlbum is null)
        {
            return;
        }


        var realm = RealmFactory.GetRealmInstance();
        await realm.WriteAsync(
            () =>
            {
                var AlbumInDB = realm.Find<AlbumModel>(selectedAlbum.Id);
                if (AlbumInDB is null)
                {
                    return;
                }

                AlbumInDB.ImagePath = selectedAlbum.ImagePath;

                // save changes

                realm.Add(AlbumInDB, update: true);
            });
    }

    [RelayCommand]
    public async Task ApplyCurrentImageToAllSongsInAlbum(SongModelView? selectedSong)
    {
        if (selectedSong is null)
        {
            if (SelectedSong is null)
            {
                SelectedSong = CurrentPlayingSongView;
            }
            else
            {
                //SelectedSong = SongColView.SelectedItem as SongModelView;
            }
        }
        else
        {
            SelectedSong = selectedSong;
        }
        if (SelectedSong is null)
        {
            return;
        }

        var realm = RealmFactory.GetRealmInstance();

        await realm.WriteAsync(
            () =>
            {
                var songInDb = realm.Find<SongModel>(selectedSong.Id);
                if (songInDb is null)
                {
                    return;
                }
                var album = songInDb.Album;
                var songsInAlbum = songInDb.Album.SongsInAlbum;
                if (album is null || songsInAlbum is null)
                {
                    return;
                }
                foreach (var song in songsInAlbum)
                {
                    song.CoverImagePath = songInDb.CoverImagePath;
                }

                // save changes

                realm.Add(songInDb, update: true);
            });
    }



    public async Task SaveCurrentCoverToDisc(SongModelView? selectedSong)
    {
        // save current cover to disc using file saver in pictures folder
        if (selectedSong is null)
        {
            if (SelectedSong is null)
            {
                SelectedSong = CurrentPlayingSongView;
            }
            else
            {
                ////SelectedSong = SongColView.SelectedItem as SongModelView;
            }
        }
        else
        {
            SelectedSong = selectedSong;
        }
        if (SelectedSong is null)
        {
            return;
        }
        // Save the image to the Pictures folder with a unique name

        var fileName = $"{SelectedSong.Title}_{SelectedSong.ArtistName}.jpg";
        // Use FileSaver from CommunityToolkit.Maui.Storage


        var bytess = File.ReadAllBytes(SelectedSong.CoverImagePath);
        var stream = new MemoryStream(bytess);
        var result = await FileSaver.Default.SaveAsync(fileName, SelectedSong.CoverImagePath, stream);

        if (result.IsSuccessful)
        {
            ShareFileRequest request = new ShareFileRequest
            {
                Title = $"Share {SelectedSong.Title} by {SelectedSong.ArtistName}",
                File = new ShareFile(result.FilePath),
            };
        }
        else
        {
            await Shell.Current.DisplayAlertAsync("Error", $"Failed to save image: {result.Exception.Message}", "OK");
        }
    }

    [ObservableProperty]
    public partial CollectionViewMode CurrentViewMode { get; set; } = CollectionViewMode.Grid;

    // --- NEW: The command that the toggle button will call ---
    [RelayCommand]
    private void ToggleViewMode()
    {
        // Simply cycle between the two modes.
        CurrentViewMode = (CurrentViewMode == CollectionViewMode.Grid)
            ? CollectionViewMode.List
            : CollectionViewMode.Grid;
    }



    [ObservableProperty]
    public partial bool IsCheckingForUpdates { get; set; }

    [ObservableProperty]
    public partial AppUpdateModel? AppUpdateObj { get; set; }


    [RelayCommand]
    public async Task CheckForAppUpdatesAsync()
    {
        IsCheckingForUpdates = true;
        AppUpdateObj = await ParseStatics.CheckForAppUpdatesAsync();
        IsCheckingForUpdates = false;
    }

    [RelayCommand]
    public async Task DownloadAndInstall()
    {
        if (AppUpdateObj is null || string.IsNullOrWhiteSpace(AppUpdateObj.url))
            return;
        await Browser.Default.OpenAsync(AppUpdateObj.url, BrowserLaunchMode.SystemPreferred);
    }


    [ObservableProperty]
    public partial Color? CurrentPlaySongDominantColor { get; set; }

    [ObservableProperty]
    public partial Color? CurrentPlaySongContrastingTextColor { get; set; }

    [RelayCommand]
    public async Task FindMissingTracksInAlbum(AlbumModelView? album)
    {
        var missing = await _hoarderService.GetMissingTracksFromAlbumAsync(album);
        if (missing.Count != 0)
        {
            // Show a "Missing Tracks" card in UI
            MissingTracksList = new ObservableCollection<string>(missing);
            HasMissingTracks = true;
        }
    }

    [RelayCommand]
    public void LoadAlbumDetails(SongModelView song)
    {

        if (song.Album is null)
        {
            var albumInDB = RealmFactory.GetRealmInstance()
                 .All<AlbumModel>().FirstOrDefaultNullSafe(x => x.Name == song.AlbumName)
                 .ToAlbumModelView();
            song.Album = albumInDB;

            OnPropertyChanged(nameof(song));
        }
    }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }


    // COMMAND: User clicks "Organize"
    [RelayCommand]
    public async Task OrganizeFiles()
    {
        if (string.IsNullOrWhiteSpace(TargetFolderPath))
        {
            StatusMessage = "Please select or paste a folder path first.";
            return;
        }

        if (!SearchResults.Any())
        {
            StatusMessage = "No songs selected to organize.";
            return;
        }

        IsBusy = true;
        StatusMessage = "Organizing Library...";

        var progress = new Progress<double>(p => ProgressValue = p / 100);

        var result = await Task.Run(() =>
            _hoarderService.OrganizeFilesBasedOnMetadataAsync(
                SearchResults,
                TargetFolderPath,
                true, // Delete empty source folders? Yes.
                progress
            ));

        StatusMessage = $"Done! Moved: {result.SuccessCount}, Failed: {result.FailureCount}";

        if (result.FailureCount > 0)
        {
            // Ideally show a dialog with result.Logs
            System.Diagnostics.Debug.WriteLine(string.Join("\n", result.Logs));
        }

        IsBusy = false;
    }

    [ObservableProperty]
    public partial string TargetFolderPath { get; set; }
    [ObservableProperty]
    public partial double ProgressValue { get; set; }
    [ObservableProperty]
    public partial string StatusMessage { get; set; }


    [ObservableProperty]
    public partial ObservableCollection<string> MissingTracksList { get; set; }

    [ObservableProperty]
    public partial bool HasMissingTracks { get; set; }

    [RelayCommand]
    public async Task AuditLibrary()
    {
        foreach (var song in SearchResults)
        {
            var report = await _hoarderService.AnalyzeFileIntegrityAsync(song.FilePath);
            if (report.IsCorrupted)
            {
                // Flag in UI!
                song.Description += " [CORRUPT FILE DETECTED]";
            }

            // Store quality rating
            if (report.Quality == AudioQualityRating.LosslessStandard)
            {
                song.Achievement = "Lossless Pure"; // Use your existing property
            }
        }
    }




    public async Task OpenSongInOnlineSearch(string? service, string songTitle, string songArtist)
    {

        service ??= "google";

        string query = $"{songTitle} {songArtist}";
        string url = service.ToLower() switch
        {
            "google" => $"https://www.google.com/search?q={Uri.EscapeDataString(query)}",
            "youtube" => $"https://www.youtube.com/results?search_query={Uri.EscapeDataString(query)}",
            "lastfm" => $"https://www.last.fm/search?q={Uri.EscapeDataString(query)}",
            "spotify" => $"https://open.spotify.com/search/{Uri.EscapeDataString(query)}",
            "apple music" => $"https://music.apple.com/us/search?term={Uri.EscapeDataString(query)}",
            "deezer" => $"https://www.deezer.com/en/search/{Uri.EscapeDataString(query)}",
            //"lrclib" => $"https://www.lrclib.com/search?query={Uri.EscapeDataString(query)}",   
            _ => $"https://www.google.com/search?q={Uri.EscapeDataString(query)}",
        };
        await Launcher.Default.OpenAsync(new Uri(url));
    }


    [RelayCommand]
    public async Task SearchSongPlainLyricsnOnlineSearch(string? service)
    {
        // searhc for lyrics online similar to searching for song only 
        //await Launcher.Default.OpenAsync(new Uri(url));
        service ??= "google";
        if (SelectedSong is null && CurrentPlayingSongView is not null)
        {
            SelectedSong = CurrentPlayingSongView;
        }
        if (SelectedSong is null)
            return;
        string query = $"{SelectedSong.Title} {SelectedSong.ArtistName}";
        string url = service.ToLower() switch
        {
            "google" => $"https://www.google.com/search?q={Uri.EscapeDataString(query)} lyrics",

        };
        await Launcher.Default.OpenAsync(new Uri(url));
    }

    [RelayCommand]
    public async Task SharePlaylistByFullTQLManualGeneration()
    {
        var StringTQLQueryToAddSongTitleAndArtistName = string.Empty;
        // say SearchResults has 3 songs, then the resulting TQL should be:
        // (title:"Song1" AND artist:"Artist1") Add (title:"Song2" AND artist:"Artist2") Add (title:"Song3" AND artist:"Artist3")
        foreach (var song in SearchResults)
        {
            if (!string.IsNullOrWhiteSpace(StringTQLQueryToAddSongTitleAndArtistName))
            {
                StringTQLQueryToAddSongTitleAndArtistName += " Add ";
            }
            StringTQLQueryToAddSongTitleAndArtistName += $"(title:\"{song.Title}\" AND artist:\"{song.ArtistName}\")";
        }

        // Now share this TQL string
        var shareText = $"Here is my playlist:\n{StringTQLQueryToAddSongTitleAndArtistName}\n\nYou can use this TQL query in the app to load the same playlist.";
        ShareTextRequest request = new ShareTextRequest
        {
            Title = "Share Playlist TQL",
            Text = shareText,
            Subject = "My Playlist TQL",
        };
        await Share.RequestAsync(request);
        await Clipboard.Default.SetTextAsync(shareText);
    }




    [RelayCommand]
    public async Task LoadAllAlbumAndArtistDetailsFromLastFM()
    {
        var realm = RealmFactory.GetRealmInstance();
        await realm.WriteAsync(async () =>
        {

            var AllAlbums = realm.All<AlbumModel>();

            foreach (var album in AllAlbums)
            {
                var lastFMAlbum = await lastfmService.GetAlbumInfoAsync(album.Artists.First().Name, album.Name);
                if (lastFMAlbum is not null)
                {
                    album.Url = lastFMAlbum.Url;
                    album.ImagePath = lastFMAlbum.Images.FirstOrDefault(x => x.Size == "mega")?.Url;

                }
            }
            var AllArtists = RealmFactory.GetRealmInstance().All<ArtistModel>()
                ;
            foreach (var artist in AllArtists)
            {
                var lastFMArtist = await lastfmService.GetArtistInfoAsync(artist.Name);
                if (lastFMArtist is not null)
                {
                    artist.Url = lastFMArtist.Url;
                    artist.ImagePath = lastFMArtist.Images.FirstOrDefault(x => x.Size == "mega")?.Url;
                    artist.Bio = lastFMArtist.Biography?.Summary;

                }
            }

        });
        SearchToTQL(CurrentTqlQuery);
    }

    [RelayCommand]
    public async Task ShareSongDetailsAsText(SongModelView song)
    {
        if (song is null)
        {
            song = SelectedSong!;
        }
        if (song is null && CurrentPlayingSongView is not null)
        {
            song = CurrentPlayingSongView;
        }
        if (song is null)
            return;

        string? WelDoneMessage = AppUtils.GetWellFormattedSharingTextHavingSongStats(song);
        await Clipboard.Default.SetTextAsync(WelDoneMessage);

        //await Share.Default.RequestAsync(new ShareTextRequest
        //{
        //    Title = $"Share {song.Title} by {song.ArtistName}",
        //    Text = WelDoneMessage,

        //});

        await Share.Default
            .RequestAsync(
                new ShareFileRequest
                {
                    Title = WelDoneMessage,
                    File = new ShareFile(song.FilePath),
                });


    }

    [RelayCommand]
    public void LoadSongsWithUserNotes()
    {
        SongsWithNotes = SearchResults.Where(s => !string.IsNullOrWhiteSpace(s.UserNoteAggregatedText))
            .ToObservableCollection();
        DifferentUniqueNotes = SearchResults.Select(s => s.UserNoteAggregatedText)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct()
            .ToObservableCollection();
    }

    [ObservableProperty]
    public partial ObservableCollection<SongModelView>? SongsWithNotes { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<string?>? DifferentUniqueNotes { get; set; }

    [ObservableProperty]
    public partial bool ShowWelcomeScreen { get; set; }
    partial void OnShowWelcomeScreenChanged(bool oldValue, bool newValue)
    {
        if (newValue)
        {

        }
    }

    [ObservableProperty]
    public partial WelcomeTabViewIndexEnum WelcomeTabIndexEnum { get; set; }


    [ObservableProperty]
    public partial int WelcomeTabViewItemsCount { get; set; }


    [ObservableProperty]
    public partial bool IsLibraryEmpty { get; set; } = true;

    [ObservableProperty]
    public partial string PickFilesOutputText { get; set; }

    [ObservableProperty]
    public partial string WelcomeStep { get; set; }


    [ObservableProperty]
    public partial bool IsLoadingLyrics { get; set; }
    [ObservableProperty]
    public partial bool IsSearchingLyrics { get; set; }
    [RelayCommand]
    public void AppSetupPagePreviousBtnClick()
    {
        var prevInd = (WelcomeTabIndexEnum - 1);

        if (prevInd < 0)
        {
            return;
        }
        WelcomeTabIndexEnum--;
    }

    public virtual async Task AppSetupPageNextBtnClick(bool isLastTab)
    {


        if (isLastTab)
        {

            await Shell.Current
                .DisplayAlertAsync(
                    Shell.Current.Title,
                    "You have completed the setup wizard. You can access it later from the Help menu.",
                    "OK");
            return;
        }
        WelcomeTabIndexEnum++;

        switch (WelcomeTabIndexEnum)
        {
            case WelcomeTabViewIndexEnum.Folders:
                WelcomeStep = "Step 1 of 3: Add Music Folders";
                break;
            case WelcomeTabViewIndexEnum.LastFM:
                WelcomeStep = "Step 2 of 3: Connect Last.fm (Optional)";
                break;
            case WelcomeTabViewIndexEnum.TQL:
                WelcomeStep = DimmerLanguage.txt_stepthree;
                break;
            default:
                WelcomeStep = string.Empty;
                break;
        }
    }

    [RelayCommand]
    public void CopyAllSongsInNowPlayingQueueToMainSearchResult()
    {

        tempListOfSongs = new();
        tempListOfSongs.AddRange(SearchResults);
        SearchResultsHolder.Edit(updater =>
        {
            updater.Clear();
            updater.AddRange(PlaybackQueue);
        });



    }
    public async Task RevertBackToNowPlayingSongsAsync()
    {
        if (tempListOfSongs is null)
        {
            await Shell.Current.DisplayAlertAsync("List Empty", "The Temp list is null", "Ok");
            return;
        }
        SearchResultsHolder.Edit(upd =>
        {
            upd.Clear();
            upd.AddRange(tempListOfSongs);
        });
        tempListOfSongs.Clear();
    }
    List<SongModelView>? tempListOfSongs;

    public PlaylistModelView? GetLastPlaylist()
    {
        var realm = RealmFactory.GetRealmInstance();

        var lastSavedPlaySession = realm.All<PlaylistModel>().LastOrDefault();
        if (lastSavedPlaySession is null) return null;

        return lastSavedPlaySession.ToPlaylistModelView();
    }


    public async Task LoadLyricsFromOnlineOrDBIfNeededAsync(SongModelView concernedSong)
    {
        CancellationTokenSource cts = new();


        SelectedSong.SyncLyricsCol = await _lyricsMgtFlow.GetLyrics(concernedSong, cts.Token);
    }

    [ObservableProperty]
    public partial ObservableCollection<VisualFilterRule> ActiveFilterRules { get; set; } = new();
    [ObservableProperty]
    public partial string GeneratedTqlQuery { get; set; } = string.Empty;

    // Call this whenever the collection changes, or a chip is tapped
    public void UpdateGeneratedTql()
    {
        // Joins all rules with a space
        GeneratedTqlQuery = string.Join(" ", ActiveFilterRules.Select(r => r.ToTqlSnippet()));

        // You can instantly pass this to your TQL Search Pipeline here!
        // _searchQuerySubject.OnNext(GeneratedTqlQuery);
    }
    // In your ViewModel:
    [RelayCommand]
    public void ToggleRuleLogic(VisualFilterRule rule)
    {
        if (rule == null) return;

        // Cycle 0 -> 1 -> 2 -> 0 (Include -> Add -> Exclude)
        rule.LogicState = (rule.LogicState + 1) % 3;



        UpdateGeneratedTql();
    }

    [RelayCommand]
    public void RemoveRule(VisualFilterRule rule)
    {
        ActiveFilterRules.Remove(rule);
        UpdateGeneratedTql();
    }


    HashSet<ObjectId> hashSetOfCurrentSongsIdInOrder;
    public void SwapMainSongsToArtistSongs(ArtistModelView artist)
    {
        hashSetOfCurrentSongsIdInOrder = SearchResults.Select(x => x.Id).ToHashSet();
        if (artist.SongsByArtist is null) return;
        SearchResultsHolder.Edit(innerCache => innerCache.AddRange(artist.SongsByArtist));

    }
    [RelayCommand]
    public void LoadMoreSongs()
    {

    }
    public void SwapBackToMainSongs()
    {
        hashSetOfCurrentSongsIdInOrder = SearchResults.Select(x => x.Id).ToHashSet();



    }
    public void SwapToPlayBackQueueToSongs()
    {
        hashSetOfCurrentSongsIdInOrder = SearchResults.Select(x => x.Id).ToHashSet();

        SearchResultsHolder.Edit(innerCache => innerCache.AddRange(PlaybackQueue));

    }

    public void LoadFolderPaths()
    {
        FolderPaths = RealmFactory.GetRealmInstance().All<AppStateModel>().FirstOrDefaultNullSafe()?.UserMusicFolders.Select(x => x.SystemFolderPath).ToObservableCollection();
    }

    public async Task<AlbumModelView?> LoadAndSaveAlbumImageFromLastFMAsync(ArtistModelView? art, AlbumModelView? alb)
    {
        if (art is null || alb is null)
        {
            return null;
        }

        var lastFMAlb = await LastfmService.GetAlbumInfoAsync(art.Name, alb.Name);

        if (lastFMAlb is null) return null;

        var imgUrl = lastFMAlb.Images?.Where(x => !string.IsNullOrEmpty(x.Url))
            .LastOrDefault()?.Url;
        if (!string.IsNullOrEmpty(imgUrl))
        {
            alb.ImagePath = imgUrl;
            var realm = RealmFactory.GetRealmInstance();
            await realm.WriteAsync(() =>
            {
                var albInDb = realm.Find<AlbumModel>(alb.Id);
                alb.Url = lastFMAlb.Url;
                alb.ImagePath = imgUrl;
            });
        }
        return alb;
    }
    public void LoadCurrentAudioDevice()
    {
        SelectedAudioDevice = _audioService.GetCurrentAudioOutputDevice();
    }
    public async Task<SongModelView?> ParseSingleFileToSongModel(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        // 1. Fast Realm lookup (runs on calling thread, disposed immediately)
        using (var realm = RealmFactory.GetRealmInstance())
        {
            // Try exact match first (uses [Indexed] B-tree if FilePath is indexed), then case-insensitive fallback
            var existing = realm.All<SongModel>().Filter("FilePath == $0", filePath).FirstOrDefault()
                        ?? realm.All<SongModel>().Filter("FilePath ==[c] $0", filePath).FirstOrDefault();

            if (existing != null)
                return existing.ToSongModelView();
        }

        // 2. Not at that path -> parse on background thread
        return await Task.Run(() =>
        {
            ProcessingConfig config = new ProcessingConfig(); // Ensure SupportedAudioExtensions is populated!
            var metadataService = new MusicMetadataService();
            var processor = new AudioFileProcessor(metadataService, config);

            try
            {
                var result = processor.ProcessFile(filePath);
                if (!result.Success || result.ProcessedSong == null)
                {
                    Debug.WriteLine($"Single-file parse failed: {string.Join(", ", result.Errors)}");
                    return null;
                }

                // 3. Optional: check if same song exists in DB at a different path (via TitleDurationKey)
                using (var bgRealm = RealmFactory.GetRealmInstance())
                {
                    var sameSongElsewhere = bgRealm.All<SongModel>()
                        .Filter("TitleDurationKey == $0", result.ProcessedSong.TitleDurationKey)
                        .FirstOrDefault();

                    if (sameSongElsewhere != null)
                        return sameSongElsewhere.ToSongModelView();
                }

                return result.ProcessedSong;
            }
            finally
            {
                processor.Cleanup();
            }
        }).ConfigureAwait(false);
    }


    [RelayCommand]
    public async Task BackUpAppDataAsync()
    {
        var tempRealmPath = await BackupService.ExportRawRealmFileAsync(this.RealmFactory);
        if (string.IsNullOrEmpty(tempRealmPath))
            return;

        try
        {
            await using var stream = File.OpenRead(tempRealmPath);
            var saveResult = await CommunityToolkit.Maui.Storage.FileSaver.Default.SaveAsync(
                Path.GetFileName(tempRealmPath), stream, CancellationToken.None);

            IsBackUpDone = saveResult.IsSuccessful;
            StatusLabelText = saveResult.IsSuccessful
                ? $"Backup saved: {saveResult.FilePath}"
                : "Backup cancelled.";
        }
        finally
        {
            try { if (File.Exists(tempRealmPath)) File.Delete(tempRealmPath); } catch { }
        }
    }

    [RelayCommand]
    public async Task PickAndRestoreRealmBackupAsync()
    {
        var realmFileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        { DevicePlatform.Android, new[] { "application/octet-stream", "*/*" } },
        { DevicePlatform.WinUI, new[] { ".realm" } },
        { DevicePlatform.MacCatalyst, new[] { "public.data", "public.item" } },
        { DevicePlatform.iOS, new[] { "public.data", "public.item" } }
    });

        var picked = await FilePicker.Default.PickAsync(new PickOptions
        {
            PickerTitle = "Select a Dimmer (.realm) backup",
            FileTypes = realmFileTypes
        });

        if (picked == null) return;

        StatusLabelText = "Validating backup...";

        await using var stream = await picked.OpenReadAsync();
        var result = await BackupService.StageRealmRestoreAsync(stream);

        StatusLabelText = result.ToString();
        IsRestoreDone = result.Success;

        if (result.Success)
        {
            // Optional flag so startup recalculates stats after the swap completes
            Preferences.Set("Dimmer_PendingPostRestoreStats", true);
        }
    }
    [ObservableProperty]
    public partial string StatusLabelText { get; set; }
    [ObservableProperty]
    public partial bool IsBackUpDone { get; set; }
    [RelayCommand]
    public async Task ShareBackupAsync()
    {
        var tempRealmPath = await BackupService.ExportRawRealmFileAsync(this.RealmFactory);
        if (string.IsNullOrEmpty(tempRealmPath)) return;

        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = "Share Dimmer Backup",
            File = new ShareFile(tempRealmPath)
        });
    }
    private static readonly FilePickerFileType RealmFileTypes = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        { DevicePlatform.Android, new[] { "application/octet-stream", "*/*" } },
        { DevicePlatform.WinUI, new[] { ".realm" } },
        { DevicePlatform.MacCatalyst, new[] { "public.data", "public.item" } },
        { DevicePlatform.iOS, new[] { "public.data", "public.item" } }
    });


    // BTN 4: "Import History & Favorites (Cross-Device / No Restart)" -> Live Merge
    [RelayCommand]
    public async Task PickAndMergeRealmBackupAsync()
    {
        var picked = await FilePicker.Default.PickAsync(new PickOptions
        {
            PickerTitle = "Select a Dimmer (.realm) backup to merge",
            FileTypes = RealmFileTypes
        });
        if (picked == null) return;

        StatusLabelText = "Merging backup...";

        await using var stream = await picked.OpenReadAsync();
        var result = await BackupService.MergeFromRealmBackupAsync(stream);

        StatusLabelText = result.ToString();
        IsRestoreDone = result.Success;

        if (result.Success)
        {
            var redoStats = new StatsRecalculator(RealmFactory, _logger);
            _ = redoStats.RecalculateAllStatisticsAsync();
        }
    }
    [RelayCommand]
    public async Task PickAndStageRealmRestoreAsync()
    {
        var picked = await FilePicker.Default.PickAsync(new PickOptions
        {
            PickerTitle = "Select a Dimmer (.realm) backup",
            FileTypes = RealmFileTypes
        });
        if (picked == null) return;

        StatusLabelText = "Validating backup...";

        await using var stream = await picked.OpenReadAsync();
        var result = await BackupService.StageRealmRestoreAsync(stream);

        StatusLabelText = result.ToString();
        IsRestoreDone = result.Success;

        if (result.Success)
        {
            // Prompt user to restart the app so ApplyPendingRealmRestoreIfAny runs on next launch
            await Shell.Current.DisplayAlertAsync(
                "Restart Required",
                result.ToString(),
                "OK");
        }
    }

    public async Task PlayExternalSongsAsync(List<SongModelView> songModels)
    {
        //throw new NotImplementedException();
    }

    [RelayCommand]
    private async Task CopyFilePathToClipBoard (SongModelView selectedSong)
    {
        if (selectedSong is null) return;

        var SongPlatPath = selectedSong.PlatformPath;
        var songFormattedPath = selectedSong.FilePath;

        string clipBoardText = $"Raw Path: {SongPlatPath} {Environment.NewLine}FormattedPath: {songFormattedPath}";
        await Clipboard.Default.SetTextAsync(clipBoardText);
    }
}

public enum CollectionViewMode
{
    List,
    Grid
}
