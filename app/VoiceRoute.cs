using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Z3 {
 // This diagnostic deliberately tests one media hostname entered by the user.
 // It sends no account details or voice data. No redirects, no custom port or URL.
 internal static class VoiceRoute {
    internal static string Name(string input){
        string host=(input??"").Trim().ToLowerInvariant();
        if(host.EndsWith(":2053",StringComparison.Ordinal))host=host.Substring(0,host.Length-5);
        if(!host.EndsWith(".discord.media",StringComparison.Ordinal))return null;
        string label=host.Substring(0,host.Length-14);
        if(label.Length<1||label.Length>63||label[0]=='-'||label[label.Length-1]=='-'||
            label.Any(c=>!(c>='a'&&c<='z')&&!(c>='0'&&c<='9')&&c!='-'))return null;
        return host;
    }
    internal static bool Public(IPAddress ip){
        if(ip==null||IPAddress.IsLoopback(ip))return false;
        var b=ip.GetAddressBytes();
        if(ip.AddressFamily==AddressFamily.InterNetworkV6)
            return (b[0]&224)==32 && !(b[0]==32&&b[1]==1&&b[2]==13&&b[3]==184);
        if(b.Length!=4||b[0]==0||b[0]==10||b[0]==127||b[0]>=224)return false;
        if(b[0]==169&&b[1]==254||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==100&&b[1]>=64&&b[1]<=127)return false;
        if(b[0]==192&&(b[1]==168||b[1]==0)||b[0]==198&&(b[1]==18||b[1]==19))return false;
        return true;
    }
    internal static string Check(string name,AddressFamily family,CancellationToken cancel){
        string host=Name(name);
        if(host==null)return "Проверь имя сервера";
        string step="DNS";
        try{
            cancel.ThrowIfCancellationRequested();
            var dns=Dns.BeginGetHostAddresses(host,null,null);
            if(!dns.AsyncWaitHandle.WaitOne(4000))return "DNS · тайм-аут";
            var ip=Dns.EndGetHostAddresses(dns).FirstOrDefault(a=>a.AddressFamily==family && Public(a));
            if(ip==null)return "Нет доступного адреса";
            cancel.ThrowIfCancellationRequested();
            step="TCP";
            using(var tcp=new TcpClient(family))
            using(cancel.Register(()=>tcp.Close())){
                var connect=tcp.BeginConnect(ip,2053,null,null);
                if(!connect.AsyncWaitHandle.WaitOne(5000))return "TCP · тайм-аут";
                tcp.EndConnect(connect);
                step="TLS";
                using(var ssl=new SslStream(tcp.GetStream(),false)){
                    var auth=ssl.BeginAuthenticateAsClient(host,null,SslProtocols.None,true,null,null);
                    if(!auth.AsyncWaitHandle.WaitOne(6000))return "TLS · тайм-аут";
                    ssl.EndAuthenticateAsClient(auth);
                    step="WebSocket";
                    byte[] nonce=new byte[16];
                    using(var rng=System.Security.Cryptography.RandomNumberGenerator.Create())rng.GetBytes(nonce);
                    string key=Convert.ToBase64String(nonce);
                    var req=Encoding.ASCII.GetBytes("GET /?v=8 HTTP/1.1\r\nHost: "+host+":2053\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: "+key+"\r\n\r\n");
                    ssl.ReadTimeout=4500;ssl.WriteTimeout=4500;
                    ssl.Write(req,0,req.Length);
                    var data=new byte[8192];
                    int len=0;
                    var elapsed=System.Diagnostics.Stopwatch.StartNew();
                    while(len<data.Length&&elapsed.ElapsedMilliseconds<5000){
                        int n=ssl.Read(data,len,data.Length-len);
                        if(n==0)break;
                        len+=n;
                        string header=Encoding.ASCII.GetString(data,0,len);
                        int end=header.IndexOf("\r\n\r\n",StringComparison.Ordinal);
                        if(end<0)continue;
                        var lines=header.Substring(0,end).Split(new[]{"\r\n"},StringSplitOptions.None);
                        int code=Probe.Status(lines[0]);
                        if(code!=101)return "HTTP "+code;
                        var headers=new WebHeaderCollection();
                        foreach(var line in lines.Skip(1))headers.Add(line);
                        return DiscordProbe.ValidUpgrade(key,headers)?"WebSocket 101 · соединение открыто":"Сбой проверки ответа";
                    }
                    return "Нет ответа WebSocket";
                }
            }
        }catch(Exception){return cancel.IsCancellationRequested?"Отменено":step+" · нет соединения";}
    }
 }
 internal partial class Shell {
    string lastVoiceHost="",testedVoiceHost="";
    string[] routeResult={"Нет замера","Нет замера"};
    CancellationTokenSource checkingVoice;
    FrameworkElement VoiceRoutePanel(){
        bool running=checkingVoice!=null;
        var host=Field("Имя узла с окончанием .discord.media",null);
        host.Text=lastVoiceHost;host.IsReadOnly=running;
        host.TextChanged+=delegate{lastVoiceHost=host.Text;};
        var go=Btn(running?"Отменить":"Сравнить IPv4 и IPv6",delegate{
            if(checkingVoice!=null){checkingVoice.Cancel();return;}
            CheckVoiceRoutes();
        });
        go.IsEnabled=running||(!installing&&!testing&&trial==null&&discordCancel==null);
        var left=Stack(Txt("IPv4",13,"sub"),Gap(Txt(routeResult[0],14,"ink",true),0,3));
        var right=Stack(Txt("IPv6",13,"sub"),Gap(Txt(routeResult[1],14,"ink",true),0,3));
        var both=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
        both.Children.Add(left);both.Children.Add(right);
        return Gap(Box(Stack(Txt("Голосовой шлюз · порт 2053",15,"ink",true),
            Gap(Txt("Если Discord переподключается, скопируй из «Соединений» VPN только имя голосового сервера. Проверка проходит без системного HTTP-прокси. В режиме TUN используется маршрут Windows.",13,"sub"),0,6,0,10),
            Row(host,Gap(go,10)),testedVoiceHost.Length==0?null:Gap(Txt("Замер для "+testedVoiceHost,12,"sub"),0,12),Gap(both,0,13),
            Gap(Txt("Ответ 101 подтверждает открытие канала управления. Передача голоса по UDP проверяется отдельно.",12.5,"sub"),0,10)),16),0,14);
    }
    async void CheckVoiceRoutes(){
        if(preview||checkingVoice!=null||trial!=null||installing||testing||discordCancel!=null)return;
        var host=VoiceRoute.Name(lastVoiceHost);
        if(host==null){Notice("Введи имя вида узел.discord.media, без протокола и пути.");return;}
        if(!Confirm("Проверить голосовой шлюз?","По одному запросу WebSocket на "+host+":2053 через IPv4 и IPv6. Сервер увидит адрес подключения. Настройки Windows не изменятся."))return;
        using(var cancel=new CancellationTokenSource()){
            checkingVoice=cancel;testedVoiceHost=host;
            routeResult=new[]{"Проверяем…","Проверяем…"};
            EventHandler closed=delegate{cancel.Cancel();};
            Closed+=closed;
            RefreshPage();
            try{
                routeResult=await Task.WhenAll(new[]{AddressFamily.InterNetwork,AddressFamily.InterNetworkV6}
                      .Select(f=>Task.Run(()=>VoiceRoute.Check(host,f,cancel.Token))));
            }catch(Exception){routeResult=new[]{"Ошибка","Ошибка"};}
            finally{Closed-=closed;checkingVoice=null;if(!shut&&page=="discord")RefreshPage();}
        }
    }
 }
}
