using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Z3 {
 internal partial class Shell {
    Phase? lastHomePhase;

    FrameworkElement RunPanel(){
        if(trial!=null)return Box(Row(Stack(Txt("Идёт подбор стратегий",17,"ink",true),Gap(Txt(trialStatus,14,"sub"),0,6)),Btn("Открыть подбор",()=>Go("scan"),true,"\uE9D9")),20,"active");
        bool on=phase==Phase.Running;
        bool wait=phase==Phase.Starting||phase==Phase.Stopping;
        bool ready=HasEngine();
        string text=wait?Status():on?"Остановить":"Запустить";
        string headline=!ready?"Ядро не установлено":phase==Phase.Off?"Запрет остановлен":on?"Запрет работает":Status();
        string hint=!ready?"Выбери способ установки выше. После проверки файлов станет доступна кнопка запуска.":
            fault!=""?fault:on?"Нажми на кнопку, чтобы остановить. Доступ к сайтам можно проверить в BlockCheck.":
            wait?"Дождись завершения сеанса.":"Нажми на кнопку, чтобы запустить. Windows запросит подтверждение.";
        var label=Stack(Txt(headline,14,"ink",true),Gap(Txt(hint,12.5,phase==Phase.Error?"bad":"ink"),0,24));
        label.VerticalAlignment=VerticalAlignment.Center;

        var field=new Grid{Height=88,Width=330,VerticalAlignment=VerticalAlignment.Center};
        var foreground=new DockPanel{Margin=new Thickness(16,13,16,13)};
        foreground.Children.Add(field);foreground.Children.Add(label);
        var hero=new Grid{Background=B("Transparent")};
        var card=Box(null,0,"card",6);hero.Children.Add(card);
        var lights=new StatusScene(this,field,lastHomePhase,ready);
        lastHomePhase=phase;
        hero.Children.Add(lights);hero.Children.Add(foreground);
        var button=Tap(Glyph("\uE7E8",18,"#FFFFFF"),ToggleCore,text,"Transparent");
        button.Width=button.Height=40;button.ToolTip=text;
        button.HorizontalAlignment=HorizontalAlignment.Left;
        button.HorizontalContentAlignment=HorizontalAlignment.Center;
        button.VerticalAlignment=VerticalAlignment.Top;
        button.Margin=new Thickness(StatusScene.GateX-20,StatusScene.GateY-20,0,0);
        button.IsEnabled=!wait&&!testing&&!installing&&ready;
        button.RenderTransformOrigin=new Point(.5,.5);
        var zoom=new ScaleTransform();button.RenderTransform=zoom;
        Action<double> scale=delegate(double to){
            var v=new DoubleAnimation(to,TimeSpan.FromMilliseconds(DashboardMotion?160:0)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty,v);zoom.BeginAnimation(ScaleTransform.ScaleYProperty,v);
        };
        button.MouseEnter+=delegate{scale(1.09);};
        button.MouseLeave+=delegate{scale(1);};
        button.PreviewMouseLeftButtonDown+=delegate{scale(.9);};
        button.PreviewMouseLeftButtonUp+=delegate{scale(button.IsMouseOver?1.09:1);};
        field.Children.Add(button);
        hero.SizeChanged+=delegate{
            bool compact=hero.ActualWidth<760;
            DockPanel.SetDock(field,compact?Dock.Top:Dock.Left);
            field.Width=compact?double.NaN:330;
            field.Margin=compact?new Thickness(0,0,0,10):new Thickness(0,0,18,0);
            lights.InvalidateVisual();
        };
        return hero;
    }

    // Adapted from ZapretGUI's status_hero_card and bypass_scene (MIT, see NOTICE.md).
    // Only the small scene needs a clock. It sleeps during the rest between bursts
    // and is detached on navigation. No network samples are used for these motifs.
    sealed class StatusScene:FrameworkElement {
        internal const double GateX=136,GateY=51;
        readonly Shell shell;
        readonly FrameworkElement field;
        readonly ScrollViewer scroll;
        readonly Phase state;
        readonly bool running,busy,ready,start,stop;
        readonly Brush color,raw,tint,oldTint,cyan,lime,track,halo,shadow;
        readonly Pen globe,arc;
        readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
        readonly Stopwatch time=new Stopwatch();
        bool active;
        static Color Tone(Phase phase){
            return phase==Phase.Running?Color.FromRgb(76,195,138):
                phase==Phase.Starting||phase==Phase.Stopping?Color.FromRgb(255,180,69):Color.FromRgb(255,105,105);
        }
        static Brush Tint(Phase phase,bool light){
            var c=Tone(phase);c.A=(byte)(light?33:43);
            var b=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
            b.GradientStops.Add(new GradientStop(c,0));c.A=(byte)(c.A*.12);
            b.GradientStops.Add(new GradientStop(c,.55));b.GradientStops.Add(new GradientStop(c,1));
            b.Freeze();return b;
        }
        static Brush Spot(Color c){
            var b=new RadialGradientBrush(c,Color.FromArgb(0,c.R,c.G,c.B));b.Freeze();return b;
        }
        internal StatusScene(Shell owner,FrameworkElement scene,Phase? previous,bool ready){
            IsHitTestVisible=false;
            shell=owner;field=scene;scroll=owner.body;state=owner.phase;this.ready=ready;
            running=state==Phase.Running;busy=state==Phase.Starting||state==Phase.Stopping;
            start=running&&previous==Phase.Starting;stop=state==Phase.Stopping&&previous==Phase.Running;
            color=new SolidColorBrush(Tone(state));color.Freeze();
            raw=owner.B("#969CA8");track=owner.B("#30969CA8");halo=owner.B("#58FFFFFF");
            shadow=owner.B(owner.data.Light?"#26000000":"#46000000");
            tint=Tint(state,owner.data.Light);
            if(previous.HasValue&&previous!=state)oldTint=Tint(previous.Value,owner.data.Light);
            cyan=Spot(Color.FromRgb(76,193,195));lime=Spot(Color.FromRgb(82,195,76));
            globe=new Pen(running?color:raw,1.6);globe.Freeze();
            arc=new Pen(color,1.45);arc.Freeze();
            timer.Tick+=delegate{
                double ms=time.Elapsed.TotalMilliseconds;
                timer.Interval=TimeSpan.FromMilliseconds(state==Phase.Off&&ms%6000>2300?Math.Max(50,6000-ms%6000):50);
                InvalidateVisual();
            };
            Loaded+=delegate{
                shell.StateChanged+=Refresh;scroll.ScrollChanged+=Refresh;
                SystemParameters.StaticPropertyChanged+=Refresh;Refresh(null,null);
            };
            IsVisibleChanged+=delegate{Refresh(null,null);};
            Unloaded+=delegate{
                shell.StateChanged-=Refresh;scroll.ScrollChanged-=Refresh;
                SystemParameters.StaticPropertyChanged-=Refresh;
                timer.Stop();time.Stop();active=false;
            };
        }
        void Refresh(object sender,EventArgs args){
            bool visible=ready&&state!=Phase.Error&&shell.DashboardMotion&&IsLoaded&&IsVisible&&
                shell.WindowState!=WindowState.Minimized&&scroll.IsAncestorOf(this);
            if(visible){
                double y=TranslatePoint(new Point(),scroll).Y;
                visible=y+ActualHeight>0&&y<scroll.ActualHeight;
            }
            if(visible==active)return;
            active=visible;
            if(visible){time.Start();timer.Interval=TimeSpan.FromMilliseconds(50);timer.Start();}
            else{timer.Stop();time.Stop();}
            InvalidateVisual();
        }
        static double Ease(double t){return 1-Math.Pow(Math.Max(0,1-Math.Max(0,t)),3);}
        void Packet(DrawingContext dc,double x,double y,int sign,Brush ink){
            dc.PushOpacity(.25);dc.DrawRectangle(ink,null,new Rect(x+(sign>0?-10.5:3.5),y-1,7,2));dc.Pop();
            dc.DrawRoundedRectangle(ink,null,new Rect(x-3.5,y-1.75,7,3.5),1.75,1.75);
        }
        void Flow(DrawingContext dc,double t,double end){
            for(int i=0;i<2;i++){
                double[] offsets=i==0?Returns:Sends;
                foreach(double f in offsets){
                    double x=58+(end-58)*((f+t*(i==0?36:46)/(end-58))%1);
                    if(i==0)x=58+end-x;
                    if(!running&&(i==0||x>GateX-18))continue;
                    Packet(dc,x,GateY+(i==0?-9:9),i==0?-1:1,x<GateX?raw:color);
                }
            }
            var prev=new Point(58,GateY+8);
            for(int j=1;j<=6;j++){
                var next=new Point(58+10*j,GateY+8-j+(busy?3.4:1.6)*Math.Sin(j*12.98+Math.Floor(t*16)*7.3));
                dc.DrawLine(arc,prev,next);prev=next;
            }
        }
        static readonly double[] Returns={.12,.58,.66},Sends={0,.31,.47,.78};
        void Blocked(DrawingContext dc,double t){
            for(int i=0;i<3;i++){
                double k=((t%6)/2.3-.13-.20*i)/.36;
                if(k<0||k>=1)continue;
                double x=k<.42?58+59*k/.42:117-59*(k-.42)/.58;
                double y=i==1?GateY+9:GateY+9-18*Ease((k-.42)/.58);
                Packet(dc,x,y,k<.42?1:-1,k<.42?raw:color);
            }
        }
        protected override void OnRender(DrawingContext dc){
            if(ActualWidth<120||ActualHeight<45)return;
            double t=active?time.Elapsed.TotalSeconds:0;
            var bounds=new Rect(RenderSize);
            dc.PushClip(new RectangleGeometry(bounds,6,6));
            dc.DrawRectangle(tint,null,bounds);
            if(active&&oldTint!=null&&t<.42){
                dc.PushOpacity(1-Ease(t/.42));dc.DrawRectangle(oldTint,null,bounds);dc.Pop();
            }
            double width=Math.Max(180,field.ActualWidth);
            if(active&&running){
                double area=width+42,radius=area*.34;
                dc.PushOpacity(.26+.10*Math.Sin(2*Math.PI*t/3.1));
                dc.DrawEllipse(cyan,null,new Point(area*(.5-.16*Math.Cos(2*Math.PI*t/7)),ActualHeight/2),radius,radius);dc.Pop();
                dc.PushOpacity(.26+.10*Math.Sin(2*Math.PI*t/4.3));
                dc.DrawEllipse(lime,null,new Point(area*(.5+.16*Math.Cos(2*Math.PI*t/9.5)),ActualHeight/2),radius,radius);dc.Pop();
            }
            dc.PushTransform(new TranslateTransform(16,ActualWidth>=760?(ActualHeight-88)/2:13));
            var center=new Point(GateX,GateY);
            if(active&&start&&t<.9){
                double rate=Ease(t/.9),r=18+(ActualWidth+ActualHeight-GateX)*rate;
                dc.PushOpacity(.26*Math.Pow(1-rate,1.5));dc.DrawEllipse(color,null,center,r,r);dc.Pop();
            }
            double end=width-34;
            for(int sign=-1;sign<=1;sign+=2)
                dc.DrawRectangle(track,null,new Rect(51,GateY+9*sign-.5,end-51,1));
            var endpoint=new Point(width-15,GateY);
            dc.DrawEllipse(null,globe,endpoint,10,10);dc.DrawEllipse(null,globe,endpoint,4.2,10);
            dc.DrawLine(globe,new Point(width-25,GateY),new Point(width-5,GateY));
            if(active){
                if(running||busy)Flow(dc,t,end);
                else Blocked(dc,t);
            }
            for(int i=0;i<3;i++){
                double k=running?1:0;
                if(active&&start)k=Ease((t/.76-.16*i)/.68);
                if(active&&stop)k=1-Ease((t/.64-.16*i)/.68);
                dc.PushOpacity(.80-.65*k);
                for(int sign=-1;sign<=1;sign+=2)
                    dc.DrawRoundedRectangle(color,null,new Rect(GateX-3.5,GateY+sign*(20+5.8*i+4.5*k)-2,7,4),1.75,1.75);
                dc.Pop();
            }
            dc.DrawEllipse(shadow,null,new Point(35,84),27,2);
            double offset=active&&running?Math.Sin(t*2*Math.PI/3.6)*1.5:0;
            if(active&&start&&t<.45)offset-=8*Math.Sin(t*Math.PI/.45);
            dc.DrawImage(shell.avatar,new Rect(2,20+offset,64,64));
            double ringRadius=19+(running&&active?1.3*Math.Sin(t*2*Math.PI/2.8):0);
            dc.PushOpacity(.31);dc.DrawEllipse(color,null,center,ringRadius,ringRadius);dc.Pop();
            dc.DrawEllipse(color,null,center,15,15);
            if(busy&&active){
                for(int i=0;i<14;i++){
                    double a=(t*300-i*15)*Math.PI/180;
                    dc.PushOpacity(1-i/14.0);
                    dc.DrawEllipse(halo,null,new Point(GateX+18*Math.Cos(a),GateY+18*Math.Sin(a)),2,2);
                    dc.Pop();
                }
            }
            dc.Pop();dc.Pop();
        }
    }
 }
}
