using Dimmer.Utilities.ViewsUtils;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Dimmer.Utils.Converters;

public class SongViewModeToTemplateConverter : IValueConverter
{
    public DataTemplate? LinearTemplate { get; set; }
    public DataTemplate? SearchTemplate { get; set; }
    public DataTemplate? GridTemplate { get; set; }
    public DataTemplate? MultiSelectTemplate { get; set; }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is SongViewMode mode ? mode switch
        {
            SongViewMode.Search => SearchTemplate,
            SongViewMode.Grid => GridTemplate,
            SongViewMode.MultiSelect => MultiSelectTemplate,
            _ => LinearTemplate
        } : LinearTemplate;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotImplementedException();
}

public class SongViewModeToSpanCountConverter : IValueConverter
{
    public int GridColumns { get; set; } = 2; // or 3 on Windows/Tablet

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is SongViewMode.Grid ? GridColumns : 1;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotImplementedException();
}