using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

internal static class Motion {
    public static void Reveal(FrameworkElement element, int milliseconds, double distance=0) {
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
        element.BeginAnimation(UIElement.OpacityProperty, Glide(.65,1,milliseconds));
        if (distance!=0) {
            var shift=new TranslateTransform();
            element.RenderTransform=shift;
            shift.BeginAnimation(TranslateTransform.YProperty,Glide(distance,0,milliseconds));
        }
    }

    public static void Switch(CheckBox box) {
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
        var knob=box.Template.FindName("knob",box) as FrameworkElement;
        if (knob==null) return;
        var previous=knob.RenderTransform as TranslateTransform;
        var shift=new TranslateTransform();
        knob.RenderTransform=shift;
        double start=(box.IsChecked==true?-20:20)+(previous==null?0:previous.X);
        shift.BeginAnimation(TranslateTransform.XProperty,Glide(start,0,150));
    }

    static DoubleAnimationUsingKeyFrames Glide(double from,double to,int milliseconds) {
        var animation=new DoubleAnimationUsingKeyFrames {
            Duration=TimeSpan.FromMilliseconds(milliseconds), FillBehavior=FillBehavior.Stop
        };
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new SplineDoubleKeyFrame(to,KeyTime.FromTimeSpan(animation.Duration.TimeSpan),
            new KeySpline(.23,1,.32,1)));
        animation.Freeze();
        return animation;
    }
}
