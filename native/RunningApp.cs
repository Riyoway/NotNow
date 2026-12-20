using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Windows.Media;

internal sealed class RunningApp : INotifyPropertyChanged {
    readonly string imagePath;
    readonly string productName;
    bool requestedIcon;
    ImageSource icon;
    public string Name { get; private set; }
    public string ExeName { get; private set; }
    public string Caption { get { return Name+" · "+ExeName; } }
    internal string Key { get { return imagePath??ExeName; } }

    public RunningApp(string executable,string path) {
        ExeName=executable;
        Name=Path.GetFileNameWithoutExtension(executable);
        imagePath=LocalImage(path);
        if (imagePath==null) return;
        try {
            var details=FileVersionInfo.GetVersionInfo(imagePath);
            string description=(details.FileDescription??"").Trim();
            productName=(details.ProductName??"").Trim();
            if (description.Length>0) Name=description;
            else if (productName.Length>0) Name=productName;
        } catch (IOException) {
            // The executable can be removed while its process is exiting.
        } catch (Win32Exception) {
        } catch (UnauthorizedAccessException) {
        } catch (SecurityException) {
        }
    }

    static string LocalImage(string path) {
        if (String.IsNullOrEmpty(path) || path.Length<3 || path[1]!=':' || path[2]!='\\') return null;
        try {
            var type=new DriveInfo(path.Substring(0,3)).DriveType;
            return type==DriveType.Fixed || type==DriveType.Removable || type==DriveType.Ram || type==DriveType.CDRom
                ?path:null;
        } catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public bool Matches(string value) {
        return Name.IndexOf(value,StringComparison.OrdinalIgnoreCase)>=0 ||
            ExeName.IndexOf(value,StringComparison.OrdinalIgnoreCase)>=0 ||
            (productName!=null && productName.IndexOf(value,StringComparison.OrdinalIgnoreCase)>=0);
    }

    public event PropertyChangedEventHandler PropertyChanged;
    public ImageSource Icon {
        get {
            if (!requestedIcon && imagePath!=null) LoadIcon();
            return icon;
        }
    }
    async void LoadIcon() {
        requestedIcon=true;
        try { icon=await Artwork.OnWorker(()=>Artwork.ExecutableIcon(imagePath)); }
        catch (IOException) { return; }
        catch (InvalidOperationException) { return; }
        catch (Win32Exception) { return; }
        catch (ArgumentException) { return; }
        catch (UnauthorizedAccessException) { return; }
        catch (SecurityException) { return; }
        if (icon!=null && PropertyChanged!=null)
            PropertyChanged(this,new PropertyChangedEventArgs("Icon"));
    }
}
