using System;
using System.Collections.Generic;
using System.Text;

namespace Dimmer.Data.ModelView;

public record StatCardChip(string Label, string Value);

public record ShareableStatCardData(
    string Kicker,            // e.g. "SONG ANALYTICS • LAST 30 DAYS" or "DIMMER REPLAY 2026"
    string Headline,          // e.g. "Eddington No." or "My Musical Trinity"
    string HeroValue,         // e.g. "14" or "84.2 hrs"
    string Subtitle,          // e.g. "Played 14+ times on 14+ distinct days"
    string SubjectTitle,      // e.g. Song Title / Artist Name / Album Name / "Full Library"
    string SubjectSubtitle,   // e.g. Artist • Album
    string? ArtworkPath,      // Local file path to CoverImagePath / Artist.ImagePath
    string AccentHex,         // Dominant color hex or fallback "#6A5ACD"
    IReadOnlyList<StatCardChip> Chips // Up to 3–4 supporting pills
);