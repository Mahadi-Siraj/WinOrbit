# Island Wallpaper Tab Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A "Wallpaper" tab on the Dynamic Island that changes the Windows desktop wallpaper: thumbnails from a folder the user picks, Previous, Shuffle and Next, one screen or all, and Undo.

**Architecture:** Windows' documented `IDesktopWallpaper` shell interface does the change (no admin, no network, no NuGet). The decisions (which files count, what comes next, shuffle, where to start) are small `internal static` functions in `Wallpaper/WallpaperPicker.cs`, unit-tested. COM calls go through `Wallpaper/WallpaperControl.cs`, off the UI thread. The tab lives in its own partial, `Island/IslandWindow.Wallpaper.cs`, and loads thumbnails only while it is visible. The existing `WallpaperEngine` already watches for wallpaper changes, so the glass, the palette and "accent from wallpaper" follow on their own.

**Tech Stack:** WPF on .NET 10 (`net10.0-windows10.0.19041.0`), C# 14, xUnit, `[ComImport]` COM interop (existing pattern in `Interop/Native.cs`).

**Spec:** No separate spec. A user asked on 17 Dec 2026 for "a tab to change wallpaper dynamically… the desktop's wallpaper". Scope decisions are recorded under "Product decisions" below.

## Product decisions (recommended defaults; the owner can change them before work starts)

1. **Off by default.** The tab is listed in Settings › Dynamic Island › Tabs but not turned on, and there is no `ModulesVersion` migration, so existing users' islands don't gain a 14th tab uninvited.
2. **Folder:** the user picks one folder. Until they do, the tab offers the folder of the current wallpaper, then `Pictures\Wallpapers`, then `Pictures`.
3. **Version 1 includes:** thumbnails, click to set, Previous, Shuffle, Next, a screen choice (shown only with 2 or more screens), Undo for 10 seconds, and a note when Wallpaper Engine or Lively is drawing the desktop. If a Windows slideshow is running, Previous and Next drive the slideshow instead.
4. **Later, not in this plan:**
   * a time-of-day or per-profile schedule (FEATURES.md line "Wallpaper per profile and per time of day");
   * favourites;
   * controlling Wallpaper Engine or Lively;
   * a "fit" chooser (Windows Settings already has one).

## Global Constraints

- No NuGet packages, no network access, no admin rights, no hooks into other processes (AGENTS.md).
- New P/Invoke goes in `Interop/Native.cs` as `[LibraryImport]`. The COM interface stays `[ComImport]` there, like the existing `IDesktopWallpaper`.
- Decision logic goes in `internal static` functions with unit tests. `dotnet test tests\WinOrbit.Tests` must stay green.
- Settings get safe defaults in `Core/Models.cs`, and old settings files must still load.
- The island must work on all four screen edges, every shape, light and dark, and with Reduced Motion on. No per-frame allocations, and no work while the tab isn't visible.
- Every clickable needs `AutomationProperties.Name` and keyboard focus. Text contrast must be at least 4.5:1.
- Never delete, move or edit the user's image files. Read them only to make thumbnails, which stay in memory.
- Never log file names or paths (private content); log only counts and error types.
- Update USER-GUIDE.md, PRIVACY.md, FEATURES.md and the DEVELOPER-GUIDE island table.

## Review Focus

1. **Huge folder** (5,000 photos or a whole `Pictures` tree). Expect: list only that folder's top level, cap thumbnails at 60, keep the island responsive. Test: `List_caps_and_skips_subfolders` (Task 2).
2. **Broken or odd files** (a 0-byte `.jpg`, a `.png` that is really text, a file deleted after listing). Expect: a blank tile with no crash, and Set reports "couldn't use that picture". Test: `Set_reports_a_missing_file` (Task 1) and the thumbnail loader's try/catch (Task 4, manual check).
3. **Folder gone** (USB drive unplugged, folder renamed). Expect: the tab says "Folder not found" and offers Choose folder. Test: `List_of_a_missing_folder_is_empty` (Task 2).
4. **Live wallpaper or slideshow running.** Expect: the note shows, Previous and Next drive the slideshow, and changing the picture never fails silently. Tests: `Step_mode_follows_the_slideshow` (Task 2); live note checked manually (Task 5).
5. **Rapid clicks** (Next five times quickly). Expect: the last click wins, nothing queues up for seconds, and Undo goes back to the wallpaper from before the burst. Test: `Undo_target_is_the_wallpaper_before_a_burst` (Task 2).

