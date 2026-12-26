/**
 * @file UpdateWindow.cs
 * @brief An explicit choice to check, download a verified release or repair only the current host.
 */
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Suncat {
    /** @brief All update and repair actions stay under the signed-in user's account. */
    internal sealed class UpdateWindow : Surface {
        private readonly UpdateStore store; ///< Same store as the main launcher.
        private readonly Label version, summary, detail; ///< Installed release, current state and progress.
        private readonly CheckBox automatic; ///< Consent to metadata checks, never automatic installs.
        private readonly Button check, download, repair, done; ///< Explicit actions.
        private readonly bool running, installed; ///< Repair requires an idle host folder.
        private CancellationTokenSource work; ///< Cancellation applies only to the active request.
        internal Release Available { get; private set; } ///< Verified result if newer.
        internal string Result { get; private set; } ///< Last check message.
        internal bool Repair { get; private set; } ///< Confirmed repair request returned to the launcher.

        /** @brief Construct without network activity. A manual check always requires its own click. */
        internal UpdateWindow(UpdateStore updates, Release newer, string last, bool busy, bool exists) :
                base(510, 535, "Suncat · Updates and repair") {
            store = updates;
            Available = newer;
            Result = last;
            running = busy;
            installed = exists;
            Caption("Updates and repair", 26, 21, 460, 40, 24, Ink, true);
            version = Caption("Suncat " + Program.Release + "   ·   Windows x64", 28, 64, 454, 26, 14, Muted);
            summary = Caption("", 28, 107, 454, 31, 18, Ink, true);
            detail = Caption("", 28, 144, 456, 60, 14, Muted);
            check = ActionButton("Check now", 26, 210, 192, 44, Check);
            download = ActionButton("Update", 229, 210, 255, 44, Download, true);
            automatic = Toggle("Check for updates when Suncat opens", 29, 275, 450);
            automatic.Checked = store.CheckOnOpen;
            automatic.CheckedChanged += ToggleChecks;
            Caption("Suncat checks GitHub for a signed release. You choose when to download it.", 71, 307, 412, 49, 14, Muted);
            Caption("Repair Sunshine", 28, 372, 450, 26, 17, Ink, true);
            Caption(!installed ? "Install the host first to use repair." : running ?
                "Stop the host or local dashboard before repairing. Your game will stay connected until you choose to stop." :
                "Restore verified host files and dashboard assets. Your account, settings and paired devices stay on this PC.",
                28, 403, 454, 55, 14, Muted);
            repair = ActionButton("Repair host", 26, 467, 196, 44, RepairClick);
            done = ActionButton("Done", 322, 467, 162, 44, delegate { Close(); });
            CancelButton = done;
            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (work != null && e.CloseReason == CloseReason.UserClosing) {
                    work.Cancel();
                    e.Cancel = true;
                }
            };
            RefreshState();
            ResumeLayout();
        }

        /** @brief Do not block starting the installed version on network or signature failure. */
        private void RefreshState() {
            Version waiting = store.Waiting();
            if (Available != null && !store.CanStage(Available, Release.Running)) Available = null;
            version.Text = "Suncat " + Program.Release + "   ·   Windows x64";
            summary.Text = Available != null ? "Suncat " + Available.Number + " is available" :
                waiting != null ? "Suncat " + waiting + " is ready" : "Installed on this PC";
            detail.Text = Available != null ? "The release signature is valid. Suncat checks the download before saving it for your next launch." :
                waiting != null ? (running ? "Stop the host when you finish playing. Close and reopen the same Suncat launcher to apply the update." :
                "Close Suncat and reopen the same launcher to apply the update. Your previous version stays available.") :
                Result ?? "Choose Check now to look for a newer release. No game or device information is sent.";
            detail.ForeColor = Muted;
            check.Enabled = repair.Enabled = download.Enabled = automatic.Enabled = true;
            download.Text = Available == null ? "Update" : "Update to " + Available.Number;
            download.Enabled = Available != null;
            repair.Enabled = installed && !running;
            done.Text = "Done";
        }

        /** @brief Merge a background result without changing an in-progress download or accepting a downgrade. */
        internal void CheckedOnOpen(Release release, string message) {
            if (work != null || IsDisposed) return;
            if (release != null && (Available == null || release.Number > Available.Number)) Available = release;
            if (Result == null) Result = message;
            try { RefreshState(); }
            catch (Exception) { detail.Text = "Couldn’t read saved updates. Your installed version is unchanged."; }
        }

        /** @brief Apply only the local check preference. */
        private void ToggleChecks(object sender, EventArgs args) {
            try { store.CheckOnOpen = automatic.Checked; }
            catch (Exception) {
                automatic.CheckedChanged -= ToggleChecks;
                automatic.Checked = !automatic.Checked;
                automatic.CheckedChanged += ToggleChecks;
                detail.ForeColor = Warn;
                detail.Text = "Suncat couldn’t save the update preference.";
            }
        }

        /** @brief Cancel safely and distinguish verification failures from a temporary outage. */
        private async Task Run(Func<CancellationToken, Task> job, string message) {
            if (work != null) return;
            work = new CancellationTokenSource();
            check.Enabled = repair.Enabled = download.Enabled = automatic.Enabled = false;
            summary.Text = message;
            detail.Text = "Your installed version is unchanged.";
            detail.ForeColor = Muted;
            done.Text = "Cancel";
            string error = null;
            try { await job(work.Token); }
            catch (InvalidDataException ex) { error = ex.Message; }
            catch (System.Runtime.InteropServices.COMException) { error = "Windows didn’t approve the file. Check Windows Security before trying again."; }
            catch (Exception) {
                error = work.IsCancellationRequested ? "Canceled. Your installed version is unchanged." :
                    "The update couldn’t finish. Check your network and available disk space, then retry.";
            } finally {
                work.Dispose();
                work = null;
                if (!IsDisposed) {
                    RefreshState();
                    if (error != null) { detail.Text = error; detail.ForeColor = Warn; }
                }
            }
        }

        /** @brief Read only the signed release record when requested. */
        private async void Check(object sender, EventArgs args) {
            await Run(async token => {
                var result = await Release.CheckOnline(token);
                Available = store.CanStage(result, Release.Running) ? result : null;
                Result = Available == null ? "Checked just now. You have the latest release." : null;
            }, "Checking for updates…");
        }

        /** @brief The only invocation of executable download in the app is a user click. */
        private async void Download(object sender, EventArgs args) {
            if (Available == null) return;
            var progress = new Progress<int>(n => {
                if (work != null && !IsDisposed) detail.Text = n < 100 ? "Downloading   " + n + "%" : "Checking the file with Windows…";
            });
            await Run(token => store.Download(Available, ((IProgress<int>)progress).Report, token), "Getting Suncat " + Available.Number + "…");
        }

        /** @brief Require separate approval before replacing managed host files. */
        private void RepairClick(object sender, EventArgs args) {
            if (running || !installed || work != null) return;
            if (MessageBox.Show(this, "Restore the original Sunshine files from the verified 36 MiB package? Suncat will keep your settings and leave the host stopped.",
                "Repair host", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Repair = true;
            Close();
        }
    }
}
