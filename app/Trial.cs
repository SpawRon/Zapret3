using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Z3 {
 // A run owns one short-lived, explicitly approved worker. The worker accepts data,
 // never commands. It revalidates the preset on every change.
 internal sealed class Trial {
    internal sealed class Round {
        public readonly int Index;
        public readonly Probe.Result[] Readings;
        public Round(int i, Probe.Result[] results){ Index=i; Readings=results; }
        public string Name { get {return Index<0?"Без модуля":Catalog.Names[Index];} }
    }
    public readonly Probe[] Targets;
    public readonly int[] Candidates;
    private readonly CancellationTokenSource stop=new CancellationTokenSource();
    private readonly Action<Phase,string,Round> update;
    private readonly object gate=new object();
    private Session worker;
    private volatile bool finished;
    private int index=-1;
    public Trial(Probe[] targets,int[] choices,Action<Phase,string,Round> change){
        if(targets==null||targets.Length==0||targets.Length>5||targets.Any(t=>!Probe.Targets.Contains(t))||
           choices==null||choices.Length==0||choices.Length>12||choices.Any(i=>i<0||i>=Catalog.Names.Length))
            throw new ArgumentException("Выбери от 1 до 5 сайтов и до 12 стратегий.");
        Targets=targets.ToArray();Candidates=choices.Distinct().ToArray();update=change;
    }
    internal static Preset Plan(Probe[] targets,int strategy){
        var p=new Preset("Диагностика",false,false,strategy){
            Map=new string('-',Catalog.Items.Length),Apps="Zapret3.exe",OnlyApps=true
        };
        foreach(var site in targets)p.Set(site.Profile,'x');
        return p;
    }
    internal static int Winner(IEnumerable<Round> rounds,int site){
        var best=rounds.Where(r=>r.Index>=0&&r.Readings[site].Success).OrderBy(r=>r.Readings[site].Total).FirstOrDefault();
        return best==null?-1:best.Index;
    }
    public void Cancel(){
        stop.Cancel();
        lock(gate){if(worker!=null)worker.RequestStop();}
    }
    private void Report(Phase state,string text,Round round=null){
        if(!finished)update(state,text,round);
    }
    private bool Measure(int id){
        var readings=new Probe.Result[Targets.Length];
        Report(Phase.Running,id<0?"Проверяем исходный доступ":("Проверяем "+Catalog.Names[id]));
        Parallel.For(0,Targets.Length,new ParallelOptions{MaxDegreeOfParallelism=3},i=>{
            readings[i]=Targets[i].Run(stop.Token);
        });
        if(stop.IsCancellationRequested||finished)return false;
        Report(Phase.Running,id<0?"Исходная проверка завершена":"Получены ответы",new Round(id,readings));
        return true;
    }
    private string failure="";
    private void WorkerState(Phase phase,string detail){
        if(phase==Phase.Running){
            if(stop.IsCancellationRequested||finished){worker.RequestStop();return;}
            int id=Candidates[index];
            ThreadPool.QueueUserWorkItem(delegate{
                try{
                    if(!Measure(id))return;
                    lock(gate){
                        if(stop.IsCancellationRequested||finished)return;
                        if(++index>=Candidates.Length){
                            Report(Phase.Stopping,"Останавливаем временный модуль");
                            worker.RequestStop();
                        }else{
                            Report(Phase.Starting,"Применяем "+Catalog.Names[Candidates[index]]);
                            if(!worker.SwitchTo(Plan(Targets,Candidates[index]))){
                                failure="Не удалось переключить стратегию.";worker.RequestStop();
                            }
                        }
                    }
                }catch(Exception){failure="Сбой измерения.";worker.RequestStop();}
            });
        }else if(phase==Phase.Error)failure=detail;
    }
    public void Run(){
        try{
            if(!Measure(-1))return;
            lock(gate){
                if(stop.IsCancellationRequested)return;
                index=0;
                var first=Plan(Targets,Candidates[0]);
                string invalid=Profiles.Validate(first);if(invalid!=null){failure=invalid;return;}
                worker=new Session(first,WorkerState);
            }
            Report(Phase.Starting,"Подтверди запуск Zapret3.Core.exe в окне Windows.");
            worker.Run();
        }catch(Exception){failure="Не удалось выполнить подбор стратегий.";}
        finally{
            finished=true;
            bool aborted=stop.IsCancellationRequested;
            stop.Cancel();
            update(failure.Length==0?Phase.Off:Phase.Error,
               failure.Length>0?failure:aborted?"Подбор остановлен":"Подбор завершён",null);
        }
    }
 }
}
