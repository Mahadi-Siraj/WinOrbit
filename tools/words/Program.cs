using System.Text; using System.Text.Encodings.Web; using System.Text.Json; using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis; using Microsoft.CodeAnalysis.CSharp; using Microsoft.CodeAnalysis.CSharp.Syntax;

// Collects every text WinOrbit shows, for the translations.  From the repository's folder:
//   dotnet run --project tools/words                writes tests/WinOrbit.Tests/Fixtures/words.json, the list the tests hold each language to
//   dotnet run --project tools/words -- unmarked    lists texts that look like they are shown but don't go through Lang
// A text counts when it stands in Lang.T, Lang.F, Lang.Key or {w:Text}, or is handed to a builder that translates it (Rules.Factories).
Console.OutputEncoding = new UTF8Encoding(false);
var root = Path.Combine("src", "WinOrbit");
if (!Directory.Exists(root)) { Console.Error.WriteLine("Run this from the repository's folder."); return 1; }
var unmarked = args.Contains("unmarked");
var keys = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
var marked = new HashSet<string>();
bool Ours(string f) => !f.Contains(@"\obj\") && !f.Contains(@"\bin\");
void Add(string key, string file) { if (!keys.TryGetValue(key, out var s)) keys[key] = s = []; s.Add(file); }

foreach (var f in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Where(Ours).Order())
{
    var name = Path.GetFileName(f);
    var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(f), new CSharpParseOptions(LanguageVersion.Preview));
    // Whatever stands in Lang.T or Lang.Key is a text, however short, and wherever that stands.
    foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i => i.Expression.ToString() is "Lang.T" or "Lang.Key"))
        foreach (var k in Said(call.ArgumentList.Arguments[0].Expression)) { Add(k, name); marked.Add(k); }
    foreach (var e in Roots(tree.GetRoot()))
    {
        var (action, _) = Rules.Decide(name, e);
        if (action is "KEY" or "DONE") foreach (var k in Keys(e)) Add(k, name);
        if (unmarked && action == "WRAP") Console.WriteLine($"{f}:{e.GetLocation().GetLineSpan().StartLinePosition.Line + 1}  {Keys(e).FirstOrDefault()}");
    }
}
foreach (var f in Directory.EnumerateFiles(root, "*.xaml", SearchOption.AllDirectories).Where(Ours))
    foreach (Match m in Regex.Matches(File.ReadAllText(f), @"\{\w+:Text '((?:[^'\\]|\\.)*)'\}")) Add(m.Groups[1].Value.Replace("\\'", "'"), Path.GetFileName(f));
if (unmarked) return 0;

