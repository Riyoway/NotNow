using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Imaging = System.Drawing.Imaging;

internal sealed class GifLogo {
    const int FrameDelayTag = 0x5100;
    const int RenderSize = 96;

    internal sealed class Frame {
        public readonly BitmapSource Image;
        public readonly int EndMs;

        public Frame(BitmapSource image, int endMs) {
            Image = image;
            EndMs = endMs;
        }
    }

    readonly Window owner;
    readonly Image logo;
    readonly Frame[] frames;
    readonly DispatcherTimer timer;
    readonly Stopwatch clock = new Stopwatch();

    public GifLogo(Window owner, Image logo) {
        this.owner = owner;
        this.logo = logo;
        using (var stream = Resources.Open("notnow.gif"))
            frames = Decode(stream);

        logo.Source = frames[0].Image;
        timer = new DispatcherTimer(DispatcherPriority.Background, logo.Dispatcher);
        timer.Tick += delegate { ShowFrame(); };
        logo.Loaded += delegate { SyncPlayback(); };
        logo.IsVisibleChanged += delegate { SyncPlayback(); };
        owner.StateChanged += delegate { SyncPlayback(); };
        owner.Closed += delegate {
            timer.Stop();
            clock.Reset();
            SystemParameters.StaticPropertyChanged -= MotionPreferenceChanged;
        };
        SystemParameters.StaticPropertyChanged += MotionPreferenceChanged;
    }

    void MotionPreferenceChanged(object sender, PropertyChangedEventArgs args) {
        if (args.PropertyName != "ClientAreaAnimation" && args.PropertyName != "HighContrast") return;
        if (logo.Dispatcher.CheckAccess()) SyncPlayback();
        else logo.Dispatcher.BeginInvoke((Action)SyncPlayback);
    }

    void SyncPlayback() {
        if (frames.Length < 2 || !logo.IsLoaded || !logo.IsVisible ||
            owner.WindowState == WindowState.Minimized || !Motion.Enabled) {
            timer.Stop();
            clock.Reset();
            logo.Source = frames[0].Image;
        } else if (!clock.IsRunning) {
            clock.Restart();
            ShowFrame();
            timer.Start();
        }
    }

    void ShowFrame() {
        int position = (int)(clock.ElapsedMilliseconds % frames[frames.Length-1].EndMs);
        int index = Array.FindIndex(frames, frame => position < frame.EndMs);
        var current = frames[index];
        if (logo.Source != current.Image) logo.Source = current.Image;
        timer.Interval = TimeSpan.FromMilliseconds(Math.Max(10, current.EndMs - position));
    }

    internal static Frame[] Decode(Stream stream) {
        using (var gif = Drawing.Image.FromStream(stream))
        using (var canvas = new Drawing.Bitmap(RenderSize, RenderSize, Imaging.PixelFormat.Format32bppPArgb)) {
            var frames = new Frame[gif.GetFrameCount(Imaging.FrameDimension.Time)];
            byte[] delays = Array.IndexOf(gif.PropertyIdList, FrameDelayTag) < 0
                ? new byte[0] : gif.GetPropertyItem(FrameDelayTag).Value;
            var bounds = new Drawing.Rectangle(0, 0, RenderSize, RenderSize);
            int end = 0;
            for (int i=0; i<frames.Length; i++) {
                // The GIF has delta frames. GDI+ renders the composed image for each frame.
                gif.SelectActiveFrame(Imaging.FrameDimension.Time, i);
                using (var graphics = Drawing.Graphics.FromImage(canvas)) {
                    graphics.Clear(Drawing.Color.Transparent);
                    graphics.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(gif, bounds);
                }
                int delay = delays.Length >= (i+1)*4 ? BitConverter.ToInt32(delays, i*4)*10 : 100;
                end += Math.Max(20, delay);
                frames[i] = new Frame(CopyBitmap(canvas, bounds), end);
            }
            return frames;
        }
    }

    static BitmapSource CopyBitmap(Drawing.Bitmap canvas, Drawing.Rectangle bounds) {
        var data = canvas.LockBits(bounds, Imaging.ImageLockMode.ReadOnly, Imaging.PixelFormat.Format32bppPArgb);
        try {
            var pixels = new byte[data.Stride*RenderSize];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            var image = BitmapSource.Create(RenderSize, RenderSize, 96, 96, PixelFormats.Pbgra32, null, pixels, data.Stride);
            image.Freeze();
            return image;
        } finally {
            canvas.UnlockBits(data);
        }
    }
}
