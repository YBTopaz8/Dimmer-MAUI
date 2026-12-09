using System;
using System.Collections.Generic;
using System.Text;

namespace Dimmer.WinUI.DimmerAudioWin;


public sealed partial class DimmerSmtcService : IDisposable
{
    private SystemMediaTransportControls? _smtc;
    private IntPtr _hwnd;
    private string? _lastCoverPath;

    // Wire these callbacks to BaseViewModelWin / DimmerAudioWin
    public event Action? PlayRequested;
    public event Action? PauseRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;
    public event Action? StopRequested;
    public event Action<TimeSpan>? SeekRequested;

    public void Initialize(IntPtr windowHandle)
    {
        if (_smtc != null || windowHandle == IntPtr.Zero) return;

        _hwnd = windowHandle;
        _smtc = SystemMediaTransportControlsInterop.GetForWindow(_hwnd);

        _smtc.IsEnabled = true;
        _smtc.IsPlayEnabled = true;
        _smtc.IsPauseEnabled = true;
        _smtc.IsNextEnabled = true;
        _smtc.IsPreviousEnabled = true;
        _smtc.IsStopEnabled = true;

        _smtc.ButtonPressed += OnButtonPressed;
        _smtc.PlaybackPositionChangeRequested += OnPlaybackPositionChangeRequested;
        _smtc.PlaybackStatus = MediaPlaybackStatus.Closed;
    }

    private void OnButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        switch (args.Button)
        {
            case SystemMediaTransportControlsButton.Play:
                PlayRequested?.Invoke();
                break;
            case SystemMediaTransportControlsButton.Pause:
                PauseRequested?.Invoke();
                break;
            case SystemMediaTransportControlsButton.Next:
                NextRequested?.Invoke();
                break;
            case SystemMediaTransportControlsButton.Previous:
                PreviousRequested?.Invoke();
                break;
            case SystemMediaTransportControlsButton.Stop:
                StopRequested?.Invoke();
                break;
        }
    }

    private void OnPlaybackPositionChangeRequested(SystemMediaTransportControls sender, PlaybackPositionChangeRequestedEventArgs args)
    {
        // Triggered when user drags the seek bar in Windows 11 Quick Settings media flyout
        SeekRequested?.Invoke(args.RequestedPlaybackPosition);
    }

    public void UpdatePlaybackState(bool isPlaying)
    {
        if (_smtc == null) return;
        _smtc.PlaybackStatus = isPlaying
            ? MediaPlaybackStatus.Playing
            : MediaPlaybackStatus.Paused;
    }

    public async Task UpdateMetadataAsync(string? title, string? artist, string? album, string? coverImagePath)
    {
        if (_smtc == null) return;

        var updater = _smtc.DisplayUpdater;
        updater.Type = MediaPlaybackType.Music;
        updater.MusicProperties.Title = string.IsNullOrWhiteSpace(title) ? "Unknown Title" : title;
        updater.MusicProperties.Artist = string.IsNullOrWhiteSpace(artist) ? "Unknown Artist" : artist;
        updater.MusicProperties.AlbumTitle = album ?? string.Empty;

        // Only reload thumbnail if cover changed (prevents flickering & file I/O spam)
        if (!string.Equals(_lastCoverPath, coverImagePath, StringComparison.OrdinalIgnoreCase))
        {
            _lastCoverPath = coverImagePath;
            updater.Thumbnail = await LoadThumbnailAsync(coverImagePath);
        }

        updater.Update();
    }

    public void UpdateTimeline(TimeSpan position, TimeSpan duration)
    {
        if (_smtc == null || duration <= TimeSpan.Zero) return;

        var timeline = new SystemMediaTransportControlsTimelineProperties
        {
            StartTime = TimeSpan.Zero,
            MinSeekTime = TimeSpan.Zero,
            Position = position < TimeSpan.Zero ? TimeSpan.Zero : (position > duration ? duration : position),
            MaxSeekTime = duration,
            EndTime = duration
        };

        _smtc.UpdateTimelineProperties(timeline);
    }

    private static async Task<RandomAccessStreamReference?> LoadThumbnailAsync(string? coverImagePath)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(coverImagePath) && File.Exists(coverImagePath))
            {
                var file = await StorageFile.GetFileFromPathAsync(coverImagePath);
                return RandomAccessStreamReference.CreateFromFile(file);
            }
            return RandomAccessStreamReference.CreateFromUri(new Uri("ms-appx:///Assets/StoreLogo.png"));
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_smtc != null)
        {
            _smtc.ButtonPressed -= OnButtonPressed;
            _smtc.PlaybackPositionChangeRequested -= OnPlaybackPositionChangeRequested;
            _smtc.IsEnabled = false;
            _smtc = null;
        }
    }
}