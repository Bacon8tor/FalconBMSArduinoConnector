using System;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace FalconBMSArduinoConnector.Updates
{
    /// <summary>
    /// Finds, downloads and applies new FBAC releases from GitHub via Velopack. No UI here.
    /// </summary>
    internal sealed class UpdateService
    {
        private const string RepoUrl = "https://github.com/Bacon8tor/FalconBMSArduinoConnector";

        private readonly UpdateManager manager;

        public UpdateService()
        {
#if DEBUG
            // Lets an update be rehearsed against a local folder of `vpk pack` output.
            string localFeed = Environment.GetEnvironmentVariable("FBAC_UPDATE_FEED");
            if (!string.IsNullOrEmpty(localFeed))
            {
                manager = new UpdateManager(localFeed);
                return;
            }
#endif
            manager = new UpdateManager(new GithubSource(RepoUrl, null, false));
        }

        /// <summary>False for a build run from bin\ or an old unzipped copy, which cannot update itself.</summary>
        public bool IsInstalled => manager.IsInstalled;

        /// <summary>Returns null when already up to date. Throws on network failure.</summary>
        public Task<UpdateInfo> CheckAsync() => manager.CheckForUpdatesAsync();

        public Task DownloadAsync(UpdateInfo update, Action<int> progress) =>
            manager.DownloadUpdatesAsync(update, progress);

        /// <summary>
        /// Starts the updater, which waits for this process to exit, installs and relaunches FBAC.
        /// The caller must then close the app normally. ApplyUpdatesAndRestart is deliberately not
        /// used: it ends the process itself, skipping the FormClosing work (ports, saved tabs).
        /// </summary>
        public void ApplyOnExit(UpdateInfo update) =>
            manager.WaitExitThenApplyUpdates(update.TargetFullRelease, silent: false, restart: true);
    }
}
