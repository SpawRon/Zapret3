using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Z3
{
    internal partial class Shell
    {
        // ZapretGUI strategy_list/motion.py, 9a62930. Smoothstep is a cubic
        // Bezier with linear time. WPF owns the clock only during the fade.
        void PFade(UIElement target, double end, int ms, double? start = null)
        {
            double from = start ?? target.Opacity;
            target.Opacity = end;
            if (data.DisableMotion || !SystemParameters.ClientAreaAnimation || from == end)
            {
                target.BeginAnimation(OpacityProperty, null);
                return;
            }
            var anim = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            anim.KeyFrames.Add(new SplineDoubleKeyFrame(end, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),
                new KeySpline(1.0 / 3, 0, 2.0 / 3, 1)));
            target.BeginAnimation(OpacityProperty, anim);
        }

        // Reserve space for the hover tools so a long name never jumps on focus.
        // Tab reveals them as well, without stealing focus from the item.
        FrameworkElement PTile(Button item, FrameworkElement tools, bool show, string color,
                               bool active = false, bool changed = false, int radius = 9)
        {
            var activeFill = Box(null, 0, "active", radius);
            activeFill.Opacity = active ? 1 : 0;
            activeFill.IsHitTestVisible = false;
            var grid = new Grid { Background = System.Windows.Media.Brushes.Transparent };
            grid.Children.Add(activeFill);
            if (changed) PFade(activeFill, active ? 1 : 0, active ? 200 : 240, active ? 0 : 1);
            var hover = Box(null, 0, data.Light ? "#10000000" : "#10FFFFFF", radius);
            hover.IsHitTestVisible = false;
            hover.Opacity = 0;
            grid.Children.Add(hover);
            tools.IsHitTestVisible = show;
            tools.Opacity = show ? 1 : 0;
            tools.HorizontalAlignment = HorizontalAlignment.Right;
            var strip = Row(item, tools);
            grid.Children.Add(strip);
            Action reveal = delegate
            {
                bool over = grid.IsMouseOver || grid.IsKeyboardFocusWithin;
                PFade(hover, over ? 1 : 0, over ? 90 : 180);
                if (show) return;
                tools.IsHitTestVisible = over;
                PFade(tools, over ? 1 : 0, over ? 90 : 180);
            };
            grid.MouseEnter += delegate { reveal(); };
            grid.MouseLeave += delegate { reveal(); };
            grid.IsKeyboardFocusWithinChanged += delegate { reveal(); };
            return Box(grid, 0, color, radius);
        }

        Button PTool(string glyph, string title, Action run, bool selected = false)
        {
            var tool = Btn("", run, selected, glyph);
            tool.Width = 38;
            tool.Height = 33;
            tool.Padding = new Thickness(0);
            tool.ToolTip = title;
            AutomationProperties.SetName(tool, title);
            return tool;
        }
    }
}
