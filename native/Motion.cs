using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

internal static class Motion {
    public static bool Enabled { get { return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; } }
    internal static KeySpline EaseOut() { return new KeySpline(.23,1,.32,1); }

    public static void RegisterButtonHover() {
        EventManager.RegisterClassHandler(typeof(Button),Mouse.MouseEnterEvent,new MouseEventHandler(SetHover));
        EventManager.RegisterClassHandler(typeof(Button),Mouse.MouseLeaveEvent,new MouseEventHandler(SetHover));
    }

    static void SetHover(object sender,MouseEventArgs e) {
        var button=(Button)sender;
        var overlay=button.Template==null?null:button.Template.FindName("hover",button) as FrameworkElement;
        if (overlay!=null) FadeTo(overlay,button.IsMouseOver?1:0,125);
    }

    public static void Reveal(FrameworkElement element, int milliseconds, double distance=0) {
        if (!Enabled) return;
        element.BeginAnimation(UIElement.OpacityProperty, Glide(.65,1,milliseconds));
        if (distance!=0) {
            var shift=new TranslateTransform();
            element.RenderTransform=shift;
            shift.BeginAnimation(TranslateTransform.YProperty,Glide(distance,0,milliseconds));
        }
    }

    public static void Switch(CheckBox box) {
        if (!Enabled) return;
        var knob=box.Template.FindName("knob",box) as FrameworkElement;
        if (knob==null) return;
        var previous=knob.RenderTransform as TranslateTransform;
        var shift=new TranslateTransform();
        knob.RenderTransform=shift;
        double start=(box.IsChecked==true?-20:20)+(previous==null?0:previous.X);
        shift.BeginAnimation(TranslateTransform.XProperty,Glide(start,0,150));
    }

    public static void FadeTo(UIElement element,double to,int milliseconds,Action completed=null) {
        double from=element.Opacity;
        element.BeginAnimation(UIElement.OpacityProperty,null);
        element.Opacity=to;
        if (!Enabled || milliseconds<=0 || Math.Abs(from-to)<.001) {
            if (completed!=null) completed();
            return;
        }
        element.BeginAnimation(UIElement.OpacityProperty,Glide(from,to,milliseconds,completed));
    }

    public static void To(Animatable target,DependencyProperty property,double to,int milliseconds) {
        double from=(double)target.GetValue(property);
        target.BeginAnimation(property,null);
        target.SetValue(property,to);
        if (Enabled && milliseconds>0 && Math.Abs(from-to)>=.001)
            target.BeginAnimation(property,Glide(from,to,milliseconds));
    }

    static DoubleAnimationUsingKeyFrames Glide(double from,double to,int milliseconds,Action completed=null) {
        var animation=new DoubleAnimationUsingKeyFrames {
            Duration=TimeSpan.FromMilliseconds(milliseconds), FillBehavior=FillBehavior.Stop
        };
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new SplineDoubleKeyFrame(to,KeyTime.FromTimeSpan(animation.Duration.TimeSpan),
            EaseOut()));
        if (completed!=null) animation.Completed+=delegate { completed(); };
        animation.Freeze();
        return animation;
    }
}
