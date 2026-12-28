using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Z3 {
 internal partial class Shell {
    int stunRequests,stunReplies,discovery;
    DateTime lastReply;
    TextBlock voiceSummary,voiceHint,voiceTotal;
    readonly object eventLock=new object();
    readonly Queue<int[]> incoming=new Queue<int[]>();

    // Batch UI work. A burst of many browser connections never creates an
    // unbounded number of dispatcher calls and never blocks the packet reader.
    void AttachMetrics(Session owner){
        owner.OnMetric=delegate(int group,int strategy,int kind){
            lock(eventLock){
                if(incoming.Count>=2048)return;
                incoming.Enqueue(new[]{group,strategy,kind});
                if(incoming.Count>1)return;
            }
            if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(delegate{
                int[][] batch;
                lock(eventLock){batch=incoming.ToArray();incoming.Clear();}
                if(shut||owner!=session||phase!=Phase.Running)return;
                foreach(var e in batch){
                    if(e[2]<4)OrchestraEvent(e[0],e[1],e[2]);
                    else CountVoice(e[2]);
                }
                if(page=="discord")ShowVoice();
            }));
        };
    }
    void CountVoice(int kind){
        if(kind==4)stunRequests++;
        if(kind==5){stunReplies++;lastReply=DateTime.Now;}
        if(kind==6)discovery++;
    }
    void ResetVoice(){
        stunRequests=stunReplies=discovery=0;lastReply=DateTime.MinValue;
        ShowVoice();
    }
    partial void AddVoiceMonitor(StackPanel slot){
        voiceSummary=Txt("",15,"ink",true);
        voiceHint=Txt("",13,"sub");
        voiceTotal=Txt("",13,"sub");
        var reset=Btn("Сбросить счётчики",ResetVoice);
        slot.Children.Add(Section("Голосовой канал · наблюдение"));
        slot.Children.Add(Gap(Box(Stack(Row(voiceSummary,reset),Gap(voiceTotal,0,6),Gap(voiceHint,0,8)),16),0,0,0,8));
        ShowVoice();
    }
    void ShowVoice(){
        if(voiceSummary==null)return;
        voiceTotal.Text="Запросы STUN  "+stunRequests+"     •     Ответы STUN  "+stunReplies+
            "     •     Discord Discovery  "+discovery;
        bool active=phase==Phase.Running&&current.Voice!=0;
        voiceSummary.Text=!active?"Наблюдение выключено":
            stunReplies!=0?"Получен ответ STUN в "+lastReply.ToString("HH:mm:ss"):
            stunRequests!=0?"Запросы есть, ответ пока не получен":discovery!=0?
            "Замечено начало подключения Discord":"Ждём нового голосового подключения";
        voiceSummary.Foreground=B(active&&stunReplies!=0?"green":"ink");
        voiceHint.Text=!active?"Включи голосовой профиль для своего браузера и запусти модуль. Если уже в канале, выйди и войди снова.":
            "Видны только служебные запросы на поддерживаемых UDP-портах. Другие звонки в этом же браузере тоже могут дать сигнал. Проверить звук можно только с собеседником. Аудио не записывается.";
    }
 }
}
