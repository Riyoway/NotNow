using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Only the desktop UI needs display metadata. The probe returns booleans.
internal sealed class GameCatalog {
    public sealed class Game {
        public string Id, Store, Name, Folder, Launch, Cache;
    }
    public readonly List<Game> Games = new List<Game>();
    readonly HashSet<string> steam = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> epic = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public int SteamCount { get { return steam.Count; } }
    public int EpicCount { get { return epic.Count; } }

    public IEnumerable<Game> AtPath(string executable) {
        if (executable == null) yield break;
        foreach (var game in Games)
            if (executable.StartsWith(game.Folder, StringComparison.OrdinalIgnoreCase)) yield return game;
    }

    static string Local(string path) {
        if (String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path, @"^[a-zA-Z]:[\\/]")) return null;
        var full = Path.GetFullPath(path).TrimEnd('\\');
        return full.Length > 3 ? full + "\\" : null;
    }

    static string Read(string path) {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > 2097152 || (info.Attributes & FileAttributes.ReparsePoint) != 0) return "";
        return File.ReadAllText(path);
    }

    static string[] Entries(string folder, string filter) {
        try { return Directory.GetFiles(folder, filter); }
        catch (IOException) { return new string[0]; }
        catch (UnauthorizedAccessException) { return new string[0]; }
    }

    static void TryRead(Action action) {
        try { action(); }
        catch (IOException) {}
        catch (UnauthorizedAccessException) {}
        catch (ArgumentException) {}
        catch (InvalidOperationException) {}
        catch (NotSupportedException) {}
        catch (System.Security.SecurityException) {}
    }

    void Add(HashSet<string> set, string dir, string candidate, string name, string launch, string cache) {
        var root = Local(dir);
        if (root == null || (candidate != null && !candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                || !Directory.Exists(root) || !set.Add(root)) return;
        string store = set == steam ? "steam" : "epic";
        string key;
        using (var sha = SHA256.Create()) {
            var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(root.ToUpperInvariant()));
            key = BitConverter.ToString(bytes,0,16).Replace("-","").ToLowerInvariant();
        }
        Games.Add(new Game { Id = store + ":" + key, Folder = root, Store = store,
            Name = String.IsNullOrWhiteSpace(name) ? new DirectoryInfo(root).Name : name,
            Launch = launch, Cache = cache });
    }

    public void Steam(string install, string candidate) {
        var root = Local(install);
        if (root == null) return;
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {root};
        TryRead(delegate {
            string vdf = Read(Path.Combine(root, "steamapps", "libraryfolders.vdf"));
            foreach (Match m in Regex.Matches(vdf, @"""(?:path|\d+)""\s+""([^""]+)""", RegexOptions.IgnoreCase)) {
                var lib = Local(m.Groups[1].Value.Replace(@"\\", @"\"));
                if (lib != null) libraries.Add(lib);
            }
        });
        foreach (string lib in libraries) {
            string apps = Path.Combine(lib, "steamapps");
            string common = Path.Combine(apps, "common") + "\\";
            if (candidate != null && !candidate.StartsWith(common, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (string file in Entries(apps, "appmanifest_*.acf")) TryRead(delegate {
                string text = Read(file);
                string dir = Regex.Match(text, @"""installdir""\s+""([^""]+)""", RegexOptions.IgnoreCase).Groups[1].Value;
                if (dir == "" || dir == "." || dir == ".." || dir.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    dir.Equals("Steamworks Shared", StringComparison.OrdinalIgnoreCase)) return;
                string app = Regex.Match(Path.GetFileName(file), @"^appmanifest_(\d+)\.acf$", RegexOptions.IgnoreCase).Groups[1].Value;
                string name = Regex.Match(text, @"""name""\s+""([^""]+)""", RegexOptions.IgnoreCase).Groups[1].Value;
                Add(steam, Path.Combine(common, dir), candidate, name, null,
                    app.Length == 0 ? null : Path.Combine(root,"appcache","librarycache",app));
            });
        }
    }

    public void Epic(string data, string candidate) {
        var json = new JavaScriptSerializer();
        var launcher = Path.Combine(data,"Epic","EpicGamesLauncher","Data","Manifests");
        foreach (var file in Entries(launcher,"*.item")) TryRead(delegate {
            var item = json.Deserialize<EpicItem>(Read(file));
            if (item != null && !item.bIsIncompleteInstall &&
                !String.IsNullOrEmpty(item.LaunchExecutable) && !Engine(item.AppName))
                Add(epic,item.InstallLocation,candidate,item.DisplayName,item.LaunchExecutable,null);
        });
        TryRead(delegate {
            var list = json.Deserialize<EpicList>(Read(Path.Combine(data,"Epic","UnrealEngineLauncher","LauncherInstalled.dat")));
            if (list == null || list.InstallationList == null) return;
            foreach (var item in list.InstallationList)
                if (item != null && !Engine(item.AppName) && !item.bIsIncompleteInstall)
                    Add(epic,item.InstallLocation,candidate,item.DisplayName,item.LaunchExecutable,null);
        });
    }

    static bool Engine(string name) {
        return name != null && Regex.IsMatch(name, @"^(UE_|UnrealEngine|EpicGamesLauncher)", RegexOptions.IgnoreCase);
    }
    public class EpicItem {
        public string InstallLocation, LaunchExecutable, AppName, DisplayName;
        public bool bIsIncompleteInstall;
    }
    public class EpicList { public EpicItem[] InstallationList; }

    public static GameCatalog Detect(string candidate) {
        var catalog = new GameCatalog();
        TryRead(delegate {
            string path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string
                ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath",null) as string
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
            catalog.Steam(path,candidate);
        });
        if (candidate == null || catalog.SteamCount == 0)
            TryRead(delegate { catalog.Epic(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),candidate); });
        return catalog;
    }
}
