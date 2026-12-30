using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PhonixPhoneSetup
{
    sealed class UsbDev
    {
        public string Id, Vid = "", Pid = "", Class = "", Name = "", Provider = "", Compatible = "";
        public int Problem;
        public DateTime Arrived;
        public bool Is(string vid, string pid) { return Vid == vid && Pid == pid; }
        public bool AdbInterface { get { return Compatible.IndexOf("Class_ff&SubClass_42&Prot_01", StringComparison.OrdinalIgnoreCase) >= 0; } }
        public bool FastbootInterface { get { return Compatible.IndexOf("Class_ff&SubClass_42&Prot_03", StringComparison.OrdinalIgnoreCase) >= 0; } }
    }

    /// <summary>Đọc danh sách thiết bị USB thẳng từ Windows, không cần quyền quản trị.</summary>
    static class Usb
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Key { public Guid Fmt; public int Pid; }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_List_SizeW(out int len, string filter, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, int len, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Locate_DevNodeW(out int node, string id, int flags);
        [DllImport("cfgmgr32.dll")]
        static extern int CM_Get_DevNode_Status(out int status, out int problem, int node, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_DevNode_PropertyW(int node, ref Key key, out int type, [Out] byte[] buffer, ref int size, int flags);

        const string General = "a45c254e-df1c-4efd-8020-67d146a850e0", Driver = "a8b865dd-2e3d-4094-ad97-e593a70c75d6", Dates = "83da6326-97a6-4088-9453-a1923f573b29";
        static readonly Regex ids = new Regex(@"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase);

        static byte[] Prop(int node, string group, int pid)
        {
            Key k = new Key { Fmt = new Guid(group), Pid = pid };
            byte[] b = new byte[2048];
            int type, size = b.Length;
            if (CM_Get_DevNode_PropertyW(node, ref k, out type, b, ref size, 0) != 0) return new byte[0];
            Array.Resize(ref b, size);
            return b;
        }

        static string Text(int node, string group, int pid)
        {
            return Encoding.Unicode.GetString(Prop(node, group, pid)).TrimEnd('\0').Replace('\0', '\n');
        }

        public static List<UsbDev> Scan()
        {
            List<UsbDev> list = new List<UsbDev>();
            const int enumerator = 1, present = 0x100;
            int len;
            if (CM_Get_Device_ID_List_SizeW(out len, "USB", enumerator | present) != 0) return list;
            char[] c = new char[len + 1024];
            if (CM_Get_Device_ID_ListW("USB", c, c.Length, enumerator | present) != 0) return list;
            foreach (string id in new string(c).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Match m = ids.Match(id);
                int node, status, problem;
                if (!m.Success || CM_Locate_DevNodeW(out node, id, 0) != 0) continue;
                UsbDev d = new UsbDev { Id = id, Vid = m.Groups[1].Value.ToUpperInvariant(), Pid = m.Groups[2].Value.ToUpperInvariant() };
                if (CM_Get_DevNode_Status(out status, out problem, node, 0) == 0 && (status & 0x400) != 0) d.Problem = problem;
                d.Name = Text(node, General, 14);
                if (d.Name.Length == 0) d.Name = Text(node, General, 2);
                d.Class = Text(node, General, 9);
                d.Compatible = Text(node, General, 4);
                d.Provider = Text(node, Driver, 9);
                byte[] t = Prop(node, Dates, 102);
                if (t.Length == 8) try { d.Arrived = DateTime.FromFileTime(BitConverter.ToInt64(t, 0)); } catch (ArgumentOutOfRangeException) { }
                list.Add(d);
            }
            return list;
        }

        static readonly Dictionary<string, string> brands = new Dictionary<string, string>
        {
            { "04E8", "Samsung" }, { "18D1", "Google" }, { "2717", "Xiaomi" }, { "22D9", "OPPO" }, { "2A70", "OnePlus" }, { "2D95", "vivo" },
            { "12D1", "Huawei" }, { "339B", "Honor" }, { "22B8", "Motorola" }, { "1004", "LG" }, { "0FCE", "Sony" }, { "0BB4", "HTC" },
            { "0B05", "ASUS" }, { "2E04", "Nokia" }, { "0421", "Nokia" }, { "19D2", "ZTE" }, { "1BBB", "TCL" }, { "17EF", "Lenovo" },
            { "1782", "" }, { "0E8D", "" }, { "05C6", "" }, { "2A45", "Meizu" }, { "109B", "Hisense" }, { "2970", "Wiko" }, { "1D4D", "" }
        };

        public static string Brand(string vid) { string b; return brands.TryGetValue(vid, out b) ? b : ""; }

        /// <summary>Điện thoại đang chạy bình thường: có cửa chép file hoặc cửa adb. Chuột, máy in cùng hãng thì không tính.</summary>
        public static bool IsPhone(UsbDev d)
        {
            if (d.AdbInterface) return true;
            if (!brands.ContainsKey(d.Vid)) return false;
            return d.Class == "WPD" || d.Compatible.IndexOf("MS_COMP_MTP", StringComparison.OrdinalIgnoreCase) >= 0
                || d.Compatible.IndexOf("Class_06&SubClass_01", StringComparison.OrdinalIgnoreCase) >= 0
                || d.Vid == "04E8" && (d.Pid == "6860" || d.Pid == "685C" || d.Pid == "6863" || d.Pid == "6864" || d.Pid == "6866");
        }
    }

    static class Adb
    {
        public static string Exe;
        static string home;

        public static bool Ready { get { return Exe != null && File.Exists(Exe); } }

        public static void Use(string exe, string userHome)
        {
            Exe = exe;
            home = userHome;
            if (home != null) Directory.CreateDirectory(home);
        }

        public static void SetEnvironment(ProcessStartInfo i) { if (home != null) i.EnvironmentVariables["ANDROID_USER_HOME"] = home; }

        public static RunResult Run(string args, int timeoutMs) { return Proc.Run(Exe, args, timeoutMs); }

        public static RunResult On(string serial, string args, int timeoutMs) { return Run("-s " + Proc.Quote(serial) + " " + args, timeoutMs); }

        /// <summary>Lệnh chạy trong điện thoại. Trong lệnh chỉ dùng nháy đơn.</summary>
        public static RunResult Shell(string serial, string command, int timeoutMs) { return On(serial, "shell " + Proc.Quote(command), timeoutMs); }

        static readonly int port = Port();

        static int Port()
        {
            int p;
            return int.TryParse(Environment.GetEnvironmentVariable("ANDROID_ADB_SERVER_PORT"), out p) && p > 0 ? p : 5037;
        }

        /// <summary>Hỏi thẳng máy chủ adb, khỏi phải bật một tiến trình mới mỗi giây. Trả null khi máy chủ chưa chạy.</summary>
        public static List<string[]> Devices()
        {
            try
            {
                using (TcpClient c = new TcpClient())
                {
                    IAsyncResult w = c.BeginConnect("127.0.0.1", port, null, null);
                    if (!w.AsyncWaitHandle.WaitOne(800)) return null;
                    c.EndConnect(w);
                    c.ReceiveTimeout = c.SendTimeout = 3000;
                    using (NetworkStream s = c.GetStream())
                    {
                        byte[] q = Encoding.ASCII.GetBytes("000chost:devices");
                        s.Write(q, 0, q.Length);
                        byte[] h = new byte[8];
                        Bin.ReadFull(s, h, 0, 8);
                        if (Encoding.ASCII.GetString(h, 0, 4) != "OKAY") return null;
                        byte[] b = new byte[Convert.ToInt32(Encoding.ASCII.GetString(h, 4, 4), 16)];
                        Bin.ReadFull(s, b, 0, b.Length);
                        List<string[]> list = new List<string[]>();
                        foreach (string l in Encoding.UTF8.GetString(b).Split('\n'))
                        {
                            string[] p = l.Split('\t');
                            // Chỉ lấy máy cắm cáp: bỏ máy ảo và máy nối qua WiFi.
                            if (p.Length == 2 && !p[0].StartsWith("emulator-") && p[0].IndexOf(':') < 0 && p[0].IndexOf("._adb") < 0) list.Add(new[] { p[0], p[1].Trim() });
                        }
                        return list;
                    }
                }
            }
            catch (SocketException) { return null; }
            catch (IOException) { return null; }
            catch (FormatException) { return null; }
        }
    }

    enum Link { None, Broken, NoDebugging, NoDriver, Unauthorized, Offline, Many, Starting, Recovery, Download, Fastboot, Ready }

    /// <summary>Những gì đọc được từ điện thoại khi đã được cho phép.</summary>
    sealed class Info
    {
        public string Serial, Code = "", Name = "", Android = "", Build = "", Vendor = "", Lineage = "", Kg = "";
        public int Sdk, Battery = -1, Accounts = -1;
        public bool Booted, Unlocked, Samsung;
        public bool? OemAllowed;
        public bool IsLineage { get { return Lineage.Length > 0; } }
        public string Title { get { return Name.Length > 0 && Name != Code ? Name + " (" + Code + ")" : Code; } }

        static string First(Dictionary<string, string> p, params string[] keys)
        {
            foreach (string k in keys) { string v; if (p.TryGetValue(k, out v) && v.Length > 0) return v; }
            return "";
        }

        public static Info Read(string serial)
        {
            RunResult r = Adb.Shell(serial, "getprop; echo @@; dumpsys battery 2>/dev/null | grep -m1 level; echo @@; dumpsys account 2>/dev/null | grep -m1 -E 'Accounts: *[0-9]+'", 12000);
            if (!r.Ok && r.Out.IndexOf("@@") < 0) return null;
            string[] part = r.Out.Split(new[] { "@@" }, StringSplitOptions.None);
            Dictionary<string, string> p = new Dictionary<string, string>();
            foreach (Match m in Regex.Matches(part[0], @"^\[([^\]]+)\]: \[(.*)\]$", RegexOptions.Multiline)) p[m.Groups[1].Value] = m.Groups[2].Value.Trim();
            if (p.Count < 20) return null;
            Info i = new Info { Serial = serial };
            i.Lineage = First(p, "ro.lineage.version", "ro.lineage.build.version");
            // Trên LineageOS bản chung, tên máy thật nằm ở phần gốc của hãng.
            i.Code = First(p, "ro.product.vendor.model", "ro.product.model");
            string shown = First(p, "ro.product.model");
            if (i.Code.Length == 0 || !i.IsLineage && shown.Length > 0) i.Code = shown;
            Model known = Known.Find(i.Code);
            i.Name = known != null ? known.Name : First(p, "ro.product.marketname", "ro.config.marketing_name", "ro.vendor.oplus.market.name", "ro.vivo.market.name", "ro.product.nickname");
            i.Samsung = First(p, "ro.product.vendor.manufacturer", "ro.product.manufacturer").Equals("samsung", StringComparison.OrdinalIgnoreCase);
            i.Android = First(p, "ro.build.version.release");
            int.TryParse(First(p, "ro.build.version.sdk"), out i.Sdk);
            i.Build = First(p, "ro.boot.bootloader", "ro.bootloader");
            i.Vendor = First(p, "ro.vendor.build.version.incremental");
            i.Kg = First(p, "knox.kg.state");
            i.Unlocked = First(p, "ro.boot.flash.locked") == "0" || First(p, "ro.boot.vbmeta.device_state") == "unlocked";
            string oem = First(p, "sys.oem_unlock_allowed");
            if (oem.Length > 0) i.OemAllowed = oem == "1";
            i.Booted = First(p, "sys.boot_completed", "dev.bootcomplete") == "1";
            Match n = part.Length > 1 ? Regex.Match(part[1], @"\d+") : Match.Empty;
            if (n.Success) i.Battery = int.Parse(n.Value);
            n = part.Length > 2 ? Regex.Match(part[2], @"\d+") : Match.Empty;
            if (n.Success) i.Accounts = int.Parse(n.Value);
            return i;
        }
    }

    /// <summary>Ảnh chụp tình trạng điện thoại tại một thời điểm.</summary>
    sealed class PhoneState
    {
        public Link Link;
        public string Brand = "", Name = "", DeviceId = "", Serial = "";
        public Info Info;
        /// <summary>Lần cắm cáp gần nhất theo sổ của Windows, để biết người dùng đã rút ra cắm lại chưa.</summary>
        public DateTime Arrived;
        public DateTime Since;
        public bool SamsungDriver, DriverBusy;
        public double Seconds { get { return (DateTime.Now - Since).TotalSeconds; } }
        public string Label { get { return Info != null ? Info.Title : Name.Length > 0 ? Name : Brand.Length > 0 ? "điện thoại " + Brand : "điện thoại"; } }
    }

    /// <summary>Canh cổng USB và adb trên một luồng riêng. Giao diện chỉ đọc <see cref="Now"/>.</summary>
    sealed class Watcher
    {
        public volatile PhoneState Now = new PhoneState { Since = DateTime.Now };
        volatile bool stop, hold;
        readonly DateTime started = DateTime.Now;
        DateTime serverTried = DateTime.MinValue, infoRead = DateTime.MinValue;
        Info info;
        Thread thread;

        public void Start()
        {
            if (thread != null) return;
            thread = new Thread(Loop) { IsBackground = true, Name = "canh USB" };
            thread.Start();
        }

        public void Stop() { stop = true; }

        /// <summary>Lúc đang ghi máy thì thôi hỏi điện thoại, chỉ nhìn cổng USB.</summary>
        public void Hold(bool on) { hold = on; }

        void Loop()
        {
            while (!stop)
            {
                try { Step(); } catch (Exception e) { Log.Write("canh USB: {0}", e.Message); }
                Thread.Sleep(600);
            }
        }

        public void Step()
        {
            PhoneState s = Look();
            PhoneState old = Now;
            bool same = s.Link == old.Link && s.Serial == old.Serial && s.Arrived == old.Arrived && (s.Info == null) == (old.Info == null) && s.SamsungDriver == old.SamsungDriver;
            s.Since = same ? old.Since : DateTime.Now;
            // Tên máy có thể do chủ máy đặt, nên nhật ký chỉ ghi hãng hoặc mã máy.
            if (!same) Log.Write("điện thoại: {0} {1}{2}", s.Link, s.Info != null ? s.Info.Code : s.Brand, s.Info == null ? "" : ", Android " + s.Info.Android + ", bản " + s.Info.Build + (s.Info.Unlocked ? ", đã mở khóa" : ", còn khóa") + (s.Info.IsLineage ? ", LineageOS " + s.Info.Lineage : ""));
            Now = s;
        }

        PhoneState Look()
        {
            PhoneState s = new PhoneState();
            List<UsbDev> usb = Usb.Scan();
            UsbDev phone = null, adb = null, broken = null;
            foreach (UsbDev d in usb)
            {
                bool special = d.Is("04E8", "685D") || d.Is("18D1", "4EE0") || d.Is("18D1", "D00D") || d.Is("0E8D", "2000");
                // Thiết bị hỏng có sẵn trong máy tính từ trước (webcam chết chẳng hạn) thì không phải điện thoại đang cắm.
                if (d.Vid == "0000") { if (d.Arrived > started.AddMinutes(-1) && (broken == null || d.Arrived > broken.Arrived)) broken = d; continue; }
                if (!special && !Usb.IsPhone(d)) continue;
                if (d.Arrived > s.Arrived) s.Arrived = d.Arrived;
                if (d.AdbInterface) adb = d;
                if (phone == null || d.Class == "WPD" || special) phone = d;
            }
            if (phone != null)
            {
                s.Brand = Usb.Brand(phone.Vid);
                if (phone.Class == "WPD" && !phone.Name.StartsWith("USB") && phone.Name.IndexOf("MTP", StringComparison.OrdinalIgnoreCase) < 0) s.Name = phone.Name;
                s.DeviceId = phone.Id;
            }

            int loading = 0;
            foreach (UsbDev d in usb)
            {
                if (!d.Is("04E8", "685D")) continue;
                s.Link = Link.Download;
                // Chiếc điện thoại, không tính cửa modem mà driver dựng thêm. Giờ cắm phải lấy của đúng chiếc này.
                if (d.Id.StartsWith(@"USB\VID_04E8&PID_685D\", StringComparison.OrdinalIgnoreCase)) { loading++; s.Arrived = d.Arrived; }
                if (d.Problem != 0) s.DriverBusy = true;
                if ((d.Class == "Modem" || d.Class == "Ports") && d.Problem == 0 && d.Provider.IndexOf("samsung", StringComparison.OrdinalIgnoreCase) >= 0) s.SamsungDriver = true;
            }
            if (loading > 1) { info = null; s.Link = Link.Many; return s; }
            if (s.Link == Link.Download) { info = null; return s; }
            if (phone != null && (phone.Is("18D1", "4EE0") || phone.Is("18D1", "D00D") || phone.FastbootInterface)) { s.Link = Link.Fastboot; s.DriverBusy = phone.Problem != 0; info = null; return s; }

            List<string[]> list = null;
            if (Adb.Ready && !hold)
            {
                list = Adb.Devices();
                if (list == null && (DateTime.Now - serverTried).TotalSeconds > 5)
                {
                    serverTried = DateTime.Now;
                    Adb.Run("start-server", 15000);
                    list = Adb.Devices();
                }
            }
            if (list != null && list.Count > 1) { s.Link = Link.Many; return s; }
            if (list != null && list.Count == 1)
            {
                s.Serial = list[0][0];
                string state = list[0][1];
                if (state == "recovery" || state == "sideload" || state == "rescue") { s.Link = Link.Recovery; return s; }
                if (state == "unauthorized") { s.Link = Link.Unauthorized; info = null; return s; }
                if (state != "device") { s.Link = Link.Offline; return s; }
                double age = (DateTime.Now - infoRead).TotalSeconds;
                if (info == null || info.Serial != s.Serial || age > (info.Booted ? 4 : 1.5))
                {
                    Info got = Info.Read(s.Serial);
                    if (got != null) { info = got; infoRead = DateTime.Now; }
                    else if (info != null && info.Serial != s.Serial) info = null;
                }
                s.Info = info;
                s.Link = info != null && info.Booted ? Link.Ready : Link.Starting;
                return s;
            }
            info = null;
            if (phone != null && phone.Is("0E8D", "2000")) s.Link = Link.Starting;
            else if (adb != null) { s.Link = adb.Problem != 0 ? Link.NoDriver : Link.Offline; s.DeviceId = adb.Id; }
            else if (phone != null) s.Link = Link.NoDebugging;
            else if (broken != null) { s.Link = Link.Broken; s.Arrived = broken.Arrived; }
            return s;
        }
    }
}
