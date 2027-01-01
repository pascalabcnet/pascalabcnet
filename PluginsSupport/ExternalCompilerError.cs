using System;
using PascalABCCompiler.Errors;

namespace VisualPascalABCPlugins
{
    // An external compiler has no in-process compiler state or source position.
    public sealed class ExternalCompilerInternalError : Error
    {
        public string FileName { get; }
        public string Details { get; }

        public ExternalCompilerInternalError(string message, string fileName, string details)
            : base(message)
        {
            FileName = fileName;
            Details = details;
        }
    }

    public interface IExternalCompilerErrorSource
    {
        event Action<ExternalCompilerInternalError> ExternalCompilerError;
    }
}
