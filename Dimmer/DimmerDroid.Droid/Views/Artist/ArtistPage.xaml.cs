

using DevExpress.Maui.DataGrid;
using Dimmer.Charts.Services;
using Dimmer.Hoarder;
using Dimmer.ViewModel.StatsVMs;
using MongoDB.Bson;
using static Dimmer.Charts.Services.ArtistStatsService;

namespace Dimmer.Views.Artist;

public partial class ArtistPage : ContentPage
{
    private readonly StatShareCardService _shareCardService;

    public ArtistPage(BaseViewModelAnd baseViewModel, ArtistStatsViewModel statsVM,
    LastFMViewModel lastFMVM, StatShareCardService shareCardService)

    {
        InitializeComponent();
        MyViewModel = baseViewModel;
        MylastFMViewModel = lastFMVM;
        StatsVM = statsVM;
        _shareCardService = shareCardService;
    }
    public BaseViewModelAnd MyViewModel { get; }

    LastFMViewModel MylastFMViewModel { get; }
    public ArtistStatsViewModel StatsVM { get; }

    private async void LoadLastFMInfo_Clicked(object sender, EventArgs e)
    {
        await MylastFMViewModel.LoadArtistLastFMDataAsync(MyViewModel.SelectedArtist);
    }


    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (MyViewModel.SelectedArtist is null) return;

