using System.Collections.Generic;
using Languages.Facade;
using PascalABCCompiler.SyntaxTreeConverters;

namespace Languages.Example
{
    /// <summary>
    /// Демонстрационный язык.
    /// Программа на нем может содержать только:
    /// 1) Присваивания целых констант
    /// 2) Вызов функций модуля PABCSystem с передачей им параметром одной константы или переменной
    /// </summary>
    public class ExampleLanguage : BaseLanguage
    {
        public ExampleLanguage() : base(BuildLanguageComponents()) { }

        private static LanguageComponents BuildLanguageComponents()
        {
            var languageInformation = new Frontend.Data.ExampleLanguageInformation();

            var parser = new Frontend.Wrapping.ExampleLanguageParser(languageInformation);

            return new LanguageBuilder()
                .WithInfo(languageInformation)
                .WithParser(parser)
                .WithSyntaxConverters(new ISyntaxTreeConverter[] { new DefaultSyntaxTreeConverter() })
                .Build();
        }

        public override void SetSyntaxTreeToSemanticTreeConverter()
        {
            // используем конвертор главного языка платформы (PascalABC.NET)
            SyntaxTreeToSemanticTreeConverter = LanguageProvider.Instance.MainLanguage.SyntaxTreeToSemanticTreeConverter;
        }

    }
}
