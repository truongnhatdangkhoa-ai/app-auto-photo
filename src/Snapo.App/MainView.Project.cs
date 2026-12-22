using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Snapo.Core;
using Snapo.Services;

namespace Snapo.App;

/// <summary>Dự án .snapo (cách chỉnh, kết quả xóa người và thay nền; không chứa ảnh gốc) và bản nháp tự lưu.</summary>
public partial class MainView
{
    DraftStore? _drafts;
    DispatcherTimer? _draftTimer;
    byte[]? _hashedSource;
    string _hashValue = "";
    string _lastDraftKey = "";
    bool _draftBusy;
    /// <summary>Miếng vá đã tính cho lần xóa gần nhất, để tự lưu nháp không phải so lại cả ảnh mỗi lần.</summary>
    (WeakReference<PixelImage> Edited, ImagePatch? Patch)? _patchCache;

    static readonly FilePickerFileType ProjectType = new("Dự án Snapo") { Patterns = new[] { "*.snapo" } };

    void SetupProject()
    {
        try
        {
            _drafts = new DraftStore(Path.Combine(AppData.Directory, "drafts"));
            _drafts.Purge(30);
        }
        catch { _drafts = null; }
        MenuSaveProject.Click += async (_, _) => await SaveProjectAsync();
        MenuOpenProject.Click += async (_, _) => await OpenProjectAsync();
        HomeProjectButton.Click += async (_, _) => { ShowPage(AppPage.Edit); await OpenProjectAsync(); };
        MenuRestoreDraft.Click += async (_, _) => await RestoreDraftAsync();
        _draftTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
        _draftTimer.Tick += async (_, _) => await AutoSaveDraftAsync();
        _draftTimer.Start();
    }

    string SourceHash()
    {
        if (_srcFile == null) return "";
        if (!ReferenceEquals(_hashedSource, _srcFile)) { _hashValue = ProjectStore.Sha256Of(_srcFile); _hashedSource = _srcFile; }
        return _hashValue;
    }

    /// <summary>Mục “Ảnh nền của bạn” trong danh sách kiểu nền.</summary>
    const int BackgroundImageMode = 8;

    bool HasRemoval => _full != null && !ReferenceEquals(_full, _orig0);
    bool HasBackground => _matte != null && BgModeCombo.SelectedIndex > 0;

    /// <summary>Gọi từ luồng giao diện: đọc các điều khiển ngay, phần nén nặng chạy ở luồng nền.</summary>
    async Task<ProjectData> BuildProjectAsync()
    {
        var snap = Capture();
        var p = new ProjectData
        {
            AppVersion = UpdateService.CurrentVersion.ToString(),
            SavedUtc = DateTime.UtcNow,
            SourceName = _fileName,
            SourceUri = _docIndex >= 0 && _docIndex < _docs.Count ? _docs[_docIndex].Uri ?? "" : "",
            SourceBytes = _srcFile?.LongLength ?? 0,
            SourceSha256 = SourceHash(),
        };
        foreach (var kv in snap.Values) p.Values[kv.Key] = kv.Value;
        foreach (var st in _strokes)
        {
            var pts = new double[st.Points.Count * 2];
            for (int i = 0; i < st.Points.Count; i++) { pts[2 * i] = st.Points[i].U; pts[2 * i + 1] = st.Points[i].V; }
            p.Strokes.Add(new StrokeData { Radius = st.Radius, Points = pts });
        }
        var original = _orig0;
        var edited = HasRemoval ? _full : null;
        var bg = HasBackground ? CaptureBackground() : null;
        if (edited != null && original != null)
        {
            if (_patchCache is { } cache && cache.Edited.TryGetTarget(out var known) && ReferenceEquals(known, edited)) p.Removal = cache.Patch;
            else
            {
                p.Removal = await Task.Run(() => ImagePatch.Create(original, edited));
                _patchCache = (new WeakReference<PixelImage>(edited), p.Removal);
            }
        }
        if (bg != null)
        {
            bool usesImage = bg.Mode == BackgroundImageMode;
            p.Background = await Task.Run(() => BackgroundData.From(bg.Matte, bg.Mode, bg.Blur, bg.Softness,
                usesImage ? bg.ImageFile : null, usesImage ? bg.ImageName : ""));
        }
        return p;
    }

