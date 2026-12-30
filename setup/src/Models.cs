using System;

namespace PhonixPhoneSetup
{
    /// <summary>Một file tải về: từ đâu, dài bao nhiêu, mã kiểm tra phải ra bao nhiêu.</summary>
    sealed class Item
    {
        public string Name, From, Url, File, Sha256;
        public long Size;
    }

    /// <summary>
    /// Hồ sơ một dòng máy đã cài thử thành công ngoài đời.
    /// Ba mã Out* là mã của đúng ba file đã nạp vào máy thật. Ghép ra khác một byte là bộ cài dừng, không nạp.
    /// Đừng thêm máy mới khi chưa tự tay thử trên máy đó: nạp sai có thể làm hỏng máy.
    /// </summary>
    sealed class Model
    {
        /// <summary>Brand viết giống tên hãng trong bảng mã USB ở Phone.cs.</summary>
        public string Brand, Code, Name, Region, Build, Firmware;
        public Item System;
        public long FirmwareSize;
        public string StockSuper, StockVbmeta, StockCache;
        public string OutSuper, OutVbmeta, OutCache;
        public long OutSuperSize;
        /// <summary>Tên phân vùng theo đúng bảng phân vùng của máy, chữ thường.</summary>
        public string PartSuper = "super", PartVbmeta = "vbmeta", PartCache = "cache";
    }

    static class Known
    {
        /// <summary>Công cụ adb của Google, để nói chuyện với điện thoại.</summary>
        public static readonly Item PlatformTools = new Item
        {
            Name = "Công cụ kết nối điện thoại (adb)",
            From = "Google",
            Url = "https://dl.google.com/android/repository/platform-tools_r37.0.3-win.zip",
            File = "platform-tools_r37.0.3-win.zip",
            Size = 8188601,
            Sha256 = "89d108360a3bf2924d3bea837239edaccc22fd6ff5befd3787c4348a9fe4f09d"
        };

        /// <summary>Tải phần mềm gốc từ máy chủ Samsung và ghi vào máy ở chế độ Download.</summary>
        public static readonly Item Samloader = new Item
        {
            Name = "Công cụ ghi máy Samsung (samloader-rs)",
            From = "GitHub, topjohnwu",
            Url = "https://github.com/topjohnwu/samloader-rs/releases/download/3.0.0/samloader-v3.0.0-windows-x86_64.zip",
            File = "samloader-v3.0.0-windows-x86_64.zip",
            Size = 1824950,
            Sha256 = "37e3b6a62add0626b25a3f8a777b27cf2df5cb2253919f93de07de5c79752932"
        };

        /// <summary>Mã của samloader.exe trong gói trên. Kiểm trước mỗi lần ghi, phòng khi file bị cắt cụt hay bị sửa.</summary>
        public const string SamloaderExe = "c5a4bfafa808d34c638a2b45414ca19d90a139f3e419273e241e38c69a9a6e93";

        /// <summary>Driver USB của Samsung, bản Microsoft phát hành qua Windows Update. Chỉ dùng khi Windows không tự lấy.</summary>
        public static readonly Item SamsungDriver = new Item
        {
            Name = "Driver USB của Samsung 2.21.4",
            From = "Microsoft Update",
            Url = "https://catalog.s.download.windowsupdate.com/d/msdownload/update/driver/drvs/2026/05/4e856706-1b86-40c9-a423-f91d7d705817_8f6e9f3ca9b1f1b44a86cb70216ee23a63008659.cab",
            File = "samsung-usb-2.21.4.cab",
            Size = 4950537,
            Sha256 = "b2db4556931086b8f38fb69960e6d26932902e5e114be65ab9a26f2b0a5dfe68"
        };

        static readonly Model[] models =
        {
            new Model
            {
                Brand = "Samsung",
                Code = "SM-A037F",
                Name = "Galaxy A03s",
                Region = "XXV",
                Build = "A037FXXS8CYE1",
                Firmware = "A037FXXS8CYE1/A037FOLM8CYE1/A037FXXS8CYE1/A037FXXS8CYE1",
                FirmwareSize = 5904926945,
                System = new Item
                {
                    Name = "LineageOS 21 (bản chung của AndyYan)",
                    From = "SourceForge, andyyan-gsi",
                    Url = "https://downloads.sourceforge.net/project/andyyan-gsi/lineage-21-pre-qpr2-td/lineage-21.0-20261220-UNOFFICIAL-arm64_bvN.img.gz",
                    File = "lineage-21.0-20261220-UNOFFICIAL-arm64_bvN.img.gz",
                    Size = 1152548929,
                    Sha256 = "466edaa14aa87b7187839ced6d656ab945e2a3ba3a9ad317eb167589889e26f1"
                },
                StockSuper = "ad8211e07296a1d1f9cb2cd4cc36d132ca201bc4a89d2f8c2fc4e65c81fb5853",
                StockVbmeta = "919c91260a9a6450c9506df7b5ff23249ff93da2f3485fcc97e30d67db45b6d3",
                StockCache = "de21de491c8dd643d0ecf0b2335295c9e2b957710d9dd25c4a4b32371c5e3ca8",
                OutSuper = "1a84e75d6950fa1d70b6d75aa3a71bb4d4f171b110d2a62eeb9d350dbf4027b5",
                OutSuperSize = 4627158004,
                OutVbmeta = "e8635308c0d5cf4a02d4df3c412aa203ac921a55997771719f996dc3413a9ea1",
                OutCache = "34286b9a90b6282dcee154cb167ab4eadd982eca00ab6e3de52ee81ba4ca3515"
            }
        };

        public static Model[] All { get { return models; } }

        public static Model Find(string code)
        {
            foreach (Model m in models) if (string.Equals(m.Code, code, StringComparison.OrdinalIgnoreCase)) return m;
            return null;
        }

        /// <summary>
        /// Chỉ mới biết hãng: có thể là một dòng làm được không? Mã USB của Google là mã chung của Android
        /// (LineageOS cũng dùng), nên không nói lên hãng nào.
        /// </summary>
        public static bool Maybe(string brand)
        {
            return brand.Length == 0 || brand == "Google" || Array.Exists(models, delegate(Model m) { return m.Brand == brand; });
        }

        public static string Names
        {
            get { return string.Join(", ", Array.ConvertAll(models, delegate(Model m) { return m.Name + " (" + m.Code + ")"; })); }
        }
    }
}
