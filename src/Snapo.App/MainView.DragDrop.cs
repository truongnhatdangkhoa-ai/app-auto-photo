using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Snapo.Imaging;

namespace Snapo.App;

/// <summary>Kéo ảnh, thư mục ảnh hoặc dự án .snapo từ máy tính rồi thả vào cửa sổ app.</summary>
public partial class MainView
{
    /// <summary>Mỗi ảnh mở ra nằm nguyên cỡ trong RAM, nên một lần thả chỉ mở chừng này ảnh.</summary>
    const int MaxDropOpen = 10;

    bool _dropBusy;

    void SetupDragDrop()
    {
        if (OperatingSystem.IsAndroid()) return;
        EmptyHintTitle.Text = "Kéo ảnh thả vào đây, hoặc bấm “Mở ảnh”";
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => DropOverlay.IsVisible = false);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    void OnDragOver(object? sender, DragEventArgs e)
    {
        bool ok = !_busyBatch && !_dropBusy && e.Data.Contains(DataFormats.Files);
        e.DragEffects = ok ? e.DragEffects & DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        if (ok)
            DropOverlayText.Text = _page == AppPage.Batch ? "Thả ảnh hoặc thư mục để xử lý hàng loạt" : "Thả ảnh vào đây để mở";
        DropOverlay.IsVisible = ok;
    }

    async void OnDrop(object? sender, DragEventArgs e)
    {
        DropOverlay.IsVisible = false;
        e.Handled = true;
        // Phải đọc danh sách file ngay: dữ liệu kéo thả hết hiệu lực khi hàm này trả về.
        var items = e.Data.GetFiles()?.ToList();
        if (items == null || items.Count == 0 || _busyBatch || _dropBusy) return;
        (TopLevel.GetTopLevel(this) as Window)?.Activate();
        _dropBusy = true;
        try { await OpenDroppedAsync(items); }
        catch (Exception ex) { SetStatus("Không mở được thứ vừa thả: " + ex.Message); }
        finally { _dropBusy = false; }
    }

    async Task OpenDroppedAsync(List<IStorageItem> items)
    {
        var project = items.OfType<IStorageFile>().FirstOrDefault(f => f.Name.EndsWith(".snapo", StringComparison.OrdinalIgnoreCase));
        if (project != null)
        {
            ShowPage(AppPage.Edit);
            await OpenProjectFileAsync(project);
            return;
        }

        var images = items.OfType<IStorageFile>().Where(f => ImageCodec.IsSupported(f.Name)).ToList();
        var folders = items.OfType<IStorageFolder>().ToList();
        // Thả đúng một thư mục thì kết quả hàng loạt vào thư mục con “Snapo”; còn lại app sẽ hỏi nơi lưu.
        var onlyFolder = images.Count == 0 && folders.Count == 1 ? folders[0] : null;

        if (_page == AppPage.Batch)
        {
            foreach (var folder in folders) images.AddRange(await ImagesInAsync(folder));
            if (images.Count == 0) { SetStatus(NoImageDropped); return; }
            _batchFiles = images;
            _batchFolder = onlyFolder;
            _batchOutFolder = null;
            RefreshBatchPage();
            return;
        }

        if (images.Count == 0 && folders.Count > 0)
        {
            foreach (var folder in folders) images.AddRange(await ImagesInAsync(folder));
            if (images.Count == 0) { SetStatus(NoImageDropped); return; }
            ShowPage(AppPage.Edit);
            await OpenFolderFilesAsync(onlyFolder, images);
            return;
        }

        if (images.Count == 0) { SetStatus(NoImageDropped); return; }
        ShowPage(AppPage.Edit);
        ClearBatchFolder();
        int before = _docs.Count, total = Math.Min(images.Count, MaxDropOpen);
        for (int i = 0; i < total; i++) await LoadFileAsync(images[i]);
        int opened = _docs.Count - before;
        if (images.Count == 1) return;           // LoadFileAsync đã báo kết quả của ảnh duy nhất
        string msg = $"Đã mở {opened} ảnh.";
        if (opened < total) msg += $" {total - opened} ảnh không đọc được.";
        if (images.Count > total) msg += $" Mỗi lần thả mở tối đa {MaxDropOpen} ảnh; muốn xử lý cả {images.Count} ảnh, hãy thả vào trang Hàng loạt.";
        SetStatus(msg);
    }

    const string NoImageDropped = "Không có ảnh nào trong phần vừa thả (hỗ trợ JPG, PNG, BMP, WebP).";

    // ----- dùng cho kiểm tra tự động -----
    public bool DropOverlayVisibleForTest => DropOverlay.IsVisible;
    public bool DropBusyForTest => _dropBusy;
    public int BatchCountForTest => _batchFiles.Count;
    public string StatusForTest => StatusText.Text ?? "";
}
