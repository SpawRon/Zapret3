using System;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Z3 {
 internal partial class Shell {
    sealed class Site {
        internal readonly Probe Target;
        internal string Name { get {return Target.Name;} }
        internal string Url { get {return Target.Url;} }
        internal bool Enabled;
        internal string Off="",On="",Stamp="",OffTime="",OnTime="";
        internal Site(Probe target,bool active){Target=target;Enabled=active;}
    }
    readonly Site[] sites=Probe.Targets.Select((p,i)=>new Site(p,i<2)).ToArray();
    readonly List<string> checkHistory=new List<string>();
    bool testing;string checkedAt="",probeSummary="";
    string LastCheck(){return testing?"Проверяем…":checkedAt==""?"Не проверено":probeSummary;}
    void StartChecks(){
        if(trial!=null||testing||preview||phase==Phase.Starting||phase==Phase.Stopping)return;
        var chosen=sites.Where(s=>s.Enabled).ToArray();
        if(chosen.Length==0){Notice("Выбери хотя бы один сайт.");return;}
        if(!Confirm("Проверить выбранные сайты?","Прямой запрос HTTPS без системного прокси покажет адрес подключения выбранным сайтам. VPN на уровне сети может действовать. Страницы и видео не загружаются.\n\n"+string.Join(", ",chosen.Select(s=>s.Name))))return;
        var start=phase;var startSession=session;
        bool on=start==Phase.Running;
        testing=true;RefreshPage();
        ServicePointManager.SecurityProtocol=SecurityProtocolType.SystemDefault;
        var reply=new Probe.Result[chosen.Length];int left=chosen.Length;
        for(int i=0;i<chosen.Length;i++){
            int n=i;
            ThreadPool.QueueUserWorkItem(delegate{
                reply[n]=chosen[n].Target.Run(CancellationToken.None);
                if(Interlocked.Decrement(ref left)!=0||Dispatcher.HasShutdownStarted)return;
                Dispatcher.BeginInvoke(new Action(delegate{
                    if(shut)return;
                    testing=false;
                    if(phase!=start||startSession!=session){Notice("Сеанс изменился. Повтори проверку.");RefreshPage();return;}
                    checkedAt=DateTime.Now.ToString("HH:mm:ss");
                    for(int j=0;j<chosen.Length;j++){
                        if(on){chosen[j].On=reply[j].Summary;chosen[j].OnTime=reply[j].Timing;chosen[j].Stamp=current.Name+" · "+checkedAt;}
                        else{chosen[j].Off=reply[j].Summary;chosen[j].OffTime=reply[j].Timing;chosen[j].On=chosen[j].Stamp=chosen[j].OnTime="";}
                    }
                    int ok=reply.Count(s=>s.Success);
                    checkHistory.Insert(0,checkedAt+" · "+(on?current.Name:"Без модуля")+"\n"+string.Join("\n",chosen.Select((t,k)=>t.Name+"   "+reply[k].Summary+"    "+reply[k].Timing)));
                    if(checkHistory.Count>10)checkHistory.RemoveAt(10);
                    probeSummary=ok+" из "+chosen.Length+" · "+checkedAt;
                    Log("BlockCheck · ответов 2xx "+probeSummary+(on?" с модулем":" без модуля"));
                    if(page=="check"||page=="home"||page=="discord"||page.StartsWith("orch",StringComparison.Ordinal))RefreshPage();
                    else Notice("BlockCheck завершён. Открой раздел для сравнения.");
                }));
            });
        }
    }
    TextBlock CheckCell(string result){
        return Txt(result.Length==0?"—":result,13.5,result==""?"sub":result.StartsWith("HTTP 2")?"green":result.StartsWith("HTTP")?"warn":"bad",result!="");
    }
    Grid CheckRow(UIElement a,UIElement b,UIElement c){
        var g=new Grid();
        foreach(var el in new[]{a,b,c}){
            g.ColumnDefinitions.Add(new ColumnDefinition());Grid.SetColumn(el,g.Children.Count);g.Children.Add(el);
        }
        return g;
    }
    FrameworkElement CheckPage(){
        var run=Btn(testing?"Проверка…":"Проверить выбранные",StartChecks,true,"\uE9D9");
        run.IsEnabled=trial==null&&!testing&&phase!=Phase.Stopping&&phase!=Phase.Starting&&sites.Any(s=>s.Enabled);
        var power=Btn(phase==Phase.Running?"Остановить модуль":"Запустить модуль",ToggleCore,false,"\uE7E8");
        power.IsEnabled=trial==null&&HasEngine()&&!testing&&!installing&&phase!=Phase.Starting&&phase!=Phase.Stopping;
        var p=Stack(Row(Heading("BlockCheck"),Line(power,Gap(run,8))),
          Txt("Сравни HTTPS до и после запуска. Проверка не открывает видео и не тестирует звонки.",14,"sub"),
          Gap(Box(Stack(Txt(phase==Phase.Running?"Сейчас заполняется колонка «С модулем»":"Проверка без модуля",15,"ink",true),
              Gap(Txt("Запросы идут без системного прокси и могут раскрыть сайтам твой IP. Отметь нужные сайты. Сначала проверь сайты без модуля, затем запусти его и повтори проверку.",13,"sub"),0,6)),16,"active"),0,18,0,15),
          Gap(CheckRow(Txt("Сайт",13,"sub",true),Txt("Без модуля",13,"sub",true),Txt("С модулем",13,"sub",true)),15,0,15,7));
        p.Children.Insert(2,Gap(new WrapPanel{Children={Gap(Btn("Подбор стратегий",()=>Go("scan"),false,"\uE9D9"),0,0,8,4),Btn("Discord и голос",()=>Go("discord"),false,"\uE720")}},0,12));
        if(phase==Phase.Running && !string.IsNullOrEmpty(current.Apps)){
            bool listed=Profiles.NormalizeApps(current.Apps).Split(',').Contains("zapret3.exe");
            if(listed!=current.OnlyApps)p.Children.Insert(2,Gap(Txt("Запрет 3 исключён фильтром программ. Эти замеры пройдут без обработки, даже если модуль запущен.",13,"warn"),0,12));
        }
        if(fault!="")p.Children.Insert(2,Gap(Txt(fault,14,"bad"),0,12));
        foreach(var site in sites){
            var select=Switch(site.Enabled,v=>{site.Enabled=v;RefreshPage();});
            select.IsEnabled=!testing;
            var first=Line(select,Gap(Txt(site.Name,14,"ink",true),3));
            first.ToolTip=site.Url;
            var active=Stack(CheckCell(site.On),site.OnTime==""?null:Gap(Txt(site.OnTime,11.5,"sub"),0,3),site.Stamp==""?null:Gap(Txt(site.Stamp,11.5,"sub"),0,4));
            p.Children.Add(Gap(Box(CheckRow(first,Stack(CheckCell(site.Off),site.OffTime==""?null:Gap(Txt(site.OffTime,11.5,"sub"),0,3)),active),12),0,0,0,4));
        }
        p.Children.Add(Setting("\uE720","Discord в браузере","Сравнить API и WebSocket через системный прокси и напрямую. Проверить подключение голосового канала отдельно.",Btn("Discord и голос",()=>Go("discord"))));
        var clear=Btn("Очистить результаты",delegate{foreach(var s in sites)s.Off=s.On=s.Stamp=s.OnTime=s.OffTime="";checkHistory.Clear();checkedAt=probeSummary="";RefreshPage();});
        clear.IsEnabled=!testing&&checkedAt!="";
        p.Children.Add(Gap(Row(Txt("2xx — успешный ответ. 3xx — перенаправление. 4xx или 5xx — сайт ответил ошибкой. Время включает установку соединения.",13,"sub"),Gap(clear,18)),0,15));
        if(checkHistory.Count>0){
            p.Children.Add(Section("Последние проверки в этом окне"));
            foreach(var text in checkHistory)p.Children.Add(Gap(Box(Txt(text,13)),0,0,0,6));
        }
        p.Children.Add(Gap(Btn("К управлению",()=>Go("home"),false,"\uE72B"),0,19));
        return p;
    }
    FrameworkElement ProxyPage(){
        var p=Stack(Heading("Прокси и VPN"),Txt("Проверка на этом компьютере. Подключения и системные параметры остаются без изменений.",14,"sub"),
            Section("Системный прокси"),Setting("\uE968",proxy?"Обнаружена настройка прокси":"Явный прокси не обнаружен",
            "BlockCheck пропускает системный прокси. Сетевой туннель, PAC или настройки браузера могут изменить маршрут.",
            Btn("Параметры Windows ↗",()=>Open("ms-settings:network-proxy"))),Section("Приложения"));
        foreach(var item in new[]{"PrivateLink","link-core","karing","winws","winws2","goodbyedpi"}){
            string status="Не запущен";try{
                var all=preview?new Process[0]:Process.GetProcessesByName(item);
                if(all.Length>0)status="Запущен";foreach(var one in all)one.Dispose();
            }catch(Exception){status="Недоступно";}
            p.Children.Add(Setting("\uECAA",item+".exe",item=="winws2"&&phase==Phase.Running?"Текущий сеанс использует winws2.":"По наличию процесса нельзя определить маршрут трафика.",Txt(status,13,status=="Запущен"?"green":"sub")));
        }
        p.Children.Add(Gap(Btn("Обновить",RefreshPage,false,"\uE72C"),0,14));return p;
    }
 }
}
