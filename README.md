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

Vào trang [Releases](../../releases), tải `SnapoPhoto-win-x64.zip`, giải nén và chạy `SnapoPhoto.exe`. Không cần cài thêm gì.

## Cấu trúc mã nguồn

```
src/Snapo.Core       Bộ xử lý ảnh thuần C# (không phụ thuộc thư viện nào): phong cách, tự cân bằng,
                     khử sương mù, bầu trời, ảnh mẫu
src/Snapo.Imaging    Đọc / ghi ảnh bằng SkiaSharp (JPEG, PNG, BMP, WebP, xoay theo EXIF)
src/Snapo.App        Giao diện Avalonia dùng chung cho Windows và Android
src/Snapo.Desktop    App Windows
tests/               Bộ kiểm tra tự động cho Core
```

## Build từ mã nguồn

Cần [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet run --project tests/Snapo.Core.SelfTest -c Release   # chạy kiểm tra bộ xử lý ảnh
dotnet run --project src/Snapo.Desktop -c Release           # chạy app
```

## Thêm một phong cách mới

Mở `src/Snapo.Core/Looks.cs`, thêm một `Look` mới với các thông số (sáng, tương phản, màu, hạt phim...) rồi
thêm vào danh sách `All`. App tự hiển thị phong cách đó cùng ảnh xem trước.
