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
using System.Windows.Input;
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
        Art=await Artwork.OnWorker(()=>Artwork.Load(Source));
    }
    public bool Active {
        get { return active; }
        set {
            if (active==value) return;
            active=value;
            Notify("Active");
        }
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
    public GameRow(ManualGame process,string sourceLabel) {
        Name=process.name+".exe";
        Id=process.id;
        Store=sourceLabel;
        requested=true;
    }
}

internal sealed partial class Panel : Window {
    const string Ink="#262329", Muted="#68646C", Accent="#C62D24";
    static readonly string[] pages={"games","processes","history","agents","updates","settings"};
    static readonly string[] modes={"all","game","game-running","fullscreen","game-or-fullscreen","game-pointer"};
    static readonly string[] languages={"en","ja","ko","zh-CN"};
    static readonly string[] languageNames={"English","日本語","한국어","简体中文"};
    static readonly int[] symbols={0xE7FC,0xECAA,0xE81C,0xE716,0xE895};
    readonly Grid root;
    readonly ListBox rows;
    readonly SmoothWheel rowsWheel;
    readonly StackPanel tools;
    readonly CheckBox power;
    readonly RunningProcessPicker processPicker;
    Button running;
    StackPanel processActions;
    readonly SemaphoreSlim operation=new SemaphoreSlim(1);
    readonly ChoiceMenu chooser;
    readonly Func<string,UpdateResult> updateRequest;
    int pendingChanges;
    string changeError;
    bool saveRequested;
    CheckBox automatic;
    Model model;
    Labels text = Labels.Current();
    List<GameRow> library;
    List<GameRow> manualLibrary=new List<GameRow>();
    List<GameRow> visible = new List<GameRow>();
    TextBox search, process;
    Button select;
    TextBlock count;
    string query="", page="games";
    bool updating, closed, scanning;
    bool loadingPreferences;
    DesktopPreferences preferences;
    readonly Dictionary<string,CheckBox> preferenceSwitches=new Dictionary<string,CheckBox>();
    int scanVersion;
    UpdateResult updateInfo, skillUpdate;
    string updateMessage;
    bool updateError;
    Button appUpdateButton, skillUpdateButton;
    TextBlock appUpdateDetail, skillUpdateDetail, updateSummary;
    TextBlock appUpdateStatus, skillUpdateStatus;
    internal bool IsWorking { get { return pendingChanges!=0 || updating || loadingPreferences || loadingAgents || processPicker.IsLoading; } }
    internal bool IsChooserOpen { get { return chooser.Owner!=null; } }

