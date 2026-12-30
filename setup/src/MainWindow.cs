using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace PhonixPhoneSetup
{
    /// <summary>
    /// Cửa sổ của bộ cài. Không có luồng "bấm Tiếp" cố định: cứ mỗi nhịp, <see cref="Decide"/> nhìn điện thoại đang thế nào
    /// rồi chọn màn hình cần hiện. Nhờ vậy rút cáp, tắt máy, mở lại bộ cài giữa chừng đều đi tiếp được.
    /// </summary>
    sealed class MainWindow : Window
    {
        static readonly string[] steps = { "Nối điện thoại", "Xem máy", "Tải và chuẩn bị", "Mở khóa máy", "Cài LineageOS" };
        const int Connect = 0, Meet = 1, Get = 2, Open = 3, Write = 4;

        readonly Watcher watcher = new Watcher();
        readonly Flash flash;
        Preparation prep;
        string folder = Program.DefaultFolder;
        /// <summary>chosen: đã bấm hồi sinh máy đang cắm. alive: ghi xong và máy đã lên.</summary>
        bool begun, toolBusy, chosen, alive, agree, unlocking, helping, ownServer, remember;
        string toolError, helpError, cleaned;
        long toolDone;
        int stage;
        DateTime unlockSince, lastSeen;
        Info last;
        /// <summary>Dòng máy không tự lên được nên phải ghi lại. Máy lên được thì bỏ.</summary>
        Model repair;

        readonly Grid content = new Grid { Margin = new Thickness(44, 38, 34, 0) };
        readonly StackPanel rail = new StackPanel(), foot = new StackPanel { Orientation = Orientation.Horizontal };
        readonly TextBlock prepLine = new TextBlock { FontSize = 13, FontFamily = Look.Font, Foreground = Look.Accent, Margin = new Thickness(0, 0, 0, 12), Visibility = Visibility.Collapsed };
        readonly TextBlock phoneLine = new TextBlock { FontSize = 13, FontFamily = Look.Font, Foreground = Look.Dim, TextWrapping = TextWrapping.Wrap };
        readonly Ellipse phoneDot = new Ellipse { Width = 9, Height = 9, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
        List<Action> live = new List<Action>();
        string key, railKey;

        MainWindow()
        {
            flash = new Flash(watcher);
            Title = "Phonix Phone Setup";
            Width = 1080;
            Height = 720;
            MinWidth = 940;
            MinHeight = 640;
            Background = Look.Back;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            FontFamily = Look.Font;
            Content = Frame();
            SourceInitialized += delegate { DarkTitle(); };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (!flash.Busy) return;
                if (flash.Stage == FlashStage.Replug)
                {
                    MessageBoxResult r = MessageBox.Show(this, "Máy chưa cài xong, đang chờ bạn rút cáp cắm lại.\n\nĐóng bây giờ cũng được: lần sau mở bộ cài, cắm máy vào là ghi tiếp. Đóng luôn không?", Title, MessageBoxButton.YesNo);
                    e.Cancel = r != MessageBoxResult.Yes || flash.Stage != FlashStage.Replug;
                    return;
                }
                e.Cancel = true;
                MessageBox.Show(this, "Đang ghi vào điện thoại. Đóng lúc này thì điện thoại chưa dùng được, phải ghi lại từ đầu.\n\nChờ thêm vài phút nhé.", Title);
            };
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);

        void DarkTitle()
        {
            int on = 1;
            try { DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, 4); } catch (DllNotFoundException) { }
        }

        UIElement Frame()
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(248) });
            g.ColumnDefinitions.Add(new ColumnDefinition());

            DockPanel left = new DockPanel { Background = Look.Rail };
            StackPanel head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 26, 16, 30) };
            head.Children.Add(Art.Logo(40));
            head.Children.Add(new TextBlock { Text = "Phonix Phone", FontSize = 20, FontFamily = Look.Bold, Foreground = Look.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 3) });
            DockPanel.SetDock(head, Dock.Top);
            left.Children.Add(head);
            StackPanel bottom = new StackPanel { Margin = new Thickness(26, 0, 16, 24) };
            bottom.Children.Add(prepLine);
            StackPanel line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            line.Children.Add(phoneDot);
            phoneLine.MaxWidth = 170;
            line.Children.Add(phoneLine);
            bottom.Children.Add(line);
            bottom.Children.Add(PageBuilder.MakeLink("Mở nhật ký", 12.5, delegate { if (Log.Path != null && File.Exists(Log.Path)) Shell(Log.Path); }));
            DockPanel.SetDock(bottom, Dock.Bottom);
            left.Children.Add(bottom);
            rail.Margin = new Thickness(24, 0, 12, 0);
            left.Children.Add(rail);
            g.Children.Add(left);

            Grid right = new Grid();
            right.RowDefinitions.Add(new RowDefinition());
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(right, 1);
            right.Children.Add(content);
            foot.Margin = new Thickness(44, 16, 34, 28);
            Grid.SetRow(foot, 1);
            right.Children.Add(foot);
            g.Children.Add(right);
            return g;
        }

        // ------------------------------------------------------------ vòng đời

        public static int Launch(string workFolder)
        {
            Application a = new Application();
            MainWindow w = new MainWindow();
            w.folder = workFolder ?? Home();
            w.remember = workFolder == null;
            Directory.CreateDirectory(w.folder);
            Log.Path = Path.Combine(w.folder, "nhat-ky.txt");
            Log.Write("Phonix Phone Setup {0}, Windows {1}", Program.Version, Environment.OSVersion.Version);
            a.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                Log.Write("lỗi giao diện: {0}", e.Exception);
                e.Handled = true;
            };
            // Đang ghi máy thì xin Windows khoan tắt máy tính.
            a.SessionEnding += delegate(object s, SessionEndingCancelEventArgs e) { if (w.flash.Busy && w.flash.Stage != FlashStage.Replug) e.Cancel = true; };
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            t.Tick += delegate { w.Refresh(true); };
            w.Refresh(false);
            t.Start();
            a.Run(w);
            w.watcher.Stop();
            if (w.prep != null)
            {
                // Chờ công cụ tải dừng hẳn, không để nó chạy ngầm sau khi cửa sổ đã đóng.
                w.prep.Stop();
                for (Stopwatch wait = Stopwatch.StartNew(); w.prep.Running && wait.ElapsedMilliseconds < 5000; ) System.Threading.Thread.Sleep(50);
            }
            // Máy chủ adb do bộ cài bật thì bộ cài tắt; của chương trình khác thì để yên.
            if (w.ownServer) Adb.Run("kill-server", 6000);
            return 0;
        }

        static string NoteFile { get { return Path.Combine(Program.DefaultFolder, "cho-luu.txt"); } }

        /// <summary>Thư mục của lần trước nếu còn, để đang dở thì làm tiếp được. Không có thì chọn ổ đủ chỗ.</summary>
        static string Home()
        {
            try
            {
                string old = File.Exists(NoteFile) ? File.ReadAllText(NoteFile).Trim() : "";
                if (old.Length > 0 && Directory.Exists(old)) return old;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return Disk.Choose(Program.DefaultFolder, Preparation.Space);
        }

        void Remember()
        {
            if (!remember) return;
            try { Directory.CreateDirectory(Program.DefaultFolder); File.WriteAllText(NoteFile, folder); }
            catch (IOException e) { Log.Write("không nhớ được thư mục: {0}", e.Message); }
            catch (UnauthorizedAccessException e) { Log.Write("không nhớ được thư mục: {0}", e.Message); }
        }

        static void Shell(string what)
        {
            try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception) { }
        }

        void Refresh(bool fade)
        {
            PhoneState s = watcher.Now;
            if (s.Info != null) { last = s.Info; lastSeen = DateTime.Now; }
            if (s.Link == Link.Ready && !flash.Busy) Flash.Settle(folder, s.Info);
            Page p = Decide(s);
            if (p.Key != key)
            {
                // Sau dấu # là phần riêng tư (số máy, tên máy, địa chỉ, thư mục), không ghi vào nhật ký.
                if (key != null) Log.Write("màn hình: {0}", p.Key.Split('#')[0]);
                key = p.Key;
                // Đồng ý ở màn hình nào, với máy nào, thì chỉ tính cho đúng màn hình và máy đó.
                agree = false;
                if (!helping) helpError = null;
                Show(p, fade);
            }
            DrawRail(p.Step);
            phoneDot.Fill = s.Link == Link.Ready ? Look.Done : s.Link == Link.None ? Look.Grey : Look.Accent;
            phoneLine.Text = s.Link == Link.None ? "Chưa thấy điện thoại" : s.Link == Link.Ready ? s.Label : s.Link == Link.Download ? "Chế độ Download" : s.Link == Link.Broken ? "Cáp chưa ăn" : char.ToUpper(s.Label[0]) + s.Label.Substring(1);
            // Rút điện thoại ra trong lúc tải thì vẫn tải, nên chỗ này luôn cho thấy tới đâu rồi.
            bool loading = prep != null && prep.Running;
            prepLine.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
            if (loading) prepLine.Text = "Đang tải và chuẩn bị: " + (int)(prep.Progress * 100) + "%";
            foreach (Action a in live) a();
        }

        void Show(Page p, bool fade)
        {
            PageBuilder b = new PageBuilder();
            p.Build(b);
            content.Children.Clear();
            content.ColumnDefinitions.Clear();
            content.ColumnDefinitions.Add(new ColumnDefinition());
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = b.Picture == null ? new GridLength(0) : new GridLength(348) });
            b.Body.MaxWidth = 640;
            b.Body.HorizontalAlignment = HorizontalAlignment.Left;
            ScrollViewer scroll = new ScrollViewer { Content = b.Body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 26, 0), Focusable = false };
            content.Children.Add(scroll);
            if (b.Picture != null)
            {
                Grid.SetColumn(b.Picture, 1);
                content.Children.Add(b.Picture);
            }
            foot.Children.Clear();
            foreach (UIElement e in new List<UIElement>(Each(b.Buttons))) { b.Buttons.Children.Remove(e); foot.Children.Add(e); }
            foot.Visibility = foot.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            live = b.Live;
            if (fade) content.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromSeconds(0.22)));
        }

        static IEnumerable<UIElement> Each(Panel p) { foreach (UIElement e in p.Children) yield return e; }

        void DrawRail(int step)
        {
            string k = step + "|" + alive;
            if (k == railKey) return;
            railKey = k;
            rail.Children.Clear();
            for (int i = 0; i < steps.Length; i++)
            {
                bool done = i < step || alive, now = i == step && !done;
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 20) };
                Border dot = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1.5), BorderBrush = now ? Look.Accent : done ? Look.Done : Look.Grey, Background = now ? Look.Accent : Brushes.Transparent, Margin = new Thickness(0, 0, 13, 0) };
                dot.Child = done
                    ? (UIElement)new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,5 l4,4 l8,-9"), Stroke = Look.Done, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    : new TextBlock { Text = (i + 1).ToString(), FontSize = 13, FontFamily = Look.Bold, Foreground = now ? Look.OnAccent : Look.Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(dot);
                row.Children.Add(new TextBlock { Text = steps[i], FontSize = 15, FontFamily = now ? Look.Bold : Look.Font, Foreground = now ? Look.Text : done ? Look.Text : Look.Dim, VerticalAlignment = VerticalAlignment.Center });
                rail.Children.Add(row);
            }
        }

        // ------------------------------------------------------------ chọn màn hình

        Page Decide(PhoneState s)
        {
            if (!begun) return Hello();
            if (toolError != null) return Trouble("tool-error", Connect, "Chưa tải được công cụ kết nối", toolError, GetTool);
            if (toolBusy || !Adb.Ready) return Tool();
            if (flash.Busy) return flash.Stage == FlashStage.Replug ? Replug() : Writing();
            if (flash.Stage == FlashStage.Failed) return FlashFailed(s);
            if (flash.Stage == FlashStage.Done)
            {
                // Thấy LineageOS đã lên thì tự biết là xong. Điện thoại không cho máy tính nối vào thì người dùng bấm nút.
                if (s.Link == Link.Ready && s.Info.IsLineage) alive = true;
                return alive ? Finished() : FirstBoot();
            }
            if (unlocking) { Page u = Unlocking(s); if (u != null) return u; }

            // Máy tự lên được thì không phải ghi lại nữa. Chưa lên thì xem máy tính có để dấu "đang ghi" không.
            if (s.Link == Link.Ready) repair = null;
            else if (repair == null) repair = Flash.Unfinished(folder);

            // Hãng chưa làm được thì nói luôn, khỏi bắt người dùng gắn driver, bật Gỡ lỗi USB rồi mới từ chối.
            if (!Known.Maybe(s.Brand) && (s.Link == Link.NoDebugging || s.Link == Link.NoDriver || s.Link == Link.Unauthorized)) return OtherBrand(s);
            switch (s.Link)
            {
                case Link.None: return repair != null ? IntoDownload(repair) : Plug();
                case Link.Broken: return s.Seconds > 3 ? Rewire(Connect) : repair != null ? IntoDownload(repair) : Plug();
                case Link.NoDebugging: return Debugging(s);
                case Link.NoDriver: return NoDriver(s, Connect);
                case Link.Unauthorized: return Allow(s, Connect);
                case Link.Offline: return s.Seconds > 12 ? Rewire(Connect) : Waiting("Đang nối với điện thoại…");
                case Link.Many: return Many();
                case Link.Starting: return Waiting("Điện thoại đang khởi động, chờ một chút…");
                case Link.Recovery: return Recovery(s);
                case Link.Download: return repair != null ? Repair(repair) : InDownload();
                case Link.Fastboot: return InFastboot(s);
            }
            Info i = s.Info;
            if (i.IsLineage) return Already(i);
            if (!chosen || Flash.Unfit(i) != null) return Found(i);
            Model m = Known.Find(i.Code);
            return Prepare(m) ?? (i.Unlocked ? AskFlash(i, m) : AskUnlock(i));
        }

        /// <summary>Các màn hình tải và chuẩn bị. Trả null khi bộ cài đã sẵn sàng.</summary>
        Page Prepare(Model m)
        {
            if (prep == null || prep.Model != m)
            {
                if (prep != null && prep.Running) { prep.Stop(); return Waiting("Đang dừng việc tải cũ…"); }
                prep = new Preparation(m, folder);
                cleaned = null;
                if (File.Exists(prep.OutSuper)) prep.Start(true);
            }
            if (prep.Error != null)
                return Trouble("prep-error", Get, "Chưa chuẩn bị xong", prep.Error, prep.Start, delegate(PageBuilder b)
                {
                    b.Link("Lưu chỗ khác", ChangeFolder);
                    if (repair == null) b.Button("Quay lại", false, Back);
                });
            if (prep.Ready) return null;
            if (!prep.Running) return AskDownload(m);
            return repair != null ? Repairing(m) : Preparing();
        }

        // ------------------------------------------------------------ bắt đầu

        Page Hello()
        {
            return new Page("hello", Connect, delegate(PageBuilder b)
            {
                b.H("Hồi sinh điện thoại cũ");
                b.P("Máy cũ lag tới mức khó dùng? Phonix Phone thay phần mềm nặng nề trong máy bằng LineageOS, một bản Android gọn nhẹ. Bạn cắm cáp, bộ cài lo phần còn lại và chỉ từng phím phải bấm, có hình.");
                b.Card("**Hiện làm được:** " + Known.Names + ". Máy khác thì bộ cài chỉ xem rồi báo, không đổi gì trong máy.", Look.Dim);
                b.Card("**Cài là xóa sạch điện thoại.** Trước khi xóa, bộ cài sẽ hỏi bạn.", Look.Dim);
                b.Small("Bấm Bắt đầu thì bộ cài tải công cụ kết nối điện thoại của Google (8 MB), nghĩa là bạn đồng ý với điều khoản Android SDK.");
                b.Link("Đọc điều khoản của Google", delegate { Shell("https://developer.android.com/studio/terms"); });
                b.Picture = Art.Phone(Art.Reborn());
                b.Button("Bắt đầu", true, delegate { begun = true; GetTool(); });
            });
        }

        void GetTool()
        {
            if (toolBusy) return;
            toolError = null;
            toolBusy = true;
            Task.Factory.StartNew(delegate
            {
                try
                {
                    string dir = Path.Combine(folder, "adb"), exe = Path.Combine(dir, "platform-tools", "adb.exe"), zip = Path.Combine(folder, Known.PlatformTools.File);
                    Directory.CreateDirectory(folder);
                    if (!File.Exists(exe))
                    {
                        Download.Get(Known.PlatformTools, zip, delegate(long n) { toolDone = n; }, delegate { return false; });
                        Download.Unzip(zip, dir);
                        Disk.Delete(zip);
                    }
                    Adb.Use(exe, Path.Combine(folder, "adb-home"));
                    if (Adb.Devices() == null) { ownServer = true; Adb.Run("start-server", 20000); }
                    watcher.Start();
                }
                catch (Exception e)
                {
                    Log.Write("lấy adb bị lỗi: {0}", e);
                    toolError = e is SetupException ? e.Message : "Có trục trặc: " + e.Message;
                }
                finally { toolBusy = false; }
            });
        }

        Page Tool()
        {
            return new Page("tool", Connect, delegate(PageBuilder b)
            {
                b.H("Đang tải công cụ kết nối");
                b.Progress(delegate { return (double)toolDone / Known.PlatformTools.Size; });
                b.P("Chỉ vài giây.");
                b.Picture = Art.Phone(Art.Home(), Cable.Plugging);
            });
        }

        Page Trouble(string k, int step, string title, string error, Action retry, Action<PageBuilder> more = null)
        {
            return new Page(k + "#" + error, step, delegate(PageBuilder b)
            {
                b.H(title);
                b.Card(error, Look.Red);
                b.Button("Thử lại", true, retry);
                if (more != null) more(b);
            });
        }

        Page Waiting(string text)
        {
            return new Page("wait#" + text, chosen && prep != null && prep.Ready ? Write : Connect, delegate(PageBuilder b)
            {
                b.H(text);
                b.P("Bộ cài tự đi tiếp khi điện thoại sẵn sàng.");
                b.Picture = Art.Phone(Art.Home(), Cable.In);
            });
        }

        // ------------------------------------------------------------ nối điện thoại

        Page Plug()
        {
            Model unproven = Flash.Unproven(folder);
            return new Page(unproven == null ? "plug" : "plug-unproven", Connect, delegate(PageBuilder b)
            {
                b.H("Cắm điện thoại vào máy tính");
                b.Steps("Bật điện thoại, mở khóa màn hình.", "Cắm cáp USB vào điện thoại và máy tính.");
                b.Small("Bộ cài đang canh cổng USB. Thấy máy là tự qua bước sau.");
                b.CardWhen(delegate { return watcher.Now.Link == Link.None && watcher.Now.Seconds > 25; },
                    "**Cắm rồi mà chưa thấy?** Thử cáp khác trước: nhiều cáp chỉ sạc được, không truyền dữ liệu. Rồi thử cổng USB khác trên máy tính, cổng phía sau máy bàn thường tốt hơn.");
                if (unproven != null) b.Link("Lần trước cài xong mà " + unproven.Name + " không lên được? Ghi lại", delegate { repair = unproven; });
                b.Picture = Art.Phone(Art.Home(), Cable.Plugging);
            });
        }

        Page Rewire(int step)
        {
            return new Page("rewire" + step, step, delegate(PageBuilder b)
            {
                b.H("Rút cáp ra, cắm lại");
                b.Steps("Rút cáp khỏi điện thoại.", "Chờ 3 giây.", "Cắm lại.");
                b.Small("Máy tính thấy có thiết bị cắm vào nhưng chưa nói chuyện được với nó. Cắm lại là thường hết.");
                b.CardWhen(delegate { return watcher.Now.Seconds > 40; }, "**Vẫn vậy?** Khởi động lại điện thoại, hoặc đổi cáp và cổng USB khác.");
                b.Picture = Art.Phone(Art.Home(), Cable.Unplugging);
            });
        }

        Page Many()
        {
            return new Page("many", Connect, delegate(PageBuilder b)
            {
                b.H("Đang cắm nhiều điện thoại");
                b.P("Rút bớt, chỉ để lại máy muốn cài. Như vậy bộ cài không thể làm nhầm máy.");
                b.Picture = Art.Phone(Art.Home(), Cable.In);
            });
        }

        /// <summary>Cách bật Gỡ lỗi USB. Mỗi hãng để một chỗ khác nhau.</summary>
        static string[] DebugWay(string brand)
        {
            string build, options;
            switch (brand)
            {
                case "Samsung":
                    build = "‹About phone› (Thông tin điện thoại), rồi ‹Software information› (Thông tin phần mềm). Chạm **7 lần liên tục** vào ‹Build number› (Số hiệu bản tạo).";
                    options = "Kéo xuống cuối, vào ‹Developer options› (Tùy chọn cho nhà phát triển)";
                    break;
                case "Xiaomi":
                    build = "‹About phone› (Giới thiệu điện thoại). Chạm **7 lần liên tục** vào ‹OS version› hoặc ‹MIUI version›.";
                    options = "Vào ‹Additional settings› (Cài đặt bổ sung), rồi ‹Developer options›";
                    break;
                case "OPPO":
                case "OnePlus":
                    build = "‹About device› (Giới thiệu thiết bị), rồi ‹Version›. Chạm **7 lần liên tục** vào ‹Build number› (Số bản dựng).";
                    options = "Vào ‹Additional settings› hoặc ‹System settings›, rồi ‹Developer options›";
                    break;
                case "vivo":
                    build = "‹About phone›, rồi ‹Software information›. Chạm **7 lần liên tục** vào ‹Software version› (Phiên bản phần mềm).";
                    options = "Vào ‹System management› (Quản lý hệ thống), rồi ‹Developer options›";
                    break;
                default:
                    build = "‹About phone› (Giới thiệu điện thoại). Chạm **7 lần liên tục** vào ‹Build number› (Số bản dựng), ở cuối trang.";
                    options = "Vào ‹System› (Hệ thống), rồi ‹Developer options› (Tùy chọn cho nhà phát triển)";
                    break;
            }
            return new[] { "Mở ‹Settings› (Cài đặt), vào " + build, "Quay lại ‹Settings›. " + options + ".", "Bật ‹USB debugging› (Gỡ lỗi USB), bấm ‹OK›." };
        }

        static UIElement DebugArt(string brand)
        {
            bool s = brand == "Samsung";
            return Art.Series(
                Art.Settings("Settings", "Google", "Digital Wellbeing", "Battery and device care", "Apps", s ? "Tips" : "System", "*About phone"),
                s ? Art.Settings("Software information", "One UI version|5.1", "Android version|13", "Baseband version|A037F", "Kernel version|4.19", "*Build number|chạm 7 lần")
                  : Art.Settings("About phone", "Device name", "Phone number", "Android version", "Kernel version", "*Build number|chạm 7 lần"),
                Art.Settings("Developer options", "Memory", "Bug report", "+Stay awake", "*+USB debugging", "Select mock location"));
        }

        /// <summary>Mới biết hãng, và hãng này chưa có dòng nào làm được.</summary>
        Page OtherBrand(PhoneState s)
        {
            string label = s.Label;
            return new Page("other-brand#" + label, Meet, delegate(PageBuilder b)
            {
                b.H("Thấy " + label + " rồi");
                Sorry(b, "Bộ cài hiện chỉ làm được " + Known.Names + ".", true);
                b.Picture = Art.Phone(Art.Home(), Cable.In);
            });
        }

        Page Debugging(PhoneState s)
        {
            string brand = s.Brand, label = s.Label;
            return new Page("debug#" + brand + label, Connect, delegate(PageBuilder b)
            {
                b.H("Thấy " + label + " rồi. Giờ cho máy tính xem đời máy");
                b.Steps(DebugWay(brand));
                b.Small("Bật xong thì nhìn điện thoại, nó sẽ hỏi bạn có cho phép máy tính này không.");
                b.CardWhen(delegate { return watcher.Now.Seconds > 90; }, "**Bật rồi mà màn hình này vẫn đứng yên?** Rút cáp, cắm lại.");
                b.Picture = Art.Phone(DebugArt(brand), Cable.In);
            });
        }

        Page Allow(PhoneState s, int step)
        {
            return new Page("allow" + step, step, delegate(PageBuilder b)
            {
                b.H("Nhìn điện thoại, bấm Allow");
                b.Steps("Tích ô ‹Always allow from this computer› (Luôn cho phép từ máy tính này).", "Bấm ‹Allow› (Cho phép).");
                b.CardWhen(delegate { return watcher.Now.Seconds > 25; }, "**Không thấy bảng hỏi?** Mở khóa màn hình điện thoại, rồi rút cáp ra cắm lại.");
                b.Picture = Art.Phone(Art.Ask("Allow USB debugging?", "The computer's RSA key fingerprint is: ...", "Always allow from\nthis computer", "Cancel", "Allow"), Cable.In);
            });
        }

        void Help(Func<string> work)
        {
            if (helping) return;
            helping = true;
            helpError = null;
            Task.Factory.StartNew(delegate
            {
                try { helpError = work(); }
                catch (Exception e) { Log.Write("việc phụ bị lỗi: {0}", e); helpError = e is SetupException ? e.Message : "Có trục trặc: " + e.Message; }
                finally { helping = false; }
            });
        }

        Page NoDriver(PhoneState s, int step)
        {
            if (s.Seconds < 15 && !helping && helpError == null) return Waiting("Windows đang nhận điện thoại…");
            string id = s.DeviceId;
            return new Page("no-driver" + step + "#" + id, step, delegate(PageBuilder b)
            {
                b.H("Gắn driver cho điện thoại");
                b.P("Windows có sẵn driver này, chỉ là chưa tự gắn. Bấm nút bên dưới. Windows hỏi quyền thì chọn ‹Yes›.");
                b.Now(delegate { return helping ? "Đang gắn…" : helpError; });
                b.Picture = Art.Phone(Art.Home(), Cable.In);
                b.Button("Gắn driver", true, delegate { Help(delegate { return Drivers.BindAdb(id); }); }, delegate { return !helping; });
            });
        }

        Page Recovery(PhoneState s)
        {
            string serial = s.Serial;
            return new Page("recovery#" + serial, Connect, delegate(PageBuilder b)
            {
                b.H("Điện thoại đang ở màn hình Recovery");
                b.P("Khởi động lại là về bình thường, không mất gì.");
                b.Now(delegate { return helping ? "Đang khởi động lại…" : helpError; });
                b.Button("Khởi động lại giúp tôi", true, delegate { Help(delegate { return Adb.On(serial, "reboot", 15000).Ok ? null : "Chưa được. Trên điện thoại, dùng phím âm lượng chọn Reboot system now rồi bấm phím nguồn."; }); }, delegate { return !helping; });
            });
        }

        Page InFastboot(PhoneState s)
        {
            bool bind = s.DriverBusy;
            string id = s.DeviceId;
            return new Page("fastboot" + bind + "#" + id, Connect, delegate(PageBuilder b)
            {
                b.H("Điện thoại đang ở màn hình fastboot");
                b.P("Đây không phải chỗ để cài. Khởi động lại là về bình thường, không mất gì.");
                if (bind) b.Small("Bộ cài phải gắn driver có sẵn của Windows trước. Windows hỏi quyền thì chọn Yes.");
                b.Now(delegate { return helping ? "Đang khởi động lại…" : helpError; });
                b.Button("Khởi động lại giúp tôi", true, delegate
                {
                    Help(delegate
                    {
                        string e = bind ? Drivers.BindAdb(id) : null;
                        if (e != null) return e;
                        string exe = Path.Combine(Path.GetDirectoryName(Adb.Exe), "fastboot.exe");
                        return Proc.Run(exe, "reboot", 20000).Ok ? null : "Chưa được. Giữ cùng lúc Giảm âm lượng và Nguồn khoảng 8 giây.";
                    });
                }, delegate { return !helping; });
            });
        }

        Page InDownload()
        {
            bool resume = prep != null && prep.Ready && last != null && (DateTime.Now - lastSeen).TotalMinutes < 10 && Flash.Refuse(prep.Model, last) == null;
            return new Page("download" + resume, resume ? Write : Connect, delegate(PageBuilder b)
            {
                b.H("Điện thoại đang ở chế độ Download");
                if (resume)
                {
                    b.P("Máy đã mở khóa, bộ cài cũng sẵn sàng, nên cài tiếp được luôn từ đây.");
                    b.Card("**Cài là xóa sạch những gì đang có trong điện thoại.**", Look.Red);
                    b.Agree("Đây đúng là chiếc " + prep.Model.Name + " vừa nãy. Tôi đồng ý xóa sạch.", delegate { return agree; }, delegate(bool v) { agree = v; });
                    b.Button("Cài tiếp", true, delegate { flash.Start(prep, null); }, delegate { return agree; });
                }
                else b.P("Ở chế độ này bộ cài chưa biết máy đã sẵn sàng hay chưa, nên chưa làm gì cả.");
                b.P("Muốn máy trở lại bình thường: **giữ cùng lúc Giảm âm lượng và Nguồn khoảng 8 giây**, tới khi màn hình tắt.");
                if (!resume)
                    foreach (Model each in Known.All)
                    {
                        Model m = each;
                        b.Link("Máy không tự lên được nữa, và là chiếc " + m.Name + " cài dở lần trước? Ghi lại", delegate { repair = m; });
                    }
                b.Picture = Art.Phone(Art.Downloading(), Cable.In, Keys.VolumeDown | Keys.Power, 8);
            });
        }

        // ------------------------------------------------------------ máy không tự lên được: ghi lại

        /// <summary>Máy không lên thì chỉ còn cách bấm phím đưa nó vào chế độ Download.</summary>
        Page IntoDownload(Model m)
        {
            bool half = Flash.Unfinished(folder) != null;
            return new Page("into-download" + half, Write, delegate(PageBuilder b)
            {
                b.H(half ? "Lần trước ghi chưa xong" : "Ghi lại " + m.Name);
                b.P("Phần khởi động của máy còn nguyên, nên ghi lại là chạy. Đưa " + m.Name + " vào chế độ Download:");
                b.Steps("Rút cáp. Giữ cùng lúc **Giảm âm lượng và Nguồn** khoảng 8 giây, tới khi màn hình tắt.",
                    "Màn hình vừa tắt thì giữ ngay **cả hai đầu của phím âm lượng**, vừa giữ vừa cắm cáp.",
                    "Hiện màn hình xanh có chữ ‹Warning› thì thả ra, rồi bấm **đầu trên** của phím âm lượng **một cái thật nhanh**.");
                b.Small("Máy vẫn lên bình thường thì cứ mở khóa màn hình rồi cắm cáp, bộ cài tự nhận ra.");
                b.Picture = Art.Phone(Art.Series(Art.Off(), Art.Warning(), Art.Downloading()), Cable.Plugging, Keys.VolumeUp | Keys.VolumeDown, 20);
                if (!half) b.Button("Quay lại", false, delegate { repair = null; });
            });
        }

        Page Repair(Model m)
        {
            chosen = true;
            return Prepare(m) ?? new Page("repair", Write, delegate(PageBuilder b)
            {
                b.H("Ghi lại cho xong");
                b.P("Máy chưa tự lên được vì lần trước ghi chưa xong. Phần khởi động còn nguyên, ghi lại một lần là chạy, mất vài phút.");
                b.Card("**Ghi lại là xóa sạch những gì đang có trong điện thoại.** Lúc đang ghi thì đừng rút cáp.", Look.Red);
                b.Agree("Đây đúng là chiếc " + m.Name + " đang cài dở. Tôi đồng ý xóa sạch.", delegate { return agree; }, delegate(bool v) { agree = v; });
                b.Button("Ghi lại", true, delegate { flash.Start(prep, null); }, delegate { return agree; });
                b.Picture = Art.Phone(Art.Downloading(), Cable.In);
            });
        }

        Page Repairing(Model m)
        {
            return new Page("repairing", Get, delegate(PageBuilder b)
            {
                b.H("Lần trước ghi chưa xong. Đang chuẩn bị ghi lại");
                b.Jobs(prep.Jobs, true);
                b.P("Cứ để " + m.Name + " cắm ở đó, màn hình Downloading là đúng rồi. Xong bạn bấm một nút là ghi lại.");
            });
        }

        // ------------------------------------------------------------ xem máy

        static string Battery(Info i) { return i.Battery >= 0 ? ", pin " + i.Battery + "%" : ""; }

        /// <summary>Máy đang cắm là máy gì, hồi sinh được không, được gì mất gì. Tới đây chưa đụng gì vào máy.</summary>
        Page Found(Info i)
        {
            string blocked = Flash.Unfit(i);
            return new Page("found#" + i.Serial + blocked, Meet, delegate(PageBuilder b)
            {
                b.H(i.Title);
                b.P("Android " + i.Android + (i.Samsung ? ", bản " + i.Build : "") + Battery(i) + "." + (blocked == null ? " Máy này hồi sinh được." : ""));
                if (blocked != null) Sorry(b, blocked, Known.Find(i.Code) == null);
                else
                {
                    b.Card("**Được gì:** bỏ hết phần mềm nặng của hãng, thay bằng LineageOS. Máy trống trơn, nhẹ hơn, không có ứng dụng rác.", Look.Dim);
                    b.Card("**Mất gì:** mọi thứ đang có trong máy, bảo hành, Samsung Pay và Thư mục bảo mật. LineageOS không có sẵn CH Play, và đừng trông vào nghe gọi.", Look.Red);
                    b.Small("Bấm nút bên dưới chưa xóa gì cả. Bộ cài tải khoảng 7 GB trước, tới lúc phải xóa thì hỏi lại bạn.");
                    b.Button("Hồi sinh máy này", true, delegate { chosen = true; });
                }
                b.Picture = Art.Phone(Art.Home(), Cable.In);
            });
        }

        Page Already(Info i)
        {
            return new Page("already#" + i.Serial, steps.Length, delegate(PageBuilder b)
            {
                b.H(i.Title);
                b.P("Đang chạy LineageOS " + i.Lineage.Split('-')[0] + Battery(i) + ".");
                b.P("Máy này đã được hồi sinh rồi, không phải làm gì thêm. Rút cáp được rồi.");
                Tidy(b);
                b.Picture = Art.Phone(Art.Reborn(), Cable.In);
            });
        }

        /// <summary>Phần chung khi máy chưa làm được. <paramref name="stranger"/>: dòng máy chưa có trong danh sách.</summary>
        static void Sorry(PageBuilder b, string why, bool stranger)
        {
            b.Card("**Chưa hồi sinh được máy này.** " + why, Look.Warn);
            if (stranger)
            {
                b.P("Bộ cài chỉ nhận những dòng đã chạy thử trên máy thật, vì cài nhầm bản thì máy không lên được. Nó chưa đổi gì trong điện thoại của bạn.");
                b.Link("Xem LineageOS có bản chính thức cho máy này không", delegate { Shell("https://wiki.lineageos.org/devices/"); });
            }
            else b.P("Bộ cài chưa đổi gì trong điện thoại của bạn.");
        }

        void Back() { chosen = false; agree = false; }

        // ------------------------------------------------------------ tải và chuẩn bị

        Page AskDownload(Model m)
        {
            return new Page("ask-download#" + folder, Get, delegate(PageBuilder b)
            {
                b.H("Tải khoảng 7 GB");
                b.Jobs(prep.Jobs, false);
                b.P("Mỗi thứ lấy thẳng từ nơi làm ra nó và được kiểm mã. Ghép xong, bộ cài so từng byte với bản đã chạy thật trên " + m.Name + "; khác một byte là không cài.");
                b.Small("Lưu ở " + folder + ". Cần trống " + Disk.Gb(Preparation.Space) + ", ổ này còn " + Disk.Gb(Disk.Free(folder)) + ". Cài xong thì xóa được.");
                b.Link("Lưu chỗ khác", ChangeFolder);
                b.Button("Đồng ý, tải", true, delegate { Remember(); prep.Start(); });
                if (repair == null) b.Button("Quay lại", false, Back);
            });
        }

        void ChangeFolder()
        {
            using (System.Windows.Forms.FolderBrowserDialog d = new System.Windows.Forms.FolderBrowserDialog { Description = "Chọn ổ hoặc thư mục còn trống ít nhất " + Disk.Gb(Preparation.Space) + ". Phần đã tải ở chỗ cũ sẽ được xóa để trả lại chỗ trống." })
            {
                while (d.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    string old = folder, to = Path.GetFileName(d.SelectedPath) == "PhonixPhoneSetup" ? d.SelectedPath : Path.Combine(d.SelectedPath, "PhonixPhoneSetup"), why = Disk.Problem(to);
                    if (why != null) { MessageBox.Show(this, why, Title); continue; }
                    if (string.Equals(to, old, StringComparison.OrdinalIgnoreCase) || prep != null && prep.Running) return;
                    folder = to;
                    prep = null;
                    Remember();
                    Task.Factory.StartNew(delegate { Log.Write("đổi chỗ lưu, xóa phần đã tải ở chỗ cũ: {0}", Wipe(old) ?? "xong"); });
                    return;
                }
            }
        }

        void Checks(PageBuilder b)
        {
            Func<Info> i = delegate { return watcher.Now.Info ?? last; };
            b.Check(delegate { return i().Accounts < 0 ? (bool?)null : i().Accounts == 0; }, delegate
            {
                return i().Accounts == 0 ? "Đã đăng xuất hết tài khoản."
                    : (i().Accounts > 0 ? "Còn " + i().Accounts + " tài khoản. " : "Đăng xuất tài khoản Google và Samsung. ") + "Vào ‹Settings›, ‹Accounts and backup›, ‹Manage accounts›, chạm từng tài khoản rồi ‹Remove account›. Không gỡ thì xóa xong máy sẽ đòi lại mật khẩu cũ.";
            });
            b.Check(delegate { return i().Unlocked || i().OemAllowed == true; }, delegate { return i().Unlocked || i().OemAllowed == true ? "Đã bật ‹OEM unlocking›." : "Bật ‹OEM unlocking› (Mở khóa OEM) trong ‹Developer options›. Không thấy mục này thì nối WiFi, chờ một lúc rồi xem lại."; });
            b.Check(delegate { return i().Battery >= 50; }, delegate { return "Pin " + i().Battery + "%" + (i().Battery >= 50 ? ", đủ dùng." : ". Cần từ 50% để máy không tắt giữa chừng, cứ cắm cáp cho nó sạc."); });
        }

        Page Preparing()
        {
            return new Page("preparing", Get, delegate(PageBuilder b)
            {
                b.H("Đang tải và chuẩn bị");
                b.Jobs(prep.Jobs, true);
                b.P("**Trong lúc chờ, làm giúp mấy việc trên điện thoại:**");
                b.Check(delegate { return null; }, delegate { return "Chép ảnh, video, danh bạ sang máy khác. Cài xong là mất hết."; });
                Checks(b);
                b.Small("Bộ cài tự đánh dấu khi bạn làm xong.");
            });
        }

        // ------------------------------------------------------------ mở khóa

        // Mở khóa là xóa sạch máy, nên phải chắc là máy này cài được rồi mới cho mở.
        static bool ReadyToUnlock(Info i) { return Flash.Unfit(i) == null && i.OemAllowed == true && i.Accounts <= 0 && i.Battery >= 50; }

        Page AskUnlock(Info i)
        {
            string serial = i.Serial;
            return new Page("ask-unlock#" + serial, Open, delegate(PageBuilder b)
            {
                b.H("Mở khóa máy");
                b.Card("**Bước này xóa sạch điện thoại**: ảnh, tin nhắn, danh bạ, ứng dụng. Không lấy lại được.\nBảo hành, Samsung Pay và Thư mục bảo mật mất vĩnh viễn, kể cả khi sau này cài lại máy gốc.", Look.Red);
                Checks(b);
                b.Agree("Đây là máy của tôi. Tôi đã chép hết thứ cần giữ và đồng ý xóa sạch.", delegate { return agree; }, delegate(bool v) { agree = v; });
                b.Button("Bắt đầu mở khóa", true, delegate
                {
                    if (unlocking) return;
                    unlocking = true;
                    Stage(1);
                    Task.Factory.StartNew(delegate { Adb.Shell(serial, "reboot -p", 15000); });
                }, delegate { Info n = watcher.Now.Info; return agree && n != null && n.Serial == serial && ReadyToUnlock(n); });
                b.Picture = Art.Phone(Art.Unlock(), Cable.In);
            });
        }

        void Stage(int n)
        {
            stage = n;
            if (n == 1) unlockSince = DateTime.Now;
        }

        void Redo() { unlocking = false; }

        /// <summary>
        /// Các bước bấm phím. Máy tính không nhìn thấy điện thoại lúc này nên người dùng tự bấm qua bước,
        /// nhưng cổng USB vẫn cho biết khi máy lỡ vào chế độ Download hay đã khởi động lại.
        /// </summary>
        Page Unlocking(PhoneState s)
        {
            // Máy nối lại sau khi đã tắt, không phải lúc nó đang tắt dở.
            bool fresh = s.Since > unlockSince.AddSeconds(20);
            if (s.Link == Link.Download)
                return new Page("unlock-download", Open, delegate(PageBuilder b)
                {
                    b.H("Bấm hơi nhanh, máy vào chế độ Download");
                    b.P("Không sao cả. **Giữ cùng lúc Giảm âm lượng và Nguồn khoảng 8 giây** tới khi màn hình tắt, rồi thả ra cho máy lên bình thường.");
                    b.P("Máy lên rồi thì bộ cài tự quay lại bước mở khóa.");
                    b.Picture = Art.Phone(Art.Downloading(), Cable.In, Keys.VolumeDown | Keys.Power, 8);
                });
            if (s.Link == Link.Ready && fresh)
            {
                unlocking = false;
                Log.Write("sau bước mở khóa: {0}", s.Info.Unlocked ? "đã mở" : "vẫn khóa");
                return null;
            }
            // Gỡ lỗi USB bị tắt nghĩa là máy đã xóa xong và lên lại, dù người dùng có quên bấm nút trên máy tính.
            if (stage >= 4 || fresh && (s.Link == Link.NoDebugging || s.Link == Link.Unauthorized))
            {
                if (s.Link == Link.Unauthorized) return Allow(s, Open);
                if (s.Link == Link.NoDriver) return NoDriver(s, Open);
                if (s.Link == Link.Offline) return s.Seconds > 12 ? Rewire(Open) : Waiting("Đang nối với điện thoại…");
                if (s.Link == Link.Many) return Many();
                if (s.Link == Link.Fastboot) return InFastboot(s);
                if (s.Link == Link.Starting || s.Link == Link.Recovery) return Waiting("Điện thoại đang khởi động, chờ một chút…");
                if (s.Link == Link.NoDebugging)
                    return new Page("unlock-again-debug", Open, delegate(PageBuilder b)
                    {
                        string[] way = DebugWay("Samsung");
                        b.H("Vào lại máy, bật Gỡ lỗi USB lần nữa");
                        b.Steps("Màn hình chào: bấm ‹Next›, ‹Skip› cho qua hết. Vào WiFi. **Đừng đăng nhập tài khoản nào.**", way[0], way[1], way[2]);
                        b.Picture = Art.Phone(Art.Series(Art.Welcome(), DebugArt("Samsung")), Cable.In);
                    });
            }
            switch (stage)
            {
                case 1:
                    return new Page("unlock1", Open, delegate(PageBuilder b)
                    {
                        b.H("Điện thoại đang tự tắt. Rút cáp ra");
                        b.Steps("Rút cáp khỏi điện thoại, đầu kia cứ để cắm trên máy tính.", "Chờ màn hình tắt hẳn.");
                        b.Small("Máy chưa tự tắt thì tắt bằng tay: giữ phím nguồn, chọn Power off.");
                        b.Picture = Art.Phone(Art.Off(), Cable.Unplugging);
                        b.Button("Đã rút cáp, máy đã tắt", true, delegate { Stage(2); });
                    });
                case 2:
                    return new Page("unlock2", Open, delegate(PageBuilder b)
                    {
                        b.H("Giữ hai phím âm lượng, vừa giữ vừa cắm cáp");
                        b.Steps("Giữ cùng lúc **cả hai đầu** của phím âm lượng, là phím dài ở cạnh phải.", "**Vẫn giữ**, cắm cáp vào điện thoại.", "Giữ tiếp tới khi hiện màn hình xanh có chữ ‹Warning›, có thể lâu tới 20 giây. Thấy rồi thì thả ra.");
                        b.Picture = Art.Phone(Art.Series(Art.Off(), Art.Warning()), Cable.Plugging, Keys.VolumeUp | Keys.VolumeDown, 20);
                        b.Button("Đã thấy màn hình xanh", true, delegate { Stage(3); });
                        b.Button("Máy lên bình thường, làm lại", false, Redo);
                    });
                case 3:
                    return new Page("unlock3", Open, delegate(PageBuilder b)
                    {
                        b.H("Giữ phím tăng âm lượng 10 giây");
                        b.Steps("Chỉ giữ **đầu trên** của phím dài.", "Giữ tới khi màn hình đổi thành ‹Unlock bootloader?›. Thả ra.");
                        b.Card("Phải **giữ lâu**. Bấm nhanh một cái là máy qua chế độ khác, phải làm lại từ đầu.", Look.Warn);
                        b.Picture = Art.Phone(Art.Series(Art.Warning(), Art.Unlock()), Cable.In, Keys.VolumeUp, 10, "Giữ tăng\nâm lượng");
                        b.Button("Đã thấy Unlock bootloader?", true, delegate { Stage(4); });
                        b.Button("Làm lại từ đầu", false, Redo);
                    });
                case 4:
                    return new Page("unlock4", Open, delegate(PageBuilder b)
                    {
                        b.H("Bấm tăng âm lượng một cái để đồng ý");
                        b.Steps("Bấm **đầu trên** của phím dài **một cái**.", "Máy hiện ‹Erasing›, tự xóa rồi khởi động lại. Chờ tới màn hình chào, mất vài phút.");
                        b.Small("Từ giờ mỗi lần bật máy sẽ hiện một cảnh báo chữ đỏ. Đó là bình thường với máy đã mở khóa.");
                        b.CardWhen(delegate { return watcher.Now.Link == Link.Broken && watcher.Now.Seconds > 8; }, "**Máy đã lên màn hình chào rồi?** Rút cáp ra, cắm lại, vì máy tính chưa nói chuyện được với nó.");
                        b.Picture = Art.Phone(Art.Series(Art.Unlock(), Art.Erasing(), Art.BootWarning(), Art.Welcome()), Cable.In, Keys.VolumeUp, 0, "Bấm một cái");
                        b.Button("Làm lại từ đầu", false, Redo);
                    });
            }
            return null;
        }

        // ------------------------------------------------------------ cài LineageOS

        Page AskFlash(Info i, Model m)
        {
            string serial = i.Serial;
            return new Page("ask-flash#" + serial, Write, delegate(PageBuilder b)
            {
                b.H("Sẵn sàng cài LineageOS");
                Func<Info> now = delegate { return watcher.Now.Info ?? last; };
                b.Check(delegate { return now().Code == m.Code; }, delegate { return "Đúng máy " + m.Name + " (" + m.Code + ")."; });
                b.Check(delegate { return now().Build == m.Build; }, delegate { return "Đúng bản " + m.Build + "."; });
                b.Check(delegate { return now().Unlocked; }, delegate { return "Máy đã mở khóa."; });
                b.Check(delegate { return prep.Ready; }, delegate { return "Bộ cài giống từng byte với bản đã chạy thật."; });
                b.Check(delegate { return now().Battery >= 30; }, delegate { return "Pin " + now().Battery + "%" + (now().Battery >= 30 ? "." : ", cần trên 30%."); });
                b.Card("**Cài là xóa sạch những gì đang có trong điện thoại.** Lúc đang ghi thì đừng rút cáp, đừng bấm phím nào.", Look.Red);
                b.Agree("Tôi đồng ý xóa sạch máy này.", delegate { return agree; }, delegate(bool v) { agree = v; });
                b.Now(delegate { return watcher.Now.Info == null ? null : Flash.Refuse(m, watcher.Now.Info); });
                b.Button("Cài ngay", true, delegate { flash.Start(prep, serial); }, delegate { Info n = watcher.Now.Info; return agree && n != null && n.Serial == serial && Flash.Refuse(m, n) == null; });
                b.Picture = Art.Phone(Art.Booting(), Cable.In);
            });
        }

        string FlashText()
        {
            switch (flash.Stage)
            {
                case FlashStage.Checking: return "Kiểm lại file lần cuối…";
                case FlashStage.Rebooting: return "Đang đưa máy vào chế độ Download…";
                case FlashStage.Driver:
                    return flash.FetchingDriver ? "Windows chưa có driver Samsung, bộ cài đang lấy từ Microsoft (5 MB). Windows hỏi quyền thì chọn ‹Yes›." : "Chờ Windows nhận máy…";
                default: return "Đang ghi vào máy, " + (int)(flash.Progress * 100) + "%.";
            }
        }

        Page Writing()
        {
            return new Page("writing", Write, delegate(PageBuilder b)
            {
                b.H("Đang cài. Đừng rút cáp");
                b.Progress(delegate { return flash.Progress; });
                b.Now(FlashText);
                b.P("Đừng bấm phím nào trên điện thoại. Phần ghi mất vài phút, xong thì máy tự khởi động lại.");
                b.Picture = Art.Phone(Art.Downloading(), Cable.In);
            });
        }

        Page Replug()
        {
            return new Page("replug", Write, delegate(PageBuilder b)
            {
                b.H("Rút cáp ra, cắm lại");
                b.Steps("Rút cáp khỏi điện thoại.", "Chờ 3 giây.", "Cắm lại. Bộ cài tự ghi tiếp.");
                b.Small("Máy vẫn ở chế độ Download và không sao cả. Mỗi lần cắm cáp nó chỉ chịu nói chuyện một lần, nên phải cắm lại để thử nữa.");
                b.Picture = Art.Phone(Art.Downloading(), Cable.Unplugging);
            });
        }

        Page FlashFailed(PhoneState s)
        {
            string error = flash.Error ?? "";
            return new Page("flash-failed#" + error, Write, delegate(PageBuilder b)
            {
                b.H("Chưa cài xong");
                b.Card(error, Look.Red);
                b.P("Phần khởi động của máy không bị đụng tới, nên vẫn vào lại chế độ Download và ghi lại được.");
                b.Button("Thử lại", true, delegate
                {
                    // Không ghi ngay: quay về màn hình hỏi, để bạn xác nhận lại đúng máy.
                    if (watcher.Now.Link == Link.Download) repair = prep.Model;
                    if (!prep.Ready) prep.Start(true);
                    flash.Stage = FlashStage.Idle;
                });
                b.Picture = Art.Phone(Art.Downloading(), Cable.In);
            });
        }

        Page FirstBoot()
        {
            return new Page("first-boot", Write, delegate(PageBuilder b)
            {
                b.H("Ghi xong. Máy đang bật LineageOS lần đầu");
                b.P("Máy tự xóa dữ liệu cũ rồi mới bật, nên lần đầu lâu hơn bình thường, có khi hơn 5 phút. Cứ để yên.");
                b.P("Khi nào điện thoại hiện màn hình chào thì bấm nút bên dưới.");
                b.CardWhen(delegate { return watcher.Now.Link == Link.Unauthorized; }, "Điện thoại hỏi ‹Allow USB debugging?› thì bấm ‹Allow›, bộ cài sẽ tự biết là máy đã lên.");
                b.CardWhen(delegate { return (DateTime.Now - flash.Finished).TotalMinutes > 12; }, "**Quá 12 phút mà vẫn chỉ thấy hình tròn chạy?** Giữ cùng lúc Giảm âm lượng và Nguồn khoảng 8 giây cho máy khởi động lại, rồi chờ thêm một lượt nữa.");
                b.CardWhen(delegate { return watcher.Now.Link == Link.Download && watcher.Now.Seconds > 90; }, "**Máy vẫn đứng ở màn hình Downloading?** Giữ cùng lúc Giảm âm lượng và Nguồn khoảng 8 giây cho máy khởi động lại.");
                b.LinkWhen(delegate { return (DateTime.Now - flash.Finished).TotalMinutes > 20; }, "Khởi động lại rồi mà vẫn không lên? Ghi lại", delegate { repair = prep.Model; flash.Stage = FlashStage.Idle; });
                b.Picture = Art.Phone(Art.Series(Art.BootWarning(), Art.Booting(), Art.Welcome()), Cable.In);
                b.Button("Máy lên rồi", true, delegate { alive = true; });
            });
        }

        Page Finished()
        {
            return new Page("finished", Write, delegate(PageBuilder b)
            {
                b.H("Xong rồi, máy cũ đã sống lại!");
                b.P("LineageOS đang chạy trên điện thoại, rút cáp được rồi.");
                b.Steps(
                    "Trên điện thoại, bấm ‹Next›, ‹Skip› cho qua màn hình chào, rồi vào WiFi.",
                    "Cần thêm ứng dụng thì mở trình duyệt trên điện thoại, vào ‹f-droid.org›. Đó là kho ứng dụng miễn phí, dùng thay CH Play.",
                    "Đừng dùng máy này cho ngân hàng hay email chính, vì nó không tự cập nhật bảo mật.");
                b.Small("Không cắm máy tính nữa thì nên tắt ‹USB debugging› trong ‹Developer options›.");
                Tidy(b);
                b.Button("Làm máy khác", false, Again);
                b.Picture = Art.Phone(Art.Reborn());
            });
        }

        /// <summary>Nút dọn mấy GB file tạm, chỉ có khi còn thứ để dọn.</summary>
        void Tidy(PageBuilder b)
        {
            b.Now(delegate { return cleaned; }, 13.5);
            long left = prep != null && prep.Running ? 0 : Leftover();
            if (left > 100000000) b.Button("Dọn " + Disk.Gb(left) + " file tạm", false, Clean, delegate { return cleaned == null; });
        }

        /// <summary>Những file lớn do chính bộ cài tải về và tạo ra còn chiếm bao nhiêu.</summary>
        long Leftover()
        {
            long n = 0;
            try
            {
                foreach (Model m in Known.All)
                    if (Directory.Exists(Path.Combine(folder, m.Code)))
                        foreach (string f in Directory.GetFiles(Path.Combine(folder, m.Code), "*", SearchOption.AllDirectories)) n += new FileInfo(f).Length;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return n;
        }

        /// <summary>Xóa đúng những file đó, không đụng file khác. Trả về câu báo lỗi, hoặc null nếu xong.</summary>
        static string Wipe(string where)
        {
            try
            {
                foreach (Model m in Known.All)
                    if (Directory.Exists(Path.Combine(where, m.Code))) Directory.Delete(Path.Combine(where, m.Code), true);
                return null;
            }
            catch (IOException e) { return e.Message; }
            catch (UnauthorizedAccessException e) { return e.Message; }
        }

        void Clean()
        {
            long n = Leftover();
            string error = Wipe(folder);
            cleaned = error == null ? "Đã dọn " + Disk.Gb(n) + "." : "Chưa dọn được: " + error;
            // File không còn thì lần sau phải chuẩn bị lại từ đầu.
            prep = null;
        }

        void Again()
        {
            Back();
            alive = false;
            flash.Stage = FlashStage.Idle;
            cleaned = null;
            last = null;
            repair = null;
        }

        // ------------------------------------------------------------ vẽ mọi màn hình ra ảnh, để kiểm bằng mắt và làm hình cho trang hướng dẫn

        void Pose(Link link, Info i, string brand = "Samsung")
        {
            watcher.Now = new PhoneState { Link = link, Info = i, Brand = brand, Name = link == Link.NoDebugging && brand == "Samsung" ? "Galaxy A03s" : "", Since = DateTime.Now.AddSeconds(-5) };
        }

        public static int Capture(string dir)
        {
            Directory.CreateDirectory(dir);
            string dummy = Path.Combine(dir, "adb.txt");
            File.WriteAllText(dummy, "");
            Application a = new Application();
            MainWindow w = new MainWindow { folder = @"C:\Users\ban\AppData\Local\PhonixPhoneSetup" };
            Model m = Known.Find("SM-A037F");
            Func<bool, bool, Info> phone = delegate(bool open, bool lineage)
            {
                return new Info { Serial = "x", Code = m.Code, Name = m.Name, Samsung = true, Android = lineage ? "14" : "13", Sdk = 33, Build = m.Build, Vendor = m.Build, Lineage = lineage ? "21.0-20261220" : "", Battery = 82, Accounts = 0, Booted = true, Unlocked = open, OemAllowed = true };
            };
            int n = 0;
            Action<string> shot = delegate(string name)
            {
                w.Refresh(false);
                UIElement root = (UIElement)w.Content;
                Grid host = new Grid { Background = Look.Back };
                w.Content = null;
                host.Children.Add(root);
                Art.Png(host, 1064, 681, 1);
                foreach (Action x in w.live) x();
                File.WriteAllBytes(Path.Combine(dir, (++n).ToString("00") + "-" + name + ".png"), Art.Png(host, 1064, 681, 1.5));
                host.Children.Clear();
                w.Content = root;
                Console.WriteLine("{0:00} {1}", n, name);
            };
            shot("chao");
            w.begun = true;
            Adb.Use(dummy, null);
            w.Pose(Link.None, null); w.watcher.Now.Since = DateTime.Now.AddMinutes(-1); shot("cam-cap");
            w.Pose(Link.Broken, null); shot("cam-lai");
            w.Pose(Link.NoDebugging, null); shot("go-loi-samsung");
            w.Pose(Link.NoDebugging, null, "Xiaomi"); shot("hang-khac");
            w.Pose(Link.Unauthorized, null); shot("cho-phep");
            w.Pose(Link.NoDriver, null); w.watcher.Now.Since = DateTime.Now.AddMinutes(-1); shot("driver");
            w.Pose(Link.Ready, phone(false, false)); shot("xem-may");
            Info other = phone(false, false); other.Code = "SM-G950F"; other.Name = ""; other.Build = "G950FXXU1AQL5"; other.Android = "9"; w.Pose(Link.Ready, other); shot("may-chua-co");
            other = phone(false, false); other.Build = other.Vendor = "A037FXXU5CWA1"; w.Pose(Link.Ready, other); shot("may-ban-cu");
            w.Pose(Link.Ready, phone(false, false)); w.chosen = true; shot("hoi-tai");
            Info busy = phone(false, false); busy.Accounts = 2; busy.OemAllowed = false; w.Pose(Link.Ready, busy);
            w.prep.Running = true; w.prep.Tool.Finished = true; w.prep.Lineage.Done = 802548929; w.prep.Samsung.Done = 2404926945; shot("dang-tai");
            w.prep.Running = false; w.prep.Error = "Không tải được phần mềm gốc từ máy chủ Samsung. Kiểm tra mạng rồi bấm Thử lại, phần đã tải vẫn còn."; shot("loi-tai");
            w.prep.Error = null; w.prep.Ready = true; w.Pose(Link.Ready, phone(false, false)); shot("hoi-mo-khoa");
            w.unlocking = true;
            for (int i = 1; i <= 4; i++) { w.Stage(i); w.Pose(Link.None, null); shot("mo-khoa-" + i); }
            w.Pose(Link.Download, null); shot("mo-khoa-bam-nhanh");
            w.Pose(Link.NoDebugging, null); shot("mo-khoa-vao-lai");
            w.unlocking = false; w.Pose(Link.Ready, phone(true, false)); shot("hoi-cai");
            w.flash.Stage = FlashStage.Writing; w.flash.Progress = 0.43; w.Pose(Link.Download, null); shot("dang-ghi");
            w.flash.Stage = FlashStage.Replug; shot("ghi-cam-lai");
            w.flash.Error = "Máy không vào chế độ Download. Rút cáp, cắm lại rồi bấm Thử lại."; w.flash.Stage = FlashStage.Failed; shot("ghi-loi");
            w.flash.Finished = DateTime.Now; w.flash.Stage = FlashStage.Done; w.Pose(Link.Unauthorized, null); shot("bat-lan-dau");
            w.flash.Stage = FlashStage.Idle; w.Pose(Link.Download, null); shot("dang-download");
            w.last = null; shot("dang-download-la");
            w.repair = m; w.Pose(Link.None, null); shot("dua-vao-download"); w.repair = null;
            w.Pose(Link.Fastboot, null); w.watcher.Now.DriverBusy = true; shot("fastboot");
            // Ghi dở rồi tắt máy tính: đặt một thư mục giả có dấu "đang ghi", bản chuẩn bị giả nên không tải gì.
            string old = w.folder, mark = Path.Combine(dir, m.Code, "dang-ghi.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(mark));
            File.WriteAllText(mark, Flash.Half);
            w.folder = dir;
            w.Pose(Link.None, null); shot("ghi-do-dua-vao-download");
            w.prep = new Preparation(m, dir) { Running = true };
            w.prep.Tool.Finished = w.prep.Lineage.Finished = w.prep.Samsung.Finished = true;
            w.prep.Build.Total = 100; w.prep.Build.Done = 62; w.prep.Build.Note = "có sẵn từ lần trước, đang kiểm lại";
            w.Pose(Link.Download, null); shot("ghi-do-kiem-lai");
            w.prep.Running = false; w.prep.Ready = true; shot("ghi-do-ghi-lai");
            Directory.Delete(Path.GetDirectoryName(mark), true);
            w.folder = old;
            w.repair = null;
            w.Pose(Link.Ready, phone(true, true)); shot("da-hoi-sinh");
            w.flash.Stage = FlashStage.Done; shot("xong");
            File.Delete(dummy);
            a.Shutdown();
            return 0;
        }
    }
}
