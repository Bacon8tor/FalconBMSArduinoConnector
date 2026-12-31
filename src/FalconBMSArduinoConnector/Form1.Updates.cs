using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using FalconBMSArduinoConnector.Updates;
using MetroFramework.Controls;
using MetroFramework.Forms;
using Velopack;

namespace FalconBMSArduinoConnector
{
    // Update checks: one at startup, plus the button in Settings.
    public partial class FalconBMSArduinoConnector : MetroForm
    {
        private UpdateService updateService;
        private bool checkForUpdates = true;
        private UpdateInfo pendingUpdate;   // found at startup, waiting for a good moment to ask
        private bool updateDialogOpen;

        private string CurrentVersion => GetType().Assembly.GetName().Version.ToString(3);

        private UpdateService Updater => updateService ?? (updateService = new UpdateService());

        private async void CheckForUpdatesAtStartup()
        {
            if (!checkForUpdates) return;
            try
            {
                if (!Updater.IsInstalled) return;
                pendingUpdate = await Updater.CheckAsync();
            }
            catch (Exception ex)
            {
                // Offline or rate-limited is normal at startup and not worth a popup
                Debug.WriteLine("Update check failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Called from the status timer. Holds the prompt while a sim is running, so it never
        /// lands on top of a flight, and while minimised, where it would go unseen.
        /// </summary>
        private void PromptForPendingUpdate()
        {
            if (pendingUpdate == null || updateDialogOpen) return;
            if (sim.IsRunning || WindowState == FormWindowState.Minimized || !Visible) return;

            var update = pendingUpdate;
            pendingUpdate = null;   // ask once per launch
            ShowUpdateDialog(update);
        }

        private void ShowUpdateDialog(UpdateInfo update)
        {
            if (updateDialogOpen) return;
            updateDialogOpen = true;
            try
            {
                using (var dialog = new UpdateDialog(Updater, update, CurrentVersion, Theme, Style))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                }
                Updater.ApplyOnExit(update);
                Application.Exit();   // runs Form_Closing: closes ports, saves tabs and settings
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not install the update: " + ex.Message);
            }
            finally
            {
                updateDialogOpen = false;
            }
        }

        private void AddUpdateSettings(int top)
        {
            metroSettingsPanel.Controls.Add(new MetroLabel
            {
                Text = "Version:",
                Location = new Point(20, top)
            });
            metroSettingsPanel.Controls.Add(new MetroLabel
            {
                Text = CurrentVersion,
                Location = new Point(150, top),
                Width = 150
            });

            var startupCheckBox = new MetroCheckBox
            {
                Text = "Check for updates at startup",
                Location = new Point(150, top + 30),
                Width = 250,
                Checked = checkForUpdates
            };
            startupCheckBox.CheckedChanged += (s, e) =>
            {
                checkForUpdates = startupCheckBox.Checked;
                SaveSettings();
            };
            metroSettingsPanel.Controls.Add(startupCheckBox);

            var status = new MetroLabel
            {
                Location = new Point(310, top + 62),
                Width = 400
            };
            var checkButton = new MetroButton
            {
                Text = "Check for updates",
                Location = new Point(150, top + 60),
                Width = 150
            };
            checkButton.Click += async (s, e) =>
            {
                checkButton.Enabled = false;
                status.Text = "Checking...";
                try
                {
                    if (!Updater.IsInstalled)
                    {
                        status.Text = "Updates need the installed version of FBAC.";
                        return;
                    }
                    var update = await Updater.CheckAsync();
                    status.Text = update == null ? "FBAC is up to date." : "";
                    if (update != null)
                    {
                        pendingUpdate = null;
                        ShowUpdateDialog(update);
                    }
                }
                catch (Exception ex)
                {
                    status.Text = "Check failed: " + ex.Message;
                }
                finally
                {
                    if (!checkButton.IsDisposed) checkButton.Enabled = true;
                }
            };
            metroSettingsPanel.Controls.Add(checkButton);
            metroSettingsPanel.Controls.Add(status);
        }
    }
}
