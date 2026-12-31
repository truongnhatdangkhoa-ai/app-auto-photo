using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Snapo.Core;

namespace Snapo.App;

/// <summary>Cứu ảnh mờ, ảnh tối: làm nét bằng AI (thay ảnh đang chỉnh, hoàn tác được) và thanh làm sáng ảnh tối (nằm trong chuỗi xử lý).</summary>
public partial class MainView
{
    CancellationTokenSource? _restoreCts;
    // lần làm nét gần nhất: giữ ảnh trước đó và bản AI để kéo "Mức làm nét" không phải chạy lại mô hình
    PixelImage? _restoreFrom, _restoreAi, _restoreResult;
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
        AiLightButton.Click += (_, _) => { if (BrightenDark() is { } note) AiRestoreStatus.Text = note; };
        AiRestoreCancel.Click += (_, _) => _restoreCts?.Cancel();
        UpdateRestoreUi();
    }

    void UpdateRestoreUi()
    {
        bool idle = _restoreCts == null;
        AiRescueButton.IsEnabled = AiSharpButton.IsEnabled = _full != null && idle;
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

    async Task SharpenAiAsync()
    {
        var full = _full;
        if (full == null || _restoreCts != null || _busyBatch) return;
        // bấm lại khi ảnh vừa được làm nét: không làm nét chồng lên bản đã nét
        if (ReferenceEquals(full, _restoreResult)) { AiRestoreStatus.Text = "Ảnh đã được làm nét rồi. Kéo “Mức làm nét” để tăng giảm."; return; }
        var cts = _restoreCts = new CancellationTokenSource();
        AiRestoreProgress.Value = 0;
        AiRestoreStatus.Text = "Đang làm nét bằng AI ngay trên máy...";
        UpdateRestoreUi();
        double amount = AiSharpSlider.Value / 100.0;
        var progress = new Progress<double>(p =>
        {
            if (!ReferenceEquals(_restoreCts, cts)) return;
            AiRestoreProgress.Value = p;
            AiRestoreStatus.Text = $"Đang làm nét bằng AI ngay trên máy: {(int)(p * 100)}%";
        });
        try
        {
            var (ai, result, blur) = await Task.Run(() =>
            {
                double b = Restore.EstimateBlur(full);
                var a = RestoreService.Sharpen(full, b, progress, cts.Token);
                return (a, Restore.Blend(full, a, amount), b);
            });
            if (!ReferenceEquals(full, _full)) { AiRestoreStatus.Text = "Bạn đã đổi ảnh trong lúc làm nét nên app bỏ kết quả đó. Bấm lại nếu cần."; return; }
            _undoFull.Add(full);
            if (_undoFull.Count > 3) _undoFull.RemoveAt(0);
            PersonUndoButton.IsEnabled = true;
            (_restoreFrom, _restoreAi, _restoreResult) = (full, ai, result);
            SwapFull(result);
            _lastWasRemoval = true;
            UpdateHistoryUi();
            AiRestoreStatus.Text = (blur < 1.0 ? "Ảnh vốn đã khá nét nên khác biệt sẽ nhẹ. " : "Đã làm nét xong. ")
                + "Kéo “Mức làm nét” để tăng giảm, về 0% là bỏ hẳn.";
        }
        catch (OperationCanceledException) { AiRestoreStatus.Text = "Đã dừng, ảnh giữ nguyên."; }
        catch (Exception ex) { AiRestoreStatus.Text = "Không làm nét được: " + ex.Message; }
        finally
        {
            _restoreCts = null;
            cts.Dispose();
            UpdateRestoreUi();
        }
    }

    async Task ReblendAsync()
    {
        int ticket = ++_restoreTicket;
        await Task.Delay(140);
        if (ticket != _restoreTicket || _restoreFrom is not { } from || _restoreAi is not { } ai || !ReferenceEquals(_full, _restoreResult)) return;
        double amount = AiSharpSlider.Value / 100.0;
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

    // ----- dùng cho kiểm tra tự động -----
    public void SetRestoreOpen() => OpenPanel(PanelRestore);
    public Task SharpenAiForTest() => SharpenAiAsync();
    public Task RescueForTest() { BrightenDark(); return SharpenAiAsync(); }
    public PixelImage? FullForTest => _full;
    public double LowLightForTest => LowLightSlider.Value;
    public void SetAiSharpForTest(double v) => AiSharpSlider.Value = v;
}
