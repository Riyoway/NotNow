using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

internal sealed class GameRow : INotifyPropertyChanged {
    public string Name { get; private set; }
    public string Store { get; private set; }
    public string Id { get; private set; }
    public string Initial { get { return StringInfo.GetNextTextElement(Name).ToUpperInvariant(); } }
    public GameCatalog.Game Source { get; private set; }
    public event PropertyChangedEventHandler PropertyChanged;
    ImageSource art;
    static readonly SemaphoreSlim decoders = new SemaphoreSlim(2);
    bool requested;
    bool active;
    public ImageSource Art {
        get {
            if (!requested) LoadIcon();
            return art;
        }
        set { art=value; Notify("Art"); }
    }
    // The virtualized row first asks for artwork when brought into view.
    async void LoadIcon() {
        requested=true;
        await decoders.WaitAsync();
        try { Art=await Task.Run(()=>Artwork.Load(Source)); }
        finally { decoders.Release(); }
    }
    public bool Active {
        get { return active; }
        set { active=value; Notify("Active"); }
    }
    void Notify(string key) {
        if (PropertyChanged != null) PropertyChanged(this,new PropertyChangedEventArgs(key));
    }
    public GameRow(GameCatalog.Game source) {
        Source=source;
        Name=source.Name.Trim();
        Store=source.Store=="steam" ? "Steam" : "Epic Games";
        Id=source.Id;
    }
}

internal sealed class Panel : Window {
    const string Ink="#262329", Muted="#68646C", Accent="#C62D24";
    static readonly string[] pages={"games","processes","history","updates"};
    static readonly string[] modes={"all","game","fullscreen","game-or-fullscreen","game-pointer"};
    static readonly string[] languages={"en","ja","ko","zh-CN"};
    static readonly string[] languageNames={"English","日本語","한국어","简体中文"};
    static readonly int[] symbols={0xE7FC,0xECAA,0xE81C,0xE895};
    readonly Grid root;
    readonly ListBox rows;
    readonly StackPanel tools;
    readonly CheckBox power;
    Model model;
    Labels text = Labels.Current();
    List<GameRow> library;
    List<GameRow> visible = new List<GameRow>();
    TextBox search, process;
    Button select;
    TextBlock count;
    string query="", page="games";
    bool busy, closed, scanning;
    int scanVersion;
    UpdateResult updateInfo, skillUpdate;
    string updateMessage;
    bool updateError;

