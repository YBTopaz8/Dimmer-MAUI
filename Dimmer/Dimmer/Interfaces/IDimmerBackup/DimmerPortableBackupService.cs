
global using Dimmer.Utils.AppLogUtils;
using System.IO.Compression;
using System.Text.Json;
using Realms;

namespace Dimmer.Interfaces.IDimmerBackup;


public sealed record BackupManifest(
    int FormatVersion,
    DateTimeOffset CreatedAtUtc,
    string SourcePlatform,
    int SongsCount,
    int PlaylistsCount,
    int PlayEventsCount);

public sealed record SongBackupDto(
    string TitleDurationKey,
    string Title,
    string? ArtistName,
    string? AlbumName,
    bool IsFavorite,
    int Rating,
    int PlayCount,
    int SkipCount,
    string? SyncLyrics,
    string? UnSyncLyrics,
    DateTimeOffset? DateAdded);

public sealed record PlaylistBackupDto(
    string Id,
    string Name,
    string? Description,
    List<string> TrackTitleDurationKeys);

public sealed record PlayEventBackupDto(
    string Id,
    string TitleDurationKey,
    string? SongName,
    string? ArtistName,
    string? AlbumName,
    bool IsFav,
    int PlayType,
    string? PlayTypeStr,
    DateTimeOffset DatePlayed,
    bool WasPlayCompleted,
    double PositionInSeconds,
    DateTimeOffset EventDate,
    string? DeviceName,
    string? DeviceFormFactor);

public sealed class PortableRestoreResult
{
    public bool Success => string.IsNullOrEmpty(ErrorMessage);
    public string? ErrorMessage { get; set; }
    public int SongsMatched { get; set; }
    public int SongsMissingLocally { get; set; }
    public int PlaylistsRestored { get; set; }
    public int PlayEventsAdded { get; set; }
}

