using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Snapo.Core;
using Snapo.Services;

namespace Snapo.App;

/// <summary>
/// Cứu ảnh mờ, ảnh tối: làm nét, phục hồi khuôn mặt, khử nhòe rung tay, làm gọn tóc rối bằng AI (thay ảnh đang chỉnh, hoàn tác được)
/// và thanh làm sáng ảnh tối (nằm trong chuỗi xử lý).
/// </summary>
public partial class MainView
{
    CancellationTokenSource? _restoreCts;
    // lần chạy AI gần nhất: giữ ảnh trước đó và bản AI để kéo "Mức AI" không phải chạy lại mô hình
    PixelImage? _restoreFrom, _restoreAi, _restoreResult;
    Button? _restoreKind;
    int _restoreTicket;

    void SetupRestore()
    {
        HookSlider(LowLightSlider, LowLightValue, "%", true);
        AiSharpSlider.PropertyChanged += async (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            AiSharpValue.Text = $"{(int)AiSharpSlider.Value}%";
            await ReblendAsync();
        };
        AiRescueButton.Click += async (_, _) => { BrightenDark(); await SharpenAiAsync(); };
        AiSharpButton.Click += async (_, _) => await SharpenAiAsync();
        AiFaceButton.Click += async (_, _) => await RestoreFacesAsync();
        AiMotionButton.Click += async (_, _) => await RemoveMotionAsync();
        AiHairButton.Click += async (_, _) => await TidyHairAsync();
        AiLightButton.Click += (_, _) => { if (BrightenDark() is { } note) AiRestoreStatus.Text = note; };
        AiRestoreCancel.Click += (_, _) => _restoreCts?.Cancel();
        UpdateRestoreUi();
    }

    void UpdateRestoreUi()
    {
        bool idle = _restoreCts == null;
        foreach (var b in new[] { AiRescueButton, AiSharpButton, AiFaceButton, AiMotionButton, AiHairButton }) b.IsEnabled = _full != null && idle && !_busyBatch;
        AiLightButton.IsEnabled = _full != null;
        AiRestoreCancel.IsVisible = AiRestoreProgress.IsVisible = !idle;
    }

    /// <summary>Đo ảnh rồi đặt thanh "Làm sáng ảnh tối". Trả về lời giải thích cho người dùng.</summary>
    string? BrightenDark()
    {
        if (_preview == null) return null;
        int level = (int)Math.Round(LowLight.Suggest(_preview) * 100);
        if (level < 8) return "Ảnh này đã đủ sáng nên app không nâng thêm. Vẫn muốn sáng hơn thì kéo thanh “Làm sáng ảnh tối”.";
        LowLightSlider.Value = level;
        return $"Đã làm sáng phần tối ở mức {level}%. Kéo thanh bên dưới nếu muốn sáng hơn hoặc dịu hơn.";
    }

    const string LevelHint = "Kéo “Mức AI” để tăng giảm, về 0% là bỏ hẳn.";

    Task SharpenAiAsync() => RunAiAsync(AiSharpButton, null, "Đang làm nét bằng AI", (img, progress, ct) =>
    {
        double blur = Restore.EstimateBlur(img);
        return (RestoreService.Sharpen(img, blur, progress, ct), (blur < 1.0 ? "Ảnh vốn đã khá nét nên khác biệt sẽ nhẹ. " : "Đã làm nét xong. ") + LevelHint);
    });

    Task RestoreFacesAsync() => RunAiAsync(AiFaceButton, ModelCatalog.FaceRestore, "Đang phục hồi khuôn mặt", (img, progress, ct) =>
    {
        var result = RestoreService.RestoreFaces(img, out int count, progress, ct);
        return (result, count == 0 ? "Không thấy khuôn mặt nào cần phục hồi: không có mặt đủ rõ để nhận ra, hoặc mặt vốn đã lớn và nét."
            : $"Đã phục hồi {count} khuôn mặt. {LevelHint}");
    });

