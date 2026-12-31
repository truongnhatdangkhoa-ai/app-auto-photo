using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Snapo.Core;
using Snapo.Imaging;
using Snapo.Services;

namespace Snapo.App;

public enum AppPage { Home, Edit, Ai, Batch, Library, Settings }

/// <summary>Khung ứng dụng: điều hướng 6 trang, tab bên phải, Trước/Sau, nhiều ảnh, xuất ảnh, cài đặt.</summary>
public partial class MainView
{
    AppSettings _settings = new();
    SettingsStore? _settingsStore;
    RecentFiles? _recent;
    bool _syncSettings;
    AppPage _page = AppPage.Edit;
    ToggleButton[] _navButtons = Array.Empty<ToggleButton>();
    ToggleButton[] _tabButtons = Array.Empty<ToggleButton>();
    StackPanel[] _tabs = Array.Empty<StackPanel>();
    int _tab;
    IStorageFolder? _exportFolder;
    string? _lastOpenedUri;

    static readonly int[] ExportSizes = { 0, 4096, 3000, 2048, 1920, 1280, -2, -4 };   // số âm: phóng to bằng AI bấy nhiêu lần

    void SetupShell()
    {
        try
        {
            _settingsStore = new SettingsStore(Path.Combine(AppData.Directory, "settings.json"));
            _settings = _settingsStore.Load();
            if (_settings.ExportMaxSide < 0) _settings.ExportMaxSide = 0;   // phóng to chạy lâu nên chỉ nhớ trong lần mở app này
            _recent = new RecentFiles(Path.Combine(AppData.Directory, "recent"));
        }
        catch { _settings = new AppSettings(); }

        // --- điều hướng trang ---
        _navButtons = new[] { NavHome, NavEdit, NavAi, NavBatch, NavLibrary, NavSettings };
        for (int i = 0; i < _navButtons.Length; i++)
        {
            var page = (AppPage)i;
            _navButtons[i].Click += (_, _) => ShowPage(page);
        }

        // --- tab bên phải ---
        _tabButtons = new[] { TabBtnAdjust, TabBtnAi, TabBtnFx, TabBtnExport };
        _tabs = new[] { TabAdjust, TabAi, TabFx, TabExport };
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            int idx = i;
            _tabButtons[i].Click += (_, _) => ShowTab(idx);
        }

        // --- Trước / Sau ---
        SplitToggle.IsCheckedChanged += (_, _) => UpdateSplit();
        SplitHandle.PointerPressed += (_, e) => { _splitDrag = true; e.Pointer.Capture(SplitHandle); MoveSplit(e); e.Handled = true; };
        SplitHandle.PointerMoved += (_, e) => { if (_splitDrag) { MoveSplit(e); e.Handled = true; } };
        SplitHandle.PointerReleased += (_, e) => { _splitDrag = false; e.Pointer.Capture(null); };
        ZoomHost.SizeChanged += (_, _) => UpdateSplit();

        // --- trang chủ ---
        HomeOpenButton.Click += async (_, _) => { ShowPage(AppPage.Edit); await OpenImageAsync(); };
        HomeFolderButton.Click += async (_, _) => { ShowPage(AppPage.Edit); await OpenFolderAsync(); };
        HomeBatchButton.Click += (_, _) => ShowPage(AppPage.Batch);
        HomeVersionText.Text = "Phiên bản " + UpdateService.CurrentVersion;
        AddRecentHandler(HomeRecentList);
        AddRecentHandler(LibraryList);
        LibraryClearButton.Click += (_, _) => { _recent?.Clear(); RefreshRecent(); };

        // --- AI Studio ---
        AiGoBackground.Click += (_, _) => GoEditor(1, PanelBackground);
        AiGoPeople.Click += (_, _) => GoEditor(1, PanelErase);
        AiGoPortrait.Click += (_, _) => GoEditor(1, PanelPortrait);
        AiGoRestore.Click += (_, _) => GoEditor(1, PanelRestore);

        // --- hàng loạt ---
        BatchPickButton.Click += async (_, _) => await PickBatchFilesAsync();
        BatchFolderButton.Click += async (_, _) => await PickBatchFolderAsync();
        BatchRunButton.Click += async (_, _) => await RunBatchAsync();
        BatchStopButton.Click += (_, _) => _batchCts?.Cancel();

