using CodeCompletion;
using Languages.Facade;
using Languages.Pascal;
using PascalABCNet.LanguageServices;
using PascalABCCompiler.Contracts.Parsers;
using PascalABCCompiler.Errors;

foreach (var assembly in new[]
         {
             typeof(PascalABCCompiler.Compiler).Assembly,
             typeof(CodeCompletionController).Assembly,
             typeof(PascalLanguageService).Assembly
         })
{
    Check(string.Equals(Path.GetDirectoryName(assembly.Location),
        Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),
        StringComparison.OrdinalIgnoreCase),
        $"{assembly.GetName().Name} is loaded from the shared runtime directory");
}
Console.WriteLine("PASS compiler, CodeCompletion and LanguageServices use one runtime directory");

const string fileName = "HeadlessSmoke.pas";
const string source = """
program HeadlessSmoke;

var
  text: string;

begin
  text := 'PascalABC.NET';
  var result := text.Substring(1);
  Writeln(result);
end.
""";

var language = PascalLanguageRegistration.RegisterPascalLanguage();
var secondRegistration = PascalLanguageRegistration.RegisterPascalLanguage();
Check(ReferenceEquals(language, secondRegistration), "Pascal registration is idempotent");
Check(ReferenceEquals(language, LanguageProvider.Instance.MainLanguage), "Pascal is the main language");
Check(
    ReferenceEquals(language, LanguageProvider.Instance.SelectLanguageByExtension(fileName)),
    "A .pas document resolves to the explicitly registered Pascal language");
Console.WriteLine("PASS registration without LoadAllLanguages()");

CodeCompletionBootstrap.Initialize("ru");
Check(
    PascalABCCompiler.StringResourcesLanguage.CurrentTwoLetterISO == "ru",
    "Russian headless bootstrap is active");
Check(PascalABCCompiler.StringResources.Get("CODE_COMPLETION_EXTENSION") == "расширение",
    "Russian code completion label is loaded");
CodeCompletionBootstrap.Initialize("en");
Check(
    PascalABCCompiler.StringResourcesLanguage.CurrentTwoLetterISO == "en",
    "English headless bootstrap is active");
Check(PascalABCCompiler.StringResources.Get("CODE_COMPLETION_EXTENSION") == "extension",
    "Switching to English loads the English code completion label");
Console.WriteLine("PASS bootstrap for ru and en");

Check(source.Length > 0, "Pascal source text is loaded");
Console.WriteLine("PASS Pascal source text loaded");

var lineCountCompiler = new PascalABCCompiler.Compiler();
foreach (var shortSource in new[] { "##\n//\n//", "##\r\n//\r\n//" })
{
    var warnings = new List<CompilerWarning>();
    var shortProgram = lineCountCompiler.ParseText("ShortProgramLineCount.pas", shortSource, new List<Error>(), warnings);
    Check(shortProgram is not null && lineCountCompiler.ErrorsList.Count == 0 && lineCountCompiler.LinesCompiled == 3,
        "empty short program with two comment lines reports three compiled lines");
}

var controller = new CodeCompletionController();
var domConverter = controller.Compile(fileName, source);
Check(domConverter is not null && domConverter.is_compiled, "DomConverter was built");
Check(domConverter!.LastConversionError is null, "Successful DOM conversion has no error");
Console.WriteLine("PASS DomConverter created");

const string memberAccess = "text.Substring";
var memberStart = source.IndexOf(memberAccess, StringComparison.Ordinal);
Check(memberStart >= 0, "Completion marker exists");
var dotOffset = memberStart + "text.".Length;
var completionPrefix = source[..dotOffset];
var completionPosition = GetPosition(completionPrefix, completionPrefix.Length);
var completionContext = new CompletionTriggerContext { DotPressed = true };
var expressionInfo = CompletionExpressionService.AnalyzeAtCaret(
    dotOffset,
    completionPrefix,
    completionPosition.Line,
    completionPosition.Column,
    language.LanguageIntellisenseSupport,
    completionContext,
    PascalABCCompiler.Contracts.Parsers.KeywordKind.None);
var parseResult = CompletionExpressionService.Parse(
    language.Parser,
    fileName,
    expressionInfo.ExpressionText,
    completionContext);
Check(!parseResult.ShouldAbortCompletion && parseResult.Expression is not null, "Completion expression parsed");
var completion = CompletionSymbolService.GetSymbols(
    domConverter,
    completionPosition.Line,
    completionPosition.Column,
    completionContext,
    language.CaseSensitive,
    expressionInfo.ExpressionText,
    expressionInfo.CtrlOrShiftSpaceAfterDot,
    expressionInfo.InsidePatternWithDots,
    expressionInfo.Pattern,
    parseResult.Expression,
    expressionInfo.Keyword,
    smartIntellisense: true,
    namespaceVisibleRange: 0);
var completionNames = completion.Symbols is null
    ? "<null>"
    : string.Join(", ", completion.Symbols.Where(symbol => symbol is not null).Select(symbol => symbol.name));
Check(
    completion.Symbols?.Any(symbol => symbol is not null && symbol.name == "Substring") == true,
    $"Completion after text. contains Substring (expression: {expressionInfo.ExpressionText}; symbols: {completionNames})");
Console.WriteLine("PASS completion after dot");

var hoverOffset = memberStart + "text.".Length + 1;
var hoverPosition = GetPosition(source, hoverOffset);
var hover = HoverService.GetDescription(
    language,
    domConverter,
    fileName,
    source,
    hoverOffset,
    hoverPosition.Line,
    hoverPosition.Column);
Check(!string.IsNullOrWhiteSpace(hover), "Hover returned a description");
Check(hover.Contains("Substring", StringComparison.OrdinalIgnoreCase), "Hover describes Substring");
Console.WriteLine("PASS hover over identifier");

