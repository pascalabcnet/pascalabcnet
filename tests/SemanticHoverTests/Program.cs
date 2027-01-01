using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PascalABCCompiler.Contracts.CodeCompletion;
using PascalABCCompiler.Contracts.Parsers;
using PascalABCCompiler.Errors;
using CodeCompletion;
using Languages.Pascal;

internal abstract class FormatterTypes<TFirst, TSecond>
{
    public abstract Dictionary<TFirst, TItem[]> Combine<TItem>(TSecond key, TItem value);
    public abstract TSecond[,] Project(TFirst[,] values, Action<TSecond[]> action,
        Predicate<List<TSecond>> predicate, IEnumerable<TSecond> sequence);
    public abstract TSecond this[TFirst key] { get; }
    public abstract IEnumerable<TSecond> Items { get; }
    public abstract IEnumerable<KeyValuePair<TFirst, TSecond>> Pairs { get; }
}

internal static class ArrayExtensionFixtures
{
    public static T[] CopyItems<T>(this T[] items) => items;
    public static TSecond[,] MapItems<TFirst, TSecond>(this Dictionary<TFirst, TSecond> items,
        TFirst[][] rows, TSecond[,] matrix) => matrix;
}

internal static class Program
{
    private const string Source = @"type C = class
  function M(x: integer): integer := 1;
  function M(s: string): integer := 2;
end;
function Pick(x: integer): integer := 1;
function Pick(s: string): integer := 2;
begin
  var obj := new C;
  var b := Pick('xx');
  var i := Pick(12);
  var j := obj.M('xx');
  var k := obj.M(
    12);
  var z := Pick(
    'yy');
  obj.M('omitted');
  Println(b);
end.";
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception(detail);
        Console.WriteLine("PASS " + detail);
    }

    private static int Main(string[] args)
    {
        var language = PascalLanguageRegistration.RegisterPascalLanguage();
        CodeCompletionBootstrap.Initialize("en");
        DomSyntaxTreeVisitor.use_semantic_for_intellisense = true;
        if (args.Length >= 2 && args[0] == "--dom-file")
            StandardDomFile.DirectoryOverride = args[1];
        var previousSource = CodeCompletionController.comp.CompilerOptions.SourceFileName;
        Check(CodeCompletionController.WarmupStandardEnvironment(), "IntelliSense warms up without an open document");
        var modules = CodeCompletionController.comp_modules.Keys.OfType<string>().ToArray();
        Check(!modules.Any(path => Path.GetFileName(path).StartsWith("__pabc_warmup_", StringComparison.Ordinal)) &&
            CodeCompletionController.comp.CompilerOptions.SourceFileName == previousSource,
            "warmup does not publish a synthetic document or change the current source");
        if (args.Length == 1 && args[0] == "--warmup") return 0;
        if (args.Length >= 2 && args[0] == "--dom-file")
        {
            Check(StandardDomPacket.Current != null && File.Exists(StandardDomFile.FileName), "standard DOM file");
            Console.WriteLine(StandardDomPacket.Restored ? "DOM from file" : "DOM from source");
            if (args.Length == 3)
            {
                Check(StandardDomPacket.Restored, "loaded the original packet after relocation");
                var source = "begin Print(1); var f := OpenFileInteger('a'); end.";
                var navigationFile = Path.Combine(Path.GetTempPath(), "Navigation.pas");
                var model = new CodeCompletionController().CompileOpenDocument(navigationFile, source, false);
                foreach (var name in new[] { "Print", "OpenFileInteger" })
                {
                    var module = name == "Print" ? "PABCSystem.pas" : "PABCExtensions.pas";
                    var expected = Path.GetFullPath(Path.Combine(args[2], module));
                    var expression = language.Parser.GetExpression(navigationFile, name, new List<Error>(), new List<CompilerWarning>());
                    var positions = model.GetDefinition(expression, 0, source.IndexOf(name, StringComparison.Ordinal) + 1,
                        KeywordKind.None, false);
                    var position = positions.FirstOrDefault(p => string.Equals(p.file_name, expected, StringComparison.OrdinalIgnoreCase));
                    Check(position.line > 0 && File.ReadLines(expected).ElementAt(position.line - 1).Contains(name),
                        name + " -> " + position.file_name + ":" + position.line);
                }
            }
            args = new[] { "--dom-compare" };
        }
        var controller = new CodeCompletionController();
        if (args.Length == 1 && args[0] == "--dom-compare")
        {
            var packet = StandardDomPacket.Current;
            Check(packet != null, "standard DOM packet");
            var path = Path.Combine(Path.GetTempPath(), "CompareDOM_" + Guid.NewGuid().ToString("N") + ".pas");
            var source = "begin var s := 'one two'; var a := Arr(1,2,3); var b := s.ToWords; Print(a.Sum); Print(s.Substring(0,1)); end.";
            string[] Hints(bool restore)
            {
                StandardDomPacket.Current = restore ? packet : null;
                var model = controller.CompileEditorDocument(path, source, true, Array.Empty<string>());
                Check(model.SemanticReady.Wait(15000) && model.HoverSnapshot?.Index != null, model.HoverSnapshot?.DiagnosticStatus);
                Check(SemanticWorker.PublishedFromStandardDom == restore, restore ? "restored DOM" : "source DOM");
                var result = new List<string>();
                int At(string token) => source.IndexOf(token, StringComparison.Ordinal);
                foreach (var token in new[] { "Print", "Arr", "ToWords", "Sum", "var b" })
                {
                    int offset = At(token) + (token == "var b" ? 4 : 1);
                    var hint = SemanticWorker.PreviousHover(path, source, offset);
                    Check(!string.IsNullOrEmpty(hint), token + " hover");
                    result.Add(hint);
                }
                foreach (var token in new[] { "s.ToWords", "a.Sum" })
                {
                    var members = SemanticWorker.PreviousMembers(path, source, At(token) + 1);
                    Check(members?.Any(m => m.name == token.Substring(2)) == true, token + " members");
                    result.AddRange(members.Select(m => m.name + "|" + m.kind + "|" + m.description).OrderBy(s => s, StringComparer.Ordinal));
                }
                foreach (var token in new[] { "Substring(", "Print(" })
                {
                    var help = SemanticWorker.PreviousSignature(path, source, At(token) + token.Length - 1);
                    Check(help?.Signatures?.Length > 0, token + " signatures");
                    result.AddRange(help.Signatures);
                }
                return result.ToArray();
            }
            var original = Hints(false);
            var restored = Hints(true);
            Check(original.SequenceEqual(restored), "same hints and signatures: " + original.Length);
            return 0;
        }
        if (args.Length == 1 && args[0] == "--warmup-edits")
        {
            var document = Path.Combine(Path.GetTempPath(), "WarmupEdits_" + Guid.NewGuid().ToString("N") + ".pas");
            var versions = new[] { "begin end.", "begin Print(1) end.", "begin Print(2) end.",
                "begin var x := 3; Print(x) end.", "begin var x := 4; Print(x) end." };
            foreach (var source in versions)
            {
                var model = controller.CompileEditorDocument(document, source, true, Array.Empty<string>());
                Check(model.is_compiled && model.SemanticReady.Wait(15000) && model.HoverSnapshot?.Index != null,
                    source + " " + model.HoverSnapshot?.DiagnosticStatus + " " + model.HoverSnapshot?.DiagnosticDetail);
            }
            return 0;
        }
        var dir = Path.Combine(Path.GetTempPath(), "pabc-hover-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "Program1.pas");
        try
        {
            void Hover(DomConverter model, string source, string marker, bool semantic, string expected = null, int delta = 0, bool hidden = false)
            {
                int offset = source.IndexOf(marker, StringComparison.Ordinal);
                if (offset < 0) throw new Exception("Missing marker " + marker);
                offset += delta;
                var line = source.Substring(0, offset).Split('\n').Length - 1;
                int col = offset - source.LastIndexOf('\n', offset) - 1;
                long count = DomSyntaxTreeVisitor.SemanticCompilationCount;
                var result = HoverService.GetDescriptionCore(language, model, file, source,
                    offset, line, col, out var fromIndex);
                string signature = result?.Split('\n')[0].TrimEnd();
                Check(fromIndex == semantic && (hidden ? string.IsNullOrEmpty(result) :
                    expected == null || signature?.Contains(expected) == true)
                    && (expected == null || !(expected.StartsWith("var ") || expected.StartsWith("parameter ") || expected.StartsWith("параметр ")) || !signature.EndsWith(";"))
                    && DomSyntaxTreeVisitor.SemanticCompilationCount == count,
                    marker.Replace("\n"," ") + " index=" + fromIndex + " " + signature);
            }

            var text = Source.Replace("\r", "");
            var changed = text.Replace("'xx'", "1234");
            File.WriteAllText(file, changed);

            // Conditions in source dependencies need type inference before closure conversion.
            File.WriteAllText(Path.Combine(dir, "HoverConditions.pas"), @"unit HoverConditions;
interface
implementation
function Positive(values: array of integer): sequence of integer;
begin
  var n := values.Length;
  for var i := 0 to n - 1 do
    if values[i] > 0 then yield values[i];
end;
procedure Scan(values: array of integer; limit: integer);
begin
  if values.Any(i -> i > limit) then exit;
  while values.Any(j -> j > limit) do break;
  repeat
    limit += 1;
  until values.Any(k -> k > limit);
end;
end.");
            var withConditions = "uses HoverConditions;\n" + text;
#if NET10_0_OR_GREATER
            // Hide cached units from this analysis only. Never remove the user's PCUs.
            var compiler = CodeCompletionController.comp;
            var previousProvider = compiler.SourceFilesProvider;
            const string extensionUse = "begin var parts := 'one two'.tOwOrDs; end.";
            const string editedUse = "begin var size := 'one two'.HoverEditedLength; end.";
            Hover(controller.CompileOpenDocument(file, extensionUse, false), extensionUse,
                "parts :=", true, "parts: array of string");
            // Simulate an unsaved standard-library edit while the installed PCU still exists.
            try
            {
                compiler.SourceFilesProvider = (path, operation) =>
                {
                    if (string.Equals(Path.GetFileName(path), "PABCSystem.pas", StringComparison.OrdinalIgnoreCase))
                    {
                        if (operation == PascalABCCompiler.CoreUtils.SourceFileOperation.GetLastWriteTime)
                            return DateTime.MaxValue;
                        if (operation == PascalABCCompiler.CoreUtils.SourceFileOperation.GetText &&
                            previousProvider(path, operation) is string source)
                            return source.Replace("\ninitialization",
                                "\nfunction HoverEditedLength(Self: string): integer; extensionmethod := Self.Length;\ninitialization");
                    }
                    return previousProvider(path, operation);
                };
                var editedModel = controller.CompileOpenDocument(file, editedUse, false);
                Hover(editedModel, editedUse, "size :=", true, "size: integer");
            }
            finally { compiler.SourceFilesProvider = previousProvider; }
            Check(controller.CompileOpenDocument(file, editedUse, false).SemanticHoverDiagnosticStatus == "semantic-error",
                "reverting PABCSystem removes the temporary extension");
            Hover(controller.CompileOpenDocument(file, extensionUse, false), extensionUse,
                "parts :=", true, "parts: array of string");
            bool readSystemSource = false;
            try
            {
                compiler.SourceFilesProvider = (path, operation) =>
                {
                    if (operation == PascalABCCompiler.CoreUtils.SourceFileOperation.Exists &&
                        string.Equals(Path.GetExtension(path), ".pcu", StringComparison.OrdinalIgnoreCase))
                        return false;
                    var value = previousProvider(path, operation);
                    if (operation == PascalABCCompiler.CoreUtils.SourceFileOperation.GetText && value is string &&
                        string.Equals(Path.GetFileName(path), "PABCSystem.pas", StringComparison.OrdinalIgnoreCase))
                        readSystemSource = true;
                    return value;
                };
#endif
                var conditionsModel = controller.CompileOpenDocument(file, withConditions, false);
                Check(conditionsModel.SemanticHoverDiagnosticStatus == "published",
                    "source dependency with lambdas and yield: " + conditionsModel.SemanticHoverDiagnosticStatus +
                    " " + conditionsModel.HoverSnapshot?.DiagnosticDetail);
                Hover(conditionsModel, withConditions, "Pick('xx'", true, "Pick(s: string)");
#if NET10_0_OR_GREATER
                Check(readSystemSource, "PABCSystem analysed from source without PCUs");
            }
            finally
            {
                compiler.SourceFilesProvider = previousProvider;
            }
#endif

            const string sample = "begin var s := 'abc'; Println(s.Substring(0, 1)); end.";
            var sampleFile = Path.Combine(dir, "FastDom.pas");
            const string procedures = @"procedure First;
begin
  Println(1);
end;
procedure Second;
begin
  var s := 'abc';
  s.Substring(0, 1);
end;
procedure Third; begin Println(2); end;
begin end.";
            var procedureModel = controller.CompileOpenDocument(sampleFile, procedures, false);
#if NETFRAMEWORK
            var blankLine = procedures.Replace("  s.Substring(0, 1);", "  \n  s.Substring(0, 1);");
            var blankModel = controller.CompileOpenDocument(sampleFile, blankLine, false);
            foreach (var trigger in new[] { "s.", "s.Substring(" })
            {
                var edited = procedures.Replace("  s.Substring(0, 1);", "  " + trigger + "\n  s.Substring(0, 1);");
                int offset = edited.IndexOf("  " + trigger, StringComparison.Ordinal) + 1 + trigger.Length;
                Check(procedureModel.TryGetCompletionOffset(edited, offset, trigger[trigger.Length - 1], out int mapped)
                    && mapped == procedures.IndexOf("  s.Substring(0, 1);", StringComparison.Ordinal),
                    "new line reuses the enclosing scope " + trigger);
                Check(blankModel.TryGetCompletionOffset(edited, offset, trigger[trigger.Length - 1], out int blankOffset)
                    && blankOffset == mapped, "already parsed blank line reuses the enclosing scope " + trigger);
                Check(!procedureModel.TryGetCompletionOffset(edited.Replace("'abc'", "12345"), offset,
                    trigger[trigger.Length - 1], out _), "new line rejects an earlier type change " + trigger);
            }
#endif
            var changedReceiver = procedures.Replace("'abc'", "Arr(1,2)");
            int receiverDot = changedReceiver.IndexOf("s.Substring", StringComparison.Ordinal) + 1;
            int receiverLine = 7, receiverColumn = 3;
            Check(CodeCompletionController.GetEditorCompletionModel(procedureModel, sampleFile,
                changedReceiver, receiverDot, '.', ref receiverLine, ref receiverColumn) == null,
                "editor dot defers a stale receiver without compiling");
            Check(SignatureHelpService.GetEditorSignatureHelp(language, procedureModel, sampleFile,
                changedReceiver, changedReceiver.IndexOf("Substring(", StringComparison.Ordinal) + "Substring".Length,
                7, 13, '(', 1, 1) == null, "editor signature defers a stale receiver without compiling");
            foreach (var token in new[] { "s.", "s.Substring(" })
            {
                int originalTrigger = procedures.IndexOf(token, StringComparison.Ordinal) + token.Length - 1;
                string incompleteCall = procedures.Replace("s.Substring(0, 1);", token + ";");
                foreach (var edited in new[] { incompleteCall.Replace("Println(1)", "Println(1);\n  Println(3)"),
                                               incompleteCall.Replace("Println(2)", "Println(22)") })
                {
                    int trigger = edited.IndexOf(token, StringComparison.Ordinal) + token.Length - 1;
                    Check(procedureModel.TryGetCompletionOffset(edited, trigger, token[token.Length - 1], out int mapped)
                        && mapped == originalTrigger, "reuse across procedure edit " + token);
                }
                foreach (var changedProcedure in new[] { incompleteCall.Replace("'abc'", "Arr(1,2)"),
                                                        incompleteCall.Replace("procedure First;", "procedure First(n: integer);"),
                                                        incompleteCall.Replace("var s := 'abc';", "var s := 'abc';\n  Println(42);") })
                {
                    int trigger = changedProcedure.IndexOf(token, StringComparison.Ordinal) + token.Length - 1;
                    Check(!procedureModel.TryGetCompletionOffset(changedProcedure, trigger, token[token.Length - 1], out _),
                        "reject changed scope or signature " + token);
                }
            }
            for (int stopAt = 1; stopAt <= 2; stopAt++)
            {
                int checks = 0;
                long before = DomSyntaxTreeVisitor.SemanticCompilationCount;
                var obsolete = controller.CompileOpenDocument(sampleFile, sample, false, () => ++checks < stopAt);
                Check(obsolete.is_compiled && obsolete.HoverSnapshot.Index == null &&
                    obsolete.SemanticHoverDiagnosticStatus == "snapshot-outdated" && checks == stopAt &&
                    DomSyntaxTreeVisitor.SemanticCompilationCount == before + stopAt - 1,
                    "obsolete analysis stops at checkpoint " + stopAt);
            }
            DomConverter fast;
            using (var resume = new System.Threading.ManualResetEventSlim())
            {
                var blocker = SemanticWorker.Enqueue(() => resume.Wait(10000));
                try
                {
                    fast = controller.CompileEditorDocument(sampleFile, sample, false, Array.Empty<string>());
                    Check(fast.is_compiled && !fast.SemanticReady.IsCompleted && fast.HoverSnapshot.Index == null,
                        "DOM is available before semantic publication");
                    int dot = sample.IndexOf("Substring", StringComparison.Ordinal);
                    var context = new CompletionTriggerContext { DotPressed = true };
                    var expr = CompletionExpressionService.Parse(language.Parser, sampleFile, "s", context);
                    var fastMembers = CompletionSymbolService.GetSymbols(fast, 0, dot, context, language.CaseSensitive,
                        "s", false, false, "", expr.Expression, KeywordKind.None, true, 0);
                    Check(fastMembers.Symbols.Any(s => s?.name == "Substring"), "dot works before semantics");
                    int paren = dot + "Substring(".Length;
                    var help = SignatureHelpService.GetSignatureHelpAtCaret(language, fast, sampleFile,
                        sample.Substring(0, paren), paren, 0, paren, '(', 1, 1, recoverFromPrefix: false);
                    Check(help?.Signatures.Any(s => s.Contains("Substring")) == true && !blocker.IsCompleted,
                        "signature help works before semantics without recovery");
                }
                finally { resume.Set(); blocker.Wait(); }
            }
            Check(fast.SemanticReady.Wait(15000) && fast.HoverSnapshot.Index?.Count > 0,
                "isolated background analysis publishes an index: " + fast.HoverSnapshot.DiagnosticStatus);

            var editedSample = sample.Replace("Println(", "\n  Println(");
            int editedDot = editedSample.IndexOf("s.Substring", StringComparison.Ordinal) + 1;
            using (var entered = new System.Threading.ManualResetEventSlim())
            using (var release = new System.Threading.ManualResetEventSlim())
            {
                var busy = System.Threading.Tasks.Task.Run(() =>
                {
                    lock (CodeCompletionController.ModelSyncRoot)
                    {
                        entered.Set();
                        release.Wait(5000);
                    }
                });
                try
                {
                    Check(entered.Wait(2000), "background DOM is busy");
                    var shifted = "\r\n\r\n" + sample;
                    int nameOffset = shifted.IndexOf("s.Substring", StringComparison.Ordinal);
                    Check(HoverService.GetPendingDescription(sampleFile, shifted, nameOffset) == null,
                        "no pending index for the shifted name");
                    var hover = HoverService.GetDescription(language, null, sampleFile, shifted,
                        nameOffset, 2, nameOffset - 4);
                    Check(hover?.Contains("string") == true && !busy.IsCompleted,
                        "hover maps the shifted name to the isolated DOM without waiting: " + hover);
                    Check(SemanticWorker.PreviousHover(sampleFile, shifted.Replace("s.Substring", "q.Substring"),
                        nameOffset) == null, "hover does not reuse a renamed identifier");
                    var oldMembers = SemanticWorker.PreviousMembers(sampleFile, editedSample, editedDot);
                    var changedType = sample.Replace("'abc'", "123");
                    int changedDot = changedType.IndexOf("s.Substring", StringComparison.Ordinal) + 1;
                    Check(fast.PreviousCompletionOffset(changedType, changedDot, '.') < 0 &&
                          SemanticWorker.PreviousMembers(sampleFile, changedType, changedDot) == null,
                        "changed receiver type cannot reuse string members during analysis");
                    var oldHelp = SemanticWorker.PreviousSignature(sampleFile, editedSample, editedDot + "Substring(".Length);
                    Check(oldMembers?.Any(s => s.name == "Substring") == true &&
                          oldHelp?.Signatures.Any(s => s.Contains("Substring")) == true && !busy.IsCompleted,
                          "dot and signature use the previous DOM during analysis");
                    var newLine = sample.Replace("Println(", "\n  s.\n  Println(");
                    var newMembers = SemanticWorker.PreviousMembers(sampleFile, newLine,
                        newLine.IndexOf("s.\n", StringComparison.Ordinal) + 1);
                    Check(newMembers?.Any(s => s.name == "Substring") == true && !busy.IsCompleted,
                        "new expression uses the existing local scope during analysis");
                }
                finally { release.Set(); busy.Wait(); }
            }
            var arraySample = sample.Replace("'abc'", "Arr(1,2)").Replace("s.Substring(0, 1)", "s.Sum");
            var updated = controller.CompileEditorDocument(sampleFile, arraySample, false, Array.Empty<string>());
            Check(updated.SemanticReady.Wait(15000), "updated DOM is ready");
            var updatedMembers = SemanticWorker.PreviousMembers(sampleFile, arraySample,
                arraySample.IndexOf("s.Sum", StringComparison.Ordinal) + 1);
            Check(updatedMembers?.Any(s => s.name == "Sum") == true && !updatedMembers.Any(s => s.name == "Substring"),
                "new model replaces the previous receiver type");
            CodeCompletionController.InvalidateSemanticHover(sampleFile);
            Check(SemanticWorker.PreviousMembers(sampleFile, editedSample, editedDot) == null,
                "closing a document invalidates the previous DOM");

            var first = controller.CompileOpenDocument(file, text, false);
            Check(first.SemanticHoverDiagnosticStatus == "published" && first.HoverSnapshot.Index.Count > 0,
                "successful analysis reports the published index");

            // Cache keys distinguish declarations, even when their inference names match.
            var cacheOwner = new TypeScope(SymbolKind.Class, null, null) { si = new SymInfo("Owner", SymbolKind.Class, "") };
            var otherOwner = new TypeScope(SymbolKind.Class, null, null) { si = new SymInfo("Other", SymbolKind.Class, "") };
            var formal = new TemplateParameterScope("T", TypeTable.obj_type, cacheOwner);
            var otherFormal = new TemplateParameterScope("T", TypeTable.obj_type, otherOwner);
            cacheOwner.AddName("T", formal);
            otherOwner.AddName("T", otherFormal);
            var unknown = new UnknownScope(new SymInfo("T", SymbolKind.Type, ""));
            var arguments = new List<TypeScope> { formal, TypeTable.string_type };
            var key = new InstanceCreationContext(cacheOwner, arguments, true);
            int hash = key.GetHashCode();
            var cache = new Dictionary<InstanceCreationContext, string> { [key] = "cached" };
            arguments.RemoveAt(1);
            formal.si.description = "changed documentation";
            var sameKey = new InstanceCreationContext(cacheOwner, new List<TypeScope> { formal, TypeTable.string_type }, true);
            Check(key.Equals(sameKey) && key.GetHashCode() == hash &&
                sameKey.GetHashCode() == hash && cache.TryGetValue(sameKey, out var cached) && cached == "cached",
                "generic cache key survives argument list and description changes");
            Check(!key.Equals(new InstanceCreationContext(cacheOwner, new List<TypeScope> { otherFormal, TypeTable.string_type }, true)),
                "unrelated formal type parameters have distinct cache keys");
            Check(!key.Equals(new InstanceCreationContext(cacheOwner, new List<TypeScope> { formal, TypeTable.string_type }, false)),
                "exact and inferred instances have distinct cache keys");
            var resolved = new TypeScope(SymbolKind.Class, null, null)
                { original_type = cacheOwner, instances = new List<TypeScope> { formal } };
            var unresolved = new TypeScope(SymbolKind.Class, null, null)
                { original_type = cacheOwner, instances = new List<TypeScope> { unknown } };
            Check(resolved.IsEqual(unresolved) && ReferenceEquals(unresolved.instances[0], unknown),
                "type compatibility does not mutate generic arguments");
            Check(!resolved.IsTypeStrictEqual(unresolved) && ReferenceEquals(unresolved.instances[0], unknown),
                "strict type correction distinguishes an unresolved placeholder");

            Hover(first, text, "Pick('xx'", true, "Pick(s: string)", 2);
            Hover(first, text, "Pick(12", true, "Pick(x: integer)");
            Hover(first, text, "M('xx'", true, "C.M(s: string)");
            Hover(first, text, "M(\n", true, "C.M(x: integer)");
            Hover(first, text, "Pick(\n", true, "Pick(s: string)");
            Hover(first, text, "Pick(12", false, null, 4);

            using (var entered = new System.Threading.ManualResetEventSlim())
            using (var release = new System.Threading.ManualResetEventSlim())
            {
                var analysis = new System.Threading.Thread(() =>
                {
                    lock (CodeCompletionController.ModelSyncRoot)
                    {
                        entered.Set();
                        release.Wait(5000);
                    }
                }) { IsBackground = true };
                analysis.Start();
                try
                {
                    Check(entered.Wait(5000), "background analysis owns the DOM gate");
                    Check(!CodeCompletionController.TryEditorQuery(() => true) && analysis.IsAlive,
                        "editor requests skip a busy DOM");
                    Check(!CodeCompletionController.TryExtendScopeOnEnter(file, 1, 1) &&
                        !CodeCompletionController.TryEditorQuery(() => true), "Enter skips a busy DOM");
                    Hover(first, text, "Pick(12", true, "Pick(x: integer)");
                    Hover(first, changed, "Pick(1234", false, hidden: true);
                    HoverService.DocumentEdited(file, first);
                    Hover(first, "\r\n" + text, "Pick(12", true, "Pick(x: integer)");
                    Hover(first, text.Substring(text.IndexOf('\n') + 1), "Pick(12", true, "Pick(x: integer)");
                    HoverService.DocumentEdited(file, first);
                    Hover(first, changed, "M('omitted'", true, "C.M(s: string)");
                    Hover(first, changed, "Pick(1234", false, hidden: true);
                    Hover(first, text.Replace("Pick(12", "Pick(34"), "Pick(34", false, hidden: true);
                }
                finally
                {
                    release.Set();
                    analysis.Join();
                }
            }
            Check(CodeCompletionController.TryEditorQuery(() =>
                System.Threading.Monitor.IsEntered(CodeCompletionController.ModelSyncRoot)) &&
                !System.Threading.Monitor.IsEntered(CodeCompletionController.ModelSyncRoot),
                "editor requests resume after analysis and release the DOM gate");
            Hover(first, text, "M('omitted'", true, "C.M(s: string)");
            Hover(first, changed, "Pick(1234", false);
            var delayedIndex = first.HoverSnapshot.Index;
            var late = new SemanticHoverSnapshot(file, text);
            var second = controller.CompileOpenDocument(file, changed, false);
            Hover(second, changed, "Pick(1234", true, "Pick(x: integer)");
            Hover(first, text, "Pick(12", false);
            Check(delayedIndex != null && !late.Publish(delayedIndex) && late.Index == null, "late publication rejected");
            Check(late.DiagnosticStatus == "snapshot-outdated", "outdated index reports why it was discarded");
            first.Retire();
            Hover(first, text, "Pick(12", false, hidden: true);
            Hover(second, changed, "Pick(1234", true, "Pick(x: integer)");
            var unfinished = changed.Substring(0, changed.IndexOf("1234", StringComparison.Ordinal));
            HoverService.DocumentEdited(file, second);
            var incomplete = controller.CompileOpenDocument(file, unfinished, false);
            Check(HoverService.GetPendingDescription(file, changed, changed.IndexOf("Pick(1234")) == null,
                "failed analysis discards the previous hover index");
            Check(incomplete.SemanticHoverDiagnosticStatus == "syntax-error", "incomplete source reports a syntax error");
            Hover(incomplete, unfinished, "b := Pick(", false, delta: 5);
            Hover(second, changed, "Pick(1234", false);

            var parseErrors = new List<Error>();
            var parseWarnings = new List<CompilerWarning>();
            foreach (string prefix in new[] { "begin Print(123", "## Print(123", "### Print(123",
                "begin begin Print(123", "## begin Print(123", "unit Incomplete; interface var v: integer; implementation" })
            {
                Check(language.Parser.GetCompilationUnit(file, prefix, parseErrors, parseWarnings,
                    ParseMode.CompletionPrefix, false) != null && parseErrors.Count == 0,
                    "grammar completes " + prefix);
            }
            Check(language.Parser.GetCompilationUnit(file, "## var x := ; Print(123", parseErrors, parseWarnings,
                ParseMode.CompletionPrefix, false) == null && parseErrors.Count != 0,
                "completion does not hide an earlier syntax error");
            foreach (string prefix in new[] { "begin var count := 123; Print(count", "## var count := 123; Print(count" })
            {
                var recoveredModel = controller.CompileOpenDocument(file, prefix, false);
                Check(recoveredModel.is_compiled && recoveredModel.HoverSnapshot == null,
                    "recovered document uses the DOM: " + prefix);
                Hover(recoveredModel, prefix, "count :=", false, "var count: integer");
            }

            string incompleteUnit = Path.Combine(dir, "Incomplete.pas");
            File.WriteAllText(incompleteUnit, "unit Incomplete; interface var v: integer; implementation");
            Check(controller.CompileAllIfNeed(incompleteUnit, true).is_compiled,
                "unfinished dependency is recovered");

            var unfinishedMember = @"begin
  var a := [12, 5, 8];
  var b := a.Where(x -> x mod 2 = 0).GroupBy(
  b.Println;
  var tail := 7;
end.";
            // Hover must not recover a document by compiling it on demand.
            Hover(null, unfinishedMember, "GroupBy(", false, delta: 2, hidden: true);
            var unfinishedMemberModel = controller.CompileOpenDocument(file, unfinishedMember, false);
            Hover(unfinishedMemberModel, unfinishedMember, "GroupBy(", false, "GroupBy", 2);
            Hover(unfinishedMemberModel, unfinishedMember, "tail :=", false, "var tail: integer");

            var completeMember = "begin var s := 'abc'; var x := s.Substring(1); end.";
            var partialMember = completeMember.Replace("Substring(1);", "Substring(");
            var completeMemberModel = controller.CompileOpenDocument(file, completeMember, false);
            Hover(completeMemberModel, partialMember, "Substring(", false, "Substring", 2);

            var example = @"function Pick(x: integer): integer := 1;
function Pick(s: string): string := 'ok';
begin
  var b := Pick('x');
  Println(b);
end.";
            Hover(controller.CompileOpenDocument(file, example, false), example, "Pick('x'", true, "Pick(s: string): string");

            var extensions = @"function Echo<T,U>(self: sequence of T; value: U): U; extensionmethod := value;
begin
  var a := Arr(1, 2, 3);
  var b := a.Echo('abc');
  var c := a.Select(x -> x.ToString);
  var d := c.Where(x -> x.Length > 0);
  var e := d.ToArray;
end.";
            var extensionModel = controller.CompileOpenDocument(file, extensions, false);
            Hover(extensionModel, extensions, "Echo('abc'", true, "(extension sequence of integer) function Echo(value: string): string;");
            Hover(extensionModel, extensions, "Select(x", true, "function Select(selector: integer -> string): sequence of string;");
            Hover(extensionModel, extensions, "Where(x", true, "function Where(predicate: string -> boolean): sequence of string;");
            Hover(extensionModel, extensions, "ToArray;", true, "function ToArray: array of string;");
            Hover(extensionModel, extensions, "Arr(1", true, "function Arr(params a: array of integer): array of integer;");

            var genericFunctions = @"function Identity<T>(x: T): T := x;
begin
  var a := Identity(12);
  var b := Identity('abc');
  var c := Identity&<real>(1);
end.";
            var genericModel = controller.CompileOpenDocument(file, genericFunctions, false);
            Hover(genericModel, genericFunctions, "Identity(12", true, "Identity(x: integer): integer;");
            Hover(genericModel, genericFunctions, "Identity('abc'", true, "Identity(x: string): string;");
            Hover(genericModel, genericFunctions, "Identity&<real>", true, "Identity(x: real): real;");

            File.WriteAllText(Path.Combine(dir, "GenericHoverUnit.pas"), @"unit GenericHoverUnit;
interface
function Identity<T>(x: T): T;
implementation
function Identity<T>(x: T): T := x;
end.");
            var qualifiedCalls = @"uses GenericHoverUnit;
type C = class
  function Echo<T>(x: T): T := x;
end;
begin
  var obj := new C;
  var a := obj.Echo('abc');
  var b := obj.Echo(12);
  var d := GenericHoverUnit.Identity(123);
  var e := GenericHoverUnit.Identity&<real>(1);
end.";
            var qualifiedModel = controller.CompileOpenDocument(file, qualifiedCalls, false);
            Hover(qualifiedModel, qualifiedCalls, "Echo('abc'", true, "function C.Echo(x: string): string;");
            Hover(qualifiedModel, qualifiedCalls, "Echo(12", true, "function C.Echo(x: integer): integer;");
            Hover(qualifiedModel, qualifiedCalls, "Identity(123", true, "Identity(x: integer): integer;");
            Hover(qualifiedModel, qualifiedCalls, "Identity&<real>", true, "Identity(x: real): real;");

            var properties = @"type Holder = class
  function GetValue: integer := 42;
  property Value: integer read GetValue;
end;
begin
  var e: IEnumerator<byte>;
  var x := e.Current;
  var list := new List<string>;
  var n := list.Count;
  var h := new Holder;
  var v := h.Value;
end.";
            var propertyModel = controller.CompileOpenDocument(file, properties, false);
            Hover(propertyModel, properties, "Current;", true, "property IEnumerator<byte>.Current: byte; readonly;");
            Hover(propertyModel, properties, "Count;", true, "property List<string>.Count: integer;");
            Hover(propertyModel, properties, "h.Value;", true, "Value: integer;", 2);
            var dictionaryProperties = @"begin
  var ddd := new Dictionary<(integer, integer), DateTime>;
  var values := ddd.Values;
  var keys := ddd.Keys;
end.";
            var dictionaryModel = controller.CompileOpenDocument(file, dictionaryProperties, false);
            const string dictionary = "Dictionary<(integer, integer), DateTime>";
            Hover(dictionaryModel, dictionaryProperties, "Values;", true,
                "property " + dictionary + ".Values: " + dictionary + ".ValueCollection; readonly;");
            Hover(dictionaryModel, dictionaryProperties, "Keys;", true,
                "property " + dictionary + ".Keys: " + dictionary + ".KeyCollection; readonly;");
            Hover(dictionaryModel, dictionaryProperties + " ", "Values;", false,
                "property " + dictionary + ".Values: " + dictionary + ".ValueCollection; readonly;");

            // Exercise the common formatter with open reflection types bound to actual types.
            var formatter = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport;
            var openType = typeof(FormatterTypes<,>);
            var actualTypes = new List<TypeScope> { TypeTable.byte_type, TypeTable.string_type };
            // Exercise the DOM path directly, even when the semantic index is available.
            string DescribeExtension(string name, TypeScope receiver)
            {
                var method = new CompiledMethodScope(new SymInfo(name, SymbolKind.Method, ""),
                    typeof(ArrayExtensionFixtures).GetMethod(name), receiver);
                return method.GetExtensionCompletionInfo(receiver, requireComplete: true).description;
            }
            var copy = DescribeExtension("CopyItems", new ArrayScope(TypeTable.byte_type, null));
            Check(copy.Contains("array of byte) function CopyItems: array of byte;"), copy);
            var mapItems = DescribeExtension("MapItems", CompiledScope.get_type_instance(typeof(Dictionary<,>), actualTypes));
            Check(mapItems.Contains("MapItems(rows: array of array of byte; matrix: array[,] of string): array[,] of string;"), mapItems);
            var owner = (CompiledScope)CompiledScope.get_type_instance(openType, actualTypes);
            string DescribeProperty(string name)
            {
                var property = new CompiledPropertyScope(new SymInfo(name, SymbolKind.Property, ""),
                    openType.GetProperty(name), owner);
                return formatter.GetDescription(property);
            }
            var project = new CompiledMethodScope(new SymInfo("Project", SymbolKind.Method, ""),
                openType.GetMethod("Project"), owner);
            var projectDescription = formatter.GetDescription(project);
            Check(projectDescription == "function FormatterTypes<byte, string>.Project(values: array[,] of byte; " +
                "action: (array of string) -> (); predicate: List<string> -> boolean; sequence: sequence of string): " +
                "array[,] of string; abstract;", projectDescription);
            var indexedProperty = DescribeProperty("Item");
            Check(indexedProperty == "property FormatterTypes<byte, string>.Item[byte]: string; abstract; readonly;", indexedProperty);
            var secondParameter = DescribeProperty("Items");
            Check(secondParameter == "property FormatterTypes<byte, string>.Items: sequence of string; abstract; readonly;", secondParameter);
            var nestedParameters = DescribeProperty("Pairs");
            Check(nestedParameters == "property FormatterTypes<byte, string>.Pairs: sequence of KeyValuePair<byte, string>; abstract; readonly;", nestedParameters);
            var matrix = CompiledScope.get_type_instance(openType.GetMethod("Project").ReturnType, actualTypes);
            Check(formatter.GetSimpleDescription(matrix) == "array[,] of string", formatter.GetSimpleDescription(matrix));
            var secondMatrix = new ArrayScope(TypeTable.string_type, new TypeScope[2]);
            Check(matrix.IsTypeStrictEqual(secondMatrix), "equal array types without generic argument lists compare safely");
            var nestedCollection = TypeTable.get_compiled_type(typeof(Dictionary<(int, int), DateTime>.ValueCollection));
            Check(formatter.GetSimpleDescription(nestedCollection) == dictionary + ".ValueCollection",
                formatter.GetSimpleDescription(nestedCollection));
            var tupleList = (CompiledScope)CompiledScope.get_type_instance(typeof(List<>),
                new List<TypeScope> { TypeTable.get_compiled_type(typeof((int, int))) });
            var addMethod = new CompiledMethodScope(new SymInfo("Add", SymbolKind.Method, ""),
                typeof(List<>).GetMethod("Add"), tupleList);
            string addDescription = formatter.GetDescription(addMethod);
            Check(addDescription == "procedure List<(integer, integer)>.Add(item: (integer, integer));", addDescription);
            var complexAction = TypeTable.get_compiled_type(typeof(Action<string[]>));
            Check(formatter.GetSimpleDescription(complexAction) == "(array of string) -> ()", formatter.GetSimpleDescription(complexAction));
            var complexPredicate = TypeTable.get_compiled_type(typeof(Predicate<List<string>>));
            Check(formatter.GetSimpleDescription(complexPredicate) == "List<string> -> boolean", formatter.GetSimpleDescription(complexPredicate));

            var lambdas = @"begin
  var a := Arr(1, 2).Select(x -> x + 1);
  var b := Arr('abc', 'def').Where(x -> x.Length > 0);
end.";
            var lambdaModel = controller.CompileOpenDocument(file, lambdas, false);
            Hover(lambdaModel, lambdas, "x -> x +", true, "parameter x: integer");
            Hover(lambdaModel, lambdas, "x + 1", true, "parameter x: integer");
            Hover(lambdaModel, lambdas, "x -> x.Length", true, "parameter x: string");
            Hover(lambdaModel, lambdas, "x.Length", true, "parameter x: string");
            var locals = @"begin
  begin
    var data := Arr(1, 2).Select(x -> x.ToString).ToArray;
    var count := data.Length;
    var again := data;
  end;
  begin
    var data := 12;
    var inner := data;
  end;
end.";
            var localModel = controller.CompileOpenDocument(file, locals, false);
            Hover(localModel, locals, "data := Arr", true, "var data: array of string");
            Hover(localModel, locals, "data.Length", true, "var data: array of string");
            Hover(localModel, locals, "data := 12", true, "var data: integer");
            Hover(localModel, locals, "inner := data", true, "var data: integer", 9);
            Hover(localModel, locals, "again := data", true, "var data: array of string", 9);
            var members = @"const Limit = 2 + 3;
type Box = class
  Value: integer;
end;
function Calculate(var x: integer; y: integer := 2): integer;
const Bonus = 4;
begin
  Result := x + y + Bonus;
end;
begin
  var b := new Box;
  var n := b.Value + Limit;
  var result := Calculate(n);
  var d := System.DateTime.MinValue;
end.";
            var memberModel = controller.CompileOpenDocument(file, members, false);
            Hover(memberModel, members, "Value: integer", true, "var Box.Value: integer");
            Hover(memberModel, members, "b.Value", true, "var Box.Value: integer", 2);
            Hover(memberModel, members, "Limit = ", true, "const Limit: integer = 5");
            Hover(memberModel, members, "+ Limit", true, "const Limit: integer = 5", 2);
            Hover(memberModel, members, "Bonus = ", true, "const Bonus: integer = 4");
            Hover(memberModel, members, "+ Bonus", true, "const Bonus: integer = 4", 2);
            Hover(memberModel, members, "x: integer", true, "var parameter x: integer");
            Hover(memberModel, members, "x + y", true, "var parameter x: integer");
            Hover(memberModel, members, "y: integer", true, "parameter y: integer:=2");
            Hover(memberModel, members, "y + Bonus", true, "parameter y: integer:=2");
            Hover(memberModel, members, "MinValue", true, "static DateTime.MinValue: DateTime");

            var genericMembers = @"type Box<T> = class
  Value: T;
  constructor(x: T); begin Value := x; end;
  constructor(x: T; unused: boolean); begin Value := x; end;
  function GetValue: T := Value;
  function Combine<U>(item: U): U := item;
end;
begin
  var b := new Box<integer>(1);
  var b2 := new Box<string>('abc', true);
  var v := b.Value;
  var v2 := b2.Value;
  var n := b.GetValue;
  var s := b.Combine('abc');
  var list := new List<string>;
  var q := list.Contains('abc');
  var strong := new System.Runtime.CompilerServices.StrongBox<integer>(1);
  var stored := strong.Value;
end.";
            var genericMemberModel = controller.CompileOpenDocument(file, genericMembers, false);
            Hover(genericMemberModel, genericMembers, "Box<integer>", true, "constructor Box<integer>(x: integer);");
            Hover(genericMemberModel, genericMembers, "Box<string>", true, "constructor Box<string>(x: string; unused: boolean);");
            Hover(genericMemberModel, genericMembers, "b2.Value", true, "var Box<string>.Value: string", 3);
            Hover(genericMemberModel, genericMembers, "b.Value", true, "var Box<integer>.Value: integer", 2);
            Hover(genericMemberModel, genericMembers, "GetValue;", true, "function Box<integer>.GetValue: integer;");
            Hover(genericMemberModel, genericMembers, "Combine('abc'", true, "function Box<integer>.Combine(item: string): string;");
            Hover(genericMemberModel, genericMembers, "List<string>", true, "constructor List<string>;");
            Hover(genericMemberModel, genericMembers, "Contains('abc'", true, "function List<string>.Contains(item: string): boolean;");
            Hover(genericMemberModel, genericMembers, "strong.Value", true, "StrongBox<integer>.Value: integer", 7);

            var statements = @"label done;
function Pick(x: integer): integer := x;
function Pick(s: string): integer := 0;
function Gate(x: integer): Object := new Object;
function Failure(x: integer): Exception := new Exception;
begin
  foreach var x in Arr(Pick(101)) do
  begin
    var y := Pick(102);
  end;
  foreach var x in Arr(1) do Pick(103);
  for var i := Pick(201) to Pick(202) do
  begin
    var y := Pick(203);
  end;
  while Pick(301) < 0 do
  begin
    var y := Pick(302);
  end;
  repeat
    var y := Pick(401);
  until Pick(402) > 0;
  if Pick(501) > 0 then
  begin
    var y := Pick(502);
  end
  else
  begin
    var y := Pick(503);
  end;
  case Pick(601) of
    1: begin var y := Pick(602); end;
    2..3: begin var y := Pick(603); end;
  else
    begin var y := Pick(604); end;
  end;
  try
    var y := Pick(701);
    if y < 0 then raise Failure(702);
  except
    on e: Exception do begin var y := Pick(703); end;
  end;
  try
    var y := Pick(704);
  finally
    var y := Pick(705);
  end;
  lock Gate(801) do
  begin
    var y := Pick(802);
  end;
  var a := Arr(1, 2);
  var n := a[Pick(901)];
  var c := Pick(902) > 0 ? Pick(903) : Pick(904);
  var arr := [Pick(905), Pick(906)];
  var o := Gate(907) as Object;
  var check := Gate(908) is Object;
  var coalesced := Gate(909) ?? Gate(910);
  done: begin var y := Pick(1001); end;
end.";
            var statementModel = controller.CompileOpenDocument(file, statements, false);
            foreach (int argument in new[] { 101, 102, 103, 201, 202, 203, 302, 401,
                502, 503, 601, 602, 603, 604, 701, 703, 704, 705, 802,
                901, 902, 903, 904, 905, 906, 1001 })
                Hover(statementModel, statements, "Pick(" + argument, true, "function Pick(x: integer): integer;");
            Hover(statementModel, statements, "Failure(702", true, "function Failure(x: integer): Exception;");
            foreach (int argument in new[] { 801, 907, 908, 909, 910 })
                Hover(statementModel, statements, "Gate(" + argument, true, "function Gate(x: integer): Object;");

            foreach (int argument in new[] { 301, 402, 501 })
                Hover(statementModel, statements, "Pick(" + argument, true, "function Pick(x: integer): integer;");

            var invalidCondition = statements.Replace("Pick(301) < 0", "UnknownCondition");
            var invalidConditionModel = controller.CompileOpenDocument(file, invalidCondition, false);
            Check(invalidConditionModel.SemanticHoverDiagnosticStatus == "semantic-error",
                "semantically invalid source reports a semantic error");
            Hover(invalidConditionModel, invalidCondition, "Pick(302", false);

            var ordinaryStatements = @"type Holder = class
  procedure Reset; begin end;
end;
function Pick(x: integer): integer := x;
function Pick(s: string): integer := 0;
function GetNumber: integer := 42;
procedure Show(x: integer); begin end;
procedure Show(s: string); begin end;
procedure Ping; begin end;
function Failure(x: integer): Exception := new Exception;
begin
  var v := 0;
  v := Pick(11);
  v := Pick('abc');
  v := GetNumber;
  Show(v);
  Show('abc');
  Ping;
  var h := new Holder;
  h.Reset;
  var items := new List<integer>;
  items.Add(33);
  try
    raise Failure(44);
  except
    Ping;
  end;
end.";
            var ordinaryModel = controller.CompileOpenDocument(file, ordinaryStatements, false);
            Hover(ordinaryModel, ordinaryStatements, "Pick(11", true, "function Pick(x: integer): integer;");
            Hover(ordinaryModel, ordinaryStatements, "Pick('abc'", true, "function Pick(s: string): integer;");
            Hover(ordinaryModel, ordinaryStatements, "GetNumber;", true, "function GetNumber: integer;");
            Hover(ordinaryModel, ordinaryStatements, "Show(v)", true, "procedure Show(x: integer);");
            Hover(ordinaryModel, ordinaryStatements, "Show('abc'", true, "procedure Show(s: string);");
            Hover(ordinaryModel, ordinaryStatements, "  Ping;", true, "procedure Ping;", 2);
            Hover(ordinaryModel, ordinaryStatements, "h.Reset", true, "procedure Holder.Reset;", 2);
            Hover(ordinaryModel, ordinaryStatements, "Add(33", true, "procedure List<integer>.Add(item: integer);");
            Hover(ordinaryModel, ordinaryStatements, "Failure(44", true, "function Failure(x: integer): Exception;");
            var invalidAssignment = ordinaryStatements.Replace("v := Pick(11)", "v := UnknownValue");
            Hover(controller.CompileOpenDocument(file, invalidAssignment, false), invalidAssignment,
                "Show(v)", false);

            var clrMethods = @"begin
  var s := 'first second';
  var i := 1;
  var j := 2;
  var r := 1.5;
  var t := 2.5;
  var a := s.Substring(i);
  var b := s.Substring(i, j);
  var words := s.Split(Arr(' ', ','));
  var trimmed := s.Trim(Arr(' '));
  var upper := s.ToUpperInvariant;
  var n := System.Math.Max(i, j);
  var m := System.Math.Max(r, t);
  var parsed := System.Int32.TryParse(s, i);
  var converted := System.Convert.ToInt32(s);
  var rounded := System.Convert.ToInt32(r);
end.";
            var clrModel = controller.CompileOpenDocument(file, clrMethods, false);
            Hover(clrModel, clrMethods, "Substring(i)", true, "function string.Substring(startIndex: integer): string;");
            Hover(clrModel, clrMethods, "Substring(i, j)", true, "function string.Substring(startIndex: integer; length: integer): string;");
            Hover(clrModel, clrMethods, "Split(Arr", true, "function string.Split(params separator: array of char): array of string;");
            Hover(clrModel, clrMethods, "Trim(Arr", true, "function string.Trim(params trimChars: array of char): string;");
            Hover(clrModel, clrMethods, "ToUpperInvariant;", true, "function string.ToUpperInvariant: string;");
            Hover(clrModel, clrMethods, "Max(i, j)", true, "static function Math.Max(val1: integer; val2: integer): integer;");
            Hover(clrModel, clrMethods, "Max(r, t)", true, "static function Math.Max(val1: real; val2: real): real;");
            Hover(clrModel, clrMethods, "TryParse(s, i)", true, "static function integer.TryParse(s: string; var result: integer): boolean;");
            Hover(clrModel, clrMethods, "ToInt32(s)", true, "static function Convert.ToInt32(value: string): integer;");
            Hover(clrModel, clrMethods, "ToInt32(r)", true, "static function Convert.ToInt32(value: real): integer;");

            var globalTypes = @"type
  Meter = integer;
  Item = class end;
  Box<T> = class end;
var globalCount: integer := 5;
var globalData := Arr(1, 2);
procedure CheckGlobal;
begin
  var globalCount := 'local';
  var local := globalCount;
  globalData := Arr(3, 4);
end;
begin
  var number: Meter := globalCount;
  globalCount := 7;
  var itemValue: Item;
  var boxValue: Box<integer>;
  var listValue: List<string>;
  var objectValue: Object := new Item;
  var cast := objectValue as Item;
  var test := objectValue is Item;
  var reflectionType := typeof(Item);
  var maximum := System.Math.Max(globalCount, 2);
  var minValue := System.Int32.MinValue;
end.";
            var globalModel = controller.CompileOpenDocument(file, globalTypes, false);
            Hover(globalModel, globalTypes, "globalCount: integer", true, "globalCount: integer");
            Hover(globalModel, globalTypes, "globalData := Arr(1", true, "globalData: array of integer");
            Hover(globalModel, globalTypes, "globalData := Arr(3", true, "globalData: array of integer");
            Hover(globalModel, globalTypes, "globalCount := 7", true, "globalCount: integer");
            Hover(globalModel, globalTypes, "local := globalCount", true, "globalCount: string", 9);
            Hover(globalModel, globalTypes, "Meter = integer", true, "type Meter = integer");
            Hover(globalModel, globalTypes, "Item = class", true, "class Item");
            Hover(globalModel, globalTypes, "Box<T> = class", true, "class Box<T>");
            Hover(globalModel, globalTypes, "globalCount: integer", true, "integer", 13);
            Hover(globalModel, globalTypes, "number: Meter", true, "type Meter = integer", 8);
            Hover(globalModel, globalTypes, "itemValue: Item", true, "class Item", 11);
            Hover(globalModel, globalTypes, "boxValue: Box<integer>", true, "class Box<integer>", 10);
            Hover(globalModel, globalTypes, "listValue: List<string>", true, "class List<string>", 11);
            Hover(globalModel, globalTypes, "Box<integer>", true, "integer", 4);
            Hover(globalModel, globalTypes, "new Item", true, "constructor Item", 4);
            Hover(globalModel, globalTypes, "as Item", true, "class Item", 3);
            Hover(globalModel, globalTypes, "is Item", true, "class Item", 3);
            Hover(globalModel, globalTypes, "typeof(Item)", true, "class Item", 7);
            Hover(globalModel, globalTypes, "Math.Max", true, "class Math");
            Hover(globalModel, globalTypes, "Int32.MinValue", true, "type integer");

            var globalUnit = Path.Combine(dir, "GlobalHoverUnit.pas");
            File.WriteAllText(globalUnit, "unit GlobalHoverUnit; interface type SharedType = class end; var shared: integer; implementation end.");
            var importedGlobals = "uses GlobalHoverUnit; begin var a := shared; var b := GlobalHoverUnit.shared; var t: SharedType; end.";
            var importedGlobalsModel = controller.CompileOpenDocument(file, importedGlobals, false);
            Hover(importedGlobalsModel, importedGlobals, "a := shared", true, "shared: integer", 5);
            Hover(importedGlobalsModel, importedGlobals, "GlobalHoverUnit.shared", true, "shared: integer", 16);
            Hover(importedGlobalsModel, importedGlobals, "t: SharedType", true, "SharedType", 3);

            var routineUnit = Path.Combine(dir, "RoutineHoverUnit.pas");
            File.WriteAllText(routineUnit, @"unit RoutineHoverUnit;
interface
function PickValue(x: integer): integer;
function PickValue(s: string): integer;
procedure UseValue(x: integer);
procedure UseValue(s: string);
function NextValue: integer;
function PickDefault(value: integer := 7): integer;
function PickList(items: List<integer>): integer;
function PickList(items: List<string>): integer;
type RemotePicker = class
  class function Choose(x: integer): integer := 1;
  class function Choose(s: string): integer := 2;
end;
implementation
function PickValue(x: integer): integer := 1;
function PickValue(s: string): integer := 2;
procedure UseValue(x: integer); begin end;
procedure UseValue(s: string); begin end;
function NextValue: integer := 3;
function PickDefault(value: integer): integer := value;
function PickList(items: List<integer>): integer := 1;
function PickList(items: List<string>): integer := 2;
end.");
            var importedRoutines = @"uses RoutineHoverUnit;
begin
  var a := PickValue(123);
  var b := PickValue('text');
  var c := RoutineHoverUnit.PickValue(456);
  var d := RoutineHoverUnit.PickValue('second');
  UseValue(123);
  RoutineHoverUnit.UseValue('third');
  var e := NextValue;
  var f := RoutineHoverUnit.NextValue;
  var g := RemotePicker.Choose('remote');
  var h := PickList(new List<integer>);
  var i := PickList(new List<string>);
  var j := PickDefault;
end.";
            var importedRoutineModel = controller.CompileOpenDocument(file, importedRoutines, false);
            Hover(importedRoutineModel, importedRoutines, "PickValue(123", true, "PickValue(x: integer): integer;");
            Hover(importedRoutineModel, importedRoutines, "PickValue('text'", true, "PickValue(s: string): integer;");
            Hover(importedRoutineModel, importedRoutines, "PickValue(456", true, "PickValue(x: integer): integer;");
            Hover(importedRoutineModel, importedRoutines, "PickValue('second'", true, "PickValue(s: string): integer;");
            Hover(importedRoutineModel, importedRoutines, "UseValue(123", true, "UseValue(x: integer);");
            Hover(importedRoutineModel, importedRoutines, "UseValue('third'", true, "UseValue(s: string);");
            Hover(importedRoutineModel, importedRoutines, "NextValue;", true, "NextValue: integer;");
            Hover(importedRoutineModel, importedRoutines, "RoutineHoverUnit.NextValue;", true, "NextValue: integer;", 17);
            Hover(importedRoutineModel, importedRoutines, "Choose('remote'", true, "RemotePicker.Choose(s: string): integer;");
            Hover(importedRoutineModel, importedRoutines, "PickList(new List<integer>", true, "PickList(items: List<integer>): integer;");
            Hover(importedRoutineModel, importedRoutines, "PickList(new List<string>", true, "PickList(items: List<string>): integer;");
            Hover(importedRoutineModel, importedRoutines, "PickDefault;", true, "PickDefault(value: integer:=7): integer;");

            var staticRoutines = @"type LocalPicker = class
  class function Pick(x: integer): integer := 1;
  class function Pick(s: string): integer := 2;
  class function CallPick: integer := Pick(789);
  class procedure Store(x: integer); begin end;
  class procedure Store(s: string); begin end;
end;
begin
  var a := LocalPicker.Pick(123);
  var b := LocalPicker.Pick('local');
  var c := LocalPicker.CallPick;
  LocalPicker.Store(123);
  LocalPicker.Store('local');
end.";
            var staticRoutineModel = controller.CompileOpenDocument(file, staticRoutines, false);
            Hover(staticRoutineModel, staticRoutines, "Pick(789", true, "static function LocalPicker.Pick(x: integer): integer;");
            Hover(staticRoutineModel, staticRoutines, "Pick(123", true, "static function LocalPicker.Pick(x: integer): integer;");
            Hover(staticRoutineModel, staticRoutines, "Pick('local'", true, "static function LocalPicker.Pick(s: string): integer;");
            Hover(staticRoutineModel, staticRoutines, "CallPick;", true, "static function LocalPicker.CallPick: integer;");
            Hover(staticRoutineModel, staticRoutines, "Store(123", true, "static procedure LocalPicker.Store(x: integer);");
            Hover(staticRoutineModel, staticRoutines, "Store('local'", true, "static procedure LocalPicker.Store(s: string);");

            var genericBody = @"function Other<U>(item: U): U := item;
function PickOverload(x: integer): integer := 1;
function PickOverload(s: string): integer := 2;
function NeverCalled<V>(sample: V): V;
begin
  var stored := sample;
  Result := stored;
end;
function CompareGeneric<W>(left, right: W): integer; where W: System.IComparable<W>;
begin
  Result := left.CompareTo(right);
end;
function GenericBody<T>(value: T): T;
begin
  var copy := value;
  var items := Arr(copy);
  var matrix: array[,] of T;
  var list := new List<T>;
  list.Add(copy);
  var answer := Other(copy);
  var numeric := PickOverload(123);
  Result := answer;
end;
begin
  var a := GenericBody(123);
  var b := GenericBody('text');
end.";
            var genericBodyModel = controller.CompileOpenDocument(file, genericBody, false);
            Hover(genericBodyModel, genericBody, "sample: V", true, "parameter sample: V");
            Hover(genericBodyModel, genericBody, "stored := sample", true, "var stored: V");
            Hover(genericBodyModel, genericBody, "left.CompareTo", true, "function IComparable<W>.CompareTo(other: W): integer;", 5);
            Hover(genericBodyModel, genericBody, "matrix: array", true, "var matrix: array[,] of T");
            Hover(genericBodyModel, genericBody, "value: T", true, "parameter value: T");
            Hover(genericBodyModel, genericBody, "value: T", true, "T in GenericBody<T>", 7);
            Hover(genericBodyModel, genericBody, "copy := value", true, "var copy: T");
            Hover(genericBodyModel, genericBody, "copy := value", true, "parameter value: T", 8);
            Hover(genericBodyModel, genericBody, "items := Arr", true, "var items: array of T");
            Hover(genericBodyModel, genericBody, "Arr(copy", true, "Arr(params a: array of T): array of T;");
            Hover(genericBodyModel, genericBody, "Arr(copy", true, "var copy: T", 4);
            Hover(genericBodyModel, genericBody, "list := new", true, "var list: List<T>");
            Hover(genericBodyModel, genericBody, "Add(copy", true, "procedure List<T>.Add(item: T);");
            Hover(genericBodyModel, genericBody, "answer := Other", true, "var answer: T");
            Hover(genericBodyModel, genericBody, "Other(copy", true, "Other(item: T): T;");
            Hover(genericBodyModel, genericBody, "PickOverload(123", true, "PickOverload(x: integer): integer;");
            Hover(genericBodyModel, genericBody, "GenericBody(123", true, "GenericBody(value: integer): integer;");
            Hover(genericBodyModel, genericBody, "GenericBody('text'", true, "GenericBody(value: string): string;");

            var paramsClass = @"type Bag<T,U> = class
  procedure Add(params a: array of T); begin end;
  function Second: U := default(U);
end;
begin
  var b := new Bag<integer,string>;
  b.Add(1, 2, 3);
  var second := b.Second;
  b.Add(4, 5);
end.";
            var paramsClassModel = controller.CompileOpenDocument(file, paramsClass, false);
            Hover(paramsClassModel, paramsClass, "Add(params", false, "procedure Bag<T,U>.Add(params a: array of T);");
            Hover(paramsClassModel, paramsClass, "Second: U", false, "function Bag<T,U>.Second: U;");
            Hover(paramsClassModel, paramsClass, "Add(1", true, "procedure Bag<integer, string>.Add(params a: array of integer);");
            Hover(paramsClassModel, paramsClass, "Second;", true, "function Bag<integer, string>.Second: string;");
            Hover(paramsClassModel, paramsClass, "Add(4", true, "procedure Bag<integer, string>.Add(params a: array of integer);");

            // The local name shadows the type name in the user's unfinished example.
            // Verify the ordinary hover path too, including a second member after params inference.
            var paramsClassFallback = paramsClass.Replace("var b :=", "var bag :=").Replace("b.", "bag.");
            var paramsClassFallbackModel = controller.CompileOpenDocument(file, paramsClassFallback, false);
            Hover(paramsClassFallbackModel, paramsClassFallback, "Add(params", false, "procedure Bag<T,U>.Add(params a: array of T);");
            Hover(paramsClassFallbackModel, paramsClassFallback, "Add(1", false, "procedure Bag<integer, string>.Add(params a: array of integer);");
            Hover(paramsClassFallbackModel, paramsClassFallback, "bag :=", false, "var bag: Bag<integer, string>");
            Hover(paramsClassFallbackModel, paramsClassFallback, "Second;", false, "function Bag<integer, string>.Second: string;");
            Hover(paramsClassFallbackModel, paramsClassFallback, "Add(4", false, "procedure Bag<integer, string>.Add(params a: array of integer);");

            var genericClassBody = @"type GenericHolder<T> = class
  data: T;
  class shared: T;
  property Value: T read data write data;
  function Fetch: T;
  begin
    var localValue := data;
    var readProperty := Value;
    Result := localValue;
  end;
  function Combine<U>(item: U): (T,U);
  begin
    var pair := (data, item);
    Result := pair;
  end;
  function ReadSelf: T := self.Fetch;
  class function GetShared: T := shared;
end;
begin
  var h1 := new GenericHolder<integer>;
  var h2 := new GenericHolder<string>;
  var a := h1.Fetch;
  var b := h2.Fetch;
  var c := h1.Combine('text');
  var d := h2.Combine(12);
end.";
            var genericClassBodyModel = controller.CompileOpenDocument(file, genericClassBody, false);
            Hover(genericClassBodyModel, genericClassBody, "data: T", true, "var GenericHolder<T>.data: T");
            Hover(genericClassBodyModel, genericClassBody, "data: T", true, "T in GenericHolder<T>", 6);
            Hover(genericClassBodyModel, genericClassBody, "shared: T", true, "static GenericHolder<T>.shared: T");
            Hover(genericClassBodyModel, genericClassBody, "localValue := data", true, "var localValue: T");
            Hover(genericClassBodyModel, genericClassBody, "localValue := data", true, "var GenericHolder<T>.data: T", 14);
            Hover(genericClassBodyModel, genericClassBody, "readProperty := Value", true, "property GenericHolder<T>.Value: T;", 16);
            Hover(genericClassBodyModel, genericClassBody, "item: U", true, "parameter item: U");
            Hover(genericClassBodyModel, genericClassBody, "item: U", true, "U in Combine<U>", 6);
            Hover(genericClassBodyModel, genericClassBody, "pair := (data", true, "var pair: (T, U)");
            Hover(genericClassBodyModel, genericClassBody, "data, item", true, "parameter item: U", 6);
            Hover(genericClassBodyModel, genericClassBody, "self.Fetch", true, "function GenericHolder<T>.Fetch: T;", 5);
            Hover(genericClassBodyModel, genericClassBody, "T := shared", true, "static GenericHolder<T>.shared: T", 5);
            Hover(genericClassBodyModel, genericClassBody, "h1.Fetch", true, "function GenericHolder<integer>.Fetch: integer;", 3);
            Hover(genericClassBodyModel, genericClassBody, "h2.Fetch", true, "function GenericHolder<string>.Fetch: string;", 3);
            Hover(genericClassBodyModel, genericClassBody, "Combine('text'", true, "Combine(item: string): (integer, string);");
            Hover(genericClassBodyModel, genericClassBody, "Combine(12", true, "Combine(item: integer): (string, integer);");

            var aliases = @"type ByteAction = byte -> ();
var action: ByteAction;
begin
  if action <> nil then action(2);
end.";
            var aliasModel = controller.CompileOpenDocument(file, aliases, false);
            Hover(aliasModel, aliases, "action: ByteAction", true, "var action: ByteAction");
            Hover(aliasModel, aliases, "action <> nil", true, "var action: ByteAction");

            var genericProperties = @"type Holder<T, TKey> = class
  data: T;
  class shared: T;
  function GetAt(key: TKey): T := data;
  procedure SetAt(key: TKey; value: T); begin data := value; end;
  function GetPair(key: TKey; number: integer): T := data;
  procedure SetPair(key: TKey; number: integer; value: T); begin data := value; end;
  property Value: T read data write data;
  property ReadOnlyValue: T read data;
  ///--
  property Secret: T read data;
  property At[key: TKey]: T read GetAt write SetAt; default;
  property Pair[key: TKey; number: integer]: T read GetPair write SetPair;
  class property SharedValue: T read shared write shared;
end;
begin
  var h := new Holder<integer,string>;
  var x := h.Value;
  h.Value := 1;
  h.Value += 2;
  var y := h.ReadOnlyValue;
  var secretValue := h.Secret;
  var z := h.At['key'];
  h.At['key'] := 2;
  var d := h['key'];
  h['key'] := 3;
  var At := new Holder<integer,string>;
  var sameName := At['key'];
  At['key'] := 9;
  var p := h.Pair['key', 1];
  h.Pair['key', 1] := 4;
  var h2 := new Holder<string,integer>;
  var w := h2.At[1];
  h2.At[1] := 'abc';
  var st := Holder&<integer,string>.SharedValue;
  Holder&<integer,string>.SharedValue := 42;
  var arr := Arr(1, 2);
  var arrElement := arr[0];
end.";
            var genericPropertyModel = controller.CompileOpenDocument(file, genericProperties, false);
            foreach (string marker in new[] { "Value;", "Value := 1", "Value += 2" })
                Hover(genericPropertyModel, genericProperties, marker, true, "property Holder<integer, string>.Value: integer;");
            Hover(genericPropertyModel, genericProperties, "ReadOnlyValue;", true, "property Holder<integer, string>.ReadOnlyValue: integer; readonly;");
            foreach (string marker in new[] { "At['key'];", "At['key'] :=" })
                Hover(genericPropertyModel, genericProperties, marker, true, "property Holder<integer, string>.At[string]: integer;");
            foreach (string marker in new[] { "h['key'];", "h['key'] :=" })
                Hover(genericPropertyModel, genericProperties, marker, true, "property Holder<integer, string>.At[string]: integer;", 1);
            foreach (string marker in new[] { "Pair['key', 1];", "Pair['key', 1] :=" })
                Hover(genericPropertyModel, genericProperties, marker, true, "property Holder<integer, string>.Pair[string,integer]: integer;");
            foreach (string marker in new[] { "At[1];", "At[1] :=" })
                Hover(genericPropertyModel, genericProperties, marker, true, "property Holder<string, integer>.At[integer]: string;");
            foreach (string marker in new[] { "SharedValue;", "SharedValue :=" })
                Hover(genericPropertyModel, genericProperties, marker, true, "static property Holder<integer, string>.SharedValue: integer;");
            Hover(genericPropertyModel, genericProperties, "h['key'];", true, "var h: Holder<integer, string>");
            Hover(genericPropertyModel, genericProperties, "sameName := At", true, "var At: Holder<integer, string>", 12);
            Hover(genericPropertyModel, genericProperties, "sameName := At[", true, "property Holder<integer, string>.At[string]: integer;", 14);
            Hover(genericPropertyModel, genericProperties, "At['key'] := 9", true, "property Holder<integer, string>.At[string]: integer;", 2);
            Hover(genericPropertyModel, genericProperties, "arr[0]", false, delta: 3);
            Hover(genericPropertyModel, genericProperties, "h.Secret", false, delta: 2, hidden: true);

            var clrIndexers = @"begin
  var raw := new System.Collections.ArrayList;
  raw.Add(1);
  var a := raw[0];
  raw[0] := 2;
  var builder := new System.Text.StringBuilder('abc');
  var ch := builder[0];
  builder[0] := 'x';
  var list := new List<integer>;
  list.Add(1);
  var n := list[0];
  list[0] := 2;
  var dict := new Dictionary<string, integer>;
  dict['key'] := 3;
  var d := dict['key'];
end.";
            var clrIndexerModel = controller.CompileOpenDocument(file, clrIndexers, false);
            foreach (string marker in new[] { "raw[0];", "raw[0] :=" })
                Hover(clrIndexerModel, clrIndexers, marker, true, "property ArrayList.Item[integer]: Object;", 3);
            foreach (string marker in new[] { "builder[0];", "builder[0] :=" })
                Hover(clrIndexerModel, clrIndexers, marker, true, "property StringBuilder.Chars[integer]: char;", 7);
            foreach (string marker in new[] { "list[0];", "list[0] :=" })
                Hover(clrIndexerModel, clrIndexers, marker, true, "property List<integer>.Item[integer]: integer;", 4);
            foreach (string marker in new[] { "dict['key'];", "dict['key'] :=" })
                Hover(clrIndexerModel, clrIndexers, marker, true, "property Dictionary<string, integer>.Item[string]: integer;", 4);
            Hover(clrIndexerModel, clrIndexers, "raw[0];", true, "var raw: ArrayList");
            Hover(clrIndexerModel, clrIndexers, "list[0];", true, "var list: List<integer>");

            var events = @"type Publisher<T> = class
  event Changed: Action<T>;
end;
type LocalPublisher = class
  class event Updated: procedure;
  class procedure Notify;
  begin
    Updated();
  end;
end;
procedure OnNumber(n: integer); begin end;
procedure OnUpdate; begin end;
procedure OnExit(sender: Object; e: System.EventArgs); begin end;
procedure OnCancel(sender: Object; e: System.ConsoleCancelEventArgs); begin end;
begin
  var p := new Publisher<integer>;
  p.Changed += OnNumber;
  p.Changed -= OnNumber;
  LocalPublisher.Updated += OnUpdate;
  LocalPublisher.Updated -= OnUpdate;
  var domain := System.AppDomain.CurrentDomain;
  domain.ProcessExit += OnExit;
  domain.ProcessExit -= OnExit;
  System.Console.CancelKeyPress += OnCancel;
  System.Console.CancelKeyPress -= OnCancel;
end.";
            var eventModel = controller.CompileOpenDocument(file, events, false);
            Hover(eventModel, events, "event Changed:", true, "event Publisher<T>.Changed:", 6);
            Hover(eventModel, events, "event Updated:", true, "static event LocalPublisher.Updated:", 6);
            Hover(eventModel, events, "Updated();", true, "static event LocalPublisher.Updated:");
            foreach (string marker in new[] { "Changed += OnNumber", "Changed -= OnNumber" })
                Hover(eventModel, events, marker, true, "event Publisher<integer>.Changed: integer -> ()");
            foreach (string marker in new[] { "Updated += OnUpdate", "Updated -= OnUpdate" })
                Hover(eventModel, events, marker, true, "static event LocalPublisher.Updated:");
            foreach (string marker in new[] { "ProcessExit += OnExit", "ProcessExit -= OnExit" })
                Hover(eventModel, events, marker, true, "event AppDomain.ProcessExit: EventHandler;");
            foreach (string marker in new[] { "CancelKeyPress += OnCancel", "CancelKeyPress -= OnCancel" })
                Hover(eventModel, events, marker, true, "Console.CancelKeyPress: ConsoleCancelEventHandler;");
            Hover(eventModel, events, "CancelKeyPress += OnCancel", true, "static event ");

            var propertyUnit = Path.Combine(dir, "PropertyHoverUnit.pas");
            File.WriteAllText(propertyUnit, "unit PropertyHoverUnit; interface type Container<T> = class data: T; property Value: T read data write data; end; implementation end.");
            var importedProperties = "uses PropertyHoverUnit; begin var box := new Container<integer>; var x := box.Value; box.Value := 1; end.";
            var importedPropertyModel = controller.CompileOpenDocument(file, importedProperties, false);
            Hover(importedPropertyModel, importedProperties, "Value;", true, "Container<integer>.Value: integer;");
            Hover(importedPropertyModel, importedProperties, "Value :=", true, "Container<integer>.Value: integer;");

            var constrainedType = @"type MyList<T> = class where T: System.IComparable<T>;
  value: T;
end;
begin
end.";
            var constrainedModel = controller.CompileOpenDocument(file, constrainedType, false);
            Hover(constrainedModel, constrainedType, "value: T;", true, "T in MyList<T> where T: IComparable<T>", 7);

            var hiddenSource = @"var
  ///--
  hiddenValue: string := 'abc';
begin
  var x := hiddenValue;
end.";
            foreach (string iso in new[] { "ru", "en" })
            {
                CodeCompletionBootstrap.Initialize(iso);
                var localizedLambda = controller.CompileOpenDocument(file, lambdas, false);
                string parameterLabel = iso == "ru" ? "параметр" : "parameter";
                Hover(localizedLambda, lambdas, "x -> x +", true, parameterLabel + " x: integer");
                var hiddenModel = controller.CompileOpenDocument(file, hiddenSource, false);
                var hiddenScope = hiddenModel.visitor.FindScopeByLocation(3, 3) as ElementScope;
                Check(hiddenScope?.si.not_include == true && hiddenScope.Description == null,
                    "///-- suppresses description and completion in " + iso);
                Hover(hiddenModel, hiddenSource, "hiddenValue:", false, hidden: true);
                Hover(hiddenModel, hiddenSource, "hiddenValue;", false, hidden: true);
            }
            CodeCompletionBootstrap.Initialize("en");
            string unit = Path.Combine(dir, "HoverUnit.pas");
            File.WriteAllText(unit, "unit HoverUnit; interface const arg = 12; implementation end.");
            string imported = "uses HoverUnit;\r\n" + text.Replace("Pick(12)", "Pick(arg)").Replace("\n","\r\n");
            var dependent = controller.CompileOpenDocument(file, imported, false);
            Hover(dependent, imported, "Pick(arg", true, "Pick(x: integer)");
            File.WriteAllText(unit, "unit HoverUnit; interface const arg = 'str'; implementation end.");
            File.SetLastWriteTimeUtc(unit, DateTime.UtcNow.AddSeconds(3));
            Hover(dependent, imported, "Pick(arg", false);
            var rebuilt = controller.CompileOpenDocument(file, imported, false);
            Hover(rebuilt, imported, "Pick(arg", true, "Pick(s: string)");
            CodeCompletionController.InvalidateSemanticHover(unit);
            Hover(rebuilt, imported, "Pick(arg", false);

            // A compiled-only unit bypasses the source-file provider.
            string pcuSource = Path.Combine(dir, "PcuHoverUnit.pas");
            string pcu = Path.ChangeExtension(pcuSource, ".pcu");
            File.WriteAllText(pcuSource, "unit PcuHoverUnit; interface const arg = 12; implementation end.");
            var pcuCompiler = new PascalABCCompiler.Compiler();
            pcuCompiler.Compile(new PascalABCCompiler.CompilerOptions(pcuSource,
                PascalABCCompiler.CompilerOptions.OutputType.PascalCompiledUnit) { GenerateCode = false });
            Check(pcuCompiler.ErrorsList.Count == 0 && File.Exists(pcu),
                "compiled-only fixture created: " + string.Join("; ", pcuCompiler.ErrorsList));
            File.Delete(pcuSource);
            string pcuImported = imported.Replace("uses HoverUnit;", "uses PcuHoverUnit;");
            var pcuDependent = controller.CompileOpenDocument(file, pcuImported, false);
            Check(pcuDependent.SemanticHoverDiagnosticStatus == "published",
                "compiled-only index: " + pcuDependent.SemanticHoverDiagnosticStatus + " " + pcuDependent.LastConversionError);
            Hover(pcuDependent, pcuImported, "Pick(arg", true, "Pick(x: integer)");
            File.SetLastWriteTimeUtc(pcu, File.GetLastWriteTimeUtc(pcu).AddSeconds(3));
            Hover(pcuDependent, pcuImported, "Pick(arg", false);
            var pcuRebuilt = controller.CompileOpenDocument(file, pcuImported, false);
            Hover(pcuRebuilt, pcuImported, "Pick(arg", true, "Pick(x: integer)");
            File.Delete(pcu);
            Hover(pcuRebuilt, pcuImported, "Pick(arg", false);

#if NET10_0_OR_GREATER
            if (OperatingSystem.IsWindows() &&
                PascalABCCompiler.NetHelper.NetCoreSystemReferences.ResolveAssemblyPath("PresentationFramework.dll") != null)
            {
                const string wpf = @"uses GraphWPF;
begin
  var visual := CreateVisual;
  Window.Title := 'test';
end.";
                var graphics = controller.CompileOpenDocument(file, wpf, false);
                Check(graphics.SemanticHoverDiagnosticStatus == "published",
                    "GraphWPF semantic index: " + graphics.SemanticHoverDiagnosticStatus);
                Hover(graphics, wpf, "visual :=", true, "visual: DrawingVisual");
                bool HasPing(DomConverter model) =>
                    model.visitor.cur_used_assemblies.Any(a => a.GetName().Name == "System.Net.Ping");
                Check(!HasPing(graphics), "WPF defers unused network references");
                const string ns = "System.Net.NetworkInformation";
                PascalABCCompiler.SyntaxTree.addressed_value nsExpr = new PascalABCCompiler.SyntaxTree.ident("System");
                foreach (string part in ns.Split('.').Skip(1))
                    nsExpr = new PascalABCCompiler.SyntaxTree.dot_node(nsExpr, new PascalABCCompiler.SyntaxTree.ident(part));
                SymScope nsScope = null;
                var names = graphics.GetName(nsExpr, ns, 3, ns.Length + 2, KeywordKind.None, ref nsScope);
                Check(names?.Any(item => item.name == "Ping") == true && !HasPing(graphics),
                    "Namespace completion lists Ping without loading its assembly");
                var withPing = wpf.Replace("end.", "  var ping := new System.Net.NetworkInformation.Ping;\nend.");
                var network = controller.CompileOpenDocument(file, withPing, false);
                Check(HasPing(network), "Qualified type activates the deferred assembly");
                Hover(network, withPing, "ping :=", true, "ping: Ping");
                var importedPing = withPing.Replace("uses GraphWPF;", "uses GraphWPF, System.Net.NetworkInformation;")
                    .Replace("new System.Net.NetworkInformation.Ping", "new Ping");
                Hover(controller.CompileOpenDocument(file, importedPing, false), importedPing,
                    "ping :=", true, "ping: Ping");
            }
#endif

            var restored = controller.CompileOpenDocument(file, text, false);
            Hover(restored, text, "Pick(12", true);
            CodeCompletionController.InvalidateSemanticHover();
            Hover(restored, text, "Pick(12", false);
            DomSyntaxTreeVisitor.use_semantic_for_intellisense = false;
            Hover(controller.CompileOpenDocument(file, text, false), text, "Pick(12", false, "Pick(");
            // Incomplete programs rely on the DOM for both hover and completion.
            var domCalls = @"function Second<T,U>(x: T; y: U): U := y;
function MakeArray<T,U>(x: T; y: U): array of T := Arr(x);
function Flip<T,U>(x: U; y: T): T := y;
function Nest<T,U>(x: T; y: U): List<array of T> := nil;
begin
  var wordValue := Second(1,'abc');
  var numbers := MakeArray(1,'abc');
  var flipped := Flip(1,'abc');
  var explicitValue := Flip&<string,integer>(1,'abc');
  var nested := Nest(1,'abc');
  var nestedItem := nested[0][0];
  var reversedTypes := Second('abc',42);
  wordValue.ToString;
end.".Replace("\r", "");
            var domCallsModel = controller.CompileOpenDocument(file, domCalls, false);
            Hover(domCallsModel, domCalls, "Second(1", false, "function Second(x: integer; y: string): string;");
            Hover(domCallsModel, domCalls, "wordValue :=", false, "var wordValue: string");
            Hover(domCallsModel, domCalls, "numbers :=", false, "var numbers: array of integer");
            Hover(domCallsModel, domCalls, "flipped :=", false, "var flipped: string");
            Hover(domCallsModel, domCalls, "explicitValue :=", false, "var explicitValue: string");
            Hover(domCallsModel, domCalls, "nested :=", false, "var nested: List<array of integer>");
            Hover(domCallsModel, domCalls, "nestedItem :=", false, "var nestedItem: integer");
            Hover(domCallsModel, domCalls, "reversedTypes :=", false, "var reversedTypes: integer");
            SymScope domReceiver = null;
            int memberLine = domCalls.Substring(0, domCalls.IndexOf("wordValue.ToString", StringComparison.Ordinal)).Split('\n').Length - 1;
            var wordMembers = domCallsModel.GetName(new PascalABCCompiler.SyntaxTree.ident("wordValue"),
                "wordValue", memberLine, "  wordValue".Length, KeywordKind.None, ref domReceiver);
            Check(wordMembers != null && Array.Exists(wordMembers, item => item.name == "Substring"),
                "DOM completion offers Substring on the inferred result of Second");

            var clrCalls = @"begin
  var a := new List<integer>;
  var b := a.ConvertAll(x -> x.ToString);
  var converted := b[0];
  var sizes := b.ConvertAll(s -> s.Length);
  var specified := a.ConvertAll&<string>(x -> x.ToString);
  var flags := a.ConvertAll(x -> true);
  converted.ToString;
end.".Replace("\r", "");
            var clrCallsModel = controller.CompileOpenDocument(file, clrCalls, false);
            Hover(clrCallsModel, clrCalls, "ConvertAll(x", false,
                "function List<integer>.ConvertAll(converter: Converter<integer, string>): List<string>;");
            Hover(clrCallsModel, clrCalls, "x -> x.ToString", false, "parameter x: integer");
            Hover(clrCallsModel, clrCalls, "b :=", false, "var b: List<string>");
            Hover(clrCallsModel, clrCalls, "converted :=", false, "var converted: string");
            Hover(clrCallsModel, clrCalls, "sizes :=", false, "var sizes: List<integer>");
            Hover(clrCallsModel, clrCalls, "specified :=", false, "var specified: List<string>");
            Hover(clrCallsModel, clrCalls, "flags :=", false, "var flags: List<boolean>");
            var convertedMembers = clrCallsModel.GetName(new PascalABCCompiler.SyntaxTree.ident("converted"),
                "converted", 7, "  converted".Length, KeywordKind.None, ref domReceiver);
            Check(convertedMembers != null && Array.Exists(convertedMembers, item => item.name == "Substring"),
                "DOM completion offers Substring on ConvertAll result element");

            var clrOwner = CompiledScope.get_type_instance(typeof(FormatterTypes<,>),
                new List<TypeScope> { TypeTable.byte_type, TypeTable.string_type });
            var combineMethod = new CompiledMethodScope(new SymInfo("Combine", SymbolKind.Method, ""),
                typeof(FormatterTypes<,>).GetMethod("Combine"), clrOwner);
            var combined = combineMethod.GetInstance(new List<TypeScope> { TypeTable.string_type, TypeTable.int_type });
            var combinedType = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport
                .GetSimpleDescription(combined.return_type);
            Check(combinedType == "Dictionary<byte, array of integer>", "CLR method result: " + combinedType);

            const string intHolder = "var h := new Holder<integer>;";
            const string stringHolder = "var s := new Holder<string>;";
            foreach (var declarations in new[] { intHolder + " " + stringHolder, stringHolder + " " + intHolder })
            {
                var holderSource = (@"type Holder<T> = class
  data: T;
  function Combine<U>(item: U): (T,U) := (data,item);
  function Echo<U>(item: U): U := item;
  function Pack<U>(item: U): List<array of U> := nil;
end;
begin
  " + declarations + @"
  var firstPair := h.Combine('abc');
  var otherPair := s.Combine(42);
  var lastPair := h.Combine(true);
  var echoed := s.Echo&<integer>(42);
  var packedItems := h.Pack('words');
  var packedWord := packedItems[0][0];
end.").Replace("\r", "");
                var holderModel = controller.CompileOpenDocument(file, holderSource, false);
                Hover(holderModel, holderSource, "Combine('abc'", false,
                    "function Holder<integer>.Combine(item: string): (integer, string);");
                Hover(holderModel, holderSource, "firstPair :=", false, "var firstPair: (integer, string)");
                Hover(holderModel, holderSource, "otherPair :=", false, "var otherPair: (string, integer)");
                Hover(holderModel, holderSource, "lastPair :=", false, "var lastPair: (integer, boolean)");
                Hover(holderModel, holderSource, "echoed :=", false, "var echoed: integer");
                Hover(holderModel, holderSource, "packedWord :=", false, "var packedWord: string");
                Hover(holderModel, holderSource, "item: U", false, "parameter item: U");
            }
            return 0;
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
