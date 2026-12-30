using Languages.Facade;
using NuGet.Versioning;
using PascalABCCompiler;
using PascalABCCompiler.Contracts.Parsers;
using PascalABCCompiler.Errors;
using PascalABCCompiler.Parsers;
using PascalABCCompiler.SyntaxTree;
using PascalABCNet.PackageServices;

namespace PascalABCNet.Build;

/// <summary>Discovers active requirements using the language parser, never text matching.</summary>
internal sealed class ProjectPackageCollector(Compiler compiler, ProjectDescription project)
{
    private readonly HashSet<string> visited = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private readonly Dictionary<string, (PackageRequirement Requirement, string Origin)> packages = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, ProjectPackageOrigin> Origins { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<PackageRequirement> Collect()
    {
        foreach (var package in project.PackageReferences) Add(package.Id, package.Version, project.ProjectFile, 1, 1);
        Visit(project.MainFile, true);
        return packages.Values.Select(p => p.Requirement).OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void Add(string id, string version, string file, int line, int column)
    {
        if (!NuGetVersion.TryParse(version, out var parsed)) throw new ProjectException("Нужна точная версия пакета " + id + ": " + version, file, line, column);
        version = parsed.ToNormalizedString();
        string origin = file + ":" + line;
        if (packages.TryGetValue(id, out var previous))
        {
            if (previous.Requirement.Version != version)
                throw new ProjectException("Конфликт версий " + id + ": " + previous.Requirement.Version + " (" + previous.Origin + ") и " + version + " (" + origin + ")", file, line, column);
        }
        else
        {
            packages.Add(id, (new PackageRequirement(id, version), origin));
            Origins.Add(id, new ProjectPackageOrigin(file, line, column));
        }
    }

    private void Visit(string file, bool main = false)
    {
        file = Path.GetFullPath(file);
        if (!visited.Add(file)) return;
        var language = LanguageProvider.Instance.SelectLanguageByExtension(file);
        var errors = new List<Error>();
        var defines = new List<string> { "PASCALABC", "PABCNET_MODERN", compiler.CompilerOptions.Debug ? "DEBUG" : "RELEASE" };
        defines.AddRange(compiler.CompilerOptions.ForceDefines);
        var tree = language.Parser.GetCompilationUnit(file, compiler.GetSourceFileText(file), errors,
            new List<CompilerWarning>(), ParseMode.Normal, !main, defines);
        if (errors.Count > 0) throw errors[0];
        if (tree == null) throw new ProjectException("Не удалось разобрать Pascal-файл.", file);
        if (main && tree is not program_module) throw new ProjectException("Для Exe нужен главный файл программы, не unit/library.", file);
        foreach (var directive in tree.compiler_directives ?? new List<compiler_directive>())
        {
            string name = directive.Name.text.ToLowerInvariant();
            string value = (directive.Directive?.text ?? "").Trim().Trim('\'', '"');
            string origin = directive.source_context?.FileName ?? file;
            int line = directive.source_context?.begin_position.line_num ?? 1;
            int column = directive.source_context?.begin_position.column_num ?? 1;
            if (name == "package")
            {
                var parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 2) throw new ProjectException("Ожидается {$package PackageId exact-version}.", origin, line, column);
                Add(parts[0], parts[1], origin, line, column);
            }
            if ((name == "target" && !value.Equals("core", StringComparison.OrdinalIgnoreCase)) ||
                (name == "platform" && !value.Equals("anycpu", StringComparison.OrdinalIgnoreCase)) ||
                (name == "apptype" && !value.Equals("console", StringComparison.OrdinalIgnoreCase)) ||
                name is "targetframework" or "includenamespace" or "savepcu")
                throw new ProjectException("Директива " + name + " не поддерживается в этом SDK-прототипе или конфликтует с Exe/Core.", origin, line, column);
        }
        var lists = tree is program_module program ? new[] { program.used_units } :
            tree is unit_module unit ? new[] { unit.interface_part?.uses_modules, unit.implementation_part?.uses_modules } : [];
        foreach (var list in lists)
        {
            if (list == null) continue;
            foreach (var item in list.units)
            {
                string name;
                bool explicitPath = item is uses_unit_in;
                if (item is uses_unit_in located) name = located.in_file.Value;
                else
                {
                    if (item.name?.idents.Count != 1) continue; // Qualified .NET namespace.
                    name = item.name.idents[0].name;
                    if (language.LanguageInformation.SpecialModulesAliases?.TryGetValue(name, out var alias) == true) name = alias;
                }
                string? source = compiler.FindSourceFileName(name, Path.GetDirectoryName(file), out _, language);
                if (source != null) Visit(source);
                else if (explicitPath || compiler.FindPCUFileName(name, Path.GetDirectoryName(file), out _, language) != null)
                    throw new ProjectException("Нужен исходник используемого модуля: " + name + ". PCU-only пользовательские модули в прототипе не поддерживаются.", file);
                // Unknown unqualified uses may also be a .NET namespace; compiler validates it.
            }
        }
    }
}
