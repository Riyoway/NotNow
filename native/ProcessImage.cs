using System;
using System.Runtime.InteropServices;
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
        try {
            int size=512;
            var path=new StringBuilder(size);
            if (QueryFullProcessImageNameW(handle,0,path,ref size)) return path.ToString();
            if (Marshal.GetLastWin32Error()!=InsufficientBuffer) return null;
            size=32768;
            path.EnsureCapacity(size);
            return QueryFullProcessImageNameW(handle,0,path,ref size)?path.ToString():null;
        } finally { CloseHandle(handle); }
    }
}
