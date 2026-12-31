using SkiaSharp;
using System.Collections.Concurrent;

namespace Dimmer.Utilities;
public static class AppUtils
{
    public static int UserScreenHeight { get; set; }
    public static int UserScreenWidth { get; set; }

    public static bool IsUserFirstTimeOpening { get; set; } = false;

    public static string GetWellFormattedSharingTextHavingSongStats(SongModelView selectedSong)
    {

        //Do a well formatted sharing text having song stats including
        //title, artist, album, duration, play count, last played date (humanized), and a link to the app.
        // and playcompletedcount , skipped, paused count, rank in album etc
        string title = string.IsNullOrWhiteSpace(selectedSong.Title) ? "Unknown Title" : selectedSong.Title;
        string artist = string.IsNullOrWhiteSpace(selectedSong.ArtistName) ? "Unknown Artist" : selectedSong.ArtistName;
        string album = string.IsNullOrWhiteSpace(selectedSong.AlbumName) ? "Unknown Album" : selectedSong.AlbumName;
        string duration = TimeUtils.FormatDuration(selectedSong.DurationInSeconds);
        string playCount = selectedSong.PlayCount > 0 ? selectedSong.PlayCount.ToString() : "0";
        string lastPlayed = selectedSong.LastPlayed.HasValue ? TimeUtils.HumanizeDate(selectedSong.LastPlayed.Value) : "Never";
        string playCompletedCount = selectedSong.PlayCompletedCount > 0 ? selectedSong.PlayCompletedCount.ToString() : "0";
        string skippedCount = selectedSong.SkipCount > 0 ? selectedSong.SkipCount.ToString() : "0";
        string pausedCount = selectedSong.PauseCount > 0 ? selectedSong.SkipCount.ToString() : "0";
        string rankInAlbum = selectedSong.RankInAlbum > 0 ? selectedSong.RankInAlbum.ToString() : "N/A";
            string seekCount = selectedSong.SeekCount > 0 ? selectedSong.SeekCount.ToString() : "0";
        string rankInArtist = selectedSong.RankInArtist > 0 ? selectedSong.RankInArtist.ToString() : "N/A";
        string numberOfFavs = selectedSong.NumberOfTimesFaved > 0 ? selectedSong.NumberOfTimesFaved.ToString() : "0";

        string appLink = "https://github.com/YBTopaz8/Dimmer-MAUI/releases/"; // Replace with your actual app link
        string shareText = $"🎵 Now Playing: \"{title}\" by {artist}\n" +
                           $"💿 Album: {album}\n" +
                           $"⏱ Duration: {duration}\n" +
                           $"▶️ PlayAsync Count: {playCount}\n" +
                           $"✅ Completed Plays: {playCompletedCount}\n" +
                           $"⏭ Skips: {skippedCount}\n" +
                           $"⏸ Pauses: {pausedCount}\n" +
                           $"🔄 Seeks: {seekCount}\n" +
                           $"🏆 Rank in Album: {rankInAlbum}\n" +
                           $"🏅 Rank in Artist: {rankInArtist}\n" +
                           $"❤️ Favorited: {numberOfFavs} times\n" +
                           $"🕒 Last Played: {lastPlayed}\n\n" +
                            $"Listen on Dimmer: {appLink}\n" +
                           $"Shared via Dimmer";
        return shareText;


    }
}
public static class UserFriendlyLogGenerator
{
    public static string GetPlaybackStateMessage(PlayType? type, SongModelView? currentSong, double? position = null)
    {
        if (type == null || currentSong == null)
        {
            return "Playback state is unknown or song information is missing.";
        }
        // Gracefully handle if currentSong or its Title is null/empty
        string songTitle = !string.IsNullOrWhiteSpace(currentSong?.Title) ? $"\"{currentSong.Title}\"" : "the current track";
        string artistName = !string.IsNullOrWhiteSpace(currentSong?.OtherArtistsName) ? $" by {currentSong.OtherArtistsName}" : ""; // Optional: Add artist if available

        // Combine title and artist for a richer description
        string fullSongDescription = $"{songTitle}{artistName}";

        switch (type)
        {
            case PlayType.Play:
                return $"Now playing: {fullSongDescription}.";
            case PlayType.Pause:
                return $"Paused: {fullSongDescription}.";
            case PlayType.Resume:
                return $"Resumed: {fullSongDescription}.";
            case PlayType.Completed:
                return $"{fullSongDescription} finished playing.";
            case PlayType.Seeked:
                string timePosition = position.HasValue ? TimeSpan.FromSeconds(position.Value).ToString(@"mm\:ss") : "a new position";
                return $"Seeked to {timePosition} in {fullSongDescription}.";
            case PlayType.Skipped:
                return $"Skipped: {fullSongDescription}.";
            case PlayType.Restarted:
                return $"Restarted: {fullSongDescription}.";
            case PlayType.SeekRestarted: // Potentially more specific than just Restarted
                return $"Restarted {fullSongDescription} from the beginning.";
            case PlayType.CustomRepeat: // Assuming this means looping/repeating the current song
                return $"Looping: {fullSongDescription}.";
            case PlayType.Previous:
                return $"Playing previous track: {fullSongDescription}."; // Assumes currentSong is now the previous track

            // Chat related (could be more specific if song context is relevant, otherwise generic)
            case PlayType.ChatSent:
                return "Message sent.";
            case PlayType.ChatReceived:
                return "New message received.";
            // Add more chat types as needed with user-friendly messages...
            // e.g., "Message deleted.", "Your message was pinned."

            // Playlist and Sharing
            case PlayType.AddToPlaylist: // Note: Your enum has 37 for both Add and Remove. I'll assume one for now.
                                         // If they are distinct, you'll need another enum member.
                return $"Added {fullSongDescription} to playlist.";
            // case PlayType.RemoveFromPlaylist: // If you have a distinct enum value
            //    return $"Removed {fullSongDescription} from playlist.";
            case PlayType.ShareSong:
                return $"Sharing {fullSongDescription}.";
            case PlayType.ReceiveShare:
                return $"Received shared song: {fullSongDescription}.";

            case PlayType.LogEvent: // Generic, as "LogEvent" is internal-facing
                return "An event was recorded.";

            default:
                // Fallback for any PlayType not explicitly handled
                // Capitalize the first letter of the enum name and add spaces before other capitals for readability
                string formattedType = System.Text.RegularExpressions.Regex.Replace(type.ToString(), "([A-Z])", " $1").TrimStart();
                return $"{formattedType} event for {fullSongDescription}.";
        }
    }


}


