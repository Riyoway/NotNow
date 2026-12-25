using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// This process owns exactly the handle returned by Start. Never attach to a PID,
// inspect descendants or change a priority chosen by the user or another tool.
internal static class Managed {
    const int Interval = 5000;
    static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    public class Settings {
        public string[] managedTools = {}, games = {}, excludedProcesses = {}, disabledGames = {}, gameExecutables = {};
        public bool autoGames = true, requireTray;
    }
    public class State { public bool enabled; }

    static Settings ReadSettings() {
        return Json.Deserialize<Settings>(File.ReadAllText(Path.Combine(Home,"config.json")));
    }

    static string Name(string s) {
        return Regex.Replace(s.ToLowerInvariant(), @"\.exe$", "");
    }

    static string ManualId(string name) {
        using (var sha = SHA256.Create())
            return "manual:" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(name)),0,16).Replace("-","").ToLowerInvariant();
    }

    static bool Listed(Settings s, string exe) {
        string name = Name(Path.GetFileName(exe));
        var comparer = StringComparer.OrdinalIgnoreCase;
        return s.managedTools.Contains(exe,comparer) && !s.gameExecutables.Contains(exe,comparer) &&
            !s.games.Concat(s.excludedProcesses).Select(Name).Contains(name);
    }

    static bool Eligible(string exe, GameCatalog catalog) {
        if (ProcessImage.LocalPath(exe) == null || Path.GetFullPath(exe) != exe ||
            !Regex.IsMatch(Path.GetFileName(exe), @"^(ffmpeg|rustc|clang|clang\+\+|cl)\.exe$", RegexOptions.IgnoreCase) ||
            exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\",StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(exe, @"\\(steamapps|EasyAntiCheat[^\\]*|BattlEye|Riot Vanguard)\\",RegexOptions.IgnoreCase) ||
            catalog.AtPath(exe).Any()) return false;
        for (string p = exe; p != null; p = Path.GetDirectoryName(p))
            if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return false;
        return true;
    }

    // Quote for the Windows argv parser. No shell, shell associations or PATH lookup.
    static string Quote(string value) {
        var result = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in value) {
            if (c == '\\') { slashes++; continue; }
            result.Append('\\', c == '"' ? slashes*2+1 : slashes);
            result.Append(c);
            slashes = 0;
        }
        return result.Append('\\',slashes*2).Append('"').ToString();
    }

    // A queue can be large. Only deserialize it after a writer replaces it.
    static DateTime stateStamp;
    static bool enabled;
    static bool Playing(Settings s, GameCatalog catalog) {
        if (s.requireTray && !TrayPresence.IsReady()) return false;
        string state = Path.Combine(Home,"state.json");
        var stamp = File.GetLastWriteTimeUtc(state);
        if (stamp != stateStamp) {
            enabled = !File.Exists(state) || Json.Deserialize<State>(File.ReadAllText(state)).enabled;
            stateStamp = stamp;
        }
        if (!enabled) return false;
        var games = s.games.Select(Name).ToArray();
        var ignored = s.excludedProcesses.Select(Name).Concat(games.Where(n => s.disabledGames.Contains(ManualId(n))));
        return RunningGames.Find(games,ignored.ToArray(),s.disabledGames,
            s.autoGames ? new Lazy<GameCatalog>(() => catalog) : null,s.gameExecutables) != null;
    }

    static void Monitor(Process child, string exe, GameCatalog catalog) {
        bool changed = false;
        var original = child.PriorityClass;
        if (original != ProcessPriorityClass.Normal ||
            !String.Equals(ProcessImage.ReadHandle(child.Handle),exe,StringComparison.OrdinalIgnoreCase)) return;
        try {
            do {
                bool playing = false, active = false;
                try {
                    var settings = ReadSettings();
                    active = Listed(settings,exe);
                    playing = active && Playing(settings,catalog);
                } catch (Exception) { active = false; }
                if (child.HasExited) return;
                child.Refresh();
                if (child.PriorityClass != (changed ? ProcessPriorityClass.BelowNormal : original)) return;
                if (playing != changed) {
                    child.PriorityClass = playing ? ProcessPriorityClass.BelowNormal : original;
                    changed = playing;
                }
                if (!active) return;
            } while (!child.WaitForExit(Interval));
        } finally {
            if (changed && !child.HasExited) {
                child.Refresh();
                if (child.PriorityClass == ProcessPriorityClass.BelowNormal) child.PriorityClass = original;
            }
        }
    }

    public static int Run(string[] args) {
        try {
            string exe = args[1];
            var catalog = GameCatalog.Detect(null);
            if (!Listed(ReadSettings(),exe) || !Eligible(exe,catalog)) throw new InvalidOperationException();
            var start = new ProcessStartInfo(exe,String.Join(" ",args.Skip(2).Select(Quote))) {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (var child = Process.Start(start)) {
                var output = child.StandardOutput.BaseStream.CopyToAsync(Console.OpenStandardOutput());
                var errors = child.StandardError.BaseStream.CopyToAsync(Console.OpenStandardError());
                System.Threading.Tasks.Task.Run(delegate {
                    try {
                        using (var input = child.StandardInput.BaseStream) Console.OpenStandardInput().CopyTo(input);
                    } catch (IOException) {} catch (InvalidOperationException) {}
                });
                try { Monitor(child,exe,catalog); }
                catch (Exception) { Console.Error.WriteLine("NotNow priority control unavailable. Check the worker priority."); }
                child.WaitForExit();
                System.Threading.Tasks.Task.WaitAll(output,errors);
                return child.ExitCode;
            }
        } catch (Exception) {
            Console.Error.WriteLine("NotNow could not manage this worker. Check managedTools and the local executable.");
            return 1;
        }
    }
}
