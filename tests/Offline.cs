using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;

namespace Z3 {
 internal partial class Shell {
    internal void RenderAudit(string folder,Action<bool,string> check){
       var handle=new WindowInteropHelper(this).EnsureHandle();
       check(handle!=IntPtr.Zero,"hidden window");
       foreach(string size in new[]{"normal","compact","light","wide"}){
         data.Light=size=="light";
         int w=size=="compact"?880:size=="wide"?1655:1360,h=size=="compact"?660:size=="wide"?1135:900;
         foreach(var key in catalog.Select(nav=>nav[0]).Concat(new[]{"strategy","first"})){
            if(size=="wide"&&!new[]{"home","presets","profiles","strategy"}.Contains(key))continue;
            previewMissing=key=="first";Go(previewMissing?"home":key);
            canvas.Measure(new Size(w,h));canvas.Arrange(new Rect(0,0,w,h));canvas.UpdateLayout();
            check(body.ExtentWidth<=body.ViewportWidth+2,key+" width "+body.ExtentWidth+" "+body.ViewportWidth);
            check(body.ExtentHeight>0,key+" content");
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            bmp.Render(canvas);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
            using(var output=File.Create(System.IO.Path.Combine(folder,size+"-"+key+".png")))enc.Save(output);
            bmp.Clear();
         }
       }
       data.Light=false;previewMissing=false;Go("home");
       check(!Locked&&!testing&&!installing,"no startup actions");
       check(VisibleRoutes().SequenceEqual(new[]{"home","presets","profiles","mode","dns","hosts","proxy","check","analysis","style","logs","about"}),"default navigation order");
       check(!VisibleRoutes().Contains("orchestra")&&Matches("Оркестратор").Any(n=>n[0]=="orchestra"),"conditional search");
       check(Matches("журнал").Any(n=>n[0]=="logs")&&Matches("Discord и голос").Any(n=>n[0]=="discord"),"renamed routes searchable");
       string originalPool=current.Orchestra;
       Go("mode");PickMethod(true);
       check(page=="orchestra"&&AutoMode&&VisibleRoutes().Take(3).SequenceEqual(orchestraMenu)&&phase==Phase.Off,"orchestra method, no startup");
       string autoPool=current.Orchestra;
       Go("check");check(VisibleRoutes().Contains("orchsites")&&!VisibleRoutes().Contains("profiles"),"method retained on tools");
       Go("mode");PickMethod(false);
       check(page=="home"&&current.Orchestra==originalPool&&phase==Phase.Off,"manual method");
       PickMethod(true);check(current.Orchestra==autoPool,"pool retained on toggle");
       PickMethod(false);
       check(!MotionAllowed(),"static preview");
       var slide=new TranslateTransform();
       EaseTo(slide,TranslateTransform.YProperty,12,0,180,false);
       check(slide.HasAnimatedProperties,"page transition created");
       EaseTo(slide,TranslateTransform.YProperty,-40,0,180,true);
       check(slide.HasAnimatedProperties,"replace running transition");
       slide.BeginAnimation(TranslateTransform.YProperty,null);
       data.DisableMotion=true;Go("style");check(!MotionAllowed(),"reduced motion");data.DisableMotion=false;
       Go("home");
       search.Text="YouTube";check(results.Visibility==Visibility.Visible,"search");
       PFind("profiles","YouTube");check(page=="profiles"&&pQuery=="YouTube","handoff");
       PFind("presets","Мои пресеты");check(page=="presets"&&pPresetQuery=="","handoff reset");
       UpdatePhase(Phase.Running,"");check(Locked,"running");
       PickMethod(true);check(!AutoMode&&page=="presets","block live switch via settings");
       var before=current.Map;PChange(p=>p.Set(0,'-'));check(current.Map==before,"no changes during a session");
       UpdatePhase(Phase.Error,"Отменено");check(!Locked,"unlocked after error");
       UpdatePhase(Phase.Off,"");PChange(p=>p.Set(0,'2'));check(current.Map[0]=='2',"change");
       Go("scan");
       rounds.Add(new Trial.Round(0,new[]{new Probe.Result{Code=204,Total=300},new Probe.Result{Error="TLS"}}));
       rounds.Add(new Trial.Round(27,new[]{new Probe.Result{Code=204,Total=180},new Probe.Result{Error="TLS"}}));
       trialTargets=Probe.Targets.Take(2).ToArray();
       var created=TrialPreset();check(created.Count==1&&created.Map[1]==Catalog.Encode(27)&&!created.Quic&&!created.All&&created.Http==3,"winner selection");
       check(Profiles.Validate(created)==null,"valid selected result");
       check(ScanChoices().Length==6,"fast scan");
       trialMode=1;check(ScanChoices().Length==12,"long scan");
       var original=data.Index;requestedPreset=1;UpdatePhase(Phase.Error,"error");
       check(data.Index==original&&requestedPreset==-1,"reject change on error");
       requestedPreset=1;UpdatePhase(Phase.Running,"");
       check(data.Index==1&&requestedPreset==-1,"commit only on ready");
       UpdatePhase(Phase.Off,"");
       Close();
    }
 }
 internal static class Offline {
    static int count;
    static void Check(bool success,string label){
        if(!success)throw new Exception(label);count++;
    }
    static void Reject(Action action,string label){
        bool failed=false;try{action();}catch(Exception){failed=true;}Check(failed,label);
    }
    [STAThread] static int Main(){
       try{
         string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"checks");
         Directory.CreateDirectory(dir);
         var db=new Library();
         Check(db.Presets.Count==33,"preset count");
         Check(Catalog.Names.Length==48&&Catalog.HttpNames.Length==16&&Catalog.UdpNames.Length==6&&Catalog.VoiceNames.Length==4,"catalog sizes");
         Check(db.Valid(),"library");
         foreach(var p in db.Presets){
            var result=PresetFile.Parse(PresetFile.Serialize(p));
            Check(result.Name==p.Name&&result.Map==p.Map,"json");
            Check(Profiles.Build(p)==Profiles.Build(result),"same command");
            using(var ipc=MemoryMappedFile.CreateNew(null,SessionPacket.Capacity)){
                SessionPacket.Write(ipc,p);
                Check(Profiles.Build(p)==Profiles.Build(SessionPacket.Read(ipc)),"IPC");
            }
         }
         for(int s=0;s<Catalog.Names.Length;s++)foreach(bool all in new[]{true,false})foreach(bool q in new[]{true,false}){
            var p=new Preset("Profile",all,q,s){Extra="news.example.com",Exclude="ignore.example.com"};
            p.Set(0,'-');p.Set(1,Catalog.Encode((s+1)%Catalog.Names.Length));
            var arg=Profiles.Build(p);
            Check(arg.Contains("link-core.exe")&&arg.Contains("karing.exe")&&arg.Contains("--filter-app-status=unknown"),"VPN");
            Check(arg.Contains("--wf-udp-out=443")==q,"UDP");
            Check(arg.IndexOf("ignore.example.com",StringComparison.Ordinal)<arg.IndexOf("--filter-tcp=",StringComparison.Ordinal),"exclude first");
            Check(arg.Contains("googlevideo.com")&&arg.Contains("youtube.com"),"services");
         }
         Check(Profiles.Normalize("Example.org, EXAMPLE.ORG \nabc.example.org")=="example.org,abc.example.org","canonical");
         foreach(string bad in new[]{"--new","a.b --lua-init=x","https://example.com","test.com:443","*.com","192.168.1.1","file:///tmp/x","@file","domain/xy"}){
            Reject(()=>Profiles.Normalize(bad),"invalid domain");
         }
         Reject(()=>PresetFile.Parse(Encoding.UTF8.GetBytes("{\"Name\":\"Hi\",\"cmd\":\"x\"}")),"unknown JSON");
         Reject(()=>PresetFile.Parse(new byte[40000]),"size limit");
         Check(Probe.Status("HTTP/1.1 204 No Content")==204,"HTTP");
         Reject(()=>Probe.Status("content"),"bad HTTP");
         foreach(var site in Probe.Targets){
            var focused=Trial.Plan(new[]{site},0);
            Check(focused.OnlyApps&&focused.Apps=="Zapret3.exe"&&!focused.Quic&&!focused.All&&focused.Count==1,"trial scope");
            Check(Catalog.Items[site.Profile].Hosts.Split(',').Any(host=>new Uri(site.Url).Host==host||new Uri(site.Url).Host.EndsWith("."+host)),"trial domain");
            Check(Profiles.Validate(focused)==null,"trial valid");
         }
         var observations=new[]{
           new Trial.Round(-1,new[]{new Probe.Result{Code=200,Total=1}}),
           new Trial.Round(2,new[]{new Probe.Result{Code=403,Total=2}}),
           new Trial.Round(12,new[]{new Probe.Result{Code=204,Total=40}}),
           new Trial.Round(3,new[]{new Probe.Result{Code=200,Total=19}})};
         Check(Trial.Winner(observations,0)==3,"ignore baseline and failures");
         Check(Trial.Winner(observations.Take(2),0)==-1,"no winner");
         string legacy=Path.Combine(dir,"3.0.json");
         File.WriteAllText(legacy,"{\"Index\":0,\"Presets\":[{\"All\":true,\"Extra\":\"\",\"Exclude\":\"\",\"Name\":\"Existing\",\"Map\":\""+new string('x',25)+"\",\"Quic\":true,\"Strategy\":6}],\"Favorites\":[3],\"Working\":[0]}");
         string message;
         var migrated=Library.Read(legacy,out message);
         Check(message==""&&migrated.Presets.Count==19&&migrated.Presets[0].Name=="Existing"&&migrated.Presets[0].Strategy==6,"3.0 migration");
         Check(migrated.Working.Contains(0)&&migrated.Favorites.Contains(3)&&migrated.Pinned.Count==0,"3.0 flags");
         migrated.Write(legacy);
         Check(Library.Read(legacy,out message).Presets.Count==19,"migration once");
         Check(VoiceRoute.Name("bridge.discord.media:2053")=="bridge.discord.media","voice server");
         foreach(string bad in new[]{"localhost","127.0.0.1","discord.media","bad.discord.media:80","evil.discord.media/inject","a.b.discord.media","@discord.media","x.discord.media.evil","a\\b.discord.media"})
             Check(VoiceRoute.Name(bad)==null,"reject untrusted voice host");
         Check(!VoiceRoute.Public(System.Net.IPAddress.Loopback)&&!VoiceRoute.Public(System.Net.IPAddress.IPv6Loopback),"loopback");
         int kind,group,id;
         Check(Metrics.Parse("Z3|2|3|2",new[]{0,27},out kind,out group,out id)&&kind==2&&group==3&&id==27,"native switching");
         Check(!Metrics.Parse("Z3|3|3|14",new[]{0,27},out kind,out group,out id),"reject bad event");
         Check(Metrics.Parse("Z3|4|-1|0",new int[0],out kind,out group,out id),"STUN starts");
         var v31=new Library{Edition=31,Presets=Library.Defaults().Take(27).ToList(),Index=2,Pinned=new List<int>{2,4}};
         v31.Presets[2].Name="Retain choice";
         string file31=Path.Combine(dir,"v31.json");v31.Write(file31);
         var v32=Library.Read(file31,out message);
         Check(v32.Index==2&&v32.Presets.Count==33&&v32.Pinned.Contains(4)&&v32.Presets[2].Name=="Retain choice","preserve 3.1");
         string setting=Path.Combine(dir,"reduced.json");
         var reduced=new Library{DisableMotion=true};reduced.Write(setting);
         string diagnostic;
         Check(Library.Read(setting,out diagnostic).DisableMotion&&diagnostic=="","motion preference roundtrip");
         string cfg=Path.Combine(dir,"settings.json");db.Write(cfg);db.Index=1;db.Write(cfg);
         string msg;Check(Library.Read(cfg,out msg).Index==1,"saved");
         File.WriteAllText(cfg,"{");Check(Library.Read(cfg,out msg).Index==0&&msg!="","backup");
         Reject(()=>Engine.Install(new MemoryStream(new byte[500]),dir),"bad archive rejected");
         string zip=Environment.GetEnvironmentVariable("Z3_TEST_ARCHIVE");
         if(!string.IsNullOrEmpty(zip)){
            using(var stream=File.OpenRead(zip))Engine.Install(stream,dir);
            Check(Session.CheckEngine(dir)==null,"offline preflight");
            var sample=Path.Combine(dir,"sample-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(sample,"engine"));
            Check(Session.CheckEngine(sample)!=null,"reject missing core before elevation");
            var changed=Path.Combine(sample,"engine",Payload.Files.Keys.First());
            File.WriteAllText(changed,"test");
            Check(Session.CheckEngine(sample).Contains("сумма"),"reject altered core before elevation");
            File.Delete(changed);Directory.Delete(Path.Combine(sample,"engine"));Directory.Delete(sample);
            var stage=Path.Combine(dir,"staged-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            System.Reflection.Assembly.LoadFile(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Zapret3.Core.exe")).GetType("Z3.Worker").GetMethod("Stage",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).Invoke(null,new object[]{Path.Combine(dir,"engine"),stage});
            Check(Directory.GetFiles(stage).Length==7,"verified stage");
            foreach(string k in Payload.Files.Keys)File.Delete(Path.Combine(stage,k));
            Directory.Delete(stage,false);
            Console.WriteLine("Official ZIP and staging verified with no execution.");
         }
         Console.WriteLine("Preset, storage, IPC, argument and archive tests passed.");
         var app=new Application();var shell=new Shell(true);
         shell.RenderAudit(dir,Check);
         GC.KeepAlive(app);
         Console.WriteLine("PASS "+count+" assertions, offline renders. No driver, requests or UAC.");
         return 0;
       }catch(Exception e){Console.Error.WriteLine(e.ToString());return 2;}
    }
 }
}
