
global using Dimmer.Views.CustomViews;
global using View = Microsoft.Maui.Controls.View;
using CommunityToolkit.Maui.Alerts;
using DevExpress.Data.Filtering;
using DevExpress.Maui.CollectionView;
using DevExpress.Maui.Editors;
using Dimmer.Charts.Services;
using Dimmer.Data.ModelView.DimmerSearch;
using Dimmer.DimmerSearch.TQL;
using Dimmer.Utilities;
using Dimmer.Utilities.ViewsUtils;
using Dimmer.ViewModel.StatsVMs;
using DynamicData;
using Syncfusion.Maui.Toolkit.Internals;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using static Dimmer.Charts.Services.GeneralStatsService;
using DeviceInfo = Microsoft.Maui.Devices.DeviceInfo;
using Label = Microsoft.Maui.Controls.Label;


namespace Dimmer.Views;

public partial class HomePage : ContentPage
{
    GeneralStatsService _generalStatsService;
    StatShareCardService _shareCardService;
    public HomePage(BaseViewModelAnd viewModelAnd, GeneralStatsService generalStatsSer,
         StatShareCardService statService, LastFMViewModel lastFMVM, LoginViewModel loginVM, GeneralStatsViewModel generalStatsVM)
    {
        InitializeComponent();

        _shareCardService=statService;
        BindingContext = viewModelAnd;
        MyViewModel = viewModelAnd;
        MyLastFMViewModel = lastFMVM;
        MyLoginVM = loginVM;
        GeneralStatsTabView?.BindingContext = generalStatsVM;
        compDisp = new();
        _generalStatsService = generalStatsSer;


        MyLastFMViewModel.LoadBaseViewModel(viewModelAnd);
        _ = Task.Run(() => loginVM.InitializeAsync());
     
    }
    
    BaseViewModelAnd MyViewModel { get; }
    public LastFMViewModel MyLastFMViewModel { get; }
    public LoginViewModel MyLoginVM { get; }


    protected override void OnDisappearing()
    {
        compDisp.Dispose();
        base.OnDisappearing();
    }

    protected async override void OnAppearing()
    {
        base.OnAppearing();
        compDisp = new();

        Utils.AppLogUtils.AppLogServiceEntryModel? appLogEntry = AppLogService.ConsumeLastCrashFlag();

        if (appLogEntry is not null)
        {
            var msgLog = $"Last Crash Log:\n Message: {appLogEntry.Message}\n StackTrace: {appLogEntry.StackTrace}\n" +
                $"TimeStamp: {appLogEntry.Timestamp} \n {appLogEntry.ExceptionType} \n Level:{appLogEntry.Level}\n Is Terminating: {appLogEntry.IsTerminating}\n " +
                $"Source{appLogEntry.Source}";
            var res= await Shell.Current.DisplayAlertAsync(appLogEntry.Level.ToString(),message:msgLog,accept:"Send Report",cancel:"OK");
            if(res)
            {      
                await Clipboard.Default.SetTextAsync(msgLog);

                var snackMsg = "Crash log copied to clipboard. Please paste it in your email or message to support.";
                CommunityToolkit.Maui.Alerts.Toast msgToast = new CommunityToolkit.Maui.Alerts.Toast() { Text = snackMsg, Duration = CommunityToolkit.Maui.Core.ToastDuration.Short };

                await msgToast.Show();
            }
        }


    }
    private async void MyPage_Loaded(object sender, EventArgs e)
    {

        MyViewModel.WhenPropertyChanged(nameof(MyViewModel.HomePageIndex), v => MyViewModel.HomePageIndex)
           .ObserveOn(RxSchedulers.UI)
           .Subscribe(homePageIndex =>
           {
               switch (homePageIndex)
               {
                   case 0:
                       if (!string.IsNullOrEmpty(MyViewModel.CurrentPlayingSongView.TitleDurationKey))
                       {
                           BtmBarMainExpander.IsExpanded = true;
                       }
                       break;
                   default:
                       BtmBarMainExpander.IsExpanded = false;
                       break;
               }
           });


        if (!MyViewModel.IsInitialized)
        {
            InitializeAppLogic();

        }

        MyViewModel.StartTQLPipeLine();
    }
    CompositeDisposable compDisp;

    private void InitializeAppLogic()
    {
        _= Task.Run(async () =>
           {
               try
               {

                   var startTime = Java.Lang.JavaSystem.CurrentTimeMillis();

                   await MyViewModel.InitializeAllVMCoreComponents();

                   var duration = Java.Lang.JavaSystem.CurrentTimeMillis() - startTime;
                   Console.WriteLine($"InitializeAppLogic took {duration}ms");
                   if (duration > 2000)
                       Android.Util.Log.Warn("ANR_WARNING", $"InitializeAppLogic took {duration}ms - ANR risk!");
               }
               catch (Exception ex)
               {
                   await Shell.Current.DisplayAlertAsync("Fatal Error Init Logic", ex.Message, "ok");
                   Console.WriteLine($"VM INIT CRASH: {ex}");
                   Android.Util.Log.Error("DIMMER_INIT", ex.ToString());
               }
           });
    }

    private async void TapToPlaySongGestRecog_Tapped(object sender, TappedEventArgs e)
    {
        var send = (View)sender;
        var song = (SongModelView)send.BindingContext;
        if (song.TitleDurationKey == MyViewModel.CurrentPlayingSongView.TitleDurationKey) return;

        if (BtmBarMainExpander.IsExpanded)
        {
            MyViewModel.SelectedSong = song;
            if (SelectedSongAlbumExp.IsExpanded)
            {
                MyViewModel.SetSelectedAlbum(song.Album);
            }
            return;
        }
        //var songsInCV = SongsCV.ItemsSource;

        
        List<SongModelView> songsInCV = new();
        for (int i = 0; i < SongsCV.VisibleItemCount; i++)
        {
            var itemHandle = SongsCV.GetItemHandleByVisibleIndex(i);

            if (SongsCV.GetItem(itemHandle) is not SongModelView songByItemHandle) continue;
            songsInCV.Add(songByItemHandle);
        }



        await MyViewModel.PlaySongAsync(song, CurrentPage.HomePage, songsInCV);
    }

    private void CurrentPlayingArtistChip_LongPress(object sender, HandledEventArgs e)
    {

    }

    private void NPMiddleGridSection_Tapped(object sender, TappedEventArgs e)
    {

    }

    private void BtmBarCoverImageView_Loaded(object sender, EventArgs e)
    {
        DXImage img = (DXImage)sender;
        var platView = img.Handler?.PlatformView as Android.Views.View;
        if (platView is null)
            return;
        platView.Click -= PlatView_Click;
        platView.Click += PlatView_Click;
        
      
    }

    private void PlatView_Click(object? sender, EventArgs e)
    {
        var songHandle = SongsCV.FindItemHandle(MyViewModel.CurrentPlayingSongView);
        HapticFeedback.Default.Perform(HapticFeedbackType.Click);
        SongsCV.ScrollTo(songHandle, DevExpress.Maui.Core.DXScrollToPosition.Start);
    }

