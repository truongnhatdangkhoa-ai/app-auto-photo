using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace Snapo.App;

public enum SheetStop { Collapsed, Half, Full }

/// <summary>
/// Bảng điều khiển kéo lên / xuống trên màn hình hẹp (điện thoại). Có ba nấc: thu gọn (chỉ còn thanh nắm và hàng tab),
/// một nửa, và cao. Màn hình rộng không dùng phần này: bảng nằm cố định bên phải.
/// </summary>
public partial class MainView
{
    const double SheetHalfHeight = 310;      // bằng chiều cao cố định của các bản trước
    const double SheetMinCanvas = 150;       // phần ảnh luôn còn thấy khi kéo bảng lên cao nhất
    const double SheetDragThreshold = 8;     // nhích ít hơn mức này vẫn tính là bấm
    const double SheetFlingSpeed = 500;      // px/giây: vuốt nhanh thì sang nấc kế tiếp theo hướng vuốt

    SheetStop _sheetStop = SheetStop.Half;
    Transitions? _sheetTransitions;
    IPointer? _sheetPointer;
    bool _sheetDragging, _sheetFromHandle;
    double _sheetStartY, _sheetStartHeight, _sheetLastY, _sheetSpeed;
    ulong _sheetLastTime;

    void SetupSheet()
    {
        _sheetTransitions = new Transitions
        {
            new DoubleTransition { Property = Layoutable.HeightProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = new CubicEaseOut() },
        };

        // Nắm được cả thanh nắm lẫn hàng tab. Bắt sự kiện ở pha tunnel vì nút tab tự nhận (Handled) sự kiện bấm.
        foreach (var area in new Control[] { SheetHandle, TabHeader })
        {
            area.AddHandler(PointerPressedEvent, SheetPressed, RoutingStrategies.Tunnel);
            area.AddHandler(PointerMovedEvent, SheetMoved, RoutingStrategies.Tunnel);
            area.AddHandler(PointerReleasedEvent, SheetReleased, RoutingStrategies.Tunnel);
        }
        SheetHandle.PointerCaptureLost += (_, _) => { if (_sheetDragging) SettleSheet(); };

        Work.SizeChanged += (_, _) => PlaceSheet(animate: false);       // xoay máy, bàn phím hiện lên
        TabHeader.SizeChanged += (_, _) => PlaceSheet(animate: false);
        ZoomHost.SizeChanged += (_, e) => KeepViewCenter(e.PreviousSize, e.NewSize);
    }

    double SheetHeightAt(SheetStop stop)
    {
        double tabs = TabHeader.Bounds.Height > 0 ? TabHeader.Bounds.Height : 45;
        double collapsed = SheetHandle.Height + tabs + SidePanel.BorderThickness.Top;
        double space = Work.Bounds.Height - ToolBoxBar.Bounds.Height;
        if (FilmBar.IsVisible) space -= FilmBar.Bounds.Height;
        // Màn hình thấp (cầm ngang) không đủ chỗ cho SheetMinCanvas: chia theo tỉ lệ.
        double full = Math.Max(collapsed, Math.Max(space - SheetMinCanvas, space * 0.6));
        return stop switch
        {
            SheetStop.Collapsed => collapsed,
            SheetStop.Half => Math.Clamp(SheetHalfHeight, collapsed, full),
            _ => full,
        };
    }

    /// <summary>Đặt bảng về đúng chiều cao của nấc hiện tại.</summary>
    void PlaceSheet(bool animate)
    {
        if (_wide || _sheetDragging || Work.Bounds.Height <= 0) return;
        SidePanel.Transitions = animate ? _sheetTransitions : null;
        SidePanel.Height = SheetHeightAt(_sheetStop);
    }

    void SetSheet(SheetStop stop)
    {
        _sheetStop = stop;
        PlaceSheet(animate: true);
    }

    /// <summary>Mở bảng lại khi người dùng chọn một mục mà bảng đang thu gọn.</summary>
    void RevealSheet()
    {
        if (!_wide && _sheetStop == SheetStop.Collapsed) SetSheet(SheetStop.Half);
    }

    /// <summary>Gọi khi đổi giữa bố cục rộng và hẹp.</summary>
    void ApplySheetLayout(bool wide)
    {
        EndSheetGesture();
        SheetHandle.IsVisible = !wide;
        SidePanel.Transitions = null;
        if (wide) SidePanel.Height = double.NaN;
        else
        {
            SidePanel.Height = SheetHalfHeight;   // tạm dùng tới khi Work có kích thước
            PlaceSheet(animate: false);
        }
    }

