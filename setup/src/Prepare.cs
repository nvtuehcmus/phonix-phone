using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PhonixPhoneSetup
{
    static class Download
    {
        /// <summary>Tải một file, đứt mạng thì tải tiếp, xong thì kiểm mã. File đã có sẵn và đúng mã thì thôi.</summary>
        public static void Get(Item item, string path, Action<long> progress, Func<bool> cancel)
        {
            if (File.Exists(path))
            {
                if (new FileInfo(path).Length == item.Size && Bin.Sha256File(path, null, cancel) == item.Sha256) { progress(item.Size); return; }
                File.Delete(path);
            }
            string part = path + ".dangtai";
            for (int tries = 0; ; tries++)
            {
                try
                {
                    Fetch(item, part, progress, cancel);
                    break;
                }
                catch (Exception e)
                {
                    if (e is OperationCanceledException) throw;
                    if (!(e is WebException) && !(e is IOException)) throw;
                    HttpWebResponse said = e is WebException ? ((WebException)e).Response as HttpWebResponse : null;
                    if (said != null && (said.StatusCode == HttpStatusCode.NotFound || said.StatusCode == HttpStatusCode.Gone))
                        throw new SetupException(item.Name + " không còn ở " + item.From + " nữa. Bạn xem trang GitHub của Phonix Phone đã có bộ cài mới hơn chưa.", e);
                    Log.Write("tải {0} bị ngắt lần {1}: {2}", item.File, tries + 1, e.Message);
                    if (tries >= 7) throw new SetupException("Không tải được " + item.Name + " từ " + item.From + ". Kiểm tra mạng rồi bấm Thử lại, phần đã tải vẫn còn.", e);
                    for (int i = 0; i < 10 * Math.Min(tries + 1, 5); i++) { if (cancel()) throw new OperationCanceledException(); Thread.Sleep(200); }
                }
            }
            if (Bin.Sha256File(part, null, cancel) != item.Sha256)
            {
                File.Delete(part);
                throw new SetupException(item.Name + " tải về không khớp mã kiểm tra nên đã bỏ. Có thể mạng lỗi, hoặc file gốc đã bị đổi. Bấm Thử lại; vẫn vậy thì đừng dùng file lấy chỗ khác.");
            }
            File.Move(part, path);
            Log.Write("đã tải {0}, đúng mã kiểm tra", item.File);
        }

        static void Fetch(Item item, string part, Action<long> progress, Func<bool> cancel)
        {
            long have = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (have > item.Size) { File.Delete(part); have = 0; }
            if (have == item.Size) { progress(have); return; }
            HttpWebRequest q = (HttpWebRequest)WebRequest.Create(item.Url);
            q.UserAgent = "PhonixPhoneSetup/1.0";
            q.Timeout = 30000;
            q.ReadWriteTimeout = 30000;
            q.AllowAutoRedirect = true;
            if (have > 0) q.AddRange(have);
            using (HttpWebResponse r = (HttpWebResponse)q.GetResponse())
            {
                bool resumed = r.StatusCode == HttpStatusCode.PartialContent;
                if (!resumed) have = 0;
                if (r.ContentLength > 0 && r.ContentLength != item.Size - have) throw new IOException("độ dài không đúng: " + r.ContentLength);
                using (Stream s = r.GetResponseStream())
                using (FileStream f = new FileStream(part, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20))
                {
                    byte[] b = new byte[1 << 18];
                    for (int n; (n = s.Read(b, 0, b.Length)) > 0; )
                    {
                        if (cancel()) throw new OperationCanceledException();
                        f.Write(b, 0, n);
                        progress(have += n);
                        if (have > item.Size) throw new IOException("dài hơn dự kiến");
                    }
                }
            }
            if (have != item.Size) throw new IOException("mạng ngắt giữa chừng");
        }

        /// <summary>Mở gói zip ra một thư mục. Mở ra chỗ tạm rồi mới đổi tên, nên tắt máy giữa chừng không để lại bộ dở dang.</summary>
        public static void Unzip(string zip, string to)
        {
            string folder = to + ".tam";
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Extract(zip, folder);
            if (Directory.Exists(to)) Directory.Delete(to, true);
            Directory.Move(folder, to);
        }

        static void Extract(string zip, string folder)
        {
            Directory.CreateDirectory(folder);
            string root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
            using (ZipArchive z = ZipFile.OpenRead(zip))
            {
                foreach (ZipArchiveEntry e in z.Entries)
                {
                    string to = Path.GetFullPath(Path.Combine(folder, e.FullName));
                    if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("gói zip có đường dẫn lạ");
                    if (e.Name.Length == 0) { Directory.CreateDirectory(to); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    e.ExtractToFile(to, true);
                }
            }
        }
    }

    /// <summary>Một dòng trong danh sách "tải và chuẩn bị" trên màn hình.</summary>
    sealed class Job
    {
        public string Name, From, Note = "";
        public long Total, Done;
        public bool Finished;
        public double Part { get { return Finished ? 1 : Total <= 0 ? 0 : Math.Min(1.0, (double)Done / Total); } }
    }

    /// <summary>Tải mọi thứ cho một dòng máy rồi ghép ra ba file sẽ nạp. Chạy nền, giao diện chỉ đọc.</summary>
    sealed class Preparation
    {
        public readonly Model Model;
        public readonly string Folder;
        public readonly Job Tool, Lineage, Samsung, Build;
        public Job[] Jobs { get { return new[] { Tool, Lineage, Samsung, Build }; } }
        public volatile bool Running, Ready;
        public volatile string Error;
        volatile bool stop, failed, onlyCheck;

        /// <summary>Chỗ trống cần có lúc cao điểm: gói Samsung 5,9 + LineageOS 1,2 + phần gốc 5,8 + LineageOS mở ra 2,6 + bộ cài 4,6 GB.</summary>
        public const long Space = 21000000000;

        public Preparation(Model m, string folder)
        {
            Model = m;
            Folder = folder;
            Tool = new Job { Name = Known.Samloader.Name, From = Known.Samloader.From, Total = Known.Samloader.Size };
            Lineage = new Job { Name = m.System.Name, From = m.System.From, Total = m.System.Size };
            Samsung = new Job { Name = "Phần mềm gốc " + m.Build, From = "máy chủ Samsung", Total = m.FirmwareSize };
            Build = new Job { Name = "Ghép bộ cài và kiểm từng byte", Note = "làm ngay trên máy tính này", Total = 100 };
        }

        public string ToolExe { get { return Path.Combine(Folder, "samloader", "samloader.exe"); } }
        public string OutSuper { get { return Path.Combine(Folder, Model.Code, "nap-super.img"); } }
        public string OutVbmeta { get { return Path.Combine(Folder, Model.Code, "nap-vbmeta.img"); } }
        public string OutCache { get { return Path.Combine(Folder, Model.Code, "nap-cache.img"); } }
        string StockSuper { get { return Path.Combine(Folder, Model.Code, "goc-super.img"); } }
        string Firmware { get { return Path.Combine(Folder, Model.Code, "samsung"); } }

        public double Progress { get { return (Tool.Part + Lineage.Part * 14 + Samsung.Part * 60 + Build.Part * 25) / 100; } }

        public void Start() { Start(false); }

        /// <summary><paramref name="check"/>: chỉ xem file của lần trước còn dùng được không, không tải gì khi người dùng chưa đồng ý.</summary>
        public void Start(bool check)
        {
            if (Running || Ready) return;
            Running = true;
            Error = null;
            stop = failed = false;
            onlyCheck = check;
            Task.Factory.StartNew(delegate { Guard(); }, TaskCreationOptions.LongRunning);
        }

        public void Stop() { stop = true; }
        bool Stopped() { return stop || failed; }

        /// <summary>File trên máy tính không còn đúng: phải chuẩn bị lại.</summary>
        public void Forget() { Ready = false; }

        /// <summary>Hai việc tải chạy cùng lúc: một việc hỏng thì dừng việc kia, khỏi tải thêm vài GB rồi mới báo.</summary>
        Task Both(Action work)
        {
            return Task.Factory.StartNew(delegate { try { work(); } catch (Exception) { failed = true; throw; } }, TaskCreationOptions.LongRunning);
        }

        void Guard()
        {
            Proc.KeepAwake(true);
            try { Run(); }
            catch (Exception e)
            {
                AggregateException many = e as AggregateException;
                if (many != null)
                {
                    e = many.Flatten().InnerExceptions[0];
                    foreach (Exception x in many.Flatten().InnerExceptions) if (!(x is OperationCanceledException)) e = x;
                }
                if (e is OperationCanceledException) Error = null;
                else
                {
                    Log.Write("chuẩn bị bị lỗi: {0}", e);
                    Error = e is SetupException ? e.Message : e is IOException && Disk.Free(Folder) < 200000000 ? "Ổ đĩa đã đầy. Dọn bớt rồi bấm Thử lại." : "Có trục trặc khi chuẩn bị: " + e.Message;
                }
            }
            finally { Proc.KeepAwake(false); Running = false; }
        }

        public void Run()
        {
            Directory.CreateDirectory(Path.Combine(Folder, Model.Code));
            if (File.Exists(OutSuper))
            {
                // Lần trước đã ghép xong: chỉ cần kiểm lại mã rồi dùng luôn.
                Lineage.Finished = Samsung.Finished = true;
                Build.Note = "có sẵn từ lần trước, đang kiểm lại";
                Build.Total = Model.OutSuperSize;
                if (Verify(delegate(long n) { Build.Done = n; }, Stopped))
                {
                    GetTool();
                    Build.Finished = true;
                    Build.Note = "đúng từng byte với bản đã thử";
                    Ready = true;
                    return;
                }
                Disk.Delete(OutSuper);
                Lineage.Finished = Samsung.Finished = false;
                Build.Done = 0;
                Build.Total = 100;
                Build.Note = "làm ngay trên máy tính này";
            }
            if (onlyCheck) return;
            GetTool();
            if (Disk.Free(Folder) + Have() < Space) throw new SetupException("Cần trống khoảng " + Disk.Gb(Space) + " ở ổ " + Path.GetPathRoot(Path.GetFullPath(Folder)) + " để tải và ghép. Dọn bớt rồi bấm Thử lại.");

            string gz = Path.Combine(Folder, Model.Code, Model.System.File);
            Task a = Both(delegate { Download.Get(Model.System, gz, delegate(long n) { Lineage.Done = n; }, Stopped); Lineage.Finished = true; });
            Task b = Both(delegate { GetFirmware(); Samsung.Finished = true; });
            Task.WaitAll(a, b);
            try { Assemble(gz, Pick("AP_"), Pick("CSC_")); }
            catch (Exception e)
            {
                // Gói Samsung hỏng thì bỏ, để Thử lại là tải lại. Đầy ổ đĩa hay đóng bộ cài thì giữ nguyên phần đã tải.
                if (e is EndOfStreamException || !(e is IOException) && !(e is OperationCanceledException) && !(e is UnauthorizedAccessException)) Spoil();
                throw;
            }
            Disk.Delete(StockSuper);
            Disk.Delete(gz);
            foreach (string f in Directory.GetFiles(Firmware)) Disk.Delete(f);
            Ready = true;
        }

        long Have()
        {
            long n = 0;
            foreach (string f in Directory.GetFiles(Path.Combine(Folder, Model.Code), "*", SearchOption.AllDirectories)) n += new FileInfo(f).Length;
            return n;
        }

        void Spoil()
        {
            Log.Write("bỏ gói Samsung đã tải vì hỏng");
            Samsung.Finished = false;
            Samsung.Done = 0;
            Disk.Delete(StockSuper);
            foreach (string f in Directory.GetFiles(Firmware, "*", SearchOption.AllDirectories)) Disk.Delete(f);
        }

        public bool ToolOk() { return File.Exists(ToolExe) && Bin.Sha256(File.ReadAllBytes(ToolExe)) == Known.SamloaderExe; }

        void GetTool()
        {
            if (!ToolOk())
            {
                string zip = Path.Combine(Folder, Known.Samloader.File);
                Download.Get(Known.Samloader, zip, delegate(long n) { Tool.Done = n; }, Stopped);
                Download.Unzip(zip, Path.Combine(Folder, "samloader"));
                if (!ToolOk()) throw new SetupException("Công cụ ghi máy bị chặn hoặc bị sửa, thường là do phần mềm diệt virus. Cho phép nó rồi bấm Thử lại.");
            }
            Tool.Finished = true;
        }

        string Pick(string prefix)
        {
            string[] f = Directory.GetFiles(Firmware, prefix + "*.tar.md5", SearchOption.AllDirectories);
            if (f.Length != 1) throw new SetupException("Gói phần mềm của Samsung tải về không như mong đợi. Bấm Thử lại.");
            return f[0];
        }

        void GetFirmware()
        {
            Directory.CreateDirectory(Firmware);
            string done = Path.Combine(Firmware, "tai-xong.txt");
            if (File.Exists(done) && Directory.GetFiles(Firmware, "AP_*.tar.md5", SearchOption.AllDirectories).Length == 1 && Directory.GetFiles(Firmware, "CSC_*.tar.md5", SearchOption.AllDirectories).Length == 1) return;
            Disk.Delete(done);
            string args = "download -m " + Model.Code + " -r " + Model.Region + " -v " + Model.Firmware + " -s ap,csc -d " + Proc.Quote(Firmware);
            for (int tries = 0; ; tries++)
            {
                long before = 0;
                foreach (string f in Directory.GetFiles(Firmware, "*", SearchOption.AllDirectories)) before += new FileInfo(f).Length;
                RunResult r = Proc.Run(ToolExe, args, 6 * 3600 * 1000, delegate(System.Diagnostics.Process p) { Samsung.Done = Math.Min(Model.FirmwareSize - 1, before + Proc.WrittenBytes(p)); }, Stopped);
                if (r.Ok) break;
                Log.Write("samloader download: mã {0}: {1}", r.Code, Tail(r.Out));
                if (tries >= 4) throw new SetupException("Không tải được phần mềm gốc từ máy chủ Samsung. Kiểm tra mạng rồi bấm Thử lại, phần đã tải vẫn còn.");
                for (int i = 0; i < 25; i++) { if (Stopped()) throw new OperationCanceledException(); Thread.Sleep(200); }
            }
            File.WriteAllText(done, Model.Firmware);
        }

        public static string Tail(string s)
        {
            string[] l = (s ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" | ", l, Math.Max(0, l.Length - 5), Math.Min(5, l.Length));
        }

        /// <summary>Ghép bộ cài từ ba nguồn. Mỗi nguồn sai mã là dừng.</summary>
        public void Assemble(string gz, string ap, string csc)
        {
            Build.Note = "mở gói phần mềm Samsung";
            byte[] vbmeta, cache;
            using (FileStream f = new FileStream(csc, FileMode.Open, FileAccess.Read, FileShare.Read)) cache = Small(f, "cache.img.lz4");
            using (FileStream f = new FileStream(ap, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            {
                vbmeta = Small(f, "vbmeta.img.lz4");
                long at, size;
                Tar.Find(f, "super.img.lz4", out at, out size);
                using (FileStream o = new FileStream(StockSuper, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                using (SliceStream s = new SliceStream(f, at, size))
                    Lz4.Decode(s, o, delegate { Build.Done = 5 + 25 * s.Position / size; }, Stopped);
            }
            Check(Bin.Sha256(cache), Model.StockCache, "cache.img");
            Check(Bin.Sha256(vbmeta), Model.StockVbmeta, "vbmeta.img");
            File.WriteAllBytes(OutCache, WipeCommand(cache));
            File.WriteAllBytes(OutVbmeta, NoVerify(vbmeta));

            Build.Note = "mở LineageOS";
            string img = Path.Combine(Folder, Model.Code, "lineage.img");
            long total = new FileInfo(gz).Length;
            using (FileStream f = new FileStream(gz, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            using (GZipStream z = new GZipStream(f, CompressionMode.Decompress))
            using (FileStream o = new FileStream(img, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            {
                byte[] b = new byte[1 << 20];
                for (int n; (n = z.Read(b, 0, b.Length)) > 0; )
                {
                    if (stop) throw new OperationCanceledException();
                    o.Write(b, 0, n);
                    Build.Done = 30 + 15 * f.Position / total;
                }
            }
            Build.Note = "khóa các cửa không cần thiết trong LineageOS";
            Harden(img);

            Build.Note = "ghép LineageOS vào phần gốc của máy";
            SuperBuilder.Build(StockSuper, "system", img, OutSuper, delegate(long n, long all) { Build.Done = 45 + 30 * n / all; }, Stopped);
            Disk.Delete(img);

            Build.Note = "so từng byte với bản đã thử trên máy thật";
            if (!Verify(delegate(long n) { Build.Done = 75 + 25 * n / Model.OutSuperSize; }, Stopped))
                throw new SetupException("Bộ cài ghép ra không giống bản đã thử nên không dùng. Máy bạn chưa bị đụng tới. Bấm Thử lại.");
            Build.Finished = true;
            Build.Note = "đúng từng byte với bản đã thử";
            Log.Write("ghép xong, ba file đúng mã");
        }

        static void Check(string got, string want, string name)
        {
            if (got != want) throw new SetupException("File " + name + " của Samsung không khớp mã kiểm tra, có thể tải lỗi. Bấm Thử lại.");
        }

        static byte[] Small(Stream tar, string name)
        {
            long at, size;
            Tar.Find(tar, name, out at, out size);
            MemoryStream m = new MemoryStream();
            Lz4.Decode(new SliceStream(tar, at, size), m, null, null);
            return m.ToArray();
        }

        /// <summary>
        /// Phân vùng cache của Samsung vốn chứa sẵn một lệnh cho recovery. Đổi lệnh đó thành xóa dữ liệu,
        /// để máy tự xóa rồi khởi động, người dùng khỏi phải bấm phím vào recovery.
        /// </summary>
        static byte[] WipeCommand(byte[] cache)
        {
            byte[] old = Encoding.ASCII.GetBytes("--data_resizing\n--delete_apn_changes\n");
            byte[] neu = Encoding.ASCII.GetBytes("--wipe_data\n--reason=CaiLineageOS\n".PadRight(old.Length, '\n'));
            int found = -1;
            for (int i = 0; i + old.Length <= cache.Length; i++)
            {
                if (!Bin.Same(cache, i, old, 0, old.Length)) continue;
                if (found >= 0) throw new SetupException("File cache của Samsung không như mong đợi.");
                found = i;
            }
            if (found < 0) throw new SetupException("File cache của Samsung không như mong đợi.");
            byte[] r = (byte[])cache.Clone();
            Buffer.BlockCopy(neu, 0, r, found, neu.Length);
            return r;
        }

        /// <summary>Bật cờ "không kiểm tra" trong vbmeta, vì hệ điều hành mới không có chữ ký của Samsung.</summary>
        static byte[] NoVerify(byte[] vbmeta)
        {
            if (Bin.Text(vbmeta, 0, 4) != "AVB0") throw new SetupException("File vbmeta của Samsung không như mong đợi.");
            byte[] r = (byte[])vbmeta.Clone();
            r[123] = 3;
            return r;
        }

        /// <summary>
        /// Bản LineageOS chung để cửa adb mở sẵn cho nhóm phát triển. Máy dùng hằng ngày thì phải khóa lại:
        /// bỏ phần nối ra máy chủ hỗ trợ từ xa, và cắm cáp vào thì phải bấm cho phép trên màn hình.
        /// Mấy dòng chữ dưới đây nằm trong bản đã chạy thật trên máy, đổi một chữ là lệch mã kiểm tra, nên giữ y nguyên.
        /// </summary>
        static void Harden(string img)
        {
            using (Ext4 e = new Ext4(img))
            {
                e.Replace("/system/bin/phh-remotectl.sh", "#!/system/bin/sh\n# Da khoa: may nay la camera trong nha, khong cho dieu khien tu xa.\nexit 0\n");
                e.Patch("/system/etc/init/phh-remotectl.rc", "setprop persist.adb.tcp.port 5555", "setprop persist.adb.tcp.port 0   ", 1);
                e.Patch("/system/build.prop", "ro.adb.secure=0", "ro.adb.secure=1", 3);
                e.Patch("/system/system_ext/etc/build.prop", "ro.adb.secure=0", "ro.adb.secure=1", 1);
            }
        }

        /// <summary>Ba file sẽ nạp có đúng từng byte với bản đã nạp vào máy thật không.</summary>
        public bool Verify(Action<long> progress, Func<bool> cancel)
        {
            return File.Exists(OutCache) && File.Exists(OutVbmeta) && File.Exists(OutSuper)
                && Bin.Sha256(File.ReadAllBytes(OutCache)) == Model.OutCache
                && Bin.Sha256(File.ReadAllBytes(OutVbmeta)) == Model.OutVbmeta
                && Bin.Sha256File(OutSuper, progress, cancel) == Model.OutSuper;
        }
    }
}
