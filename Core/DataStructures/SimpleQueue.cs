namespace NetMonitor.Core.DataStructures;

/// <summary>Hàng đợi FIFO cài bằng danh sách liên kết đơn. Enqueue/Dequeue/Peek đều O(1).</summary>
public sealed class SimpleQueue<T>
{
    private sealed class Node
    {
        public T Value;
        public Node? Next;
        public Node(T value) => Value = value;
    }

    private Node? _head;
    private Node? _tail;

    public int Count { get; private set; }
    public bool IsEmpty => Count == 0;

    public void Enqueue(T item)
    {
        var node = new Node(item);
        if (_tail is null) _head = _tail = node;
        else { _tail.Next = node; _tail = node; }
        Count++;
    }

    public T Dequeue()
    {
        if (_head is null) throw new InvalidOperationException("Hàng đợi rỗng.");
        var value = _head.Value;
        _head = _head.Next;
        if (_head is null) _tail = null;
        Count--;
        return value;
    }

    public T Peek()
    {
        if (_head is null) throw new InvalidOperationException("Hàng đợi rỗng.");
        return _head.Value;
    }
}