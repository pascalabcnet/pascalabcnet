// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)

// Тесты для pcu файлов модулей

{$reference Compiler.dll}
{$reference LanguageIntegrator.dll}

uses System.IO, System.Collections.Generic, System.Linq, PascalABCCompiler;

const
  errorHint = 'If you have any questions, contact @AlexanderZemlyak on GitHub.';

  tempDirName = 'TempForPCUDiffTest';
  
  sourceDirName = '../LibSource';
  compiledDirName = 'Lib';
  // Список стандартных модулей задаётся секцией uses в RebuildStandartModules.pas
  standardModulesSource = '../ReleaseGenerators/RebuildStandartModules.pas';

/// Сравнение размеров файлов (для pcu)
procedure CompareFileSizes(filePath1, filePath2: string; var error: Exception);
begin
  var fileInfo1 := new FileInfo(filePath1);
  var fileInfo2 := new FileInfo(filePath2);
  
  if fileInfo1.Length <> fileInfo2.Length then
  begin
    error := new Exception($'File sizes of {fileInfo1.Name} differ: first - {fileInfo1.Length} vs second - {fileInfo2.Length}. {errorHint}');
    exit;
  end;
end;

/// Проверка, что предварительно собраны все стандартные модули:
/// тесты требуют наличия всех PCU из списка standardModulesSource в compiledDirName
procedure CheckStandardModulesCompiled;
begin
  var bootstrapText := &File.ReadAllText(standardModulesSource);
  var usesStart := bootstrapText.IndexOf('uses');
  var usesEnd := bootstrapText.IndexOf(';', usesStart + 4);
  if (usesStart < 0) or (usesEnd <= usesStart) then
    raise new Exception($'Cannot read the standard module list from {standardModulesSource}. {errorHint}');
  
  var standardModuleNames := bootstrapText.Substring(usesStart + 4, usesEnd - usesStart - 4)
    .Split(',')
    .Select(name -> name.Trim())
    .Where(name -> name <> '')
    .ToList();
  
  var missingPcu := standardModuleNames
    .Where(name -> not &File.Exists(Path.Combine(compiledDirName, name + '.pcu')))
    .ToList();
  
  if missingPcu.Count > 0 then
  begin
    var missingList := string.Join(', ', missingPcu.ToArray());
    raise new Exception($'Not all standard modules are precompiled: {missingPcu.Count} PCU file(s) not found in {compiledDirName} ({missingList}). These tests require prebuilt standard modules; rebuild them first with RebuildStandartModules.pas /rebuild /noconsole /pcuonly. {errorHint}');
  end;
end;

begin
  Languages.Integration.LanguageIntegrator.LoadAllLanguages();
  
  var comp := new Compiler();
  comp.InternalDebug.SkipPCUErrors := False;
  // TODO: Флаг ниже вызывает ошибку при компиляции School.pas 
  // comp.InternalDebug.IncludeDebugInfoInPCU := False;
  comp.InternalDebug.CodeGeneration := False;
  
  var co := new CompilerOptions();
  co.Debug := True;
  co.UseDllForSystemUnits := False;
  co.Rebuild := False;
  
  Println('----- Recompiling PCU tests -----');
  
  CheckStandardModulesCompiled();
  
  Directory.CreateDirectory(tempDirName);
  
  // Скомпилированные уже с помощью RebuildStandartModules.pas модули переносим во временную папку.
  // ВАЖНО: Компилировать модули заново обязательно из LibSource, потому что в заголовке pcu, а также при сериализации вызова функции Assert
  // сохраняется полный путь к файлу модуля, а значит этот путь должен быть всегда одинаковым для последующего сравнения pcu
  foreach var filePath in Directory.GetFiles(compiledDirName, '*.pcu') do
    &File.Move(filePath, Path.Combine(tempDirName, Path.GetFileName(filePath)));
  
  var error: Exception;
  
  var standardModuleFileNames := Directory.GetFiles(tempDirName, '*.pcu')
                                         .Select(filePath -> Path.GetFileNameWithoutExtension(filePath));
  
  Println('Recompiling standard modules...');
  
  foreach var fileName in standardModuleFileNames.Select(name -> name + '.pas') do
  begin
    co.SourceFileName := Path.GetFullPath(Path.Combine(sourceDirName, fileName));
    
    // Отдельная компиляция каждого модуля без флага /rebuild
    comp.Compile(co);
    
    if comp.ErrorsList.Count > 0 then
    begin
      error := new Exception($'Compilation of {fileName} failed{NewLine}{comp.ErrorsList[0].ToString()}');
      break;
    end;
  end;
  
  if error = nil then
  begin
    Println('Comparing PCU file versions from before and after recompilation...');
    
    foreach var fileName in standardModuleFileNames.Select(name -> name + '.pcu') do
    begin
      // Сравнение размера версий pcu, полученных до и после перекомпиляции
      CompareFileSizes(Path.Combine(compiledDirName, fileName), Path.Combine(tempDirName, fileName), error);
      if error <> nil then
        break;
    end;
  end;
  
  // возврат исходных pcu в папку Lib
  foreach var filePath in Directory.GetFiles(tempDirName, '*.pcu') do
  begin
    &File.Delete(Path.Combine(compiledDirName, Path.GetFileName(filePath)));
    &File.Move(filePath, Path.Combine(compiledDirName, Path.GetFileName(filePath)));
  end;
  
  Directory.Delete(tempDirName, True);
  
  if error <> nil then
    raise error
  else
    Println('PCU tests completed successfully.');

end.
