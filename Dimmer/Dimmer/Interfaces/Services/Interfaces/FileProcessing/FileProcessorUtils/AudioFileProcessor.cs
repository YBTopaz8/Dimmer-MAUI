using System.Collections.Concurrent;

namespace Dimmer.Interfaces.Services.Interfaces.FileProcessing.FileProcessorUtils;

public class AudioFileProcessor : IAudioFileProcessor
{
    private readonly IMusicMetadataService _metadataService;
    private readonly ProcessingConfig _config;

    public AudioFileProcessor(
        IMusicMetadataService metadataService,
        ProcessingConfig config)
    {
        _metadataService = metadataService;
        _config = config;
    }
    public async Task<List<FileProcessingResult>> ProcessFilesInParallelForEachAsync(IEnumerable<string> filePaths)
    {
        var results = new ConcurrentBag<FileProcessingResult>();
        int optimalParallelism = Math.Max(2, Environment.ProcessorCount - 1);
        await Parallel.ForEachAsync(
            filePaths,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = optimalParallelism
            },
            async (file, ct) =>
            {
                try
                {
                    var result = await Task.Run(() => ProcessFile(file), ct);
                    results.Add(result);
                }
                catch (Exception ex)
                {
                    var errorListOfString = new List<string> { $"Unhandled: {ex}" };
                    Debug.WriteLine($"[Critical] {file}: {ex}");
                    results.Add(new FileProcessingResult(file, errorListOfString));
                }
            });

