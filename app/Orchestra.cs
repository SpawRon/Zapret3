using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Z3
{
    internal partial class Shell
    {
        OrchestraBook orchestraBook;
        bool orchestraHistory;
        OrchestraRun orchestraPicked;
        string orchestraFeedQuery = "";
        bool orchestraImportant;

        OrchestraBook OrchestraData
        {
            get
            {
                if (orchestraBook == null)
                {
                    orchestraBook = new OrchestraBook(preview ? null : System.IO.Path.Combine(Library.Folder, "orchestra.bin"));
                    Closed += delegate { orchestraBook.Flush(); };
                }
                return orchestraBook;
            }
        }

        void OrchestraState(Phase next)
        {
            if (shut || trial != null) return;
            if (next == Phase.Running && !OrchestraApplies(current)) next = Phase.Off;
            if (orchestraBook == null && next != Phase.Running) return;
            OrchestraData.State(next, current, DateTime.UtcNow);
            if (next == Phase.Running && OrchestraData.Current != null)
            {
                orchestraPicked = null;
                orchestraHistory = false;
            }
        }

        void OrchestraEvent(int profile, int strategy, int result)
        {
            if (shut || phase != Phase.Running || trial != null || orchestraBook == null) return;
            orchestraBook.Add(DateTime.UtcNow, profile, strategy, result);
        }

        bool OrchestraEditable { get { return !Locked && !testing && !installing; } }

        string OrchestraLock
        {
            get
            {
                if (trial != null) return "Дождись завершения подбора стратегий.";
                if (testing) return "Дождись завершения BlockCheck.";
                if (installing) return "Дождись установки ядра.";
                return "Чтобы изменить пресет, сначала останови модуль.";
            }
        }

        T OrchestraEdit<T>(T control) where T : FrameworkElement
        {
            if (!OrchestraEditable)
            {
                control.IsEnabled = false;
                control.ToolTip = OrchestraLock;
                ToolTipService.SetShowOnDisabled(control, true);
            }
            return control;
        }

        // Every mutation goes through the same full preset validation as the
        // regular editors, including exclusion of a preset's last active service.
        bool OrchestraChange(Preset owner, Action<Preset> edit)
        {
            if (!OrchestraEditable || owner != current) return false;
            Preset candidate = owner.Copy();
            edit(candidate);
            string issue = Profiles.Validate(candidate);
            if (issue != null)
            {
                RefreshPage();
                Notice(issue);
                return false;
            }
            edit(owner);
            Save();
            return true;
        }

        // One subscription per visible view. The dispatcher can receive bursts
        // while a different page is open. Never rebuild a search box per event.
        void OrchestraObserve(FrameworkElement view, Action refresh, bool clock = false)
        {
            bool editable = OrchestraEditable, runningChecks = testing;
            long previous = -1;
            EventHandler tick = delegate
            {
                if (!view.IsVisible || shut) return;
                if (editable != OrchestraEditable || runningChecks != testing) { RefreshPage(); return; }
                var run = OrchestraData.Current;
                if (run == null || (!clock && previous == run.Total.Events)) return;
                previous = run.Total.Events;
                refresh();
            };
            view.Loaded += delegate { pulse.Tick += tick; };
            view.Unloaded += delegate { pulse.Tick -= tick; };
        }

        StackPanel OrchestraHead(string selected)
        {
            var tabs = new WrapPanel();
            string[] routes = { "orchestra", "orchsites", "orchsettings" };
            string[] names = { "Обзор", "Сайты и стратегии", "Настройки" };
            for (int i = 0; i < names.Length; i++)
            {
                string route = routes[i];
                bool chosen = selected == route;
                var stripe = Box(null, 0, chosen ? "accent" : "Transparent", 2);
                stripe.Height = 3;
                stripe.Width = 22;
                stripe.HorizontalAlignment = HorizontalAlignment.Center;
                var tab = Tap(Stack(Gap(Txt(names[i], 14, chosen ? "ink" : "sub", chosen), 10, 4, 10, 7), stripe),
                    delegate { orchestraHistory = false; orchestraPicked = null; Go(route); }, names[i], "Transparent");
                tabs.Children.Add(Gap(tab, 0, 0, 10));
            }
            var back = Btn(orchestraHistory && selected == "orchestra" ? "К обзору" : "История запусков", delegate
            {
                orchestraHistory = !(orchestraHistory && selected == "orchestra");
                orchestraPicked = null;
                Go("orchestra");
            }, false, orchestraHistory && selected == "orchestra" ? "\uE72B" : "\uE81C");
            string heading = selected == "orchsites" ? "Сайты оркестратора" : selected == "orchsettings" ? "Настройки оркестратора" : "Оркестратор";
            return Stack(Row(Heading(heading), back), Gap(tabs, -9, 0, 0, 15));
        }

        static string OrchestraName(int profile)
        {
            if (profile < 0) return "Прочие сайты";
            var service = Catalog.Items[profile];
            return service.Group == "YouTube" || service.Group == "Discord" || service.Group == "GitHub"
                ? service.Group + " · " + service.Title : service.Title;
        }

        FrameworkElement OrchestraPage()
        {
            var root = OrchestraHead("orchestra");
            if (orchestraHistory)
            {
                OrchestraHistoryView(root);
                return root;
            }

            var run = OrchestraData.Latest;
            var status = Txt("", 18, "ink", true);
            var info = Txt("", 13, "sub");
            bool enabled = !String.IsNullOrEmpty(current.Orchestra);
            bool covered = OrchestraHasSites(current);
            bool on = phase == Phase.Running;
            bool available = HasEngine();
            bool wait = phase == Phase.Starting || phase == Phase.Stopping;
            string color = trial != null || wait ? "warn" : phase == Phase.Error ? "bad" :
                !covered ? "warn" : on && enabled ? "green" : enabled ? "accent" : "sub";
            var owner = current;
            string action = wait ? Status() : on ? "Остановить модуль" : !covered ? "Выбрать сайты" : !available ? "К установке" :
                enabled ? "Запустить" : "Включить и запустить";
            var go = Btn(action, delegate
            {
                if (trial != null || testing || installing || owner != current) return;
                if (!on && !covered) { Go("orchsites"); return; }
                if (!on && !available) { Go("home"); return; }
                if (preview || (phase == Phase.Running) != on) return;
                if (!on && !enabled && !OrchestraEnable(owner, true)) return;
                ToggleCore();
            }, !on, on ? "\uE71A" : !available ? "\uE896" : "\uE768");
            go.IsEnabled = !wait && !testing && !installing && trial == null && (!preview || (!on && (!available || !covered)));
            go.Padding = new Thickness(15, 9, 15, 9);
            var names = Txt("Пресет «" + owner.Name + "»", 12.5, "sub");
            var orb = Box(Glyph("\uE9D9", 23, color), 11, "card", 24);
            orb.VerticalAlignment = VerticalAlignment.Center;
            var header = new DockPanel();
            header.Children.Add(Gap(orb, 0, 0, 15));
            header.Children.Add(Row(Stack(names, Gap(status, 0, 2)), Gap(go, 16)));
            var hero = Box(Stack(header, Gap(info, 0, 11)), 17);
            var tint = ((SolidColorBrush)B("card")).Color;
            var brush = new LinearGradientBrush(tint, tint, 0);
            brush.GradientStops[0].Color = ((SolidColorBrush)B(color == "green" ?
                data.Light ? "#D5FAEC" : "#1E5043" : "active")).Color;
            hero.Background = brush;
            root.Children.Add(hero);

            var draft = OrchestraDraftFor(owner);
            int[] pool = draft.Pool;
            var sequence = PButton(Row(Stack(POne("Стратегий в очереди   " +
                pool.Length + "   ·   Порог сбоев   " + draft.Threshold, 13, "ink", true),
                Gap(POne(String.Join("   →   ", pool.Select(i => Catalog.Names[i])), 12.5, "sub"), 0, 4)),
                Line(Gap(Txt("Настроить", 13, "accent"), 16, 0, 9), PIcon("\uE76C", "accent", 11))),
                "Настроить оркестратор", () => Go("orchsettings"), "card", 7, 16, 10);
            sequence.ToolTip = String.Join("   →   ", pool.Select(i => Catalog.Names[i]));
            root.Children.Add(Gap(sequence, 0, 6, 0, 2));

            Action update = delegate
            {
                status.Text = trial != null ? "Идёт ручной подбор" : wait || phase == Phase.Error ? Status() :
                    !covered ? "Нет сайтов для автоподбора" :
                    on && !enabled ? "Модуль работает без оркестратора" : on ?
                    (run != null && run.Total.Events > 0 ? "Автоподбор работает" : "Ожидаем подключения") :
                    enabled ? "Готов к запуску" : "Автоподбор выключен";
                info.Text = testing || installing || trial != null ? OrchestraLock :
                    wait || phase == Phase.Error ? fault :
                    !covered ? "Включи профиль с общей стратегией или добавь сайт вне исключений и своих правил." :
                    on && !enabled ? "Останови модуль, чтобы включить автоподбор в этом пресете." :
                    !available && !on ? "Установи ядро на главной странице. Настройки уже доступны." :
                    on ? "Открывай сайты как обычно. Для каждого имени сайта ядро подбирает стратегию по ходу обмена данными." :
                    "При сбоях HTTPS ядро само меняет стратегию для проблемного сайта. Закреплённые стратегии остаются в силе.";
            };
            update();
            OrchestraDashboard(root, run, update);
            return root;
        }

        void OrchestraHistoryView(StackPanel root)
        {
            var book = OrchestraData;
            if (orchestraPicked != null && book.Runs.Contains(orchestraPicked))
            {
                var run = orchestraPicked;
                var back = Btn("Все запуски", delegate { orchestraPicked = null; Go("orchestra"); }, false, "\uE72B");
                root.Children.Add(Row(Stack(Txt(run.Name, 17, "ink", true),
                    Gap(Txt(OrchestraTime(run), 13, "sub"), 0, 4)), back));
                root.Children.Add(Gap(Txt(String.Join("   →   ", run.Pool.Select(i => Catalog.Names[i])), 13, "sub"), 0, 8));
                OrchestraDashboard(root, run, delegate { });
                return;
            }
            var clear = Btn("Убрать завершённые", delegate
            {
                if (!preview && !Confirm("Очистить историю?", "События завершённых запусков исчезнут из окна. Рекомендации сохранятся.")) return;
                book.ForgetCompleted();
                RefreshPage();
            }, false, "\uE74D");
            clear.IsEnabled = book.Runs.Any(r => r != book.Current);
            root.Children.Add(Row(Txt("История запусков", 19, "ink", true), clear));
            root.Children.Add(Gap(Txt("Здесь остаются последние 10 запусков и до 500 событий каждого. При закрытии окна история очищается.", 13, "sub"), 0, 9, 0, 16));
            if (book.Runs.Count == 0) root.Children.Add(Box(Txt("Оркестратор ещё не запускался.", 14, "sub")));
            var currentStats = POne("", 13, "sub");
            foreach (var run in book.Runs)
            {
                var summary = run == book.Current ? currentStats : POne("", 13, "sub");
                summary.Text = OrchestraSummary(run);
                var item = PButton(Row(Stack(POne(run.Name, 15, "ink", true),
                    Gap(POne(OrchestraTime(run), 12.5, run.End.HasValue ? "sub" : "green"), 0, 3)),
                    Line(summary, Gap(PIcon("\uE76C", "accent", 12), 14))),
                    "Открыть запуск " + OrchestraTime(run), delegate
                    {
                        orchestraPicked = run;
                        Go("orchestra");
                    }, "card", 7, 14, 12);
                root.Children.Add(Gap(item, 0, 0, 0, 6));
            }
            OrchestraObserve(root, delegate { currentStats.Text = OrchestraSummary(book.Current); });
        }

        static string OrchestraSummary(OrchestraRun run)
        {
            var total = run.Total;
            return total.Events == 0 ? "Нет событий" : "Событий " + total.Events + "    ·    Ответы " + total.Share;
        }

        static string OrchestraTime(OrchestraRun run)
        {
            return run.Start.ToLocalTime().ToString("dd.MM   HH:mm:ss") + (run.End.HasValue ?
                "   —   " + run.End.Value.ToLocalTime().ToString("HH:mm:ss") : "   ·   Идёт сейчас");
        }
    }
}
