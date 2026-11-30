

using DevExpress.Maui.DataGrid;
using Dimmer.Hoarder;
using Dimmer.ViewModel.StatsVMs;
using MongoDB.Bson;

namespace Dimmer.Views.Artist;

public partial class ArtistPage : ContentPage
{
    public ArtistPage(BaseViewModelAnd baseViewModel, ArtistStatsViewModel statsVM,
    LastFMViewModel lastFMVM)

    {
        InitializeComponent();
        MyViewModel = baseViewModel;
        MylastFMViewModel = lastFMVM;
        StatsVM = statsVM;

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
        AnalyticsTab.BindingContext = StatsVM;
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

}