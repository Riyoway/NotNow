using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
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
    readonly Button reload, choose;
    readonly TextBlock hint, count;
    readonly Action<string> selected;
    readonly Action close;
    Labels text;
    string[] names;
    int refreshVersion;
    bool loading, failed;

    public bool IsOpen { get { return view.Visibility==Visibility.Visible; } }
    public bool IsLoading { get { return loading; } }

    public RunningProcessPicker(Grid root,Action<string> selected,Action close) {
        this.selected=selected;
        this.close=close;
        view=(Grid)root.FindName("RunningPicker");
        ruleRows=(Grid)root.FindName("RuleRows");
        search=(TextBox)root.FindName("RunningSearch");
        list=(ListBox)root.FindName("RunningNames");
        reload=(Button)root.FindName("RunningRefresh");
        choose=(Button)root.FindName("RunningChoose");
        hint=(TextBlock)root.FindName("RunningEmpty");
        count=(TextBlock)root.FindName("RunningCount");

        search.TextChanged+=delegate { Filter(false); };
        list.SelectionChanged+=delegate { choose.IsEnabled=list.SelectedItem is string; };
        list.MouseDoubleClick+=delegate(object sender,MouseButtonEventArgs e) {
            var target=e.OriginalSource as DependencyObject;
            if (target!=null && ItemsControl.ContainerFromElement(list,target) is ListBoxItem) Choose();
        };
        choose.Click+=delegate { Choose(); };
        reload.Click+=delegate { Refresh(); };
        view.PreviewKeyDown+=Keys;
    }

    public void Open(Labels labels) {
        text=labels;
        names=null;
        failed=false;
        ruleRows.Visibility=Visibility.Hidden;
        view.Visibility=Visibility.Visible;
        var label=(TextBlock)view.FindName("RunningSearchLabel");
        label.Text=text["findRunning"];
        AutomationProperties.SetName(search,label.Text);
        AutomationProperties.SetName(list,text["runningProcesses"]);
        reload.Content=text["refresh"];
        choose.Content=text["useProcess"];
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
        names=null;
    }

    async void Refresh() {
        if (!IsOpen || loading) return;
        int version=++refreshVersion;
        loading=true;
        failed=false;
        reload.IsEnabled=false;
        count.Text=text["loading"];
        if (names==null) hint.Text=text["loading"];
        try {
            var found=await Task.Run((Func<string[]>)ReadNames);
            if (refreshVersion==version) names=found;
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

    static string[] ReadNames() {
        int session;
        using (var self=Process.GetCurrentProcess()) session=self.SessionId;
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses()) {
            using (process) {
                try {
                    if (process.SessionId!=session) continue;
                    var name=process.ProcessName;
                    if (!String.IsNullOrWhiteSpace(name))
                        names.Add(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?name:name+".exe");
                } catch (InvalidOperationException) {
                    // The process can exit during enumeration.
                } catch (Win32Exception) {
                    // Windows can restrict access to particular processes.
                }
            }
        }
        return names.OrderBy(name=>name,StringComparer.OrdinalIgnoreCase).ToArray();
    }

    void Filter(bool keepSelection) {
        if (!IsOpen || text==null) return;
        string previous=keepSelection?list.SelectedItem as string:null;
        string query=search.Text.Trim();
        var matches=(names??new string[0]).Where(name=>name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
        list.ItemsSource=matches;
        if (previous!=null && matches.Contains(previous)) list.SelectedItem=previous;
        else list.SelectedIndex=matches.Length>0?0:-1;
        choose.IsEnabled=list.SelectedItem is string;
        hint.Text=loading && names==null?text["loading"]:
            failed && names==null?text["runningReadFailed"]:
            matches.Length!=0?"":text[query.Length==0?"noRunning":"noRunningMatch"];
        count.Text=failed && names!=null?text["runningReadFailed"]:loading?text["loading"]:
            names==null?"":String.Format(text["runningCount"],matches.Length);
    }

    void Choose() {
        var executable=list.SelectedItem as string;
        if (executable!=null) selected(executable);
    }
    void Keys(object sender,KeyEventArgs e) {
        if (e.Key==Key.Escape) {
            close();
        } else if (e.Key==Key.Enter && (search.IsKeyboardFocusWithin || list.IsKeyboardFocusWithin)) {
            Choose();
        } else if (e.Key==Key.Down && search.IsKeyboardFocusWithin && list.SelectedItem!=null) {
            list.ScrollIntoView(list.SelectedItem);
            list.UpdateLayout();
            var row=list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) as ListBoxItem;
            if (row!=null) row.Focus();
        } else return;
        e.Handled=true;
    }
}
