using System.Diagnostics;
using System.Text;
using System.Text.Json;
using PascalABCNet.LanguageServer;

const string blockedOpen = "--blocked-open";
if (args is ["--hints-during-analysis"])
{
    await CheckHintsDuringAnalysisAsync();
    return;
}

static async Task CheckHintsDuringAnalysisAsync()
{
    var service = new PascalABCNet.LanguageServices.PascalLanguageService("ru") { BackgroundEditorHints = true };
    var dispatcher = new SerialRequestDispatcher();
    var target = new PascalLanguageServerTarget(service, dispatcher, new(), new PluginHost());
    var uri = new Uri(Path.Combine(Path.GetTempPath(), "HintsDuringAnalysis.pas"));
    var id = DocumentConversions.GetDocumentId(uri);
    var file = DocumentConversions.GetFileName(uri);
    const string initial = "function F: string;\nbegin\n  Result := 'abc';\nend;\nbegin end.";
    await service.OpenOrUpdateDocumentAsync(id, file, initial, 1);
    var model = (CodeCompletion.DomConverter)CodeCompletion.CodeCompletionController.comp_modules[file];
    const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic;
    var ready = (Task)typeof(CodeCompletion.DomConverter).GetField("SemanticReady",
        flags | System.Reflection.BindingFlags.Instance)!.GetValue(model)!;
    await ready.WaitAsync(TimeSpan.FromSeconds(15));
    var gate = (SemaphoreSlim)typeof(PascalABCNet.LanguageServices.PascalLanguageService)
        .GetField("SemanticGate", flags | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    int version = 1;
    async Task CheckWhileBlocked(Task blocker, Action release)
    {
        try
        {
            foreach (var trigger in new[] { "Format(", "Result." })
            {
                var change = target.DidChangeAsync(new()
                {
                    TextDocument = new() { Uri = uri, Version = ++version },
                    ContentChanges = new[] { new Microsoft.VisualStudio.LanguageServer.Protocol.TextDocumentContentChangeEvent
                    {
                        Text = initial.Replace("begin\n  Result", "begin\n  " + trigger + "\n  Result")
                    } }
                }, CancellationToken.None);
                var position = new Microsoft.VisualStudio.LanguageServer.Protocol.Position(2, trigger.Length + 2);
                if (trigger.EndsWith('('))
                {
                    var response = target.SignatureHelpAsync(new() { TextDocument = new() { Uri = uri }, Position = position }, CancellationToken.None);
                    Check(response.IsCompletedSuccessfully && response.Result?.Signatures.Length > 0, "Format( before outline completes");
                }
                else
                {
                    var response = target.CompletionAsync(new() { TextDocument = new() { Uri = uri }, Position = position }, CancellationToken.None);
                    Check(response.IsCompletedSuccessfully && response.Result.Items.Any(item => item.Label == "Substring"), "Result. before outline completes");
                }
                Check(change.IsCompletedSuccessfully && !blocker.IsCompleted, "updated text is available during analysis");
                var hover = target.HoverAsync(new() { TextDocument = new() { Uri = uri }, Position = new(3, 3) }, CancellationToken.None);
                Check(hover.IsCompletedSuccessfully && hover.Result is not null, "hover after a shifted line before outline completes");
            }
        }
        finally { release(); }
        await blocker.WaitAsync(TimeSpan.FromSeconds(15));
    }
    await gate.WaitAsync();
    await CheckWhileBlocked(target.DocumentOutlineAsync(new() { Uri = uri }, CancellationToken.None),
        () => gate.Release());
    var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    await CheckWhileBlocked(dispatcher.RunAsync(() => pending.Task, CancellationToken.None),
        () => pending.SetResult());

    var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var first = dispatcher.RunAsync(() => running.Task, CancellationToken.None);
    int executed = 0;
    try
    {
        for (int i = 0; i < 4; i++)
        {
            using var cancel = new CancellationTokenSource();
            var oldRequest = dispatcher.RunAsync(() => { executed++; return Task.CompletedTask; }, cancel.Token);
            cancel.Cancel();
            Check(oldRequest.IsCanceled, "a cancelled request completes without waiting for the predecessor");
        }
        var current = dispatcher.RunAsync(() => { executed++; return Task.CompletedTask; }, CancellationToken.None);
        Check(!current.IsCompleted && executed == 0, "the running request still protects the analysis state");
        running.SetResult();
        await Task.WhenAll(first, current).WaitAsync(TimeSpan.FromSeconds(5));
        Check(executed == 1, "only the current request ran after the blocker");
        Console.WriteLine("PASS cancelled requests skip all queued work");
    }
    finally { running.TrySetResult(); }

    // Keep a running analysis busy while five versions arrive. Only the last
    // one should build a new model, even if the outline is requested as well.
    var published = new System.Collections.Concurrent.ConcurrentQueue<int>();
    var latest = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    int lastVersion = version + 5;
    service.EditorModelReady += (documentId, value) =>
    {
        if (documentId != id) return;
        published.Enqueue(value);
        if (value == lastVersion) latest.TrySetResult();
    };
    var lastText = initial.Replace("function F: string;", "function F: array of integer;")
        .Replace("Result := 'abc';", "Result := Arr(1,2);\n  Result.");
    await gate.WaitAsync();
    Task outline;
    try
    {
        for (int i = 1; i <= 5; i++)
            await service.QueueDocumentUpdateAsync(id, file, i == 5 ? lastText : initial + new string(' ', i), ++version);
        outline = target.DocumentOutlineAsync(new() { Uri = uri }, CancellationToken.None);
        Check(published.IsEmpty, "no model published during the blocked analysis");
    }
    finally { gate.Release(); }
    await outline.WaitAsync(TimeSpan.FromSeconds(15));
    await latest.Task.WaitAsync(TimeSpan.FromSeconds(15));
    Check(published.SequenceEqual(new[] { lastVersion }), "only the latest version is published");
    int offset = lastText.IndexOf("Result.", StringComparison.Ordinal) + "Result.".Length;
    var members = await service.GetCompletionAfterDotAsync(id, offset);
    Check(members.Any(m => m.Label == "Sum") && !members.Any(m => m.Label == "Substring"),
        "the refreshed dot uses the new type");
    Console.WriteLine("PASS editor hints, coalescing and refreshed receiver type");

    // Count actual parser calls, including recovery attempts, without counting
    // expression lookups or work in the isolated background compiler.
    var language = CodeCompletion.CodeCompletionController.CurrentLanguage;
    var parserProperty = typeof(Languages.Facade.BaseLanguage).GetProperty("Parser")!;
    var original = language.Parser;
    var proxy = System.Reflection.DispatchProxy.Create<PascalABCCompiler.Contracts.Parsers.IParser, CountingParser>();
    var counter = (CountingParser)(object)proxy;
    counter.Inner = original;
    counter.FileName = file;
    parserProperty.SetValue(language, proxy);
    try
    {
        foreach (var trigger in new[] { "Result.", "Format(" })
        {
            var text = initial.Replace("begin\n  Result", "begin\n  " + trigger + "\n  Result");
            int caret = text.IndexOf(trigger, StringComparison.Ordinal) + trigger.Length;
            latest = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lastVersion = ++version;
            counter.Calls = 0;
            await service.QueueDocumentUpdateAsync(id, file, text, version);
            if (trigger.EndsWith('.'))
                await service.GetCompletionAfterDotAsync(id, caret);
            else
                await service.GetSignatureHelpAsync(id, caret, '(');
            await latest.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Check(counter.Calls == 1, $"{trigger} parsed the document {counter.Calls} times");
            Check(service.Documents.TryGet(id, out var current) && current?.Text == text,
                "recovery preserves the original editor text");
            if (trigger.EndsWith('.'))
                Check((await service.GetCompletionAfterDotAsync(id, caret)).Any(item => item.Label == "Substring"),
                    "the rebuilt DOM resolves the new receiver");
            else
                Check((await service.GetSignatureHelpAsync(id, caret, '('))?.Signatures.Count > 0,
                    "the rebuilt DOM resolves the new call");
            Console.WriteLine($"PASS {trigger} one document parse");
        }
        latest = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lastVersion = ++version;
        counter.Calls = 0;
        var finished = initial.Replace("begin end.", "begin\nend.");
        await service.QueueDocumentUpdateAsync(id, file, finished, version);
        await service.GetCompletionAfterDotAsync(id, finished.Length);
        await latest.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Check(counter.Calls == 1 && counter.LastSource == finished,
            "the program terminator reaches the ordinary parser unchanged");
        Console.WriteLine("PASS ordinary program terminator");
    }
    finally { parserProperty.SetValue(language, original); }
}
if (args is ["--shutdown-during-open"])
{
    await CheckShutdownDuringOpenAsync();
    return;
}

if (args is [blockedOpen])
{
    // Run the real stdio host. Hold the first dependency lookup until process exit.
    var server = PascalABCNet.LanguageServer.Program.Main(["--stdio"]);
    var compiler = CodeCompletion.CodeCompletionController.comp;
    var provider = compiler.SourceFilesProvider;
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    compiler.SourceFilesProvider = (file, operation) =>
    {
        Console.Error.WriteLine("analysis blocked");
        release.Task.GetAwaiter().GetResult();
        return provider(file, operation);
    };
    Console.Error.WriteLine("ready");
    Environment.ExitCode = await server;
    release.SetResult();
    return;
}

const string source = """
program HeadlessSmoke;

uses System.Collections.Generic;

var
  text: string;

begin
  text := 'PascalABC.NET';
  var result := text.Substring(1);
  Writeln(result);
  Print(result);
  var values := new List<integer>;
end.
""";

var repositoryRoot = FindRepositoryRoot(Environment.CurrentDirectory);
var serverAssembly = Environment.GetEnvironmentVariable("PABC_TOOLING_SERVER_ASSEMBLY") ??
    Path.Combine(
        repositoryRoot,
        "bin-net10",
        "PascalABCNet.LanguageServer.dll");

var firstSyntheticUri = new Uri("untitled:VirtualOne.pas");
var secondSyntheticUri = new Uri("untitled:VirtualTwo.pas");
var firstSyntheticFileName = DocumentConversions.GetFileName(firstSyntheticUri);
var secondSyntheticFileName = DocumentConversions.GetFileName(secondSyntheticUri);
Check(
    firstSyntheticFileName.EndsWith(".pas", StringComparison.OrdinalIgnoreCase) &&
    secondSyntheticFileName.EndsWith(".pas", StringComparison.OrdinalIgnoreCase),
    "Synthetic document names preserve the Pascal extension");
Check(
    firstSyntheticFileName == DocumentConversions.GetFileName(firstSyntheticUri),
    "Synthetic document names are stable for the same URI");
Check(
    !string.Equals(firstSyntheticFileName, secondSyntheticFileName, StringComparison.OrdinalIgnoreCase),
    "Different non-file URIs receive different synthetic document names");
Check(File.Exists(serverAssembly), $"Language server assembly exists: {serverAssembly}");

using var process = new Process
{
    StartInfo = new ProcessStartInfo
    {
        FileName = "dotnet",
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(serverAssembly))!
    }
};
process.StartInfo.ArgumentList.Add(serverAssembly);
process.StartInfo.ArgumentList.Add("--stdio");
process.StartInfo.ArgumentList.Add("--documentation-language");
process.StartInfo.ArgumentList.Add("ru");
Check(process.Start(), "Language server process started");

