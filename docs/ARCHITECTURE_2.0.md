# Snapo Photo Professional 2.0 — Giai đoạn 1 và 2

Tài liệu này ghi lại kết quả đọc source phiên bản 1.6.1 (giai đoạn 1) và đề xuất kiến trúc, giao diện cho bản 2.0 (giai đoạn 2). Chưa sửa tính năng nào của app trong hai giai đoạn này.

## 1. Báo cáo kiến trúc hiện tại (1.6.1)

Khoảng 6.900 dòng C#/AXAML, 5 dự án trong `src/` và 2 dự án kiểm thử trong `tests/`.

| Dự án | Vai trò | Dòng code | Ghi chú |
|---|---|---|---|
| `Snapo.Core` | Thuật toán xử lý ảnh, thuần C#, không dùng gói NuGet | ~3.900 | Làm việc trên `PixelImage` (RGBA byte[]). Chạy và kiểm thử được cục bộ |
| `Snapo.Imaging` | Đọc / ghi ảnh bằng SkiaSharp, đóng dấu chữ | ~110 | Có xử lý EXIF xoay ảnh |
| `Snapo.App` | Giao diện Avalonia dùng chung Windows + Android, dịch vụ AI, cập nhật | ~2.200 | `MainView.axaml.cs` một mình 1.506 dòng, `MainView.axaml` 435 dòng, không MVVM |
| `Snapo.Desktop` | Điểm vào Windows, cập nhật Windows | ~120 | Đóng gói 1 file .exe |
| `Snapo.Android` | Điểm vào Android, cập nhật Android | ~90 | Ký bằng khóa cố định qua GitHub Secrets |
| `tests/Snapo.Core.SelfTest` | Bộ kiểm thử dạng chương trình console (157 kiểm tra) | ~620 | Chạy cục bộ và trên CI |
| `tests/Snapo.App.SmokeTest` | Chụp ảnh giao diện không cần màn hình, chạy thử mô hình ONNX thật | ~290 | Chỉ chạy được trên CI |

Chuỗi xử lý (`Pipeline.Run`): đổi nền → xóa vật (cọ) → căn thẳng → cắt → tự động chỉnh nền → khử sương → giảm nhiễu → HDR → bầu trời → phong cách → xóa mụn → làm mịn da → ảnh mẫu → chỉnh màu → ánh sáng studio → làm nét → khung → đóng dấu.

### Số đo thực tế (máy kiểm thử 2 nhân CPU, chuỗi xử lý đầy đủ: tự động + giảm nhiễu + làm nét + khử sương + HDR)

| Kích thước | Thời gian | RAM đỉnh | Tổng bộ nhớ cấp phát |
|---|---|---|---|
| 1920×1080 | 1,3 giây | 116 MB | 137 MB |
| 4000×3000 | 3,6 giây | 677 MB | 782 MB |
| 6000×4000 | 6,3 giây | 1.319 MB | 1.560 MB |
| 8000×6000 | 11,9 giây | 2.601 MB | 3.117 MB |

RAM đỉnh gấp khoảng 13 lần dung lượng ảnh gốc (RGBA). Máy tính Windows chịu được, nhưng điện thoại sẽ hết bộ nhớ khi lưu ảnh từ khoảng 12 MP trở lên.

### Lỗi và rủi ro đã xác định