    private void CurrentPlayingTitleChip_Tap(object sender, DXTapEventArgs e)
    {
        MainPageTabView.SelectedItemIndex = 1;
    }

    private void SearchBtn_Clicked(object sender, EventArgs e)
    {
        SearchText.Focus();

    }

    private void SongInCVTapGR_Tapped(object sender, TappedEventArgs e)
    {

    }



    private void MoreBtn_Tap(object sender, DXTapEventArgs e)
    {

        var send = (View)sender;
        var song = (SongModelView)send.BindingContext;
        MyViewModel.SelectedSong = song;
        MyViewModel.RefreshCurrentDominantAndContrastingColor(song);
        BtmBarMainExpander.Commands.Expand.Execute(null);

        if (string.IsNullOrWhiteSpace(MyViewModel.CurrentPlayingSongView.TitleDurationKey))
        {
            NowPlayingBtmExpander.SetIsExpanded(false, true);
        }

        BtmBarExpander.Commands.Expand.Execute(null);
    }

    private async void ImageOnCollectionViewTapped(object sender, TappedEventArgs e)
    {
        switch (this.CurrentViewMode)
        {
            case SongViewMode.Linear:
                break;
            case SongViewMode.Search:
                var song = (SongModelView)e.Parameter;
                if (song is not null)
                {
                    MyViewModel.AddToNext(new List<SongModelView>() { song });
                    await MyViewModel.NextTrackAsync();
                }
                break;
            case SongViewMode.Grid:
                break;
            case SongViewMode.MultiSelect:
                break;
            default:
                break;
        }
    }

    private void EditSongChip_Tap(object sender, HandledEventArgs e)
    {

    }

    private void ViewSongChip_Tap(object sender, HandledEventArgs e)
    {

    }

    private void MoreDXButton_Clicked(object sender, EventArgs e)
    {
        View currentBtnView= (View)sender;
        
        
    
    }



    private async void PlayNextBtn_Clicked(object sender, EventArgs e)
    {
        if (MyViewModel.SelectedSong is null)
            return;
        var song = MyViewModel.SelectedSong;
        MyViewModel.AddToNext(new List<SongModelView>() { song });


        var snackMsg = $"Added {song.Title} by {MyViewModel.SelectedSong.ArtistName} to Next in Queue";

        CommunityToolkit.Maui.Alerts.Toast msgToast = new CommunityToolkit.Maui.Alerts.Toast() { Text = snackMsg, Duration = CommunityToolkit.Maui.Core.ToastDuration.Short };

        BtmBarExpander.Commands.Collapse.Execute(null);
        await msgToast.Show();
    }

    private void SelectedSongBtmSheetAlbumNameChip_Tap(object sender, HandledEventArgs e)
    {

    }


    private async void SelectedSongBtmSheetArtistNameChip_Tap(object sender, HandledEventArgs e)
    {

        var send = (View)sender;
        var song = MyViewModel.SelectedSong;
        if (song is null)
            return;

        MyViewModel.SetSelectedArtist(song.Artist);
        BtmBarExpander.Commands.Collapse.Execute(null);
        await Shell.Current.GoToAsync(nameof(ArtistPage), true);
    }

    private async void ViewSongBtn_Clicked(object sender, EventArgs e)
    {
        


        if (Shell.Current.CurrentPage.GetType() != typeof(DetailsOverview))
            await Shell.Current.GoToAsync(nameof(DetailsOverview), true);
    }



    private async void ArtistNameBtn_Clicked(object sender, EventArgs e)
    {
        var send = (DXButton)sender;
        var artist = (ArtistModelView)send.CommandParameter as ArtistModelView;

        MyViewModel.SetSelectedArtist(artist);

        await Shell.Current.GoToAsync(nameof(ArtistPage), true);

    }

    private async void AlbumBtn_Clicked(object sender, EventArgs e)
    {
        var send = (View)sender;
        var song = MyViewModel.SelectedSong;
        if (song is null)
            return;
        MyViewModel.SetSelectedAlbum(song.Album);


        await Shell.Current.GoToAsync(nameof(AlbumPage), true);
    }

    private async void SingleSongPopup_Loaded(object sender, EventArgs e)
    {
    }

  
    private void ActionsRadarChart_SelectionChanged(object sender, DevExpress.Maui.Charts.SelectionChangedEventArgs e)
    {

    }

    




    private void DrawerHamburger_Clicked(object sender, EventArgs e)
    {
        Shell.Current.FlyoutIsPresented = true;

    }


    private void DXButton_Clicked(object sender, EventArgs e)
    {

    }

    private void PlaybackQueueGrid_Loaded(object sender, EventArgs e)
    {
        MyViewModel.WhenPropertyChanged(nameof(MyViewModel.PlaybackQueue), v => MyViewModel.PlaybackQueue)
            .ObserveOn(RxSchedulers.UI)
            .Subscribe(pbQueue =>
            {
                if (pbQueue is null )
                {
                    return;
                }
                if (pbQueue.Count < 1)
                {
                    PlaybackQueueGrid.IsVisible = false;
                }
                else
                {
                    PlaybackQueueGrid.IsVisible = true;
                }
            });

    }

    private void NowPlayingHighlightBtn_TapPressed(object sender, DXTapEventArgs e)
    {
        MainPageTabView.SelectedItemIndex = 1;
    }

    private void BtmBarGrid_Loaded(object sender, EventArgs e)
    {
        MyViewModel.WhenPropertyChanged(nameof(MyViewModel.CurrentPlayingSongView), v => MyViewModel.CurrentPlayingSongView)
            .ObserveOn(RxSchedulers.UI)
            .Subscribe(song =>
            {
                if (string.IsNullOrEmpty(song.TitleDurationKey))
                {
                    BtmBarMainExpander.IsExpanded = false;
                    
                }
                else if(!string.IsNullOrEmpty(song.TitleDurationKey) && MyViewModel.HomePageIndex==0)
                {
                    BtmBarMainExpander.IsExpanded = true;
                    
                }
            });

    }

    private void NowPlayingView_SwitchToPlayBackQueue(object sender, EventArgs e)
    {
        MainPageTabView.SelectedItemIndex = 2;
    }

    private void PlaybackQueueCV_Scrolled(object sender, DevExpress.Maui.CollectionView.DXCollectionViewScrolledEventArgs e)
    {

    }

    private async void PlaySongInQueue_Tap(object sender, DXTapEventArgs e)
    {
        var send = (View)sender;
        var song = (SongModelView)send.BindingContext;

        await MyViewModel.PlaySongWithActionAsync(song, PlaybackAction.JumpInQueue);

    }

    private async void AddSongToFav_Tap(object sender, DevExpress.Maui.Core.DXTapEventArgs e)
    {
        DXButton send = (DXButton)sender;
        var song = send.CommandParameter as SongModelView;
        if (song is null)
            return;
        await MyViewModel.AddFavoriteRatingToSongAsync(song);
    }


