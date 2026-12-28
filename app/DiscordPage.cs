using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Z3
{
    internal sealed class DiscordDraft
    {
        internal static readonly string[] Files = {
            "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "browser.exe", "opera.exe",
            "discord.exe", "discordptb.exe", "discordcanary.exe", "vesktop.exe"
        };
        internal static readonly string[] Titles = {
            "Chrome", "Edge", "Firefox", "Brave", "Яндекс Браузер", "Opera",
            "Discord", "Discord PTB", "Discord Canary", "Vesktop"
        };

        internal int Method;
        internal readonly HashSet<string> Selected;
        internal DiscordDraft(Preset preset)
        {
            Method = preset.Voice;
            string names = Profiles.NormalizeApps(preset.VoiceApps);
            Selected = new HashSet<string>((names.Length == 0 ? Files[0] : names).Split(','));
        }

        internal static bool Allowed(Preset preset, string exe)
        {
            return Profiles.NormalizeApps(preset.Apps).Split(',').Contains(exe) == preset.OnlyApps;
        }

        internal string Conflict(Preset preset)
        {
            if (Method == 0) return "";
            return string.Join(", ", Enumerable.Range(0, Files.Length)
                .Where(i => Selected.Contains(Files[i]) && !Allowed(preset, Files[i])).Select(i => Titles[i]));
        }

        internal bool Changed(Preset preset)
        {
            return Method != preset.Voice || Method > 0 && !Selected.SetEquals(new DiscordDraft(preset).Selected);
        }

        // Separate means Discord HTTPS in the chosen programs, plus voice setup.
        // Never widen the working preset's application filters or turn on other services.
        internal Preset Plan(Preset source, bool separate)
        {
            if (Method < 0 || Method >= Catalog.VoiceNames.Length ||
                (Method == 0 && separate) || (Method > 0 && (Selected.Count == 0 || Selected.Except(Files).Any())))
                throw new ArgumentException("Выбери метод и хотя бы одну программу.");
            if (!separate && Conflict(source).Length > 0)
                throw new ArgumentException("Проверь ограничения в разделе «Программы».");

            string apps = Method == 0 ? null : string.Join(",", Files.Where(Selected.Contains));
            var target = source.Copy();
            if (separate)
            {
                target = new Preset("Discord · голос", false, false, source.Strategy)
                    { Apps = apps, OnlyApps = true, Http = 3 };
                for (int i = 0; i < Catalog.Items.Length; i++)
                    target.Set(i, Catalog.Items[i].Group == "Discord" ?
                        (source.Map[i] == '-' ? 'x' : source.Map[i]) : '-');
            }
            target.Voice = Method;
            target.VoiceApps = apps;
            string error = Profiles.Validate(target);
            if (error != null) throw new ArgumentException(error);
            return target;
        }
    }

    internal partial class Shell
    {
        readonly ConditionalWeakTable<Preset, DiscordDraft> discordDrafts =
            new ConditionalWeakTable<Preset, DiscordDraft>();
        partial void AddVoiceMonitor(StackPanel slot);

        void DiscordSave(Preset preset, DiscordDraft draft, bool separate)
        {
            if (preview || preset != current || !PCanEdit()) return;
            Preset plan;
            try { plan = draft.Plan(preset, separate); }
            catch (ArgumentException error) { Notice(error.Message); return; }
            if (separate)
            {
                if (!PRoom(1)) return;
                plan.Name = PFreeName(plan.Name);
                if (!PAskName(plan, "Отдельный пресет Discord",
                    "Выберем новый пресет. Исходный «" + preset.Name + "» останется без изменений.\n\n" +
                    "Только сайты Discord по HTTPS и голос «" + Catalog.VoiceNames[plan.Voice] + "» " +
                    "в выбранных программах (" + plan.Apps + "). Списки и исключения исходного пресета не переносятся.") ||
                    preset != current || !PCanEdit()) return;
                discordDrafts.Remove(preset);
                PInsert(plan);
                return;
            }
            preset.Voice = plan.Voice;
            preset.VoiceApps = plan.VoiceApps;
            discordDrafts.Remove(preset);
            Save();
            RefreshPage();
        }

        // Update the existing controls in place so tab focus and scroll position survive edits.
        Button DiscordOption(string caption, Action click, out Action<bool> paint)
        {
            var check = Glyph("\uE73E", 12, "accent");
            var label = Txt(caption, 13);
            var button = PEditable(Tap(Line(Gap(check, 0, 0, 6), label), click, caption));
            button.Padding = new Thickness(6, 7, 6, 7);
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.MinHeight = 32;
            paint = delegate(bool active)
            {
                button.Background = B(active ? "active" : "raised");
                check.Visibility = active ? Visibility.Visible : Visibility.Hidden;
                label.Foreground = B(active ? "accent" : "ink");
                label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                AutomationProperties.SetItemStatus(button, active ? "Выбрано" : "Не выбрано");
            };
            return button;
        }

        FrameworkElement DiscordVoice(Button power)
        {
            var preset = current;
            var draft = Locked ? new DiscordDraft(preset) :
                discordDrafts.GetValue(preset, p => new DiscordDraft(p));
            var methods = new UniformGrid { Columns = Catalog.VoiceNames.Length, Margin = new Thickness(0, 10, -6, 12) };
            var browsers = new WrapPanel();
            var clients = new WrapPanel();
            var apps = Stack(DiscordAppRow("Браузеры", browsers), DiscordAppRow("Приложения", clients));
            var state = Txt("", 13, "sub");
            var save = PEditable(Btn("Сохранить в текущем", () => DiscordSave(preset, draft, false), true, "\uE73E"));
            var create = PEditable(Btn("Создать пресет Discord", () => DiscordSave(preset, draft, true), false, "\uE710"));
            var reset = PEditable(Btn("Сбросить выбор", delegate
            {
                if (preset != current || !PCanEdit()) return;
                discordDrafts.Remove(preset);
                RefreshPage();
            }));
            var methodPaint = new Action<bool>[Catalog.VoiceNames.Length];
            var appPaint = new Action<bool>[DiscordDraft.Files.Length];
            bool mayStart = power.IsEnabled;
            Action draw = delegate
            {
                for (int n = 0; n < methodPaint.Length; ++n) methodPaint[n](draft.Method == n);
                for (int n = 0; n < appPaint.Length; ++n) appPaint[n](draft.Selected.Contains(DiscordDraft.Files[n]));
                bool changed = draft.Changed(preset);
                string conflict = draft.Conflict(preset);
                bool empty = draft.Method > 0 && draft.Selected.Count == 0;
                bool blocked = conflict.Length != 0;
                apps.IsEnabled = draft.Method > 0 && !Locked;
                create.IsEnabled = !Locked && !empty && draft.Method > 0;
                save.IsEnabled = !Locked && !empty && changed && !blocked;
                reset.Visibility = !Locked && changed ? Visibility.Visible : Visibility.Collapsed;
                power.IsEnabled = mayStart && !changed;
                power.ToolTip = changed ? "Сохрани или сбрось изменения перед запуском." : null;
                ToolTipService.SetShowOnDisabled(power, true);
                state.Foreground = B(blocked || empty ? "warn" : "sub");
                state.Text = blocked ? "Пресет исключает " + conflict +
                    ". Проверь раздел «Программы» или создай отдельный пресет." :
                    Locked ? PLockedMessage :
                    empty ? "Выбери хотя бы одну программу для звонков." :
                    draft.Method == 0 ? (changed ? "После сохранения голосовая обработка отключится." :
                        "Начни с метода «Обычный». Сохрани выбор, затем запусти модуль.") :
                    changed ? "Сохрани изменения или создай отдельный пресет для Discord." :
                    "Выбор сохранён. После запуска заново войди в голосовой канал.";
            };
            for (int i = 0; i < methodPaint.Length; ++i)
            {
                int index = i;
                var method = DiscordOption(Catalog.VoiceNames[i], delegate
                {
                    if (preset != current || !PCanEdit()) return;
                    draft.Method = index;
                    draw();
                }, out methodPaint[i]);
                methods.Children.Add(Gap(method, 0, 0, 6));
            }
            for (int i = 0; i < appPaint.Length; ++i)
            {
                string exe = DiscordDraft.Files[i];
                var app = DiscordOption(DiscordDraft.Titles[i], delegate
                {
                    if (preset != current || !PCanEdit() || draft.Method == 0) return;
                    if (!draft.Selected.Remove(exe)) draft.Selected.Add(exe);
                    draw();
                }, out appPaint[i]);
                app.ToolTip = exe + (DiscordDraft.Allowed(preset, exe) ? "" : " · исключено в текущем пресете");
                (i < 6 ? browsers : clients).Children.Add(Gap(app, 0, 0, 6, 6));
            }
            draw();
            var wave = Line();
            foreach (double h in new double[] { 6, 14, 24, 10, 18, 8 })
                wave.Children.Add(Gap(new Border { Background = B("accent"), Width = 3, Height = h,
                    VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(2) }, 0, 0, 3));
            return Box(Stack(
                Row(Line(Gap(wave, 0, 0, 8), Txt("Голосовые каналы", 18, "ink", true)),
                    Btn("Программы", () => Go("apps"), false, "\uECAA")),
                methods, apps,
                Gap(Txt("Метод действует на служебные пакеты UDP (STUN и Discord Discovery). " +
                    "Он может затронуть другие звонки в том же браузере.", 13, "sub"), 0, 4, 0, 12),
                new Border { Height = 1, Background = B("line") },
                Gap(state, 0, 11, 0, 10), PStrip(save, create, reset)), 17);
        }

        FrameworkElement DiscordAppRow(string caption, WrapPanel options)
        {
            var label = Txt(caption, 13, "ink", true);
            label.Width = 92;
            label.Height = 32;
            label.VerticalAlignment = VerticalAlignment.Top;
            var row = new DockPanel();
            row.Children.Add(Gap(label, 0, 7));
            row.Children.Add(options);
            return row;
        }

        FrameworkElement DiscordPage()
        {
            var power = Btn(phase == Phase.Running ? "Остановить модуль" : "Запустить модуль",
                ToggleCore, phase != Phase.Running, "\uE7E8");
            power.IsEnabled = HasEngine() && !installing && !testing && trial == null &&
                phase != Phase.Starting && phase != Phase.Stopping;
            var open = Btn("Открыть Discord ↗", () => Open("https://discord.com/app"));
            open.ToolTip = "Открыть discord.com/app в браузере по умолчанию";
            var slot = Stack();
            AddVoiceMonitor(slot);
            var title = POne("Discord Web", 27, "ink", true);
            var root = Stack(Row(title, Line(power, Gap(open, 8))),
                Gap(Txt("Пресет «" + current.Name + "»   ·   " + Status() + (current.Voice == 0 ?
                    "   ·   Обработка голоса выключена" : "   ·   Голос «" + Catalog.VoiceNames[current.Voice] + "»"),
                    13, "sub"), 0, 7, 0, 15),
                !HasEngine() ? EnginePanel() : null,
                phase == Phase.Error ? Gap(Txt(fault, 13, "bad"), 0, 0, 0, 12) : null,
                DiscordVoice(power), slot, Section("Доступ к Discord"), DiscordNetwork(), VoiceRoutePanel(),
                Section("Проверка звука"),
                Setting("\uE720", "Поговорите по очереди",
                    "Разреши доступ к микрофону и войди в канал с собеседником. Проверьте, что оба слышите друг друга. " +
                    "Если слышно только в одну сторону, проверьте микрофон, динамики и громкость в Discord.", null),
                Setting("\uE9D9", "Диагностика в Chrome",
                    "До входа в канал открой в новой вкладке chrome://webrtc-internals. " +
                    "Во время разговора посмотри, растут ли счётчики bytesSent и bytesReceived для аудио. " +
                    "В отчёте могут быть личные данные.", Btn("Копировать адрес", DiscordCopy, false, "\uE8C8")));
            return root;
        }

        void DiscordCopy()
        {
            if (preview) return;
            try { Clipboard.SetText("chrome://webrtc-internals"); Notice("Вставь адрес в новую вкладку Chrome."); }
            catch (Exception) { Notice("Буфер обмена занят. Введи chrome://webrtc-internals в Chrome."); }
        }

        readonly DiscordProbe.Report[] discordReports = new DiscordProbe.Report[2];
        readonly string[] discordStamps = { "", "" };
        int discordRoute = -1;
        CancellationTokenSource discordCancel;

        bool CanProbeDiscord()
        {
            return checkingVoice==null && !testing && !installing && trial == null && discordRoute < 0 &&
                phase != Phase.Starting && phase != Phase.Stopping;
        }

        async void DiscordTest(int route)
        {
            if (preview || !CanProbeDiscord()) return;
            bool viaProxy = route == 1;
            string notice = viaProxy ? "Запросы пойдут только через локальный HTTP-прокси Windows. " +
                "Прокси увидит имена серверов." :
                "Запросы пойдут без системного HTTP-прокси. Discord увидит адрес подключения. Сетевой VPN может действовать.";
            if (!Confirm("Проверить " + (viaProxy ? "через прокси?" : "напрямую?"),
                notice + "\n\nБудут два обращения к Discord. Получим адрес шлюза от discord.com и приветствие " +
                "WebSocket от gateway.discord.gg. Без входа в аккаунт, cookies и передачи звука.") ||
                shut || !CanProbeDiscord()) return;
            var start = phase;
            var owner = session;
            var cancel = new CancellationTokenSource();
            EventHandler closed = delegate { cancel.Cancel(); };
            Closed += closed;
            discordCancel = cancel;
            discordRoute = route;
            RefreshPage();
            try
            {
                var report = await Task.Run(() => DiscordProbe.Run(viaProxy, cancel.Token));
                if (shut || cancel.IsCancellationRequested) return;
                if (phase != start || owner != session)
                {
                    Notice("Сеанс изменился. Повтори проверку Discord.");
                    return;
                }
                discordReports[route] = report;
                discordStamps[route] = DateTime.Now.ToString("HH:mm:ss") +
                    (start == Phase.Running ? " · с модулем" : " · без модуля");
                if (page != "discord") Notice("Проверка завершена. Открой Discord Web для сравнения.");
            }
            catch (OperationCanceledException) { }
            catch (Exception) { if (!shut) Notice("Проверка прервалась. Попробуй ещё раз."); }
            finally
            {
                Closed -= closed;
                discordCancel = null;
                cancel.Dispose();
                discordRoute = -1;
                if (!shut && page == "discord") RefreshPage();
            }
        }

        FrameworkElement DiscordNetwork()
        {
            bool local = !preview && DiscordProbe.HasLocalProxy();
            var refresh = Btn("Обновить", RefreshPage, false, "\uE72C");
            var area = Stack(Row(Txt("HTTP 200 означает, что API вернул адрес шлюза. Hello подтверждает связь по WebSocket. " +
                "Эти проверки не подтверждают звук или видео.", 13, "sub"), Gap(refresh, 14)),
                Gap(DiscordRow(Txt("Маршрут", 13, "sub"), Txt("API · HTTPS", 13, "sub"),
                    Txt("Шлюз · WebSocket", 13, "sub"), null), 14, 14, 14, 7));
            for (int i = 0; i < discordReports.Length; ++i)
            {
                int route = i;
                bool busy = discordRoute == route;
                var result = discordReports[i];
                var run = Btn(busy ? "Отменить" : "Проверить", delegate
                {
                    if (discordRoute == route) discordCancel.Cancel();
                    else DiscordTest(route);
                });
                string path = i == 0 ? "Напрямую" : "Через прокси";
                AutomationProperties.SetName(run, (busy ? "Отменить проверку " : "Проверить ") + path.ToLowerInvariant());
                run.IsEnabled = busy || (CanProbeDiscord() && (i == 0 || local));
                var label = Stack(Txt(path, 14, "ink", true), result == null ? null :
                    Gap(Txt(discordStamps[i], 11.5, "sub"), 0, 3));
                area.Children.Add(Gap(Box(DiscordRow(label,
                    DiscordResult(result == null ? null : result.Api, busy),
                    DiscordResult(result == null ? null : result.Gateway, busy), run)), 0, 0, 0, 5));
            }
            if (!local) area.Children.Add(Gap(Txt("Явный локальный HTTP-прокси Windows не найден. " +
                "После подключения нажми «Обновить».", 13, "sub"), 0, 4));
            if (phase == Phase.Running && !DiscordDraft.Allowed(current, "zapret3.exe"))
                area.Children.Add(Gap(Txt("Пресет исключает Запрет 3. Проверка не отражает обработку в браузере.", 13, "warn"), 0, 5));
            if (discordReports.Any(r => r != null && (!r.Api.Success || !r.Gateway.Success)))
                area.Children.Add(Gap(Txt("Если один из ответов не получен, сравни маршруты. " +
                    "В браузере маршрут может отличаться.", 13, "warn"), 0, 5));
            return area;
        }

        FrameworkElement DiscordRow(UIElement path, UIElement api, UIElement gateway, Button run)
        {
            var action = new Border { Child = run, Width = 104, Margin = new Thickness(8, 0, 0, 0) };
            return Row(CheckRow(Gap(new Border { Child = path }, 0, 0, 8),
                Gap(new Border { Child = api }, 0, 0, 8), gateway), action);
        }

        FrameworkElement DiscordResult(DiscordProbe.Result result, bool busy)
        {
            if (busy) return Txt("Проверка…", 13, "accent");
            if (result == null) return Txt("Нет замера", 13, "sub");
            return Stack(Txt(result.Summary, 13, result.Success ? "green" : "bad", true),
                Gap(Txt(result.Milliseconds + " мс", 12, "sub"), 0, 2));
        }
    }
}
