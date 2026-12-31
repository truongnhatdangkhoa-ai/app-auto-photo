## Snapo Photo 2.7.0

Thêm **Làm gọn tóc rối** (tab AI Studio, mục Cứu ảnh mờ, ảnh tối, tóc rối): bấm một nút là app xóa sợi tóc bay lòa xòa quanh đầu và tóc con bết trên trán.

- **Chạy trên máy, không phải tải:** mô hình tách tóc của Google MediaPipe (Apache-2.0, 8 MB) có sẵn trong app, ảnh không bị gửi đi.
- Sợi tóc được lấp bằng nền hoặc da ngay cạnh. Khối tóc chính, mắt, lông mày, mũi, miệng được chừa ra. Chân tóc nhạt dần ra trán nên không thành đường cắt.
- Ảnh nhiều người thì làm cho từng người, tối đa 8 mặt lớn nhất. Hoàn tác được, kéo “Mức AI” để giảm bớt.

### Giới hạn
- Nền nhiều lá cây, hoa văn ngay sau đầu thì app để lại phần lớn sợi tóc bay ở phía đó, vì không phân biệt chắc được tóc với lá.
- Nền có cỏ, cành mảnh sát tóc có thể bị mờ đi một chút.
- Cần thấy khuôn mặt; ảnh chụp từ sau lưng hoặc mặt quá nhỏ thì app để nguyên. Chưa có trong xử lý hàng loạt.
- Chưa thử trên máy Windows và điện thoại thật.

## Snapo Photo 2.6.0

Thêm **Cứu ảnh mờ, ảnh tối** (tab AI Studio): bấm “Làm nét và sáng ảnh” là app tự đo rồi làm cả hai.

- **Làm nét bằng AI, chạy trên máy:** mô hình Real-ESRGAN có sẵn trong app (4,9 MB), không cần tải, không cần mạng, ảnh không bị gửi đi. App đo độ nhòe của ảnh rồi dựng lại cạnh nét, đồng thời làm sạch nhiễu hạt và vết nén. Có tiến độ, nút Dừng, và thanh “Mức AI” kéo được sau khi chạy xong mà không phải chạy lại.
- **Làm sáng ảnh tối:** nâng riêng vùng tối, giữ vùng đã sáng không cháy, khử nhiễu mạnh hơn ở chỗ được nâng nhiều. Là một thanh kéo bình thường nên hoàn tác được, lưu trong dự án và dùng được cho hàng loạt.
- **Phục hồi khuôn mặt:** làm rõ mắt, mũi, miệng của mặt nhỏ, mờ hoặc trong ảnh cũ (RestoreFormer++, tải một lần 281 MB). Mặt vốn đã lớn và rõ thì app để nguyên.
- **Khử nhòe rung tay:** gỡ vệt nhòe do rung tay hoặc vật chuyển động (NAFNet, tải một lần 67 MB).
- **Phóng to 2 hoặc 4 lần bằng AI:** chọn ở tab Xuất ảnh, mục Kích thước. Ảnh lớn được giới hạn để không hết bộ nhớ, app báo trước kích thước thật.
- **Cứu cả thư mục:** trang Hàng loạt có thêm ô Làm nét ảnh mờ, Phục hồi khuôn mặt, Khử nhòe rung tay; phóng to cũng dùng được.
- Bản này đã gồm chế độ Tự động mới của 2.4.0.

### Giới hạn
- Mặt quá mờ thì AI phải đoán chi tiết, có thể không giống người thật hoàn toàn. Đừng dùng cho ảnh giấy tờ.
- Rung tay quá nặng (vệt nhòe rất dài) chỉ đỡ một phần.
- Phục hồi khuôn mặt cần khoảng 1,5 đến 2 GB RAM trống nên điện thoại yếu có thể không chạy được.
- Chưa thử trên máy Windows và điện thoại thật; điện thoại sẽ chạy lâu hơn máy tính.

## Snapo Photo 2.4.0

Viết lại chế độ **Tự động** để ảnh đẹp lên thấy rõ, không chỉ đổi tông màu.

