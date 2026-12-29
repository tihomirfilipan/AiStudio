using Microsoft.Web.WebView2.Core;
using Newtonsoft.Json.Linq;
using System;

namespace AgOpenGPS.Forms.Field
{
    /// <summary>The AutoRouter page without a window: plans the fields it is sent and stores the plans for the window, or turns the open plan round.</summary>
    public sealed class AutoRouterWorker : IDisposable
    {
        private static readonly IntPtr MessageOnlyParent = new IntPtr(-3);   // HWND_MESSAGE

        private readonly string fieldsJson;
        private CoreWebView2Controller controller;
        private bool isDisposed;

        /// <summary>id of the field, "new", "stored" or "error: ...", time in ms</summary>
        public event Action<string, string, int> Planned;
        /// <summary>recorded path, tracks and headland of a field that was asked for with "give"</summary>
        public event Action<string, string, string> PlanReady;
        public event Action Finished;
        /// <summary>text of the recorded path, error</summary>
        public event Action<string, string> Turned;
        public event Action<Exception> Failed;

        public AutoRouterWorker(string fieldsJson)
        {
            this.fieldsJson = fieldsJson;
        }

        public async void Start()
        {
            try
            {
                CoreWebView2Environment env = await FormAutoRouter.CreateEnvironment();
                if (isDisposed) return;
                CoreWebView2Controller c = await env.CreateCoreWebView2ControllerAsync(MessageOnlyParent);
                if (isDisposed)
                {
                    c.Close();
                    return;
                }
                controller = c;
                c.IsVisible = false;
                c.CoreWebView2.WebMessageReceived += PageMessage;
                FormAutoRouter.OpenPage(c.CoreWebView2);
            }
            catch (Exception ex)
            {
                if (!isDisposed) Failed?.Invoke(ex);
            }
        }

        private void PageMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (isDisposed) return;
            try
            {
                if (!FormAutoRouter.IsFromPage(e)) return;
                JObject m = JObject.Parse(e.WebMessageAsJson);
                string type = (string)m["type"];
                if (type == "ready") controller.CoreWebView2.PostWebMessageAsJson(fieldsJson);
                else if (type == "planned") Planned?.Invoke((string)m["id"], (string)m["state"], (int)m["ms"]);
                else if (type == "plan") PlanReady?.Invoke((string)m["recPath"], (string)m["tracks"], (string)m["headland"]);
                else if (type == "turned") Turned?.Invoke((string)m["recPath"], (string)m["error"]);
                else if (type == "done") Finished?.Invoke();
            }
            catch (Exception ex)
            {
                Failed?.Invoke(ex);
            }
        }

        public void Dispose()
        {
            if (isDisposed) return;
            isDisposed = true;
            controller?.Close();
            controller = null;
        }
    }
}
