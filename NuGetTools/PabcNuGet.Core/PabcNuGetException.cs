namespace PabcNuGet.Core;

public sealed class PabcNuGetException : Exception
{
    public PabcNuGetException(string message) : base(message) { }

    public PabcNuGetException(string message, Exception innerException) : base(message, innerException) { }
}
