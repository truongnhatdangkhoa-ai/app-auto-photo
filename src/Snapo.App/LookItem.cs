using System.ComponentModel;
using Avalonia.Media;
using Snapo.Core;

namespace Snapo.App;

/// <summary>Một ô phong cách trong danh sách, có ảnh thu nhỏ xem trước.</summary>
public sealed class LookItem : INotifyPropertyChanged
{
    IImage? _thumb;

    public LookItem(Look look) => Look = look;

    public Look Look { get; }
    public string Name => Look.Name;
    public string Description => Look.Description;

    public IImage? Thumb
    {
        get => _thumb;
        set { _thumb = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumb))); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
