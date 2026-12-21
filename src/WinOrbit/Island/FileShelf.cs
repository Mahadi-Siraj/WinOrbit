namespace WinOrbit.Island;

/// <summary>Session-only references shared by the islands. Only an explicit Remove or Clear forgets a path.</summary>
internal sealed class FileShelf
{
    private readonly List<string> _paths = [];
    public IReadOnlyList<string> Paths => _paths;
    public event Action? Changed;

    public int Add(IEnumerable<string> paths)
    {
        var seen = new HashSet<string>(_paths, StringComparer.OrdinalIgnoreCase);
        var added = paths.Where(p => !string.IsNullOrWhiteSpace(p) && seen.Add(p)).ToList();
        if (added.Count > 0)
        {
            _paths.InsertRange(0, added);
            Changed?.Invoke();
        }
        return added.Count;
    }

    public void Remove(string path)
    {
        if (_paths.Remove(path)) Changed?.Invoke();
    }

    public void Clear()
    {
        _paths.Clear();
        Changed?.Invoke();
    }
}