        return results.ToList();
    }

    public FileProcessingResult ProcessFile(string filePath)
    {

        long actualFileSize = 0;
        var result = new FileProcessingResult(filePath);

        try
        {

            
            if (!TaggingUtils.IsValidFile(filePath, _config.SupportedAudioExtensions))
            {

                result.Errors.Add("File is invalid or has an unsupported extension.");
                return result;
            }
            Track track;
            try
            {
                if (filePath.StartsWith("content://", StringComparison.OrdinalIgnoreCase))
                {
                    if (TaggingUtils.PlatformGetStreamHook != null)
                    {
                        using (Stream? fileStream = TaggingUtils.PlatformGetStreamHook(filePath))
                        {

                            if (fileStream == null)
                            {
                                result.Errors.Add("Could not open stream for content URI.");
                                return result;
                            }
                            track = new ATL.Track(fileStream, mimeType: null);
                            actualFileSize = fileStream.Length;
                        }
                    }
                    else
                    {
                        result.Errors.Add("Platform stream hook not initialized.");
                        return result;
                    }
                }
                else
                {
                    // 3. Handle Standard Windows/File Paths
                    track = new ATL.Track(filePath);
                    actualFileSize = new FileInfo(filePath).Length;
                }
            }
            catch (FormatException ex)
            {
                Debug.WriteLine($"ATL FormatException on '{filePath}': {ex.Message}");
                // Recover by retrying without parsing lyrics
                track = new Track(filePath)
                {
                    Lyrics = [] // empty fallback
                };
            }
            catch (Exception ex)
            {
                result.Errors.Add($"Failed to load metadata from file: {ex.Message}");
                return result; // Critical failure, cannot proceed.
            }

            // --- Step 1: Intelligent Metadata Aggregation ---
            // We gather info from both tags and the filename, then merge them.

            // From tags
            string tagTitle = track.Title;
            string tagArtist = track.Artist;
            string tagAlbumArtist = track.AlbumArtist;
            string tagAlbum = track.Album;
            string tagGenre = track.Genre;
            var (filenameArtist, filenameTitle) = FilenameParser.Parse(filePath);

            // --- Step 2: Intelligently coalesce to find the best source of truth ---
            // The rule: Tag is king. If tag is missing, fall back to filename.
            string decodedPath = Uri.UnescapeDataString(filePath);

            //var cleanArtist = StaticUtils.CleanArtist(track.Path, tagArtist, tagTitle);
            var cleanTitle = TaggingUtils.CleanTitle(track.Path, tagTitle, tagAlbum, tagAlbumArtist);

            string bestRawTitle = !string.IsNullOrWhiteSpace(tagTitle) ? tagTitle : filenameTitle ?? Path.GetFileNameWithoutExtension(decodedPath);
            string? bestRawArtist = !string.IsNullOrWhiteSpace(tagArtist) ? tagArtist : filenameArtist;
            string bestAlbumArtist = tagAlbumArtist; // No filename equivalent for this.
            string bestAlbum = !string.IsNullOrWhiteSpace(tagAlbum) ? tagAlbum : "Unknown Album";
            string bestGenre = !string.IsNullOrWhiteSpace(tagGenre) ? tagGenre : "Unknown Genre";


            // --- Step 4: Final validation and fallbacks ---
            string finalTitle = string.IsNullOrWhiteSpace(cleanTitle) ? Path.GetFileNameWithoutExtension(filePath) : cleanTitle;

            List<string> rawArtists = TaggingUtils.ExtractArtists(bestRawArtist, bestAlbumArtist);

            // 2. Run each raw artist through the cleaner and "flatten" the resulting lists
            List<string> artistNames = rawArtists
                .SelectMany(x => TaggingUtils.CleanArtist(filePath, x, track.Title))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // artistNames will now be: ["Lorien Testard", "Alice Duport-Percier", "Ben Starr"]
            // and "Wilbert Roget, II" will remain as one single string.

            string primaryArtistName = artistNames.FirstOrDefault() ?? "Unknown Artist";

            // --- Step 5: Create and Populate the Rich Data Model ---
            var albumView = _metadataService.GetOrCreateAlbum(track, bestAlbum.Trim(), primaryArtistName);
            var genre = _metadataService.GetOrCreateGenre(track, bestGenre.Trim());
            var song = new SongModelView
            {
                Id = ObjectId.GenerateNewId(), // Assuming you use MongoDB ObjectId
                FilePath = filePath,
                FileSize = actualFileSize,
                Title = string.IsNullOrEmpty(track.Title) ? finalTitle : track.Title,
                Description = track.Description ?? string.Empty, // Store version info in Description!

                // Artist Info
                ArtistName = primaryArtistName,
                OtherArtistsName = string.Join(", ", artistNames)!,

                // Album Info
                Album = albumView,
                AlbumName = albumView.Name,

                // Genre Info
                Genre = genre,
                GenreName = genre.Name,
                IsInstrumental = track.Title.Contains("instrumental", StringComparison.OrdinalIgnoreCase) || track.Title.Contains("karaoke", StringComparison.OrdinalIgnoreCase),
                // Technical Info
                DurationInSeconds = track.Duration,
                BitRate = track.Bitrate,
                FileFormat = Path.GetExtension(filePath).TrimStart('.').ToLowerInvariant(),
                // Tag Info
                ReleaseYear = track.Year is null ? 0 : (int)track.Year,
                TrackNumber = Convert.ToDouble(track.TrackNumber),
                DiscNumber = Convert.ToDouble(track.DiscNumber),
                DiscTotal = Convert.ToDouble(track.DiscTotal),
                BPM = Convert.ToDouble(track.BPM),
                Composer = track.Composer,
                Conductor = track.Conductor ?? string.Empty,
                Language = track.Language ?? string.Empty,
                PopularityScore = track.Popularity ?? 0, // Map ATL's Popularity to Rating
                TrackTotal = Convert.ToDouble(track.TrackTotal),
                SampleRate = track.SampleRate,
                //CoverImagePath = track.EmbeddedPictures.
                Encoder = track.Encoder,
                BitDepth = track.BitDepth,
                NbOfChannels = track.ChannelsArrangement.NbChannels,
                IsNew = true,
                DateCreated = DateTimeOffset.UtcNow,
                LastDateUpdated = DateTimeOffset.UtcNow
            };
          

            song.PlatformPath = TaggingUtils.GetReadableFilePath(filePath);
            song.FilePath = filePath;



            // Your logic to set the unique key
            song.SetTitleAndDuration(song.Title, song.DurationInSeconds);

            // Associate Artists with the song
            song.ArtistToSong = [];

            foreach (var name in artistNames)
            {
                var artView = _metadataService.GetOrCreateArtist(track, name);
                song.ArtistToSong.Add(artView);

                if (albumView.Artists == null)
                {
                    albumView.Artists = new List<ArtistModelView>();
                }

                lock (albumView.Artists)
                {
                    // 1. Efficiently remove nulls without crashing
                    albumView.Artists.RemoveAll(x => x is null);

                    // 2. Add artist if not present
                    if (!albumView.Artists.Any(a => a.Id == artView.Id))
                    {
                        albumView.Artists.Add(artView);
                    }
                }
            }

            song.Artist = song.ArtistToSong.FirstOrDefault();
            // Lyrics Processing
            song.HasLyrics = track.Lyrics is { Count: > 0 };
            if (song.HasLyrics)
            {
                var lyricsInfo = track.Lyrics.First();
                song.UnSyncLyrics = lyricsInfo.UnsynchronizedLyrics;
                song.EmbeddedSync = new(lyricsInfo.SynchronizedLyrics.Select(p => new LyricPhraseModelView(p)));
            }



            result.ProcessedSong = song;
            result.Success = true;


            return result;
        }
        catch (Exception ex)
        {
            result.Errors.Add(ex.Message); 
            result.Success = false; 
            return result;

        }
    }

    public void Cleanup()
    {
        _metadataService.ClearAll();

    }


}
