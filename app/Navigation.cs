using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Z3 {
 internal partial class Shell {
    string lastRoute;
    bool lastMode;
    Border selectionBar;
    bool AutoMode {get{return !String.IsNullOrEmpty(current.Orchestra);}}

    // Routes remain searchable even when the sidebar is showing the other launch method.
    static readonly string[] regularMenu={"home","presets","profiles"};
    static readonly string[] orchestraMenu={"orchestra","orchsites","orchsettings"};
    static readonly string[] commonMenu={"mode","dns","hosts","proxy","check","analysis","style","logs","about"};
    bool IsOrchestraView(){
        if(orchestraMenu.Contains(page))return true;
        if(regularMenu.Contains(page)||new[]{"strategy","rules","apps","domains","live","import","help"}.Contains(page))return false;
        return AutoMode;
    }
    string[] VisibleRoutes(){
        return (IsOrchestraView()?orchestraMenu:regularMenu).Concat(commonMenu).ToArray();
    }
    static string MainRoute(string key){
        switch(key){
            case "strategy":case "apps":case "domains":case "rules":return "profiles";
            case "import":case "live":return "presets";
            case "scan":case "discord":return "check";
            case "help":return "home";
            default:return key;
        }
    }
    static bool SearchAlias(string key,string query){
        string words="";
        switch(key){
            case "home":words="управление запрет 3 главная запуск";break;
            case "analysis":words="разбор журнала лога winws2";break;
            case "logs":words="журнал событий";break;
            case "mode":words="настройки dpi";break;
            case "orchsites":words="сайты и стратегии";break;
            case "hosts":words="проверка hosts";break;
            case "dns":words="серверы dns";break;
        }
        return words.IndexOf(query.Trim(),StringComparison.OrdinalIgnoreCase)>=0;
    }
    void DrawMenu(){
        bool small=data.Compact;
        lastMode=AutoMode;
        selectionBar=null;
        menu.Children.Clear();
        var collapse=TopIcon("\uE700","Свернуть или развернуть меню",delegate{data.Compact=!data.Compact;Save();Paint();});
        collapse.HorizontalAlignment=HorizontalAlignment.Left;menu.Children.Add(Gap(collapse,4,0,0,4));
        foreach(string key in VisibleRoutes()){
            var nav=catalog.First(n=>n[0]==key);
            bool selected=key==MainRoute(page);
            if(nav[3].Length>0&&!small)menu.Children.Add(Gap(Txt(nav[3],12,"sub"),20,9,0,10));
            var bar=Box(null,0,selected?"accent":"Transparent",2);bar.Width=3;bar.Height=16;
            if(selected)selectionBar=bar;
            var content=new DockPanel{VerticalAlignment=VerticalAlignment.Center,LastChildFill=false};
            content.Children.Add(bar);content.Children.Add(Gap(NavigationIcon(nav),8,0,small?0:15));
            if(!small){
                var caption=Txt(nav[1],14);
                caption.TextTrimming=TextTrimming.CharacterEllipsis;
                caption.LineHeight=16;caption.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
                caption.TextWrapping=TextWrapping.Wrap;content.Children.Add(Gap(caption,0,0,6));
            }
            var but=Tap(content,()=>Go(key),nav[1],selected?"navActive":"Transparent");
            but.Height=36;but.ToolTip=nav[1];
            if(selected)but.Loaded+=delegate{if(but.IsVisible)but.BringIntoView();};
            menu.Children.Add(Gap(but,5,0,5,4));
        }
    }
    FrameworkElement NavigationIcon(string[] nav){
        string path;
        switch(nav[0]){
           case "home":path="M6,3 C-1,3 -1,13 6,13 H10 C17,13 17,3 10,3 Z M3,8 H7 M5,6 V10 M10,9 H10.4 M12,7 H12.4";break;
           case "presets":path="M1,6 V3 Q1,2 2,2 H6 L8,4 H14 Q15,4 15,5 V13 Q15,14 14,14 H2 Q1,14 1,13 Z M1,6 H15";break;
           case "profiles":path="M2,1.8 Q2,0.6 3.2,1.2 L14.5,7.3 Q15.5,8 14.5,8.7 L3.2,14.8 Q2,15.4 2,14.2 Z";break;
           case "check":path="M6,1 Q3.5,1 3.5,3 V6 Q3.5,8 1.5,8 Q3.5,8 3.5,10 V13 Q3.5,15 6,15 M10,1 Q12.5,1 12.5,3 V6 Q12.5,8 14.5,8 Q12.5,8 12.5,10 V13 Q12.5,15 10,15";break;
           default:return Glyph(nav[2],16);
        }
        return new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Stroke=B("ink"),Width=16,Height=16,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,StrokeThickness=1.1};
    }
    FrameworkElement LaunchMethods(){
        var root=(StackPanel)ModePage();
        var methods=new PColumns(2,248,9);
        methods.Children.Add(PChoice("Zapret 2","Фиксированные стратегии из профилей пресета.",!AutoMode,()=>PickMethod(false)));
        methods.Children.Add(PChoice("Оркестратор","Перебор стратегий HTTPS для каждого сайта.",AutoMode,()=>PickMethod(true)));
        root.Children.Insert(1,Gap(Stack(Gap(Txt("Способ запуска",18,"ink",true),0,0,0,10),methods,
            Gap(new WrapPanel{Children={
                Gap(Btn("Мои пресеты",()=>Go("presets"),false,"\uE8B7"),0,0,8,4),
                Gap(Btn("Управление",()=>Go("home"),false,"\uE7FC"),0,0,8,4),
                Btn("Настройки оркестратора",()=>Go("orchsettings"),false,"\uE713")}},0,10)),0,0,0,15));
        return root;
    }
    void PickMethod(bool automatic){
        if(!OrchestraEditable)return;
        if(automatic!=AutoMode&&!OrchestraEnable(current,automatic))return;
        Go(automatic?"orchestra":"home");
    }
    bool MotionAllowed(){
        return !preview&&!data.DisableMotion&&SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
    }
    static void EaseTo(Animatable target,DependencyProperty property,double start,double end,int ms,bool moving){
        var animation=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(start,TimeSpan.Zero));
        animation.KeyFrames.Add(new SplineDoubleKeyFrame(end,TimeSpan.FromMilliseconds(ms),
            moving?new KeySpline(.77,0,.175,1):new KeySpline(.23,1,.32,1)));
        target.BeginAnimation(property,animation,HandoffBehavior.SnapshotAndReplace);
    }
    void AnimateNavigation(string from,double oldY){
        if(!MotionAllowed()||!IsLoaded||!(InputManager.Current.MostRecentInputDevice is MouseDevice))return;
        var panel=(FrameworkElement)body.Content;
        var motion=new TranslateTransform();
        panel.RenderTransform=motion;
        EaseTo(motion,TranslateTransform.YProperty,12,0,180,false);
        var selected=selectionBar;
        if(oldY<48||selected==null||MainRoute(from)==MainRoute(page))return;
        // The menu is recreated on a full page change. Only animate between visible rows.
        selected.Loaded+=delegate{
            if(selectionBar!=selected||!selected.IsVisible||!MotionAllowed())return;
            double offset=oldY-selected.TranslatePoint(new Point(),this).Y;
            if(Math.Abs(offset)>ActualHeight||oldY<48||oldY>ActualHeight)return;
            var move=new TranslateTransform();selected.RenderTransform=move;
            EaseTo(move,TranslateTransform.YProperty,offset,0,180,true);
        };
    }
 }
}
