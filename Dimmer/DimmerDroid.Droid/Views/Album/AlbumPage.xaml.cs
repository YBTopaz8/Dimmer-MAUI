using Dimmer.Charts.Services;
using Dimmer.ViewModel.StatsVMs;
using MongoDB.Bson;
using static Dimmer.Charts.Services.AlbumStatsService;

namespace Dimmer.Views.Album;

public partial class AlbumPage : ContentPage
{
    public BaseViewModelAnd MyViewModel { get; }
    public AlbumStatsViewModel AlbumStatsVM { get; }
    public LastFMViewModel MylastFMViewModel { get; }

    private ObjectId? _loadedAlbumStatsId;

    public AlbumPage(
        BaseViewModelAnd baseViewModel,
        AlbumStatsViewModel albumStatsVM,
        LastFMViewModel lastFMVM)
    {
        InitializeComponent();
        MyViewModel = baseViewModel;
        AlbumStatsVM = albumStatsVM;
        MylastFMViewModel = lastFMVM;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (MyViewModel.SelectedAlbum is null) return;

        BindingContext = MyViewModel.SelectedAlbum;
        AnalyticsTab.BindingContext = AlbumStatsVM;
        AnalyticsScrollView.BindingContext = AlbumStatsVM;
        if (AlbumTabView.SelectedItemIndex == 2)
        {
            EnsureAlbumStatsLoaded();
        }

        await MylastFMViewModel.LoadAlbumLastFMDataAsync(MyViewModel.SelectedAlbum);
    }

    private void AlbumTabView_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabView.SelectedItemIndex) &&
            AlbumTabView.SelectedItemIndex == 2)
        {
            EnsureAlbumStatsLoaded();
        }
    }

    private void EnsureAlbumStatsLoaded()
    {
        var album = MyViewModel.SelectedAlbum;
        if (album is null || _loadedAlbumStatsId == album.Id) return;

        _loadedAlbumStatsId = album.Id;
        AlbumStatsVM.LoadAlbum(album.Id);
    }

    private async void PlayAlbum_Clicked(object sender, EventArgs e)
    {
        var songs = MyViewModel.SelectedAlbum?.SongsInAlbum;
        if (songs is null || songs.Count == 0) return;

        await MyViewModel.PlaySongAsync(songs[0], CurrentPage.HomePage, songs);
    }

    private async void AlbumArtistChip_Tap(object sender, HandledEventArgs e)
    {
        if (sender is not Chip chip || chip.TapCommandParameter is not ArtistModelView artist)
            return;

        MyViewModel.SetSelectedArtist(artist);
        await Shell.Current.GoToAsync(nameof(ArtistPage), true);
    }

    private void SongsCV_PropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SongsCV.VisibleItemCount))
        {
            var newCount = (SongsCV.ItemsSource as ReadOnlyObservableCollection<SongModelView>)?.Count;
            _ = newCount;
        }
    }

    private async void ImageOnCollectionViewTapped(object sender, TappedEventArgs e)
    {
        if (e.Parameter is not SongModelView song) return;
        MyViewModel.SelectedSong = song;
        await Shell.Current.GoToAsync(nameof(DetailsOverview), true);
    }

    private async void TapToPlaySongGestRecog_Tapped(object sender, TappedEventArgs e)
    {
        if (sender is not View view || view.BindingContext is not SongModelView song)
            return;

        var songsInAlbum = MyViewModel.SelectedAlbum?.SongsInAlbum;
        await MyViewModel.PlaySongAsync(song, CurrentPage.HomePage, songsInAlbum);
    }

    private void OtherArtistsName_Clicked(object sender, EventArgs e)
    {
        if (sender is not DXButton dxBtn || dxBtn.CommandParameter is not SongModelView song)
            return;

        MyViewModel.SelectedSong = song;
        var songHandle = SongsCV.FindItemHandle(song);
        SongsCV.ScrollTo(songHandle, DXScrollToPosition.Start);
        ArtistsMgtBtmSheet.Show(BottomSheetState.HalfExpanded);
    }

    private async void MoreBtn_Tap(object sender, DXTapEventArgs e)
    {
        if (sender is not DXButton btn || btn.CommandParameter is not SongModelView song)
            return;

        string action = await Shell.Current.DisplayActionSheetAsync(
            song.Title,
            "Cancel",
            null,
            "View Song Details",
            "View Artists");

        if (action == "View Song Details")
        {
            MyViewModel.SelectedSong = song;
            await Shell.Current.GoToAsync(nameof(DetailsOverview), true);
        }
        else if (action == "View Artists")
        {
            MyViewModel.SelectedSong = song;
            ArtistsMgtBtmSheet.Show(BottomSheetState.HalfExpanded);
        }
    }

    private void PreviewArtistSongsBtn_CheckedChanged(object sender, ValueChangedEventArgs<bool> e)
    {
        if (sender is not DXToggleButton send || send.CommandParameter is not ArtistModelView artist)
            return;

        if (e.NewValue)
            MyViewModel.SwapMainSongsToArtistSongs(artist);
        else
            MyViewModel.SwapBackToMainSongs();
    }

    private async void ViewArtist_Clicked(object sender, EventArgs e)
    {
        if (sender is not DXButton send || send.CommandParameter is not ArtistModelView artist)
            return;

        MyViewModel.SetSelectedArtist(artist);
        await ArtistsMgtBtmSheet.CloseAsync();
        await Shell.Current.GoToAsync(nameof(ArtistPage), true);
    }

    



private bool _isSharing;

    private async void ShareAlbumOverview_Clicked(object sender, EventArgs e)
    {
        var album = MyViewModel.SelectedAlbum;
        if (album is null) return;

        AlbumDateFilterPicker.ItemsSource = Enum.GetValues<DateRangeFilter>().ToList();
        AlbumDateFilterPicker.SelectedItem = DateRangeFilter.AllTime;

        AlbumHeroSongPicker.ItemsSource = album.SongsInAlbum?.ToList() ?? new List<SongModelView>();
        AlbumHeroSongPicker.SelectedItem = null;

        AlbumWrappedBuilderSheet.Show();
    }

    private async void GenerateAlbumWrapped_Clicked(object sender, EventArgs e)
    {
        var album = MyViewModel.SelectedAlbum;
        if (album is null) return;

        if (!int.TryParse(AlbumTopCountEntry.Text, out int topX) || topX <= 0)
            topX = 10;

        var filter = AlbumDateFilterPicker.SelectedItem is DateRangeFilter f ? f : DateRangeFilter.AllTime;
        var heroSong = AlbumHeroSongPicker.SelectedItem as SongModelView;

        var options = new AlbumWrappedOptions(
            AlbumId: album.Id,
            Filter: filter,
            TopCount: topX,
            IncludeIsFavorite: AlbumFavSwitch.IsToggled,
            IncludePlayCount: AlbumPlayCountSwitch.IsToggled,
            IncludeTopTracks: AlbumTopTracksSwitch.IsToggled,
            IncludeMostSkipped: AlbumSkippedSwitch.IsToggled,
            IncludeArtists: AlbumArtistsSwitch.IsToggled,
            IncludePacingStats: AlbumPacingSwitch.IsToggled,
            HeroSongId: heroSong?.Id);

        AlbumWrappedBuilderSheet.Close();

        var payload = await AlbumStatsVM.BuildWrappedAsync(options);
        string pngPath = await StatShareCardService.RenderWrappedCardPngAsync(payload);
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = $"Dimmer — {album.Name} Wrapped",
            File = new ShareFile(pngPath, "image/png")
        });
    }
}