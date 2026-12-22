using System.Windows.Media.Imaging;

namespace WinOrbit.Launcher;

/// <summary>UI-thread cache of 32-bit shell images. The budget covers decoded pixels, excluding WPF overhead.</summary>
internal sealed class ShellImageCache(int maxEntries, long maxBytes)
{
    private sealed record Entry(string Key, BitmapSource? Image, long Bytes, long LoadedAt);
    private readonly LinkedList<Entry> _usage = new();
    private readonly Dictionary<string, LinkedListNode<Entry>> _index = new();
    internal long PixelBytes { get; private set; }

    internal bool TryGet(string key, long now, out BitmapSource? image)
    {
        image = null;
        if (!_index.TryGetValue(key, out var node)) return false;
        image = node.Value.Image;
        // Explorer may still be preparing a thumbnail for a new file. Retry after a short delay.
        if (image is null && now - node.Value.LoadedAt >= 30_000)
        {
            Remove(node);
            return false;
        }
        _usage.Remove(node);
        _usage.AddFirst(node);
        return true;
    }

    internal void Put(string key, BitmapSource? image, long now)
    {
        if (_index.TryGetValue(key, out var old)) Remove(old);
        long cost = image is null ? 0 : (long)image.PixelWidth * image.PixelHeight * 4;
        if (cost > maxBytes || maxEntries < 1) return;
        while (_usage.Last is { } last && (_index.Count >= maxEntries || PixelBytes + cost > maxBytes))
            Remove(last);
        _index.Add(key, _usage.AddFirst(new Entry(key, image, cost, now)));
        PixelBytes += cost;
    }

    private void Remove(LinkedListNode<Entry> node)
    {
        PixelBytes -= node.Value.Bytes;
        _index.Remove(node.Value.Key);
        _usage.Remove(node);
    }
}
