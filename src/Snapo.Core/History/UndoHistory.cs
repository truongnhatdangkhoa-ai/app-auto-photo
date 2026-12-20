namespace Snapo.Core;

/// <summary>
/// Lịch sử chỉnh sửa có tên, hỗ trợ Undo / Redo và nhảy tới một bước bất kỳ. T là một "ảnh chụp" bất biến của mọi thông số.
/// Bước đầu tiên (chỉ số 0) là trạng thái ban đầu, không thể hoàn tác lùi hơn nữa.
/// </summary>
public sealed class UndoHistory<T>
{
    readonly List<(string Label, T State)> _items = new();
    readonly int _capacity;
    int _index = -1;

    public UndoHistory(int capacity = 100)
    {
        if (capacity < 2) throw new ArgumentOutOfRangeException(nameof(capacity));
        _capacity = capacity;
    }

    public int Count => _items.Count;
    public int Index => _index;
    public bool HasState => _index >= 0;
    public T Current => _index >= 0 ? _items[_index].State : throw new InvalidOperationException("Lịch sử đang trống.");
    public bool CanUndo => _index > 0;
    public bool CanRedo => _index >= 0 && _index < _items.Count - 1;
    public IReadOnlyList<string> Labels => _items.Select(i => i.Label).ToArray();

    /// <summary>Xóa hết và đặt trạng thái ban đầu.</summary>
    public void Reset(T initial, string label = "Ảnh gốc")
    {
        _items.Clear();
        _items.Add((label, initial));
        _index = 0;
    }

    /// <summary>Ghi một bước mới. Các bước "làm lại" phía sau (nếu có) bị bỏ. Trạng thái trùng bước hiện tại thì bỏ qua.</summary>
    public bool Push(T state, string label, IEqualityComparer<T>? comparer = null)
    {
        if (_index < 0) { Reset(state, label); return true; }
        if ((comparer ?? EqualityComparer<T>.Default).Equals(_items[_index].State, state)) return false;
        if (_index < _items.Count - 1) _items.RemoveRange(_index + 1, _items.Count - _index - 1);
        _items.Add((label, state));
        if (_items.Count > _capacity) _items.RemoveAt(0);
        _index = _items.Count - 1;
        return true;
    }

    public T Undo()
    {
        if (!CanUndo) throw new InvalidOperationException("Không còn bước để hoàn tác.");
        return _items[--_index].State;
    }

    public T Redo()
    {
        if (!CanRedo) throw new InvalidOperationException("Không còn bước để làm lại.");
        return _items[++_index].State;
    }

    public T JumpTo(int index)
    {
        if (index < 0 || index >= _items.Count) throw new ArgumentOutOfRangeException(nameof(index));
        _index = index;
        return _items[index].State;
    }
}
