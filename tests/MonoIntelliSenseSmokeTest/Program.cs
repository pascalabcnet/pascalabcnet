using System;
using System.IO;
using CodeCompletion;
using Languages.Integration;

internal static class Program
{
    private static int Main()
    {
        string directory = AppDomain.CurrentDomain.BaseDirectory;
        LanguageIntegrator.LoadAllLanguages();
        CodeCompletionBootstrap.Initialize("en");
        CodeCompletionController.comp.CompilerOptions.SystemDirectory = directory;
        CodeCompletionController.StandartDirectories["%PABCSYSTEM%"] = directory;
        CodeCompletionController.StandartDirectories["%LIBSOURCEDIRECTORY%"] = Path.Combine(directory, "LibSource");

        const string source = "begin\n  var s := 'abc';\n  Println(s.Length);\nend.";
        string fileName = Path.Combine(directory, "MonoIntelliSenseSmokeTest.pas");
        var model = new CodeCompletionController().Compile(fileName, source);
        if (!model.is_compiled || model.LastConversionError != null)
        {
            Console.Error.WriteLine("FAIL: IntelliSense did not build a Pascal model.");
            if (model.LastConversionError != null)
                Console.Error.WriteLine(model.LastConversionError);
            return 1;
        }

        Console.WriteLine("PASS: IntelliSense built a Pascal model.");
        return 0;
    }
}
