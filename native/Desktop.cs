using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Forms = System.Windows.Forms;

internal static class Resources {
    public static Stream Open(string name) {
        return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
    }
    public static string Read(string name) {
        using (var reader = new StreamReader(Open(name))) return reader.ReadToEnd();
    }
}

internal sealed class Labels {
    static readonly string[] codes = {"en","ja","ko","zh-CN"};
    static readonly Dictionary<string,string[]> words =
        new JavaScriptSerializer().Deserialize<Dictionary<string,string[]>>(Resources.Read("Languages.json"));
    public int Index { get; private set; }
    public string Code { get { return codes[Index]; } }
    public Labels(string language) {
        if (String.IsNullOrEmpty(language) || language == "auto") {
            language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            if (language == "zh") language = "zh-CN";
        }
        Index = Math.Max(0,Array.IndexOf(codes,language));
    }
    public string this[string key] {
        get { return words.ContainsKey(key) ? words[key][Index] : key; }
    }
    public static Labels Current() {
        string language = null;
        try {
            var config = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText("config.json"));
            if (config.ContainsKey("uiLanguage")) language = config["uiLanguage"] as string;
        } catch (Exception) { /* The panel reports invalid configuration. */ }
        return new Labels(language);
    }
}

internal class Entry {
    public string id, agent, intent, kind, status, source;
    public string[] reasons;
    public long createdAt;
}
internal class Model {
    public bool enabled, autoGames;
    public string mode, language, error;
    public string[] games, excluded, disabled;
    public ManualGame[] manualGames;
    public Entry[] recent;
}
internal class ManualGame {
    public string id, name;
}
internal class DesktopPreferences {
    public bool startWithWindows, desktopShortcut, openAfterInstall, requireTray, startupConflict, desktopConflict;
    public string error;
}
internal class AgentIntegration {
    public string agent, hook;
    public bool detected, skill;
}
internal class AgentSetupResult {
    public AgentIntegration[] agents;
    public string error, detail;
}
internal class AppInfo {
    public bool supported;
    public string current, latest, state, detail;
}
internal class SkillCheck {
    public string detail;
    public int available, current, preserved, missing;
}
internal class UpdateResult {
    public AppInfo app;
    public SkillCheck skillCheck;
    public string error, current, restart;
    public bool changed;
    public int skills, updated, currentSkills, preserved, missing;
}

internal static class Bridge {
    public static Model Send(object edit) {
        return Request<Model>(edit,12000);
    }
    public static UpdateResult Updates(string action) {
        return Request<UpdateResult>(new {action=action},action=="updates"?45000:120000);
    }
    public static DetectionStatus Inspect() {
        return Request<DetectionStatus>(new {action="inspect"},5000);
    }
    public static DesktopPreferences Preferences(object edit) {
        return Request<DesktopPreferences>(edit,45000);
    }
    public static AgentSetupResult Agents(string[] selected) {
        return Request<AgentSetupResult>(new {action=selected==null?"agents":"installAgents",agents=selected},45000);
    }
    static T Request<T>(object edit,int timeout) {
        var json = new JavaScriptSerializer { MaxJsonLength = 8388608 };
        var start = new ProcessStartInfo {
            FileName = Environment.GetEnvironmentVariable("NOTNOW_NODE"),
            Arguments = "\"" + Environment.GetEnvironmentVariable("NOTNOW_BRIDGE") + "\"",
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
        };
        start.EnvironmentVariables["NOTNOW_RUNNING_GUI"] = Assembly.GetExecutingAssembly().Location;
        using (var child = Process.Start(start)) {
            var output = child.StandardOutput.ReadToEndAsync();
            child.BeginErrorReadLine();
            byte[] bytes = Encoding.UTF8.GetBytes(json.Serialize(edit));
            child.StandardInput.BaseStream.Write(bytes,0,bytes.Length);
            child.StandardInput.Close();
            if (!child.WaitForExit(timeout)) {
                child.Kill();
                throw new TimeoutException();
            }
            if (child.ExitCode != 0) throw new IOException();
            return json.Deserialize<T>(output.Result);
        }
    }
}

