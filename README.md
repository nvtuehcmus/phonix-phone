<p align="center"><img src="docs/logo.svg" width="150" alt="Logo Phonix Phone, hình phượng hoàng"></p>
<h1 align="center">Phonix Phone: hồi sinh điện thoại cũ bị lag</h1>
<p align="center"><b>Cho máy cũ sống lại.</b> &nbsp;·&nbsp; Tác giả: <a href="https://github.com/nvtuehcmus">nvtuehcmus</a> &nbsp;·&nbsp; <a href="README.en.md">English</a></p>

Điện thoại cũ bị lag, mở gì cũng phải chờ? Phonix Phone **hồi sinh điện thoại cũ** bằng cách thay phần mềm nặng nề của hãng bằng **LineageOS**, một bản Android gọn nhẹ. Miễn phí, mã nguồn mở.

Tự cài ROM thì thường phải tìm đúng bản cho máy, cài driver rồi gõ lệnh. Ở đây bạn chỉ mở một file và cắm cáp. Bộ cài tự nhận máy, tự tải driver và phần mềm đúng cho máy đó, rồi chỉ từng phím phải bấm, có hình.

Hiện làm được với **Samsung Galaxy A03s (SM-A037F)**. Máy khác thì bộ cài chỉ xem rồi báo, không đổi gì trong máy.

Tên lấy ý từ phượng hoàng (phoenix): cháy thành tro rồi sống lại.

## Tải Phonix-Phone-Setup.exe

**File cài chưa đăng**, vì còn phải thử trọn một lượt trên máy thật. Thử đạt thì nó nằm ở [trang tải](../../releases).

### Cách hồi sinh điện thoại cũ

1. Tải file cài về máy tính Windows 10 hoặc 11 rồi mở lên.
2. Cắm điện thoại vào bằng cáp USB.
3. Bộ cài nhận ra máy, nói rõ được gì mất gì, rồi chỉ từng bước có hình. Bạn làm theo là xong.

Windows có thể hiện bảng xanh "Windows protected your PC", vì file này chưa mua chữ ký số. Nếu bạn tải từ đúng trang này thì bấm **More info**, rồi **Run anyway**. Muốn chắc chắn thì so mã SHA-256 ghi ở trang tải.

| | |
|---|---|
| ![Bộ cài Phonix Phone, hồi sinh điện thoại cũ bằng LineageOS](docs/hoi-sinh-dien-thoai-cu.png) | ![Cắm cáp là tự nhận ra Samsung Galaxy A03s](docs/tu-nhan-may-galaxy-a03s.png) |
| ![Chỉ phím phải bấm để mở khóa bootloader Galaxy A03s](docs/mo-khoa-bootloader-galaxy-a03s.png) | ![Cài xong LineageOS, máy cũ đã sống lại](docs/cai-xong-lineageos-galaxy-a03s.png) |

Chuẩn bị gì, bị kẹt thì làm sao: xem [hướng dẫn](HUONG-DAN.md).

## Điện thoại nào hồi sinh được

| Máy | Hồi sinh được chưa |
|---|---|
| Samsung Galaxy A03s (SM-A037F), bản A037FXXS8CYE1 | Được |
| Máy khác | Chưa |

Galaxy A03s đang ở bản cũ hơn thì vào **Settings → Software update** cập nhật trước.