Mức cao:
1. **Mỗi bước xử lý tạo một bản sao ảnh đầy đủ** (`Pipeline`, `ColorGrade`, `Denoise`...). Đây là nguyên nhân RAM đỉnh cao ở bảng trên. Android dễ bị hệ điều hành tắt app khi lưu ảnh lớn.
2. **Không có `CancellationToken` trong chuỗi xử lý.** Kéo thanh trượt liên tục thì các lần dựng cũ vẫn chạy hết trên CPU dù kết quả bị bỏ (`RenderPreviewAsync` chỉ so số phiên bản sau khi xong). Có debounce 140 ms nhưng không hủy được.
3. **Mỗi lần dựng lại toàn bộ chuỗi từ đầu.** Đổi một thanh Sharpen cũng chạy lại giảm nhiễu, HDR... Chưa có bộ nhớ đệm theo từng bước.
4. **`AutoPro.Plan` chạy hai lần** mỗi lần dựng (một lần trong `Pipeline`, một lần để lấy ghi chú "App đã làm").
5. **Xuất ảnh làm mất metadata** (EXIF, ngày chụp, GPS, thông tin máy). `ImageCodec.Encode` chỉ ghi điểm ảnh. Chất lượng JPEG cố định 93, chưa cho chọn kích thước xuất.
6. **Xóa người / vật là thao tác phá hủy** trên ảnh đang mở, chỉ có hoàn tác 3 bước và chỉ nhớ trong bộ nhớ. Chưa có Undo/Redo thống nhất cho các thông số khác.

Mức trung bình:
7. **`MainView.axaml.cs` 1.506 dòng làm mọi việc** (mở ảnh, xử lý, cọ, zoom, cập nhật, hàng loạt, AI). Khó kiểm thử, khó mở rộng cho giao diện điện thoại riêng. Không có MVVM.
8. **Xử lý hàng loạt chạy tuần tự từng ảnh**, không có tiến trình từng ảnh, không có báo cáo thành công / thất bại chi tiết, không áp dụng được đổi nền hay xóa vật. Không chọn được chất lượng, định dạng, kích thước.
9. **Không lưu trạng thái.** Thông số chỉnh sửa, ảnh gần đây, thư mục lưu... đều mất khi tắt app. Không có file dự án.
10. **Quản lý mô hình AI còn thô:** mỗi mô hình có một lớp riêng chép lại cùng một đoạn tải; chỉ kiểm tra dung lượng, chưa kiểm tra checksum SHA-256; không có màn hình xem, xóa mô hình; không có bản phiên bản.
11. **Chỉ mở được một ảnh tại một thời điểm.** Danh sách thumbnail dưới ảnh hiện là danh sách phong cách, không phải danh sách ảnh đang mở.
12. **Android dùng chung giao diện desktop thu nhỏ** (chỉ đổi bố cục khi hẹp), chưa có bảng điều chỉnh dạng bottom sheet.

Mức thấp / đã kiểm tra là ổn:
- Bitmap giao diện (`_processedBmp`, `_originalBmp`) được `Dispose` đúng sau khi thay.
- Dùng `Parallel.For` trong khoảng 16 thuật toán; không thấy khóa chéo (deadlock) hay biến dùng chung bị ghi song song.
- Phiên ONNX có khóa (`lock`) khi chạy suy luận; mỗi mô hình có một phiên lưu sẵn (cache).
- Số phiên bản đã đóng đúng vào file .exe (1.6.1).
- Mã nguồn không chứa khóa ký, mật khẩu.

Điều chưa kiểm chứng được trong môi trường làm việc này: chạy giao diện trên Windows / Android thật, hiệu năng trên điện thoại, chất lượng trên ảnh chân dung thật. Các mục đó chỉ khẳng định sau khi bạn thử, hoặc qua CI (ảnh chụp giao diện + kiểm thử ONNX).

## 2. Kiến trúc đề xuất cho 2.0

Nguyên tắc: giữ nguyên các dự án đang chạy tốt, **thêm** thay vì viết lại. Mỗi giai đoạn là một bản phát hành riêng, qua CI mới được gộp.

### Cấu trúc