// Drain stderr concurrently and terminate this test's child on every failure.
var stderrTask = process.StandardError.ReadToEndAsync();
try
{
    var idleLimit = TimeSpan.FromSeconds(60);
    using var timeout = new CancellationTokenSource(idleLimit);
    var input = process.StandardInput.BaseStream;
    var output = process.StandardOutput.BaseStream;
    async Task<JsonDocument> ReadNextResponseAsync(int id)
    {
        // Bound time without progress, not the combined duration of all scenarios.
        try
        {
            var response = await ReadResponseAsync(output, id, timeout.Token);
            timeout.CancelAfter(idleLimit);
            return response;
        }
        catch (OperationCanceledException ex) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException($"No LSP response for request {id} within {idleLimit}.", ex);
        }
    }

    var documentUri = "file:///C:/HeadlessSmoke.pas";

    await WriteMessageAsync(input, new
    {
        jsonrpc = "2.0",
        id = 1,
        method = "initialize",
        @params = new
        {
            processId = Environment.ProcessId,
            rootUri = "file:///C:/",
            capabilities = new { }
        }
    }, timeout.Token);
    using var initialize = await ReadNextResponseAsync(1);
    Check(initialize.RootElement.GetProperty("result").GetProperty("capabilities")
        .GetProperty("completionProvider").GetProperty("triggerCharacters")[0].GetString() == ".",
        "initialize advertises completion after dot");
    Check(initialize.RootElement.GetProperty("result").GetProperty("capabilities")
        .GetProperty("textDocumentSync").GetProperty("change").GetInt32() == 2,
        "initialize advertises incremental document synchronization");
    Check(initialize.RootElement.GetProperty("result").GetProperty("capabilities")
        .GetProperty("documentSymbolProvider").GetBoolean(),
        "initialize advertises document symbols");
    Console.WriteLine("PASS initialize over stdio");

    await WriteMessageAsync(input, new
    {
        jsonrpc = "2.0", id = 951, method = "pascalabc/searchNuGetPackages",
        @params = new { uri = documentUri, prefix = "No" }
    }, timeout.Token);
    using var localPackages = await ReadNextResponseAsync(951);
    Check(localPackages.RootElement.GetProperty("result").ValueKind == JsonValueKind.Array,
        "short NuGet prefix is served by the local cache through LSP");

    const string changingUnitUri = "file:///C:/a.pas";
    const string fileBody = "\nbegin\n  var f := OpenWrite('xxx.txt');\n  f.Close;\nend.\n";
    await WriteDidOpenAsync(input, changingUnitUri, "unit A;" + fileBody, 1, timeout.Token);
    await WriteRequestAsync(input, 950, "textDocument/completion", changingUnitUri, (3, 4), timeout.Token);
    using var unitCompletion = await ReadNextResponseAsync(950);
    foreach (var change in new[] { (Version: 2, Text: "//unit A;" + fileBody),
                                 (Version: 3, Text: "unit A;" + fileBody),
                                 (Version: 4, Text: "//unit A;" + fileBody) })
    {
        await WriteMessageAsync(input, new { jsonrpc = "2.0", method = "textDocument/didChange",
            @params = new { textDocument = new { uri = changingUnitUri, version = change.Version },
                contentChanges = new[] { new { text = change.Text } } } }, timeout.Token);
        await WriteMessageAsync(input, new { jsonrpc = "2.0", method = "textDocument/didSave",
            @params = new { textDocument = new { uri = changingUnitUri } } }, timeout.Token);
        await WriteRequestAsync(input, 950 + change.Version, "textDocument/completion", changingUnitUri, (3, 4), timeout.Token);
        using var changedCompletion = await ReadNextResponseAsync(950 + change.Version);
        Check(!process.HasExited, "LanguageServer survives unit/program header edits and save notifications");
    }
    await WriteMessageAsync(input, new { jsonrpc = "2.0", method = "textDocument/didClose",
        @params = new { textDocument = new { uri = changingUnitUri } } }, timeout.Token);
    Console.WriteLine("PASS unit/program edits with OpenWrite over stdio");

    await WriteMessageAsync(input, new
    {
        jsonrpc = "2.0",
        method = "initialized",
        @params = new { }
    }, timeout.Token);

    await WriteMessageAsync(input, new
    {
        jsonrpc = "2.0",
        method = "textDocument/didOpen",
        @params = new
        {
            textDocument = new
            {
                uri = documentUri,
                languageId = "pascal",
                version = 1,
                text = source
            }
        }
    }, timeout.Token);

    await WriteMessageAsync(input, new { jsonrpc = "2.0", id = 999, method = "textDocument/documentSymbol",
        @params = new { textDocument = new { uri = documentUri } } }, timeout.Token);
    using var documentSymbols = await ReadNextResponseAsync(999);
    Check(documentSymbols.RootElement.GetProperty("result").EnumerateArray().Any(symbol =>
        symbol.GetProperty("name").GetString() == "text"), "document symbols include unsaved global variable");
    Console.WriteLine("PASS document symbols over stdio");

    const string symbolUri = "file:///C:/SymbolsSmoke.pas";
    const string symbolSource = "type\n  Person = class\n    public\n    auto property Name: string;\n  end;\nbegin\nend.";
    await WriteDidOpenAsync(input, symbolUri, symbolSource, 1, timeout.Token);
    await WriteMessageAsync(input, new { jsonrpc = "2.0", id = 998, method = "textDocument/documentSymbol",
        @params = new { textDocument = new { uri = symbolUri } } }, timeout.Token);
    using var nestedSymbols = await ReadNextResponseAsync(998);
    Check(nestedSymbols.RootElement.GetProperty("result").EnumerateArray().Any(symbol =>
        symbol.GetProperty("name").GetString() == "Person" &&
        symbol.GetProperty("children").EnumerateArray().Any(child => child.GetProperty("name").GetString() == "Name") &&
        symbol.GetProperty("range").GetProperty("end").GetProperty("line").GetInt32() >
            symbol.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32()),
        "document symbols retain type members");
    await WriteMessageAsync(input, new { jsonrpc = "2.0", method = "textDocument/didChange",
        @params = new { textDocument = new { uri = symbolUri, version = 2 },
            contentChanges = new[] { new { text = symbolSource.Replace("Person", "Student") } } } }, timeout.Token);
    await WriteMessageAsync(input, new { jsonrpc = "2.0", id = 997, method = "textDocument/documentSymbol",
        @params = new { textDocument = new { uri = symbolUri } } }, timeout.Token);
    using var editedSymbols = await ReadNextResponseAsync(997);
    Check(editedSymbols.RootElement.GetProperty("result").EnumerateArray().Any(symbol =>
        symbol.GetProperty("name").GetString() == "Student"), "document symbols follow unsaved edits");
    await WriteMessageAsync(input, new { jsonrpc = "2.0", method = "textDocument/didClose",
        @params = new { textDocument = new { uri = symbolUri } } }, timeout.Token);

    const string memberAccess = "text.Substring";
    var memberStart = source.IndexOf(memberAccess, StringComparison.Ordinal);
    Check(memberStart >= 0, "Completion marker exists");
    var dotCaretOffset = memberStart + "text.".Length;
    var dotPosition = GetPosition(source, dotCaretOffset);

    await WriteRequestAsync(input, 2, "textDocument/completion", documentUri, dotPosition, timeout.Token);
    using var dotCompletion = await ReadNextResponseAsync(2);
    Check(dotCompletion.RootElement.GetProperty("result").GetProperty("items")
        .EnumerateArray().Any(item => item.GetProperty("label").GetString() == "Substring"),
        "completion contains Substring");
    Console.WriteLine("PASS completion over stdio");

    const string interpolationUri = "file:///C:/InterpolationHoverSmoke.pas";
    const string interpolationSource = """
    begin
      var name := 'Иван';
      var age := 18;
      var singleLine := $'Меня зовут {name}.';
      var multiLine := $'''
        Меня зовут {name}.
        Через год мне будет {age + 1}.
        ''';
      Println(multiLine);
    end.
    """;
    await WriteDidOpenAsync(input, interpolationUri, interpolationSource, 1, timeout.Token);
    foreach (var item in new[] { (Id: 910, Line: 3, Symbol: "name"),
                                 (Id: 911, Line: 5, Symbol: "name"),
                                 (Id: 912, Line: 6, Symbol: "age") })
    {
        var line = interpolationSource.Split('\n')[item.Line];
        var column = line.IndexOf("{" + item.Symbol, StringComparison.Ordinal) + 1;
        Check(column > 0, "interpolation hover marker exists");
        await WriteRequestAsync(input, item.Id, "textDocument/hover", interpolationUri,
            (item.Line, column), timeout.Token);
        using var interpolationHover = await ReadNextResponseAsync(item.Id);
        var result = interpolationHover.RootElement.GetProperty("result");
        Check(result.ValueKind == JsonValueKind.Object &&
            result.GetProperty("contents").GetProperty("value").GetString()?
                .Contains("var " + item.Symbol + ":", StringComparison.OrdinalIgnoreCase) == true,
            "hover resolves " + item.Symbol + " on interpolation line " + item.Line + ": " + result);
    }
    Console.WriteLine("PASS single-line and multiline interpolation hover over stdio");

    var printStart = source.IndexOf("Print(result)", StringComparison.Ordinal);
    Check(printStart >= 0, "Global completion marker exists");

    await WriteRequestAsync(input, 900, "textDocument/definition", documentUri,
        GetPosition(source, printStart + 1), timeout.Token);
    using var printDefinition = await ReadNextResponseAsync(900);
    var serverRoot = Path.GetDirectoryName(Path.GetFullPath(serverAssembly))!;
    // Only the repository build shares sources. An exported server must use its own kit.
    var expectedSystemSource = Path.Combine(serverRoot, "LibSource", "PABCSystem.pas");
    if (!File.Exists(expectedSystemSource))
        expectedSystemSource = Path.Combine(serverRoot, "Lib", "PABCSystem.pas");
    if (!File.Exists(expectedSystemSource) && string.Equals(serverRoot,
            Path.Combine(repositoryRoot, "bin-net10"), StringComparison.OrdinalIgnoreCase))
        expectedSystemSource = Path.Combine(repositoryRoot, "LibSource", "PABCSystem.pas");
    Check(printDefinition.RootElement.GetProperty("result").EnumerateArray().Any(location =>
            string.Equals(new Uri(location.GetProperty("uri").GetString()!).LocalPath,
                expectedSystemSource, StringComparison.OrdinalIgnoreCase)),
        $"Print definition expected {expectedSystemSource}, got {printDefinition.RootElement}");
    Console.WriteLine("PASS standard-library source navigation over stdio");
    await WriteRequestAsync(input, 901, "textDocument/implementation", documentUri,
        GetPosition(source, printStart + 1), timeout.Token);
    using var printImplementation = await ReadNextResponseAsync(901);
    var implementationSectionLine = Array.FindIndex(File.ReadAllLines(expectedSystemSource),
        line => line.Trim().Equals("implementation", StringComparison.OrdinalIgnoreCase));
    Check(implementationSectionLine >= 0 &&
        printImplementation.RootElement.GetProperty("result").EnumerateArray().Any(location =>
            string.Equals(new Uri(location.GetProperty("uri").GetString()!).LocalPath,
                expectedSystemSource, StringComparison.OrdinalIgnoreCase) &&
            location.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32() > implementationSectionLine),
        "Ctrl-click navigation targets the implementation section in the server kit's library source");
    Console.WriteLine("PASS standard-library implementation navigation over stdio");

    await WriteRequestAsync(
        input,
        30,
        "textDocument/completion",
        documentUri,
        GetPosition(source, printStart),
        timeout.Token);
    using var invokedCompletion = await ReadNextResponseAsync(30);
    Check(GetCompletionLabels(invokedCompletion).Contains("Print"),
        "invoked completion contains Print");

    await WriteRequestAsync(
        input,
        31,
        "textDocument/completion",
        documentUri,
        GetPosition(source, printStart + "Pri".Length),
        timeout.Token);
    using var prefixCompletion = await ReadNextResponseAsync(31);
    var prefixLabels = GetCompletionLabels(prefixCompletion);
    Check(prefixLabels.Contains("Print"),
        "prefix completion contains Print");
    Check(prefixLabels.All(label => label.StartsWith("Pri", StringComparison.OrdinalIgnoreCase)),
        "prefix completion excludes fuzzy non-prefix matches");

    var namespaceStart = source.IndexOf("System.Collections", StringComparison.Ordinal);
    await WriteRequestAsync(
        input,
        32,
        "textDocument/completion",
        documentUri,
        GetPosition(source, namespaceStart + "Sys".Length),
        timeout.Token);
    using var namespaceCompletion = await ReadNextResponseAsync(32);
    Check(GetCompletionLabels(namespaceCompletion).Contains("System"),
        "namespace completion contains System after uses Sys");

    var typeStart = source.IndexOf("List<integer>", StringComparison.Ordinal);
    await WriteRequestAsync(
        input,
        33,
        "textDocument/completion",
        documentUri,
        GetPosition(source, typeStart + "Lis".Length),
        timeout.Token);
    using var typeCompletion = await ReadNextResponseAsync(33);
    Check(GetCompletionLabels(typeCompletion).Contains("List<>"),
        "type completion contains List after new Lis");

    const string newSource = "type Ученик = auto class\n  Имя: string;\nend;\nbegin\n  var a: array of Ученик := new \nend.";
    const string newDocument = "untitled:NewExpression.pas";
    await WriteDidOpenAsync(input, newDocument, newSource, 1, timeout.Token);
    await WriteRequestAsync(input, 330, "textDocument/completion", newDocument,
        GetPosition(newSource, newSource.IndexOf("new ", StringComparison.Ordinal) + 4), timeout.Token, " ");
    using var newCompletion = await ReadNextResponseAsync(330);
    var newLabels = GetCompletionLabels(newCompletion);
    Check(newLabels.Contains("Ученик") && !newLabels.Contains("Print"),
        "completion after new in a freshly opened incomplete file includes user types and excludes procedures");
    var preselected = newCompletion.RootElement.GetProperty("result").GetProperty("items").EnumerateArray()
        .Where(item => item.TryGetProperty("preselect", out var flag) && flag.ValueKind == JsonValueKind.True)
        .Select(item => item.GetProperty("label").GetString()).ToArray();
    Check(preselected.SequenceEqual(new[] { "Ученик" }), "new preselects the declared array element type");

    var inferredSource = newSource.Replace("var a: array of Ученик", "var p", StringComparison.Ordinal);
    const string inferredDocument = "untitled:NewInferredType.pas";
    await WriteDidOpenAsync(input, inferredDocument, inferredSource, 1, timeout.Token);
    await WriteRequestAsync(input, 332, "textDocument/completion", inferredDocument,
        GetPosition(inferredSource, inferredSource.IndexOf("new ", StringComparison.Ordinal) + 4), timeout.Token, " ");
    using var inferredCompletion = await ReadNextResponseAsync(332);
    var inferredItems = inferredCompletion.RootElement.GetProperty("result").GetProperty("items").EnumerateArray();
    Check(GetCompletionLabels(inferredCompletion).Contains("Ученик") &&
        inferredItems.All(item => !item.GetProperty("label").GetString()!.StartsWith("procedure(", StringComparison.OrdinalIgnoreCase) &&
            (!item.TryGetProperty("preselect", out var flag) || flag.ValueKind != JsonValueKind.True)),
        "new in an inferred declaration offers types without preselecting an unrelated procedure or the recovery type");

    const string commentSource = "begin\n  // new \nend.";
    await WriteDidChangeAsync(input, newDocument, commentSource, 2, timeout.Token);
    await WriteRequestAsync(input, 331, "textDocument/completion", newDocument, (1, 9), timeout.Token, " ");
    using var commentCompletion = await ReadNextResponseAsync(331);
    Check(GetCompletionLabels(commentCompletion).Count == 0, "space after new in a comment does not trigger completion");

    await WriteRequestAsync(
        input,
        34,
        "textDocument/completion",
        documentUri,
        (0, 0),
        timeout.Token);
    using var fileStartCompletion = await ReadNextResponseAsync(34);
    Check(GetCompletionLabels(fileStartCompletion).Contains("program"),
        "completion at file start contains program");
    Console.WriteLine("PASS invoked, prefix, namespace and type completion over stdio");

    var hoverOffset = memberStart + "text.".Length + 1;
    var hoverPosition = GetPosition(source, hoverOffset);
    await WriteRequestAsync(input, 3, "textDocument/hover", documentUri, hoverPosition, timeout.Token);
    using var hover = await ReadNextResponseAsync(3);
    Check(hover.RootElement.GetProperty("result").GetProperty("contents").GetProperty("value")
        .GetString()?.Contains("Substring", StringComparison.OrdinalIgnoreCase) == true,
        "hover describes Substring");
    Console.WriteLine("PASS hover over stdio");

    var signatureOffset = memberStart + memberAccess.Length + 1;
    var signaturePosition = GetPosition(source, signatureOffset);
    await WriteRequestAsync(input, 4, "textDocument/signatureHelp", documentUri, signaturePosition, timeout.Token);
    using var signature = await ReadNextResponseAsync(4);
    var substringSignatures = signature.RootElement.GetProperty("result").GetProperty("signatures");
    Check(substringSignatures.EnumerateArray().Any(item => item.GetProperty("label").GetString()
        ?.Contains("Substring", StringComparison.OrdinalIgnoreCase) == true),
        "signature help describes Substring");
    Check(substringSignatures.EnumerateArray().Any(item =>
            item.GetProperty("parameters").GetArrayLength() > 0),
        "signature help contains LSP parameters");
    Console.WriteLine("PASS signature help over stdio");

    const string printSource = """
    begin
      Print(1)
    end.
    """;
    const string printUri = "file:///C:/PrintSignature.pas";
    await WriteDidOpenAsync(input, printUri, printSource, version: 1, timeout.Token);
    var printSignatureOffset = printSource.IndexOf("Print(", StringComparison.Ordinal) + "Print(".Length;
    await WriteRequestAsync(
        input,
        26,
        "textDocument/signatureHelp",
        printUri,
        GetPosition(printSource, printSignatureOffset),
        timeout.Token);
    using var printSignature = await ReadNextResponseAsync(26);
    var printSignatures = printSignature.RootElement.GetProperty("result").GetProperty("signatures");
    Check(printSignatures.EnumerateArray().Any(item =>
            item.GetProperty("parameters").GetArrayLength() > 0),
        "Print signature contains LSP parameters");
    Check(printSignatures.EnumerateArray().Any(item =>
            item.TryGetProperty("documentation", out var documentation) &&
            documentation.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(documentation.GetString())),
        "Print signature contains Pascal documentation over LSP");
    Console.WriteLine("PASS Print parameters and documentation over stdio");

    const string documentedBeforeDot = """
    type TDocumented = class
      /// Возвращает переданное значение
      function Value(x: integer): integer;
    end;

    function TDocumented.Value(x: integer): integer;
    begin
      Result := x;
    end;

    begin
      var item := new TDocumented;
      item
    end.
    """;
    const string documentedAfterDot = """
    type TDocumented = class
      /// Возвращает переданное значение
      function Value(x: integer): integer;
    end;

    function TDocumented.Value(x: integer): integer;
    begin
      Result := x;
    end;

    begin
      var item := new TDocumented;
      item.
    end.
    """;
    const string documentedUri = "file:///C:/DocumentedCompletion.pas";
    await WriteDidOpenAsync(input, documentedUri, documentedBeforeDot, version: 1, timeout.Token);
    await WriteDidChangeAsync(input, documentedUri, documentedAfterDot, version: 2, timeout.Token);
    var documentedOffset = documentedAfterDot.IndexOf("item.", StringComparison.Ordinal) + "item.".Length;
    await WriteRequestAsync(
        input,
        27,
        "textDocument/completion",
        documentedUri,
        GetPosition(documentedAfterDot, documentedOffset),
        timeout.Token);
    using var documentedCompletion = await ReadNextResponseAsync(27);
    Check(documentedCompletion.RootElement.GetProperty("result").GetProperty("items")
            .EnumerateArray().Any(item =>
                item.GetProperty("label").GetString() == "Value" &&
                item.TryGetProperty("documentation", out var documentation) &&
                documentation.ValueKind == JsonValueKind.String &&
                documentation.GetString()?.Contains("Возвращает", StringComparison.Ordinal) == true),
        "Pascal completion contains source documentation over LSP");
    Console.WriteLine("PASS Pascal completion documentation over stdio");

    const string dateTimeBeforeDot = """
    begin
      DateTime
    end.
    """;
    const string dateTimeAfterDot = """
    begin
      DateTime.
    end.
    """;
    const string dateTimeUri = "file:///C:/DateTimeCompletion.pas";
    await WriteDidOpenAsync(input, dateTimeUri, dateTimeBeforeDot, version: 1, timeout.Token);
    await WriteDidChangeAsync(input, dateTimeUri, dateTimeAfterDot, version: 2, timeout.Token);
    var dateTimeCaretOffset = dateTimeAfterDot.IndexOf("DateTime.", StringComparison.Ordinal) + "DateTime.".Length;
    var dateTimePosition = GetPosition(dateTimeAfterDot, dateTimeCaretOffset);
    await WriteRequestAsync(input, 21, "textDocument/completion", dateTimeUri, dateTimePosition, timeout.Token);
    using var dateTimeCompletion = await ReadNextResponseAsync(21);
    var dateTimeLabels = GetCompletionLabels(dateTimeCompletion);
    Check(
        new[] { "Now", "Today", "UtcNow" }.All(dateTimeLabels.Contains),
        $"DateTime completion contains Now, Today and UtcNow; actual: {string.Join(", ", dateTimeLabels)}");
    Console.WriteLine("PASS DateTime completion over stdio");

    const string arrayBeforeDot = """
    begin
      var a := Arr(1,2,3,4,5,6);
      var s := a
    end.
    """;
    const string arrayAfterDot = """
    begin
      var a := Arr(1,2,3,4,5,6);
      var s := a.
    end.
    """;
    const string arrayUri = "file:///C:/ArrayAsSpanCompletion.pas";
    await WriteDidOpenAsync(input, arrayUri, arrayBeforeDot, version: 1, timeout.Token);
    await WriteDidChangeAsync(input, arrayUri, arrayAfterDot, version: 2, timeout.Token);
    var arrayCaretOffset = arrayAfterDot.IndexOf("a.", StringComparison.Ordinal) + "a.".Length;
    var arrayPosition = GetPosition(arrayAfterDot, arrayCaretOffset);
    await WriteRequestAsync(input, 23, "textDocument/completion", arrayUri, arrayPosition, timeout.Token);
    using var arrayCompletion = await ReadNextResponseAsync(23);
    var arrayLabels = GetCompletionLabels(arrayCompletion);
    Check(
        arrayLabels.Any(label => label.StartsWith("AsSpan", StringComparison.Ordinal)),
        $"Array completion contains AsSpan; actual: {string.Join(", ", arrayLabels)}");
    Console.WriteLine("PASS array AsSpan completion over stdio");

    foreach (var (id, declaration, hasXmlMethods) in new[]
    {
        (333, "type Ученик = class end;\nbegin\n  var items: array of Ученик;", false),
        (334, "begin\n  var items: array of XElement;", true),
        (335, "procedure Test<T>(items: sequence of T);\nbegin", false),
        (336, "procedure Test<T>(items: sequence of T); where T: XContainer;\nbegin", true)
    })
    {
        var xmlSource = "{$reference 'System.Xml.Linq.dll'} uses System.Xml.Linq;\n" + declaration + "\n  var v := items.\nend" +
            (id >= 335 ? ";\nbegin end." : ".");
        var xmlUri = $"untitled:XmlExtensions{id}.pas";
        await WriteDidOpenAsync(input, xmlUri, xmlSource, 1, timeout.Token);
        await WriteRequestAsync(input, id, "textDocument/completion", xmlUri,
            GetPosition(xmlSource, xmlSource.IndexOf("items.", StringComparison.Ordinal) + "items.".Length), timeout.Token);
        using var xmlCompletion = await ReadNextResponseAsync(id);
        var xmlLabels = GetCompletionLabels(xmlCompletion);
        Check(xmlLabels.Any(label => label.StartsWith("Count", StringComparison.Ordinal)),
            $"ordinary sequence extensions remain available in XML completion fixture {id}");
        Check(xmlLabels.Contains("DescendantNodes") == hasXmlMethods &&
            !xmlLabels.Any(label => label.StartsWith("DescendantNodes<", StringComparison.Ordinal)),
            $"DescendantNodes respects the element type's XContainer constraint in fixture {id}");
        Check(xmlLabels.Contains("DescendantNodesAndSelf") == (id == 334),
            $"XElement-only extensions require an XElement receiver in fixture {id}");
    }

    const string groupBySource = """
    type Pupil = class
      Grade: integer;
    end;
    function GetPupils: array of Pupil := nil;
    begin
      var pupils := GetPupils;
      var groups := pupils.GroupBy(p -> p.Grade);
      var first := groups.First;
      foreach var g in groups do
      begin
        Print(g.Key);
      end;
      Print(first.Key);
    end.
    """;
    const string groupByUri = "untitled:GroupByCompletion.pas";
    await WriteDidOpenAsync(input, groupByUri, groupBySource, 1, timeout.Token);
    foreach (var (id, receiver) in new[] { (337, "g."), (338, "first.") })
    {
        int offset = groupBySource.IndexOf(receiver, StringComparison.Ordinal) + receiver.Length;
        await WriteRequestAsync(input, id, "textDocument/completion", groupByUri,
            GetPosition(groupBySource, offset), timeout.Token);
        using var completion = await ReadNextResponseAsync(id);
        var labels = GetCompletionLabels(completion);
        Check(labels.Contains("Key") && !labels.Contains("Grade"),
            $"GroupBy completion for {receiver} exposes the group key");
    }
    int groupByOffset = groupBySource.IndexOf("GroupBy", StringComparison.Ordinal) + 2;
    await WriteRequestAsync(input, 339, "textDocument/hover", groupByUri,
        GetPosition(groupBySource, groupByOffset), timeout.Token);
    using var groupByHover = await ReadNextResponseAsync(339);
    Check(groupByHover.RootElement.GetProperty("result").GetProperty("contents").GetProperty("value")
        .GetString()?.Contains("GroupBy", StringComparison.OrdinalIgnoreCase) == true,
        "hover describes GroupBy for an array of a Pascal class");

    int groupByArgumentOffset = groupBySource.IndexOf("GroupBy(", StringComparison.Ordinal) + "GroupBy(".Length;
    await WriteRequestAsync(input, 353, "textDocument/signatureHelp", groupByUri,
        GetPosition(groupBySource, groupByArgumentOffset), timeout.Token);
    using var groupBySignature = await ReadNextResponseAsync(353);
    var firstGroupBySignature = groupBySignature.RootElement.GetProperty("result").GetProperty("signatures")[0];
    var firstGroupByLabel = firstGroupBySignature.GetProperty("label").GetString();
    Check(firstGroupByLabel?.Contains("keySelector", StringComparison.OrdinalIgnoreCase) == true &&
          !firstGroupByLabel.Contains("elementSelector", StringComparison.OrdinalIgnoreCase) &&
          !firstGroupByLabel.Contains("resultSelector", StringComparison.OrdinalIgnoreCase) &&
          !firstGroupByLabel.Contains("comparer", StringComparison.OrdinalIgnoreCase),
        "GroupBy signature help lists the overload with only a key selector first");
    var groupByParameters = firstGroupBySignature.GetProperty("parameters");
    Check(groupByParameters.GetArrayLength() == 1 &&
          groupByParameters[0].GetProperty("label").GetString()?.StartsWith("keySelector:", StringComparison.OrdinalIgnoreCase) == true,
        "GroupBy signature help exposes the key selector as its first parameter");

    const string openGroupBySource = """
    begin
      var a := [12, 5, 8];
      var b := a.Where(x -> x mod 2 = 0).GroupBy(
      b.Println;
    end.
    """;
    const string openGroupByUri = "untitled:OpenGroupByCall.pas";
    await WriteDidOpenAsync(input, openGroupByUri, openGroupBySource, 1, timeout.Token);
    int openGroupByOffset = openGroupBySource.IndexOf("GroupBy(", StringComparison.Ordinal);
    await WriteRequestAsync(input, 354, "textDocument/signatureHelp", openGroupByUri,
        GetPosition(openGroupBySource, openGroupByOffset + "GroupBy(".Length), timeout.Token);
    using var openGroupBySignature = await ReadNextResponseAsync(354);
    Check(openGroupBySignature.RootElement.GetProperty("result").GetProperty("signatures")[0]
        .GetProperty("label").GetString()?.Contains("keySelector", StringComparison.OrdinalIgnoreCase) == true,
        "signature help works after the opening parenthesis of an unfinished call chained after Where");
    await WriteRequestAsync(input, 355, "textDocument/hover", openGroupByUri,
        GetPosition(openGroupBySource, openGroupByOffset + 2), timeout.Token);
    using var openGroupByHover = await ReadNextResponseAsync(355);
    Check(openGroupByHover.RootElement.GetProperty("result").GetProperty("contents").GetProperty("value")
        .GetString()?.Contains("GroupBy", StringComparison.OrdinalIgnoreCase) == true,
        "hover works on the name of an unfinished call chained after Where");

    int lambdaCompletionId = 340;
    const string customLambdaDeclaration = "procedure CheckPupil(tag: integer; predicate: Pupil -> boolean); begin end;\n";
    foreach (var (method, declaration, call, suffix) in new[]
    {
        ("Where", "", "pupils.Where(", ");\nend."),
        ("Select", "", "pupils.Select(", "\nend."),
        ("GroupBy", "", "pupils.GroupBy(", ""),
        ("OrderBy", "", "pupils.OrderBy(", "\nend."),
        ("OrderByDescending", "", "pupils.OrderByDescending(", "\nend."),
        ("Any", "", "pupils.Any(\n    ", ");\nend."),
        ("CheckPupil", customLambdaDeclaration, "CheckPupil(1, ", ");\nend.")
    })
    {
        var lambdaPrefix = groupBySource[..groupBySource.IndexOf("var groups", StringComparison.Ordinal)]
            + $"{call}p -> p.";
        lambdaPrefix = lambdaPrefix.Insert(lambdaPrefix.IndexOf("\nbegin", StringComparison.Ordinal) + 1, declaration);
        var lambdaSource = lambdaPrefix + suffix;
        var lambdaUri = $"untitled:Incomplete{method}Lambda.pas";
        await WriteDidOpenAsync(input, lambdaUri, lambdaSource, 1, timeout.Token);
        await WriteRequestAsync(input, lambdaCompletionId, "textDocument/completion", lambdaUri,
            GetPosition(lambdaSource, lambdaPrefix.Length), timeout.Token);
        using var completion = await ReadNextResponseAsync(lambdaCompletionId++);
        Check(GetCompletionLabels(completion).Contains("Grade"),
            $"{method} completion infers the lambda parameter before the member is typed");
    }

    const string shortLambdaSource = "##\nReadLines('freqs.txt').Select(s -> s.";
    const string shortLambdaUri = "untitled:ShortProgramLambda.pas";
    await WriteDidOpenAsync(input, shortLambdaUri, shortLambdaSource, 1, timeout.Token);
    await WriteRequestAsync(input, 1347, "textDocument/completion", shortLambdaUri,
        GetPosition(shortLambdaSource, shortLambdaSource.Length), timeout.Token);
    using (var completion = await ReadNextResponseAsync(1347))
    {
        var labels = GetCompletionLabels(completion);
        Check(labels.Contains("Length") && labels.Contains("ToWords"),
            "Short-program Select completion lists members of the string lambda parameter");
    }

    const string extensionElementSource = """
    function StringsOnly(self: sequence of string): integer; extensionmethod := 1;
    function AnyElements<T>(self: sequence of T): sequence of T; extensionmethod := self;
    function WithValue<T, TResult>(self: sequence of T; value: TResult): sequence of T; extensionmethod := self;
    begin
      var numbers := Arr(12, 5, 8);
      var filtered := numbers.Where(x -> x mod 2 = 0);
      var words := Seq('one', 'two');
      Print(filtered);
      Print(words);
      Print(numbers.Where(x -> x mod 2 = 0));
    end.
    """;
    const string extensionElementUri = "untitled:ExtensionElementTypes.pas";
    await WriteDidOpenAsync(input, extensionElementUri, extensionElementSource, 1, timeout.Token);
    foreach (var (id, receiver, stringsAllowed) in new[]
    {
        (347, "filtered", false), (348, "words", true), (349, "numbers.Where(x -> x mod 2 = 0)", false)
    })
    {
        int offset = extensionElementSource.IndexOf("Print(" + receiver, StringComparison.Ordinal)
            + "Print(".Length + receiver.Length;
        var text = extensionElementSource.Insert(offset, ".");
        var uri = extensionElementUri + id;
        await WriteDidOpenAsync(input, uri, text, 1, timeout.Token);
        await WriteRequestAsync(input, id, "textDocument/completion", uri,
            GetPosition(text, offset + 1), timeout.Token);
        using var completion = await ReadNextResponseAsync(id);
        var labels = GetCompletionLabels(completion);
        Check(labels.Contains("StringsOnly") == stringsAllowed,
            $"concrete sequence extension requires matching elements for {receiver}");
        var items = completion.RootElement.GetProperty("result").GetProperty("items");
        bool HasSignature(string label, string signature) =>
            items.EnumerateArray().Any(item => item.GetProperty("label").GetString() == label &&
                item.TryGetProperty("detail", out var detail) &&
                detail.GetString()?.Contains(signature, StringComparison.Ordinal) == true);
        string elementType = stringsAllowed ? "string" : "integer";
        Check(HasSignature("AnyElements", $"AnyElements: sequence of {elementType};"),
            $"completion displays the inferred result of AnyElements for {receiver}");
        Check(HasSignature("WithValue<>", $"WithValue<TResult>(value: TResult): sequence of {elementType};"),
            $"completion leaves the type depending on the argument open for {receiver}");
        Check(HasSignature("Order", $"Order: IOrderedEnumerable<{elementType}>;") ||
            HasSignature("Order", $"Order: sequence of {elementType};"),
            $"completion displays the {elementType} result of Order for {receiver}");
    }

    const string firstDotPrefix = "begin\n  var a := [12, 5, 8];\n";
    foreach (var (id, statement) in new[]
    {
        (350, "var b := "), (351, "Print("), (352, "Print(a[")
    })
    {
        var prefix = firstDotPrefix + "  " + statement + "a.Where(x -> x mod 2 = 0).";
        // The dot and the missing initializer in the suffix prevent full-file analysis.
        var brokenSource = prefix + "\n  b.Println;\n  var broken := ;\nend.";
        var uri = $"untitled:FirstDot{id}.pas";
        await WriteDidOpenAsync(input, uri, brokenSource, 1, timeout.Token);
        await WriteRequestAsync(input, id, "textDocument/completion", uri,
            GetPosition(brokenSource, prefix.Length), timeout.Token);
        using var firstDot = await ReadNextResponseAsync(id);
        Check(GetCompletionLabels(firstDot).Contains("Order"),
            $"first dot after Where shows sequence methods for {statement}");
    }

    const string arraySignatureSource = """
    begin
      var a := Arr(1,2,3,4,5,6);
      var s := a.AsSpan()
    end.
    """;
    const string arraySignatureUri = "file:///C:/ArrayAsSpanSignature.pas";
    await WriteDidOpenAsync(input, arraySignatureUri, arraySignatureSource, version: 1, timeout.Token);
    var arraySignatureOffset =
        arraySignatureSource.IndexOf("AsSpan(", StringComparison.Ordinal) + "AsSpan(".Length;
    var arraySignaturePosition = GetPosition(arraySignatureSource, arraySignatureOffset);
    await WriteRequestAsync(input, 25, "textDocument/signatureHelp", arraySignatureUri, arraySignaturePosition, timeout.Token);
    using var arraySignature = await ReadNextResponseAsync(25);
    Check(
        arraySignature.RootElement.GetProperty("result").GetProperty("signatures")
            .EnumerateArray().Any(item => item.GetProperty("label").GetString()
                ?.Contains("AsSpan", StringComparison.OrdinalIgnoreCase) == true),
        "Array AsSpan signature help contains AsSpan");
    Console.WriteLine("PASS array AsSpan signature help over stdio");

    const string firstVirtualSource = """
    program VirtualOne;
    type TFirstVirtual = class procedure FirstMember; end;
    procedure TFirstVirtual.FirstMember;
    begin
    end;
    var value: TFirstVirtual;
    begin
      value.FirstMember;
    end.
    """;

    const string secondVirtualSource = """
    program VirtualTwo;
    type TSecondVirtual = class procedure SecondMember; end;
    procedure TSecondVirtual.SecondMember;
    begin
    end;
    var value: TSecondVirtual;
    begin
      value.SecondMember;
    end.
    """;

    await WriteDidOpenAsync(
        input,
        firstSyntheticUri.AbsoluteUri,
        firstVirtualSource,
        version: 1,
        timeout.Token);
    await WriteDidOpenAsync(
        input,
        secondSyntheticUri.AbsoluteUri,
        secondVirtualSource,
        version: 1,
        timeout.Token);
    var firstVirtualOffset =
        firstVirtualSource.IndexOf("value.", StringComparison.Ordinal) + "value.".Length;
    var secondVirtualOffset =
        secondVirtualSource.IndexOf("value.", StringComparison.Ordinal) + "value.".Length;
    await WriteRequestAsync(
        input,
        18,
        "textDocument/completion",
        firstSyntheticUri.AbsoluteUri,
        GetPosition(firstVirtualSource, firstVirtualOffset),
        timeout.Token);
    using var firstVirtualCompletion = await ReadNextResponseAsync(18);
    await WriteRequestAsync(
        input,
        19,
        "textDocument/completion",
        secondSyntheticUri.AbsoluteUri,
        GetPosition(secondVirtualSource, secondVirtualOffset),
        timeout.Token);
    using var secondVirtualCompletion = await ReadNextResponseAsync(19);
    var firstVirtualLabels = GetCompletionLabels(firstVirtualCompletion);
    var secondVirtualLabels = GetCompletionLabels(secondVirtualCompletion);
    Check(
        firstVirtualLabels.Contains("FirstMember") && !firstVirtualLabels.Contains("SecondMember"),
        "First virtual document keeps its own semantic model");
    Check(
        secondVirtualLabels.Contains("SecondMember") && !secondVirtualLabels.Contains("FirstMember"),
        "Second virtual document keeps its own semantic model");
    Console.WriteLine("PASS simultaneous non-file documents over stdio");

    var dependencyDirectory = Path.Combine(Path.GetTempPath(), "PascalABCNet.LanguageServerSmokeTest." + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dependencyDirectory);
    var dependencyFileName = Path.Combine(dependencyDirectory, "LspDependencyA.pas");
    var consumerFileName = Path.Combine(dependencyDirectory, "LspDependencyB.pas");
    var dependencyUri = new Uri(dependencyFileName).AbsoluteUri;
    var consumerUri = new Uri(consumerFileName).AbsoluteUri;

    const string dependencySourceV1 = """
    unit LspDependencyA;
    interface
    type
      TLspDependency = class
        procedure Foo;
      end;
    implementation
    procedure TLspDependency.Foo;
    begin
    end;
    end.
    """;

    const string dependencyBrokenSource = """
    unit LspDependencyA;
    interface
    type
      TLspDependency = class
        procedure
      end;
    implementation
    end.
    """;

    const string dependencySourceV3 = """
    unit LspDependencyA;
    interface
    type
      TLspDependency = class
        procedure Bar;
      end;
    implementation
    procedure TLspDependency.Bar;
    begin
    end;
    end.
    """;

    const string dependencySourceV4 = """
    unit LspDependencyA;
    interface
    type
      TLspDependency = class
        procedure Baz;
      end;
    implementation
    procedure TLspDependency.Baz;
    begin
    end;
    end.
    """;

    const string dependencySourceV5 = """
    unit LspDependencyA;
    interface
    type
      TLspDependency = class
        procedure LongMember;
      end;
    implementation
    procedure TLspDependency.LongMember;
    begin
    end;
    end.
    """;

    const string dependencySourceV6 = """
    unit LspDependencyA;
    interface
    type
      TLspDependency = class
        procedure FinalMember;
      end;
    implementation
    procedure TLspDependency.FinalMember;
    begin
    end;
    end.
    """;

    const string consumerSource = """
    program LspDependencyB;
    uses LspDependencyA;
    var value: TLspDependency;
    begin
      value.Foo;
    end.
    """;

    File.WriteAllText(dependencyFileName, dependencySourceV1);
    File.WriteAllText(consumerFileName, consumerSource);
    await WriteDidOpenAsync(input, dependencyUri, dependencySourceV1, version: 1, timeout.Token);
    await WriteDidOpenAsync(input, consumerUri, consumerSource, version: 1, timeout.Token);

    var dependencyCaretOffset = consumerSource.IndexOf("value.", StringComparison.Ordinal) + "value.".Length;
    var dependencyPosition = GetPosition(consumerSource, dependencyCaretOffset);
    await WriteRequestAsync(input, 5, "textDocument/completion", consumerUri, dependencyPosition, timeout.Token);
    using var initialDependencyCompletion = await ReadNextResponseAsync(5);
    Check(
        GetCompletionLabels(initialDependencyCompletion).Contains("Foo"),
        "LSP consumer initially sees Foo from dependency A");

    File.WriteAllText(dependencyFileName, dependencyBrokenSource);
    await WriteDidChangeAsync(input, dependencyUri, dependencyBrokenSource, version: 2, timeout.Token);
    File.WriteAllText(dependencyFileName, dependencySourceV3);
    await WriteDidChangeAsync(input, dependencyUri, dependencySourceV3, version: 3, timeout.Token);

    await WriteRequestAsync(input, 6, "textDocument/completion", consumerUri, dependencyPosition, timeout.Token);
    using var refreshedDependencyCompletion = await ReadNextResponseAsync(6);
    var refreshedLabels = GetCompletionLabels(refreshedDependencyCompletion);
    Check(refreshedLabels.Contains("Bar"), "LSP consumer sees Bar after burst update of A");
    Check(!refreshedLabels.Contains("Foo"), "LSP consumer drops stale Foo after burst update of A");

    await WriteDidChangeAsync(input, dependencyUri, dependencyBrokenSource, version: 2, timeout.Token);
    await WriteRequestAsync(input, 7, "textDocument/completion", consumerUri, dependencyPosition, timeout.Token);
    using var completionAfterStaleVersion = await ReadNextResponseAsync(7);
    var labelsAfterStaleVersion = GetCompletionLabels(completionAfterStaleVersion);
    Check(labelsAfterStaleVersion.Contains("Bar") && !labelsAfterStaleVersion.Contains("Foo"),
        "Stale LSP document version cannot roll semantic state back");

    var barOffsets = FindAllOffsets(dependencySourceV3, "Bar");
    Check(barOffsets.Count == 2, "Dependency source contains two Bar ranges to update");
    File.WriteAllText(dependencyFileName, dependencySourceV4);
    await WriteDidChangeRangesAsync(
        input,
        dependencyUri,
        version: 4,
        barOffsets.Select(offset =>
        {
            var start = GetPosition(dependencySourceV3, offset);
            var end = GetPosition(dependencySourceV3, offset + "Bar".Length);
            return (start, end, "Baz");
        }).ToArray(),
        timeout.Token);
    await WriteRequestAsync(input, 10, "textDocument/completion", consumerUri, dependencyPosition, timeout.Token);
    using var completionAfterIncrementalChanges = await ReadNextResponseAsync(10);
    var labelsAfterIncrementalChanges = GetCompletionLabels(completionAfterIncrementalChanges);
    Check(labelsAfterIncrementalChanges.Contains("Baz"),
        "LSP consumer sees Baz after incremental range changes in A");
    Check(!labelsAfterIncrementalChanges.Contains("Foo") && !labelsAfterIncrementalChanges.Contains("Bar"),
        "Incremental range changes remove superseded dependency members");

    var firstBazOffset = dependencySourceV4.IndexOf("Baz", StringComparison.Ordinal);
    var sourceAfterFirstVariableLengthChange = string.Concat(
        dependencySourceV4.AsSpan(0, firstBazOffset),
        "LongMember",
        dependencySourceV4.AsSpan(firstBazOffset + "Baz".Length));
    var secondBazOffset = sourceAfterFirstVariableLengthChange.IndexOf("Baz", StringComparison.Ordinal);
    File.WriteAllText(dependencyFileName, dependencySourceV5);
    await WriteDidChangeRangesAsync(
        input,
        dependencyUri,
        version: 5,
        new[]
        {
            (
                GetPosition(dependencySourceV4, firstBazOffset),
                GetPosition(dependencySourceV4, firstBazOffset + "Baz".Length),
                "LongMember"),
            (
                GetPosition(sourceAfterFirstVariableLengthChange, secondBazOffset),
                GetPosition(sourceAfterFirstVariableLengthChange, secondBazOffset + "Baz".Length),
                "LongMember")
        },
        timeout.Token);
    await WriteRequestAsync(input, 11, "textDocument/completion", consumerUri, dependencyPosition, timeout.Token);
    using var completionAfterVariableLengthChanges = await ReadNextResponseAsync(11);
    var labelsAfterVariableLengthChanges = GetCompletionLabels(completionAfterVariableLengthChanges);
    Check(labelsAfterVariableLengthChanges.Contains("LongMember"),
        "Sequential incremental ranges are based on the text produced by the previous change");
    Check(!labelsAfterVariableLengthChanges.Contains("Baz"),
        "Variable-length incremental ranges remove the previous member");

    await WriteDidChangeRangesAsync(
        input,
        dependencyUri,
        version: 6,
        new[] { ((Line: 999, Character: 0), (Line: 999, Character: 1), "corrupt") },
        timeout.Token);
    await WriteRequestAsync(input, 12, "textDocument/completion", consumerUri, dependencyPosition, timeout.Token);
    using var completionAfterInvalidRange = await ReadNextResponseAsync(12);
    Check(GetCompletionLabels(completionAfterInvalidRange).Contains("LongMember"),
        "An invalid incremental range does not corrupt the current document snapshot");

    File.WriteAllText(dependencyFileName, dependencySourceV6);
    await WriteDidChangeAsync(input, dependencyUri, dependencySourceV6, version: 6, timeout.Token);
    await WriteRequestAsync(input, 13, "textDocument/completion", consumerUri, dependencyPosition, timeout.Token);
    using var completionAfterInvalidRangeRecovery = await ReadNextResponseAsync(13);
    var labelsAfterInvalidRangeRecovery = GetCompletionLabels(completionAfterInvalidRangeRecovery);
    Check(labelsAfterInvalidRangeRecovery.Contains("FinalMember") &&
          !labelsAfterInvalidRangeRecovery.Contains("LongMember"),
        "A valid update is accepted after an invalid range with the same version was rejected");
    Console.WriteLine("PASS dependency refresh and burst updates over stdio");
    Console.WriteLine("PASS incremental range synchronization over stdio");

    var chainAFileName = Path.Combine(dependencyDirectory, "LspChainA.pas");
    var chainBFileName = Path.Combine(dependencyDirectory, "LspChainB.pas");
    var chainCFileName = Path.Combine(dependencyDirectory, "LspChainC.pas");
    var chainAUri = new Uri(chainAFileName).AbsoluteUri;
    var chainBUri = new Uri(chainBFileName).AbsoluteUri;
    var chainCUri = new Uri(chainCFileName).AbsoluteUri;

    const string chainASourceV1 = """
    unit LspChainA;
    interface
    type TBase = class procedure OldMember; end;
    implementation
    procedure TBase.OldMember;
    begin
    end;
    end.
    """;

    const string chainASourceV2 = """
    unit LspChainA;
    interface
    type TBase = class procedure NewMember; end;
    implementation
    procedure TBase.NewMember;
    begin
    end;
    end.
    """;

    const string chainBSource = """
    unit LspChainB;
    interface
    uses LspChainA;
    type TDerived = class(TBase) end;
    implementation
    end.
    """;

    const string chainCSource = """
    program LspChainC;
    uses LspChainB;
    var value: TDerived;
    begin
      value.OldMember;
    end.
    """;

    File.WriteAllText(chainAFileName, chainASourceV1);
    File.WriteAllText(chainBFileName, chainBSource);
    File.WriteAllText(chainCFileName, chainCSource);
    await WriteDidOpenAsync(input, chainAUri, chainASourceV1, version: 1, timeout.Token);
    await WriteDidOpenAsync(input, chainBUri, chainBSource, version: 1, timeout.Token);
    await WriteDidOpenAsync(input, chainCUri, chainCSource, version: 1, timeout.Token);

    var chainCaretOffset = chainCSource.IndexOf("value.", StringComparison.Ordinal) + "value.".Length;
    var chainPosition = GetPosition(chainCSource, chainCaretOffset);
    await WriteRequestAsync(input, 8, "textDocument/completion", chainCUri, chainPosition, timeout.Token);
    using var initialChainCompletion = await ReadNextResponseAsync(8);
    Check(GetCompletionLabels(initialChainCompletion).Contains("OldMember"),
        "Transitive LSP consumer initially sees OldMember");

    File.WriteAllText(chainAFileName, chainASourceV2);
    await WriteDidChangeAsync(input, chainAUri, chainASourceV2, version: 2, timeout.Token);
    await WriteRequestAsync(input, 9, "textDocument/completion", chainCUri, chainPosition, timeout.Token);
    using var refreshedChainCompletion = await ReadNextResponseAsync(9);
    var refreshedChainLabels = GetCompletionLabels(refreshedChainCompletion);
    Check(refreshedChainLabels.Contains("NewMember"),
        "Transitive LSP consumer sees NewMember after A changes");
    Check(!refreshedChainLabels.Contains("OldMember"),
        "Transitive LSP consumer drops stale OldMember after A changes");
    Console.WriteLine("PASS transitive dependency refresh over stdio");

    var implementationAFileName = Path.Combine(dependencyDirectory, "LspImplementationA.pas");
    var implementationBFileName = Path.Combine(dependencyDirectory, "LspImplementationB.pas");
    var implementationAUri = new Uri(implementationAFileName).AbsoluteUri;
    var implementationBUri = new Uri(implementationBFileName).AbsoluteUri;

    const string implementationASourceV1 = """
    unit LspImplementationA;
    interface
    type TImplementationDependency = class procedure OldMember; end;
    implementation
    procedure TImplementationDependency.OldMember;
    begin
    end;
    end.
    """;

    const string implementationASourceV2 = """
    unit LspImplementationA;
    interface
    type TImplementationDependency = class procedure NewMember; end;
    implementation
    procedure TImplementationDependency.NewMember;
    begin
    end;
    end.
    """;

    const string implementationBSource = """
    unit LspImplementationB;
    interface
    procedure Touch;
    implementation
    uses LspImplementationA;
    procedure Touch;
    var value: TImplementationDependency;
    begin
      value.OldMember;
    end;
    end.
    """;

    File.WriteAllText(implementationAFileName, implementationASourceV1);
    File.WriteAllText(implementationBFileName, implementationBSource);
    await WriteDidOpenAsync(input, implementationAUri, implementationASourceV1, version: 1, timeout.Token);
    await WriteDidOpenAsync(input, implementationBUri, implementationBSource, version: 1, timeout.Token);

    var implementationCaretOffset =
        implementationBSource.IndexOf("value.", StringComparison.Ordinal) + "value.".Length;
    var implementationPosition = GetPosition(implementationBSource, implementationCaretOffset);
    await WriteRequestAsync(
        input,
        14,
        "textDocument/completion",
        implementationBUri,
        implementationPosition,
        timeout.Token);
    using var initialImplementationCompletion = await ReadNextResponseAsync(14);
    Check(
        GetCompletionLabels(initialImplementationCompletion).Contains("OldMember"),
        "Implementation-only LSP consumer initially sees OldMember");

    File.WriteAllText(implementationAFileName, implementationASourceV2);
    await WriteDidChangeAsync(input, implementationAUri, implementationASourceV2, version: 2, timeout.Token);
    await WriteRequestAsync(
        input,
        15,
        "textDocument/completion",
        implementationBUri,
        implementationPosition,
        timeout.Token);
    using var refreshedImplementationCompletion = await ReadNextResponseAsync(15);
    var refreshedImplementationLabels = GetCompletionLabels(refreshedImplementationCompletion);
    Check(
        refreshedImplementationLabels.Contains("NewMember"),
        "Implementation-only LSP consumer sees NewMember after A changes");
    Check(
        !refreshedImplementationLabels.Contains("OldMember"),
        "Implementation-only LSP consumer drops stale OldMember after A changes");
    Console.WriteLine("PASS implementation uses dependency refresh over stdio");

    File.WriteAllText(dependencyFileName, dependencySourceV1);
    await WriteDidChangeAsync(input, dependencyUri, dependencySourceV3, version: 7, timeout.Token);
    await WriteRequestAsync(input, 16, "textDocument/completion", consumerUri, dependencyPosition, timeout.Token);
    using var completionBeforeDependencyClose = await ReadNextResponseAsync(16);
    var labelsBeforeDependencyClose = GetCompletionLabels(completionBeforeDependencyClose);
    Check(
        labelsBeforeDependencyClose.Contains("Bar") && !labelsBeforeDependencyClose.Contains("Foo"),
        "LSP consumer uses the unsaved dependency model before close");

    await WriteMessageAsync(input, new
    {
        jsonrpc = "2.0",
        method = "textDocument/didClose",
        @params = new { textDocument = new { uri = dependencyUri } }
    }, timeout.Token);
    await WriteRequestAsync(input, 17, "textDocument/completion", consumerUri, dependencyPosition, timeout.Token);
    using var completionAfterDependencyClose = await ReadNextResponseAsync(17);
    var labelsAfterDependencyClose = GetCompletionLabels(completionAfterDependencyClose);
    Check(
        labelsAfterDependencyClose.Contains("Foo"),
        "LSP consumer returns to the dependency model stored on disk after close");
    Check(
        !labelsAfterDependencyClose.Contains("Bar"),
        "LSP consumer drops the unsaved dependency model after close");
    Console.WriteLine("PASS closing an unsaved dependency restores its disk model over stdio");

    foreach (var uri in new[] { implementationBUri, implementationAUri })
    {
        await WriteMessageAsync(input, new
        {
            jsonrpc = "2.0",
            method = "textDocument/didClose",
            @params = new { textDocument = new { uri } }
        }, timeout.Token);
    }

    foreach (var uri in new[] { chainCUri, chainBUri, chainAUri })
    {
        await WriteMessageAsync(input, new
        {
            jsonrpc = "2.0",
            method = "textDocument/didClose",
            @params = new { textDocument = new { uri } }
        }, timeout.Token);
    }

    await WriteMessageAsync(input, new
    {
        jsonrpc = "2.0",
        method = "textDocument/didClose",
        @params = new { textDocument = new { uri = consumerUri } }
    }, timeout.Token);

    await WriteMessageAsync(input, new
    {
        jsonrpc = "2.0",
        method = "textDocument/didClose",
        @params = new { textDocument = new { uri = documentUri } }
    }, timeout.Token);

    foreach (var uri in new[] { firstSyntheticUri.AbsoluteUri, secondSyntheticUri.AbsoluteUri })
    {
        await WriteMessageAsync(input, new
        {
            jsonrpc = "2.0",
            method = "textDocument/didClose",
            @params = new { textDocument = new { uri } }
        }, timeout.Token);
    }

    await WriteMessageAsync(input, new
    {
        jsonrpc = "2.0",
        id = 26,
        method = "shutdown"
    }, timeout.Token);
    using var shutdown = await ReadNextResponseAsync(26);
    Check(shutdown.RootElement.TryGetProperty("result", out var shutdownResult) &&
          shutdownResult.ValueKind == JsonValueKind.Null,
        "shutdown returned null result");

    await WriteMessageAsync(input, new { jsonrpc = "2.0", method = "exit" }, timeout.Token);
    await process.WaitForExitAsync(timeout.Token);
    var errorOutput = await stderrTask.WaitAsync(timeout.Token);
    Check(process.ExitCode == 0, $"Language server exited cleanly. stderr: {errorOutput}");
    Console.WriteLine("PASS shutdown and exit over stdio");
    await CheckShutdownDuringOpenAsync();
    Console.WriteLine("All LSP smoke checks passed.");
}
finally
{
    if (!process.HasExited)
    {
        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync();
    }
    var capturedErrors = await stderrTask;
    if (!string.IsNullOrWhiteSpace(capturedErrors)) Console.Error.WriteLine(capturedErrors);
}