public sealed record ImageThemePalette(
    SKColor Dominant,
    SKColor Vibrant,
    SKColor DarkBackground,
    SKColor LightBackground,
    SKColor PrimaryText,
    SKColor AccentText,
    SKColor SecondaryAccent,
    bool IsDarkDominant)
{
    public Color DominantMaui => Dominant.ToMauiColor();
    public Color VibrantMaui => Vibrant.ToMauiColor();
    public Color DarkBackgroundMaui => DarkBackground.ToMauiColor();
    public Color PrimaryTextMaui => PrimaryText.ToMauiColor();
    public Color AccentTextMaui => AccentText.ToMauiColor();
    public Color SecondaryAccentMaui => SecondaryAccent.ToMauiColor();
}

public static class ColorExtensions
{
    public static Color ToMauiColor(this SKColor color, float? overrideAlpha = null)
    {
        float alpha = overrideAlpha ?? (color.Alpha / 255f);
        return Color.FromRgba(color.Red / 255f, color.Green / 255f, color.Blue / 255f, alpha);
    }

    public static SKColor ToSKColor(this Color color) =>
        new(
            (byte)Math.Round(color.Red * 255),
            (byte)Math.Round(color.Green * 255),
            (byte)Math.Round(color.Blue * 255),
            (byte)Math.Round(color.Alpha * 255));

    public static SKColor WithAlphaByte(this SKColor color, byte alpha) =>
        new(color.Red, color.Green, color.Blue, alpha);
}

