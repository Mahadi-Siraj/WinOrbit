using System.IO;
using WinOrbit.Capture;
using Xunit;

namespace WinOrbit.Tests;

public class CaptureReliabilityTests
{
    [Fact]
    public void Signing_out_waits_for_work_that_needs_this_thread_but_not_for_ever() => WpfTest.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var steps = 0;
        async Task Finish() { for (var i = 0; i < 3; i++) { await Task.Delay(10); steps++; } }
        Assert.True(App.WaitOnScreen(Finish(), TimeSpan.FromSeconds(20)));
        Assert.Equal(3, steps);
        Assert.False(App.WaitOnScreen(new TaskCompletionSource().Task, TimeSpan.FromMilliseconds(50)));
    });

    [Fact]
    public async Task Clipboard_retries_transient_contention_and_stops_after_success()
    {
        int tries = 0;
        Assert.True(await CaptureClipboard.CopyAsync(() =>
        {
            if (++tries == 1) throw new System.Runtime.InteropServices.COMException();
        }));
        Assert.Equal(2, tries);
    }

    [Fact]
    public async Task Dismissing_text_capture_during_contention_cancels_the_next_copy()
    {
        int tries = 0;
        Assert.False(await CaptureClipboard.CopyAsync(() =>
        {
            tries++;
            throw new System.Runtime.InteropServices.COMException();
        }, () => tries == 0));
        Assert.Equal(1, tries);
    }

    [Theory]
    [InlineData(true, true, "Screenshot copied and saved")]
    [InlineData(true, false, "Screenshot copied")]
    [InlineData(false, true, "Screenshot saved")]
    [InlineData(false, false, "Screenshot couldn’t be kept")]
    public void Status_reflects_both_outputs(bool copied, bool saved, string title) =>
        Assert.Equal(title, ScreenCapture.PhotoTitle(copied, saved));

    [Fact]
    public void Filename_exhaustion_fails_instead_of_reusing_an_existing_file() =>
        Assert.Throws<IOException>(() => ScreenCapture.Unique("captures", "clip.mp4", _ => true));

    [Fact]
    public async Task Publishing_a_screenshot_never_overwrites_a_file_claimed_in_the_meantime()
    {
        var root = Directory.CreateTempSubdirectory("winorbit-photo-");
        try
        {
            var path = Path.Combine(root.FullName, "test.png");
            await ScreenCapture.SaveNewPhotoAsync(path, [1, 2, 3]);
            await Assert.ThrowsAnyAsync<IOException>(() => ScreenCapture.SaveNewPhotoAsync(path, [4]));
            Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(path));
            Assert.Single(root.GetFiles());
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task Shutdown_waits_for_an_inflight_stop_and_photo_and_rejects_new_starts()
    {
        var jobs = new CaptureJobs();
        var stop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var photo = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int finalChecks = 0, started = 0;
        jobs.Run(() => stop.Task);
        jobs.Run(() => photo.Task);
        var shutdown = jobs.FinishAsync(() => { finalChecks++; return Task.CompletedTask; });
        jobs.Run(() => { started++; return Task.CompletedTask; });
        Assert.False(shutdown.IsCompleted);
        stop.SetResult();
        Assert.False(shutdown.IsCompleted);
        photo.SetResult();
        await shutdown.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, started);
        Assert.Equal(1, finalChecks);
    }

    [Fact]
    public async Task Shutdown_stops_a_recording_that_was_still_starting()
    {
        var jobs = new CaptureJobs();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool active = false, stopped = false;
        jobs.Run(async () => { await start.Task; active = true; });
        var shutdown = jobs.FinishAsync(() => { stopped = active; return Task.CompletedTask; });
        Assert.False(shutdown.IsCompleted);
        start.SetResult();
        await shutdown.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(stopped);
    }
}
