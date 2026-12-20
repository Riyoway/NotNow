using System.IO;
using System.Threading;

internal static class TrayPresence {
    public static readonly string Prefix = @"Local\NotNow." + Path.GetFullPath(System.Environment.CurrentDirectory)
        .ToUpperInvariant().Replace('\\','_').Replace(':','_') + ".";

    public static EventWaitHandle Publish() {
        return new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+"tray-ready");
    }

    public static bool IsReady() {
        EventWaitHandle found;
        if (!EventWaitHandle.TryOpenExisting(Prefix+"tray-ready",out found)) return false;
        found.Dispose();
        return true;
    }
}
