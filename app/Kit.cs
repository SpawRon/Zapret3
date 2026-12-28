using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
            case "raised": return l?"#E8E9EA":"#3D3D3D";
            case "active": return (l?new[]{"#D2F2F1","#DEEBFF","#EAE0FF","#D0F1DD"}:new[]{"#254847","#283E56","#44375B","#24483B"})[data.Accent];
            case "line":return l?"#D6D9DC":"#494949";
            case "accent":return (l?new[]{"#006D6E","#1259A8","#6341AB","#0C704C"}:new[]{"#31F0EC","#8DBEFF","#C3A6FF","#6AE6AB"})[data.Accent];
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
    static readonly ControlTemplate buttonTemplate=(ControlTemplate)XamlReader.Parse(
        @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
        <Grid><Border Background='{TemplateBinding Background}' CornerRadius='6' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'/>
        <Border x:Name='overlay' CornerRadius='6' Background='#808080' Opacity='0'/>
        <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/>
        <Border x:Name='ring' CornerRadius='6' BorderThickness='2' BorderBrush='{TemplateBinding Foreground}' Opacity='0'/></Grid>
        <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='overlay' Property='Opacity' Value='.17'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='overlay' Property='Opacity' Value='.34'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='ring' Property='Opacity' Value='.9'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.52'/></Trigger>
        </ControlTemplate.Triggers></ControlTemplate>");
    Button Tap(UIElement el,Action action,string name,string color="card"){
        var b=new Button{Template=buttonTemplate,Content=el,Background=B(color),Foreground=B("ink"),BorderThickness=new Thickness(0),
            Padding=new Thickness(0),Cursor=Cursors.Hand,HorizontalContentAlignment=HorizontalAlignment.Stretch,FocusVisualStyle=null};
        System.Windows.Automation.AutomationProperties.SetName(b,name??"");
        b.Click+=delegate{if(action!=null)action();};return b;
    }
    Button Btn(string label,Action click,bool primary=false,string glyph=null){
        string fg=primary?"contrast":"ink";
        var line=Line(string.IsNullOrEmpty(glyph)?null:Gap(Glyph(glyph,14,fg),0,0,string.IsNullOrEmpty(label)?0:8),Txt(label,13,fg,primary));
        var b=Tap(line,click,label,primary?"accent":"raised");
        b.HorizontalContentAlignment=HorizontalAlignment.Center;b.Padding=new Thickness(13,6,13,6);b.MinHeight=33;
        b.VerticalAlignment=VerticalAlignment.Center;b.BorderBrush=B("line");b.BorderThickness=new Thickness(primary?0:1);
        return b;
    }
    Button Switch(bool on,Action<bool> change){
        Button b=null;
        Action paint=delegate{
            var knob=new System.Windows.Shapes.Ellipse{Width=12,Height=12,Fill=B(on?"contrast":"sub"),HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left};
            var track=Box(knob,3,on?"accent":"card",12);track.Height=21;track.Width=41;track.BorderThickness=new Thickness(1);track.BorderBrush=B(on?"accent":"sub");
            b.Content=Line(track,Gap(Txt(on?"Вкл.":"Выкл.",12),10));b.ToolTip=on?"Выключить":"Включить";
            System.Windows.Automation.AutomationProperties.SetName(b,on?"Включено":"Выключено");
        };
        b=Tap(null,delegate{on=!on;paint();change(on);},"","Transparent");
        b.MinWidth=84;b.MinHeight=30;b.VerticalAlignment=VerticalAlignment.Center;paint();return b;
    }
    TextBox Field(string hint,Action<string> change){
        var f=new TextBox{Tag=hint,Foreground=B("ink"),Background=B("raised"),CaretBrush=B("ink"),FontSize=14,
            SelectionBrush=B("accent"),VerticalContentAlignment=VerticalAlignment.Center,MinHeight=34,BorderBrush=B("line"),Padding=new Thickness(11,5,10,5)};
        f.Template=fieldTemplate;f.ToolTip=hint;
        System.Windows.Automation.AutomationProperties.SetName(f,hint);
        if(change!=null)f.TextChanged+=delegate{change(f.Text);};return f;
    }
    static readonly ControlTemplate fieldTemplate=(ControlTemplate)XamlReader.Parse(
        @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'>
        <Grid><Border CornerRadius='5' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1'/>
        <Border x:Name='line' VerticalAlignment='Bottom' Height='1' Background='{TemplateBinding Foreground}' Opacity='.4' Margin='3,0'/>
        <TextBlock Margin='{TemplateBinding Padding}' x:Name='hint' Text='{TemplateBinding Tag}' Visibility='Collapsed' VerticalAlignment='Center' Foreground='{TemplateBinding Foreground}' Opacity='.66' IsHitTestVisible='False' TextTrimming='CharacterEllipsis'/>
        <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' Margin='2,0' Focusable='False'/>
        </Grid><ControlTemplate.Triggers><Trigger Property='Text' Value=''><Setter TargetName='hint' Property='Visibility' Value='Visible'/></Trigger>
        <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='line' Property='Height' Value='2'/><Setter TargetName='line' Property='Opacity' Value='1'/><Setter TargetName='line' Property='Background' Value='#22D7D1'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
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
    TextBlock Heading(string s){return Gap(Txt(s,27,"ink",true),0,0,0,10);}
    TextBlock Section(string s){return Gap(Txt(s,19,"ink",true),0,24,0,12);}
    Border Setting(string icon,string title,string comment,FrameworkElement action){
        var g=Glyph(icon,17,"accent");var t=Stack(Txt(title,14,"ink",true),Gap(Txt(comment,12.5,"sub"),0,3));
        var left=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
        left.Children.Add(Gap(g,1,1,16));left.Children.Add(t);
        if(action!=null){action.VerticalAlignment=VerticalAlignment.Center;action.Margin=new Thickness(16,0,0,0);}
        return Gap(Box(Row(left,action),15),0,0,0,5);
    }
 }
}