var words = keys.Where(k => marked.Contains(k.Key) && k.Key.Any(char.IsLetter) || Rules.IsWord(k.Key, k.Value)).Select(k => k.Key).ToList();
File.WriteAllText(Path.Combine("tests", "WinOrbit.Tests", "Fixtures", "words.json"),
    JsonSerializer.Serialize(words, new JsonSerializerOptions { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
Console.WriteLine($"{words.Count} texts, {words.Sum(k => k.Length)} characters");
return 0;

// A text: a literal, an interpolation, or a chain of + with one in it.
static IEnumerable<ExpressionSyntax> Roots(SyntaxNode n)
{
    foreach (var c in n.ChildNodes())
    {
        if (c is AttributeListSyntax) continue;
        if (c is ExpressionSyntax e && IsText(e)) yield return e;
        foreach (var x in Roots(c)) if (!(c is ExpressionSyntax ce && IsText(ce) && IsPart(ce, x))) yield return x;
    }
}
static bool IsPart(ExpressionSyntax chain, ExpressionSyntax x) => chain is BinaryExpressionSyntax && Parts(chain).Any(p => p == x || p is BinaryExpressionSyntax || (x is BinaryExpressionSyntax && x.Span.Contains(p.Span) && chain.Span.Contains(x.Span)));
static bool IsText(ExpressionSyntax e) => e is InterpolatedStringExpressionSyntax || e.IsKind(SyntaxKind.StringLiteralExpression) || (e.IsKind(SyntaxKind.AddExpression) && Parts(e).Any(p => p is InterpolatedStringExpressionSyntax || p.IsKind(SyntaxKind.StringLiteralExpression)));
static List<ExpressionSyntax> Parts(ExpressionSyntax e) => e is BinaryExpressionSyntax b && b.IsKind(SyntaxKind.AddExpression) ? [.. Parts(b.Left), .. Parts(b.Right)] : [e];
static bool AllLiteral(ExpressionSyntax e) => Parts(e).All(p => p.IsKind(SyntaxKind.StringLiteralExpression));

static IEnumerable<string> Said(ExpressionSyntax e) => e switch
{
    ParenthesizedExpressionSyntax p => Said(p.Expression),
    ConditionalExpressionSyntax c => Said(c.WhenTrue).Concat(Said(c.WhenFalse)),
    SwitchExpressionSyntax s => s.Arms.SelectMany(a => Said(a.Expression)),
    _ => IsText(e) && AllLiteral(e) ? Keys(e) : [],
};

static IEnumerable<string> Keys(ExpressionSyntax e)
{
    if (AllLiteral(e)) { yield return string.Concat(Parts(e).Select(p => ((LiteralExpressionSyntax)p).Token.ValueText)); yield break; }
    var all = new List<string>();
    Tree(Pieces(e), 0, v =>
    {
        var sb = new StringBuilder(); var n = 0;
        foreach (var (text, hole, tail) in v) sb.Append(hole is null ? text!.Replace("{", "{{").Replace("}", "}}") : "{" + n++ + tail + "}");
        all.Add(sb.ToString()); return "";
    });
    foreach (var k in all) yield return k;
}

// "{n} task{(n == 1 ? "" : "s")}" is two whole sentences for a translator, not one with a letter in it.
static List<(string? Text, ExpressionSyntax? Hole, string Tail)> Pieces(ExpressionSyntax e)
{
    var pieces = new List<(string? Text, ExpressionSyntax? Hole, string Tail)>();
    foreach (var p in Parts(e))
        if (p is LiteralExpressionSyntax l && l.IsKind(SyntaxKind.StringLiteralExpression)) pieces.Add((l.Token.ValueText, null, ""));
        else if (p is InterpolatedStringExpressionSyntax i)
            foreach (var c in i.Contents)
                if (c is InterpolatedStringTextSyntax t) pieces.Add((t.TextToken.ValueText.Replace("{{", "{").Replace("}}", "}"), null, ""));
                else { var h = (InterpolationSyntax)c; pieces.Add((null, h.Expression, h.AlignmentClause?.ToString() + h.FormatClause?.ToString())); }
        else pieces.Add((null, p, ""));
    return pieces;
}
static string Tree(List<(string? Text, ExpressionSyntax? Hole, string Tail)> pieces, int deep, Func<List<(string? Text, ExpressionSyntax? Hole, string Tail)>, string> leaf)
{
    var ends = deep >= 2 ? -1 : pieces.FindIndex(p => Ending(p.Hole) is not null);
    if (ends < 0) return leaf(pieces);
    var q = Ending(pieces[ends].Hole)!;
    string Arm(bool yes)
    {
        var x = pieces.ToList();   // the same condition may stand twice ("is/are")
        for (var i = 0; i < x.Count; i++) if (Ending(x[i].Hole) is { } c && c.Condition.ToString() == q.Condition.ToString()) x[i] = (((LiteralExpressionSyntax)Peel(yes ? c.WhenTrue : c.WhenFalse)).Token.ValueText, null, "");
        return Tree(x, deep + 1, leaf);
    }
    return $"({q.Condition} ? {Arm(true)} : {Arm(false)})";
}
static ExpressionSyntax Peel(ExpressionSyntax e) { while (e is ParenthesizedExpressionSyntax p) e = p.Expression; return e; }
static ConditionalExpressionSyntax? Ending(ExpressionSyntax? h)
{
    while (h is ParenthesizedExpressionSyntax p) h = p.Expression;
    return h is ConditionalExpressionSyntax c && Short(c.WhenTrue) && Short(c.WhenFalse) ? c : null;
    static bool Short(ExpressionSyntax a) => Peel(a) is LiteralExpressionSyntax l && l.IsKind(SyntaxKind.StringLiteralExpression) && l.Token.ValueText is var t && t.Length <= 12 && Regex.IsMatch(t, "^[A-Za-z' ,]*$");
}

static class Rules
{
    // these translate what they are given, so their plain texts stay as they are
    const string Factories = @"^(Kit\.|Dialogs\.(?!DialogWindow)|(WidgetView\.)?Item#0|Choice#|Act#[12]$|HotkeyRow#|SettingsPage\.HotkeyRow#|Ui\.IconButton#1|Ui\.Button#0|T#[12]$|Palette#[12]$|WidgetLook\.(Caps|Head|SetCaps)|S#|Direct#|Besides#|Counted#|Group#|LookPictures\.|Tiles#)";
    const string SkipMethods = "^(Diagnostics|DiagnosticText|BuildDiagnostics|Describe)$";
    const string WrapWords = @"^(Network\.cs/tuple|(SunWidget|DayBoard|ClipSearch|InformationWidgets|MicMeter|MusicMode|Pieces|RainAlerts|LauncherWindow|IslandWindow\.(Live|Weather)|AgentSessions)\.cs/var local|(DeskCommand|DropTiles|GlanceWidget|CountdownWidget|ControlTiles|IslandWindow\.(Agents|Tabs|Navigation|Notifications)|GlowCommand|LauncherIndex|DesktopWidgets|Markup|MarkupWindow|MainWindow\.xaml|QuickControls|SceneWave|TabPicker)\.cs/tuple|(AgentSessions|SystemServices|ClipboardHistory|WordsWidget|PageKit|IslandWindow\.Weather|LyricStage)\.cs/=>|(MusicLook|Tour)\.cs/new\(\)#1|KeyboardLanguage\.cs/= Ident|WordsWidget\.cs/var field|IslandWindow\.Call\.cs/collection|CaptureOverlay\.cs/collection|Profiles\.cs/= \{Name\}|IslandWindow\.(Glance)\.cs/tuple|MasterPage\.cs/=>)$";
    const string Technical = @"^((App\.Current)?\.?ShowSetting#1|T#1|Palette#1|= \{(GroupName|SharedSizeGroup|Key|Material|Shape|Rim|Feel|Thickness)\}|= \{Keywords\}|= \{Filter\}|Ui\.Grid|ReadInt|Settings#|Str#|Damp|\.OpenUri|IslandWindow\.OpenUri|IslandTuning\.(Get|Time)|LookDesk|Shell#|(shell)?\.NameSpace|\.Demo|\.IndexOfAny|backups\.|list\.Add|Palette#0|T#0|One#|new StringContent|new Extra#3|DesktopSets\.Capture|Log\.|\.(Warn|WarnOnce|Error|Info|FirstTime)#|new [\w.]*(Exception|Guid|Uri|FontFamily|Regex|Setter|Binding|FrameworkElementFactory|FileSystemWatcher|HwndSourceParameters|ProcessStartInfo|MonitorInfo|PropertyMetadata|EventWaitHandle|Mutex)#|Regex|Path\.|File\.|Directory\.|string\.|String\.|Native\.|Process\.|Environment\.|DependencyProperty|Type\.|Clipboard|DeviceInformation|Registry|XamlReader|Tweaks\.|Write#|Restart#|Capture#|Succeeded#|Cleanup#|Record#|Held#|Rest\.|On#|Of#|Find#0|Pick#|Act#[03]|Act#keywords|Bang#|Read#|Number#|Send#|LatestAsync#|N#|Numbers#|Anim#|Demo|OnReach#|OnBluetooth|SearchFeedback\.Announce#1|Get|Set(Int|Value)#|Run#|Exec|Query|Fill#|Pane#|Chip#[01]$|Load#|Info#0|mods\.|parts\.Add#0$|AppInfo\.|Hash|_recent|_net\.|Bounce|ev\.|r\.|small\.|b\.|k\.|d\.SetValue|MadeCover|AppContext|Instance\.Opt#0|widget\.|.*(SetResourceReference|FindResource|TryFindResource|FindName|GetTemplateChild|ToString|Contains|ContainsKey|StartsWith|EndsWith|IndexOf|LastIndexOf|Replace|Split|Equals|Trim|TrimStart|TrimEnd|TryGetProperty|GetProperty|TryGetValue|GetValue|OpenSubKey|CreateSubKey|DeleteValue|SetValue|GetQuery|Join|Append|Create|AddTray|Follow|SendAiAsync|GetStringAsync|ThroughWindowsAsync|ParseExact|TryParseExact|Register\w*|TryAddWithoutValidation|ExtendedProperty|Remove|Open|Start|SetData|GetData|Info|SwitchTo|Is\w*)#)";
    const string SkipFiles = "^(PlainWords|WorldTime|ColourName|OwnWords|SceneStage|Stars|GlowWave|DeparturesStage|AppInfo|BenchReport|PipeServer|Json|MadeCover|OrbitType|ClassicMediaPlayer|MoonMath|RenderGuard|SamplePlayer)\\.cs$";

    // Handed to the same builders, but names, ids and formats: the same in every language.
    static readonly HashSet<string> Names = [.. "Google Bing DuckDuckGo OpenAI Hyper Tabby Opus Sonnet Haiku Fable Spotify Brave Chrome Edge Firefox Windhawk Virgil Horace Socrates Inter Aptos Selawik Lively TaskbarAl Codex Cursor Copilot GitHub Instagram TranslucentTB".Split(' '),
        "{0} is {1}", "Lively.PlayerWebView2", "Claude Code", "Gemini CLI", "NVIDIA NVML"];
    static readonly HashSet<string> SmallWords = [.. "day days item items left right top below none off own above event events sooner later on starting pinned muted now simple minimal advanced roomy snug keyboard mph snow rain".Split(' ')];
    static readonly HashSet<string> TechnicalFiles = ["Native.cs", "DeviceEvents.cs", "PowerEvents.cs"];
    const string Ids = @"\|\*\.|^[0-9A-Fa-f]{8}-|^\.\w|^System\.|^act:|^claude-|&\w+=|^\w+=|^(Ctrl|Alt|Win|Shift)\+\S+$|^[a-z]\S*\\$|^W\.|^yyyy|/releases|^FF\{|^file(s)? $|^WinOrbit( \{0\}|/AI.*)?$|^[A-Z][a-z]+([A-Z][a-z]+)+(\d*)$|^[a-z0-9.\-]+\d*$|^\{\d+[^}]*\}[^a-zA-Z]*$|^tickets\.pdf$|^error: |^Authorization$";

    // (the languages call themselves by their own names)
    internal static bool IsWord(string text, IReadOnlySet<string> files) =>
        (SmallWords.Contains(text) || !Regex.IsMatch(text, Ids)) && !Names.Contains(text) && Regex.IsMatch(Regex.Replace(text, @"\{[^}]*\}", ""), "[A-Za-z]{2}") && !files.All(TechnicalFiles.Contains) && (text == "Same as Windows" || !files.All(f => f == "Lang.cs"));

    internal static (string Action, string Sink) Decide(string file, ExpressionSyntax e, ExpressionSyntax? inside = null)
    {
        var sink = Sink(e, inside);
        var text = Plain(e);
        if (e.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault(i => i.Expression.ToString() is "Lang.T" or "Lang.F" or "Lang.Key") is { } done && done.ArgumentList.Span.Contains(e.Span)) return ("DONE", sink);
        if (!Regex.IsMatch(text, "[A-Za-z]{2}")) return ("NONE", sink);
        if (Regex.IsMatch(sink, "^(pattern|attr|compare|const|param|index)$") || Regex.IsMatch(sink, Technical)) return ("SKIP", sink);
        if (Regex.IsMatch(text, @"Segoe|^(Georgia|Bahnschrift|Cascadia|Sitka|Impact)|Standard Time|^shell:|^https?://\S*$|\(\?[:<!]|\\[bdsw]|\.(zip|png|mp4|exe|lnk|jpg|json|lrc)$|^ms-|^#[0-9A-Fa-f]{6}|^--|^PART_|^taskmgr")) return ("SKIP", sink);
        var words = Regex.Matches(text, "[A-Za-z]{2,}").Count;
        if (words < 4 && Regex.IsMatch(text, @"^(T|F|G|Text|Button|Kit|S|M)\.[A-Z]|^\W*[a-z]+$|\\[A-Za-z]|\*\.\w|^[a-zA-Z]+:[a-z]*$|^\W*(px|ms|MB|GB|KB|KB/s|MB/s|CPU|GPU|RAM|UTC|HH|mm|ss)\W*$|^[dMyHhmst :,.'·/]+$|^[a-z]+[_-][a-z_-]+$|^[a-z]+[A-Z]\w*$")) return (AsWord(text, sink, e) ? "WRAP" : "SKIP", sink);
        if (Regex.IsMatch(file, "^PlanCommand|^RightNow") && Regex.IsMatch(sink, "^(tuple|new|collection|= .Ident)")) return ("SKIP", sink);
        if (file == "PrayerTimes.cs" && Regex.IsMatch(sink, "collection|new\\(\\)#6")) return ("SKIP", sink);
        if (file == "WindowPlayers.cs" && sink.StartsWith("new()")) return ("SKIP", sink);
        if (file == "RainmeterService.cs" && sink == "collection") return ("SKIP", sink);
        if (file == "LauncherIndex.cs" && sink is "tuple" or "new()#0" && text == text.ToLowerInvariant()) return ("SKIP", sink);
        // Tables whose texts go through a builder that translates (and keeps the English for the search).
        if (Regex.IsMatch(file, @"^(IslandTuning|SubjectColours|AddOns|PlainSwitches|WidgetCatalog|AccentPresets)\.cs$") && sink.StartsWith("new()")) return ("KEY", sink);
        if (text.StartsWith("WinOrbit activation") || file == "FileSearch.cs" && Regex.IsMatch(text, "CONTAINS|LIKE|SELECT|System\\.")) return ("SKIP", sink);
        if (Regex.IsMatch(sink, @"^= (\{|\w*\.)(Header|Content|ToolTip)") && Regex.IsMatch(text, "[a-z]{2}")) return ("WRAP", sink);
        if (sink == "lambda" && text != "Top") return ("WRAP", sink);
        if (e is InterpolatedStringExpressionSyntax && !SkipFile(file) && Regex.IsMatch(text, @"[a-z]{2}") && !Regex.IsMatch(file, @"^(Lyrics|Updates|AiEndpoint|IslandPipe|Palette|LauncherCatalog|FrozenScreens)\.cs$") && Regex.IsMatch(sink, @"^(tuple|collection|=>|return|var )")) return ("WRAP", sink);
        if (Regex.IsMatch(file + "/" + sink, WrapWords)) return ("WRAP", sink);
        if (e.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.Text is { } m && Regex.IsMatch(m, SkipMethods)) return ("SKIP", sink);
        if (Regex.IsMatch(sink, Factories)) return (IsPlain(e) ? "KEY" : "WRAP", sink);
        if (SkipFile(file)) return ("SKIP", sink);
        var oneWord = !text.Trim().Contains(' ');
        if (Regex.IsMatch(sink, @"^(tuple|collection|new\(\)#|=>|return|lambda|var |= Ident|= \{(?!Title|Subtitle|Text|Description))") && oneWord) return ("KEY", sink);
        if (Regex.IsMatch(sink, @"^= ") && oneWord && !Regex.IsMatch(sink, "Text|Title|Subtitle|Description")) return ("SKIP", sink);
        return ("WRAP", sink);
    }
    static bool SkipFile(string f) => Regex.IsMatch(f, SkipFiles);
    // "tomorrow", " left": a lone small word is shown only where a sentence is put together
    static bool AsWord(string text, string sink, ExpressionSyntax e) => (sink == "hole" || !e.IsKind(SyntaxKind.StringLiteralExpression) || text.StartsWith(' ')) && Regex.IsMatch(text, @"^[ ·,(]*[a-z]{3,}[ ).:]*$") && text.Contains(' ') || (sink == "hole" && Regex.IsMatch(text, "^[a-z]{3,}$"));
    static bool IsPlain(ExpressionSyntax e) => e.IsKind(SyntaxKind.StringLiteralExpression) || (e is BinaryExpressionSyntax b && b.DescendantNodes().All(d => d is BinaryExpressionSyntax || d.IsKind(SyntaxKind.StringLiteralExpression)));
    static string Plain(ExpressionSyntax e) => string.Concat(e.DescendantNodesAndSelf(n => n is not InterpolationSyntax).Select(n => n is LiteralExpressionSyntax l && l.IsKind(SyntaxKind.StringLiteralExpression) && (l == e || !l.Ancestors().TakeWhile(a => a != e).Any(a => a is ArgumentSyntax or ConditionalExpressionSyntax)) ? l.Token.ValueText : n is InterpolatedStringTextSyntax t ? t.TextToken.ValueText : ""));

    static string Sink(SyntaxNode n, SyntaxNode? inside)
    {
        if (n == inside) return "hole";
        for (var p = n.Parent; p is not null; n = p, p = p.Parent)
        {
            if (n == inside) return "hole";
            switch (p)
            {
                case InterpolationSyntax it: return it.Parent is { } ip && Sink(ip, inside) is var up && Regex.IsMatch(up, Technical) ? up : "hole";
                case ConditionalExpressionSyntax c when c.Condition == n: return "compare";
                case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.EqualsExpression) || b.IsKind(SyntaxKind.NotEqualsExpression): return "compare";
                case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.AddExpression): return Sink(b, inside) is var s && s.StartsWith("Log") ? s : "hole";
                case ParenthesizedExpressionSyntax or ConditionalExpressionSyntax or SwitchExpressionArmSyntax or SwitchExpressionSyntax or BinaryExpressionSyntax or CastExpressionSyntax or PostfixUnaryExpressionSyntax: continue;
                case ArgumentSyntax a when a.Parent is ArgumentListSyntax al:
                    var i = al.Arguments.IndexOf(a);
                    var name = al.Parent switch { InvocationExpressionSyntax inv => inv.Expression is MemberAccessExpressionSyntax m ? (m.Expression is IdentifierNameSyntax id ? id.Identifier.Text + "." : ".") + m.Name.Identifier.Text : inv.Expression is MemberBindingExpressionSyntax mb ? "." + mb.Name : inv.Expression.ToString(), ObjectCreationExpressionSyntax o => "new " + o.Type, ImplicitObjectCreationExpressionSyntax => "new()", _ => al.Parent!.Kind().ToString() };
                    return name + "#" + (a.NameColon?.Name.Identifier.Text ?? i.ToString());
                case ArgumentSyntax { Parent: BracketedArgumentListSyntax }: return "index";
                case ArgumentSyntax: return "tuple";
                case AssignmentExpressionSyntax asg:
                    return "= " + (asg.Left is MemberAccessExpressionSyntax m2 ? "." + m2.Name : asg.Left is IdentifierNameSyntax idn ? asg.Parent is InitializerExpressionSyntax ? "{" + idn + "}" : "Ident" : asg.Left is ImplicitElementAccessSyntax ? "index" : asg.Left.Kind().ToString());
                case EqualsValueClauseSyntax e:
                    if (e.Parent is ParameterSyntax) return "param";
                    var mods = e.Parent?.Parent?.Parent switch { FieldDeclarationSyntax fd => fd.Modifiers, LocalDeclarationStatementSyntax ld => ld.Modifiers, _ => default };
                    if (mods.Any(SyntaxKind.ConstKeyword)) return "const";
                    return "var " + (e.Parent?.Parent?.Parent is FieldDeclarationSyntax ? "field" : e.Parent is PropertyDeclarationSyntax ? "prop" : "local");
                case ReturnStatementSyntax or YieldStatementSyntax: return "return";
                case ArrowExpressionClauseSyntax: return "=>";
                case ExpressionElementSyntax or InitializerExpressionSyntax: return "collection";
                case ConstantPatternSyntax or CaseSwitchLabelSyntax or IsPatternExpressionSyntax: return "pattern";
                case LambdaExpressionSyntax: return "lambda";
                case AttributeArgumentSyntax: return "attr";
            }
            return p.Kind().ToString();
        }
        return "?";
    }
}