public static class ImageFilterUtils
{
    private static readonly ConcurrentDictionary<string, ImageThemePalette> _themeCache = new();

    public static void ClearThemeCache() => _themeCache.Clear();

    public static async Task<ImageThemePalette?> ExtractThemeAsync(
        string? coverfilePath,
        bool useDarkSurface = true,
        double minAccentContrast = 4.5)
    {
        if (string.IsNullOrWhiteSpace(coverfilePath) || !File.Exists(coverfilePath))
            return null;

        string cacheKey = $"{coverfilePath}|{File.GetLastWriteTimeUtc(coverfilePath).Ticks}|{useDarkSurface}|{minAccentContrast:F1}";
        if (_themeCache.TryGetValue(cacheKey, out var cached))
            return cached;

        try
        {
            var imageData = await File.ReadAllBytesAsync(coverfilePath);
            var palette = await Task.Run(() => ExtractThemeFromBytes(imageData, useDarkSurface, minAccentContrast));

            if (palette is not null)
            {
                if (_themeCache.Count > 200) _themeCache.Clear();
                _themeCache[cacheKey] = palette;
            }

            return palette;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error extracting theme for {coverfilePath}: {ex.Message}");
            return null;
        }
    }

    public static ImageThemePalette? ExtractThemeFromBytes(
        byte[]? imageData,
        bool useDarkSurface = true,
        double minAccentContrast = 4.5)
    {
        if (imageData == null || imageData.Length == 0)
            return null;

        using var original = SKBitmap.Decode(imageData);
        return ExtractThemeFromBitmap(original, useDarkSurface, minAccentContrast);
    }

    public static ImageThemePalette? ExtractThemeFromBitmap(
        SKBitmap? bmp,
        bool useDarkSurface = true,
        double minAccentContrast = 4.5)
    {
        if (bmp == null)
            return null;

        using var small = bmp.Resize(new SKImageInfo(80, 80), SKSamplingOptions.Default);
        if (small == null)
            return null;

        SKColor[] pixels = small.Pixels;
        if (pixels.Length == 0)
            return null;

        var allBuckets = QuantizePixels(pixels, ignoreNeutrals: false);
        var vibrantBuckets = QuantizePixels(pixels, ignoreNeutrals: true);

        SKColor dominant = allBuckets.Count > 0 ? allBuckets[0] : SKColors.Gray;
        SKColor vibrant = vibrantBuckets.Count > 0 ? vibrantBuckets[0] : dominant;

        dominant.ToHsl(out float domH, out float domS, out _);
        SKColor darkBg = SKColor.FromHsl(domH, Math.Min(domS, 45f), 14f);
        SKColor lightBg = SKColor.FromHsl(domH, Math.Min(domS, 35f), 92f);

        SKColor targetSurface = useDarkSurface ? darkBg : lightBg;
        SKColor primaryText = GetBlackOrWhiteContrast(targetSurface);
        SKColor accentText = GetAccentContrastingTextColor(
            targetSurface,
            vibrantBuckets.Count > 0 ? vibrantBuckets : allBuckets,
            minAccentContrast);

        SKColor secondary = vibrantBuckets.Count > 1
            ? vibrantBuckets[1]
            : ShiftHue(vibrant, 30f);

        bool isDarkDominant = GetRelativeLuminance(dominant) <= 0.179;

        return new ImageThemePalette(
            dominant,
            vibrant,
            darkBg,
            lightBg,
            primaryText,
            accentText,
            secondary,
            isDarkDominant);
    }

    public static async Task<SKColor?> GetSKDominantColorAsync(string? coverfilePath, SKColor? defaultColor = null)
    {
        if (string.IsNullOrWhiteSpace(coverfilePath) || !File.Exists(coverfilePath))
            return null;

        try
        {
            var theme = await ExtractThemeAsync(coverfilePath);
            return theme?.Vibrant ?? (defaultColor ?? SKColors.Gray);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error getting dominant color for {coverfilePath}: {ex.Message}");
            return null;
        }
    }

