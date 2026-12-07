// Diagnostic annotations occupy the first physical line, independent of OS line endings.
function ExpectedDiagnosticMessage(content, commentSymbol: string): string;
begin
  var prefix := commentSymbol + '!';
  if not content.StartsWith(prefix) then
    exit('');
  var lineEnd := content.IndexOfAny([#13, #10]);
  if lineEnd < 0 then
    lineEnd := content.Length;
  Result := content.Substring(prefix.Length, lineEnd - prefix.Length).Trim;
end;

// Режим contains: требует, чтобы сообщение содержало все фрагменты, разделённые знаком |.
function MatchesExpectedErrorDiagnostic(expected, actual: string): boolean;
begin
  var marker := 'contains:';
  if not expected.StartsWith(marker, System.StringComparison.Ordinal) then
    exit(actual.Trim = expected);

  foreach var fragment in expected.Substring(marker.Length).Split(new char[]('|')) do
  begin
    var text := fragment.Trim;
    if (text = '') or (actual.IndexOf(text, System.StringComparison.Ordinal) < 0) then
      exit(false);
  end;
  Result := true;
end;
