using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;

[assembly: AssemblyTitle("Phonix Phone Setup")]
[assembly: AssemblyProduct("Phonix Phone Setup")]
[assembly: AssemblyCompany("nvtuehcmus")]
[assembly: AssemblyCopyright("© 2026 nvtuehcmus")]
[assembly: AssemblyDescription("Hồi sinh điện thoại cũ bằng LineageOS")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.7.2")]

namespace PhonixPhoneSetup
{
    static class Program
    {
        public const string Version = "1.0";

        public static string DefaultFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhonixPhoneSetup"); } }

        [STAThread]
        static int Main(string[] a)
        {
            ServicePointManager.DefaultConnectionLimit = 8;
            try
            {
                if (a.Length == 4 && a[0] == Drivers.Flag) return Drivers.Elevated(a[1], a[2], a[3]);
                if (a.Length > 0 && a[0].StartsWith("--")) return Command(a);
                bool first;
                using (Mutex one = new Mutex(true, "PhonixPhoneSetup-1", out first))
                {
                    if (!first)
                    {
                        System.Windows.MessageBox.Show("Bộ cài Phonix Phone đang mở sẵn rồi.", "Phonix Phone Setup");
                        return 0;
                    }
                    return MainWindow.Launch(a.Length == 1 ? a[0] : null);
                }
            }
            catch (Exception e)
            {
                Log.Write("lỗi lớn: {0}", e);
                if (a.Length > 0 && a[0].StartsWith("--")) { Console.WriteLine(e); return 1; }
                System.Windows.MessageBox.Show("Bộ cài gặp lỗi và phải đóng lại.\n\n" + e.Message + "\n\nĐiện thoại của bạn không bị ảnh hưởng. Mở lại bộ cài là làm tiếp được.", "Phonix Phone Setup");
                return 1;
            }
        }

        /// <summary>Các lệnh để người phát triển kiểm tra, chạy từ dòng lệnh, không có cửa sổ.</summary>
        static int Command(string[] a)
        {
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            Log.Echo = true;
            switch (a[0])
            {
                case "--ghep":
                    // --ghep MODEL GSI.gz AP.tar.md5 CSC.tar.md5 THU_MUC : ghép từ file có sẵn, so với mã đã thử trên máy thật
                    {
                        Preparation p = new Preparation(Known.Find(a[1]), a[5]);
                        Directory.CreateDirectory(Path.Combine(a[5], a[1]));
                        Stopwatch w = Stopwatch.StartNew();
                        using (new Timer(delegate { Console.WriteLine("{0,4:0}s {1,3}% {2}", w.Elapsed.TotalSeconds, p.Build.Done, p.Build.Note); }, null, 0, 5000)) p.Assemble(a[2], a[3], a[4]);
                        Console.WriteLine("ĐẠT, hết {0:0} giây", w.Elapsed.TotalSeconds);
                        return 0;
                    }
                case "--chuan-bi":
                    // --chuan-bi MODEL THU_MUC : tải mọi thứ thật rồi ghép, như lúc người dùng bấm Tải
                    {
                        Preparation p = new Preparation(Known.Find(a[1]), a[2]);
                        Directory.CreateDirectory(a[2]);
                        Stopwatch w = Stopwatch.StartNew();
                        p.Start();
                        while (p.Running)
                        {
                            Thread.Sleep(5000);
                            Console.WriteLine("{0,4:0}s tổng {1:0}% | {2}", w.Elapsed.TotalSeconds, p.Progress * 100, string.Join(" | ", Array.ConvertAll(p.Jobs, delegate(Job j) { return (j.Part * 100).ToString("0") + "% " + j.Note; })));
                        }
                        Console.WriteLine(p.Ready ? "ĐẠT" : "HỎNG: " + p.Error);
                        return p.Ready ? 0 : 1;
                    }
                case "--xem-may":
                    // --xem-may GIAY [ADB.exe] : in ra những gì bộ cài thấy ở điện thoại
                    {
                        if (a.Length > 2) Adb.Use(a[2], Environment.GetEnvironmentVariable("ANDROID_USER_HOME"));
                        Watcher watcher = new Watcher();
                        watcher.Start();
                        Thread.Sleep(int.Parse(a[1]) * 1000);
                        PhoneState s = watcher.Now;
                        Console.WriteLine("{0} | {1} | hãng {2} | driver Samsung {3}", s.Link, s.Label, s.Brand, s.SamsungDriver);
                        if (s.Info != null)
                        {
                            Info i = s.Info;
                            Console.WriteLine("mã {0}, Android {1} (sdk {2}), bản {3}, vendor {4}, LineageOS '{5}', mở khóa {6}, OEM {7}, KG '{8}', pin {9}%, tài khoản {10}", i.Code, i.Android, i.Sdk, i.Build, i.Vendor, i.Lineage, i.Unlocked, i.OemAllowed, i.Kg, i.Battery, i.Accounts);
                            Model m = Known.Find(i.Code);
                            Console.WriteLine("thay hệ điều hành: {0}", m == null ? "chưa hỗ trợ máy này" : Flash.Refuse(m, i) ?? "được");
                        }
                        return 0;
                    }
                case "--tap-duot":
                    // --tap-duot ADB.exe SERIAL THU_MUC : đi hết đường ghi máy (vào Download, driver, hỏi tên máy) nhưng chỉ ĐỌC bảng phân vùng, không ghi gì
                    {
                        Adb.Use(a[1], Environment.GetEnvironmentVariable("ANDROID_USER_HOME"));
                        Info phone = Info.Read(a[2]);
                        Model m = phone == null ? null : Known.Find(phone.Code);
                        if (m == null) { Console.WriteLine("HỎNG: không đọc được máy, hoặc máy chưa có hồ sơ"); return 1; }
                        Watcher watcher = new Watcher();
                        watcher.Start();
                        Flash f = new Flash(watcher) { PitOnly = Path.Combine(a[3], "bang-phan-vung.pit") };
                        f.Start(new Preparation(m, a[3]), a[2]);
                        for (FlashStage old = FlashStage.Idle; f.Busy; Thread.Sleep(300)) if (f.Stage != old) Console.WriteLine("-> {0}", old = f.Stage);
                        Console.WriteLine(f.Error == null ? "ĐẠT, bảng phân vùng: " + new FileInfo(f.PitOnly).Length + " byte, sha256 " + Bin.Sha256(File.ReadAllBytes(f.PitOnly)) : "HỎNG: " + f.Error);
                        return f.Error == null ? 0 : 1;
                    }
                case "--tai":
                    // --tai adb|samloader THU_MUC : thử tải một công cụ và mở ra
                    {
                        Item i = a[1] == "adb" ? Known.PlatformTools : Known.Samloader;
                        string zip = Path.Combine(a[2], i.File);
                        Directory.CreateDirectory(a[2]);
                        Download.Get(i, zip, delegate { }, delegate { return false; });
                        Download.Unzip(zip, Path.Combine(a[2], a[1]));
                        foreach (string f in Directory.GetFiles(Path.Combine(a[2], a[1]), "*.exe", SearchOption.AllDirectories)) Console.WriteLine(f);
                        return 0;
                    }
                case "--chup":
                    // --chup THU_MUC : vẽ mọi màn hình ra file ảnh
                    return MainWindow.Capture(a[1]);
                case "--bieu-tuong":
                    // --bieu-tuong FILE.ico : vẽ biểu tượng của chương trình
                    Art.SaveIcon(a[1]);
                    return 0;
                default:
                    Console.WriteLine("Phonix Phone Setup " + Version);
                    return 2;
            }
        }
    }
}