        // --- cài đặt + xuất ảnh ---
        ExportFormatCombo.SelectionChanged += (_, _) => SettingsFromUi(true);
        SetFormatCombo.SelectionChanged += (_, _) => SettingsFromUi(false);
        ExportQualitySlider.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) SettingsFromUi(true); };
        SetQualitySlider.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) SettingsFromUi(false); };
        ExportSizeCombo.SelectionChanged += (_, _) => SettingsFromUi(true);
        KeepMetaCheck.IsCheckedChanged += (_, _) => SettingsFromUi(true);
        SetMetaCheck.IsCheckedChanged += (_, _) => SettingsFromUi(false);
        SetAutoCheck.IsCheckedChanged += (_, _) => SettingsFromUi(false);
        SetUpdateCheck.IsCheckedChanged += (_, _) => SettingsFromUi(false);
        SetResetButton.Click += (_, _) => { _settings = new AppSettings(); _exportFolder = null; SettingsToUi(); SaveSettings(); };
        ExportNowButton.Click += async (_, _) => await SaveAsync();
        ExportFolderButton.Click += async (_, _) => await PickExportFolderAsync();
        ExportFolderClearButton.Click += (_, _) => { _exportFolder = null; _settings.LastSaveFolder = ""; SaveSettings(); UpdateExportFolderText(); };
        SetDataText.Text = "Dữ liệu (mô hình AI, ảnh gần đây, cài đặt) nằm ở: " + AppData.Directory;

        // --- nhiều ảnh ---
        DocList.ItemsSource = _docItems;
        DocList.SelectionChanged += (_, _) => { if (!_docBusy && DocList.SelectedIndex >= 0) _ = SwitchDocAsync(DocList.SelectedIndex); };
        DocAddButton.Click += async (_, _) => { ShowPage(AppPage.Edit); await OpenImageAsync(); };
        DocCloseButton.Click += (_, _) => CloseCurrentDoc();

        AutoEnhanceCheck.IsChecked = _settings.AutoEnhanceByDefault;
        SettingsToUi();
        BuildModelCards();
        RefreshRecent();
        ShowPage(AppPage.Edit);
        ShowTab(0);
        UpdateExportEnabled();
    }

    // =============== Trang ===============

    public void ShowPage(AppPage page)
    {
        _page = page;
        for (int i = 0; i < _navButtons.Length; i++) _navButtons[i].IsChecked = i == (int)page;
        Work.IsVisible = page == AppPage.Edit;
        HomePage.IsVisible = page == AppPage.Home;
        AiPage.IsVisible = page == AppPage.Ai;
        BatchPage.IsVisible = page == AppPage.Batch;
        LibraryPage.IsVisible = page == AppPage.Library;
        SettingsPage.IsVisible = page == AppPage.Settings;
        bool edit = page == AppPage.Edit;
        ZoomGroup.IsVisible = edit && _wide;
        OptionsBar.IsVisible = edit;
        SplitToggle.IsVisible = edit;
        UndoButton.IsVisible = RedoButton.IsVisible = HistoryButton.IsVisible = ResetAllButton.IsVisible = edit;
        if (page == AppPage.Home || page == AppPage.Library) RefreshRecent();
        if (page == AppPage.Ai) BuildModelCards();
        if (page == AppPage.Batch) RefreshBatchPage();
        if (page == AppPage.Settings) SettingsToUi();
    }

    public AppPage CurrentPage => _page;

    void GoEditor(int tab, Expander? panel)
    {
        ShowPage(AppPage.Edit);
        ShowTab(tab);
        if (panel != null) panel.IsExpanded = true;
    }

    // =============== Tab bên phải ===============

    public void ShowTab(int index)
    {
        _tab = Math.Clamp(index, 0, _tabs.Length - 1);
        for (int i = 0; i < _tabs.Length; i++)
        {
            _tabs[i].IsVisible = i == _tab;
            _tabButtons[i].IsChecked = i == _tab;
        }
    }

    public int CurrentTab => _tab;

    /// <summary>Mở một bảng và chuyển sang đúng tab chứa nó.</summary>
    void OpenPanel(Expander p)
    {
        if (_tabs.Length > 0)
        {
            ILogical? n = p;
            while (n != null)
            {
                int i = n is StackPanel sp ? Array.IndexOf(_tabs, sp) : -1;
                if (i >= 0) { ShowTab(i); break; }
                n = n.GetLogicalParent();
            }
        }
        p.IsExpanded = true;
    }

    // =============== Trước / Sau ===============

    bool _splitDrag;
    double _splitFrac = 0.5;   // vị trí thanh chia, tính theo bề ngang khung xem (0..1)

    void MoveSplit(PointerEventArgs e)
    {
        double w = ZoomHost.Bounds.Width;
        if (w <= 0) return;
        _splitFrac = Math.Clamp(e.GetPosition(ZoomHost).X / w, 0.02, 0.98);
        UpdateSplit();
    }

    void UpdateSplit()
    {
        bool on = SplitToggle.IsChecked == true && _originalBmp != null && _preview != null;
        BeforeClip.IsVisible = on;
        SplitHandle.IsVisible = on;
        if (!on) return;
        double w = ZoomHost.Bounds.Width, h = ZoomHost.Bounds.Height;
        if (w <= 0 || h <= 0) return;
        BeforeImage.Source = _originalBmp;
        BeforeImage.Width = w; BeforeImage.Height = h;
        double sx = _splitFrac * w;                       // vị trí thanh trên màn hình
        double lx = Math.Clamp((sx - _panX) / _zoom, 0, w);  // vị trí tương ứng trong lớp đã phóng to
        BeforeClip.Width = lx; BeforeClip.Height = h;
        SplitHandle.Margin = new Thickness(sx - SplitHandle.Width / 2, 0, 0, 0);
    }

    // =============== Cài đặt và xuất ảnh ===============

    void SaveSettings() { try { _settingsStore?.Save(_settings); } catch { } }

    void SettingsToUi()
    {
        _syncSettings = true;
        try
        {
            int fmt = _settings.ExportFormat == "png" ? 1 : 0;
            ExportFormatCombo.SelectedIndex = fmt; SetFormatCombo.SelectedIndex = fmt;
            ExportQualitySlider.Value = SetQualitySlider.Value = _settings.ExportQuality;
            ExportQualityValue.Text = SetQualityValue.Text = _settings.ExportQuality.ToString();
            int si = Array.IndexOf(ExportSizes, _settings.ExportMaxSide);
            ExportSizeCombo.SelectedIndex = si < 0 ? 0 : si;
            KeepMetaCheck.IsChecked = SetMetaCheck.IsChecked = _settings.KeepMetadata;
            SetAutoCheck.IsChecked = _settings.AutoEnhanceByDefault;
            SetUpdateCheck.IsChecked = _settings.CheckUpdateOnStart;
            bool jpg = fmt == 0;
            ExportQualitySlider.IsEnabled = SetQualitySlider.IsEnabled = jpg;
        }
        finally { _syncSettings = false; }
        UpdateExportSizeNote();
        UpdateExportFolderText();
    }

    void SettingsFromUi(bool fromExportTab)
    {
        if (_syncSettings || !_ready && _settingsStore == null) return;
        _syncSettings = true;
        try
        {
            int fmt = fromExportTab ? ExportFormatCombo.SelectedIndex : SetFormatCombo.SelectedIndex;
            _settings.ExportFormat = fmt == 1 ? "png" : "jpg";
            double q = fromExportTab ? ExportQualitySlider.Value : SetQualitySlider.Value;
            _settings.ExportQuality = (int)Math.Clamp(Math.Round(q), 60, 100);
            _settings.KeepMetadata = (fromExportTab ? KeepMetaCheck.IsChecked : SetMetaCheck.IsChecked) == true;
            _settings.ExportMaxSide = ExportSizes[Math.Clamp(ExportSizeCombo.SelectedIndex, 0, ExportSizes.Length - 1)];
            _settings.AutoEnhanceByDefault = SetAutoCheck.IsChecked == true;
            _settings.CheckUpdateOnStart = SetUpdateCheck.IsChecked == true;
            ExportFormatCombo.SelectedIndex = SetFormatCombo.SelectedIndex = fmt;
            ExportQualitySlider.Value = SetQualitySlider.Value = _settings.ExportQuality;
            ExportQualityValue.Text = SetQualityValue.Text = _settings.ExportQuality.ToString();
            KeepMetaCheck.IsChecked = SetMetaCheck.IsChecked = _settings.KeepMetadata;
            ExportQualitySlider.IsEnabled = SetQualitySlider.IsEnabled = fmt == 0;
        }
        finally { _syncSettings = false; }
        UpdateExportSizeNote();
        SaveSettings();
    }

    void UpdateExportSizeNote()
    {
        if (_full == null) { ExportSizeNote.Text = "Mở một ảnh để xem kích thước xuất ra."; return; }
        var o = EnlargeFactor > 1
            ? Restore.EnlargedSize(_full.Width, _full.Height, EnlargeFactor, RestoreService.MaxOutput)
            : ImageExporter.OutputSize(_full.Width, _full.Height, _settings.ExportMaxSide);
        if (EnlargeFactor > 1 && o.Width < _full.Width * EnlargeFactor)
        {
            ExportSizeNote.Text = $"Gốc {_full.Width}×{_full.Height} → xuất {o.Width}×{o.Height} px (đã giới hạn để không hết bộ nhớ)";
            return;
        }
        ExportSizeNote.Text = $"Gốc {_full.Width}×{_full.Height} → xuất {o.Width}×{o.Height} px";
    }

    void UpdateExportEnabled()
    {
        ExportNowButton.IsEnabled = _full != null;
        UpdateExportSizeNote();
    }

    void UpdateExportFolderText()
    {
        ExportFolderText.Text = _exportFolder == null
            ? "Mỗi lần lưu sẽ hỏi nơi lưu."
            : "Lưu thẳng vào: " + (_exportFolder.Path?.LocalPath ?? _exportFolder.Name);
        ExportFolderClearButton.IsEnabled = _exportFolder != null;
    }

    async Task PickExportFolderAsync()
    {
        var sp = Storage;
        if (sp == null) return;
        var r = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Chọn thư mục lưu ảnh", AllowMultiple = false });
        if (r.Count == 0) return;
        _exportFolder = r[0];
        _settings.LastSaveFolder = r[0].Path?.ToString() ?? "";
        SaveSettings();
        UpdateExportFolderText();
    }

    /// <summary>Số lần phóng to khi xuất (1 = không phóng).</summary>
    int EnlargeFactor => _settings.ExportMaxSide < 0 ? -_settings.ExportMaxSide : 1;

    ExportOptions CurrentExport() => new()
    {
        Format = _settings.ExportFormat == "png" ? OutputFormat.Png : OutputFormat.Jpeg,
        Quality = _settings.ExportQuality,
        MaxSide = Math.Max(0, _settings.ExportMaxSide),
        KeepMetadata = _settings.KeepMetadata,
    };

    /// <summary>Tên file chưa có trong thư mục: ten_snapo.jpg, ten_snapo_2.jpg...</summary>
    static async Task<string> UniqueNameAsync(IStorageFolder folder, string baseName, string ext)
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await foreach (var it in folder.GetItemsAsync()) existing.Add(it.Name);
        string name = $"{baseName}.{ext}";
        for (int i = 2; existing.Contains(name); i++) name = $"{baseName}_{i}.{ext}";
        return name;
    }

    // =============== Trang chủ / Thư viện ===============

    void AddRecentHandler(ItemsControl list)
    {
        list.AddHandler(Button.ClickEvent, async (object? _, RoutedEventArgs e) =>
        {
            if (e.Source is not Control c) return;
            var btn = c as Button ?? c.FindAncestorOfType<Button>();
            if (btn?.Tag is not string uri) return;
            await OpenRecentAsync(uri);
        });
    }

    async Task OpenRecentAsync(string uri)
    {
        var sp = Storage;
        if (sp == null) return;
        try
        {
            var file = await sp.TryGetFileFromPathAsync(new Uri(uri));
            if (file == null) { SetStatus("Không tìm thấy ảnh này nữa (đã bị di chuyển hoặc xóa)."); _recent?.Remove(uri); RefreshRecent(); return; }
            ShowPage(AppPage.Edit);
            await LoadFileAsync(file);
        }
        catch (Exception ex) { SetStatus("Không mở được ảnh: " + ex.Message); }
    }

    void RefreshRecent()
    {
        var items = new List<RecentItem>();
        if (_recent != null)
            foreach (var r in _recent.Items)
            {
                IImage? thumb = null;
                try { if (r.ThumbPath != null && File.Exists(r.ThumbPath)) thumb = new Bitmap(r.ThumbPath); } catch { }
                items.Add(new RecentItem(r.Uri, r.Name, thumb, r.OpenedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm")));
            }
        HomeRecentList.ItemsSource = items.Take(12).ToList();
        LibraryList.ItemsSource = items;
        HomeRecentEmpty.IsVisible = items.Count == 0;
        LibraryEmpty.IsVisible = items.Count == 0;
        LibraryClearButton.IsEnabled = items.Count > 0;
    }

    void RememberRecent()
    {
        if (_recent == null || _lastOpenedUri == null || _thumbSource == null) return;
        try
        {
            byte[] jpg = ImageCodec.Encode(_thumbSource.Downscale(160), OutputFormat.Jpeg, 80);
            _recent.Add(_lastOpenedUri, _fileName, jpg);
        }
        catch { /* ảnh gần đây chỉ là tiện ích, lỗi thì bỏ qua */ }
    }

    // =============== AI Studio ===============

    CancellationTokenSource? _modelCts;

    void BuildModelCards()
    {
        ModelCards.Children.Clear();
        var mgr = PersonService.Manager;
        foreach (var m in ModelCatalog.All)
        {
            var info = m;
            var state = mgr.GetState(info);
            var title = new TextBlock { Text = info.DisplayName, FontWeight = FontWeight.SemiBold, FontSize = 15 };
            var desc = new TextBlock { Text = info.Purpose, TextWrapping = TextWrapping.Wrap, Opacity = 0.75, FontSize = 13 };
            var meta = new TextBlock
            {
                Text = $"{info.Bytes / 1048576.0:0.#} MB · giấy phép {info.License} · phiên bản {info.Version}",
                FontSize = 12, Opacity = 0.55,
            };
            var status = new TextBlock
            {
                Text = state switch { ModelState.Installed => "Đã cài, dùng được offline", ModelState.Corrupt => "File bị hỏng, hãy tải lại", _ => "Chưa tải" },
                FontSize = 13, Foreground = state == ModelState.Installed ? new SolidColorBrush(Color.Parse("#2DD4BF")) : Brushes.Orange,
            };
            var bar = new ProgressBar { Minimum = 0, Maximum = 1, IsVisible = false, Height = 6 };
            var get = new Button { Content = state == ModelState.Installed ? "Kiểm tra" : "Tải về", Padding = new Thickness(14, 7), Margin = new Thickness(0, 0, 8, 0) };
            var del = new Button { Content = "Xóa khỏi máy", Padding = new Thickness(14, 7), IsEnabled = state != ModelState.NotInstalled };
            get.Click += async (_, _) =>
            {
                get.IsEnabled = del.IsEnabled = false; bar.IsVisible = true;
                _modelCts?.Cancel(); _modelCts = new CancellationTokenSource();
                try
                {
                    if (mgr.GetState(info) == ModelState.Installed)
                    {
                        status.Text = "Đang kiểm tra toàn vẹn (SHA-256)...";
                        bool ok = await mgr.VerifyAsync(info, _modelCts.Token);
                        status.Text = ok ? "Đã kiểm tra: file nguyên vẹn" : "File bị hỏng, hãy xóa rồi tải lại";
                    }
                    else
                    {
                        status.Text = "Đang tải...";
                        await mgr.EnsureAsync(info, new Progress<double>(p => { bar.Value = p; status.Text = $"Đang tải {(int)(p * 100)}%"; }), _modelCts.Token);
                    }
                }
                catch (OperationCanceledException) { status.Text = "Đã hủy"; }
                catch (Exception ex) { status.Text = "Lỗi: " + ex.Message; }
                finally { bar.IsVisible = false; BuildModelCards(); }
            };
            del.Click += (_, _) =>
            {
                if (info.Id == ModelCatalog.HumanSeg.Id) PersonService.DeleteModel();
                else if (info.Id == ModelCatalog.Silueta.Id) MattingService.DeleteModel();
                else { RestoreService.Release(); mgr.Delete(info); }
                BuildModelCards();
            };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(get); buttons.Children.Add(del);
            var stack = new StackPanel { Spacing = 5 };
            foreach (var c in new Control[] { title, desc, meta, status, bar, buttons }) stack.Children.Add(c);
            ModelCards.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#23272C")), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14), Child = stack,
            });
        }
        ModelTotalText.Text = $"Tổng dung lượng mô hình trên máy: {mgr.InstalledBytes() / 1048576.0:0.#} MB";
    }

    // =============== Hàng loạt (trang riêng) ===============

    void RefreshBatchPage()
    {
        BatchLookText.Text = SelectedLook.Name;
        string fmt = _settings.ExportFormat == "png" ? "PNG" : $"JPEG chất lượng {_settings.ExportQuality}";
        BatchExportText.Text = fmt + (EnlargeFactor > 1 ? $", phóng to {EnlargeFactor} lần bằng AI" : _settings.ExportMaxSide > 0 ? $", cạnh dài tối đa {_settings.ExportMaxSide}px" : ", giữ nguyên kích thước")
            + (_settings.KeepMetadata ? ", giữ thông tin ảnh gốc" : "");
        BatchRunButton.IsEnabled = _batchFiles.Count > 0 && !_busyBatch;
        BatchSummary.Text = _batchFiles.Count == 0 ? "Chưa chọn ảnh nào." : $"Đã chọn {_batchFiles.Count} ảnh.";
    }

    async Task PickBatchFolderAsync()
    {
        await OpenFolderListOnlyAsync();
        RefreshBatchPage();
    }

    async Task PickBatchFilesAsync()
    {
        var sp = Storage;
        if (sp == null) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn các ảnh cần xử lý", AllowMultiple = true, FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
        });
        if (files.Count == 0) return;
        _batchFiles = files.ToList();
        _batchFolder = null;
        _batchOutFolder = null;
        RefreshBatchPage();
    }

    IStorageFolder? _batchOutFolder;

    async Task OpenFolderListOnlyAsync()
    {
        var sp = Storage;
        if (sp == null) return;
        var folders = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Chọn thư mục ảnh", AllowMultiple = false });
        if (folders.Count == 0) return;
        var files = new List<IStorageFile>();
        await foreach (var item in folders[0].GetItemsAsync())
            if (item is IStorageFile f && ImageCodec.IsSupported(f.Name)) files.Add(f);
        files.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        _batchFolder = folders[0];
        _batchOutFolder = null;
        _batchFiles = files;
        if (files.Count == 0) BatchSummary.Text = "Thư mục này không có ảnh (hỗ trợ JPG, PNG, BMP, WebP).";
    }

    // =============== Nhiều ảnh (dải thumbnail) ===============

    sealed class Doc
    {
        public string Name = "";
        public string FileName = "";
        public PixelImage Full = null!, Orig0 = null!;
        public byte[]? SrcFile;
        public EditSnapshot Snapshot = EditSnapshot.Empty;
        public UndoHistory<EditSnapshot> History = new(100);
        public List<BrushStroke> Strokes = new();
        public List<PixelImage> UndoFull = new();
        public string? Uri;
        public IImage? Thumb;
    }

    readonly List<Doc> _docs = new();
    readonly System.Collections.ObjectModel.ObservableCollection<DocItem> _docItems = new();
    int _docIndex = -1;
    bool _docBusy;
    bool _loadingFromSwitch;

    /// <summary>Gọi sau khi LoadImageAsync đặt xong ảnh mới: thêm vào dải ảnh và bắt đầu lịch sử.</summary>
    void RegisterNewDoc(string displayName)
    {
        if (_loadingFromSwitch || _full == null || _orig0 == null) return;
        SaveCurrentDoc();
        var thumbBmp = _thumbSource != null ? BitmapConverter.ToBitmap(_thumbSource.Downscale(120)) : null;
        var d = new Doc { Name = displayName, FileName = _fileName, Full = _full, Orig0 = _orig0, SrcFile = _srcFile, Uri = _lastOpenedUri, Thumb = thumbBmp };
        _docs.Add(d);
        _docItems.Add(new DocItem(displayName, thumbBmp));
        _docIndex = _docs.Count - 1;
        _hist2 = d.History;
        ResetHistoryForNewImage();
        d.Snapshot = _hist2.Current;
        _docBusy = true; try { DocList.SelectedIndex = _docIndex; } finally { _docBusy = false; }
        UpdateDocUi();
        RememberRecent();
        UpdateExportEnabled();
        _lastDraftKey = "";
        RefreshDraftMenu();
    }

    void SaveCurrentDoc()
    {
        if (_docIndex < 0 || _docIndex >= _docs.Count) return;
        var d = _docs[_docIndex];
        d.Full = _full ?? d.Full; d.Orig0 = _orig0 ?? d.Orig0; d.SrcFile = _srcFile;
        d.Snapshot = Capture();
        d.History = _hist2;
        d.Strokes = _strokes.ToList();
        d.UndoFull = _undoFull.ToList();
        d.FileName = _fileName;
    }

    async Task SwitchDocAsync(int index)
    {
        if (index < 0 || index >= _docs.Count || index == _docIndex) return;
        SaveCurrentDoc();
        var d = _docs[index];
        _docIndex = index;
        _loadingFromSwitch = true;
        try
        {
            _hist2 = d.History;
            _restoring = true;
            try
            {
                await LoadImageAsync(d.Full, d.FileName, d.SrcFile);
                _orig0 = d.Orig0;
                _undoFull.Clear(); _undoFull.AddRange(d.UndoFull);
                PersonUndoButton.IsEnabled = _undoFull.Count > 0;
                _strokes.Clear(); _strokes.AddRange(d.Strokes);
                BrushUndoButton.IsEnabled = BrushClearButton.IsEnabled = _strokes.Count > 0;
                RedrawStrokes();
                _lastOpenedUri = d.Uri;
            }
            finally { _restoring = false; }
            ApplySnapshot(d.Snapshot);
            UpdateHistoryUi();
        }
        finally { _loadingFromSwitch = false; }
        UpdateDocUi();
        UpdateExportEnabled();
        RefreshDraftMenu();
    }

    void CloseCurrentDoc()
    {
        if (_docIndex < 0 || _docs.Count == 0) return;
        int closing = _docIndex;
        _docs.RemoveAt(closing);
        _docItems.RemoveAt(closing);
        if (_docs.Count == 0)
        {
            _docIndex = -1;
            _full = _preview = _thumbSource = _orig0 = null;
            _srcFile = null;
            PreviewImage.Source = null;
            BeforeClip.IsVisible = SplitHandle.IsVisible = false;
            EmptyHint.IsVisible = true;
            SaveButton.IsEnabled = MenuSave.IsEnabled = false;
            PersonFindButton.IsEnabled = false;
            ClearPeople();
            _hist2 = new UndoHistory<EditSnapshot>(100);
            UpdateHistoryUi();
            _restoreCts?.Cancel();
            UpdateRestoreUi();
            SetStatus("Đã đóng ảnh. Bấm “Mở ảnh” để chọn ảnh khác.");
            _srcFile = null;
            RefreshDraftMenu();
            UpdateDocUi();
            UpdateExportEnabled();
            return;
        }
        _docIndex = -1;                         // ảnh đã đóng, không lưu trạng thái của nó
        int next = Math.Min(closing, _docs.Count - 1);
        _docBusy = true; try { DocList.SelectedIndex = next; } finally { _docBusy = false; }
        _ = SwitchDocAsync(next);
    }

    void UpdateDocUi()
    {
        DocCloseButton.IsEnabled = _docs.Count > 0;
        FilmBar.IsVisible = _wide ? _docs.Count > 0 : _docs.Count > 1;
    }

    // ----- dùng cho kiểm tra tự động -----
    public int DocCountForTest => _docs.Count;
    public Task SwitchDocForTest(int i) => SwitchDocAsync(i);
    public void CloseDocForTest() => CloseCurrentDoc();
    public void SetSplitForTest(bool on, double frac = 0.5) { _splitFrac = frac; SplitToggle.IsChecked = on; UpdateSplit(); }
    public AppSettings SettingsForTest => _settings;
    public void ShowPageForTest(AppPage p) => ShowPage(p);

    // =============== Bố cục rộng / hẹp của khung ===============

    ScrollViewer? _navScroll;

    void ApplyShellLayout(bool wide)
    {
        if (_navButtons.Length == 0) return;
        if (_navScroll != null) _navScroll.Content = null;
        NavHost.Child = null;
        NavBottom.Child = null;
        if (wide)
        {
            NavHost.Child = NavPill;
            NavBottom.IsVisible = false;
            foreach (var b in _navButtons) { b.Padding = new Thickness(10, 6); b.FontSize = 12; }
            ZoomGroup.IsVisible = _page == AppPage.Edit;
            ResetAllButton.Content = "Đặt lại tất cả";
            SplitToggle.Content = "Trước | Sau";
        }
        else
        {
            _navScroll ??= new ScrollViewer
            {
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            };
            _navScroll.Content = NavPill;
            NavBottom.Child = _navScroll;
            NavBottom.IsVisible = true;
            foreach (var b in _navButtons) { b.Padding = new Thickness(12, 10); b.FontSize = 12; }
            ZoomGroup.IsVisible = false;
            ResetAllButton.Content = "Đặt lại";
            SplitToggle.Content = "Trước|Sau";
        }
        BrandBox.IsVisible = wide && Bounds.Width >= 1260;
        UpdateDocUi();
    }
}
