namespace Dimmer.Utilities.ViewsUtils;
// A simple enum to make our view modes clear
public enum SongViewMode
{

    Linear,
    Search,
    Grid,
    MultiSelect
}
public class SongTemplateSelector : DataTemplateSelector
{
    public DataTemplate? LinearTemplate { get; set; }
    public DataTemplate? SearchTemplate { get; set; }
    public DataTemplate? GridTemplate { get; set; }
    public DataTemplate? MultiSelectTemplate { get; set; }
    public DataTemplate? IsFavoriteTemplate { get; set; }
    public SongViewMode CurrentMode { get; set; } = SongViewMode.Linear;

    protected override DataTemplate OnSelectTemplate(object item, BindableObject container)
    {
        if (item is not SongModelView song)
            return LinearTemplate!;

        return CurrentMode switch
        {
            SongViewMode.Search => SearchTemplate!,
            SongViewMode.Grid => GridTemplate!,
            SongViewMode.MultiSelect => MultiSelectTemplate!,
            // Example of per-item logic inside Linear mode:
            // _ when song.IsNowPlaying => NowPlayingTemplate!,
            
            _ => LinearTemplate!
        };
    }
}
