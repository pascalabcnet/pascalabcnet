using CodeCompletion;
using Languages.Facade;
using Languages.Pascal;
using PascalABCCompiler.Contracts.CodeCompletion;
using PascalABCCompiler.Contracts.Parsers;

namespace PascalABCNet.LanguageServices;

public sealed class PascalLanguageService : IPascalLanguageService
{
    private const string LibrarySourceDirectoryKey = "%LIBSOURCEDIRECTORY%";
    private static readonly TimeSpan AnalysisDebounce = TimeSpan.FromMilliseconds(200);
    private static readonly SemaphoreSlim SemanticGate = new(1, 1);
    private static readonly List<WeakReference<PascalLanguageService>> Instances = new();

    private readonly string _documentationLanguageIso;
    private readonly ILanguage _language;
    private readonly string _standardLibraryDirectory;
    private readonly CodeCompletionController _controller = new();
    private readonly Dictionary<string, (DomConverter? Module, (DateTime, long) Stamp, DomConverter Headers)>
        _libraryImplementationModels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DocumentState> _states = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PendingAnalysis> _pendingAnalyses = new(StringComparer.Ordinal);
    private readonly object _pendingAnalysesSync = new();

    private sealed class PendingAnalysis(DocumentSnapshot document)
    {
        public DocumentSnapshot Document { get; } = document;
        public CancellationTokenSource Cancellation { get; } = new();
        public int TriggerOffset { get; set; } = -1;
    }

    public PascalLanguageService(string documentationLanguageIso = "en")
        : this(documentationLanguageIso, FindStandardLibraryDirectory())
    {
    }

    public PascalLanguageService(
        string documentationLanguageIso,
        string standardLibraryDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentationLanguageIso);
        ArgumentException.ThrowIfNullOrWhiteSpace(standardLibraryDirectory);
        _documentationLanguageIso = documentationLanguageIso;