- **Hết đổi màu oan:** trước đây ảnh bị chỉnh chồng hai lần (tự động rồi thêm một phong cách và một lần cân màu nữa), nên vật trắng ngả hồng, trời ngả tím. Nay chỉ chỉnh một lần, và chỉ cân màu khi các điểm gần trắng cho thấy ảnh thật sự bị ngả.
- **Chỉnh theo từng vùng:** nâng vùng tối mà giữ chi tiết, hầu như không có quầng sáng; làm nổi vân đá, lá, mái ngói; trời xanh đậm và rõ mây; thêm nắng ấm ở vùng sáng; khử lớp mờ đục; ánh sáng dồn nhẹ về chủ thể.
- **Nhận diện khuôn mặt** (chạy trên máy, có sẵn trong app, không cần tải): đo sáng theo mặt, làm sáng riêng mặt bị ngược sáng, làm đều màu da, mờ mụn và vết thâm. Mắt, lông mày, miệng, nốt ruồi đậm được chừa ra.
- **Sửa lỗi nặng:** tự động không còn dùng bộ "xóa mụn" theo màu da, vốn có thể xóa cả mắt, răng và làm lông mèo lấm tấm.
- Làm nét kiểu mới, không viền trắng quanh vật.
- Thanh "Cường độ phong cách" nay tăng giảm cả chế độ Tự động; ô xem trước "Tự động" cho thấy đúng kết quả.

### Giới hạn
- Tự động không thay bầu trời. Trời trắng xóa vẫn trắng; muốn có hoàng hôn thì chọn thay bầu trời ở phần nâng cao.
- Thanh "Xóa mụn" chỉnh tay vẫn là bộ cũ theo màu da, kéo cao có thể làm hỏng mắt, miệng.
- Chưa thử trên máy Windows và điện thoại thật.

## Snapo Photo 2.1.0

- **Sửa lỗi cập nhật Windows lặp lại:** bộ cập nhật chép bản mới vào sai thư mục (thư mục tạm của bản đóng gói 1 file) nên SnapoPhoto.exe thật không được thay và app cứ báo có bản mới. Nay chép đúng vào thư mục chứa SnapoPhoto.exe. Bản đang cài cần giải nén thủ công bản này một lần; từ đó cập nhật trong app sẽ hoạt động.
- **Tự động chỉnh tốt hơn cho ảnh ngược sáng** (người đứng trước bầu trời, dưới tán cây): app nhận ra vùng tối lớn cùng vùng sáng gắt và nâng riêng vùng tối, giữ màu, không làm bầu trời xám. Ảnh thử: độ sáng trung vị từ 0,20 lên 0,41 (bản 2.0 chỉ lên 0,26).
- Tự tăng giảm nhiễu vừa đủ khi nâng vùng tối; bớt nâng phẳng / HDR chung vì dễ làm ảnh xám.
- Ghi chú “App đã làm” có thêm dòng “Bù sáng ngược sáng”.

### Giới hạn
- Lỗi cập nhật được xác định bằng đọc mã và tài liệu .NET, chưa thử trên máy Windows thật.
- Bù sáng mới thử trên một ảnh thật và ảnh tổng hợp; có thể chỉnh bằng thanh “Mức tự động”.

## Snapo Photo 2.0.0

Bản hoàn thiện của đợt nâng cấp lớn (1.7 nền móng, 1.8 giao diện mới, 1.9 dự án và hàng loạt).

- Giao diện chuyên nghiệp, hoàn tác/làm lại, nhiều ảnh, dự án .snapo, bản nháp tự lưu, xuất ảnh tùy chọn, trang AI Studio, hàng loạt có báo cáo: xem ghi chú các bản 1.7 đến 1.9 bên dưới.
- **Nhẹ hơn:** RAM đỉnh khi xử lý ảnh lớn giảm khoảng 35% so với 1.6 (6000×4000: 1,3 GB xuống 0,86 GB; 8000×6000: 2,6 GB xuống 1,7 GB).
- Tài liệu: README, `docs/ARCHITECTURE_2.0.md`, `docs/PHASE_REPORTS.md` (báo cáo từng giai đoạn, số đo và các việc chưa làm).