---

### Task 1: Finish the wallpaper interface and add `WallpaperControl`

**Files:**
- Modify: `src/WinOrbit/Interop/Native.cs`: complete `IDesktopWallpaper` in the Windows SDK's vtable order (checked against `ShObjIdl_core.h` 10.0.28000): after `GetPosition` add `SetSlideshow(IntPtr items)`, `GetSlideshow(out IntPtr items)`, `SetSlideshowOptions(uint options, uint tickMs)`, `GetSlideshowOptions(out uint options, out uint tickMs)`, `AdvanceSlideshow(string? monitorId, int direction)`, `GetStatus(out uint state)`, `Enable(bool enable)`. All are `[PreserveSig] int`; strings are `LPWStr`; `Enable` uses `[MarshalAs(UnmanagedType.Bool)]`.
- Create: `src/WinOrbit/Wallpaper/WallpaperControl.cs`
- Modify: `src/WinOrbit/Wallpaper/WallpaperEngine.cs`: `SetWallpaper(string)` calls `WallpaperControl.Set(path, null)` synchronously (keep its fallback), so there is one code path.
- Test: `tests/WinOrbit.Tests/WallpaperPickerTests.cs` (new file, shared with Task 2)

**Interfaces:**
- Produces:
  - `public sealed record WallpaperScreen(string Id, string Label)`
  - `public static class WallpaperControl`, with:
    - `Task<bool> SetAsync(string path, string? screenId)`: false if the file is missing or COM fails; never throws.
    - `Task<string?> CurrentAsync(string? screenId)`: null when the screens differ or none is set.
    - `Task<IReadOnlyList<WallpaperScreen>> ScreensAsync()`: labels "Screen 1", "Screen 2"… in `GetMonitorDevicePathAt` order.
    - `Task<bool> SlideshowRunningAsync()`: `GetStatus` has `DSS_SLIDESHOW` (0x02).
    - `Task<bool> AdvanceAsync(string? screenId, bool forward)`: `DSD_FORWARD` = 0, `DSD_BACKWARD` = 1.
  - `internal static bool Set(string path, string? screenId)`: the synchronous core.
- COM calls run on a short-lived STA thread: `internal static Task<T> OnSta<T>(Func<IDesktopWallpaper, T> call)` creates the `DesktopWallpaperCom` inside that thread and releases it before the thread exits. The UI thread never waits on them.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact]
public void Wallpaper_interface_keeps_the_Windows_vtable_order()
{
    var names = typeof(IDesktopWallpaper).GetMethods().Select(m => m.Name).ToArray();
    Assert.Equal(new[] { "SetWallpaper", "GetWallpaper", "GetMonitorDevicePathAt", "GetMonitorDevicePathCount",
        "GetMonitorRECT", "SetBackgroundColor", "GetBackgroundColor", "SetPosition", "GetPosition", "SetSlideshow",
        "GetSlideshow", "SetSlideshowOptions", "GetSlideshowOptions", "AdvanceSlideshow", "GetStatus", "Enable" }, names);
}

