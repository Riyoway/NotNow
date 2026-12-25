using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

// Windows process identities stay local and are sampled only when requested.
internal static class RunningGames {
    public static bool CoversMonitor(int left, int top, int right, int bottom,
                                     int x, int y, int endX, int endY) {
        return left <= x+2 && top <= y+2 && right >= endX-2 && bottom >= endY-2;
    }

    // A catalog folder may also contain redistributables, crash reporters and launchers.
    public static bool Helper(string name) {
        return Regex.IsMatch(name, @"^(?:wallpaper(?:32|64)|wallpaperengine|steam(?:webhelper|service)?|EpicGamesLauncher|EpicWebHelper|GameOverlayUI|UnityCrashHandler(?:32|64)|CrashReportClient(?:Editor)?|crashpad_handler|EasyAntiCheat.*|BEService.*|Launcher|GameLauncher|unins\d*|vc_redist.*|DXSETUP|setup|updater)$", RegexOptions.IgnoreCase);
    }

    public static bool BundledRuntime(string path) {
        return path != null && path.EndsWith("\\javaw.exe",StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(path,
            @"\\\.minecraft\\runtime\\[^\\]+\\windows-[^\\]+\\[^\\]+\\bin\\javaw\.exe$", RegexOptions.IgnoreCase);
    }

    public static string Find(string[] registered, string[] excluded, string[] disabled,
                              Lazy<GameCatalog> catalog, string[] executables = null) {
        var exact = new HashSet<string>(executables ?? new string[0], StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in exact) names.Add(Path.GetFileNameWithoutExtension(path));
        var manual = new HashSet<string>(registered, StringComparer.OrdinalIgnoreCase);
        var ignored = new HashSet<string>(excluded, StringComparer.OrdinalIgnoreCase);
        var off = new HashSet<string>(disabled, StringComparer.OrdinalIgnoreCase);
        if (catalog == null && exact.Count == 0 && manual.IsSubsetOf(ignored)) return null;
        int session;
        using (var self = Process.GetCurrentProcess()) session = self.SessionId;
        var candidates = new List<Tuple<int,string>>();
        var processes = Process.GetProcesses();
        try {
            foreach (var process in processes) {
                string name;
                int pid;
                try {
                    if (process.SessionId != session) continue;
                    name = process.ProcessName;
                    if (String.IsNullOrEmpty(name) || ignored.Contains(name)) continue;
                    pid = process.Id;
                } catch (InvalidOperationException) { continue; }
                catch (Win32Exception) { continue; }

                if (manual.Contains(name)) {
                    if (catalog == null || off.Count == 0 ||
                        !InDisabledGame(catalog.Value, ProcessImage.ReadPath(pid), off)) return name;
                } else if (names.Contains(name) || catalog != null) {
                    candidates.Add(Tuple.Create(pid, name));
                }
            }
        } finally {
            foreach (var process in processes) process.Dispose();
        }

        if (candidates.Count == 0) return null;
        bool stores = catalog != null && catalog.Value.Games.Count > 0;
        foreach (var candidate in candidates) {
            if (!stores && !names.Contains(candidate.Item2) &&
                (catalog == null || !candidate.Item2.Equals("javaw", StringComparison.OrdinalIgnoreCase))) continue;
            var path = ProcessImage.ReadPath(candidate.Item1);
            if (path == null) continue;
            bool matched = exact.Contains(path) || (catalog != null && BundledRuntime(path));
            if (!stores) {
                if (matched) return candidate.Item2;
                continue;
            }
            foreach (var game in catalog.Value.AtPath(path)) {
                if (off.Contains(game.Id)) { matched = false; break; }
                if (!Helper(candidate.Item2)) matched = true;
            }
            if (matched) return candidate.Item2;
        }
        return null;
    }

    static bool InDisabledGame(GameCatalog catalog, string path, HashSet<string> off) {
        foreach (var game in catalog.AtPath(path))
            if (off.Contains(game.Id)) return true;
        return false;
    }
}
