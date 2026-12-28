using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

using System.Security.Cryptography;

namespace Z3 {
 internal partial class Shell {
    bool DashboardMotion { get {return MotionAllowed();} }

    // Keep each row aligned, without an orphan fifth tile at intermediate widths.
    sealed class HomeTiles : Panel {
        readonly bool summary;
        static readonly double[] weights={1.9,1.4,.85,1.05};
        public HomeTiles(bool summary,params UIElement[] tiles){
            this.summary=summary;
            foreach(var tile in tiles)Children.Add(tile);
        }
        double TileWidth(int c,int count,int cols,double width,double room){
            if(count==1)return width;
            if(!summary||cols!=4)return room/cols;
            // Keep the mode label on one line even with a compact desktop sidebar.
            double shift=width>=1080?0:c==0?-.11:c==2?.11:0;
            return room*(weights[c]+shift)/5.2;
        }
        double LayoutTiles(double width,bool arrange){
            int n=Children.Count;
            int cols=summary?(width>=940?4:width>=352?2:1):(width>=873?5:width>=519?3:width>=342?2:1);
            double y=0;
            for(int start=0;start<n;start+=cols){
                int count=Math.Min(n-start,cols);
                double x=0,room=Math.Max(0,width-12*(cols-1)),height=summary?72:0;
                for(int c=0;c<count;c++){
                    double w=TileWidth(c,count,cols,width,room);
                    UIElement child=Children[start+c];
                    if(!arrange)child.Measure(new Size(w,double.PositiveInfinity));
                    height=Math.Max(height,child.DesiredSize.Height);
                }
                for(int c=0;arrange&&c<count;c++){
                    double w=TileWidth(c,count,cols,width,room);
                    Children[start+c].Arrange(new Rect(x,y,w,height));x+=w+12;
                }
                y+=height+12;
            }
            return y-12;
        }
        protected override Size MeasureOverride(Size s){
            double width=double.IsInfinity(s.Width)?1100:s.Width;
            return new Size(width,LayoutTiles(width,false));
        }
        protected override Size ArrangeOverride(Size s){LayoutTiles(s.Width,true);return s;}
    }
    static readonly ControlTemplate tileTemplate=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
            <ContentPresenter VerticalAlignment='Stretch' HorizontalAlignment='Stretch'/>
        </ControlTemplate>");
    FrameworkElement HomeIcon(string name,string color){
        string shape;
        switch(name){
            case "tour":shape="M1 8L12 3 23 8 12 13Z M6 11V16 Q12 21 18 16V11 M22 9V15";break;
            case "network":shape="M20 8A9 9 0 1 0 16 20 M15 8H20V3 M16 12A4 4 0 1 1 8 12A4 4 0 1 1 16 12";break;
            case "folder":shape="M2 19V5Q2 4 3 4H9L12 7H19Q20 7 20 8V10M2 19L5 10H23L20 19Q20 20 19 20H3Q2 20 2 19Z";break;
            case "docs":shape="M12 6Q8 3 2 4V18Q8 17 12 20Q16 17 22 18V4Q16 3 12 6V20";break;
            case "git":shape="M8 8V16M8 14C8 10 18 15 18 9 M5.5 5.5A2.5 2.5 0 1 0 10.5 5.5A2.5 2.5 0 1 0 5.5 5.5 M5.5 18.5A2.5 2.5 0 1 0 10.5 18.5A2.5 2.5 0 1 0 5.5 18.5 M15.5 6.5A2.5 2.5 0 1 0 20.5 6.5A2.5 2.5 0 1 0 15.5 6.5";break;
            case "preset":shape="M2 6Q2 4 4 4H9L12 7H20Q22 7 22 9V18Q22 20 20 20H4Q2 20 2 18Z M6 15H11";break;
            case "profiles":shape="M3 3H7V7H3Z M3 10H7V14H3Z M3 17H7V21H3Z M11 5H21 M11 12H17 M11 19H21";break;
            case "shield":shape="M12 2L21 5V11Q21 18 12 22Q3 18 3 11V5Z M8 12L11 15 16 9";break;
            default:shape="M2 13H7L10 5 14 19 17 11 19 13H22";break;
        }
        var line=new System.Windows.Shapes.Path{Data=Geometry.Parse(shape),Stroke=B(color),StrokeThickness=2.2,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
        var art=new Grid{Width=24,Height=24};art.Children.Add(line);
        return new Viewbox{Child=art,Width=22,Height=22,VerticalAlignment=VerticalAlignment.Center};
    }
    Button HomeTile(FrameworkElement content,FrameworkElement icon,string name,string color,Action action,bool quick){
        var accent=Box(null,0,color,6);accent.Opacity=0;
        var arrow=Glyph("\uE76C",12,color);
        arrow.HorizontalAlignment=HorizontalAlignment.Right;
        arrow.VerticalAlignment=quick?VerticalAlignment.Top:VerticalAlignment.Center;
        arrow.Margin=new Thickness(0,quick?(data.CompactCards?19:24):0,11,0);arrow.Opacity=0;
        var slide=new TranslateTransform(-4,0);arrow.RenderTransform=slide;
        var bounce=new TranslateTransform();icon.RenderTransform=bounce;
        var panel=new Grid{Background=B("Transparent")};
        var background=Box(null,0,"card",6);
        panel.Children.Add(background);panel.Children.Add(accent);
        panel.Children.Add(content);panel.Children.Add(arrow);
        var b=Tap(panel,action,name,"Transparent");b.Template=tileTemplate;b.Tag=bounce;
        bool entered=false;
        Action update=delegate{
            bool active=b.IsMouseOver||b.IsKeyboardFocused&&System.Windows.Input.Keyboard.FocusedElement==b&&
                System.Windows.Input.InputManager.Current.MostRecentInputDevice is System.Windows.Input.KeyboardDevice;
            double target=active?1:0;
            var time=TimeSpan.FromMilliseconds(DashboardMotion?150:0);
            var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
            arrow.BeginAnimation(OpacityProperty,new DoubleAnimation(target,time){EasingFunction=ease});
            accent.BeginAnimation(OpacityProperty,new DoubleAnimation(target*(b.IsPressed?.08:.13),time){EasingFunction=ease});
            slide.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(4*target-4,time){EasingFunction=ease});
            if(active&&!entered&&DashboardMotion)
                bounce.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,-3,TimeSpan.FromMilliseconds(130)){AutoReverse=true,EasingFunction=ease,FillBehavior=FillBehavior.Stop});
            entered=active;
        };
        b.MouseEnter+=delegate{update();};b.MouseLeave+=delegate{update();};b.IsKeyboardFocusedChanged+=delegate{update();};
        b.PreviewMouseLeftButtonDown+=delegate{accent.BeginAnimation(OpacityProperty,new DoubleAnimation(.08,TimeSpan.Zero));};
        b.MouseLeftButtonUp+=delegate{update();};
        return b;
    }
    Button Quick(string code,string title,string hint,string color,Action action){
        var icon=HomeIcon(code,color);icon.HorizontalAlignment=HorizontalAlignment.Center;
        var badge=Box(icon,0,"Transparent",9);badge.Width=badge.Height=36;
        var tint=B(color).Clone();tint.Opacity=.16;badge.Background=tint;badge.HorizontalAlignment=HorizontalAlignment.Left;
        var col=Stack(badge,Gap(Txt(title,14,"ink",true),0,10,0,3),data.CompactCards?null:Txt(hint,12,data.Light?"#5F6672":"#AAB1BD"));
        int inset=data.CompactCards?9:14;
        col.Margin=new Thickness(inset);col.VerticalAlignment=VerticalAlignment.Top;
        var b=HomeTile(col,icon,title,color,action,true);b.ToolTip=hint;
        return b;
    }
    Button SummaryTile(string code,string label,string value,string target,string color="accent"){
        var t=Txt(value,target=="presets"?20:14,"ink",true);
        t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;
        var p=new DockPanel{Margin=new Thickness(16,10,22,10),VerticalAlignment=VerticalAlignment.Center};
        var icon=HomeIcon(code,color);p.Children.Add(Gap(icon,0,0,14));
        if(target=="profiles"){
            var groups=Catalog.Items.Where((s,i)=>current.Map[i]!='-').Select(s=>s.Group).Distinct().ToArray();
            var strip=Line();DockPanel.SetDock(strip,Dock.Right);p.Children.Add(strip);
            p.SizeChanged+=delegate{
                int slots=Math.Min(6,Math.Max(0,(int)((p.ActualWidth-119)/23)));
                strip.Children.Clear();
                if(slots==0)return;
                int shown=groups.Length<=slots?groups.Length:slots-1;
                foreach(string group in groups.Take(shown)){
                    FrameworkElement mark;
                    if(group=="GitHub"||group=="YouTube"||group=="Discord")mark=PGroupIcon(group);
                    else mark=Catalog.Items.Where((entry,i)=>entry.Group==group&&current.Map[i]!='-')
                        .Select(entry=>PServiceMark(entry.Title,true)).FirstOrDefault(candidate=>candidate!=null)??Glyph("\uE774",16,"sub");
                    mark.ToolTip=group;strip.Children.Add(Gap(mark,5));
                }
                if(shown<groups.Length)strip.Children.Add(Gap(Txt("+"+(groups.Length-shown),12,"sub"),4));
            };
        }
        p.Children.Add(Stack(Txt(label,12),Gap(t,0,2)));
        var b=HomeTile(p,icon,label+" · "+value,color,()=>Go(target),false);
        b.ToolTip=label+" · "+value;return b;
    }
    void AnimateHomeIcons(FrameworkElement page,HomeTiles summary,HomeTiles quick){
        if(!DashboardMotion)return;
        var viewport=body;
        int cursor=0;
        var icons=summary.Children.Cast<Button>().Concat(quick.Children.Cast<Button>()).ToArray();
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(2600)};
        timer.Tick+=delegate{
            if(!DashboardMotion||!viewport.IsAncestorOf(page))return;
            for(int i=0;i<icons.Length;i++){
                var button=icons[cursor];cursor=(cursor+1)%icons.Length;
                double y=button.TranslatePoint(new Point(),viewport).Y;
                if(y+button.ActualHeight<=0||y>=viewport.ActualHeight||button.IsMouseOver)continue;
                ((TranslateTransform)button.Tag).BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(0,-3,TimeSpan.FromMilliseconds(175)){
                        AutoReverse=true,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
                break;
            }
        };
        EventHandler update=delegate{
            if(page.IsVisible&&page.IsLoaded&&WindowState!=WindowState.Minimized&&DashboardMotion)timer.Start();
            else timer.Stop();
        };
        page.Loaded+=delegate{StateChanged+=update;update(null,null);};
        page.IsVisibleChanged+=delegate{update(null,null);};
        page.Unloaded+=delegate{StateChanged-=update;timer.Stop();};
    }
    FrameworkElement HomePage(){
        var h=Stack(Gap(Txt("Управление Zapret 2",28,"ink",true),0,0,0,15),
            Gap(Txt("Настройка и запуск Zapret 2. В «Мои пресеты» выбери пресет, а в «Профили пресета» настрой сайты и стратегии.",14),0,0,0,17),
            HasEngine()?null:EnginePanel(),RunPanel());
        if(proxy)h.Children.Add(Gap(Row(Txt("В Windows включён прокси. Браузер может использовать другое подключение.",13,"warn"),Btn("Подробнее",()=>Go("proxy"))),0,9));
        bool voice=current.Count==0&&!current.All&&string.IsNullOrWhiteSpace(current.Extra)&&string.IsNullOrWhiteSpace(current.Rules)&&current.Voice>0;
        bool orchestra=OrchestraApplies(current);
        var summary=new HomeTiles(true,
            SummaryTile("preset","Текущий пресет",current.Name,"presets"),
            SummaryTile("profiles","Профили",current.Count+" включено","profiles"),
            SummaryTile("shield","Текущий режим",voice?"Голос · UDP":orchestra?"Оркестратор":"Zapret 2",orchestra?"orchestra":"mode"),
            SummaryTile("check","BlockCheck",LastCheck(),"check",checkedAt==""?"sub":"accent"));
        h.Children.Add(Gap(summary,0,data.CompactCards?17:32));
        h.Children.Add(Gap(Txt("Быстрые действия",20),0,data.CompactCards?23:39,0,data.CompactCards?12:26));
        var quick=new HomeTiles(false,
          Quick("tour","Как пользоваться программой","Краткое руководство по запуску и настройке",data.Light?"#724AAA":"#B39DDB",()=>Go("help")),
          Quick("network","Проверить сеть","Сравнить доступ к сайтам до и после запуска",data.Light?"#16674B":"#4CC38A",()=>Go("check")),
          Quick("folder","Открыть папку","Перейти в папку программы и служебных файлов",data.Light?"#8B5704":"#F5C04D",()=>Open(AppDomain.CurrentDomain.BaseDirectory)),
          Quick("docs","Документация","Открыть справку и описание возможностей на GitHub",data.Light?"#275AA9":"#8AB4F8",()=>Open("https://github.com/SpawRon/Zapret3#readme")),
          Quick("git","Исходный код","Открыть код и выпуски программы на GitHub",data.Light?"#AC460F":"#F0883E",()=>Open("https://github.com/SpawRon/Zapret3")));
        h.Children.Add(quick);AnimateHomeIcons(h,summary,quick);
        h.Children.Add(Gap(Txt("Запуск и поведение",20),0,data.CompactCards?24:46,0,12));
        h.Children.Add(Setting("\uE7E8","Автозапуск Запрет 3","Запускать программу в трее при входе в Windows. Сетевой модуль останется выключенным.",Switch(StartsWithWindows(),ChangeStartup)));
        h.Children.Add(Setting("\uE945","Предлагать запуск DPI при открытии","Спрашивать при ручном запуске приложения. Запуск из автозагрузки не затрагивается.",Switch(data.AskToRun,v=>{data.AskToRun=v;Save();})));
        h.Children.Add(Setting("\uE921","Поведение окна и трея","При сворачивании скрывать окно в системный трей.",
            Switch(data.Tray,v=>{data.Tray=v;Save();})));
        h.Children.Add(Setting("\uE7E8","Подтверждать остановку","Спрашивать перед остановкой модуля и закрытием активного сеанса.",
            Switch(data.Ask,v=>{data.Ask=v;Save();})));
        h.Children.Add(Gap(Txt("Настройки Запрета",20),0,30,0,12));
        h.Children.Add(Setting("\uE8AB","Сменить пресет","Применить другой вариант в текущем сеансе или выбрать его перед запуском.",Btn("Быстрая смена",()=>Go("live"),false,"\uE8AB")));
        h.Children.Add(Setting("\uE713","Область действия",current.All?"Все сайты, кроме исключений и отключённых профилей.":"Только включённые профили и добавленные сайты.",
            Btn("Настроить",()=>Go("mode"),false,"\uE713")));
        h.Children.Add(Setting("\uE8FD","Подбор стратегий","Проверить несколько вариантов и сравнить результаты.",Btn("Открыть",()=>Go("scan"))));
        h.Children.Add(Setting("\uE720","Discord и голос","Проверить шлюз и связь UDP.",Btn("Открыть",()=>Go("discord"))));
        h.Children.Add(Setting("\uE9D9","Оркестратор",!orchestra?"Для активных сайтов автоматический режим выключен.":"Включён для профилей с общей стратегией.",Btn("Настроить",()=>Go("orchsettings"))));
        return h;
    }
    FrameworkElement StylePage(){
        var p=Stack(Heading("Оформление"),Txt("Настройки сохраняются на этом компьютере.",14,"sub"),Section("Интерфейс"));
        p.Children.Add(Setting("\uE793","Светлая тема","Переключить оформление всех разделов.",Switch(data.Light,v=>{data.Light=v;Save();Paint();})));
        p.Children.Add(Setting("\uE700","Компактное меню","Скрыть подписи в боковой панели.",Switch(data.Compact,v=>{data.Compact=v;Save();Paint();})));
        p.Children.Add(Setting("\uE8EF","Компактная главная","Скрыть описания быстрых действий и уменьшить отступы.",Switch(data.CompactCards,v=>{data.CompactCards=v;Save();Paint();})));
        p.Children.Add(Setting("\uE7C1","Анимации","Переходы между страницами, подсветка кнопок и движение на главной. Учитывается настройка Windows.",Switch(!data.DisableMotion,v=>{data.DisableMotion=!v;Save();Paint();})));
        p.Children.Add(Section("Акцент"));
        var colors=new[]{"Бирюза","Синий","Сиреневый","Мята"};
        var choices=new WrapPanel();
        for(int i=0;i<colors.Length;i++){
            int index=i;
            var btn=Btn(colors[i],delegate{data.Accent=index;Save();Paint();},data.Accent==i,data.Accent==i?"\uE73E":null);
            choices.Children.Add(Gap(btn,0,0,9,8));
        }
        p.Children.Add(choices);return p;
    }
    FrameworkElement HelpPage(){
        return Stack(Heading("Как пользоваться"),Txt("Сначала проверь один и тот же сайт с выключенным и включённым модулем.",14,"sub"),
          Section("Первое подключение"),
          Setting("\uE9D9","1. Запиши исходный результат","Открой BlockCheck, выбери сайты и нажми «Проверить». Запросы будут отправлены напрямую, в обход системного прокси.",Btn("BlockCheck",()=>Go("check"))),
          Setting("\uE768","2. Запусти модуль","Для начала подойдёт «Универсальный». Нажми круглую кнопку питания на главной и подтверди запрос Windows для Zapret3.Core.exe.",Btn("Управление",()=>Go("home"))),
          Setting("\uE8AB","3. Повтори проверку","Сравни две колонки. Ответ HTTPS подтверждает связь с сайтом. Отдельно открой нужное видео или звонок.",Btn("Сравнить",()=>Go("check"))),
          Section("Автоматический режим и Discord"),
          Setting("\uE9D9","Оркестратор","Выбери стратегии и число сбоев для смены. После запуска открой нужный сайт. Автоматика реагирует на реальные соединения, когда сайт наследует общий профиль.",Btn("Настроить",()=>Go("orchsettings"))),
          Setting("\uE720","Discord в браузере","Проверь API и шлюз через системный прокси и напрямую. Для голоса выбери браузер и метод, сохрани отдельный пресет, запусти модуль и заново войди в канал.",Btn("Discord и голос",()=>Go("discord"))),
          Section("Если сайт не открылся"),
          Setting("\uE9D9","Сравни стратегии","Выбери до пяти сайтов. Подбор протестирует варианты по очереди и предложит создать отдельный пресет. Для теста трафик ограничен этой программой.",Btn("Подбор",()=>Go("scan"))),
          Setting("\uECAA","Выбор программ","Укажи приложения, которые должны использовать профиль, или исключи приложения. Действует только на распознанные процессы.",Btn("Программы",()=>Go("apps"))),
          Setting("\uE8FD","Свои профили","Для своих доменов задай стратегию. Более узкие правила располагай выше общих. Исключения имеют приоритет.",Btn("Порядок",()=>Go("rules"))),
          Setting("\uE8FD","Поменяй стратегию для одного сервиса","Останови модуль. В профилях выбери строку сайта или видео, поменяй стратегию и запусти снова. Открой новую вкладку браузера.",Btn("Профили",()=>Go("profiles"))),
          Setting("\uE774","Проверь исключения","Убедись, что домен не попал в исключения и профиль включён. Для остальных сайтов включи режим «Все сайты».",Btn("Списки",()=>Go("domains"))),
          Setting("\uE968","Учти ограничения","Запрет 3 не меняет страну или внешний IP. При активном VPN и системном прокси сайт может идти по другому маршруту.",Btn("Прокси и VPN",()=>Go("proxy"))),
          Setting("\uE946","Если Windows удалила файл","Проверь комплектность и посмотри журнал антивируса. Не отключай защиту и не добавляй программу в исключения.",Btn("Файлы",()=>Go("about"))));
    }
    FrameworkElement LogsPage(){
        var p=Stack(Heading("Логи"),Txt("Здесь видны запуски, остановки, ошибки и факт ручных проверок. Журнал живёт только до закрытия окна.",14,"sub"),
          Gap(Line(Btn("Обновить",RefreshPage,false,"\uE72C"),Gap(Btn("Очистить",()=>{messages.Clear();RefreshPage();}),9)),0,18,0,18));
        if(messages.Count==0)p.Children.Add(Box(Txt("Пока нет событий.",14,"sub")));
        foreach(string log in messages)p.Children.Add(Gap(Box(Txt(log,14),12),0,0,0,4));
        return p;
    }
    string verifyNote="";
    static string VerifyFiles(string dir){
        var missing=new System.Collections.Generic.List<string>();
        var paths=new System.Collections.Generic.Dictionary<string,string>(Payload.Files);
        paths.Add("Zapret3.Core.exe",Stamp.Hash);
        foreach(var pair in paths){
            string path=System.IO.Path.Combine(dir,pair.Key=="Zapret3.Core.exe"?"":"engine",pair.Key);
            try{
                using(var input=File.OpenRead(path))using(var sha=SHA256.Create()){
                   if(BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")!=pair.Value)missing.Add(pair.Key);
                }
            }catch(Exception){missing.Add(pair.Key);}
        }
        return missing.Count==0?"Проверены модуль и 7 файлов ядра. Контрольные суммы совпадают.":"Отсутствуют или изменены файлы "+string.Join(", ",missing)+".";
    }
    FrameworkElement AboutPage(){
        return Stack(Heading("О программе"),Box(Line(Gap(Bird(82),0,0,20),Stack(Txt("Запрет 3",24,"ink",true),Txt("Версия 3.3.0  ·  Windows x64  ·  winws2 v1.0.9",14,"sub"))),20),
          Section("Компоненты и данные"),
          Setting("\uEA18","Проверка комплекта",verifyNote==""?"Сверить сетевой модуль и файлы официального ядра с SHA-256 этой сборки.":verifyNote,
             Btn("Проверить файлы",delegate{verifyNote=VerifyFiles(AppDomain.CurrentDomain.BaseDirectory);Log(verifyNote);RefreshPage();})),
          Setting("\uE8B7","Локальные настройки","Пресеты и выбор оформления. Для переноса одного пресета используй экспорт.",Btn("Открыть папку",OpenFolder)),
          Setting("\uE896","Новые версии","Открыть выпуски на GitHub. Замена файлов выполняется после закрытия приложения.",Btn("Выпуски ↗",()=>Open("https://github.com/SpawRon/Zapret3/releases"))),
          Setting("\uE943","Исходный код","Независимая оболочка. Подписки и автоматической отправки журналов нет.",Btn("GitHub ↗",()=>Open("https://github.com/SpawRon/Zapret3"))),
          Setting("\uE774","Zapret 2 от bol-van","Официальное ядро winws2, Lua и драйвер WinDivert. Только сетевой модуль запрашивает права администратора.",Btn("Ядро ↗",()=>Open("https://github.com/bol-van/zapret2/releases/tag/v1.0.9"))),
          Setting("\uE8A5","Библиотека стратегий","Совместимые варианты из открытых данных Zapret 2 GUI. Авторы и изменения перечислены в исходниках.",Btn("Источники ↗",()=>Open("https://github.com/SpawRon/Zapret3/blob/main/NOTICE.md"))),
          Setting("\uE82D","Руководство","Как сравнить результат до и после запуска и настроить профили.",Btn("Читать",()=>Go("help"))));
    }
 }
}
