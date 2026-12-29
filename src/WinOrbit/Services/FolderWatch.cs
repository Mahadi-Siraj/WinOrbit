using System.IO;
using System.Windows.Threading;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>
/// Watches one folder for as long as it is on, whatever becomes of the folder. A plain watcher goes on without a word inside
/// a folder that was moved to the Recycle Bin, and stops for good when its drive is unplugged. So the folder beside it says when this one goes
/// or is made again, and one that can't be watched now is tried again once a minute.
/// </summary>
internal sealed class FolderWatch(string name, Func<string> where, NotifyFilters filter, Action<FileSystemWatcher> listen, Dispatcher ui, Action<string>? made = null) : IDisposable
{
    private FileSystemWatcher? _inside, _beside;
    private DispatcherTimer? _again;
    private bool _missing;
    internal bool Missing => _missing;

    internal bool On { get; private set; }

    internal void Start()
    {
        if (On) return;
        On = true;
        Open();
    }

    public void Dispose() { On = _missing = false; Close(); }

    private void Close()
    {
        _again?.Stop();
        _inside?.Dispose();
        _beside?.Dispose();
        (_inside, _beside) = (null, null);
    }

    private void Open()
    {
        Close();
        if (!On) return;
        try
        {
            var dir = where().TrimEnd('\\');
            if (Path.GetDirectoryName(dir) is { Length: > 0 } parent && Directory.Exists(parent))
            {
                _beside = new FileSystemWatcher(parent, Path.GetFileName(dir)) { NotifyFilter = NotifyFilters.DirectoryName };
                _beside.Created += Renewed;
                _beside.Deleted += Renewed;
                _beside.Renamed += Renewed;
                _beside.Error += Lost;
                _beside.EnableRaisingEvents = true;
            }
            if (Directory.Exists(dir))
            {
                _inside = new FileSystemWatcher(dir) { NotifyFilter = filter };
                listen(_inside);
                _inside.Error += Lost;
                _inside.EnableRaisingEvents = true;
                if (_missing) { _missing = false; made?.Invoke(dir); }
            }
            else _missing = true;
            if (_inside is null && _beside is null) Later();
        }
        catch (Exception ex) { Log.WarnOnce(name, ex); Later(); }
    }

    private void Renewed(object sender, FileSystemEventArgs e) => ui.BeginInvoke(() => { if (sender == _beside) Open(); });

    private void Lost(object sender, ErrorEventArgs e)
    {
        if (e.GetException() is InternalBufferOverflowException) return;   // very many files at once: it goes on by itself
        ui.BeginInvoke(() =>
        {
            if (sender != _inside && sender != _beside) return;
            Log.WarnOnce(name, e.GetException());
            Close();
            Later();
        });
    }

    private void Later()
    {
        _again ??= new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background, (_, _) => Open(), ui);
        _again.Stop();
        _again.Start();
    }
}
