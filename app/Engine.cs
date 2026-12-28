using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Linq;
using System.Windows;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32;

namespace Z3 {
 internal static class Engine {
    static string Hash(Stream data){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
    }
    internal static void Install(Stream zip,string dir){
        if(!zip.CanSeek||zip.Length>16*1024*1024||Hash(zip)!=Payload.Digest)
            throw new InvalidDataException("Нужен оригинальный zapret2-v1.0.9.zip. SHA-256 не совпадает.");
        zip.Position=0;
        var target=Path.Combine(dir,"engine");
        if(File.Exists(target)||(Directory.Exists(target)&&(File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0))
            throw new IOException("Недопустимый каталог engine.");
        Directory.CreateDirectory(target);
        using(var archive=new ZipArchive(zip,ZipArchiveMode.Read,true)){
            foreach(var pair in Payload.Files){
                string name=pair.Key;
                var entry=archive.GetEntry("zapret2-v1.0.9/"+(name.EndsWith(".lua")?"lua/":"binaries/windows-x86_64/")+name);
                if(entry==null||entry.Length>8*1024*1024)throw new InvalidDataException("Не найден файл "+name);
                string dest=Path.Combine(target,name);
                if(File.Exists(dest)){
                    if((File.GetAttributes(dest)&FileAttributes.ReparsePoint)!=0)throw new IOException("Обнаружена ссылка "+name);
                    using(var existing=File.OpenRead(dest)){
                        if(Hash(existing)==pair.Value)continue;
                    }
                    throw new InvalidDataException("Изменён файл "+name+". Распакуй программу в новую папку.");
                }
                string tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    using(var data=entry.Open())
                    using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                        data.CopyTo(output);output.Position=0;
                        if(Hash(output)!=pair.Value)throw new InvalidDataException("Ошибка проверки "+name);
                    }
                    File.Move(tmp,dest);
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
        }
    }
    internal static void FromGitHub(string dir){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.SystemDefault;
        var link=new Uri(Payload.Url);
        for(int i=0;i<4;i++){
            if(link.Scheme!="https"||!link.IsDefaultPort||!(link.Host=="github.com"||link.Host=="release-assets.githubusercontent.com"||link.Host=="objects.githubusercontent.com"))
                throw new InvalidDataException("Перенаправление за пределы GitHub отменено.");
            var r=(HttpWebRequest)WebRequest.Create(link);
            r.AllowAutoRedirect=false;r.Timeout=30000;r.ReadWriteTimeout=30000;r.UserAgent="Zapret3/3.3";
            using(var response=(HttpWebResponse)r.GetResponse()){
                if((int)response.StatusCode>=300&&(int)response.StatusCode<400){
                    link=new Uri(link,response.Headers[HttpResponseHeader.Location]);continue;
                }
                if(response.StatusCode!=HttpStatusCode.OK)throw new WebException();
                using(var data=response.GetResponseStream())using(var zip=new MemoryStream()){
                    byte[] buf=new byte[32768];int n;
                    while((n=data.Read(buf,0,buf.Length))>0){
                        if(zip.Length+n>16*1024*1024)throw new InvalidDataException("Размер архива превышает 16 МБ.");
                        zip.Write(buf,0,n);
                    }
                    zip.Position=0;Install(zip,dir);return;
                }
            }
        }
        throw new WebException();
    }
 }
 internal partial class Shell {
    bool installing;
    bool previewMissing=false;
    bool HasEngine(){
       return preview?!previewMissing:Payload.Files.Keys.All(k=>File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"engine",k)));
    }
    FrameworkElement EnginePanel(){
        var download=Btn("Скачать с GitHub",()=>InstallEngine(true),true,"\uE896");
        var pick=Btn("Выбрать ZIP",()=>InstallEngine(false),false,"\uE8B7");
        download.IsEnabled=pick.IsEnabled=!installing;
        var a=Line(download,Gap(pick,8));
        string dir=AppDomain.CurrentDomain.BaseDirectory;
        string local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Zapret3");
        bool other=!preview&&!String.Equals(dir.TrimEnd('\\'),local,StringComparison.OrdinalIgnoreCase)&&
           File.Exists(Path.Combine(local,"Zapret3.exe"))&&Payload.Files.Keys.All(k=>File.Exists(Path.Combine(local,"engine",k)));
        return Gap(Box(Stack(Txt(installing?"Проверяем файлы…":"Для запуска нужно ядро Zapret 2",16,"ink",true),
           other?Gap(Txt("В установленной копии ядро уже есть. Закрой это окно и открой «Запрет 3» из меню «Пуск». Для отдельной копии используй кнопки ниже.",13),0,6):null,
           Gap(Txt("Оригинальный архив bol-van v1.0.9 · 9,5 МБ. Устанавливаются 7 файлов из архива после проверки SHA-256.",13,"sub"),0,6,0,12),a),16,"active"),0,0,0,12);
    }
    void InstallEngine(bool online){
        if(preview||Locked||installing)return;
        string file=null;
        if(!online){
            var pick=new OpenFileDialog{Title="Оригинальный архив zapret2-v1.0.9.zip",Filter="ZIP (*.zip)|*.zip",CheckFileExists=true};
            if(pick.ShowDialog(this)!=true)return;file=pick.FileName;
        }else if(!Confirm("Получить ядро с GitHub?","Скачается официальный архив bol-van/zapret2 v1.0.9. Проверенные файлы будут сохранены в папке engine рядом с приложением. Ядро не запустится автоматически."))return;
        installing=true;RefreshPage();
        ThreadPool.QueueUserWorkItem(delegate{
            string msg="Файлы ядра проверены. Можно запускать.";
            try{
                if(online)Engine.FromGitHub(AppDomain.CurrentDomain.BaseDirectory);
                else using(var stream=File.OpenRead(file))Engine.Install(stream,AppDomain.CurrentDomain.BaseDirectory);
            }catch(InvalidDataException ex){msg=ex.Message;}
             catch(WebException){msg="Не удалось скачать архив с GitHub. Выбери локальный ZIP.";}
             catch(Exception){msg="Не удалось записать файлы. Проверь доступ к папке приложения и журнал антивируса.";}
            if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(delegate{
                if(shut)return;installing=false;verifyNote="";Log(msg);RefreshPage();Notice(msg);
            }));
        });
    }
 }
}
