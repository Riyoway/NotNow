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
    public bool enabled, @protected, excluded, fullscreenGame, pausedByTray;
    public bool? game, runningGame, fullscreen, pointerInside;
    public string mode, language, unavailable, error;
    public string foregroundApp, foregroundExe, gameMatch, runningGameExe;
    public string[] reasons, cooling;
}

internal sealed class DetectionOverlay : Window {
    const int ExtendedStyles=-20;
    const int ClickThrough=0x20, ToolWindow=0x80, NoActivate=0x08000000;
    [DllImport("user32",ExactSpelling=true)] static extern int GetWindowLongW(IntPtr hwnd,int index);
    [DllImport("user32",ExactSpelling=true)] static extern int SetWindowLongW(IntPtr hwnd,int index,int style);

    static readonly Brush White=Brush("#FFF9F5"), Muted=Brush("#D4C9C7"),
        Red=Brush("#FF9689"), Green=Brush("#A5D9AE"), Amber=Brush("#FFD19A");
    readonly TextBlock caption, appName, executable, match, runningMatch, headline, mode, signals, reasons;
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
        Width=334;
        SizeToContent=SizeToContent.Height;
        FontFamily=new FontFamily("Segoe UI, Yu Gothic UI, Malgun Gothic, Microsoft YaHei UI");

        var body=new StackPanel();
        caption=Line(text["overlayTitle"],11,Muted);
        appName=Line(text["loading"],17,White);
        appName.FontWeight=FontWeights.SemiBold;
        appName.Margin=new Thickness(0,6,0,1);
        appName.TextWrapping=TextWrapping.NoWrap;
        appName.TextTrimming=TextTrimming.CharacterEllipsis;
        executable=Line("",12,Muted);
        executable.FontFamily=new FontFamily("Consolas, Segoe UI");
        executable.TextWrapping=TextWrapping.NoWrap;
        executable.TextTrimming=TextTrimming.CharacterEllipsis;
        match=Line("",14,Green);
        match.FontWeight=FontWeights.SemiBold;
        match.Margin=new Thickness(0,9,0,3);
        runningMatch=Line("",13,Green);
        runningMatch.FontWeight=FontWeights.SemiBold;
        headline=Line("",13,White);
        headline.FontWeight=FontWeights.SemiBold;
        headline.Margin=new Thickness(0,9,0,2);
        mode=Line("",11,Muted);
        mode.Margin=new Thickness(0,6,0,0);
        signals=Line("",12,Muted);
        reasons=Line("",12,Muted);
        foreach(var line in new[]{caption,appName,executable,match,runningMatch,signals}) body.Children.Add(line);
        body.Children.Add(new Border {Height=1,Background=Brush("#695957"),Margin=new Thickness(0,8,0,0)});
        foreach(var line in new[]{headline,reasons,mode}) body.Children.Add(line);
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
            appName.Text=text["overlayUnavailable"];
            executable.Text="";
            match.Text="";
            runningMatch.Text="";
            headline.Text="";
            mode.Text="";
            signals.Text="";
            reasons.Text="";
            return;
        }
        appName.Text=String.IsNullOrEmpty(data.foregroundApp)?text["overlayForegroundUnknown"]:data.foregroundApp;
        executable.Text=data.foregroundExe??"";
        string outcome=data.gameMatch??"unknown";
        match.Text=text["overlayGameMatch"]+"  ·  "+text[MatchLabel(outcome)];
        match.Foreground=outcome=="manual" || outcome=="launcher"?Green:outcome=="unknown"?Amber:Muted;
        bool runningMode=data.mode=="all" || data.mode=="game-running";
        runningMatch.Visibility=runningMode?Visibility.Visible:Visibility.Collapsed;
        if (runningMode) {
            runningMatch.Text=data.runningGame==true && !String.IsNullOrEmpty(data.runningGameExe)
                ? text["runningGame"]+"  ·  "+data.runningGameExe
                : SignalText("runningGame",data.runningGame);
            runningMatch.Foreground=data.runningGame==true?Green:Muted;
        }
        signals.Text=SignalText("fullscreenReason",data.fullscreen);
        if (data.pointerInside.HasValue || data.mode=="game-pointer")
            signals.Text+="   "+SignalText("overlayPointer",data.pointerInside);
        headline.Text=text[data.pausedByTray?"trayPaused":!data.enabled?"overlayDisabled":data.@protected?"overlayProtected":"overlayClear"];
        headline.Foreground=!data.enabled?Muted:data.@protected?Red:Green;
        mode.Text=text["mode"]+"  ·  "+text[data.mode];
        var cooling=data.cooling??new string[0];
        var causes=(data.reasons??new string[0]).Select(key=>{
            string label=text[key=="fullscreen"?"fullscreenReason":key=="game"?"overlayGame":key];
            if (key=="game" && data.fullscreenGame && outcome!="manual" && outcome!="launcher")
                label=text["overlayFullscreenHint"];
            return cooling.Contains(key)?String.Format(text["overlayCooldown"],label):label;
        }).ToArray();
        reasons.Text=data.@protected && causes.Length>0
            ? text["overlayReasons"]+"  ·  "+String.Join(" · ",causes) : "";
    }
    static string MatchLabel(string outcome) {
        switch(outcome) {
            case "manual": return "overlayManualMatch";
            case "launcher": return "overlayLauncherMatch";
            case "excluded": return "overlayGameExcluded";
            case "none": return "overlayNoGameMatch";
            default: return "overlayMatchUnknown";
        }
    }
    string SignalText(string key,bool? seen) {
        return text[key]+" "+text[seen.HasValue?(seen.Value?"overlaySignalYes":"overlaySignalNo"):"overlayMatchUnknown"];
    }
}
