using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Markup;
using System.Windows.Controls.Primitives;

namespace Z3 {
 internal partial class Shell {
    string ColorOf(string key){
        bool l=data.Light;
        switch(key){
            case "bg": return l?"#F4F4F4":"#272727";
            case "side": return l?"#EEEEEE":"#202020";
            case "ink": return l?"#1D1D1D":"#FAFAFA";
            case "sub": return l?"#535861":"#BCC1C9";
            case "card": return l?"#FFFFFF":"#323232";
            case "raised": return l?"#E8E9EA":"#3E3E3E";
            case "tile": return l?"#FFFFFF":"#2F2F2F";
            case "variant": return l?"#FAFAFA":"#363636";
            case "control": return l?"#FAFAFA":"#343434";
            case "controlLine": return l?"#D6D9DC":"#3E3E3E";
            case "headerSearch": return l?"#FAFAFA":"#2D2D2D";
            case "navActive": return l?"#DFDFDF":"#292929";
            case "active": return (l?new[]{"#D2F2F1","#DEEBFF","#EAE0FF","#D0F1DD"}:new[]{"#274746","#283E56","#44375B","#24483B"})[data.Accent];
            case "line":return l?"#D6D9DC":"#494949";
            case "accent":return (l?new[]{"#006D6E","#1259A8","#6341AB","#0C704C"}:new[]{"#29FFF8","#8DBEFF","#C3A6FF","#6AE6AB"})[data.Accent];
            case "green":return l?"#14754A":"#64E7A8";
            case "bad":return l?"#AB302D":"#FF928B";
            case "warn":return l?"#8B5704":"#FFD070";
            case "contrast":return l?"#FFFFFF":"#102021";
            default:return key;
        }
    }
    Brush B(string key){
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(ColorOf(key))); b.Freeze(); return b;
    }
    T Gap<T>(T el,double left=0,double top=0,double right=0,double bottom=0) where T:FrameworkElement {
        el.Margin=new Thickness(left,top,right,bottom);return el;
    }
    TextBlock Txt(string text,double size=14,string color="ink",bool bold=false){
        return new TextBlock{Text=text??"",FontSize=size,Foreground=B(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    }
    TextBlock Glyph(string code,double size=16,string color="ink"){
        var t=Txt(code,size,color);t.FontFamily=new FontFamily("Segoe MDL2 Assets");t.TextWrapping=TextWrapping.NoWrap;return t;
    }
    Border Box(UIElement child,double padding=14,string color="card",double radius=7){
        return new Border{Child=child,Padding=new Thickness(padding),CornerRadius=new CornerRadius(radius),Background=B(color)};
    }
    StackPanel Stack(params UIElement[] elements){
        var p=new StackPanel();foreach(var el in elements)if(el!=null)p.Children.Add(el);return p;
    }
    StackPanel Line(params UIElement[] elements){
        var p=Stack(elements);p.Orientation=Orientation.Horizontal;p.VerticalAlignment=VerticalAlignment.Center;return p;
    }
    FrameworkElement Row(UIElement left,UIElement right){
        var g=new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        if(left!=null){Grid.SetColumn(left,0);g.Children.Add(left);}
        if(right!=null){Grid.SetColumn(right,1);g.Children.Add(right);}
        return g;
    }
    // The widget chrome is shared by the shell, preset editor and dialogs.
    // Time constants follow ZapretGUI's button_motion and row_hover_motion.
    static readonly System.Collections.Generic.Dictionary<double,ControlTemplate> buttonLooks =
        new System.Collections.Generic.Dictionary<double,ControlTemplate>();
    static readonly System.Collections.Generic.Dictionary<double,Style> keyboardFocus =
        new System.Collections.Generic.Dictionary<double,Style>();
    static ControlTemplate ButtonLook(double radius){
        ControlTemplate look;
        if(buttonLooks.TryGetValue(radius,out look))return look;
        const string xaml=@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
        <Grid>
          <Border Background='{TemplateBinding Background}' CornerRadius='@r' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'/>
          <Border x:Name='hover' CornerRadius='@r' IsHitTestVisible='False' Background='{TemplateBinding Foreground}' Opacity='0'/>
          <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/>
          <Border x:Name='wave' CornerRadius='@r' IsHitTestVisible='False' Background='{TemplateBinding Foreground}' Opacity='0'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.52'/></Trigger>
        </ControlTemplate.Triggers></ControlTemplate>";
        var format=System.Globalization.CultureInfo.InvariantCulture;
        look=(ControlTemplate)XamlReader.Parse(xaml.Replace("@r",radius.ToString(format)));
        keyboardFocus.Add(radius,(Style)XamlReader.Parse(focusMarkup.Replace("@r",(radius+2).ToString(format))));
        buttonLooks.Add(radius,look);
        return look;
    }
    // FocusVisualStyle is displayed for keyboard navigation only. A pointer
    // click should not leave a second selection rectangle around the item.
    const string focusMarkup=
        @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Control'>
            <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Control'>
                <Border Margin='-2' IsHitTestVisible='False' CornerRadius='@r' BorderThickness='1' BorderBrush='{DynamicResource {x:Static SystemColors.HighlightBrushKey}}' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'/>
            </ControlTemplate></Setter.Value></Setter>
        </Style>";
    bool ControlMotion(UIElement control){
        return control.IsEnabled && control.IsVisible && !data.DisableMotion &&
            SystemParameters.ClientAreaAnimation && WindowState!=WindowState.Minimized;
    }
    static DoubleAnimation Tween(double from,double to,int duration,IEasingFunction curve=null){
        return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(duration)){
            EasingFunction=curve??new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
    }
    static DoubleAnimationUsingKeyFrames MakeWobble(){
        var animation=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        for(int i=0;i<=36;i++){
            double t=i/36.0;
            double angle=9*Math.Sin(4*Math.PI*t)*Math.Pow(1-t,1.3);
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(angle,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(560*t))));
        }
        animation.Freeze(); return animation;
    }
    sealed class FluentButton:Button {
        static readonly DoubleAnimationUsingKeyFrames wobble=MakeWobble();
        internal Shell Host;
        internal bool IsSwitch;
        RotateTransform tilt;
        ScaleTransform shrink;
        internal void AnimateIcon(UIElement icon){
            if(icon==null)return;
            var group=new TransformGroup();
            group.Children.Add(tilt=new RotateTransform());
            group.Children.Add(shrink=new ScaleTransform());
            icon.RenderTransformOrigin=new Point(.5,.5);
            icon.RenderTransform=group;
        }
        long wobbleStart;
        void Hover(bool over,bool pressEvent=false){
            if(IsSwitch)return;
            var shade=GetTemplateChild("hover") as Border;
            if(shade==null)return;
            double target=IsPressed ? .12 : over ? .055 : 0, start=shade.Opacity;
            shade.Opacity=target;
            bool motion=Host.ControlMotion(this);
            shade.BeginAnimation(OpacityProperty,motion?Tween(start,target,IsPressed?90:over?100:205,
                new ExponentialEase{Exponent=4.6,EasingMode=EasingMode.EaseOut}):null);
            if(over&&!pressEvent&&motion&&tilt!=null){
                long now=System.Diagnostics.Stopwatch.GetTimestamp();
                if(now-wobbleStart>=System.Diagnostics.Stopwatch.Frequency*.56){
                    wobbleStart=now;
                    tilt.BeginAnimation(RotateTransform.AngleProperty,wobble);
                }
            }
        }
        protected override void OnMouseEnter(MouseEventArgs e){base.OnMouseEnter(e);Hover(true);}
        protected override void OnMouseLeave(MouseEventArgs e){base.OnMouseLeave(e);Hover(false);}
        protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e){
            base.OnIsPressedChanged(e);
            if(IsSwitch)return;
            Hover(IsMouseOver,true);
            bool down=IsPressed, motion=Host.ControlMotion(this);
            if(shrink!=null){
                double from=shrink.ScaleX, to=down ? .84 : 1;
                shrink.ScaleX=shrink.ScaleY=to;
                var zoom=motion?Tween(from,to,down?90:300,down?null:new BackEase{Amplitude=.65,EasingMode=EasingMode.EaseOut}):null;
                shrink.BeginAnimation(ScaleTransform.ScaleXProperty,zoom);
                shrink.BeginAnimation(ScaleTransform.ScaleYProperty,zoom);
            }
            if(!down||!motion)return;
            var wave=GetTemplateChild("wave") as Border;
            if(wave==null)return;
            var point=IsMouseOver?Mouse.GetPosition(this):new Point(ActualWidth*.5,ActualHeight*.5);
            double dx=Math.Max(point.X,ActualWidth-point.X),dy=Math.Max(point.Y,ActualHeight-point.Y);
            double reach=Math.Sqrt(dx*dx+dy*dy);
            var expand=new ScaleTransform(1,1,point.X,point.Y);
            wave.Clip=new EllipseGeometry(point,reach,reach){Transform=expand};
            var grow=Tween(0,1,450);
            expand.BeginAnimation(ScaleTransform.ScaleXProperty,grow);
            expand.BeginAnimation(ScaleTransform.ScaleYProperty,grow);
            wave.BeginAnimation(OpacityProperty,Tween(.22,0,450));
        }
    }
    Button Tap(UIElement el,Action action,string name,string color="card",double radius=5){
        var b=new FluentButton{Host=this,Template=ButtonLook(radius),Content=el,Background=B(color),
            Foreground=B(color=="accent"?"contrast":"ink"),BorderThickness=new Thickness(0),
            Padding=new Thickness(0),Cursor=Cursors.Hand,HorizontalContentAlignment=HorizontalAlignment.Stretch,FocusVisualStyle=keyboardFocus[radius]};
        var icon=el as TextBlock;
        if(icon!=null&&icon.FontFamily.Source=="Segoe MDL2 Assets")b.AnimateIcon(icon);
        System.Windows.Automation.AutomationProperties.SetName(b,name??"");
        b.Click+=delegate{if(action!=null)action();};return b;
    }
    Button Btn(string label,Action click,bool primary=false,string glyph=null){
        string fg=primary?"contrast":"ink";
        var icon=string.IsNullOrEmpty(glyph)?null:Gap(Glyph(glyph,15,fg),0,0,string.IsNullOrEmpty(label)?0:9);
        var b=(FluentButton)Tap(Line(icon,Txt(label,13,fg)),click,label,primary?"accent":"control");
        b.AnimateIcon(icon);
        b.HorizontalContentAlignment=HorizontalAlignment.Center;b.Padding=new Thickness(13,6,13,6);b.MinHeight=32;
        b.VerticalAlignment=VerticalAlignment.Center;b.BorderBrush=B("controlLine");b.BorderThickness=new Thickness(primary?0:1);
        return b;
    }
    Button Switch(bool on,Action<bool> change){
        var slide=new TranslateTransform(on?20:0,0);
        var knob=new System.Windows.Shapes.Ellipse{Width=12,Height=12,HorizontalAlignment=HorizontalAlignment.Left,RenderTransform=slide};
        var track=Box(knob,3,"card",11);track.Height=21;track.Width=41;track.BorderThickness=new Thickness(1);
        var label=Txt("",13);
        var b=(FluentButton)Tap(Line(track,Gap(label,12)),null,"","Transparent");
        b.IsSwitch=true;
        b.MinWidth=88;b.MinHeight=30;b.VerticalAlignment=VerticalAlignment.Center;
        Action paint=delegate{
            knob.Fill=on ? (data.Light?Brushes.White:Brushes.Black) : B("sub");
            track.Background=B(on?"accent":"card");track.BorderBrush=B(on?"accent":"sub");
            label.Text=on?"Вкл.":"Выкл.";b.ToolTip=on?"Выключить":"Включить";
            System.Windows.Automation.AutomationProperties.SetName(b,on?"Включено":"Выключено");
        };
        b.Click+=delegate{
            on=!on;paint();
            double from=slide.X, to=on?20:0;
            slide.X=to;
            slide.BeginAnimation(TranslateTransform.XProperty,ControlMotion(b)?Tween(from,to,150):null);
            change(on);
        };
        paint();return b;
    }
    TextBox SearchField(string hint,Action<string> change){
        var f=Field(hint,change);
        f.Template=searchTemplate;
        return f;
    }
    TextBox Field(string hint,Action<string> change){
        var f=new TextBox{Tag=hint,Foreground=B("ink"),Background=B("control"),CaretBrush=B("ink"),FontSize=14,
            SelectionBrush=B("accent"),VerticalContentAlignment=VerticalAlignment.Center,MinHeight=34,BorderBrush=B("controlLine"),Padding=new Thickness(12,5,10,5)};
        f.Template=fieldTemplate;f.ToolTip=hint;
        System.Windows.Automation.AutomationProperties.SetName(f,hint);
        if(change!=null)f.TextChanged+=delegate{change(f.Text);};return f;
    }
    static readonly ControlTemplate fieldTemplate=FieldLook(false), searchTemplate=FieldLook(true);
    static ControlTemplate FieldLook(bool search){
        const string xaml=@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'>
        <Grid><Border CornerRadius='5' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1'/>
        <Border x:Name='hover' CornerRadius='5' Background='{TemplateBinding Foreground}' Opacity='0' IsHitTestVisible='False'/>
        <Border x:Name='line' VerticalAlignment='Bottom' Height='1' Background='{TemplateBinding Foreground}' Opacity='.54' Margin='3,0'/>
        <DockPanel>
          @icon
          <Grid>
            <TextBlock Margin='{TemplateBinding Padding}' x:Name='hint' Text='{TemplateBinding Tag}' Visibility='Collapsed' VerticalAlignment='Center' Foreground='{TemplateBinding Foreground}' Opacity='.62' IsHitTestVisible='False' TextTrimming='CharacterEllipsis'/>
            <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' Margin='1,0' Focusable='False'/>
          </Grid>
        </DockPanel>
        </Grid><ControlTemplate.Triggers>
        <Trigger Property='Text' Value=''><Setter TargetName='hint' Property='Visibility' Value='Visible'/></Trigger>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='hover' Property='Opacity' Value='.025'/></Trigger>
        <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='hover' Property='Opacity' Value='0'/><Setter TargetName='line' Property='Height' Value='2'/><Setter TargetName='line' Property='Opacity' Value='1'/><Setter TargetName='line' Property='Background' Value='{Binding SelectionBrush, RelativeSource={RelativeSource TemplatedParent}}'/></Trigger>
        </ControlTemplate.Triggers></ControlTemplate>";
        const string icon=@"<TextBlock DockPanel.Dock='Right' VerticalAlignment='Center' Foreground='{TemplateBinding Foreground}' FontFamily='Segoe MDL2 Assets' FontSize='10' Opacity='.8' IsHitTestVisible='False' Margin='0,0,14,0' Text='&#xE721;'/>";
        return (ControlTemplate)XamlReader.Parse(xaml.Replace("@icon",search?icon:""));
    }
    string Prompt(string title,string description,string value,bool multiline=false){
        var input=Field("",null); input.Text=value??"";input.MinHeight=multiline?155:36;
        input.AcceptsReturn=multiline;input.TextWrapping=multiline?TextWrapping.Wrap:TextWrapping.NoWrap;
        input.VerticalScrollBarVisibility=multiline?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden;
        if(multiline){input.VerticalContentAlignment=VerticalAlignment.Top;input.Height=155;}
        return AskDialog(title,description,input)?input.Text:null;
    }
    bool Confirm(string title,string message){return AskDialog(title,message,null);}
    bool AskDialog(string title,string message,TextBox input){
        var win=new Window{Title=title,Owner=this,Width=480,Background=B("bg"),Foreground=B("ink"),FontFamily=FontFamily,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
        var ok=Btn(input==null?"Продолжить":"Сохранить",delegate{win.DialogResult=true;},true);
        var cancel=Btn("Отмена",delegate{win.DialogResult=false;});cancel.IsCancel=true;ok.IsDefault=input!=null&&!input.AcceptsReturn;
        var line=Line(cancel,Gap(ok,9));line.HorizontalAlignment=HorizontalAlignment.Right;
        win.Content=Gap(Stack(Txt(title,20,"ink",true),Gap(Txt(message,14,"sub"),0,10,0,16),input,Gap(line,0,20)),22,20,22,20);
        win.Loaded+=delegate{if(input==null)cancel.Focus();else{input.Focus();input.SelectAll();}};
        return win.ShowDialog()==true;
    }
    TextBlock Heading(string s){return Gap(Txt(s,28,"ink",true),0,0,0,10);}
    TextBlock Section(string s){return Gap(Txt(s,20,"ink"),0,24,0,12);}
    Border Setting(string icon,string title,string comment,FrameworkElement action){
        var g=Glyph(icon,17,"accent");var t=Stack(Txt(title,14),Gap(Txt(comment,12,"sub"),0,2));
        var left=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
        left.Children.Add(Gap(g,1,1,16));left.Children.Add(t);
        if(action!=null){action.VerticalAlignment=VerticalAlignment.Center;action.Margin=new Thickness(16,0,0,0);}
        var card=Box(Row(left,action),15,"card",6);card.MinHeight=68;
        return Gap(card,0,0,0,4);
    }
 }
}
