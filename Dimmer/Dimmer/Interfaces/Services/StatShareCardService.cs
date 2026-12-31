using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Text;
using static Dimmer.Charts.Services.GeneralStatsService;

namespace Dimmer.Interfaces.Services;


public enum SpotlightKind { Stat, Song, Album, Artist }

public sealed record SpotlightMetric(string Label, string Value);

public sealed record SpotlightCardPayload(
    SpotlightKind Kind,
    string ScopeTitle,          // e.g. "ALL TIME", "LAST 7 DAYS"
    string Title,               // Song title, Album name, Artist name, or Stat headline
    string Subtitle,            // Artist name, Release year, Genre, etc.
    string HeroLabel,           // e.g. "TOTAL PLAYS", "TIME LISTENED"
    string HeroValue,           // e.g. "142", "9h 45m"
    string HeroSubtext,         // e.g. "Ranked #1 in your library"
    string? ArtworkPath,
    bool IsFavorite,
    IReadOnlyList<SpotlightMetric> Metrics,
    IReadOnlyList<WrappedEntryItem>? Highlights = null, // e.g. Top 3 songs on Album / by Artist
    string? AccentHexOverride = null);

public class StatShareCardService
{
    private static readonly SKSamplingOptions HighQualitySampling =
        new(SKFilterMode.Linear, SKMipmapMode.Linear);

