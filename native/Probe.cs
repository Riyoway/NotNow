// Compiles with the Windows .NET Framework compiler. Only overlay samples include app names.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using Windows.Media.Control;

internal static class Probe {
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Monitor { public int size; public Rect bounds, work; public uint flags; }
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint size, tick; }
    [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] struct Point { public int x,y; }
    [DllImport("user32")] static extern bool GetCursorPos(out Point pt);
    [DllImport("user32")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32")] static extern IntPtr GetShellWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
    [DllImport("user32")] static extern bool GetMonitorInfoW(IntPtr h, ref Monitor monitor);
    [DllImport("user32")] static extern bool GetLastInputInfo(ref LastInput last);
    [DllImport("shell32")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    // Vtable order follows mmdeviceapi.h and audiopolicy.h. Only query state.
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Devices {}
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices {
        void Skip();
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice {
        void Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager {
        void Skip1(); void Skip2();
        void GetSessionEnumerator(out ISessions sessions);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions {
        void GetCount(out int count);
        void GetSession(int index, out IControl control);
    }
    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IControl { void GetState(out int state); }

    static bool CaptureActive() {
        var devices = (IDevices)new Devices();
        foreach (int role in new int[]{2, 1}) {
            IDevice mic;
            devices.GetDefaultAudioEndpoint(1, role, out mic);
            object manager;
            Guid id = typeof(IManager).GUID;
            mic.Activate(ref id, 23, IntPtr.Zero, out manager);
            ISessions sessions;
            ((IManager)manager).GetSessionEnumerator(out sessions);
            int count;
            sessions.GetCount(out count);
            for (int i = 0; i < count; i++) {
                IControl control;
                sessions.GetSession(i, out control);
                int state;
                control.GetState(out state);
                if (state == 1) return true;
            }
        }
        return false;
    }

    static bool Playing() {
        var request = GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var timer = Stopwatch.StartNew();
        while (request.Status == Windows.Foundation.AsyncStatus.Started) {
            if (timer.ElapsedMilliseconds >= 350) throw new TimeoutException();
            Thread.Sleep(5);
        }
        foreach (var session in request.GetResults().GetSessions()) {
            var info = session.GetPlaybackInfo();
            if (info != null && info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                return true;
        }
        return false;
    }

    static void Foreground(Dictionary<string,object> data, Options options, Lazy<GameCatalog> runningCatalog) {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) {}
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero) return;
        if (IsIconic(h)) {
            data["game"] = data["fullscreen"] = data["meeting"] = data["broadcast"] = false;
            return;
        }
        if (options.mode == "game-pointer") {
            Point pt;
            if (GetCursorPos(out pt)) {
                var hit = WindowFromPoint(pt);
                var root = GetAncestor(h, 2); // GA_ROOT includes child windows of the game.
                if (hit != IntPtr.Zero && root != IntPtr.Zero) data["pointerInside"] = GetAncestor(hit, 2) == root;
            }
        }
        int pid;
        GetWindowThreadProcessId(h, out pid);
        string processName;
        using (var process = Process.GetProcessById(pid)) processName = process.ProcessName;
        string name=processName.ToLowerInvariant();
        bool manualGame = Array.IndexOf(options.games, name) >= 0;
        bool launcherGame = false;
        bool excluded = Array.IndexOf(options.excludedProcesses, name) >= 0;
        bool checkOverrides = options.disabledGames.Length > 0;
        bool useCatalog = !excluded && options.autoGames &&
            (checkOverrides || (!manualGame && options.mode != "fullscreen"));
        bool checkCatalog = useCatalog || (!excluded && !manualGame && options.autoGames && options.foregroundDetails);
        string path = options.foregroundDetails || checkCatalog || options.gameExecutables.Length > 0 ? ProcessImage.ReadPath(pid) : null;
        if (path == null && Array.Exists(options.gameExecutables, x => String.Equals(Path.GetFileNameWithoutExtension(x),name,StringComparison.OrdinalIgnoreCase)))
            data["gamePathUnavailable"] = true;
        if (path != null && Array.Exists(options.gameExecutables, x => String.Equals(x,path,StringComparison.OrdinalIgnoreCase)))
            manualGame = true;
        if (checkCatalog) {
            if (path != null) {
                launcherGame = RunningGames.BundledRuntime(path);
                var matches = runningCatalog != null && runningCatalog.IsValueCreated
                    ? runningCatalog.Value.AtPath(path) : GameCatalog.Detect(path).Games;
                foreach (var game in matches) {
                    if (!RunningGames.Helper(name)) launcherGame = true;
                    if (Array.IndexOf(options.disabledGames, game.Id) >= 0) excluded = true;
                }
            } else if (useCatalog && !manualGame) data["gamePathUnavailable"] = true;
        }
        if (options.foregroundDetails) {
            string exe=Path.GetFileName(path);
            if (String.IsNullOrEmpty(exe))
                exe=processName.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?processName:processName+".exe";
            data["foregroundExe"]=exe;
            var version=ProcessImage.ReadVersion(ProcessImage.LocalPath(path));
            data["foregroundApp"]=ProcessImage.DisplayName(version,exe);
            data["gameMatch"]=excluded?"excluded":manualGame?"manual":launcherGame?"launcher":
                checkCatalog && path==null?"unknown":"none";
        }
        data["excluded"] = excluded;
        data["game"] = (manualGame || (useCatalog && launcherGame)) && !excluded;
        data["broadcast"] = Array.IndexOf(options.broadcastApps, name) >= 0;
        data["meeting"] = Array.IndexOf(options.meetingApps, name) >= 0;
        Rect r;
        var m = new Monitor {size = Marshal.SizeOf(typeof(Monitor))};
        if (GetMonitorInfoW(MonitorFromWindow(h, 2), ref m) && GetWindowRect(h, out r)) {
            Rect b = m.bounds;
            data["fullscreen"] = h != GetShellWindow() && name != "explorer" &&
                RunningGames.CoversMonitor(r.left,r.top,r.right,r.bottom,b.left,b.top,b.right,b.bottom);
        }
    }

    [DllImport("pdh.dll")] static extern uint PdhOpenQueryW(IntPtr src, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint fmt,
        ref uint bytes, out uint count, IntPtr values);
    [StructLayout(LayoutKind.Sequential)] struct Value { public uint status; public double value; }
    [StructLayout(LayoutKind.Sequential)] struct Item { public IntPtr name; public Value value; }

    static double? BusiestEngine(IntPtr counter) {
        uint bytes = 0, count;
        PdhGetFormattedCounterArrayW(counter, 0x200, ref bytes, out count, IntPtr.Zero);
        if (bytes == 0 || bytes > 16777216) return null;
        var ptr = Marshal.AllocHGlobal((int)bytes);
        try {
            if (PdhGetFormattedCounterArrayW(counter, 0x200, ref bytes, out count, ptr) != 0) return null;
            var engines = new Dictionary<string,double>();
            for (int i=0; i<count; i++) {
                var item = (Item)Marshal.PtrToStructure(IntPtr.Add(ptr, i*Marshal.SizeOf(typeof(Item))), typeof(Item));
                if (item.value.status > 1 || item.name == IntPtr.Zero) continue;
                string key = Marshal.PtrToStringUni(item.name);
                int start = key.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                if (start < 0) continue;
                key = key.Substring(start);
                double sum;
                engines.TryGetValue(key, out sum);
                engines[key] = sum + item.value.value;
            }
            double max = 0;
            foreach (double total in engines.Values) max = Math.Max(max, total);
            if (engines.Count == 0) return null;
            return Math.Round(Math.Min(100, max), 1);
        } finally { Marshal.FreeHGlobal(ptr); }
    }

    static void Pressure(Dictionary<string,object> data) {
        IntPtr q = IntPtr.Zero, counter = IntPtr.Zero;
        try {
            bool gpu = PdhOpenQueryW(IntPtr.Zero, IntPtr.Zero, out q) == 0 &&
                PdhAddEnglishCounterW(q, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out counter) == 0 &&
                PdhCollectQueryData(q) == 0;
            long a,b,c,x,y,z;
            if (GetSystemTimes(out a,out b,out c)) {
                Thread.Sleep(100);
                if (GetSystemTimes(out x,out y,out z) && (y-b)+(z-c) > 0)
                    data["cpu"] = Math.Round(100.0*(1.0-(double)(x-a)/((y-b)+(z-c))), 1);
            }
            if (gpu && PdhCollectQueryData(q) == 0) data["gpu"] = BusiestEngine(counter);
        } finally { if (q != IntPtr.Zero) PdhCloseQuery(q); }
    }

    public class Options {
        public string[] gameExecutables = new string[0];
        public string[] excludedProcesses = new string[0], disabledGames = new string[0];
        public string[] games, broadcastApps, meetingApps;
        public string mode;
        public bool skipLoadDuringGame, pressure, autoGames, inventory, foregroundDetails, checkRunningGames, requireTray;
    }

    [MTAThread]
    static void Main(string[] args) {
        if (args.Length > 0 && args[0] == "--manage") {
            Environment.ExitCode = Managed.Run(args);
            return;
        }
        Console.InputEncoding = new System.Text.UTF8Encoding(false);
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        var json = new JavaScriptSerializer();
        var options = json.Deserialize<Options>(Console.In.ReadToEnd());
        var data = new Dictionary<string,object>();
        if (options.inventory) {
            var catalog = GameCatalog.Detect(null);
            data["steam"] = catalog.SteamCount;
            data["epic"] = catalog.EpicCount;
            Console.WriteLine(json.Serialize(data));
            return;
        }
        if (options.requireTray) {
            bool ready=TrayPresence.IsReady();
            data["trayReady"]=ready;
            if (!ready && !options.foregroundDetails) {
                Console.WriteLine(json.Serialize(data));
                return;
            }
        }
        LastInput input = new LastInput {size = 8};
        if (GetLastInputInfo(ref input)) data["idleMs"] = unchecked((uint)Environment.TickCount - input.tick);
        int state;
        if (SHQueryUserNotificationState(out state) == 0) data["shell"] = state;
        Lazy<GameCatalog> runningCatalog = options.checkRunningGames && options.autoGames
            ? new Lazy<GameCatalog>(() => GameCatalog.Detect(null)) : null;
        if (options.checkRunningGames) {
            try {
                string match = RunningGames.Find(options.games, options.excludedProcesses, options.disabledGames, runningCatalog, options.gameExecutables);
                data["runningGame"] = match != null;
                if (match != null && options.foregroundDetails)
                    data["runningGameExe"] = match.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? match : match+".exe";
            } catch (Win32Exception) {}
            catch (InvalidOperationException) {}
        }
        if (options.mode != "game-running" || options.foregroundDetails) {
            try { Foreground(data, options, runningCatalog); } catch (Exception) {}
        }
        if (options.mode == "all") {
            try { data["microphone"] = CaptureActive(); } catch (Exception) {}
            try { data["media"] = Playing(); } catch (Exception) {}
        }
        object flag;
        bool protectedGame = options.skipLoadDuringGame &&
            ((data.TryGetValue("runningGame",out flag) && true.Equals(flag)) ||
             (data.TryGetValue("game",out flag) && true.Equals(flag)));
        if (options.pressure && !protectedGame) try { Pressure(data); } catch (Exception) {}
        Console.WriteLine(json.Serialize(data));
    }
}
