global using ATL;
global using CommunityToolkit.Maui.Core;
global using DevExpress.Maui.Core;
global using Dimmer.Data.Models.LyricsModels;
global using Font = Microsoft.Maui.Font;
using Dimmer.ViewModel.StatsVMs;
using MongoDB.Bson;


namespace Dimmer.Views.SingleSong;

public partial class DetailsOverview : ContentPage
{


    public DetailsOverview(BaseViewModelAnd baseViewModel, SongStatsViewModel statsVM, LastFMViewModel lastFMVM)
	{
		InitializeComponent();
		MyViewModel = baseViewModel;
        StatsViewModel= statsVM;
        LastFMViewModel = lastFMVM;


	}
    public BaseViewModelAnd MyViewModel { get; }
    public SongStatsViewModel StatsViewModel { get; }
    public LastFMViewModel LastFMViewModel { get; }
    public SongModelView ConcernedSong { get; private set; }

    protected async override void OnAppearing()
    {
        base.OnAppearing();
        if (MyViewModel.SelectedSong is null) return;
        BindingContext = MyViewModel.SelectedSong;
        StatsScrollView.BindingContext = StatsViewModel;
        //StatsSectionPreview.BindingContext = StatsViewModel;

        ConcernedSong = MyViewModel.SelectedSong!;
        _ = Task.Run(() =>
        {

            //_ = StatsViewModel.LoadSongStatsAsync(MyViewModel.SelectedSong);
            _ = LastFMViewModel.LoadSelectedSongLastFMData();
        
            
        });
        if (OverViewTabview.SelectedItemIndex == 1)
        {
            EnsureStatsLoadedForCurrentSong();
        }

    }
    private void EnsureStatsLoadedForCurrentSong()
    {
        if (ConcernedSong is null) return;
        if (_loadedStatsSongId == ConcernedSong.Id) return;

        _loadedStatsSongId = ConcernedSong.Id;
        // Call directly on UI thread — SongStatsService handles the background offload safely
        StatsViewModel.LoadSong(ConcernedSong.Id);
    }

    private ObjectId? _loadedStatsSongId;
    protected override void OnDisappearing()
    {
        MyViewModel.CleanLyricsSearchProps();
        base.OnDisappearing();
    }
      
 

   




    private void Label_Loaded(object sender, EventArgs e)
    {

    }

   

   
    private async void AlbumChip_Tap(object sender, HandledEventArgs e)
    {
        var chip = (Chip)sender;
        var album = chip.TapCommandParameter as AlbumModelView;
        MyViewModel.SetSelectedAlbum(album);

        await Shell.Current.GoToAsync(nameof(AlbumPage));
    }

    private async void NavToArtistPage_Clicked(object sender, EventArgs e)
    {
        var btn = (DXButton)sender;
        var artist = btn.CommandParameter as ArtistModelView;
        MyViewModel.SetSelectedArtist(artist);
        //ArtistToSongPopup.Close();
        await Shell.Current.GoToAsync(nameof(ArtistPage));
    }

    private async void ArtistNamesChip_Tap(object sender, HandledEventArgs e)
    {
        var chip = ((Chip)sender);
        var chipX = chip.X;
        var chipY = chip.Y;
        if(this.ConcernedSong.ArtistToSong.Count==1)
        {
            MyViewModel.SetSelectedArtist(ConcernedSong.Artist);

            await Shell.Current.GoToAsync(nameof(ArtistPage));
            return;
        }
        //await ArtistToSongPopup.ShowAsync(this);
    }

    
   

    private void ActionsRadarChart_SelectionChanged(object sender, DevExpress.Maui.Charts.SelectionChangedEventArgs e)
    {
        
    }

    private void DetailPagesShimmerView_Loaded(object sender, EventArgs e)
    {
        
    }

    private async void EditLyrics_Clicked(object sender, EventArgs e)
    {
        SongLyricsDownloadPopup popup = new SongLyricsDownloadPopup(MyViewModel, MyViewModel.CurrentPlayingSongView);

        await popup.ShowAsync();

    }

    private void StatsSectionPreview_Loaded(object sender, EventArgs e)
    {
        //StatsSectionPreview.BindingContext = StatsViewModel;
    }

    private void ListInsights_Loaded(object sender, EventArgs e)
    {
        //StatsViewModel?.WhenPropertyChanged(nameof(StatsViewModel.ListInsights), v => StatsViewModel?.ListInsights)
        //    .Subscribe(insight =>
        //    {
        //        //ListInsights.ItemsSource = insight;
        //    });
    }

   



    private async void AddLyrics_Clicked(object sender, EventArgs e)
    {
        var localLyrics = await MyViewModel.LyricsMetadataService.GetLocalLyricsAsync(MyViewModel.SelectedSong!);
        if(string.IsNullOrEmpty(localLyrics))
        {
            SongLyricsDownloadPopup popup = new SongLyricsDownloadPopup(MyViewModel, MyViewModel.SelectedSong!);

            await popup.ShowAsync();
        }
    }

    private void TabView_PropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabView.SelectedItemIndex))
        {
            if (OverViewTabview.SelectedItemIndex == 1)
            {
                EnsureStatsLoadedForCurrentSong();
            }
        }
    }

    private async void PlaySong_Clicked(object sender, EventArgs e)
    {
        await MyViewModel.PlaySongAsync(MyViewModel.SelectedSong, CurrentPage.SingleSongPage);
    }


    private bool _isSharing;

    private async void ShareSongOverview_Clicked(object sender, EventArgs e)
    {
        var song = ConcernedSong;
        if (song is null || StatsViewModel.IsLoading || _isSharing) return;

        _isSharing = true;
        try
        {
            var topPairing = StatsViewModel.ListPerfectPairings?.FirstOrDefault();

            var card = new ShareableStatCardData(
                Kicker: "DIMMER SONG REPLAY",
                Headline: StatsViewModel.TextTotalTime?.Title ?? "Total Time",
                HeroValue: StatsViewModel.TextTotalTime?.Value ?? "0m",
                Subtitle: $"{StatsViewModel.TextCompletionRate?.Value ?? "0%"} completion • {StatsViewModel.TextLifespan?.Value ?? ""}",
                SubjectTitle: song.Title,
                SubjectSubtitle: $"{song.OtherArtistsName} • {song.AlbumName}",
                ArtworkPath: song.CoverImagePath,
                AccentHex: "#6A5ACD",
                Chips: new[]
                {
                new StatCardChip("Eddington No.", StatsViewModel.TextEddingtonNumber?.Value ?? "--"),
                new StatCardChip("Max Streak", StatsViewModel.TextPlayStreak?.Value ?? "--"),
                new StatCardChip("Hour of Power", StatsViewModel.TextHourOfPower?.Value ?? "--"),
                new StatCardChip("Top Pairing", topPairing?.PairedSongTitle ?? "--")
                });

            string pngPath = await StatShareCardService.RenderStatCardPngAsync(card);
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = $"Dimmer — {song.Title}",
                File = new ShareFile(pngPath, "image/png")
            });
        }
        finally
        {
            _isSharing = false;
        }
    }

    private void EditSong_Clicked(object sender, EventArgs e)
    {

    }
}