[Fact]
public async Task Set_reports_a_missing_file()
{
    Assert.False(await WallpaperControl.SetAsync(Path.Combine(Path.GetTempPath(), "winorbit-no-such-file.jpg"), null));
}
```

- [ ] **Step 2: Run the tests and check they fail.** Run `dotnet test tests\WinOrbit.Tests --filter WallpaperPickerTests`. Expected: a compile error (`WallpaperControl` doesn't exist yet).
- [ ] **Step 3: Implement it.** Complete the interface and add `WallpaperControl`. `SetAsync` returns false before touching COM when `!File.Exists(path)`. Failures are logged as `Log.WarnOnce("Changing the wallpaper", …)` with the HRESULT only, never the path.
- [ ] **Step 4: Run the tests and check they pass.** Same command. Expected: PASS. Then run the full suite: all green.
- [ ] **Step 5: Commit**, after the owner's OK. Message: "Wallpaper: complete IDesktopWallpaper and add WallpaperControl".

### Task 2: Picker decisions (`WallpaperPicker`)

**Files:**
- Create: `src/WinOrbit/Wallpaper/WallpaperPicker.cs`
- Test: `tests/WinOrbit.Tests/WallpaperPickerTests.cs`

**Interfaces:**
- Produces (all `internal static`, in `WallpaperPicker`):
  - `bool IsImage(string path)`: true for these extensions, case-insensitive: `.jpg .jpeg .jfif .png .bmp .tif .tiff`.
  - `IReadOnlyList<string> List(string folder, int max = 60)`: top level only; skips hidden and system files; sorted by file name using `StringComparer.OrdinalIgnoreCase`; empty if the folder is missing or unreadable; never throws.
  - `string? Step(IReadOnlyList<string> images, string? current, bool forward)`: wraps around. If `current` isn't in the list, forward gives the first image and backward the last; an empty list gives null.
  - `string? Shuffle(IReadOnlyList<string> images, string? current, Random random)`: never returns `current` when there are 2 or more images.
  - `string StartFolder(string? configured, string? currentWallpaper, string pictures)`: first that exists of configured folder, the current wallpaper's folder, `pictures\Wallpapers`, `pictures`.
  - `enum StepMode { Folder, Slideshow }` and `StepMode ModeFor(bool slideshowRunning)`.
  - `sealed class UndoMemory` with `void Changing(string? before)` (records `before` only when no undo is pending) and `string? Take()` (returns the recorded path and clears it), and `void Clear()` (drops it when the 10 s Undo window closes). The tab calls `Clear()` when the 10 s Undo window closes.

- [ ] **Step 1: Write the failing tests.** Use a temp folder made by the test (`Path.Combine(Path.GetTempPath(), "winorbit-wp-" + Guid.NewGuid())`), deleted in `Dispose`.

```csharp
[Theory]
[InlineData("a.JPG", true)] [InlineData("b.png", true)] [InlineData("c.jfif", true)]
[InlineData("d.txt", false)] [InlineData("e.mp4", false)] [InlineData("noext", false)]
public void IsImage_knows_the_formats_Windows_uses(string name, bool expected) =>
    Assert.Equal(expected, WallpaperPicker.IsImage(name));

