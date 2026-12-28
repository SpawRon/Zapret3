using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Z3
{
    internal partial class Shell
    {
        const string PLockedMessage = "Чтобы изменить пресет, сначала останови обработку.";

        static T PGap<T>(T element, double right = 0, double bottom = 0, double left = 0, double top = 0)
            where T : FrameworkElement
        {
            element.Margin = new Thickness(left, top, right, bottom);
            return element;
        }

        static StackPanel PStack(params UIElement[] children)
        {
            var panel = new StackPanel();
            foreach (var item in children) panel.Children.Add(item);
            return panel;
        }

        static WrapPanel PStrip(params FrameworkElement[] children)
        {
            var panel = new WrapPanel();
            foreach (var item in children)
            {
                item.VerticalAlignment = VerticalAlignment.Center;
                panel.Children.Add(PGap(item, 8, 7));
            }
            return panel;
        }

        TextBlock POne(string text, double size = 13, string color = "ink", bool bold = false)
        {
            var t = Txt(text, size, color, bold);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.TextWrapping = TextWrapping.NoWrap;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            return t;
        }

        TextBlock PIcon(string symbol, string color = "sub", double size = 15)
        {
            var t = POne(symbol, size, color);
            t.FontFamily = new FontFamily("Segoe MDL2 Assets");
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return t;
        }

        StackPanel PHeading(string title)
        {
            var heading = POne(title, 28, "ink", true);
            heading.ToolTip = title;
            var page = PStack(PGap(heading, bottom: 14));
            if (Locked) page.Children.Add(PGap(PLock(), bottom: 12));
            return page;
        }

        FrameworkElement PLock()
        {
            return Line(PGap(PIcon("\uE72E", "accent"), 8), POne(PLockedMessage, 13, "sub"));
        }

        T PEditable<T>(T control) where T : FrameworkElement
        {
            if (Locked)
            {
                control.IsEnabled = false;
                control.ToolTip = PLockedMessage;
                ToolTipService.SetShowOnDisabled(control, true);
            }
            return control;
        }

        bool PCanEdit()
        {
            if (!Locked) return true;
            Notice(PLockedMessage);
            return false;
        }

        // Retain the native Tab, Space and Enter behavior. Only replace the chrome.
        Button PButton(UIElement content, string label, Action click, string background = "Transparent",
                       double radius = 7, double padX = 8, double padY = 5)
        {
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            frame.SetValue(Border.PaddingProperty, new Thickness(padX, padY, padX, padY));
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            frame.AppendChild(presenter);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
            var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BorderBrushProperty, B("line")));
            if (background == "accent") hover.Setters.Add(new Setter(OpacityProperty, .90));
            else hover.Setters.Add(new Setter(Control.BackgroundProperty, B("raised")));
            template.Triggers.Add(hover);
            var focus = new Trigger { Property = IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Control.BorderBrushProperty, B("accent")));
            template.Triggers.Add(focus);
            var press = new Trigger { Property = Button.IsPressedProperty, Value = true };
            press.Setters.Add(new Setter(OpacityProperty, .72));
            template.Triggers.Add(press);
            var disabled = new Trigger { Property = IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(OpacityProperty, .6));
            template.Triggers.Add(disabled);
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.BackgroundProperty,
                background == "Transparent" ? Brushes.Transparent : B(background)));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            var b = new Button { Style = style, Template = template, Content = content,
                Cursor = Cursors.Hand, ToolTip = label, FocusVisualStyle = null };
            AutomationProperties.SetName(b, label);
            b.Click += delegate { click(); };
            return b;
        }

        Button PChip(string text, bool active, Action click)
        {
            var chip = PButton(POne(text, 13, active ? "contrast" : "ink", active), text, click,
                active ? "accent" : "card", 16, 12, 5);
            chip.MinHeight = 30;
            return chip;
        }

        TextBox PSearch(string hint, Action<string> change, string initial = "")
        {
            var search = Field(hint, null);
            AutomationProperties.SetName(search, hint);
            search.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && search.Text.Length != 0)
                {
                    search.Clear();
                    e.Handled = true;
                }
            };
            if (initial.Length != 0) search.Text = initial;
            search.TextChanged += delegate { change(search.Text); };
            return search;
        }

        static bool PMatches(string value, string filter)
        {
            return value.IndexOf(filter.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        FrameworkElement PEmpty(string message)
        {
            return Box(Row(PGap(Txt(message, 14, "sub"), 12), PIcon("\uE721")), 18);
        }

        // Each row has an elastic number of tiles. Group cards can stack independently
        // to use the available space even when one group is expanded and others aren't.
        sealed class PColumns : Panel
        {
            readonly int max;
            readonly double min, gap;
            readonly bool pack;
            public PColumns(int max, double min, double gap, bool pack = false)
            {
                this.max = max;
                this.min = min;
                this.gap = gap;
                this.pack = pack;
            }

            Size Layout(double width, bool measure)
            {
                if (double.IsInfinity(width)) width = max * (min + gap) - gap;
                int count = Math.Max(1, Math.Min(max, (int)((width + gap) / (min + gap))));
                double w = (width - (count - 1) * gap) / count;
                var children = Children.Cast<UIElement>().Where(el => el.Visibility != Visibility.Collapsed).ToArray();
                if (measure)
                    foreach (var child in children) child.Measure(new Size(w, double.PositiveInfinity));
                var bottom = new double[count];
                double rowHeight = 0;
                for (int i = 0; i < children.Length; ++i)
                {
                    int column = pack ? Array.IndexOf(bottom, bottom.Min()) : i % count;
                    if (!pack && column == 0)
                    {
                        rowHeight = 0;
                        for (int j = i; j < Math.Min(i + count, children.Length); ++j)
                            rowHeight = Math.Max(rowHeight, children[j].DesiredSize.Height);
                    }
                    double h = pack ? children[i].DesiredSize.Height : rowHeight;
                    if (!measure) children[i].Arrange(new Rect(column * (w + gap), bottom[column], w, h));
                    bottom[column] += h + gap;
                }
                return new Size(width, Math.Max(0, bottom.Max() - gap));
            }
            protected override Size MeasureOverride(Size size) { return Layout(size.Width, true); }
            protected override Size ArrangeOverride(Size size) { return Layout(size.Width, false); }
        }

        sealed class PToolbar : Panel
        {
            readonly double fieldWidth;
            internal PToolbar(UIElement actions, UIElement search, double width = 266)
            {
                fieldWidth = width;
                Children.Add(actions);
                Children.Add(search);
            }

            protected override Size MeasureOverride(Size available)
            {
                Children[0].Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double w = Children[0].DesiredSize.Width;
                if (double.IsInfinity(available.Width)) available.Width = w + fieldWidth + 8;
                bool multi = w + fieldWidth + 8 > available.Width;
                if (multi) Children[0].Measure(new Size(available.Width, double.PositiveInfinity));
                Children[1].Measure(new Size(multi ? available.Width : fieldWidth, double.PositiveInfinity));
                double a = Children[0].DesiredSize.Height, b = Children[1].DesiredSize.Height;
                return new Size(available.Width, multi ? a + b : Math.Max(a, b));
            }
            protected override Size ArrangeOverride(Size finalSize)
            {
                var a = Children[0].DesiredSize;
                var b = Children[1].DesiredSize;
                bool multi = a.Width + fieldWidth + 8 > finalSize.Width || finalSize.Height >= a.Height + b.Height;
                double right = multi ? 0 : finalSize.Width - fieldWidth;
                Children[0].Arrange(new Rect(0, 0, multi ? finalSize.Width : right, a.Height));
                Children[1].Arrange(new Rect(right, multi ? a.Height : 0, finalSize.Width - right, b.Height));
                return finalSize;
            }
        }
    }
}