```
src/
  Snapo.Core/            (giữ) thuật toán thuần C#, không NuGet
    Processing/          (mới) RenderEngine: bước xử lý có hủy + bộ nhớ đệm từng bước
    Models/              (mới) EditState: toàn bộ thông số chỉnh sửa (ghi lại được, so sánh được)
    History/             (mới) UndoStack: Undo/Redo + lịch sử có tên
    Analysis/            (giữ ImageAnalysis, AutoPro, SceneAdvisor)
    (các tệp thuật toán hiện có giữ nguyên chỗ cũ, chưa chuyển thư mục để không làm hỏng lịch sử git)
  Snapo.Imaging/         (giữ) thêm Export: ghi metadata, đổi kích thước, chất lượng
  Snapo.Services/        (mới, tham chiếu Core + Imaging + OnnxRuntime)
    AI/                  ModelManager (phiên bản, dung lượng, SHA-256, tải, xóa), Segmentation, PersonDetect
    Project/             file dự án .snapo (JSON), ảnh gần đây
    Settings/            cài đặt người dùng
    Update/              chuyển UpdateService từ App sang
  Snapo.App/             (giữ) chuyển dần sang MVVM
    ViewModels/          ShellViewModel, EditorViewModel, AiStudioViewModel, BatchViewModel, LibraryViewModel, SettingsViewModel
    Views/               màn hình mới; MainView cũ giữ đến khi màn hình mới thay thế đủ chức năng
    Controls/            BeforeAfterSlider, ToolRail, AdjustSlider, Filmstrip
    Themes/              màu, kiểu dáng (teal)
  Snapo.Desktop/  Snapo.Android/   (giữ)
tests/
  Snapo.Core.SelfTest    (giữ) bộ kiểm thử console, chạy cục bộ được
  Snapo.Services.SelfTest (mới) cùng kiểu
  Snapo.App.SmokeTest    (giữ) thêm ảnh chụp từng màn hình
  Snapo.Performance      (mới) đo thời gian và RAM theo 4 cỡ ảnh (công cụ `bench` đã thêm sẵn)
```

Lý do khác với đề xuất ban đầu:
- **Không tách `Snapo.Core.Tests` / `App.Tests` / `Performance.Tests` thành xUnit.** Môi trường làm việc không tải được gói NuGet nên không chạy được xUnit cục bộ; bộ kiểm thử console hiện tại chạy được cả cục bộ lẫn CI và đã có 157 kiểm tra. Giữ cách này và chia theo dự án.
- **Không chuyển thư mục hàng loạt trong Core** ở giai đoạn đầu: chỉ thêm thư mục mới, tránh diff khổng lồ khó duyệt và dễ vỡ build.
- **MVVM bằng CommunityToolkit.Mvvm** (đã được Avalonia khuyên dùng). Chỉ App layer phụ thuộc gói này; Core vẫn không dùng NuGet.

### Thiết kế hệ thống chính

- **EditState** (record bất biến) gom mọi thông số: phong cách, cường độ, màu, tự động, chất lượng, công cụ, đổi nền, xóa vật. Slider chỉ tạo EditState mới. Nhờ vậy có Undo/Redo, reset từng thông số, lưu / mở dự án, áp dụng cho hàng loạt từ cùng một đối tượng.
- **RenderEngine**: nhận (ảnh, EditState, CancellationToken). Chia chuỗi thành các tầng (hình học → sửa nền → chi tiết → màu → hoàn thiện). Mỗi tầng nhớ kết quả theo mã băm thông số của nó và các tầng trước, nên kéo thanh Sharpen chỉ dựng lại tầng cuối. Hủy ngay khi có thay đổi mới.
- **Giảm RAM**: thuật toán thuộc loại điểm ảnh độc lập (`ColorGrade`, `Sharpen` phần áp dụng...) ghi đè tại chỗ khi ảnh vào là bản sao riêng; xuất ảnh lớn xử lý theo dải. Mục tiêu đo được: RAM đỉnh của 8000×6000 giảm từ 2,6 GB xuống dưới 1,5 GB; thuật toán chỉ đổi khi test chứng minh kết quả giống hoặc tốt hơn.
- **ModelManager**: danh mục mô hình (id, phiên bản, URL, dung lượng, SHA-256). Màn hình AI Studio hiện trạng thái đã cài / chưa cài, dung lượng, nút tải, nút xóa; tải xong kiểm tra SHA-256, sai thì xóa file và báo lỗi. Sau khi cài thì chạy hoàn toàn offline.
- **Dự án `.snapo`**: file JSON gồm đường dẫn ảnh gốc, băm nội dung, EditState, danh sách lịch sử, vùng cọ / vùng chọn người. Không bao giờ ghi vào ảnh gốc; lưu ảnh mặc định ra file mới `_snapo`. Tự lưu nháp mỗi vài giây vào thư mục dữ liệu app.