public class DimmerPortableBackupService
{
    private const int CurrentFormatVersion = 1;
    private readonly IRealmFactory _realmFactory;

    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        WriteIndented = false // compact inside ZIP; already GZip/Deflate compressed
    };

    public DimmerPortableBackupService(IRealmFactory realmFactory)
    {
        _realmFactory = realmFactory;
    }

    public async Task<string> ExportPortableBackupAsync(string outputZipPath)
    {
        BackupManifest manifest = null!;
        List<SongBackupDto> songs = null!;
        List<PlaylistBackupDto> playlists = null!;
        List<PlayEventBackupDto> events = null!;

        // 1. Snapshot all classes from Realm on a background thread
        await Task.Run(() =>
        {
            using var realm = _realmFactory.GetRealmInstance();

            songs = realm.All<SongModel>()
                .AsEnumerable()
                .Where(s => !string.IsNullOrWhiteSpace(s.TitleDurationKey))
                .Select(s => new SongBackupDto(
                    TitleDurationKey: s.TitleDurationKey!,
                    Title: s.Title,
                    ArtistName: s.ArtistName,
                    AlbumName: s.AlbumName,
                    IsFavorite: s.IsFavorite,
                    Rating: s.Rating,
                    PlayCount: s.PlayCount,
                    SkipCount: s.SkipCount,
                    SyncLyrics: s.SyncLyrics,
                    UnSyncLyrics: s.UnSyncLyrics,
                    DateAdded: s.DateCreated))
                .ToList();

            playlists = realm.All<PlaylistModel>()
                .AsEnumerable()
                .Select(p => new PlaylistBackupDto(
                    Id: p.Id.ToString(),
                    Name: p.PlaylistName,
                    Description: p.Description,
                    TrackTitleDurationKeys: p.SongsInPlaylist
                        .Select(s => s.TitleDurationKey)
                        .Where(k => !string.IsNullOrWhiteSpace(k))
                        .Cast<string>()
                        .ToList()))
                .ToList();

            events = realm.All<DimmerPlayEvent>()
                .AsEnumerable()
                .Select(e =>
                {
                    string key = e.SongsLinkingToThisEvent.FirstOrDefault()?.TitleDurationKey ?? string.Empty;
                    return new PlayEventBackupDto(
                        Id: e.Id.ToString(),
                        TitleDurationKey: key,
                        SongName: e.SongName,
                        ArtistName: e.ArtistName,
                        AlbumName: e.AlbumName,
                        IsFav: e.IsFav,
                        PlayType: e.PlayType,
                        PlayTypeStr: e.PlayTypeStr,
                        DatePlayed: e.DatePlayed,
                        WasPlayCompleted: e.WasPlayCompleted,
                        PositionInSeconds: e.PositionInSeconds,
                        EventDate: e.EventDate,
                        DeviceName: e.DeviceName,
                        DeviceFormFactor: e.DeviceFormFactor);
                })
                .ToList();

            manifest = new BackupManifest(
                CurrentFormatVersion,
                DateTimeOffset.UtcNow,
                DeviceInfo.Platform.ToString(),
                songs.Count,
                playlists.Count,
                events.Count);
        }).ConfigureAwait(false);

        // 2. Write each class as a separate entry inside one .zip (.dimmerbackup)
        if (File.Exists(outputZipPath))
            File.Delete(outputZipPath);

        await using var fs = File.Create(outputZipPath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

        await WriteJsonEntryAsync(zip, "manifest.json", manifest);
        await WriteJsonEntryAsync(zip, "songs_metadata.json", songs);
        await WriteJsonEntryAsync(zip, "playlists.json", playlists);
        await WriteJsonEntryAsync(zip, "play_events.json", events);

        return outputZipPath;
    }

    public async Task<PortableRestoreResult> RestorePortableBackupAsync(Stream backupZipStream)
    {
        var result = new PortableRestoreResult();

        try
        {
            using var zip = new ZipArchive(backupZipStream, ZipArchiveMode.Read, leaveOpen: true);

            var manifest = await ReadJsonEntryAsync<BackupManifest>(zip, "manifest.json");
            if (manifest is null || manifest.FormatVersion > CurrentFormatVersion)
            {
                result.ErrorMessage = "Invalid or newer unsupported backup format.";
                return result;
            }

            var songs = await ReadJsonEntryAsync<List<SongBackupDto>>(zip, "songs_metadata.json") ?? new();
            var playlists = await ReadJsonEntryAsync<List<PlaylistBackupDto>>(zip, "playlists.json") ?? new();
            var events = await ReadJsonEntryAsync<List<PlayEventBackupDto>>(zip, "play_events.json") ?? new();

            await Task.Run(async () =>
            {
                using var realm = _realmFactory.GetRealmInstance();

                await realm.WriteAsync(() =>
                {
                    // Index existing local songs (which already have valid local FilePaths!)
                    var localSongs = realm.All<SongModel>()
                        .AsEnumerable()
                        .Where(s => !string.IsNullOrWhiteSpace(s.TitleDurationKey))
                        .GroupBy(s => s.TitleDurationKey!, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                    // 1. Restore user metadata onto matching local songs (never touching FilePath!)
                    foreach (var dto in songs)
                    {
                        if (!localSongs.TryGetValue(dto.TitleDurationKey, out var localSong))
                        {
                            result.SongsMissingLocally++;
                            continue;
                        }

                        localSong.IsFavorite = dto.IsFavorite;
                        localSong.Rating = dto.Rating;
                        localSong.PlayCount = Math.Max(localSong.PlayCount, dto.PlayCount);
                        localSong.SkipCount = Math.Max(localSong.SkipCount, dto.SkipCount);
                        if (string.IsNullOrEmpty(localSong.SyncLyrics)) localSong.SyncLyrics = dto.SyncLyrics;
                        if (string.IsNullOrEmpty(localSong.UnSyncLyrics)) localSong.UnSyncLyrics = dto.UnSyncLyrics;

                        result.SongsMatched++;
                    }

                    // 2. Restore play events (idempotent by Id)
                    foreach (var evtDto in events)
                    {
                        var evtId = MongoDB.Bson.ObjectId.Parse(evtDto.Id);
                        if (realm.Find<DimmerPlayEvent>(evtId) != null)
                            continue;

                        var newEvt = new DimmerPlayEvent
                        {
                            Id = evtId,
                            SongName = evtDto.SongName,
                            ArtistName = evtDto.ArtistName,
                            AlbumName = evtDto.AlbumName,
                            IsFav = evtDto.IsFav,
                            PlayType = evtDto.PlayType,
                            PlayTypeStr = evtDto.PlayTypeStr,
                            DatePlayed = evtDto.DatePlayed,
                            WasPlayCompleted = evtDto.WasPlayCompleted,
                            PositionInSeconds = evtDto.PositionInSeconds,
                            EventDate = evtDto.EventDate,
                            DeviceName = evtDto.DeviceName,
                            DeviceFormFactor = evtDto.DeviceFormFactor
                        };

                        if (!string.IsNullOrEmpty(evtDto.TitleDurationKey) &&
                            localSongs.TryGetValue(evtDto.TitleDurationKey, out var song))
                        {
                            newEvt.SongId = song.Id;
                            newEvt.CoverImagePath = song.CoverImagePath;
                            song.PlayHistory.Add(newEvt);
                        }

                        realm.Add(newEvt);
                        result.PlayEventsAdded++;
                    }

                    // 3. Restore playlists similarly by matching TrackTitleDurationKeys against localSongs
                    // ...
                });
            }).ConfigureAwait(false);

            return result;
        }
        catch (Exception ex)
        {
            
            AppLogService.LogException(ex, AppLogLevel.Error, "PortableRestore");
            result.ErrorMessage = ex.Message;
            return result;
        }
    }

    private static async Task WriteJsonEntryAsync<T>(ZipArchive zip, string entryName, T data)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        await using var stream = entry.Open();
        await JsonSerializer.SerializeAsync(stream, data, _jsonOpts).ConfigureAwait(false);
    }

    private static async Task<T?> ReadJsonEntryAsync<T>(ZipArchive zip, string entryName)
    {
        var entry = zip.GetEntry(entryName);
        if (entry is null) return default;
        await using var stream = entry.Open();
        return await JsonSerializer.DeserializeAsync<T>(stream, _jsonOpts).ConfigureAwait(false);
    }
}