### Giới hạn cần biết
- Chưa có “Phục hồi ảnh cũ” và làm đẹp chân dung bằng AI (chưa có mô hình phù hợp đã kiểm chứng); mục này hiển thị là chưa có.
- Chưa có bộ nhớ đệm theo bước nên kéo một thanh vẫn dựng lại cả chuỗi (ảnh xem trước nhỏ nên vẫn mượt).
- Chưa thử trên máy Windows và điện thoại thật.

## Snapo Photo 1.9.0

Lưu việc đang làm dở và xử lý hàng loạt tốt hơn.

- **Dự án .snapo:** Tệp > Lưu dự án / Mở dự án. File dự án chỉ ghi cách chỉnh (thông số, nét cọ) và dấu vết ảnh gốc, rất nhỏ, không chứa ảnh và không bao giờ ghi vào ảnh gốc. Mở lại tự tìm ảnh gốc; nếu mất thì app hỏi chọn lại và cảnh báo nếu ảnh khác lúc lưu.
- **Bản nháp tự lưu:** mỗi 45 giây app lưu nháp cách chỉnh của ảnh đang mở; mở lại ảnh đó rồi chọn Tệp > Khôi phục bản nháp tự lưu. Bản nháp quá 30 ngày được dọn.
- **Hàng loạt:** chọn nhiều ảnh rời hoặc cả thư mục, dùng định dạng/chất lượng/kích thước ở tab Xuất ảnh, tên file không trùng (_snapo, _snapo_2...), tiến độ tổng và từng ảnh, nút Dừng, báo cáo từng ảnh kèm lỗi.
- Trang chủ có nút Mở dự án.

### Giới hạn cần biết
- Dự án nhớ cả thông số lẫn nét cọ nhưng không nhớ kết quả “Xóa người / vật” và “Thay nền” đã áp dụng (cần chạy lại sau khi mở).
- Chưa thử trên máy Windows và điện thoại thật.

## Snapo Photo 1.8.0

Giao diện mới, lấy cảm hứng từ các phần mềm chỉnh ảnh chuyên nghiệp (nền xám đen, màu nhấn xanh ngọc).

- **Thanh điều hướng 6 mục:** Trang chủ, Chỉnh sửa ảnh, AI Studio, Hàng loạt, Thư viện, Cài đặt (trên điện thoại nằm ở đáy màn hình).
- **Màn hình chỉnh sửa 3 vùng:** hộp công cụ bên trái, ảnh ở giữa, bảng bên phải chia 4 tab: Điều chỉnh, AI Studio, Hiệu ứng, Xuất ảnh.
- **So sánh Trước | Sau** bằng thanh kéo ngay trên ảnh (cùng phóng to và kéo ảnh).
- **Hoàn tác / Làm lại / Lịch sử / Đặt lại tất cả** cho mọi thông số (Ctrl+Z, Ctrl+Y); bấm đúp thanh trượt để đưa về mặc định.
- **Mở nhiều ảnh cùng lúc:** dải ảnh phía dưới để chuyển qua lại, mỗi ảnh giữ riêng thông số và lịch sử.
- **Tab Xuất ảnh:** chọn JPEG/PNG, chất lượng, kích thước tối đa, giữ/bỏ thông tin ảnh gốc, thư mục lưu cố định. Ảnh gốc không bao giờ bị ghi đè.
- **Trang AI Studio:** xem, tải, kiểm tra toàn vẹn và xóa mô hình AI (chạy offline); lối tắt vào các công cụ AI.
- **Trang Hàng loạt:** chọn nhiều ảnh hoặc cả thư mục, tiến độ tổng và từng ảnh, nút Dừng, báo cáo kết quả.
- **Trang Thư viện / Trang chủ:** ảnh mở gần đây có ảnh thu nhỏ, bấm để mở lại. **Cài đặt** được lưu tự động.

### Giới hạn cần biết
- “Phục hồi ảnh cũ” hiển thị là chưa có (chưa có mô hình phù hợp đã kiểm chứng), không có nút giả.
- Dự án `.snapo` và hàng loạt nâng cao (cài đặt riêng cho từng lô) sẽ đến ở bản 1.9.
- Giao diện được kiểm thử bằng ảnh chụp tự động; chưa thử trên máy Windows và điện thoại thật.

## Snapo Photo 1.7.0

Bản nền móng cho 2.0 (giao diện mới sẽ đến ở bản sau). Không đổi cách dùng, nhưng app nhẹ và đáng tin hơn.

