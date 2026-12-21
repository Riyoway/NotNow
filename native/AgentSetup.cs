using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal sealed partial class Panel {
    static readonly Dictionary<string,string> agentNames=new Dictionary<string,string> {
        {"codex","Codex"},{"claude","Claude Code"},{"gemini","Gemini CLI"},{"cursor","Cursor"},
        {"copilot","GitHub Copilot CLI"},{"opencode","OpenCode"},{"windsurf","Windsurf"},
        {"cline","Cline"},{"roo","Roo Code"}
    };
    AgentIntegration[] agents;
    readonly HashSet<string> selectedAgents=new HashSet<string>();
    readonly Dictionary<string,CheckBox> agentChecks=new Dictionary<string,CheckBox>();
    bool loadingAgents, agentsInstalled;
    string agentError, agentErrorDetail;
    Button installAgents, selectDetected;

    void AgentsPage() {
        var bar=new DockPanel {Margin=new Thickness(0,0,0,10)};
        installAgents=ActionButton(text["installSelectedAgents"],delegate { RunAgents(selectedAgents.ToArray()); });
        installAgents.Background=Brush(Accent);
        installAgents.BorderBrush=Brush(Accent);
        installAgents.Foreground=Brush("#FFFFFF");
        AddDocked(bar,installAgents,Dock.Right);
        selectDetected=ActionButton(text["selectDetectedAgents"],delegate {
            bool select=DetectedChoices().Any(id=>!selectedAgents.Contains(id));
            foreach (var id in DetectedChoices()) {
                if (select) selectedAgents.Add(id);
                else selectedAgents.Remove(id);
                agentChecks[id].IsChecked=select;
            }
            SyncAgentControls();
        });
        selectDetected.HorizontalAlignment=HorizontalAlignment.Left;
        selectDetected.Margin=new Thickness(0);
        bar.Children.Add(selectDetected);
        tools.Children.Add(bar);
        DrawAgents();
        if (agents==null && agentError==null) RunAgents();
    }

    static bool CanInstall(AgentIntegration agent) {
        return agent.hook=="absent" || (agent.hook=="advisory only" && !agent.skill);
    }

    IEnumerable<string> DetectedChoices() {
        return agents==null ? Enumerable.Empty<string>() : agents
            .Where(agent=>agent.agent!="universal" && agent.detected && CanInstall(agent)).Select(agent=>agent.agent);
    }

    void DrawAgents() {
        rows.Items.Clear();
        agentChecks.Clear();
        if (agents!=null) {
            foreach (var agent in agents.OrderBy(a=>a.agent=="universal"?2:a.detected?0:1)) {
                var shared=agent.agent=="universal";
                var name=shared?text["sharedSkill"]:agentNames[agent.agent];
                var item=new StackPanel {Margin=new Thickness(7,0,0,0)};
                var title=Label(name,15);
                title.FontWeight=FontWeights.SemiBold;
                item.Children.Add(title);
                var status=agent.hook=="configured"?"agentHookConfigured":
                    agent.hook=="changed" || agent.hook=="unreadable"?"agentHookNeedsReview":
                    agent.skill?"agentSkillAvailable":agent.hook=="advisory only"?"agentSkillOnly":"agentHookAndSkill";
                var description=shared ? text[agent.skill?"agentSkillAvailable":"sharedSkillHint"] :
                    text[agent.detected?"agentDetected":"agentNotDetected"]+"  ·  "+text[status];
                var detail=Label(description,13,Muted);
                detail.Margin=new Thickness(0,3,0,0);
                item.Children.Add(detail);
                if (CanInstall(agent)) {
                    var check=new CheckBox {Content=item,IsChecked=selectedAgents.Contains(agent.agent),
                        VerticalContentAlignment=VerticalAlignment.Center};
                    NameControl(check,name+", "+description);
                    check.Click+=delegate {
                        if (check.IsChecked==true) selectedAgents.Add(agent.agent);
                        else selectedAgents.Remove(agent.agent);
                        SyncAgentControls();
                    };
                    agentChecks.Add(agent.agent,check);
                    rows.Items.Add(Row(check));
                } else {
                    rows.Items.Add(Row(item));
                }
            }
        }
        SyncAgentControls();
    }

    void SyncAgentControls() {
        foreach (var check in agentChecks.Values) check.IsEnabled=!loadingAgents;
        installAgents.IsEnabled=!loadingAgents && selectedAgents.Count>0;
        var detected=DetectedChoices();
        selectDetected.IsEnabled=!loadingAgents && detected.Any();
        selectDetected.Content=text[detected.Any() && detected.All(selectedAgents.Contains)?"clearDetectedAgents":"selectDetectedAgents"];
        Get<Button>("Refresh").IsEnabled=!loadingAgents;
        Get<TextBlock>("Empty").Text=agents==null && loadingAgents?text["loading"]:"";
        var trust=agents!=null && agents.Any(agent=>agent.agent=="codex" && agent.hook=="configured");
        Message(agentError ?? (agentsInstalled ? trust?"trustCodexHooks":"restartSelectedAgents" : "sharedAgentNotice"),agentError!=null);
        Get<TextBlock>("Message").ToolTip=agentErrorDetail;
        Feedback(loadingAgents?"loading":agentsInstalled && agentError==null?"agentsInstalled":"");
    }

    async void RunAgents(string[] selection=null) {
        if (closed || loadingAgents) return;
        loadingAgents=true;
        agentError=null;
        agentErrorDetail=null;
        if (selection!=null) agentsInstalled=false;
        SyncAgentControls();
        await operation.WaitAsync();
        try {
            if (closed) return;
            var result=await Task.Run(()=>Bridge.Agents(selection));
            if (result.error!=null) {
                agentError=result.error;
                agentErrorDetail=result.detail;
            } else {
                agents=result.agents;
                selectedAgents.IntersectWith(agents.Where(CanInstall).Select(agent=>agent.agent));
                if (selection!=null) agentsInstalled=true;
            }
        } catch (Exception ex) {
            agentError="agentSetupFailed";
            agentErrorDetail=ex.Message;
        } finally {
            loadingAgents=false;
            operation.Release();
        }
        if (!closed && page=="agents") DrawAgents();
    }
}
