# Известные падения тестов (классификация)

Дата: 2026-11-30. Окружение: Windows, .NET SDK 10.0.8, `bin-net10` собран
`scripts\build-net10-runtime.ps1 -Configuration Release`.
Все режимы offline, запуск:
`dotnet run --project tests\NuGetRestoreTests\NuGetRestoreTests.csproj -c Release -p:PABCNET_LEGACY_ONLY=false -- <флаг>`
(каждый режим сначала прогоняет базовые 7 тестов — они PASS).

Влияние на цикл Проекта №1 (DLL → .nupkg → publish → search): падения лежат
в LSP/IntelliSense-слое и в диагностике, критический путь не задевают.
Не исправлялись (вне скоупа этапа 1).

## 1. LSP: возврат на версию 1.0.0 (default)

- Режим: без флага (default).
- Место: `tests/NuGetRestoreTests/Program.cs:789` —
  «LSP did not restore the original package DLL after switching back to 1.0.0».
  Перед этим PASS на переключении 1.0.0 → 1.1.0 (строка ~779).
- Гипотеза (LSP/кэш моделей): после `didChange` на 1.1.0 IntelliSense-модель
  кэширует типы из DLL 1.1.0; при возврате 1.0.0 completion всё ещё отдаёт
  `OnlyInV2`.
- Воспроизведение: 2/2.
- Влияние: LSP-интеграция не входит в этап 1; консольный компилятор и restore
  не затронуты.

## 2. Controller: completion не видит член пакета

- Режим: `--controller`.
- Место: `tests/NuGetRestoreTests/Program.cs:749` —
  «LSP completion did not expose the NuGet package member»; падает на первом
  completion после старта контроллера (в default-прогоне шаг PASS).
- Гипотеза (LSP/кэш моделей): completion возвращается до перестройки модели
  IntelliSense после restore; кэш/готовность модели. Отдельного подтверждения нет.
- Влияние: controller-интеграция вне этапа 1; CLI-путь не затронут.

## 3. Module IntelliSense: ALC не выгружается

- Режим: `--module-intellisense` (после 11 PASS).
- Место: `TreeConverter/NetWrappers/CollectibleReferenceManager.cs:468-470`
  (`REFERENCE_CONTEXT_NOT_UNLOADED`: «The previous reference
  AssemblyLoadContext is still referenced by the compiler»).
- Гипотеза (отдельный механизм, не кэш LSP): долгоживущий компилятор/модель
  IntelliSense держит `Assembly`/`Type` из прошлого поколения collectible ALC;
  `StartNextGeneration` не может выгрузить контекст после 10 циклов GC.
- Влияние: серия пересборок в одном процессе IntelliSense; одноразовая
  компиляция CLI не страдает.

## 4. Module packages: нет предупреждения о совместимой версии

- Режим: `--module-packages` (после 28 PASS).
- Место: `tests/NuGetRestoreTests/ModulePackageTests.cs:314-316` —
  «Compatible version resolution must produce a warning».
- Гипотеза (диагностика restore, не резолюция): `Compiler.cs:1041-1044`
  отправляет текст `COMPILATIONERROR_PACKAGE_DEPENDENCY_RESOLVED`
  через событие `OnCompilerMessage`, а не в `Warnings`; in-process тест
  событие не подписывает. Версия при этом выбирается корректно.
- Влияние: только видимость предупреждения; на сборку и публикацию не влияет.