using System.Collections.Generic;

namespace AICompanion.AI
{
    public static class ChatDefaults
    {
        /// <summary>
        /// The cloud slot. The id stays "grok" so saved settings keep working (JUH-143); the slot
        /// itself takes any cloud API: xAI Grok, Claude, DeepSeek, OpenAI, OpenRouter…
        /// </summary>
        public const string GrokId = "grok";

        /// <summary>What the interface calls the cloud slot (JUH-143, Jussi 2026-11-21).</summary>
        public const string CloudName = "Cloud AI API (Grok, Claude, DeepSeek etc.)";

        /// <summary>The short form for labels and messages.</summary>
        public const string CloudShortName = "Cloud AI";
        public const string LocalId = "local";
        public const string CustomId = "custom";

        /// <summary>Checked against the xAI streaming docs on 2026-10-21.</summary>
        public const string Model = "grok-4.7";
        public const string BaseUrl = "https://api.x.ai/v1";
        public const string LocalModel = "llama3.2";
        public const string LocalBaseUrl = "http://127.0.0.1:11434/v1";
        public const float Temperature = 0.7f;
        public const int MaxTokens = 512;
        public const float TimeoutSeconds = 120f;
        public const string SystemPrompt = "You are a warm, friendly desktop companion sitting beside the user. Reply in one or two short, conversational sentences. Stay kind, light, and appropriate for any audience.";
    }

    public enum ChatRole
    {
        System = 0,
        User = 1,
        Assistant = 2
    }

    public readonly struct ChatMessage
    {
        public ChatRole Role { get; }
        public string Content { get; }

        public ChatMessage(ChatRole role, string content)
        {
            Role = role;
            Content = content ?? string.Empty;
        }
    }

    public sealed class ChatRequest
    {
        public string SystemPrompt;
        public List<ChatMessage> Messages = new List<ChatMessage>();
        public string Model;
        public float Temperature = ChatDefaults.Temperature;
        public int MaxTokens = ChatDefaults.MaxTokens;

        /// <summary>
        /// Optional timeout for this request only. Zero uses the provider's configured
        /// timeout. The Pisara reading uses a longer one than ordinary chat.
        /// </summary>
        public float TimeoutSeconds;

        /// <summary>
        /// One JPEG for this request only. It is not copied into <see cref="Messages"/>
        /// and must be wiped after the body is built. Null for ordinary chat.
        /// </summary>
        public ChatImageAttachment Image;

        /// <summary>
        /// When set, an attached image must not be posted. Private mode sets this
        /// so a cloud vision call cannot leave the machine.
        /// </summary>
        public bool BlockCloud;

        /// <summary>
        /// When set, the memory layer adds nothing to this request and counts nothing as
        /// recalled (JUH-118). For requests that are not her talking: the session-memory request.
        /// </summary>
        public bool NoMemory;

        /// <summary>
        /// JUH-171: this request is her talking in the conversation (not a reading, a summary or
        /// a JSON task). The local model then gets sampler settings against repeated phrasing
        /// (<see cref="OllamaChatJson.RoleplayOptions"/>); other requests keep Ollama's defaults.
        /// </summary>
        public bool Roleplay;

        /// <summary>
        /// JUH-291: how many saved memories the memory layer may add to this request; -1 keeps
        /// <c>MemoryStore.MaxSearchResults</c>. The local route sets it from the model size.
        /// </summary>
        public int MemoryCount = -1;

        // Local handoff from the memory decorator to this exchange. Providers serialize only chat fields.
        public System.Action<AICompanion.Core.ChatMemorySources> MemorySources;

        // Latest user message before request-only cue instructions are appended.
        public string MemoryQuery;

        // JUH-221: memory links saved on earlier assistant replies, keyed by the reply text. The
        // memory layer marks those phrases again when the same entry is offered in this turn.
        public List<KeyValuePair<string, IReadOnlyList<AICompanion.Core.ChatMemoryLink>>> HistoryMemoryLinks;
    }

    /// <summary>
    /// Options for one send. Ordinary chat leaves this null.
    /// </summary>
    public sealed class ChatTurnOptions
    {
        public ChatImageAttachment Image;
        public bool SingleTurn;
        public bool Ephemeral;
        public bool BlockCloud;

        /// <summary>This turn and its reply stay out of a later cloud request.</summary>
        public bool LocalOnly;

        /// <summary>Leave earlier local-only turns out of this request. Cloud chat sets this.</summary>
        public bool OmitLocalOnly;

        /// <summary>JUH-297: resend the last user line already in the transcript; do not add it again.</summary>
        public bool RetryExistingUser;

        /// <summary>JUH-288: trim older history to this many characters; -1 keeps the conversation default.</summary>
        public int MaxHistoryCharacters = -1;

        /// <summary>JUH-291: keep at least this many messages when a budgeted profile trims history.</summary>
        public int MinHistoryMessages = -1;

        /// <summary>JUH-291: how many saved memories this turn may carry; -1 keeps the default.</summary>
        public int MemoryCount = -1;
    }

    public enum ChatErrorKind
    {
        None = 0,
        MissingApiKey = 1,
        InvalidApiKey = 2,
        RateLimited = 3,
        Unreachable = 4,
        Timeout = 5,
        Cancelled = 6,
        Malformed = 7,
        UnknownProvider = 8
    }

    public readonly struct ChatResult
    {
        public bool Ok { get; }
        public string Text { get; }
        public ChatErrorKind Error { get; }
        public string UserMessage { get; }

        /// <summary>
        /// Console line for this failure. Already scrubbed. Empty when the
        /// on-screen message is enough.
        /// </summary>
        public string LogMessage { get; }

        public ChatResult(bool ok, string text, ChatErrorKind error, string userMessage, string logMessage)
        {
            Ok = ok;
            Text = text ?? string.Empty;
            Error = error;
            UserMessage = userMessage ?? string.Empty;
            LogMessage = logMessage ?? string.Empty;
        }

        public static ChatResult Success(string text)
        {
            return new ChatResult(true, text, ChatErrorKind.None, string.Empty, string.Empty);
        }

        public static ChatResult Fail(ChatErrorKind error, string userMessage, string logMessage = null)
        {
            return new ChatResult(false, string.Empty, error, userMessage, logMessage);
        }
    }
}