[Fact] public void List_caps_and_skips_subfolders() { /* 70 .jpg + sub\x.jpg + notes.txt → 60 items, sorted, none from sub */ }
[Fact] public void List_of_a_missing_folder_is_empty() => Assert.Empty(WallpaperPicker.List(@"Z:\no\such\folder"));
[Fact] public void Step_wraps_and_starts_sensibly()
{
    var l = new[] { "a", "b", "c" };
    Assert.Equal("b", WallpaperPicker.Step(l, "a", true));
    Assert.Equal("a", WallpaperPicker.Step(l, "c", true));
    Assert.Equal("c", WallpaperPicker.Step(l, "a", false));
    Assert.Equal("a", WallpaperPicker.Step(l, "zzz", true));
    Assert.Equal("c", WallpaperPicker.Step(l, null, false));
    Assert.Null(WallpaperPicker.Step(Array.Empty<string>(), "a", true));
}
[Fact] public void Shuffle_never_repeats_the_current_picture()
{
    var l = new[] { "a", "b" };
    for (var i = 0; i < 50; i++) Assert.Equal("b", WallpaperPicker.Shuffle(l, "a", new Random(i)));
    Assert.Equal("a", WallpaperPicker.Shuffle(new[] { "a" }, "a", new Random(1)));
}
[Fact] public void StartFolder_prefers_the_choice_then_the_current_wallpaper() { /* existing configured → it; missing configured → current wallpaper's folder; neither → pictures\Wallpapers if it exists, else pictures */ }
[Fact] public void Step_mode_follows_the_slideshow()
{
    Assert.Equal(WallpaperPicker.StepMode.Slideshow, WallpaperPicker.ModeFor(true));
    Assert.Equal(WallpaperPicker.StepMode.Folder, WallpaperPicker.ModeFor(false));
}
[Fact] public void Undo_target_is_the_wallpaper_before_a_burst()
{
    var u = new WallpaperPicker.UndoMemory();
    u.Changing("orig"); u.Changing("one"); u.Changing("two");
    Assert.Equal("orig", u.Take());
    Assert.Null(u.Take());
}
```

- [ ] **Step 2: Run the tests and check they fail.** Run `dotnet test tests\WinOrbit.Tests --filter WallpaperPickerTests`. Expected: a compile error.
- [ ] **Step 3: Implement `WallpaperPicker`.** `List` uses `Directory.EnumerateFiles(folder)`, filters with `IsImage`, and skips files with `FileAttributes.Hidden` or `FileAttributes.System`. Catch `IOException` and `UnauthorizedAccessException` and return an empty list.
- [ ] **Step 4: Run the tests and check they pass**, then the full suite. Expected: all green.
- [ ] **Step 5: Commit**, after the owner's OK. Message: "Wallpaper: picker decisions with tests".

### Task 3: Setting and Settings row

**Files:**
- Modify: `src/WinOrbit/Core/Models.cs`: in `IslandSettings`, add:
  - `public string WallpaperFolder { get; set; } = "";` ("" means pick automatically with `StartFolder`)
  - `public string WallpaperScreen { get; set; } = "all";` ("all" or a `WallpaperScreen.Id`)
- Modify: the Dynamic Island settings page (where the tab list is built). Add a "Wallpaper tab folder" row with **Choose…** (`Microsoft.Win32.OpenFolderDialog`, as in `Widgets.cs:1231`) and **Automatic**. The tab itself appears in the existing tab list via `AllTabs` (Task 4).
- Test: `tests/WinOrbit.Tests/CoreTests.cs`

- [ ] **Step 1: Write the failing test** `Old_settings_without_wallpaper_fields_load_with_defaults`. Deserialize `{"Island":{"Edge":"Top"}}` and assert `WallpaperFolder == ""` and `WallpaperScreen == "all"`.
- [ ] **Step 2: Run it and check it fails** (the properties don't exist yet).
- [ ] **Step 3: Add the properties and the Settings row.** Give the row `AutomationProperties.Name` "Wallpaper tab folder", using the existing `Kit` row helpers.
- [ ] **Step 4: Run the full suite.** Expected: all green, including `SettingsRowNamesTests`.
- [ ] **Step 5: Commit**, after the owner's OK.

### Task 4: The island tab

**Files:**
- Modify: `src/WinOrbit/Island/IslandWindow.xaml`: add `<Grid x:Name="TabWallpaper"/>`.
- Modify: `src/WinOrbit/Island/IslandWindow.xaml.cs`:
  - add `("wallpaper", GlyphWallpaper, "Wallpaper")` to `AllTabs`;
  - handle `case "wallpaper": RenderWallpaper();` in `ShowTab`;
  - call `ReleaseWallpaperThumbs()` when another tab shows or the panel closes;
  - no `ModulesVersion` change (off by default).
- Create: `src/WinOrbit/Island/IslandWindow.Wallpaper.cs`
- Modify: `docs/DEVELOPER-GUIDE.md`: add a row for `IslandWindow.Wallpaper.cs` to the island table.

**Interfaces:**
- Consumes: `WallpaperControl.*` (Task 1), `WallpaperPicker.*` (Task 2), `S.WallpaperFolder` and `S.WallpaperScreen` (Task 3), `Hub.Wallpaper.LiveApp` (existing).
- Produces:
  - `void RenderWallpaper()`;
  - `void ReleaseWallpaperThumbs()`;
  - a `Demo("wallpaper")` case that opens the panel on this tab with three sample tiles drawn in memory (no user files; clicks do nothing in the demo), for screenshots.

**Layout** (star rows and columns, no fixed 460 × 290, per DEVELOPER-GUIDE):
- **Top row:** the current wallpaper's thumbnail and file name (ellipsis). On the right, a screen chooser (`Kit.Segmented` "All · 1 · 2", only when `ScreensAsync().Count > 1`).
- **Middle:** a `ScrollViewer` with a `WrapPanel` of thumbnail buttons (about 96 × 54, the corner radius from the design tokens). The current one gets an accent ring. Each button's `AutomationProperties.Name` is the file name without its extension.
- **Bottom row:**
  - **Previous**, **Shuffle**, **Next** (line icons from `Design/LineIcons.cs`);
  - the folder name with **Choose folder**;
  - **Undo** (shown for 10 s after a change, then `UndoMemory.Clear()`).
- **Note line:**
  - when `Hub.Wallpaper.LiveApp` isn't null: "<app> is drawing your desktop; changes show when it's paused or closed";
  - when the folder is empty or missing: "No pictures here" or "Folder not found", plus Choose folder.

**Behaviour:**
- **Thumbnails:**
  - load on a background task with `BitmapImage { DecodePixelWidth = 192, CacheOption = OnLoad }`, then `Freeze()`;
  - load in batches of 12, and only while the tab is visible;
  - a file that fails to decode keeps a blank tile;
  - `ReleaseWallpaperThumbs()` drops them all and cancels loading.
- **Clicks:**
  - one change at a time; if another click arrives meanwhile, keep only the latest target and run it next;
  - `UndoMemory.Changing(current)` before each change;
  - Previous and Next use `AdvanceAsync` when `ModeFor(SlideshowRunningAsync())` is Slideshow, otherwise `Step`.
- **Reduced Motion:** thumbnails appear without the fade-in, and the selection ring moves without a spring.

- [ ] **Step 1: Write the failing test** `Wallpaper_tab_is_listed_but_off_by_default`. `AllTabs` contains "wallpaper", and a fresh `IslandSettings().Modules` doesn't. Expose a read-only `internal static IReadOnlyList<string> TabIds` if needed.
- [ ] **Step 2: Run it and check it fails.**
- [ ] **Step 3: Build the tab** as described above.
- [ ] **Step 4: Run the full suite and the build.** Run `dotnet build WinOrbit.sln -c Release` (0 warnings) and `dotnet test tests\WinOrbit.Tests` (all green).
- [ ] **Step 5: Commit**, after the owner's OK.

### Task 5: Real-app check, cost and docs

**Files:**
- Modify: `docs/USER-GUIDE.md` (island tabs section), `docs/PRIVACY.md` (row: "Wallpaper tab reads image files in the folder you choose to show thumbnails; kept in memory; only the folder path is saved in settings.json; nothing is sent"), `docs/FEATURES.md` (new ticked line "Wallpaper tab on the island: folder thumbnails, previous/shuffle/next, per screen, undo"), `.github/release-notes.md` only when releasing.

- [ ] **Step 1: Ask the owner before testing on the real desktop.** Changing the wallpaper is visible and system-wide, even from a portable copy. Back up with `tools\user-data.ps1 -Backup`, and record `CurrentAsync` for each screen.
- [ ] **Step 2: Screenshots with `/winorbit-ui-check`.** Turn Live glass off in the test settings and use `winshot.ps1` on 'WinOrbit Island' only; never `--screenshot`. Capture `--demo wallpaper` in dark and light, on the top, bottom, left and right edges, and with Reduced Motion on. Check text contrast, clipping and the 2-screen chooser (if there is no second screen, say it wasn't checked).
- [ ] **Step 3: Real change.** Set two pictures from a test folder of generated images, then Next, Shuffle and Undo. Confirm the desktop changes, and that the glass and accent colour follow within about 1 s. Restore the recorded wallpaper per screen, then `user-data.ps1 -Restore`.
- [ ] **Step 4: Measure with `/winorbit-measure`.** Idle CPU and memory with the tab closed must equal the baseline. With the tab open on 60 pictures, record the extra memory (expect under 10 MB) and confirm it's released when the tab closes.
- [ ] **Step 5: Update the docs and run `/winorbit-verify`.** Leave the newest Release build running. Commit after the owner's OK.

---

## Self-review notes

- **Coverage:** every request item maps to a task:
  - change desktop wallpaper: Tasks 1 and 4;
  - from the island tabs: Task 4;
  - "dynamically" (previous/next/shuffle and slideshow): Tasks 2 and 4.
  - The schedule and live-wallpaper control are deferred on purpose (see Product decisions).
- **Names checked across tasks:** `WallpaperControl.SetAsync`, `CurrentAsync`, `ScreensAsync`, `SlideshowRunningAsync`, `AdvanceAsync`, `WallpaperPicker.Step`, `Shuffle`, `List`, `StartFolder`, `ModeFor`, `UndoMemory`, `IslandSettings.WallpaperFolder`, `WallpaperScreen`.
- **Risk:** the COM vtable order is pinned by a test against the SDK header order. If `IDesktopWallpaper` creation fails on an STA thread in some edge case, the `SystemParametersInfo` fallback still sets an all-screens wallpaper; per-screen choice and the slideshow then show as unavailable.