internal static class Desktop {
    [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    static readonly string prefix=TrayPresence.Prefix;
    static bool Signal(string name) {
        EventWaitHandle e;
        if (!EventWaitHandle.TryOpenExisting(prefix + name, out e)) return false;
        using (e) return e.Set();
    }
    static EventWaitHandle Listen(string name, Action handler) {
        var e = new EventWaitHandle(false,EventResetMode.AutoReset,prefix + name);
        ThreadPool.RegisterWaitForSingleObject(e,delegate { handler(); },null,Timeout.Infinite,false);
        return e;
    }
    public static Icon Logo() {
        using (var stream = Resources.Open("notnow.ico"))
        using (var icon = new Icon(stream,Forms.SystemInformation.SmallIconSize)) {
            return (Icon)icon.Clone();
        }
    }

    static void OpenPanel() { OpenPanel("panel"); }
    static void OpenPanel(string page) {
        if (Signal("raise")) return;
        Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,page) {
            WorkingDirectory = Environment.CurrentDirectory, UseShellExecute = false
        });
    }
    public static bool OverlayIsOpen() {
        EventWaitHandle target;
        if (!EventWaitHandle.TryOpenExisting(prefix + "overlay-close",out target)) return false;
        target.Dispose();
        return true;
    }
    public static void ToggleOverlay() {
        if (Signal("overlay-close")) return;
        Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"overlay") {
            WorkingDirectory=Environment.CurrentDirectory, UseShellExecute=false
        });
    }
    static void Tray(string initialPage) {
        using (var dispatcher = new Forms.Control())
        using (var icon = Logo())
        using (var tray = new Forms.NotifyIcon { Icon=icon, Text="NotNow" })
        using (var menu = new Forms.ContextMenuStrip()) {
            dispatcher.CreateControl();
            var open = menu.Items.Add("NotNow",null,delegate { OpenPanel(); });
            var overlay=menu.Items.Add("Detection overlay",null,delegate { ToggleOverlay(); });
            var exit = menu.Items.Add("Exit",null,delegate { Forms.Application.ExitThread(); });
            menu.Opening += delegate {
                var labels = Labels.Current();
                open.Text = labels["open"];
                overlay.Text=labels[OverlayIsOpen()?"hideOverlay":"showOverlay"];
                exit.Text = labels["exit"];
            };
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs ev) {
                if (ev.Button == Forms.MouseButtons.Left) OpenPanel();
            };
            using (Listen("open",delegate { dispatcher.BeginInvoke((Action)OpenPanel); }))
            using (Listen("quit",delegate { dispatcher.BeginInvoke((Action)Forms.Application.ExitThread); })) {
                tray.Visible = true;
                using (TrayPresence.Publish()) {
                    if (initialPage!=null) OpenPanel(initialPage);
                    Forms.Application.Run();
                    tray.Visible = false;
                }
                Signal("close");
                Signal("overlay-close");
            }
        }
    }
    static void Window(string initialPage) {
        var app = new System.Windows.Application();
        var panel = new Panel(initialPage:initialPage);
        using (Listen("raise",delegate { app.Dispatcher.BeginInvoke((Action)panel.Raise); }))
        using (Listen("close",delegate { app.Dispatcher.BeginInvoke((Action)panel.Close); })) {
            app.Run(panel);
        }
    }
    static void Overlay() {
        var app=new System.Windows.Application();
        var window=new DetectionOverlay();
        using(Listen("overlay-close",delegate { app.Dispatcher.BeginInvoke((Action)window.Close); })) {
            app.Run(window);
        }
    }
    [STAThread]
    public static void Main(string[] args) {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) {}
        string action = args.Length == 0 ? "tray" : args[0];
        if (action == "shortcut-gui" || action == "shortcut-tray") {
            DesktopShortcut.Start(action=="shortcut-gui");
            return;
        }
        if (action == "overlay-stop") {
            Signal("overlay-close");
            if (!WaitForClose("overlay")) Environment.ExitCode=1;
            return;
        }
        if (action == "stop") {
            Signal("quit");
            Signal("close");
            Signal("overlay-close");
            if (!WaitForClose("tray") || !WaitForClose("window") || !WaitForClose("overlay")) Environment.ExitCode=1;
            return;
        }
        if (action == "restart" || action == "gui-restart" || action == "gui-setup") {
            Signal("quit");
            Signal("close");
            Signal("overlay-close");
            if (!WaitForClose("tray") || !WaitForClose("window")) return;
        }
        bool panel = action == "panel" || action == "updates" || action == "agents";
        bool first;
        bool overlay=action=="overlay";
        using (var instance = new Mutex(true,prefix + (panel ? "window" : overlay?"overlay":"tray"),out first)) {
            if (first) {
                if (panel) Window(action=="panel"?"games":action);
                else if (overlay) Overlay();
                else Tray(action=="gui-setup"?"agents":action=="restart"?"updates":
                    action=="gui" || action=="gui-restart"?"panel":null);
            } else if (panel || action == "gui") {
                for (int i=0;i<40 && !Signal(panel ? "raise" : "open");i++) Thread.Sleep(25);
            }
        }
    }

    static bool WaitForClose(string name) {
        Mutex mutex;
        if (!Mutex.TryOpenExisting(prefix + name,out mutex)) return true;
        using (mutex) {
            try { if (!mutex.WaitOne(5000)) return false; }
            catch (AbandonedMutexException) { }
            mutex.ReleaseMutex();
            return true;
        }
    }
}
