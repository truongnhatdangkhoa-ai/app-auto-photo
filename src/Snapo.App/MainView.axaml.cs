using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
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
    const int PreviewSideHi = 2800;
    const double MaxZoom = 24;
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
    PixelImage? _logo;
    Expander[] _panels = Array.Empty<Expander>();
    enum Tool { Hand, Zoom, Brush }
    Tool _tool = Tool.Hand;
    bool _inTool;
    int[][]? _hist;
    AlphaMatte? _matte;
    PixelImage? _bgImage;
    byte[]? _bgImageFile;
    string _bgImageName = "";
    bool _detecting;
    string? _stampText;
    PixelImage? _stampImage;
    readonly List<BrushStroke> _strokes = new();
    List<(double U, double V)>? _currentPoints;
    Avalonia.Controls.Shapes.Polyline? _currentLine;
    bool _brushOn;
    PixelImage? _orig0;
    byte[]? _srcFile;
    CancellationTokenSource? _renderCts;
    readonly List<PixelImage> _undoFull = new();
    int[]? _pLabels; int _pW, _pH;
    readonly HashSet<int> _pSel = new();
    bool _pickPeople, _findingPeople;
    int _previewSide = PreviewSide, _resTicket;
    double _zoom = 1, _panX, _panY, _panX0, _panY0, _pinchStartZoom;
    bool _panning, _pinching, _wide = true;
    Point _panStart;
    IPointer? _panPointer;
    UpdateInfo? _update;
    CancellationTokenSource? _updateCts;
    bool _updating;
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
        HookSlider(SharpenSlider, SharpenValue, "%", true);
        HookSlider(BlemishSlider, BlemishValue, "%", true);
        HookSlider(StudioSlider, StudioValue, "%", true);
        foreach (var (sl, lb) in new[]
        {
            (ExposureSlider, ExposureValue), (ContrastSlider, ContrastValue), (HighlightsSlider, HighlightsValue), (ShadowsSlider, ShadowsValue),
            (TempSlider, TempValue), (TintSlider, TintValue), (SatSlider, SatValue), (VibranceSlider, VibranceValue), (ClaritySlider, ClarityValue),
        })
            HookSlider(sl, lb, "", true);
        ResetGradeButton.Click += (_, _) =>
        {
            foreach (var sl in new[] { ExposureSlider, ContrastSlider, HighlightsSlider, ShadowsSlider, TempSlider, TintSlider, SatSlider, VibranceSlider, ClaritySlider })
                sl.Value = 0;
        };
        HookSlider(DenoiseSlider, DenoiseValue, "%", true);
        HookSlider(LocalToneSlider, LocalToneValue, "%", true);
        HookSlider(SkinSlider, SkinValue, "%", true);
        HookSlider(WmSizeSlider, WmSizeValue, "%", HasWatermark);
        HookSlider(WmOpacitySlider, WmOpacityValue, "%", HasWatermark);
        HookSlider(BrushSizeSlider, BrushSizeValue, "", false);
        AutoEnhanceCheck.IsCheckedChanged += (_, _) => ScheduleRender();
        StraightenCheck.IsCheckedChanged += (_, _) => ScheduleRender();
        SmartCropCheck.IsCheckedChanged += (_, _) => ScheduleRender();
        CropCombo.SelectionChanged += (_, _) => ScheduleRender();
        FrameCombo.SelectionChanged += (_, _) => ScheduleRender();
        WatermarkPosCombo.SelectionChanged += (_, _) => ScheduleRender();
        WatermarkText.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) ScheduleRender(); };
        LogoButton.Click += async (_, _) => await PickLogoAsync();
        BgDetectButton.Click += async (_, _) => await DetectSubjectAsync();
        BgImageButton.Click += async (_, _) => await PickBackgroundAsync();
        BgModeCombo.SelectionChanged += (_, _) => { BgImageButton.IsEnabled = _matte != null && BgModeCombo.SelectedIndex == 8; ScheduleRender(); };
        HookSlider(BgBlurSlider, BgBlurValue, "%", () => _matte != null && BgModeCombo.SelectedIndex == 1);
        HookSlider(BgSoftSlider, BgSoftValue, "%", () => _matte != null && BgModeCombo.SelectedIndex > 0);
        LogoClearButton.Click += (_, _) => ClearLogo();
        PersonFindButton.Click += async (_, _) => await FindPeopleAsync();
        PersonRemoveButton.Click += async (_, _) => await RemoveSelectedAsync();
        PersonUndoButton.Click += (_, _) => UndoRemoval();
        BrushToggle.IsCheckedChanged += (_, _) => SetBrushMode(BrushToggle.IsChecked == true);
        BrushUndoButton.Click += (_, _) => UndoStroke();
        BrushClearButton.Click += (_, _) => ClearStrokes();
        BrushLayer.PointerPressed += OnBrushPressed;
        BrushLayer.PointerMoved += OnBrushMoved;
        BrushLayer.PointerReleased += OnBrushReleased;
        BrushLayer.PropertyChanged += (_, e) => { if (e.Property == BoundsProperty) RedrawStrokes(); };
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

        CheckUpdateButton.Click += async (_, _) => await CheckUpdateAsync(false);
        UpdateButton.Click += async (_, _) => await InstallUpdateAsync();
        UpdateLaterButton.Click += (_, _) => { _updateCts?.Cancel(); UpdatePanel.IsVisible = false; };
        CheckUpdateButton.IsVisible = UpdateService.Platform != null;
        Loaded += async (_, _) =>
        {
            CheckUpdateButton.IsVisible = UpdateService.Platform != null;
            if (UpdateService.Platform != null && _settings.CheckUpdateOnStart) await CheckUpdateAsync(true);
        };


        // ----- giao diện kiểu Photoshop: bảng thu gọn được, hộp công cụ, menu -----
        _panels = new[] { PanelAuto, PanelStyle, PanelColor, PanelQuality, PanelTools, PanelBackground, PanelErase };
        foreach (var panel in _panels)
        {
            var pp = panel;
            pp.PropertyChanged += (_, e) =>
            {
                if (e.Property != Expander.IsExpandedProperty || !pp.IsExpanded) return;
                foreach (var other in _panels) if (!ReferenceEquals(other, pp) && other.IsExpanded) other.IsExpanded = false;
            };
        }
        HookSlider(AutoStrengthSlider, AutoStrengthValue, "%", () => AutoEnhanceCheck.IsChecked == true);
        AutoEnhanceCheck.IsCheckedChanged += (_, _) => MenuAuto.IsChecked = AutoEnhanceCheck.IsChecked == true;
        StraightenCheck.IsCheckedChanged += (_, _) => MenuStraighten.IsChecked = StraightenCheck.IsChecked == true;
        MenuAuto.IsChecked = AutoEnhanceCheck.IsChecked == true;
        MenuAuto.Click += (_, _) => AutoEnhanceCheck.IsChecked = !(AutoEnhanceCheck.IsChecked == true);
        MenuStraighten.Click += (_, _) => StraightenCheck.IsChecked = !(StraightenCheck.IsChecked == true);
        var cropItems = new[] { MenuCrop0, MenuCrop1, MenuCrop2, MenuCrop3, MenuCrop4, MenuCrop5 };
        for (int ci = 0; ci < cropItems.Length; ci++) { int idx = ci; cropItems[ci].Click += (_, _) => CropCombo.SelectedIndex = idx; }
        MenuOpen.Click += async (_, _) => await OpenImageAsync();
        MenuSave.Click += async (_, _) => await SaveAsync();
        MenuCompare.Click += (_, _) => CompareToggle.IsChecked = !(CompareToggle.IsChecked == true);
        MenuClearStrokes.Click += (_, _) => ClearStrokes();
        MenuZoomIn.Click += (_, _) => ZoomAt(HostCenter(), 1.4);
        MenuZoomOut.Click += (_, _) => ZoomAt(HostCenter(), 1 / 1.4);
        MenuZoomFit.Click += (_, _) => ResetZoom();
        MenuZoom100.Click += (_, _) => ZoomToActual();
        ToolHand.Click += (_, _) => SetTool(Tool.Hand);
        ToolZoom.Click += (_, _) => SetTool(Tool.Zoom);
        ToolBrush.Click += (_, _) => SetTool(Tool.Brush);
        ToolCrop.Click += (_, _) => { OpenPanel(PanelTools); SetStatus("Chọn tỉ lệ cắt ở mục “Công cụ”; bật “Cắt thông minh” để app tự giữ vùng nhiều chi tiết."); };
        BrushToggle.IsCheckedChanged += (_, _) => { if (!_inTool) SetTool(BrushToggle.IsChecked == true ? Tool.Brush : Tool.Hand); };
        HistCanvas.SizeChanged += (_, _) => DrawHistogram();
        Loaded += (_, _) => Focus();

        SetupZoom();
        PropertyChanged += (_, e) => { if (e.Property == BoundsProperty) { ApplyLayout(Bounds.Width >= 880); if (_wide) BrandBox.IsVisible = Bounds.Width >= 1260; } };

        SetupShell();
        SetupHistory();
        SetupProject();
        _ready = true;
    }

    // ---------- Trạng thái / tuỳ chọn hiện tại ----------

    Look SelectedLook => (LookList.SelectedItem as LookItem)?.Look ?? Looks.Auto;

    ProcessOptions CurrentOptions() => new()
    {
        Intensity = IntensitySlider.Value / 100.0,
        AutoCorrect = AutoCheck.IsChecked == true,
    };

    AdvancedOptions CurrentAdvanced(bool forBatch = false) => new()
    {
        Background = forBatch ? null : CurrentBackground(),
        Dehaze = DehazeSlider.Value / 100.0,
        Denoise = DenoiseSlider.Value / 100.0,
        LocalTone = LocalToneSlider.Value / 100.0,
        SkinSmooth = SkinSlider.Value / 100.0,
        AutoEnhance = AutoEnhanceCheck.IsChecked == true,
        AutoStrength = AutoStrengthSlider.Value / 100.0,
        Sharpen = SharpenSlider.Value / 100.0,
        Blemish = BlemishSlider.Value / 100.0,
        Studio = StudioSlider.Value / 100.0,
        Grade = CurrentGrade(),
        Sky = SkyCombo.SelectedIndex switch { 1 => SkyMode.Enhance, 2 => SkyMode.Replace, _ => SkyMode.None },
        SkyPreset = SkyPresetCombo.SelectedIndex switch { 1 => SkyPreset.Sunset, 2 => SkyPreset.SoftClouds, _ => SkyPreset.ClearBlue },
        Style = _style,
        StyleStrength = StyleStrengthSlider.Value / 100.0,
    };

    GradeOptions CurrentGrade() => new()
    {
        Exposure = ExposureSlider.Value / 100.0,
        Contrast = ContrastSlider.Value / 100.0,
        Highlights = HighlightsSlider.Value / 100.0,
        Shadows = ShadowsSlider.Value / 100.0,
        Temperature = TempSlider.Value / 100.0,
        Tint = TintSlider.Value / 100.0,
        Saturation = SatSlider.Value / 100.0,
        Vibrance = VibranceSlider.Value / 100.0,
        Clarity = ClaritySlider.Value / 100.0,
    };

    static readonly double?[] CropAspects = { null, 1.0, 0.8, 0.75, 16.0 / 9, 9.0 / 16 };

    bool HasWatermark() => _logo != null || !string.IsNullOrWhiteSpace(WatermarkText.Text);

    PixelImage? CurrentStamp()
    {
        if (_logo != null) return _logo;
        string text = (WatermarkText.Text ?? "").Trim();
        if (text.Length == 0) return null;
        if (_stampImage == null || _stampText != text)
        {
            try { _stampImage = TextStamp.Render(text); }
            catch (Exception ex) { SetStatus("Không vẽ được chữ đóng dấu: " + ex.Message); _stampImage = null; return null; }
            _stampText = text;
        }
        return _stampImage;
    }

    /// <summary>Công cụ hình học / khung / dấu. Khi đang vẽ cọ xóa thì tắt hết để tọa độ nét cọ khớp với ảnh gốc.</summary>
    ToolOptions? CurrentTools()
    {
        if (_brushOn) return null;
        var tools = new ToolOptions
        {
            Straighten = StraightenCheck.IsChecked == true,
            CropAspect = CropAspects[Math.Clamp(CropCombo.SelectedIndex, 0, CropAspects.Length - 1)],
            SmartCrop = SmartCropCheck.IsChecked == true,
            Frame = (FrameStyle)Math.Clamp(FrameCombo.SelectedIndex, 0, 4),
            Watermark = CurrentStamp(),
            WatermarkPosition = WatermarkPosCombo.SelectedIndex switch
            {
                1 => OverlayPosition.BottomLeft, 2 => OverlayPosition.TopRight, 3 => OverlayPosition.TopLeft, 4 => OverlayPosition.Center,
                _ => OverlayPosition.BottomRight,
            },
            WatermarkSize = Math.Max(0.05, WmSizeSlider.Value / 100.0),
            WatermarkOpacity = WmOpacitySlider.Value / 100.0,
        };
        return tools.IsEmpty ? null : tools;
    }

    void HookSlider(Slider slider, TextBlock label, string suffix, bool render) => HookSlider(slider, label, suffix, () => render);

    void HookSlider(Slider slider, TextBlock label, string suffix, Func<bool> render)
    {
        slider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            label.Text = $"{(int)slider.Value}{suffix}";
            if (render()) ScheduleRender();
        };
    }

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
        BatchButton.Header = "Xử lý cả thư mục";
        await LoadFileAsync(files[0]);
    }

    async Task LoadFileAsync(IStorageFile file)
    {
        try
        {
            BusyBar.IsVisible = true;
            SetStatus($"Đang mở {file.Name}...");
            await using var stream = await file.OpenReadAsync();
            byte[]? srcBytes = null;
            var img = await Task.Run(() => ImageCodec.Load(stream, out srcBytes));
            _lastOpenedUri = file.Path?.ToString();
            await LoadImageAsync(img, file.Name, srcBytes);
        }
        catch (Exception ex)
        {
            BusyBar.IsVisible = false;
            SetStatus("Không mở được ảnh: " + ex.Message);
        }
    }

    /// <summary>Đưa một ảnh đã giải mã vào màn hình chỉnh sửa (cũng dùng cho kiểm tra tự động).</summary>
    public async Task LoadImageAsync(PixelImage img, string fileName, byte[]? sourceFile = null)
    {
        if (!_loadingFromSwitch) SaveCurrentDoc();   // cất ảnh đang chỉnh trước khi các biến bên dưới chuyển sang ảnh mới
        _full = img;
        _srcFile = sourceFile;
        _orig0 = img;
        _undoFull.Clear();
        PersonUndoButton.IsEnabled = false;
        ClearPeople();
        ResetBackground();
        if (_strokes.Count > 0) { _strokes.Clear(); BrushUndoButton.IsEnabled = BrushClearButton.IsEnabled = false; }
        _previewSide = PreviewSide;
        ResetZoom();
        _preview = img.Downscale(PreviewSide);
        _thumbSource = img.Downscale(ThumbSide);
        _fileName = Path.GetFileNameWithoutExtension(fileName);

        var oldOriginal = _originalBmp;
        BeforeImage.Source = null;
        _originalBmp = BitmapConverter.ToBitmap(_preview);
        oldOriginal?.Dispose();
        PersonFindButton.IsEnabled = true;

        EmptyHint.IsVisible = false;
        SaveButton.IsEnabled = MenuSave.IsEnabled = true;
        BrushLayer.IsVisible = _brushOn || _pickPeople;
        RedrawStrokes();
        SetStatus($"{fileName} — {img.Width}×{img.Height}");
        StartThumbnails();
        RegisterNewDoc(fileName);
        await RenderPreviewAsync();
    }

    /// <summary>Chọn phong cách theo mã (dùng cho kiểm tra tự động).</summary>
    public void SelectLook(string id)
    {
        int index = _items.FindIndex(i => i.Look.Id == id);
        if (index >= 0) LookList.SelectedIndex = index;
    }

    public void SetAdvancedOpen(bool open) => OpenPanel(open ? PanelQuality : PanelStyle);

    public void SetColorTabOpen(bool open) => OpenPanel(open ? PanelColor : PanelStyle);

    public void SetToolsOpen(bool open) => OpenPanel(open ? PanelTools : PanelStyle);

    public void SetEraseOpen(bool open) => OpenPanel(open ? PanelErase : PanelStyle);

    /// <summary>Bật thử vài công cụ (dùng cho kiểm tra tự động).</summary>
    public void SetToolsForTest(int cropIndex, int frameIndex, string watermark, bool straighten, bool autoEnhance)
    {
        CropCombo.SelectedIndex = cropIndex;
        FrameCombo.SelectedIndex = frameIndex;
        WatermarkText.Text = watermark;
        StraightenCheck.IsChecked = straighten;
        AutoEnhanceCheck.IsChecked = autoEnhance;
    }

    /// <summary>Thêm một nét cọ xóa theo toạ độ chuẩn hoá (dùng cho kiểm tra tự động).</summary>
    public void AddStrokeForTest(double u0, double v0, double u1, double v1, double radius)
    {
        _strokes.Add(new BrushStroke(new[] { (u0, v0), (u1, v1) }, radius));
        BrushUndoButton.IsEnabled = BrushClearButton.IsEnabled = true;
        RedrawStrokes();
        ScheduleRender();
    }

    /// <summary>Kéo thử vài thanh chỉnh màu (dùng cho kiểm tra tự động).</summary>
    public void SetGradeForTest(double exposure, double temperature, double clarity, double saturation)
    {
        ExposureSlider.Value = exposure; TempSlider.Value = temperature; ClaritySlider.Value = clarity; SatSlider.Value = saturation;
    }

    public void SetBrushForTest(bool on) => BrushToggle.IsChecked = on;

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
        BatchButton.Header = $"Xử lý cả thư mục ({files.Count} ảnh)";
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
        CommitHistory();
        await RenderPreviewAsync();
    }

    async Task RenderPreviewAsync()
    {
        var src = _preview;
        if (src == null) return;
        int version = ++_renderVersion;
        _renderCts?.Cancel();
        var cts = _renderCts = new CancellationTokenSource();
        var ct = cts.Token;
        var look = SelectedLook;
        var opts = CurrentOptions();
        var adv = CurrentAdvanced();
        var tools = CurrentTools();
        var strokes = _strokes.ToArray();
        BusyBar.IsVisible = true;
        try
        {
            var (result, notes, hist) = await Task.Run(() =>
            {
                string? n = null;
                var r = Pipeline.Run(src, look, opts, adv, tools,
                    strokes.Length > 0 ? BrushMask.Build(strokes, src.Width, src.Height) : null, ct,
                    plan => n = "App đã làm:\n• " + string.Join("\n• ", plan.Notes));
                ct.ThrowIfCancellationRequested();
                return (r, n, Histogram(r));
            }, ct);
            if (version != _renderVersion) return;
            AutoNotes.Text = notes ?? (adv.AutoEnhance ? "Mức tự động đang là 0%." : "Đang tắt.");
            _hist = hist;
            DrawHistogram();
            var old = _processedBmp;
            _processedBmp = BitmapConverter.ToBitmap(result);
            ShowCurrent();
            old?.Dispose();
        }
        catch (OperationCanceledException)
        {
            // có thay đổi mới hơn: bỏ lần dựng cũ
        }
        catch (Exception ex)
        {
            SetStatus("Lỗi khi xử lý: " + ex.Message);
        }
        finally
        {
            if (version == _renderVersion) BusyBar.IsVisible = false;
            if (ReferenceEquals(_renderCts, cts)) _renderCts = null;
            cts.Dispose();
        }
    }

    void ShowCurrent()
    {
        bool showOriginal = CompareToggle.IsChecked == true && _originalBmp != null;
        PreviewImage.Source = showOriginal ? _originalBmp : (_processedBmp ?? _originalBmp);
        OriginalBadge.IsVisible = showOriginal;
        UpdateSplit();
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
        var export = CurrentExport();
        string ext = export.Format == OutputFormat.Png ? "png" : "jpg";

        IStorageFile? file = null;
        if (_exportFolder != null)
        {
            try
            {
                string name = await UniqueNameAsync(_exportFolder, _fileName + "_snapo", ext);
                file = await _exportFolder.CreateFileAsync(name);
            }
            catch (Exception ex) { SetStatus("Không ghi được vào thư mục đã chọn (" + ex.Message + "). Chọn nơi lưu khác."); }
        }
        file ??= await sp.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Lưu ảnh đã chỉnh",
            SuggestedFileName = _fileName + "_snapo",
            DefaultExtension = ext,
            ShowOverwritePrompt = true,
            FileTypeChoices = new[]
            {
                new FilePickerFileType("Ảnh JPEG") { Patterns = new[] { "*.jpg" } },
                new FilePickerFileType("Ảnh PNG") { Patterns = new[] { "*.png" } },
            },
        });
        if (file == null) return;
        // người dùng có thể đổi đuôi trong hộp thoại: theo đuôi file
        if (file.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) export = new ExportOptions { Format = OutputFormat.Png, Quality = export.Quality, MaxSide = export.MaxSide, KeepMetadata = export.KeepMetadata };
        else if (file.Name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || file.Name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase))
            export = new ExportOptions { Format = OutputFormat.Jpeg, Quality = export.Quality, MaxSide = export.MaxSide, KeepMetadata = export.KeepMetadata };

        var full = _full;
        var look = SelectedLook;
        var opts = CurrentOptions();
        var adv = CurrentAdvanced();
        var tools = CurrentTools();
        var strokes = _strokes.ToArray();
        var srcFile = _srcFile;
        try
        {
            BusyBar.IsVisible = true;
            SetStatus("Đang xử lý ảnh gốc độ phân giải đầy đủ...");
            var bytes = await Task.Run(() => ImageExporter.Export(
                Pipeline.Run(full, look, opts, adv, tools, strokes.Length > 0 ? BrushMask.Build(strokes, full.Width, full.Height) : null), export, srcFile));
            await using var stream = await file.OpenWriteAsync();
            try { stream.SetLength(0); } catch { /* một số luồng không hỗ trợ */ }
            await stream.WriteAsync(bytes);
            SetStatus($"Đã lưu: {file.Name} ({bytes.Length / 1024} KB)");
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
        if (_batchFiles.Count == 0 || _busyBatch) return;
        var sp = Storage;
        if (sp == null) return;

        // thư mục kết quả: thư mục ảnh/Snapo, hoặc (khi chọn rời từng ảnh) một thư mục do người dùng chọn
        IStorageFolder? outFolder = _batchOutFolder;
        try
        {
            if (outFolder == null && _batchFolder != null)
                outFolder = await _batchFolder.CreateFolderAsync("Snapo");
            if (outFolder == null)
            {
                var pick = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Chọn thư mục để lưu ảnh kết quả", AllowMultiple = false });
                if (pick.Count == 0) return;
                outFolder = pick[0];
            }
        }
        catch (Exception ex) { SetStatus("Không tạo được thư mục kết quả: " + ex.Message); return; }

        _busyBatch = true;
        _batchCts = new CancellationTokenSource();
        var token = _batchCts.Token;

        var files = _batchFiles.ToList();
        var look = SelectedLook;
        var opts = CurrentOptions();
        var adv = CurrentAdvanced(forBatch: true);
        var tools = CurrentTools();
        var export = CurrentExport();
        string ext = export.Format == OutputFormat.Png ? "png" : "jpg";

        BatchPanel.IsVisible = true;
        BatchProgress.Maximum = files.Count;
        BatchProgress.Value = 0;
        BatchTotalBar.Maximum = files.Count; BatchTotalBar.Value = 0;
        BatchItemBar.IsIndeterminate = false;
        BatchRunButton.IsEnabled = false; BatchStopButton.IsEnabled = true;
        BatchPickButton.IsEnabled = BatchFolderButton.IsEnabled = false;
        BatchButton.IsEnabled = false;
        OpenButton.IsEnabled = OpenFolderButton.IsEnabled = false;

        var report = new System.Text.StringBuilder();
        int ok = 0, fail = 0, done = 0;
        var started = DateTime.Now;
        try
        {
            for (int i = 0; i < files.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var f = files[i];
                SetStatus($"Đang xử lý {i + 1}/{files.Count}: {f.Name}");
                BatchCurrentText.Text = $"Đang xử lý {i + 1}/{files.Count}: {f.Name}";
                BatchItemBar.IsIndeterminate = true;
                try
                {
                    byte[] bytes;
                    await using (var rs = await f.OpenReadAsync())
                    {
                        byte[]? srcBytes = null;
                        var img = await Task.Run(() => ImageCodec.Load(rs, out srcBytes), token);
                        bytes = await Task.Run(() => ImageExporter.Export(Pipeline.Run(img, look, opts, adv, tools, null, token), export, srcBytes), token);
                    }
                    string outName = await UniqueNameAsync(outFolder, Path.GetFileNameWithoutExtension(f.Name) + "_snapo", ext);
                    var outFile = await outFolder.CreateFileAsync(outName)
                        ?? throw new IOException("Không tạo được file kết quả.");
                    await using var ws = await outFile.OpenWriteAsync();
                    try { ws.SetLength(0); } catch { }
                    await ws.WriteAsync(bytes, token);
                    ok++;
                    report.AppendLine($"OK    {f.Name} -> {outName}");
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { fail++; report.AppendLine($"LỖI   {f.Name}: {ex.Message}"); }
                done = i + 1;
                BatchProgress.Value = done; BatchTotalBar.Value = done;
                BatchReport.Text = report.ToString();
            }
            string secs = (DateTime.Now - started).TotalSeconds.ToString("0");
            string msg = $"Xong! {ok} ảnh đã lưu vào thư mục “{outFolder.Name}”" + (fail > 0 ? $", {fail} ảnh bị lỗi." : ".") + $" (mất {secs} giây)";
            report.AppendLine(); report.AppendLine(msg);
            SetStatus(msg);
        }
        catch (OperationCanceledException)
        {
            string msg = $"Đã dừng. {ok} ảnh đã được lưu, {files.Count - done} ảnh chưa xử lý.";
            report.AppendLine(); report.AppendLine(msg);
            SetStatus(msg);
        }
        catch (Exception ex)
        {
            report.AppendLine("Lỗi xử lý hàng loạt: " + ex.Message);
            SetStatus("Lỗi xử lý hàng loạt: " + ex.Message);
        }
        finally
        {
            _busyBatch = false;
            BatchReport.Text = report.ToString();
            BatchPanel.IsVisible = false;
            BatchItemBar.IsIndeterminate = false; BatchItemBar.Value = 0;
            BatchCurrentText.Text = "";
            BatchButton.IsEnabled = _batchFiles.Count > 0;
            BatchStopButton.IsEnabled = false;
            BatchPickButton.IsEnabled = BatchFolderButton.IsEnabled = true;
            BatchRunButton.IsEnabled = _batchFiles.Count > 0;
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

    // ---------- Logo đóng dấu ----------

    async Task PickLogoAsync()
    {
        var sp = Storage;
        if (sp == null) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn logo (nên dùng PNG nền trong suốt)",
            AllowMultiple = false,
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            _logo = await Task.Run(() => ImageCodec.Load(stream).Downscale(800));
            LogoName.Text = "Logo: " + files[0].Name;
            LogoName.Opacity = 1;
            LogoClearButton.IsEnabled = true;
            ScheduleRender();
        }
        catch (Exception ex)
        {
            SetStatus("Không đọc được logo: " + ex.Message);
        }
    }

    void ClearLogo()
    {
        _logo = null;
        LogoName.Text = "Chưa chọn logo (nếu có logo thì dùng logo thay cho chữ)";
        LogoName.Opacity = 0.6;
        LogoClearButton.IsEnabled = false;
        ScheduleRender();
    }



    // ---------- Hộp công cụ, bảng điều khiển, biểu đồ sáng ----------


    void SetTool(Tool t)
    {
        if (_inTool) return;
        _inTool = true;
        try
        {
            _tool = t;
            ToolHand.IsChecked = t == Tool.Hand;
            ToolZoom.IsChecked = t == Tool.Zoom;
            ToolBrush.IsChecked = t == Tool.Brush;
            if ((BrushToggle.IsChecked == true) != (t == Tool.Brush)) BrushToggle.IsChecked = t == Tool.Brush;
            ToolNameText.Text = t switch { Tool.Zoom => "Kính lúp", Tool.Brush => "Cọ xóa vật nhỏ", _ => "Tay" };
            ToolHintText.Text = t switch
            {
                Tool.Zoom => "Bấm vào ảnh để phóng to, giữ Shift và bấm để thu nhỏ.",
                Tool.Brush => "Tô lên vật nhỏ cần xóa (dây điện, vết bẩn, người đi ngang). Chỉnh cỡ cọ ở mục “Xóa vật nhỏ”.",
                _ => "Lăn chuột để phóng to, kéo để di chuyển ảnh.",
            };
            if (t == Tool.Brush) OpenPanel(PanelErase);
        }
        finally { _inTool = false; }
    }

    static int[][] Histogram(PixelImage img)
    {
        var h = new int[4][];
        for (int i = 0; i < 4; i++) h[i] = new int[256];
        var p = img.Rgba;
        int step = Math.Max(1, (int)Math.Sqrt(img.Width * (long)img.Height / 250_000.0));
        for (int y = 0; y < img.Height; y += step)
            for (int x = 0; x < img.Width; x += step)
            {
                int i = (y * img.Width + x) * 4;
                int r = p[i], g = p[i + 1], b = p[i + 2];
                h[0][(299 * r + 587 * g + 114 * b) / 1000]++;
                h[1][r]++; h[2][g]++; h[3][b]++;
            }
        return h;
    }

    void DrawHistogram()
    {
        HistCanvas.Children.Clear();
        var hist = _hist;
        double w = HistCanvas.Bounds.Width, hh = HistCanvas.Bounds.Height;
        if (hist == null || w < 10 || hh < 10) return;
        double max = 1;
        foreach (var ch in hist) for (int i = 1; i < 255; i++) max = Math.Max(max, ch[i]);
        string[] colors = { "#55ffffff", "#66ff3b3b", "#6600d060", "#664d7cff" };
        for (int c = 0; c < 4; c++)
        {
            var pts = new List<Point> { new(0, hh) };
            for (int i = 0; i < 256; i++)
                pts.Add(new Point(i / 255.0 * w, hh - Math.Min(1.0, Math.Sqrt(hist[c][i] / max)) * (hh - 3)));
            pts.Add(new Point(w, hh));
            HistCanvas.Children.Add(new Avalonia.Controls.Shapes.Polygon { Points = pts, Fill = new SolidColorBrush(Color.Parse(colors[c])) });
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Source is TextBox) return;
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.O when ctrl: _ = OpenImageAsync(); e.Handled = true; break;
            case Key.S when ctrl: if (SaveButton.IsEnabled) _ = SaveAsync(); e.Handled = true; break;
            case Key.B when ctrl: CompareToggle.IsChecked = !(CompareToggle.IsChecked == true); e.Handled = true; break;
            case Key.D0 when ctrl: case Key.NumPad0 when ctrl: ResetZoom(); e.Handled = true; break;
            case Key.D1 when ctrl: case Key.NumPad1 when ctrl: ZoomToActual(); e.Handled = true; break;
            case Key.OemPlus when ctrl: case Key.Add when ctrl: ZoomAt(HostCenter(), 1.4); e.Handled = true; break;
            case Key.OemMinus when ctrl: case Key.Subtract when ctrl: ZoomAt(HostCenter(), 1 / 1.4); e.Handled = true; break;
            case Key.Z when ctrl: UndoAny(); e.Handled = true; break;
            case Key.Y when ctrl: RedoAny(); e.Handled = true; break;
            case Key.H when !ctrl: SetTool(Tool.Hand); e.Handled = true; break;
            case Key.Z when !ctrl: SetTool(Tool.Zoom); e.Handled = true; break;
            case Key.J when !ctrl: SetTool(Tool.Brush); e.Handled = true; break;
            case Key.C when !ctrl: ToolCrop.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); e.Handled = true; break;
        }
    }

    // ---------- Đổi nền / làm mờ phông ----------

    BackgroundOptions? CurrentBackground()
    {
        if (_matte == null) return null;
        var mode = BgModeCombo.SelectedIndex switch
        {
            1 => BackgroundMode.Blur,
            2 or 3 or 4 or 5 => BackgroundMode.Color,
            6 or 7 => BackgroundMode.Gradient,
            8 => BackgroundMode.Image,
            _ => BackgroundMode.None,
        };
        if (mode == BackgroundMode.None) return null;
        Rgb c = BgModeCombo.SelectedIndex switch
        {
            2 => new Rgb(255, 255, 255),
            3 => new Rgb(190, 192, 196),
            4 => new Rgb(12, 12, 14),
            5 => new Rgb(58, 120, 214),
            6 => new Rgb(255, 150, 70),
            7 => new Rgb(70, 140, 235),
            _ => new Rgb(255, 255, 255),
        };
        Rgb c2 = BgModeCombo.SelectedIndex switch
        {
            6 => new Rgb(120, 50, 130),
            7 => new Rgb(200, 228, 255),
            _ => c,
        };
        return new BackgroundOptions
        {
            Matte = _matte, Mode = mode, Color = c, Color2 = c2, Image = _bgImage,
            Blur = BgBlurSlider.Value / 100.0, Softness = BgSoftSlider.Value / 100.0,
        };
    }

    void ResetBackground()
    {
        _matte = null;
        BgModeCombo.IsEnabled = BgImageButton.IsEnabled = false;
        if (BgModeCombo.SelectedIndex != 0) BgModeCombo.SelectedIndex = 0;
        BgDetectButton.IsEnabled = !_detecting;
        BgStatus.Text = "Bấm “Tách chủ thể khỏi nền” để bắt đầu.";
    }

    async Task DetectSubjectAsync()
    {
        var full = _full;
        if (full == null || _detecting) return;
        _detecting = true;
        BgDetectButton.IsEnabled = false;
        BgProgress.Value = 0;
        try
        {
            if (!MattingService.IsModelReady)
            {
                BgProgress.IsVisible = true;
                BgStatus.Text = "Đang tải mô hình AI lần đầu (khoảng 44 MB), cần có mạng...";
                var progress = new Progress<double>(p =>
                {
                    BgProgress.Value = p;
                    BgStatus.Text = $"Đang tải mô hình AI: {(int)(p * 100)}%";
                });
                await MattingService.EnsureModelAsync(progress, CancellationToken.None);
            }
            BgProgress.IsVisible = true;
            BgProgress.IsIndeterminate = true;
            BgStatus.Text = "Đang tách chủ thể...";
            var small = full.Downscale(1024);
            var matte = await Task.Run(() => MattingService.Segment(small));
            if (!ReferenceEquals(full, _full)) return;   // người dùng đã mở ảnh khác
            _matte = matte;
            BgModeCombo.IsEnabled = true;
            if (BgModeCombo.SelectedIndex == 0) BgModeCombo.SelectedIndex = 1;   // cho thấy hiệu quả ngay: làm mờ phông
            else ScheduleRender();
            BgStatus.Text = "Đã tách xong. Chọn nền mới ở bên dưới; dùng thanh “Độ mềm viền” nếu viền chưa đẹp.";
        }
        catch (Exception ex)
        {
            BgStatus.Text = "Không tách được: " + ex.Message;
        }
        finally
        {
            _detecting = false;
            BgProgress.IsIndeterminate = false;
            BgProgress.IsVisible = false;
            BgDetectButton.IsEnabled = _full != null;
        }
    }

    async Task PickBackgroundAsync()
    {
        var sp = Storage;
        if (sp == null) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn ảnh làm nền",
            AllowMultiple = false,
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            byte[]? file = null;
            var image = await Task.Run(() => LoadBackgroundImage(stream, out file));
            SetBackgroundImage(image, file, files[0].Name);
            ScheduleRender();
        }
        catch (Exception ex)
        {
            BgStatus.Text = "Không đọc được ảnh nền: " + ex.Message;
        }
    }

    static PixelImage LoadBackgroundImage(Stream stream, out byte[] file) => ImageCodec.Load(stream, out file).Downscale(4000);

    void SetBackgroundImage(PixelImage image, byte[]? file, string name)
    {
        _bgImage = image; _bgImageFile = file; _bgImageName = name;
        BgImageName.Text = "Ảnh nền: " + name;
        BgImageName.Opacity = 1;
    }

    /// <summary>Mọi thứ cần để dựng lại phần thay nền của một ảnh.</summary>
    sealed record BackgroundState(AlphaMatte Matte, int Mode, double Blur, double Softness, PixelImage? Image, byte[]? ImageFile, string ImageName);

    BackgroundState? CaptureBackground() => _matte == null ? null
        : new(_matte, BgModeCombo.SelectedIndex, BgBlurSlider.Value, BgSoftSlider.Value, _bgImage, _bgImageFile, _bgImageName);

    void RestoreBackground(BackgroundState? b)
    {
        ResetBackground();
        if (b == null) return;
        _matte = b.Matte;
        BgBlurSlider.Value = b.Blur;
        BgSoftSlider.Value = b.Softness;
        if (b.Image != null) SetBackgroundImage(b.Image, b.ImageFile, b.ImageName);
        BgModeCombo.IsEnabled = true;
        BgModeCombo.SelectedIndex = Math.Clamp(b.Mode, 0, BgModeCombo.ItemCount - 1);
        BgStatus.Text = "Đã khôi phục phần tách nền. Có thể chọn nền khác ở bên dưới.";
        ScheduleRender();
    }

    /// <summary>Đặt mặt nạ và kiểu nền có sẵn (dùng cho kiểm tra tự động, không cần tải mô hình).</summary>
    public void SetBackgroundForTest(AlphaMatte matte, int modeIndex)
    {
        _matte = matte;
        BgModeCombo.IsEnabled = true;
        BgModeCombo.SelectedIndex = modeIndex;
    }

    public void SetBackgroundTabOpen(bool open) => OpenPanel(open ? PanelBackground : PanelStyle);


    // ---------- Xóa người / vật lớn ----------

    void ClearPeople()
    {
        _pLabels = null; _pSel.Clear(); _pickPeople = false;
        PersonRemoveButton.IsEnabled = false;
        PersonStatus.Text = "Bấm “Tìm người trong ảnh” để bắt đầu.";
        BrushLayer.IsVisible = _brushOn && _preview != null;
    }

    void AddPeopleOverlay()
    {
        if (_pLabels == null || _pSel.Count == 0 || _preview == null) return;
        var bmp = new Avalonia.Media.Imaging.WriteableBitmap(new PixelSize(_pW, _pH), new Vector(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using (var fb = bmp.Lock())
        {
            var row = new byte[_pW * 4];
            for (int y = 0; y < _pH; y++)
            {
                for (int x = 0; x < _pW; x++)
                {
                    bool on = _pLabels[y * _pW + x] != 0 && _pSel.Contains(_pLabels[y * _pW + x]);
                    int o = x * 4;
                    row[o] = 0; row[o + 1] = 0; row[o + 2] = (byte)(on ? 120 : 0); row[o + 3] = (byte)(on ? 120 : 0);
                }
                System.Runtime.InteropServices.Marshal.Copy(row, 0, IntPtr.Add(fb.Address, y * fb.RowBytes), row.Length);
            }
        }
        var r = ImageRect();
        var img = new Image { Source = bmp, Width = r.Width, Height = r.Height, Stretch = Avalonia.Media.Stretch.Fill, IsHitTestVisible = false };
        Canvas.SetLeft(img, r.X); Canvas.SetTop(img, r.Y);
        BrushLayer.Children.Add(img);
    }

    async Task FindPeopleAsync()
    {
        var full = _full;
        if (full == null || _findingPeople) return;
        _findingPeople = true;
        PersonFindButton.IsEnabled = false;
        try
        {
            if (!PersonService.IsModelReady)
            {
                PersonProgress.IsVisible = true; PersonProgress.IsIndeterminate = false; PersonProgress.Value = 0;
                PersonStatus.Text = "Đang tải mô hình AI lần đầu (khoảng 176 MB), cần có mạng...";
                var progress = new Progress<double>(p =>
                {
                    PersonProgress.Value = p;
                    PersonStatus.Text = $"Đang tải mô hình AI: {(int)(p * 100)}%";
                });
                await PersonService.EnsureModelAsync(progress, CancellationToken.None);
            }
            PersonProgress.IsVisible = true; PersonProgress.IsIndeterminate = true;
            PersonStatus.Text = "Đang tìm người trong ảnh...";
            var small = full.Downscale(1024);
            var mask = await Task.Run(() => PersonService.FindPeople(small));
            if (!ReferenceEquals(full, _full)) return;
            int minArea = Math.Max(40, small.Width * small.Height / 500);
            var labels = Regions.Label(mask, small.Width, small.Height, minArea, out int count);
            _pLabels = labels; _pW = small.Width; _pH = small.Height; _pSel.Clear();
            if (count == 0)
            {
                _pLabels = null;
                PersonStatus.Text = "Không thấy người nào đủ rõ trong ảnh. Có thể tô bằng cọ để xóa vật nhỏ.";
            }
            else
            {
                _pickPeople = true;
                if (BrushToggle.IsChecked == true) BrushToggle.IsChecked = false;
                BrushLayer.IsVisible = true;
                PersonStatus.Text = $"Tìm thấy {count} người/vùng. Bấm vào người muốn xóa trên ảnh.";
            }
            RedrawStrokes();
        }
        catch (Exception ex)
        {
            PersonStatus.Text = "Không tìm được: " + ex.Message;
        }
        finally
        {
            PersonProgress.IsVisible = false;
            _findingPeople = false;
            PersonFindButton.IsEnabled = _full != null;
        }
    }

    async Task RemoveSelectedAsync()
    {
        var full = _full;
        if (full == null || _busyBatch) return;
        bool withBrush = PersonWithBrush.IsChecked == true && _strokes.Count > 0;
        if (_pSel.Count == 0 && !withBrush) return;
        var strokes = _strokes.ToArray();
        byte[]? pm = null;
        if (_pLabels != null && _pSel.Count > 0)
        {
            var small = Regions.Extract(_pLabels, _pSel);
            small = MaskOps.Dilate(small, _pW, _pH, Math.Max(2, Math.Max(_pW, _pH) / 250));   // lấy luôn viền / bóng sát người
            pm = MaskOps.Resize(small, _pW, _pH, full.Width, full.Height);
        }
        PersonRemoveButton.IsEnabled = false; PersonFindButton.IsEnabled = false;
        BusyBar.IsVisible = true;
        PersonStatus.Text = "Đang xóa và điền nền...";
        try
        {
            var result = await Task.Run(() =>
            {
                var mask = pm ?? new byte[full.Width * full.Height];
                if (withBrush)
                {
                    var bm = BrushMask.Build(strokes, full.Width, full.Height);
                    for (int i = 0; i < mask.Length; i++) if (bm[i] > 127) mask[i] = 255;
                }
                return PatchInpaint.Remove(full, mask);
            });
            if (!ReferenceEquals(full, _full)) return;
            PushRemovalUndo(full);
            ApplyNewFull(result);
            _lastWasRemoval = true;
            UpdateHistoryUi();
            PersonStatus.Text = "Đã xóa. Nếu chưa ưng ý bấm “Hoàn tác”, hoặc tô thêm bằng cọ để sửa chỗ còn sót.";
        }
        catch (Exception ex)
        {
            PersonStatus.Text = "Không xóa được: " + ex.Message;
            PersonRemoveButton.IsEnabled = _pSel.Count > 0;
        }
        finally
        {
            BusyBar.IsVisible = false;
            PersonFindButton.IsEnabled = _full != null;
        }
    }

    void PushRemovalUndo(PixelImage previous)
    {
        _undoFull.Add(previous);
        if (_undoFull.Count > 3) _undoFull.RemoveAt(0);
        PersonUndoButton.IsEnabled = true;
    }

    void UndoRemoval()
    {
        if (_undoFull.Count == 0) return;
        var prev = _undoFull[^1];
        _undoFull.RemoveAt(_undoFull.Count - 1);
        ApplyNewFull(prev);
        PersonUndoButton.IsEnabled = _undoFull.Count > 0;
        PersonStatus.Text = "Đã hoàn tác.";
    }

    /// <summary>Thay ảnh gốc đang chỉnh bằng một ảnh mới (sau khi xóa / hoàn tác), giữ nguyên ảnh gốc thật để so sánh.</summary>
    void ApplyNewFull(PixelImage img)
    {
        _full = img;
        ClearPeople();
        ResetBackground();
        if (_strokes.Count > 0) { _strokes.Clear(); BrushUndoButton.IsEnabled = BrushClearButton.IsEnabled = false; }
        _preview = img.Downscale(_previewSide);
        _thumbSource = img.Downscale(ThumbSide);
        var old = _originalBmp;
        _originalBmp = BitmapConverter.ToBitmap(_orig0 != null ? _orig0.Downscale(_previewSide) : _preview);
        ShowCurrent();
        old?.Dispose();
        RedrawStrokes();
        StartThumbnails();
        ScheduleRender();
    }

    /// <summary>Chọn thử người theo toạ độ chuẩn hoá bằng mặt nạ cho sẵn (dùng cho kiểm tra tự động).</summary>
    public void SetPeopleForTest(byte[] mask, int w, int h, params (double U, double V)[] clicks)
    {
        _pLabels = Regions.Label(mask, w, h, 20, out _); _pW = w; _pH = h; _pSel.Clear(); _pickPeople = true;
        BrushLayer.IsVisible = true;
        foreach (var c in clicks)
        {
            int id = Regions.FindAt(_pLabels, w, h, (int)(c.U * w), (int)(c.V * h), 6);
            if (id != 0) _pSel.Add(id);
        }
        PersonRemoveButton.IsEnabled = _pSel.Count > 0;
        RedrawStrokes();
    }

    /// <summary>Xóa phần đã chọn rồi chờ xong (dùng cho kiểm tra tự động).</summary>
    public Task RemoveSelectedForTest() => RemoveSelectedAsync();

    public PixelImage? FullForTest => _full;
    public void UndoRemovalForTest() => UndoRemoval();
    public int BackgroundModeForTest => _matte == null ? -1 : BgModeCombo.SelectedIndex;
    public PixelImage? BackgroundImageForTest => _bgImage;
    public void SetBackgroundImageForTest(byte[] file, string name)
    {
        var image = LoadBackgroundImage(new MemoryStream(file), out var bytes);
        SetBackgroundImage(image, bytes, name);
    }

    public int UndoDepthForTest => _undoFull.Count;

    public void SetEraseForTest() => OpenPanel(PanelErase);

    // ---------- Cọ xóa vật nhỏ ----------

    void SetBrushMode(bool on)
    {
        _brushOn = on;
        BrushLayer.IsVisible = (on || _pickPeople) && _preview != null;
        if (on) RedrawStrokes();
        ScheduleRender();
        if (on) SetStatus("Tô lên vật cần xóa. Khi tắt cọ, ảnh sẽ hiện đủ công cụ cắt / khung / dấu.");
    }

    /// <summary>Vùng ảnh thật sự hiển thị (ảnh được căn giữa, giữ tỉ lệ) trong lớp vẽ.</summary>
    Rect ImageRect()
    {
        var src = _preview;
        double bw = BrushLayer.Bounds.Width, bh = BrushLayer.Bounds.Height;
        if (src == null || bw <= 0 || bh <= 0) return default;
        double scale = Math.Min(bw / src.Width, bh / src.Height);
        double w = src.Width * scale, h = src.Height * scale;
        return new Rect((bw - w) / 2, (bh - h) / 2, w, h);
    }

    double BrushRadius => BrushSizeSlider.Value * 0.004;

    (double U, double V)? ToUv(Point p)
    {
        var r = ImageRect();
        if (r.Width <= 0) return null;
        return (Math.Clamp((p.X - r.X) / r.Width, 0, 1), Math.Clamp((p.Y - r.Y) / r.Height, 0, 1));
    }

    Avalonia.Controls.Shapes.Polyline NewLine(double radius)
    {
        var r = ImageRect();
        return new Avalonia.Controls.Shapes.Polyline
        {
            Stroke = new SolidColorBrush(Color.FromArgb(150, 255, 70, 70)),
            StrokeThickness = Math.Max(2, 2 * radius * Math.Max(r.Width, r.Height)),
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            IsHitTestVisible = false,
        };
    }

    void AddLinePoint(Avalonia.Controls.Shapes.Polyline line, (double U, double V) uv)
    {
        var r = ImageRect();
        line.Points.Add(new Point(r.X + uv.U * r.Width, r.Y + uv.V * r.Height));
    }

    void RedrawStrokes()
    {
        BrushLayer.Children.Clear();
        foreach (var s in _strokes)
        {
            var line = NewLine(s.Radius);
            foreach (var uv in s.Points) AddLinePoint(line, uv);
            if (s.Points.Count == 1) AddLinePoint(line, s.Points[0]);
            BrushLayer.Children.Add(line);
        }
        AddPeopleOverlay();
    }

    void OnBrushPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_pickPeople && !_brushOn && _preview != null && _pLabels != null)
        {
            if (!e.GetCurrentPoint(BrushLayer).Properties.IsLeftButtonPressed) return;
            var puv = ToUv(e.GetPosition(BrushLayer));
            if (puv == null) return;
            int id = Regions.FindAt(_pLabels, _pW, _pH, (int)(puv.Value.U * _pW), (int)(puv.Value.V * _pH), Math.Max(6, Math.Max(_pW, _pH) / 40));
            if (id != 0 && !_pSel.Remove(id)) _pSel.Add(id);
            PersonRemoveButton.IsEnabled = _pSel.Count > 0 || _strokes.Count > 0 && PersonWithBrush.IsChecked == true;
            PersonStatus.Text = _pSel.Count > 0 ? $"Đã chọn {_pSel.Count} người. Bấm “Xóa phần đã chọn” khi sẵn sàng." : "Chưa chọn ai — bấm thẳng vào người cần xóa.";
            RedrawStrokes();
            e.Handled = true;
            return;
        }
        if (!_brushOn || _preview == null) return;
        if (!e.GetCurrentPoint(BrushLayer).Properties.IsLeftButtonPressed) return;
        var uv = ToUv(e.GetPosition(BrushLayer));
        if (uv == null) return;
        _currentPoints = new List<(double U, double V)> { uv.Value };
        _currentLine = NewLine(BrushRadius);
        AddLinePoint(_currentLine, uv.Value);
        AddLinePoint(_currentLine, uv.Value);
        BrushLayer.Children.Add(_currentLine);
        e.Pointer.Capture(BrushLayer);
        e.Handled = true;
    }

    void OnBrushMoved(object? sender, PointerEventArgs e)
    {
        if (_currentPoints == null || _currentLine == null) return;
        var uv = ToUv(e.GetPosition(BrushLayer));
        if (uv == null) return;
        _currentPoints.Add(uv.Value);
        AddLinePoint(_currentLine, uv.Value);
    }

    void OnBrushReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_currentPoints == null) return;
        e.Pointer.Capture(null);
        _strokes.Add(new BrushStroke(_currentPoints.ToArray(), BrushRadius));
        _currentPoints = null;
        _currentLine = null;
        BrushUndoButton.IsEnabled = BrushClearButton.IsEnabled = true;
        ScheduleRender();
    }

    void UndoStroke()
    {
        if (_strokes.Count == 0) return;
        _strokes.RemoveAt(_strokes.Count - 1);
        BrushUndoButton.IsEnabled = BrushClearButton.IsEnabled = _strokes.Count > 0;
        RedrawStrokes();
        ScheduleRender();
    }

    void ClearStrokes()
    {
        _strokes.Clear();
        BrushUndoButton.IsEnabled = BrushClearButton.IsEnabled = false;
        RedrawStrokes();
        ScheduleRender();
    }

    // ---------- Cập nhật trực tiếp từ GitHub ----------

    async Task CheckUpdateAsync(bool silent)
    {
        if (UpdateService.Platform == null || _updating) return;
        try
        {
            if (!silent) SetStatus("Đang kiểm tra bản mới...");
            var info = await UpdateService.CheckAsync();
            if (info == null)
            {
                if (!silent) SetStatus($"Bạn đang dùng bản mới nhất ({UpdateService.CurrentVersionText}).");
                return;
            }
            _update = info;
            string size = info.Size > 0 ? $" ({info.Size / 1048576.0:F0} MB)" : "";
            UpdateText.Text = $"Có bản mới {info.Tag}{size}. Bạn đang dùng {UpdateService.CurrentVersionText}.";
            UpdateButton.IsEnabled = true;
            UpdateProgress.IsVisible = false;
            UpdatePanel.IsVisible = true;
        }
        catch (Exception ex)
        {
            if (!silent) SetStatus("Không kiểm tra được cập nhật (có mạng không?): " + ex.Message);
        }
    }

    async Task InstallUpdateAsync()
    {
        var info = _update;
        var platform = UpdateService.Platform;
        if (info == null || platform == null || _updating) return;
        if (_busyBatch)
        {
            SetStatus("Đang xử lý hàng loạt, hãy đợi xong rồi cập nhật.");
            return;
        }
        _updating = true;
        _updateCts = new CancellationTokenSource();
        UpdateButton.IsEnabled = false;
        UpdateProgress.Value = 0;
        UpdateProgress.IsVisible = true;
        try
        {
            UpdateText.Text = $"Đang tải {info.Tag}...";
            var file = await UpdateService.DownloadAsync(info, new Progress<double>(p => UpdateProgress.Value = p), _updateCts.Token);
            UpdateText.Text = "Đang cài đặt...";
            UpdateText.Text = await platform.ApplyAsync(file);
        }
        catch (OperationCanceledException)
        {
            UpdatePanel.IsVisible = false;
        }
        catch (Exception ex)
        {
            UpdateText.Text = "Cập nhật không thành công: " + ex.Message + $"\nBạn có thể tải thủ công tại trang Releases: {UpdateService.ReleasesPage}";
        }
        finally
        {
            _updating = false;
            UpdateButton.IsEnabled = true;
            UpdateProgress.IsVisible = false;
        }
    }

    // ---------- Bố cục rộng / hẹp ----------

    void ApplyLayout(bool wide)
    {
        if (wide == _wide) return;
        _wide = wide;
        Work.RowDefinitions.Clear();
        Work.ColumnDefinitions.Clear();
        if (wide)
        {
            Work.ColumnDefinitions.Add(new ColumnDefinition(50, GridUnitType.Pixel));
            Work.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            Work.ColumnDefinitions.Add(new ColumnDefinition(400, GridUnitType.Pixel));
            Place(ToolBoxBar, 0, 0, 1, 1);
            Place(CanvasArea, 0, 1, 1, 1);
            Place(SidePanel, 0, 2, 1, 1);
            ToolBox.Orientation = Avalonia.Layout.Orientation.Vertical;
            SidePanel.Height = double.NaN;
            SidePanel.BorderThickness = new Thickness(1, 0, 0, 0);
            HistPanel.IsVisible = true;
            BrandBox.IsVisible = true;
            SaveButton.IsVisible = true;
            OpenButton.Content = "Mở ảnh";
            ToolHintText.IsVisible = true;
        }
        else
        {
            Work.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            Work.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Work.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            Work.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Place(ToolBoxBar, 0, 0, 1, 1);
            Place(CanvasArea, 1, 0, 1, 1);
            Place(SidePanel, 2, 0, 1, 1);
            ToolBox.Orientation = Avalonia.Layout.Orientation.Horizontal;
            SidePanel.Height = 310;
            SidePanel.BorderThickness = new Thickness(0, 1, 0, 0);
            HistPanel.IsVisible = false;
            BrandBox.IsVisible = false;
            OpenButton.Content = "Mở";
            SaveButton.IsVisible = false;   // điện thoại: dùng menu Tệp > Lưu ảnh để thanh menu đủ chỗ
            ToolHintText.IsVisible = false;
        }
        ApplyShellLayout(wide);
        ClampPan();
        ApplyZoomTransform();
    }

    static void Place(Control c, int row, int col, int rowSpan, int colSpan)
    {
        Grid.SetRow(c, row); Grid.SetColumn(c, col);
        Grid.SetRowSpan(c, rowSpan); Grid.SetColumnSpan(c, colSpan);
    }

    // ---------- Phóng to, thu nhỏ, kéo ảnh ----------

    void SetupZoom()
    {
        ZoomInButton.Click += (_, _) => ZoomAt(HostCenter(), 1.4);
        ZoomOutButton.Click += (_, _) => ZoomAt(HostCenter(), 1 / 1.4);
        ZoomFitButton.Click += (_, _) => ResetZoom();
        Zoom100Button.Click += (_, _) => ZoomToActual();

        ZoomHost.PointerWheelChanged += (_, e) =>
        {
            if (_preview == null) return;
            ZoomAt(e.GetPosition(ZoomHost), Math.Pow(1.18, e.Delta.Y));
            e.Handled = true;
        };
        ZoomHost.DoubleTapped += (_, e) =>
        {
            if (_preview == null || _brushOn) return;
            if (_zoom > 1.05) ResetZoom(); else ZoomAt(e.GetPosition(ZoomHost), 2.5);
        };
        ZoomHost.PointerPressed += (_, e) =>
        {
            if (_preview != null && _tool == Tool.Zoom && !_pinching && e.GetCurrentPoint(ZoomHost).Properties.IsLeftButtonPressed)
            {
                ZoomAt(e.GetPosition(ZoomHost), e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 / 1.8 : 1.8);
                e.Handled = true;
                return;
            }
            if (_preview == null || _zoom <= 1.0001 || _pinching) return;
            var props = e.GetCurrentPoint(ZoomHost).Properties;
            bool pan = props.IsMiddleButtonPressed || props.IsRightButtonPressed || (props.IsLeftButtonPressed && !_brushOn);
            if (!pan) return;
            _panning = true;
            _panPointer = e.Pointer;
            _panStart = e.GetPosition(ZoomHost);
            _panX0 = _panX; _panY0 = _panY;
            e.Pointer.Capture(ZoomHost);
        };
        ZoomHost.PointerMoved += (_, e) =>
        {
            if (!_panning || e.Pointer != _panPointer) return;
            var p = e.GetPosition(ZoomHost);
            _panX = _panX0 + (p.X - _panStart.X);
            _panY = _panY0 + (p.Y - _panStart.Y);
            ClampPan();
            ApplyZoomTransform();
        };
        ZoomHost.PointerReleased += (_, e) =>
        {
            if (!_panning || e.Pointer != _panPointer) return;
            _panning = false;
            _panPointer = null;
            e.Pointer.Capture(null);
        };
        ZoomHost.PointerCaptureLost += (_, _) => { _panning = false; _panPointer = null; };

        ZoomHost.GestureRecognizers.Add(new PinchGestureRecognizer());
        Gestures.AddPinchHandler(ZoomHost, (_, e) =>
        {
            if (_preview == null) return;
            if (!_pinching) { _pinching = true; _panning = false; _pinchStartZoom = _zoom; }
            double target = Math.Clamp(_pinchStartZoom * e.Scale, 1, MaxZoom);
            ZoomAt(e.ScaleOrigin, target / _zoom);
            e.Handled = true;
        });
        Gestures.AddPinchEndedHandler(ZoomHost, (_, _) => _pinching = false);
        ApplyZoomTransform();
    }

    Point HostCenter() => new(ZoomHost.Bounds.Width / 2, ZoomHost.Bounds.Height / 2);

    void ApplyZoomTransform()
    {
        ZoomLayer.RenderTransform = new MatrixTransform(new Matrix(_zoom, 0, 0, _zoom, _panX, _panY));
        ZoomFitButton.Content = $"{(int)Math.Round(_zoom * 100)}%";
        UpdateSplit();
    }

    void ClampPan()
    {
        double w = ZoomHost.Bounds.Width, h = ZoomHost.Bounds.Height;
        _panX = Math.Clamp(_panX, Math.Min(0, w * (1 - _zoom)), 0);
        _panY = Math.Clamp(_panY, Math.Min(0, h * (1 - _zoom)), 0);
    }

    void ZoomAt(Point p, double factor)
    {
        double nz = Math.Clamp(_zoom * factor, 1, MaxZoom);
        if (Math.Abs(nz - _zoom) < 1e-6) return;
        double k = nz / _zoom;
        _panX = p.X - (p.X - _panX) * k;
        _panY = p.Y - (p.Y - _panY) * k;
        _zoom = nz;
        ClampPan();
        ApplyZoomTransform();
        SchedulePreviewResolution();
    }

    void ResetZoom()
    {
        _zoom = 1; _panX = _panY = 0;
        ApplyZoomTransform();
        SchedulePreviewResolution();
    }

    /// <summary>Phóng đến mức 1 điểm ảnh gốc = 1 điểm ảnh màn hình (gần đúng nếu đã cắt ảnh).</summary>
    void ZoomToActual()
    {
        var full = _full;
        if (full == null) return;
        double bw = ZoomHost.Bounds.Width, bh = ZoomHost.Bounds.Height;
        double fit = Math.Min(bw / full.Width, bh / full.Height);
        if (fit <= 0) return;
        ZoomAt(HostCenter(), Math.Clamp(1.0 / fit, 1, MaxZoom) / _zoom);
    }

    /// <summary>Khi phóng to nhiều, dựng lại ảnh xem trước ở độ phân giải cao hơn để nhìn rõ chi tiết.</summary>
    async void SchedulePreviewResolution()
    {
        int ticket = ++_resTicket;
        await Task.Delay(250);
        if (ticket != _resTicket) return;
        UpdatePreviewResolution();
    }

    void UpdatePreviewResolution()
    {
        var full = _full;
        if (full == null) return;
        int want = _zoom > 1.5 ? PreviewSideHi : PreviewSide;
        if (want == _previewSide) return;
        _previewSide = want;
        if (Math.Max(full.Width, full.Height) <= PreviewSide) return;
        _preview = full.Downscale(want);
        var old = _originalBmp;
        _originalBmp = BitmapConverter.ToBitmap(_orig0 != null ? _orig0.Downscale(want) : _preview);
        ShowCurrent();
        old?.Dispose();
        ScheduleRender();
    }

    /// <summary>Đặt mức phóng to (dùng cho kiểm tra tự động).</summary>
    public void SetZoomForTest(double zoom, double centerU = 0.5, double centerV = 0.5)
    {
        ResetZoom();
        ZoomAt(new Point(ZoomHost.Bounds.Width * centerU, ZoomHost.Bounds.Height * centerV), zoom);
        UpdatePreviewResolution();
    }
}
