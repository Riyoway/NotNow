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
    readonly RunningProcessPicker processPicker;
    Button running;
    StackPanel processActions;
    readonly SemaphoreSlim operation=new SemaphoreSlim(1);
    readonly Popup chooser=new Popup {StaysOpen=true,AllowsTransparency=true};
    readonly List<Button> choices=new List<Button>();
    Button chooserOwner;
    int pendingChanges;
    string changeError;
    bool saveRequested;
    CheckBox automatic;
    Model model;
    Labels text = Labels.Current();
    List<GameRow> library;
    List<GameRow> visible = new List<GameRow>();
    TextBox search, process;
    Button select;
    TextBlock count;
    string query="", page="games";
    bool updating, closed, scanning;
    int scanVersion;
    UpdateResult updateInfo, skillUpdate;
    string updateMessage;
    bool updateError;
    Button appUpdateButton, skillUpdateButton;
    TextBlock appUpdateDetail, skillUpdateDetail, updateSummary;
    internal bool IsWorking { get { return pendingChanges!=0 || updating || processPicker.IsLoading; } }
    internal bool IsChooserOpen { get { return chooserOwner!=null; } }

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
        bool same=chooserOwner==button;
        CloseChooser(false);
        if (same) return;
        chooserOwner=button;
        button.BorderBrush=Brush("#A6675E");
        chooser.PlacementTarget=button;
        chooser.Placement=button.Name=="Language"?PlacementMode.Top:PlacementMode.Bottom;
        var menu=new StackPanel {Background=Brush("#FFFDFB")};
        var popupCard=new Border {
            Child=menu,Background=menu.Background,CornerRadius=new CornerRadius(12),
            BorderThickness=new Thickness(1),BorderBrush=Brush("#E7DDD7"),
            Margin=new Thickness(0,6,6,6),Padding=new Thickness(6),
            MinWidth=214
        };
        int active=Array.IndexOf(keys,current);
        for (int i=0;i<keys.Length;i++) {
            string key=keys[i];
            var choice=new DockPanel();
            if (i==active) AddDocked(choice,Glyph(0xE73E,Accent),Dock.Right);
            choice.Children.Add(Label(names[i]));
            var option=new Button {
                Style=(Style)root.Resources["Choice"],Content=choice,
                Background=Brush(i==active?"#F9EAE5":"Transparent")
            };
            NameControl(option,names[i]);
            AutomationProperties.SetItemStatus(option,i==active?text["currentChoice"]:"");
            option.Click += delegate {
                CloseChooser(true);
                if (key!=current) Change(new {action=action,value=key});
            };
            menu.Children.Add(option);
            choices.Add(option);
        }
        popupCard.PreviewKeyDown+=ChooserKeys;
        chooser.Child=popupCard;
        chooser.IsOpen=true;
        Motion.Reveal(popupCard,160,button.Name=="Language"?3:-3);
        var focus=choices[Math.Max(0,active)];
        Dispatcher.BeginInvoke(new Action(()=> { if(chooserOwner==button) focus.Focus(); }),
            System.Windows.Threading.DispatcherPriority.Input);
    }
    void CloseChooser(bool focus) {
        var trigger=chooserOwner;
        if (trigger==null) return;
        chooserOwner=null;
        chooser.IsOpen=false;
        chooser.Child=null;
        chooser.PlacementTarget=null;
        choices.Clear();
        trigger.ClearValue(Control.BorderBrushProperty);
        if (focus) trigger.Focus();
    }
    void ChooserKeys(object sender,KeyEventArgs e) {
        if (!IsChooserOpen) return;
        if (e.Key==Key.Escape || e.Key==Key.Tab) {
            var trigger=chooserOwner;
            CloseChooser(true);
            if (e.Key==Key.Tab) trigger.MoveFocus(new TraversalRequest(
                Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?FocusNavigationDirection.Previous:FocusNavigationDirection.Next));
            e.Handled=true;
            return;
        }
        int index=choices.FindIndex(choice=>choice.IsKeyboardFocusWithin);
        if (e.Key==Key.Down) index=(index+1)%choices.Count;
        else if (e.Key==Key.Up) index=index<1?choices.Count-1:index-1;
        else if (e.Key==Key.Home) index=0;
        else if (e.Key==Key.End) index=choices.Count-1;
        else return;
        choices[index].Focus();
        e.Handled=true;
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
        processPicker=new RunningProcessPicker(root,executable=>{
            CloseProcessPicker(false);
            process.Text=executable;
            process.Focus();
            process.CaretIndex=process.Text.Length;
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
            };
        }
        Get<Button>("Refresh").Click += delegate { Refresh(); };
        rows.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler(RowClick));
        PreviewMouseDown += delegate(object sender,MouseButtonEventArgs e) {
            var target=e.OriginalSource as Visual;
            if (chooserOwner!=null && target!=chooserOwner &&
                (target==null || !chooserOwner.IsAncestorOf(target))) CloseChooser(false);
        };
        PreviewKeyDown += ChooserKeys;
        Deactivated += delegate { CloseChooser(false); };
        LocationChanged += delegate { CloseChooser(false); };
        SizeChanged += delegate { CloseChooser(false); };
        Closed += delegate {CloseChooser(false); processPicker.Close(); closed=true; scanVersion++;};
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
        if (page=="updates" && model!=null) { RunUpdate("updates"); return; }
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
            var scroll=FindScrollViewer(rows);
            double offset=scroll==null?0:scroll.VerticalOffset;
            string draft=page=="processes" && process!=null?process.Text:null;
            root.IsEnabled=true;
            ShowPage(page,false);
            if (draft!=null) process.Text=draft;
            if (offset>0 && scroll!=null) scroll.ScrollToVerticalOffset(offset);
        } else {
            SyncControls();
            ApplyNotice();
            if (page=="games") SyncGameSelections();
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
        if (page=="updates") return;
        if (!model.enabled) { Message("paused"); return; }
        if (page=="processes") { Message("quiet"); return; }
        if (page=="games" && !model.autoGames) { Message("autoOff"); return; }
        if (page=="games" && model.mode=="fullscreen") { Message("fullOnly"); return; }
        Message("");
    }
    void ShowPage(string nextPage,bool animate=true) {
        CloseChooser(false);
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
            Rail(Nav(pages[i]).Name,symbols[i],text[pages[i]],pages[i]==page);
        }
        Rail("Language",0xE774,languageNames[text.Index],false,true);
        SyncControls();
        Get<TextBlock>("Title").Text=text[page=="games"?"library":page];
        Get<TextBlock>("Hint").Text=text[page+"Hint"];
        Get<Button>("Refresh").Content=text["refresh"];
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
        else UpdatePage();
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
        visible=(library??new List<GameRow>()).Where(g=>(g.Name+" "+g.Store).IndexOf(query.Trim(),
            StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
        rows.ItemsSource=visible;
        Get<TextBlock>("Empty").Text=library==null ? text["loading"] :
            visible.Count>0 ? "" : text[library.Count==0?"emptyGames":"noMatches"];
        UpdateGameCount();
    }
    void SyncGameSelections() {
        automatic.IsChecked=model.autoGames;
        var off=new HashSet<string>(model.disabled);
        if (library!=null)
            foreach (var game in library) game.Active=!off.Contains(game.Id);
        UpdateGameCount();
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
    static ScrollViewer FindScrollViewer(DependencyObject parent) {
        var viewer=parent as ScrollViewer;
        if (viewer!=null) return viewer;
        for (int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++) {
            viewer=FindScrollViewer(VisualTreeHelper.GetChild(parent,i));
            if (viewer!=null) return viewer;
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
    void UpdatePage() {
        Get<Button>("Refresh").Content=text["checkUpdates"];
        Get<TextBlock>("Empty").Text="";
        updateSummary=Label("",13,Muted);
        updateSummary.TextWrapping=TextWrapping.Wrap;
        UpdateRow("desktopApp","updateAppLabel","updateApp",out appUpdateButton,out appUpdateDetail);
        UpdateRow("notnowSkills","updateSkillLabel","updateSkill",out skillUpdateButton,out skillUpdateDetail);
        SyncUpdatePage();
    }

    void SyncUpdatePage() {
        Message(updateMessage??"",updateError);
        Get<Button>("Refresh").IsEnabled=!updating;
        var app=updateInfo==null?null:updateInfo.app;
        var version=app!=null && app.current!=null ? String.Format(text["currentBuild"],app.current) : "";
        appUpdateDetail.Text=app==null ? text["updateAppHint"] :
            app.supported ? version : app.detail!=null ? text[app.detail] : text["appUnsupported"];
        bool canUpdate=app!=null && app.supported;
        appUpdateButton.IsEnabled=!updating && canUpdate;
        appUpdateButton.Background=Brush(canUpdate?Accent:"#FFFFFF");
        appUpdateButton.BorderBrush=Brush(canUpdate?Accent:"#DEDBDF");
        appUpdateButton.Foreground=Brush(canUpdate?"#FFFFFF":Ink);
        skillUpdateDetail.Text=updateInfo==null ? text["updateSkillHint"] :
            updateInfo.skills==0 ? text["noSkills"] : String.Format(text["managedSkills"],updateInfo.skills);
        skillUpdateButton.IsEnabled=!updating && updateInfo!=null && updateInfo.skills>0;
        if (skillUpdate!=null) {
            updateSummary.Text=String.Format(text["skillSummary"],skillUpdate.updated,skillUpdate.current,
                skillUpdate.preserved,skillUpdate.missing);
            if (updateSummary.Parent==null) rows.Items.Add(Row(updateSummary));
        }
    }

    void UpdateRow(string title,string buttonLabel,string action,out Button button,out TextBlock detail) {
        var item=new DockPanel();
        button=ActionButton(text[buttonLabel],delegate { RunUpdate(action); });
        AddDocked(item,button,Dock.Right);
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
                Message(updateMessage,true);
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
