using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Snapo.Core;
using Snapo.Imaging;

namespace Snapo.App;

public partial class MainView : UserControl
{
    const int PreviewSide = 1400;
    const int ThumbSide = 220;

    readonly List<LookItem> _items = new();

    PixelImage? _full, _preview;
    PixelImage? _thumbSource;
    string _fileName = "anh";
    WriteableBitmap? _originalBmp, _processedBmp;

    IStorageFolder? _batchFolder;
    List<IStorageFile> _batchFiles = new();
    CancellationTokenSource? _batchCts;

    StyleProfile? _style;
    int _renderVersion, _thumbVersion, _scheduleVersion;
    bool _ready, _busyBatch;

    public MainView()
    {
        InitializeComponent();

        foreach (var look in Looks.All) _items.Add(new LookItem(look));
        LookList.ItemsSource = _items;
        LookList.SelectedIndex = 0;

        LookList.SelectionChanged += (_, _) => ScheduleRender();
        IntensitySlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            IntensityValue.Text = $"{(int)IntensitySlider.Value}%";
            ScheduleRender();
        };
        DehazeSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            DehazeValue.Text = $"{(int)DehazeSlider.Value}%";
            ScheduleRender();
        };
        StyleStrengthSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            StyleStrengthValue.Text = $"{(int)StyleStrengthSlider.Value}%";
            if (_style != null) ScheduleRender();
        };
        SkyCombo.SelectionChanged += (_, _) =>
        {
            SkyPresetCombo.IsEnabled = SkyCombo.SelectedIndex == 2;
            ScheduleRender();
        };
        SkyPresetCombo.SelectionChanged += (_, _) => ScheduleRender();
        AutoCheck.IsCheckedChanged += (_, _) => { ScheduleRender(); StartThumbnails(); };
        CompareToggle.IsCheckedChanged += (_, _) => ShowCurrent();

        OpenButton.Click += async (_, _) => await OpenImageAsync();
        OpenFolderButton.Click += async (_, _) => await OpenFolderAsync();
        SaveButton.Click += async (_, _) => await SaveAsync();
        BatchButton.Click += async (_, _) => await RunBatchAsync();
        BatchCancelButton.Click += (_, _) => _batchCts?.Cancel();
        StyleButton.Click += async (_, _) => await PickStyleAsync();
        StyleClearButton.Click += (_, _) => ClearStyle();

        _ready = true;
    }

    // ---------- Trạng thái / tuỳ chọn hiện tại ----------

    Look SelectedLook => (LookList.SelectedItem as LookItem)?.Look ?? Looks.Auto;

    ProcessOptions CurrentOptions() => new()
    {
        Intensity = IntensitySlider.Value / 100.0,
        AutoCorrect = AutoCheck.IsChecked == true,
    };

    AdvancedOptions CurrentAdvanced() => new()
    {
        Dehaze = DehazeSlider.Value / 100.0,
        Sky = SkyCombo.SelectedIndex switch { 1 => SkyMode.Enhance, 2 => SkyMode.Replace, _ => SkyMode.None },
        SkyPreset = SkyPresetCombo.SelectedIndex switch { 1 => SkyPreset.Sunset, 2 => SkyPreset.SoftClouds, _ => SkyPreset.ClearBlue },
        Style = _style,
        StyleStrength = StyleStrengthSlider.Value / 100.0,
    };

    void SetStatus(string text) => StatusText.Text = text;

    IStorageProvider? Storage => TopLevel.GetTopLevel(this)?.StorageProvider;

    // ---------- Mở ảnh ----------

    async Task OpenImageAsync()
    {
        var sp = Storage;
        if (sp == null) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn ảnh",
            AllowMultiple = false,
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
        });
        if (files.Count == 0) return;
        _batchFolder = null;
        _batchFiles = new List<IStorageFile>();
        BatchButton.IsEnabled = false;
        BatchButton.Content = "Xử lý cả thư mục";
        await LoadFileAsync(files[0]);
    }

    async Task LoadFileAsync(IStorageFile file)
    {
        try
        {
            BusyBar.IsVisible = true;
            SetStatus($"Đang mở {file.Name}...");
            await using var stream = await file.OpenReadAsync();
            var img = await Task.Run(() => ImageCodec.Load(stream));
            await LoadImageAsync(img, file.Name);
        }
        catch (Exception ex)
        {
            BusyBar.IsVisible = false;
            SetStatus("Không mở được ảnh: " + ex.Message);
        }
    }

    /// <summary>Đưa một ảnh đã giải mã vào màn hình chỉnh sửa (cũng dùng cho kiểm tra tự động).</summary>
    public async Task LoadImageAsync(PixelImage img, string fileName)
    {
        _full = img;
        _preview = img.Downscale(PreviewSide);
        _thumbSource = img.Downscale(ThumbSide);
        _fileName = Path.GetFileNameWithoutExtension(fileName);

        var oldOriginal = _originalBmp;
        _originalBmp = BitmapConverter.ToBitmap(_preview);
        oldOriginal?.Dispose();

        EmptyHint.IsVisible = false;
        SaveButton.IsEnabled = true;
        SetStatus($"{fileName} — {img.Width}×{img.Height}");
        StartThumbnails();
        await RenderPreviewAsync();
    }

    /// <summary>Chọn phong cách theo mã (dùng cho kiểm tra tự động).</summary>
    public void SelectLook(string id)
    {
        int index = _items.FindIndex(i => i.Look.Id == id);
        if (index >= 0) LookList.SelectedIndex = index;
    }

    public void SetAdvancedOpen(bool open) => AdvancedExpander.IsExpanded = open;

    async Task OpenFolderAsync()
    {
        var sp = Storage;
        if (sp == null) return;
        var folders = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Chọn thư mục ảnh", AllowMultiple = false });
        if (folders.Count == 0) return;

        var files = new List<IStorageFile>();
        await foreach (var item in folders[0].GetItemsAsync())
            if (item is IStorageFile f && ImageCodec.IsSupported(f.Name)) files.Add(f);
        files.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        if (files.Count == 0)
        {
            SetStatus("Thư mục này không có ảnh (hỗ trợ JPG, PNG, BMP, WebP).");
            return;
        }
        _batchFolder = folders[0];
        _batchFiles = files;
        BatchButton.IsEnabled = true;
        BatchButton.Content = $"Xử lý cả thư mục ({files.Count} ảnh)";
        await LoadFileAsync(files[0]);
        SetStatus($"Thư mục có {files.Count} ảnh. Chọn phong cách rồi bấm “Xử lý cả thư mục”.");
    }

    // ---------- Xem trước ----------

    /// <summary>Chờ một chút rồi mới xử lý, để kéo thanh trượt không bị giật.</summary>
    async void ScheduleRender()
    {
        if (!_ready || _preview == null) return;
        int ticket = ++_scheduleVersion;
        await Task.Delay(140);
        if (ticket != _scheduleVersion) return;
        await RenderPreviewAsync();
    }

    async Task RenderPreviewAsync()
    {
        var src = _preview;
        if (src == null) return;
        int version = ++_renderVersion;
        var look = SelectedLook;
        var opts = CurrentOptions();
        var adv = CurrentAdvanced();
        BusyBar.IsVisible = true;
        try
        {
            var result = await Task.Run(() => Pipeline.Run(src, look, opts, adv));
            if (version != _renderVersion) return;
            var old = _processedBmp;
            _processedBmp = BitmapConverter.ToBitmap(result);
            ShowCurrent();
            old?.Dispose();
        }
        catch (Exception ex)
        {
            SetStatus("Lỗi khi xử lý: " + ex.Message);
        }
        finally
        {
            if (version == _renderVersion) BusyBar.IsVisible = false;
        }
    }

    void ShowCurrent()
    {
        bool showOriginal = CompareToggle.IsChecked == true && _originalBmp != null;
        PreviewImage.Source = showOriginal ? _originalBmp : (_processedBmp ?? _originalBmp);
        OriginalBadge.IsVisible = showOriginal;
    }

    void StartThumbnails()
    {
        var src = _thumbSource;
        if (!_ready || src == null) return;
        int version = ++_thumbVersion;
        var opts = new ProcessOptions { AutoCorrect = AutoCheck.IsChecked == true };
        var looks = _items.Select(i => i.Look).ToArray();
        _ = Task.Run(() =>
        {
            for (int i = 0; i < looks.Length; i++)
            {
                if (version != _thumbVersion) return;
                var px = Pipeline.Run(src, looks[i], opts, null);
                int index = i;
                Dispatcher.UIThread.Post(() =>
                {
                    if (version == _thumbVersion) _items[index].Thumb = BitmapConverter.ToBitmap(px);
                });
            }
        });
    }

    // ---------- Lưu ảnh ----------

    async Task SaveAsync()
    {
        var sp = Storage;
        if (sp == null || _full == null) return;
        var file = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Lưu ảnh đã chỉnh",
            SuggestedFileName = _fileName + "_snapo",
            DefaultExtension = "jpg",
            ShowOverwritePrompt = true,
            FileTypeChoices = new[]
            {
                new FilePickerFileType("Ảnh JPEG") { Patterns = new[] { "*.jpg" } },
                new FilePickerFileType("Ảnh PNG") { Patterns = new[] { "*.png" } },
            },
        });
        if (file == null) return;

        var full = _full;
        var look = SelectedLook;
        var opts = CurrentOptions();
        var adv = CurrentAdvanced();
        var format = file.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? OutputFormat.Png : OutputFormat.Jpeg;
        try
        {
            BusyBar.IsVisible = true;
            SetStatus("Đang xử lý ảnh gốc độ phân giải đầy đủ...");
            var bytes = await Task.Run(() => ImageCodec.Encode(Pipeline.Run(full, look, opts, adv), format));
            await using var stream = await file.OpenWriteAsync();
            try { stream.SetLength(0); } catch { /* một số luồng không hỗ trợ */ }
            await stream.WriteAsync(bytes);
            SetStatus($"Đã lưu: {file.Name}");
        }
        catch (Exception ex)
        {
            SetStatus("Không lưu được: " + ex.Message);
        }
        finally
        {
            BusyBar.IsVisible = false;
        }
    }

    // ---------- Xử lý hàng loạt ----------

    async Task RunBatchAsync()
    {
        if (_batchFolder == null || _batchFiles.Count == 0 || _busyBatch) return;
        _busyBatch = true;
        _batchCts = new CancellationTokenSource();
        var token = _batchCts.Token;

        var files = _batchFiles.ToList();
        var look = SelectedLook;
        var opts = CurrentOptions();
        var adv = CurrentAdvanced();

        BatchPanel.IsVisible = true;
        BatchProgress.Maximum = files.Count;
        BatchProgress.Value = 0;
        BatchButton.IsEnabled = false;
        OpenButton.IsEnabled = OpenFolderButton.IsEnabled = false;

        int ok = 0, fail = 0;
        try
        {
            var outFolder = await _batchFolder.CreateFolderAsync("Snapo")
                ?? throw new IOException("Không tạo được thư mục “Snapo”.");

            for (int i = 0; i < files.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var f = files[i];
                SetStatus($"Đang xử lý {i + 1}/{files.Count}: {f.Name}");
                try
                {
                    byte[] bytes;
                    await using (var rs = await f.OpenReadAsync())
                    {
                        var img = await Task.Run(() => ImageCodec.Load(rs));
                        bytes = await Task.Run(() => ImageCodec.Encode(Pipeline.Run(img, look, opts, adv), OutputFormat.Jpeg));
                    }
                    var outFile = await outFolder.CreateFileAsync(Path.GetFileNameWithoutExtension(f.Name) + "_snapo.jpg")
                        ?? throw new IOException("Không tạo được file kết quả.");
                    await using var ws = await outFile.OpenWriteAsync();
                    try { ws.SetLength(0); } catch { }
                    await ws.WriteAsync(bytes, token);
                    ok++;
                }
                catch (OperationCanceledException) { throw; }
                catch { fail++; }
                BatchProgress.Value = i + 1;
            }
            SetStatus($"Xong! {ok} ảnh đã lưu vào thư mục “Snapo”" + (fail > 0 ? $", {fail} ảnh bị lỗi." : "."));
        }
        catch (OperationCanceledException)
        {
            SetStatus($"Đã dừng. {ok} ảnh đã được lưu.");
        }
        catch (Exception ex)
        {
            SetStatus("Lỗi xử lý hàng loạt: " + ex.Message);
        }
        finally
        {
            _busyBatch = false;
            BatchPanel.IsVisible = false;
            BatchButton.IsEnabled = _batchFiles.Count > 0;
            OpenButton.IsEnabled = OpenFolderButton.IsEnabled = true;
            _batchCts?.Dispose();
            _batchCts = null;
        }
    }

    // ---------- Học phong cách từ ảnh mẫu ----------

    async Task PickStyleAsync()
    {
        var sp = Storage;
        if (sp == null) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn ảnh mẫu có màu bạn thích",
            AllowMultiple = false,
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            var profile = await Task.Run(() => StyleTransfer.Learn(ImageCodec.Load(stream).Downscale(512)));
            _style = profile;
            StyleName.Text = files[0].Name;
            StyleName.Opacity = 1;
            StyleClearButton.IsEnabled = true;
            ScheduleRender();
        }
        catch (Exception ex)
        {
            SetStatus("Không đọc được ảnh mẫu: " + ex.Message);
        }
    }

    void ClearStyle()
    {
        _style = null;
        StyleName.Text = "Chưa chọn — học màu từ một ảnh bạn thích";
        StyleName.Opacity = 0.7;
        StyleClearButton.IsEnabled = false;
        ScheduleRender();
    }
}
