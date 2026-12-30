using System.Text.Json;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class AgentTests
{
    private static AgentEvent? Claude(string json) => AgentHook.Translate("claude", json, 1000);

    [Fact]
    public async Task The_agent_command_knows_a_pipe_of_its_own_account()
    {
        var name = "WinOrbit.Tests." + Guid.NewGuid().ToString("N");
        using var server = new System.IO.Pipes.NamedPipeServerStream(name, System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Byte,
            System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);
        using var client = new System.IO.Pipes.NamedPipeClientStream(".", name, System.IO.Pipes.PipeDirection.InOut);
        var waiting = server.WaitForConnectionAsync();
        client.Connect(2000);
        await waiting;
        Assert.True(AgentClient.IsMine(client));
    }

    [Fact]
    public void A_prompt_starts_work_and_names_the_session()
    {
        var e = Claude("""{"session_id":"s1","cwd":"C:\\code\\storefront","hook_event_name":"UserPromptSubmit","prompt":"Fix tax rounding at checkout","transcript_path":"x"}""")!;
        Assert.Equal(AgentState.Working, e.State);
        Assert.Equal("s1", e.Session);
        Assert.Equal("Fix tax rounding at checkout", e.Title);
        Assert.Equal("storefront", e.Folder);
        Assert.Equal("claude", e.Agent);
    }

    [Fact]
    public void A_long_prompt_is_cut_to_one_short_line()
    {
        var prompt = string.Join("\\n", Enumerable.Repeat("make the build faster please", 20));
        var e = Claude($$"""{"session_id":"s1","hook_event_name":"UserPromptSubmit","prompt":"{{prompt}}"}""")!;
        Assert.True(e.Title.Length <= AgentEvent.MaxTitle);
        Assert.DoesNotContain('\n', e.Title);
        Assert.EndsWith("…", e.Title);
    }

    [Fact]
    public void Steps_show_the_action_and_only_the_file_name()
    {
        var edit = Claude("""{"session_id":"s1","hook_event_name":"PostToolUse","tool_name":"Edit","tool_input":{"file_path":"C:\\code\\app\\IslandWindow.cs","old_string":"secret"}}""")!;
        Assert.Equal(AgentState.Working, edit.State);
        Assert.Equal("Editing IslandWindow.cs", edit.Text);
        Assert.Equal("", edit.Title);
        var bash = Claude("""{"session_id":"s1","hook_event_name":"PostToolUse","tool_name":"Bash","tool_input":{"command":"rm -rf build"}}""")!;
        Assert.Equal("Running a command", bash.Text);
        var other = Claude("""{"session_id":"s1","hook_event_name":"PostToolUse","tool_name":"mcp__github__create_issue"}""")!;
        Assert.StartsWith("Using ", other.Text);
    }

    [Fact]
    public void Permission_requests_need_you_but_idle_reminders_change_nothing()
    {
        var ask = Claude("""{"session_id":"s1","hook_event_name":"Notification","message":"Claude needs your permission to use Bash","notification_type":"permission_prompt"}""")!;
        Assert.Equal(AgentState.NeedsYou, ask.State);
        Assert.Equal("Claude needs your permission to use Bash", ask.Text);
        Assert.Null(Claude("""{"session_id":"s1","hook_event_name":"Notification","message":"Claude is waiting for your input","notification_type":"idle_prompt"}"""));
        var codex = AgentHook.Translate("codex", """{"session_id":"t","hook_event_name":"PermissionRequest","tool_name":"Bash"}""", 1)!;
        Assert.Equal(AgentState.NeedsYou, codex.State);
        Assert.Equal("Wants to use Bash", codex.Text);
    }

    [Fact]
    public void Stop_is_done_and_session_end_removes_it()
    {
        Assert.Equal(AgentState.Done, Claude("""{"session_id":"s1","hook_event_name":"Stop","last_assistant_message":"long answer"}""")!.State);
        Assert.Equal("Finished", Claude("""{"session_id":"s1","hook_event_name":"Stop","last_assistant_message":"long answer"}""")!.Text);
        Assert.Equal(AgentState.Ended, Claude("""{"session_id":"s1","hook_event_name":"SessionEnd","reason":"prompt_input_exit"}""")!.State);
        Assert.Null(Claude("""{"session_id":"s1","hook_event_name":"SessionStart","source":"startup"}"""));
    }

    [Fact]
    public void Codex_notify_and_other_tools_are_understood()
    {
        var codex = AgentHook.Translate("codex", """{"type":"agent-turn-complete","thread-id":"th1","turn-id":"t9","cwd":"/home/me/api","input-messages":["x"],"last-assistant-message":"y"}""", 5)!;
        Assert.Equal(("th1", AgentState.Done, "api"), (codex.Session, codex.State, codex.Folder));
        var cursor = AgentHook.Translate("cursor", """{"conversation_id":"c1","hook_event_name":"beforeSubmitPrompt","prompt":"Add tests","workspace_roots":["D:/work/shop"]}""", 5)!;
        Assert.Equal(("c1", AgentState.Working, "Add tests", "shop"), (cursor.Session, cursor.State, cursor.Title, cursor.Folder));
        var gemini = AgentHook.Translate("gemini", """{"session_id":"g","hook_event_name":"AfterAgent"}""", 5)!;
        Assert.Equal(AgentState.Done, gemini.State);
    }

    [Fact]
    public void Your_own_tool_can_use_the_plain_format()
    {
        var e = AgentHook.Translate("Build", """{"session":"nightly","state":"needs-you","title":"Nightly build","text":"Sign the installer?"}""", 5)!;
        Assert.Equal(("build", "nightly", AgentState.NeedsYou, "Nightly build", "Sign the installer?"), (e.Agent, e.Session, e.State, e.Title, e.Text));
        Assert.Null(AgentHook.Translate("x", """{"session":"a","state":"exploded"}""", 5));
        Assert.Null(AgentHook.Translate("x", "not json", 5));
        Assert.Null(AgentHook.Translate("x", "[1,2]", 5));
    }

    [Fact]
    public void Pipe_messages_round_trip_and_cards_are_not_mistaken_for_agents()
    {
        var e = new AgentEvent("claude", "s1", AgentState.NeedsYou, "Title", "Allow Bash?", "api", 123);
        Assert.Equal(e, AgentEvent.Parse(e.ToJson(), out var isAgent, out _));
        Assert.True(isAgent);
        Assert.Null(AgentEvent.Parse("""{"title":"Backup done"}""", out isAgent, out _));
        Assert.False(isAgent);
        Assert.Null(AgentEvent.Parse("""{"agent":"claude","state":"done"}""", out isAgent, out var error));
        Assert.True(isAgent);
        Assert.Contains("session", error);
        Assert.Null(AgentEvent.Parse("""{"agent":"claude","session":"a","state":"sleeping"}""", out _, out error));
        Assert.Contains("state", error);
    }

    private static AgentEvent Ev(string session, AgentState state, long at, string title = "", string text = "") => new("claude", session, state, title, text, "app", at);

    [Fact]
    public void The_board_keeps_the_first_title_and_ignores_late_updates()
    {
        var list = new List<AgentSession>();
        var now = new DateTime(2026, 11, 19, 12, 0, 0);
        AgentBoard.Update(list, Ev("s1", AgentState.Working, 10, "First request"), now);
        AgentBoard.Update(list, Ev("s1", AgentState.Working, 20, "Second request", "Editing a.cs"), now);
        Assert.Equal("First request", list[0].Title);
        Assert.Equal("Editing a.cs", list[0].Text);
        AgentBoard.Update(list, Ev("s1", AgentState.Done, 40), now);
        // A step's hook that started earlier but arrived after "done" must not flip it back.
        Assert.Null(AgentBoard.Update(list, Ev("s1", AgentState.Working, 30), now));
        Assert.Equal(AgentState.Done, list[0].State);
        AgentBoard.Update(list, Ev("s1", AgentState.Ended, 50), now);
        Assert.Empty(list);
    }

    [Fact]
    public void Sessions_that_need_you_come_first_and_old_ones_drop_off()
    {
        var list = new List<AgentSession>();
        var now = new DateTime(2026, 11, 19, 12, 0, 0);
        AgentBoard.Update(list, Ev("done", AgentState.Done, 1), now);
        AgentBoard.Update(list, Ev("busy", AgentState.Working, 1), now.AddMinutes(1));
        AgentBoard.Update(list, Ev("ask", AgentState.NeedsYou, 1), now.AddMinutes(2));
        Assert.Equal(new[] { "ask", "busy", "done" }, list.Select(s => s.Session));
        AgentBoard.Update(list, Ev("new", AgentState.Working, 1), now + AgentBoard.Forget + TimeSpan.FromMinutes(1.5));
        // "done" and "busy" were silent for over three hours; "ask" only just under.
        Assert.Equal(new[] { "ask", "new" }, list.Select(s => s.Session));
    }

    [Fact]
    public void The_list_stays_short_but_keeps_sessions_waiting_for_you()
    {
        var list = new List<AgentSession>();
        var now = new DateTime(2026, 11, 19, 12, 0, 0);
        AgentBoard.Update(list, Ev("ask", AgentState.NeedsYou, 1), now);
        for (var i = 0; i < AgentBoard.MaxSessions + 3; i++) AgentBoard.Update(list, Ev("s" + i, AgentState.Done, 1), now.AddSeconds(i + 1));
        Assert.Equal(AgentBoard.MaxSessions, list.Count);
        Assert.Contains(list, s => s.Session == "ask");
        Assert.Contains(list, s => s.Session == "s" + (AgentBoard.MaxSessions + 2));   // the newest is always there
        // A finished one makes room before one that is still working.
        AgentBoard.Update(list, Ev("busy", AgentState.Working, 1), now.AddMinutes(1));
        for (var i = 0; i < 3; i++) AgentBoard.Update(list, Ev("late" + i, AgentState.Done, 1), now.AddMinutes(2 + i));
        Assert.Contains(list, s => s.Session == "busy");
        Assert.Contains(list, s => s.Session == "late2");
    }

    [Fact]
    public void Claude_code_setup_is_valid_json_with_background_hooks()
    {
        var json = AgentSetup.ClaudeCode(@"C:\Users\SOMEON~1\AppData\Local\Programs\WinOrbit\WinOrbit.exe");
        using var doc = JsonDocument.Parse(json);
        var hooks = doc.RootElement.GetProperty("hooks");
        foreach (var name in new[] { "UserPromptSubmit", "PostToolUse", "PermissionRequest", "Notification", "Stop", "SessionEnd" })
        {
            var h = hooks.GetProperty(name)[0].GetProperty("hooks")[0];
            Assert.Equal("command", h.GetProperty("type").GetString());
            Assert.True(h.GetProperty("async").GetBoolean());
            Assert.Equal("powershell", h.GetProperty("shell").GetString());
            // Unquoted: PowerShell, cmd and Git Bash all run it as is.
            Assert.Equal("C:/Users/SOMEON~1/AppData/Local/Programs/WinOrbit/WinOrbit.exe --agent claude", h.GetProperty("command").GetString());
        }
        Assert.Equal(@"notify = ['C:\x\WinOrbit.exe', '--agent', 'codex']", AgentSetup.Codex(@"C:\x\WinOrbit.exe"));
    }

    [Fact]
    public void Agent_updates_get_a_bigger_allowance_than_cards()
    {
        var gate = new RateGate(burst: 12, every: 0.25, totalBurst: 40, totalEvery: 0.1);
        var now = new DateTime(2026, 1, 1);
        Assert.Equal(12, Enumerable.Range(0, 20).Count(_ => gate.Allow("claude/s1", now)));
        Assert.True(gate.Allow("claude/s1", now.AddSeconds(0.3)));
        var cards = new RateGate();
        Assert.Equal((int)RateGate.Burst, Enumerable.Range(0, 20).Count(_ => cards.Allow("pwsh", now)));
    }

    [Fact]
    public void Input_is_complete_once_one_whole_object_has_arrived()
    {
        bool Done(string s) => AgentClient.CompleteJson(System.Text.Encoding.UTF8.GetBytes(s));
        Assert.True(Done("{\"session_id\":\"a\",\"x\":{\"y\":1}}\r\n"));
        Assert.False(Done("{\"session_id\":\"a\",\"x\":{\"y\":1}"));
        Assert.False(Done("{\"prompt\":\"use } here\""));
        Assert.False(Done(""));
    }

    [Fact]
    public void Times_read_naturally()
    {
        Assert.Equal("just now", AgentBoard.Ago(TimeSpan.FromSeconds(20)));
        Assert.Equal("4 min", AgentBoard.Ago(TimeSpan.FromMinutes(4.2)));
        Assert.Equal("2 h", AgentBoard.Ago(TimeSpan.FromMinutes(130)));
        Assert.Equal("Claude Code", AgentBoard.DisplayName("claude"));
        Assert.Equal("Build", AgentBoard.DisplayName("build"));
    }

    [Theory]
    [InlineData("dotnet test tests/App.Tests", "Running the tests")]
    [InlineData("cd app && npm run test -- --watch", "Running the tests")]
    [InlineData("python -m pytest -q", "Running the tests")]
    [InlineData("cargo build --release", "Building")]
    [InlineData("git commit -m \"add test\"", "Running a command")]
    [InlineData("cat latest.txt", "Running a command")]
    [InlineData("", "Running a command")]
    public void A_command_is_told_apart_without_passing_it_on(string command, string text) => Assert.Equal(text, AgentHook.CommandAction(command));

    [Theory]
    [InlineData("Reading notes.md", AgentPhase.Read)]
    [InlineData("Searching", AgentPhase.Read)]
    [InlineData("Editing Island.cs", AgentPhase.Edit)]
    [InlineData("Running the tests", AgentPhase.Test)]
    [InlineData("Building", AgentPhase.Test)]
    [InlineData("Running a command", AgentPhase.None)]
    [InlineData("", AgentPhase.None)]
    public void A_step_belongs_to_a_stage(string text, AgentPhase phase) => Assert.Equal(phase, AgentHook.PhaseOf(text));

    [Fact]
    public void Stages_and_steps_build_up_and_start_over_with_a_new_request()
    {
        var list = new List<AgentSession>();
        var t = new DateTime(2026, 1, 1, 12, 0, 0);
        AgentSession Say(AgentState state, string text, int second) => AgentBoard.Update(list, new AgentEvent("claude", "s", state, "", text, "", second) { Window = second == 1 ? 77 : 0 }, t.AddSeconds(second))!;
        Say(AgentState.Working, "", 1);
        Say(AgentState.Working, "Reading a.cs", 2);
        Say(AgentState.Working, "Reading a.cs", 3);
        var s = Say(AgentState.Working, "Editing a.cs", 4);
        Assert.Equal(["Reading a.cs", "Editing a.cs"], s.Steps);
        Assert.Equal((AgentPhase.Edit, 77L), (s.Phase, s.Window));
        Say(AgentState.Working, "Running a command", 5);
        Assert.Equal(AgentPhase.Edit, s.Phase);   // an unclear step leaves the stage as it was
        Say(AgentState.Done, "Finished", 6);
        Assert.Equal(AgentPhase.Done, s.Phase);
        Assert.Contains(AgentPhase.Read, s.Visited);
        for (var i = 0; i < 20; i++) Say(AgentState.Working, "Editing " + i, 10 + i);
        Assert.Equal(AgentBoard.MaxSteps, s.Steps.Count);
        Say(AgentState.Working, "", 60);
        Assert.Empty(s.Steps); Assert.Empty(s.Visited);
        Assert.Equal(t.AddSeconds(60), s.Started);
    }

    [Fact]
    public void A_session_goes_when_its_window_is_closed()
    {
        var board = new AgentBoard();
        board.Apply(new AgentEvent("claude", "a", AgentState.NeedsYou, "", "", "", 1) { Window = 5 });
        board.Apply(new AgentEvent("claude", "b", AgentState.NeedsYou, "", "", "", 1));
        board.Prune(w => true, p => false);
        Assert.Equal(2, board.Sessions.Count);
        board.Prune(w => false, p => false);
        Assert.Equal("b", Assert.Single(board.Sessions).Session);   // one without a known window is only dropped by age
    }

    [Fact]
    public void A_session_keeps_the_window_it_was_asked_in_and_lives_on_when_its_tab_moves()
    {
        var list = new List<AgentSession>();
        var t = new DateTime(2026, 12, 23, 12, 0, 0);
        AgentSession Say(AgentState state, string text, long window, bool open = true) =>
            AgentBoard.Update(list, new AgentEvent("claude", "a", state, "", text, "", 0) { Window = window }, t, w => open)!;
        Say(AgentState.Working, "", 5);
        Assert.Equal(5, Say(AgentState.Done, "Finished", 6).Window);      // another window of the same terminal is in front
        Assert.Equal(6, Say(AgentState.Working, "", 6).Window);           // asked again from there
        Assert.Equal(7, Say(AgentState.Working, "Editing", 7, open: false).Window);

        var board = new AgentBoard();
        board.Apply(new AgentEvent("claude", "a", AgentState.NeedsYou, "", "", "", 1) { Window = 5 });
        board.Prune(w => false, p => true);
        Assert.Equal(0, Assert.Single(board.Sessions).Window);
    }

    [Fact]
    public void The_window_is_looked_for_above_the_hook_and_never_beyond_the_desktop()
    {
        var all = new Dictionary<uint, (uint, string)> { [9] = (8, "WinOrbit"), [8] = (7, "powershell"), [7] = (6, "claude"), [6] = (2, "WindowsTerminal"), [2] = (1, "explorer"), [1] = (0, "userinit") };
        Assert.Equal([8u, 7u, 6u], AgentWindow.Above(all, 9));
        Assert.Empty(AgentWindow.Above(all, 1234));
        Assert.Equal([4u], AgentWindow.Above(new Dictionary<uint, (uint, string)> { [3] = (4, "a"), [4] = (3, "b") }, 3));   // a reused number that points back
        Assert.True(WinOrbit.Interop.Native.Processes().ContainsKey((uint)Environment.ProcessId));
        Assert.Equal(("Back to terminal", "Back to its window"), (AgentWindow.Label("windowsterminal"), AgentWindow.Label("Code")));
    }

    [Fact]
    public void The_window_travels_with_an_update()
    {
        var e = new AgentEvent("claude", "s", AgentState.Working, "", "", "", 5) { Window = 123456 };
        Assert.Equal(123456, AgentEvent.Parse(e.ToJson(), out _, out _)!.Window);
        Assert.Equal(0, AgentEvent.Parse("{\"agent\":\"a\",\"session\":\"s\",\"state\":\"done\",\"window\":\"x\"}", out _, out _)!.Window);
    }

    [Fact]
    public void How_long_a_request_took_reads_naturally()
    {
        Assert.Equal("in 32 s", AgentBoard.Took(TimeSpan.FromSeconds(32)));
        Assert.Equal("in 1 s", AgentBoard.Took(TimeSpan.Zero));
        Assert.Equal("in 4 min", AgentBoard.Took(TimeSpan.FromMinutes(4)));
    }

    [Fact]
    public void A_hook_overtaken_by_the_end_does_not_bring_the_session_back()
    {
        var list = new List<AgentSession>();
        var ended = new Dictionary<(string Agent, string Session), long>();
        var now = new DateTime(2026, 11, 19, 12, 0, 0);
        AgentSession? Say(AgentState state, long at, string text = "") => AgentBoard.Update(list, Ev("s1", state, at, text: text), now, ended: ended);
        Say(AgentState.Working, 10_000);
        Say(AgentState.Done, 20_000);
        Say(AgentState.Ended, 19_990);   // the end's own hook started a moment before the last one
        Assert.Empty(list);
        Assert.Null(Say(AgentState.Done, 20_000));
        Assert.Null(Say(AgentState.Working, 19_000));   // the request it had already answered
        Assert.Null(Say(AgentState.Working, 20_500, "Editing a.cs"));
        Assert.Empty(list);
        Assert.NotNull(Say(AgentState.Working, 20_600));   // asked for something new
        Say(AgentState.Ended, 30_000);
        Assert.NotNull(Say(AgentState.Working, 33_000, "Compiling"));   // a script that uses its name again
    }

    [Fact]
    public void The_board_remembers_which_sessions_ended()
    {
        var board = new AgentBoard();
        board.Apply(Ev("s1", AgentState.Working, 10_000));
        board.Apply(Ev("s1", AgentState.Ended, 20_000));
        board.Apply(Ev("s1", AgentState.Done, 19_990));
        Assert.Empty(board.Sessions);
    }
}