var openParenthesisOffset = memberStart + memberAccess.Length + 1;
var signaturePrefix = source[..openParenthesisOffset];
var signaturePosition = GetPosition(signaturePrefix, signaturePrefix.Length);
var signatureHelp = SignatureHelpService.GetSignatureHelpAtCaret(
    language,
    domConverter,
    fileName,
    signaturePrefix,
    openParenthesisOffset,
    signaturePosition.Line,
    signaturePosition.Column,
    '(',
    currentParameter: 1,
    currentParameterForSelection: 1);
Check(signatureHelp?.Signatures?.Length > 0, "Signature help returned at least one signature");
Check(
    signatureHelp!.Signatures.Any(signature => signature.Contains("Substring", StringComparison.OrdinalIgnoreCase)),
    "Signature help describes Substring");
Console.WriteLine("PASS signature help for method call");

const string invalidSource = "program Broken; begin var value := ; end.";
var invalidDomConverter = controller.Compile("Broken.pas", invalidSource);
Check(!invalidDomConverter.is_compiled, "Invalid source must not produce a compiled DOM");
Console.WriteLine(
    invalidDomConverter.LastConversionError is null
        ? "PASS invalid source rejected before DOM conversion"
        : $"PASS invalid source rejected during DOM conversion: {invalidDomConverter.LastConversionError.GetType().Name}");

const string documentId = "file:///HeadlessSmoke.pas";
var languageService = new PascalLanguageService("en");
var analysis = await languageService.OpenOrUpdateDocumentAsync(documentId, fileName, source, version: 1);
Check(analysis.IsCompiled && analysis.LastConversionError is null, "LanguageServices compiled the document");
Check(
    languageService.Documents.TryGet(documentId, out var storedDocument) && storedDocument?.Version == 1,
    "LanguageServices stores the open document snapshot");

var completionTask = languageService.GetCompletionAfterDotAsync(documentId, dotOffset);
var hoverTask = languageService.GetHoverAsync(documentId, hoverOffset);
var signatureTask = languageService.GetSignatureHelpAsync(documentId, openParenthesisOffset, '(');
await Task.WhenAll(completionTask, hoverTask, signatureTask);

Check(
    completionTask.Result.Any(item => item.Label == "Substring"),
    "LanguageServices completion contains Substring");
Check(
    hoverTask.Result?.Contents.Contains("Substring", StringComparison.OrdinalIgnoreCase) == true,
    "LanguageServices hover describes Substring");
Check(
    signatureTask.Result?.Signatures.Any(
        signature => signature.Label.Contains("Substring", StringComparison.OrdinalIgnoreCase)) == true,
    "LanguageServices signature help describes Substring");
Check(
    signatureTask.Result?.Signatures.Any(signature => signature.Parameters.Count > 0) == true,
    "LanguageServices signature help contains parameters");

long cachedHoverCount = DomSyntaxTreeVisitor.SemanticCompilationCount;
Check((await languageService.GetHoverAsync(documentId, hoverOffset))?.Contents.Contains("Substring") == true,
    "Hover uses the already analyzed document");
Check(DomSyntaxTreeVisitor.SemanticCompilationCount == cachedHoverCount,
    "Hover does not compile an already analyzed document");

const string hoverEditId = "file:///HoverDuringEditing.pas";
const string hoverEditFile = "HoverDuringEditing.pas";
const string hoverEditSource = "begin var s := 'abc'; var x := s.Substring(1); end.";
const string unfinishedHoverEdit = "begin var s := 'abc'; var x := s.Substring( end.";
var hoverEditOffset = hoverEditSource.IndexOf("Substring", StringComparison.Ordinal) + 2;
Check((await languageService.OpenOrUpdateDocumentAsync(hoverEditId, hoverEditFile, hoverEditSource, 1)).IsCompiled,
    "Hover editing fixture has an initial model");
await languageService.QueueDocumentUpdateAsync(hoverEditId, hoverEditFile, unfinishedHoverEdit, 2);
long dirtyHoverCount = DomSyntaxTreeVisitor.SemanticCompilationCount;
Check((await languageService.GetHoverAsync(hoverEditId, hoverEditOffset))?.Contents.Contains("Substring") == true,
    "Hover in an unfinished call uses the previous model before background analysis");
Check((await languageService.GetHoverAsync(documentId, hoverOffset))?.Contents.Contains("Substring") == true,
    "Hover still works while another document is dirty");
Check(DomSyntaxTreeVisitor.SemanticCompilationCount == dirtyHoverCount,
    "Hover does not synchronously flush the pending analysis queue");

const string changedHoverEdit = "begin var s := 42; Println(s); end.";
await languageService.QueueDocumentUpdateAsync(hoverEditId, hoverEditFile, changedHoverEdit, 3);
var declarationOffset = changedHoverEdit.IndexOf("s :=", StringComparison.Ordinal);
HoverInfo? updatedHover = null;
for (int attempt = 0; attempt < 100; attempt++)
{
    await Task.Delay(50);
    updatedHover = await languageService.GetHoverAsync(hoverEditId, declarationOffset);
    if (updatedHover?.Contents.Contains("var s: integer") == true)
        break;
}
Check(updatedHover?.Contents.Contains("var s: integer") == true,
    "The background analysis refreshes hover after the edit");
await languageService.CloseDocumentAsync(hoverEditId);

const string shiftedId = "file:///ShiftedHover.pas";
const string shiftedFile = "ShiftedHover.pas";
const string originalScopes = """
procedure FirstScopeX;
begin
  var localValue := 12345;
  Println(localValue);
end;
procedure SecondScope;
begin
  var localValue := 'abc';
  Println(localValue);
end;
begin end.
""";
const string shiftedScopes = "\n\n\n\n\n" + originalScopes;
var shiftedOffset = shiftedScopes.IndexOf("localValue);", StringComparison.Ordinal);
await languageService.OpenOrUpdateDocumentAsync(shiftedId, shiftedFile, originalScopes, 1);
var secondOffset = originalScopes.LastIndexOf("localValue);", StringComparison.Ordinal);
Check((await languageService.GetHoverAsync(shiftedId, secondOffset))?.Contents.Contains("localValue: string") == true,
    "Before the edit this position belongs to the second procedure");
