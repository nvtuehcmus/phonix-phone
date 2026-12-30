using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PhonixPhoneSetup
{
    /// <summary>Nhật ký để người dùng gửi khi cần hỏi. Số máy, IMEI không bao giờ được ghi ra.</summary>
    static class Log
    {
        static readonly object gate = new object();
        // Chuỗi chữ số dài là số máy hoặc IMEI. Tên phiên bản của Samsung (A037FXXS8CYE1) thì giữ lại.
        static readonly Regex ids = new Regex(@"\b(?=[A-Za-z0-9]*\d)(?![A-Z]\d{3}[A-Z]{3})[A-Za-z0-9]{8,}\b");
        // Đường dẫn trong máy tính có tên người dùng.
        static readonly Regex home = new Regex(Regex.Escape(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), RegexOptions.IgnoreCase);
        public static string Path;
        public static bool Echo;

        public static string Hide(string s) { return s == null ? "" : ids.Replace(home.Replace(s, "%USERPROFILE%"), "***"); }

        public static void Write(string format, params object[] args)
        {
            string line = DateTime.Now.ToString("HH:mm:ss ") + Hide(args.Length == 0 ? format : string.Format(format, args));
            lock (gate)
            {
                if (Echo) Console.WriteLine(line);
                if (Path == null) return;
                try { File.AppendAllText(Path, line + Environment.NewLine, new UTF8Encoding(true)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    sealed class RunResult
    {
        public int Code;
        public string Out;
        public bool TimedOut;
        public bool Ok { get { return !TimedOut && Code == 0; } }
    }

    static class Proc
    {
        [StructLayout(LayoutKind.Sequential)]
        struct IoCounters { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);

        [DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint flags);

        public static string Quote(string s) { return "\"" + s.Replace("\"", "\\\"") + "\""; }

        public static long WrittenBytes(Process p)
        {
            IoCounters c;
            try { return GetProcessIoCounters(p.Handle, out c) ? (long)c.WriteBytes : 0; } catch (InvalidOperationException) { return 0; }
        }

        /// <summary>Giữ máy tính không ngủ giữa chừng. Gọi trên đúng luồng đang chạy việc dài.</summary>
        public static void KeepAwake(bool on) { SetThreadExecutionState(on ? 0x80000001u : 0x80000000u); }

        /// <summary>Chạy một chương trình không cửa sổ, gom chữ nó in ra. <paramref name="tick"/> được gọi vài lần mỗi giây.</summary>
        public static RunResult Run(string exe, string args, int timeoutMs, Action<Process> tick = null, Func<bool> cancel = null)
        {
            StringBuilder text = new StringBuilder();
            ProcessStartInfo i = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(exe))
            };
            Adb.SetEnvironment(i);
            using (Process p = new Process { StartInfo = i })
            {
                DataReceivedEventHandler take = delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (text) text.Append(e.Data).Append('\n'); };
                p.OutputDataReceived += take;
                p.ErrorDataReceived += take;
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                Stopwatch w = Stopwatch.StartNew();
                RunResult r = new RunResult();
                while (!p.WaitForExit(tick == null && cancel == null ? Math.Max(1, timeoutMs) : 200))
                {
                    if (tick != null) tick(p);
                    bool stop = cancel != null && cancel();
                    if (!stop && w.ElapsedMilliseconds < timeoutMs) continue;
                    try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                    if (stop) throw new OperationCanceledException();
                    r.TimedOut = true;
                    break;
                }
                // adb để lại tiến trình nền giữ đường ống, nên chỉ chờ nốt chữ trong chốc lát.
                if (!r.TimedOut) { Thread.Sleep(30); r.Code = p.ExitCode; }
                lock (text) r.Out = Regex.Replace(text.ToString(), @"\x1b\[[0-9;?]*[A-Za-z]", "").Replace("\r", "");
                return r;
            }
        }
    }

    static class Disk
    {
        public static long Free(string folder)
        {
            try { return new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(folder))).AvailableFreeSpace; } catch (IOException) { return 0; }
        }

        /// <summary>Chỗ để file tạm: ổ Windows nếu đủ chỗ, không thì ổ cứng khác trống nhiều nhất.</summary>
        public static string Choose(string normal, long need)
        {
            if (Free(normal) >= need || Directory.Exists(normal) && Directory.GetDirectories(normal).Length > 0) return normal;
            string best = normal;
            long most = Free(normal);
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady || d.DriveFormat == "FAT32" || d.AvailableFreeSpace <= most) continue;
                    most = d.AvailableFreeSpace;
                    best = System.IO.Path.Combine(d.RootDirectory.FullName, "PhonixPhoneSetup");
                }
                catch (IOException) { }
            }
            return best;
        }

        /// <summary>Lý do không lưu được vào thư mục này, null nếu dùng được.</summary>
        public static string Problem(string folder)
        {
            try
            {
                string root = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(folder));
                if (root.StartsWith(@"\\") || new DriveInfo(root).DriveType == DriveType.Network) return "Không lưu vào thư mục mạng được. Chọn một ổ trong máy tính này.";
                if (new DriveInfo(root).DriveFormat.StartsWith("FAT", StringComparison.OrdinalIgnoreCase)) return "Ổ này theo kiểu FAT32, không chứa được file lớn hơn 4 GB. Chọn ổ khác.";
                Directory.CreateDirectory(folder);
                string probe = System.IO.Path.Combine(folder, "thu-ghi.tmp");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return null;
            }
            catch (Exception e)
            {
                if (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException || e is System.Security.SecurityException) return "Không ghi được vào thư mục này. Chọn chỗ khác.";
                throw;
            }
        }

        public static void Delete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        public static string Gb(long bytes)
        {
            return bytes >= 1000000000 ? (bytes / 1e9).ToString("0.0").Replace('.', ',') + " GB"
                : bytes >= 1000000 ? (bytes / 1e6).ToString("0") + " MB" : Math.Max(1, bytes / 1000) + " KB";
        }
    }
}