- **Ít tốn RAM hơn khi xử lý ảnh lớn:** RAM đỉnh giảm khoảng 34% với ảnh 4000×3000 (677 → 448 MB) và khoảng 35% với ảnh 8000×6000 (2,6 GB → 1,7 GB); thời gian xử lý không đổi. Kết quả điểm ảnh giữ nguyên.
- **Kéo thanh trượt mượt hơn:** lần xử lý cũ được hủy ngay khi có thay đổi mới thay vì chạy hết; chế độ tự động chỉ phân tích ảnh một lần mỗi lần dựng.
- **Giữ thông tin ảnh gốc khi lưu:** ảnh JPEG lưu ra giữ lại EXIF (ngày chụp, máy ảnh, GPS...); hướng ảnh được đặt về chuẩn vì app đã xoay đúng chiều.
- **Quản lý mô hình AI chặt chẽ hơn:** kiểm tra dung lượng và mã SHA-256 sau khi tải, báo lỗi rõ khi tải thiếu hoặc sai, dọn file tạm; mô hình đã tải từ bản cũ vẫn dùng được, không phải tải lại. Đã có sẵn chức năng xóa mô hình (màn hình quản lý sẽ có ở bản sau).
- Bên trong: lịch sử chỉnh sửa Undo/Redo có tên (dùng cho giao diện mới), bộ xuất ảnh có chọn chất lượng và kích thước tối đa, dự án `Snapo.Services` và bộ kiểm thử riêng.

### Giới hạn cần biết
- Ảnh được xuất nhỏ hơn bản gốc vẫn mang thông tin kích thước cũ trong EXIF (không ảnh hưởng hiển thị).
- Chưa đo trên điện thoại thật; số liệu RAM ở trên đo trên máy tính 2 nhân.

## Snapo Photo 1.6.1

- **Sửa lỗi tự cập nhật trên Windows:** script cập nhật giờ chờ app thoát hẳn (theo mã tiến trình) rồi mới chép đè, sau đó so sánh từng byte file SnapoPhoto.exe để chắc chắn đã thay bản mới, thử lại đến khi xong, rồi mới mở lại app. Nhật ký ghi ở `%TEMP%\SnapoPhoto-update\update.log` để dò lỗi nếu còn xảy ra.
- Nếu bản đang chạy vẫn là bản cũ sau khi cập nhật, hãy tải zip từ trang Releases, giải nén đè lên thư mục app một lần để có script mới.

## Snapo Photo 1.6.0

- **Xóa người lọt vào ảnh:** mở bảng “Xóa người / vật”, bấm “Tìm người trong ảnh” (AI chạy ngay trên máy, lần đầu tải mô hình khoảng 176 MB), bấm vào người muốn xóa (có thể chọn nhiều người, bấm lại để bỏ chọn) rồi bấm “Xóa phần đã chọn”. Chỗ trống được tự điền theo nền xung quanh bằng thuật toán ghép mảnh (PatchMatch) nên giữ được hoa văn cỏ, cát, nước, lá... thay vì nhòe như trước. Có “Hoàn tác” (Ctrl+Z, nhớ 3 bước); “So sánh ảnh gốc” vẫn cho xem ảnh trước khi xóa.
- Cọ xóa vật nhỏ cũng dùng thuật toán điền mới; có thể xóa cùng lúc phần chọn bằng AI và các nét cọ.

### Giới hạn cần biết
- Đẹp nhất khi nền có hoa văn (cỏ, cát, biển, tán lá, bầu trời). Nền có đường thẳng rõ nét (tòa nhà, hàng rào, mép bàn) có thể bị lệch hoặc đứt đoạn; người đứng che chủ thể chính thì phần bị che không thể “đoán” đúng.
- Bóng đổ của người trên mặt đất có thể còn sót lại; hãy tô thêm bằng cọ rồi xóa tiếp.
- Những người đứng sát nhau được tính là một vùng và sẽ bị chọn / xóa cùng nhau.
- Xóa người là bước thay đổi ảnh thật (không phải bộ lọc), nên hãy xóa trước khi chỉnh màu; đổi nền (tab “Đổi nền”) sẽ phải tách lại sau mỗi lần xóa.