        var fullStandardLibraryDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(standardLibraryDirectory));
        _standardLibraryDirectory = fullStandardLibraryDirectory;
        var configuredDirectory = new PascalABCCompiler.CompilerOptions().StandardLibrarySourceDirectory;
        bool configuredLayout = configuredDirectory != null &&
            string.Equals(Path.TrimEndingDirectorySeparator(configuredDirectory), fullStandardLibraryDirectory,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        if (!(configuredLayout && Directory.Exists(fullStandardLibraryDirectory)) &&
            !File.Exists(Path.Combine(fullStandardLibraryDirectory, "PABCSystem.pas")))
        {
            throw new DirectoryNotFoundException(
                $"PascalABC.NET standard library was not found in '{fullStandardLibraryDirectory}'.");
        }

        SemanticGate.Wait();
        try
        {
            _language = PascalLanguageRegistration.RegisterPascalLanguage();
            CodeCompletionBootstrap.Initialize(_documentationLanguageIso);
            _controller.BeforeIntelliSenseReferenceReload += InvalidateCachedAnalysis;
            lock (Instances)
            {
                Instances.RemoveAll(reference => !reference.TryGetTarget(out _));
                Instances.Add(new WeakReference<PascalLanguageService>(this));
            }
            CodeCompletionController.StandartDirectories[LibrarySourceDirectoryKey] =
                fullStandardLibraryDirectory;
        }
        finally
        {
            SemanticGate.Release();
        }
    }

    public DocumentStorage Documents { get; } = new();
    private int warmupStarted;

    public void StartBackgroundWarmup()
    {
        if (Interlocked.Exchange(ref warmupStarted, 1) != 0) return;
        _ = WarmupAsync();
    }

    private async Task WarmupAsync()
    {
        try
        {
            // Let an initial didOpen win the gate if the IDE is still restoring tabs.
            await Task.Delay(100).ConfigureAwait(false);
            await ExecuteSerializedAsync(() =>
            {
                if (Documents.GetOpenDocuments().Count != 0) return false;
                var options = CodeCompletionController.comp.CompilerOptions;
                var previous = options.SourceFileName;
                try
                {
                    var path = Path.Combine(Path.GetTempPath(), "__pabc_warmup_" + Guid.NewGuid().ToString("N") + ".pas");
                    return new CodeCompletionController().CompileOpenDocument(path, "begin end.", publishModule: false).is_compiled;
                }
                finally { options.SourceFileName = previous; }
            }, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("IntelliSense warmup: " + error.Message);
        }
    }

    public bool ManualPackageRestore { get; set; }
    private bool explicitPackageRestore;
    private readonly HashSet<string> packageRestoreRequired = new(StringComparer.Ordinal);
    public event Action<string, bool>? PackageRestoreRequiredChanged;
    public bool BackgroundEditorHints { get; set; }
    public event Action<string, int>? EditorModelReady;

    public Task<PackagePreparationResult> RestoreDocumentPackagesAsync(string documentId, CancellationToken token) =>
        PrepareDocumentPackagesAsync(documentId, true, token);

    public Task<PackagePreparationResult> PrepareDocumentPackagesAsync(string documentId, bool download, CancellationToken token) =>
        ExecuteSerializedAsync(() =>
        {
            if (!Documents.TryGet(documentId, out var document) || document is null)
                return new PackagePreparationResult(false, null);
            explicitPackageRestore = download;
            try
            {
                var converter = CompileAndStore(document);
                // The click grants downloads to this graph, not to other open
                // programs that may be reanalysed as dependents afterwards.
                explicitPackageRestore = false;
                _controller.RestorePackagesAutomatically = !ManualPackageRestore;
                RecompileOpenDependents(document);
                var error = converter.LastConversionError;
                return new PackagePreparationResult(!packageRestoreRequired.Contains(documentId) &&
                    error is not PascalABCCompiler.Errors.PackageRestoreFailed,
                    error is PascalABCCompiler.Errors.PackageRestoreFailed ? error.ToString() : null);
            }
            finally
            {
                explicitPackageRestore = false;
                _controller.RestorePackagesAutomatically = !ManualPackageRestore;
            }
        }, token);

    private void SetPackageRestoreRequired(string id, bool required)
    {
        bool changed = required ? packageRestoreRequired.Add(id) : packageRestoreRequired.Remove(id);
        if (changed) PackageRestoreRequiredChanged?.Invoke(id, required);
    }

    public Task<DocumentAnalysis> OpenOrUpdateDocumentAsync(
        string documentId,
        string fileName,
        string text,
        int? version = null,
        CancellationToken cancellationToken = default)
    {
        ValidateDocument(documentId, fileName, text);

        return ExecuteSerializedAsync(() =>
        {
            var document = Documents.Set(documentId, fileName, text, version);
            var domConverter = CompileAndStore(document);

            RecompileOpenDependents(document);

            return new DocumentAnalysis(
                documentId,
                version,
                domConverter.is_compiled,
                domConverter.LastConversionError?.ToString());
        }, cancellationToken);
    }

    public Task<bool> CloseDocumentAsync(
        string documentId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);

        return ExecuteSerializedAsync(() =>
        {
            CancelPendingAnalysis(documentId);
            Documents.TryGet(documentId, out var document);
            _states.Remove(documentId);
            SetPackageRestoreRequired(documentId, false);
            if (document != null)
                CodeCompletionController.InvalidateSemanticHover(document.FileName);
            var removed = Documents.Remove(documentId);

            if (document is not null)
                RestoreClosedDocumentFromDisk(document);

            return removed;
        }, cancellationToken);
    }

    public Task QueueDocumentUpdateAsync(
        string documentId,
        string fileName,
        string text,
        int? version = null,
        CancellationToken cancellationToken = default)
    {
        ValidateDocument(documentId, fileName, text);

        cancellationToken.ThrowIfCancellationRequested();
        if (Documents.TryGet(documentId, out var currentDocument) && currentDocument is not null &&
            currentDocument.Version is int currentVersion && version is int incomingVersion &&
            incomingVersion <= currentVersion)
            return Task.CompletedTask;

        // The text must be visible to positional requests even while the previous
        // version is being analysed. The mutable state stays behind SemanticGate.
        var document = Documents.Set(documentId, fileName, text, version);
        if (BackgroundEditorHints && currentDocument != null)
        {
            // Replace the waiting version before taking the analysis gate. An
            // in-flight DOM may finish, but its semantic work is already obsolete.
            HoverService.DocumentEdited(fileName, null);
            ScheduleAnalysis(document);
            return Task.CompletedTask;
        }
        var update = ExecuteSerializedAsync(() =>
        {
            if (!Documents.TryGet(documentId, out var latest) || !ReferenceEquals(document, latest))
                return true;

            if (_states.TryGetValue(documentId, out var state))
            {
                HoverService.DocumentEdited(fileName, state.DomConverter);
                _states[documentId] = state with
                {
                    Document = document,
                    IsStale = true,
                    IsDirty = true,
                    IsCompletionEdit = false
                };
                ScheduleAnalysis(document);
            }
            else
            {
                CodeCompletionController.InvalidateSemanticHover(fileName);
                var domConverter = CompileAndStore(document);
                RecompileOpenDependents(document);
            }

            return true;
        }, CancellationToken.None);
        return currentDocument != null && !update.IsCompleted ? Task.CompletedTask : update;
    }

    private void RememberTrigger(string id, int caret, char trigger)
    {
        if (!BackgroundEditorHints) return;
        lock (_pendingAnalysesSync)
        {
            if (!_pendingAnalyses.TryGetValue(id, out var pending)) return;
            var text = pending.Document.Text;
            if (caret > 1 && caret <= text.Length && text[caret - 1] == trigger)
                pending.TriggerOffset = caret - 1;
        }
    }

    public IReadOnlyList<CompletionItem>? TryPreviousMembers(string documentId, int caretOffset)
    {
        RememberTrigger(documentId, caretOffset, '.');
        if (!Documents.TryGet(documentId, out var doc) || doc == null || caretOffset <= 1 ||
            caretOffset > doc.Text.Length || doc.Text[caretOffset - 1] != '.') return null;
        HintTrace.Mark("previous members");
        var symbols = SemanticWorker.PreviousMembers(doc.FileName, doc.Text, caretOffset - 1);
        HintTrace.Mark(symbols == null ? "previous miss" : "previous hit");
        return symbols == null ? null : CreateCompletionItems(new List<CompletionItem>(), symbols);
    }

    public SignatureHelpInfo? TryPreviousSignature(string documentId, int caretOffset)
    {
        RememberTrigger(documentId, caretOffset, '(');
        if (!Documents.TryGet(documentId, out var doc) || doc == null || caretOffset <= 1 ||
            caretOffset > doc.Text.Length || doc.Text[caretOffset - 1] != '(') return null;
        HintTrace.Mark("previous signature");
        var help = SemanticWorker.PreviousSignature(doc.FileName, doc.Text, caretOffset - 1);
        HintTrace.Mark(help == null ? "previous miss" : "previous hit");
        return help == null ? null : FormatSignature(help);
    }

    private static SignatureHelpInfo FormatSignature(SignatureHelpResult result) =>
        new(result.Signatures.Select(SymbolDescriptionParser.ParseSignature).ToArray(),
            result.DefaultIndex, result.CurrentParameter, result.ParameterCount);

    public bool AnalysisBusy => SemanticGate.CurrentCount == 0;

    public Task<IReadOnlyList<CompletionItem>> GetCompletionAfterDotAsync(
        string documentId,
        int caretOffset,
        CancellationToken cancellationToken = default)
    {
        return GetCompletionAsync(documentId, caretOffset, cancellationToken);
    }

    public Task<IReadOnlyList<CompletionItem>> GetCompletionAsync(
        string documentId,
        int caretOffset,
        CancellationToken cancellationToken = default,
        bool triggeredBySpace = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!triggeredBySpace) RememberTrigger(documentId, caretOffset, '.');
        if (!triggeredBySpace && AnalysisBusy && TryPreviousMembers(documentId, caretOffset) is { } previousItems)
            return Task.FromResult(previousItems);
        return ExecuteSerializedAsync<IReadOnlyList<CompletionItem>>(() =>
        {
            Documents.TryGet(documentId, out var currentDocument);
            var currentText = currentDocument?.Text;
            bool afterNew = currentText != null && caretOffset >= 4 && caretOffset <= currentText.Length &&
                currentText[caretOffset - 1] == ' ' &&
                _language.LanguageIntellisenseSupport.TestForKeyword(currentText, caretOffset - 2) == KeywordKind.New;
            if (triggeredBySpace && !afterNew)
                return Array.Empty<CompletionItem>();

            if (currentDocument != null && caretOffset > 0 && caretOffset <= currentDocument.Text.Length &&
                currentDocument.Text[caretOffset - 1] == '.')
                return CompleteAfterDot(currentDocument, caretOffset);

            // A newly typed word does not move declarations before it. Query the
            // previous scope at the insertion point while background analysis catches up.
            int scopeOffset = caretOffset;
            DocumentState? state = null;
            if (!afterNew && currentDocument != null && caretOffset > 0 && caretOffset <= currentDocument.Text.Length &&
                _states.TryGetValue(documentId, out var previous) && previous.IsDirty)
            {
                var textNow = currentDocument.Text;
                int start = caretOffset;
                while (start > 0 && (char.IsLetterOrDigit(textNow[start - 1]) || textNow[start - 1] == '_')) start--;
                if (start < caretOffset && (start == 0 || char.IsWhiteSpace(textNow[start - 1])) &&
                    previous.AnalyzedText.Length == textNow.Length - (caretOffset - start) &&
                    previous.AnalyzedText.AsSpan(0, start).SequenceEqual(textNow.AsSpan(0, start)) &&
                    previous.AnalyzedText.AsSpan(start).SequenceEqual(textNow.AsSpan(caretOffset)))
                {
                    state = GetCurrentCompletionModel(documentId);
                    if (state != null) scopeOffset = start;
                }
            }
            state ??= BackgroundEditorHints ? ReadyModel(documentId) : GetCompiledState(documentId);
            if (!BackgroundEditorHints && (state is null || state.IsStale) &&
                currentDocument != null && afterNew && !_controller.PackageRestoreRequired)
            {
                var analysis = currentDocument.Text.Insert(caretOffset, "object");
                var recovered = _controller.Compile(currentDocument.FileName, analysis);
                if (recovered.is_compiled)
                    state = new DocumentState(currentDocument, recovered,
                        GetDirectDependencies(recovered), 0, true, false, null);
            }
            else if (!BackgroundEditorHints && state is null && currentDocument != null && !_controller.PackageRestoreRequired &&
                caretOffset >= 0 && caretOffset <= currentDocument.Text.Length)
            {
                // Supply a scope for an empty document or its first identifier.
                // Filtering still uses the original text and caret.
                var prefix = currentDocument.Text[..caretOffset];
                var analysis = prefix.Trim().All(c => char.IsLetterOrDigit(c) || c == '_')
                    ? "begin end." : prefix;
                var recovered = _controller.CompileCompletionPrefix(currentDocument.FileName, analysis, analysis.Length);
                if (recovered?.is_compiled == true)
                    state = new DocumentState(currentDocument, recovered,
                        GetDirectDependencies(recovered), 0, true, false, null);
            }
            if (state is null)
                return Array.Empty<CompletionItem>();

            var text = BackgroundEditorHints && currentDocument != null ? currentDocument.Text : state.Document.Text;
            if (BackgroundEditorHints && state.AnalyzedText != text)
            {
                var mapped = HoverService.MapUnchangedLine(state.AnalyzedText, text, caretOffset);
                scopeOffset = mapped >= 0 ? mapped : Math.Min(caretOffset, state.AnalyzedText.Length);
            }
            if (caretOffset < 0 || caretOffset > text.Length)
                throw new ArgumentOutOfRangeException(nameof(caretOffset));

            var position = TextCoordinates.GetPosition(text, caretOffset);
            var textBeforeCaret = text[..caretOffset];
            var items = new List<CompletionItem>();
            if (afterNew)
            {
                var contextAfterNew = new CompletionTriggerContext { SpaceAfterNew = true };
                var expressionText = CompletionExpressionService.Analyze(
                    textBeforeCaret.TrimEnd(' ').Length, textBeforeCaret, position.Line, position.Character,
                    _language.LanguageIntellisenseSupport, contextAfterNew, KeywordKind.New).ExpressionText;
                var expression = expressionText is null ? null : CompletionExpressionService.Parse(
                    _language.Parser, state.Document.FileName, expressionText, contextAfterNew).Expression;
                var types = state.DomConverter.GetTypes(expression, position.Line, position.Character, out var selectedType);
                return CreateCompletionItems(items, types, selectedType);
            }

            if (caretOffset == 0)
            {
                items.AddRange(CodeCompletionNameHelper.Helper.GetKeywords().Select(keywordText =>
                    new CompletionItem(keywordText, null, null, "Keyword")));
                var rootSymbols = CompletionSymbolService.GetSymbolsByFirstCharacter(
                    state.DomConverter,
                    position.Line,
                    position.Character,
                    typeExpected: false,
                    namespaceExpected: false,
                    pattern: string.Empty,
                    smartIntellisense: true,
                    namespaceVisibleRange: 0);
                return CreateCompletionItems(items, rootSymbols);
            }

            var context = new CompletionTriggerContext { CtrlSpace = true };
            var expressionInfo = CompletionExpressionService.AnalyzeAtCaret(
                caretOffset,
                textBeforeCaret,
                position.Line,
                position.Character,
                _language.LanguageIntellisenseSupport,
                context,
                KeywordKind.None);
            var symbols = GetCompletionSymbols(
                state,
                scopeOffset == caretOffset ? position : TextCoordinates.GetPosition(state.AnalyzedText, scopeOffset),
                textBeforeCaret,
                caretOffset,
                context,
                expressionInfo,
                items);

            if (string.IsNullOrEmpty(expressionInfo.Pattern))
                return CreateCompletionItems(items, symbols);

            var comparison = _language.CaseSensitive
                ? StringComparison.Ordinal
                : StringComparison.OrdinalIgnoreCase;
            items.RemoveAll(item => !item.Label.StartsWith(expressionInfo.Pattern, comparison));
            return CreateCompletionItems(items, symbols, prefix: expressionInfo.Pattern, comparison: comparison);
        }, cancellationToken);
    }

    private IReadOnlyList<CompletionItem> CompleteAfterDot(DocumentSnapshot document, int caretOffset)
    {
        var text = document.Text;
        var dotOffset = caretOffset - 1;
        var position = TextCoordinates.GetPosition(text, caretOffset);
        var textBeforeCaret = text[..caretOffset];
        var context = new CompletionTriggerContext { DotPressed = true };
        var expressionInfo = CompletionExpressionService.AnalyzeAtCaret(caretOffset, textBeforeCaret,
            position.Line, position.Character, _language.LanguageIntellisenseSupport, context, KeywordKind.None);
        var parsed = CompletionExpressionService.Parse(_language.Parser, document.FileName,
            expressionInfo.ExpressionText, context);
        if (parsed.ShouldAbortCompletion || parsed.Expression is null)
            return Array.Empty<CompletionItem>();

        SymInfo[]? FindMembers(DomConverter converter, TextPosition lookupPosition)
        {
            var result = CompletionSymbolService.GetSymbols(converter, lookupPosition.Line, lookupPosition.Character,
                context, _language.CaseSensitive, expressionInfo.ExpressionText,
                expressionInfo.CtrlOrShiftSpaceAfterDot, expressionInfo.InsidePatternWithDots,
                expressionInfo.Pattern, parsed.Expression, expressionInfo.Keyword,
                smartIntellisense: true, namespaceVisibleRange: 0);
            return result.ShouldAbortCompletion ? null : result.Symbols;
        }

        var state = GetCompletionModel(document, dotOffset, '.', out var modelOffset);
        HintTrace.Mark(state == null ? "DOM unavailable" : "DOM available");
        if (state == null && _states.TryGetValue(document.DocumentId, out var pending) &&
            (pending.IsDirty || BackgroundEditorHints && pending.AnalyzedText != text) &&
            TryPreviousMembers(document.DocumentId, caretOffset) is { } previous)
            return previous;
        SymInfo[]? symbols = state is null ? null :
            FindMembers(state.DomConverter, TextCoordinates.GetPosition(state.AnalyzedText,
                state.AnalyzedText == text ? caretOffset : modelOffset));
        if (BackgroundEditorHints)
        {
            if (symbols is not { Length: > 0 } && state?.AnalyzedText != text &&
                TryPreviousMembers(document.DocumentId, caretOffset) is { } provisional)
                return provisional;
            return CreateCompletionItems(new List<CompletionItem>(), symbols);
        }
        if (symbols is not { Length: > 0 } && !packageRestoreRequired.Contains(document.DocumentId))
        {
            HintTrace.Mark("prefix start");
            var prefix = _controller.CompileCompletionPrefix(document.FileName, text, dotOffset);
            HintTrace.Mark("prefix end");
            if (prefix?.is_compiled == true)
            {
                symbols = FindMembers(prefix, position);
                HintTrace.Mark("prefix semantics");
                if (symbols is not { Length: > 0 } && CodeCompletionController.ApplyDeferredSemanticCorrection(prefix))
                    symbols = FindMembers(prefix, position);
            }
        }

        if (symbols is not { Length: > 0 } && (state is null || state.IsStale))
        {
            HintTrace.Mark("full analysis request");
            var full = GetCompiledState(document.DocumentId);
            if (full is { IsStale: false })
                symbols = FindMembers(full.DomConverter, position);
            else if (full != null && full.DomConverter.is_compiled &&
                (full.AnalyzedText == text || IsLocalCompletionEdit(full.AnalyzedText, text, dotOffset, '.')))
            {
                // Refresh may fail because an open dependency is being edited.
                // Its last successful model still describes this receiver.
                symbols = FindMembers(full.DomConverter, TextCoordinates.GetPosition(full.AnalyzedText,
                    full.AnalyzedText == text ? caretOffset : dotOffset));
            }

            if (symbols is not { Length: > 0 } && (full is null || full.IsStale) &&
                !packageRestoreRequired.Contains(document.DocumentId))
            {
                var analysis = text.Remove(dotOffset, 1).Insert(dotOffset, " ");
                var recovered = _controller.CompileOpenDocument(document.FileName, analysis, publishModule: false);
                if (recovered.is_compiled)
                    symbols = FindMembers(recovered, position);
            }
        }

        return CreateCompletionItems(new List<CompletionItem>(), symbols);
    }

    private DocumentState? GetCompletionModel(DocumentSnapshot document, int triggerOffset, char trigger, out int modelOffset)
    {
        modelOffset = triggerOffset;
        if (BackgroundEditorHints)
        {
            var ready = ReadyModel(document.DocumentId);
            if (ready == null || ready.AnalyzedText == document.Text) return ready;
            // A newly inserted line has no exact match in the old text. Use
            // its enclosing scope, just as the isolated background model does.
            modelOffset = ready.DomConverter.PreviousCompletionOffset(document.Text, triggerOffset, trigger);
            return ready;
        }
        // Prefix recovery also reads cached units. Refresh pending imports first,
        // otherwise even a successful lookup may return members of an old base class.
        if (_states.TryGetValue(document.DocumentId, out var current) &&
            _states.Values.Any(other => other.IsDirty && other != current))
        {
            var dependencies = new HashSet<string>(current.Dependencies, StringComparer.OrdinalIgnoreCase);
            var visited = new HashSet<string>(StringComparer.Ordinal) { document.DocumentId };
            while (true)
            {
                var next = _states.Values.FirstOrDefault(unit =>
                    !visited.Contains(unit.Document.DocumentId) &&
                    dependencies.Contains(NormalizeFileName(unit.Document.FileName)));
                if (next == null)
                    break;
                visited.Add(next.Document.DocumentId);
                dependencies.UnionWith(next.Dependencies);
            }
            visited.Remove(document.DocumentId);
            EnsureDirtyDocumentsFresh(visited);
        }
        var state = GetCurrentCompletionModel(document.DocumentId);
        if (state is null)
            return null;
        if (state.AnalyzedText != document.Text &&
            !IsLocalCompletionEdit(state.AnalyzedText, document.Text, triggerOffset, trigger))
        {
            // A cross-procedure edit only permits this positional query. Do not
            // mark the entire document as a local completion edit.
            return state.DomConverter.TryGetCompletionOffset(document.Text, triggerOffset, trigger, out modelOffset)
                ? state : null;
        }
        if (state.IsDirty && !state.IsCompletionEdit)
        {
            _states[document.DocumentId] = state = state with { IsCompletionEdit = true };
        }
        return state;
    }

    private DocumentState? ReadyModel(string documentId) =>
        _states.TryGetValue(documentId, out var state) && state.DomConverter.is_compiled &&
        !packageRestoreRequired.Contains(documentId) ? state : null;

    private DocumentState? GetCurrentCompletionModel(string documentId, bool requireCompletionEdit = false)
    {
        _controller.RefreshReferenceAssemblies();
        return _states.TryGetValue(documentId, out var state) &&
            (!requireCompletionEdit || state.IsCompletionEdit) && CanReuseCompletionModel(state) ? state : null;
    }

    private bool CanReuseCompletionModel(DocumentState state) =>
        state.DomConverter.is_compiled && !packageRestoreRequired.Contains(state.Document.DocumentId) &&
        !_states.Values.Any(other => other.IsDirty && other.Document.DocumentId != state.Document.DocumentId) &&
        !state.SourceStamps.Any(pair => ReadSourceStamp(pair.Key) != pair.Value);

    private static bool IsLocalCompletionEdit(string analyzed, string current, int triggerOffset, char trigger)
    {
        // All text before the receiver's trigger and beyond the edited selector/arguments must agree.
        if (triggerOffset > analyzed.Length ||
            !analyzed.AsSpan(0, triggerOffset).SequenceEqual(current.AsSpan(0, triggerOffset)))
            return false;

        int oldEnd = analyzed.Length;
        int newEnd = current.Length;
        while (oldEnd > triggerOffset && newEnd > triggerOffset && analyzed[oldEnd - 1] == current[newEnd - 1])
        {
            oldEnd--;
            newEnd--;
        }

        return IsCompletionFragment(analyzed.AsSpan(triggerOffset, oldEnd - triggerOffset), trigger) &&
            IsCompletionFragment(current.AsSpan(triggerOffset, newEnd - triggerOffset), trigger);
    }

    private static bool IsCompletionFragment(ReadOnlySpan<char> fragment, char trigger)
    {
        if (fragment.IsEmpty)
            return true;
        if (fragment[0] != trigger)
            return false;
        if (trigger == '(')
        {
            if (fragment[^1] == ';')
                fragment = fragment[..^1];
            return fragment.IndexOfAny('\r', '\n', ';') < 0;
        }
        foreach (char ch in fragment)
            if (ch != '.' && ch != '_' && !char.IsLetterOrDigit(ch))
                return false;
        return true;
    }

    private IReadOnlyList<CompletionItem> CreateCompletionItems(
        List<CompletionItem> items,
        SymInfo[]? symbols,
        SymInfo? selectedSymbol = null, string? prefix = null, StringComparison comparison = StringComparison.Ordinal)
    {
        if (symbols is not null)
        {
            _language.LanguageIntellisenseSupport.RenameOrExcludeSpecialNames(symbols);
            items.AddRange(symbols
                .Where(symbol => symbol is not null && !symbol.not_include)
                .Where(symbol => prefix == null || CompletionLabel(symbol).StartsWith(prefix, comparison))
                .Select(symbol => CreateCompletionItem(symbol) with { Preselect = ReferenceEquals(symbol, selectedSymbol) }));
        }

        if (selectedSymbol is null)
            return items.DistinctBy(item => (item.Label.ToUpperInvariant(), item.Kind)).ToArray();

        return items
            .GroupBy(item => (item.Label.ToUpperInvariant(), item.Kind))
            .Select(group => group.FirstOrDefault(item => item.Preselect) ?? group.First())
            .ToArray();
    }

    private SymInfo[]? GetCompletionSymbols(
        DocumentState state,
        TextPosition position,
        string textBeforeCaret,
        int caretOffset,
        CompletionTriggerContext context,
        CompletionExpressionInfo expressionInfo,
        List<CompletionItem> items)
    {
        if (context.DotPressed || expressionInfo.InsidePatternWithDots)
        {
            var parseResult = CompletionExpressionService.Parse(
                _language.Parser,
                state.Document.FileName,
                expressionInfo.ExpressionText,
                context);
            if (parseResult.ShouldAbortCompletion || parseResult.Expression is null)
                return null;

            var result = CompletionSymbolService.GetSymbols(
                state.DomConverter,
                position.Line,
                position.Character,
                context,
                _language.CaseSensitive,
                expressionInfo.ExpressionText,
                expressionInfo.CtrlOrShiftSpaceAfterDot,
                expressionInfo.InsidePatternWithDots,
                expressionInfo.Pattern,
                parseResult.Expression,
                expressionInfo.Keyword,
                smartIntellisense: true,
                namespaceVisibleRange: 0);
            return result.ShouldAbortCompletion ? null : result.Symbols;
        }

        var pattern = expressionInfo.Pattern ?? string.Empty;
        var prefixStart = caretOffset - pattern.Length;
        var keyword = prefixStart > 0
            ? _language.LanguageIntellisenseSupport.TestForKeyword(textBeforeCaret, prefixStart - 1)
            : KeywordKind.None;

        if (_language.LanguageIntellisenseSupport.IsDefinitionIdentifierAfterKeyword(keyword))
            return null;

        var typeExpected = keyword == KeywordKind.New ||
                           _language.LanguageIntellisenseSupport.IsTypeAfterKeyword(keyword);
        var namespaceExpected = _language.LanguageIntellisenseSupport.IsNamespaceAfterKeyword(keyword);
        if (!namespaceExpected)
        {
            var keywords = typeExpected
                ? CodeCompletionNameHelper.Helper.GetTypeKeywords()
                : CodeCompletionNameHelper.Helper.GetKeywords();
            items.AddRange(keywords.Select(keywordText =>
                new CompletionItem(keywordText, null, null, "Keyword")));
        }

        if (namespaceExpected)
            return GetNamespaceSymbols(state.DomConverter);

        return CompletionSymbolService.GetSymbolsByFirstCharacter(
            state.DomConverter,
            position.Line,
            position.Character,
            typeExpected,
            namespaceExpected,
            pattern,
            smartIntellisense: true,
            namespaceVisibleRange: 0);
    }

    private static SymInfo[] GetNamespaceSymbols(DomConverter domConverter)
    {
        var symbols = new List<SymInfo>();
        if (DomConverter.standard_units is not null)
            symbols.AddRange(DomConverter.standard_units.Where(symbol => symbol is not null));

        var names = domConverter.visitor.entry_scope?.GetNamesInAllTopScopes(true, null, false);
        if (names is not null)
        {
            symbols.AddRange(names.Where(symbol =>
                symbol is not null &&
                symbol.kind == SymbolKind.Namespace &&
                !symbol.IsUnitNamespace));
        }

        return symbols.ToArray();
    }

    private static string CompletionLabel(SymInfo symbol) => symbol.aliasName ?? symbol.addit_name ?? symbol.name;

    private static CompletionItem CreateCompletionItem(SymInfo symbol)
    {
        var (detail, documentation) = SymbolDescriptionParser.Split(symbol.description ?? string.Empty);
        var label = CompletionLabel(symbol);
        // Match the historical IDE's symbol classification at this boundary.
        // LSP/UI consumers receive a flag and do not parse localized descriptions.
        bool extension = symbol.kind == SymbolKind.Method && symbol.description is not null &&
            symbol.description.Contains("(" + PascalABCCompiler.StringResources.Get("CODE_COMPLETION_EXTENSION"), StringComparison.Ordinal);
        return new CompletionItem(label, detail, documentation, symbol.kind.ToString(), extension);
    }

    private static bool CanUseHoverPosition(string analyzed, string current, int offset)
    {
        if (ReferenceEquals(analyzed, current))
            return true;

        // The DOM resolves scopes by line and column. Keep the entire prefix through
        // the name stable, but allow unfinished arguments and edits further down.
        static bool IsNameChar(char ch) => ch == '_' || char.IsLetterOrDigit(ch);
        int end = offset + 1;
        while (end < current.Length && IsNameChar(current[end]))
            end++;
        if (analyzed.AsSpan().StartsWith(current.AsSpan(0, end)) &&
            (end == analyzed.Length || !IsNameChar(analyzed[end])))
            return true;

        // A newly typed selector can still use the unchanged receiver's scope.
        int start = offset;
        while (start > 0 && IsNameChar(current[start - 1]))
            start--;
        return start > 0 && current[start - 1] == '.' &&
            IsLocalCompletionEdit(analyzed, current, start - 1, '.');
    }

    public HoverInfo? TryPreviousHover(string documentId, int offset, bool allowPreviousDom = false)
    {
        if (!Documents.TryGet(documentId, out var current) || current == null)
            return null;
        HintTrace.Mark("previous hover");
        var description = HoverService.GetPendingDescription(current.FileName, current.Text, offset)
            ?? (allowPreviousDom || AnalysisBusy ? SemanticWorker.PreviousHover(current.FileName, current.Text, offset) : null);
        HintTrace.Mark(description == null ? "previous miss" : "previous hit");
        return string.IsNullOrWhiteSpace(description) ? null : new HoverInfo(description);
    }

    public Task<HoverInfo?> GetHoverAsync(
        string documentId,
        int offset,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // DocumentStorage is synchronized. Never touch _states or the DOM outside SemanticGate.
        if (TryPreviousHover(documentId, offset) is { } previous)
            return Task.FromResult<HoverInfo?>(previous);

        return ExecuteSerializedAsync(() =>
        {
            // Hover reads the last completed analysis. Queued edits are handled by
            // AnalyzeAfterDebounceAsync; a request must never flush that queue.
            if (!_states.TryGetValue(documentId, out var state) ||
                !Documents.TryGet(documentId, out var current) || current == null ||
                offset < 0 || offset >= current.Text.Length)
                return null;

            var source = current.Text;
            if (!CanUseHoverPosition(state.AnalyzedText, source, offset))
            {
                offset = HoverService.MapUnchangedLine(state.AnalyzedText, source, offset);
                if (offset < 0) return null;
                source = state.AnalyzedText;
            }
            var position = TextCoordinates.GetPosition(source, offset);
            var description = HoverService.GetDescription(
                _language,
                state.DomConverter,
                state.Document.FileName,
                source,
                offset,
                position.Line,
                position.Character);

            return string.IsNullOrWhiteSpace(description) ? null : new HoverInfo(description);
        }, cancellationToken);
    }

    public Task<IReadOnlyList<NavigationTarget>> GetNavigationAsync(string documentId, int offset,
        bool implementation, CancellationToken cancellationToken = default)
    {
        return ExecuteSerializedAsync<IReadOnlyList<NavigationTarget>>(() =>
        {
            var state = GetCompiledState(documentId);
            if (state is null) return Array.Empty<NavigationTarget>();
            var position = TextCoordinates.GetPosition(state.Document.Text, offset);
            var full = _language.LanguageIntellisenseSupport.FindExpressionFromAnyPosition(offset,
                state.Document.Text, position.Line, position.Character, out var keyword, out var shortExpression);
            // Same expression and DOM APIs as historical Ctrl-click; no second semantic analyzer.
            foreach (var candidate in new[] { full, shortExpression }.Distinct())
            {
                if (string.IsNullOrWhiteSpace(candidate)) continue;
                var expression = _language.Parser.GetExpression("test.pas", candidate.Replace("^", ""),
                    new List<PascalABCCompiler.Errors.Error>(), new List<PascalABCCompiler.Errors.CompilerWarning>());
                if (expression is null) continue;
                var positions = implementation
                    ? state.DomConverter.GetRealization(expression, position.Line, position.Character, keyword)
                    : state.DomConverter.GetDefinition(expression, position.Line, position.Character, keyword, false);
                if (implementation && positions.Count == 0)
                {
                    // Standard modules are normally analyzed interface-only for completion.
                    // Load their implementation only for an explicit navigation request.
                    var definitions = state.DomConverter.GetDefinition(expression,
                        position.Line, position.Character, keyword, false);
                    foreach (var definition in definitions)
                    {
                        if (definition.file_name is null || definition.line <= 0 || definition.column <= 0 ||
                            !Path.GetFullPath(definition.file_name).StartsWith(
                                _standardLibraryDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                            !File.Exists(definition.file_name)) continue;
                        // Navigation needs declaration/implementation pairs, not semantic analysis of every body.
                        var module = CodeCompletionController.comp_modules[definition.file_name] as DomConverter;
                        var stamp = ReadSourceStamp(definition.file_name);
                        if (!_libraryImplementationModels.TryGetValue(definition.file_name, out var cached) ||
                            !ReferenceEquals(module, cached.Module) || stamp != cached.Stamp)
                        {
                            var headers = _controller.CompileNavigationHeaders(definition.file_name);
                            if (!headers.is_compiled) continue;
                            _libraryImplementationModels[definition.file_name] = cached = (module, stamp, headers);
                        }
                        positions.AddRange(cached.Headers.GetRealization(expression,
                            definition.line - 1, definition.column - 1,
                            KeywordKind.Function));
                    }
                }
                var targets = positions.Where(item => item.line > 0 && item.column > 0 &&
                    (item.file_name is not null || item.from_metadata && !string.IsNullOrEmpty(item.metadata)))
                    .Select(item => new NavigationTarget(item.file_name, item.line - 1, item.column - 1,
                        item.from_metadata ? item.full_metadata_title ?? item.metadata_title : null,
                        item.from_metadata ? item.metadata : null)).Distinct().ToArray();
                if (targets.Length > 0) return targets;
            }
            return Array.Empty<NavigationTarget>();
        }, cancellationToken);
    }

    public Task<IReadOnlyList<DocumentSymbolInfo>> GetDocumentSymbolsAsync(
        string documentId, CancellationToken cancellationToken = default) =>
        GetDocumentOutlineAsync(documentId, false, cancellationToken);

    public Task<IReadOnlyList<DocumentSymbolInfo>> GetDocumentOutlineAsync(
        string documentId, bool includeSections, CancellationToken cancellationToken = default)
    {
        return ExecuteSerializedAsync<IReadOnlyList<DocumentSymbolInfo>>(() =>
        {
            var state = BackgroundEditorHints ? ReadyModel(documentId) :
                GetCurrentCompletionModel(documentId, requireCompletionEdit: true) ?? GetCompiledState(documentId);
            if (state?.DomConverter.visitor.entry_scope is not IInterfaceUnitScope unit)
                return Array.Empty<DocumentSymbolInfo>();

            if (includeSections && unit.ImplementationUnitScope is { } part)
            {
                DocumentSymbolInfo Section(IBaseScope scope, string name)
                {
                    var children = new List<DocumentSymbolInfo>();
                    AddDocumentSymbols(scope.Members, state.Document.FileName, children);
                    var position = scope.GetPosition();
                    int line = Math.Max(0, position.line - 1), column = Math.Max(0, position.column - 1);
                    return new DocumentSymbolInfo(name, name, "Section", line, column,
                        Math.Max(line, position.end_line - 1), Math.Max(0, position.end_column - 1), children);
                }
                return new[] { Section(unit, "interface"), Section(part, "implementation") };
            }
            var symbols = new List<DocumentSymbolInfo>();
            AddDocumentSymbols(unit.Members, state.Document.FileName, symbols);
            if (unit.ImplementationUnitScope is { } implementation)
                AddDocumentSymbols(implementation.Members, state.Document.FileName, symbols);
            return symbols;
        }, cancellationToken);
    }

    private static void AddDocumentSymbols(IBaseScope[] scopes, string fileName, List<DocumentSymbolInfo> result)
    {
        if (scopes is null) return;
        foreach (var scope in scopes)
        {
            if (scope?.SymbolInfo is not { not_include: false } info ||
                string.IsNullOrEmpty(info.name) || info.name.Contains('$') || info.name.StartsWith('<'))
                continue;

            var kind = info.kind;
            if (kind is not (SymbolKind.Class or SymbolKind.Struct or SymbolKind.Interface or
                SymbolKind.Enum or SymbolKind.Delegate or SymbolKind.Type or SymbolKind.Method or
                SymbolKind.Property or SymbolKind.Field or SymbolKind.Event or SymbolKind.Variable or
                SymbolKind.Constant)) continue;

            var position = scope.GetPosition();
            if (string.IsNullOrEmpty(position.file_name) ||
                !string.Equals(Path.GetFullPath(position.file_name), Path.GetFullPath(fileName),
                    StringComparison.OrdinalIgnoreCase) || position.line < 1) continue;

            var children = new List<DocumentSymbolInfo>();
            if (kind is SymbolKind.Class or SymbolKind.Struct or SymbolKind.Interface or
                SymbolKind.Enum or SymbolKind.Delegate or SymbolKind.Type)
                AddDocumentSymbols(scope.Members, fileName, children);

            int startLine = position.line - 1, startCharacter = Math.Max(0, position.column - 1);
            int endLine = Math.Max(startLine, position.end_line - 1);
            int endCharacter = endLine == startLine
                ? Math.Max(startCharacter, position.end_column - 1)
                : Math.Max(0, position.end_column - 1);
            result.Add(new DocumentSymbolInfo(info.name, scope.GetDescriptionWithoutDoc() ?? info.name,
                kind.ToString(), startLine, startCharacter, endLine, endCharacter, children));
        }
    }

    public Task<SignatureHelpInfo?> GetSignatureHelpAsync(
        string documentId,
        int caretOffset,
        char triggerCharacter,
        int currentParameter = 1,
        int currentParameterForSelection = 1,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (triggerCharacter == '(') RememberTrigger(documentId, caretOffset, '(');
        if (triggerCharacter == '(' && AnalysisBusy && TryPreviousSignature(documentId, caretOffset) is { } previous)
            return Task.FromResult<SignatureHelpInfo?>(previous);
        return ExecuteSerializedAsync(() =>
        {
            if (!Documents.TryGet(documentId, out var document) || document is null)
                return null;

            var text = document.Text;
            var position = TextCoordinates.GetPosition(text, caretOffset);
            var textBeforeCaret = text[..caretOffset];
            var openingCall = triggerCharacter == '(' && caretOffset > 0 && text[caretOffset - 1] == '(';
            SignatureHelpResult? FindSignatures(DomConverter converter, TextPosition lookup) =>
                SignatureHelpService.GetSignatureHelpAtCaret(_language, converter, document.FileName,
                    textBeforeCaret, caretOffset, lookup.Line, lookup.Character, triggerCharacter,
                    currentParameter, currentParameterForSelection, recoverFromPrefix: !openingCall && !BackgroundEditorHints);

            int modelOffset = caretOffset - 1;
            var state = openingCall ? GetCompletionModel(document, modelOffset, '(', out modelOffset) :
                BackgroundEditorHints ? ReadyModel(documentId) : GetCompiledState(documentId, requireSuccessful: false);
            HintTrace.Mark(state == null ? "DOM unavailable" : "DOM available");
            if (openingCall && state == null && _states.TryGetValue(documentId, out var pending) &&
                (pending.IsDirty || BackgroundEditorHints && pending.AnalyzedText != text) &&
                TryPreviousSignature(documentId, caretOffset) is { } prior)
                return prior;
            var lookup = state != null && modelOffset != caretOffset - 1
                ? TextCoordinates.GetPosition(state.AnalyzedText, modelOffset + 1) : position;
            var result = state is null ? null : FindSignatures(state.DomConverter, lookup);
            if (BackgroundEditorHints)
            {
                if (result?.Signatures is { Length: > 0 }) return FormatSignature(result);
                return openingCall && state?.AnalyzedText != text ? TryPreviousSignature(documentId, caretOffset) : null;
            }
            if (openingCall && result?.Signatures is not { Length: > 0 } &&
                !packageRestoreRequired.Contains(documentId))
            {
                HintTrace.Mark("prefix start");
                var prefix = _controller.CompileCompletionPrefix(document.FileName, text, caretOffset - 1);
                HintTrace.Mark("prefix end");
                if (prefix?.is_compiled == true)
                {
                    result = FindSignatures(prefix, position);
                    HintTrace.Mark("prefix semantics");
                    if (result?.Signatures is not { Length: > 0 } &&
                        CodeCompletionController.ApplyDeferredSemanticCorrection(prefix))
                        result = FindSignatures(prefix, position);
                }
                if (result?.Signatures is not { Length: > 0 } && (state is null || state.IsStale))
                {
                    HintTrace.Mark("full analysis request");
                    var full = GetCompiledState(documentId);
                    if (full is { IsStale: false })
                        result = FindSignatures(full.DomConverter, position);
                }
            }

            if (result?.Signatures is null || result.Signatures.Length == 0)
                return null;

            return FormatSignature(result);
        }, cancellationToken);
    }

    private async Task<T> ExecuteSerializedAsync<T>(Func<T> action, CancellationToken cancellationToken)
    {
        HintTrace.Mark("gate wait");
        await SemanticGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        HintTrace.Mark("gate acquired");
        try
        {
            CodeCompletionBootstrap.Initialize(_documentationLanguageIso);
            _controller.RestorePackagesAutomatically = !ManualPackageRestore || explicitPackageRestore;
            var compiler = CodeCompletionController.comp;
            var previousProvider = compiler.SourceFilesProvider;
            compiler.SourceFilesProvider = (file, operation) =>
            {
                var snapshot = Documents.GetOpenDocuments().FirstOrDefault(document =>
                    string.Equals(NormalizeFileName(document.FileName), NormalizeFileName(file), StringComparison.OrdinalIgnoreCase));
                if (snapshot is not null)
                    switch (operation)
                    {
                        case PascalABCCompiler.CoreUtils.SourceFileOperation.GetText: return snapshot.Text;
                        case PascalABCCompiler.CoreUtils.SourceFileOperation.Exists: return true;
                        case PascalABCCompiler.CoreUtils.SourceFileOperation.GetLastWriteTime: return DateTime.MaxValue;
                        case PascalABCCompiler.CoreUtils.SourceFileOperation.FileEncoding: return System.Text.Encoding.UTF8;
                    }
                return previousProvider(file, operation);
            };
            var previousSemanticMode = DomSyntaxTreeVisitor.use_semantic_for_intellisense;
            DomSyntaxTreeVisitor.use_semantic_for_intellisense = true;
            try { return action(); }
            finally
            {
                DomSyntaxTreeVisitor.use_semantic_for_intellisense = previousSemanticMode;
                compiler.SourceFilesProvider = previousProvider;
            }
        }
        finally
        {
            SemanticGate.Release();
        }
    }

    private DocumentState? GetCompiledState(string documentId, bool requireSuccessful = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);

        _controller.RefreshReferenceAssemblies();
        EnsureDirtyDocumentsFresh();

        if (_states.TryGetValue(documentId, out var cached) &&
            cached.SourceStamps.Any(pair => ReadSourceStamp(pair.Key) != pair.Value))
            CompileAndStore(cached.Document);

        if (!_states.ContainsKey(documentId) && Documents.TryGet(documentId, out var document) &&
            document is not null)
            CompileAndStore(document);

        return _states.TryGetValue(documentId, out var state) && (!requireSuccessful || state.DomConverter.is_compiled)
            ? state
            : null;
    }

    private DomConverter CompileAndStore(DocumentSnapshot document, int triggerOffset = -1)
    {
        string analysisText = document.Text;
        if (document.DocumentId.StartsWith("pascalabc-metadata-view:", StringComparison.Ordinal))
        {
            // The historical metadata renderer emits a unit header without interface/
            // implementation. Supply them only to the parser, on existing lines, so
            // displayed member/type coordinates stay unchanged.
            int headerEnd = analysisText.IndexOf(';');
            int unitEnd = analysisText.LastIndexOf("end.", StringComparison.OrdinalIgnoreCase);
            if (analysisText.TrimStart().StartsWith("unit ", StringComparison.OrdinalIgnoreCase) && headerEnd >= 0 && unitEnd > headerEnd)
                analysisText = analysisText.Insert(unitEnd, "implementation ").Insert(headerEnd + 1, " interface");
            // Reflection's by-ref return names (System.Char&) are not Pascal syntax.
            // Keep the original rendered text and its columns; only the analysis
            // view uses the element type. Escaped identifiers such as &index remain.
            var chars = analysisText.ToCharArray();
            for (int i = 1; i < chars.Length; i++)
                if (chars[i] == '&' && (char.IsLetterOrDigit(chars[i - 1]) || chars[i - 1] == '>' || chars[i - 1] == ']')) chars[i] = ' ';
            analysisText = new string(chars);
        }
        _controller.RestorePackagesAutomatically = !ManualPackageRestore || explicitPackageRestore;
        _states.TryGetValue(document.DocumentId, out var previous);
        // A confirmed, standalone unfinished statement can be repaired before
        // the first parse. Other edits keep the normal parser and its recovery.
        bool prepared = previous != null && !packageRestoreRequired.Contains(document.DocumentId) &&
            IsStandaloneTrigger(previous.AnalyzedText, analysisText, triggerOffset);
        if (prepared && previous != null && RecoverStatement(document, previous, triggerOffset) is { } ready)
            return ready;
        var domConverter = _controller.CompileEditorDocument(document.FileName, analysisText, true,
            Documents.GetOpenDocuments().Where(d => d.DocumentId != document.DocumentId)
                .SelectMany(d => new[] { d.FileName, d.Text }).ToArray());
        SetPackageRestoreRequired(document.DocumentId, _controller.PackageRestoreRequired);

        if (BackgroundEditorHints && !prepared && !domConverter.is_compiled && !_controller.PackageRestoreRequired &&
            previous != null &&
            Documents.TryGet(document.DocumentId, out var current) && ReferenceEquals(current, document))
        {
            // Recover only the edited call/member. Don't publish a partial unit
            // as a dependency or build an index for the incomplete source.
            int end = analysisText.Length, oldEnd = previous.AnalyzedText.Length;
            while (end > 0 && oldEnd > 0 && analysisText[end - 1] == previous.AnalyzedText[oldEnd - 1])
            {
                end--;
                oldEnd--;
            }
            while (end > 0 && (char.IsWhiteSpace(analysisText[end - 1]) || analysisText[end - 1] == ';')) end--;
            if (end > 1 && analysisText[end - 1] is '.' or '(' &&
                RecoverStatement(document, previous, end - 1) is { } recovered)
                return recovered;
        }

        if (domConverter.is_compiled)
        {
            var generation = _states.TryGetValue(document.DocumentId, out var previousState)
                ? previousState.Generation + 1
                : 1;
            _states[document.DocumentId] = new DocumentState(
                document,
                domConverter,
                GetDirectDependencies(domConverter),
                generation,
                IsStale: false,
                IsDirty: false,
                LastConversionError: null);
        }
        else if (_states.TryGetValue(document.DocumentId, out var lastSuccessfulState) &&
                 lastSuccessfulState.DomConverter.is_compiled &&
                 domConverter.LastConversionError is not PascalABCCompiler.Errors.PackageRestoreFailed)
        {
            _states[document.DocumentId] = lastSuccessfulState with
            {
                Document = document,
                IsStale = true,
                IsDirty = false,
                LastConversionError = domConverter.LastConversionError?.ToString()
            };
        }
        else
        {
            _states[document.DocumentId] = new DocumentState(
                document,
                domConverter,
                GetDirectDependencies(domConverter),
                Generation: 0,
                IsStale: true,
                IsDirty: false,
                LastConversionError: domConverter.LastConversionError?.ToString());
        }

        return domConverter;
    }

    private static bool IsStandaloneTrigger(string previous, string text, int offset)
    {
        if (offset < 1 || offset >= text.Length || text[offset] is not ('.' or '(')) return false;
        // A request can revisit an existing call while another line is being
        // edited. Only prepare the trigger if it belongs to the changed span.
        if (previous.AsSpan().StartsWith(text.AsSpan(0, offset + 1)) ||
            previous.AsSpan().EndsWith(text.AsSpan(offset))) return false;
        int start = offset;
        while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_' || text[start - 1] == '.'))
            start--;
        var name = text.AsSpan(start, offset - start);
        if (name.IsEmpty || !(char.IsLetter(name[0]) || name[0] == '_') ||
            name.Equals("end", StringComparison.OrdinalIgnoreCase)) return false;
        for (int i = start - 1; i >= 0 && text[i] is not ('\r' or '\n'); i--)
            if (!char.IsWhiteSpace(text[i])) return false;
        for (int i = offset + 1; i < text.Length && text[i] is not ('\r' or '\n'); i++)
            if (!char.IsWhiteSpace(text[i])) return false;
        return true;
    }

    private DomConverter? RecoverStatement(DocumentSnapshot document, DocumentState previous, int offset)
    {
        var model = _controller.CompileIncompleteEditorDocument(document.FileName, document.Text, offset);
        if (!model.is_compiled) return null;
        _states[document.DocumentId] = previous with
        {
            Document = document,
            DomConverter = model,
            AnalyzedText = document.Text,
            IsDirty = false,
            IsStale = true,
            IsCompletionEdit = true
        };
        return model;
    }

    private static void InvalidateCachedAnalysis()
    {
        // A DOM retains reflection Types from the old load context. Other open
        // documents stay in Documents and are reanalysed on their next request.
        lock (Instances)
        {
            for (int index = Instances.Count - 1; index >= 0; index--)
                if (Instances[index].TryGetTarget(out var service))
                {
                    service._states.Clear();
                    service._libraryImplementationModels.Clear();
                }
                else
                    Instances.RemoveAt(index);
        }
        CodeCompletionController.comp_modules.Clear();
        CodeCompletionController.pabcNamespaces.Clear();
        CodeCompletion.AssemblyDocCache.ReleaseReferenceGeneration();
        CodeCompletion.UnitDocCache.ReleaseReferenceGeneration();
        CodeCompletion.IntellisensePCUReader.ReleaseReferenceGeneration();
        CodeCompletionTools.AssemblyDocCache.ReleaseCollectibleAssemblies();
    }

    private void RecompileOpenDependents(DocumentSnapshot changedDocument)
    {
        var changedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            NormalizeFileName(changedDocument.FileName)
        };
        var rebuiltDocuments = new HashSet<string>(StringComparer.Ordinal)
        {
            changedDocument.DocumentId
        };

        while (true)
        {
            var dependents = _states.Values
                .Where(state =>
                    !rebuiltDocuments.Contains(state.Document.DocumentId) &&
                    state.Dependencies.Any(changedFiles.Contains))
                .ToArray();

            if (dependents.Length == 0)
                return;

            foreach (var dependent in dependents)
            {
                rebuiltDocuments.Add(dependent.Document.DocumentId);
                var domConverter = CompileAndStore(dependent.Document);

                changedFiles.Add(NormalizeFileName(dependent.Document.FileName));
            }
        }
    }

    private void RestoreClosedDocumentFromDisk(DocumentSnapshot closedDocument)
    {
        RemoveCachedModule(closedDocument.FileName);

        if (TryReadFile(closedDocument.FileName, out var diskText))
        {
            var diskConverter = _controller.Compile(
                closedDocument.FileName,
                diskText);
            if (!diskConverter.is_compiled)
                RemoveCachedModule(closedDocument.FileName);
        }

        RecompileOpenDependents(closedDocument);
    }

    private static void RemoveCachedModule(string fileName)
    {
        CodeCompletionController.comp_modules.Remove(fileName);

        var normalizedFileName = NormalizeFileName(fileName);
        if (!string.Equals(fileName, normalizedFileName, StringComparison.OrdinalIgnoreCase))
            CodeCompletionController.comp_modules.Remove(normalizedFileName);
    }

    private static bool TryReadFile(string fileName, out string text)
    {
        text = string.Empty;
        if (!File.Exists(fileName))
            return false;

        try
        {
            text = File.ReadAllText(fileName);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static IReadOnlySet<string> GetDirectDependencies(DomConverter domConverter)
    {
        var sources = domConverter.ReferencedSourceFiles.Select(NormalizeFileName);
        if (!domConverter.is_compiled)
            return sources.ToHashSet(StringComparer.OrdinalIgnoreCase);

        return new[]
            {
                domConverter.visitor.entry_scope?.used_units,
                domConverter.visitor.impl_scope?.used_units
            }
            .Where(usedUnits => usedUnits is not null)
            .SelectMany(usedUnits => usedUnits!)
            .Select(scope => scope.file_name)
            .Where(fileName => !string.IsNullOrWhiteSpace(fileName))
            .Select(fileName => NormalizeFileName(fileName!))
            .Concat(sources)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static (DateTime Time, long Length) ReadSourceStamp(string fileName)
    {
        try
        {
            var file = new FileInfo(fileName);
            return file.Exists ? (file.LastWriteTimeUtc, file.Length) : (DateTime.MinValue, 0);
        }
        catch (IOException) { return (DateTime.MinValue, -1); }
        catch (UnauthorizedAccessException) { return (DateTime.MinValue, -1); }
    }

    private static string NormalizeFileName(string fileName) => Path.GetFullPath(fileName);

    private static string FindStandardLibraryDirectory()
    {
        var configuredDirectory = new PascalABCCompiler.CompilerOptions().StandardLibrarySourceDirectory;
        if (configuredDirectory != null)
            return configuredDirectory;

        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            foreach (var candidate in new[]
                     {
                         Path.Combine(directory.FullName, "LibSource"),
                         Path.Combine(directory.FullName, "Lib"),
                         Path.Combine(directory.FullName, "pascalabcnet", "bin", "LibSource"),
                         Path.Combine(directory.FullName, "pascalabcnet", "bin", "Lib")
                     })
            {
                if (File.Exists(Path.Combine(candidate, "PABCSystem.pas")))
                    return candidate;
            }
        }

        throw new DirectoryNotFoundException(
            "Could not locate the PascalABC.NET standard library containing PABCSystem.pas.");
    }

    private void EnsureDirtyDocumentsFresh(IReadOnlySet<string>? documentIds = null)
    {
        while (true)
        {
            var dirtyStates = _states.Values.Where(state => state.IsDirty &&
                (documentIds == null || documentIds.Contains(state.Document.DocumentId))).ToArray();
            if (dirtyStates.Length == 0)
                return;

            var dirtyFileNames = dirtyStates
                .Select(state => NormalizeFileName(state.Document.FileName))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var state = dirtyStates.FirstOrDefault(candidate =>
                            !candidate.Dependencies.Any(dirtyFileNames.Contains))
                        ?? dirtyStates[0];

            CancelPendingAnalysis(state.Document.DocumentId);
            var domConverter = CompileAndStore(state.Document);
            RecompileOpenDependents(state.Document);
        }
    }

    private void ScheduleAnalysis(DocumentSnapshot document)
    {
        var pending = new PendingAnalysis(document);

        lock (_pendingAnalysesSync)
        {
            if (_pendingAnalyses.TryGetValue(document.DocumentId, out var previous))
                previous.Cancellation.Cancel();
            _pendingAnalyses[document.DocumentId] = pending;
        }

        _ = AnalyzeAfterDebounceAsync(pending);
    }

    private async Task AnalyzeAfterDebounceAsync(PendingAnalysis pending)
    {
        var scheduledDocument = pending.Document;
        var cancellation = pending.Cancellation;
        try
        {
            await Task.Delay(AnalysisDebounce, cancellation.Token).ConfigureAwait(false);
            await ExecuteSerializedAsync(() =>
            {
                if (!Documents.TryGet(scheduledDocument.DocumentId, out var latestDocument) ||
                    latestDocument is null ||
                    latestDocument != scheduledDocument ||
                    (_states.TryGetValue(scheduledDocument.DocumentId, out var state) && !state.IsDirty &&
                     (!BackgroundEditorHints || ReferenceEquals(state.Document, latestDocument))))
                {
                    return true;
                }

                int trigger;
                lock (_pendingAnalysesSync) trigger = pending.TriggerOffset;
                var domConverter = CompileAndStore(latestDocument, trigger);
                if (BackgroundEditorHints && (!Documents.TryGet(latestDocument.DocumentId, out var current) ||
                    !ReferenceEquals(current, latestDocument)))
                {
                    HoverService.DocumentEdited(latestDocument.FileName, null);
                    return true;
                }
                if (!BackgroundEditorHints || !_states[latestDocument.DocumentId].IsCompletionEdit)
                    RecompileOpenDependents(latestDocument);
                if (BackgroundEditorHints && domConverter.is_compiled && latestDocument.Version is int version)
                    EditorModelReady?.Invoke(latestDocument.DocumentId, version);
                return true;
            }, cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            await ExecuteSerializedAsync(() =>
            {
                if (_states.TryGetValue(scheduledDocument.DocumentId, out var state) &&
                    state.Document == scheduledDocument)
                {
                    _states[scheduledDocument.DocumentId] = state with
                    {
                        IsStale = true,
                        IsDirty = false,
                        LastConversionError = exception.ToString()
                    };
                }

                return true;
            }, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            lock (_pendingAnalysesSync)
            {
                if (_pendingAnalyses.TryGetValue(scheduledDocument.DocumentId, out var current) &&
                    ReferenceEquals(current, pending))
                {
                    _pendingAnalyses.Remove(scheduledDocument.DocumentId);
                }
            }

            cancellation.Dispose();
        }
    }

    private void CancelPendingAnalysis(string documentId)
    {
        lock (_pendingAnalysesSync)
        {
            if (_pendingAnalyses.Remove(documentId, out var pending))
                pending.Cancellation.Cancel();
        }
    }

    private static void ValidateDocument(string documentId, string fileName, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(text);

        if (!string.Equals(Path.GetExtension(fileName), ".pas", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only PascalABC.NET .pas documents are supported.", nameof(fileName));
    }

    private sealed record DocumentState(
        DocumentSnapshot Document,
        DomConverter DomConverter,
        IReadOnlySet<string> Dependencies,
        long Generation,
        bool IsStale,
        bool IsDirty,
        string? LastConversionError)
    {
        public string AnalyzedText { get; init; } = Document.Text;
        public bool IsCompletionEdit { get; init; }

        public IReadOnlyDictionary<string, (DateTime Time, long Length)> SourceStamps { get; } =
            Dependencies.Where(path => !string.Equals(path, NormalizeFileName(Document.FileName), StringComparison.OrdinalIgnoreCase))
                .ToDictionary(path => path, ReadSourceStamp, StringComparer.OrdinalIgnoreCase);
    }
}
