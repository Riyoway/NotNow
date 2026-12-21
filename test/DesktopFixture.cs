using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading;
using System.Windows.Controls.Primitives;

[assembly:System.Reflection.AssemblyTitle("NotNow Desktop Test App")]
[assembly:System.Reflection.AssemblyProduct("NotNow Test Suite")]

class DesktopFixture {
    static T Find<T>(DependencyObject control) where T : DependencyObject {
        if(control is T) return (T)control;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(control);i++) {
            var result=Find<T>(VisualTreeHelper.GetChild(control,i));
            if(result!=null) return result;
        }
        return null;
    }
    static void Press(ButtonBase button) {
        if (button==null) throw new Exception("Missing control");
        button.GetType().GetMethod("OnClick",System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance).Invoke(button,null);
    }
    static void WaitForIdle(Panel window,Grid root) {
        PumpUntil(()=>!window.IsWorking);
        if(!root.IsEnabled) throw new Exception("Desktop controls stayed disabled");
        root.UpdateLayout();
    }
    static void PumpUntil(Func<bool> done) {
        var frame=new DispatcherFrame();
        var tick=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(20)};
        int remaining=400;
        tick.Tick += delegate { if(done() || --remaining==0) frame.Continue=false; };
        tick.Start();
        Dispatcher.PushFrame(frame);
        tick.Stop();
        if(!done()) throw new TimeoutException();
    }
    static void Click(Panel window,Grid root,ButtonBase button) {
        Press(button);
        WaitForIdle(window,root);
    }
    static uint Pixel(BitmapSource source,int x,int y) {
        var pixel=new byte[4];
        source.CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0);
        return BitConverter.ToUInt32(pixel,0);
    }
    [STAThread]
    static int Main() {
        try {
            var app=new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var data=Bridge.Send(new {action="read"});
            if (data==null || data.error!=null) throw new Exception("Desktop bridge failed");
            using (var icon=Desktop.Logo()) {
                if (icon.Width<16) throw new Exception("Tray icon unavailable");
                using (var bitmap=icon.ToBitmap()) {
                    var mark=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
                    if (mark.A==0 || mark.G<160) throw new Exception("The small icon lost the hand");
                }
            }
            using (var stream=Resources.Open("notnow.gif")) {
                var blink=GifLogo.Decode(stream);
                if(blink.Length!=16 || blink[0].EndMs!=2860 || blink.Last().EndMs!=3200)
                    throw new Exception("GIF timing was lost");
                var first=blink[0].Image;
                if(blink.Any(frame=>!frame.Image.IsFrozen || Pixel(frame.Image,0,0)!=0 ||
                        Pixel(frame.Image,48,10)!=Pixel(first,48,10)))
                    throw new Exception("A GIF delta frame lost the transparent full logo");
                if(!blink.Any(frame=>Pixel(frame.Image,45,53)!=Pixel(first,45,53)))
                    throw new Exception("The decoded logo does not blink");
            }
            var games=new List<GameRow>();
            foreach (var name in new[]{"Afterlight","Cloud Atlas","Highland Drift","Orbital","Signal Valley","The Last Voyage","Westbound"}) {
                var entry=new GameCatalog.Game {Name=name,Store=games.Count%3==0?"epic":"steam",Id="steam:"+games.Count.ToString("x32")};
                games.Add(new GameRow(entry));
            }
            data.disabled=new[]{games[1].Id,games[4].Id};
            data.games=new[]{"skyfall","puzzle"};
            data.excluded=new[]{"studio"};
            data.recent=new[]{new Entry { id="000000000001",kind="browser",status="pending",agent="Codex",
                createdAt=1780000000000,source="hook",intent="Run visible Playwright automation",reasons=new[]{"game","fullscreen"}},
                new Entry {id="000000000002",kind="focus",status="held",agent="Claude Code",
                createdAt=1780000000000,source="hook",intent="focus via Shell",reasons=new[]{"recent"}}};
            bool available=false;
            var window=new Panel(false,updater:action=>{
                if (action=="updateSkill") return new UpdateResult {updated=1,currentSkills=1};
                if (action=="updateApp") return new UpdateResult {current="2345678",changed=true};
                return new UpdateResult {
                    app=new AppInfo {supported=true,current="1234567",latest=available?"2345678":"1234567",
                        state=available?"available":"current"},
                    skills=2, skillCheck=new SkillCheck {current=available?1:2,available=available?1:0}
                };
            });
            var root=(Grid)window.Content;
            window.Bind(data,games,"games");
            Click(window,root,(Button)root.FindName("Updates"));
            foreach (var language in new[]{"en","ja","ko","zh-CN"}) {
                data.language=language;
                foreach (var page in new[]{"games","processes","history","agents","updates","settings"}) {
                    window.Bind(data,games,page);
                    WaitForIdle(window,root);
                    int width=language=="ko"?760:880;
                    int height=language=="ko"?500:615;
                    root.Measure(new Size(width,height));
                    root.Arrange(new Rect(0,0,width,height));
                    root.UpdateLayout();
                    var output=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
                    output.Render(root);
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(output));
                    using(var stream=File.Create(language+"-"+page+".png")) encoder.Save(stream);
                    if(((ListBox)root.FindName("Rows")).Items.Count==0) throw new Exception(page+" failed");
                }
            }
            var read=new {action="read"};
            window.Bind(Bridge.Send(read),games,"games");
            root.UpdateLayout();
            foreach (string menu in new[]{"Mode","Language"}) {
                var owner=(Button)root.FindName(menu);
                var overlay=(Canvas)root.FindName("ChoiceLayer");
                Press(owner);
                if (!window.IsChooserOpen) throw new Exception(menu+" did not open");
                root.UpdateLayout();
                var card=(Grid)overlay.Children[0];
                var labelOrigin=owner.TranslatePoint(new Point(),overlay);
                if (Math.Abs(Canvas.GetLeft(card)-labelOrigin.X)>1 ||
                    Canvas.GetTop(card)<0 || Canvas.GetTop(card)+card.Height>overlay.ActualHeight)
                    throw new Exception(menu+" popover was clipped or detached from its trigger");
                Press(owner);
                if (window.IsChooserOpen || overlay.Children.Count!=0) throw new Exception(menu+" did not close");
            }
            var rows=(ListBox)root.FindName("Rows");
            var toolbar=(StackPanel)root.FindName("Tools");
            var power=(CheckBox)root.FindName("Power");
            if (power.FocusVisualStyle!=null || power.Template.FindName("focus",power)!=null)
                throw new Exception("Switch still draws a focus frame");
            var search=Find<TextBox>(toolbar);
            var list=rows.ItemsSource;
            Click(window,root,(CheckBox)root.FindName("Power"));
            if(Bridge.Send(read).enabled) throw new Exception("Power switch failed");
            Click(window,root,(CheckBox)root.FindName("Power"));
            var gameSwitch=Find<CheckBox>(rows);
            Press(gameSwitch);
            Press(gameSwitch);
            WaitForIdle(window,root);
            if(Bridge.Send(read).disabled.Length!=0) throw new Exception("Rapid switches saved out of order");
            Click(window,root,gameSwitch);
            if(Bridge.Send(read).disabled.Length!=1) throw new Exception("Game switch failed");
            if (!Object.ReferenceEquals(rows.ItemsSource,list) || !Object.ReferenceEquals(search,Find<TextBox>(toolbar))
                || !Object.ReferenceEquals(gameSwitch,Find<CheckBox>(rows)))
                throw new Exception("Save recreated the game view");
            Click(window,root,Find<Button>(toolbar));
            if(Bridge.Send(read).disabled.Length!=0) throw new Exception("Select all failed");
            Find<TextBox>(toolbar).Text="Highland";
            Click(window,root,Find<Button>(toolbar));
            if(Bridge.Send(read).disabled.Single()!=games[2].Id) throw new Exception("Search scope failed");
            Click(window,root,(Button)root.FindName("Processes"));
            var input=Find<TextBox>(toolbar);
            input.Text="Sample.exe";
            Click(window,root,Find<Button>(toolbar.Children[1]));
            if(Bridge.Send(read).excluded.Single()!="sample") throw new Exception("Process exclusion failed");
            var originalRow=rows.Items[0];
            input.Text="NewGame.exe";
            Click(window,root,Find<Button>(toolbar.Children[1]));
            if (!Object.ReferenceEquals(Find<TextBox>(toolbar),input) || input.Text!="NewGame.exe" ||
                !rows.Items.Contains(originalRow))
                throw new Exception("Save recreated unchanged process controls");
            var processBar=(DockPanel)toolbar.Children[0];
            var pickerToggle=(Button)processBar.Children[1];
            Click(window,root,pickerToggle);
            var picker=(Grid)root.FindName("RunningPicker");
            if (picker.Visibility!=Visibility.Visible) throw new Exception("Running process picker did not open");
            var runningList=(ListBox)root.FindName("RunningNames");
            var runningSearch=(TextBox)root.FindName("RunningSearch");
            var useProcess=(Button)root.FindName("RunningChoose");
            runningSearch.Text="no-such-notnow-process-"+Guid.NewGuid().ToString("N");
            if (runningList.Items.Count!=0 || useProcess.IsEnabled) throw new Exception("Process filter returned unrelated rows");
            string chosen;
            using (var self=Process.GetCurrentProcess()) chosen=self.ProcessName+".exe";
            runningSearch.Text=chosen.ToUpperInvariant();
            var processApp=runningList.SelectedItem as RunningApp;
            if (runningList.Items.Count!=1 ||
                processApp==null || !String.Equals(processApp.ExeName,chosen,StringComparison.OrdinalIgnoreCase))
                throw new Exception("The picker did not find its running fixture process");
            if (processApp.Name!="NotNow Desktop Test App") throw new Exception("App description was not displayed");
            PumpUntil(()=>processApp.Icon!=null);
            runningSearch.Text="desktop test app";
            if (!Object.ReferenceEquals(processApp,runningList.SelectedItem))
                throw new Exception("App name search failed");
            runningSearch.Text="test suite";
            if (!Object.ReferenceEquals(processApp,runningList.SelectedItem))
                throw new Exception("App product name search failed");
            var fallback=new RunningApp("unreadable.exe",null);
            if (fallback.Name!="unreadable" || !fallback.Matches("UNREADABLE.EXE") || fallback.Icon!=null)
                throw new Exception("Fallback process metadata failed");
            runningSearch.Text=chosen.ToUpperInvariant();
            Click(window,root,(Button)root.FindName("RunningRefresh"));
            if (runningSearch.Text!=chosen.ToUpperInvariant() || runningList.Items.Count!=1)
                throw new Exception("Process refresh reset the active search");
            Click(window,root,useProcess);
            if (picker.Visibility!=Visibility.Collapsed || !String.Equals(input.Text,chosen,StringComparison.OrdinalIgnoreCase))
                throw new Exception("Choosing a process did not fill the process field");
            var key=chosen.ToLowerInvariant().Replace(".exe","");
            if (!Bridge.Send(read).games.Contains(key)) throw new Exception("The picker did not add a game directly");
            Click(window,root,(Button)root.FindName("Games"));
            Find<TextBox>(toolbar).Text=chosen;
            root.UpdateLayout();
            var manual=rows.Items.OfType<GameRow>().Single();
            if (manual.Name!=chosen || !manual.Active || !manual.Id.StartsWith("manual:"))
                throw new Exception("The manual game is missing from the library");
            Click(window,root,Find<CheckBox>(rows));
            if (!Bridge.Send(read).disabled.Contains(manual.Id) || manual.Active)
                throw new Exception("The manual library switch did not save");
            Click(window,root,(Button)root.FindName("Processes"));
            processBar=(DockPanel)toolbar.Children[0];
            pickerToggle=(Button)processBar.Children[1];
            Click(window,root,pickerToggle);
            runningSearch.Text=chosen;
            Click(window,root,(Button)root.FindName("RunningExclude"));
            if (!Bridge.Send(read).excluded.Contains(key) || Bridge.Send(read).games.Contains(key))
                throw new Exception("The picker did not exclude the process directly");
            Click(window,root,pickerToggle);
            Click(window,root,pickerToggle);
            if (picker.Visibility!=Visibility.Collapsed) throw new Exception("Process picker did not close");
            Click(window,root,(Button)root.FindName("Updates"));
            if(rows.Items.Count!=2) throw new Exception("Update controls unavailable");
            Func<int,Button> actionButton=index=>Find<Button>((Border)rows.Items[index]);
            if (actionButton(0).Visibility!=Visibility.Collapsed || actionButton(1).Visibility!=Visibility.Collapsed)
                throw new Exception("An update action was visible for current builds");
            available=true;
            Click(window,root,(Button)root.FindName("Refresh"));
            if (!actionButton(0).IsEnabled || !actionButton(1).IsEnabled ||
                actionButton(0).Visibility!=Visibility.Visible || actionButton(1).Visibility!=Visibility.Visible)
                throw new Exception("Available updates did not expose actions");
            Click(window,root,actionButton(1));
            if (actionButton(1).Visibility!=Visibility.Collapsed || actionButton(0).Visibility!=Visibility.Visible)
                throw new Exception("Updating the Skill did not clear only its own action");
            Click(window,root,(Button)root.FindName("Settings"));
            if (rows.Items.Count!=4 || !Find<CheckBox>((Border)rows.Items[0]).IsEnabled)
                throw new Exception("Desktop settings controls are unavailable");
            string profile=Environment.GetEnvironmentVariable("NOTNOW_AGENT_HOME");
            var codex=Path.Combine(profile,".codex","hooks.json");
            var claude=Path.Combine(profile,".claude","settings.json");
            Click(window,root,(Button)root.FindName("Agents"));
            Click(window,root,(Button)root.FindName("Refresh"));
            var controls=(DockPanel)toolbar.Children[0];
            var install=(Button)controls.Children[0];
            if (install.IsEnabled || File.Exists(codex) || File.Exists(claude))
                throw new Exception("Entering setup changed agent integrations");
            var codexChoice=rows.Items.Cast<Border>().Select(row=>row.Child).OfType<CheckBox>().Single(check=>
                System.Windows.Automation.AutomationProperties.GetName(check).StartsWith("Codex,"));
            Click(window,root,codexChoice);
            if (!install.IsEnabled || File.Exists(codex) || File.Exists(claude))
                throw new Exception("Choosing an agent should only stage that selection");
            Click(window,root,install);
            if (!File.Exists(codex) || File.Exists(claude) || install.IsEnabled)
                throw new Exception("Setup did not install only the selected agent");
            if (Bridge.Agents(null).agents.Single(agent=>agent.agent=="codex").hook!="configured")
                throw new Exception("The installed integration was not reported");
            return 0;
        } catch(Exception e) {
            File.WriteAllText("ui-error.txt",e.ToString());
            return 1;
        }
    }
}