    static Panel() { Motion.RegisterButtonHover(); }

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
        if (menu) {
            var arrow=Glyph(0xE70D,"#C6C2CD");
            arrow.RenderTransformOrigin=new Point(.5,.5);
            var turn=new RotateTransform(chooser.Owner==button?180:0);
            arrow.RenderTransform=turn;
            button.Tag=turn;
            AddDocked(contents,arrow,Dock.Right);
        }
        var title=Label(name,14,selected ? "#FFFFFF" : "#E2DFE6");
        if (selected) title.FontWeight=FontWeights.SemiBold;
        if (id=="Mode") title.TextWrapping=TextWrapping.Wrap;
        contents.Children.Add(title);
        button.Content=contents;
        button.Background=Brush(selected ? "#473338" : id=="Mode" ? "#36343C" : "#252329");
        NameControl(button,name);
    }
    void Choose(Button button,string[] keys,string[] names,string current,string action) {
        bool animated=button.IsMouseOver;
        if (chooser.Owner==button) {
            chooser.Close(true,animated);
            return;
        }
        chooser.Open(button,names,Array.IndexOf(keys,current),text["currentChoice"],index=>{
            var key=keys[index];
            if (key!=current) Change(new {action=action,value=key});
        },animated);
    }

    public Panel(bool start=true,string initialPage="games",Func<string,UpdateResult> updater=null) {
        Title="NotNow";
        updateRequest=updater??Bridge.Updates;
        page=initialPage;
        Width=880; Height=650; MinWidth=760; MinHeight=535;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        FontFamily=new FontFamily("Segoe UI, Yu Gothic UI, Malgun Gothic, Microsoft YaHei UI");
        root=(Grid)XamlReader.Parse(global::Resources.Read("Theme.xaml"));
        chooser=new ChoiceMenu(Get<Canvas>("ChoiceLayer"),(Style)root.Resources["Choice"]);
        Content=root;
        new GifLogo(this,Get<Image>("Logo"));
        using(var stream=global::Resources.Open("notnow.ico")) {
            var icon=new IconBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            Icon=icon.Frames.OrderBy(frame=>Math.Abs(frame.PixelWidth-32)).First();
        }
        tools=Get<StackPanel>("Tools");
        rows=Get<ListBox>("Rows");
        rowsWheel=new SmoothWheel(rows);
        new SmoothWheel(Get<ListBox>("RunningNames"));
        power=Get<CheckBox>("Power");
        processPicker=new RunningProcessPicker(root,(executable,rule)=>{
            CloseProcessPicker(false);
            process.Text=executable;
            process.Focus();
            process.CaretIndex=process.Text.Length;
            Change(new {action="process",name=executable,rule=rule});
        },()=>CloseProcessPicker(true));
        power.Click += delegate {
            Motion.Switch(power);
            Change(new {action="enable",value=power.IsChecked==true});
        };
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
                if (key=="updates" && updateInfo==null && !updating) RunUpdate("updates");
                if (key=="settings") RunPreferences();
            };
        }
        Get<Button>("Refresh").Click += delegate { Refresh(); };
        Get<Button>("Overlay").Click+=delegate {
            Desktop.ToggleOverlay();
        };
        rows.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler(RowClick));
        PreviewMouseDown += delegate(object sender,MouseButtonEventArgs e) {
            if (chooser.Owner!=null && !chooser.Contains(e.OriginalSource as DependencyObject))
                chooser.Close(false,true);
        };
        PreviewKeyDown += delegate(object sender,KeyEventArgs e) { chooser.OnKeyDown(e); };
        Deactivated += delegate { chooser.Close(false); };
        Closed += delegate {chooser.Close(false); processPicker.Close(); closed=true; scanVersion++;};
        root.IsEnabled=false;
        Get<TextBlock>("Empty").Text=text["loading"];
        if (start) Loaded += delegate { Refresh(); };
    }
    public void Raise() {
        if (WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
        Activate();
        if (!IsWorking) Refresh();
    }
    Button Nav(string p) { return Get<Button>(Char.ToUpperInvariant(p[0])+p.Substring(1)); }
    void RowClick(object sender,RoutedEventArgs e) {
        var box=e.OriginalSource as CheckBox;
        var game=box==null?null:box.DataContext as GameRow;
        if (game==null) return;
        Motion.Switch(box);
        game.Active=box.IsChecked==true;
        UpdateGameCount();
        Change(new {action="games",value=game.Active,ids=new[]{game.Id}});
    }
    void Message(string key,bool error=false) {
        var message=Get<TextBlock>("Message");
        message.ToolTip=null;
        message.Text=text[key];
        message.Foreground=Brush(error ? Accent : Muted);
    }
    void Feedback(string key,bool error=false) {
        var label=Get<TextBlock>("Feedback");
        var value=text[key];
        if (label.Text==value) return;
        label.Text=value;
        label.Foreground=Brush(error ? Accent : "#34644D");
        if (value.Length>0) Motion.Reveal(label,140);
    }
    async void IndicateSave() {
        await Task.Delay(140);
        if (!closed && pendingChanges>0 && saveRequested) Feedback("saving");
    }
    void Refresh() {
        if (page=="agents" && model!=null) { RunAgents(); return; }
        if (page=="updates" && model!=null) { RunUpdate("updates"); return; }
        if (page=="settings" && model!=null) { RunPreferences(); return; }
        if (page=="games" && model!=null && !scanning) Scan();
        Change(new {action="read"},false);
    }
    async void Change(object request,bool saving=true) {
        if (closed) return;
        if (pendingChanges++==0) {
            changeError=null;
            saveRequested=false;
        }
        if (saving && !saveRequested) {
            saveRequested=true;
            Feedback("");
            IndicateSave();
        }
        await operation.WaitAsync();
        try {
            if (closed) return;
            var next=await Task.Run(()=>Bridge.Send(request));
            if (next.error!=null) changeError=next.error;
            else model=next;
        } catch (Exception) {
            changeError="failed";
        } finally {
            int remaining=--pendingChanges;
            operation.Release();
            if (!closed && remaining==0) ApplyChanges();
        }
    }
    void ApplyChanges() {
        if (model==null) {
            root.IsEnabled=true;
            Get<TextBlock>("Empty").Text=text["failed"];
            Get<Button>("Refresh").Content=text["refresh"];
            foreach (string p in pages) Nav(p).IsEnabled=false;
            power.IsEnabled=false;
            Get<Button>("Mode").IsEnabled=false;
            Get<Button>("Language").IsEnabled=false;
            return;
        }

        if (!root.IsEnabled || new Labels(model.language).Code!=text.Code ||
            !Nav("games").IsEnabled) {
            var scroll=SmoothWheel.FindViewer(rows);
            double offset=scroll==null?0:scroll.VerticalOffset;
            string draft=page=="processes" && process!=null?process.Text:null;
            root.IsEnabled=true;
            ShowPage(page,false);
            if (draft!=null) process.Text=draft;
            if (offset>0 && scroll!=null) scroll.ScrollToVerticalOffset(offset);
        } else {
            SyncControls();
            ApplyNotice();
            if (page=="games") {
                if (SyncGameSelections()) Filter();
            }
            else if (page=="processes") SyncProcesses();
            else if (page=="history") HistoryPage();
        }

        if (changeError!=null) Feedback(changeError,true);
        else if (saveRequested) Feedback("saved");
        else Feedback("");
        if (page=="updates" && updateInfo==null) RunUpdate("updates");
    }
    internal void Bind(Model snapshot, List<GameRow> games, string view) {
        root.IsEnabled=true;
        model=snapshot;
        library=games;
        ShowPage(view,false);
    }
    string displayedMode;
    void SyncControls() {
        power.IsChecked=model.enabled;
        var value=Get<TextBlock>("PowerValue");
        value.Text=text[model.enabled?"on":"off"];
        value.Foreground=Brush(model.enabled?"#FFFFFF":"#DFCFD1");
        if (displayedMode==model.mode) return;
        displayedMode=model.mode;
        Rail("Mode",0,text[model.mode],false,true);
    }
    void ApplyNotice() {
        if (page=="updates" || page=="agents") return;
        if (!model.enabled) { Message("paused"); return; }
        if (page=="processes") { Message("quiet"); return; }
        if (page=="games" && !model.autoGames) { Message("autoOff"); return; }
        if (page=="games" && model.mode=="fullscreen") { Message("fullOnly"); return; }
        Message("");
    }
    void ShowPage(string nextPage,bool animate=true) {
        chooser.Close(false);
        rowsWheel.Stop();
        CloseProcessPicker(false);
        page=nextPage;
        text=new Labels(model.language);
        displayedMode=null;
        power.IsEnabled=true;
        Get<Button>("Mode").IsEnabled=true;
        Get<Button>("Language").IsEnabled=true;
        NameControl(power,text["power"]);
        Get<TextBlock>("PowerLabel").Text=text["power"];
        Get<TextBlock>("ModeLabel").Text=text["mode"];
        for (int i=0;i<pages.Length;i++) {
            Nav(pages[i]).IsEnabled=true;
            if (pages[i]!="settings") Rail(Nav(pages[i]).Name,symbols[i],text[pages[i]],pages[i]==page);
        }
        var settings=Nav("settings");
        settings.Content=Glyph(0xE713,page=="settings"?"#FF8171":"#C6C2CD");
        settings.Background=Brush(page=="settings"?"#473338":"#252329");
        settings.ToolTip=text["settings"];
        NameControl(settings,text["settings"]);
        Rail("Language",0xE774,languageNames[text.Index],false,true);
        SyncControls();
        Get<TextBlock>("Title").Text=text[page=="games"?"library":page];
        Get<TextBlock>("Hint").Text=text[page+"Hint"];
        Get<Button>("Refresh").Content=text["refresh"];
        var overlay=Get<Button>("Overlay");
        overlay.Content=text["overlayButton"];
        overlay.ToolTip=text["overlayHint"];
        Get<Button>("Refresh").IsEnabled=true;
        rows.ItemsSource=null;
        rows.Items.Clear();
        rows.ItemTemplate=null;
        tools.Children.Clear();
        ApplyNotice();
        Feedback("");
        if (page=="games") GamePage();
        else if (page=="processes") ProcessPage();
        else if (page=="history") HistoryPage();
        else if (page=="agents") AgentsPage();
        else if (page=="updates") UpdatePage();
        else SettingsPage();
        if (animate) Motion.Reveal(Get<Grid>("PageSurface"),180,4);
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
        if (page=="games") {
            SyncGameSelections();
            Filter();
        }
    }
    void GamePage() {
        var toolbar=new DockPanel();
        automatic=new CheckBox {Style=(Style)root.Resources["Switch"],IsChecked=model.autoGames,Margin=new Thickness(6,0,0,0)};
        NameControl(automatic,text["autoGames"]);
        automatic.Click += delegate {
            Motion.Switch(automatic);
            Change(new {action="autoGames",value=automatic.IsChecked==true});
        };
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
            bool value=visible.Any(g=>!g.Active);
            foreach (var game in visible) game.Active=value;
            UpdateGameCount();
            Change(new {action="games",value=value,ids=visible.Select(g=>g.Id).ToArray()});
        });
        select.BorderBrush=Brush("Transparent");
        select.Background=Brush("Transparent");
        select.Foreground=Brush(Accent);
        select.FontWeight=FontWeights.SemiBold;
        AddDocked(header,select,Dock.Right);
        count=Label("",13,Muted);
        header.Children.Add(count);
        tools.Children.Add(header);
        rows.ItemTemplate=(DataTemplate)root.Resources["GameRow"];
        SyncGameSelections();
        Filter();
        if (library==null && !scanning) Scan();
    }
    void Filter() {
        visible=manualLibrary.Concat(library??new List<GameRow>()).Where(g=>(g.Name+" "+g.Store).IndexOf(query.Trim(),
            StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
        rows.ItemsSource=visible;
        Get<TextBlock>("Empty").Text=visible.Count>0 ? "" : library==null ? text["loading"] :
            text[library.Count+manualLibrary.Count==0?"emptyGames":"noMatches"];
        UpdateGameCount();
    }
    bool SyncGameSelections() {
        automatic.IsChecked=model.autoGames;
        var off=new HashSet<string>(model.disabled);
        var processes=model.manualGames??new ManualGame[0];
        var sourceLabel=text["manualGame"];
        bool changed=!processes.Select(item=>item.id).SequenceEqual(manualLibrary.Select(row=>row.Id)) ||
            manualLibrary.Any(row=>row.Store!=sourceLabel);
        if (changed) manualLibrary=processes.Select(item=>new GameRow(item,sourceLabel)).ToList();
        foreach (var game in manualLibrary) game.Active=!off.Contains(game.Id);
        if (library!=null)
            foreach (var game in library) game.Active=!off.Contains(game.Id);
        UpdateGameCount();
        return changed;
    }
    void UpdateGameCount() {
        var active=visible.Count(g=>g.Active);
        select.Content=text[active==visible.Count && active!=0 ? "deselect" : "select"];
        select.IsEnabled=visible.Count>0;
        count.Text=(query.Trim().Length==0?"":text["matches"]+"  ·  ")+String.Format(text["selected"],active,visible.Count);
    }

    // Preserve the existing row and its bindings when the server returned the same values.
    void ReconcileRows<T>(IEnumerable<T> data,Func<T,object> keyFor,Func<T,Border> create) {
        var existing=rows.Items.Cast<Border>().ToDictionary(row=>row.Tag);
        var desired=data.Select(item=>{
            object key=keyFor(item);
            Border row;
            if (!existing.TryGetValue(key,out row)) {
                row=create(item);
                row.Tag=key;
            }
            return row;
        }).ToList();
        var keep=new HashSet<Border>(desired);
        for (int i=rows.Items.Count-1;i>=0;i--) {
            if (!keep.Contains((Border)rows.Items[i])) rows.Items.RemoveAt(i);
        }
        for (int i=0;i<desired.Count;i++) {
            var row=desired[i];
            if (i<rows.Items.Count && rows.Items[i]==row) continue;
            rows.Items.Remove(row);
            rows.Items.Insert(i,row);
        }
    }
    static Border Row(UIElement child) {
        return new Border {Child=child,Background=Brush("#FFFFFF"),Padding=new Thickness(15,12,13,12),
            BorderThickness=new Thickness(0,0,0,1),BorderBrush=Brush("#EFEDF0")};
    }
    void ProcessPage() {
        var bar=new DockPanel {Margin=new Thickness(0,0,0,10)};
        var browse=ActionButton(text["browse"],delegate {
            var dialog=new OpenFileDialog {Filter="*.exe|*.exe",CheckFileExists=true,RestoreDirectory=true};
            if (dialog.ShowDialog(this)==true) {
                CloseProcessPicker(false);
                process.Text=dialog.SafeFileName;
            }
        });
        AddDocked(bar,browse,Dock.Right);
        running=ActionButton(text["runningProcesses"],delegate {
            if (processPicker.IsOpen) CloseProcessPicker(true);
            else {
                running.Content=text["closeRunning"];
                processActions.IsEnabled=false;
                processPicker.Open(text);
            }
        });
        AddDocked(bar,running,Dock.Right);
        process=Edit(text["processName"]+"  ·  game.exe",bar);
        process.MaxLength=199;
        tools.Children.Add(bar);
        processActions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Margin=new Thickness(0,0,0,14)};
        var add=ActionButton(text["include"],delegate { Change(new {action="process",name=process.Text,rule="include"}); });
        add.Background=Brush(Accent); add.Foreground=Brush("#FFFFFF"); add.BorderBrush=Brush(Accent);
        processActions.Children.Add(ActionButton(text["exclude"],delegate { Change(new {action="process",name=process.Text,rule="exclude"}); }));
        processActions.Children.Add(add);
        tools.Children.Add(processActions);
        SyncProcesses();
    }
    void CloseProcessPicker(bool restoreFocus) {
        if (!processPicker.IsOpen) return;
        processPicker.Close();
        running.Content=text["runningProcesses"];
        processActions.IsEnabled=true;
        if (restoreFocus) running.Focus();
    }
    void SyncProcesses() {
        var excluded=new HashSet<string>(model.excluded);
        var names=model.games.Union(model.excluded).OrderBy(n=>n);
        ReconcileRows(names,name=>Tuple.Create(name,excluded.Contains(name)), name=>{
            var item=new DockPanel();
            AddDocked(item,ActionButton(text["remove"],delegate {Change(new {action="process",name=name,rule="remove"});}),Dock.Right);
            var info=new StackPanel();
            var title=Label(name+".exe",15); title.ToolTip=title.Text;
            info.Children.Add(title);
            var isExcluded=excluded.Contains(name);
            info.Children.Add(Label(text[isExcluded?"excluded":"included"],13,isExcluded?Accent:Muted));
            item.Children.Add(info);
            return Row(item);
        });
        Get<TextBlock>("Empty").Text=rows.Items.Count==0?text["emptyProcesses"]:"";
    }
    void SettingsPage() {
        preferenceSwitches.Clear();
        PreferenceRow("startWithWindows","startWithWindowsHint");
        PreferenceRow("desktopShortcut","desktopShortcutHint");
        PreferenceRow("openAfterInstall","openAfterInstallHint");
        PreferenceRow("requireTray","requireTrayHint");
        SyncPreferences();
        Get<TextBlock>("Empty").Text="";
    }

    void PreferenceRow(string key,string hint) {
        var item=new DockPanel();
        var toggle=new CheckBox {Style=(Style)root.Resources["Switch"],Margin=new Thickness(8,0,0,0)};
        NameControl(toggle,text[key]);
        toggle.Click+=delegate {
            Motion.Switch(toggle);
            RunPreferences(key,toggle.IsChecked==true);
        };
        preferenceSwitches.Add(key,toggle);
        AddDocked(item,toggle,Dock.Right);
        var info=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
        var title=Label(text[key],15);
        title.FontWeight=FontWeights.SemiBold;
        info.Children.Add(title);
        var detail=Label(text[hint],13,Muted);
        detail.Margin=new Thickness(0,4,0,0);
        detail.TextWrapping=TextWrapping.Wrap;
        info.Children.Add(detail);
        item.Children.Add(info);
        rows.Items.Add(Row(item));
    }

    void SyncPreferences() {
        foreach (var toggle in preferenceSwitches.Values)
            toggle.IsEnabled=preferences!=null && !loadingPreferences;
        if (preferences==null) return;

        preferenceSwitches["startWithWindows"].IsChecked=preferences.startWithWindows;
        preferenceSwitches["desktopShortcut"].IsChecked=preferences.desktopShortcut;
        preferenceSwitches["openAfterInstall"].IsChecked=preferences.openAfterInstall;
        preferenceSwitches["requireTray"].IsChecked=preferences.requireTray;
        if(preferences.startupConflict) preferenceSwitches["startWithWindows"].IsEnabled=false;
        if(preferences.desktopConflict) preferenceSwitches["desktopShortcut"].IsEnabled=false;
        Message(preferences.startupConflict || preferences.desktopConflict?"windowsShortcutConflict":"");
    }

    async void RunPreferences(string key=null,bool value=false) {
        if (closed || loadingPreferences) return;
        loadingPreferences=true;
        if (page=="settings") {
            SyncPreferences();
            Feedback(key==null?"loading":"saving");
        }
        string failure=null;
        await operation.WaitAsync();
        try {
            if (closed) return;
            var snapshot=await Task.Run(()=>Bridge.Preferences(new {
                action=key==null?"desktopSettings":"desktopPreference",key=key,value=value
            }));
            if (snapshot.error==null) preferences=snapshot;
            else failure=snapshot.error;
        } catch (Exception) {
            failure="windowsShortcutsFailed";
        } finally {
            loadingPreferences=false;
            operation.Release();
        }
        if (page!="settings" || closed) return;
        SyncPreferences();
        Feedback(failure!=null?failure:key!=null?"saved":"",failure!=null);
    }

    void UpdatePage() {
        Get<Button>("Refresh").Content=text["checkUpdates"];
        Get<TextBlock>("Empty").Text="";
        updateSummary=Label("",13,Muted);
        updateSummary.TextWrapping=TextWrapping.Wrap;
        UpdateRow("desktopApp","updateApp",out appUpdateButton,out appUpdateDetail,out appUpdateStatus);
        UpdateRow("notnowSkills","updateSkill",out skillUpdateButton,out skillUpdateDetail,out skillUpdateStatus);
        SyncUpdatePage();
    }

    void SyncUpdatePage() {
        Message(updateMessage??"",updateError);
        Get<Button>("Refresh").IsEnabled=!updating;
        var app=updateInfo==null?null:updateInfo.app;
        var version=app!=null && app.current!=null ? String.Format(text["currentBuild"],app.current) : "";
        appUpdateDetail.Text=app==null ? text["updateAppHint"] : app.detail!=null ? text[app.detail] :
            app.state=="available" ? String.Format(text["newBuild"],app.current,app.latest) : version;
        bool canUpdate=app!=null && (app.state=="available" || app.state=="apply");
        string appState=app==null?null:app.state;
        string appAction=appState=="apply"?"applyBuildLabel":"updateAppLabel";
        ShowUpdateAction(appUpdateButton,appUpdateStatus,canUpdate,appAction,appState=="current",
            appState=="unavailable"?"updateCheckUnavailable":"");
        var skills=updateInfo==null?null:updateInfo.skillCheck;
        string skillError=skills==null?null:skills.detail;
        skillUpdateDetail.Text=updateInfo==null ? text["updateSkillHint"] : updateInfo.skills==0 ? text["noSkills"] :
            skillError!=null ? text[skillError] : skills!=null && skills.available>0 ?
                String.Format(text["availableSkills"],skills.available,updateInfo.skills) :
                String.Format(text["managedSkills"],updateInfo.skills);
        bool skillsCurrent=skills!=null && skills.detail==null && skills.current>0 && skills.current==updateInfo.skills;
        string skillStatus=skillError!=null?"updateCheckUnavailable":
            skills!=null && skills.available==0 && !skillsCurrent?"noSkillUpdates":"";
        ShowUpdateAction(skillUpdateButton,skillUpdateStatus,skills!=null && skills.available>0,"updateSkillLabel",skillsCurrent,skillStatus);
        if (skillUpdate!=null) {
            updateSummary.Text=String.Format(text["skillSummary"],skillUpdate.updated,skillUpdate.currentSkills,
                skillUpdate.preserved,skillUpdate.missing);
            if (updateSummary.Parent==null) rows.Items.Add(Row(updateSummary));
        } else if (skills!=null && skills.detail==null && (skills.preserved>0 || skills.missing>0)) {
            updateSummary.Text=String.Format(text["skillSummary"],0,skills.current,skills.preserved,skills.missing);
            if (updateSummary.Parent==null) rows.Items.Add(Row(updateSummary));
        } else {
            var row=updateSummary.Parent as Border;
            if (row!=null) rows.Items.Remove(row);
        }
    }

    void ShowUpdateAction(Button button,TextBlock status,bool canUpdate,string action,bool current,string other) {
        button.Content=text[action];
        button.Visibility=canUpdate ? Visibility.Visible : Visibility.Collapsed;
        button.IsEnabled=canUpdate && !updating;
        status.Text=text[current?"upToDate":other];
        status.Foreground=Brush(current?"#34644D":Muted);
        status.Visibility=canUpdate || status.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
    }

    void UpdateRow(string title,string action,out Button button,out TextBlock detail,out TextBlock status) {
        var item=new DockPanel();
        button=ActionButton("",delegate { RunUpdate(action); });
        if (action=="updateApp") {
            button.Background=Brush(Accent);
            button.BorderBrush=Brush(Accent);
            button.Foreground=Brush("#FFFFFF");
        }
        var actions=new Grid();
        actions.Children.Add(button);
        status=Label("",13,Muted);
        status.Margin=new Thickness(12,0,0,0);
        status.FontWeight=FontWeights.SemiBold;
        actions.Children.Add(status);
        AddDocked(item,actions,Dock.Right);
        var info=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
        var heading=Label(text[title],15);
        heading.FontWeight=FontWeights.SemiBold;
        info.Children.Add(heading);
        detail=Label("",13,Muted);
        detail.Margin=new Thickness(0,4,0,0);
        detail.TextWrapping=TextWrapping.Wrap;
        info.Children.Add(detail);
        item.Children.Add(info);
        rows.Items.Add(Row(item));
    }

    async void RunUpdate(string action) {
        if (closed || updating) return;
        updating=true;
        updateMessage=action=="updates"?"checkingUpdates":"applyingUpdates";
        updateError=false;
        if (page=="updates") SyncUpdatePage();
        string restart=null;
        string result=null;
        bool error=false;
        await operation.WaitAsync();
        try {
            if (closed) return;
            var info=await Task.Run(()=>updateRequest(action));
            error=info.error!=null;
            if (error) {
                result=info.error;
                if (action=="updates") { updateInfo=null; skillUpdate=null; }
                else if (action=="updateApp" && (result=="dirtyCheckout" || result=="divergedCheckout")) {
                    updateInfo.app.state="blocked";
                    updateInfo.app.detail=result;
                }
            } else if (action=="updates") {
                updateInfo=info;
                skillUpdate=null;
            }
            else if (action=="updateApp") {
                updateInfo.app.current=info.current;
                updateInfo.app.state="current";
                updateInfo.app.detail=null;
                restart=info.restart;
                result=restart==null ? "appCurrent" : "appRestart";
            } else {
                skillUpdate=info;
                updateInfo.skillCheck=new SkillCheck {
                    current=info.currentSkills+info.updated,preserved=info.preserved,missing=info.missing
                };
                result=info.updated==0 ? null : "skillsUpdated";
            }
        } catch (Exception) {
            result="failed";
            error=true;
            if (action=="updates") { updateInfo=null; skillUpdate=null; }
        } finally {
            updating=false;
            operation.Release();
        }
        if (closed) return;
        updateMessage=result;
        updateError=error;
        if (page=="updates") SyncUpdatePage();
        if (restart!=null) {
            try {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(restart,"restart") {
                    UseShellExecute=false,WorkingDirectory=Environment.CurrentDirectory
                });
            } catch (Exception) {
                updateMessage="restartFailed";
                updateError=true;
                updateInfo.app.state="apply";
                if (page=="updates") SyncUpdatePage();
            }
        }
    }

    void HistoryPage() {
        ReconcileRows(model.recent,entry=>Tuple.Create(entry.id,entry.status),entry=>{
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
            return Row(item);
        });
        Get<TextBlock>("Empty").Text=rows.Items.Count==0?text["emptyHistory"]:"";
    }
}
