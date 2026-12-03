using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Text;
using static Dimmer.Charts.Services.GeneralStatsService;

namespace Dimmer.Interfaces.Services;


public class StatShareCardService
{
    public static async Task<string> RenderStatCardPngAsync(ShareableStatCardData data)
    {
        const int width = 1080;
        const int height = 1350;

        string outPath = Path.Combine(
            FileSystem.CacheDirectory,
            $"DimmerStat_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss_fff}.png");

        await Task.Run(() =>
        {
            using var surface = SKSurface.Create(new SKImageInfo(width, height));
            var canvas = surface.Canvas;
            canvas.Clear(SKColor.Parse("#0E0E14"));

            SKColor accent = SKColor.TryParse(data.AccentHex, out var parsed)
                ? parsed
                : SKColor.Parse("#6A5ACD");

            using var boldFace = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Bold);
            using var regularFace = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Normal);

            // 1. Ambient Gradient Background
            using (var bgPaint = new SKPaint())
            {
                bgPaint.Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0),
                    new SKPoint(width, height),
                    new[] { accent.WithAlpha(115), SKColor.Parse("#14141E"), SKColor.Parse("#0B0B10") },
                    new[] { 0f, 0.45f, 1f },
                    SKShaderTileMode.Clamp);
                canvas.DrawRect(0, 0, width, height, bgPaint);
            }

            // 2. Outer Card Frame
            var cardRect = new SKRoundRect(new SKRect(56, 56, width - 56, height - 56), 44);
            using (var cardFill = new SKPaint { Color = SKColor.Parse("#CC161622"), IsAntialias = true })
                canvas.DrawRoundRect(cardRect, cardFill);

            using (var cardStroke = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 2,
                Color = accent.WithAlpha(120),
                IsAntialias = true
            })
                canvas.DrawRoundRect(cardRect, cardStroke);

            // 3. Kicker Tag
            using (var kickerFont = new SKFont { Typeface = boldFace, Size = 28 })
            using (var kickerPaint = new SKPaint { Color = accent, IsAntialias = true })
            {
                canvas.DrawText(data.Kicker.ToUpperInvariant(), 104, 132, SKTextAlign.Left, kickerFont, kickerPaint);
            }

            // 4. Artwork + Subject Title/Subtitle
            float artY = 175;
            if (!string.IsNullOrEmpty(data.ArtworkPath) && File.Exists(data.ArtworkPath))
            {
                using var bitmap = SKBitmap.Decode(data.ArtworkPath);
                if (bitmap != null)
                {
                    var artRect = new SKRoundRect(new SKRect(104, artY, 344, artY + 240), 28);
                    canvas.Save();
                    canvas.ClipRoundRect(artRect, antialias: true);
                    
                    canvas.DrawBitmap(bitmap, new SKRect(104, artY, 344, artY + 240));
                    canvas.Restore();
                }
            }

            using (var subjectFont = new SKFont { Typeface = boldFace, Size = 44 })
            using (var subjectPaint = new SKPaint { Color = SKColors.White, IsAntialias = true })
            using (var subFont = new SKFont { Typeface = regularFace, Size = 30 })
            using (var subPaint = new SKPaint { Color = SKColor.Parse("#B0B0C4"), IsAntialias = true })
            {
                canvas.DrawText(Truncate(data.SubjectTitle, 22), 380, artY + 100, SKTextAlign.Left, subjectFont, subjectPaint);
                canvas.DrawText(Truncate(data.SubjectSubtitle, 30), 380, artY + 150, SKTextAlign.Left, subFont, subPaint);
            }

            // 5. Hero Stat Centerpiece
            using (var headlineFont = new SKFont { Typeface = boldFace, Size = 38 })
            using (var headlinePaint = new SKPaint { Color = SKColor.Parse("#C8C8DA"), IsAntialias = true })
            using (var heroFont = new SKFont { Typeface = boldFace, Size = data.HeroValue.Length > 10 ? 86f : 128f })
            using (var heroPaint = new SKPaint { Color = SKColors.White, IsAntialias = true })
            using (var descFont = new SKFont { Typeface = regularFace, Size = 32 })
            using (var descPaint = new SKPaint { Color = SKColor.Parse("#9A9AB2"), IsAntialias = true })
            {
                canvas.DrawText(data.Headline, 104, 520, SKTextAlign.Left, headlineFont, headlinePaint);
                canvas.DrawText(Truncate(data.HeroValue, 16), 104, 655, SKTextAlign.Left, heroFont, heroPaint);
                canvas.DrawText(Truncate(data.Subtitle, 48), 104, 725, SKTextAlign.Left, descFont, descPaint);
            }

            // 6. Supporting Stat Pills (up to 4)
            float chipY = 810;
            float chipW = 420;
            float chipH = 140;
            using (var chipBg = new SKPaint { Color = SKColor.Parse("#222234"), IsAntialias = true })
            using (var chipLblFont = new SKFont { Typeface = regularFace, Size = 24 })
            using (var chipLblPaint = new SKPaint { Color = SKColor.Parse("#9A9AB2"), IsAntialias = true })
            using (var chipValFont = new SKFont { Typeface = boldFace, Size = 36 })
            using (var chipValPaint = new SKPaint { Color = SKColors.White, IsAntialias = true })
            {
                for (int i = 0; i < Math.Min(4, data.Chips.Count); i++)
                {
                    int col = i % 2;
                    int row = i / 2;
                    float x = 104 + col * (chipW + 32);
                    float y = chipY + row * (chipH + 24);

                    var chipRect = new SKRoundRect(new SKRect(x, y, x + chipW, y + chipH), 22);
                    canvas.DrawRoundRect(chipRect, chipBg);

                    canvas.DrawText(Truncate(data.Chips[i].Label, 24), x + 24, y + 52, SKTextAlign.Left, chipLblFont, chipLblPaint);
                    canvas.DrawText(Truncate(data.Chips[i].Value, 18), x + 24, y + 104, SKTextAlign.Left, chipValFont, chipValPaint);
                }
            }

            // 7. Branded Footer
            using (var divPaint = new SKPaint { Color = SKColor.Parse("#2C2C40"), StrokeWidth = 2 })
                canvas.DrawLine(104, height - 165, width - 104, height - 165, divPaint);

            using (var brandFont = new SKFont { Typeface = boldFace, Size = 34 })
            using (var brandPaint = new SKPaint { Color = accent, IsAntialias = true })
            using (var dateFont = new SKFont { Typeface = regularFace, Size = 26 })
            using (var datePaint = new SKPaint { Color = SKColor.Parse("#7E7E98"), IsAntialias = true })
            {
                canvas.DrawText("DIMMER", 104, height - 105, SKTextAlign.Left, brandFont, brandPaint);
                canvas.DrawText(DateTime.Now.ToString("MMM d, yyyy"), width - 104, height - 105, SKTextAlign.Right, dateFont, datePaint);
            }

            using var image = surface.Snapshot();
            using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
            using var fs = File.Create(outPath);
            encoded.SaveTo(fs);
        });

        return outPath;
    }
    public static async Task<string> RenderWrappedCardPngAsync(
    WrappedCardPayload payload,
    string accentHex = "#6A5ACD")
    {
        const int width = 1080;
        const int height = 1920; // 9:16 Story format fits Top X lists cleanly

        string outPath = Path.Combine(
            FileSystem.CacheDirectory,
            $"DimmerWrapped_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss_fff}.png");

        await Task.Run(() =>
        {
            using var surface = SKSurface.Create(new SKImageInfo(width, height));
            var canvas = surface.Canvas;
            canvas.Clear(SKColor.Parse("#0B0B10"));

            SKColor accent = SKColor.TryParse(accentHex, out var parsed)
                ? parsed
                : SKColor.Parse("#6A5ACD");

            using var boldFace = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Bold);
            using var regularFace = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Normal);

            // 1. Background gradient
            using (var bgPaint = new SKPaint())
            {
                bgPaint.Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0),
                    new SKPoint(width, height),
                    new[] { accent.WithAlpha(130), SKColor.Parse("#141420"), SKColor.Parse("#09090D") },
                    new[] { 0f, 0.4f, 1f },
                    SKShaderTileMode.Clamp);
                canvas.DrawRect(0, 0, width, height, bgPaint);
            }

            // 2. Top Hero Cover Banner (Song Y)
            float y = 70;
            if (!string.IsNullOrEmpty(payload.HeroArtworkPath) && File.Exists(payload.HeroArtworkPath))
            {
                using var heroBmp = SKBitmap.Decode(payload.HeroArtworkPath);
                if (heroBmp != null)
                {
                    var artRect = new SKRoundRect(new SKRect(72, y, 352, y + 280), 32);
                    canvas.Save();
                    canvas.ClipRoundRect(artRect, antialias: true);
                    canvas.DrawBitmap(heroBmp, new SKRect(72, y, 352, y + 280));
                    canvas.Restore();
                }
            }

            using var kickerFont = new SKFont { Typeface = boldFace, Size = 26 };
            using var kickerPaint = new SKPaint { Color = accent, IsAntialias = true };
            using var titleFont = new SKFont { Typeface = boldFace, Size = 46 };
            using var whitePaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
            using var subFont = new SKFont { Typeface = regularFace, Size = 30 };
            using var mutedPaint = new SKPaint { Color = SKColor.Parse("#B4B4CA"), IsAntialias = true };
            using var heartPaint = new SKPaint { Color = SKColor.Parse("#FF4D79"), IsAntialias = true };

            canvas.DrawText($"DIMMER WRAPPED • {payload.ScopeTitle}", 388, y + 48, SKTextAlign.Left, kickerFont, kickerPaint);

            float titleX = 388;
            int titleMaxChars = 20;
            if (payload.Options.IncludeIsFavorite && payload.HeroSongIsFavorite)
            {
                DrawVectorHeart(canvas, titleX, y + 83, 34, heartPaint);
                titleX += 44;
                titleMaxChars = 18;
            }
            canvas.DrawText(Truncate(payload.HeroSongTitle, titleMaxChars), titleX, y + 115, SKTextAlign.Left, titleFont, whitePaint);

            canvas.DrawText(Truncate(payload.HeroSongArtist, 28), 388, y + 165, SKTextAlign.Left, subFont, mutedPaint);

            string summary = payload.Options.IncludePlayCount
                ? $"{payload.TotalTimeText} • {payload.TotalPlays} plays"
                : payload.TotalTimeText;
            canvas.DrawText(summary, 388, y + 230, SKTextAlign.Left, subFont, kickerPaint);

            y += 330;

        // 3. Gather enabled columns (up to 4 sections in a 2x2 grid)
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
            using var secHdrFont = new SKFont { Typeface = boldFace, Size = 24 };
            using var rowFont = new SKFont { Typeface = boldFace, Size = 24 };
            using var countFont = new SKFont { Typeface = regularFace, Size = 21 };
            using var panelPaint = new SKPaint { Color = SKColor.Parse("#AA161624"), IsAntialias = true };

            float panelGap = 24;
            float availableH = (height - 140) - y;
            int rowsNeeded = sections.Count > 2 ? 2 : 1;
            int colsPerRow = sections.Count == 1 ? 1 : 2;
            float panelH = (availableH - (rowsNeeded - 1) * panelGap) / rowsNeeded;
            float panelW = colsPerRow == 1 ? (width - 144) : (width - 144 - panelGap) / 2f;

            for (int s = 0; s < sections.Count; s++)
            {
                int col = colsPerRow == 1 ? 0 : (s % 2);
                int row = colsPerRow == 1 ? 0 : (s / 2);
                float px = 72 + col * (panelW + panelGap);
                float py = y + row * (panelH + panelGap);

                var rect = new SKRoundRect(new SKRect(px, py, px + panelW, py + panelH), 26);
                canvas.DrawRoundRect(rect, panelPaint);

                canvas.DrawText(sections[s].Header, px + 24, py + 44, SKTextAlign.Left, secHdrFont, kickerPaint);

                var items = sections[s].Items;
                float listTop = py + 78;
                float rowStep = Math.Min(56f, (panelH - 96) / Math.Max(1, items.Count));

                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    float ry = listTop + i * rowStep;

                    float rowTextX = px + 24;
                    string rankPrefix = $"{item.Rank}. ";
                    canvas.DrawText(rankPrefix, rowTextX, ry + 22, SKTextAlign.Left, rowFont, whitePaint);
                    rowTextX += rowFont.MeasureText(rankPrefix);

                    // Vector heart for favorite rows (replaces "♥ ")
                    bool showHeart = payload.Options.IncludeIsFavorite && item.IsFavorite;
                    if (showHeart)
                    {
                        DrawVectorHeart(canvas, rowTextX, ry + 4, 18, heartPaint);
                        rowTextX += 24;
                    }

                    int maxChars = colsPerRow == 1 ? (showHeart ? 38 : 42) : (showHeart ? 17 : 20);
                    canvas.DrawText(Truncate(item.Name, maxChars), rowTextX, ry + 22, SKTextAlign.Left, rowFont, whitePaint);

                    string? rightText = item.RightValueText
    ?? (payload.Options.IncludePlayCount ? $"{item.PlayCount}" : null);

                    if (!string.IsNullOrEmpty(rightText) &&
                        (payload.Options.IncludePlayCount || sections[s].ForceShowRightText))
                    {
                        canvas.DrawText(Truncate(rightText, 12), px + panelW - 24, ry + 22, SKTextAlign.Right, countFont, mutedPaint);
                    }
                }
            }

            // 4. Branded Footer
            using var footerFont = new SKFont { Typeface = boldFace, Size = 30 };
            canvas.DrawText("DIMMER by YBTopaz8", 72, height - 64, SKTextAlign.Left, footerFont, kickerPaint);
            canvas.DrawText(DateTime.Now.ToString("MMM d, yyyy"), width - 72, height - 64, SKTextAlign.Right, subFont, mutedPaint);

            using var image = surface.Snapshot();
            using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
            using var fs = File.Create(outPath);
            encoded.SaveTo(fs);
        });

        return outPath;
    }
    private static string Truncate(string? s, int max) =>
        string.IsNullOrEmpty(s) ? "" : (s.Length <= max ? s : s[..(max - 1)] + "…");

    private static void DrawVectorHeart(SKCanvas canvas, float left, float top, float size, SKPaint paint)
    {
        using var path = new SKPath();
        float x = left;
        float y = top;
        float w = size;
        float h = size;

        path.MoveTo(x + w * 0.5f, y + h * 0.90f);
        path.CubicTo(
            x + w * 0.10f, y + h * 0.62f,
            x, y + h * 0.30f,
            x + w * 0.25f, y + h * 0.15f);
        path.CubicTo(
            x + w * 0.40f, y + h * 0.06f,
            x + w * 0.50f, y + h * 0.20f,
            x + w * 0.50f, y + h * 0.28f);
        path.CubicTo(
            x + w * 0.50f, y + h * 0.20f,
            x + w * 0.60f, y + h * 0.06f,
            x + w * 0.75f, y + h * 0.15f);
        path.CubicTo(
            x + w, y + h * 0.30f,
            x + w * 0.90f, y + h * 0.62f,
            x + w * 0.50f, y + h * 0.90f);
        path.Close();

        canvas.DrawPath(path, paint);
    }
}