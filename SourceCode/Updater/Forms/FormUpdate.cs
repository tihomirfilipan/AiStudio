using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AgOpenGPS.Updater.Models;
using AgOpenGPS.Updater.Services;

namespace AgOpenGPS.Updater.Forms
{
    /// <summary>
    /// Main updater form for checking and installing AgOpenGPS updates.
    /// </summary>
    public partial class FormUpdate : Form
    {
        private readonly UpdateService _updateService;
        private string _currentVersion;
        private _updateSource currentSource;
        private string _installPath;
        private ReleaseInfo _availableUpdate;
        private string _localUpdatePath;
        private string _localUpdateVersion;
        private bool _isBusy;
        private bool _versionFromCommandLine;
        private CancellationTokenSource _cancellationTokenSource;
        private bool _isInstalling;
        private bool _isUpToDate;   // the last check on the web found nothing newer

        private enum _updateSource { Web, Local }

        public FormUpdate(string currentVersion = null, string installPath = null)
        {
            InitializeComponent();
            Text = lblTitle.Text = Lang.T("AgOpenGPS Updater", "AgOpenGPS ažuriranje");
            chkIncludePrerelease.Text = Lang.T("Include pre-release", "Uključi i probne verzije");
            btnCheckForUpdates.Text = Lang.T("Check for Updates", "Provjeri");
            btnViewReleaseNotes.Text = Lang.T("View Release Notes", "Što je novo");
            btnInstallUpdate.Text = Lang.T("Install Update", "Instaliraj");
            btnClose.Text = Lang.T("Close", "Zatvori");
            lblStatus.Text = Lang.T("Ready...", "Spremno...");

            _updateService = new UpdateService();
            _currentVersion = currentVersion ?? UpdateService.GetCurrentVersion();
            _installPath = installPath ?? UpdateService.GetCurrentApplicationPath();
            currentSource = _updateSource.Web;

            // Handle command line arguments
            ParseCommandLineArgs();
        }

