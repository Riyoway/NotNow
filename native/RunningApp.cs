using System;
using System.ComponentModel;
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
        imagePath=ProcessImage.LocalPath(path);
        var details=ProcessImage.ReadVersion(imagePath);
        productName=details==null?null:details.ProductName;
        Name=ProcessImage.DisplayName(details,executable);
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
