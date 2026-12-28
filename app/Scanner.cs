using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace Z3 {
 internal partial class Shell {
    Trial trial;
    int trialMode;
    string trialStatus="Подбор ещё не запускался";
    readonly List<Trial.Round> rounds=new List<Trial.Round>();
    Probe[] trialTargets=new Probe[0];
    int[] ScanChoices(){
        if(trialMode==2)return data.Favorites.Take(12).ToArray();
        if(trialMode==1)return new[]{0,10,11,12,13,25,26,27,28,29,30,31}.Where(i=>i<Catalog.Names.Length).ToArray();
        return new[]{0,27,11,12,2,3};
    }
    void TrialUpdate(Phase state,string note,Trial.Round round){
        if(shut||trial==null)return;
        if(round!=null)rounds.Add(round);
        trialStatus=note;
        if(state==Phase.Error||state==Phase.Off){
            trial=null;
            if(tray!=null)tray.Text="Запрет 3 · "+Status();
            Log(note);
            Paint();
            if(page!="scan")Notice(note+" · результаты в разделе «Подбор стратегий».");
        }else if(page=="scan")RefreshPage();
    }
    void StartTrial(){
        if(preview||Locked||testing||installing||!HasEngine())return;
        var chosen=sites.Where(s=>s.Enabled).Select(s=>s.Target).ToArray();
        var choices=ScanChoices();
        if(chosen.Length<1||chosen.Length>5||choices.Length==0){Notice("Выбери от 1 до 5 сайтов и хотя бы одну стратегию.");return;}
        if(!Confirm("Начать подбор?",string.Join(", ",chosen.Select(t=>t.Name))+
            "\n\nБудет выполнено до "+(choices.Length+1)*chosen.Length+" прямых HTTPS-запросов без системного прокси. Сайты увидят IP подключения. После контрольного замера Windows запросит разрешение для временного модуля. По окончании он остановится."))return;
        if(Locked||testing)return;
        rounds.Clear();trialTargets=chosen;trialStatus="Начинаем проверку";
        trial=new Trial(chosen,choices,(state,detail,r)=>{
            if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(()=>TrialUpdate(state,detail,r)));
        });
        Log("Запущен подбор стратегий.");if(tray!=null)tray.Text="Запрет 3 · Подбор";Paint();
        try{
            var t=new Thread(trial.Run){Name="Zapret 3 comparison",IsBackground=true};
            t.SetApartmentState(ApartmentState.STA);t.Start();
        }catch(Exception){TrialUpdate(Phase.Error,"Не удалось запустить подбор.",null);}
    }
    void StopTrial(){
        if(trial==null)return;
        trial.Cancel();trialStatus="Останавливаем подбор…";RefreshPage();
    }
    Preset TrialPreset(){
        var p=new Preset(PFreeName("Подбор "+DateTime.Now.ToString("dd.MM HH-mm-ss")),false,false,0){Http=3};
        p.Map=new string('-',Catalog.Items.Length);
        bool has=false;
        for(int i=0;i<trialTargets.Length;i++){
            int winner=Trial.Winner(rounds,i);
            if(winner>=0){p.Set(trialTargets[i].Profile,Catalog.Encode(winner));has=true;}
        }
        return has?p:null;
    }
    void UseTrial(){
        if(Locked||rounds.Count<2)return;
        var p=TrialPreset();if(p==null)return;
        if(data.Presets.Count>=80){Notice("Библиотека заполнена. Освободи место в «Моих пресетах».");return;}
        if(!Confirm("Создать новый пресет?","В новый пресет войдут только профили с успешным ответом HTTPS. Сравнение не измеряет QUIC, видео и голосовую связь. Текущий пресет сохранится."))return;
        if(Locked||Profiles.Validate(p)!=null)return;
        data.Presets.Add(p);data.Index=data.Presets.Count-1;
        PResetSearch();Save();Go("profiles");Notice("Создан пресет для проверенных профилей. Запусти его с главной.");
    }
    FrameworkElement ScanPage(){
        bool live=trial!=null;
        var start=live?Btn("Остановить",StopTrial,true,"\uE71A"):Btn("Начать подбор",StartTrial,true,"\uE768");
        int selected=sites.Count(s=>s.Enabled);
        start.IsEnabled=live||(!Locked&&!testing&&!installing&&HasEngine()&&selected>0&&selected<=5&&ScanChoices().Length>0);
        var p=Stack(Row(Heading("Подбор стратегий"),start),
          Txt("Первый замер идёт без модуля. Затем проверяем стратегии по очереди, только в процессе Запрет 3. Выбранные сайты также отмечаются в BlockCheck.",14,"sub"),
          Section("Набор стратегий"));
        var modes=new WrapPanel();
        var names=new[]{"Быстрый · 6","Расширенный · 12","Избранное · "+Math.Min(data.Favorites.Count,12)};
        for(int i=0;i<names.Length;i++){
            int k=i;var b=Btn(names[i],()=>{trialMode=k;RefreshPage();},trialMode==i);
            b.IsEnabled=!live;modes.Children.Add(Gap(b,0,0,8,7));
        }
        p.Children.Add(modes);
        if(ScanChoices().Length==0)p.Children.Add(Txt("Добавь стратегии в избранное звёздочкой на странице профиля.",13,"warn"));
        else p.Children.Add(Txt(string.Join("   ·   ",ScanChoices().Select(i=>Catalog.Names[i])),12.5,"sub"));
        p.Children.Add(Section("Сайты · "+selected+" из 5"));
        var sitesBar=new WrapPanel();
        foreach(var site in sites){
            var b=Btn(site.Name,()=>{site.Enabled=!site.Enabled;RefreshPage();},site.Enabled,site.Enabled?"\uE73E":null);
            b.IsEnabled=!live&&!testing&&(site.Enabled||selected<5);b.ToolTip=site.Url;
            sitesBar.Children.Add(Gap(b,0,0,7,7));
        }
        p.Children.Add(sitesBar);
        if(!live&&Locked)p.Children.Add(Setting("\uE7E8","Нужен остановленный модуль","Сначала останови текущий сеанс.",Btn("Управление",()=>Go("home"))));
        if(!HasEngine())p.Children.Add(Setting("\uE896","Требуется ядро","Получить или открыть ZIP можно на главной.",Btn("Управление",()=>Go("home"))));
        p.Children.Add(Gap(Box(Stack(Txt(trialStatus,15,"ink",true),Gap(Txt("HTTPS HEAD без системного прокси. Время дано для одного запроса. Для видео YouTube и звонков Discord нужны отдельные проверки.",13,"sub"),0,6)),16,"active"),0,13));
        if(rounds.Count==0)return p;
        p.Children.Add(Section("Результаты · "+Math.Max(0,rounds.Count-1)+" стратегий"));
        for(int i=0;i<trialTargets.Length;i++){
            int best=Trial.Winner(rounds,i);
            var col=Stack(Row(Txt(trialTargets[i].Name,15,"ink",true),Txt(best<0?"Нет успешного варианта":Catalog.Names[best],13,best<0?"sub":"green",true)));
            foreach(var r in rounds){
                var reply=r.Readings[i];
                var row=Row(Txt(r.Name,13,r.Index==best&&best>=0?"green":"ink"),Line(Gap(Txt(reply.Timing,12,"sub"),0,0,16),CheckCell(reply.Summary)));
                row.ToolTip="DNS, установка TCP-соединения, согласование TLS и итог HTTPS";
                col.Children.Add(Gap(row,0,8));
            }
            p.Children.Add(Gap(Box(col),0,0,0,8));
        }
        var keep=Btn("Создать пресет из результатов",UseTrial,true,"\uE74E");
        keep.IsEnabled=!Locked&&TrialPreset()!=null;
        var clear=Btn("Очистить",()=>{rounds.Clear();trialStatus="Результаты очищены";RefreshPage();});
        clear.IsEnabled=!live;
        p.Children.Add(Gap(Line(keep,Gap(clear,9)),0,10));
        return p;
    }
 }
}
