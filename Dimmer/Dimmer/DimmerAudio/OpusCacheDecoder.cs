using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Concentus;
using Concentus.Oggfile;
namespace Dimmer.DimmerAudio;

public static class OpusCacheDecoder
{
    private const int SampleRate = 48000;
    private const int Channels = 2;
    private const long MaxCacheBytes = 200L * 1024 * 1024; // 200 MB cap (~4-5 songs)

    private static readonly string CacheRoot =
        Path.Combine(FileSystem.CacheDirectory, "opus_wav_cache");

    /// <summary>
    /// Decodes an Ogg-Opus file into a cached 48kHz stereo 16-bit WAV file.
    /// Aborts immediately and deletes partial temp data if cancelled (e.g. fast skip).
    /// </summary>
    public static async Task<string?> GetOrDecodeWavAsync(string opusPath, CancellationToken ct)
    {
        Directory.CreateDirectory(CacheRoot);

        var info = new FileInfo(opusPath);
        if (!info.Exists)
            throw new FileNotFoundException("Opus file not found.", opusPath);

        string key = ComputeKey($"{opusPath}|{info.Length}|{info.LastWriteTimeUtc.Ticks}");
        string wavPath = Path.Combine(CacheRoot, $"{key}.wav");

        if (File.Exists(wavPath))
        {
            try { File.SetLastAccessTimeUtc(wavPath, DateTime.UtcNow); } catch { }
            Debug.WriteLine($"[OpusCache] HIT: {Path.GetFileName(opusPath)}");
            return wavPath;
        }

        if (ct.IsCancellationRequested)
            return null;

        string tmpPath = Path.Combine(CacheRoot, $"{key}_{Guid.NewGuid():N}.wav.tmp");
        var sw = Stopwatch.StartNew();
        bool completed = false;

        try
        {
            Debug.WriteLine($"[OpusCache] Decoding START: {Path.GetFileName(opusPath)} ({info.Length / 1024} KB)");

            completed = await Task.Run(() =>
            {
                using var input = new FileStream(
                    opusPath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 131072);

                Span<byte> magic = stackalloc byte[4];
                if (input.Read(magic) < 4 ||
                    magic[0] != (byte)'O' || magic[1] != (byte)'g' ||
                    magic[2] != (byte)'g' || magic[3] != (byte)'S')
                {
                    throw new NotSupportedException(
                        "This .opus file is not an Ogg-Opus container (possibly WebM/M4A renamed to .opus).");
                }
                input.Position = 0;

                using var output = new FileStream(
                    tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 131072);

                Span<byte> header = stackalloc byte[44];
                output.Write(header);

                long dataBytes = 0;
                using var decoder = OpusCodecFactory.CreateDecoder(SampleRate, Channels);
                var oggIn = new OpusOggReadStream(decoder, input);

                while (oggIn.HasNextPacket)
                {
                    // Return cleanly instead of throwing OperationCanceledException!
                    if (ct.IsCancellationRequested)
                        return false;

                    short[]? packet = oggIn.DecodeNextPacket();
                    if (packet is null || packet.Length == 0)
                        continue;

                    ReadOnlySpan<byte> pcmBytes = MemoryMarshal.AsBytes(packet.AsSpan());
                    output.Write(pcmBytes);
                    dataBytes += pcmBytes.Length;
                }

                if (ct.IsCancellationRequested)
                    return false;

                if (dataBytes == 0)
                    throw new InvalidDataException("Decoded 0 PCM bytes from Opus stream.");

                WriteWavHeader(header, SampleRate, Channels, bitsPerSample: 16, dataBytes);
                output.Position = 0;
                output.Write(header);
                output.Flush();
                return true;
            }).ConfigureAwait(false); // NOTE: do NOT pass `ct` to Task.Run (avoids throwing!)

            if (!completed || ct.IsCancellationRequested)
            {
                Debug.WriteLine($"[OpusCache] CANCELLED after {sw.ElapsedMilliseconds} ms: {Path.GetFileName(opusPath)}");
                TryDelete(tmpPath);
                return null;
            }

            if (!File.Exists(wavPath))
                File.Move(tmpPath, wavPath, overwrite: true);

            EnforceCacheCap();
            Debug.WriteLine($"[OpusCache] DONE in {sw.ElapsedMilliseconds} ms: {Path.GetFileName(opusPath)}");
            return wavPath;
        }
        catch
        {
            TryDelete(tmpPath);
            throw;
        }
        finally
        {
            TryDelete(tmpPath);
        }
    }
    private static void WriteWavHeader(
        Span<byte> buf, int sampleRate, int channels, int bitsPerSample, long dataBytes)
    {
        uint clampedData = (uint)Math.Min(dataBytes, uint.MaxValue - 36);
        ushort blockAlign = (ushort)(channels * (bitsPerSample / 8));
        uint byteRate = (uint)(sampleRate * blockAlign);

        "RIFF"u8.CopyTo(buf[0..4]);
        
        BinaryPrimitives.WriteUInt32LittleEndian(buf[4..8], 36 + clampedData);
        "WAVE"u8.CopyTo(buf[8..12]);
        "fmt "u8.CopyTo(buf[12..16]);
        BinaryPrimitives.WriteUInt32LittleEndian(buf[16..20], 16); // PCM chunk size
        BinaryPrimitives.WriteUInt16LittleEndian(buf[20..22], 1);  // PCM format
        BinaryPrimitives.WriteUInt16LittleEndian(buf[22..24], (ushort)channels);
        BinaryPrimitives.WriteUInt32LittleEndian(buf[24..28], (uint)sampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(buf[28..32], byteRate);
        BinaryPrimitives.WriteUInt16LittleEndian(buf[32..34], blockAlign);
        BinaryPrimitives.WriteUInt16LittleEndian(buf[34..36], (ushort)bitsPerSample);
        "data"u8.CopyTo(buf[36..40]);
        BinaryPrimitives.WriteUInt32LittleEndian(buf[40..44], clampedData);
    }

    private static void EnforceCacheCap()
    {
        try
        {
            var files = new DirectoryInfo(CacheRoot)
                .EnumerateFiles("*.wav")
                .OrderByDescending(f => f.LastAccessTimeUtc)
                .ToList();

            long total = 0;
            foreach (var f in files)
            {
                total += f.Length;
                if (total > MaxCacheBytes)
                    TryDelete(f.FullName);
            }
        }
        catch { }
    }

    private static string ComputeKey(string input)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash[..12]); // 24-char compact filename
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}