using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;

internal static class ProcessImage {
    const uint QueryLimitedInformation=0x1000;
    const int InsufficientBuffer=122;

    [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern bool QueryFullProcessImageNameW(IntPtr handle,uint flags,StringBuilder path,ref int size);

    public static string ReadPath(int pid) {
        var handle=OpenProcess(QueryLimitedInformation,false,pid);
        if (handle==IntPtr.Zero) return null;
        try { return ReadHandle(handle); } finally { CloseHandle(handle); }
    }

    public static string ReadHandle(IntPtr handle) {
        int size=512;
        var path=new StringBuilder(size);
        if (QueryFullProcessImageNameW(handle,0,path,ref size)) return path.ToString();
        if (Marshal.GetLastWin32Error()!=InsufficientBuffer) return null;
        size=32768;
        path.EnsureCapacity(size);
        return QueryFullProcessImageNameW(handle,0,path,ref size)?path.ToString():null;
    }

    public static string LocalPath(string path) {
        if (String.IsNullOrEmpty(path) || path.Length<3 || path[1]!=':' || path[2]!='\\') return null;
        try {
            var type=new DriveInfo(path.Substring(0,3)).DriveType;
            return type==DriveType.Fixed || type==DriveType.Removable || type==DriveType.Ram || type==DriveType.CDRom
                ?path:null;
        } catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static FileVersionInfo ReadVersion(string localPath) {
        if (localPath==null) return null;
        try { return FileVersionInfo.GetVersionInfo(localPath); }
        catch (IOException) { return null; }
        catch (Win32Exception) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (SecurityException) { return null; }
    }

    public static string DisplayName(FileVersionInfo version,string executable) {
        if (version!=null) {
            if (!String.IsNullOrWhiteSpace(version.FileDescription)) return version.FileDescription.Trim();
            if (!String.IsNullOrWhiteSpace(version.ProductName)) return version.ProductName.Trim();
        }
        return Path.GetFileNameWithoutExtension(executable);
    }
}