    private async void RemoveSongFromQueueBtn_TapPressed(object sender, DevExpress.Maui.Core.DXTapEventArgs e)
    {
        var send = (View)sender;
        var song = (SongModelView)send.BindingContext;

        await MyViewModel.RemoveFromQueue(song);
    }

    private void ScrollToInPlayBackQueue_Tap(object sender, DXTapEventArgs e)
    {
        var curIndex = MyViewModel.PlaybackQueue.IndexOf(MyViewModel.CurrentPlayingSongView); 
        var curHandle = PlaybackQueueCV.GetItemHandle(curIndex);
        PlaybackQueueCV.ScrollTo(curHandle, DXScrollToPosition.Start);
    }

    List<string> SortItems = new List<string>();
    private void FilterChipGroup_Loaded(object sender, EventArgs e)
    {
    }


    //private async void SelectedSongBtmSheetAlbumNameChip_Tap(object sender, HandledEventArgs e)
    //{

    //    var send = (View)sender;
    //    var song = MyViewModel.SelectedSong;
    //    if(song is null)
    //        return;
    //    MyViewModel.SetSelectedAlbum(song.Album);

    //    await SingleSongBtmSheet.CloseAsync();
    //    await Shell.Current.GoToAsync(nameof(AlbumPage), true);
    //}

    private void SongsCV_PropertyChanged(object sender, PropertyChangedEventArgs e)
    {
       

    }

    private void SortByChipGroup_SelectionChanged(object sender, EventArgs e)
    {
        FilterChipGroup send = (FilterChipGroup)sender;
        var indices = send.SelectedIndexes;
    }
    
                    
    private void SortByListPicker_Loaded(object sender, EventArgs e)
    {
    }

    private void SortByListPicker_FilterChanged(object sender, FilterChangedEventArgs e)
    {

    }

    private void SortByListPicker_PickerShowing(object sender, PickerShowingEventArgs e)
    {

    }

    private void AddToQueueButton_Clicked(object sender, EventArgs e)
    {
        
    }

    private async void ViewArtist_Clicked(object sender, EventArgs e)
    {

        var send = (DXButton)sender;
        var artist = send.CommandParameter as ArtistModelView;

        if (artist is null) return;
      

        MyViewModel.SetSelectedArtist(artist);
        //await ArtistsMgtBtmSheet.CloseAsync();
        await Shell.Current.GoToAsync(nameof(ArtistPage), true);
    }

    private void PreviewArtistSongsBtn_CheckedChanged(object sender, ValueChangedEventArgs<bool> e)
    {
        var send = (DXToggleButton)sender;
        var artist = send.CommandParameter as ArtistModelView;

        if (artist is null) return;
        if (e.NewValue)
        {
            MyViewModel.SwapMainSongsToArtistSongs(artist);
        }
        else
        {
            MyViewModel.SwapBackToMainSongs();
        }
    }

 

    private void AddNextToCurrentPlayingSong_Clicked(object sender, EventArgs e)
    {

    }

 
    private void AddToEndOfQueue_Clicked(object sender, EventArgs e)
    {
        MyViewModel.AddListOfSongsToQueueEnd(MyViewModel.SelectedArtist.SongsByArtist);
    }

    private void AddPlaybackQueue_Clicked(object sender, EventArgs e)
    {
        MyViewModel.AddToNext(MyViewModel.SelectedArtist.SongsByArtist);
    }

    private void AddRemoveMyFavs_CheckedChanged(object sender, EventArgs e)
    {
        CheckEdit chBx = (CheckEdit)sender;
        var isChecked = chBx.IsChecked;

    }

    private void SongsCV_Loaded(object sender, EventArgs e)
    {
        
        MyViewModel.SetCollectionView(SongsCV);
    }

    private void IsFavorite_CheckedChanged(object sender, EventArgs e)
    {
       
    }

    private void FilterCheckItem_Loaded(object sender, EventArgs e)
    {
        var send = (FilterCheckItem)sender;
        send.Context = SongsCV.FilteringContext;
        send.FieldName = "IsFavorite";
    }

    private void FilterCheckedListPickerItem_Loaded(object sender, EventArgs e)
    {

    }

    private void ArtistFilterCheckedListPickerItem_Loaded(object sender, EventArgs e)
    {
        var artistFiltChck = (FilterCheckedListPickerItem)sender;

        artistFiltChck.Context = SongsCV.FilteringContext;
        artistFiltChck.FieldName = "OtherArtistsName";

    }

    private void AlbumFilterCheckedListPickerItem_Loaded(object sender, EventArgs e)
    {
        var albumFiltChck = (FilterCheckedListPickerItem)sender;

        albumFiltChck.Context = SongsCV.FilteringContext;
        albumFiltChck.FieldName = "AlbumName";

    }

    private void GenreFilterCheckedListPickerItem_Loaded(object sender, EventArgs e)
    {
        var albumFiltChck = (FilterCheckedListPickerItem)sender;
        albumFiltChck.ItemsSource = MyViewModel.SearchResults.Select(x => x.Genre).ToList();
        albumFiltChck.Context = SongsCV.FilteringContext;
        albumFiltChck.FieldName = "GenreName";

    }

    private void LastDatePlayedFilterDateRange_Loaded(object sender, EventArgs e)
    {
        var dateFilterEdit = (FilterDateRangeItem)sender;
        dateFilterEdit.Min = MyViewModel.SearchResults.Min(x => x.LastPlayed)?.DateTime;
        dateFilterEdit.Max = MyViewModel.SearchResults.Max(x => x.LastPlayed)?.DateTime;
        dateFilterEdit.Context = SongsCV.FilteringContext;
        dateFilterEdit.FieldName = "LastPlayed";

    }

    private void DimsRangeSlider_Loaded(object sender, EventArgs e)
    {
        var dimsRangeSlider = (FilterNumericRangeSliderItem)sender;
        dimsRangeSlider.Min = MyViewModel.SearchResults.Min(x => x.PlayCompletedCount);
        dimsRangeSlider.Max = MyViewModel.SearchResults.Max(x => x.PlayCompletedCount);
        dimsRangeSlider.Context = SongsCV.FilteringContext;
        dimsRangeSlider.FieldName = "PlayCompletedCount";

    }

    private void SkipsRangeSlider_Loaded(object sender, EventArgs e)
    {
        var skipsRangeSlider = (FilterNumericRangeSliderItem)sender;
        skipsRangeSlider.Min = MyViewModel.SearchResults.Min(x => x.SkipCount);
        skipsRangeSlider.Max = MyViewModel.SearchResults.Max(x => x.SkipCount);
        skipsRangeSlider.Context = SongsCV.FilteringContext;
        skipsRangeSlider.FieldName = "SkipCount";
    }

    private void SortPopUp_Clicked(object sender, EventArgs e)
    {
        //SortPopUp.Show();
        return;

       
       
    }



 

    private void CloseSortPopupBtn_Clicked(object sender, EventArgs e)
    {
        //SortPopUp.Close();
    }
    int currentSelectedSortIndex;

