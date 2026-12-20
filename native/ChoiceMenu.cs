using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

internal sealed class ChoiceMenu {
    const double PointerHeight=7;
    readonly Canvas layer;
    readonly Style rowStyle;
    readonly List<Button> choices=new List<Button>();
    Button anchor;
    Grid card;
    StackPanel options;
    Path outline;
    ScaleTransform scale;
    TranslateTransform slide;
    int version, active;
    double bodyHeight;
    bool above;
    public Button Owner { get; private set; }

    public ChoiceMenu(Canvas layer,Style rowStyle) {
        this.layer=layer;
        this.rowStyle=rowStyle;
        layer.SizeChanged+=delegate { if (Owner!=null && card!=null) Position(); };
    }

    public bool Contains(DependencyObject target) {
        var visual=target as Visual;
        return visual!=null && (Inside(Owner,visual) || Inside(card,visual));
    }
    static bool Inside(Visual parent,Visual child) {
        return parent!=null && (parent==child || parent.IsAncestorOf(child));
    }

    public void Open(Button trigger,string[] names,int selected,string selectedLabel,Action<int> select,bool animated) {
        bool reverse=card!=null && anchor==trigger;
        if (!reverse) Reset();
        int ticket=++version;
        Owner=anchor=trigger;
        active=Math.Max(0,selected);
        SetTrigger(trigger,true,animated);
        if (!reverse) {
            scale=new ScaleTransform(.965,.965);
            slide=new TranslateTransform();
            var transform=new TransformGroup();
            transform.Children.Add(scale);
            transform.Children.Add(slide);
            card=new Grid {Opacity=0,RenderTransform=transform,Background=Brush("Transparent")};
            outline=new Path {
                Fill=Brush("#FFFCF9"),Stroke=Brush("#DED3CD"),StrokeThickness=1,IsHitTestVisible=false,
                Stretch=Stretch.None,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top
            };
            if (!SystemParameters.HighContrast) {
                outline.Effect=new DropShadowEffect {Color=Color.FromRgb(38,27,30),BlurRadius=24,
                    ShadowDepth=4,Direction=270,Opacity=.23};
            }
            options=new StackPanel();
            card.Children.Add(outline);
            card.Children.Add(options);
            layer.Children.Add(card);
        }
        options.Children.Clear();
        choices.Clear();
        for (int i=0;i<names.Length;i++) {
            int index=i;
            var label=new TextBlock {Text=names[i],Margin=new Thickness(0,0,5,0),
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
            var row=new DockPanel();
            // Keep the label aligned when the selected option changes.
            var mark=new TextBlock {FontFamily=new FontFamily("Segoe MDL2 Assets"),Text="\uE73E",
                Width=18,FontSize=14,Foreground=Brush("#B82F29"),VerticalAlignment=VerticalAlignment.Center,
                Visibility=i==selected?Visibility.Visible:Visibility.Hidden};
            DockPanel.SetDock(mark,Dock.Right);
            row.Children.Add(mark);
            row.Children.Add(label);
            var choice=new Button {Style=rowStyle,Content=row,ToolTip=names[i],
                Background=Brush(i==selected?"#F5E3DD":"Transparent")};
            if (i==selected) label.FontWeight=FontWeights.SemiBold;
            AutomationProperties.SetName(choice,names[i]);
            if (i==selected) AutomationProperties.SetItemStatus(choice,selectedLabel);
            choice.Click+=delegate {
                Close(true,choice.IsMouseOver);
                select(index);
            };
            options.Children.Add(choice);
            choices.Add(choice);
        }

        card.IsHitTestVisible=true;
        KeyboardNavigation.SetTabNavigation(card,KeyboardNavigationMode.Cycle);
        card.Width=Math.Max(234,trigger.ActualWidth);
        options.Margin=new Thickness(8,0,8,0);
        options.Measure(new Size(card.Width,Double.PositiveInfinity));
        bodyHeight=options.DesiredSize.Height+16;
        Position();
        if (!reverse) slide.Y=above?4:-4;
        int duration=animated?185:0;
        Motion.To(scale,ScaleTransform.ScaleXProperty,1,duration);
        Motion.To(scale,ScaleTransform.ScaleYProperty,1,duration);
        Motion.To(slide,TranslateTransform.YProperty,0,duration);
        Motion.FadeTo(card,1,duration);
        if (!animated) {
            var focus=choices[active];
            trigger.Dispatcher.BeginInvoke(new Action(()=> { if (version==ticket && Owner==trigger) focus.Focus(); }),
                System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    public void Close(bool restoreFocus,bool animated=false) {
        var trigger=Owner;
        if (trigger==null) {
            if (!animated) Reset();
            return;
        }
        Owner=null;
        int ticket=++version;
        SetTrigger(trigger,false,animated);
        if (restoreFocus) trigger.Focus();
        card.IsHitTestVisible=false;
        KeyboardNavigation.SetTabNavigation(card,KeyboardNavigationMode.None);
        int duration=animated?150:0;
        Motion.To(scale,ScaleTransform.ScaleXProperty,.965,duration);
        Motion.To(scale,ScaleTransform.ScaleYProperty,.965,duration);
        Motion.To(slide,TranslateTransform.YProperty,above?4:-4,duration);
        Motion.FadeTo(card,0,duration,()=> { if (version==ticket) Reset(); });
    }

    public void OnKeyDown(KeyEventArgs e) {
        if (Owner==null) return;
        if (e.Key==Key.Escape || e.Key==Key.Tab) {
            var trigger=Owner;
            Close(true);
            if (e.Key==Key.Tab) trigger.MoveFocus(new TraversalRequest(
                Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?FocusNavigationDirection.Previous:FocusNavigationDirection.Next));
            e.Handled=true;
            return;
        }
        int index=choices.FindIndex(choice=>choice.IsKeyboardFocusWithin);
        if (e.Key==Key.Down) index=index<0?active:(index+1)%choices.Count;
        else if (e.Key==Key.Up) index=index<0?active:(index+choices.Count-1)%choices.Count;
        else if (e.Key==Key.Home) index=0;
        else if (e.Key==Key.End) index=choices.Count-1;
        else return;
        choices[index].Focus();
        e.Handled=true;
    }

    void Position() {
        var origin=anchor.TranslatePoint(new Point(),layer);
        const double margin=8, gap=5;
        double height=bodyHeight+PointerHeight;
        double topSpace=origin.Y-margin-gap;
        double bottomSpace=layer.ActualHeight-origin.Y-anchor.ActualHeight-margin-gap;
        above=height>bottomSpace && topSpace>bottomSpace;
        double x=Math.Max(margin,Math.Min(origin.X,layer.ActualWidth-card.Width-margin));
        double y=above?origin.Y-gap-height:origin.Y+anchor.ActualHeight+gap;
        y=Math.Max(margin,Math.Min(y,layer.ActualHeight-height-margin));
        double tip=Math.Max(30,Math.Min(origin.X+anchor.ActualWidth/2-x,card.Width-30));
        card.Height=height;
        card.RenderTransformOrigin=new Point(tip/card.Width,above?1:0);
        options.Margin=new Thickness(8,above?8:8+PointerHeight,8,above?8+PointerHeight:8);
        outline.Data=Contour(card.Width,height,tip,above);
        Canvas.SetLeft(card,x);
        Canvas.SetTop(card,y);
    }

    static Geometry Contour(double width,double height,double tip,bool above) {
        const double left=.5, top=PointerHeight+.5, radius=15;
        double right=width-.5, bottom=height-.5;
        var shape=new StreamGeometry();
        Func<double,double,Point> point=(x,y)=>new Point(x,above?height-y:y);
        var corner=new Size(radius,radius);
        var sweep=above?SweepDirection.Counterclockwise:SweepDirection.Clockwise;
        using (var path=shape.Open()) {
            path.BeginFigure(point(left+radius,top),true,true);
            path.LineTo(point(tip-10,top),true,false);
            path.BezierTo(point(tip-5,top),point(tip-2,.5),point(tip,.5),true,true);
            path.BezierTo(point(tip+2,.5),point(tip+5,top),point(tip+10,top),true,true);
            path.LineTo(point(right-radius,top),true,false);
            path.ArcTo(point(right,top+radius),corner,0,false,sweep,true,false);
            path.LineTo(point(right,bottom-radius),true,false);
            path.ArcTo(point(right-radius,bottom),corner,0,false,sweep,true,false);
            path.LineTo(point(left+radius,bottom),true,false);
            path.ArcTo(point(left,bottom-radius),corner,0,false,sweep,true,false);
            path.LineTo(point(left,top+radius),true,false);
            path.ArcTo(point(left+radius,top),corner,0,false,sweep,true,false);
        }
        shape.Freeze();
        return shape;
    }

    void Reset() {
        if (Owner!=null) SetTrigger(Owner,false,false);
        Owner=null;
        anchor=null;
        card=null;
        layer.Children.Clear();
        choices.Clear();
    }

    static void SetTrigger(Button trigger,bool open,bool animated) {
        if (open) trigger.BorderBrush=Brush("#B3746A");
        else trigger.ClearValue(Control.BorderBrushProperty);
        var turn=trigger.Tag as RotateTransform;
        if (turn!=null) Motion.To(turn,RotateTransform.AngleProperty,open?180:0,animated?160:0);
    }

    static SolidColorBrush Brush(string hex) {
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
