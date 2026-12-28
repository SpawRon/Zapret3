using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Z3 {
 internal partial class Shell {
    const string StartupKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string StartupValue="Zapret3";
    int requestedPreset=-1;
    static string StartupCommand(){
        return "\""+Assembly.GetExecutingAssembly().Location+"\" --tray";
    }
    bool StartsWithWindows(){
        if(preview)return false;
        try{
            using(var key=Registry.CurrentUser.OpenSubKey(StartupKey))
                return key!=null&&string.Equals(key.GetValue(StartupValue)as string,StartupCommand(),StringComparison.OrdinalIgnoreCase);
        }catch(Exception){return false;}
    }
    void ChangeStartup(bool enabled){
        if(preview)return;
        try{
            if(!Confirm(enabled?"Запускать при входе в Windows?":"Отключить запуск при входе?",
                enabled?"В автозагрузку текущего пользователя будет добавлено только окно Запрет 3. Оно откроется в трее. Сетевой модуль и проверки сайтов останутся выключенными.":
                "Убрать запись Запрет 3 из автозагрузки текущего пользователя?")){RefreshPage();return;}
            string command=StartupCommand();
            if(command.Length>260||command.StartsWith("\"\\\\",StringComparison.Ordinal)){
                Notice("Для автозагрузки нужна локальная папка с коротким путём.");RefreshPage();return;
            }
            using(var key=Registry.CurrentUser.CreateSubKey(StartupKey)){
                var value=key.GetValue(StartupValue);
                if(value!=null&&!string.Equals(value as string,command,StringComparison.OrdinalIgnoreCase)){
                    Notice("Запись с таким именем уже используется. Оставили её без изменений.");RefreshPage();return;
                }
                if(enabled)key.SetValue(StartupValue,command,RegistryValueKind.String);
                else key.DeleteValue(StartupValue,false);
            }
            Notice(enabled?"Включён запуск окна в трее.":"Запуск при входе отключён.");
        }catch(Exception){Notice("Windows не разрешила изменить автозагрузку.");}
        RefreshPage();
    }
    void OfferStart(){
        if(!preview&&data.AskToRun&&!Locked&&HasEngine()&&IsVisible&&
            Confirm("Запустить текущий пресет?","Пресет «"+current.Name+"». Для запуска модуля Windows запросит подтверждение. Это предложение можно отключить на главной."))ToggleCore();
    }
    FrameworkElement LiveSelectPage(){
        var status=trial!=null?"Идёт проверка. Дождись завершения подбора.":
          phase==Phase.Running?"Выбери другой пресет. Программа на короткое время перезапустит ядро без нового запроса UAC.":
          phase==Phase.Starting?"Дождись запуска.":phase==Phase.Stopping?"Дождись остановки.":"Выбери пресет для следующего запуска.";
        var col=Stack(Heading("Быстрая смена пресета"),Txt(status,14,"sub"),
           Gap(Box(Txt(fault.Length==0?"Текущий пресет · "+current.Name:fault,15,"ink",true),15,"active"),0,16,0,14));
        var entries=Stack();
        Action<string> populate=delegate(string filter){
            entries.Children.Clear();
            for(int i=0;i<data.Presets.Count;i++){
               int ix=i;var preset=data.Presets[i];
               if(preset.Name.IndexOf(filter.Trim(),StringComparison.OrdinalIgnoreCase)<0)continue;
               bool selected=i==data.Index;
               var pick=Btn(selected?"Выбран":phase==Phase.Running?"Применить":"Выбрать",()=>ApplyPreset(ix),selected);
               pick.IsEnabled=!selected&&trial==null&&!testing&&phase!=Phase.Stopping&&phase!=Phase.Starting;
               string scope=preset.All?"Все сайты":preset.Count+" профилей";
               if(!string.IsNullOrEmpty(preset.Apps))scope+=" · фильтр программ";
               entries.Children.Add(Setting(selected?"\uE73E":"\uE8B7",preset.Name,scope+" · "+(OrchestraApplies(preset)?"Оркестратор":Catalog.Names[preset.Strategy])+(preset.Voice>0?" · Голос":"")+(preset.Quic?" · QUIC":""),pick));
            }
            if(entries.Children.Count==0)entries.Children.Add(Txt("Пресет не найден.",14,"sub"));
        };
        col.Children.Add(Gap(Field("Поиск по названию",s=>populate(s)),0,0,0,10));
        populate("");col.Children.Add(entries);return col;
    }
    void ApplyPreset(int next){
        if(trial!=null||testing||next==data.Index||next<0||next>=data.Presets.Count)return;
        if(!Locked){data.Index=next;PResetSearch();Save();RefreshPage();Notice("Пресет выбран.");return;}
        if(phase!=Phase.Running||session==null)return;
        var pending=data.Presets[next].Copy();
        var owner=session;
        if(!Confirm("Применить «"+pending.Name+"»?","Между остановкой старого профиля и запуском нового будет короткая пауза. При ошибке сеанс остановится, прежний выбор сохранится."))return;
        if(phase!=Phase.Running||owner!=session||testing||!session.SwitchTo(pending)){Notice("Не удалось переключить пресет.");return;}
        requestedPreset=next;
        UpdatePhase(Phase.Starting,"Применяем новый пресет…");
    }
 }
}