    public void ApplyTqlSortsToDevExpress(List<TQLSortDescription> sortDescriptions)
    {
        SongsCV.SortDescriptions.Clear();

        foreach (var sort in sortDescriptions)
        {
            SongsCV.SortDescriptions.Add(new DevExpress.Maui.CollectionView.SortDescription
            {
                FieldName = sort.PropertyName,
                SortOrder = sort.Direction == TQLSortDirection.Ascending
                    ? DataSortOrder.Ascending
                    : DataSortOrder.Descending
            });
        }
    }
    public void ApplySingleSort(string propertyName, DataSortOrder sortOrder)
    {
        SongsCV.SortDescriptions.Clear();

        if (string.IsNullOrEmpty(propertyName) || sortOrder == DataSortOrder.None)
            return;

        SongsCV.SortDescriptions.Add(new DevExpress.Maui.CollectionView.SortDescription
        {
            FieldName = propertyName,
            SortOrder = sortOrder
        });
    }
    private void ConfirmSortAndClosePopupBtn_Clicked(object sender, EventArgs e)
    {
        //SortPopUp.Close();

        // Safe property name mapping using nameof() to prevent typos
        string propertyName = currentSelectedSortIndex switch
        {
            1 => nameof(SongModelView.Title),
            2 => nameof(SongModelView.OtherArtistsName),
            3 => nameof(SongModelView.AlbumName),
            4 => nameof(SongModelView.GenreName), 
            5 => nameof(SongModelView.DurationInSeconds),
            6 => nameof(SongModelView.PlayCompletedCount),
            7 => nameof(SongModelView.LastPlayed),
            8 => nameof(SongModelView.DateCreated),
            _ => string.Empty
        };

        var order = (DataSortOrder)MyViewModel.CurrentSortOrderInt;
        ApplySingleSort(propertyName, order);
    }

    private void SortDownBtn_Clicked(object sender, EventArgs e)
    {
        var send = (DXButton)sender;
        var field = (send.BindingContext as string)!;
        currentSelectedSortIndex = MyViewModel.SortByFieldNameCollection.IndexOf(field);
        MyViewModel.CurrentSortDisplay = field;
        MyViewModel.CurrentSortOrder = SortOrder.Desc;
        MyViewModel.CurrentSortOrderInt = (int)DataSortOrder.Descending;
    }
    private void SortUpBtn_Clicked(object sender, EventArgs e)
    {
        var send = (DXButton)sender;
        var field = (send.BindingContext as string)!;
        currentSelectedSortIndex = MyViewModel.SortByFieldNameCollection.IndexOf(field);
        MyViewModel.CurrentSortDisplay = field;
        MyViewModel.CurrentSortOrder = SortOrder.Asc;
        MyViewModel.CurrentSortOrderInt = (int)DataSortOrder.Ascending;
    }
    private void SortFieldBtn_Clicked(object sender, EventArgs e)
    {
        var send = (DXButton)sender;
        var selectedField = send.BindingContext as string;
        if (string.IsNullOrEmpty(selectedField)) return;

        currentSelectedSortIndex = MyViewModel.SortByFieldNameCollection.IndexOf(selectedField);

        if (currentSelectedSortIndex == 0)
        {
            MyViewModel.CurrentSortOrder = SortOrder.None;
            MyViewModel.CurrentSortOrderInt = (int)DataSortOrder.None;
            return;
        }

        if (MyViewModel.CurrentSortDisplay == selectedField)
        {
            MyViewModel.CurrentSortOrder = MyViewModel.CurrentSortOrder == SortOrder.Asc ? SortOrder.Desc : SortOrder.Asc;
            MyViewModel.CurrentSortOrderInt = (int)MyViewModel.CurrentSortOrder;
        }

        MyViewModel.CurrentSortDisplay = selectedField;
    }
    private void HasSyncLyricsFilter_Loaded(object sender, EventArgs e)
    {
        var send = (FilterCheckItem)sender;
        send.Context = SongsCV.FilteringContext;
        send.FieldName = "HasSyncedLyrics";

    }

    private async void SelectedSongArtistBtn_Clicked(object sender, EventArgs e)
    {
        BtmBarExpander.Commands.Collapse.Execute(null);
        if (MyViewModel.SelectedSong?.ArtistToSong.Count > 1)
        {
            ArtistsMgtBtmSheet.Show();
        }
        else
        {
            MyViewModel.SetSelectedArtist(MyViewModel.SelectedSong.Artist);

            await Shell.Current.GoToAsync(nameof(ArtistPage));
        }
    }

    private async void GoToSelectedSongAlbumPage_Clicked(object sender, EventArgs e)
    {
        MyViewModel.SetSelectedAlbum(MyViewModel.SelectedSong!.Album);
        SelectedSongMenuBtm.SetIsExpanded(false);
        SelectedSongAlbumExp.SetIsExpanded(true);


    }

    private async void GoToSelectedSongOverViewPage_Clicked(object sender, EventArgs e)
    {
        //BtmBarExpander.Commands.Collapse.Execute(null);
        await Shell.Current.GoToAsync(nameof(DetailsOverview));
    }

    

    private async void ToggleFavBtn_Tap(object sender, HandledEventArgs e)
    {
        await MyViewModel.AddFavoriteRatingToSongAsync(MyViewModel.SelectedSong!);
    }

    private async void ToggleFavBtn_LongPress(object sender, HandledEventArgs e)
    {
        await MyViewModel.RemoveSongFromFavoriteAsync(MyViewModel.SelectedSong!);
    }

    private  void OpenSortBtn_Clicked(object sender, EventArgs e)
    {
       //FilterBottomSheet.Close();
       // SortPopUp.Show();
    }

    private void OpenFilterBtn_Clicked(object sender, EventArgs e)
    {
        //SortPopUp.Close();
        //FilterBottomSheet.Show();
        
    }

    private void ScrollToFirstSongs_Clicked(object sender, EventArgs e)
    {
        
        var songHandle = SongsCV.GetItemHandleByVisibleIndex(0);
        SongsCV.ScrollTo(songHandle, DXScrollToPosition.Start);
        //SortPopUp.Close();
    }


    private void ScrollToLastSongs_Clicked(object sender, EventArgs e)
    {

        var songHandle = SongsCV.GetItemHandleByVisibleIndex(SongsCV.VisibleItemCount-1);
        SongsCV.ScrollTo(songHandle, DXScrollToPosition.Start);
        //SortPopUp.Close();
    }

    private void OtherArtistsName_Clicked(object sender, EventArgs e)
    {
        var dxBtn = (DXButton)sender;
        var song = dxBtn.CommandParameter as SongModelView;
        if (song is null) return;
        MyViewModel.SelectedSong = song;
        
    }