    Task RemoveMotionAsync() => RunAiAsync(AiMotionButton, ModelCatalog.MotionDeblur, "Đang khử nhòe rung tay", (img, progress, ct) =>
        (RestoreService.RemoveMotion(img, progress, ct), "Đã khử nhòe rung tay. " + LevelHint));

    Task TidyHairAsync() => RunAiAsync(AiHairButton, null, "Đang làm gọn tóc", (img, progress, ct) =>
    {
        var result = HairService.Tidy(img, out int count, progress, ct);
        return (result, count == 0 ? "Không có gì để làm gọn: app không thấy khuôn mặt đủ lớn nhìn về phía máy ảnh, hoặc tóc đã gọn sẵn."
            : $"Đã làm gọn tóc cho {count} người. {LevelHint}");
    });

    /// <summary>Tóc lấp dở sẽ còn bóng mờ của sợi cũ, nên từ mức mặc định 90% trở lên là lấp hẳn.</summary>
    double AiAmount(Button? kind) => ReferenceEquals(kind, AiHairButton) ? Math.Min(1, AiSharpSlider.Value / 90.0) : AiSharpSlider.Value / 100.0;

    /// <summary>Chạy một phép AI trên ảnh đang chỉnh: tải mô hình nếu cần, có tiến độ, dừng được, hoàn tác được.</summary>
    async Task RunAiAsync(Button kind, ModelInfo? model, string doing, Func<PixelImage, IProgress<double>, CancellationToken, (PixelImage Image, string Note)> work)
    {
        var full = _full;
        if (full == null || _restoreCts != null || _busyBatch) return;
        // bấm lại cùng một nút khi ảnh vừa được xử lý: không chồng thêm lần nữa
        if (ReferenceEquals(full, _restoreResult) && ReferenceEquals(kind, _restoreKind)) { AiRestoreStatus.Text = "Ảnh đã được xử lý bước này rồi. " + LevelHint; return; }
        var cts = _restoreCts = new CancellationTokenSource();
        AiRestoreProgress.Value = 0;
        UpdateRestoreUi();
        Progress<double> Show(string text) => new(p =>
        {
            if (!ReferenceEquals(_restoreCts, cts)) return;
            AiRestoreProgress.Value = p;
            AiRestoreStatus.Text = $"{text}: {(int)(p * 100)}%";
        });
        try
        {
            if (model != null && !RestoreService.Manager.IsReady(model))
            {
                string size = $"{model.Bytes / 1048576.0:0} MB";
                AiRestoreStatus.Text = $"Đang tải mô hình AI lần đầu ({size}), cần có mạng...";
                await RestoreService.Manager.EnsureAsync(model, Show($"Đang tải mô hình AI ({size})"), cts.Token);
            }
            AiRestoreProgress.Value = 0;
            AiRestoreStatus.Text = doing + " ngay trên máy...";
            double amount = AiAmount(kind);
            var progress = Show(doing + " ngay trên máy");
            var (ai, result, note) = await Task.Run(() =>
            {
                var (image, text) = work(full, progress, cts.Token);
                return (image, Restore.Blend(full, image, amount), text);
            });
            if (!ReferenceEquals(full, _full)) { AiRestoreStatus.Text = "Bạn đã đổi ảnh trong lúc chạy AI nên app bỏ kết quả đó. Bấm lại nếu cần."; return; }
            if (!ReferenceEquals(ai, full))
            {
                _undoFull.Add(full);
                if (_undoFull.Count > 3) _undoFull.RemoveAt(0);
                PersonUndoButton.IsEnabled = true;
                (_restoreFrom, _restoreAi, _restoreResult, _restoreKind) = (full, ai, result, kind);
                SwapFull(result);
                _lastWasRemoval = true;
                UpdateHistoryUi();
            }
            AiRestoreStatus.Text = note;
        }
        catch (OperationCanceledException) { AiRestoreStatus.Text = "Đã dừng, ảnh giữ nguyên."; }
        catch (Exception ex) { AiRestoreStatus.Text = "Không làm được: " + ex.Message; }
        finally
        {
            _restoreCts = null;
            cts.Dispose();
            UpdateRestoreUi();
            _ = Task.Run(RestoreService.Release);
        }
    }