    void SheetPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_wide || _sheetPointer != null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _sheetPointer = e.Pointer;
        _sheetFromHandle = ReferenceEquals(sender, SheetHandle);
        _sheetStartY = _sheetLastY = e.GetPosition(this).Y;   // đo theo MainView vì bản thân bảng di chuyển khi kéo
        _sheetStartHeight = SidePanel.Bounds.Height;
        _sheetLastTime = e.Timestamp;
        _sheetSpeed = 0;
        if (_sheetFromHandle) e.Pointer.Capture(SheetHandle);
    }

    void SheetMoved(object? sender, PointerEventArgs e)
    {
        if (e.Pointer != _sheetPointer) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { EndSheetGesture(); return; }   // đã nhả ở ngoài
        double y = e.GetPosition(this).Y;
        if (!_sheetDragging)
        {
            if (Math.Abs(y - _sheetStartY) < SheetDragThreshold) return;
            _sheetDragging = true;
            SidePanel.Transitions = null;
            e.Pointer.Capture(SheetHandle);   // nút tab mất quyền giữ nên không bị tính là bấm
        }
        if (e.Timestamp > _sheetLastTime)
        {
            double v = (_sheetLastY - y) * 1000.0 / (e.Timestamp - _sheetLastTime);   // dương = kéo lên
            _sheetSpeed = _sheetSpeed * 0.4 + v * 0.6;
            _sheetLastTime = e.Timestamp;
            _sheetLastY = y;
        }
        SidePanel.Height = Math.Clamp(_sheetStartHeight + _sheetStartY - y, SheetHeightAt(SheetStop.Collapsed), SheetHeightAt(SheetStop.Full));
        e.Handled = true;
    }

    void SheetReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Pointer != _sheetPointer) return;
        if (_sheetDragging)
        {
            if (e.Timestamp > _sheetLastTime + 100) _sheetSpeed = 0;   // dừng tay rồi mới nhả thì không phải vuốt
            SettleSheet();
            e.Pointer.Capture(null);
            e.Handled = true;
        }
        else
        {
            bool tapHandle = _sheetFromHandle;
            EndSheetGesture();
            if (tapHandle)
            {
                e.Pointer.Capture(null);
                SetSheet(_sheetStop == SheetStop.Collapsed ? SheetStop.Half : SheetStop.Collapsed);
            }
        }
    }

    void SettleSheet()
    {
        double h = SidePanel.Height, speed = _sheetSpeed;
        EndSheetGesture();
        var stops = new[] { SheetStop.Collapsed, SheetStop.Half, SheetStop.Full };
        SheetStop target;
        if (speed > SheetFlingSpeed) target = stops.FirstOrDefault(s => SheetHeightAt(s) > h + 1, SheetStop.Full);
        else if (speed < -SheetFlingSpeed) target = stops.LastOrDefault(s => SheetHeightAt(s) < h - 1, SheetStop.Collapsed);
        else target = stops.MinBy(s => Math.Abs(SheetHeightAt(s) - h));
        SetSheet(target);
    }

    void EndSheetGesture()
    {
        _sheetPointer = null;
        _sheetDragging = false;
    }

    /// <summary>Khung ảnh đổi kích thước theo bảng: giữ nguyên chỗ đang xem khi ảnh đã phóng to.</summary>
    void KeepViewCenter(Size before, Size after)
    {
        if (_wide || before.Width <= 0 || before.Height <= 0) return;
        _panX *= after.Width / before.Width;
        _panY *= after.Height / before.Height;
        ClampPan();
        ApplyZoomTransform();
    }

    // ----- dùng cho kiểm tra tự động -----
    public SheetStop SheetStopForTest => _sheetStop;
    public double SheetHeightForTest => SidePanel.Bounds.Height;
    public double CanvasHeightForTest => ZoomHost.Bounds.Height;
    public Point SheetHandleCenterForTest => SheetHandle.TranslatePoint(new Point(SheetHandle.Bounds.Width / 2, SheetHandle.Bounds.Height / 2), this) ?? default;
    public Point TabCenterForTest(int i) => _tabButtons[i].TranslatePoint(new Point(_tabButtons[i].Bounds.Width / 2, _tabButtons[i].Bounds.Height / 2), this) ?? default;
}
