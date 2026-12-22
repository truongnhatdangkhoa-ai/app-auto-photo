# Báo cáo từng giai đoạn: Snapo Photo Professional 2.0

Quy ước: “Đã chạy” nghĩa là lệnh đã chạy thật và đạt; “Chưa thử” nghĩa là chưa kiểm chứng. Kiểm thử giao diện chạy trên GitHub Actions (không có màn hình, chụp ảnh khung hình); chưa thử trên máy Windows hay điện thoại thật.

## Giai đoạn 1 và 2: đọc source, kiến trúc, thiết kế giao diện
- Tạo: `docs/ARCHITECTURE_2.0.md` (rủi ro đã xác định, kiến trúc đích, lộ trình, bản thiết kế giao diện).
- Sửa code: không. Giữ nguyên: toàn bộ.
- Kết quả đo ban đầu (1.6.1) nằm trong tài liệu kiến trúc.

## Giai đoạn 3 (bản 1.7.0): nền móng
- Tạo: `Snapo.Services` (`ModelManager`), `UndoHistory<T>`, `JpegMetadata` (EXIF), `ImageExporter`, `Snapo.Services.SelfTest`.
- Sửa: `Pipeline` (hủy được, giải phóng bộ nhớ trung gian với ảnh lớn), `ImageCodec` (giữ EXIF), `MainView` (hủy lần dựng cũ, giữ EXIF khi lưu).
- Xong: hủy xử lý, giảm RAM, lịch sử có tên, giữ EXIF, tải mô hình có kiểm tra SHA-256.
- Chưa làm: bộ nhớ đệm theo từng bước của chuỗi xử lý (xem “Chưa làm” bên dưới).

## Giai đoạn 4 (bản 1.8.0): giao diện
- Tạo: `MainView.Shell.cs`, `MainView.History.cs`, `AppData.cs`, `EditSnapshot`, `SettingsStore`, `RecentFiles`.
- Sửa: `MainView.axaml` (bố cục mới, 6 trang, 4 tab), `App.axaml` (giao diện tối, màu nhấn xanh ngọc), `MainView.axaml.cs`.
- Giữ nguyên: mọi tính năng cũ (phong cách, nâng cao, cọ xóa vật, xóa người, thay nền, hàng loạt, cập nhật).
- Xong: điều hướng 6 trang, tab bên phải, Trước | Sau, Hoàn tác/Làm lại/Lịch sử/Đặt lại, nhiều ảnh, tab Xuất ảnh, trang AI Studio/Hàng loạt/Thư viện/Cài đặt, thanh điều hướng dưới trên màn hình hẹp.
- Chưa làm: thanh kéo “bottom sheet” riêng cho bảng bên phải trên điện thoại (hiện là khối cố định cao 310 px cuộn được). Đã làm ở bản 2.2.0.

## Giai đoạn 5 (bản 1.9.0): dự án, bản nháp, hàng loạt
- Tạo: `ProjectFile.cs` (`ProjectStore`, `DraftStore`), `MainView.Project.cs`.
- Xong: lưu/mở `.snapo`, bản nháp tự lưu mỗi 45 giây và khôi phục, hàng loạt nhiều ảnh với tiến độ tổng và từng ảnh, nút Dừng, báo cáo.
- Giới hạn: dự án không nhớ kết quả “Xóa người / vật” và “Thay nền” đã áp dụng.

## Giai đoạn 6 (bản 2.0.0): hoàn thiện
- Đo lại hiệu năng 4 cỡ ảnh, cập nhật README và tài liệu, chạy lại toàn bộ kiểm thử.

### Hiệu năng (máy kiểm thử 2 nhân CPU, chuỗi xử lý đầy đủ)

| Kích thước | 1.6.1 (trước) | 2.0.0 (sau) |
|---|---|---|
| 1920×1080 | 1,3 giây, 116 MB | 1,0 giây, 148 MB |
| 4000×3000 | 3,6 giây, 677 MB | 3,6 giây, 449 MB |
| 6000×4000 | 6,3 giây, 1.319 MB | 6,9 giây, 861 MB |
| 8000×6000 | 11,9 giây, 2.601 MB | 13,4 giây, 1.685 MB |

RAM đỉnh giảm khoảng 35% với ảnh lớn; thời gian không cải thiện (tăng nhẹ do thu gom bộ nhớ chủ động ở ảnh trên 6 MP và do sai số đo). Ảnh nhỏ (1920×1080) dùng nhiều RAM hơn một chút vì bộ nhớ không bị giải phóng sớm; chưa đáng kể.

### Kiểm thử
- `tests/Snapo.Core.SelfTest`: 179 kiểm tra, đã chạy, đạt.
- `tests/Snapo.Services.SelfTest`: mô hình, cài đặt, ảnh gần đây, dự án và bản nháp; đã chạy, đạt.
- `tests/Snapo.App.SmokeTest` (CI): giao diện + chụp ảnh 30+ màn hình + chạy thật hai mô hình ONNX; đạt trên CI.

## Chưa làm / giới hạn trung thực
- **Bộ nhớ đệm theo bước** (đổi một thanh không phải chạy lại toàn chuỗi): chưa làm. Cần tách chuỗi thành các giai đoạn có khóa tham số và kiểm chứng điểm ảnh giống hệt; rủi ro hồi quy lớn so với lợi ích, nên giữ cho bản sau.
- **Làm đẹp chân dung bằng AI** (tách vùng da/tóc/mắt) và **Phục hồi ảnh cũ**: chưa có mô hình phù hợp, giấy phép rõ, tải được và đã kiểm chứng. Giao diện ghi rõ “chưa có”, không có nút giả. Các thanh làm mịn da / xóa mụn hiện có là thuật toán cổ điển, không phải AI.
- **Xóa vật bằng LaMa:** chưa dùng được vì máy chủ chứa mô hình không truy cập được từ môi trường build; app dùng PatchMatch.
- Chưa thử trên máy Windows và điện thoại thật; chưa đo hiệu năng trên điện thoại.
