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
       foreach(string size in new[]{"normal","compact","light"}){
         data.Light=size=="light";
         int w=size=="compact"?880:1360,h=size=="compact"?660:900;
         foreach(var key in catalog.Select(nav=>nav[0]).Concat(new[]{"strategy","first"})){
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
       search.Text="YouTube";check(results.Visibility==Visibility.Visible,"search");
       PFind("profiles","YouTube");check(page=="profiles"&&pQuery=="YouTube","handoff");
       PFind("presets","Мои пресеты");check(page=="presets"&&pPresetQuery=="","handoff reset");
       UpdatePhase(Phase.Running,"");check(Locked,"running");
       var before=current.Map;PChange(p=>p.Set(0,'-'));check(current.Map==before,"no changes during a session");
       UpdatePhase(Phase.Error,"Отменено");check(!Locked,"unlocked after error");
       UpdatePhase(Phase.Off,"");PChange(p=>p.Set(0,'2'));check(current.Map[0]=='2',"change");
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
            p.Set(0,'-');p.Set(1,(char)('0'+(s+1)%Catalog.Names.Length));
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
         string cfg=Path.Combine(dir,"settings.json");db.Write(cfg);db.Index=1;db.Write(cfg);
         string msg;Check(Library.Read(cfg,out msg).Index==1,"saved");
         File.WriteAllText(cfg,"{");Check(Library.Read(cfg,out msg).Index==0&&msg!="","backup");
         Reject(()=>Engine.Install(new MemoryStream(new byte[500]),dir),"bad archive rejected");
         string zip=Environment.GetEnvironmentVariable("Z3_TEST_ARCHIVE");
         if(!string.IsNullOrEmpty(zip)){
            using(var stream=File.OpenRead(zip))Engine.Install(stream,dir);
            var stage=Path.Combine(dir,"staged-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            System.Reflection.Assembly.LoadFile(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Zapret3.Core.exe")).GetType("Z3.Worker").GetMethod("Stage",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).Invoke(null,new object[]{Path.Combine(dir,"engine"),stage});
            Check(Directory.GetFiles(stage).Length==6,"verified stage");
            foreach(string k in Payload.Files.Keys)File.Delete(Path.Combine(stage,k));
            Directory.Delete(stage,false);
            Console.WriteLine("Official ZIP and staging verified with no execution.");
         }
         Console.WriteLine("Preset, storage, IPC, argument and archive tests passed.");
         var app=new Application();var shell=new Shell(true);
         shell.RenderAudit(dir,Check);
         GC.KeepAlive(app);
         Console.WriteLine("PASS "+count+" assertions, 42 offline renders. No driver, requests or UAC.");
         return 0;
       }catch(Exception e){Console.Error.WriteLine(e.ToString());return 2;}
    }
 }
}
