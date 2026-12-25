using AgLibrary.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AgOpenGPS.Forms.Field
{
    /// <summary>Window with the AutoRouter page. OK: the plan is in RecPathText and TracksText.</summary>
    public class FormAutoRouter : Form
    {
        // made-up name, the page is served from the program folder and never from the internet
        private const string PageHost = "autorouter.example";

        private readonly WebView2 web = new WebView2 { Dock = DockStyle.Fill };
        private readonly string fieldJson;

        public string RecPathText { get; private set; }
        public string TracksText { get; private set; }
        public string HeadlandText { get; private set; }

        public FormAutoRouter(object field)
        {
            fieldJson = JsonConvert.SerializeObject(field);
            Text = "AutoRouter";
            BackColor = Color.FromArgb(29, 33, 39);
            ShowInTaskbar = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1000, 640);
            WindowState = FormWindowState.Maximized;
            Controls.Add(web);
            Load += (s, e) => StartPage();
        }

        private async void StartPage()
        {
            try
            {
                string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AutoRouter");
                string page = Path.Combine(folder, "AutoRouter.html");
                if (!File.Exists(page)) throw new FileNotFoundException(page);

                // the settings of the page are kept here
                string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgOpenGPS", "AutoRouter");
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, data);
                if (IsDisposed) return;
                await web.EnsureCoreWebView2Async(env);
                if (IsDisposed) return;

                CoreWebView2 core = web.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.SetVirtualHostNameToFolderMapping(PageHost, folder, CoreWebView2HostResourceAccessKind.DenyCors);
                core.WebMessageReceived += PageMessage;
                // the time of the file: after an update the old page is not taken from the cache
                core.Navigate("https://" + PageHost + "/AutoRouter.html?v=" + File.GetLastWriteTimeUtc(page).Ticks);
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                Log.EventWriter("AutoRouter window: " + ex);
                string msg = ex is WebView2RuntimeNotFoundException
                    ? FormGPS.T("Microsoft Edge WebView2 Runtime is missing on this computer. Install it from the Microsoft page and open the AutoRouter again.",
                        "Na ovom računalu nema Microsoft Edge WebView2 Runtime. Instalirajte ga s Microsoftove stranice i ponovno otvorite AutoRouter.")
                    : FormGPS.T("The AutoRouter could not be opened: ", "AutoRouter se nije otvorio: ") + ex.Message;
                FormDialog.Show("AutoRouter", msg, DialogSeverity.Error);
                DialogResult = DialogResult.Cancel;
            }
        }

        private void PageMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                if (!Uri.TryCreate(e.Source, UriKind.Absolute, out Uri from) || from.Host != PageHost) return;
                JObject m = JObject.Parse(e.WebMessageAsJson);
                string type = (string)m["type"];
                if (type == "ready")
                {
                    web.CoreWebView2.PostWebMessageAsJson(fieldJson);
                }
                else if (type == "save")
                {
                    RecPathText = (string)m["recPath"];
                    TracksText = (string)m["tracks"];
                    HeadlandText = (string)m["headland"];
                    DialogResult = DialogResult.OK;
                }
            }
            catch (Exception ex)
            {
                Log.EventWriter("AutoRouter message: " + ex);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) web.Dispose();
            base.Dispose(disposing);
        }
    }
}
