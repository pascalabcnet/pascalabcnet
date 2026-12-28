# Демо этапа 1

Два сквозных сценария: основной — шифр Чейза (`ChaseCipher`), регрессия — шифр Цезаря
(`CaesarCipher`). Оба проходят цикл DLL → `.nupkg` → push в локальный BaGet → versions/search
→ компиляция `{$package}` → запуск. Пошаговый ручной сценарий с ожидаемыми выводами —
в [DEMO.md](../Demo/DEMO.md) (не дублируется здесь).

## Требования

- Собранный `NuGetTools\PabcNuGet.slnx` (Packager и CLI).
- Собранный `bin-net10` с `pabcnetcclear.exe` (см. [AGENTS.md](../../AGENTS.md)).
- Запущенный локальный BaGet на `http://127.0.0.1:5555/v3/index.json`; если его нет,
  скрипт запустит `baget-local\baget.ps1`. Данные BaGet не сбрасываются.
- `NuGetTools\Demo\NuGet.Config` указывает только на BaGet (`<clear/>`), поэтому
  компиляция демо не обращается к nuget.org.

## Запуск из корня репозитория

Основной сценарий (Chase):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File NuGetTools\Demo\run-chase-demo.ps1
```

Регрессия (Caesar):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File NuGetTools\Demo\run-demo.ps1
```

Оба скрипта собирают slnx, собирают библиотеку и мини-тесты, пакуют её нашим Packager,
публикуют нашим CLI, проверяют `versions`/`search`, удаляют `Demo\.cache`, компилируют
`demo-chase.pas`/`demo.pas` на чистом кеше и запускают результат через `dotnet`.

## ChaseCipher (основной)

- Библиотека: `NuGetTools/Demo/ChaseCipher`, `namespace ChaseCipher`, класс `Chase`,
  единственный метод `Encrypt(string word) → string`. Множитель 9, таблица 3×10,
  `BigInteger` для длинных слов; валидны `A–Z` и `@`.
- Пакет: `ChaseCipher 1.0.0`; внутри `lib/net10.0/ChaseCipher.dll`.
- Потребитель: `NuGetTools\Demo\demo-chase.pas`.

Ожидаемый итог:

```text
1.0.0
ChaseCipher 1.0.0
  Authors: PascalABC.NET
  Description: Шифр Чейза для демонстрации локального NuGet.
  Dependencies: нет
...
OK
ODBPNO
LCφλPCU
ИТОГ: демо пройдено.
```

`ODBPNO` — `Chase.Encrypt("HELLO")`; `LCφλPCU` — `Chase.Encrypt("PASCAL")`.
Раскладка кеша после компиляции:

```text
Demo\.cache\chasecipher\1.0.0\chasecipher.1.0.0.nupkg
Demo\.cache\chasecipher\1.0.0\chasecipher.nuspec
Demo\.cache\chasecipher\1.0.0\lib\net10.0\ChaseCipher.dll
Demo\.cache\chasecipher\1.0.0\chasecipher.1.0.0.nupkg.sha512
Demo\.cache\chasecipher\1.0.0\.nupkg.metadata
```

## CaesarCipher (регрессия)

- Библиотека: `NuGetTools/Demo/CaesarCipher`, `Caesar.Encrypt/Decrypt`, сдвиг 3.
- Пакет: `CaesarCipher 1.0.0`; потребитель — `NuGetTools\Demo\demo.pas`.
- Ожидаемый вывод: `Тулезх, плу!`, затем `ИТОГ: демо пройдено.`

## 409 при повторной публикации

BaGet не перезаписывает версию. Первый запуск печатает
`Опубликовано: <файл> → http://127.0.0.1:5555/v3/index.json`; повторный — 409:

```text
Не удалось опубликовать: пакет уже существует (409).
   Пакет уже опубликован (409) - продолжаем.
```

Для скриптов это штатный успех: пакет уже в репозитории. Если нужно проверить именно
первую публикацию, поднимите версию в библиотеке/скрипте или очистите данные BaGet
(см. [baget-local.md](baget-local.md)).