Bộ cài chỉ nhận dòng máy đã cài thử trên máy thật, vì ghi nhầm bản thì máy không lên được. Bạn có máy khác thì xem nó có trong [danh sách LineageOS chính thức](https://wiki.lineageos.org/devices/) không.

## Cài LineageOS cho Samsung Galaxy A03s (SM-A037F)

LineageOS chưa có bản chính thức cho máy này. Bộ cài ghép bản LineageOS 21 chung (GSI) với phần gốc của Samsung, rồi so từng byte với bản đang chạy trên một chiếc A03s thật.

Máy lên Android 14, không còn ứng dụng cài sẵn của hãng. Phần hệ thống gọn từ 3,7 GB còn 2,6 GB.

### Đọc trước khi cài

- Máy bị **xóa sạch**, không lấy lại được.
- Mất **vĩnh viễn** bảo hành, Samsung Pay và Thư mục bảo mật, kể cả khi sau này cài lại phần mềm gốc.
- **Không có sẵn CH Play.** Ứng dụng nào cần dịch vụ của Google thì có thể không chạy.
- Đừng trông vào nghe gọi, phần này chưa thử.
- Bản LineageOS này không tự cập nhật bảo mật, nên đừng dùng máy cho ngân hàng hay email chính.
- Bộ cài chưa có nút đưa máy về phần mềm gốc của Samsung.
- Chỉ làm trên máy của chính bạn. Bộ cài mở khóa theo cách chính thức của Samsung, không vượt khóa tài khoản và không mở được máy bị khóa.
- Bạn tự chịu trách nhiệm với máy của mình. Phần mềm này miễn phí và không kèm bảo đảm nào.

### Cách mở khóa bootloader Galaxy A03s

Bộ cài chỉ đúng các bước này, có hình và vòng đếm giây. Mở khóa là máy tự xóa sạch, nên chép ảnh và danh bạ ra trước.

1. Đăng xuất hết tài khoản Google và Samsung trên máy.
2. Vào **Settings → About phone → Software information**, chạm **Build number** 7 lần. Vào **Developer options**, bật **OEM unlocking** và **USB debugging**.
3. Tắt máy, rút cáp.
4. Giữ cả hai đầu phím âm lượng, vừa giữ vừa cắm cáp vào máy tính. Có khi 20 giây mới hiện màn hình xanh có chữ **Warning**.
5. Giữ phím tăng âm lượng khoảng 10 giây, tới khi hiện **Unlock bootloader?**. Bấm nhanh một cái thì máy vào chế độ Download, phải làm lại từ bước 3.
6. Bấm tăng âm lượng một cái để đồng ý. Máy tự xóa rồi khởi động lại.

### Bộ cài giữ an toàn bằng cách nào

- Chỉ ghi ba phân vùng `cache`, `vbmeta` và `super`. **Không bao giờ ghi phần khởi động**, là phần mà sai một lần thì máy chết hẳn.
- Mỗi thứ tải về đều được kiểm mã. Ghép xong, bộ cài so từng byte với bản đã chạy trên máy thật. Khác một byte là không ghi.
- Bộ cài xét máy có hợp không **trước khi** xóa bất cứ thứ gì. Không hợp thì nó nói lý do ngay từ đầu.
- Ngay trước khi ghi, bộ cài hỏi lại tên máy đang cắm. Khác máy, hoặc máy không trả lời, là không ghi.
- Đang ghi mà mất điện, hay cài xong mà máy không lên, thì mở lại bộ cài, nó chỉ cách ghi lại.

### Bộ cài tải những gì

Trang này không chứa phần mềm của hãng nào. Khi bạn bấm đồng ý, bộ cài lấy thẳng từ nơi làm ra chúng:

| Thứ tải về | Từ đâu | Cỡ |
|---|---|---|
| Công cụ kết nối điện thoại (adb) | Google | 8 MB |
| Công cụ ghi máy Samsung ([samloader-rs](https://github.com/topjohnwu/samloader-rs)) | GitHub | 2 MB |
| LineageOS 21 bản chung ([andyyan-gsi](https://sourceforge.net/projects/andyyan-gsi/)) | SourceForge | 1,2 GB |
| Phần mềm gốc của máy | Máy chủ Samsung | 5,9 GB |
| Driver USB của Samsung, chỉ khi Windows không tự lấy | Microsoft | 5 MB |

Ổ đĩa máy tính cần trống 21 GB. Cài xong bấm một nút là dọn.

## Đã thử tới đâu

| Việc | Kết quả |
|---|---|
| Cài LineageOS lên Galaxy A03s thật, bằng đúng ba file mà bộ cài ghép ra | Máy lên, chạy được |
| Bộ cài tự tải, tự ghép và so từng byte, làm từ đầu | Đạt |
| Bộ cài tự nhận máy, chỉ mở khóa rồi ghi, làm trọn trên máy thật | Chưa thử |
| WiFi, loa, camera, Bluetooth, nghe gọi trên LineageOS | Chưa thử |
| Máy nhanh hơn bao nhiêu so với phần mềm gốc | Chưa đo |
| Đưa máy về phần mềm gốc của Samsung | Chưa thử |

Người khác đã cài một bản Android chung (GSI) lên Galaxy A03s và [ghi lại kết quả](https://github.com/phhusson/treble_experimentations/wiki/Samsung-Galaxy-A03s): WiFi, Bluetooth, loa, camera, mạng di động và nghe gọi đều chạy, NFC thì không. Bản ở đây không phải bản của họ, nên mấy món đó vẫn tính là chưa thử.

Làm được, hoặc hỏng ở đâu, bạn [báo ở đây](../../issues) nhé. Bấm **Mở nhật ký** trong bộ cài rồi dán vào. Nhật ký đã che số máy, IMEI và tên người dùng máy tính.

## Câu hỏi thường gặp

### Điện thoại cũ bị lag thì nên làm gì trước?

Thử cách nhẹ trước: xóa bớt ứng dụng và ảnh cho trống bộ nhớ, rồi khôi phục cài đặt gốc. Vẫn lag thì hãy thay hệ điều hành, vì cách này làm mất bảo hành và vài tính năng của Samsung.

### LineageOS là gì?

Là bản Android mã nguồn mở do cộng đồng làm, không kèm ứng dụng của hãng. Bản dùng ở đây là LineageOS 21, tức Android 14.

### Cài xong có CH Play không?

Không có sẵn. Bạn lấy ứng dụng từ [F-Droid](https://f-droid.org), kho ứng dụng miễn phí và mã nguồn mở.

### Có nghe gọi và lên 4G được không?

Chưa thử, nên đừng trông vào. Máy đang cần để gọi thì đừng thay.

### Có cần root không?

Không. Chỉ cần mở khóa bootloader, và bộ cài chỉ cách làm.

### Cài hỏng thì máy có chết luôn không?

Bộ cài không đụng tới phần khởi động, nên thường vẫn vào được chế độ Download để ghi lại. Dù vậy, thay hệ điều hành lúc nào cũng có rủi ro. Đừng làm với chiếc máy bạn không thể mất.

### Có quay về phần mềm gốc của Samsung được không?

Bộ cài chưa làm được việc này. Mà có quay về thì bảo hành, Samsung Pay và Thư mục bảo mật cũng không trở lại.

### Máy quên mật khẩu hay bị khóa tài khoản thì có cứu được không?

Không. Bộ cài chỉ dùng cách mở khóa chính thức, và máy phải đang vào được bình thường.

### iPhone cũ có hồi sinh bằng cách này được không?

Không. LineageOS chỉ dành cho máy Android.

## Riêng tư

- Bộ cài không cần tài khoản, không quảng cáo, không thống kê. Nó chỉ nối mạng để tải những thứ trong bảng ở trên.
- Nó hỏi máy chủ Samsung bằng tên dòng máy và vùng, không gửi số máy hay IMEI của bạn.
- Nhật ký nằm trong máy tính của bạn. Chỉ khi bạn tự dán ra thì người khác mới thấy.

## Tự biên dịch

Dùng trình biên dịch có sẵn trong Windows, không cần cài Visual Studio.

```powershell
setup\build.ps1
```

Thêm một dòng máy mới thì sửa [setup/src/Models.cs](setup/src/Models.cs). Chỉ thêm máy mà bạn đã tự tay cài thử thành công, vì ghi sai có thể làm hỏng máy người khác.

## Giấy phép

© 2026 [nvtuehcmus](https://github.com/nvtuehcmus). Mã nguồn ở đây theo giấy phép [MIT](LICENSE). Những thứ bộ cài tải về giữ giấy phép riêng của chúng. Phonix Phone không liên quan gì tới Samsung, Google hay LineageOS.
