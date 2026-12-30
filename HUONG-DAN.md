# Hướng dẫn hồi sinh điện thoại cũ với Phonix Phone

## Chuẩn bị

- Máy tính Windows 10 hoặc 11, ổ đĩa còn trống 21 GB.
- Cáp USB truyền được dữ liệu. Nhiều cáp chỉ sạc được.
- Mạng để máy tính tải khoảng 7 GB. Mạng 100 Mbps thì mất chừng 10 phút.
- Điện thoại còn pin từ 50%.
- Ảnh, video, danh bạ đã chép sang máy khác. Cài xong là mất hết.

## Bộ cài làm những gì

| Bước | Bạn làm | Bộ cài làm |
|---|---|---|
| 1. Nối điện thoại | Cắm cáp, bật USB debugging, bấm Allow | Nhận ra máy |
| 2. Xem máy | Đọc được gì, mất gì | Xét máy có hợp không |
| 3. Tải và chuẩn bị | Đăng xuất tài khoản, bật OEM unlocking | Tải, ghép và kiểm từng byte |
| 4. Mở khóa máy | Bấm phím theo hình. **Máy tự xóa sạch ở bước này** | Đếm giây, chỉ phím |
| 5. Cài LineageOS | Tích ô đồng ý | Ghi vào máy, mất vài phút |

Lần bật đầu tiên sau khi cài có khi hơn 5 phút. Cứ để yên.

## Khi cài bị kẹt

| Bạn thấy | Làm gì |
|---|---|
| Cắm rồi mà bộ cài không thấy máy | Đổi cáp trước, vì nhiều cáp chỉ sạc được. Sau đó đổi cổng USB. |
| Không thấy bảng "Allow USB debugging?" | Mở khóa màn hình điện thoại, rút cáp ra cắm lại. |
| Không có mục "OEM unlocking" | Nối WiFi, chờ một lúc rồi xem lại. Máy mới mua hoặc mới đổi SIM có khi phải chờ vài ngày. |
| Máy vào màn hình "Downloading..." ngoài ý muốn | Giữ cùng lúc Giảm âm lượng và Nguồn khoảng 8 giây. |
| Mỗi lần bật máy hiện cảnh báo chữ đỏ | Bình thường với máy đã mở khóa. Chờ vài giây là qua. |
| Đang ghi thì mất điện hay rút cáp | Mở lại bộ cài. Nó nhớ là đang ghi dở và chỉ cách ghi lại. |
| Cài xong mà máy mãi không lên | Mở lại bộ cài, bấm dòng "không lên được? Ghi lại" rồi làm theo hình. |
| Máy tính không đủ 21 GB trống | Ở màn hình tải, bấm "Lưu chỗ khác" rồi chọn ổ còn trống. |

Vẫn kẹt thì [báo ở đây](../../issues), kèm nhật ký của bộ cài.

## Sau khi hồi sinh

- Bấm Next, Skip cho qua màn hình chào, rồi vào WiFi.
- Máy không có CH Play. Mở trình duyệt trên điện thoại, vào [f-droid.org](https://f-droid.org) để lấy ứng dụng.
- Bản LineageOS này không tự cập nhật bảo mật. Đừng đăng nhập tài khoản ngân hàng hay email chính trên máy này.
- Không cắm máy tính nữa thì tắt USB debugging trong Developer options.
- Trong mục cài đặt "Phh Treble", đừng bật gì nếu không rõ nó làm gì.
- Bộ cài đã tắt cửa hỗ trợ từ xa có sẵn trong bản LineageOS này. Cắm cáp vào máy tính lạ thì máy phải hỏi bạn trước.