await languageService.QueueDocumentUpdateAsync(shiftedId, shiftedFile, shiftedScopes, 2);
var shiftedHover = await languageService.GetHoverAsync(shiftedId, shiftedOffset);
Check(shiftedHover?.Contents.Contains("localValue: integer") == true,
    "Hover never borrows the other procedure's local after a line shift: " + shiftedHover?.Contents);
await languageService.CloseDocumentAsync(shiftedId);

const string unfinishedChainId = "file:///UnfinishedHoverChain.pas";
const string unfinishedChain = """
begin
  var a := [12, 5, 8];
  var b := a.Where(x -> x mod 2 = 0).GroupBy(
  b.Println;
end.
""";
await languageService.OpenOrUpdateDocumentAsync(unfinishedChainId, "UnfinishedHoverChain.pas", unfinishedChain, 1);
long unfinishedHoverCount = DomSyntaxTreeVisitor.SemanticCompilationCount;
Check((await languageService.GetHoverAsync(unfinishedChainId,
    unfinishedChain.IndexOf("GroupBy(", StringComparison.Ordinal) + 2))?.Contents.Contains("GroupBy") == true,
    "Opening an unfinished chained call builds a model for hover without signature help");
Check(DomSyntaxTreeVisitor.SemanticCompilationCount == unfinishedHoverCount,
    "Hover on a newly opened unfinished call does not compile");
await languageService.CloseDocumentAsync(unfinishedChainId);

var reverseFile = Path.Combine(Path.GetTempPath(), $"ArrayReverseHover_{Guid.NewGuid():N}.pas");
var reverseId = new Uri(reverseFile).AbsoluteUri;
const string reverseSource = "begin var values: array of byte; values.Reverse; end.";
await languageService.OpenOrUpdateDocumentAsync(reverseId, reverseFile, reverseSource, version: 1);
var reverseHover = await languageService.GetHoverAsync(
    reverseId, reverseSource.IndexOf("Reverse", StringComparison.Ordinal) + 1);
Check(reverseHover?.Contents.Contains("array of byte) function Reverse: sequence of byte;",
    StringComparison.Ordinal) == true, "Array Reverse hover infers byte on .NET 10");

var anonymousFile = Path.Combine(Path.GetTempPath(), $"SemanticHover_{Guid.NewGuid():N}.pas");
var anonymousId = new Uri(anonymousFile).AbsoluteUri;
const string anonymousSource = """
###
var a := (1..18).Sel(i -> new class(f := i, g := i.ToS));
Writeln(a.First.g);
""";
var anonymousAnalysis = await languageService.OpenOrUpdateDocumentAsync(
    anonymousId, anonymousFile, anonymousSource, version: 1);
Check(anonymousAnalysis.IsCompiled, "Unsaved anonymous-class document is analyzed");
var anonymousHover = await languageService.GetHoverAsync(
    anonymousId, anonymousSource.IndexOf("a :=", StringComparison.Ordinal));
Check(anonymousHover?.Contents.Contains("sequence of class", StringComparison.OrdinalIgnoreCase) == true,
    "Semantic hover infers a sequence of anonymous classes from the unsaved document");

const string printDocumentId = "file:///PrintSignature.pas";
const string printSource = """
begin
  Print(1)
end.
""";
var russianLanguageService = new PascalLanguageService("ru");
var printAnalysis = await russianLanguageService.OpenOrUpdateDocumentAsync(
    printDocumentId,
    "PrintSignature.pas",
    printSource,
    version: 1);
Check(printAnalysis.IsCompiled, "Print signature document is analyzed");
var printSignatureOffset = printSource.IndexOf("Print(", StringComparison.Ordinal) + "Print(".Length;
var printSignatureHelp = await russianLanguageService.GetSignatureHelpAsync(
    printDocumentId,
    printSignatureOffset,
    '(');
Check(
    printSignatureHelp?.Signatures.Any(signature =>
        signature.Label.Contains("Print", StringComparison.OrdinalIgnoreCase) &&
        signature.Parameters.Count > 0) == true,
    "Print signature help contains parameters");

const string dateTimeDocumentId = "file:///DateTimeCompletion.pas";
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
var dateTimeInitialAnalysis = await languageService.OpenOrUpdateDocumentAsync(
    dateTimeDocumentId,
    "DateTimeCompletion.pas",
    dateTimeBeforeDot,
    version: 1);
Check(dateTimeInitialAnalysis.IsCompiled, "DateTime document is analyzed before typing dot");
await languageService.QueueDocumentUpdateAsync(
    dateTimeDocumentId,
    "DateTimeCompletion.pas",
    dateTimeAfterDot,
    version: 2);
var dateTimeCaretOffset = dateTimeAfterDot.IndexOf("DateTime.", StringComparison.Ordinal) + "DateTime.".Length;
var dateTimeCompletion = await languageService.GetCompletionAfterDotAsync(
    dateTimeDocumentId,
    dateTimeCaretOffset);
Check(
    new[] { "Now", "Today", "UtcNow" }.All(expected =>
        dateTimeCompletion.Any(item => item.Label == expected)),
    $"DateTime completion contains Now, Today and UtcNow; actual: {string.Join(", ", dateTimeCompletion.Select(item => item.Label))}");
Console.WriteLine("PASS DateTime completion after interactive dot");

