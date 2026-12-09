
using DevWinUI;
using Dimmer.WinUI.Views.CustomViews.WinuiViews;
using Dimmer.WinUI.Views.WinuiPages.AlbumSection;
using Dimmer.WinUI.Views.WinuiPages.DimmsSection;
using Dimmer.WinUI.Views.WinuiPages.PlaylistSection;
using Microsoft.UI.Composition.SystemBackdrops;
using System.Collections.Concurrent;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using static Dimmer.DimmerSearch.TQlStaticMethods;
using Border = Microsoft.UI.Xaml.Controls.Border;
using TextBox = Microsoft.UI.Xaml.Controls.TextBox;
using Visibility = Microsoft.UI.Xaml.Visibility;
using Window = Microsoft.UI.Xaml.Window;


// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Dimmer.WinUI.Views;

/// <summary>
/// An empty window that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class DimmerWin : Window
{
    IWinUIWindowMgrService? WinUIWindowsMgr;
    public DimmerWin()
    {
        InitializeComponent();
        MyViewModel = IPlatformApplication.Current?.Services.GetService<BaseViewModelWin>()!;
        WinUIWindowsMgr = IPlatformApplication.Current?.Services.GetService<IWinUIWindowMgrService>();
        MyViewModel?.MainWindow = this;
        MainGrid.DataContext = MyViewModel;

        this.SystemBackdrop = new Microsoft.UI.Xaml.Media.DesktopAcrylicBackdrop();
        var appWin = PlatUtils.GetAppWindow(this);


        _compositorMainGrid = ElementCompositionPreview.GetElementVisual(MainGrid).Compositor;
        compDisp = new();

#if DEBUG
        this.Title = $"{MyViewModel?.AppTitle} Debug {BaseViewModel.CurrentAppVersion} {BaseViewModel.CurrentAppStage}";
#elif RELEASE
        this.Title = $"{MyViewModel?.AppTitle} {BaseViewModel.CurrentAppVersion} {BaseViewModel.CurrentAppStage}";
#endif

   
        
    }











    /// <summary>
    /// Navigates to page. and Snaps MAUI Panel to WinUI
    /// </summary>
    /// <param name="pageType"></param>
    /// <param name="OptionalParameter"></param>
    public async void NavigateToPage(Type pageType, IDictionary<string, object>? OptionalParameter = null)
    {
        if (MyViewModel is not null && OptionalParameter is null)
        {

            await DispatcherQueue.EnqueueAsync(() =>
            {
                WinUIWindowsMgr?.BringToFront(this);
                if (pageType != ContentFrame.CurrentSourcePageType)
                    ContentFrame.Navigate(pageType, MyViewModel);

            });
            //MyViewModel.DimmerMultiWindowCoordinator?.SnapAllToHomeAsync();
            return;
        }
        if (OptionalParameter is not null)
        {

            await DispatcherQueue.EnqueueAsync(() =>
            {
                WinUIWindowsMgr?.BringToFront(this);
                if (pageType != ContentFrame.CurrentSourcePageType)
                    ContentFrame.Navigate(pageType, OptionalParameter);

            });
        }
    }
    public BaseViewModelWin MyViewModel { get; internal set; }
    private void DimmerWindowClosed(object sender, WindowEventArgs args)
    {
        //if (SortByWithTQL.Flyout is MenuFlyout fly)
        //{
        //    foreach (var sub in fly.Items.OfType<MenuFlyoutSubItem>())
        //    {
        //        foreach (var item in sub.Items.OfType<MenuFlyoutItem>())
        //            item.RemoveClick();
        //    }
        //}
        MyViewModel.MainWindow = null;
        WinUIWindowsMgr?.UntrackWindow(this);
        this.Closed -= DimmerWindowClosed;

    }
    public void LoadWindowAndPassVM(BaseViewModelWin baseViewModelWin)
    {
        this.MyViewModel ??= baseViewModelWin;

    }

    private async void Window_Activated(object sender, WindowActivatedEventArgs args)
    {
        //MyViewModel.SetCoreWindow(this.CoreWindow);
        if (m_configurationSource != null)
        {
            m_configurationSource.IsInputActive = args.WindowActivationState != WindowActivationState.Deactivated;
        }
        if (args.WindowActivationState == WindowActivationState.Deactivated || MyViewModel == null)
        {
            return;
        }
        if (_isDialogActive)
            return;

        var typee = LastFMViewModel.WindowActivationRequestTypeStatic;
        if (typee == "Confirm LastFM")
        {
            _isDialogActive = true;
            try
            {
                
                var currPage = ContentFrame.CurrentSourcePageType;
                if (currPage == typeof(LastFmPage))
                {
                    var lastFMPagee = MyViewModel.CurrentUserLocal.LastFMAccountInfo.Name;
                    if (lastFMPagee is not null)
                    {
                        await MyViewModel.CheckToCompleteActivation(typee,
                        lastFMPagee);
                    }
                }
            }
            finally
            {
                // Ensure the flag is reset even if an error occurs
                _isDialogActive = false;
            }
        }

       
    }



    

    private bool _isDialogActive = false;
    private readonly Microsoft.UI.Composition.Compositor _compositorMainGrid;

    private void Window_SizeChanged(object sender, WindowSizeChangedEventArgs args)
    {
        

        Debug.WriteLine($"New window size: {args.Size.Width} x {args.Size.Height}");
    }


    SystemBackdropConfiguration m_configurationSource;

    

    private void DimmerStatusTextBlock_Loaded(object sender, RoutedEventArgs e)
    {
        MyViewModel!.DimmerStatusTextBlockView = (TextBlock)sender;
    }

  
    private void MainGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var pressedKey = e.Key;
        if (pressedKey == Windows.System.VirtualKey.Escape)
        {
            if (ContentFrame.CanGoBack)
            {
                ContentFrame.GoBack();
            }
        }
    }


    //private void SmokeGrid_Loaded(object sender, RoutedEventArgs e)
    //{
    //    MyViewModel.NowPlayingView = SmokeGrid;
    //    SmokeGrid.SetBaseViewModelWin(MyViewModel);

    //    AnimationHelper.TryStart(
    //        SmokeGrid, null,
    //        AnimationHelper.Key_ToViewQueue
    //        );

    //}
    //private void SmokeGrid_DismissRequested(object sender, EventArgs e)
    //{

    //    AnimationHelper.Prepare(AnimationHelper.Key_ToViewQueue, SmokeGrid);

    //    MyViewModel.ProcessNowPlayingQueueDismiss();

    //    //    // 2. Hmyvide the Detail View
    //    SmokeGrid.Visibility = Visibility.Collapsed;
    //}



    private void nvSample_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        FrameNavigationOptions navOptions = new FrameNavigationOptions();
        navOptions.TransitionInfoOverride = args.RecommendedNavigationTransitionInfo;
        if(sender.PaneDisplayMode == NavigationViewPaneDisplayMode.Top)
        {
            navOptions.IsNavigationStackEnabled = false;
        }
        Type? pageType=null;
        if((string)args.InvokedItemContainer.Name == "AllSongsItem"!)
        {
            pageType = typeof(AllSongsListPage);
        }
        if((string)args.InvokedItemContainer.Name == "ArtistsItem"!)
        {
            pageType = typeof(ArtistsOverViewPage);
        }
     
        if(pageType is not null)
            NavigateToPage(pageType, null);
    }






    private void nvSample_BackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args)
    {
        if(ContentFrame.CanGoBack)
        {
            ContentFrame.GoBack();
        }
    }



    //private void ArtistsItem_Loaded(object sender, RoutedEventArgs e)
    //{
    //    var artistsCount =
    //        MyViewModel.ArtistsCollection.Count;
    //    ArtistsLabelView.Text = $"Artists ({artistsCount})";
    //}

    private void SearchAutoSuggestBox_AccessKeyInvoked(UIElement sender, AccessKeyInvokedEventArgs args)
    {

    }

    //private void SearchAutoSuggestBox_TextChanged(object sender, Microsoft.UI.Xaml.Controls.AutoSuggestBoxTextChangedEventArgs e)
    //{

    //    MyViewModel.SearchToTQL(SearchTextBox.Text);

       
    //}

    private void LyricsChip_Tap(object sender, RoutedEventArgs e)
    {

    }

    private void PlaybackChip_TapPressed(object sender, RoutedEventArgs e)
    {

    }

    private void NowPlayingHighlightBtn_TapPressed(object sender, RoutedEventArgs e)
    {

    }

    private void RemoveSongFromQueueBtn_TapPressed(object sender, RoutedEventArgs e)
    {

    }

    private void AddSongToFav_Tap(object sender, RoutedEventArgs e)
    {

    }

    private void PlaySongInQueue_Tap(object sender, RoutedEventArgs e)
    {

    }

    private void ScrollToInPlayBackQueue_Tap(object sender, RoutedEventArgs e)
    {

    }

    private void SongTitleTextBlock_SizeChanged(object sender, SizeChangedEventArgs e)
    {

    }

    private void PlayPauseBtn_Loaded(object sender, RoutedEventArgs e)
    {
        


    }



    private static void ApplyCustomShadow(Border card)
    {
        // Get the compositor
        var compositor = ElementCompositionPreview.GetElementVisual(card).Compositor;

        // Create the drop shadow
        var dropShadow = compositor.CreateDropShadow();
        dropShadow.Color = Colors.Black;
        dropShadow.BlurRadius = 12.0f;
        dropShadow.Offset = new System.Numerics.Vector3(5, 5, 0);

        // Create a visual for the card
        var visual = compositor.CreateSpriteVisual();
        visual.Size = new System.Numerics.Vector2((float)(card.Width), (float)card.Height); // Match card size
        visual.Shadow = dropShadow;

        // Apply it to the card
        ElementCompositionPreview.SetElementChildVisual(card, visual);
    }

    int previousSelectedIndex;
    private void DimmerAppSelectorBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        SelectorBarItem selectedItem = sender.SelectedItem;
        int currentSelectedIndex = sender.Items.IndexOf(selectedItem);
        Type? pageType=null;

        switch (currentSelectedIndex)
        {
            case 0:
                pageType = typeof(AllSongsListPage);
                break;
            case 1:
                pageType = typeof(AllArtistsPage);
                break;
            case 2:
                pageType = typeof(AllAlbumsPage);
                break;
            case 3:
                pageType = typeof(LastFmPage);
                break;
            case 4:
                pageType = typeof(DimmerToolKit);
                break;
            case 5:
                pageType = typeof(SettingsPage);
                break;

          

        }
        if (pageType is null)
            return;
        var slideNavigationTransitionEffect = currentSelectedIndex - previousSelectedIndex > 0 ? SlideNavigationTransitionEffect.FromRight : SlideNavigationTransitionEffect.FromLeft;
       
        ContentFrame.Navigate(pageType, MyViewModel, new SlideNavigationTransitionInfo() { Effect = slideNavigationTransitionEffect });

        previousSelectedIndex = currentSelectedIndex;

    }

    private void ContentFrame_Navigated(object sender, Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        var navPageType = e.SourcePageType;
        if(navPageType is null) return;

        if (navPageType == typeof(AllSongsListPage))
        {
            ScrollToCurrentSong.Visibility = Visibility.Visible;
            DimmerNavView.IsPaneOpen = true;
            TopRowGrid.Visibility = Visibility.Visible;
            ContentFrame.BackStack.Clear();
        }
        else
        {
            ScrollToCurrentSong.Visibility = Visibility.Collapsed;
            DimmerNavView.IsPaneOpen = false;
            TopRowGrid.Visibility = Visibility.Collapsed;
        }



    }

    private void CurrentSongImg_Tapped(object sender, TappedRoutedEventArgs e)
    {
        
       
    }

    private void CurrentSongImg_Loaded(object sender, RoutedEventArgs e)
    {
        //MyViewModel.WhenPropertyChange(nameof(MyViewModel.CurrentPlayingSongView), v => MyViewModel.CurrentPlayingSongView)
        //    .ObserveOn(RxSchedulers.UI)
        //    .Subscribe(curSong =>
        //    {
        //        if (!string.IsNullOrEmpty(curSong.CoverImagePath))
        //        {
        //            var imgSource = new BitmapImage(new Uri(curSong.CoverImagePath));
        //            CurrentSongImg.Source=imgSource;
        //            CurrentSongImg.Visibility = Visibility.Visible;
        //        }
        //        else
        //        {
        //            CurrentSongImg.Visibility = Visibility.Collapsed;
        //            CurrentSongImg.Source = null;
        //        }
        //        if (string.IsNullOrEmpty(curSong.TitleDurationKey))
        //        {
        //            PlaybackSection.Visibility = Visibility.Collapsed;
        //        }
        //        else
        //        {
        //            PlaybackSection.Visibility =Visibility.Visible;
        //        }
        //    });
    }

    private void ArtistsBtn_Loaded(object sender, RoutedEventArgs e)
    {
        //if (string.IsNullOrEmpty(MyViewModel.CurrentPlayingSongView.TitleDurationKey)) return;

        //MyViewModel.WhenPropertyChange(nameof(MyViewModel.CurrentPlayingSongView), v => MyViewModel.CurrentPlayingSongView)
        //    .ObserveOn(RxSchedulers.UI)
        //    .Subscribe(curSong =>
        //    {

        //        if (string.IsNullOrEmpty(MyViewModel.CurrentPlayingSongView.TitleDurationKey)) return;
        //        if (MyViewModel.CurrentPlayingSongView.ArtistToSong.Count > 1)
        //        {
        //            MenuFlyout mFlyout = new MenuFlyout();
        //            foreach (var art in MyViewModel.CurrentPlayingSongView.ArtistToSong)
        //            {
        //                if (art is null) continue;
        //                MenuFlyoutItem newItem = new Microsoft.UI.Xaml.Controls.MenuFlyoutItem()
        //                    ;
        //                newItem.Text = art.Name;
        //                newItem.Click += NewItem_Click;
        //                newItem.CommandParameter = art;
        //                mFlyout.Items.Add(newItem);
        //            }

        //            ArtistsBtn.ContextFlyout = mFlyout;

        //        }
        //    });
      
    }

    private void NewItem_Click(object sender, RoutedEventArgs e)
    {
        var art = ((MenuFlyoutItem)sender).CommandParameter as ArtistModelView;
        if (art is null) return;
        MyViewModel.SetSelectedArtist(art);
        MyViewModel.NavigateToArtistPageWithArtistId(art.Id);
    }

    private void ArtistsBtn_Click(object sender, RoutedEventArgs e)
    {
        
        //if count is <2 nav directly, else show context menu
    }

    private void ViewQueue_Click(object sender, RoutedEventArgs e)
    {
        if (MyViewModel.PlaybackQueue.Count < 1) return;


        MyViewModel.ProcessNowPlayingQueueShowing();
    }

    private void ShowFavSongs_Click(object sender, RoutedEventArgs e)
    {

        //var currText = SearchTextBox.Text;
        //if (string.IsNullOrEmpty(currText))
        //{
        //    SearchTextBox.Text = "my fav";
        //}
        //else
        //{
        //    SearchTextBox.Text += " add my fav";
        //}

    }
    private void MiddlePointer_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        var props = e.GetCurrentPoint((UIElement)sender).Properties;
        if (props != null)
        {
            if (props.PointerUpdateKind == Microsoft.UI.Input.PointerUpdateKind.MiddleButtonReleased)
            {
                Debug.WriteLine("Show TQL pane");
            }
        }
    }

    FontIcon CaretSolidUp = new FontIcon() { Glyph = "\uEDD7" };
    FontIcon CaretSolidDown = new FontIcon() { Glyph = "\uEDD8" };
    string lastKey;
    string lastSort;
    private void SortClick(object sender, RoutedEventArgs e)
    {

        var send = sender as RadioMenuFlyoutItem;
        if (send is null) return;
        var key = send.Tag.ToString()?.ToLower();

        if (string.IsNullOrEmpty(key) || send == null)
            return;
        lastKey = key;


        //if is checked then its sorting Desc, now we maintain check and sort desc and updatetext

        bool isSortAsc;
        if (lastKey == key && lastSort == "asc")
        {
            isSortAsc = false;
            lastSort = "desc";

        }
        else if (lastKey == key && lastSort == "desc")
        {
            isSortAsc = true;
            lastSort = "asc";
        }
        else
        {
            isSortAsc = MyViewModel.CurrentTqlQueryUI.Contains("asc", StringComparison.CurrentCultureIgnoreCase);
            lastSort = isSortAsc ? "asc" : "desc";
        }


        switch (key)
        {
            case "title":
                if (isSortAsc)
                    MyViewModel.SearchToTQL(PresetQueries.SortByTitleAsc());
                else
                    MyViewModel.SearchToTQL(PresetQueries.SortByTitleDesc());
                break;
            case "artist":
                if (isSortAsc)
                    MyViewModel.SearchToTQL(PresetQueries.SortByArtistAsc());
                else
                    MyViewModel.SearchToTQL(PresetQueries.SortByArtistDesc());
                break;

            case "album":
                if (isSortAsc)
                    MyViewModel.SearchToTQL(PresetQueries.SortByAlbumAsc());
                else
                    MyViewModel.SearchToTQL(PresetQueries.SortByAlbumDesc());
                break;
            case "dims":
                if (isSortAsc)
                    MyViewModel.SearchToTQL(PresetQueries.SortByDimsAsc());
                else
                    MyViewModel.SearchToTQL(PresetQueries.SortByDimsDesc());
                break;

            default:
                break;
        }

        lastKey = key;



    }


    private void ShowSongWithLyrics_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        var currentTQL = "has lyrics add " + MyViewModel.CurrentTqlQuery;
        //SearchTextBox.Text = currentTQL;

    }

    private void ShowFavSongs_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        var currentTQL = "my fav add " + MyViewModel.CurrentTqlQuery;
        //SearchTextBox.Text = currentTQL;
    }

    private void ShowSongWithLyrics_Click(object sender, RoutedEventArgs e)
    {

        //var currentTQL = " has lyrics";
        //var currText = SearchTextBox.Text;
        //if (string.IsNullOrEmpty(currText))
        //{
        //    SearchTextBox.Text = currentTQL.TrimStart();
        //}
        //else
        //{
        //    SearchTextBox.Text += currentTQL;
        //}
    }
    private void SearchAutoSuggestBox_TextChanged(object sender, Microsoft.UI.Xaml.Controls.TextChangedEventArgs e)
    {
        //MyViewModel.SearchToTQL(SearchTextBox.Text);

        
    }

    private void ShuffleSongs_Click(object sender, RoutedEventArgs e)
    {
        //var currText = SearchTextBox.Text;
        //if (string.IsNullOrEmpty(currText))
        //{
        //    SearchTextBox.Text = "random";
        //}
    }
    private void SortByWithTQL_Click(SplitButton sender, SplitButtonClickEventArgs args)
    {
        
        //SortByWithTQL.Flyout.ShowAt(sender);
    }

    private async void OpenHelp(object sender, RoutedEventArgs e)
    {
        var dlg = new SearchHelpDialog();
        await dlg.ShowAsync();
    }

    private void ArtistsBtn_Tapped(object sender, TappedRoutedEventArgs e)
    {

        ContentFrame.NavigateToType(typeof(AllArtistsPage), MyViewModel, null);
        ContentFrame.BackStack.Clear();
    }

    private void SongsBtn_Tapped(object sender, TappedRoutedEventArgs e)
    {
        
            ContentFrame.NavigateToType(typeof(AllSongsListPage), MyViewModel, null);
            ContentFrame.BackStack.Clear();
       
    }
    private void PlaylistsBtn_Tapped(object sender, TappedRoutedEventArgs e)
    {
        ContentFrame.NavigateToType(typeof(AllPlaylistsPage), MyViewModel, null);
        ContentFrame.BackStack.Clear();

    }
    private void AlbumsBtn_Tapped(object sender, TappedRoutedEventArgs e)
    {

        ContentFrame.NavigateToType(typeof(AllAlbumsPage), MyViewModel, null);
        ContentFrame.BackStack.Clear();
    }

    private void DimsStatsBtn_Tapped(object sender, TappedRoutedEventArgs e)
    {
        MyViewModel.NavigateToAnyPageOfGivenType(typeof(AllDimsView));
    }

    private void SettingsBtn_Tapped(object sender, TappedRoutedEventArgs e)
    {
        MyViewModel.NavigateToAnyPageOfGivenType(typeof(SettingsPage));
    }

    private void NvSample_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {

    }

    private void NvSample_Tapped(object sender, TappedRoutedEventArgs e)
    {

    }

   
    

    private void SearchBoxEdit_GotFocus(object sender, RoutedEventArgs e)
    {

        QuickTQLCommandsStackPanel.Visibility = Visibility.Visible;
    }

    private void SearchBoxEdit_LostFocus(object sender, RoutedEventArgs e)
    {

        QuickTQLCommandsStackPanel.Visibility = Visibility.Collapsed;
    }

    private void DimmerLiveBtn_Tapped(object sender, TappedRoutedEventArgs e)
    {

    }

    private void SearchBoxEdit_TextChanged(object sender, Microsoft.UI.Xaml.Controls.TextChangedEventArgs e)
    {
        MyViewModel.SearchToTQL(SearchBoxEdit.Text);
    }

    private void ScrollToCurrentSong_Tapped(object sender, TappedRoutedEventArgs e)
    {
        MyViewModel.MySongsTableView.ScrollIntoView(MyViewModel.CurrentPlayingSongView,ScrollIntoViewAlignment.Leading);
    }

    private async void SaveTQL_Click(object sender, RoutedEventArgs e)
    {

        StackPanel contStackPanel = new();
        TextBlock tqlQuery = new();
        tqlQuery.Text = $"Query: {SearchBoxEdit.Text}";
        TextBlock nlpQuery = new();
        nlpQuery.Text = $"{NaturalLanguageProcessor.Process}";

        TextBox usrQueryName = new();
        contStackPanel.Children.Add(tqlQuery);
        contStackPanel.Children.Add(nlpQuery);
        contStackPanel.Children.Add(usrQueryName);
        WindowedContentDialog dialog = new()
        {
            
            Content = contStackPanel
            
        };

        ContentDialogResult result = await dialog.ShowAsync();

        switch (result)
        {
            case ContentDialogResult.None:
                break;
            case ContentDialogResult.Primary:
                if (string.IsNullOrEmpty(usrQueryName.Text)) return;
               await MyViewModel.AddToPlaylistAsync(usrQueryName.Text, MyViewModel.SearchResults, SearchBoxEdit.Text);
                break;
            case ContentDialogResult.Secondary:
                break;
            default:
                break;
        }
    }


    private void CurrentPlayingSongImage_Tapped(object sender, TappedRoutedEventArgs e)
    {

    }

    private async void CurrentPlayingSongImage_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        //var props = e.GetCurrentPoint((UIElement)sender).Properties;

        //if (props != null)
        //{
        //    if(props.IsMiddleButtonPressed)
        //    {
        //        await MyViewModel.ScrollToRequestedSongAsync();
        //        return;
        //    }
        //    if(props.IsLeftButtonPressed)
        //    {
        //        MyViewModel.NavigateToAnyPageOfGivenType(typeof(NowPlayingPage));
        //        nvSample.IsPaneOpen = false;
        //        TopRowGrid.Visibility = Visibility.Collapsed;
        //    }
        //}    
    }

    private void NvSample_PaneClosing(NavigationView sender, NavigationViewPaneClosingEventArgs args)
    {
        BottomCurrentPlayingSongPanel.Visibility=Visibility.Collapsed;
    }



    private void PlayPauseToggleBtn_Loaded(object sender, RoutedEventArgs e)
    {
        MyViewModel.WhenPropertyChanged(nameof(MyViewModel.IsDimmerPlaying), v => MyViewModel.IsDimmerPlaying)
            .ObserveOn(RxSchedulers.UI)
            .Subscribe(isDimmerPlaying =>
            {


                FontIcon pauseIcon = new FontIcon();
                pauseIcon.Glyph = "\uE769";
                pauseIcon.Height = 24; pauseIcon.Width = 24;
                FontIcon PlayIcon = new FontIcon();
                PlayIcon.Height = 24; PlayIcon.Width = 24;
                PlayIcon.Glyph = "\uE768";

                PlayPauseToggleBtn.Content = isDimmerPlaying ? pauseIcon : PlayIcon;
            }).DisposeWith(compDisp) ;
    }
    CompositeDisposable compDisp;

    private void NvSample_PaneOpening(NavigationView sender, object args)
    {
        MyViewModel.IsNavPanelOpened = true;
    }

    private async void IsSongFavoriteBtn_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        await MyViewModel.RemoveSongFromFavoriteAsync(MyViewModel.CurrentPlayingSongView);
    }

 

    private async void IsSongFavoriteBtn_Click(object sender, RoutedEventArgs e)
    {
        await MyViewModel.AddFavoriteRatingToSongAsync(MyViewModel.CurrentPlayingSongView);
    }

    ~DimmerWin()
    {
        compDisp.Dispose();
    }

    private void SongsCount_Loaded(object sender, RoutedEventArgs e)
    {
    }

    private void DimmerUtilities_Tapped(object sender, TappedRoutedEventArgs e)
    {
        ContentFrame.NavigateToType(typeof(DimmerToolKit), MyViewModel, null);
        ContentFrame.BackStack.Clear();
    }

    private async void DimmerCloud_Tapped(object sender, TappedRoutedEventArgs e)
    {

        LoginViewModelWin? loginVM = IPlatformApplication.Current?.Services.GetService<LoginViewModelWin>();
        if(loginVM is not null)
        {
            await loginVM.NavigateToProfilePageAsync();

        }
    }

    private void ShowNowPlayingQueue_Click(object sender, RoutedEventArgs e)
    {
        
    }

    private async void SaveQueueToPlaylist_Click(object sender, RoutedEventArgs e)
    {
        var res = await Shell.Current.DisplayPromptAsync("Add Playlist Title",
     "Enter Playlist Name", "OK", "Cancel", "Summer Vibe", -1, Keyboard.Text);
        if (string.IsNullOrEmpty(res)) return;

        await MyViewModel.AddToPlaylistAsync(res, MyViewModel.SearchResults, MyViewModel.CurrentTqlQueryUI);
    }

    private void ApplyShuffleToTql_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(MyViewModel.CurrentTqlQueryUI))
        {
            MyViewModel.CurrentTqlQueryUI = "shuffle";
        }
        else
        {
            if (MyViewModel.CurrentTqlQueryUI.Contains("shuffle"))
            {
                MyViewModel.CurrentTqlQueryUI = MyViewModel.CurrentTqlQueryUI.Replace("shuffle", string.Empty);
            }
            MyViewModel.CurrentTqlQueryUI = $"{MyViewModel.CurrentTqlQueryUI} shuffle";
        }

    }

    private void ShowNowPlayingQueue_Checked(object sender, RoutedEventArgs e)
    {
        MyViewModel.CopyAllSongsInNowPlayingQueueToMainSearchResult();
        ShowNowPlayingQueue.Content = "Show My List";
    }

    private async void ShowNowPlayingQueue_Unchecked(object sender, RoutedEventArgs e)
    {
        await MyViewModel.RevertBackToNowPlayingSongsAsync();
        ShowNowPlayingQueue.Content = "Show Now Playing Queue";
    }

    private void SearchResultErrorText_Loaded(object sender, RoutedEventArgs e)
    {
        MyViewModel.WhenPropertyChanged(nameof(MyViewModel.TQLUserSearchErrorMessage), v=>MyViewModel.TQLUserSearchErrorMessage)
            .ObserveOn(RxSchedulers.UI)
            .Subscribe(msg =>
            {
                SearchResultErrorText.Text = msg;
            }).DisposeWith(compDisp);
    }

    private void CurrentPlayingSongImage_Loaded(object sender, RoutedEventArgs e)
    {
        MyViewModel.WhenPropertyChanged(nameof(MyViewModel.CurrentPlayingSongView), v=>MyViewModel.CurrentPlayingSongView)
            .ObserveOn(RxSchedulers.UI)
            .Subscribe(curSong =>
            {
                //if (!MyViewModel.IsDimmerPlaying) return;
               if(!string.IsNullOrEmpty(curSong?.CoverImagePath))
                {
                    CurrentPlayingSongImage.Source = new BitmapImage(new Uri(curSong.CoverImagePath));
                    CurrentPlayingSongImage.Visibility = Visibility.Visible;
                }
                else
                {
                    CurrentPlayingSongImage.Source = null;
                    CurrentPlayingSongImage.Visibility = Visibility.Collapsed;
                }
            }).DisposeWith(compDisp);
    }

    private void StackPanel_Loaded(object sender, RoutedEventArgs e)
    {
        MyViewModel.WhenPropertyChanged(nameof(MyViewModel.CurrentPlayingSongView), v => MyViewModel.CurrentPlayingSongView)
            .ObserveOn(RxSchedulers.UI)
            .Subscribe(async curSong =>
            {
                await Task.WhenAll(TextBlockHelper.AnimateTextChangeAsync(this.CurrentPlayingTitleTB, curSong.Title, TextBlockSlideDirection.LeftToRight), TextBlockHelper.AnimateTextChangeAsync(this.CurrentPlayingAlbumTB,curSong.AlbumName, TextBlockSlideDirection.LeftToRight), TextBlockHelper.AnimateTextChangeAsync(this.CurrentPlayingArtistsTB, curSong.OtherArtistsName, TextBlockSlideDirection.LeftToRight));
            });
    }

    private async void ScrollToCurrentSongGooeyBtnItem_PointerPressed(object sender, PointerRoutedEventArgs e)
    {

       }

    private async void FavCurrentSongGooeyBtnItem_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
    }

    private void CurrentPlayingSongGooeyButton_Loaded(object sender, RoutedEventArgs e)
    {
      
        
    }

    private async void CurrentPlayingSongGooeyButton_ItemInvoked(object sender, GooeyButton.GooeyButtonItemInvokedEventArgs args)
    {
        

    }

    private void CurrentPlayingSongImage_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        
        MyViewModel.NavigateToAnyPageOfGivenType(typeof(NowPlayingPage));

    }

    private void nvSample_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Play in Dimmer";
            e.DragUIOverride.IsCaptionVisible = true;
            e.DragUIOverride.IsGlyphVisible = true;
        }
        
    }

    private async void DimmerNavView_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            return;

        // Deferral is good practice when doing async work inside Drop
        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            var paths = items
                .Select(item => item.Path)
                .Where(p => !string.IsNullOrEmpty(p))
                .ToList();

            if (paths.Count > 0)
            {
                // Feeds into the EXACT SAME pipeline as double-click!
                ((App)Microsoft.UI.Xaml.Application.Current).EnqueuePathsForPlayback(paths);
            }
        }
        finally
        {
            deferral.Complete();
        }
    }

}