static async Task CheckShutdownDuringOpenAsync()
{
    using var child = Process.Start(new ProcessStartInfo("dotnet")
    {
        ArgumentList = { typeof(Program).Assembly.Location, blockedOpen },
        WorkingDirectory = AppContext.BaseDirectory,
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    })!;
    try
    {
        using var startup = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var input = child.StandardInput.BaseStream;
        var output = child.StandardOutput.BaseStream;
        async Task WaitForMarker(string marker)
        {
            while (await child.StandardError.ReadLineAsync(startup.Token) is string line)
            {
                if (line == marker) return;
                Console.Error.WriteLine(line);
            }
            throw new EndOfStreamException($"Server stopped before '{marker}'.");
        }

        await WaitForMarker("ready");
        await WriteMessageAsync(input, new { jsonrpc = "2.0", id = 1, method = "initialize",
            @params = new { capabilities = new { } } }, startup.Token);
        using var init = await ReadResponseAsync(output, 1, startup.Token);
        await WriteMessageAsync(input, new { jsonrpc = "2.0", method = "initialized", @params = new { } }, startup.Token);
        await WriteDidOpenAsync(input, "file:///C:/Shutdown.pas", "uses School; begin end.", 1, startup.Token);
        await WaitForMarker("analysis blocked");

        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await WriteMessageAsync(input, new { jsonrpc = "2.0", id = 2, method = "shutdown" }, stop.Token);
        using var response = await ReadResponseAsync(output, 2, stop.Token);
        Check(response.RootElement.GetProperty("result").ValueKind == JsonValueKind.Null, "shutdown during didOpen");
        await WriteMessageAsync(input, new { jsonrpc = "2.0", method = "exit" }, stop.Token);
        await child.WaitForExitAsync(stop.Token);
        Check(child.ExitCode == 0, "Clean exit during didOpen");
        Console.WriteLine("PASS shutdown and exit during initial compilation");
    }
    finally
    {
        if (!child.HasExited)
        {
            child.Kill(entireProcessTree: true);
            await child.WaitForExitAsync();
        }
    }
}