    async Task ReblendAsync()
    {
        int ticket = ++_restoreTicket;
        await Task.Delay(140);
        if (ticket != _restoreTicket || _restoreFrom is not { } from || _restoreAi is not { } ai || !ReferenceEquals(_full, _restoreResult)) return;
        double amount = AiAmount(_restoreKind);
        var current = _full;
        var result = await Task.Run(() => Restore.Blend(from, ai, amount));
        if (ticket != _restoreTicket || !ReferenceEquals(_full, current)) return;
        _restoreResult = result;
        SwapFull(result);
    }

    /// <summary>Thay ảnh đang chỉnh bằng bản cùng kích thước, cùng nội dung: giữ nguyên nét cọ, phần tách nền, vùng người đã tìm.</summary>
    void SwapFull(PixelImage img)
    {
        _full = img;
        _preview = img.Downscale(_previewSide);
        _thumbSource = img.Downscale(ThumbSide);
        StartThumbnails();
        ScheduleRender();
    }

    // ---------- Hàng loạt ----------

    /// <summary>Các bước AI áp cho từng ảnh trong hàng loạt, theo thứ tự: gỡ vệt rung tay, làm nét, rồi mới tới khuôn mặt.</summary>
    sealed record BatchAi(bool Sharp, bool Faces, bool Motion, double Amount, int Enlarge)
    {
        public PixelImage Prepare(PixelImage img, CancellationToken ct)
        {
            if (Motion) img = Restore.Blend(img, RestoreService.RemoveMotion(img, null, ct), Amount);
            if (Sharp) img = Restore.Blend(img, RestoreService.Sharpen(img, Restore.EstimateBlur(img), null, ct), Amount);
            if (Faces) img = Restore.Blend(img, RestoreService.RestoreFaces(img, out _, null, ct), Amount);
            return img;
        }
    }

    async Task EnsureBatchModelAsync(ModelInfo model, CancellationToken ct)
    {
        if (RestoreService.Manager.IsReady(model)) return;
        string text = $"Đang tải mô hình “{model.DisplayName}” ({model.Bytes / 1048576.0:0} MB)";
        BatchCurrentText.Text = text;
        await RestoreService.Manager.EnsureAsync(model, new Progress<double>(p => { if (_busyBatch) BatchCurrentText.Text = $"{text}: {(int)(p * 100)}%"; }), ct);
    }

    // ----- dùng cho kiểm tra tự động -----
    public void SetRestoreOpen() => OpenPanel(PanelRestore);
    public Task SharpenAiForTest() => SharpenAiAsync();
    public Task RestoreFacesForTest() => RestoreFacesAsync();
    public Task RemoveMotionForTest() => RemoveMotionAsync();
    public Task TidyHairForTest() => TidyHairAsync();
    public Task RescueForTest() { BrightenDark(); return SharpenAiAsync(); }
    public PixelImage? FullForTest => _full;
    public double LowLightForTest => LowLightSlider.Value;
    public string RestoreStatusForTest => AiRestoreStatus.Text ?? "";
    public void SetAiSharpForTest(double v) => AiSharpSlider.Value = v;
    public string EnlargeNoteForTest(int factor) { ExportSizeCombo.SelectedIndex = Array.IndexOf(ExportSizes, -factor); string s = ExportSizeNote.Text ?? ""; ExportSizeCombo.SelectedIndex = 0; return s; }
    public static PixelImage BatchAiForTest(PixelImage img, bool sharp, bool faces, bool motion, int enlarge)
    {
        var ai = new BatchAi(sharp, faces, motion, 0.9, enlarge);
        var r = ai.Prepare(img, default);
        return enlarge > 1 ? RestoreService.Enlarge(r, enlarge, null, default) : r;
    }
}
