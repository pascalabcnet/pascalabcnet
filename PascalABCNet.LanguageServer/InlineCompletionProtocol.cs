using Microsoft.VisualStudio.LanguageServer.Protocol;
using Newtonsoft.Json;
using Range = Microsoft.VisualStudio.LanguageServer.Protocol.Range;

namespace PascalABCNet.LanguageServer;

public sealed class InlineCompletionResultDto
{
    [JsonProperty("items")]
    public InlineCompletionItemDto[] Items { get; set; } = Array.Empty<InlineCompletionItemDto>();
}

public sealed class InlineCompletionItemDto
{
    [JsonProperty("insertText")]
    public string InsertText { get; set; } = string.Empty;

    [JsonProperty("range", NullValueHandling = NullValueHandling.Ignore)]
    public Range? Range { get; set; }
}