        private void ParseCommandLineArgs()
        {
            var args = Environment.GetCommandLineArgs();

            for (int i = 1; i < args.Length; i++)
            {
                string arg = args[i];

                if (arg.Equals("--current-version", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    _currentVersion = args[++i];
                    _versionFromCommandLine = true;
                }
                else if (arg.Equals("--install-path", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    _installPath = args[++i];
                }
                else if (arg.Equals("--include-prerelease", StringComparison.OrdinalIgnoreCase))
                {
                    chkIncludePrerelease.Checked = true;
                }
                else if (arg.Equals("--auto-check", StringComparison.OrdinalIgnoreCase))
                {
                    // The web is always checked on load, see FormUpdate_Load
                }
            }
        }

        private async void FormUpdate_Load(object sender, EventArgs e)
        {
            // Check if updater was started by AgOpenGPS (version passed via command line)
            if (!_versionFromCommandLine)
            {
                // Show error dialog and close
                FormDialog.ShowError(this, Lang.T("Updater Error", "Greška"),
                    Lang.T("The updater must be started from AgOpenGPS.\n\nPlease start AgOpenGPS first and use:\n" +
                        "Menu → Tools → Check for Updates\n\nThis is required to detect your current version.",
                        "Ovaj program se pokreće iz AgOpenGPS-a.\n\nPrvo pokreni AgOpenGPS, pa u izborniku otvori Pomoć i klikni Ažuriraj.\n\n" +
                        "Samo tako zna koju verziju imaš."));

                this.BeginInvoke(new Action(() => this.Close()));
                return;
            }

            // Display current version
            lblCurrentVersion.Text = Lang.T($"Current Version: {_currentVersion}", $"Trenutna verzija: {_currentVersion}");

            UpdateService.RemoveOldUpdaterFiles(_installPath);

            // Auto-detect local update; a file that is not newer than the program is not offered by itself
            bool foundLocal = CheckForLocalUpdate();
            if (foundLocal && SemanticVersion.TryParse(_localUpdateVersion, out var localVersion)
                && SemanticVersion.TryParse(_currentVersion, out var ownVersion) && !localVersion.IsNewerThan(ownVersion))
            {
                foundLocal = false;
            }

            // If local update found, switch to local and enable install
            if (foundLocal && _localUpdatePath != null)
            {
                currentSource = _updateSource.Local;
                string displayVersion = !string.IsNullOrEmpty(_localUpdateVersion) ? $"v{_localUpdateVersion}" : "Local";
                _availableUpdate = new ReleaseInfo
                {
                    TagName = _localUpdateVersion ?? "Local",
                    Name = $"Local File {displayVersion}",
                    Prerelease = false,
                    PublishedAt = File.GetLastWriteTime(_localUpdatePath),
                    HtmlUrl = null
                };
                UpdateUIState(true);
            }
            else
            {
                UpdateUIState(false);
            }

            UpdateSourceUI();

            // look for a new release at once
            if (currentSource == _updateSource.Web) await CheckForUpdatesAsync();
        }

        private bool CheckForLocalUpdate()
        {
            var (found, filePath, version, location, message) = UsbUpdateService.CheckForLocalUpdate();
            _localUpdatePath = filePath;
            _localUpdateVersion = version;

            lblSourceInfo.Text = message;
            lblSourceInfo.Visible = true;

            return found;
        }

        private void UpdateSourceUI()
        {
            if (currentSource == _updateSource.Web)
            {
                btnToggleSource.Text = Lang.T("Use USB", "Koristi USB");
                btnToggleSource.BackColor = System.Drawing.Color.FromArgb(100, 100, 100);
                btnToggleSource.Enabled = true;
                btnCheckForUpdates.Enabled = !(_isInstalling && _isBusy);
                btnCheckForUpdates.Visible = true;

                if (_localUpdatePath != null && !string.IsNullOrEmpty(_localUpdateVersion))
                {
                    lblSourceInfo.Text = Lang.T($"Web update (Local v{_localUpdateVersion} available)", $"S interneta (na USB-u je v{_localUpdateVersion})");
                }
                else if (_localUpdatePath != null)
                {
                    lblSourceInfo.Text = Lang.T("Web update (Local update available)", "S interneta (ima i na USB-u)");
                }
                else
                {
                    lblSourceInfo.Text = Lang.T("Web update (GitHub Releases)", "S interneta (GitHub)");
                }
            }
            else
            {
                btnToggleSource.Text = Lang.T("Use Web", "Koristi internet");
                btnToggleSource.BackColor = System.Drawing.Color.FromArgb(27, 151, 160);
                btnToggleSource.Enabled = true;
                btnCheckForUpdates.Enabled = false;
                btnCheckForUpdates.Visible = false;

                if (_localUpdatePath != null)
                {
                    string versionText = !string.IsNullOrEmpty(_localUpdateVersion) ? $" v{_localUpdateVersion}" : "";
                    lblSourceInfo.Text = Lang.T("Local", "USB") + $"{versionText}: {Path.GetFileName(_localUpdatePath)}";
                }
                else
                {
                    lblSourceInfo.Text = Lang.T("Local: No AgOpenGPS_*.zip found on USB", "USB: nema datoteke AgOpenGPS_*.zip");
                }
            }

            // Update button text and state
            if (_availableUpdate != null || _localUpdatePath != null)
            {
                btnInstallUpdate.Enabled = !(_isInstalling && _isBusy);
            }
            else
            {
                btnInstallUpdate.Enabled = false;
            }
        }

        private void BtnToggleSource_Click(object sender, EventArgs e)
        {
            // Toggle between Web and Local source
            if (currentSource == _updateSource.Web)
            {
                currentSource = _updateSource.Local;
            }
            else
            {
                currentSource = _updateSource.Web;
            }

            // Re-check for update from new source
            if (currentSource == _updateSource.Local)
            {
                CheckForLocalUpdate();

                // Create ReleaseInfo for local file if found
                if (_localUpdatePath != null)
                {
                    string displayVersion = !string.IsNullOrEmpty(_localUpdateVersion) ? $"v{_localUpdateVersion}" : "Local";
                    _availableUpdate = new ReleaseInfo
                    {
                        TagName = _localUpdateVersion ?? "Local",
                        Name = $"Local File {displayVersion}",
                        Prerelease = false,
                        PublishedAt = File.GetLastWriteTime(_localUpdatePath),
                        HtmlUrl = null
                    };

                    UpdateUIState(true);
                }
                else
                {
                    UpdateUIState(false);
                }
            }
            else
            {
                lblSourceInfo.Text = Lang.T("Web update - Click Check for Updates", "S interneta – klikni Provjeri");
                UpdateUIState(_availableUpdate != null);
            }

            UpdateSourceUI();
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;

            btnCheckForUpdates.Enabled = !busy && !_isInstalling;
            btnInstallUpdate.Enabled = !busy && _availableUpdate != null && !_isInstalling;
            btnViewReleaseNotes.Enabled = !busy && _availableUpdate != null &&
                !string.IsNullOrEmpty(_availableUpdate.Body) && !_isInstalling;
            chkIncludePrerelease.Enabled = !busy && !_isInstalling;

            // Close button changes to Cancel when installing
            if (_isInstalling)
            {
                btnClose.Text = Lang.T("Cancel", "Prekini");
                btnClose.BackColor = System.Drawing.Color.FromArgb(200, 60, 60); // Red
                btnClose.Enabled = true;
            }
            else
            {
                btnClose.Text = busy ? Lang.T("Please wait...", "Pričekaj...") : Lang.T("Close", "Zatvori");
                btnClose.BackColor = System.Drawing.Color.FromArgb(220, 80, 80); // Lighter red
                btnClose.Enabled = !busy;
            }
        }

        private void UpdateUIState(bool hasUpdate)
        {
            btnInstallUpdate.Enabled = hasUpdate && !_isInstalling;

            // Enable View Release Notes button if update has release notes
            btnViewReleaseNotes.Enabled = hasUpdate && _availableUpdate != null &&
                !string.IsNullOrEmpty(_availableUpdate.Body) && !_isInstalling;

            if (hasUpdate && _availableUpdate != null)
            {
                lblLatestVersion.Text = Lang.T($"Latest Version: {_availableUpdate.Version} (New!)", $"Najnovija verzija: {_availableUpdate.Version} (novo!)");
                lblLatestVersion.ForeColor = System.Drawing.Color.FromArgb(27, 151, 160);
            }
            else
            {
                lblLatestVersion.Text = _isUpToDate ? Lang.T($"Latest Version: {_currentVersion} (Up to date)", $"Najnovija verzija: {_currentVersion} (imaš je)") : Lang.T("Latest Version: not checked yet", "Najnovija verzija: još nije provjereno");
                lblLatestVersion.ForeColor = System.Drawing.Color.FromArgb(60, 60, 80);
            }
        }

        private void SetStatus(string message, bool isProgress = false, int progressPercent = 0)
        {
            // Update from UI thread
            if (InvokeRequired)
            {
                Invoke(new Action(() => SetStatus(message, isProgress, progressPercent)));
                return;
            }

            lblStatus.Text = message;
            progressBar1.Visible = isProgress;
            lblProgressPercent.Visible = isProgress;

            if (isProgress)
            {
                progressBar1.Value = progressPercent;
                lblProgressPercent.Text = $"{progressPercent}%";
            }
            else
            {
                progressBar1.Value = 0;
                lblProgressPercent.Text = "0%";
            }
        }

        private async void BtnCheckForUpdates_Click(object sender, EventArgs e)
        {
            await CheckForUpdatesAsync();
        }

        private void BtnViewReleaseNotes_Click(object sender, EventArgs e)
        {
            if (_availableUpdate == null)
                return;

            string notes = !string.IsNullOrEmpty(_availableUpdate.Body)
                ? _availableUpdate.Body
                : Lang.T("No release notes available.", "Nema opisa izdanja.");

            FormReleaseNotes.ShowReleaseNotes(this, "AgOpenGPS Update", _availableUpdate.Version, notes);
        }

        private async System.Threading.Tasks.Task CheckForUpdatesAsync()
        {
            if (_isBusy)
                return;

            try
            {
                SetBusy(true);

                if (currentSource == _updateSource.Web)
                {
                    SetStatus(Lang.T("Checking GitHub releases...", "Provjeravam na internetu..."));
                    bool includePrerelease = chkIncludePrerelease.Checked;
                    var (hasUpdate, releaseInfo, message) = await _updateService.CheckForUpdate(
                        _currentVersion, includePrerelease);

                    _availableUpdate = releaseInfo;
                    _isUpToDate = !hasUpdate && message == UpdateService.UpToDateMessage;

                    if (hasUpdate && releaseInfo != null)
                    {
                        SetStatus(Lang.T($"Update available: {releaseInfo.Version} ({releaseInfo.ReleaseType})", $"Dostupna je nova verzija: {releaseInfo.Version}"));
                        UpdateUIState(true);
                        UpdateSourceUI();
                    }
                    else
                    {
                        SetStatus(message);
                        UpdateUIState(false);
                    }
                }
                else // Local source
                {
                    SetStatus(Lang.T("Checking USB drive...", "Provjeravam USB..."));
                    await Task.Delay(500); // Brief pause for UI update

                    var (found, filePath, version, location, message) = UsbUpdateService.CheckForLocalUpdate();
                    _localUpdatePath = filePath;
                    _localUpdateVersion = version;

                    if (found)
                    {
                        string displayVersion = string.IsNullOrEmpty(version) ? "Local" : $"v{version}";
                        _availableUpdate = new ReleaseInfo
                        {
                            TagName = version ?? "Local",
                            Name = $"Local File {displayVersion}",
                            Prerelease = false,
                            PublishedAt = File.GetLastWriteTime(filePath),
                            HtmlUrl = null
                        };

                        SetStatus(Lang.T($"Local update found: {displayVersion}", $"Nađeno na USB-u: {displayVersion}"));
                        UpdateUIState(true);
                        UpdateSourceUI();
                    }
                    else
                    {
                        SetStatus(Lang.T("No update found on USB drive.", "Na USB-u nema nove verzije."));
                        UpdateUIState(false);
                        UpdateSourceUI();
                    }
                }
            }
            catch (Exception ex)
            {
                SetStatus(Lang.T($"Error: {ex.Message}", $"Greška: {ex.Message}"));
                UpdateUIState(false);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void BtnInstallUpdate_Click(object sender, EventArgs e)
        {
            if (_availableUpdate == null)
                return;

            // Show confirmation dialog FIRST on UI thread
            string updateSource = currentSource == _updateSource.Web ? "GitHub" : "USB";
            string updateInfo = currentSource == _updateSource.Web
                ? $"{_availableUpdate.Version} ({_availableUpdate.ReleaseType})"
                : UsbUpdateService.GetUpdateLocation(_localUpdatePath);

            var result = FormDialog.ShowConfirm(
                this,
                Lang.T("Install Update", "Instaliraj"),
                Lang.T($"Install update from {updateSource}?\n\nSource: {updateInfo}\n\nThis will:\n" +
                    "• Close AgOpenGPS and AgIO\n" +
                    "• Create a backup of your current installation\n" +
                    "• Install the update\n" +
                    "• Restart AgOpenGPS\n\n" +
                    "Do you want to continue?",
                    $"Instalirati novu verziju ({updateSource})?\n\nVerzija: {updateInfo}\n\nProgram će:\n" +
                    "• zatvoriti AgOpenGPS i AgIO\n" +
                    "• spremiti kopiju sadašnje verzije\n" +
                    "• instalirati novu verziju\n" +
                    "• ponovno pokrenuti AgOpenGPS\n\n" +
                    "Nastaviti?"),
                Lang.T("Install", "Instaliraj"),
                Lang.T("Cancel", "Odustani"));

            if (result != DialogResult.OK)
                return;

            // Prepare UI on UI thread BEFORE starting background work
            if (_isBusy)
                return;

            _cancellationTokenSource?.Cancel();
            _cancellationTokenSource = new CancellationTokenSource();

            _isInstalling = true;
            SetBusy(true);
            progressBar1.Visible = true;
            progressBar1.Value = 0;

            // Start installation - runs on background thread, UI updates marshaled via Progress<T>
            await InstallUpdateAsync(_cancellationTokenSource.Token);
        }

        private async System.Threading.Tasks.Task InstallUpdateAsync(CancellationToken token)
        {
            try
            {

                // Step 1: Close applications
                SetStatus(Lang.T("Closing AgOpenGPS and AgIO...", "Zatvaram AgOpenGPS i AgIO..."), true);
                progressBar1.Value = 10;

                var (closed, closeMsg) = await _updateService.CloseApplicationsAsync();
                if (!closed)
                {
                    // Non-fatal warning, continue
                    SetStatus(Lang.T($"Warning: {closeMsg}", $"Upozorenje: {closeMsg}"));
                }

                // Wait for applications to close
                await System.Threading.Tasks.Task.Delay(2000);
                SetStatus(Lang.T("Applications closed", "Programi su zatvoreni"), true, 20);

                // Check for cancellation
                token.ThrowIfCancellationRequested();

                string downloadPath;

                if (currentSource == _updateSource.Web)
                {
                    // Step 2: Download from GitHub
                    string tempDir = Path.Combine(Path.GetTempPath(), "AgOpenGPS_Update");
                    SetStatus(Lang.T("Downloading from GitHub...", "Preuzimam..."), true, 30);

                    var progress = new Progress<double>(percent =>
                    {
                        int overallProgress = 30 + (int)(percent * 0.5); // 30-80% range
                        SetStatus(Lang.T($"Downloading... {(int)percent}%", $"Preuzimam... {(int)percent}%"), true, overallProgress);
                    });

                    var (downloaded, dlPath, downloadMsg) = await _updateService.DownloadUpdate(
                        _availableUpdate, tempDir, progress);

                    token.ThrowIfCancellationRequested();

                    if (!downloaded)
                    {
                        ShowErrorFromBackground(Lang.T("Download Failed", "Preuzimanje nije uspjelo"), Lang.T($"Failed to download update:\n\n{downloadMsg}", $"Nova verzija nije preuzeta:\n\n{downloadMsg}"));
                        _isInstalling = false;
                        SetBusy(false);
                        SetStatus(Lang.T("Download failed", "Preuzimanje nije uspjelo"));
                        return;
                    }

                    downloadPath = dlPath;

                    // Step 3: Install update with progress
                    SetStatus(Lang.T("Installing...", "Instaliram..."), true, 85);
                }
                else
                {
                    // Local file - copy to temp first (like web update)
                    string tempDir = Path.Combine(Path.GetTempPath(), "AgOpenGPS_Update");
                    Directory.CreateDirectory(tempDir);

                    string tempFileName = Path.GetFileName(_localUpdatePath);
                    downloadPath = Path.Combine(tempDir, tempFileName);

                    // Copy with progress
                    SetStatus(Lang.T("Copying from USB...", "Kopiram s USB-a..."), true, 30);

                    try
                    {
                        var fileProgress = new Progress<double>(percent =>
                        {
                            int overallProgress = 30 + (int)(percent * 0.5); // 30-80% range
                            SetStatus(Lang.T($"Copying... {(int)percent}%", $"Kopiram... {(int)percent}%"), true, overallProgress);
                        });

                        await CopyFileWithProgressAsync(_localUpdatePath, downloadPath, fileProgress, token);
                    }
                    catch (Exception ex)
                    {
                        ShowErrorFromBackground(Lang.T("Copy Failed", "Kopiranje nije uspjelo"), Lang.T($"Failed to copy from USB:\n\n{ex.Message}", $"Kopiranje s USB-a nije uspjelo:\n\n{ex.Message}"));
                        _isInstalling = false;
                        SetBusy(false);
                        SetStatus(Lang.T("Copy failed", "Kopiranje nije uspjelo"));
                        return;
                    }

                    SetStatus(Lang.T("Installing...", "Instaliram..."), true, 85);
                }

                // Install update with progress
                var installProgress = new Progress<UpdateService.InstallProgress>(progressInfo =>
                {
                    SetStatus(progressInfo.Phase, true, progressInfo.OverallPercent);
                });

                var (installed, installMsg) = await _updateService.InstallUpdateAsync(
                    downloadPath, _installPath, _currentVersion, installProgress);

                token.ThrowIfCancellationRequested();

                if (!installed)
                {
                    ShowErrorFromBackground(Lang.T("Installation Failed", "Instalacija nije uspjela"), Lang.T($"Failed to install update:\n\n{installMsg}", $"Nova verzija nije instalirana:\n\n{installMsg}"));
                    _isInstalling = false;
                    SetBusy(false);
                    SetStatus(Lang.T("Installation failed", "Instalacija nije uspjela"));
                    return;
                }

                // Clean up temp file (both web and local)
                try
                {
                    if (File.Exists(downloadPath))
                    {
                        File.Delete(downloadPath);
                    }
                }
                catch { }

                // Restart application
                SetStatus(Lang.T("Restarting...", "Ponovno pokrećem..."), true, 100);
                await System.Threading.Tasks.Task.Delay(1000);

                var (restarted, restartMsg) = _updateService.RestartApplication(_installPath);

                // Show success message briefly
                SetStatus(Lang.T("Complete! Restarting...", "Gotovo! Ponovno pokrećem..."));
                await System.Threading.Tasks.Task.Delay(2000);

                // Close updater
                this.Close();
            }
            catch (OperationCanceledException)
            {
                // User cancelled the operation
                _isInstalling = false;
                SetBusy(false);
                SetStatus(Lang.T("Cancelled", "Prekinuto"));
                progressBar1.Visible = false;

                ShowInfoFromBackground(Lang.T("Cancelled", "Prekinuto"), Lang.T("Update was cancelled.", "Ažuriranje je prekinuto."));
            }
            catch (Exception ex)
            {
                _isInstalling = false;
                SetBusy(false);
                SetStatus(Lang.T($"Error: {ex.Message}", $"Greška: {ex.Message}"));
                progressBar1.Visible = false;

                ShowErrorFromBackground(Lang.T("Error", "Greška"), Lang.T($"An error occurred:\n\n{ex.Message}", $"Došlo je do greške:\n\n{ex.Message}"));
            }
        }

        private void ShowErrorFromBackground(string title, string message)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(() => FormDialog.ShowError(this, title, message)));
            }
            else
            {
                FormDialog.ShowError(this, title, message);
            }
        }

        private void ShowInfoFromBackground(string title, string message)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(() => FormDialog.ShowInfo(this, title, message)));
            }
            else
            {
                FormDialog.ShowInfo(this, title, message);
            }
        }

        private async System.Threading.Tasks.Task CopyFileWithProgressAsync(
            string sourcePath, string destPath, IProgress<double> progress, CancellationToken token)
        {
            const int bufferSize = 1024 * 1024; // 1MB buffer

            using (var sourceStream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.SequentialScan))
            using (var destStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, FileOptions.WriteThrough))
            {
                long totalBytes = sourceStream.Length;
                long copiedBytes = 0;
                byte[] buffer = new byte[bufferSize];

                int bytesRead;
                while ((bytesRead = await sourceStream.ReadAsync(buffer, 0, buffer.Length, token)) > 0)
                {
                    await destStream.WriteAsync(buffer, 0, bytesRead, token);
                    copiedBytes += bytesRead;

                    double percent = (double)copiedBytes / totalBytes * 100.0;
                    progress.Report(percent);
                }
            }
        }

        private void BtnCancel_Click(object sender, EventArgs e)
        {
            if (_isInstalling)
            {
                // Cancel the ongoing operation
                _cancellationTokenSource?.Cancel();
                SetStatus(Lang.T("Cancelling...", "Prekidam..."));
            }
            else if (_isBusy)
            {
                // Busy but not installing - can't cancel
                FormDialog.ShowInfo(this, Lang.T("Please Wait", "Pričekaj"), Lang.T("Please wait for the current operation to complete.", "Pričekaj da se trenutna radnja završi."));
            }
            else
            {
                // Just close the form
                this.Close();
            }
        }
    }
}
