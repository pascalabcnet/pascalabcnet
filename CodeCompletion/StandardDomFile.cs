using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace CodeCompletion
{
    // Локальный кеш одного пользователя. Версия графа зависит от сборок,
    // в которых объявлены его узлы, а не только от номера версии среды.
    internal static class StandardDomFile
    {
#if PABCNET_MODERN
        private const string Platform = "net10";
#else
        private const string Platform = "net472";
#endif
        private const int MaxSize = 64 * 1024 * 1024;
        private static readonly string Format = "PABC-DOM-2/" + Platform + "/" +
            string.Join("/", new[] { typeof(StandardDomFile), typeof(PascalABCCompiler.Compiler),
                typeof(PascalABCCompiler.TreeRealization.location), typeof(PascalABCCompiler.Contracts.CodeCompletion.SymInfo) }
                .Select(t => t.Module.ModuleVersionId.ToString("N")));

        internal static string DirectoryOverride;
        internal static string FileName
        {
            get
            {
                var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(root) && DirectoryOverride == null) return null;
                return Path.Combine(DirectoryOverride ?? Path.Combine(root, "PascalABC.NET", "IntelliSense"),
                    "standard-dom-" + Platform + ".bin");
            }
        }

        internal static byte[] Load(string document)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var path = FileName;
                if (path == null || !File.Exists(path)) return null;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                using (var reader = new BinaryReader(stream))
                using (var sha = SHA256.Create())
                {
                    if (stream.Length > MaxSize || reader.ReadString() != Format) return null;
                    var hash = reader.ReadBytes(32);
                    var data = reader.ReadBytes((int)(stream.Length - stream.Position));
                    if (data.Length == 0 || !sha.ComputeHash(data).SequenceEqual(hash))
                        throw new InvalidDataException("Invalid DOM cache checksum");
                    SemanticHoverDiagnostics.Write(document, "stage-dom-file-read", path, timer.ElapsedMilliseconds);
                    return data;
                }
            }
            catch (Exception error)
            {
                SemanticHoverDiagnostics.Write(document, "dom-file-read-error", error.Message, timer.ElapsedMilliseconds);
                return null;
            }
        }

        internal static void Save(string document, byte[] data)
        {
            if (data == null || data.Length > MaxSize - 1024) return;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            string temp = null;
            try
            {
                var path = FileName;
                if (path == null) return;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var writer = new BinaryWriter(new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)))
                using (var sha = SHA256.Create())
                {
                    writer.Write(Format);
                    writer.Write(sha.ComputeHash(data));
                    writer.Write(data);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                temp = null;
                SemanticHoverDiagnostics.Write(document, "stage-dom-file-write", path, timer.ElapsedMilliseconds);
            }
            catch (Exception error)
            {
                SemanticHoverDiagnostics.Write(document, "dom-file-write-error", error.Message, timer.ElapsedMilliseconds);
            }
            finally
            {
                if (temp != null)
                    try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
}
