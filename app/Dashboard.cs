using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Diagnostics;
using System.Security.Cryptography;

namespace Z3 {
 internal partial class Shell {
    Button Quick(string icon,string title,string hint,string color,Action action){
        var badge=Box(Glyph(icon,19,color),9,"Transparent",8);
        var tint=B(color).Clone();tint.Opacity=.13;badge.Background=tint;badge.HorizontalAlignment=HorizontalAlignment.Left;
        var col=Stack(badge,Gap(Txt(title,14,"ink",true),0,11,0,4),data.CompactCards?null:Txt(hint,12.5,"sub"));
        col.VerticalAlignment=VerticalAlignment.Top;
        var b=Tap(col,action,title);b.Padding=new Thickness(data.CompactCards?9:14);b.Margin=new Thickness(0,0,9,5);b.ToolTip=hint;
        return b;
    }
    Button SummaryTile(string icon,string label,string value,string target,string color="accent"){
        var t=Txt(value,15,"ink",true);t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;
        var p=new DockPanel();p.Children.Add(Gap(Glyph(icon,19,color),0,0,13));p.Children.Add(Stack(Txt(label,12,"sub"),Gap(t,0,3)));
        var b=Tap(p,()=>Go(target),label);b.Margin=new Thickness(0,0,10,0);b.Padding=new Thickness(15,13,12,13);b.ToolTip=label+" · "+value;
        return b;
    }
    FrameworkElement Strip(int count,params UIElement[] things) {
        var g=new UniformGrid{Columns=count,Margin=new Thickness(0,0,-10,0)};
        foreach(var item in things)g.Children.Add(item);
        if(count==4)g.SizeChanged+=delegate{
            int columns=g.ActualWidth<765?2:4;
            if(g.Columns==columns)return;
            g.Columns=columns;
            foreach(FrameworkElement child in g.Children)
                child.Margin=new Thickness(0,0,10,columns==2?7:0);
        };
        return g;
    }
    FrameworkElement RunPanel(){
        if(trial!=null)return Box(Row(Stack(Txt("Идёт подбор стратегий",17,"ink",true),Gap(Txt(trialStatus,14,"sub"),0,6)),Btn("Открыть подбор",()=>Go("scan"),true,"\uE9D9")),20,"active");
        bool on=phase==Phase.Running;
        bool wait=phase==Phase.Starting||phase==Phase.Stopping;
        string tone=wait?"warn":on?"green":"bad";
        string text=wait?Status():on?"Остановить":"Запустить";
        string headline=phase==Phase.Off?"Запрет остановлен":on?"Сетевой модуль работает":Status();
        string hint=fault!=""?fault:on?"Открой BlockCheck, чтобы проверить доступ к сайтам.":wait?"Дождись завершения сеанса.":"Нажми «Запустить» и подтверди запрос Windows.";
        var track=new Grid{Width=210,Height=78,VerticalAlignment=VerticalAlignment.Center};
        foreach(double y in new[]{30.0,47.0}){
            track.Children.Add(new Line{X1=40,X2=192,Y1=y,Y2=y,Stroke=B("sub"),Opacity=.35,StrokeThickness=1});
        }
        var bird=Bird(66);bird.HorizontalAlignment=HorizontalAlignment.Left;track.Children.Add(bird);
        var globe=Glyph("\uE774",23,"sub");globe.HorizontalAlignment=HorizontalAlignment.Right;track.Children.Add(globe);
        var disc=Box(Glyph("\uE7E8",23,"#FFFFFF"),8,on?"#178857":wait?"#91722E":"#E05154",24);
        disc.HorizontalAlignment=HorizontalAlignment.Center;disc.VerticalAlignment=VerticalAlignment.Center;
        disc.BorderBrush=B(tone);disc.BorderThickness=new Thickness(2);
        var power=Tap(disc,ToggleCore,text,"Transparent");power.Width=48;power.Height=48;
        power.Margin=new Thickness(28,0,0,0);power.ToolTip=text;power.IsEnabled=!wait&&!testing;track.Children.Add(power);
        if(!HasEngine()){headline="Ядро не установлено";hint="Выбери способ установки выше. После проверки файлов станет доступна кнопка запуска.";}
        var label=Stack(Txt(headline,17,"ink",true),Gap(Txt(hint,13,phase==Phase.Error?"bad":"sub"),0,6));
        label.VerticalAlignment=VerticalAlignment.Center;
        var go=Btn(text,ToggleCore,!on,"\uE7E8");go.IsEnabled=power.IsEnabled=!wait&&!testing&&!installing&&HasEngine();
        go.Padding=new Thickness(19,10,19,10);go.FontSize=14;
        var d=new DockPanel();d.Children.Add(Gap(track,0,0,23));
        d.Children.Add(Row(label,Gap(go,16)));
        var hero=Box(d,18);
        var first=(SolidColorBrush)B(on?(data.Light?"#D5FAEC":"#1E5043"):(data.Light?"#FFEAE5":"#523939"));
        hero.Background=new LinearGradientBrush(first.Color,((SolidColorBrush)B("card")).Color,0.0);
        return hero;
    }
    FrameworkElement HomePage(){
        var h=Stack(Heading("Управление Запрет 3"),
            Gap(Txt("Выбери пресет, запусти сетевой модуль и сравни доступ к сайтам в BlockCheck.",14,"sub"),0,0,0,17),HasEngine()?null:EnginePanel(),RunPanel());
        if(proxy)h.Children.Add(Gap(Row(Txt("В Windows включён прокси. Браузер может использовать другое подключение.",13,"warn"),Btn("Подробнее",()=>Go("proxy"))),0,9));
        h.Children.Add(Gap(Strip(4,
            SummaryTile("\uE8B7","Текущий пресет",current.Name,"presets"),
            SummaryTile("\uE8FD","Профили",current.Count+" из "+Catalog.Items.Length,"profiles"),
            SummaryTile("\uEA18","Режим DPI",current.Count==0&&!current.All&&string.IsNullOrWhiteSpace(current.Extra)&&string.IsNullOrWhiteSpace(current.Rules)&&current.Voice>0?"Голос · UDP":OrchestraApplies(current)?"Оркестратор":Catalog.Names[current.Strategy],OrchestraApplies(current)?"orchestra":"mode"),
            SummaryTile("\uE9D9","BlockCheck",LastCheck(),"check",checkedAt==""?"sub":"accent")),0,21));
        h.Children.Add(Section("Быстрые действия"));
        var quick=Strip(5,Quick("\uE82D","Как пользоваться","Короткая инструкция для первого запуска",data.Light?"#724AAA":"#CCACFF",()=>Go("help")),
          Quick("\uE9D9","Проверить сайты","Сравнить до и после запуска","green",()=>Go("check")),
          Quick("\uE8FD","Подбор стратегий","Проверить несколько вариантов","warn",()=>Go("scan")),
          Quick("\uE720","Discord и голос","Проверить шлюз и связь UDP",data.Light?"#275AA9":"#93BCFF",()=>Go("discord")),
          Quick("\uE8FD","Оркестратор","Выбор стратегии по ходу работы",data.Light?"#AC460F":"#FF9D60",()=>Go("orchestra")));
        quick.SizeChanged+=delegate{var u=(UniformGrid)quick;int c=u.ActualWidth<735?3:5;if(u.Columns!=c)u.Columns=c;};
        h.Children.Add(quick);
        h.Children.Add(Section("Запуск и поведение"));
        h.Children.Add(Setting("\uE9D9","Оркестратор",!OrchestraApplies(current)?"Для активных сайтов автоматический режим выключен.":"Включён для профилей с общей стратегией.",Btn("Настроить",()=>Go("orchsettings"))));
        h.Children.Add(Setting("\uE8AB","Сменить пресет","Применить другой вариант в текущем сеансе или выбрать его перед запуском.",Btn("Быстрая смена",()=>Go("live"),false,"\uE8AB")));
        h.Children.Add(Setting("\uE7E8","Подтверждать остановку","Спрашивать перед остановкой модуля и закрытием активного сеанса.",
            Switch(data.Ask,v=>{data.Ask=v;Save();})));
        h.Children.Add(Setting("\uE921","Сворачивать в трей","Когда выключено, свёрнутое окно остаётся на панели задач.",
            Switch(data.Tray,v=>{data.Tray=v;Save();})));
        h.Children.Add(Setting("\uE713","Область действия",current.All?"Все сайты, кроме исключений и отключённых профилей.":"Только включённые профили и добавленные сайты.",
            Btn("Настроить",()=>Go("mode"),false,"\uE713")));
        h.Children.Add(Setting("\uE7E8","Запускать окно при входе в Windows","Только значок в трее. Сетевой модуль не запускается.",Switch(StartsWithWindows(),ChangeStartup)));
        h.Children.Add(Setting("\uE768","Предложить запуск при открытии","Спрашивать при ручном запуске приложения. Запуск из автозагрузки не затрагивается.",Switch(data.AskToRun,v=>{data.AskToRun=v;Save();})));
        return h;
    }
    FrameworkElement StylePage(){
        var p=Stack(Heading("Оформление"),Txt("Настройки сохраняются на этом компьютере.",14,"sub"),Section("Интерфейс"));
        p.Children.Add(Setting("\uE793","Светлая тема","Переключить оформление всех разделов.",Switch(data.Light,v=>{data.Light=v;Save();Paint();})));
        p.Children.Add(Setting("\uE700","Компактное меню","Скрыть подписи в боковой панели.",Switch(data.Compact,v=>{data.Compact=v;Save();Paint();})));
        p.Children.Add(Setting("\uE8EF","Компактная главная","Скрыть описания быстрых действий и уменьшить отступы.",Switch(data.CompactCards,v=>{data.CompactCards=v;Save();Paint();})));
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
          Setting("\uE768","2. Запусти модуль","Для начала подойдёт «Универсальный». Нажми «Запустить» на главной и подтверди запрос Windows для Zapret3.Core.exe.",Btn("Управление",()=>Go("home"))),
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
        var p=Stack(Heading("Журнал событий"),Txt("Здесь видны запуски, остановки, ошибки и факт ручных проверок. Журнал живёт только до закрытия окна.",14,"sub"),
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
        return Stack(Heading("О программе"),Box(Line(Gap(Bird(82),0,0,20),Stack(Txt("Запрет 3",24,"ink",true),Txt("Версия 3.2.0  ·  Windows x64  ·  winws2 v1.0.9",14,"sub"))),20),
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
