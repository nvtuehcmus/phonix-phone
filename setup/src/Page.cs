using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PhonixPhoneSetup
{
    /// <summary>Một màn hình của bộ cài. Chỉ dựng lại khi <see cref="Key"/> đổi, còn lại chỉ cập nhật số.</summary>
    sealed class Page
    {
        public readonly string Key;
        public readonly int Step;
        public readonly Action<PageBuilder> Build;
        public Page(string key, int step, Action<PageBuilder> build) { Key = key; Step = step; Build = build; }
    }

    /// <summary>
    /// Dựng nội dung một màn hình. Trong chữ: **đậm**, còn ‹chữ trên điện thoại› thì tô màu để dễ dò.
    /// </summary>
    sealed class PageBuilder
    {
        public readonly StackPanel Body = new StackPanel(), Buttons = new StackPanel { Orientation = Orientation.Horizontal };
        public UIElement Picture;
        public readonly List<Action> Live = new List<Action>();
        static readonly Regex marks = new Regex(@"\*\*(.+?)\*\*|‹(.+?)›");

        public static TextBlock Text(string s, double size, Brush color)
        {
            TextBlock t = new TextBlock { FontSize = size, Foreground = color, FontFamily = Look.Font, TextWrapping = TextWrapping.Wrap, LineHeight = Math.Round(size * 1.5) };
            Fill(t, s);
            return t;
        }

        static void Fill(TextBlock t, string s)
        {
            t.Inlines.Clear();
            int at = 0;
            foreach (Match m in marks.Matches(s))
            {
                if (m.Index > at) t.Inlines.Add(new Run(s.Substring(at, m.Index - at)));
                if (m.Groups[1].Success) t.Inlines.Add(new Run(m.Groups[1].Value) { FontFamily = Look.Bold });
                else t.Inlines.Add(new Run(m.Groups[2].Value) { FontFamily = Look.Bold, Foreground = Look.Accent });
                at = m.Index + m.Length;
            }
            if (at < s.Length) t.Inlines.Add(new Run(s.Substring(at)));
        }

        public void H(string s)
        {
            Body.Children.Add(new TextBlock { Text = s, FontSize = 29, FontFamily = Look.Bold, Foreground = Look.Text, TextWrapping = TextWrapping.Wrap, LineHeight = 38, Margin = new Thickness(0, 0, 0, 14) });
        }

        public void P(string s) { Body.Children.Add(With(Text(s, 16, Look.Text), 0, 12)); }
        public void Small(string s) { Body.Children.Add(With(Text(s, 13.5, Look.Dim), 2, 10)); }

        /// <summary>Đoạn chữ tự đổi theo tình trạng.</summary>
        public void Now(Func<string> text, double size = 16)
        {
            TextBlock t = Text("", size, size < 15 ? Look.Dim : Look.Text);
            string shown = null;
            Body.Children.Add(With(t, 0, 10));
            Live.Add(delegate { string s = text() ?? ""; if (s != shown) { shown = s; Fill(t, s); t.Visibility = s.Length > 0 ? Visibility.Visible : Visibility.Collapsed; } });
        }

        static T With<T>(T e, double top, double bottom) where T : FrameworkElement { e.Margin = new Thickness(0, top, 0, bottom); return e; }

        static Grid Row(UIElement mark, UIElement text)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(text, 1);
            g.Children.Add(mark);
            g.Children.Add(text);
            return g;
        }

        public void Steps(params string[] list)
        {
            for (int i = 0; i < list.Length; i++)
            {
                Border n = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Look.Card, BorderBrush = Look.Accent, BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
                n.Child = new TextBlock { Text = (i + 1).ToString(), FontSize = 14, FontFamily = Look.Bold, Foreground = Look.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Body.Children.Add(With(Row(n, With(Text(list[i], 16, Look.Text), 1, 0)), 0, 14));
            }
        }

        public void Card(string s, Brush color)
        {
            Path icon = new Path
            {
                Data = Geometry.Parse(color == Look.Red ? "M10,1 L19.5,18 H0.5 Z M10,7 V12 M10,14.6 V15.6" : "M10,0.8 a9.2,9.2 0 1 0 0.001,0 z M10,9 V14.5 M10,5.2 V6.2"),
                Stroke = color, StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Width = 20, Height = 20, Margin = new Thickness(0, 3, 14, 0), VerticalAlignment = VerticalAlignment.Top
            };
            Body.Children.Add(new Border { Background = Look.Card, BorderBrush = color == Look.Red ? Look.B("#6B3134") : Look.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 13, 18, 13), Margin = new Thickness(0, 4, 0, 14), Child = Row(icon, Text(s, 15, Look.Text)) });
        }

        /// <summary>Thẻ chỉ hiện khi đúng điều kiện, ví dụ chờ đã lâu.</summary>
        public void CardWhen(Func<bool> when, string s)
        {
            Card(s, Look.Dim);
            UIElement e = Body.Children[Body.Children.Count - 1];
            Live.Add(delegate { e.Visibility = when() ? Visibility.Visible : Visibility.Collapsed; });
        }

        /// <summary>Một việc tự đánh dấu xong. Hàm trả true là xong, false là chưa, null là không tự biết được.</summary>
        public void Check(Func<bool?> done, Func<string> text)
        {
            Path tick = new Path { StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = 22, Height = 22, Margin = new Thickness(0, 2, 13, 0), VerticalAlignment = VerticalAlignment.Top };
            TextBlock t = Text("", 15.5, Look.Text);
            Body.Children.Add(With(Row(tick, t), 0, 10));
            bool? shown = null;
            string said = null;
            bool first = true;
            Live.Add(delegate
            {
                bool? d = done();
                string s = text();
                if (first || d != shown)
                {
                    tick.Data = Geometry.Parse(d == true ? "M3,12 l6,6 l10,-13" : d == false ? "M11,2 a9,9 0 1 0 0.001,0 z" : "M6,11 h10");
                    tick.Stroke = d == true ? Look.Done : d == false ? Look.Warn : Look.Dim;
                }
                if (s != said) Fill(t, s);
                shown = d;
                said = s;
                first = false;
            });
        }

        public static Grid Bar(out Border fill)
        {
            Grid g = new Grid { Height = 8 };
            g.Children.Add(new Border { Background = Look.Line, CornerRadius = new CornerRadius(4) });
            fill = new Border { Background = Look.Accent, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            g.Children.Add(fill);
            return g;
        }

        public void Progress(Func<double> part)
        {
            Border fill;
            Grid g = Bar(out fill);
            Body.Children.Add(With(g, 6, 16));
            Live.Add(delegate { fill.Width = Math.Max(0, Math.Min(1, part())) * g.ActualWidth; });
        }

        public void Jobs(Job[] jobs, bool running)
        {
            StackPanel p = new StackPanel();
            foreach (Job each in jobs)
            {
                Job j = each;
                Grid g = new Grid { Margin = new Thickness(0, p.Children.Count == 0 ? 0 : 13, 0, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                TextBlock name = Text(j.Name, 14.5, Look.Text), size = Text("", 13.5, Look.Dim), note = Text("", 12.5, Look.Dim);
                Grid.SetColumn(size, 1);
                size.Margin = new Thickness(12, 0, 0, 0);
                g.Children.Add(name);
                g.Children.Add(size);
                p.Children.Add(g);
                p.Children.Add(note);
                Border fill = null;
                Grid bar = null;
                if (running) { bar = Bar(out fill); bar.Height = 5; bar.Margin = new Thickness(0, 5, 0, 0); p.Children.Add(bar); }
                Live.Add(delegate
                {
                    size.Text = !running ? (j.Total > 1000 ? Disk.Gb(j.Total) : "") : j.Finished ? "xong" : j.Done <= 0 ? "chờ" : (int)(j.Part * 100) + "%";
                    size.Foreground = j.Finished ? Look.Done : Look.Dim;
                    note.Text = j.Note.Length > 0 ? j.Note : "từ " + j.From;
                    if (fill != null) fill.Width = j.Part * bar.ActualWidth;
                });
            }
            Body.Children.Add(new Border { Background = Look.Card, BorderBrush = Look.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 14, 18, 16), Margin = new Thickness(0, 4, 0, 16), Child = p });
        }

        // ------------------------------------------------------------ nút

        static readonly ControlTemplate buttonLook = Template(typeof(Button)), checkLook = CheckTemplate();

        static ControlTemplate Template(Type type)
        {
            FrameworkElementFactory b = new FrameworkElementFactory(typeof(Border));
            b.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            foreach (DependencyProperty p in new[] { Border.BackgroundProperty, Border.BorderBrushProperty, Border.BorderThicknessProperty, Border.PaddingProperty })
                b.SetValue(p, new TemplateBindingExtension(p == Border.PaddingProperty ? Control.PaddingProperty : p == Border.BackgroundProperty ? Control.BackgroundProperty : p == Border.BorderBrushProperty ? Control.BorderBrushProperty : Control.BorderThicknessProperty));
            FrameworkElementFactory c = new FrameworkElementFactory(typeof(ContentPresenter));
            c.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            c.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            b.AppendChild(c);
            ControlTemplate t = new ControlTemplate(type) { VisualTree = b };
            Trigger off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false }, over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4));
            over.Setters.Add(new Setter(UIElement.OpacityProperty, 0.86));
            t.Triggers.Add(over);
            t.Triggers.Add(off);
            return t;
        }

        static ControlTemplate CheckTemplate()
        {
            FrameworkElementFactory row = new FrameworkElementFactory(typeof(DockPanel)), box = new FrameworkElementFactory(typeof(Border), "o"), tick = new FrameworkElementFactory(typeof(Path), "v"), text = new FrameworkElementFactory(typeof(ContentPresenter));
            row.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
            box.SetValue(FrameworkElement.WidthProperty, 24.0);
            box.SetValue(FrameworkElement.HeightProperty, 24.0);
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            box.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            box.SetValue(Border.BorderBrushProperty, Look.Dim);
            box.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            box.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 1, 13, 0));
            box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Top);
            tick.SetValue(Path.DataProperty, Geometry.Parse("M4,10 l4.5,4.5 l8,-9"));
            tick.SetValue(Shape.StrokeProperty, Look.OnAccent);
            tick.SetValue(Shape.StrokeThicknessProperty, 2.6);
            tick.SetValue(UIElement.VisibilityProperty, Visibility.Hidden);
            box.AppendChild(tick);
            row.AppendChild(box);
            row.AppendChild(text);
            ControlTemplate t = new ControlTemplate(typeof(CheckBox)) { VisualTree = row };
            Trigger on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            on.Setters.Add(new Setter(Border.BackgroundProperty, Look.Accent, "o"));
            on.Setters.Add(new Setter(Border.BorderBrushProperty, Look.Accent, "o"));
            on.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "v"));
            t.Triggers.Add(on);
            return t;
        }

        public static Button MakeButton(string text, bool primary, Action click)
        {
            Button b = new Button
            {
                Content = text, Template = buttonLook, FontSize = 15.5, FontFamily = Look.Bold, Cursor = Cursors.Hand, MinHeight = 46, Padding = new Thickness(24, 10, 24, 11),
                Background = primary ? Look.Accent : Look.Card, Foreground = primary ? Look.OnAccent : Look.Text, BorderBrush = primary ? Look.Accent : Look.Grey, BorderThickness = new Thickness(1.2),
                Margin = new Thickness(0, 0, 12, 0), HorizontalContentAlignment = HorizontalAlignment.Center
            };
            b.Click += delegate { click(); };
            return b;
        }

        /// <summary>Nút ở chân trang. Có điều kiện thì mờ đi cho tới khi đủ.</summary>
        public void Button(string text, bool primary, Action click, Func<bool> enabled = null)
        {
            Button b = MakeButton(text, primary, click);
            if (primary) b.IsDefault = true;
            if (enabled != null) Live.Add(delegate { b.IsEnabled = enabled(); });
            Buttons.Children.Add(b);
        }

        public static TextBlock MakeLink(string text, double size, Action click)
        {
            TextBlock t = new TextBlock { Text = text, FontSize = size, FontFamily = Look.Font, Foreground = Look.Dim, TextWrapping = TextWrapping.Wrap, TextDecorations = TextDecorations.Underline, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
            t.MouseLeftButtonUp += delegate { click(); };
            return t;
        }

        public void Link(string text, Action click) { Body.Children.Add(With(MakeLink(text, 13.5, click), 0, 12)); }

        public void LinkWhen(Func<bool> when, string text, Action click)
        {
            Link(text, click);
            UIElement e = Body.Children[Body.Children.Count - 1];
            Live.Add(delegate { e.Visibility = when() ? Visibility.Visible : Visibility.Collapsed; });
        }

        /// <summary>Ô đồng ý.</summary>
        public void Agree(string text, Func<bool> get, Action<bool> set)
        {
            CheckBox c = new CheckBox { Template = checkLook, Content = Text(text, 15.5, Look.Text), IsChecked = get(), Cursor = Cursors.Hand, Margin = new Thickness(0, 4, 0, 14) };
            c.Checked += delegate { set(true); };
            c.Unchecked += delegate { set(false); };
            Body.Children.Add(c);
        }
    }
}
