using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Reflection;
using Forms=System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Запрет 3")]
[assembly: AssemblyDescription("Управление профилями Zapret 2")]
[assembly: AssemblyVersion("3.3.0.0")]
[assembly: AssemblyProduct("Запрет 3")]
namespace Z3 {
 internal partial class Shell : Window {
    readonly string configPath=Path.Combine(Library.Folder,"presets.json");
    Library data;
    Preset current {get{return data.Presets[data.Index];}}
    Phase phase=Phase.Off;
    bool Locked {get{return trial!=null||phase==Phase.Starting||phase==Phase.Running||phase==Phase.Stopping;}}
    string page="home",fault="";
    readonly Stack<string> history=new Stack<string>();
    readonly List<string> messages=new List<string>();
    readonly DispatcherTimer toastTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
    readonly DispatcherTimer pulse=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
    readonly string[][] catalog={
        new[]{"home","Управление Zapret 2","\uE7FC",""},
        new[]{"orchestra","Оркестратор","\uE8D6",""},
        new[]{"orchsites","Сайты оркестратора","\uE774",""},
        new[]{"orchsettings","Настройки оркестратора","\uE713","Настройки Запрета"},
        new[]{"discord","Discord и голос","\uE720",""},
        new[]{"presets","Мои пресеты","\uE8B7","Настройки Запрета"},
        new[]{"live","Быстрая смена","\uE8AB",""},
        new[]{"profiles","Профили пресета","\uE768",""},
        new[]{"mode","Сменить режим DPI","\uE713",""},
        new[]{"rules","Свои профили","\uE8C8",""},
        new[]{"apps","Программы","\uECAA",""},
        new[]{"domains","Списки сайтов","\uE774",""},
        new[]{"import","Перенос из TXT","\uE8B5",""},
        new[]{"dns","Настройка DNS","\uE701","Инструменты"},
        new[]{"hosts","Редактор hosts","\uE774",""},
        new[]{"proxy","Прокси и VPN","\uE968",""},
        new[]{"check","BlockCheck","\uE943","Диагностика"},
        new[]{"scan","Подбор стратегий","\uE9D9",""},
        new[]{"analysis","Анализ лога winws2","\uE721",""},
        new[]{"logs","Логи","\uE81C",""},
        new[]{"style","Оформление","\uE790","Оформление"},
        new[]{"help","Как пользоваться","\uE82D",""},
        new[]{"about","О программе","\uE946",""}};
    Forms.NotifyIcon tray;
    TextBox search;
    Button maximize;
    Grid canvas;
    ScrollViewer body;
    StackPanel menu;
    Border toast,results;
    Session session;
    bool proxy,shut;
    readonly bool preview;
    readonly BitmapImage avatar=new BitmapImage();
    internal Shell(bool preview=false) {
        this.preview=preview;
        string warning="";
        data=preview?new Library():Library.Read(configPath,out warning);
        Title="Запрет 3";Width=Math.Min(1340,SystemParameters.WorkArea.Width*.92);
        Height=Math.Min(896,SystemParameters.WorkArea.Height*.94);
        MinWidth=Math.Min(850,SystemParameters.WorkArea.Width);MinHeight=Math.Min(540,SystemParameters.WorkArea.Height);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;UseLayoutRounding=true;
        FontFamily=new FontFamily("Segoe UI");FontSize=14;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("avatar.png")){
            avatar.BeginInit();avatar.CacheOption=BitmapCacheOption.OnLoad;avatar.StreamSource=stream;avatar.EndInit();avatar.Freeze();
        }
        WindowChrome.SetWindowChrome(this,new WindowChrome {CaptionHeight=48,ResizeBorderThickness=new Thickness(5),
            GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false,CornerRadius=new CornerRadius(0)});
        if(!preview)proxy=ProxyOn();
        toastTimer.Tick+=delegate{toast.Visibility=Visibility.Collapsed;toastTimer.Stop();};
        KeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key==Key.Escape){search.Clear();results.Visibility=Visibility.Collapsed;Keyboard.ClearFocus();}
            if((Keyboard.Modifiers&ModifierKeys.Control)!=0 && (e.Key==Key.K||(e.Key==Key.F&&page!="analysis"))){search.Focus();search.SelectAll();e.Handled=true;}
            if(e.SystemKey==Key.Left && (Keyboard.Modifiers&ModifierKeys.Alt)!=0){Back();e.Handled=true;}
        };
        StateChanged+=delegate{canvas.Margin=WindowState==WindowState.Maximized?SystemParameters.WindowResizeBorderThickness:new Thickness(0);
            if(maximize!=null)((TextBlock)maximize.Content).Text=WindowState==WindowState.Maximized?"\uE923":"\uE922";
            if(WindowState==WindowState.Minimized&&data.Tray&&!preview)HideInTray();};
        Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=ScrollStyle;
        if(!preview&&AutoMode&&HasEngine())page="orchestra";
        Paint();
        if(preview)return;
        InitTray();
        Log("Открыто окно. Сетевой модуль выключен.");
        Loaded+=delegate{ if(warning.Length>0)Notice(warning); };
        Closing+=delegate(object source,System.ComponentModel.CancelEventArgs e){
            if(Locked&&data.Ask&&!Confirm("Завершить сеанс?","При закрытии окна сетевой модуль остановится. Чтобы оставить его в работе, сверни окно в трей."))e.Cancel=true;
        };
        Closed+=delegate{
            shut=true;pulse.Stop();toastTimer.Stop();
            if(trial!=null)trial.Cancel();
            if(session!=null)session.RequestStop();
            tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Dispose();
        };
    }
    void InitTray(){
        tray=new Forms.NotifyIcon{Text="Запрет 3",Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location)};
        var popup=new Forms.ContextMenuStrip();
        popup.Items.Add("Открыть Запрет 3",null,delegate{RestoreWindow();});
        var toggle=popup.Items.Add("Запустить модуль",null,delegate{RestoreWindow();ToggleCore();});
        popup.Items.Add("Оркестратор",null,delegate{RestoreWindow();Go("orchestra");});
        popup.Items.Add("Discord и голос",null,delegate{RestoreWindow();Go("discord");});
        popup.Items.Add("Сменить пресет",null,delegate{RestoreWindow();Go("live");});
        popup.Items.Add("BlockCheck",null,delegate{RestoreWindow();Go("check");});
        popup.Opening+=delegate{
            toggle.Text=phase==Phase.Running?"Остановить модуль":"Запустить модуль";
            toggle.Enabled=HasEngine()&&!testing&&!installing&&trial==null&&phase!=Phase.Starting&&phase!=Phase.Stopping;
        };
        popup.Items.Add("Завершить работу",null,delegate{RestoreWindow();Close();});
        tray.ContextMenuStrip=popup;tray.DoubleClick+=delegate{RestoreWindow();};
    }
    void HideInTray(){if(tray!=null){tray.Visible=true;Hide();}}
    void RestoreWindow(){
        Show(); if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();if(tray!=null)tray.Visible=false;
    }
    void Notice(string text){
        toast.Child=Txt(text,14,"ink",true);toast.Visibility=Visibility.Visible;toastTimer.Stop();toastTimer.Start();
    }
    void Log(string text){
        messages.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"    "+text);
        if(messages.Count>120)messages.RemoveAt(120);
    }
    void Save(){
        if(preview)return;
        try{data.Write(configPath);}
        catch(Exception){Notice("Не удалось сохранить выбор. Проверь доступ к папке данных.");Log("Ошибка записи настроек.");}
    }
    void OpenFolder(){
        if(preview)return;
        try{Directory.CreateDirectory(Library.Folder);Open(Library.Folder);}
        catch(Exception){Notice("Не удалось открыть папку данных.");}
    }
    void Open(string uri){
        if(preview)return;
        try{Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
        catch(Exception){Notice("Windows не смогла открыть ссылку или папку.");}
    }
    static bool ProxyOn(){
        try{
            using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                return key!=null&&(Convert.ToInt32(key.GetValue("ProxyEnable",0))!=0 || !string.IsNullOrWhiteSpace(key.GetValue("AutoConfigURL","")as string));
        }catch(Exception){return false;}
    }
    void Back(){if(history.Count!=0){page=history.Pop();Paint();}}
    void Go(string next){
        if(next!=page){history.Push(page);page=next;}
        Paint();
    }
    void RefreshPage(){
        if(lastMode!=AutoMode)DrawMenu();
        double pos=body.VerticalOffset;
        body.Content=BuildPage();body.ScrollToVerticalOffset(pos);
    }
    string Status(){return trial!=null?"Идёт подбор":phase==Phase.Off?"Остановлен":phase==Phase.Starting?"Запускается":phase==Phase.Running?"Работает":phase==Phase.Stopping?"Останавливается":"Ошибка запуска";}
    string StatusColor(){return trial!=null?"warn":phase==Phase.Off?"sub":phase==Phase.Running?"green":phase==Phase.Error?"bad":"warn";}
    Image Bird(double size){
        var img=new Image{Source=avatar,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
        RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);return img;
    }
    Button TopIcon(string code,string hint,Action click){
        var icon=Tap(Glyph(code,14),click,hint,"Transparent");icon.Width=41;icon.Height=34;icon.ToolTip=hint;
        icon.HorizontalContentAlignment=HorizontalAlignment.Center;WindowChrome.SetIsHitTestVisibleInChrome(icon,true);return icon;
    }
    string[][] Matches(string query){
        return catalog.Where(a=>a[1].IndexOf(query.Trim(),StringComparison.OrdinalIgnoreCase)>=0||
            a[0].IndexOf(query.Trim(),StringComparison.OrdinalIgnoreCase)>=0||
            SearchAlias(a[0],query)||
            (a[0]=="profiles"&&Catalog.Items.Any(s=>(s.Group+" "+s.Title+" "+s.Hosts).IndexOf(query.Trim(),StringComparison.OrdinalIgnoreCase)>=0))||
            (a[0]=="presets"&&data.Presets.Any(p=>p.Name.IndexOf(query.Trim(),StringComparison.OrdinalIgnoreCase)>=0))||
            (a[0]=="check"&&"проверка доступности сайтов тест диагностика".Contains(query.Trim().ToLowerInvariant()))).ToArray();
    }
    void SearchFor(string query){
        if(string.IsNullOrWhiteSpace(query)){results.Visibility=Visibility.Collapsed;return;}
        var p=Stack();
        foreach(var nav in Matches(query).Take(8)){
            var b=Tap(Line(Gap(Glyph(nav[2],16,"accent"),0,0,12),Txt(nav[1])),()=>PFind(nav[0],query),nav[1],"Transparent");
            b.Padding=new Thickness(12,9,12,9);p.Children.Add(b);
        }
        if(p.Children.Count==0)p.Children.Add(Gap(Txt("Раздел не найден",14,"sub"),12,9,12,9));
        results.Child=p;results.Visibility=Visibility.Visible;
    }
    FrameworkElement Header(){
        var back=TopIcon("\uE72B","Назад (Alt + ←)",Back);back.IsEnabled=history.Count!=0;
        var chip=Box(Line(Txt("●  ",10,StatusColor()),Txt(Status(),10.5,"ink")),0,"card",5);chip.Padding=new Thickness(9,3,9,3);chip.VerticalAlignment=VerticalAlignment.Center;
        var left=Line(back,Gap(Bird(20),4),Gap(Txt("Запрет 3 v3.3.0",13),7,0,10),chip);
        var right=Line(TopIcon("\uE896","Свернуть в трей",HideInTray),
          TopIcon("\uE921","Свернуть",()=>WindowState=WindowState.Minimized),
          maximize=TopIcon(WindowState==WindowState.Maximized?"\uE923":"\uE922","Развернуть или восстановить",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized),
          TopIcon("\uE8BB","Закрыть",Close));
        var hd=new Grid{Height=48};left.HorizontalAlignment=HorizontalAlignment.Left;right.HorizontalAlignment=HorizontalAlignment.Right;
        hd.Children.Add(left);hd.Children.Add(right);
        search=SearchField("Найти в разделах и страницах",SearchFor);
        search.ToolTip="Найти раздел, пресет или сервис  ·  Ctrl + K";
        search.VerticalAlignment=VerticalAlignment.Center;search.MaxWidth=560;search.Background=B("headerSearch");
        search.PreviewKeyDown+=delegate(object s,KeyEventArgs e){
            if(e.Key==Key.Enter && search.Text.Trim().Length>0){
                var match=Matches(search.Text).FirstOrDefault();if(match!=null)PFind(match[0],search.Text);e.Handled=true;
            }
        };
        var wrap=Gap(search,294,0,294);WindowChrome.SetIsHitTestVisibleInChrome(wrap,true);hd.Children.Add(wrap);
        return hd;
    }
    void Paint(){
        bool navigating=lastRoute!=null&&page!=lastRoute;
        double oldY=navigating&&selectionBar!=null&&selectionBar.IsVisible&&selectionBar.IsLoaded&&Window.GetWindow(selectionBar)==this
            ?selectionBar.TranslatePoint(new Point(),this).Y:-1;
        string from=lastRoute;lastRoute=page;
        toastTimer.Stop();
        Background=B("side");Foreground=B("ink");
        canvas=new Grid{Background=B("side"),Margin=WindowState==WindowState.Maximized?SystemParameters.WindowResizeBorderThickness:new Thickness(0)};
        canvas.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        canvas.RowDefinitions.Add(new RowDefinition());
        var main=new Grid();main.ColumnDefinitions.Add(new ColumnDefinition{Width=data.Compact?new GridLength(49):new GridLength(19.5,GridUnitType.Star),MinWidth=data.Compact?49:215,MaxWidth=323});main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(80.5,GridUnitType.Star)});
        menu=new StackPanel();DrawMenu();
        var side=new MenuScroll{Content=menu,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
        main.Children.Add(side);
        body=new MenuScroll{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
        var frame=Box(body,0,"bg",0);frame.CornerRadius=new CornerRadius(9,0,0,0);Grid.SetColumn(frame,1);main.Children.Add(frame);
        Grid.SetRow(main,1);canvas.Children.Add(main);
        toast=Box(null,14,"raised");toast.BorderBrush=B("accent");toast.BorderThickness=new Thickness(1);
        toast.Visibility=Visibility.Collapsed;toast.HorizontalAlignment=HorizontalAlignment.Center;toast.VerticalAlignment=VerticalAlignment.Bottom;
        toast.MaxWidth=565;toast.Margin=new Thickness(14,14,14,25);Grid.SetRow(toast,1);canvas.Children.Add(toast);
        results=Box(null,5,"card");results.BorderThickness=new Thickness(1);results.BorderBrush=B("line");
        results.Visibility=Visibility.Collapsed;results.VerticalAlignment=VerticalAlignment.Top;results.Width=460;
        Grid.SetRow(results,1);canvas.Children.Add(results);
        canvas.Children.Add(Header());
        canvas.PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs e){if(!results.IsMouseOver&&!search.IsMouseOver)results.Visibility=Visibility.Collapsed;};
        Content=canvas;
        body.Content=BuildPage();
        if(navigating)AnimateNavigation(from,oldY);
    }
    FrameworkElement BuildPage(){
        FrameworkElement content;
        switch(page){
          case "live":content=LiveSelectPage();break;
          case "orchestra":content=OrchestraPage();break;
          case "orchsites":content=OrchestraSitesPage();break;
          case "orchsettings":content=OrchestraSettingsPage();break;
          case "discord":content=DiscordPage();break;
          case "presets":content=PresetsPage();break;
          case "profiles":content=ProfilesPage();break;
          case "strategy":content=StrategyPage();break;
          case "mode":content=LaunchMethods();break;
          case "domains":content=DomainsPage();break;
          case "import":content=TextImportPage();break;
          case "scan":content=ScanPage();break;
          case "analysis":content=NetworkLogPage();break;
          case "rules":content=RulesPage();break;
          case "apps":content=AppsPage();break;
          case "check":content=CheckPage();break;
          case "proxy":content=ProxyPage();break;
          case "dns":content=NetworkDnsPage();break;
          case "hosts":content=NetworkHostsPage();break;
          case "logs":content=LogsPage();break;
          case "style":content=StylePage();break;
          case "about":content=AboutPage();break;
          case "help":content=HelpPage();break;
          default:content=HomePage();break;
        }
        return new Border{Child=content,Padding=new Thickness(32,28,30,35)};
    }
    void UpdatePhase(Phase next,string detail){
        if(shut||phase==Phase.Stopping&&next==Phase.Running)return;
        phase=next;fault=detail??"";
        if(requestedPreset>=0 && next==Phase.Running){
            data.Index=requestedPreset;PResetSearch();Save();Log("Пресет изменён в текущем сеансе.");
        }
        if(next!=Phase.Starting)requestedPreset=-1;
        if(!Locked)session=null;
        if(!preview)proxy=ProxyOn();
        if(tray!=null)tray.Text="Запрет 3 · "+Status();
        if(next==Phase.Running)ResetVoice();
        OrchestraState(next);
        Log(Status()+(fault==""?"":" · "+fault));Paint();
        if(page!="home"&&page!="check")Notice("Запрет 3 · "+Status()+"  "+fault);
    }
    void ToggleCore(){
        if(preview||trial!=null||phase==Phase.Starting||phase==Phase.Stopping||testing)return;
        if(phase==Phase.Running){
            if(data.Ask&&!Confirm("Остановить Запрет 3?","Сеанс закончится. Пресеты и результаты проверок останутся в окне."))return;
            UpdatePhase(Phase.Stopping,"");session.RequestStop();return;
        }
        var invalid=Profiles.Validate(current);
        if(invalid!=null){Notice(invalid);return;}
        try{
            UpdatePhase(Phase.Starting,"Подтверди запуск сетевого модуля в окне Windows.");
            session=new Session(current.Copy(),delegate(Phase state,string text){
                if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(()=>UpdatePhase(state,text)));
            });
            AttachMetrics(session);
            var thread=new Thread(session.Run){IsBackground=true,Name="Zapret 3 session"};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();
        }catch(Exception){UpdatePhase(Phase.Error,"Не удалось открыть сеанс. Проверь комплектность файлов в разделе «О программе».");}
    }
    [STAThread] static int Main(string[] args){
        bool own;
        using(var instance=new Mutex(true,@"Local\Zapret3.Main",out own))
        using(var activate=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Zapret3.Activate")){
            if(!own){activate.Set();return 0;}
            try{
                var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                var w=new Shell();app.MainWindow=w;
                bool toTray=args.Length==1&&args[0]=="--tray";
                w.Loaded+=delegate{if(toTray)w.HideInTray();else w.Dispatcher.BeginInvoke(new Action(w.OfferStart));};
                w.pulse.Tick+=delegate{
                    if(activate.WaitOne(0))w.RestoreWindow();
                    if(w.proxy!=ProxyOn()){w.proxy=ProxyOn();if(w.page=="home"||w.page=="proxy")w.RefreshPage();}
                };
                w.pulse.Start();return app.Run(w);
            }catch(Exception ex){
                MessageBox.Show("Не удалось открыть Запрет 3. "+ex.GetBaseException().Message,"Запрет 3",MessageBoxButton.OK,MessageBoxImage.Error);return 1;
            }
        }
    }
 }
}