    /// <summary>
    /// Universal 1080x1350 card for individual Stat, Song, Album, or Artist shares.
    /// </summary>
    public static async Task<string> RenderSpotlightCardPngAsync(SpotlightCardPayload data)
    {
        const int width = 1080;
        const int height = 1350;

        string outPath = Path.Combine(
            FileSystem.CacheDirectory,
            $"DimmerSpotlight_{data.Kind}_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss_fff}.png");

        await Task.Run(() =>
        {
            using var surface = SKSurface.Create(new SKImageInfo(width, height));
            var canvas = surface.Canvas;
            canvas.Clear(SKColor.Parse("#0B0B10"));

            SKBitmap? artBmp = (!string.IsNullOrEmpty(data.ArtworkPath) && File.Exists(data.ArtworkPath))
                ? SKBitmap.Decode(data.ArtworkPath)
                : null;

            try
            {
                var theme = artBmp != null ? ImageFilterUtils.ExtractThemeFromBitmap(artBmp) : null;

                SKColor accent = (!string.IsNullOrWhiteSpace(data.AccentHexOverride) && SKColor.TryParse(data.AccentHexOverride, out var parsed))
                    ? parsed
                    : (theme?.Vibrant ?? SKColor.Parse("#6A5ACD"));

                SKColor readableAccent = (!string.IsNullOrWhiteSpace(data.AccentHexOverride))
                    ? accent
                    : (theme?.AccentText ?? SKColor.Parse("#A29BFE"));

                SKColor darkTint = theme?.DarkBackground ?? SKColor.Parse("#141420");

                using var boldFace = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Bold);
                using var regularFace = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Normal);

                // 1. Color-graded Ambient Background
                using (var bgPaint = new SKPaint())
                {
                    bgPaint.Shader = SKShader.CreateLinearGradient(
                        new SKPoint(0, 0),
                        new SKPoint(width, height),
                        [accent.WithAlpha(135), darkTint, SKColor.Parse("#09090E")],
                        [0f, 0.45f, 1f],
                        SKShaderTileMode.Clamp);
                    canvas.DrawRect(0, 0, width, height, bgPaint);
                }

                // 2. Glass Card Frame
                var cardRect = new SKRoundRect(new SKRect(52, 52, width - 52, height - 52), 42);
                using (var cardFill = new SKPaint { Color = SKColor.Parse("#CC13131D"), IsAntialias = true })
                    canvas.DrawRoundRect(cardRect, cardFill);

                using (var cardStroke = new SKPaint
                {
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 2.5f,
                    Color = accent.WithAlpha(130),
                    IsAntialias = true
                })
                    canvas.DrawRoundRect(cardRect, cardStroke);

                // 3. Kicker + Scope Pill
                string kindTag = data.Kind switch
                {
                    SpotlightKind.Song => "TRACK SPOTLIGHT",
                    SpotlightKind.Album => "ALBUM SPOTLIGHT",
                    SpotlightKind.Artist => "ARTIST SPOTLIGHT",
                    _ => "LISTENING STAT"
                };
                string kicker = string.IsNullOrWhiteSpace(data.ScopeTitle)
                    ? kindTag
                    : $"{kindTag} • {data.ScopeTitle.ToUpperInvariant()}";

                using (var kickerFont = new SKFont { Typeface = boldFace, Size = 26 })
                using (var kickerPaint = new SKPaint { Color = readableAccent, IsAntialias = true })
                    canvas.DrawText(kicker, 100, 126, SKTextAlign.Left, kickerFont, kickerPaint);

                // 4. Artwork + Glow + Word-Wrapped Title & Subtitle
                float artY = 166;
                float artSize = 250;
                float textX = artBmp != null ? (100 + artSize + 36) : 100;
                float textMaxW = (width - 100) - textX;

                if (artBmp != null)
                {
                    var artRect = new SKRect(100, artY, 100 + artSize, artY + artSize);
                    // Soft ambient glow behind artwork
                    using (var glowPaint = new SKPaint
                    {
                        Color = accent.WithAlpha(110),
                        MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 24f),
                        IsAntialias = true
                    })
                        canvas.DrawRoundRect(new SKRoundRect(artRect, 30), glowPaint);

                    canvas.Save();
                    canvas.ClipRoundRect(new SKRoundRect(artRect, 30), antialias: true);
                    DrawImageAspectFill(canvas, artBmp, artRect);
                    canvas.Restore();
                }

                using var titleFont = new SKFont { Typeface = boldFace, Size = 44 };
                using var whitePaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
                using var subFont = new SKFont { Typeface = regularFace, Size = 29 };
                using var mutedPaint = new SKPaint { Color = SKColor.Parse("#B4B4CA"), IsAntialias = true };
                using var heartPaint = new SKPaint { Color = SKColor.Parse("#FF4D79"), IsAntialias = true };

                float titleStartX = textX;
                if (data.IsFavorite)
                {
                    DrawVectorHeart(canvas, titleStartX, artY + 34, 34, heartPaint);
                    titleStartX += 44;
                }

                float afterTitleY = DrawWrappedText(
                    canvas, data.Title, titleStartX, artY + 66, (width - 100) - titleStartX,
                    titleFont, whitePaint, maxLines: 3);

                float afterSubY = DrawWrappedText(
                    canvas, data.Subtitle, textX, afterTitleY + 8, textMaxW,
                    subFont, mutedPaint, maxLines: 2);

                // 5. Hero Stat Block
                float heroY = Math.Max(artY + artSize + 56, afterSubY + 46);
                using (var lblFont = new SKFont { Typeface = boldFace, Size = 28 })
                using (var lblPaint = new SKPaint { Color = readableAccent, IsAntialias = true })
                using (var heroFont = new SKFont { Typeface = boldFace, Size = data.HeroValue.Length > 10 ? 82f : 112f })
                using (var descFont = new SKFont { Typeface = regularFace, Size = 28 })
                {
                    canvas.DrawText(data.HeroLabel.ToUpperInvariant(), 100, heroY, SKTextAlign.Left, lblFont, lblPaint);
                    float afterHeroY = DrawWrappedText(canvas, data.HeroValue, 100, heroY + 105, width - 200, heroFont, whitePaint, maxLines: 1);
                    heroY = DrawWrappedText(canvas, data.HeroSubtext, 100, afterHeroY + 8, width - 200, descFont, mutedPaint, maxLines: 2);
                }

                // 6. Metrics Grid (2x2) + Optional Mini Highlights (great for Album/Artist top tracks)
                float bottomReserved = 155;
                float sectionTop = heroY + 24;
                bool hasHighlights = data.Highlights is { Count: > 0 };
                int metricCount = Math.Min(hasHighlights ? 2 : 4, data.Metrics.Count);

                float chipW = (width - 200 - 24) / 2f;
                float chipH = 128;

                using (var chipBg = new SKPaint { Color = SKColor.Parse("#1F1F30"), IsAntialias = true })
                using (var chipLblFont = new SKFont { Typeface = regularFace, Size = 23 })
                using (var chipValFont = new SKFont { Typeface = boldFace, Size = 32 })
                {
                    for (int i = 0; i < metricCount; i++)
                    {
                        int col = i % 2;
                        int row = i / 2;
                        float cx = 100 + col * (chipW + 24);
                        float cy = sectionTop + row * (chipH + 20);

                        canvas.DrawRoundRect(new SKRoundRect(new SKRect(cx, cy, cx + chipW, cy + chipH), 22), chipBg);
                        DrawWrappedText(canvas, data.Metrics[i].Label, cx + 22, cy + 44, chipW - 44, chipLblFont, mutedPaint, maxLines: 1);
                        DrawWrappedText(canvas, data.Metrics[i].Value, cx + 22, cy + 94, chipW - 44, chipValFont, whitePaint, maxLines: 1);
                    }
                }

                if (hasHighlights)
                {
                    int metricRows = metricCount > 0 ? (int)Math.Ceiling(metricCount / 2.0) : 0;
                    float listY = sectionTop + metricRows * (chipH + 20) + 18;
                    float maxListY = height - bottomReserved;

                    using var hdrFont = new SKFont { Typeface = boldFace, Size = 24 };
                    using var hdrPaint = new SKPaint { Color = readableAccent, IsAntialias = true };
                    using var rowFont = new SKFont { Typeface = boldFace, Size = 25 };

                    canvas.DrawText("TOP HIGHLIGHTS", 100, listY + 24, SKTextAlign.Left, hdrFont, hdrPaint);
                    listY += 56;

                    foreach (var h in data.Highlights!.Take(3))
                    {
                        if (listY + 34 > maxListY) break;
                        string right = h.RightValueText ?? $"{h.PlayCount} plays";
                        float rightW = subFont.MeasureText(right) + 16;
                        canvas.DrawText(right, width - 100, listY, SKTextAlign.Right, subFont, mutedPaint);
                        DrawWrappedText(canvas, $"{h.Rank}. {h.Name}", 100, listY, (width - 200) - rightW, rowFont, whitePaint, maxLines: 1);
                        listY += 44;
                    }
                }

                // 7. Branded Footer
                using (var divPaint = new SKPaint { Color = SKColor.Parse("#2A2A3D"), StrokeWidth = 2 })
                    canvas.DrawLine(100, height - 140, width - 100, height - 140, divPaint);

                using (var brandFont = new SKFont { Typeface = boldFace, Size = 32 })
                using (var brandPaint = new SKPaint { Color = readableAccent, IsAntialias = true })
                using (var dateFont = new SKFont { Typeface = regularFace, Size = 24 })
                    canvas.DrawText("DIMMER", 100, height - 86, SKTextAlign.Left, brandFont, brandPaint);

                using (var dateFont2 = new SKFont { Typeface = regularFace, Size = 24 })
                    canvas.DrawText(DateTime.Now.ToString("MMM d, yyyy"), width - 100, height - 86, SKTextAlign.Right, dateFont2, mutedPaint);

                using var image = surface.Snapshot();
                using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
                using var fs = File.Create(outPath);
                encoded.SaveTo(fs);
            }
            finally
            {
                artBmp?.Dispose();
            }
        });

        return outPath;
    }

    // Keeps backward compatibility with your existing ShareableStatCardData calls
    public static Task<string> RenderStatCardPngAsync(ShareableStatCardData data) =>
        RenderSpotlightCardPngAsync(new SpotlightCardPayload(
            Kind: SpotlightKind.Stat,
            ScopeTitle: data.Kicker,
            Title: data.SubjectTitle,
            Subtitle: data.SubjectSubtitle,
            HeroLabel: data.Headline,
            HeroValue: data.HeroValue,
            HeroSubtext: data.Subtitle,
            ArtworkPath: data.ArtworkPath,
            IsFavorite: false,
            Metrics: data.Chips.Select(c => new SpotlightMetric(c.Label, c.Value)).ToList(),
            AccentHexOverride: data.AccentHex));

    /// <summary>
    /// Constraint-aware 1080x1920 Wrapped Story PNG with artwork color grading,
    /// word wrapping, adaptive density, and optional list thumbnails.
    /// </summary>
    public static async Task<string> RenderWrappedCardPngAsync(
        WrappedCardPayload payload,
        string? accentHex = null)
    {
        const int width = 1080;
        const int height = 1920;

        string outPath = Path.Combine(
            FileSystem.CacheDirectory,
            $"DimmerWrapped_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss_fff}.png");

        await Task.Run(() =>
        {
            using var surface = SKSurface.Create(new SKImageInfo(width, height));
            var canvas = surface.Canvas;
            canvas.Clear(SKColor.Parse("#0B0B10"));

            SKBitmap? heroBmp = (!string.IsNullOrEmpty(payload.HeroArtworkPath) && File.Exists(payload.HeroArtworkPath))
                ? SKBitmap.Decode(payload.HeroArtworkPath)
                : null;

            try
            {
                var theme = heroBmp != null ? ImageFilterUtils.ExtractThemeFromBitmap(heroBmp) : null;

                SKColor accent = (!string.IsNullOrWhiteSpace(accentHex) && SKColor.TryParse(accentHex, out var parsed))
                    ? parsed
                    : (theme?.Vibrant ?? SKColor.Parse("#6A5ACD"));

                SKColor readableAccent = (!string.IsNullOrWhiteSpace(accentHex))
                    ? accent
                    : (theme?.AccentText ?? SKColor.Parse("#A29BFE"));

                SKColor darkTint = theme?.DarkBackground ?? SKColor.Parse("#141420");

                using var boldFace = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Bold);
                using var regularFace = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Normal);

                // 1. Color-Graded Ambient Gradient
                using (var bgPaint = new SKPaint())
                {
                    bgPaint.Shader = SKShader.CreateLinearGradient(
                        new SKPoint(0, 0),
                        new SKPoint(width, height),
                        [accent.WithAlpha(140), darkTint, SKColor.Parse("#08080C")],
                        [0f, 0.42f, 1f],
                        SKShaderTileMode.Clamp);
                    canvas.DrawRect(0, 0, width, height, bgPaint);
                }

                // 2. Hero Banner
                float y = 72;
                float heroTextX = heroBmp != null ? 388f : 72f;
                float heroMaxW = (width - 72f) - heroTextX;

                if (heroBmp != null)
                {
                    var artRect = new SKRect(72, y, 352, y + 280);
                    using (var glowPaint = new SKPaint
                    {
                        Color = accent.WithAlpha(105),
                        MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 24f),
                        IsAntialias = true
                    })
                        canvas.DrawRoundRect(new SKRoundRect(artRect, 32), glowPaint);

                    canvas.Save();
                    canvas.ClipRoundRect(new SKRoundRect(artRect, 32), antialias: true);
                    DrawImageAspectFill(canvas, heroBmp, artRect);
                    canvas.Restore();
                }

                using var kickerFont = new SKFont { Typeface = boldFace, Size = 25 };
                using var kickerPaint = new SKPaint { Color = readableAccent, IsAntialias = true };
                using var titleFont = new SKFont { Typeface = boldFace, Size = 42 };
                using var whitePaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
                using var subFont = new SKFont { Typeface = regularFace, Size = 28 };
                using var mutedPaint = new SKPaint { Color = SKColor.Parse("#B4B4CA"), IsAntialias = true };
                using var heartPaint = new SKPaint { Color = SKColor.Parse("#FF4D79"), IsAntialias = true };

                string scopeLabel = string.IsNullOrWhiteSpace(payload.ScopeTitle)
                    ? payload.Options.Filter.ToString().ToUpperInvariant()
                    : payload.ScopeTitle.ToUpperInvariant();

                canvas.DrawText($"DIMMER WRAPPED • {scopeLabel}", heroTextX, y + 40, SKTextAlign.Left, kickerFont, kickerPaint);

                float titleStartX = heroTextX;
                if (payload.Options.IncludeIsFavorite && payload.HeroSongIsFavorite)
                {
                    DrawVectorHeart(canvas, titleStartX, y + 64, 32, heartPaint);
                    titleStartX += 42;
                }

                float afterTitleY = DrawWrappedText(
                    canvas,
                    payload.HeroSongTitle,
                    titleStartX,
                    y + 96,
                    (width - 72f) - titleStartX,
                    titleFont,
                    whitePaint,
                    maxLines: 2);

                float afterArtistY = DrawWrappedText(
                    canvas,
                    payload.HeroSongArtist,
                    heroTextX,
                    afterTitleY + 6,
                    heroMaxW,
                    subFont,
                    mutedPaint,
                    maxLines: 2);

                string summary = payload.Options.IncludePlayCount
                    ? $"{payload.TotalTimeText} • {payload.TotalPlays:N0} plays"
                    : payload.TotalTimeText;

                canvas.DrawText(summary, heroTextX, afterArtistY + 18, SKTextAlign.Left, subFont, kickerPaint);

                // Ensure panels never collide with wrapped hero text
                y = Math.Max(y + 320, afterArtistY + 56);

                // 3. Gather Sections
                var sections = new List<WrappedSection>();
                if (payload.CustomSections is { Count: > 0 })
                {
                    sections.AddRange(payload.CustomSections);
                }
                else
                {
                    if (payload.Options.IncludeSongs && payload.TopSongs.Count > 0)
                        sections.Add(new WrappedSection($"TOP {payload.TopSongs.Count} SONGS", payload.TopSongs));
                    if (payload.Options.IncludeArtists && payload.TopArtists.Count > 0)
                        sections.Add(new WrappedSection($"TOP {payload.TopArtists.Count} ARTISTS", payload.TopArtists));
                    if (payload.Options.IncludeAlbums && payload.TopAlbums.Count > 0)
                        sections.Add(new WrappedSection($"TOP {payload.TopAlbums.Count} ALBUMS", payload.TopAlbums));
                    if (payload.Options.IncludeGenres && payload.TopGenres.Count > 0)
                        sections.Add(new WrappedSection($"TOP {payload.TopGenres.Count} GENRES", payload.TopGenres));
                }

                using var panelPaint = new SKPaint { Color = SKColor.Parse("#A8141422"), IsAntialias = true };
                using var panelStroke = new SKPaint
                {
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 1.5f,
                    Color = accent.WithAlpha(65),
                    IsAntialias = true
                };

                if (sections.Count == 0)
                {
                    var emptyRect = new SKRoundRect(new SKRect(72, y, width - 72, height - 140), 28);
                    canvas.DrawRoundRect(emptyRect, panelPaint);
                    canvas.DrawRoundRect(emptyRect, panelStroke);
                    canvas.DrawText(
                        $"No listening history recorded for {scopeLabel}.",
                        width / 2f,
                        (y + height - 140) / 2f,
                        SKTextAlign.Center,
                        subFont,
                        mutedPaint);
                }
                else
                {
                    float panelGap = 24;
                    float availableH = (height - 126) - y;
                    int rowsNeeded = sections.Count > 2 ? 2 : 1;
                    int colsPerRow = sections.Count == 1 ? 1 : 2;
                    float panelH = (availableH - (rowsNeeded - 1) * panelGap) / rowsNeeded;
                    float panelW = colsPerRow == 1 ? (width - 144) : (width - 144 - panelGap) / 2f;

                    // Adaptive density based on item count & panel height
                    int maxItemsInAnySection = sections.Max(sec => sec.Items.Count);
                    float fontSize = maxItemsInAnySection <= 6 ? 26f : (maxItemsInAnySection <= 10 ? 22.5f : 19.5f);
                    bool drawThumbnails = maxItemsInAnySection <= 6 && panelH >= 480f;
                    float thumbSize = 40f;

                    using var secHdrFont = new SKFont { Typeface = boldFace, Size = 23 };
                    using var rowFont = new SKFont { Typeface = boldFace, Size = fontSize };
                    using var countFont = new SKFont { Typeface = regularFace, Size = fontSize - 2f };
                    using var goldPaint = new SKPaint { Color = SKColor.Parse("#FFD166"), IsAntialias = true };

                    for (int s = 0; s < sections.Count; s++)
                    {
                        int col = colsPerRow == 1 ? 0 : (s % 2);
                        int row = colsPerRow == 1 ? 0 : (s / 2);
                        float px = 72 + col * (panelW + panelGap);
                        float py = y + row * (panelH + panelGap);

                        var rect = new SKRoundRect(new SKRect(px, py, px + panelW, py + panelH), 26);
                        canvas.DrawRoundRect(rect, panelPaint);
                        canvas.DrawRoundRect(rect, panelStroke);

                        canvas.DrawText(sections[s].Header, px + 24, py + 44, SKTextAlign.Left, secHdrFont, kickerPaint);

                        var items = sections[s].Items;
                        float currentY = py + 84;
                        float panelBottom = py + panelH - 18;
                        float lineHeight = rowFont.Size * 1.24f;
                        float itemSpacing = maxItemsInAnySection <= 6 ? 14f : 8f;

                        foreach (var item in items)
                        {
                            if (currentY + lineHeight > panelBottom)
                                break;

                            float rowTextX = px + 24;

                            // Optional mini artwork thumbnail for Top <= 6
                            if (drawThumbnails && !string.IsNullOrEmpty(item.ImagePath) && File.Exists(item.ImagePath))
                            {
                                using var thumbBmp = SKBitmap.Decode(item.ImagePath);
                                if (thumbBmp != null)
                                {
                                    var tRect = new SKRect(rowTextX, currentY - 26, rowTextX + thumbSize, currentY - 26 + thumbSize);
                                    canvas.Save();
                                    canvas.ClipRoundRect(new SKRoundRect(tRect, 8), antialias: true);
                                    DrawImageAspectFill(canvas, thumbBmp, tRect);
                                    canvas.Restore();
                                    rowTextX += thumbSize + 12;
                                }
                            }

                            string rankPrefix = $"{item.Rank}. ";
                            var rankPaint = item.Rank == 1 ? goldPaint : whitePaint;
                            canvas.DrawText(rankPrefix, rowTextX, currentY, SKTextAlign.Left, rowFont, rankPaint);
                            rowTextX += rowFont.MeasureText(rankPrefix);

                            bool showHeart = payload.Options.IncludeIsFavorite && item.IsFavorite;
                            if (showHeart)
                            {
                                DrawVectorHeart(canvas, rowTextX, currentY - fontSize + 4, fontSize * 0.78f, heartPaint);
                                rowTextX += fontSize * 0.95f;
                            }

                            string? rightText = item.RightValueText
                                ?? (payload.Options.IncludePlayCount ? $"{item.PlayCount}" : null);

                            bool drawRight = !string.IsNullOrEmpty(rightText) &&
                                             (payload.Options.IncludePlayCount || sections[s].ForceShowRightText);

                            float rightReserve = drawRight ? countFont.MeasureText(rightText!) + 16f : 0f;
                            if (drawRight)
                                canvas.DrawText(rightText!, px + panelW - 24, currentY, SKTextAlign.Right, countFont, mutedPaint);

                            float nameMaxW = (px + panelW - 24 - rightReserve) - rowTextX;
                            var lines = WrapText(item.Name, rowFont, nameMaxW, maxLines: 2);

                            int linesToDraw = (lines.Count > 1 && currentY + lines.Count * lineHeight <= panelBottom)
                                ? lines.Count
                                : 1;

                            for (int li = 0; li < linesToDraw; li++)
                                canvas.DrawText(lines[li], rowTextX, currentY + li * lineHeight, SKTextAlign.Left, rowFont, whitePaint);

                            float blockAdvance = Math.Max(linesToDraw * lineHeight, drawThumbnails ? thumbSize * 0.75f : 0f);
                            currentY += blockAdvance + itemSpacing;
                        }
                    }
                }

                // 4. Footer
                using var footerFont = new SKFont { Typeface = boldFace, Size = 30 };
                canvas.DrawText("DIMMER by YBTopaz8", 72, height - 62, SKTextAlign.Left, footerFont, kickerPaint);
                canvas.DrawText(DateTime.Now.ToString("MMM d, yyyy"), width - 72, height - 62, SKTextAlign.Right, subFont, mutedPaint);

                using var image = surface.Snapshot();
                using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
                using var fs = File.Create(outPath);
                encoded.SaveTo(fs);
            }
            finally
            {
                heroBmp?.Dispose();
            }
        });

        return outPath;
    }

    private static void DrawImageAspectFill(SKCanvas canvas, SKBitmap bitmap, SKRect destRect)
    {
        using var image = SKImage.FromBitmap(bitmap);
        float srcRatio = (float)bitmap.Width / bitmap.Height;
        float dstRatio = destRect.Width / destRect.Height;

        SKRect srcRect;
        if (srcRatio > dstRatio)
        {
            float newWidth = bitmap.Height * dstRatio;
            float left = (bitmap.Width - newWidth) / 2f;
            srcRect = new SKRect(left, 0, left + newWidth, bitmap.Height);
        }
        else
        {
            float newHeight = bitmap.Width / dstRatio;
            float top = (bitmap.Height - newHeight) / 2f;
            srcRect = new SKRect(0, top, bitmap.Width, top + newHeight);
        }

        canvas.DrawImage(image, srcRect, destRect, HighQualitySampling);
    }

    private static float DrawWrappedText(
        SKCanvas canvas,
        string? text,
        float x,
        float baselineY,
        float maxWidth,
        SKFont font,
        SKPaint paint,
        int maxLines = 2)
    {
        var lines = WrapText(text, font, maxWidth, maxLines);
        float lineHeight = font.Size * 1.25f;

        for (int i = 0; i < lines.Count; i++)
            canvas.DrawText(lines[i], x, baselineY + i * lineHeight, SKTextAlign.Left, font, paint);

        return baselineY + Math.Max(1, lines.Count) * lineHeight;
    }

    private static List<string> WrapText(string? text, SKFont font, float maxWidth, int maxLines = 2)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text) || maxWidth <= 10)
            return result;

        var words = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var currentLine = string.Empty;

        foreach (var word in words)
        {
            string candidate = string.IsNullOrEmpty(currentLine) ? word : $"{currentLine} {word}";
            if (font.MeasureText(candidate) <= maxWidth)
            {
                currentLine = candidate;
                continue;
            }

            if (!string.IsNullOrEmpty(currentLine))
            {
                result.Add(currentLine);
                currentLine = string.Empty;
                if (result.Count == maxLines) break;
            }

            if (font.MeasureText(word) > maxWidth)
            {
                string chunk = string.Empty;
                foreach (char c in word)
                {
                    if (font.MeasureText(chunk + c) > maxWidth && chunk.Length > 0)
                    {
                        result.Add(chunk);
                        chunk = c.ToString();
                        if (result.Count == maxLines) break;
                    }
                    else
                    {
                        chunk += c;
                    }
                }
                if (result.Count < maxLines) currentLine = chunk;
            }
            else
            {
                currentLine = word;
            }
        }

        if (!string.IsNullOrEmpty(currentLine) && result.Count < maxLines)
            result.Add(currentLine);

        bool overflowed = result.Count == maxLines &&
                          string.Join(' ', result).Length < text.Trim().Length;
        if (overflowed && result.Count > 0)
        {
            string last = result[^1];
            while (last.Length > 1 && font.MeasureText(last + "…") > maxWidth)
                last = last[..^1];
            result[^1] = last.TrimEnd() + "…";
        }

        return result;
    }

    private static void DrawVectorHeart(SKCanvas canvas, float left, float top, float size, SKPaint paint)
    {
        using var builder = new SKPathBuilder();
        float x = left, y = top, w = size, h = size;

        builder.MoveTo(x + w * 0.5f, y + h * 0.90f);
        builder.CubicTo(x + w * 0.10f, y + h * 0.62f, x, y + h * 0.30f, x + w * 0.25f, y + h * 0.15f);
        builder.CubicTo(x + w * 0.40f, y + h * 0.06f, x + w * 0.50f, y + h * 0.20f, x + w * 0.50f, y + h * 0.28f);
        builder.CubicTo(x + w * 0.50f, y + h * 0.20f, x + w * 0.60f, y + h * 0.06f, x + w * 0.75f, y + h * 0.15f);
        builder.CubicTo(x + w, y + h * 0.30f, x + w * 0.90f, y + h * 0.62f, x + w * 0.50f, y + h * 0.90f);
        builder.Close();

        using var path = builder.Detach();
        canvas.DrawPath(path, paint);
    }
}