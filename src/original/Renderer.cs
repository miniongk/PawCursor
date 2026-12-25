using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

partial class DesktopCat
{
    CoreWebView2Controller controller;
    CoreWebView2 view;
    bool loaded;
    int networkRequests;
    const string page = @"<!DOCTYPE html><meta charset=utf-8>
    <meta http-equiv='Content-Security-Policy' content=""default-src 'none'; connect-src 'none'; base-uri 'none'; form-action 'none';"">";
    static string Resource(string name)
    {
        using (var stream = typeof(DesktopCat).Assembly.GetManifestResourceStream(name))
        {
            if (stream == null)
                throw new InvalidDataException("缺少内置资源 " + name);
            using (var reader = new StreamReader(stream))
                return reader.ReadToEnd();
        }
    }

    void EndRenderer()
    {
        if (controller != null)
            controller.Close();
    }
    async Task BeginRenderer()
    {
        string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PawCursor", test ? "OfflineCheck" : "Offline");
        var options = new CoreWebView2EnvironmentOptions("--disable-background-networking");
        var env = await CoreWebView2Environment.CreateAsync(null, profile, options);
        if (IsDisposed)
            throw new ObjectDisposedException("Window");
        controller = await env.CreateCoreWebView2ControllerAsync(Handle);
        controller.IsVisible = false;
        controller.Bounds = new Rectangle(0, 0, 4, 4);
        view = controller.CoreWebView2;
        view.IsMuted = true;
        view.Settings.AreHostObjectsAllowed = false;
        view.Settings.IsWebMessageEnabled = false;
        view.Settings.AreDefaultScriptDialogsEnabled = false;
        view.PermissionRequested += (s, a) => a.State = CoreWebView2PermissionState.Deny;
        view.NewWindowRequested += (s, a) => a.Handled = true;
        view.NavigationStarting += (s, a) => { if (loaded || a.Uri != "about:blank" && !a.Uri.StartsWith("data:text/html")) a.Cancel = true; };
        view.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        view.WebResourceRequested += (s, a) =>
        {
            networkRequests++;
            a.Response = env.CreateWebResourceResponse(null, 403, "Denied", "");
        };
        if (test)
        {
            await view.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
            await view.CallDevToolsProtocolMethodAsync("Network.setCacheDisabled", "{\"cacheDisabled\":true}");
            await view.CallDevToolsProtocolMethodAsync("Network.emulateNetworkConditions",
                "{\"offline\":true,\"latency\":0,\"downloadThroughput\":0,\"uploadThroughput\":0}");
        }

        var navigation = new TaskCompletionSource<bool>();
        view.NavigationCompleted += (s, e) => navigation.TrySetResult(e.IsSuccess);
        view.NavigateToString(page);
        if (!await navigation.Task)
            throw new Exception("无法打开本地画布");
        if (test && await view.ExecuteScriptAsync("navigator.onLine") != "false")
            throw new Exception("离线检测失败");
        if (await view.ExecuteScriptAsync(Resource("Animation.js") + "\n;" + Resource("Bridge.js")) != "true")
            throw new Exception("动画初始化失败");
        loaded = true;
        tray.Text = "PawCursor · 右键设置，双击退出";
    }
    static int Number(string value)
    {
        return int.Parse(value, CultureInfo.InvariantCulture);
    }
    async Task<Pose> Render(Input i)
    {
        string command = String.Format(CultureInfo.InvariantCulture, "paintCat({0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},'{15}')",
            i.pointer.X - area.X, i.pointer.Y - area.Y, area.Width, area.Height, dpi, scale, side, coat,
            i.press, i.scroll, i.reset ? 1 : 0, test ? i.time * 1000 : -1, i.grab ? 1 : 0, i.busy ? 1 : 0, i.volume, i.demo);
        string result = await view.ExecuteScriptAsync(command);
        if (IsDisposed || !ready || paused)
            return null;
        if (networkRequests != 0)
            throw new Exception("意外的渲染器请求");
        string[] parts = result.Trim('"').Split('|');
        if (parts.Length != 8)
            throw new Exception("无法读取动画帧 " + i.demo + " " + count);
        var pose = new Pose
        {
            origin = new Point(area.X + Number(parts[0]), area.Y + Number(parts[1])),
            state = parts[2],
            hit = Number(parts[3]),
            voice = parts[4] == "1"
        };
        if (parts[5] != "")
            pose.ball = new PointF(Number(parts[5]), Number(parts[6]));
        using (var stream = new MemoryStream(Convert.FromBase64String(parts[7])))
        using (var frame = new Bitmap(stream))
        using (var g = Graphics.FromImage(bitmap))
        {
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.DrawImageUnscaled(frame, 0, 0);
        }
        return pose;
    }
}
