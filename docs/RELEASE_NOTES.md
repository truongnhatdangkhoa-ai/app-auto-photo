## Snapo Photo 1.2.1

- Sửa lỗi quy trình build khiến bản 1.2.0 không có file APK Android. Nội dung ứng dụng giống 1.2.0.

## Snapo Photo 1.2.0

- **Tự cập nhật từ GitHub:** app báo khi có bản mới và cập nhật bằng một nút bấm. Windows tự thay file và mở lại; Android mở trình cài đặt.
- APK Android giờ ký bằng khóa cố định nên các bản sau cài đè được. Riêng lần chuyển từ 1.1.0 sang bản này vẫn cần gỡ bản cũ rồi cài lại.

## Snapo Photo 1.1.0

### Mới
- **Tự cập nhật từ GitHub:** app tự báo khi có bản mới và cập nhật chỉ với một nút bấm, không cần tải về cài lại
  (nút "Kiểm tra cập nhật" để kiểm tra thủ công). Windows tự thay file và mở lại app; Android mở trình cài đặt để bạn xác nhận.
- **Chất lượng ảnh:** giảm nhiễu hạt (giữ nét), HDR nhẹ cân bằng vùng sáng / tối, làm mịn da chỉ ở vùng có màu da, và
  nút "Tự động chỉnh nâng cao" để app tự đọc ảnh (nhiễu, thiếu sáng, ngược sáng, sương mù, có người) rồi chọn mức phù hợp.
- **Công cụ:** tự căn thẳng ảnh nghiêng, cắt theo tỉ lệ (1:1, 4:5, 3:4, 16:9, 9:16) có chế độ cắt thông minh,
  5 kiểu khung (viền trắng, viền đen, Polaroid), đóng dấu bằng chữ hoặc logo (chọn góc, cỡ, độ đậm).
- **Xóa vật nhỏ:** tô cọ lên dây điện, người đi ngang, vết bẩn để xóa; có hoàn tác từng nét.
- Công cụ mới cũng áp dụng khi xử lý cả thư mục (trừ cọ xóa vì mỗi ảnh một khác).

### Giới hạn cần biết
- Làm mịn da dựa trên màu da, chưa nhận diện khuôn mặt thật sự bằng AI nên có thể ảnh hưởng vùng có màu gần giống da.
- Xóa vật nhỏ hợp với vật nhỏ trên nền khá đồng đều; vùng lớn hoặc nền nhiều chi tiết sẽ bị nhòe.
- Tách nền và nhận diện cảnh bằng AI chưa có (cần mô hình AI tải kèm), sẽ làm ở bản sau.

## Snapo Photo 1.0.0

Chỉnh ảnh tự động nhiều phong cách — không cần biết Photoshop.

### Cài đặt
- **Windows:** tải `SnapoPhoto-win-x64.zip`, giải nén rồi chạy `SnapoPhoto.exe` (không cần cài thêm gì).
- **Android:** tải `SnapoPhoto-android.apk`, mở file trên điện thoại và cho phép "cài ứng dụng từ nguồn này".
  Mỗi bản APK được ký bằng khóa riêng của lần build đó, nên khi cập nhật hãy gỡ bản cũ trước.

### Tính năng
- 10 phong cách: Tự động, Tươi sáng, Phong cảnh, Hoàng hôn, Điện ảnh, Film cổ điển, Đen trắng, Chân dung mịn, Đồ ăn, Mát biển
- Thanh trượt cường độ, so sánh với ảnh gốc, tự cân bằng sáng và màu
- Xử lý cả thư mục ảnh một lần (kết quả vào thư mục con `Snapo`, không đè ảnh gốc)
- Nâng cao: khử sương mù, làm đậm / thay bầu trời, học phong cách màu từ một ảnh mẫu
- Tự xoay ảnh đúng chiều (ảnh chụp bằng điện thoại)
- Hoạt động offline hoàn toàn, ảnh không bị gửi đi đâu
