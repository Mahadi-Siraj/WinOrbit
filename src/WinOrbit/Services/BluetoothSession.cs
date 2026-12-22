namespace WinOrbit.Services;

// One lifetime for the pair of Windows watchers. A device ID can be reused after removal.
// Match both the entry and its transition so delayed callbacks cannot describe a newer connection.
internal sealed class BluetoothSession : IDisposable
{
    internal sealed class Device(string id, string name, string kind, Guid container, bool connected)
    {
        internal string Id { get; } = id;
        internal string Name { get; } = name;
        internal string Kind { get; } = kind;
        internal Guid Container { get; } = container;
        internal bool Connected = connected;
        internal int Revision;
        internal IDisposable? Link;
    }

    internal readonly record struct Change(Device Device, int Revision, bool Connected);

    private readonly Dictionary<string, Device> _devices = new();
    private bool _classicReady, _lowEnergyReady, _closed;

    internal void Ready(bool lowEnergy)
    {
        lock (_devices)
        {
            if (lowEnergy) _lowEnergyReady = true;
            else _classicReady = true;
        }
    }

    internal bool Add(Device device)
    {
        Device? old;
        lock (_devices)
        {
            if (_closed) return false;
            _devices.Remove(device.Id, out old);
            _devices[device.Id] = device;
        }
        Release(old?.Link);
        return true;
    }

    internal void Remove(string id)
    {
        Device? old;
        lock (_devices) _devices.Remove(id, out old);
        Release(old?.Link);
    }

    internal void Attach(Device device, IDisposable link)
    {
        lock (_devices)
        {
            if (_devices.GetValueOrDefault(device.Id) == device && device.Link is null)
            {
                device.Link = link;
                return;
            }
        }
        Release(link);
    }

    internal Change? Transition(string id, bool connected, Device? sender)
    {
        lock (_devices)
        {
            if (!_devices.TryGetValue(id, out var d) || (sender is not null && sender != d) || d.Connected == connected) return null;
            d.Connected = connected;
            d.Revision++;
            return _classicReady && _lowEnergyReady && !string.IsNullOrWhiteSpace(d.Name)
                ? new Change(d, d.Revision, connected) : null;
        }
    }

    internal bool Current(Change change)
    {
        lock (_devices)
            return _devices.GetValueOrDefault(change.Device.Id) == change.Device && change.Device.Revision == change.Revision;
    }

    public void Dispose()
    {
        Device[] removed;
        lock (_devices)
        {
            _closed = true;
            removed = _devices.Values.ToArray();
            _devices.Clear();
        }
        // A driver may make a final callback during release. Never call it under the dictionary lock.
        foreach (var device in removed) Release(device.Link);
    }

    private static void Release(IDisposable? link)
    {
        try { link?.Dispose(); } catch { } // A device removed by Windows may already be closed.
    }
}
