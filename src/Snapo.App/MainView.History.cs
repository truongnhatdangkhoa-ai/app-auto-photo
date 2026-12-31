using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Snapo.Core;

namespace Snapo.App;

/// <summary>Undo / Redo, lịch sử chỉnh sửa và đặt lại thông số: dựa trên ảnh chụp mọi thanh trượt, ô chọn, ô tích.</summary>
public partial class MainView
{
    static readonly string[] HistoryExcludedPrefixes =
    {
        "Export", "Set", "Bg", "KeepMeta", "Brush", "Tab", "Nav", "Batch", "History", "Doc", "Home", "Ai", "Model", "Library", "Person",
    };

    static readonly Dictionary<string, string> ControlLabels = new()
    {
        ["IntensitySlider"] = "Cường độ phong cách", ["AutoEnhanceCheck"] = "Tự động chuyên nghiệp", ["AutoStrengthSlider"] = "Mức tự động",
        ["AutoCheck"] = "Tự cân bằng", ["ExposureSlider"] = "Phơi sáng", ["ContrastSlider"] = "Tương phản", ["HighlightsSlider"] = "Vùng sáng",
        ["ShadowsSlider"] = "Vùng tối", ["TempSlider"] = "Nhiệt độ màu", ["TintSlider"] = "Sắc xanh / hồng", ["SatSlider"] = "Bão hòa",
        ["VibranceSlider"] = "Màu sinh động", ["ClaritySlider"] = "Độ rõ", ["DenoiseSlider"] = "Giảm nhiễu", ["SharpenSlider"] = "Tăng độ nét",
        ["DehazeSlider"] = "Khử sương mù", ["LocalToneSlider"] = "HDR", ["LowLightSlider"] = "Làm sáng ảnh tối", ["SkinSlider"] = "Làm mịn da", ["BlemishSlider"] = "Xóa mụn",
        ["StudioSlider"] = "Ánh sáng studio", ["StyleStrengthSlider"] = "Mức theo ảnh mẫu", ["SkyCombo"] = "Bầu trời", ["SkyPresetCombo"] = "Kiểu trời",
        ["CropCombo"] = "Cắt ảnh", ["FrameCombo"] = "Khung ảnh", ["StraightenCheck"] = "Căn thẳng", ["SmartCropCheck"] = "Cắt thông minh",
        ["WatermarkText"] = "Chữ đóng dấu", ["WatermarkPosCombo"] = "Vị trí dấu", ["WmSizeSlider"] = "Cỡ dấu", ["WmOpacitySlider"] = "Độ đậm dấu",
    };

    UndoHistory<EditSnapshot> _hist2 = new(100);
    readonly List<Control> _histControls = new();
    EditSnapshot _defaults = EditSnapshot.Empty;
    bool _restoring;
    bool _lastWasRemoval;

    void SetupHistory()
    {
        foreach (var c in this.GetLogicalDescendants().OfType<Control>())
        {
            if (string.IsNullOrEmpty(c.Name) || c.Name.StartsWith("Look") || HistoryExcludedPrefixes.Any(p => c.Name.StartsWith(p, StringComparison.Ordinal))) continue;
            if (c is Slider || c is ComboBox || c is CheckBox || c is TextBox) _histControls.Add(c);
        }
        _defaults = Capture();
        _hist2.Reset(_defaults, "Ban đầu");
        foreach (var c in _histControls.OfType<Slider>())
        {
            var s = c;
            s.DoubleTapped += (_, _) => { s.Value = _defaults.GetDouble(s.Name!, s.Value); };
        }
        UndoButton.Click += (_, _) => UndoAny();
        RedoButton.Click += (_, _) => RedoAny();
        ResetAllButton.Click += (_, _) => ResetAllParameters();
        HistoryList.SelectionChanged += (_, _) =>
        {
            if (_historyListBusy || HistoryList.SelectedIndex < 0) return;
            ApplySnapshot(_hist2.JumpTo(HistoryList.SelectedIndex));
            UpdateHistoryUi();
        };
        UpdateHistoryUi();
    }

    bool _historyListBusy;

