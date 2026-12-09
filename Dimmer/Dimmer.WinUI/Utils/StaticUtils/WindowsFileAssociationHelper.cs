using Microsoft.Win32;

namespace Dimmer.WinUI.Utils.StaticUtils;

    public static class WindowsFileAssociationHelper
    {
        [DllImport("shell32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        private static readonly string[] Extensions =
            [".mp3", ".flac", ".opus", ".m4a", ".wav", ".ogg", ".aac", ".wma", ".alac", ".aiff", ".m3u", ".m3u8"];

        public static void RegisterUnpackagedFileAssociations()
        {
            string exePath = Environment.ProcessPath!;
            string exeName = Path.GetFileName(exePath);
            const string progId = "Dimmer.AudioFile";
            const string capabilitiesPath = @"Software\Dimmer\Capabilities";

            // 1. Register ProgID (how Windows launches Dimmer & what icon/name it shows)
            using (var progIdKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{progId}"))
            {
                progIdKey.SetValue("", "Dimmer Audio File");
                progIdKey.SetValue("FriendlyTypeName", "Dimmer Audio File");

                using var iconKey = progIdKey.CreateSubKey("DefaultIcon");
                iconKey.SetValue("", $"\"{exePath}\",0");

                using var cmdKey = progIdKey.CreateSubKey(@"shell\open\command");
                cmdKey.SetValue("", $"\"{exePath}\" \"%1\"");
            }

            // 2. Register Applications\<exe> so "Open With" lists Dimmer cleanly
            using (var appKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\Applications\{exeName}"))
            {
                appKey.SetValue("FriendlyAppName", "Dimmer");
                using var cmdKey = appKey.CreateSubKey(@"shell\open\command");
                cmdKey.SetValue("", $"\"{exePath}\" \"%1\"");

                using var supportedTypes = appKey.CreateSubKey("SupportedTypes");
                foreach (var ext in Extensions)
                {
                    supportedTypes.SetValue(ext, "");
                    // Also register OpenWithProgids so Dimmer appears immediately under right-click -> Open With
                    using var openWith = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ext}\OpenWithProgids");
                    openWith.SetValue(progId, "");
                }
            }

            // 3. Register Capabilities + RegisteredApplications (REQUIRED for Windows 11 Settings -> Default Apps)
            using (var capKey = Registry.CurrentUser.CreateSubKey(capabilitiesPath))
            {
                capKey.SetValue("ApplicationName", "Dimmer");
                capKey.SetValue("ApplicationDescription", "Dimmer Music Player");

                using var fileAssocKey = capKey.CreateSubKey("FileAssociations");
                foreach (var ext in Extensions)
                {
                    fileAssocKey.SetValue(ext, progId);
                }
            }

            using (var regApps = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
            {
                regApps.SetValue("Dimmer", capabilitiesPath);
            }

            // 4. Notify Explorer to refresh file association caches immediately (SHCNE_ASSOCCHANGED)
            SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero);
        }
    }