    T Get<T>(string name) where T:FrameworkElement { return (T)root.FindName(name); }
    static SolidColorBrush Brush(string hex) {
        var result = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        result.Freeze();
        return result;
    }
    static TextBlock Label(string value, double size=14, string color=Ink) {
        return new TextBlock {Text=value,FontSize=size,Foreground=Brush(color),VerticalAlignment=VerticalAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis};
    }
    static TextBlock Glyph(int code, string color) {
        var t=Label(((char)code).ToString(),17,color);
        t.FontFamily=new FontFamily("Segoe MDL2 Assets");
        return t;
    }
    static void NameControl(DependencyObject obj,string value) { AutomationProperties.SetName(obj,value); }
    static void AddDocked(DockPanel parent,UIElement child,Dock side) {
        DockPanel.SetDock(child,side);
        parent.Children.Add(child);
    }
    static Border Box(UIElement child, int padding) {
        return new Border {Child=child,CornerRadius=new CornerRadius(8),Padding=new Thickness(padding,0,padding,0),
            BorderThickness=new Thickness(1),BorderBrush=Brush("#D9D6DB"),Background=Brush("#FFFFFF")};
    }
    static Button ActionButton(string name, Action click) {
        var button=new Button {Content=name,Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        button.Click += delegate { click(); };
        return button;
    }
    void Rail(string id, int glyph, string name, bool selected, bool menu=false) {
        var button=Get<Button>(id);
        var contents=new DockPanel();
        if (glyph!=0) {
            var symbol=Glyph(glyph,selected ? "#FF8171" : "#C6C2CD");
            symbol.Margin=new Thickness(0,0,11,0);
            AddDocked(contents,symbol,Dock.Left);
        }
        if (menu) AddDocked(contents,Glyph(0xE70D,"#C6C2CD"),Dock.Right);
        var title=Label(name,14,selected ? "#FFFFFF" : "#E2DFE6");
        if (selected) title.FontWeight=FontWeights.SemiBold;
        if (id=="Mode") title.TextWrapping=TextWrapping.Wrap;
        contents.Children.Add(title);
        button.Content=contents;
        button.Background=Brush(selected ? "#473338" : id=="Mode" ? "#36343C" : "#252329");
        NameControl(button,name);
    }
    void Choose(Button button,string[] keys,string[] names,string current,string action) {
        var menu=new ContextMenu {Placement=PlacementMode.Bottom,PlacementTarget=button,MinWidth=192,FontSize=14};
        for (int i=0;i<keys.Length;i++) {
            string key=keys[i];
            var option=new MenuItem {Header=names[i],IsChecked=key==current,MinHeight=34};
            option.Click += delegate { Change(new {action=action,value=key}); };
            menu.Items.Add(option);
        }
        menu.IsOpen=true;
    }

    public Panel(bool start=true,string initialPage="games") {
        Title="NotNow";
        page=initialPage;
        Width=880; Height=650; MinWidth=760; MinHeight=535;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        FontFamily=new FontFamily("Segoe UI, Yu Gothic UI, Malgun Gothic, Microsoft YaHei UI");
        root=(Grid)XamlReader.Parse(global::Resources.Read("Theme.xaml"));
        Content=root;
        using (var stream=global::Resources.Open("notnow.gif")) {
            var image=new GifBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];
            image.Freeze();
            Get<Image>("Logo").Source=image;
        }
        using(var stream=global::Resources.Open("notnow.ico")) {
            var icon=new IconBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            Icon=icon.Frames.OrderBy(frame=>Math.Abs(frame.PixelWidth-32)).First();
        }
        tools=Get<StackPanel>("Tools");
        rows=Get<ListBox>("Rows");
        power=Get<CheckBox>("Power");
        power.Click += delegate { Change(new {action="enable",value=power.IsChecked==true}); };
        Get<Button>("Language").Click += delegate(object sender,RoutedEventArgs e) {
            Choose((Button)sender,languages,languageNames,text.Code,"uiLanguage");
        };
        Get<Button>("Mode").Click += delegate(object sender,RoutedEventArgs e) {
            Choose((Button)sender,modes,modes.Select(m=>text[m]).ToArray(),model.mode,"mode");
        };
        foreach (string p in pages) {
            string key=p;
            Nav(p).Click += delegate {
                if (key==page) return;
                ShowPage(key);
                if (key=="history") Change(new {action="read"},false);
                if (key=="updates" && updateInfo==null) RunUpdate("updates");
            };
        }
        Get<Button>("Refresh").Click += delegate { Refresh(); };
        rows.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler(RowClick));
        Closed += delegate {closed=true; scanVersion++;};
        root.IsEnabled=false;
        Get<TextBlock>("Empty").Text=text["loading"];
        if (start) Loaded += delegate { Refresh(); };
    }
    public void Raise() {
        if (WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
        Activate();
        if (!busy) Refresh();
    }
    Button Nav(string p) { return Get<Button>(Char.ToUpperInvariant(p[0])+p.Substring(1)); }
    void RowClick(object sender,RoutedEventArgs e) {
        var box=e.OriginalSource as CheckBox;
        if (box!=null && box.Tag is string)
            Change(new {action="games",value=box.IsChecked==true,ids=new[]{(string)box.Tag}});
    }
    void Message(string key,bool error=false) {
        var message=Get<TextBlock>("Message");
        message.Text=text[key];
        message.Foreground=Brush(error ? Accent : Muted);
    }
    void Refresh() {
        if (busy) return;
        if (page=="updates" && model!=null) { RunUpdate("updates"); return; }
        if (page=="games") { library=null; scanning=false; scanVersion++; }
        Change(new {action="read"},false);
    }
    async void Change(object request,bool saving=true) {
        if (busy || closed) return;
        busy=true;
        root.IsEnabled=false;
        Message(saving ? "saving" : "loading");
        string failure=null;
        try {
            var next=await Task.Run(()=>Bridge.Send(request));
            if (next.error!=null) failure=next.error;
            else model=next;
        } catch (Exception) { failure="failed"; }
        if (closed) return;
        busy=false;
        root.IsEnabled=true;
        if (model!=null) {
            var viewer=FindScroll(rows);
            double offset=viewer==null?0:viewer.VerticalOffset;
            Bind(model,library,page);
            if (viewer!=null) viewer.ScrollToVerticalOffset(offset);
            if (saving && failure==null && model.enabled && (page!="games" || model.autoGames)) Message("saved");
        } else {
            Get<TextBlock>("Empty").Text=text["failed"];
            Get<Button>("Refresh").Content=text["refresh"];
            foreach (string p in pages) Nav(p).IsEnabled=false;
            power.IsEnabled=false;
            Get<Button>("Mode").IsEnabled=false;
        }
        if (failure!=null) Message(failure,true);
        else if (page=="updates" && updateInfo==null) RunUpdate("updates");
    }
    internal void Bind(Model snapshot, List<GameRow> games, string view) {
        root.IsEnabled=true;
        model=snapshot;
        library=games;
        ShowPage(view);
    }
    void ShowPage(string nextPage) {
        page=nextPage;
        text=new Labels(model.language);
        power.IsEnabled=true;
        Get<Button>("Mode").IsEnabled=true;
        power.IsChecked=model.enabled;
        NameControl(power,text["power"]);
        Get<TextBlock>("PowerLabel").Text=text["power"];
        Get<TextBlock>("PowerValue").Text=text[model.enabled?"on":"off"];
        Get<TextBlock>("ModeLabel").Text=text["mode"];
        for (int i=0;i<pages.Length;i++) {
            Nav(pages[i]).IsEnabled=true;
            Rail(Nav(pages[i]).Name,symbols[i],text[pages[i]],pages[i]==page);
        }
        Rail("Language",0xE774,languageNames[text.Index],false,true);
        Rail("Mode",0,text[model.mode],false,true);
        Get<TextBlock>("Title").Text=text[page=="games"?"library":page];
        Get<TextBlock>("Hint").Text=text[page+"Hint"];
        Get<Button>("Refresh").Content=text["refresh"];
        rows.ItemsSource=null;
        rows.Items.Clear();
        rows.ItemTemplate=null;
        tools.Children.Clear();
        Message(model.enabled ? "quiet" : "paused");
        if (page=="games") GamePage();
        else if (page=="processes") ProcessPage();
        else if (page=="history") HistoryPage();
        else UpdatePage();
    }

    TextBox Edit(string hint, DockPanel container) {
        var input=new TextBox {Padding=new Thickness(0,4,0,4),VerticalContentAlignment=VerticalAlignment.Center,
            BorderThickness=new Thickness(0),Background=Brush("#FFFFFF"),FontSize=14,Height=38};
        NameControl(input,hint);
        var field=new Grid();
        var placeholder=Label(hint,14,Muted);
        placeholder.IsHitTestVisible=false;
        field.Children.Add(input);
        field.Children.Add(placeholder);
        input.TextChanged += delegate {placeholder.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;};
        var outline=Box(field,12);
        input.IsKeyboardFocusWithinChanged += delegate {
            outline.BorderBrush=Brush(input.IsKeyboardFocusWithin?Accent:"#D9D6DB");
        };
        container.Children.Add(outline);
        return input;
    }

    async void Scan() {
        scanning=true;
        int version=++scanVersion;
        List<GameRow> found;
        try {
            found=await Task.Run(()=>GameCatalog.Detect(null).Games.OrderBy(g=>g.Name,StringComparer.CurrentCultureIgnoreCase)
                .Select(g=>new GameRow(g)).ToList());
        } catch (Exception) {
            if (!closed && scanVersion==version) {
                scanning=false;
                Get<TextBlock>("Empty").Text=text["failed"];
            }
            return;
        }
        if (closed || scanVersion!=version) return;
        scanning=false;
        library=found;
        if (page=="games") Filter();
    }
    void GamePage() {
        var toolbar=new DockPanel();
        var automatic=new CheckBox {Style=(Style)root.Resources["Switch"],IsChecked=model.autoGames,Margin=new Thickness(6,0,0,0)};
        NameControl(automatic,text["autoGames"]);
        automatic.Click += delegate { Change(new {action="autoGames",value=automatic.IsChecked==true}); };
        AddDocked(toolbar,automatic,Dock.Right);
        var title=Label(text["autoGames"]);
        title.Margin=new Thickness(14,0,0,0);
        AddDocked(toolbar,title,Dock.Right);
        search=Edit(text["search"],toolbar);
        search.Text=query;
        search.TextChanged += delegate { query=search.Text; Filter(); };
        tools.Children.Add(toolbar);
        var header=new DockPanel {Margin=new Thickness(1,8,0,8)};
        select=ActionButton("",delegate {
            Change(new {action="games",value=visible.Any(g=>!g.Active),ids=visible.Select(g=>g.Id).ToArray()});
        });
        select.BorderBrush=Brush("#FAFAF9");
        select.Background=Brush("#FAFAF9");
        select.Foreground=Brush(Accent);
        select.FontWeight=FontWeights.SemiBold;
        AddDocked(header,select,Dock.Right);
        count=Label("",13,Muted);
        header.Children.Add(count);
        tools.Children.Add(header);
        rows.ItemTemplate=(DataTemplate)root.Resources["GameRow"];
        if (model.enabled && !model.autoGames) Message("autoOff");
        else if (model.enabled && model.mode=="fullscreen") Message("fullOnly");
        Filter();
        if (library==null && !scanning) Scan();
    }
    void Filter() {
        var off=new HashSet<string>(model.disabled);
        visible=(library??new List<GameRow>()).Where(g=>(g.Name+" "+g.Store).IndexOf(query.Trim(),
            StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
        foreach (var g in visible) g.Active=!off.Contains(g.Id);
        var active=visible.Count(g=>g.Active);
        select.Content=text[active==visible.Count && active!=0 ? "deselect" : "select"];
        select.IsEnabled=visible.Count>0;
        count.Text=(query.Trim().Length==0?"":text["matches"]+"  ·  ")+String.Format(text["selected"],active,visible.Count);
        rows.ItemsSource=visible;
        Get<TextBlock>("Empty").Text=library==null ? text["loading"] :
            visible.Count>0 ? "" : text[library.Count==0?"emptyGames":"noMatches"];
    }

    static ScrollViewer FindScroll(DependencyObject parent) {
        var current=parent as ScrollViewer;
        if (current!=null) return current;
        for (int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++) {
            var result=FindScroll(VisualTreeHelper.GetChild(parent,i));
            if (result!=null) return result;
        }
        return null;
    }
    static Border Row(UIElement child) {
        return new Border {Child=child,Background=Brush("#FFFFFF"),Padding=new Thickness(15,12,13,12),
            BorderThickness=new Thickness(0,0,0,1),BorderBrush=Brush("#EFEDF0")};
    }
    void ProcessPage() {
        var bar=new DockPanel {Margin=new Thickness(0,0,0,10)};
        var browse=ActionButton(text["browse"],delegate {
            var dialog=new OpenFileDialog {Filter="*.exe|*.exe",CheckFileExists=true,RestoreDirectory=true};
            if (dialog.ShowDialog(this)==true) process.Text=dialog.SafeFileName;
        });
        AddDocked(bar,browse,Dock.Right);
        process=Edit(text["processName"]+"  ·  game.exe",bar);
        process.MaxLength=199;
        tools.Children.Add(bar);
        var line=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Margin=new Thickness(0,0,0,14)};
        var add=ActionButton(text["include"],delegate { Change(new {action="process",name=process.Text,rule="include"}); });
        add.Background=Brush(Accent); add.Foreground=Brush("#FFFFFF"); add.BorderBrush=Brush(Accent);
        line.Children.Add(ActionButton(text["exclude"],delegate { Change(new {action="process",name=process.Text,rule="exclude"}); }));
        line.Children.Add(add);
        tools.Children.Add(line);
        foreach (string name in model.games.Union(model.excluded).OrderBy(n=>n)) {
            var key=name;
            var item=new DockPanel();
            AddDocked(item,ActionButton(text["remove"],delegate {Change(new {action="process",name=key,rule="remove"});}),Dock.Right);
            var info=new StackPanel();
            var title=Label(name+".exe",15); title.ToolTip=title.Text;
            info.Children.Add(title);
            var excluded=model.excluded.Contains(name);
            info.Children.Add(Label(text[excluded?"excluded":"included"],13,excluded?Accent:Muted));
            item.Children.Add(info);
            rows.Items.Add(Row(item));
        }
        Get<TextBlock>("Empty").Text=rows.Items.Count==0?text["emptyProcesses"]:"";
    }
    void UpdatePage() {
        Get<Button>("Refresh").Content=text["checkUpdates"];
        Get<TextBlock>("Empty").Text="";
        Message(updateMessage??"",updateError);
        var app=updateInfo==null?null:updateInfo.app;
        var version=app!=null && app.current!=null ? String.Format(text["currentBuild"],app.current) : "";
        string appHint=app==null ? text["updateAppHint"] :
            app.supported ? version : app.detail!=null ? text[app.detail] : text["appUnsupported"];
        UpdateRow("desktopApp",appHint,"updateAppLabel","updateApp",app!=null && app.supported);
        var skillHint=updateInfo==null ? text["updateSkillHint"] :
            updateInfo.skills==0 ? text["noSkills"] : String.Format(text["managedSkills"],updateInfo.skills);
        UpdateRow("notnowSkills",skillHint,"updateSkillLabel","updateSkill",updateInfo!=null && updateInfo.skills>0);
        if (skillUpdate!=null) {
            var summary=String.Format(text["skillSummary"],skillUpdate.updated,skillUpdate.current,
                skillUpdate.preserved,skillUpdate.missing);
            var detail=Label(summary,13,Muted);
            detail.TextWrapping=TextWrapping.Wrap;
            rows.Items.Add(Row(detail));
        }
    }

    void UpdateRow(string title,string subtitle,string buttonLabel,string action,bool enabled) {
        var item=new DockPanel();
        var button=ActionButton(text[buttonLabel],delegate { RunUpdate(action); });
        button.IsEnabled=enabled;
        if (action=="updateApp" && enabled) {
            button.Background=Brush(Accent);
            button.BorderBrush=Brush(Accent);
            button.Foreground=Brush("#FFFFFF");
        }
        AddDocked(item,button,Dock.Right);
        var info=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
        var heading=Label(text[title],15);
        heading.FontWeight=FontWeights.SemiBold;
        info.Children.Add(heading);
        var detail=Label(subtitle,13,Muted);
        detail.Margin=new Thickness(0,4,0,0);
        detail.TextWrapping=TextWrapping.Wrap;
        info.Children.Add(detail);
        item.Children.Add(info);
        rows.Items.Add(Row(item));
    }

    async void RunUpdate(string action) {
        if (closed || busy) return;
        busy=true;
        root.IsEnabled=false;
        Message(action=="updates"?"checkingUpdates":"applyingUpdates");
        string restart=null;
        string result=null;
        bool error=false;
        try {
            var info=await Task.Run(()=>Bridge.Updates(action));
            error=info.error!=null;
            if (error) result=info.error;
            else if (action=="updates") updateInfo=info;
            else if (action=="updateApp") {
                updateInfo.app.current=info.current;
                restart=info.restart;
                result=restart==null ? "appCurrent" : "appRestart";
            } else {
                skillUpdate=info;
                result=info.updated==0 ? null : "skillsUpdated";
            }
        } catch (Exception) {
            result="failed";
            error=true;
        }
        busy=false;
        if (closed) return;
        root.IsEnabled=true;
        updateMessage=result;
        updateError=error;
        ShowPage("updates");
        if (restart!=null) {
            try {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(restart,"restart") {
                    UseShellExecute=false,WorkingDirectory=Environment.CurrentDirectory
                });
            } catch (Exception) {
                updateMessage="restartFailed";
                updateError=true;
                Message(updateMessage,true);
            }
        }
    }

    void HistoryPage() {
        if (model.enabled) Message("");
        foreach (var entry in model.recent) {
            var item=new DockPanel();
            string id=entry.id;
            if (entry.status=="pending" || entry.status=="held" || entry.status=="approved") {
                if (entry.status!="approved")
                    AddDocked(item,ActionButton(text["resume"],delegate { Change(new {action="resume",id=id}); }),Dock.Right);
                if (entry.status!="held")
                    AddDocked(item,ActionButton(text["hold"],delegate { Change(new {action="hold",id=id}); }),Dock.Right);
            }
            var info=new StackPanel();
            string time=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddMilliseconds(entry.createdAt)
                .ToLocalTime().ToString("g",CultureInfo.GetCultureInfo(text.Code));
            var title=Label(text[entry.kind]+"   ·   "+entry.agent,15);
            title.FontWeight=FontWeights.SemiBold;
            info.Children.Add(title);
            string operation=entry.intent;
            if (entry.source=="hook") {
                string prefix=entry.kind+" via ";
                operation=entry.intent.StartsWith(prefix,StringComparison.Ordinal) ?
                    text["tool"]+" · "+entry.intent.Substring(prefix.Length) : text[entry.intent];
            }
            var description=Label(operation,13);
            description.ToolTip=entry.intent;
            description.Margin=new Thickness(0,3,0,4);
            info.Children.Add(description);
            var why=String.Join(", ",entry.reasons.Select(r=>text[r=="game"?"games":r=="fullscreen"?"fullscreenReason":r]));
            var detail=Label(text[entry.status]+"   ·   "+why+"   ·   "+time,12,Muted);
            detail.ToolTip=detail.Text+"   ·   "+id;
            info.Children.Add(detail);
            item.Children.Add(info);
            rows.Items.Add(Row(item));
        }
        Get<TextBlock>("Empty").Text=rows.Items.Count==0?text["emptyHistory"]:"";
    }
}
