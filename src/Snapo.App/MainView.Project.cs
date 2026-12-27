using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Snapo.Core;
using Snapo.Services;

namespace Snapo.App;

/// <summary>Dự án .snapo (lưu cách chỉnh, không lưu ảnh) và bản nháp tự lưu.</summary>
public partial class MainView
{
    DraftStore? _drafts;
    DispatcherTimer? _draftTimer;
    byte[]? _hashedSource;
    string _hashValue = "";
    string _lastDraftKey = "";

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
        MenuRestoreDraft.Click += (_, _) => RestoreDraft();
        _draftTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
        _draftTimer.Tick += (_, _) => AutoSaveDraft();
        _draftTimer.Start();
    }

    string SourceHash()
    {
        if (_srcFile == null) return "";
        if (!ReferenceEquals(_hashedSource, _srcFile)) { _hashValue = ProjectStore.Sha256Of(_srcFile); _hashedSource = _srcFile; }
        return _hashValue;
    }

    ProjectData BuildProject()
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
        return p;
    }

    void ApplyProject(ProjectData p)
    {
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
            var data = ProjectStore.Serialize(await Task.Run(BuildProject));
            await using var stream = await file.OpenWriteAsync();
            try { stream.SetLength(0); } catch { }
            await stream.WriteAsync(data);
            _drafts?.Delete(SourceHash());
            MenuRestoreDraft.IsEnabled = false;
            SetStatus($"Đã lưu dự án: {file.Name} (chỉ lưu cách chỉnh, ảnh gốc không bị đụng tới)");
        }
        catch (Exception ex) { SetStatus("Không lưu được dự án: " + ex.Message); }
    }

    async Task OpenProjectAsync()
    {
        var sp = Storage;
        if (sp == null) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Mở dự án", AllowMultiple = false, FileTypeFilter = new[] { ProjectType } });
        if (files.Count == 0) return;
        await OpenProjectFileAsync(files[0]);
    }

    async Task OpenProjectFileAsync(IStorageFile file)
    {
        var sp = Storage;
        if (sp == null) return;
        try
        {
            byte[] raw;
            await using (var rs = await file.OpenReadAsync())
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
            await LoadFileAsync(src);
            bool same = SourceHash() == proj.SourceSha256;
            ApplyProject(proj);
            SetStatus(same ? $"Đã mở dự án “{proj.SourceName}”."
                           : "Đã mở dự án, nhưng ảnh gốc khác với lúc lưu: kết quả có thể không như cũ.");
        }
        catch (ProjectFormatException ex) { SetStatus(ex.Message); }
        catch (Exception ex) { SetStatus("Không mở được dự án: " + ex.Message); }
    }

    /// <summary>Có thay đổi so với lúc mới mở ảnh thì mới đáng lưu nháp.</summary>
    bool HasEdits()
    {
        if (_strokes.Count > 0) return true;
        return _hist2.HasState && _hist2.Count > 1;
    }

    void AutoSaveDraft()
    {
        if (_drafts == null || _full == null || _srcFile == null || _busyBatch || !HasEdits()) return;
        try
        {
            var p = BuildProject();
            string key = p.SourceSha256 + "|" + string.Join(";", p.Values.OrderBy(k => k.Key).Select(k => k.Key + "=" + k.Value)) + "|" + p.Strokes.Count;
            if (key == _lastDraftKey) return;
            _drafts.Write(p);
            _lastDraftKey = key;
            MenuRestoreDraft.IsEnabled = true;
        }
        catch { /* nháp chỉ là phòng hờ, lỗi thì bỏ qua */ }
    }

    void RefreshDraftMenu()
    {
        bool has = _drafts != null && _srcFile != null && _drafts.Exists(SourceHash());
        MenuRestoreDraft.IsEnabled = has;
        MenuSaveProject.IsEnabled = _full != null && _srcFile != null;
        if (has && _full != null) SetStatus("Có bản nháp tự lưu cho ảnh này: Tệp > Khôi phục bản nháp tự lưu.");
    }

    void RestoreDraft()
    {
        if (_drafts == null || _full == null || _srcFile == null) return;
        var p = _drafts.Read(SourceHash());
        if (p == null) { SetStatus("Không đọc được bản nháp."); return; }
        ApplyProject(p);
        SetStatus("Đã khôi phục bản nháp tự lưu lúc " + p.SavedUtc.ToLocalTime().ToString("HH:mm dd/MM"));
    }

    // ----- dùng cho kiểm tra tự động -----
    public byte[] BuildProjectBytesForTest() => ProjectStore.Serialize(BuildProject());
    public void ApplyProjectBytesForTest(byte[] b) => ApplyProject(ProjectStore.Deserialize(b));
    public int StrokeCountForTest => _strokes.Count;
    public void AutoSaveDraftForTest() => AutoSaveDraft();
    public bool DraftExistsForTest => _drafts != null && _srcFile != null && _drafts.Exists(SourceHash());
    public void RestoreDraftForTest() => RestoreDraft();
    public void ResetAllForTest() => ResetAllParameters();
}
