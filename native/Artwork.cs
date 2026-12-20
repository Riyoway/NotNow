using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

// Resolve local artwork on a worker thread. No game is launched and no URL is fetched.
internal static class Artwork {
    static readonly SemaphoreSlim decoders=new SemaphoreSlim(2);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint ExtractIconExW(string file, int index, IntPtr[] large, IntPtr[] small, uint count);
    [DllImport("user32")] static extern bool DestroyIcon(IntPtr value);

    static ImageSource Image(string path) {
        if (!File.Exists(path) || new FileInfo(path).Length > 8388608) return null;
        using (var stream = File.OpenRead(path)) {
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = stream;
            img.DecodePixelWidth = 100;
            img.EndInit();
            img.Freeze();
            return img;
        }
    }
    public static async Task<ImageSource> OnWorker(Func<ImageSource> read) {
        await decoders.WaitAsync().ConfigureAwait(false);
        try { return await Task.Run(read).ConfigureAwait(false); }
        finally { decoders.Release(); }
    }
    public static ImageSource ExecutableIcon(string path) {
        if (!File.Exists(path) || !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) return null;
        var handles = new IntPtr[1];
        ExtractIconExW(path,0,handles,null,1);
        if (handles[0] == IntPtr.Zero) return null;
        try {
            var icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(handles[0],
                System.Windows.Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            icon.Freeze();
            return icon;
        } finally { DestroyIcon(handles[0]); }
    }
    public static ImageSource Load(GameCatalog.Game game) {
        try {
            if (game.Cache != null && Directory.Exists(game.Cache)) {
                foreach (string key in new[]{"icon.jpg","icon.png"}) {
                    var image = Image(Path.Combine(game.Cache,key));
                    if (image != null) return image;
                }
                foreach (var file in Directory.EnumerateFiles(game.Cache,"*.jpg").Take(12)) {
                    var image = Image(file);
                    if (image != null && Math.Abs(image.Width-image.Height) < 3) return image;
                }
            }
            if (!String.IsNullOrEmpty(game.Launch) && !Path.IsPathRooted(game.Launch)) {
                var path = Path.GetFullPath(Path.Combine(game.Folder,game.Launch));
                if (path.StartsWith(game.Folder,StringComparison.OrdinalIgnoreCase)) {
                    var image = ExecutableIcon(path);
                    if (image != null) return image;
                }
            }
            if (game.Folder != null) {
                foreach (var path in Directory.EnumerateFiles(game.Folder,"*.exe").Take(12)) {
                    if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path),
                            "unins|crash|report|redist|setup|anticheat",System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
                    var image = ExecutableIcon(path);
                    if (image != null) return image;
                }
            }
            if (game.Cache != null) return Image(Path.Combine(game.Cache,"header.jpg"));
        } catch (Exception) { /* Keep the title's monogram if local artwork is unavailable. */ }
        return null;
    }
}