    /// <summary>
    /// Đưa ảnh đang mở về đúng trạng thái trong dự án. Trả về lời cảnh báo nếu có phần không khôi phục được, null nếu đủ.
    /// </summary>
    async Task<string?> ApplyProjectAsync(ProjectData p)
    {
        var original = _orig0;
        if (original == null) return "Chưa mở ảnh gốc.";
        var missing = new List<string>();
        BusyBar.IsVisible = true;
        PixelImage edited;
        BackgroundState? bg;
        try
        {
            (edited, bg) = await Task.Run(() =>
            {
                var e = original;
                BackgroundState? b = null;
                try { if (p.Removal != null) e = p.Removal.ApplyTo(original); }
                catch (Exception) { missing.Add("kết quả xóa người / vật"); }
                try
                {
                    if (p.Background is { } d)
                    {
                        var image = d.ImageFile != null ? LoadBackgroundImage(new MemoryStream(d.ImageFile), out _) : null;
                        b = new BackgroundState(d.ToMatte(), d.Mode, d.Blur, d.Softness, image, d.ImageFile, d.ImageName);
                    }
                }
                catch (Exception) { missing.Add("phần thay nền"); }
                return (e, b);
            });
        }
        finally { BusyBar.IsVisible = false; }
        if (!ReferenceEquals(original, _orig0) || _full == null) return "Bạn đã chuyển sang ảnh khác nên chưa áp dụng.";

        if (!ReferenceEquals(edited, _full))
        {
            PushRemovalUndo(_full);
            ApplyNewFull(edited);
            _lastWasRemoval = true;
        }
        RestoreBackground(bg);
        _strokes.Clear();
        foreach (var st in p.Strokes)
        {
            var pts = new List<(double, double)>();
            for (int i = 0; i + 1 < st.Points.Length; i += 2) pts.Add((st.Points[i], st.Points[i + 1]));
            if (pts.Count > 0) _strokes.Add(new BrushStroke(pts, st.Radius));
        }
        BrushUndoButton.IsEnabled = BrushClearButton.IsEnabled = _strokes.Count > 0;
        RedrawStrokes();
        ApplySnapshot(new EditSnapshot(p.Values));
        CommitHistory();
        UpdateHistoryUi();
        return missing.Count == 0 ? null : "Không khôi phục được " + string.Join(" và ", missing) + " (ảnh gốc khác lúc lưu hoặc file bị hỏng).";
    }

