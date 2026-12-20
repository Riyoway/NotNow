using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Forms = System.Windows.Forms;

internal static class DesktopShortcut {
    sealed class Target {
        public string executable, node, bridge;
    }

    public static void Start(bool showWindow) {
        try {
            var target=new JavaScriptSerializer().Deserialize<Target>(File.ReadAllText("desktop-launch.json"));
            string home=Path.GetFullPath(Environment.CurrentDirectory);
            if (target==null || !File.Exists(target.executable) || !File.Exists(target.node) ||
                !File.Exists(target.bridge) || !String.Equals(Path.GetDirectoryName(target.executable),home,
                    StringComparison.OrdinalIgnoreCase) ||
                !Regex.IsMatch(Path.GetFileName(target.executable),@"^NotNow-[a-f0-9]{12}\.exe$",RegexOptions.IgnoreCase))
                throw new IOException("Missing NotNow launch files.");

            var start=new ProcessStartInfo(target.executable,showWindow?"gui":"tray") {
                WorkingDirectory=home,UseShellExecute=false
            };
            start.EnvironmentVariables["NOTNOW_HOME"]=home;
            start.EnvironmentVariables["NOTNOW_NODE"]=target.node;
            start.EnvironmentVariables["NOTNOW_BRIDGE"]=target.bridge;
            using (Process.Start(start)) {}
        } catch (Exception) {
            if (showWindow) {
                var labels=Labels.Current();
                Forms.MessageBox.Show(labels["shortcutFailed"],"NotNow",Forms.MessageBoxButtons.OK,
                    Forms.MessageBoxIcon.Warning);
            }
        }
    }
}
