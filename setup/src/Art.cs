using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace PhonixPhoneSetup
{
    /// <summary>Màu dùng chung.</summary>
    static class Look
    {
        public static readonly Brush Back = B("#12100E"), Rail = B("#0B0908"), Card = B("#1E1915"), Line = B("#352C25"), Text = B("#F8F3EE"), Dim = B("#B3A598"), Grey = B("#5A4D43"),
            Accent = B("#FFB045"), OnAccent = B("#241304"), Done = B("#7DDC9F"), Red = B("#FF5A5F"), Warn = B("#FFE08A"), Teal = B("#20C6C6");
        public static readonly FontFamily Font = new FontFamily("Segoe UI"), Bold = new FontFamily("Segoe UI Semibold, Segoe UI");

        public static Brush B(string hex)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }

    enum Cable { None, In, Plugging, Unplugging }

    [Flags]
    enum Keys { None = 0, VolumeUp = 1, VolumeDown = 2, Power = 4 }

    /// <summary>
    /// Hình minh họa: một chiếc điện thoại nhìn thẳng, phím ở cạnh phải như Galaxy A03s.
    /// Vẽ bằng nét nên phóng to không vỡ, và không dùng hình của hãng nào.
    /// </summary>
    static class Art
    {
        const double PhoneX = 34, PhoneY = 26, PhoneW = 176, PhoneH = 372, ScreenW = 160, ScreenH = 332;

        static T At<T>(Canvas c, T e, double x, double y) where T : UIElement
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            c.Children.Add(e);
            return e;
        }

        static Rectangle Box(double w, double h, double r, Brush fill, Brush line = null, double width = 1)
        {
            return new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r, Fill = fill, Stroke = line, StrokeThickness = line == null ? 0 : width };
        }

        static TextBlock T(string s, double size, Brush b, bool bold = false, double width = 0, TextAlignment align = TextAlignment.Left)
        {
            TextBlock t = new TextBlock { Text = s, FontSize = size, Foreground = b, FontFamily = bold ? Look.Bold : Look.Font, TextWrapping = TextWrapping.Wrap, TextAlignment = align };
            if (width > 0) t.Width = width;
            return t;
        }

        static void Pulse(UIElement e, double from, double to, double seconds)
        {
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
        }

        /// <summary>Điện thoại hoàn chỉnh. <paramref name="hold"/> là số giây cần giữ phím, 0 là không có đồng hồ.</summary>
        public static UIElement Phone(UIElement screen, Cable cable = Cable.None, Keys keys = Keys.None, int hold = 0, string keyText = null)
        {
            Canvas c = new Canvas { Width = 350, Height = 520 };
            Brush idle = Look.Grey;
            if (keys.HasFlag(Keys.VolumeUp | Keys.VolumeDown)) Key(c, 78, 78, true, idle);
            else
            {
                Key(c, 78, 38, keys.HasFlag(Keys.VolumeUp), idle);
                Key(c, 118, 38, keys.HasFlag(Keys.VolumeDown), idle);
            }
            Key(c, 176, 40, keys.HasFlag(Keys.Power), idle);
            At(c, Box(PhoneW, PhoneH, 26, Look.B("#2A231E"), Look.Grey, 1.5), PhoneX, PhoneY);
            Border glass = new Border { Width = ScreenW, Height = ScreenH, CornerRadius = new CornerRadius(14), Background = Look.B("#050706"), Child = screen, ClipToBounds = true };
            glass.Clip = new RectangleGeometry(new Rect(0, 0, ScreenW, ScreenH), 14, 14);
            At(c, glass, PhoneX + 8, PhoneY + 14);

            double y = 0;
            if (keys.HasFlag(Keys.VolumeUp) && keys.HasFlag(Keys.VolumeDown)) { Callout(c, 117, "Giữ cả hai đầu\ncủa phím dài"); y = 117; }
            else if (keys.HasFlag(Keys.VolumeUp)) { Callout(c, 97, keyText ?? "Tăng âm lượng"); y = 97; }
            else if (keys.HasFlag(Keys.VolumeDown)) { Callout(c, 137, keyText ?? "Giảm âm lượng"); y = 137; }
            if (keys.HasFlag(Keys.Power)) { Callout(c, 196, "Nguồn"); y = 196; }
            if (hold > 0) At(c, Ring(hold), 250, y + 42);
            if (cable != Cable.None) Usb(c, cable);
            return new Viewbox { Child = c, Stretch = Stretch.Uniform, MaxHeight = 560, VerticalAlignment = VerticalAlignment.Top };
        }

        static void Key(Canvas c, double y, double h, bool on, Brush idle)
        {
            double x = PhoneX + PhoneW - 1;
            Rectangle r = At(c, Box(on ? 9 : 5, h + 2, 2.5, on ? Look.Red : idle), x, y);
            if (!on) return;
            Pulse(r, 1, 0.45, 0.6);
            Rectangle halo = At(c, Box(24, h + 14, 10, null, Look.Red, 1.5), x - 7, y - 6);
            Pulse(halo, 0.9, 0.1, 0.6);
        }

        static void Callout(Canvas c, double y, string text)
        {
            double x = PhoneX + PhoneW + 22;
            At(c, new Line { X1 = x, X2 = x + 14, Stroke = Look.Red, StrokeThickness = 1.5 }, 0, y);
            At(c, T(text, 13.5, Look.Text, true, 104), x + 20, y - (text.IndexOf('\n') >= 0 ? 18 : 10));
        }

        /// <summary>Đồng hồ đếm giây chạy lặp lại, để người dùng nhìn mà giữ phím cho đủ lâu.</summary>
        static UIElement Ring(int seconds)
        {
            Grid g = new Grid { Width = 78, Height = 78 };
            g.Children.Add(new Ellipse { Stroke = Look.Line, StrokeThickness = 5 });
            Path arc = new Path { Stroke = Look.Red, StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            g.Children.Add(arc);
            TextBlock n = T("", 26, Look.Text, true);
            n.HorizontalAlignment = HorizontalAlignment.Center;
            n.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(n);
            DateTime start = DateTime.Now;
            Action draw = delegate
            {
                double t = (DateTime.Now - start).TotalSeconds % (seconds + 1.5);
                double part = Math.Min(0.9999, t / seconds), a = part * 2 * Math.PI;
                n.Text = Math.Min(seconds, (int)t + 1).ToString();
                StreamGeometry s = new StreamGeometry();
                using (StreamGeometryContext x = s.Open())
                {
                    x.BeginFigure(new Point(39, 2.5), false, false);
                    x.ArcTo(new Point(39 + 36.5 * Math.Sin(a), 39 - 36.5 * Math.Cos(a)), new Size(36.5, 36.5), 0, part > 0.5, SweepDirection.Clockwise, true, false);
                }
                arc.Data = s;
            };
            draw();
            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            timer.Tick += delegate { draw(); };
            g.Loaded += delegate { start = DateTime.Now; timer.Start(); };
            g.Unloaded += delegate { timer.Stop(); };
            StackPanel p = new StackPanel { Width = 90 };
            p.Children.Add(g);
            p.Children.Add(T("giây", 12, Look.Dim, false, 78, TextAlignment.Center));
            return p;
        }

        static void Usb(Canvas c, Cable state)
        {
            double x = PhoneX + PhoneW / 2, top = PhoneY + PhoneH;
            Canvas plug = new Canvas();
            Brush metal = Look.B("#CBBFB4"), cord = Look.B("#75665A");
            At(plug, Box(18, 9, 2, metal), x - 9, top - (state == Cable.In ? 1 : 0));
            At(plug, Box(28, 24, 5, Look.B("#463B33"), cord), x - 14, top + 8);
            At(plug, new Path { Data = Geometry.Parse("M" + (int)x + "," + (int)(top + 32) + " c0,34 26,40 70,40 c26,0 40,-6 52,-6"), Stroke = cord, StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }, 0, 0);
            c.Children.Add(plug);
            // máy tính xách tay
            At(c, Box(84, 54, 5, Look.B("#2A231E"), cord, 1.5), 252, 414);
            At(c, Box(72, 42, 2, Look.B("#14100D")), 258, 420);
            At(c, new Path { Data = Geometry.Parse("M242,470 h104 l-6,8 h-92 z"), Fill = cord }, 0, 0);
            At(c, new Path { Data = Geometry.Parse("M284,441 l7,7 l13,-14"), Stroke = Look.Done, StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Visibility = state == Cable.In ? Visibility.Visible : Visibility.Hidden }, 0, 0);
            if (state == Cable.In) return;
            bool going = state == Cable.Plugging;
            TranslateTransform move = new TranslateTransform(0, 26);
            plug.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(going ? 34 : 0, going ? 0 : 34, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new CubicEase() });
            string arrow = going ? "M-7,10 L0,0 L7,10 M0,1 V26" : "M-7,16 L0,26 L7,16 M0,25 V0";
            At(c, new Path { Data = Geometry.Parse(arrow), Stroke = Look.Red, StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round }, x - 34, top + 10);
        }

        // ------------------------------------------------------------ những thứ hiện trên màn hình điện thoại

        static Canvas Sheet(string back) { return new Canvas { Width = ScreenW, Height = ScreenH, Background = Look.B(back) }; }

        public static UIElement Off() { return Sheet("#050706"); }

        public static UIElement Home()
        {
            Canvas c = Sheet("#1B3A4B");
            At(c, T("10:24", 26, Brushes.White, false, ScreenW, TextAlignment.Center), 0, 26);
            string[] colors = { "#E8505B", "#F9D56E", "#14B1AB", "#F3ECC2", "#5E8BFF", "#9BDEAC", "#FF9A5A", "#B085F5" };
            for (int i = 0; i < 16; i++) At(c, Box(24, 24, 7, Look.B(colors[i * 3 % 8])), 14 + i % 4 * 36, 160 + i / 4 * 40);
            return c;
        }

        static void Tap(Canvas c, double x, double y, double size = 30)
        {
            Ellipse e = At(c, new Ellipse { Width = size, Height = size, Fill = Look.B("#55FF5A5F"), Stroke = Look.Red, StrokeThickness = 2 }, x - size / 2, y - size / 2);
            Pulse(e, 1, 0.25, 0.5);
        }

        /// <summary>Một trang trong Settings. Dòng có dấu + ở đầu là công tắc đang bật, dấu * là dòng cần chạm.</summary>
        public static UIElement Settings(string title, params string[] rows)
        {
            Canvas c = Sheet("#F5F6F7");
            Brush ink = Look.B("#1A1C1E"), soft = Look.B("#6C7378");
            At(c, T(title, 14.5, ink, true, ScreenW - 24), 12, 20);
            double y = 52;
            foreach (string row in rows)
            {
                bool hit = row.StartsWith("*"), toggle = row.IndexOf('+') >= 0;
                string[] t = row.TrimStart('*', '+').Split('|');
                double h = t.Length > 1 ? 40 : 34;
                At(c, Box(ScreenW - 12, h, 8, hit ? Look.B("#FFE3E4") : Brushes.White, hit ? Look.Red : null, 1.5), 6, y);
                At(c, T(t[0], 10.8, ink, hit, toggle ? 108 : ScreenW - 28), 14, y + (t.Length > 1 ? 5 : 9));
                if (t.Length > 1) At(c, T(t[1], 9, soft, false, ScreenW - 28), 14, y + 21);
                if (toggle)
                {
                    At(c, Box(26, 15, 7.5, Look.B("#2F6BFF")), ScreenW - 40, y + h / 2 - 7.5);
                    At(c, new Ellipse { Width = 11, Height = 11, Fill = Brushes.White }, ScreenW - 27, y + h / 2 - 5.5);
                }
                if (hit) Tap(c, toggle ? ScreenW - 27 : 104, y + h / 2 + 2);
                y += h + 5;
            }
            return c;
        }

        /// <summary>Bảng hỏi của Android. Nút cuối là nút cần bấm.</summary>
        public static UIElement Ask(string title, string body, string check, params string[] buttons)
        {
            Canvas c = Sheet("#33424B");
            double h = check == null ? 128 : 170, top = ScreenH - h - 14;
            At(c, Box(ScreenW - 16, h, 14, Brushes.White), 8, top);
            At(c, T(title, 12, Look.B("#1A1C1E"), true, ScreenW - 40), 20, top + 14);
            At(c, T(body, 9.2, Look.B("#6C7378"), false, ScreenW - 40), 20, top + (title.Length > 18 ? 49 : 34));
            if (check != null)
            {
                At(c, Box(ScreenW - 28, 30, 6, Look.B("#FFE3E4"), Look.Red, 1.5), 14, top + 90);
                At(c, Box(12, 12, 3, Look.B("#2F6BFF")), 20, top + 99);
                At(c, new Path { Data = Geometry.Parse("M23,0 l3,3 l5,-6"), Stroke = Brushes.White, StrokeThickness = 1.6 }, 0, top + 105);
                At(c, T(check, 8.6, Look.B("#1A1C1E"), false, ScreenW - 62), 37, top + 93);
            }
            double w = (ScreenW - 32) / buttons.Length;
            for (int i = 0; i < buttons.Length; i++)
            {
                bool last = i == buttons.Length - 1;
                if (last) At(c, Box(w - 8, 26, 8, Look.B("#FFE3E4"), Look.Red, 1.5), 20 + i * w, top + h - 36);
                At(c, T(buttons[i], 11, Look.B("#2F6BFF"), true, w - 8, TextAlignment.Center), 20 + i * w, top + h - 31);
                if (last) Tap(c, 20 + i * w + w - 8, top + h - 12, 22);
            }
            return c;
        }

        static void Triangle(Canvas c, double x, double y, double w, Brush fill, Brush mark)
        {
            double h = w * 0.88;
            At(c, new Path { Data = Geometry.Parse("M0.5,0.05 L0.98,0.88 L0.02,0.88 Z"), Fill = fill, Stroke = fill, StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round, Stretch = Stretch.Fill, Width = w, Height = h }, x, y);
            At(c, Box(4, h * 0.36, 2, mark), x + w / 2 - 2, y + h * 0.32);
            At(c, new Ellipse { Width = 4.5, Height = 4.5, Fill = mark }, x + w / 2 - 2.25, y + h * 0.76);
        }

        /// <summary>Màn hình xanh "Warning" của Samsung.</summary>
        public static UIElement Warning()
        {
            Canvas c = Sheet("#20C6C6");
            Brush soft = Look.B("#CFF7F7");
            Triangle(c, 62, 30, 36, soft, Look.Teal);
            At(c, T("Warning", 15, soft, false, ScreenW, TextAlignment.Center), 0, 68);
            At(c, T("A custom OS can cause critical problems in phone and installed applications. If you want to download a custom OS, press the volume up key.", 9.2, Brushes.White, false, ScreenW - 20), 10, 98);
            At(c, T("Volume up : Continue\nVolume down : Cancel (reset phone)\nSide key : Show Barcode", 8.8, Brushes.White, false, ScreenW - 20), 10, 172);
            At(c, Box(ScreenW - 20, 1, 0, soft), 10, 218);
            return c;
        }

        public static UIElement Unlock()
        {
            Canvas c = Sheet("#20C6C6");
            Brush soft = Look.B("#CFF7F7");
            At(c, T("Unlock bootloader?", 14.5, soft, false, ScreenW - 20), 10, 26);
            At(c, T("If you unlock the bootloader, you will be able to install custom operating system software on this phone. ... unlocking the bootloader will also delete all personal data from your phone.", 9, Brushes.White, false, ScreenW - 20), 10, 54);
            At(c, Box(ScreenW - 12, 34, 6, null, Look.Red, 2), 6, 144);
            At(c, T("Volume up : Yes\nUnlock bootloader", 9.4, Brushes.White, true, ScreenW - 24), 12, 147);
            At(c, T("Volume down : No\nDo not unlock bootloader", 9.4, soft, false, ScreenW - 24), 12, 186);
            At(c, Box(ScreenW - 20, 1, 0, soft), 10, 222);
            return c;
        }

        public static UIElement Downloading()
        {
            Canvas c = Sheet("#20C6C6");
            At(c, Box(50, 50, 4, Brushes.White), 55, 74);
            At(c, new Path { Data = Geometry.Parse("M80,84 v18 M80,108 l-10,-12 h20 z M68,115 h24"), Stroke = Look.Teal, Fill = Look.Teal, StrokeThickness = 4 }, 0, 0);
            At(c, T("Downloading...", 14, Look.B("#CFF7F7"), false, ScreenW, TextAlignment.Center), 0, 134);
            At(c, T("Do not turn off target", 10, Brushes.White, false, ScreenW, TextAlignment.Center), 0, 160);
            return c;
        }

        public static UIElement Erasing()
        {
            Canvas c = Sheet("#050706");
            At(c, Dots(Look.Teal), 52, 140);
            At(c, T("Erasing...", 13, Brushes.White, false, ScreenW, TextAlignment.Center), 0, 178);
            return c;
        }

        /// <summary>Cảnh báo hiện mỗi lần bật máy sau khi đã mở khóa.</summary>
        public static UIElement BootWarning()
        {
            Canvas c = Sheet("#050706");
            Triangle(c, 58, 84, 44, Look.B("#FFC700"), Brushes.Black);
            At(c, T("This phone is not running Samsung's official software. You may have problems with features or security, and you won't be able to install software updates.", 9.4, Look.B("#FF2A2A"), false, ScreenW - 24, TextAlignment.Center), 12, 138);
            return c;
        }

        static UIElement Dots(Brush b)
        {
            StackPanel p = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < 3; i++)
            {
                Ellipse e = new Ellipse { Width = 10, Height = 10, Fill = b, Margin = new Thickness(4) };
                e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0.2, TimeSpan.FromSeconds(0.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(i * 0.2) });
                p.Children.Add(e);
            }
            return p;
        }

        /// <summary>LineageOS đang bật: chấm tròn chạy qua lại trên một đường cong.</summary>
        public static UIElement Booting()
        {
            Canvas c = Sheet("#050706");
            Brush b = Look.B("#167C80");
            At(c, new Path { Data = Geometry.Parse("M18,172 Q80,148 142,172"), Stroke = b, StrokeThickness = 3.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }, 0, 0);
            Ellipse e = At(c, new Ellipse { Width = 34, Height = 34, Stroke = b, StrokeThickness = 3.5, Fill = Look.B("#050706") }, 63, 143);
            TranslateTransform t = new TranslateTransform();
            e.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-44, 44, TimeSpan.FromSeconds(1.4)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            return c;
        }

        /// <summary>Máy đã sống lại: màn hình trống trơn, chỉ còn phượng hoàng và vài ứng dụng.</summary>
        public static UIElement Reborn()
        {
            Canvas c = Sheet("#2A1511");
            At(c, T("10:24", 30, Look.Text, false, ScreenW, TextAlignment.Center), 0, 30);
            At(c, Logo(118), 21, 104);
            string[] colors = { "#FF9A38", "#FFD05A", "#F8F3EE", "#FF6A45" };
            for (int i = 0; i < 4; i++) At(c, Box(26, 26, 8, Look.B(colors[i])), 13 + i * 36, 284);
            return c;
        }

        public static UIElement Welcome()
        {
            Canvas c = Sheet("#F5F6F7");
            At(c, T("Hi there", 20, Look.B("#1A1C1E"), true, ScreenW - 28), 14, 60);
            At(c, T("English (United States)", 10, Look.B("#6C7378"), false, ScreenW - 28), 14, 92);
            At(c, T("Skip", 11, Look.B("#2F6BFF"), true), 16, ScreenH - 38);
            At(c, Box(58, 26, 13, Look.B("#2F6BFF")), ScreenW - 72, ScreenH - 44);
            At(c, T("Next", 11, Brushes.White, true, 58, TextAlignment.Center), ScreenW - 72, ScreenH - 39);
            Tap(c, 26, ScreenH - 30);
            return c;
        }

        /// <summary>Lần lượt hiện từng hình, mỗi hình vài giây.</summary>
        public static UIElement Series(params UIElement[] list)
        {
            if (list.Length == 1) return list[0];
            Grid g = new Grid();
            foreach (UIElement e in list) { e.Opacity = g.Children.Count == 0 ? 1 : 0; g.Children.Add(e); }
            int now = 0;
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
            t.Tick += delegate
            {
                int next = (now + 1) % list.Length;
                list[now].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromSeconds(0.25)));
                list[next].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(0.25)));
                now = next;
            };
            g.Loaded += delegate { t.Start(); };
            g.Unloaded += delegate { t.Stop(); };
            return g;
        }

        // ------------------------------------------------------------ biểu tượng

        // Con phượng hoàng của Phonix Phone, khung 64 x 64: máy cũ tưởng bỏ đi mà sống lại, ngực là nút nguồn.
        // Số đứng đầu dòng: 2 là vẽ thêm bản lật sang trái (cánh, đuôi), 1 là vẽ một lần.
        static readonly string[] bird =
        {
            "2 #FF4B2E M34.6,50 C37.6,56 43.6,59.6 51.4,58.6 C46.4,55.6 43.6,52 40.6,46.6 Z",
            "2 #FF4B2E M33.4,44 C33.6,28 41.6,13.4 60,3 C59.8,11.4 57.4,17.2 53.4,21.6 C56.4,21 59.2,19.8 62.4,17.4 C61.4,25.8 57,31.6 50.6,35 C53.4,35 56.2,34.4 59.4,32.8 C55.4,41.4 46.2,47.8 33.4,50 Z",
            "2 #FF9A38 M33.4,49 C34,36.4 39.6,26.4 50,18.6 C48.8,25 46.8,29.4 43.8,33.2 C46,32.8 48.2,32 50.6,30.6 C47.8,39.6 41.8,46 33.4,49 Z",
            "1 #FF7A2F M32,48 C26.6,54 28.4,60 32,64 C35.6,60 37.4,54 32,48 Z",
            "1 #FF7A2F M31.6,11.2 C29.4,7.6 26.4,5.4 22.4,4.8 C24.4,8.8 26.8,11.8 30.2,14 Z",
            "1 #FF9A38 M34.4,9.8 C33.8,6 32,2.8 29,0.4 C29,4.8 29.6,8.4 31.4,11.6 Z",
            "1 #FFD05A M29.8,13 C30.2,10.2 32.8,8.6 35.6,9.2 C37.6,9.6 39,10.8 39.6,12.4 L45,15.6 L38.8,16.6 C37,18 36.4,20 36.6,22.6 C36.9,25.6 38.8,28.4 39,33 C39.3,40.6 37,47.6 32,54 C27,47.6 24.7,40.6 25,33 C25.2,27.8 27.4,24.8 28.2,21 C28.8,18.2 29.3,15.8 29.8,13 Z",
            "1 #2A140C M35.08,31.26 A5,5 0 1 1 28.92,31.26 L30.03,32.68 A3.2,3.2 0 1 0 33.97,32.68 Z",
            "1 #2A140C M31.1,29.8 a0.9,0.9 0 0 1 1.8,0 V34.6 a0.9,0.9 0 0 1 -1.8,0 Z"
        };

        public static UIElement Logo(double size)
        {
            Canvas c = new Canvas { Width = 64, Height = 64 };
            foreach (string line in bird)
            {
                string[] p = line.Split(new[] { ' ' }, 3);
                Geometry g = Geometry.Parse(p[2]);
                c.Children.Add(new Path { Data = g, Fill = Look.B(p[1]) });
                if (p[0] == "2") c.Children.Add(new Path { Data = g, Fill = Look.B(p[1]), RenderTransform = new MatrixTransform(-1, 0, 0, 1, 64, 0) });
            }
            return new Viewbox { Width = size, Height = size, Child = c };
        }

        public static byte[] Png(UIElement e, double w, double h, double scale)
        {
            e.Measure(new Size(w, h));
            e.Arrange(new Rect(0, 0, w, h));
            e.UpdateLayout();
            RenderTargetBitmap b = new RenderTargetBitmap((int)Math.Round(w * scale), (int)Math.Round(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            b.Render(e);
            PngBitmapEncoder p = new PngBitmapEncoder();
            p.Frames.Add(BitmapFrame.Create(b));
            using (MemoryStream m = new MemoryStream()) { p.Save(m); return m.ToArray(); }
        }

        public static void SaveIcon(string path)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 256 };
            List<byte[]> images = new List<byte[]>();
            foreach (int s in sizes) images.Add(Png(Logo(s), s, s, 1));
            using (BinaryWriter w = new BinaryWriter(File.Create(path)))
            {
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)sizes.Length);
                int at = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] & 255));
                    w.Write((byte)(sizes[i] & 255));
                    w.Write((short)0);
                    w.Write((short)1);
                    w.Write((short)32);
                    w.Write(images[i].Length);
                    w.Write(at);
                    at += images[i].Length;
                }
                foreach (byte[] i in images) w.Write(i);
            }
        }
    }
}