    async Task SaveProjectAsync()
    {
        var sp = Storage;
        if (sp == null || _full == null) return;
        if (_srcFile == null) { SetStatus("Ảnh này chưa có file gốc để gắn vào dự án."); return; }
        var file = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Lưu dự án",
            SuggestedFileName = _fileName,
            DefaultExtension = "snapo",
            ShowOverwritePrompt = true,
            FileTypeChoices = new[] { ProjectType },
        });
        if (file == null) return;
        try
        {
            var proj = await BuildProjectAsync();
            var data = await Task.Run(() => ProjectStore.Serialize(proj));
            await using var stream = await file.OpenWriteAsync();
            try { stream.SetLength(0); } catch { }
            await stream.WriteAsync(data);
            _drafts?.Delete(proj.SourceSha256);
            if (SourceHash() == proj.SourceSha256) MenuRestoreDraft.IsEnabled = false;
            SetStatus($"Đã lưu dự án: {file.Name} (ảnh gốc không bị đụng tới)");
        }
        catch (Exception ex) { SetStatus("Không lưu được dự án: " + ex.Message); }
    }

    async Task OpenProjectAsync()
    {
        var sp = Storage;
        if (sp == null) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Mở dự án", AllowMultiple = false, FileTypeFilter = new[] { ProjectType } });
        if (files.Count == 0) return;
        try
        {
            byte[] raw;
            await using (var rs = await files[0].OpenReadAsync())
            {
                var ms = new MemoryStream();
                await rs.CopyToAsync(ms);
                raw = ms.ToArray();
            }
            var proj = ProjectStore.Deserialize(raw);

            IStorageFile? src = null;
            if (!string.IsNullOrEmpty(proj.SourceUri))
            {
                try { src = await sp.TryGetFileFromPathAsync(new Uri(proj.SourceUri)); } catch { }
            }
            if (src == null)
            {
                SetStatus($"Không thấy ảnh gốc “{proj.SourceName}”. Hãy chọn lại ảnh gốc của dự án.");
                var pick = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = $"Chọn ảnh gốc của dự án ({proj.SourceName})", AllowMultiple = false, FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
                });
                if (pick.Count == 0) return;
                src = pick[0];
            }
            var previousFile = _srcFile;
            await LoadFileAsync(src);
            if (ReferenceEquals(previousFile, _srcFile)) return;   // không mở được ảnh gốc: giữ nguyên thông báo lỗi, không áp vào ảnh khác
            bool same = SourceHash() == proj.SourceSha256;
            string? warning = await ApplyProjectAsync(proj);
            SetStatus(warning != null ? "Đã mở dự án. " + warning
                           : same ? $"Đã mở dự án “{proj.SourceName}”."
                           : "Đã mở dự án, nhưng ảnh gốc khác với lúc lưu: kết quả có thể không như cũ.");
        }
        catch (ProjectFormatException ex) { SetStatus(ex.Message); }
        catch (Exception ex) { SetStatus("Không mở được dự án: " + ex.Message); }
    }

    /// <summary>Có thay đổi so với lúc mới mở ảnh thì mới đáng lưu nháp.</summary>
    bool HasEdits()
    {
        if (_strokes.Count > 0 || HasRemoval || HasBackground) return true;
        // vừa hoàn tác hết sau khi đã có nháp: ghi lại để nháp không còn giữ kết quả cũ
        if (_lastDraftKey.StartsWith(SourceHash() + "|", StringComparison.Ordinal)) return true;
        return _hist2.HasState && _hist2.Count > 1;
    }

    async Task AutoSaveDraftAsync()
    {
        if (_drafts == null || _draftBusy || _full == null || _srcFile == null || _busyBatch || !HasEdits()) return;
        _draftBusy = true;
        try
        {
            string key = DraftKey();
            if (key == _lastDraftKey) return;
            var source = _srcFile;
            var drafts = _drafts;
            var p = await BuildProjectAsync();
            await Task.Run(() => drafts.Write(p));
            if (!ReferenceEquals(source, _srcFile)) return;   // đã chuyển ảnh trong lúc ghi
            _lastDraftKey = key;
            MenuRestoreDraft.IsEnabled = true;
        }
        catch { /* nháp chỉ là phòng hờ, lỗi thì bỏ qua */ }
        finally { _draftBusy = false; }
    }

    /// <summary>Chuỗi đại diện cho trạng thái hiện tại, để không ghi lại bản nháp khi chưa có gì đổi.</summary>
    string DraftKey()
    {
        static int Id(object? o) => o == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        string background = HasBackground
            ? $"{Id(_matte)},{BgModeCombo.SelectedIndex},{BgBlurSlider.Value},{BgSoftSlider.Value},{Id(_bgImage)}" : "";
        return SourceHash() + "|" + string.Join(";", Capture().Values.Select(k => k.Key + "=" + k.Value))
            + "|" + _strokes.Count + "|" + (HasRemoval ? Id(_full) : 0) + "|" + background;
    }

    void RefreshDraftMenu()
    {
        bool has = _drafts != null && _srcFile != null && _drafts.Exists(SourceHash());
        MenuRestoreDraft.IsEnabled = has;
        MenuSaveProject.IsEnabled = _full != null && _srcFile != null;
        if (has && _full != null) SetStatus("Có bản nháp tự lưu cho ảnh này: Tệp > Khôi phục bản nháp tự lưu.");
    }

    async Task RestoreDraftAsync()
    {
        if (_drafts == null || _full == null || _srcFile == null) return;
        var p = _drafts.Read(SourceHash());
        if (p == null) { SetStatus("Không đọc được bản nháp."); return; }
        string? warning = await ApplyProjectAsync(p);
        SetStatus("Đã khôi phục bản nháp tự lưu lúc " + p.SavedUtc.ToLocalTime().ToString("HH:mm dd/MM") + (warning != null ? ". " + warning : ""));
    }

    // ----- dùng cho kiểm tra tự động -----
    public async Task<byte[]> BuildProjectBytesForTest() => ProjectStore.Serialize(await BuildProjectAsync());
    public Task<string?> ApplyProjectBytesForTest(byte[] b) => ApplyProjectAsync(ProjectStore.Deserialize(b));
    public int StrokeCountForTest => _strokes.Count;
    public Task AutoSaveDraftForTest() => AutoSaveDraftAsync();
    public bool DraftExistsForTest => _drafts != null && _srcFile != null && _drafts.Exists(SourceHash());
    public Task RestoreDraftForTest() => RestoreDraftAsync();
    public void ResetAllForTest() => ResetAllParameters();
}
