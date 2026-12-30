using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PhonixPhoneSetup
{
    /// <summary>Lỗi có câu giải thích để hiện thẳng cho người dùng.</summary>
    class SetupException : Exception
    {
        public SetupException(string message) : base(message) { }
        public SetupException(string message, Exception inner) : base(message, inner) { }
    }

    static class Bin
    {
        public static int I32(byte[] b, int at) { return b[at] | b[at + 1] << 8 | b[at + 2] << 16 | b[at + 3] << 24; }
        public static uint U32(byte[] b, int at) { return (uint)I32(b, at); }
        public static int U16(byte[] b, int at) { return b[at] | b[at + 1] << 8; }
        public static long I64(byte[] b, int at) { return U32(b, at) | (long)I32(b, at + 4) << 32; }

        public static void Put32(byte[] b, int at, int v)
        {
            b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); b[at + 2] = (byte)(v >> 16); b[at + 3] = (byte)(v >> 24);
        }

        public static void Put16(byte[] b, int at, int v) { b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); }

        public static void ReadFull(Stream s, byte[] b, int at, int n)
        {
            while (n > 0)
            {
                int r = s.Read(b, at, n);
                if (r <= 0) throw new EndOfStreamException("hết dữ liệu giữa chừng");
                at += r;
                n -= r;
            }
        }

        public static byte[] ReadAt(Stream s, long at, int n)
        {
            byte[] b = new byte[n];
            s.Position = at;
            ReadFull(s, b, 0, n);
            return b;
        }

        public static string Text(byte[] b, int at, int max)
        {
            int n = 0;
            while (n < max && b[at + n] != 0) n++;
            return Encoding.ASCII.GetString(b, at, n);
        }

        public static bool Same(byte[] a, int ai, byte[] b, int bi, int n)
        {
            for (int i = 0; i < n; i++) if (a[ai + i] != b[bi + i]) return false;
            return true;
        }

        public static string Hex(byte[] h)
        {
            StringBuilder s = new StringBuilder(h.Length * 2);
            foreach (byte x in h) s.Append(x.ToString("x2"));
            return s.ToString();
        }

        public static string Sha256(byte[] b)
        {
            using (SHA256 h = SHA256.Create()) return Hex(h.ComputeHash(b));
        }

        public static string Sha256File(string path, Action<long> progress, Func<bool> cancel)
        {
            using (SHA256 h = SHA256.Create())
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
            {
                byte[] b = new byte[4 << 20];
                long sum = 0;
                for (int n; (n = f.Read(b, 0, b.Length)) > 0; )
                {
                    if (cancel != null && cancel()) throw new OperationCanceledException();
                    h.TransformBlock(b, 0, n, null, 0);
                    sum += n;
                    if (progress != null) progress(sum);
                }
                h.TransformFinalBlock(b, 0, 0);
                return Hex(h.Hash);
            }
        }
    }

    /// <summary>Tìm một file nằm trong gói .tar.md5 của Samsung mà không giải nén cả gói.</summary>
    static class Tar
    {
        public static void Find(Stream s, string name, out long offset, out long size)
        {
            long at = 0;
            while (at + 512 <= s.Length)
            {
                byte[] h = Bin.ReadAt(s, at, 512);
                if (h[0] == 0) break;
                string n = Bin.Text(h, 0, 100);
                long z = 0;
                if ((h[124] & 0x80) != 0) for (int i = 125; i < 136; i++) z = z << 8 | h[i];
                else foreach (char c in Bin.Text(h, 124, 12).Trim()) z = z * 8 + (c - '0');
                if (n == name) { offset = at + 512; size = z; return; }
                at += 512 + (z + 511) / 512 * 512;
            }
            throw new SetupException("Gói phần mềm của Samsung thiếu file " + name + ".");
        }
    }

    /// <summary>Phần nhìn thấy được của một file lớn, để đọc như một file riêng.</summary>
    sealed class SliceStream : Stream
    {
        readonly Stream s;
        readonly long start, length;
        long at;

        public SliceStream(Stream s, long start, long length) { this.s = s; this.start = start; this.length = length; }

        public override int Read(byte[] b, int o, int n)
        {
            n = (int)Math.Min(n, length - at);
            if (n <= 0) return 0;
            s.Position = start + at;
            n = s.Read(b, o, n);
            at += n;
            return n;
        }

        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return length; } }
        public override long Position { get { return at; } set { throw new NotSupportedException(); } }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }

    /// <summary>Giải nén LZ4 (dạng frame), có kiểm tra mã nội dung.</summary>
    static class Lz4
    {
        static int Le32(Stream s)
        {
            byte[] b = new byte[4];
            Bin.ReadFull(s, b, 0, 4);
            return Bin.I32(b, 0);
        }

        static int One(Stream s)
        {
            int x = s.ReadByte();
            if (x < 0) throw new EndOfStreamException();
            return x;
        }

        public static long Decode(Stream input, Stream output, Action<long> progress, Func<bool> cancel)
        {
            BufferedStream s = new BufferedStream(input, 1 << 20);
            long total = 0;
            for (;;)
            {
                int first = s.ReadByte();
                if (first < 0) return total;
                byte[] rest = new byte[3];
                Bin.ReadFull(s, rest, 0, 3);
                int magic = first | rest[0] << 8 | rest[1] << 16 | rest[2] << 24;
                if ((magic & unchecked((int)0xFFFFFFF0)) == 0x184D2A50)
                {
                    for (long skip = (uint)Le32(s); skip > 0; skip--) One(s);
                    continue;
                }
                if (magic != 0x184D2204) throw new InvalidDataException("không phải dữ liệu LZ4");
                int flg = One(s), bd = One(s);
                bool alone = (flg & 0x20) != 0, blockSum = (flg & 0x10) != 0, hasSize = (flg & 8) != 0, sum = (flg & 4) != 0;
                long size = -1;
                if (hasSize) { long lo = (uint)Le32(s); size = lo | (long)Le32(s) << 32; }
                if ((flg & 1) != 0) Le32(s);
                One(s);
                int max = 1 << (8 + 2 * (bd >> 4 & 7));
                byte[] buf = new byte[65536 + max], src = new byte[max + 64];
                int have = 0;
                long frame = 0;
                Xxh32 h = new Xxh32();
                for (;;)
                {
                    int n = Le32(s);
                    if (n == 0) break;
                    bool stored = n < 0;
                    n &= 0x7FFFFFFF;
                    if (n > src.Length) throw new InvalidDataException("khối LZ4 quá lớn");
                    Bin.ReadFull(s, src, 0, n);
                    if (blockSum) Le32(s);
                    int start = alone ? 0 : have, end;
                    if (stored) { Buffer.BlockCopy(src, 0, buf, start, n); end = start + n; }
                    else end = Block(src, n, buf, start);
                    output.Write(buf, start, end - start);
                    if (sum) h.Update(buf, start, end - start);
                    frame += end - start;
                    have = Math.Min(65536, end);
                    if (!alone) Buffer.BlockCopy(buf, end - have, buf, 0, have);
                    if (progress != null) progress(total + frame);
                    if (cancel != null && cancel()) throw new OperationCanceledException();
                }
                if (sum && Le32(s) != h.Value()) throw new InvalidDataException("sai mã kiểm tra nội dung LZ4");
                if (hasSize && size != frame) throw new InvalidDataException("sai kích thước LZ4");
                total += frame;
            }
        }

        static int Block(byte[] s, int n, byte[] d, int o)
        {
            int i = 0;
            for (;;)
            {
                int t = s[i++], len = t >> 4;
                if (len == 15) for (int x = 255; x == 255; len += x) x = s[i++];
                if (len > 0) { Buffer.BlockCopy(s, i, d, o, len); i += len; o += len; }
                if (i >= n) return o;
                int off = s[i] | s[i + 1] << 8;
                i += 2;
                len = t & 15;
                if (len == 15) for (int x = 255; x == 255; len += x) x = s[i++];
                len += 4;
                int m = o - off;
                if (off == 0 || m < 0) throw new InvalidDataException("dữ liệu LZ4 hỏng");
                if (off >= len) Buffer.BlockCopy(d, m, d, o, len);
                else for (int k = 0; k < len; k++) d[o + k] = d[m + k];
                o += len;
            }
        }

        sealed class Xxh32
        {
            const uint P1 = 0x9E3779B1, P2 = 0x85EBCA77, P3 = 0xC2B2AE3D, P4 = 0x27D4EB2F, P5 = 0x165667B1;
            uint a = unchecked(P1 + P2), b = P2, c = 0, d = unchecked(0u - P1);
            int fill;
            long len;
            readonly byte[] m = new byte[16];

            static uint Rot(uint v, int n) { return v << n | v >> 32 - n; }
            static uint R(uint v, uint x) { unchecked { return Rot(v + x * P2, 13) * P1; } }

            void Eat(byte[] x, int i)
            {
                a = R(a, Bin.U32(x, i));
                b = R(b, Bin.U32(x, i + 4));
                c = R(c, Bin.U32(x, i + 8));
                d = R(d, Bin.U32(x, i + 12));
            }

            public void Update(byte[] x, int i, int n)
            {
                len += n;
                int e = i + n;
                if (fill > 0)
                {
                    while (fill < 16 && i < e) m[fill++] = x[i++];
                    if (fill < 16) return;
                    Eat(m, 0);
                    fill = 0;
                }
                for (; i + 16 <= e; i += 16) Eat(x, i);
                while (i < e) m[fill++] = x[i++];
            }

            public int Value()
            {
                unchecked
                {
                    uint h = len >= 16 ? Rot(a, 1) + Rot(b, 7) + Rot(c, 12) + Rot(d, 18) : P5;
                    h += (uint)len;
                    int i = 0;
                    for (; i + 4 <= fill; i += 4) h = Rot(h + Bin.U32(m, i) * P3, 17) * P4;
                    for (; i < fill; i++) h = Rot(h + m[i] * P5, 11) * P1;
                    h = (h ^ h >> 15) * P2;
                    h = (h ^ h >> 13) * P3;
                    return (int)(h ^ h >> 16);
                }
            }
        }
    }

    // ---------------------------------------------------------------- định dạng sparse của Android

    sealed class Chunk
    {
        public int Type, Blocks, Start, Fill;
        public long Data;
    }

    sealed class Sparse : IDisposable
    {
        public const int Magic = unchecked((int)0xED26FF3A), Raw = 0xCAC1, FillType = 0xCAC2, Skip = 0xCAC3, Crc = 0xCAC4;
        public readonly FileStream File;
        public readonly int BlockSize, TotalBlocks;
        public readonly List<Chunk> Chunks = new List<Chunk>();

        public Sparse(string path)
        {
            File = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
            byte[] h = Bin.ReadAt(File, 0, 28);
            if (Bin.I32(h, 0) != Magic) throw new InvalidDataException("không phải file sparse");
            int header = Bin.U16(h, 8), chunkHeader = Bin.U16(h, 10);
            BlockSize = Bin.I32(h, 12);
            TotalBlocks = Bin.I32(h, 16);
            long at = header;
            int block = 0;
            for (int i = 0, n = Bin.I32(h, 20); i < n; i++)
            {
                byte[] c = Bin.ReadAt(File, at, 12);
                Chunk k = new Chunk { Type = Bin.U16(c, 0), Blocks = Bin.I32(c, 4), Start = block, Data = at + chunkHeader };
                long size = Bin.U32(c, 8);
                if (k.Type == Raw && size != chunkHeader + (long)k.Blocks * BlockSize) throw new InvalidDataException("mảnh sparse sai kích thước");
                if (k.Type == FillType) k.Fill = Bin.I32(Bin.ReadAt(File, k.Data, 4), 0);
                if (k.Type != Crc) { Chunks.Add(k); block += k.Blocks; }
                at += size;
            }
            if (block != TotalBlocks) throw new InvalidDataException("file sparse thiếu khối");
        }

        /// <summary>Đọc như thể file đã được bung ra đĩa đầy đủ.</summary>
        public void Read(long offset, byte[] b, int at, int n)
        {
            int lo = 0, hi = Chunks.Count - 1, block = (int)(offset / BlockSize);
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Chunks[mid].Start <= block) lo = mid; else hi = mid - 1;
            }
            while (n > 0)
            {
                Chunk c = Chunks[lo++];
                long inside = offset - (long)c.Start * BlockSize;
                int m = (int)Math.Min(n, (long)c.Blocks * BlockSize - inside);
                if (m <= 0) continue;
                if (c.Type == Raw) { File.Position = c.Data + inside; Bin.ReadFull(File, b, at, m); }
                else if (c.Type == Skip || c.Fill == 0) Array.Clear(b, at, m);
                else for (int i = 0; i < m; i++) b[at + i] = (byte)(c.Fill >> (int)((inside + i & 3) * 8));
                offset += m;
                at += m;
                n -= m;
            }
        }

        public void Dispose() { File.Dispose(); }
    }

    // ---------------------------------------------------------------- bảng phân vùng con trong super

    sealed class Extent { public long Sectors, Target; public int Type; }

    static class SuperTable
    {
        public static List<Extent> Find(Sparse s, string part, out long size)
        {
            byte[] g = new byte[4096];
            s.Read(4096, g, 0, 4096);
            if (Bin.I32(g, 0) != 0x616c4467) throw new InvalidDataException("không thấy bảng phân vùng con trong super");
            byte[] m = new byte[Bin.I32(g, 40)];
            s.Read(12288, m, 0, m.Length);
            if (Bin.I32(m, 0) != 0x414C5030) throw new InvalidDataException("bảng phân vùng con hỏng");
            int head = Bin.I32(m, 8);
            int po = head + Bin.I32(m, 80), pn = Bin.I32(m, 84), ps = Bin.I32(m, 88), eo = head + Bin.I32(m, 92), es = Bin.I32(m, 100);
            for (int i = 0; i < pn; i++)
            {
                int at = po + i * ps;
                if (Bin.Text(m, at, 36) != part) continue;
                List<Extent> list = new List<Extent>();
                size = 0;
                for (int k = Bin.I32(m, at + 40), e = k + Bin.I32(m, at + 44); k < e; k++)
                {
                    Extent x = new Extent { Sectors = Bin.I64(m, eo + k * es), Type = Bin.I32(m, eo + k * es + 8), Target = Bin.I64(m, eo + k * es + 12) };
                    list.Add(x);
                    size += x.Sectors * 512;
                }
                return list;
            }
            throw new InvalidDataException("super không có phân vùng " + part);
        }
    }

    // ---------------------------------------------------------------- ghép

    static class SuperBuilder
    {
        /// <summary>
        /// Thay một phân vùng con trong super.img gốc bằng bản khác, giữ nguyên từng byte của mọi phân vùng còn lại.
        /// Chỉ dùng những loại mảnh mà bản gốc vốn có, để bộ nạp trong máy chỉ gặp thứ nó hiểu.
        /// </summary>
        public static void Build(string stock, string part, string image, string output, Action<long, long> progress, Func<bool> cancel)
        {
            using (Sparse s = new Sparse(stock))
            using (FileStream neu = new FileStream(image, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
            {
                int bs = s.BlockSize, total = s.TotalBlocks;
                long room;
                List<Extent> extents = SuperTable.Find(s, part, out room);
                if (neu.Length > room) throw new InvalidDataException("bản mới to hơn phân vùng " + part);
                if (neu.Length % bs != 0) throw new InvalidDataException("kích thước bản mới lẻ khối");
                int newBlocks = (int)(neu.Length / bs);

                int[] where = new int[total];
                for (int i = 0; i < total; i++) where[i] = -1;
                int next = 0;
                foreach (Extent e in extents)
                {
                    long from = e.Target * 512, n = e.Sectors * 512;
                    if (e.Type != 0 || from % bs != 0 || n % bs != 0) throw new InvalidDataException("phân vùng " + part + " không nằm gọn theo khối");
                    for (long i = 0; i < n / bs; i++) where[from / bs + i] = next++;
                }

                bool fillOk = false;
                int maxRaw = 1, maxFill = 1;
                int[] type = new int[total], value = new int[total];
                foreach (Chunk c in s.Chunks)
                {
                    if (c.Type == Sparse.Raw) maxRaw = Math.Max(maxRaw, c.Blocks);
                    if (c.Type == Sparse.FillType) { maxFill = Math.Max(maxFill, c.Blocks); fillOk |= c.Fill == 0; }
                    for (int i = c.Start; i < c.Start + c.Blocks; i++) { type[i] = c.Type; value[i] = c.Type == Sparse.FillType ? c.Fill : 0; }
                }
                bool[] empty = fillOk ? EmptyBlocks(neu, newBlocks, bs) : new bool[newBlocks];
                for (int i = 0; i < total; i++)
                {
                    if (where[i] < 0) continue;
                    value[i] = 0;
                    type[i] = where[i] >= newBlocks ? Sparse.Skip : empty[where[i]] ? Sparse.FillType : Sparse.Raw;
                }
                // 4 KB đầu super chỉ chứa chữ ký của Samsung cho bản gốc. Nội dung đã đổi nên chữ ký hết đúng, để trống.
                if (type[0] != Sparse.Raw || where[0] >= 0) throw new InvalidDataException("khối đầu super không như mong đợi");

                List<Chunk> plan = new List<Chunk>();
                long size = 28;
                for (int i = 0; i < total; )
                {
                    int t = type[i], limit = t == Sparse.Raw ? maxRaw : t == Sparse.FillType ? maxFill : total, e = i + 1;
                    while (e < total && e - i < limit && type[e] == t && (t != Sparse.FillType || value[e] == value[i])) e++;
                    plan.Add(new Chunk { Type = t, Start = i, Blocks = e - i, Fill = value[i] });
                    size += 12 + (t == Sparse.Raw ? (long)(e - i) * bs : t == Sparse.FillType ? 4 : 0);
                    i = e;
                }

                using (FileStream o = new FileStream(output, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    o.SetLength(size);
                    byte[] h = new byte[28];
                    Bin.Put32(h, 0, Sparse.Magic);
                    Bin.Put16(h, 4, 1);
                    Bin.Put16(h, 8, 28);
                    Bin.Put16(h, 10, 12);
                    Bin.Put32(h, 12, bs);
                    Bin.Put32(h, 16, total);
                    Bin.Put32(h, 20, plan.Count);
                    o.Write(h, 0, 28);
                    long done = 28;
                    byte[] buf = new byte[1024 * bs];
                    foreach (Chunk c in plan)
                    {
                        long body = c.Type == Sparse.Raw ? (long)c.Blocks * bs : c.Type == Sparse.FillType ? 4 : 0;
                        Bin.Put16(h, 0, c.Type);
                        Bin.Put16(h, 2, 0);
                        Bin.Put32(h, 4, c.Blocks);
                        Bin.Put32(h, 8, (int)(12 + body));
                        o.Write(h, 0, 12);
                        if (c.Type == Sparse.FillType) { Bin.Put32(h, 0, c.Fill); o.Write(h, 0, 4); }
                        if (c.Type == Sparse.Raw)
                        {
                            for (int k = c.Start, end = c.Start + c.Blocks; k < end; )
                            {
                                bool inside = where[k] >= 0;
                                int f = k + 1;
                                while (f < end && f - k < 1024 && where[f] >= 0 == inside && (!inside || where[f] == where[f - 1] + 1)) f++;
                                int n = (f - k) * bs;
                                if (inside) { neu.Position = (long)where[k] * bs; Bin.ReadFull(neu, buf, 0, n); }
                                else s.Read((long)k * bs, buf, 0, n);
                                if (k == 0) Array.Clear(buf, 0, bs);
                                o.Write(buf, 0, n);
                                k = f;
                                done += n;
                                if (progress != null) progress(done, size);
                                if (cancel != null && cancel()) throw new OperationCanceledException();
                            }
                        }
                    }
                    o.Flush(true);
                    if (o.Position != size) throw new InvalidDataException("bộ cài ghép ra sai kích thước");
                }
            }
        }

        static bool[] EmptyBlocks(FileStream f, int blocks, int bs)
        {
            bool[] r = new bool[blocks];
            byte[] b = new byte[bs * 1024];
            f.Position = 0;
            for (int i = 0; i < blocks; i += 1024)
            {
                int n = Math.Min(1024, blocks - i);
                Bin.ReadFull(f, b, 0, n * bs);
                for (int k = 0; k < n; k++)
                {
                    int x = k * bs, e = x + bs;
                    while (x < e && b[x] == 0) x++;
                    r[i + k] = x == e;
                }
            }
            return r;
        }
    }

    // ---------------------------------------------------------------- đọc ext4, và sửa chữ ngay tại chỗ

    sealed class Ext4 : IDisposable
    {
        struct Piece { public long To, From; public int Size; }

        readonly FileStream f;
        readonly int bs, perGroup, inodeSize, desc, first;
        readonly bool wide;

        public Ext4(string path)
        {
            f = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 1 << 16);
            byte[] s = Bin.ReadAt(f, 1024, 1024);
            if (Bin.U16(s, 56) != 0xEF53) throw new InvalidDataException("không phải ext4");
            bs = 1024 << Bin.I32(s, 24);
            first = Bin.I32(s, 20);
            perGroup = Bin.I32(s, 40);
            inodeSize = Bin.U16(s, 88);
            wide = (Bin.I32(s, 96) & 0x80) != 0;
            desc = wide ? Bin.U16(s, 254) : 32;
        }

        byte[] Inode(int n)
        {
            byte[] d = Bin.ReadAt(f, (long)(first + 1) * bs + (long)((n - 1) / perGroup) * desc, desc);
            long table = Bin.U32(d, 8) | (wide ? (long)Bin.I32(d, 40) << 32 : 0);
            return Bin.ReadAt(f, table * bs + (long)((n - 1) % perGroup) * inodeSize, inodeSize);
        }

        static long Size(byte[] i) { return Bin.U32(i, 4) | (long)Bin.I32(i, 108) << 32; }

        List<Piece> Pieces(byte[] inode)
        {
            if ((Bin.I32(inode, 32) & 0x80000) == 0) throw new InvalidDataException("inode kiểu cũ");
            byte[] e = new byte[60];
            Buffer.BlockCopy(inode, 40, e, 0, 60);
            List<Piece> list = new List<Piece>();
            Walk(e, Size(inode), list);
            return list;
        }

        void Walk(byte[] e, long size, List<Piece> list)
        {
            if (Bin.U16(e, 0) != 0xF30A) throw new InvalidDataException("extent hỏng");
            for (int k = 1, n = Bin.U16(e, 2), depth = Bin.U16(e, 6); k <= n; k++)
            {
                int at = k * 12;
                if (depth > 0)
                {
                    Walk(Bin.ReadAt(f, (Bin.U32(e, at + 4) | (long)Bin.U16(e, at + 8) << 32) * bs, bs), size, list);
                    continue;
                }
                int len = Bin.U16(e, at + 4);
                if (len > 32768) throw new InvalidDataException("đoạn chưa ghi");
                Piece p;
                p.To = Bin.U32(e, at) * (long)bs;
                p.From = (Bin.U32(e, at + 8) | (long)Bin.U16(e, at + 6) << 32) * bs;
                p.Size = (int)Math.Min((long)len * bs, size - p.To);
                if (p.Size > 0) list.Add(p);
            }
        }

        byte[] Data(byte[] inode)
        {
            int n = (int)Size(inode);
            byte[] d = new byte[n];
            if ((Bin.U16(inode, 0) & 0xF000) == 0xA000 && n < 60) { Buffer.BlockCopy(inode, 40, d, 0, n); return d; }
            foreach (Piece p in Pieces(inode)) { f.Position = p.From; Bin.ReadFull(f, d, (int)p.To, p.Size); }
            return d;
        }

        byte[] Find(string path, int hops)
        {
            if (hops > 10) throw new InvalidDataException("liên kết vòng: " + path);
            byte[] i = Inode(2);
            string done = "";
            string[] parts = path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int k = 0; k < parts.Length; k++)
            {
                byte[] d = Data(i);
                int found = 0;
                for (int at = 0; at + 8 <= d.Length; )
                {
                    int rec = Bin.U16(d, at + 4), len = d[at + 6];
                    if (rec < 8) break;
                    if (Bin.I32(d, at) != 0 && Encoding.UTF8.GetString(d, at + 8, len) == parts[k]) { found = Bin.I32(d, at); break; }
                    at += rec;
                }
                if (found == 0) throw new InvalidDataException("không có " + path);
                i = Inode(found);
                if ((Bin.U16(i, 0) & 0xF000) == 0xA000 && k < parts.Length - 1)
                {
                    string to = Encoding.UTF8.GetString(Data(i));
                    return Find((to.StartsWith("/") ? to : done + "/" + to) + "/" + string.Join("/", parts, k + 1, parts.Length - k - 1), hops + 1);
                }
                done += "/" + parts[k];
            }
            return i;
        }

        public byte[] ReadFile(string path) { return Data(Find(path, 0)); }

        void Store(string path, byte[] d)
        {
            List<Piece> pieces = Pieces(Find(path, 0));
            long sum = 0;
            foreach (Piece p in pieces) sum += p.Size;
            if (sum != d.Length) throw new InvalidDataException(path + ": không sửa tại chỗ được");
            foreach (Piece p in pieces) { f.Position = p.From; f.Write(d, (int)p.To, p.Size); }
            f.Flush(true);
            byte[] again = ReadFile(path);
            if (again.Length != d.Length || !Bin.Same(again, 0, d, 0, d.Length)) throw new InvalidDataException(path + ": đọc lại không khớp");
        }

        /// <summary>Thay chữ cùng độ dài. Số chỗ tìm thấy khác <paramref name="count"/> thì không ghi gì.</summary>
        public void Patch(string path, string from, string to, int count)
        {
            byte[] a = Encoding.UTF8.GetBytes(from), b = Encoding.UTF8.GetBytes(to), d = ReadFile(path);
            if (a.Length != b.Length) throw new ArgumentException("hai chuỗi khác độ dài");
            int n = 0;
            for (int i = 0; i + a.Length <= d.Length; i++)
            {
                if (!Bin.Same(d, i, a, 0, a.Length)) continue;
                Buffer.BlockCopy(b, 0, d, i, b.Length);
                i += a.Length - 1;
                n++;
            }
            if (n != count) throw new InvalidDataException(path + ": thấy " + n + " chỗ, phải là " + count);
            Store(path, d);
        }

        /// <summary>Thay cả nội dung file, phần còn lại lấp bằng dòng trống.</summary>
        public void Replace(string path, string text)
        {
            byte[] t = Encoding.UTF8.GetBytes(text), d = ReadFile(path);
            if (t.Length > d.Length) throw new InvalidDataException("nội dung mới dài hơn file");
            for (int i = 0; i < d.Length; i++) d[i] = i < t.Length ? t[i] : (byte)'\n';
            Store(path, d);
        }

        public void Dispose() { f.Dispose(); }
    }
}
