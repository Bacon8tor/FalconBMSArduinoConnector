using System;
using System.Drawing;
using System.Windows.Forms;
using MetroFramework;
using MetroFramework.Controls;
using MetroFramework.Forms;
using Velopack;

namespace FalconBMSArduinoConnector.Updates
{
    /// <summary>
    /// "Update now" / "Later". Returns DialogResult.OK once the update is downloaded and ready to
    /// apply, so the caller only has to hand over to the updater and exit.
    /// </summary>
    internal sealed class UpdateDialog : MetroForm
    {
        private readonly UpdateService service;
        private readonly UpdateInfo update;
        private readonly MetroLabel message;
        private readonly MetroProgressBar progress;
        private readonly MetroButton updateButton;
        private readonly MetroButton laterButton;
        private bool downloading;

        public UpdateDialog(UpdateService service, UpdateInfo update, string currentVersion,
            MetroThemeStyle theme, MetroColorStyle style)
        {
            this.service = service;
            this.update = update;

            Text = "Update available";
            Theme = theme;
            Style = style;
            ClientSize = new Size(460, 210);
            StartPosition = FormStartPosition.CenterParent;
            Resizable = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;

            message = new MetroLabel
            {
                Text = $"FBAC {update.TargetFullRelease.Version} is available (you have {currentVersion}).\n" +
                       "Updating closes FBAC, disconnects any Arduinos and reopens it.",
                Location = new Point(23, 65),
                Size = new Size(414, 60),
                Theme = theme,
                Style = style
            };
            progress = new MetroProgressBar
            {
                Location = new Point(23, 130),
                Size = new Size(414, 14),
                Visible = false,
                Theme = theme,
                Style = style
            };
            updateButton = new MetroButton
            {
                Text = "Update now",
                Location = new Point(217, 160),
                Size = new Size(105, 28),
                Theme = theme,
                Style = style
            };
            laterButton = new MetroButton
            {
                Text = "Later",
                Location = new Point(332, 160),
                Size = new Size(105, 28),
                DialogResult = DialogResult.Cancel,
                Theme = theme,
                Style = style
            };
            updateButton.Click += UpdateButton_Click;

            Controls.AddRange(new Control[] { message, progress, updateButton, laterButton });
            CancelButton = laterButton;
        }

        private async void UpdateButton_Click(object sender, EventArgs e)
        {
            downloading = true;
            updateButton.Enabled = laterButton.Enabled = false;
            message.Text = "Downloading...";
            progress.Value = 0;
            progress.Visible = true;

            try
            {
                await service.DownloadAsync(update, ReportProgress);
                downloading = false;
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                downloading = false;
                message.Text = "The download failed: " + ex.Message;
                progress.Visible = false;
                updateButton.Text = "Try again";
                updateButton.Enabled = laterButton.Enabled = true;
            }
        }

        private void ReportProgress(int percent)
        {
            // Raised from a download thread
            if (!IsHandleCreated || IsDisposed) return;
            BeginInvoke((Action)(() => progress.Value = Math.Max(0, Math.Min(100, percent))));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Only the user's own close is held back; Windows shutdown and app exit go through.
            if (downloading && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }
    }
}
