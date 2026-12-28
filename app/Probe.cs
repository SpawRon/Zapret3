using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;

[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
namespace Z3 {
 // Local HTTPS observations, never a diagnosis of why a provider returned an error.
 // Every request opens a fresh direct connection. Do not follow redirects or send credentials.
 internal sealed class Probe {
    public readonly string Name,Url;
    public readonly int Profile;
    private Probe(string name,string url,int profile){Name=name;Url=url;Profile=profile;}
    internal static readonly Probe[] Targets={
        new Probe("YouTube","https://www.youtube.com/generate_204",1),
        new Probe("Discord","https://discord.com/",3),
        new Probe("GitHub","https://github.com/",6),
        new Probe("Telegram","https://web.telegram.org/",8),
        new Probe("Twitch","https://www.twitch.tv/",15),
        new Probe("Reddit","https://www.reddit.com/",14),
        new Probe("Instagram","https://www.instagram.com/",12),
        new Probe("Pornhub","https://www.pornhub.com/",24),
        new Probe("Steam","https://store.steampowered.com/",18),
        new Probe("Spotify","https://open.spotify.com/",23),
        new Probe("Vimeo","https://vimeo.com/",17),
        new Probe("WhatsApp","https://web.whatsapp.com/",9),
        new Probe("Signal","https://signal.org/",10)
    };
    public sealed class Result {
        public long Dns=-1,Tcp=-1,Tls=-1,Total=-1;
        public int Code;
        public string Error="";
        public bool Success {get{return Code>=200&&Code<=299;}}
        public string Summary {get{return Code==0?Error:"HTTP "+Code+" · "+Total+" мс";}}
        public string Timing {
            get{return "DNS "+Time(Dns)+"   TCP "+Time(Tcp)+"   TLS "+Time(Tls);}
        }
        static string Time(long ms){return ms<0?"—":ms.ToString()+" мс";}
    }
    static void Wait(IAsyncResult op,Stopwatch watch,int end,CancellationToken cancel){
        {
            int remaining=(int)Math.Max(0,end-watch.ElapsedMilliseconds);
            int which=WaitHandle.WaitAny(new WaitHandle[]{op.AsyncWaitHandle,cancel.WaitHandle},remaining);
            if(which==1)throw new OperationCanceledException();
            if(which==WaitHandle.WaitTimeout)throw new TimeoutException();
        }
    }
    internal static int Status(string line){
        int code;
        var fields=line.Split(' ');
        if(fields.Length<2||!fields[0].StartsWith("HTTP/1.",StringComparison.Ordinal)||
           !int.TryParse(fields[1],NumberStyles.None,CultureInfo.InvariantCulture,out code)||code<100||code>599)
           throw new InvalidDataException();
        return code;
    }
    internal Result Run(CancellationToken cancel){
        if(!Targets.Contains(this))throw new InvalidOperationException();
        var url=new Uri(Url);
        string stage="DNS";var result=new Result();var sw=Stopwatch.StartNew();
        try{
            cancel.ThrowIfCancellationRequested();
            var dns=Dns.BeginGetHostAddresses(url.Host,null,null);
            Wait(dns,sw,4200,cancel);
            var ips=Dns.EndGetHostAddresses(dns);
            result.Dns=sw.ElapsedMilliseconds;
            if(ips.Length==0)throw new IOException();
            stage="TCP";
            bool dual=Socket.OSSupportsIPv6&&ips.Any(a=>a.AddressFamily==AddressFamily.InterNetworkV6);
            if(!dual)ips=ips.Where(a=>a.AddressFamily==AddressFamily.InterNetwork).ToArray();
            if(ips.Length==0)throw new IOException();
            using(var tcp=new TcpClient(dual?AddressFamily.InterNetworkV6:AddressFamily.InterNetwork)){
                if(dual)tcp.Client.DualMode=true;
                var connect=tcp.BeginConnect(ips,443,null,null);
                Wait(connect,sw,6200,cancel);
                tcp.EndConnect(connect);
                result.Tcp=sw.ElapsedMilliseconds-result.Dns;
                stage="TLS";
                using(var ssl=new SslStream(tcp.GetStream(),false)){
                    var handshake=ssl.BeginAuthenticateAsClient(url.Host,null,SslProtocols.None,true,null,null);
                    Wait(handshake,sw,8500,cancel);
                    ssl.EndAuthenticateAsClient(handshake);
                    result.Tls=sw.ElapsedMilliseconds-result.Dns-result.Tcp;
                    stage="HTTP";
                    var bytes=Encoding.ASCII.GetBytes("HEAD "+url.PathAndQuery+" HTTP/1.1\r\nHost: "+url.Host+
                        "\r\nUser-Agent: Zapret3/3.2\r\nConnection: close\r\n\r\n");
                    var sent=ssl.BeginWrite(bytes,0,bytes.Length,null,null);
                    Wait(sent,sw,10500,cancel);ssl.EndWrite(sent);
                    var reply=new byte[512];int length=0;
                    while(length<reply.Length){
                        var read=ssl.BeginRead(reply,length,reply.Length-length,null,null);
                        Wait(read,sw,11000,cancel);
                        int n=ssl.EndRead(read);
                        if(n==0)break;
                        length+=n;
                        int eol=Array.IndexOf(reply,(byte)10,0,length);
                        if(eol<0)continue;
                        result.Code=Status(Encoding.ASCII.GetString(reply,0,eol).TrimEnd());
                        break;
                    }
                    if(result.Code==0)throw new InvalidDataException();
                }
            }
        }catch(OperationCanceledException){result.Error="Отменено";}
         catch(TimeoutException){result.Error=stage+" · тайм-аут";}
         catch(AuthenticationException){result.Error="Ошибка TLS";}
         catch(Exception){result.Error="Ошибка "+stage;}
        result.Total=sw.ElapsedMilliseconds;
        return result;
    }
 }
}
