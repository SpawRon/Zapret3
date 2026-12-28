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
        internal readonly string Name,Url;
        internal bool Enabled;
        internal string Off="",On="",Stamp="";
        internal Site(string name,string url,bool active=false){Name=name;Url=url;Enabled=active;}
    }
    readonly Site[] sites={
      new Site("YouTube","https://www.youtube.com/generate_204",true),
      new Site("Discord","https://discord.com/",true),
      new Site("GitHub","https://github.com/"),
      new Site("Telegram","https://web.telegram.org/"),
      new Site("Twitch","https://www.twitch.tv/"),
      new Site("Reddit","https://www.reddit.com/"),
      new Site("Instagram","https://www.instagram.com/"),
      new Site("Pornhub","https://www.pornhub.com/")};
    bool testing;string checkedAt="",probeSummary="";
    string LastCheck(){return testing?"Проверяем…":checkedAt==""?"Не проверено":probeSummary;}
    static string RequestHead(string url){
        var watch=Stopwatch.StartNew();
        try{
            var rq=(HttpWebRequest)WebRequest.Create(url);
            rq.Method="HEAD";rq.KeepAlive=false;rq.Proxy=null;rq.UserAgent="Zapret3/3.0";
            rq.AllowAutoRedirect=false;rq.UseDefaultCredentials=false;rq.PreAuthenticate=false;
            rq.Timeout=8000;rq.ReadWriteTimeout=8000;ServicePointManager.CheckCertificateRevocationList=true;
            using(var response=(HttpWebResponse)rq.GetResponse())return "HTTP "+(int)response.StatusCode+" · "+watch.ElapsedMilliseconds+" мс";
        }catch(WebException e){
            using(var response=e.Response as HttpWebResponse){if(response!=null)return "HTTP "+(int)response.StatusCode;}
            switch(e.Status){
                case WebExceptionStatus.Timeout: return "Тайм-аут";
                case WebExceptionStatus.NameResolutionFailure:return "Ошибка DNS";
                case WebExceptionStatus.TrustFailure:case WebExceptionStatus.SecureChannelFailure:return "Ошибка TLS";
                default:return "Нет ответа";
            }
        }catch(Exception){return "Сбой проверки";}
    }
    void StartChecks(){
        if(testing||preview||phase==Phase.Starting||phase==Phase.Stopping)return;
        var chosen=sites.Where(s=>s.Enabled).ToArray();
        if(chosen.Length==0){Notice("Выбери хотя бы один сайт.");return;}
        if(!Confirm("Проверить выбранные сайты?","Прямой запрос HTTPS без системного прокси покажет адрес подключения выбранным сайтам. VPN на уровне сети может действовать. Страницы и видео не загружаются.\n\n"+string.Join(", ",chosen.Select(s=>s.Name))))return;
        var start=phase;var startSession=session;
        bool on=start==Phase.Running;
        testing=true;RefreshPage();
        ServicePointManager.SecurityProtocol=SecurityProtocolType.SystemDefault;
        string[] reply=new string[chosen.Length];int left=chosen.Length;
        for(int i=0;i<chosen.Length;i++){
            int n=i;
            ThreadPool.QueueUserWorkItem(delegate{
                reply[n]=RequestHead(chosen[n].Url);
                if(Interlocked.Decrement(ref left)!=0||Dispatcher.HasShutdownStarted)return;
                Dispatcher.BeginInvoke(new Action(delegate{
                    if(shut)return;
                    testing=false;
                    if(phase!=start||startSession!=session){Notice("Сеанс изменился. Повтори проверку.");RefreshPage();return;}
                    checkedAt=DateTime.Now.ToString("HH:mm:ss");
                    for(int j=0;j<chosen.Length;j++){
                        if(on){chosen[j].On=reply[j];chosen[j].Stamp=current.Name+" · "+checkedAt;}
                        else{chosen[j].Off=reply[j];chosen[j].On=chosen[j].Stamp="";}
                    }
                    int ok=reply.Count(s=>s.StartsWith("HTTP 2",StringComparison.Ordinal));
                    probeSummary=ok+" из "+chosen.Length+" · "+checkedAt;
                    Log("BlockCheck · ответов 2xx "+probeSummary+(on?" с модулем":" без модуля"));
                    if(page=="check"||page=="home")RefreshPage();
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
        run.IsEnabled=!testing&&phase!=Phase.Stopping&&phase!=Phase.Starting&&sites.Any(s=>s.Enabled);
        var power=Btn(phase==Phase.Running?"Остановить модуль":"Запустить модуль",ToggleCore,false,"\uE7E8");
        power.IsEnabled=HasEngine()&&!testing&&!installing&&phase!=Phase.Starting&&phase!=Phase.Stopping;
        var p=Stack(Row(Heading("BlockCheck"),Line(power,Gap(run,8))),
          Txt("Сравни HTTPS до и после запуска. Проверка не открывает видео и не тестирует звонки.",14,"sub"),
          Gap(Box(Stack(Txt(phase==Phase.Running?"Сейчас заполняется колонка «С модулем»":"Проверка без модуля",15,"ink",true),
              Gap(Txt("Запросы идут без системного прокси и могут раскрыть сайтам твой IP. Отметь нужные сайты. Сначала проверь сайты без модуля, затем запусти его и повтори проверку.",13,"sub"),0,6)),16,"active"),0,18,0,15),
          Gap(CheckRow(Txt("Сайт",13,"sub",true),Txt("Без модуля",13,"sub",true),Txt("С модулем",13,"sub",true)),15,0,15,7));
        if(fault!="")p.Children.Insert(2,Gap(Txt(fault,14,"bad"),0,12));
        foreach(var site in sites){
            var select=Switch(site.Enabled,v=>{site.Enabled=v;RefreshPage();});
            select.IsEnabled=!testing;
            var first=Line(select,Gap(Txt(site.Name,14,"ink",true),3));
            first.ToolTip=site.Url;
            var active=Stack(CheckCell(site.On),site.Stamp==""?null:Gap(Txt(site.Stamp,11.5,"sub"),0,4));
            p.Children.Add(Gap(Box(CheckRow(first,CheckCell(site.Off),active),12),0,0,0,4));
        }
        var clear=Btn("Очистить результаты",delegate{foreach(var s in sites)s.Off=s.On=s.Stamp="";checkedAt=probeSummary="";RefreshPage();});
        clear.IsEnabled=!testing&&checkedAt!="";
        p.Children.Add(Gap(Row(Txt("2xx — успешный ответ. 3xx — перенаправление. 4xx или 5xx — сайт ответил ошибкой. Время включает установку соединения.",13,"sub"),Gap(clear,18)),0,15));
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
    FrameworkElement DnsPage(){
        var p=Stack(Heading("Серверы DNS"),Txt("Адреса активных адаптеров видны только в этом окне. Запросы к серверам не отправляются.",14,"sub"),
          Section("Настройки адаптеров"));
        int n=0;
        if(!preview)try{
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces().Where(t=>t.OperationalStatus==OperationalStatus.Up&&t.NetworkInterfaceType!=NetworkInterfaceType.Loopback)){
                var list=nic.GetIPProperties().DnsAddresses.Select(a=>a.ToString()).ToArray();
                p.Children.Add(Setting("\uE839",nic.Name,list.Length>0?string.Join("    ·    ",list):"DNS не указан",null));n++;
            }
        }catch(Exception){p.Children.Add(Txt("Windows не вернула список адаптеров.",14,"bad"));}
        if(n==0)p.Children.Add(Txt("Нет данных об активных сетевых адаптерах.",14,"sub"));
        p.Children.Add(Gap(Line(Btn("Обновить",RefreshPage,false,"\uE72C"),Gap(Btn("Параметры сети Windows ↗",()=>Open("ms-settings:network-status")),10)),0,20));
        return p;
    }
    FrameworkElement HostsPage(){
        var p=Stack(Heading("Проверка hosts"),Txt("Локальная проверка ищет записи для доменов из каталога. Файл Windows открывается только для чтения.",14,"sub"),
            Section("Совпадения"));
        if(!preview)try{
            string file=System.IO.Path.Combine(Environment.SystemDirectory,@"drivers\etc\hosts");
            if(new FileInfo(file).Length>2097152)throw new IOException();
            var known=Catalog.Items.SelectMany(i=>i.Hosts.Split(',')).ToArray();
            var found=new HashSet<string>();
            foreach(var line in File.ReadLines(file)){
                var words=line.Split('#')[0].Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
                IPAddress address;
                if(words.Length<2||!IPAddress.TryParse(words[0],out address))continue;
                foreach(var d in words.Skip(1)){
                    string host=d.TrimEnd('.').ToLowerInvariant();
                    if(known.Any(k=>host==k||host.EndsWith("."+k,StringComparison.Ordinal)))found.Add(host+"   →   "+address);
                }
            }
            if(found.Count==0)p.Children.Add(Box(Txt("Для доменов каталога записей не найдено.",14,"green")));
            else foreach(var row in found.OrderBy(k=>k).Take(100))p.Children.Add(Gap(Box(Txt(row)),0,0,0,5));
            if(found.Count>100)p.Children.Add(Txt("Показаны первые 100 совпадений.",13,"sub"));
        }catch(Exception){p.Children.Add(Txt("Файл недоступен или больше 2 МБ.",14,"warn"));}
        p.Children.Add(Gap(Txt("Запись в hosts может перенаправлять запросы. Проверь назначение записи, прежде чем менять её вручную.",13,"sub"),0,16));
        p.Children.Add(Gap(Btn("Проверить снова",RefreshPage,false,"\uE72C"),0,16));return p;
    }
 }
}
