# Демонстрация этапа 1: DLL → .nupkg → publish → search

Основной сценарий — библиотека `ChaseCipher` (шифр Чейза). Показываем полный цикл
на локальном BaGet: собираем библиотеку, пакуем нашим Packager, публикуем нашим CLI,
находим через поиск и используем в PascalABC.NET-программе через `{$package}`.

Все команды выполняются из папки `NuGetTools\Demo` (здесь лежат `NuGet.Config`,
`demo-chase.pas` и `run-chase-demo.ps1`):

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
dotnet build ChaseCipher\ChaseCipher.csproj -c Release -v q --nologo
```

Ожидается «Сборка успешно завершена», 0 предупреждений.

## Шаг 2. Прогнать мини-тесты

```powershell
dotnet run --project ChaseCipher.Tests\ChaseCipher.Tests.csproj -c Release -v q --nologo
```

Ожидается:

```text
OK
```

Проверяются векторы `HELLO → ODBPNO`, `A → UZ`, `hello → ODBPNO`, `PASCAL → LCφλPCU`,
длинное слово (BigInteger), `@`, пустая строка и неизвестный символ.

## Шаг 3. Упаковать DLL в .nupkg

```powershell
dotnet ..\PabcNuGet.Packager\bin\Release\net10.0\PabcNuGet.Packager.dll `
  ChaseCipher\bin\Release\net10.0\ChaseCipher.dll `
  ChaseCipher 1.0.0 PascalABC.NET "Шифр Чейза для демонстрации локального NuGet." net10.0
```

Ожидается путь к файлу:

```text
D:\...\NuGetTools\Demo\ChaseCipher.1.0.0.nupkg
```

Внутри пакета DLL лежит в `lib/net10.0/ChaseCipher.dll`.

## Шаг 4. Опубликовать нашим CLI

```powershell
dotnet ..\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll push ChaseCipher.1.0.0.nupkg `
  --source http://127.0.0.1:5555/v3/index.json --api-key PABC-LOCAL-KEY
```

Первый запуск:

```text
Опубликовано: ChaseCipher.1.0.0.nupkg → http://127.0.0.1:5555/v3/index.json
```

Повторная публикация той же версии — это нормально, BaGet отвечает 409:

```text
Не удалось опубликовать: пакет уже существует (409).
```

Считаем это успехом: пакет уже в репозитории. Для новой версии поменяйте `1.0.0`
в шаге 3 и в `demo-chase.pas`.

## Шаг 5. Найти пакет через CLI

```powershell
dotnet ..\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll versions ChaseCipher --source http://127.0.0.1:5555/v3/index.json
dotnet ..\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll search ChaseCipher --source http://127.0.0.1:5555/v3/index.json
```

Ожидается:

```text
1.0.0
ChaseCipher 1.0.0
  Authors: PascalABC.NET
  Description: Шифр Чейза для демонстрации локального NuGet.
  Dependencies: нет
```

## Шаг 6. Скомпилировать и запустить demo-chase.pas

Содержимое `demo-chase.pas`:

```pascal
{$package ChaseCipher 1.0.0}
begin
  writeln(ChaseCipher.Chase.Encrypt('HELLO'));
  writeln(ChaseCipher.Chase.Encrypt('PASCAL'));
end.
```

Компиляция на чистом кеше (кеш — внутри `Demo`, в git не попадает):

```powershell
Remove-Item .cache -Recurse -Force -ErrorAction SilentlyContinue
$env:NUGET_PACKAGES = "$PWD\.cache"
..\..\bin-net10\pabcnetcclear.exe demo-chase.pas
```

Компилятор печатает `OK` и создаёт `demo-chase.exe` рядом с `demo-chase.pas`. Запуск:

```powershell
dotnet .\demo-chase.exe
```

Ожидается:

```text
ODBPNO
LCφλPCU
```

`LCφλPCU` — вектор для `PASCAL` из эталонного Python-скрипта; греческие символы
берутся из таблицы шифра.

Пакет взят из локального BaGet по `NuGet.Config` (источник только
`http://127.0.0.1:5555/v3/index.json`, `<clear/>` отключает nuget.org). Раскладка кеша:

```text
.cache\chasecipher\1.0.0\chasecipher.1.0.0.nupkg
.cache\chasecipher\1.0.0\chasecipher.nuspec
.cache\chasecipher\1.0.0\lib\net10.0\ChaseCipher.dll
.cache\chasecipher\1.0.0\chasecipher.1.0.0.nupkg.sha512
.cache\chasecipher\1.0.0\.nupkg.metadata
```

`dotnet .\demo-chase.exe` (а не `.\demo-chase.exe`) нужен, чтобы приложение нашло
.NET 10 через сгенерированный `demo-chase.runtimeconfig.json`.

## Шаг 7. Итог

Полный цикл пройден: DLL → .nupkg → publish → search → restore → запуск.
Остановить BaGet (данные сохраняются):

```powershell
..\baget-local\baget.ps1 -Stop
```

## Резервный сценарий

Все шаги 0–7 одной командой:

```powershell
.\run-chase-demo.ps1
```

Скрипт сам поднимет BaGet, соберёт и упакует библиотеку, опубликует пакет
(409 считает успехом), выполнит поиск, скомпилирует `demo-chase.pas` на чистом кеше
и проверит `ODBPNO` и `LCφλPCU`.

## Регрессия: шифр Цезаря

`CaesarCipher` и `demo.pas` оставлены как отдельная проверка:

```powershell
.\run-demo.ps1
```

Ожидается `Тулезх, плу!` и `ИТОГ: демо пройдено.`.
