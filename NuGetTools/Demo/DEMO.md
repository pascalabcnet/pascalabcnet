# Демонстрация этапа 1: DLL → .nupkg → publish → search

Сценарий показывает полный цикл на локальном BaGet: собираем библиотеку `CaesarCipher`,
пакуем её нашим Packager, публикуем нашим CLI, находим через поиск и используем в
PascalABC.NET-программе через `{$package}`.

Все команды выполняются из папки `NuGetTools\Demo` (здесь лежат `NuGet.Config` и `demo.pas`):

```powershell
cd <корень репозитория>\NuGetTools\Demo
```

Требования: .NET SDK 10, собранный `bin-net10` (см. AGENTS.md), локальный BaGet из
`NuGetTools/baget-local` (данные — в `..\..\BaGetData`, вне репозитория).

## Шаг 0. Проверить BaGet

```powershell
(Invoke-RestMethod http://127.0.0.1:5555/v3/index.json).version
```

Ожидается `3.0.0`. Если сервер не запущен:

```powershell
..\baget-local\baget.ps1
```

Скрипт поднимет BaGet на `http://127.0.0.1:5555`, ApiKey `PABC-LOCAL-KEY`.

## Шаг 1. Собрать инструменты и библиотеку

```powershell
dotnet build ..\PabcNuGet.slnx -c Release -v q --nologo
dotnet build CaesarCipher\CaesarCipher.csproj -c Release -v q --nologo
```

Ожидается «Сборка успешно завершена», 0 предупреждений.

## Шаг 2. Прогнать мини-тесты

```powershell
dotnet run --project CaesarCipher.Tests\CaesarCipher.Tests.csproj -c Release -v q --nologo
```

Ожидается:

```text
OK
```

Проверяются round-trip, границы `я→в`, `z→c`, `ё→и`, регистр, не-буквы и сдвиг 3 по умолчанию.

## Шаг 3. Упаковать DLL в .nupkg

```powershell
dotnet ..\PabcNuGet.Packager\bin\Release\net10.0\PabcNuGet.Packager.dll `
  CaesarCipher\bin\Release\net10.0\CaesarCipher.dll `
  CaesarCipher 1.0.0 PascalABC.NET "Шифр Цезаря для демонстрации локального NuGet." net10.0
```

Ожидается путь к файлу:

```text
D:\...\NuGetTools\Demo\CaesarCipher.1.0.0.nupkg
```

Внутри пакета DLL лежит в `lib/net10.0/CaesarCipher.dll`.

## Шаг 4. Опубликовать нашим CLI

```powershell
dotnet ..\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll push CaesarCipher.1.0.0.nupkg `
  --source http://127.0.0.1:5555/v3/index.json --api-key PABC-LOCAL-KEY
```

Первый запуск:

```text
Опубликовано: CaesarCipher.1.0.0.nupkg → http://127.0.0.1:5555/v3/index.json
```

Повторная публикация той же версии — это нормально, BaGet отвечает 409:

```text
Не удалось опубликовать: пакет уже существует (409).
```

Считаем это успехом: пакет уже в репозитории. Для новой версии поменяйте `1.0.0`
в шаге 3 и в `demo.pas`.

## Шаг 5. Найти пакет через CLI

```powershell
dotnet ..\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll versions CaesarCipher --source http://127.0.0.1:5555/v3/index.json
dotnet ..\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll search CaesarCipher --source http://127.0.0.1:5555/v3/index.json
```

Ожидается:

```text
1.0.0
CaesarCipher 1.0.0
  Authors: PascalABC.NET
  Description: Шифр Цезаря для демонстрации локального NuGet.
  Dependencies: нет
```

## Шаг 6. Скомпилировать и запустить demo.pas

Содержимое `demo.pas`:

```pascal
{$package CaesarCipher 1.0.0}
uses CaesarCipher;

begin
  Println(Caesar.Encrypt('Привет, мир!'));
end.
```

Компиляция на чистом кеше (кеш — внутри `Demo`, в git не попадает):

```powershell
Remove-Item .cache -Recurse -Force -ErrorAction SilentlyContinue
$env:NUGET_PACKAGES = "$PWD\.cache"
..\..\bin-net10\pabcnetcclear.exe demo.pas
```

Компилятор печатает `OK` и создаёт `demo.exe` рядом с `demo.pas`. Запуск:

```powershell
dotnet .\demo.exe
```

Ожидается:

```text
Тулезх, плу!
```

Пакет взят из локального BaGet по `NuGet.Config` (источник только `http://127.0.0.1:5555/v3/index.json`,
`<clear/>` отключает nuget.org). Раскладка кеша после компиляции:

```text
.cache\caesarcipher\1.0.0\caesarcipher.1.0.0.nupkg
.cache\caesarcipher\1.0.0\caesarcipher.nuspec
.cache\caesarcipher\1.0.0\lib\net10.0\CaesarCipher.dll
.cache\caesarcipher\1.0.0\caesarcipher.1.0.0.nupkg.sha512
.cache\caesarcipher\1.0.0\.nupkg.metadata
```

`dotnet .\demo.exe` (а не `.\demo.exe`) нужен, чтобы приложение нашло .NET 10
через сгенерированный `demo.runtimeconfig.json`.

## Шаг 7. Итог

Полный цикл пройден: DLL → .nupkg → publish → search → restore → запуск.
Остановить BaGet (данные сохраняются):

```powershell
..\baget-local\baget.ps1 -Stop
```

## Резервный сценарий

Все шаги 0–7 одной командой:

```powershell
.\run-demo.ps1
```

Скрипт сам поднимет BaGet, соберёт и упакует библиотеку, опубликует пакет
(409 считает успехом), выполнит поиск, скомпилирует `demo.pas` на чистом кеше
и проверит вывод `Тулезх, плу!`.