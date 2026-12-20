using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

internal sealed class RunningProcessPicker {
    readonly Grid view, ruleRows;
    readonly TextBox search;
    readonly ListBox list;
    readonly Button reload, choose, exclude;
    readonly TextBlock hint, count;
    readonly Action<string,string> selected;
    readonly Action close;
    Labels text;
    RunningApp[] apps;
    int refreshVersion;
    bool loading, failed;

    public bool IsOpen { get { return view.Visibility==Visibility.Visible; } }
    public bool IsLoading { get { return loading; } }

    public RunningProcessPicker(Grid root,Action<string,string> selected,Action close) {
        this.selected=selected;
        this.close=close;
        view=(Grid)root.FindName("RunningPicker");
        ruleRows=(Grid)root.FindName("RuleRows");
        search=(TextBox)root.FindName("RunningSearch");
        list=(ListBox)root.FindName("RunningNames");
        reload=(Button)root.FindName("RunningRefresh");
        choose=(Button)root.FindName("RunningChoose");
        exclude=(Button)root.FindName("RunningExclude");
        hint=(TextBlock)root.FindName("RunningEmpty");
        count=(TextBlock)root.FindName("RunningCount");

        search.TextChanged+=delegate { Filter(false); };
        list.SelectionChanged+=delegate { SyncActions(); };
        choose.Click+=delegate { Choose("include"); };
        exclude.Click+=delegate { Choose("exclude"); };
        reload.Click+=delegate { Refresh(); };
        view.PreviewKeyDown+=Keys;
    }

    public void Open(Labels labels) {
        text=labels;
        apps=null;
        failed=false;
        ruleRows.Visibility=Visibility.Hidden;
        view.Visibility=Visibility.Visible;
        var label=(TextBlock)view.FindName("RunningSearchLabel");
        label.Text=text["findRunning"];
        AutomationProperties.SetName(search,label.Text);
        AutomationProperties.SetName(list,text["runningProcesses"]);
        reload.Content=text["refresh"];
        choose.Content=text["include"];
        exclude.Content=text["exclude"];
        search.Clear();
        search.Focus();
        Refresh();
        Motion.Reveal(view,160,3);
    }

    public void Close() {
        if (!IsOpen) return;
        refreshVersion++;
        loading=false;
        view.Visibility=Visibility.Collapsed;
        ruleRows.Visibility=Visibility.Visible;
        list.ItemsSource=null;
        apps=null;
    }

    async void Refresh() {
        if (!IsOpen || loading) return;
        int version=++refreshVersion;
        loading=true;
        failed=false;
        reload.IsEnabled=false;
        count.Text=text["loading"];
        if (apps==null) hint.Text=text["loading"];
        try {
            var found=await Task.Run((Func<RunningApp[]>)ReadApps);
            if (refreshVersion==version) apps=found;
        } catch (Win32Exception) {
            if (refreshVersion==version) failed=true;
        } catch (InvalidOperationException) {
            if (refreshVersion==version) failed=true;
        } finally {
            if (refreshVersion==version) {
                loading=false;
                reload.IsEnabled=true;
                Filter(true);
            }
        }
    }

    static RunningApp[] ReadApps() {
        int session;
        using (var self=Process.GetCurrentProcess()) session=self.SessionId;
        var resolved=new Dictionary<string,RunningApp>(StringComparer.OrdinalIgnoreCase);
        var resolvedNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unavailableNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses()) {
            using (process) {
                try {
                    if (process.SessionId!=session) continue;
                    var name=process.ProcessName;
                    if (String.IsNullOrWhiteSpace(name)) continue;
                    string exe=name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?name:name+".exe";
                    string path=ProcessImage.ReadPath(process.Id);
                    if (path==null) {
                        unavailableNames.Add(exe);
                        continue;
                    }
                    if (resolved.ContainsKey(path)) continue;
                    string leaf=Path.GetFileName(path);
                    resolved[path]=new RunningApp(leaf.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?leaf:exe,path);
                    resolvedNames.Add(exe);
                } catch (InvalidOperationException) {
                    // The process can exit during enumeration.
                } catch (Win32Exception) {
                    // Windows can restrict access to particular processes.
                }
            }
        }
        return resolved.Values.Concat(unavailableNames.Where(exe=>!resolvedNames.Contains(exe))
                .Select(exe=>new RunningApp(exe,null)))
            .OrderBy(app=>app.Name,StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(app=>app.ExeName,StringComparer.OrdinalIgnoreCase).ToArray();
    }

    void Filter(bool keepSelection) {
        if (!IsOpen || text==null) return;
        var previous=keepSelection?list.SelectedItem as RunningApp:null;
        string query=search.Text.Trim();
        var matches=(apps??new RunningApp[0]).Where(app=>app.Matches(query)).ToArray();
        list.ItemsSource=matches;
        var retained=previous==null?null:matches.FirstOrDefault(app=>
            String.Equals(app.Key,previous.Key,StringComparison.OrdinalIgnoreCase));
        list.SelectedIndex=retained==null?(matches.Length>0?0:-1):Array.IndexOf(matches,retained);
        SyncActions();
        hint.Text=loading && apps==null?text["loading"]:
            failed && apps==null?text["runningReadFailed"]:
            matches.Length!=0?"":text[query.Length==0?"noRunning":"noRunningMatch"];
        count.Text=failed && apps!=null?text["runningReadFailed"]:loading?text["loading"]:
            apps==null?"":String.Format(text["runningCount"],matches.Length);
    }

    void SyncActions() {
        choose.IsEnabled=exclude.IsEnabled=list.SelectedItem is RunningApp;
    }
    void Choose(string rule) {
        var app=list.SelectedItem as RunningApp;
        if (app!=null) selected(app.ExeName,rule);
    }
    void Keys(object sender,KeyEventArgs e) {
        if (e.Key==Key.Escape) {
            close();
        } else if (e.Key==Key.Enter && (search.IsKeyboardFocusWithin || list.IsKeyboardFocusWithin)) {
            if (choose.IsEnabled) choose.Focus();
        } else if (e.Key==Key.Down && search.IsKeyboardFocusWithin && list.SelectedItem!=null) {
            list.ScrollIntoView(list.SelectedItem);
            list.UpdateLayout();
            var row=list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) as ListBoxItem;
            if (row!=null) row.Focus();
        } else return;
        e.Handled=true;
    }
}