static async Task WriteDidOpenAsync(
    Stream stream,
    string documentUri,
    string text,
    int version,
    CancellationToken cancellationToken)
{
    await WriteMessageAsync(stream, new
    {
        jsonrpc = "2.0",
        method = "textDocument/didOpen",
        @params = new
        {
            textDocument = new { uri = documentUri, languageId = "pascal", version, text }
        }
    }, cancellationToken);
}

static async Task WriteDidChangeAsync(
    Stream stream,
    string documentUri,
    string text,
    int version,
    CancellationToken cancellationToken)
{
    await WriteMessageAsync(stream, new
    {
        jsonrpc = "2.0",
        method = "textDocument/didChange",
        @params = new
        {
            textDocument = new { uri = documentUri, version },
            contentChanges = new[] { new { text } }
        }
    }, cancellationToken);
}

static async Task WriteDidChangeRangesAsync(
    Stream stream,
    string documentUri,
    int version,
    IReadOnlyList<((int Line, int Character) Start, (int Line, int Character) End, string Text)> changes,
    CancellationToken cancellationToken)
{
    var contentChanges = changes.Select(change => new
    {
        range = new
        {
            start = new { line = change.Start.Line, character = change.Start.Character },
            end = new { line = change.End.Line, character = change.End.Character }
        },
        text = change.Text
    }).ToArray();

    await WriteMessageAsync(stream, new
    {
        jsonrpc = "2.0",
        method = "textDocument/didChange",
        @params = new
        {
            textDocument = new { uri = documentUri, version },
            contentChanges
        }
    }, cancellationToken);
}

