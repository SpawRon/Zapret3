using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Collections.Generic;

namespace Z3 {
 [DataContract] internal sealed class Library {
    [DataMember] public List<Preset> Presets=Defaults();
    [DataMember] public int Index=0;
    [DataMember] public int Edition=32;
    [DataMember] public List<int> Favorites=new List<int>();
    [DataMember] public List<int> Working=new List<int>();
    // Pin membership is local to this library. Older files don't have the field.
    [DataMember] public List<int> Pinned=new List<int>();
    [OnDeserializing] void ReadPins(StreamingContext context){Pinned=new List<int>();}
    [DataMember] public bool Light=false, Tray=false, Ask=true, Compact=false;
    [DataMember] public int Accent=0;
    [DataMember] public bool AskToRun=false, CompactCards=false;
    [DataMember] public bool DisableMotion=false;
    internal static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Zapret3","Data");
    internal static List<Preset> Defaults(){
        var list=new List<Preset>{
          new Preset("Универсальный",true,true,0), new Preset("Бережный",true,false,1),
          new Preset("MultiSplit SNI",true,true,2), new Preset("Disorder SNI",true,true,3),
          new Preset("Только TCP",true,false,4), new Preset("Split Host",true,true,5),
          new Preset("Disorder 2",true,true,6), new Preset("Split SLD",true,true,7),
          new Preset("Все сервисы из списка",false,true,0)};
        list.Add(Selected("Только YouTube",1,"YouTube"));
        list.Add(Selected("Только Discord",0,"Discord"));
        list.Add(Selected("Видео и общение",2,"YouTube","Discord","Мессенджеры","Видео"));
        list.Add(Selected("Игровые площадки",1,"Игры","Discord"));
        list.Add(Selected("Соцсети",0,"Соцсети","Мессенджеры"));
        list.Add(Selected("Сервисы для работы",3,"GitHub","Сервисы"));
        list.Add(new Preset("TLS · контроль 8 пакетов",true,false,11){Limit=8,Http=3});
        list.Add(new Preset("Только сайты из списка · TCP",false,false,27){Limit=12});
        list.Add(new Preset("Браузеры · только HTTPS",true,false,0){Apps="chrome.exe,msedge.exe,firefox.exe,brave.exe,opera.exe,browser.exe",OnlyApps=true,Http=3});
        list.Add(new Preset("Chrome · только профиль браузера",true,true,12){Apps="chrome.exe",OnlyApps=true});
        list.Add(new Preset("Firefox · TCP",true,false,27){Apps="firefox.exe",OnlyApps=true});
        list.Add(new Preset("Edge · HTTPS и QUIC",true,true,11){Apps="msedge.exe",OnlyApps=true,Udp=1});
        list.Add(new Preset("Без игровых клиентов",true,true,27){Apps="steam.exe,steamwebhelper.exe,epicgameslauncher.exe,robloxplayerbeta.exe"});
        list.Add(new Preset("Disorder · Legacy",true,true,12){Http=1});
        list.Add(new Preset("Disorder · MidSLD",true,false,31){Http=2});
        list.Add(new Preset("Split · несколько частей",true,true,25){Udp=2});
        var video=Selected("YouTube · раздельная настройка",0,"YouTube");
        video.Quic=false;video.Set(0,Catalog.Encode(27));video.Set(2,Catalog.Encode(11));list.Add(video);
        var pair=Selected("YouTube и Discord · TCP",0,"YouTube","Discord");
        pair.Quic=false;pair.Set(3,Catalog.Encode(11));list.Add(pair);
        list.Add(new Preset("Оркестратор · все сайты",true,true,0){Orchestra="0,27,11,12,29,33",Threshold=2});
        list.Add(new Preset("Оркестратор · только HTTPS",true,false,0){Orchestra="27,0,11,12,40,47",Threshold=1,Http=3});
        var smart=Selected("Оркестратор · видео и общение",0,"YouTube","Discord","Видео","Мессенджеры");
        smart.Orchestra="0,27,11,12,29";smart.Threshold=2;smart.Quic=false;list.Add(smart);
        var discord=Selected("Discord · Chrome и голос",11,"Discord");
        discord.Orchestra="11,27,0,33,40,47";discord.Threshold=1;discord.Quic=false;discord.Http=3;
        discord.Voice=1;discord.VoiceApps="chrome.exe";discord.OnlyApps=true;discord.Apps="chrome.exe";list.Add(discord);
        list.Add(new Preset("Голос Chrome · только UDP",false,false,0){Voice=1,VoiceApps="chrome.exe",OnlyApps=true,Apps="chrome.exe",Map=new string('-',Catalog.Items.Length)});
        var browser=Selected("Discord · Edge и голос",11,"Discord");
        browser.Voice=1;browser.VoiceApps="msedge.exe";browser.OnlyApps=true;browser.Apps="msedge.exe";browser.Quic=false;browser.Http=3;list.Add(browser);
        return list;
    }
    static Preset Selected(string name,int st,params string[] groups){
        var p=new Preset(name,false,true,st);
        for(int i=0;i<Catalog.Items.Length;i++)if(!groups.Contains(Catalog.Items[i].Group))p.Set(i,'-');
        return p;
    }
    public bool Valid(){
        return Presets!=null && Presets.Count>0 && Presets.Count<=80 && Index>=0 && Index<Presets.Count
          && Presets.All(p=>p!=null&&Profiles.Validate(p)==null)
          && Pinned!=null && Pinned.All(i=>i>=0 && i<Presets.Count) && Pinned.Distinct().Count()==Pinned.Count
          && Favorites!=null && Working!=null && Favorites.Concat(Working).All(i=>i>=0 && i<Catalog.Names.Length)
          && Accent>=0 && Accent<4;
    }
    public static Library Read(string path,out string msg) {
        msg="";
        if(!File.Exists(path))return new Library();
        foreach(var file in new[]{path,path+".bak"})try{
            if(new FileInfo(file).Length>4*1024*1024)continue;
            using(var src=File.OpenRead(file)){
                var result=(Library)new DataContractJsonSerializer(typeof(Library)).ReadObject(src);
                if(result!=null && result.Valid()){
                    if(result.Edition==0||result.Edition==31){
                        foreach(var item in Defaults().Skip(result.Edition==0?15:27)){
                            if(result.Presets.Count>=80)break;
                            if(result.Presets.Any(p=>string.Equals(p.Name,item.Name,StringComparison.OrdinalIgnoreCase)))continue;
                            result.Presets.Add(item);
                        }
                        result.Edition=32;
                    }
                    if(file!=path)msg="Использована предыдущая копия настроек.";
                    return result;
                }
            }
        }catch(Exception){}
        msg="Не удалось прочитать настройки. Восстановлены встроенные пресеты.";
        return new Library();
    }
    public void Write(string file){
        if(!Valid())throw new InvalidDataException("Проверь настройки профилей.");
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                new DataContractJsonSerializer(typeof(Library)).WriteObject(fs,this);
                fs.Flush(true);
            }
            if(File.Exists(file)) File.Replace(temp,file,file+".bak");
            else File.Move(temp,file);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
 }
}
