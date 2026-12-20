using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

internal class DetectionStatus {
    public bool enabled, @protected, excluded;
    public bool? game, fullscreen, pointerInside;
    public string mode, language, unavailable, error;
    public string[] reasons, cooling;
}

internal sealed class DetectionOverlay : Window {
    const int ExtendedStyles=-20;
    const int ClickThrough=0x20, ToolWindow=0x80, NoActivate=0x08000000;
    [DllImport("user32",ExactSpelling=true)] static extern int GetWindowLongW(IntPtr hwnd,int index);
    [DllImport("user32",ExactSpelling=true)] static extern int SetWindowLongW(IntPtr hwnd,int index,int style);

    static readonly Brush White=Brush("#FFF9F5"), Muted=Brush("#D4C9C7"),
        Red=Brush("#FF9689"), Green=Brush("#A5D9AE"), Amber=Brush("#FFD19A");
    readonly TextBlock caption, headline, mode, signals, reasons;
    readonly DispatcherTimer timer;
    bool sampling, closed;
    Labels text=Labels.Current();

    public DetectionOverlay() {
        Title="NotNow detection overlay";
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        WindowStartupLocation=WindowStartupLocation.Manual;
        AllowsTransparency=true;
        Background=Brushes.Transparent;
        ShowActivated=false;
        ShowInTaskbar=false;
        Topmost=true;
        Focusable=false;
        IsHitTestVisible=false;
        Width=316;
        SizeToContent=SizeToContent.Height;
        FontFamily=new FontFamily("Segoe UI, Yu Gothic UI, Malgun Gothic, Microsoft YaHei UI");

        var body=new StackPanel();
        caption=Line(text["overlayTitle"],11,Muted);
        headline=Line(text["loading"],17,White);
        headline.FontWeight=FontWeights.SemiBold;
        headline.Margin=new Thickness(0,4,0,2);
        mode=Line("",12,Muted);
        signals=Line("",12,White);
        signals.Margin=new Thickness(0,8,0,0);
        reasons=Line("",12,Muted);
        reasons.Margin=new Thickness(0,3,0,0);
        foreach(var line in new[]{caption,headline,mode,signals,reasons}) body.Children.Add(line);
        Content=new Border {Child=body,Padding=new Thickness(14,10,14,10),
            Background=Brush("#F2262227"),BorderBrush=Brush("#95736B"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(11)};
        SourceInitialized+=delegate {
            var handle=new WindowInteropHelper(this).Handle;
            SetWindowLongW(handle,ExtendedStyles,GetWindowLongW(handle,ExtendedStyles)|ClickThrough|ToolWindow|NoActivate);
            Place();
        };
        timer=new DispatcherTimer(DispatcherPriority.Background) {Interval=TimeSpan.FromSeconds(2)};
        timer.Tick+=delegate { Sample(); };
        Loaded+=delegate {timer.Start(); Sample();};
        Closed+=delegate {closed=true; timer.Stop();};
    }

    static Brush Brush(string hex) {
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
    static TextBlock Line(string value,double size,Brush color) {
        return new TextBlock {Text=value,FontSize=size,Foreground=color,TextWrapping=TextWrapping.Wrap};
    }
    void Place() {
        var area=SystemParameters.WorkArea;
        Left=Math.Max(area.Left,area.Right-Width-16);
        Top=area.Top+16;
    }
    async void Sample() {
        if (closed || sampling) return;
        sampling=true;
        try {
            var data=await Task.Run((Func<DetectionStatus>)Bridge.Inspect);
            if (!closed) RenderStatus(data);
        } catch (Exception) {
            if (!closed) RenderStatus(null);
        } finally { sampling=false; }
    }
    void RenderStatus(DetectionStatus data) {
        if (data!=null && data.language!=null) text=new Labels(data.language);
        caption.Text=text["overlayTitle"];
        bool unavailable=data==null || data.error!=null || data.unavailable!=null;
        if (unavailable) {
            headline.Text=text["overlayUnavailable"];
            headline.Foreground=Amber;
            mode.Text="";
            signals.Text="";
            reasons.Text="";
            return;
        }
        headline.Text=text[!data.enabled?"overlayDisabled":data.@protected?"overlayProtected":"overlayClear"];
        headline.Foreground=!data.enabled?Muted:data.@protected?Red:Green;
        mode.Text=text["mode"]+"  ·  "+text[data.mode];
        signals.Text=SignalText("overlayGame",data.game)+"   "+SignalText("fullscreenReason",data.fullscreen);
        if (data.pointerInside.HasValue || data.mode=="game-pointer")
            signals.Text+="   "+SignalText("overlayPointer",data.pointerInside);
        var causes=(data.reasons??new string[0]).Select(key=>text[key=="fullscreen"?"fullscreenReason":key]).ToArray();
        reasons.Text=data.excluded?text["overlayExcluded"]:String.Join(" · ",causes);
    }
    string SignalText(string key,bool? seen) {
        return text[key]+" "+(seen.HasValue?(seen.Value?"✓":"–"):"?");
    }
}
