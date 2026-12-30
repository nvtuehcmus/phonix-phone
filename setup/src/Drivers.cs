using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace PhonixPhoneSetup
{
    /// <summary>
    /// Cài driver. Bình thường Windows tự lấy driver khi cắm máy, phần này chỉ chạy khi Windows không làm.
    /// Phần cần quyền quản trị chạy trong một tiến trình riêng, nên cả bộ cài không phải chạy bằng quyền cao.
    /// </summary>
    static class Drivers
    {
        public const string Flag = "--quyen-cao";

        /// <summary>Tải driver Samsung từ Microsoft rồi cài. Trả về câu báo lỗi, hoặc null nếu xong.</summary>
        public static string InstallSamsung(string folder, Action<long> progress, Func<bool> cancel)
        {
            string cab = Path.Combine(folder, Known.SamsungDriver.File);
            Download.Get(Known.SamsungDriver, cab, progress, cancel);
            return Elevate("samsung", cab);
        }

        /// <summary>Gắn driver "ADB Device" có sẵn trong Windows cho đúng một thiết bị. Không tải gì.</summary>
        public static string BindAdb(string deviceId) { return Elevate("adb", deviceId); }

        static string Elevate(string what, string arg)
        {
            string result = Path.Combine(Path.GetTempPath(), "phonix-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                using (Process p = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, Flag + " " + what + " " + Proc.Quote(arg) + " " + Proc.Quote(result)) { Verb = "runas", UseShellExecute = true }))
                {
                    if (!p.WaitForExit(300000)) return "Windows cài driver quá lâu. Rút cáp, cắm lại rồi thử lại.";
                    string text = File.Exists(result) ? File.ReadAllText(result, Encoding.UTF8).Trim() : "";
                    Log.Write("driver {0}: mã {1}, {2}", what, p.ExitCode, text);
                    return p.ExitCode == 0 ? null : text.Length > 0 ? text : "Windows không cài được driver.";
                }
            }
            catch (Win32Exception e)
            {
                if (e.NativeErrorCode == 1223) return "Windows hỏi quyền cài driver mà bạn bấm No. Bấm Thử lại rồi chọn Yes.";
                return "Windows không cho cài driver: " + e.Message;
            }
            finally { Disk.Delete(result); }
        }

        /// <summary>Phần chạy bằng quyền quản trị.</summary>
        public static int Elevated(string what, string arg, string result)
        {
            string error;
            try { error = what == "samsung" ? InstallCab(arg) : what == "adb" ? Bind(arg) : "không rõ việc cần làm"; }
            catch (Exception e) { error = e.Message; }
            try { File.WriteAllText(result, error ?? "xong", Encoding.UTF8); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return error == null ? 0 : 1;
        }

        static string InstallCab(string cab)
        {
            // Đọc vào bộ nhớ, kiểm mã, rồi mới ghi ra một thư mục chỉ quản trị viên sửa được:
            // không chương trình nào khác tráo được file giữa lúc kiểm và lúc cài.
            byte[] data = File.ReadAllBytes(cab);
            if (Bin.Sha256(data) != Known.SamsungDriver.Sha256) return "File driver không khớp mã kiểm tra nên không cài.";
            DirectorySecurity only = new DirectorySecurity();
            only.SetAccessRuleProtection(true, false);
            foreach (WellKnownSidType who in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
                only.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(who, null), FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", "phonix-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir, only);
            try
            {
                string safe = Path.Combine(dir, "driver.cab"), files = Path.Combine(dir, "x"), sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
                File.WriteAllBytes(safe, data);
                Directory.CreateDirectory(files);
                RunResult r = Proc.Run(Path.Combine(sys, "expand.exe"), "-F:* " + Proc.Quote(safe) + " " + Proc.Quote(files), 60000);
                if (!r.Ok) return "Không mở được gói driver (mã " + r.Code + ").";
                // Windows tự kiểm chữ ký của gói trước khi nhận.
                r = Proc.Run(Path.Combine(sys, "pnputil.exe"), "/add-driver " + Proc.Quote(Path.Combine(files, "*.inf")) + " /subdirs /install", 240000);
                // 259: đã có sẵn bản mới bằng hoặc hơn. 3010: xong, nên khởi động lại máy tính khi rảnh.
                return r.Code == 0 || r.Code == 259 || r.Code == 3010 ? null : "Windows không nhận gói driver (mã " + r.Code + ").";
            }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        // ------------------------------------------------------------ gắn driver có sẵn cho một thiết bị

        [StructLayout(LayoutKind.Sequential)]
        struct DevInfo { public int Size; public Guid Class; public int Instance; public IntPtr Reserved; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DrvInfo
        {
            public int Size, Type;
            public IntPtr Reserved;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Maker;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Provider;
            public long Date, Version;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InstallParams
        {
            public int Size, Flags, FlagsEx;
            public IntPtr Window, Handler, Context, Queue, ClassReserved;
            public int Reserved;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Path;
        }

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr classGuid, IntPtr window);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool SetupDiOpenDeviceInfoW(IntPtr set, string id, IntPtr window, int flags, ref DevInfo dev);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool SetupDiGetDeviceInstallParamsW(IntPtr set, ref DevInfo dev, ref InstallParams p);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool SetupDiSetDeviceInstallParamsW(IntPtr set, ref DevInfo dev, ref InstallParams p);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiBuildDriverInfoList(IntPtr set, ref DevInfo dev, int type);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool SetupDiEnumDriverInfoW(IntPtr set, ref DevInfo dev, int type, int index, ref DrvInfo drv);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool SetupDiSetSelectedDriverW(IntPtr set, ref DevInfo dev, ref DrvInfo drv);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("newdev.dll", SetLastError = true)]
        static extern bool DiInstallDevice(IntPtr window, IntPtr set, ref DevInfo dev, ref DrvInfo drv, int flags, out bool reboot);

        static string Fail(string step)
        {
            int e = Marshal.GetLastWin32Error();
            return "Windows không gắn được driver (" + step + ", mã " + e + ").";
        }

        static string Bind(string deviceId)
        {
            const int classDrivers = 1, singleInf = 0x10000, allowExcluded = 0x800;
            // Chỉ nhận đúng cửa adb hoặc fastboot của điện thoại, không gắn cho thiết bị nào khác.
            UsbDev found = null;
            foreach (UsbDev d in Usb.Scan()) if (string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase)) found = d;
            if (found == null) return "Điện thoại vừa bị rút ra. Cắm lại rồi bấm Thử lại.";
            if (!found.AdbInterface && !found.FastbootInterface) return "Thiết bị này không phải cổng adb của điện thoại.";
            IntPtr set = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
            try
            {
                DevInfo dev = new DevInfo { Size = Marshal.SizeOf(typeof(DevInfo)) };
                if (!SetupDiOpenDeviceInfoW(set, deviceId, IntPtr.Zero, 0, ref dev)) return Fail("mở thiết bị");
                InstallParams p = new InstallParams { Size = Marshal.SizeOf(typeof(InstallParams)) };
                if (!SetupDiGetDeviceInstallParamsW(set, ref dev, ref p)) return Fail("đọc tham số");
                p.Flags |= singleInf;
                p.FlagsEx |= allowExcluded;
                p.Path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"INF\winusb.inf");
                if (!SetupDiSetDeviceInstallParamsW(set, ref dev, ref p)) return Fail("đặt tham số");
                if (!SetupDiBuildDriverInfoList(set, ref dev, classDrivers)) return Fail("lập danh sách");
                for (int i = 0; ; i++)
                {
                    DrvInfo drv = new DrvInfo { Size = Marshal.SizeOf(typeof(DrvInfo)) };
                    if (!SetupDiEnumDriverInfoW(set, ref dev, classDrivers, i, ref drv)) return "Windows này không có sẵn driver ADB Device.";
                    if (drv.Description != "ADB Device") continue;
                    if (!SetupDiSetSelectedDriverW(set, ref dev, ref drv)) return Fail("chọn driver");
                    bool reboot;
                    return DiInstallDevice(IntPtr.Zero, set, ref dev, ref drv, 0, out reboot) ? null : Fail("gắn");
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }
    }
}