    public static async Task<Color?> GetDominantMauiColorAsync(string? coverfilePath, float opacity = 0.7f)
    {
        if (string.IsNullOrWhiteSpace(coverfilePath) || !File.Exists(coverfilePath))
            return null;

        try
        {
            var domCol = await GetSKDominantColorAsync(coverfilePath);
            return domCol?.ToMauiColor(opacity);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error getting dominant MAUI color for {coverfilePath}: {ex.Message}");
            return null;
        }
    }

    public static List<SKColor> GetVibrantPalette(byte[]? imageData, int paletteSize = 5)
    {
        if (imageData == null || imageData.Length == 0)
            return [];

        try
        {
            using var original = SKBitmap.Decode(imageData);
            if (original == null)
                return [];

            using var bitmap = original.Resize(new SKImageInfo(80, 80), SKSamplingOptions.Default);
            if (bitmap == null)
                return [];

            return QuantizePixels(bitmap.Pixels, ignoreNeutrals: true)
                .Take(paletteSize)
                .ToList();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error getting color palette: {ex.Message}");
            return [];
        }
    }

    public static async Task<byte[]?> ResizeImage(
        string? coverfilePath,
        int maxDimension = 1400,
        int quality = 95,
        SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg)
    {
        if (string.IsNullOrWhiteSpace(coverfilePath) || !File.Exists(coverfilePath))
            return null;

        try
        {
            var originalImageData = await File.ReadAllBytesAsync(coverfilePath);
            if (originalImageData.Length < 32 || !IsLikelyImageFormat(originalImageData))
                return null;

            using var originalBitmap = SKBitmap.Decode(originalImageData);
            if (originalBitmap == null)
                return null;

            if (Math.Max(originalBitmap.Width, originalBitmap.Height) <= maxDimension)
                return originalImageData;

            int newWidth, newHeight;
            if (originalBitmap.Width > originalBitmap.Height)
            {
                newWidth = maxDimension;
                newHeight = Math.Max(1, (int)(originalBitmap.Height * ((float)maxDimension / originalBitmap.Width)));
            }
            else
            {
                newHeight = maxDimension;
                newWidth = Math.Max(1, (int)(originalBitmap.Width * ((float)maxDimension / originalBitmap.Height)));
            }

            using var resizedBitmap = originalBitmap.Resize(new SKImageInfo(newWidth, newHeight), SKSamplingOptions.Default);
            if (resizedBitmap == null)
                return null;

            using var image = SKImage.FromBitmap(resizedBitmap);
            using var data = image.Encode(format, quality);

            return data?.ToArray();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error resizing image {coverfilePath}: {ex.Message}");
            return null;
        }
    }

    private static bool IsLikelyImageFormat(byte[] data)
    {
        if (data.Length < 12) return false;

        if (data[0] == 0xFF && data[1] == 0xD8) return true;
        if (data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47) return true;
        if (data[0] == 'G' && data[1] == 'I' && data[2] == 'F') return true;
        if (data[0] == 'B' && data[1] == 'M') return true;
        if (data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' &&
            data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P') return true;

        return false;
    }

    public static SKColor GetContrastingTextColor(SKBitmap? bmp, bool preferAccent = true)
    {
        if (bmp == null)
            return SKColors.White;

        using var small = bmp.Resize(new SKImageInfo(80, 80), SKSamplingOptions.Default);
        if (small == null)
            return SKColors.White;

        var pixels = small.Pixels;
        if (pixels.Length == 0)
            return SKColors.White;

        double sum = 0;
        long rSum = 0, gSum = 0, bSum = 0;
        foreach (var c in pixels)
        {
            sum += GetRelativeLuminance(c);
            rSum += c.Red;
            gSum += c.Green;
            bSum += c.Blue;
        }

        double avLum = sum / pixels.Length;
        SKColor blackOrWhite = avLum > 0.179 ? SKColors.Black : SKColors.White;

        if (!preferAccent)
            return blackOrWhite;

        var avgBg = new SKColor(
            (byte)(rSum / pixels.Length),
            (byte)(gSum / pixels.Length),
            (byte)(bSum / pixels.Length));

        var vibrant = QuantizePixels(pixels, ignoreNeutrals: true);
        return GetAccentContrastingTextColor(avgBg, vibrant);
    }

    public static SKColor GetContrastingTextColor(byte[]? imageBytes, bool preferAccent = true)
    {
        if (imageBytes == null || imageBytes.Length == 0)
            return SKColors.White;

        using var bmp = SKBitmap.Decode(imageBytes);
        return GetContrastingTextColor(bmp, preferAccent);
    }

    public static SKColor GetContrastingTextColor(string? imagePath, bool preferAccent = true)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
            return SKColors.White;

        using var bmp = SKBitmap.Decode(imagePath);
        return GetContrastingTextColor(bmp, preferAccent);
    }

