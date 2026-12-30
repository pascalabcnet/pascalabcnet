{$savepcu false}

/// Служебные функции тестовых раннеров
unit TestRunnerUtils;

uses System.IO;

/// Возвращает ожидаемое сообщение об ошибке или предупреждении из первой строки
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

/// Сравнивает ожидаемое сообщение с фактическим: точное совпадение либо режим contains: с фрагментами через |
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

/// Возвращает первую непустую строку текста
function FirstLine(content: string): string;
begin
  var lines := content.Split([#13, #10], System.StringSplitOptions.RemoveEmptyEntries);
  Result := lines.Length = 0 ? '' : lines[0];
end;

/// Проверяет, нужно ли пропустить тест по заголовкам //exclude или //winonly
function ShouldSkipTest(content, commentSymbol: string; isUnix: boolean): boolean;
begin
  var first := FirstLine(content);
  Result := first.StartsWith(commentSymbol + 'exclude') or
            (isUnix and first.StartsWith(commentSymbol + 'winonly'));
end;

/// Проверяет, что текущая ОС является Unix-подобной
function IsUnix: boolean;
begin
  Result := (System.Environment.OSVersion.Platform = System.PlatformID.Unix) or
            (System.Environment.OSVersion.Platform = System.PlatformID.MacOSX);
end;

/// Возвращает файлы с указанными расширениями из каталога, отсортированные по имени
function GetFilesByExtensions(path: string; extensions: array of string; searchOption: SearchOption := System.IO.SearchOption.TopDirectoryOnly): array of string;
begin
  if not Directory.Exists(path) then
    exit(new string[0]);

  Result := extensions.SelectMany(ext -> Directory.GetFiles(path, $'*{ext}', searchOption))
                      .OrderBy(fileName -> fileName)
                      .ToArray();
end;

/// Собирает тесты ошибок из корня errors и подкаталогов syntax/semantic
function GetErrorTestFiles(dir: string; extensions: array of string): array of string;
begin
  var files := new System.Collections.Generic.List<string>();
  foreach var subdir in ['', 'syntax', 'semantic'] do
  begin
    var currentDir := subdir = '' ? dir : dir + Path.DirectorySeparatorChar + subdir;
    files.AddRange(GetFilesByExtensions(currentDir, extensions));
  end;
  Result := files.ToArray();
end;

/// Возвращает категорию теста ошибки по подкаталогу (syntax или semantic), иначе пустую строку
function GetErrorTestCategory(fileName: string): string;
begin
  Result := Path.GetFileName(Path.GetDirectoryName(fileName)).ToLower();
  if (Result <> 'syntax') and (Result <> 'semantic') then
    Result := '';
end;

/// Проверяет, что ошибка является синтаксической (наследник SyntaxError)
function IsSyntaxError(err: PascalABCCompiler.Errors.Error): boolean;
begin
  Result := typeof(PascalABCCompiler.Errors.SyntaxError).IsAssignableFrom(err.GetType());
end;

/// Проверяет, что ошибка является семантической (наследник SemanticError или компиляторная ошибка этапа анализа)
function IsSemanticError(err: PascalABCCompiler.Errors.Error): boolean;
begin
  var t := err.GetType();
  Result := typeof(PascalABCCompiler.Errors.SemanticError).IsAssignableFrom(t) or
            typeof(PascalABCCompiler.Errors.CompilerThrownError).IsAssignableFrom(t) or
            typeof(PascalABCCompiler.Errors.CommonCompilerError).IsAssignableFrom(t);
end;

/// Проверяет, соответствует ли ошибка категории теста (syntax или semantic), для пустой категории всегда истинно
function MatchesErrorCategory(err: PascalABCCompiler.Errors.Error; category: string): boolean;
begin
  if category = 'syntax' then
    Result := IsSyntaxError(err)
  else if category = 'semantic' then
    Result := IsSemanticError(err)
  else
    Result := true;
end;

end.
