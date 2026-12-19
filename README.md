# Snapo Photo

Chỉnh ảnh tự động nhiều phong cách cho người **không biết gì về Photoshop**: chọn ảnh → chạm một phong cách → xong.

![Các phong cách](docs/samples/looks.jpg)

## Tính năng

- **10 phong cách**: Tự động, Tươi sáng, Phong cảnh, Hoàng hôn, Điện ảnh, Film cổ điển, Đen trắng, Chân dung mịn, Đồ ăn, Mát biển
- **Tự động**: app phân tích ảnh (màu da, cây cỏ, bầu trời, độ sáng) rồi tự chọn phong cách hợp nhất
- Thanh trượt cường độ, nút so sánh với ảnh gốc, tự cân bằng sáng và màu
- **Xử lý hàng loạt** cả thư mục; kết quả vào thư mục con `Snapo`, không bao giờ đè ảnh gốc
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
src/Snapo.App        Giao diện Avalonia dùng chung cho Windows và Android
src/Snapo.Desktop    App Windows
src/Snapo.Android    App Android (cùng giao diện với bản Windows)
tests/               Bộ kiểm tra tự động cho Core
```

## Build từ mã nguồn

Cần [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet run --project tests/Snapo.Core.SelfTest -c Release   # chạy kiểm tra bộ xử lý ảnh
dotnet run --project src/Snapo.Desktop -c Release           # chạy app
```

## Phát hành bản mới

Đẩy một tag phiên bản (ví dụ `git tag v1.0.0 && git push origin v1.0.0`). GitHub Actions sẽ build, kiểm tra và
tự tạo release kèm file `.zip` cho Windows và `.apk` cho Android.

## Thêm một phong cách mới

Mở `src/Snapo.Core/Looks.cs`, thêm một `Look` mới với các thông số (sáng, tương phản, màu, hạt phim...) rồi
thêm vào danh sách `All`. App tự hiển thị phong cách đó cùng ảnh xem trước.
