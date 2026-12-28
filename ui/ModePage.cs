using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Z3
{
    internal partial class Shell
    {
        FrameworkElement PChoice(string title, string sub, bool selected, Action choose)
        {
            var text = PStack(Txt(title, 14, "ink", true), PGap(Txt(sub, 13, "sub"), top: 4));
            var check = PIcon(selected ? "\uE73E" : "\uECCA", selected ? "accent" : "sub", 18);
            return PEditable(PButton(Row(text, PGap(check, left: 9)), title, choose,
                selected ? "active" : "card", 8, 14, 12));
        }

        FrameworkElement PProtocol(string title, string[] names, int selected, Action<int> choose, Button toggle = null)
        {
            var choices = new WrapPanel();
            for (int i = 0; i < names.Length; ++i)
            {
                int id = i;
                bool active = selected == i;
                var chip = PButton(POne(names[i], 13, active ? "accent" : "ink", active), names[i],
                    () => choose(id), active ? "active" : "raised", 5, 11, 5);
                if (toggle != null && !current.Quic)
                {
                    chip.IsEnabled = false;
                    chip.ToolTip = "Сначала включи QUIC.";
                    ToolTipService.SetShowOnDisabled(chip, true);
                }
                choices.Children.Add(PGap(PEditable(chip), 6, 6));
            }
            return Box(PStack(PGap(Row(POne(title, 14, "ink", true), toggle), bottom: 8), choices), 12);
        }

        void PChooseLimit()
        {
            const string text = "Сколько первых исходящих пакетов с данными обрабатывать в каждом соединении? " +
                "Укажи число от 1 до 32 или 0 для снятия ограничения.";
            string hint = text, value = current.Limit.ToString(CultureInfo.InvariantCulture);
            var preset = current;
            while (PCanEdit() && current == preset)
            {
                value = Prompt("Исходящие пакеты с данными", hint, value);
                if (value == null || !PCanEdit() || current != preset) return;
                int n;
                if (Int32.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out n) && n <= 32)
                {
                    PChange(p => p.Limit = n);
                    return;
                }
                hint = "Введи целое число от 0 до 32. Ноль снимает ограничение.";
            }
        }

        FrameworkElement ModePage()
        {
            var root = PHeading("Настройки DPI");
            root.Children.Add(PGap(Row(POne(current.Name, 16, "ink", true),
                Line(PGap(Btn("Профили", () => Go("profiles"), false, "\uE768"), 8),
                     PGap(Btn("Программы", () => Go("apps"), false, "\uE7F4"), 8),
                     Btn("Списки сайтов", () => Go("domains"), false, "\uE774"))), bottom: 16));
            var modes = new PColumns(2, 255, 9);
            modes.Children.Add(PChoice("Только профили и свои сайты", "Встроенные и свои профили, а также дополнительные домены.",
                !current.All, () => PChange(p => p.All = false)));
            modes.Children.Add(PChoice("Все сайты", "Все домены, кроме исключений и выключенных профилей.",
                current.All, () => PChange(p => p.All = true)));
            root.Children.Add(PGap(modes, bottom: 8));
            root.Children.Add(PGap(PProtocol("HTTP  ·  TCP 80", Catalog.HttpNames,
                current.Http, id => PChange(p => p.Http = id)), bottom: 8));
            var quic = PEditable(Switch(current.Quic, enabled => PChange(p => p.Quic = enabled)));
            AutomationProperties.SetName(quic, (current.Quic ? "Выключить" : "Включить") + " QUIC");
            root.Children.Add(PGap(PProtocol("QUIC  ·  UDP 443", Catalog.UdpNames,
                current.Udp, id => { if (current.Quic) PChange(p => p.Udp = id); }, quic), bottom: 8));
            var limit = new WrapPanel();
            foreach (int n in new[] { 0, 4, 8, 16, 32 })
            {
                var chip = PChip(n == 0 ? "Без лимита" : n.ToString(), current.Limit == n,
                    () => PChange(p => p.Limit = n));
                AutomationProperties.SetName(chip, "Лимит пакетов " + n);
                limit.Children.Add(PGap(PEditable(chip), 5, 4));
            }
            var number = PEditable(Btn("Изменить", PChooseLimit, false, "\uE70F"));
            string detail = current.Limit == 0 ? "Без ограничения по числу пакетов." :
                "Обрабатывать только первые " + current.Limit + " в каждом соединении.";
            root.Children.Add(Box(PStack(Row(PStack(POne("Исходящие пакеты с данными", 14, "ink", true),
                PGap(Txt(detail, 13, "sub"), top: 3)), number), PGap(limit, top: 8)), 12));
            if(!string.IsNullOrEmpty(current.Orchestra))
                root.Children.Add(PGap(Box(Row(Txt("Включён оркестратор. Для профилей без закреплённой стратегии работает пул HTTPS. Здесь можно выбрать базовый вариант на случай отключения автоматики.",13),
                    PGap(Btn("Пул стратегий",()=>Go("orchsettings")),left:12)),14,"active"),top:12));
            root.Children.Add(PGap(POne("Стратегия HTTPS по умолчанию", 19, "ink", true), top: 20, bottom: 6));
            root.Children.Add(PGap(Txt("Для сайтов без собственной стратегии. Сейчас выбрана " +
                Catalog.Names[current.Strategy] + ".", 13, "sub"), bottom: 13));
            root.Children.Add(PStrategyPicker(pModeSearch, current.Strategy, id => PChange(p => p.Strategy = id)));
            return root;
        }
    }
}
