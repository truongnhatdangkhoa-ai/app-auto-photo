# Snapo Photo

Chỉnh ảnh tự động nhiều phong cách cho người **không biết gì về Photoshop**: chọn ảnh → chạm một phong cách → xong.

![Các phong cách](docs/samples/looks.jpg)

## Tính năng

- **10 phong cách**: Tự động, Tươi sáng, Phong cảnh, Hoàng hôn, Điện ảnh, Film cổ điển, Đen trắng, Chân dung mịn, Đồ ăn, Mát biển
- **Tự động**: app đọc ảnh rồi chỉnh theo từng vùng (khuôn mặt, vùng tối, bầu trời, chi tiết), làm đều màu da và mờ mụn khi có người
- Thanh trượt cường độ, nút so sánh với ảnh gốc, tự cân bằng sáng và màu
- **Giao diện chuyên nghiệp 6 trang**: Trang chủ, Chỉnh sửa ảnh, AI Studio, Hàng loạt, Thư viện, Cài đặt; màn hình chỉnh sửa có hộp công cụ, ảnh với so sánh Trước | Sau, bảng 4 tab (Điều chỉnh, AI Studio, Hiệu ứng, Xuất ảnh)
- **Hoàn tác / Làm lại / Lịch sử** cho mọi thông số, đặt lại từng thanh (bấm đúp) hoặc tất cả, mở nhiều ảnh cùng lúc
- **Dự án `.snapo`** (chỉ lưu cách chỉnh, không đụng ảnh gốc) và bản nháp tự lưu
- **Xuất ảnh**: JPEG/PNG, chất lượng, kích thước tối đa, giữ thông tin ảnh gốc (EXIF)
- **AI chạy trên máy** (tải một lần, dùng offline): tách nền / thay nền, xóa người lọt vào ảnh; trang AI Studio quản lý mô hình
- **Cứu ảnh mờ, ảnh tối**: AI làm nét, phục hồi khuôn mặt, khử nhòe rung tay, phóng to 2 đến 4 lần, làm sáng riêng vùng tối, làm gọn tóc rối; dùng được cho cả thư mục
- **Xử lý hàng loạt** nhiều ảnh hoặc cả thư mục, có tiến độ, nút Dừng, báo cáo; kết quả có đuôi `_snapo`, không bao giờ đè ảnh gốc
- **Nâng cao**: khử sương mù, làm đậm hoặc thay bầu trời, học phong cách màu từ một ảnh mẫu
- Tự xoay ảnh đúng chiều theo EXIF (ảnh chụp bằng điện thoại)
- Chạy offline hoàn toàn, không gửi ảnh đi đâu

## Tải về

- **Windows:** vào trang [Releases](../../releases), tải `SnapoPhoto-win-x64.zip`, giải nén và chạy `SnapoPhoto.exe`. Không cần cài thêm gì.
- **Android:** tải `SnapoPhoto-android.apk` cũng ở trang Releases, mở file trên điện thoại và cho phép cài từ nguồn này.
- Chưa có release? Vào tab **Actions**, mở lần chạy `build` mới nhất trên nhánh `main` và tải file ở mục *Artifacts*.

## Cấu trúc mã nguồn

```
src/Snapo.Core       Bộ xử lý ảnh thuần C# (không phụ thuộc thư viện nào): phong cách, tự cân bằng,
                     khử sương mù, bầu trời, ảnh mẫu
src/Snapo.Imaging    Đọc / ghi ảnh bằng SkiaSharp (JPEG, PNG, BMP, WebP, xoay theo EXIF)
src/Snapo.Services   Dịch vụ không phụ thuộc giao diện: quản lý mô hình AI, cài đặt, ảnh gần đây, dự án .snapo
src/Snapo.App        Giao diện Avalonia dùng chung cho Windows và Android
src/Snapo.Desktop    App Windows
src/Snapo.Android    App Android (cùng giao diện với bản Windows)
tests/               Bộ kiểm tra tự động: Core, Services, và kiểm thử giao diện chụp ảnh không cần màn hình (chạy trên CI)
docs/                ARCHITECTURE_2.0.md (kiến trúc), PHASE_REPORTS.md (báo cáo từng giai đoạn), RELEASE_NOTES.md
```

## Build từ mã nguồn

Cần [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet run --project tests/Snapo.Core.SelfTest -c Release       # chạy kiểm tra bộ xử lý ảnh
dotnet run --project tests/Snapo.Services.SelfTest -c Release   # chạy kiểm tra dịch vụ (mô hình, cài đặt, dự án)
dotnet run --project src/Snapo.Desktop -c Release           # chạy app
```

## Phát hành bản mới

Đẩy một tag phiên bản (ví dụ `git tag v1.0.0 && git push origin v1.0.0`). GitHub Actions sẽ build, kiểm tra và
tự tạo release kèm file `.zip` cho Windows và `.apk` cho Android.

## Thêm một phong cách mới

Mở `src/Snapo.Core/Looks.cs`, thêm một `Look` mới với các thông số (sáng, tương phản, màu, hạt phim...) rồi
thêm vào danh sách `All`. App tự hiển thị phong cách đó cùng ảnh xem trước.

## Cập nhật tự động

App tự kiểm tra bản mới trên GitHub Releases mỗi lần mở. Khi có bản mới sẽ hiện thông báo, bấm **Cập nhật ngay**.

- **Windows:** app tải bản mới, tự thay file và mở lại. Cần cài ở thư mục bạn có quyền ghi (không phải `Program Files`).
- **Android:** app tải APK rồi mở trình cài đặt của hệ thống. Lần đầu máy sẽ hỏi cho phép "cài ứng dụng từ nguồn này".
  Android chỉ cho cài đè khi APK được ký bằng cùng một khóa, xem phần dưới.

### Thiết lập khóa ký Android cố định (làm một lần)

Mặc định mỗi lần build CI dùng khóa tạm, nên Android sẽ từ chối cài đè. Tạo một khóa và lưu vào GitHub Secrets:

```
keytool -genkeypair -keystore snapo.keystore -alias snapo -keyalg RSA -keysize 2048 -validity 10000
base64 -w0 snapo.keystore        # macOS: base64 -i snapo.keystore
```

Vào Settings > Secrets and variables > Actions của repo, thêm 3 secret: `ANDROID_KEYSTORE_BASE64` (kết quả lệnh base64),
`ANDROID_KEYSTORE_PASSWORD` và `ANDROID_KEY_ALIAS` (ví dụ `snapo`). Nếu mật khẩu khóa khác mật khẩu kho thì thêm `ANDROID_KEY_PASSWORD`.
Giữ file `snapo.keystore` ở nơi an toàn: mất khóa thì không thể cập nhật đè được nữa. Tuyệt đối không đưa file này lên repo.

### Phát hành bản mới

Sửa `Version` (và tăng `VersionCode`) trong `Directory.Build.props`, cập nhật `docs/RELEASE_NOTES.md`, rồi gộp vào `main`.
CI tự build và tạo Release `v<Version>` kèm file Windows và Android (nếu bản đó chưa có Release). App đã cài sẽ tự cập nhật.
Vẫn có thể tạo Release thủ công trên trang web GitHub hoặc đẩy tag `v<Version>`; CI sẽ kiểm tra tag khớp `Version`.