### Chức năng AI trong AI Studio (trung thực về những gì làm được)

| Chức năng | Tình trạng hiện tại | Kế hoạch 2.0 |
|---|---|---|
| Xóa nền / Thay nền | Có (silueta) | Chuyển sang ModelManager, thêm chế độ xuất PNG nền trong suốt |
| Nhận diện người | Có (u2net_human_seg) | Chuyển sang ModelManager |
| Xóa người / Xóa vật | Có (PatchMatch + chọn vùng) | Thêm hoàn tác thống nhất, thêm chọn vật bằng cọ + vùng liền; **chưa** dùng mô hình sinh ảnh (LaMa) vì không tải được trong môi trường làm việc để kiểm chứng, nên không hứa kết quả |
| Làm đẹp chân dung | Có (làm mịn da, xóa mụn theo màu da) | Nâng bằng nhận diện khuôn mặt chỉ khi tìm được mô hình ONNX giấy phép phù hợp và kiểm tra được; nếu không thì giữ thuật toán hiện tại và ghi rõ |
| Phục hồi ảnh | Chưa có | Chỉ làm khi tìm được mô hình ONNX nhỏ, giấy phép cho phép, chạy được trên máy yếu; nếu không đạt thì để mục "Sắp có", **không** làm giả |

### Giao diện mới (tham chiếu ảnh mẫu, không chép nguyên)

Ảnh mẫu cho thấy: thanh điều hướng dạng nút phân đoạn ở giữa phía trên, cột ảnh bên trái, canvas lớn có thanh kéo So sánh Trước / Sau, cột công cụ bên phải chia nhóm (Yêu thích, Mở rộng, Cơ bản), thẻ công cụ đang mở được tô nền nhấn mạnh, thanh dưới có mắt / chia đôi / mức phóng to / Hành động.

Cái giữ lại từ ý tưởng đó: bố cục 3 vùng, canvas là trung tâm, thanh kéo Trước / Sau, nhóm công cụ có biểu tượng, thẻ đang mở nổi bật, thanh trạng thái dưới canvas.
Cái làm khác: không dùng tím, không có nhãn PRO / AI nhỏ, không đặt tên Layers / Catalog / Presets; dùng màu và tên riêng của Snapo.

**Màu và kiểu chữ**
- Nền: `#15171A` (cửa sổ), `#1C1F23` (bảng), `#23272C` (thẻ), viền `#2E3238`.
- Điểm nhấn duy nhất: teal `#19B8A6`, trạng thái nhấn / chọn `#19B8A6` ở độ mờ 16% cho nền thẻ.
- Chữ chính `#E6E8EB`, chữ phụ `#9AA1AA`. Không phát sáng, không đổ bóng nặng. Bo góc 8 px (thẻ), 6 px (nút).
- Font Inter (đã có sẵn trong app). Biểu tượng: bộ PathIcon dạng nét đồng nhất (độ dày 1,6).