    public static SKColor GetAccentContrastingTextColor(
        SKColor background,
        IReadOnlyList<SKColor> candidatePalette,
        double minContrastRatio = 4.5)
    {
        SKColor fallback = GetBlackOrWhiteContrast(background);

        if (candidatePalette == null || candidatePalette.Count == 0)
            return fallback;

        SKColor? bestNatural = null;
        double bestNaturalScore = double.MinValue;

        foreach (var color in candidatePalette)
        {
            color.ToHsl(out _, out float s, out _);
            if (s < 15f) continue;

            double cr = GetContrastRatio(color, background);
            if (cr >= minContrastRatio)
            {
                double score = s * 1.5 + Math.Min(cr, 8.0) * 10.0;
                if (score > bestNaturalScore)
                {
                    bestNaturalScore = score;
                    bestNatural = color;
                }
            }
        }

        if (bestNatural.HasValue)
            return bestNatural.Value;

        SKColor? mostVibrant = candidatePalette
            .Select(c => { c.ToHsl(out _, out float s, out _); return (Color: c, Sat: s); })
            .Where(x => x.Sat >= 15f)
            .OrderByDescending(x => x.Sat)
            .Select(x => (SKColor?)x.Color)
            .FirstOrDefault();

        if (mostVibrant == null)
            return fallback;

        return EnsureContrastWithHue(mostVibrant.Value, background, minContrastRatio) ?? fallback;
    }

    private static SKColor? EnsureContrastWithHue(SKColor accent, SKColor background, double minContrastRatio)
    {
        accent.ToHsl(out float h, out float s, out float l);
        bool bgIsDark = GetRelativeLuminance(background) < 0.179;
        float targetSat = Math.Clamp(s, 30f, 88f);

        float low = bgIsDark ? Math.Max(l, 45f) : 4f;
        float high = bgIsDark ? 96f : Math.Min(l, 55f);
        SKColor? bestMatch = null;

        for (int i = 0; i < 10; i++)
        {
            float mid = (low + high) / 2f;
            SKColor candidate = SKColor.FromHsl(h, targetSat, mid);
            if (GetContrastRatio(candidate, background) >= minContrastRatio)
            {
                bestMatch = candidate;
                if (bgIsDark) high = mid;
                else low = mid;
            }
            else
            {
                if (bgIsDark) low = mid;
                else high = mid;
            }
        }

        return bestMatch;
    }

    private static List<SKColor> QuantizePixels(SKColor[] pixels, bool ignoreNeutrals)
    {
        var buckets = new Dictionary<uint, (long R, long G, long B, int Count, float MaxSat)>();

        foreach (var color in pixels)
        {
            if (color.Alpha < 128) continue;

            color.ToHsv(out _, out float s, out float v);
            if (ignoreNeutrals && (v < 15f || s < 15f || (s < 18f && v > 85f)))
                continue;

            uint key = (uint)(((color.Red >> 3) << 10) | ((color.Green >> 3) << 5) | (color.Blue >> 3));
            if (buckets.TryGetValue(key, out var entry))
            {
                buckets[key] = (entry.R + color.Red, entry.G + color.Green, entry.B + color.Blue,
                    entry.Count + 1, Math.Max(entry.MaxSat, s));
            }
            else
            {
                buckets[key] = (color.Red, color.Green, color.Blue, 1, s);
            }
        }

        return buckets.Values
            .OrderByDescending(b => ignoreNeutrals ? b.Count * (1.0 + b.MaxSat / 100.0) : b.Count)
            .Select(b => new SKColor((byte)(b.R / b.Count), (byte)(b.G / b.Count), (byte)(b.B / b.Count), 255))
            .ToList();
    }

