using Avalonia.Controls;
using Avalonia.Logging;
using DevWinUI;
using Dimmer.Utils;
using Dimmer.WinUI.DimmerAudioWin;
using DynamicData;
using Microsoft.Windows.AppLifecycle;
using System.Collections.Concurrent;
using System.Reactive.Concurrency;
using Windows.ApplicationModel.Activation;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Dimmer.WinUI;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : MauiWinUIApplication
{
    private Microsoft.UI.Xaml.Window m_window;

    /// <summary>
    /// Initializes the singleton application object.  This is the first line of authored code
    /// executed, and as such is the logical equivalent of main() or WinMain().
    /// </summary>
    public App()
    {
        try
        {
            Debug.WriteLine("Dimmer WinUI :D");

            var mainInstance = AppInstance.FindOrRegisterForKey("MainDimmer");
            if (!mainInstance.IsCurrent)
            {
                var currentInstance = AppInstance.GetCurrent();
                var args = currentInstance.GetActivatedEventArgs();

                // RedirectActivationToAsync must complete before exiting,
                // and must run off the STA thread to avoid deadlocking.
                using var redirectSemaphore = new Semaphore(0, 1);
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await mainInstance.RedirectActivationToAsync(args).AsTask();
                    }
                    finally
                    {
                        redirectSemaphore.Release();
                    }
                });
                redirectSemaphore.WaitOne(TimeSpan.FromSeconds(5));

                Process.GetCurrentProcess().Kill();
                return;
            }
            else
            {
                mainInstance.Activated += MainInstance_Activated;
            }


            this.InitializeComponent();
            AppDomain.CurrentDomain.ProcessExit += CurrentDomain_ProcessExit;


            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            AppDomain.CurrentDomain.FirstChanceException += CurrentDomain_FirstChanceException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            Microsoft.UI.Xaml.Application.Current.UnhandledException += App_UnhandledException;


        }
        catch (Exception ex)
        {
            System.Diagnostics.Debugger.Break();
            throw;
        }
    }
    private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        e.Handled = true; // Try to prevent the app from closing immediately
        System.Diagnostics.Debug.WriteLine($"[XAML CRASH] {e.Message}");
        System.Diagnostics.Debug.WriteLine($"[XAML CRASH STACK] {e.Exception.StackTrace}");
    }
    private void CurrentDomain_UnhandledException(object sender, System.UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        if (ex.Message.Contains("Operation is not valid due to the current state of the object.")
            && ex.StackTrace?.Contains("WinRT.ExceptionHelpers") == true)
        {
            // This is the noisy exception we want to ignore.
            // Just return and don't log it.
            return;
        }
        if (ex.Message.Contains("Unable to read data from the transport connection: An existing connection was forcibly closed by the remote host..\r\n"))            
        {
            // This is the noisy exception we want to ignore.
            // Just return and don't log it.
            return;
        }

        if (ex.Message.Contains("Unable to read data from the transport connection: The I/O operation has been aborted because of either a thread exit or an application request.."))
        {
            return; // Ignore this specific exception
        }
        if (ex.Message.Contains("No such host is known."))            
        {
            // This is the noisy exception we want to ignore.
            // Just return and don't log it.
            return;
        }
        if (ex.Message.Contains("Exception has been thrown by the target of an invocation"))            
        {
            // This is the noisy exception we want to ignore.
            // Just return and don't log it.
            return;
        }
        var errorHandler = IPlatformApplication.Current.Services.GetService<IErrorHandler>();
        errorHandler?.HandleError((Exception)e.ExceptionObject);
        Exception exx = (Exception)e.ExceptionObject;

        string errorDetails = $"********** UNHANDLED EXCEPTION! Winui **********\n" +
                                 $"Exception Type: {exx.GetType()}\n" +
                                 $"Message: {exx.Message}\n" +
                                 $"Source: {exx.Source}\n" +
                                 $"Stack Trace: {exx.StackTrace}\n";
        
        // ... Log to file, etc.
        Debug.WriteLine(errorDetails);
        LogException(exx);
    }

    public static void LogException(Exception ex)
    {
        if (!_filterPolicy.ShouldLog(ex))
        {
            return; // Ignore this exception based on our policy.
        }
        try
        {
            // Define the directory path.
            string directoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DimmerCrashLogs");

            // Ensure the directory exists.
            if (!Directory.Exists(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            // Use a date-specific file name

            string fileName;
#if DEBUG
            fileName = $"WinUIcrashlogDebug_{DateTime.Now:yyyy-MM-dd}.txt";
#elif RELEASE
            fileName = $"WinUIcrashlogRelease_{DateTime.Now:yyyy-MM-dd}.txt";
#endif
            string filePath = Path.Combine(directoryPath, fileName);

            string logContent = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}]\nMsg: {ex.Message}\nStackTraceWinUI: {ex.StackTrace}\n\n";

            // Retry mechanism for file writing.
            bool success = false;
            int retries = 3;
            int delay = 500; // Delay between retries in milliseconds

            lock (_logLock)
            {
                while (retries-- > 0 && !success)
                {
                    try
                    {
#if RELEASE || DEBUG
                        File.AppendAllText(filePath, logContent);
                        success = true; // Write successful.
#endif
                    }
                    catch (IOException ioEx) when (retries > 0)
                    {
                        Debug.WriteLine($"Failed to log, retrying... ({ioEx.Message})");
                        Thread.Sleep(delay);
                    }
                }

                if (!success)
                {
                    Debug.WriteLine("Failed to log exception after multiple attempts.");
                }
            }
        }
        catch (Exception loggingEx)
        {
            Debug.WriteLine($"Failed to log exception: {loggingEx}");
        }
    }
    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Debug.WriteLine($"UNOBSERVED TASK EXCEPTION: {e.Exception}");
        var errorHandler = Services.GetService<IErrorHandler>();
        errorHandler?.HandleError(e.Exception);
        e.SetObserved(); // Prevent app from crashing due to unobserved exception
    }

    // This event handler is for the MAIN INSTANCE when it's activated by a redirected instance
    private void MainInstance_Activated(object? sender, AppActivationArguments e)
    {
        
        try
        {
            if (e.Kind == ExtendedActivationKind.ToastNotification)
            {
                Debug.WriteLine("OK");
                return;
            }

            // Remove m_window.DispatcherQueue entirely here. 
            // HandleActivation uses a thread-safe ConcurrentQueue and is safe to call from the RPC thread.
            HandleActivation(e);
        }
        catch (Exception ex)
        {
            RxSchedulers.UI.Schedule(async () =>
            {
                if (Shell.Current != null)
                    await Shell.Current.DisplayAlertAsync("Error", $"An error occurred during activation: {ex.Message}", "OK");
            });
        }
    }

    public static SynchronizationContext MainSyncContext { get; private set; }
    // A thread-safe collection to gather file paths from multiple, rapid activations.
    private readonly ConcurrentQueue<string> _activatedFilePaths = new();

    // A debouncer to process files in a single batch after a short delay.
    private readonly Debouncer _fileProcessingDebouncer = new(delayMilliseconds: 300);

    private static readonly HashSet<string> SupportedAudioExtensions = new(StringComparer.OrdinalIgnoreCase)
{
    ".mp3", ".flac", ".opus", ".m4a", ".wav", ".ogg", ".aac", ".wma", ".alac", ".aiff"
};

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        base.OnLaunched(args);
        MainSyncContext = SynchronizationContext.Current!;

        this.DebugSettings.LayoutCycleTracingLevel = LayoutCycleTracingLevel.High;
        this.DebugSettings.LayoutCycleDebugBreakLevel = LayoutCycleDebugBreakLevel.High;

        Utils.StaticUtils.UiThreads.EnsureInitialized();

        // 1. Handle COLD LAUNCH activation (when Dimmer wasn't already running)
        var activatedArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
        HandleActivation(activatedArgs);

        //WindowsFileAssociationHelper.RegisterUnpackagedFileAssociations();
    }

    private void HandleActivation(AppActivationArguments args)
    {
        var paths = new List<string>();

        if (args.Kind == ExtendedActivationKind.Launch)
        {
            string? rawArgs = (args.Data as ILaunchActivatedEventArgs)?.Arguments;

            if (!string.IsNullOrWhiteSpace(rawArgs))
            {
                paths.AddRange(ParseCommandLinePaths(rawArgs));
            }

            // Cold-launch fallback if ILaunchActivatedEventArgs.Arguments was empty
            if (paths.Count == 0)
            {
                paths.AddRange(
                    Environment.GetCommandLineArgs()
                        .Skip(1)
                        .Where(IsValidMediaOrFolderPath));
            }
        }
        else if (args.Kind == ExtendedActivationKind.File && args.Data is IFileActivatedEventArgs fileArgs)
        {
            paths.AddRange(
                fileArgs.Files
                    .OfType<IStorageItem>()
                    .Select(f => f.Path)
                    .Where(p => !string.IsNullOrEmpty(p))!);
        }
        else if (args.Kind == ExtendedActivationKind.Protocol && args.Data is IProtocolActivatedEventArgs protoArgs)
        {
            Debug.WriteLine($"Protocol launch: {protoArgs.Uri}");
        }

        if (paths.Count > 0)
        {
            EnqueuePathsForPlayback(paths);
        }
    }

    private static IEnumerable<string> ParseCommandLinePaths(string commandLine)
    {
        // Matches quoted paths ("C:\My Music\song.mp3") or unquoted tokens
        var matches = System.Text.RegularExpressions.Regex.Matches(commandLine, "\"([^\"]+)\"|([^\\s]+)");
        foreach (System.Text.RegularExpressions.Match match in matches)
        {
            string candidate = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            if (IsValidMediaOrFolderPath(candidate))
                yield return candidate;
        }
    }

    private static bool IsValidMediaOrFolderPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        // Crucial: ILaunchActivatedEventArgs.Arguments often includes Dimmer.WinUI.exe itself as the first arg!
        if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
        if (string.Equals(path, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return false;

        return File.Exists(path) || Directory.Exists(path);
    }
    // Public so your Drag & Drop handler can call the exact same pipeline!
    public void EnqueuePathsForPlayback(IEnumerable<string> paths)
    {
        bool added = false;
        foreach (var path in paths)
        {
            if (!string.IsNullOrWhiteSpace(path) && (File.Exists(path) || Directory.Exists(path)))
            {
                _activatedFilePaths.Enqueue(path);
                added = true;
            }
        }

        if (added)
        {
            _fileProcessingDebouncer.Debounce(ProcessFileBatch);
        }
    }

 

    private void ProcessFileBatch()
    {
        m_window = PlatUtils.GetNativeWindowFromMAUIWindow();

        if (m_window == null)
        {
            Task.Delay(300).ContinueWith(_ => ProcessFileBatch());
            return;
        }

        var pathsToProcess = new List<string>();
        while (_activatedFilePaths.TryDequeue(out var path))
        {
            pathsToProcess.Add(path);
        }

        if (pathsToProcess.Count == 0) return;

        m_window.DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                var mainVM = IPlatformApplication.Current?.Services.GetService<BaseViewModel>();
                if (mainVM == null) return;

                var audioFiles = pathsToProcess
                    .Where(p => File.Exists(p) && SupportedAudioExtensions.Contains(Path.GetExtension(p)))
                    .ToList();

                var foldersOrOther = pathsToProcess.Except(audioFiles).ToList();

                if (audioFiles.Count > 0 && foldersOrOther.Count == 0)
                {
                    // User double-clicked 1 song (or selected multiple songs and hit Enter / dropped them)
                    var songModels = new List<SongModelView>();
                    foreach (var file in audioFiles)
                    {
                        var song = await mainVM.ParseSingleFileToSongModel(file);
                        if (song != null) songModels.Add(song);
                    }

                    if (songModels.Count > 0)
                    {
                        // Play the first immediately; if multiple were opened/dropped, queue the rest
                        await mainVM.PlayExternalSongsAsync(songModels);
                    }
                }
                else
                {
                    // Folders or mixed drop -> existing library ingestion
                    mainVM.AddMusicFoldersByPassingToService(pathsToProcess);
                }

                // Bring Dimmer to front
                var hwnd = PlatUtils.GetHWIdnInt(m_window);
                PlatUtils.ShowWindow(hwnd, PlatUtils.SW_RESTORE);
                m_window.Activate();
            }
            catch (Exception ex)
            {
                LogException(ex);

            }
        });
    }
    private static void CurrentDomain_FirstChanceException(object? sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
    {
        string errorDetails = $"********** UNHANDLED EXCEPTION! **********\n" +
                                 $"Exception Type: {e.Exception.GetType()}\n" +
                                 $"ChatMessage: {e.Exception.Message}\n" +
                                 $"Source: {e.Exception.Source}\n" +
                                 $"Stack Trace: {e.Exception.StackTrace}\n";

        if (e.Exception.InnerException != null)
        {
            errorDetails += "***** Inner Exception *****\n" +
                            $"ChatMessage: {e.Exception.InnerException.Message}\n" +
                            $"Stack Trace: {e.Exception.InnerException.StackTrace}\n";
        }

        if (e.Exception.Message.Contains("Unable to read data from the transport connection: The I/O operation has been aborted because of either a thread exit or an application request.."))
        {
           return; // Ignore this specific exception
        }

        // Print to Debug Console
        Debug.WriteLine(errorDetails);

        // Log to file
        LogException(e.Exception);

    }
    private static readonly object _logLock = new();

    private static readonly ExceptionFilterPolicy _filterPolicy = new ExceptionFilterPolicy();
    private static void CurrentDomain_ProcessExit(object? sender, EventArgs e)
    {
        if (!AppSettingsService.IsSticktoTopPreference.GetIsSticktoTopState())
        {
            return;
        }
        //e.Cancel = true;
        //var allWins = Application.Current!.Windows.ToList<Window>();

        //foreach (var win in allWins)
        //{
        //    if (win.Title != "MyWin")
        //    {
        //        bool result = await win!.Page!.DisplayAlertAsync(
        //            "Confirm Action",
        //            "You sure want to close app?",
        //            "Yes",
        //            "Cancel");
        //        if (result)
        //        {

        //            Application.Current.CloseWindow(win);
        //            Application.Current.Quit();
        //            Environment.Exit(0); // Forcefully kill all threads

        //        }
        //    }
        //}
    }

    protected override MauiApp CreateMauiApp()
    {

        return MauiProgram.CreateMauiApp();
    }


}


public class Debouncer
{
    private CancellationTokenSource? _cts;
    private readonly int _delayMilliseconds;

    public Debouncer(int delayMilliseconds = 250)
    {
        _delayMilliseconds = delayMilliseconds;
    }

    public void Debounce(Action action)
    {
        // Cancel any previously scheduled action
        _cts?.Cancel();
        _cts = new CancellationTokenSource();

        // Schedule the new action after the delay
        Task.Delay(_delayMilliseconds, _cts.Token)
            .ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    action();
                }
            }, TaskScheduler.Default); // Use default scheduler for the continuation
    }
}