**Windows (≥ 1366×768)**
```
┌ Snapo │ [Trang chủ][Chỉnh sửa][AI Studio][Hàng loạt][Thư viện][Cài đặt] │ Mở  Lưu ┐
│ ◄ rail trái ►│            Canvas (zoom / pan / Trước-Sau)            │ [Điều chỉnh|AI Studio|Hiệu ứng|Xuất] │
│ Chọn ảnh     │                                                        │  Tự động nâng cao ▸                  │
│ Di chuyển    │                                                        │  Exposure …… 0        (reset từng thanh) │
│ Phóng to     │                                                        │  Contrast, Highlights, Shadows       │
│ Cắt / Xoay   │                                                        │  Temperature, Tint, Saturation       │
│ Cọ / Xóa vật │                                                        │  Vibrance, Clarity, Sharpen, Denoise │
│ Xóa nền      │                                                        │                                      │
│ Thay nền     │   👁  ◧|◨   31%▾   Undo Redo   Lịch sử ▾              │                                      │
│ So sánh      ├────────────────────────────────────────────────────────┴──────────────────────────────────────┤
│              │ Thumbnail ảnh đang mở  [+ Thêm] [Đóng]      Trạng thái: đang xử lý 42% · RAM 640 MB          │
└──────────────┴───────────────────────────────────────────────────────────────────────────────────────────────┘
```
Sidebar trái thu gọn thành biểu tượng khi cửa sổ hẹp; bảng phải thu gọn được.

**Android**: thanh điều hướng dưới (5 mục chính; Cài đặt nằm trong menu); canvas chiếm gần hết màn hình; thanh công cụ ngang cuộn được ngay trên thanh dưới; bấm công cụ thì mở bottom sheet kéo lên / xuống chứa thanh trượt (nút tối thiểu 44 dp); so sánh Trước / Sau bằng thanh kéo ngang trên canvas; thumbnail ảnh đang mở ở dải mỏng trên canvas.

### Danh sách file (dự kiến, theo từng bản phát hành)

**Giữ nguyên:** toàn bộ thuật toán trong `Snapo.Core` (chỉ sửa khi có test chứng minh), `Snapo.Imaging/TextStamp.cs`, `Snapo.Desktop`, `Snapo.Android` (trừ điểm vào), cơ chế ký Android, workflow phát hành tự động, tên ứng dụng và định danh gói.

**Sẽ thêm:** `Core/Models/EditState.cs`, `Core/History/UndoStack.cs`, `Core/Processing/RenderEngine.cs`, `Core/Processing/StageCache.cs`, `Imaging/Export/ImageExporter.cs` (metadata, kích thước), dự án `Snapo.Services` (ModelManager, ProjectStore, SettingsStore, RecentFiles, UpdateService chuyển sang), các ViewModels / Views / Controls / Themes của `Snapo.App`, `tests/Snapo.Services.SelfTest`, bộ đo hiệu năng.

**Sẽ sửa:** `Pipeline.cs` (nhận `CancellationToken`, tách tầng), `MainView.axaml(.cs)` (rút gọn dần rồi thay bằng màn hình mới), `MattingService` / `PersonService` (thành lớp mỏng trên ModelManager), `UpdateService.cs` (di chuyển), `build.yml` (thêm dự án mới), README và tài liệu.

### Lộ trình phát hành

| Bản | Nội dung | Điều kiện hoàn thành |
|---|---|---|
| 1.7 | Nền móng: EditState, UndoStack, RenderEngine có hủy + đệm tầng, giảm RAM, ModelManager + SHA-256, xuất ảnh giữ metadata | Test Core / Services đạt; đo lại 4 cỡ ảnh, RAM và thời gian không tệ hơn, kết quả điểm ảnh giống bản cũ hoặc có test chứng minh tốt hơn |
| 1.8 | Giao diện mới (Windows + Android) nối vào EditState / Undo; điều hướng 6 mục; Trước / Sau | Smoke test chụp đủ màn hình; mọi nút có tác dụng |
| 1.9 | AI Studio (quản lý mô hình), Hàng loạt mới, Thư viện, Dự án `.snapo`, ảnh gần đây, tự lưu | Test dự án mở lại giống hệt; batch có báo cáo |
| 2.0 | Đánh bóng, hiệu năng, tài liệu, rà soát toàn bộ chức năng | Chạy lại toàn bộ kiểm thử + đo hiệu năng, ghi kết quả thật |

Việc nằm ngoài khả năng kiểm chứng ở đây (cần bạn thử trên máy thật) sẽ được ghi rõ trong ghi chú phát hành, không ghi PASS.
