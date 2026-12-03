

namespace Dimmer.DimmerLive.Interfaces;

public interface ILiveSessionManagerService
{
    string CurrentDeviceId { get; }
    IObservable<IChangeSet<UserDeviceSession, string>> OtherAvailableDevices { get; }
    IObservable<DimmerSharedSong> IncomingTransferRequests { get; }
    Subscription<UserDeviceSession> DevSessionSubscription { get; }

    Task RegisterCurrentDeviceAsync();
    Task MarkCurrentDeviceInactiveAsync();
    void StartListeners();
    void StopListeners();
    Task AcknowledgeTransferCompleteAsync(DimmerSharedSong transferredSong);
    Task InitiateSessionTransferAsync(UserDeviceSession targetDevice, DimmerPlayEventView currentSongView);
    Task RestoreBackupAsync(string backupObjectId);

    Task<ParseObject?> GetMyReferralCodeAsync();
    Task<ParseObject?> GenerateReferralCodeAsync();
    Task<List<BackupMetadata>?> GetAvailableBackupsAsync();
    Task SyncDeviceStateAsync();
    Task<bool> CreateFullBackupAsync(string? devId);
}