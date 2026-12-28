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
    [DataMember] public List<int> Favorites=new List<int>();
    [DataMember] public List<int> Working=new List<int>();
    // Pin membership is local to this library. Older files don't have the field.
    [DataMember] public List<int> Pinned=new List<int>();
    [OnDeserializing] void ReadPins(StreamingContext context){Pinned=new List<int>();}
    [DataMember] public bool Light=false, Tray=false, Ask=true, Compact=false;
    [DataMember] public int Accent=0;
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