static IReadOnlyList<int> FindAllOffsets(string text, string value)
{
    var offsets = new List<int>();
    for (var offset = text.IndexOf(value, StringComparison.Ordinal);
         offset >= 0;
         offset = text.IndexOf(value, offset + value.Length, StringComparison.Ordinal))
    {
        offsets.Add(offset);
    }

    return offsets;
}

static HashSet<string> GetCompletionLabels(JsonDocument response) =>
    response.RootElement.GetProperty("result").GetProperty("items")
        .EnumerateArray()
        .Select(item => item.GetProperty("label").GetString())
        .Where(label => label is not null)
        .Select(label => label!)
        .ToHashSet(StringComparer.Ordinal);

static async Task WriteRequestAsync(
    Stream stream,
    int id,
    string method,
    string documentUri,
    (int Line, int Character) position,
    CancellationToken cancellationToken,
    string? triggerCharacter = null)
{
    await WriteMessageAsync(stream, new
    {
        jsonrpc = "2.0",
        id,
        method,
        @params = new
        {
            textDocument = new { uri = documentUri },
            position = new { line = position.Line, character = position.Character },
            context = triggerCharacter is null ? null : new { triggerKind = 2, triggerCharacter }
        }
    }, cancellationToken);
}

static async Task WriteMessageAsync(Stream stream, object message, CancellationToken cancellationToken)
{
    var body = JsonSerializer.SerializeToUtf8Bytes(message);
    var header = Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n");
    await stream.WriteAsync(header, cancellationToken);
    await stream.WriteAsync(body, cancellationToken);
    await stream.FlushAsync(cancellationToken);
}