    EditSnapshot Capture()
    {
        var d = new Dictionary<string, string>();
        foreach (var c in _histControls)
        {
            switch (c)
            {
                case Slider s: d[s.Name!] = EditSnapshot.Format(s.Value); break;
                case ComboBox cb: d[cb.Name!] = cb.SelectedIndex.ToString(); break;
                case CheckBox ck: d[ck.Name!] = ck.IsChecked == true ? "1" : "0"; break;
                case TextBox tb: d[tb.Name!] = tb.Text ?? ""; break;
            }
        }
        d["look"] = LookList.SelectedIndex.ToString();
        return new EditSnapshot(d);
    }

    void ApplySnapshot(EditSnapshot snap)
    {
        _restoring = true;
        try
        {
            foreach (var c in _histControls)
            {
                var v = snap.Get(c.Name!);
                if (v == null) continue;
                switch (c)
                {
                    case Slider s: s.Value = snap.GetDouble(c.Name!, s.Value); break;
                    case ComboBox cb when int.TryParse(v, out var i): cb.SelectedIndex = i; break;
                    case CheckBox ck: ck.IsChecked = v == "1"; break;
                    case TextBox tb: tb.Text = v; break;
                }
            }
            if (int.TryParse(snap.Get("look"), out var li) && li >= 0 && li < _items.Count) LookList.SelectedIndex = li;
        }
        finally { _restoring = false; }
        ScheduleRender();
    }

    /// <summary>Ghi một bước lịch sử nếu thông số đã khác bước hiện tại. Gọi sau khi người dùng ngừng kéo.</summary>
    void CommitHistory()
    {
        if (_restoring || _full == null) return;
        var snap = Capture();
        var prev = _hist2.Current;
        var changed = prev.Diff(snap);
        if (changed.Count == 0) return;
        string label;
        if (changed.Count == 1 && changed[0] == "look") label = "Phong cách: " + SelectedLook.Name;
        else if (changed.Count == 1) label = ControlLabels.GetValueOrDefault(changed[0], "Chỉnh thông số");
        else label = changed.Count > 3 ? "Nhiều thông số" : string.Join(", ", changed.Select(k => k == "look" ? "Phong cách" : ControlLabels.GetValueOrDefault(k, "thông số")));
        if (_hist2.Push(snap, label)) _lastWasRemoval = false;
        UpdateHistoryUi();
    }

    void UpdateHistoryUi()
    {
        UndoButton.IsEnabled = _full != null && (_hist2.CanUndo || (_lastWasRemoval && _undoFull.Count > 0));
        RedoButton.IsEnabled = _full != null && _hist2.CanRedo;
        _historyListBusy = true;
        try
        {
            HistoryList.ItemsSource = _hist2.Labels.Select((l, i) => $"{i}. {l}").ToList();
            HistoryList.SelectedIndex = _hist2.Index;
        }
        finally { _historyListBusy = false; }
    }

    void UndoAny()
    {
        if (_full == null) return;
        CommitHistory();   // ghi nốt thay đổi đang chờ để không mất
        if (_lastWasRemoval && _undoFull.Count > 0) { UndoRemoval(); _lastWasRemoval = false; UpdateHistoryUi(); return; }
        if (!_hist2.CanUndo) return;
        ApplySnapshot(_hist2.Undo());
        UpdateHistoryUi();
    }

    void RedoAny()
    {
        if (_full == null || !_hist2.CanRedo) return;
        ApplySnapshot(_hist2.Redo());
        UpdateHistoryUi();
    }

    void ResetAllParameters()
    {
        if (_full == null) return;
        ApplySnapshot(_defaults);
        SetStatus("Đã đưa mọi thông số về ban đầu (có thể hoàn tác).");
    }

    /// <summary>Bắt đầu lịch sử mới cho một ảnh (mở ảnh mới).</summary>
    void ResetHistoryForNewImage()
    {
        _hist2.Reset(Capture(), "Mở ảnh");
        _lastWasRemoval = false;
        UpdateHistoryUi();
    }

    // ----- dùng cho kiểm tra tự động -----
    public int HistoryCountForTest => _hist2.Count;
    public bool CanUndoForTest => _hist2.CanUndo;
    public void UndoForTest() => UndoAny();
    public void RedoForTest() => RedoAny();
    public void CommitHistoryForTest() => CommitHistory();
    public double ExposureForTest => ExposureSlider.Value;
}