    private async void SavePlayBackQueue_Clicked(object sender, EventArgs e)
    {
        var res = await Shell.Current.DisplayPromptAsync("Save Playlist", "Enter Playlist Name",
            keyboard: Keyboard.Text, placeholder: "ex; happy few ");
        if (string.IsNullOrEmpty(res)) return;

        List<SongModelView> songsInCV = new();
        for (int i = 0; i < PlaybackQueueCV.VisibleItemCount; i++)
        {
            var itemHandle = PlaybackQueueCV.GetItemHandleByVisibleIndex(i);

            if (PlaybackQueueCV.GetItem(itemHandle) is not SongModelView songByItemHandle) continue;
            songsInCV.Add(songByItemHandle);
        }
      await  MyViewModel.AddToPlaylistAsync("testPlayList", songsInCV, "testPL");
    }

    private async void AddFolderInSettings_Clicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(SettingsPage));
    }

    private void ApplyShuffleOnSongs_Clicked(object sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(MyViewModel.CurrentTqlQueryUI))
        {
            MyViewModel.SearchToTQL("shuffle");

            return;

        }

        MyViewModel.SearchToTQL(MyViewModel.CurrentTqlQueryUI + " shuffle");    



    }

    private void ShowTQLShortBTMSheet_Clicked(object sender, EventArgs e)
    {
        TQLSearchGrid.IsVisible = true;
        SearchText.Focus();
        SearchText.CursorPosition = SearchText.Text?.Length is null ? 0 : SearchText.Text.Length;
        //TQLSearchBottomSheet.Show(BottomSheetState.FullExpanded);
    }

  

    private void DXButton_Clicked_1(object sender, EventArgs e)
    {

    }

    private void CloseTQLBtmSheet_Clicked(object sender, EventArgs e)
    {
        TQLSearchGrid.IsVisible = false;
    }

    private async void ViewArtistPage_Clicked(object sender, EventArgs e)
    {
        //ArtistsMgtBtmSheet.Close();
        var art = ((DXButton)sender).CommandParameter as ArtistModelView;
        MyViewModel.SetSelectedArtist(art);

        await Shell.Current.GoToAsync(nameof(ArtistPage), true);
    }

    private void ViewArtistSongs_Clicked(object sender, EventArgs e)
    {
        var send = ((DXToggleButton)sender);
        var art = send.CommandParameter as ArtistModelView;
        switch (send.IsChecked)
        {
            case true:
                MyViewModel.SetSelectedArtist(art);
                break;
                
            case false:

                break;

            default:
                break;
        }
    }


    private void SearchText_Loaded(object sender, EventArgs e)
    {
      
    }

    private bool _wasKeyboardShowing = false;
    private Android.Views.View _rootView;

    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();

        // 1. If Handler is null, the view is being disconnected. We MUST clean up the listener to prevent memory leaks.
        if (Handler == null)
        {
            if (_rootView?.ViewTreeObserver?.IsAlive == true)
            {
                _rootView.ViewTreeObserver.GlobalLayout -= OnGlobalLayout;
            }
            _rootView = null;
            return;
        }

        // 2. Setup the listener when the Handler is attached
        var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
        _rootView = activity?.Window?.DecorView?.FindViewById(Android.Resource.Id.Content);

        if (_rootView?.ViewTreeObserver != null)
        {
            _rootView.ViewTreeObserver.GlobalLayout += OnGlobalLayout;
        }
    }

    private void OnGlobalLayout(object? sender, EventArgs e)
    {
        if (_rootView == null) return;

        Android.Graphics.Rect rect = new Android.Graphics.Rect();
        _rootView.GetWindowVisibleDisplayFrame(rect);

        // Calculate the difference between total height and visible height
        int? screenHeight = _rootView.RootView?.Height;
        int visibleHeight = rect.Bottom - rect.Top;
        int? heightDiff = screenHeight - visibleHeight;

        // Using 15% of the screen height as a threshold is much safer than 200px 
        // across different device screen densities.
        bool isKeyboardShowing = heightDiff > (screenHeight * 0.15);

        if (!isKeyboardShowing && _wasKeyboardShowing)
        {
            // Keyboard Just Collapsed!
            RxSchedulers.UI.ScheduleTo(() => 
            {

                // Call your portable MAUI method here
                System.Diagnostics.Debug.WriteLine("Keyboard collapsed!");
            });
        }

        // Save state for the next time this event fires
        _wasKeyboardShowing = isKeyboardShowing;
    }

    


    private void SingleSongBtmSheet_StateChanged(object sender, ValueChangedEventArgs<BottomSheetState> e)
    {
        switch (e.NewValue)
        {
            case BottomSheetState.FullExpanded:
                break;
            case BottomSheetState.HalfExpanded:
                break;
            case BottomSheetState.Hidden:
                return;

            default:
                break;
        }

        var PosInQueue = MyViewModel.PlaybackQueue.IndexOf(MyViewModel.SelectedSong);
        if (PosInQueue == - 1)
            return;

        var currentPos = MyViewModel.PlaybackQueue.IndexOf(MyViewModel.CurrentPlayingSongView);
        var diffInPositions = PosInQueue - currentPos;
        if(diffInPositions > 0)
        {
            //NextInQueueCounter.Text = $""
        }
        else
        {

        }
    }



    private async void DeleteSongBtn_Tap(object sender, HandledEventArgs e)
    {
        //await MyViewModel.DeleteFileFromSystemAsync(MyViewModel.SelectedSong);
    }



    private void ScrollToBtn_Clicked(object sender, TouchEventArgs e)
    {
        var songHandle = SongsCV.FindItemHandle(MyViewModel.CurrentPlayingSongView);
        HapticFeedback.Default.Perform(HapticFeedbackType.Click);
        SongsCV.ScrollTo(songHandle, DevExpress.Maui.Core.DXScrollToPosition.Start);

        Toast msgToast = new Toast() { Text = "Scrolled to Now Playing Song", Duration = CommunityToolkit.Maui.Core.ToastDuration.Short };
        msgToast.Show();
    }

    private void Mainfab_LongPressed(object sender, TouchEventArgs e)
    {

    }

    private void PlayNext_Tap(object sender, HandledEventArgs e)
    {
        Chip plNextChip = (Chip)sender;
        var song = plNextChip.TapCommandParameter as SongModelView;
        if (song is null)
        {
            return;
        }
        MyViewModel.AddToNext(new List<SongModelView>() { song });


        var snackMsg = $"Added {song.Title} by {song.ArtistName} to Next in Queue";

        CommunityToolkit.Maui.Alerts.Toast msgToast = new CommunityToolkit.Maui.Alerts.Toast() { Text = snackMsg, Duration = CommunityToolkit.Maui.Core.ToastDuration.Short };

    }

    private void ShowTQLShortBTMSheet_Loaded(object sender, EventArgs e)
    {

    }

    private void ArtistFacet_TapConfirmed(object sender, CollectionViewGestureEventArgs e)
    {

    }

    private void AlbumsFacet_TapConfirmed(object sender, CollectionViewGestureEventArgs e)
    {

    }

    private void ScrollToFAB_Clicked(object sender, TouchEventArgs e)
    {
        var songHandle = SongsCV.FindItemHandle(MyViewModel.CurrentPlayingSongView);
        HapticFeedback.Default.Perform(HapticFeedbackType.Click);
        SongsCV.ScrollTo(songHandle, DevExpress.Maui.Core.DXScrollToPosition.Start);
        MainPageGooeyBtn.IsOpen = false;

        var snackMsg = $"Scrolled to {MyViewModel.CurrentPlayingSongView.Title}";

        CommunityToolkit.Maui.Alerts.Toast msgToast = new CommunityToolkit.Maui.Alerts.Toast() { Text = snackMsg, Duration = CommunityToolkit.Maui.Core.ToastDuration.Short };


        msgToast.Show();
    }


    private void MainFab_Clicked(object sender, TouchEventArgs e)
    {

    }

    private void SearchTextFab_Clicked(object sender, TouchEventArgs e)
    {
        TQLSearchGrid.IsVisible = true;
        SearchText.Focus();
        SearchText.CursorPosition = SearchText.Text?.Length is null ? 0 : SearchText.Text.Length;
        MainPageGooeyBtn.IsOpen = false;
    }

    private void ShowFilterBtmSheet_Clicked(object sender, TouchEventArgs e)
    {
        //FilterSortBottomSheet.Show();
        //FilterSortChoiceChipGroup.Chips[0].IsSelected = true;
        MainPageGooeyBtn.IsOpen = false;
    }

    private void ShowSortBtmSheet_Clicked(object sender, TouchEventArgs e)
    {
        FilterSortBottomSheet.Show();
        FilterSortChoiceChipGroup.Chips[1].IsSelected = true;
        MainPageGooeyBtn.IsOpen = false;
    }


    private CriteriaOperator? _lastArtistFacetOp;
    private CriteriaOperator? _lastAlbumFacetOp;
    private CriteriaOperator? _lastGenreFacetOp;
    private bool _isClearingFacets;

    private void Facet_SelectionChanged(object sender, CollectionViewSelectionChangedEventArgs e)
    {
        if (_isClearingFacets)
            return;

        ApplyFacetCriteria();
    }

    private void ClearFacetsBtn_Clicked(object sender, EventArgs e)
    {
        ClearFacetSelections();
    }

    public void ClearFacetSelections()
    {
        _isClearingFacets = true;
        try
        {
            // In DevExpress DXCollectionView, setting SelectedItems = null clears multi-selection
            ArtistFacet.SelectedItems = null;
            AlbumsFacet.SelectedItems = null;
            //GenresFacet.SelectedItems = null;
        }
        finally
        {
            _isClearingFacets = false;
        }

        ApplyFacetCriteria();
    }

    private void ApplyFacetCriteria()
    {
        // 1. Strip previous facet clauses from SongsCV.FilterExpression while keeping
        //    IsFavorite, HasSyncLyrics, DimsRangeSlider, etc.
        CriteriaOperator? baseCriteria = RemovePreviousFacetClauses(SongsCV.FilterExpression);

        // 2. Build OR-within-group (InOperator) for each facet group
        _lastArtistFacetOp = BuildInOperator(
            nameof(SongModelView.OtherArtistsName),
            ArtistFacet.SelectedItems);

        _lastAlbumFacetOp = BuildInOperator(
            nameof(SongModelView.AlbumName),
            AlbumsFacet.SelectedItems);

        //_lastGenreFacetOp = BuildInOperator(
        //    nameof(SongModelView.GenreName),
        //    GenresFacet.SelectedItems);

        // 3. Combine baseCriteria AND Artists AND Albums AND Genres
        var activeClauses = new List<CriteriaOperator>();
        if (baseCriteria is not null) activeClauses.Add(baseCriteria);
        if (_lastArtistFacetOp is not null) activeClauses.Add(_lastArtistFacetOp);
        if (_lastAlbumFacetOp is not null) activeClauses.Add(_lastAlbumFacetOp);
        if (_lastGenreFacetOp is not null) activeClauses.Add(_lastGenreFacetOp);

        SongsCV.FilterExpression = activeClauses.Count switch
        {
            0 => null,
            1 => activeClauses[0],
            _ => CriteriaOperator.And(activeClauses)
        };

        ClearFacetsBtn.IsVisible =
            _lastArtistFacetOp is not null ||
            _lastAlbumFacetOp is not null ||
            _lastGenreFacetOp is not null;
    }

    private static CriteriaOperator? BuildInOperator(string fieldName, System.Collections.IEnumerable? selectedItems)
    {
        if (selectedItems is null)
            return null;
        var values = selectedItems
            .OfType<FacetItem>()
            .Select(f => f.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return values.Length > 0 ? new InOperator(fieldName, values) : null;
    }

    private CriteriaOperator? RemovePreviousFacetClauses(CriteriaOperator? expr)
    {
        if (expr is null)
            return null;

        var remaining = new List<CriteriaOperator>();
        CollectNonFacetOperands(expr, remaining);

        return remaining.Count switch
        {
            0 => null,
            1 => remaining[0],
            _ => CriteriaOperator.And(remaining)
        };
    }

    private void CollectNonFacetOperands(CriteriaOperator op, List<CriteriaOperator> output)
    {
        if (Equals(op, _lastArtistFacetOp) ||
            Equals(op, _lastAlbumFacetOp) ||
            Equals(op, _lastGenreFacetOp))
        {
            return;
        }

        if (op is GroupOperator grp && grp.OperatorType == GroupOperatorType.And)
        {
            foreach (var child in grp.Operands)
                CollectNonFacetOperands(child, output);
            return;
        }

        output.Add(op);
    }

    private void myPage_HandlerChanged(object sender, EventArgs e)
    {
        if (this.Handler is not null)
        {

            Debug.WriteLine(this.Handler?.PlatformView?.GetType());
        }
    }

    private void ShowMenu_Clicked(object sender, EventArgs e)
    {
        var song = ((DXButton)sender)?.BindingContext as SongModelView;
        if (song is not null)
        {
            MyViewModel.SelectedSong = song;
            //SelectedSongMenuBtm.SetIsExpanded(true);
            //SelectedSongAlbumExp.SetIsExpanded(false);
            //BtmBarExpander.Commands.Expand.Execute(null);
        }
    }

    private void CurrentPlayingArtistChip_Tap(object sender, HandledEventArgs e)
    {
        MyViewModel.SelectedSong = MyViewModel.CurrentPlayingSongView;
    }

    private void BtmBarMiddleGridSwipe_Swiped(object sender, SwipedEventArgs e)
    {
        MyViewModel.SelectedSong = MyViewModel.CurrentPlayingSongView;
    }

    private void PlayAllSongsinAlbumView_Tap(object sender, HandledEventArgs e)
    {

    }


    private async void AddToNext_Tap(object sender, HandledEventArgs e)
    {
        var tappedSong = (Chip)sender;
        var song = tappedSong.BindingContext as SongModelView;
        if (song is not null)
        {
            MyViewModel.AddToNext(new List<SongModelView>() { song });
            await MyViewModel.NextTrackAsync();
        }
    }

    private async void GoToAlbumBtn_Tap(object sender, HandledEventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(AlbumPage), true);
    }

    private void Label_Loaded(object sender, EventArgs e)
    {
        Debug.WriteLine("Label Loaded");
        var context = ((Label)sender).BindingContext;

        Debug.WriteLine($"Label BindingContext: {context?.GetType().Name}");
    }

    private async void ViewSongDetailsChip_Tap(object sender, HandledEventArgs e)
    {
        Chip send = (Chip)sender;
        var song = send.TapCommandParameter as SongModelView;

        if (song is null)
            return;
        MyViewModel.SelectedSong = song;
        await Shell.Current.GoToAsync(nameof(DetailsOverview), true);
    }

    private async void PlayNowChip_Tap(object sender, HandledEventArgs e)
    {
        Chip send = (Chip)sender;
        var song = send.TapCommandParameter as SongModelView;

        if (song is null)
            return;

        MyViewModel.SelectedSong = song;
        MyViewModel.AddToNext(new List<SongModelView>() { song });
        await MyViewModel.NextTrackAsync();
    }

    private async void QueueToNextChip_Tap(object sender, HandledEventArgs e)
    {
        Chip send = (Chip)sender;
        var song = send.TapCommandParameter as SongModelView;

        if (song is null)
            return;

        MyViewModel.SelectedSong = song;
        MyViewModel.AddToNext(new List<SongModelView>() { song });

        string snackMsg = $"Added {song.Title} by {song.ArtistName} to Next in Queue";
        CommunityToolkit.Maui.Alerts.Toast msgToast = new CommunityToolkit.Maui.Alerts.Toast() { Text = snackMsg, Duration = CommunityToolkit.Maui.Core.ToastDuration.Short };

        BtmBarExpander.Commands.Collapse.Execute(null);
        await msgToast.Show();
    }

    private void AlbumBackBtn_Tap(object sender, HandledEventArgs e)
    {
        SelectedSongMenuBtm.SetIsExpanded(true);
        SelectedSongAlbumExp.SetIsExpanded(false);


    }

    private void AlbumBackBtn_LongPress(object sender, HandledEventArgs e)
    {
        AlbumBackBtn_Tap(sender, e);

    }

    private SongViewMode _currentViewMode = SongViewMode.Linear;
    public SongViewMode CurrentViewMode => _currentViewMode;
    private void CycleViewModeBtn_Clicked(object sender, EventArgs e) // or TouchEventArgs for mdc:FAB
    {
        var nextMode = _currentViewMode switch
        {
            SongViewMode.Linear => SongViewMode.Search,
            SongViewMode.Search => SongViewMode.Grid,
            SongViewMode.Grid => SongViewMode.MultiSelect,
            _ => SongViewMode.Linear
        };

        ApplySongViewMode(nextMode);
    }

    private void ApplySongViewMode(SongViewMode newMode)
    {
        _currentViewMode = newMode;

        var selector = (SongTemplateSelector)Resources["SongSelector"];
        selector.CurrentMode = newMode;

        bool isMulti = newMode == SongViewMode.MultiSelect;
        MultiSelectBar.IsVisible = isMulti;
        MainPageGooeyBtn.IsVisible = !isMulti; // prevent overlap at bottom-right

        if (isMulti)
        {
            SongsCV.SelectionMode = SelectionMode.Multiple;
        }
        else
        {
            SongsCV.SelectedItems = null;
            SongsCV.SelectionMode = SelectionMode.None;
        }

        UpdateSongsSpanCount();

        int topHandle = SongsCV.GetItemHandleByVisibleIndex(0);
        var anchorSong = SongsCV.GetItem(topHandle);

        SongsCV.ItemTemplate = null;
        SongsCV.ItemTemplate = selector;

        if (anchorSong != null)
        {
            RxSchedulers.UI.ScheduleTo(async () =>
            {
                await Task.Delay(40);
                int h = SongsCV.FindItemHandle(anchorSong);
                if (h >= 0) SongsCV.ScrollTo(h, DXScrollToPosition.Start);
            });
        }
    }

    private void UpdateSongsSpanCount()
    {
        if (_currentViewMode != SongViewMode.Grid)
        {
            SongsCV.ItemSpanCount = 1;
            return;
        }

        bool isLandscape = _isLandscape ?? (Width > Height);
        if (DeviceInfo.Idiom == DeviceIdiom.Phone)
            SongsCV.ItemSpanCount = isLandscape ? 3 : 2;
        else
            SongsCV.ItemSpanCount = isLandscape ? 5 : 3;
    }
    private bool? _isLandscape;

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);

        if (width <= 0 || height <= 0)
            return;

        bool isLandscape = width > height;
        if (_isLandscape == isLandscape)
            return;

        _isLandscape = isLandscape;
        ApplyOrientationLayout(isLandscape);
        UpdateSongsSpanCount();
    }

    private void ApplyOrientationLayout(bool isLandscape)
    {
        if (isLandscape)
        {
            // Landscape: SongsCV (62%) on Left, Player / Menu Sidebar (38%) on Right
            SongsTabGrid.RowDefinitions = [new RowDefinition(GridLength.Star)];
            SongsTabGrid.ColumnDefinitions =
            [
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            ];

            Grid.SetRow(SongsCV, 0);
            Grid.SetColumn(SongsCV, 0);

            Grid.SetRow(MainPageGooeyBtn, 0);
            Grid.SetColumn(MainPageGooeyBtn, 0);

            Grid.SetRow(BtmBarMainExpander, 0);
            Grid.SetColumn(BtmBarMainExpander, 1);
            BtmBarMainExpander.WidthRequest = 320;
            BtmBarMainExpander.VerticalOptions = LayoutOptions.Start;
        }
        else
        {
            BtmBarMainExpander.WidthRequest = -1;
            // Portrait: SongsCV on Top, Bottom Player Bar underneath
            SongsTabGrid.ColumnDefinitions = [new ColumnDefinition(GridLength.Star)];
            SongsTabGrid.RowDefinitions =
            [
                new RowDefinition(GridLength.Star),
            new RowDefinition(GridLength.Auto)
            ];

            Grid.SetRow(SongsCV, 0);
            Grid.SetColumn(SongsCV, 0);

            Grid.SetRow(MainPageGooeyBtn, 0);
            Grid.SetColumn(MainPageGooeyBtn, 0);

            Grid.SetRow(BtmBarMainExpander, 1);
            Grid.SetColumn(BtmBarMainExpander, 0);
            BtmBarMainExpander.VerticalOptions = LayoutOptions.Fill;
        }
    }

    
    private async void SongAlbumSongsCV_Tap(object sender, DevExpress.Maui.DataGrid.DataGridGestureEventArgs e)
    {
        
        var tappedSong = (SongModelView)e.Item;
        if (tappedSong is not null)
        {
            MyViewModel.AddToNext(new List<SongModelView>() { tappedSong });
            await MyViewModel.NextTrackAsync();
        }
    }


    private SongViewMode _previousBrowseMode = SongViewMode.Linear;

    private void CycleBrowseModeBtn_Clicked(object sender, EventArgs e)
    {
        var nextMode = _currentViewMode switch
        {
            SongViewMode.Linear => SongViewMode.Grid,
            SongViewMode.Grid => SongViewMode.Search,
            _ => SongViewMode.Linear
        };

        _previousBrowseMode = nextMode;
        ApplySongViewMode(nextMode);
    }

    private async void SongsCV_LongPress(object sender, CollectionViewGestureEventArgs e)
    {
        if (e.Item is not SongModelView song) return;
        var songHandle = SongsCV.FindItemHandle(song);
        if (_currentViewMode != SongViewMode.MultiSelect)
        {
            _previousBrowseMode = _currentViewMode;
            ApplySongViewMode(SongViewMode.MultiSelect);
            SongsCV.SelectedItems = new List<object> { song };
            try 
            { 

                HapticFeedback.Default.Perform(HapticFeedbackType.LongPress);
                await Task.Delay(2000);
                SongsCV.ScrollTo(songHandle, DevExpress.Maui.Core.DXScrollToPosition.Start);
            } 
            catch 
            { 
            
            }
        }
    }

    private void ExitMultiSelect()
    {
        ApplySongViewMode(_previousBrowseMode);
    }
    private List<SongModelView> GetSelectedSongs()
    {
        return SongsCV.SelectedItems?.OfType<SongModelView>().ToList() ?? [];
    }

    private void SongsCV_SelectionChanged(object sender, CollectionViewSelectionChangedEventArgs e)
    {
        int count = SongsCV.SelectedItems?.OfType<SongModelView>().Count() ?? 0;

        int total = SongsCV.VisibleItemCount;

        MultiCountLabel.Text = $"{count} selected";
        MultiSelectAllChip.Text = (total > 0 && count == total) ? "Clear" : "Select All";
    }

    private void MultiSelectAllChip_Tap(object sender, HandledEventArgs e)
    {
        var visibleSongs = new List<object>();
        for (int i = 0; i < SongsCV.VisibleItemCount; i++)
        {
            int handle = SongsCV.GetItemHandleByVisibleIndex(i);
            if (SongsCV.GetItem(handle) is SongModelView s)
                visibleSongs.Add(s);
        }

        int current = SongsCV.SelectedItems?.OfType<SongModelView>().Count() ?? 0;

        SongsCV.SelectedItems = current == visibleSongs.Count ? new List<object>() : visibleSongs;
    }

    private void ExitMultiSelect_Tap(object sender, HandledEventArgs e) => ExitMultiSelect();

    private async void MultiPlay_Tap(object sender, HandledEventArgs e)
    {
        var songs = GetSelectedSongs();
        if (songs.Count == 0) return;

        ExitMultiSelect();
        await MyViewModel.PlaySongAsync(songs[0], CurrentPage.HomePage, songs);
    }

    // Connects directly to the CustomSongIds Wrapped Card builder from earlier!
    private async void MultiWrappedCard_Tap(object sender, HandledEventArgs e)
    {
        var songs = GetSelectedSongs();
        if (songs.Count == 0) return;

        var ids = songs.Select(s => s.Id).ToList();
        var options = new WrappedBuilderOptions(
            Filter: DateRangeFilter.AllTime,
            TopCount: Math.Min(10, ids.Count),
            CustomSongIds: ids,
            HeroSongId: ids[0]);

        ExitMultiSelect();

        var payload = await _generalStatsService.BuildCustomWrappedAsync(options);

        var pngPath = await StatShareCardService.RenderWrappedCardPngAsync(payload);
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = $"Dimmer Wrapped ({ids.Count} tracks)",
            File = new ShareFile(pngPath, "image/png")
        });
    }

    private void ToggleMultiSelect_Clicked(object sender, TouchEventArgs e)
    {

        MainPageGooeyBtn.IsOpen = false;

        if (_currentViewMode == SongViewMode.MultiSelect)
        {
            ExitMultiSelect();
            return;
        }

        _previousBrowseMode = _currentViewMode;
        ApplySongViewMode(SongViewMode.MultiSelect);
        SongsCV.SelectedItems = new List<object>();

        try { HapticFeedback.Default.Perform(HapticFeedbackType.LongPress); } 
        catch 
        {

        }
    }

    private void CycleViewModeFab_Clicked(object sender, TouchEventArgs e)
    {
        if (_currentViewMode == SongViewMode.MultiSelect)
        {
            ExitMultiSelect();
            return;
        }

        var nextMode = _currentViewMode switch
        {
            SongViewMode.Linear => SongViewMode.Grid,
            SongViewMode.Grid => SongViewMode.Search,
            _ => SongViewMode.Linear
        };

        _previousBrowseMode = nextMode;
        ApplySongViewMode(nextMode);
    }

    private async void MultiQueue_Tap(object sender, HandledEventArgs e)
    {
        var songs = GetSelectedSongs();
        if (songs.Count == 0) return;

        MyViewModel.AddToNext(songs);
        ExitMultiSelect();
        await new Toast { Text = $"Queued {songs.Count} songs next", Duration = ToastDuration.Short }.Show();
    }

    private async void MultiFavorite_Tap(object sender, HandledEventArgs e)
    {
        var songs = GetSelectedSongs();
        if (songs.Count == 0) return;

        foreach (var s in songs)
            await MyViewModel.AddFavoriteRatingToSongAsync(s);

        ExitMultiSelect();
    }

    private async void MultiAddPlaylist_Tap(object sender, HandledEventArgs e)
    {
        var songs = GetSelectedSongs();
        if (songs.Count == 0) return;

        string? playlistName = await Shell.Current.DisplayPromptAsync(
            "Add to Playlist",
            $"Enter playlist name for {songs.Count} song(s)",
            keyboard: Keyboard.Text,
            placeholder: "e.g. Late Night Mix");

        if (string.IsNullOrWhiteSpace(playlistName))
            return;

        string cleanName = playlistName.Trim();
        await MyViewModel.AddToPlaylistAsync(cleanName, songs, cleanName);
        ExitMultiSelect();

        await new Toast
        {
            Text = $"Added {songs.Count} song(s) to {cleanName}",
            Duration = ToastDuration.Short
        }.Show();
    }
    private async void SwipeQueueNextItem_Tap(object sender, SwipeItemTapEventArgs e)
    {
        if (SongsCV.GetItem(e.ItemHandle) is not SongModelView song)
            return;

        MyViewModel.AddToNext([song]);
        try { HapticFeedback.Default.Perform(HapticFeedbackType.Click); } catch { }
        await new Toast { Text = $"Added {song.Title} next in queue", Duration = ToastDuration.Short }.Show();
    }

    private async void SwipeFavItem_Tap(object sender, SwipeItemTapEventArgs e)
    {
        if (SongsCV.GetItem(e.ItemHandle) is not SongModelView song)
            return;

        try { HapticFeedback.Default.Perform(HapticFeedbackType.Click); } catch { }

        if (song.IsFavorite)
            await MyViewModel.RemoveSongFromFavoriteAsync(song);
        else
            await MyViewModel.AddFavoriteRatingToSongAsync(song);
    }
}