    public static double GetRelativeLuminance(SKColor c) =>
        0.2126 * Linearize(c.Red / 255.0)
      + 0.7152 * Linearize(c.Green / 255.0)
      + 0.0722 * Linearize(c.Blue / 255.0);

    public static double GetContrastRatio(SKColor c1, SKColor c2)
    {
        double l1 = GetRelativeLuminance(c1);
        double l2 = GetRelativeLuminance(c2);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    public static SKColor GetBlackOrWhiteContrast(SKColor background) =>
        GetRelativeLuminance(background) > 0.179 ? SKColors.Black : SKColors.White;

    private static SKColor ShiftHue(SKColor color, float degrees)
    {
        color.ToHsl(out float h, out float s, out float l);
        return SKColor.FromHsl((h + degrees + 360f) % 360f, s, l, color.Alpha);
    }

    private static double Linearize(double value) =>
        value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    public static Color GetTintedBackgroundColor(Color? color, float alpha = 0.1f) =>
        color?.MultiplyAlpha(alpha) ?? Colors.Transparent;

    public static async Task<byte[]?> ApplyFilter(string? coverfilePath, FilterType filterType)
    {
        if (string.IsNullOrWhiteSpace(coverfilePath) || !File.Exists(coverfilePath))
            return null;

        try
        {
            var imageData = await File.ReadAllBytesAsync(coverfilePath);
            if (imageData.Length == 0 || filterType == FilterType.None)
                return imageData;

            using var original = SKBitmap.Decode(imageData);
            if (original == null)
                return imageData;

            SKBitmap sourceBitmap = original;
            SKBitmap? downscaled = null;
            bool isHeavyBlur = filterType is FilterType.Blur or FilterType.DarkAcrylic or FilterType.Glassy;

            if (isHeavyBlur && Math.Max(original.Width, original.Height) > 400)
            {
                float scale = 400f / Math.Max(original.Width, original.Height);
                var info = new SKImageInfo(
                    Math.Max(1, (int)(original.Width * scale)),
                    Math.Max(1, (int)(original.Height * scale)));
                downscaled = original.Resize(info, SKSamplingOptions.Default);
                if (downscaled != null)
                    sourceBitmap = downscaled;
            }

            try
            {
                using var surface = SKSurface.Create(new SKImageInfo(sourceBitmap.Width, sourceBitmap.Height));
                using var canvas = surface.Canvas;
                using var paint = new SKPaint { ImageFilter = CreateFilter(filterType) };
                using var srcImage = SKImage.FromBitmap(sourceBitmap);

                canvas.DrawImage(srcImage, 0, 0, paint);
                canvas.Flush();

                using var image = surface.Snapshot();
                using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
                return data?.ToArray() ?? imageData;
            }
            finally
            {
                downscaled?.Dispose();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error applying filter {filterType} to {coverfilePath}: {ex.Message}");
            return null;
        }
    }

    private static SKImageFilter? CreateFilter(FilterType filterType) => filterType switch
    {
        FilterType.Blur => SKImageFilter.CreateBlur(15.0f, 15.0f),

        FilterType.Grayscale => SKImageFilter.CreateColorFilter(SKColorFilter.CreateColorMatrix(
        [
            0.21f, 0.72f, 0.07f, 0, 0,
            0.21f, 0.72f, 0.07f, 0, 0,
            0.21f, 0.72f, 0.07f, 0, 0,
            0,     0,     0,     1, 0
        ])),

        FilterType.Sepia => SKImageFilter.CreateColorFilter(SKColorFilter.CreateColorMatrix(
        [
            0.393f, 0.769f, 0.189f, 0, 0,
            0.349f, 0.686f, 0.168f, 0, 0,
            0.272f, 0.534f, 0.131f, 0, 0,
            0,      0,      0,      1, 0
        ])),

        FilterType.DarkAcrylic => SKImageFilter.CreateCompose(
            SKImageFilter.CreateBlur(25.0f, 25.0f),
            SKImageFilter.CreateColorFilter(SKColorFilter.CreateBlendMode(new SKColor(0, 0, 0, 120), SKBlendMode.SrcOver))),

        FilterType.Glassy => SKImageFilter.CreateCompose(
            SKImageFilter.CreateBlur(20.0f, 20.0f),
            SKImageFilter.CreateColorFilter(SKColorFilter.CreateBlendMode(new SKColor(255, 255, 255, 80), SKBlendMode.SrcOver))),

        FilterType.Mauve => SKImageFilter.CreateColorFilter(
            SKColorFilter.CreateBlendMode(new SKColor(224, 176, 255, 100), SKBlendMode.Modulate)),

        FilterType.Ocean => SKImageFilter.CreateColorFilter(
            SKColorFilter.CreateBlendMode(new SKColor(0, 128, 128, 90), SKBlendMode.Overlay)),

        _ => null
    };
}

public enum FilterType
{
    None,
    Blur,
    Grayscale,
    Sepia,
    DarkAcrylic,
    Glassy,
    Mauve,
    Ocean
}


public static class TimeUtils
{
    /// <summary>
    /// Formats a duration in seconds into a "mm:ss" or "hh:mm:ss" string.
    /// </summary>
    /// <param name="totalSeconds">The duration in seconds.</param>
    /// <returns>A formatted time string.</returns>
    public static string FormatDuration(double totalSeconds)
    {
        if (totalSeconds < 0)
            totalSeconds = 0;
        var timeSpan = TimeSpan.FromSeconds(totalSeconds);

        // If longer than an hour, include the hours. Otherwise, just minutes and seconds.
        return timeSpan.TotalHours >= 1
            ? timeSpan.ToString(@"h\:mm\:ss")
            : timeSpan.ToString(@"m\:ss");
    }

    /// <summary>
    /// Converts a DateTimeOffset into a relative, human-friendly string like "5 minutes ago".
    /// </summary>
    /// <param name="dateTime">The timestamp to format.</param>
    /// <returns>A human-readable relative time string.</returns>
    public static string HumanizeDate(DateTimeOffset dateTime)
    {
        const int SECOND = 1;
        const int MINUTE = 60 * SECOND;
        const int HOUR = 60 * MINUTE;
        const int DAY = 24 * HOUR;
        const int MONTH = 30 * DAY;

        var ts = new TimeSpan(DateTimeOffset.UtcNow.Ticks - dateTime.Ticks);
        double delta = Math.Abs(ts.TotalSeconds);

        if (delta < 1 * MINUTE)
            return ts.Seconds == 1 ? "one second ago" : ts.Seconds + " seconds ago";

        if (delta < 2 * MINUTE)
            return "a minute ago";

        if (delta < 45 * MINUTE)
            return ts.Minutes + " minutes ago";

        if (delta < 90 * MINUTE)
            return "an hour ago";

        if (delta < 24 * HOUR)
            return ts.Hours + " hours ago";

        if (delta < 48 * HOUR)
            return "yesterday";

        if (delta < 30 * DAY)
            return ts.Days + " days ago";

        if (delta < 12 * MONTH)
        {
            int months = Convert.ToInt32(Math.Floor((double)ts.Days / 30));
            return months <= 1 ? "one month ago" : months + " months ago";
        }
        else
        {
            int years = Convert.ToInt32(Math.Floor((double)ts.Days / 365));
            return years <= 1 ? "one year ago" : years + " years ago";
        }
    }

}