## Snapo Photo 1.5.0

- **Giao diện kiểu Photoshop:** thanh menu (Tệp, Chỉnh sửa, Ảnh, Xem, Trợ giúp), hộp công cụ bên trái (Tay, Kính lúp, Cọ xóa vật, Cắt, So sánh), thanh tùy chọn, các bảng bên phải thu gọn được (Tự động, Phong cách, Màu sắc, Chất lượng, Công cụ, Đổi nền, Xóa vật nhỏ), biểu đồ sáng và thanh trạng thái có phóng to. Có phím tắt: Ctrl+O mở, Ctrl+S lưu, Ctrl+B so sánh, H / Z / J / C chọn công cụ, Ctrl+0 và Ctrl+1 phóng to.
- **Tự động chỉnh chuyên nghiệp hơn (bật sẵn):** app đọc cảnh (chân dung, phong cảnh, thiếu sáng), cân bằng màu, đưa độ sáng về mức dễ nhìn, kéo lại vùng cháy sáng và vùng tối, tăng tương phản, màu và độ nét, giảm nhiễu, khử sương mù; có người thì làm mịn da. Thanh “Mức tự động” chỉnh mạnh nhẹ, mục “App đã làm” liệt kê các bước đã áp dụng.

### Giới hạn cần biết
- Nhận diện chân dung dựa trên màu da, ảnh có nhiều mảng màu giống da (hoa cam, đất cát) có thể bị nhận nhầm; kéo “Mức tự động” xuống hoặc tắt nếu thấy không hợp.
- Cân bằng màu tự động có giới hạn để không làm hỏng màu hoàng hôn hay cảnh nhiều cây xanh.

## Snapo Photo 1.4.0

- **Đổi nền và làm mờ phông (AI chạy ngay trên máy):** tab “Đổi nền” tách người / vật chính khỏi nền, rồi bạn chọn làm mờ phông, nền trắng, xám studio, xanh ảnh thẻ, nền chuyển sắc hoặc dùng ảnh của bạn. Viền được căn theo cạnh thật của ảnh, có thanh chỉnh độ mềm viền.
- Lần đầu dùng, app tải mô hình AI khoảng 44 MB (cần mạng), sau đó dùng được không cần mạng. Ảnh không bị gửi đi đâu.

### Giới hạn cần biết
- Tóc mảnh, lông, vật trong suốt có thể viền chưa đẹp; thử thanh “Độ mềm viền”.
- Đổi nền áp dụng cho ảnh đang mở, chưa dùng cho xử lý hàng loạt.
- Chưa có: đổi màu tóc / mắt, chỉnh dáng người / khuôn mặt, phục hồi ảnh cũ.

## Snapo Photo 1.3.0

- **Giao diện mới:** màn hình rộng hiện ảnh lớn bên trái và bảng điều khiển theo tab bên phải (Phong cách, Màu sắc, Chất lượng, Công cụ, Xóa vật nhỏ); điện thoại vẫn xếp dọc.
- **Phóng to ảnh để xem rõ:** lăn chuột (hoặc chụm hai ngón trên điện thoại), nút + / − / 1:1, bấm đúp để phóng hoặc về vừa khung, kéo ảnh khi đã phóng. Khi phóng to, ảnh xem trước tự dựng ở độ phân giải cao hơn.
- **Chỉnh màu chuyên nghiệp:** phơi sáng, tương phản, vùng sáng, vùng tối, nhiệt độ màu, sắc xanh lá / hồng, bão hòa, màu sinh động, độ đanh.
- **Làm đẹp và chất lượng:** xóa mụn và nốt nhỏ trên da, ánh sáng studio, tăng độ nét (có chống khuếch đại nhiễu).

### Giới hạn cần biết
- Xóa mụn, làm mịn da, ánh sáng studio dựa trên màu da, chưa nhận diện khuôn mặt bằng AI.
- Tăng nét giúp ảnh hơi nhòe; ảnh nhòe nặng hoặc rung tay mạnh không cứu được.
- Chưa có: đổi màu tóc / mắt, thay phông nền, chỉnh dáng người / khuôn mặt, phục hồi ảnh cũ. Các tính năng này cần mô hình AI tải kèm.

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
