using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;

// Windows process identities stay local and are sampled only when requested.
internal static class RunningGames {
    public static string Find(string[] registered, string[] excluded, string[] disabled,
                              Lazy<GameCatalog> catalog) {
        var manual = new HashSet<string>(registered, StringComparer.OrdinalIgnoreCase);
        var ignored = new HashSet<string>(excluded, StringComparer.OrdinalIgnoreCase);
        var off = new HashSet<string>(disabled, StringComparer.OrdinalIgnoreCase);
        if (catalog == null && manual.IsSubsetOf(ignored)) return null;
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
                } else if (catalog != null) {
                    candidates.Add(Tuple.Create(pid, name));
                }
            }
        } finally {
            foreach (var process in processes) process.Dispose();
        }

        if (catalog == null || candidates.Count == 0 || catalog.Value.Games.Count == 0) return null;
        foreach (var candidate in candidates) {
            var path = ProcessImage.ReadPath(candidate.Item1);
            if (path == null) continue;
            bool matched = false;
            foreach (var game in catalog.Value.AtPath(path)) {
                if (off.Contains(game.Id)) { matched = false; break; }
                matched = true;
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