const string procedureEditId = "file:///ProcedureEdit.pas";
const string procedureSource = """
procedure First;
begin
  Println(1);
end;
function Second: string;
begin
  var s := 'abc';
  Result := s.Substring(0, 1);
end;
begin end.
""";
int procedureVersion = 0;
await languageService.OpenOrUpdateDocumentAsync(procedureEditId, "ProcedureEdit.pas", procedureSource, ++procedureVersion);
var previousDocument = (DomConverter)CodeCompletionController.comp_modules["ProcedureEdit.pas"];
await previousDocument.SemanticReady.WaitAsync(TimeSpan.FromSeconds(15));
var gate = (SemaphoreSlim)typeof(PascalLanguageService).GetField("SemanticGate",
    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
await gate.WaitAsync();
try
{
    var pendingText = procedureSource.Replace("var s := 'abc';", "var s := 'abc';\n  Println(2);");
    var edit = languageService.QueueDocumentUpdateAsync(procedureEditId, "ProcedureEdit.pas", pendingText, ++procedureVersion);
    Check(edit.IsCompletedSuccessfully, "new text is visible while the analysis gate is held");
    int pendingDot = pendingText.IndexOf("s.Substring", StringComparison.Ordinal) + 2;
    int resultOffset = pendingText.IndexOf("Result :=", StringComparison.Ordinal);
    Check(HoverService.GetPendingDescription("ProcedureEdit.pas", pendingText, resultOffset) == null,
        "Result has no pending index entry");
    var pendingHover = languageService.GetHoverAsync(procedureEditId, resultOffset);
    Check(pendingHover.IsCompletedSuccessfully && pendingHover.Result?.Contents.Contains("string") == true,
        "hover uses the previous DOM before the analysis gate is released");
    var pendingMembers = languageService.GetCompletionAfterDotAsync(procedureEditId, pendingDot);
    var pendingSignature = languageService.GetSignatureHelpAsync(procedureEditId, pendingDot + "Substring(".Length, '(');
    Check(pendingMembers.IsCompletedSuccessfully && pendingMembers.Result.Any(item => item.Label == "Substring"),
        "dot returns before the analysis gate is released");
    Check(pendingSignature.IsCompletedSuccessfully && pendingSignature.Result?.Signatures
        .Any(item => item.Label.Contains("Substring")) == true, "signature returns before the analysis gate is released");
}
finally { gate.Release(); }
foreach (string triggerText in new[] { "s.", "s.Substring(" })
{
    await languageService.OpenOrUpdateDocumentAsync(procedureEditId, "ProcedureEdit.pas", procedureSource, ++procedureVersion);
    var changedBody = procedureSource.Replace("Println(1);", "Println(1);\n  Println(2);")
        .Replace("s.Substring(0, 1);", triggerText + ";");
    await languageService.QueueDocumentUpdateAsync(procedureEditId, "ProcedureEdit.pas", changedBody, ++procedureVersion);
    int caret = changedBody.IndexOf(triggerText, StringComparison.Ordinal) + triggerText.Length;
    if (triggerText == "s.")
        Check((await languageService.GetCompletionAfterDotAsync(procedureEditId, caret)).Any(item => item.Label == "Substring"),
            "dot after an edit in another procedure");
    else
        Check((await languageService.GetSignatureHelpAsync(procedureEditId, caret, '('))?.Signatures
            .Any(item => item.Label.Contains("Substring")) == true, "signature after an edit in another procedure");
    var changedType = changedBody.Replace("'abc'", "Arr(1,2)");
    await languageService.QueueDocumentUpdateAsync(procedureEditId, "ProcedureEdit.pas", changedType, ++procedureVersion);
    caret = changedType.IndexOf(triggerText, StringComparison.Ordinal) + triggerText.Length;
    // The provisional answer may still describe the previous type. Force the
    // current document analysis before checking the final answer.
    await languageService.GetDocumentSymbolsAsync(procedureEditId);
    if (triggerText == "s.")
    {
        var arrayMembers = await languageService.GetCompletionAfterDotAsync(procedureEditId, caret);
        Check(arrayMembers.Any(item => item.Label == "Sum") && !arrayMembers.Any(item => item.Label == "Substring"),
            "dot uses the new receiver type");
    }
    else
        Check((await languageService.GetSignatureHelpAsync(procedureEditId, caret, '('))?.Signatures
            .Any(item => item.Label.Contains("Substring")) != true, "signature rejects the previous receiver type");
}
await languageService.CloseDocumentAsync(procedureEditId);

const string manualId = "file:///ManualCompletion.pas";
await languageService.OpenOrUpdateDocumentAsync(manualId, "ManualCompletion.pas", "Sle", 1);
Check((await languageService.GetCompletionAsync(manualId, 3)).Any(item => item.Label == "Sleep"),
    "Ctrl+Space offers Sleep for Sle at the start of a file");
const string manualBody = "begin\n  var sleepCount := 1;\n  ";
await languageService.OpenOrUpdateDocumentAsync(manualId, "ManualCompletion.pas", manualBody + "\nend.", 2);
await languageService.QueueDocumentUpdateAsync(manualId, "ManualCompletion.pas", manualBody + "Sle\nend.", 3);
var manualItems = await languageService.GetCompletionAsync(manualId, manualBody.Length + 3);
Check(manualItems.Any(item => item.Label == "Sleep") && manualItems.Any(item => item.Label == "sleepCount") &&
    manualItems.All(item => item.Label.StartsWith("Sle", StringComparison.OrdinalIgnoreCase)),
    "Ctrl+Space after typing Sle preserves local and standard names and filters the list");

const string arrayDocumentId = "file:///ArrayAsSpanCompletion.pas";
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
var arrayInitialAnalysis = await languageService.OpenOrUpdateDocumentAsync(
    arrayDocumentId,
    "ArrayAsSpanCompletion.pas",
    arrayBeforeDot,
    version: 1);
Check(arrayInitialAnalysis.IsCompiled, "Array document is analyzed before typing dot");
await languageService.QueueDocumentUpdateAsync(
    arrayDocumentId,
    "ArrayAsSpanCompletion.pas",
    arrayAfterDot,
    version: 2);
var arrayCaretOffset = arrayAfterDot.IndexOf("a.", StringComparison.Ordinal) + "a.".Length;
var arrayCompletion = await languageService.GetCompletionAfterDotAsync(arrayDocumentId, arrayCaretOffset);
Check(
    arrayCompletion.Any(item => item.Label.StartsWith("AsSpan", StringComparison.Ordinal)),
    $"Array completion contains AsSpan; actual: {string.Join(", ", arrayCompletion.Select(item => item.Label))}");
Console.WriteLine("PASS array AsSpan completion after interactive dot");

const string ifCharId = "file:///IfCharCompletion.pas";
const string ifCharSource = """
begin
  var c := ReadChar;
  if c.
end.
""";
var ifPrefixErrors = new List<Error>();
var ifPrefixWarnings = new List<CompilerWarning>();
Check(language.Parser.GetCompilationUnit("IfCharCompletion.pas",
    ifCharSource[..(ifCharSource.IndexOf("c.", StringComparison.Ordinal) + 1)],
    ifPrefixErrors, ifPrefixWarnings, ParseMode.CompletionPrefix, false) is not null &&
    ifPrefixErrors.Count == 0, "Prefix parser accepts the unfinished if condition");
await languageService.QueueDocumentUpdateAsync(ifCharId, "IfCharCompletion.pas", ifCharSource, version: 1);
var ifCharItems = await languageService.GetCompletionAfterDotAsync(
    ifCharId, ifCharSource.IndexOf("c.", StringComparison.Ordinal) + 2);
Check(ifCharItems.Any(item => item.Label.StartsWith("IsDigit", StringComparison.OrdinalIgnoreCase)),
    "ReadChar result offers IsDigit in an unfinished if condition");
await languageService.CloseDocumentAsync(ifCharId);

const string forStringId = "file:///ForStringCompletion.pas";
const string forStringSource = """
begin
  var s := ReadString;
  for var i := 1 to s.
end.
""";
await languageService.QueueDocumentUpdateAsync(forStringId, "ForStringCompletion.pas", forStringSource, version: 1);
var forStringItems = await languageService.GetCompletionAfterDotAsync(
    forStringId, forStringSource.IndexOf("s.", StringComparison.Ordinal) + 2);
Check(forStringItems.Any(item => string.Equals(item.Label, "Length", StringComparison.OrdinalIgnoreCase)),
    "ReadString result offers Length in an unfinished for loop bound");
await languageService.CloseDocumentAsync(forStringId);

var forParseErrors = new List<Error>();
var forParseWarnings = new List<CompilerWarning>();
const string earlierMissingDo = "begin for var j := 1 to 3; var s := ReadString; for var i := 1 to s";
Check(language.Parser.GetCompilationUnit("ForStringCompletion.pas", earlierMissingDo, forParseErrors,
    forParseWarnings, ParseMode.CompletionPrefix, false) is null && forParseErrors.Count > 0,
    "Completion recovery still reports a missing do in an earlier loop");
Check(language.Parser.GetCompilationUnit("ForStringCompletion.pas", "begin for var i := 1 to 3 end.",
    forParseErrors, forParseWarnings, ParseMode.Normal, false) is null && forParseErrors.Count > 0,
    "Normal parsing still requires do at the end of a loop header");

const string arraySignatureDocumentId = "file:///ArrayAsSpanSignature.pas";
const string arraySignatureSource = """
begin
  var a := Arr(1,2,3,4,5,6);
  var s := a.AsSpan()
end.
""";
var arraySignatureAnalysis = await languageService.OpenOrUpdateDocumentAsync(
    arraySignatureDocumentId,
    "ArrayAsSpanSignature.pas",
    arraySignatureSource,
    version: 1);
Check(arraySignatureAnalysis.IsCompiled, "Array AsSpan signature document is analyzed");
var arraySignatureOffset =
    arraySignatureSource.IndexOf("AsSpan(", StringComparison.Ordinal) + "AsSpan(".Length;
var arraySignatureHelp = await languageService.GetSignatureHelpAsync(
    arraySignatureDocumentId,
    arraySignatureOffset,
    '(');
Check(
    arraySignatureHelp?.Signatures.Any(signature =>
        signature.Label.Contains("AsSpan", StringComparison.OrdinalIgnoreCase)) == true,
    "Array AsSpan signature help contains AsSpan");
Console.WriteLine("PASS array AsSpan signature help");

const string queueDocumentId = "file:///PriorityQueueCompletion.pas";
const string queueBeforeDot = """
uses System.Collections.Generic;

begin
  var q := new PriorityQueue<string,integer>;
  q
end.
""";
const string queueAfterDot = """
uses System.Collections.Generic;

begin
  var q := new PriorityQueue<string,integer>;
  q.
end.
""";
var queueInitialAnalysis = await languageService.OpenOrUpdateDocumentAsync(
    queueDocumentId,
    "PriorityQueueCompletion.pas",
    queueBeforeDot,
    version: 1);
Check(queueInitialAnalysis.IsCompiled, "PriorityQueue document is analyzed before typing dot");
await languageService.QueueDocumentUpdateAsync(
    queueDocumentId,
    "PriorityQueueCompletion.pas",
    queueAfterDot,
    version: 2);
var queueCaretOffset = queueAfterDot.IndexOf("q.", StringComparison.Ordinal) + "q.".Length;
var queueCompletion = await languageService.GetCompletionAfterDotAsync(queueDocumentId, queueCaretOffset);
Check(
    queueCompletion.Any(item => item.Label == "Enqueue"),
    $"PriorityQueue completion contains Enqueue; actual: {string.Join(", ", queueCompletion.Select(item => item.Label))}");
Check(
    queueCompletion.All(item => item.Label != "ReadInteger"),
    "PriorityQueue completion does not contain string.ReadInteger");
Console.WriteLine("PASS PriorityQueue completion uses the correct generic type");

const string queueCallDocumentId = "file:///PriorityQueueCall.pas";
const string queueCallSource = """
uses System.Collections.Generic;

begin
  var q := new PriorityQueue<string,integer>;
  q.Enqueue('low',10)
end.
""";
var queueCallAnalysis = await languageService.OpenOrUpdateDocumentAsync(
    queueCallDocumentId,
    "PriorityQueueCall.pas",
    queueCallSource,
    version: 1);
Check(queueCallAnalysis.IsCompiled, "PriorityQueue call document is analyzed");
var queueHoverOffset = queueCallSource.IndexOf("Enqueue", StringComparison.Ordinal) + 1;
var queueHover = await languageService.GetHoverAsync(queueCallDocumentId, queueHoverOffset);
Check(
    queueHover?.Contents.Contains("Enqueue", StringComparison.OrdinalIgnoreCase) == true,
    "PriorityQueue hover describes Enqueue");
var queueSignatureOffset =
    queueCallSource.IndexOf("Enqueue(", StringComparison.Ordinal) + "Enqueue(".Length;
var queueSignatureHelp = await languageService.GetSignatureHelpAsync(
    queueCallDocumentId,
    queueSignatureOffset,
    '(');
Check(
    queueSignatureHelp?.Signatures.Any(signature =>
        signature.Label.Contains("Enqueue", StringComparison.OrdinalIgnoreCase)) == true,
    "PriorityQueue signature help contains Enqueue");
Check(
    queueSignatureHelp?.Signatures.Any(signature => signature.Parameters.Count >= 2) == true,
    "PriorityQueue signature help contains both parameters");
Console.WriteLine("PASS PriorityQueue hover and signature help");

var dependencyDirectory = Path.Combine(Path.GetTempPath(), "PascalABCNet.HeadlessSmokeTest." + Guid.NewGuid().ToString("N"));
var dependencyFileName = Path.Combine(dependencyDirectory, "DependencyA.pas");
var consumerFileName = Path.Combine(dependencyDirectory, "DependencyB.pas");
var dependencyDocumentId = new Uri(dependencyFileName).AbsoluteUri;
var consumerDocumentId = new Uri(consumerFileName).AbsoluteUri;

const string dependencySourceV1 = """
unit DependencyA;

interface

type
  TDependency = class
    procedure Foo;
  end;

implementation

procedure TDependency.Foo;
begin
end;

end.
""";

const string dependencySourceV2 = """
unit DependencyA;

interface

type
  TDependency = class
    procedure Bar;
  end;

implementation

procedure TDependency.Bar;
begin
end;

end.
""";

const string dependencyBrokenSource = """
unit DependencyA;

interface

type
  TDependency = class
    procedure
  end;

implementation

procedure TDependency.Foo;
begin
  Self.Foo;
end;

end.
""";

const string dependencySourceV3 = """
unit DependencyA;

interface

type
  TDependency = class
    procedure Baz;
  end;

implementation

procedure TDependency.Baz;
begin
end;

end.
""";

const string consumerSource = """
program DependencyB;

uses DependencyA;

var value: TDependency;

begin
  value.Foo;
end.
""";

Directory.CreateDirectory(dependencyDirectory);
File.WriteAllText(dependencyFileName, dependencySourceV1);
File.WriteAllText(consumerFileName, consumerSource);

var dependencyV1 = await languageService.OpenOrUpdateDocumentAsync(
    dependencyDocumentId,
    dependencyFileName,
    dependencySourceV1,
    version: 1);
Check(dependencyV1.IsCompiled, "Dependency A version 1 compiled");
var dependencyConverterBeforeBrokenUpdate =
    CodeCompletionController.comp_modules[dependencyFileName] as DomConverter;
Check(
    dependencyConverterBeforeBrokenUpdate is not null,
    "Dependency A version 1 is stored in the global semantic cache");

var consumerAnalysis = await languageService.OpenOrUpdateDocumentAsync(
    consumerDocumentId,
    consumerFileName,
    consumerSource,
    version: 1);
Check(consumerAnalysis.IsCompiled, "Consumer B compiled against dependency A");

var dependencyMemberOffset = consumerSource.IndexOf("value.", StringComparison.Ordinal) + "value.".Length;
var completionBeforeDependencyChange = await languageService.GetCompletionAfterDotAsync(
    consumerDocumentId,
    dependencyMemberOffset);
Check(
    completionBeforeDependencyChange.Any(item => item.Label == "Foo"),
    "Consumer completion initially contains Foo from dependency A");

File.WriteAllText(dependencyFileName, dependencyBrokenSource);
long dependencyHoverCount = DomSyntaxTreeVisitor.SemanticCompilationCount;
await languageService.GetHoverAsync(consumerDocumentId, dependencyMemberOffset + 1);
Check(DomSyntaxTreeVisitor.SemanticCompilationCount == dependencyHoverCount,
    "Hover does not rebuild a document when a dependency's disk stamp changes");
var brokenDependency = await languageService.OpenOrUpdateDocumentAsync(
    dependencyDocumentId,
    dependencyFileName,
    dependencyBrokenSource,
    version: 2);
Check(!brokenDependency.IsCompiled, "Broken dependency update is reported as failed");
Check(
    languageService.Documents.TryGet(dependencyDocumentId, out var brokenDependencySnapshot) &&
    brokenDependencySnapshot?.Version == 2 &&
    brokenDependencySnapshot.Text == dependencyBrokenSource,
    "Broken dependency snapshot remains the latest editor version");

var completionAfterBrokenDependency = await languageService.GetCompletionAfterDotAsync(
    consumerDocumentId,
    dependencyMemberOffset);
Check(
    completionAfterBrokenDependency.Any(item => item.Label == "Foo"),
    "Consumer keeps the last successful dependency model while A is broken");
Check(
    ReferenceEquals(
        dependencyConverterBeforeBrokenUpdate,
        CodeCompletionController.comp_modules[dependencyFileName] as DomConverter),
    "Broken A keeps its own last successful semantic model");
Console.WriteLine("PASS last successful semantic model survives a broken dependency update");

File.WriteAllText(dependencyFileName, dependencySourceV2);
var dependencyV2 = await languageService.OpenOrUpdateDocumentAsync(
    dependencyDocumentId,
    dependencyFileName,
    dependencySourceV2,
    version: 3);
Check(dependencyV2.IsCompiled, "Dependency A version 2 compiled");

var completionAfterDependencyChange = await languageService.GetCompletionAfterDotAsync(
    consumerDocumentId,
    dependencyMemberOffset);
var completionAfterDependencyChangeLabels = string.Join(
    ", ",
    completionAfterDependencyChange.Select(item => item.Label));
Check(
    completionAfterDependencyChange.Any(item => item.Label == "Bar"),
    $"Consumer completion refreshes Bar after dependency A changes (symbols: {completionAfterDependencyChangeLabels})");
Check(
    completionAfterDependencyChange.All(item => item.Label != "Foo"),
    "Consumer completion drops stale Foo after dependency A changes");
Console.WriteLine("PASS dependency-aware semantic refresh");

File.WriteAllText(dependencyFileName, dependencyBrokenSource);
await languageService.QueueDocumentUpdateAsync(
    dependencyDocumentId,
    dependencyFileName,
    dependencyBrokenSource,
    version: 4);
File.WriteAllText(dependencyFileName, dependencySourceV3);
await languageService.QueueDocumentUpdateAsync(
    dependencyDocumentId,
    dependencyFileName,
    dependencySourceV3,
    version: 5);

var completionAfterBurstUpdate = await languageService.GetCompletionAfterDotAsync(
    consumerDocumentId,
    dependencyMemberOffset);
Check(
    completionAfterBurstUpdate.Any(item => item.Label == "Baz"),
    "Semantic request compiles the latest queued dependency version");
Check(
    completionAfterBurstUpdate.All(item => item.Label != "Foo" && item.Label != "Bar"),
    "Superseded queued dependency versions are not published");
Check(
    languageService.Documents.TryGet(dependencyDocumentId, out var burstDependencySnapshot) &&
    burstDependencySnapshot?.Version == 5,
    "Document storage keeps the newest queued version");
await languageService.QueueDocumentUpdateAsync(
    dependencyDocumentId,
    dependencyFileName,
    dependencyBrokenSource,
    version: 4);
Check(
    languageService.Documents.TryGet(dependencyDocumentId, out var snapshotAfterStaleUpdate) &&
    snapshotAfterStaleUpdate?.Version == 5 &&
    snapshotAfterStaleUpdate.Text == dependencySourceV3,
    "A stale queued version cannot roll back the latest document snapshot");
Console.WriteLine("PASS queued updates coalesce to the latest semantic version");

File.WriteAllText(dependencyFileName, dependencySourceV1);
Check((await languageService.OpenOrUpdateDocumentAsync(
    dependencyDocumentId,
    dependencyFileName,
    dependencySourceV2,
    version: 6)).IsCompiled, "Unsaved dependency version compiled before close");
var completionBeforeDependencyClose = await languageService.GetCompletionAfterDotAsync(
    consumerDocumentId,
    dependencyMemberOffset);
Check(
    completionBeforeDependencyClose.Any(item => item.Label == "Bar") &&
    completionBeforeDependencyClose.All(item => item.Label != "Foo"),
    "Open consumer uses the unsaved dependency model before close");

Check(
    await languageService.CloseDocumentAsync(dependencyDocumentId),
    "Closing the unsaved dependency removes its open document");
Check(
    !languageService.Documents.TryGet(dependencyDocumentId, out _),
    "Closed dependency is removed from document storage");
var completionAfterDependencyClose = await languageService.GetCompletionAfterDotAsync(
    consumerDocumentId,
    dependencyMemberOffset);
Check(
    completionAfterDependencyClose.Any(item => item.Label == "Foo"),
    "Open consumer returns to the dependency model stored on disk after close");
Check(
    completionAfterDependencyClose.All(item => item.Label != "Bar"),
    "Open consumer drops the unsaved dependency model after close");
Console.WriteLine("PASS closing an unsaved dependency restores its disk model");

var unsavedOnlyFileName = Path.Combine(
    dependencyDirectory,
    $"UnsavedOnly_{Guid.NewGuid():N}.pas");
var unsavedOnlyDocumentId = new Uri(unsavedOnlyFileName).AbsoluteUri;
const string unsavedOnlySource = """
program UnsavedOnly;
begin
end.
""";
Check((await languageService.OpenOrUpdateDocumentAsync(
    unsavedOnlyDocumentId,
    unsavedOnlyFileName,
    unsavedOnlySource,
    version: 1)).IsCompiled, "Unsaved-only document compiled");
Check(
    CodeCompletionController.comp_modules[unsavedOnlyFileName] is DomConverter,
    "Unsaved-only document is present in the global semantic cache while open");
Check(
    await languageService.CloseDocumentAsync(unsavedOnlyDocumentId),
    "Unsaved-only document closed");
Check(
    CodeCompletionController.comp_modules[unsavedOnlyFileName] is null,
    "Closing a document without a disk file removes its global semantic cache entry");
Console.WriteLine("PASS closing an unsaved-only document clears its semantic cache");

var chainAFileName = Path.Combine(dependencyDirectory, "ChainA.pas");
var chainBFileName = Path.Combine(dependencyDirectory, "ChainB.pas");
var chainCFileName = Path.Combine(dependencyDirectory, "ChainC.pas");

const string chainASourceV1 = """
unit ChainA;
interface
type
  TBase = class
    procedure OldMember;
  end;
implementation
procedure TBase.OldMember;
begin
end;
end.
""";

const string chainASourceV2 = """
unit ChainA;
interface
type
  TBase = class
    procedure NewMember;
  end;
implementation
procedure TBase.NewMember;
begin
end;
end.
""";

const string chainBSource = """
unit ChainB;
interface
uses ChainA;
type
  TDerived = class(TBase)
  end;
implementation
end.
""";

const string chainCSource = """
program ChainC;
uses ChainB;
var value: TDerived;
begin
  value.OldMember;
end.
""";

File.WriteAllText(chainAFileName, chainASourceV1);
File.WriteAllText(chainBFileName, chainBSource);
File.WriteAllText(chainCFileName, chainCSource);

var chainADocumentId = new Uri(chainAFileName).AbsoluteUri;
var chainBDocumentId = new Uri(chainBFileName).AbsoluteUri;
var chainCDocumentId = new Uri(chainCFileName).AbsoluteUri;

Check((await languageService.OpenOrUpdateDocumentAsync(
    chainADocumentId,
    chainAFileName,
    chainASourceV1,
    version: 1)).IsCompiled, "Transitive dependency A compiled");
Check((await languageService.OpenOrUpdateDocumentAsync(
    chainBDocumentId,
    chainBFileName,
    chainBSource,
    version: 1)).IsCompiled, "Transitive dependency B compiled");
Check((await languageService.OpenOrUpdateDocumentAsync(
    chainCDocumentId,
    chainCFileName,
    chainCSource,
    version: 1)).IsCompiled, "Transitive consumer C compiled");

var chainMemberOffset = chainCSource.IndexOf("value.", StringComparison.Ordinal) + "value.".Length;
Check(
    (await languageService.GetCompletionAfterDotAsync(chainCDocumentId, chainMemberOffset))
        .Any(item => item.Label == "OldMember"),
    "Transitive consumer initially contains OldMember");

File.WriteAllText(chainAFileName, chainASourceV2);
Check((await languageService.OpenOrUpdateDocumentAsync(
    chainADocumentId,
    chainAFileName,
    chainASourceV2,
    version: 2)).IsCompiled, "Transitive dependency A version 2 compiled");

var chainCompletionAfterChange = await languageService.GetCompletionAfterDotAsync(
    chainCDocumentId,
    chainMemberOffset);
Check(
    chainCompletionAfterChange.Any(item => item.Label == "NewMember"),
    "Transitive consumer refreshes NewMember after dependency A changes");
Check(
    chainCompletionAfterChange.All(item => item.Label != "OldMember"),
    "Transitive consumer drops stale OldMember after dependency A changes");
Console.WriteLine("PASS transitive dependency-aware semantic refresh");

var implementationAFileName = Path.Combine(dependencyDirectory, "ImplementationA.pas");
var implementationBFileName = Path.Combine(dependencyDirectory, "ImplementationB.pas");
var implementationCFileName = Path.Combine(dependencyDirectory, "ImplementationC.pas");
var implementationADocumentId = new Uri(implementationAFileName).AbsoluteUri;
var implementationBDocumentId = new Uri(implementationBFileName).AbsoluteUri;
var implementationCDocumentId = new Uri(implementationCFileName).AbsoluteUri;

const string implementationASourceV1 = """
unit ImplementationA;
interface
type TImplementationDependency = class procedure OldMember; end;
implementation
procedure TImplementationDependency.OldMember;
begin
end;
end.
""";

const string implementationASourceV2 = """
unit ImplementationA;
interface
type TImplementationDependency = class procedure NewMember; end;
implementation
procedure TImplementationDependency.NewMember;
begin
end;
end.
""";

const string implementationBSource = """
unit ImplementationB;
interface
procedure Touch;
implementation
uses ImplementationA;
procedure Touch;
var value: TImplementationDependency;
begin
  value.OldMember;
end;
end.
""";

const string implementationCSource = """
program ImplementationC;
uses ImplementationB;
begin
  Touch;
end.
""";

File.WriteAllText(implementationAFileName, implementationASourceV1);
File.WriteAllText(implementationBFileName, implementationBSource);
File.WriteAllText(implementationCFileName, implementationCSource);

Check((await languageService.OpenOrUpdateDocumentAsync(
    implementationADocumentId,
    implementationAFileName,
    implementationASourceV1,
    version: 1)).IsCompiled, "Implementation dependency A compiled");
Check((await languageService.OpenOrUpdateDocumentAsync(
    implementationBDocumentId,
    implementationBFileName,
    implementationBSource,
    version: 1)).IsCompiled, "Implementation-only consumer B compiled");
Check((await languageService.OpenOrUpdateDocumentAsync(
    implementationCDocumentId,
    implementationCFileName,
    implementationCSource,
    version: 1)).IsCompiled, "Transitive implementation consumer C compiled");

var implementationMemberOffset =
    implementationBSource.IndexOf("value.", StringComparison.Ordinal) + "value.".Length;
Check(
    (await languageService.GetCompletionAfterDotAsync(
        implementationBDocumentId,
        implementationMemberOffset)).Any(item => item.Label == "OldMember"),
    "Implementation-only consumer initially contains OldMember");
var implementationCConverterBefore =
    CodeCompletionController.comp_modules[implementationCFileName] as DomConverter;
Check(implementationCConverterBefore is not null, "Transitive implementation consumer has a semantic model");

File.WriteAllText(implementationAFileName, implementationASourceV2);
Check((await languageService.OpenOrUpdateDocumentAsync(
    implementationADocumentId,
    implementationAFileName,
    implementationASourceV2,
    version: 2)).IsCompiled, "Implementation dependency A version 2 compiled");

var implementationCompletionAfterChange = await languageService.GetCompletionAfterDotAsync(
    implementationBDocumentId,
    implementationMemberOffset);
Check(
    implementationCompletionAfterChange.Any(item => item.Label == "NewMember"),
    "Implementation-only consumer refreshes NewMember after dependency A changes");
Check(
    implementationCompletionAfterChange.All(item => item.Label != "OldMember"),
    "Implementation-only consumer drops stale OldMember after dependency A changes");
var implementationCConverterAfter =
    CodeCompletionController.comp_modules[implementationCFileName] as DomConverter;
Check(
    implementationCConverterAfter is not null &&
    !ReferenceEquals(implementationCConverterBefore, implementationCConverterAfter),
    "Implementation-only dependency refresh propagates transitively to C");
Console.WriteLine("PASS implementation uses dependency refresh");
Console.WriteLine("PASS transitive implementation uses dependency refresh");

var invalidAnalysis = await languageService.OpenOrUpdateDocumentAsync(
    "file:///Broken.pas",
    "Broken.pas",
    invalidSource,
    version: 1);
Check(!invalidAnalysis.IsCompiled, "LanguageServices preserves failed conversion state");
Check(await languageService.CloseDocumentAsync(documentId), "LanguageServices closes an open document");
Console.WriteLine("PASS serialized PascalABCNet.LanguageServices round-trip");

Console.WriteLine("All headless IntelliSense smoke checks passed.");

static (int Line, int Column) GetPosition(string text, int offset)
{
    var line = 0;
    var column = 0;

    for (var index = 0; index < offset; index++)
    {
        if (text[index] == '\n')
        {
            line++;
            column = 0;
        }
        else
        {
            column++;
        }
    }

    return (line, column);
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException($"Smoke check failed: {message}");
}
