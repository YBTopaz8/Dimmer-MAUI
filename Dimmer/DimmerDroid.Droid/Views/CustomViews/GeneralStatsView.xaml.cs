using Dimmer.Charts.Services;
using Dimmer.ViewModel.StatsVMs;
using System.Globalization;
using static Dimmer.Charts.Services.GeneralStatsService;

namespace Dimmer.Views.CustomViews;

public partial class GeneralStatsView : ContentView
{
    public GeneralStatsViewModel StatsVM { get; private set; }
    private readonly GeneralStatsService _generalStatsService;
    private readonly StatShareCardService _shareCardService;
    private readonly BaseViewModel _baseVM;

    public GeneralStatsView()
    {
        InitializeComponent();
        var services = IPlatformApplication.Current!.Services;
        StatsVM = services.GetRequiredService<GeneralStatsViewModel>();
        _generalStatsService = services.GetRequiredService<GeneralStatsService>();
        _shareCardService = services.GetRequiredService<StatShareCardService>();
        _baseVM = services.GetRequiredService<BaseViewModel>();

        BindingContext = StatsVM;
    }

    private void OpenWrappedBuilder_Clicked(object sender, EventArgs e)
    {
        // Populate Hero Song Picker with user's songs (e.g., top/recent songs)
        HeroSongPicker.ItemsSource = _baseVM.SearchResults?.Take(50).ToList()
            ?? new List<SongModelView>();
        WrappedBuilderSheet.Show();
    }

    private async void GenerateAndShareWrapped_Clicked(object sender, EventArgs e)
    {
        if (!int.TryParse(TopCountEntry.Text, out int topX) || topX <= 0)
            topX = 10;

        var chosenHero = HeroSongPicker.SelectedItem as SongModelView;

        var options = new WrappedBuilderOptions(
            Filter: StatsVM.CurrentFilter,
            TopCount: topX,
            IncludeIsFavorite: IncludeFavSwitch.IsToggled,
            IncludePlayCount: IncludePlayCountSwitch.IsToggled,
            IncludeSongs: IncludeSongsSwitch.IsToggled,
            IncludeArtists: IncludeArtistsSwitch.IsToggled,
            IncludeAlbums: IncludeAlbumsSwitch.IsToggled,
            IncludeGenres: IncludeGenresSwitch.IsToggled,
            HeroSongId: chosenHero?.Id);

        WrappedBuilderSheet.Close();

        var payload = await _generalStatsService.BuildCustomWrappedAsync(options);
        string pngPath = await StatShareCardService.RenderWrappedCardPngAsync(payload);

        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = "My Dimmer Wrapped",
            File = new ShareFile(pngPath, "image/png")
        });
    }



    private void StatsVM_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GeneralStatsViewModel.ListMonthlyTrend))
        {
            _ = ScrollMonthlyTrendToCurrentAsync();
        }
    }

    private async Task ScrollMonthlyTrendToCurrentAsync()
    {
        var trends = StatsVM.ListMonthlyTrend;
        if (trends is null || trends.Count == 0 || GeneralTabView.SelectedItemIndex != 0)
            return;

        await Task.Delay(80);

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            string currentMonthAbbr = DateTime.Now.ToString("MMM", CultureInfo.InvariantCulture);
            var target = trends.FirstOrDefault(t =>
                !string.IsNullOrEmpty(t.Period) &&
                t.Period.Contains(currentMonthAbbr, StringComparison.OrdinalIgnoreCase))
                ?? trends.LastOrDefault(t => t.PlayCount > 0)
                ?? trends[^1];

            int handle = MonthlyTrendCV.FindItemHandle(target);
            if (handle >= 0)
            {
                MonthlyTrendCV.ScrollTo(handle, DXScrollToPosition.Start);
            }
        });
    }

   
}