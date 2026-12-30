using PascalABCCompiler.Contracts.Parsers;
using PascalABCCompiler.Parsers;


namespace Languages.Example.Frontend.Core
{

    public class ExampleKeywords : BaseKeywords
    {

        protected override string KeywordsMapFileName => "keywordsmap.example";

        public ExampleKeywords() : base(true)
        {
            CreateNewKeyword("var", Tokens.VAR, KeywordKind.Var);
            
        }

        protected override int GetIdToken() => (int)Tokens.ID;
    }

}

