using Dimmer.ViewModel.StatsVMs;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using MongoDB.Bson;
using NavigationEventArgs = Microsoft.UI.Xaml.Navigation.NavigationEventArgs;

namespace Dimmer.WinUI.Views.WinuiPages;

public sealed partial class AlbumPage : Page
{
    public BaseViewModelWin MyViewModel { get; private set; } = null!;
    public AlbumStatsViewModel MyAlbumStatsViewModel { get; private set; } = null!;
    public AlbumModelView? CurrentAlbum { get; private set; }

    private ObjectId? _loadedAlbumId;

    public AlbumPage()
    {
        InitializeComponent();
        MyViewModel = IPlatformApplication.Current!.Services.GetRequiredService<BaseViewModelWin>();
        MyAlbumStatsViewModel = IPlatformApplication.Current!.Services.GetRequiredService<AlbumStatsViewModel>();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        CurrentAlbum = e.Parameter as AlbumModelView ?? MyViewModel.SelectedAlbum;
        
        //Bindings.Update();

        //if (AlbumSelector.SelectedItem is SelectorBarItem item && item.Text == "Deep Analytics")
        //{
        //    EnsureAlbumStatsLoaded();
        //}
    }

    private void AlbumSelector_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        int idx = sender.Items.IndexOf(sender.SelectedItem);
        //TracksTab.Visibility = idx == 0 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
        //ArtistsTab.Visibility = idx == 1 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
        //AnalyticsTab.Visibility = idx == 2 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        if (idx == 2)
        {
            EnsureAlbumStatsLoaded();
        }
    }

    private void EnsureAlbumStatsLoaded()
    {
        if (CurrentAlbum is null || _loadedAlbumId == CurrentAlbum.Id) return;
        _loadedAlbumId = CurrentAlbum.Id;
        MyAlbumStatsViewModel.LoadAlbum(CurrentAlbum.Id);
    }

    private async void PlayAlbumBtn_Click(object sender, RoutedEventArgs e)
    {
        var songs = CurrentAlbum?.SongsInAlbum;
        if (songs is null || songs.Count == 0) return;

        await MyViewModel.PlaySongAsync(songs[0], CurrentPage.HomePage, songs);
    }

    private async void AlbumSongsDG_CellDoubleTapped(object sender, TableViewCellDoubleTappedEventArgs e)
    {
        var slott = e.Slot;
        
        //if (e.RowData is not SongModelView song) return;
        //await MyViewModel.PlaySongAsync(song, CurrentPage.HomePage, CurrentAlbum?.SongsInAlbum);
    }

    private void ArtistCard_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ArtistModelView artist)
        {
            MyViewModel.SetSelectedArtist(artist);
            Frame?.Navigate(typeof(ArtistPage));
        }
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        // Keep stats alive if singleton, or dispose if transient
    }

   

}