static async Task<JsonDocument> ReadResponseAsync(
    Stream stream,
    int expectedId,
    CancellationToken cancellationToken)
{
    var header = new List<byte>();
    while (header.Count < 4 ||
           header[^4] != '\r' || header[^3] != '\n' ||
           header[^2] != '\r' || header[^1] != '\n')
    {
        var oneByte = new byte[1];
        var read = await stream.ReadAsync(oneByte, cancellationToken);
        if (read == 0)
            throw new EndOfStreamException("Language server closed stdout before sending a response.");
        header.Add(oneByte[0]);
    }

    var headerText = Encoding.ASCII.GetString(header.ToArray());
    var contentLengthLine = headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)
        .Single(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
    var contentLength = int.Parse(contentLengthLine["Content-Length:".Length..].Trim());
    var body = new byte[contentLength];
    var offset = 0;
    while (offset < contentLength)
    {
        var read = await stream.ReadAsync(body.AsMemory(offset, contentLength - offset), cancellationToken);
        if (read == 0)
            throw new EndOfStreamException("Language server closed stdout inside a response.");
        offset += read;
    }

    var response = JsonDocument.Parse(body);
    if (response.RootElement.TryGetProperty("error", out var error))
        throw new InvalidOperationException($"LSP request {expectedId} failed: {error}");
    Check(response.RootElement.GetProperty("id").GetInt32() == expectedId,
        $"Received response for request {expectedId}");
    return response;
}

static (int Line, int Character) GetPosition(string text, int offset)
{
    var line = 0;
    var character = 0;
    for (var index = 0; index < offset; index++)
    {
        if (text[index] == '\n')
        {
            line++;
            character = 0;
        }
        else
        {
            character++;
        }
    }

    return (line, character);
}

static string FindRepositoryRoot(string startDirectory)
{
    for (var directory = new DirectoryInfo(startDirectory); directory is not null; directory = directory.Parent)
    {
        if (Directory.Exists(Path.Combine(directory.FullName, "PascalABCNet.LanguageServer")))
            return directory.FullName;
    }

    throw new DirectoryNotFoundException("Could not locate the PascalABC.NET repository root.");
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException($"Smoke check failed: {message}");
}

public class CountingParser : System.Reflection.DispatchProxy
{
    public PascalABCCompiler.Contracts.Parsers.IParser Inner = null!;
    public string FileName = null!;
    public string? LastSource;
    public int Calls;

    protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args)
    {
        if (method!.Name == "GetCompilationUnit" && args![0] as string == FileName)
        {
            LastSource = args[1] as string;
            Interlocked.Increment(ref Calls);
        }
        return method.Invoke(Inner, args);
    }
}
