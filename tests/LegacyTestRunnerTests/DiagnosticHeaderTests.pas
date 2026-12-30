{$reference '..\..\bin\Errors.dll'}
{$reference '..\..\bin\Compiler.dll'}

uses TestRunnerUtils in 'TestRunnerUtils.pas';

begin
  foreach var commentSymbol in new string[]('//', '#') do
  begin
    var prefix := commentSymbol + '!';
    foreach var ending in new string[](#13#10, #10, #13, '') do
    begin
      assert(ExpectedDiagnosticMessage(prefix + ' expected message  ' + ending, commentSymbol) = 'expected message');
      if ending <> '' then
        assert(ExpectedDiagnosticMessage(prefix + ' expected message  ' + ending + 'program code' + #13#10, commentSymbol) = 'expected message');
      assert(ExpectedDiagnosticMessage(prefix + ending, commentSymbol) = '');
    end;
    assert(ExpectedDiagnosticMessage('', commentSymbol) = '');
    assert(ExpectedDiagnosticMessage('begin end.', commentSymbol) = '');
    assert(ExpectedDiagnosticMessage(commentSymbol + ' normal comment', commentSymbol) = '');
  end;
  var expectation := ExpectedDiagnosticMessage('//!contains: Eto.WinForms.dll | Microsoft.WindowsAPICodePack.Shell.dll' + #10, '//');
  assert(MatchesExpectedErrorDiagnostic(expectation,
    'Missing dependencies for C:\suite\Eto.WinForms.dll: Other.dll, Microsoft.WindowsAPICodePack.Shell.dll.'));
  assert(not MatchesExpectedErrorDiagnostic(expectation, 'Missing Microsoft.WindowsAPICodePack.Shell.dll.'));
  assert(not MatchesExpectedErrorDiagnostic(expectation, 'Could not load Eto.WinForms.dll.'));
  assert(not MatchesExpectedErrorDiagnostic('contains: Eto.WinForms.dll | ', 'Eto.WinForms.dll'));
  assert(MatchesExpectedErrorDiagnostic('Exact message', ' Exact message '));
  assert(not MatchesExpectedErrorDiagnostic('Exact message', 'Exact message with an extra detail'));
  assert(FirstLine(#13#10'first non-empty') = 'first non-empty');
  assert(ShouldSkipTest('//exclude' + #10, '//', false));
  assert(ShouldSkipTest('//winonly' + #10, '//', true));
  assert(not ShouldSkipTest('//winonly' + #10, '//', false));
  assert(not ShouldSkipTest('begin end.', '//', true));
  assert(GetErrorTestCategory(System.IO.Path.Combine('errors', 'syntax', 'a.pas')) = 'syntax');
  assert(GetErrorTestCategory(System.IO.Path.Combine('errors', 'semantic', 'a.pas')) = 'semantic');
  assert(GetErrorTestCategory(System.IO.Path.Combine('errors', 'a.pas')) = '');
  Println('PASS TestRunnerUtils: diagnostic headers, skip markers and error test categories');
end.
