using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PhonixPhoneSetup
{
    enum FlashStage { Idle, Checking, Rebooting, Driver, Writing, Replug, Done, Failed }

    /// <summary>
    /// Ghi LineageOS vào máy. Chỉ ghi ba phân vùng cache, vbmeta và super.
    /// KHÔNG BAO GIỜ ghi phần khởi động (preloader, lk, tee): sai một lần là máy chết hẳn.
    /// </summary>
    sealed class Flash
    {
        readonly Watcher watcher;
        public volatile FlashStage Stage;
        public volatile string Error;
        public double Progress;
        public DateTime Finished;
        /// <summary>Windows không tự lấy driver Samsung, bộ cài đang tải và cài giúp.</summary>
        public volatile bool FetchingDriver;
        /// <summary>Tập dượt: đi hết đường ghi máy nhưng chỉ đọc bảng phân vùng ra file này, không ghi gì vào máy.</summary>
        public string PitOnly;
        /// <summary>Lần cắm cáp đã dùng để chào máy. Mỗi lần cắm, chế độ Download chỉ nhận lời chào một lần.</summary>
        DateTime? greeted;

        public Flash(Watcher w) { watcher = w; }

        // ------------------------------------------------------------ dấu để lại trên máy tính, phòng khi mất điện giữa chừng

        public const string Half = "dang ghi", Whole = "da ghi xong";

        static string Mark(string folder, Model m) { return Path.Combine(folder, m.Code, "dang-ghi.txt"); }

        /// <summary>Dòng đầu là tình trạng, dòng sau là dấu riêng của chiếc điện thoại (mã băm, không phải số máy).</summary>
        static void Put(string folder, Model m, string state, string phone)
        {
            byte[] b = Encoding.UTF8.GetBytes(state + "\n" + phone);
            using (FileStream f = new FileStream(Mark(folder, m), FileMode.Create, FileAccess.Write)) { f.Write(b, 0, b.Length); f.Flush(true); }
        }

        static string[] Read(string folder, Model m)
        {
            string[] l = { "", "" };
            try
            {
                string f = Mark(folder, m);
                if (!File.Exists(f)) return l;
                string[] t = File.ReadAllText(f).Split('\n');
                for (int i = 0; i < l.Length && i < t.Length; i++) l[i] = t[i].Trim();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return l;
        }

        static Model Marked(string folder, string state)
        {
            foreach (Model m in Known.All) if (Read(folder, m)[0] == state) return m;
            return null;
        }

        /// <summary>Dòng máy mà lần trước ghi chưa xong, null nếu không có.</summary>
        public static Model Unfinished(string folder) { return Marked(folder, Half); }

        /// <summary>Dòng máy đã ghi xong nhưng bộ cài chưa thấy nó tự lên, null nếu không có.</summary>
        public static Model Unproven(string folder) { return Marked(folder, Whole); }

        static string Tag(string serial) { return Bin.Sha256(Encoding.UTF8.GetBytes(serial)).Substring(0, 16); }

        /// <summary>Máy đã tự lên thì không còn gì dở dang, bỏ dấu đi.</summary>
        public static void Settle(string folder, Info i)
        {
            Model m = Known.Find(i.Code);
            if (m == null) return;
            string[] mark = Read(folder, m);
            if (mark[0].Length == 0 || !i.IsLineage && mark[1].Length > 0 && mark[1] != Tag(i.Serial)) return;
            Log.Write("máy đã tự lên, bỏ dấu \"{0}\"", mark[0]);
            Disk.Delete(Mark(folder, m));
        }

        // ------------------------------------------------------------ ghi

        public bool Busy { get { return Stage != FlashStage.Idle && Stage != FlashStage.Done && Stage != FlashStage.Failed; } }

        /// <summary><paramref name="serial"/> null nghĩa là máy đang ở sẵn chế độ Download.</summary>
        public void Start(Preparation prep, string serial)
        {
            if (Busy) return;
            Stage = FlashStage.Checking;
            Progress = 0;
            Error = null;
            Task.Factory.StartNew(delegate
            {
                Proc.KeepAwake(true);
                try { Run(prep, serial); Finished = DateTime.Now; Stage = FlashStage.Done; }
                catch (Exception e)
                {
                    Log.Write("cài hệ điều hành bị lỗi: {0}", e is SetupException ? e.Message : e.ToString());
                    Error = e is SetupException ? e.Message : "Có trục trặc: " + e.Message;
                    Stage = FlashStage.Failed;
                }
                finally { watcher.Hold(false); Proc.KeepAwake(false); }
            }, TaskCreationOptions.LongRunning);
        }

        void Run(Preparation prep, string serial)
        {
            Model m = prep.Model;
            // Kiểm lại lần cuối ngay trước khi ghi: đúng file, đúng công cụ, đúng máy, đúng bản, đã mở khóa.
            if (!prep.ToolOk() || !prep.Verify(delegate(long n) { Progress = (double)n / m.OutSuperSize; }, delegate { return false; }))
            {
                prep.Forget();
                throw new SetupException("File trên máy tính đã bị thay đổi nên không ghi. Bấm Thử lại, bộ cài sẽ chuẩn bị lại phần bị hỏng.");
            }
            string phone = serial != null ? Tag(serial) : Read(prep.Folder, m)[1];
            if (serial != null)
            {
                Info i = Info.Read(serial);
                string why = i == null ? "Mất kết nối với điện thoại. Cắm lại cáp rồi bấm Thử lại." : Refuse(m, i);
                if (why != null) throw new SetupException(why);
                Stage = FlashStage.Rebooting;
                Log.Write("đưa máy vào chế độ Download");
                Adb.On(serial, "reboot download", 20000);
            }
            watcher.Hold(true);
            if (!Wait(90, delegate(PhoneState s) { return s.Link == Link.Download; }))
                throw new SetupException("Máy không vào chế độ Download. Rút cáp, cắm lại rồi bấm Thử lại.");

            for (int failed = 0; ; )
            {
                PhoneState now = watcher.Now;
                if (now.Link != Link.Download || now.Arrived == greeted)
                {
                    Stage = FlashStage.Replug;
                    if (!Wait(1800, delegate(PhoneState s) { return s.Link == Link.Download && s.Arrived != greeted; }))
                        throw new SetupException("Chờ lâu mà chưa thấy cắm lại cáp. Bấm Thử lại khi bạn sẵn sàng.");
                }
                if (!Driver(prep)) continue;
                greeted = watcher.Now.Arrived;
                Thread.Sleep(4000);
                // Hỏi chính cái máy đang cắm, ngay trước khi ghi. Máy không xưng đúng tên thì không ghi, kể cả khi nó im lặng.
                string code = Ask(prep.ToolExe);
                if (code.Length > 0 && !string.Equals(code, m.Code, StringComparison.OrdinalIgnoreCase))
                    throw new SetupException("Máy đang cắm là " + code + ", không phải " + m.Code + ". Chưa ghi gì vào máy đó. Cắm đúng máy rồi bấm Thử lại.");
                if (code.Length > 0 && Write(prep, phone)) return;
                if (++failed > 3) throw new SetupException(code.Length > 0
                    ? "Ghi không xong sau vài lần thử. Máy vẫn còn ở chế độ Download và ghi lại được. Đổi cáp hoặc cổng USB khác rồi bấm Thử lại."
                    : "Điện thoại không cho biết tên máy, nên bộ cài không ghi để khỏi nhầm máy. Đổi cáp hoặc cổng USB khác rồi bấm Thử lại.");
            }
        }

        /// <summary>Hỏi tên máy ngay trong chế độ Download (lệnh DVIF, chỉ đọc). Trả chuỗi rỗng nếu máy không trả lời.</summary>
        public static string Ask(string tool)
        {
            RunResult r = Proc.Run(tool, "detect --json", 15000);
            Match m = Regex.Match(r.Out, "\"modelName\"\\s*:\\s*\"([^\"]*)\"");
            string code = m.Success ? m.Groups[1].Value.Trim() : "";
            // Câu trả lời còn có số máy, nên không chép nguyên văn vào nhật ký.
            Log.Write("tên máy hỏi được trong chế độ Download: {0}", code.Length > 0 ? code : "(máy không trả lời)");
            return code;
        }

        /// <summary>Phần cuối tên bản phần mềm Samsung (8CYE1), so được bản nào mới hơn.</summary>
        static string Age(string build) { return build.Length > 5 ? build.Substring(build.Length - 5) : build; }

        /// <summary>
        /// Lý do không thay hệ điều hành trên máy này được, null nếu được.
        /// Phải xét TRƯỚC khi mở khóa, vì mở khóa là xóa sạch máy.
        /// </summary>
        public static string Unfit(Info i)
        {
            Model m = Known.Find(i.Code);
            if (m == null) return "Bộ cài hiện chỉ làm được " + Known.Names + ".";
            if (i.Build != m.Build)
                return "Máy đang ở bản " + i.Build + (string.CompareOrdinal(Age(i.Build), Age(m.Build)) > 0 ? ", mới hơn bản " + m.Build + " mà bộ cài đã thử. Chờ bộ cài có bản mới."
                    : i.Unlocked ? ", bộ cài chỉ khớp với bản " + m.Build + ". Máy đã mở khóa nên không tự cập nhật được nữa."
                    : ". Vào Settings, Software update, cập nhật tới bản " + m.Build + " trước đã.");
            if (i.Vendor.Length > 0 && i.Vendor != m.Build) return "Các phần của phần mềm trong máy không cùng một bản (" + i.Build + " và " + i.Vendor + "), nên không cài được.";
            if (Regex.IsMatch(i.Kg, "^(Active|Locked)$", RegexOptions.IgnoreCase)) return "Samsung đang khóa máy này từ xa (Knox Guard: " + i.Kg + "), nên không cài được.";
            return null;
        }

        /// <summary>Lý do không được ghi vào máy này ngay bây giờ, null nếu ghi được.</summary>
        public static string Refuse(Model m, Info i)
        {
            if (!string.Equals(i.Code, m.Code, StringComparison.OrdinalIgnoreCase)) return "Máy đang cắm là " + i.Code + ", không phải " + m.Code + ".";
            string why = Unfit(i);
            if (why != null) return why;
            if (!i.Unlocked) return "Máy chưa mở khóa bootloader.";
            if (i.Battery >= 0 && i.Battery < 30) return "Pin còn " + i.Battery + "%. Sạc trên 30% rồi hãy cài, để máy không tắt giữa chừng.";
            return null;
        }

        bool Wait(int seconds, Func<PhoneState, bool> ok)
        {
            for (Stopwatch w = Stopwatch.StartNew(); w.Elapsed.TotalSeconds < seconds; Thread.Sleep(300)) if (ok(watcher.Now)) return true;
            return false;
        }

        /// <summary>Chờ driver Samsung. Trả false nếu máy bị rút ra trong lúc chờ.</summary>
        bool Driver(Preparation prep)
        {
            Stage = FlashStage.Driver;
            // Windows thường tự lấy driver Samsung trong khoảng 15 giây. Driver mặc định của Windows không dùng được:
            // nó cắt đôi câu trả lời của máy nên công cụ ghi không hiểu.
            bool ready = false;
            Func<PhoneState, bool> settled = delegate(PhoneState s)
            {
                ready = s.Link == Link.Download && s.SamsungDriver && !s.DriverBusy;
                return ready || s.Link != Link.Download && s.Seconds > 5;
            };
            if (Wait(40, settled)) return ready;
            Log.Write("Windows chưa tự cài driver Samsung, tải từ Microsoft");
            FetchingDriver = true;
            try
            {
                string error = Drivers.InstallSamsung(prep.Folder, delegate { }, delegate { return false; });
                if (error != null) throw new SetupException(error);
            }
            finally { FetchingDriver = false; }
            if (Wait(60, settled)) return ready;
            throw new SetupException("Driver đã cài nhưng Windows chưa nhận máy. Rút cáp, cắm lại rồi bấm Thử lại.");
        }

        bool Write(Preparation prep, string phone)
        {
            Model m = prep.Model;
            Stage = FlashStage.Writing;
            Progress = 0;
            if (PitOnly != null)
            {
                RunResult pit = Proc.Run(prep.ToolExe, "dump-pit --output " + Proc.Quote(PitOnly), 120000);
                Log.Write("tập dượt, đọc bảng phân vùng: mã {0}, {1}", pit.Code, Preparation.Tail(pit.Out));
                return pit.Ok;
            }
            Put(prep.Folder, m, Half, phone);
            string args = "flash -p " + m.PartCache + " " + Proc.Quote(prep.OutCache) + " -p " + m.PartVbmeta + " " + Proc.Quote(prep.OutVbmeta) + " -p " + m.PartSuper + " " + Proc.Quote(prep.OutSuper);
            Log.Write("bắt đầu ghi {0}, {1}, {2}", m.PartCache, m.PartVbmeta, m.PartSuper);
            Stopwatch w = Stopwatch.StartNew();
            RunResult r = Proc.Run(prep.ToolExe, args, 3600000, delegate(Process p) { Progress = Math.Min(0.995, (double)Proc.WrittenBytes(p) / m.OutSuperSize); });
            Log.Write("công cụ ghi: mã {0}, {1:0} giây, {2}", r.Code, w.Elapsed.TotalSeconds, Preparation.Tail(r.Out));
            if (!r.Ok) return false;
            Progress = 1;
            // Công cụ báo xong chưa chắc máy đã lên được, nên dấu chỉ đổi chứ chưa bỏ. Thấy máy tự lên thì Settle mới bỏ.
            try { Put(prep.Folder, m, Whole, phone); }
            catch (IOException e) { Log.Write("không ghi được dấu: {0}", e.Message); }
            catch (UnauthorizedAccessException e) { Log.Write("không ghi được dấu: {0}", e.Message); }
            return true;
        }
    }
}
