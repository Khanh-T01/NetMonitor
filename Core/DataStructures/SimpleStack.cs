namespace NetMonitor.Core.DataStructures;

/// <summary>Ngăn xếp LIFO cài bằng danh sách liên kết đơn. Push/Pop/Peek đều O(1).</summary>
public sealed class SimpleStack<T>
{
    private sealed class Node
    {
        public T Value;
        public Node? Next;
        public Node(T value, Node? next) { Value = value; Next = next; }
    }

    private Node? _top;

    public int Count { get; private set; }
    public bool IsEmpty => Count == 0;

    public void Push(T item)
    {
        _top = new Node(item, _top);
        Count++;
    }

    public T Pop()
    {
        if (_top is null) throw new InvalidOperationException("Ngăn xếp rỗng.");
        var value = _top.Value;
        _top = _top.Next;
        Count--;
        return value;
    }

    public T Peek()
    {
        if (_top is null) throw new InvalidOperationException("Ngăn xếp rỗng.");
        return _top.Value;
    }
}