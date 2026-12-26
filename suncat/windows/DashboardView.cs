/**
 * @file DashboardView.cs
 * @brief Private WebView2 window bound to Suncat's authenticated local HTTPS endpoint.
 */
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Suncat {
    /** @brief Do not share browser state, certificate decisions or login information with other apps. */
    internal sealed class DashboardView : IDashboard {
        private readonly WebView2 view; ///< Managed browser, created only on explicit open.
        private readonly DashboardFrame frame; ///< Keeps the live browser during a login challenge.
        private string destination; ///< Fixed local route selected by the launcher at open time.
        private readonly string profile; ///< Suncat-only WebView2 data directory.
        private readonly Action<string> failure, pairing; ///< Fixed UI actions. No host objects exposed to JavaScript.
        private DashboardPin pin; ///< Bound to this window's specific Sunshine listener.
        private bool failed, disposed; ///< No more messages after the pin fails or the window closes.
        public Control Control { get { return frame; } } ///< Content of the dashboard window.

        /** @brief Create the empty control before any browser content can start loading. */
        internal DashboardView(Package paths, Action<string> onError, Action<string> onPairing) {
            profile = Package.SafePath(paths.Root, "dashboard-profile");
            failure = onError;
            pairing = onPairing;
            view = new WebView2 { Dock = DockStyle.Fill, AccessibleName = "Suncat dashboard",
                DefaultBackgroundColor = Color.FromArgb(17, 21, 27), AllowExternalDrop = false };
            frame = new DashboardFrame(view, RetryLogin);
        }

        /** @brief Retry only after the user's click, never by timer or by following an HTTP response URL. */
        private void RetryLogin() {
            if (disposed || failed) return;
            if (pin == null || !pin.Allows(destination)) { Fail(DashboardPin.Mismatch); return; }
            try { view.CoreWebView2.Navigate(destination); }
            catch (InvalidOperationException) { Fail("Close and reopen the dashboard to sign in again."); }
            catch (COMException) { Fail("Close and reopen the dashboard to sign in again."); }
        }

        /** @brief Surface a single recoverable error without an interstitial, bypass button or redirect. */
        private void Fail(string message) {
            if (failed || disposed) return;
            failed = true;
            failure(message);
        }

        /** @brief The expected self-signed leaf can have an unknown issuer and the wrong DNS name only. */
        private static bool SelfSigned(CoreWebView2WebErrorStatus status) {
            return status == CoreWebView2WebErrorStatus.CertificateIsInvalid ||
                status == CoreWebView2WebErrorStatus.CertificateCommonNameIsIncorrect;
        }

        /** @brief Allow this one public certificate for 127.0.0.1:48190 in this private session only. */
        private void VerifyServer(object sender, CoreWebView2ServerCertificateErrorDetectedEventArgs e) {
            e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
            if (disposed || failed) return;
            try {
                if (SelfSigned(e.ErrorStatus) && e.ServerCertificate != null &&
                    pin.Matches(e.RequestUri, e.ServerCertificate.ToPemEncoding())) {
                    e.Action = CoreWebView2ServerCertificateErrorAction.AlwaysAllow;
                    return;
                }
            } catch (COMException) { /* A lost viewer or certificate cannot authorize access. */ }
            Fail(DashboardPin.Mismatch);
        }

        /** @brief Restrict all page requests and browser prompts to the same verified process and origin. */
        public async Task Open(DashboardPin identity, string route) {
            pin = identity;
            destination = HostConfig.Dashboard + route;
            if (!pin.Allows(destination)) throw new InvalidDataException(DashboardPin.Mismatch);
            var environment = await CoreWebView2Environment.CreateAsync(null, profile);
            if (disposed) return;
            var options = environment.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            options.ProfileName = "Suncat";
            await view.EnsureCoreWebView2Async(environment, options);
            if (disposed) return;
            var web = view.CoreWebView2;
            if (!web.Profile.IsInPrivateModeEnabled) throw new InvalidOperationException("The dashboard needs a private WebView2 window.");
            await web.ClearServerCertificateErrorActionsAsync();
            if (disposed) return;
            web.Settings.AreHostObjectsAllowed = false;
            web.Settings.IsPasswordAutosaveEnabled = false;
            web.Settings.IsGeneralAutofillEnabled = false;
            web.Settings.IsStatusBarEnabled = false;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.Settings.IsBuiltInErrorPageEnabled = false;
            web.Settings.IsWebMessageEnabled = true;
            web.NewWindowRequested += (s, e) => e.Handled = true;
            web.LaunchingExternalUriScheme += (s, e) => e.Cancel = true;
            web.PermissionRequested += (s, e) => e.State = CoreWebView2PermissionState.Deny;
            web.FrameNavigationStarting += (s, e) => e.Cancel = true;
            web.NavigationStarting += (s, e) => {
                if (failed || !pin.Allows(e.Uri)) {
                    e.Cancel = true;
                    Fail(DashboardPin.Mismatch);
                }
            };
            web.BasicAuthenticationRequested += (s, e) => {
                // Let the runtime present its own login dialog. The launcher never reads credentials.
                if (disposed || failed || !DashboardNavigation.MayPrompt(pin, e.Uri, e.Challenge)) {
                    e.Cancel = true;
                    Fail("Blocked an unexpected sign-in request. Close and reopen the dashboard.");
                }
            };
            web.ServerCertificateErrorDetected += VerifyServer;
            web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            web.WebResourceRequested += (s, e) => {
                string uri = e.Request.Uri;
                if (!failed && (pin.Allows(uri) || uri.StartsWith("data:", StringComparison.Ordinal) ||
                    uri.StartsWith("blob:" + HostConfig.Dashboard, StringComparison.Ordinal))) return;
                e.Response = environment.CreateWebResourceResponse(null, 403, "Blocked", "");
            };
            web.DownloadStarting += (s, e) => {
                // The Deck shortcut is a browser-created file. Never launch a download.
                if (failed || !pin.Allows(web.Source) || !e.DownloadOperation.Uri.StartsWith("blob:" + HostConfig.Dashboard, StringComparison.Ordinal) ||
                    !e.ResultFilePath.EndsWith(".sh", StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
            };
            web.WebMessageReceived += (s, e) => {
                if (failed || !pin.Allows(e.Source)) return;
                try {
                    string text = e.TryGetWebMessageAsString();
                    if (text != null && text.Length <= 256) pairing(text);
                } catch (ArgumentException) { /* Only the narrow string protocol is supported. */ }
                  catch (COMException) { /* Non-string message. */ }
            };
            web.NavigationCompleted += (s, e) => {
                if (disposed || failed) return;
                // WebView2 reports unsuccessful navigation BEFORE either a certificate decision or a Basic prompt.
                var status = e.WebErrorStatus;
                if (!frame.Complete(e.IsSuccess, e.HttpStatusCode,
                    status == CoreWebView2WebErrorStatus.ValidAuthenticationCredentialsRequired,
                    SelfSigned(status) || status == CoreWebView2WebErrorStatus.OperationCanceled))
                    Fail("Couldn’t open the dashboard. Check the launcher for the host status, then try again.");
            };
            web.ProcessFailed += (s, e) => Fail("The dashboard window stopped responding. Close and reopen it from Suncat.");
            web.Navigate(destination);
        }

        /** @brief Only fixed-format UI requests may be sent back to the pinned page. */
        private void Send(string text) {
            if (disposed || failed) return;
            try {
                var web = view.CoreWebView2;
                if (web != null && pin.Allows(web.Source)) web.PostWebMessageAsString(text);
            } catch (InvalidOperationException) { /* Already closed. */ }
              catch (COMException) { /* Already closed. */ }
        }

        /** @brief Request an authenticated, read-only refresh with no credentials in the launcher. */
        public void CheckPairing() { Send("check-pairing"); }

        /** @brief Revalidate the exact request in the page. Never submit a PIN from native code. */
        public void Review(string id) { Send("review-pairing:" + id); }

        /** @brief Release the private session when the dashboard closes. */
        public void Dispose() { disposed = true; frame.Dispose(); }
    }
}