        BindingContext = MyViewModel.SelectedArtist;
        AnalyticsScrollView.BindingContext = StatsVM;
        if (ArtistTabView.SelectedItemIndex == 2)
        {
            EnsureArtistStatsLoaded();
        }
    }
    private ObjectId? _loadedArtistStatsId;
    private void ArtistTabView_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabView.SelectedItemIndex) &&
            ArtistTabView.SelectedItemIndex == 2)
        {
            EnsureArtistStatsLoaded();
        }
    }

    private void EnsureArtistStatsLoaded()
    {
        var artist = MyViewModel.SelectedArtist;
        if (artist is null || _loadedArtistStatsId == artist.Id) return;

        _loadedArtistStatsId = artist.Id;
        StatsVM.LoadArtist(artist.Id);
    }


    private void ExportEvt_Tap(object sender, HandledEventArgs e)
    {
        var dgView = ((Chip)sender).TapCommandParameter as DevExpress.Maui.DataGrid.DataGridView;

        var linkk = dgView.GetExportLink();

        var pdfExp = new DevExpress.XtraPrinting.PdfExportOptions();
        pdfExp.ShowPrintDialogOnOpen = true;
        linkk.ExportToPdf(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments), pdfExp);
    }



    private async void CurrentPlayingCoverTapGesture_Tapped(object sender, TappedEventArgs e)
    {
        var song = ((View)sender).BindingContext as SongModelView;
        MyViewModel.SelectedSong = song;
        await Shell.Current.GoToAsync(nameof(DetailsOverview), true);
    }

    private async void MiddleGridSection_Tapped(object sender, TappedEventArgs e)
    {
        var send = (View)sender;
        var song = (SongModelView)send.BindingContext;
        await MyViewModel.PlaySongAsync(song, CurrentPage.HomePage, MyViewModel.SearchResults);
    }

    private void TitleChip_Tap(object sender, HandledEventArgs e)
    {

    }

    private void ArtistChip_Tap(object sender, HandledEventArgs e)
    {

    }

    private void ArtistChip_LongPress(object sender, HandledEventArgs e)
    {

    }

    private void ChartsScrollView_Loaded(object sender, EventArgs e)
    {
        //ChartsScrollView.BindingContext = StatsVM;
    }

    private async void MyPage_Loaded(object sender, EventArgs e)
    {

        await MylastFMViewModel.LoadArtistLastFMDataAsync(MyViewModel.SelectedArtist);
        
    }

    private void ChartsScrollView_Scrolled(object sender, ScrolledEventArgs e)
    {
        
    }
    
    private async void PlayAllArtistSongs_Clicked(object sender, EventArgs e)
    {
        var songs = MyViewModel.SelectedArtist?.SongsByArtist;
        if (songs is null || songs.Count == 0) return;

        await MyViewModel.PlaySongAsync(songs[0], CurrentPage.SingleArtistPage, songs);
    }

    private async void PlayTrack_Clicked(object sender, EventArgs e)
    {
        if (sender is not DXButton btn || btn.CommandParameter is not SongModelView song) return;

        var songs = MyViewModel.SelectedArtist?.SongsByArtist;
        await MyViewModel.PlaySongAsync(song, CurrentPage.SingleArtistPage, songs);
    }

    
    private async void AlbumsCV_TapConfirmed(object sender, DevExpress.Maui.CollectionView.CollectionViewGestureEventArgs e)
    {
        AlbumModelView? alb = e.Item as AlbumModelView;
        if (alb is not null)
        {
            MyViewModel.SetSelectedAlbum(alb);
            await Shell.Current.GoToAsync(nameof(AlbumPage),true);
        }
    }

    private async void SongCV_TapConfirmed(object sender, DevExpress.Maui.CollectionView.CollectionViewGestureEventArgs e)
    {
        SongModelView? song = e.Item as SongModelView;
        if (song is not null)
        {
            MyViewModel.SelectedSong = song;
            await Shell.Current.GoToAsync(nameof(DetailsOverview), true);
        }
    }

    private void Label_Loaded(object sender, EventArgs e)
    {

    }

    private async void ShareArtistReplay_Clicked(object sender, EventArgs e)
    {
        var artist = MyViewModel.SelectedArtist;
        if (artist is null) return;

        ArtistDateFilterPicker.ItemsSource = Enum.GetValues<DateRangeFilter>().ToList();
        ArtistDateFilterPicker.SelectedItem = DateRangeFilter.AllTime;

        ArtistHeroSongPicker.ItemsSource = artist.SongsByArtist?
            .Where(s => s != null)
            .Cast<SongModelView>()
            .ToList() ?? new List<SongModelView>();
        ArtistHeroSongPicker.SelectedItem = null;

        ArtistWrappedBuilderSheet.Show();
    }

    private async void GenerateArtistWrapped_Clicked(object sender, EventArgs e)
    {
        var artist = MyViewModel.SelectedArtist;
        if (artist is null) return;

        if (!int.TryParse(ArtistTopCountEntry.Text, out int topX) || topX <= 0)
            topX = 10;

        var filter = ArtistDateFilterPicker.SelectedItem is DateRangeFilter f ? f : DateRangeFilter.AllTime;
        var heroSong = ArtistHeroSongPicker.SelectedItem as SongModelView;

        var options = new ArtistWrappedOptions(
            ArtistId: artist.Id,
            Filter: filter,
            TopCount: topX,
            IncludeIsFavorite: ArtistFavSwitch.IsToggled,
            IncludePlayCount: ArtistPlayCountSwitch.IsToggled,
            IncludeTopSongs: ArtistTopSongsSwitch.IsToggled,
            IncludeTopAlbums: ArtistTopAlbumsSwitch.IsToggled,
            IncludeDeepCuts: ArtistDeepCutsSwitch.IsToggled,
            IncludeEras: ArtistErasSwitch.IsToggled,
            HeroSongId: heroSong?.Id);

        ArtistWrappedBuilderSheet.Close();

        var payload = await StatsVM.BuildWrappedAsync(options);
        string pngPath = await StatShareCardService.RenderWrappedCardPngAsync(payload);
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = $"Dimmer — {artist.Name} Wrapped",
            File = new ShareFile(pngPath, "image/png")
        });
    }
    private async void ShareLoyaltyStat_Tap(object sender, HandledEventArgs e)
    {
        var artist = MyViewModel.SelectedArtist;
        if (artist is null || StatsVM.TextLoyaltyIndex is null) return;

        var card = new ShareableStatCardData(
            Kicker: "ARTIST STAT SPOTLIGHT",
            Headline: StatsVM.TextLoyaltyIndex.Title,
            HeroValue: StatsVM.TextLoyaltyIndex.Value,
            Subtitle: StatsVM.TextLoyaltyIndex.Subtitle,
            SubjectTitle: artist.Name,
            SubjectSubtitle: "My Dimmer Library Share",
            ArtworkPath: artist.ImagePath,
            AccentHex: "#4CAF50",
            Chips: new[]
            {
            new StatCardChip("Catalog Explored", StatsVM.TextCatalogCompletion?.Value ?? "--"),
            new StatCardChip("Pareto (80/20)", StatsVM.TextParetoPrinciple?.Value ?? "--")
            });

        await ShareCardAsync(card);
    }

    private async void ShareArtistHistory_Tap(object sender, HandledEventArgs e)
    {
        var artist = MyViewModel.SelectedArtist;
        if (artist is null) return;

        var card = new ShareableStatCardData(
            Kicker: "MY ARTIST TIMELINE",
            Headline: "Gateway Album",
            HeroValue: StatsVM.TextGatewayAlbum?.Value ?? "--",
            Subtitle: $"Fandom Status: {StatsVM.TextArtistStatus?.Value ?? "Active"}",
            SubjectTitle: artist.Name,
            SubjectSubtitle: StatsVM.TextLifespan?.Value ?? "",
            ArtworkPath: artist.ImagePath,
            AccentHex: "#FF9800",
            Chips: new[]
            {
            new StatCardChip("Anchor Album", StatsVM.TextAnchorAlbum?.Value ?? "--"),
            new StatCardChip("Comeback Month", StatsVM.TextComebackMonth?.Value ?? "--"),
            new StatCardChip("Time to 50 Plays", StatsVM.TextFandomVelocity?.Value ?? "--"),
            new StatCardChip("Weekend Bias", StatsVM.TextWeekendBias?.Value ?? "--")
            });

        await ShareCardAsync(card);
    }

    private async Task ShareCardAsync(ShareableStatCardData cardData)
    {
        
        string pngPath = await StatShareCardService.RenderStatCardPngAsync(cardData);

        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = $"Dimmer — {cardData.Headline}",
            File = new ShareFile(pngPath, "image/png")
        });
    }
}