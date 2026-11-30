namespace Dimmer.DimmerLive.Models;

public class RealmBackupItem
{
    public ParseObject RawObject { get; }
    public string ObjectId { get; }
    public string DeviceId { get; }
    public string DeviceName { get; }
    public string DeviceType { get; }     // "Phone", "Desktop"
    public string DevicePlatform { get; } // "Android", "WinUI"
    public int SongCount { get; }
    public int EventCount { get; }
    public long CompressedBytes { get; }
    public string CreatedAtDisplay { get; }
    public bool IsCurrentDevice { get; }

    public string DeviceBadge => $"{DeviceType} • {DevicePlatform}";
    public string SummaryText => $"{SongCount} songs • {EventCount} plays";
    public string SizeDisplay => CompressedBytes > 0
        ? $"{CompressedBytes / 1024.0:F1} KB (gz)"
        : "Compressed";

    public RealmBackupItem(ParseObject obj, string currentDeviceId)
    {
        RawObject = obj;
        ObjectId = obj.ObjectId;
        DeviceId = obj.ContainsKey("deviceId") ? obj.Get<string>("deviceId") : "";
        DeviceName = obj.ContainsKey("deviceName") ? obj.Get<string>("deviceName") : "Unknown Device";
        DeviceType = obj.ContainsKey("deviceType") ? obj.Get<string>("deviceType") : "Unknown";
        DevicePlatform = obj.ContainsKey("devicePlatform") ? obj.Get<string>("devicePlatform") : "";
        SongCount = obj.ContainsKey("songCount") ? obj.Get<int>("songCount") : 0;
        EventCount = obj.ContainsKey("eventCount") ? obj.Get<int>("eventCount") : 0;
        CompressedBytes = obj.ContainsKey("compressedBytes") ? obj.Get<long>("compressedBytes") : 0;
        CreatedAtDisplay = obj.CreatedAt?.ToLocalTime().ToString("g") ?? "Just now";
        IsCurrentDevice = string.Equals(DeviceId, currentDeviceId, StringComparison.OrdinalIgnoreCase);
    }
}