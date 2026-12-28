using PascalABCCompiler.Contracts.CodeCompletion;
using PascalABCNet.LanguageServer.PluginApi;

namespace InlineCompletionTestPlugin;

/// <summary>
/// Deterministic inline completion plugin used by the plugin infrastructure
/// smoke test. No LLM: the provider answers with canned text and echoes whether
/// it received the expected caret context, so the test also verifies the
/// document snapshot plumbing.
/// </summary>
public sealed class TestInlineCompletionPlugin : ILanguageServerPlugin
{
    public string Name => "Inline Completion Test Plugin";

    public void Initialize(ILanguageServerPluginContext context) =>
        context.RegisterInlineCompletionProvider(new TestInlineCompletionProvider());
}

internal sealed class TestInlineCompletionProvider : IInlineCompletionProvider
{
    public const string ExpectedSuggestion = "Println(stub);";

    /// <summary>
    /// Deterministic hook for the cancellation test: a prefix ending with this
    /// marker keeps the provider waiting until the request token is cancelled.
    /// </summary>
    public const string CancellationMarker = "Infinite";

    public bool IsEnabled => true;

    public async Task<string> GetCompletionAsync(CodeCompletionContext context, CancellationToken cancellationToken)
    {
        if (context.Prefix.EndsWith(CancellationMarker, StringComparison.Ordinal))
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);

        return context.Prefix.EndsWith("Pri", StringComparison.Ordinal)
            ? ExpectedSuggestion
            : "unexpected caret context";
    }
}
