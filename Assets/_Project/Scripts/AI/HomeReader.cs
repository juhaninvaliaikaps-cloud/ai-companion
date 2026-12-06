using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.Core;

namespace AICompanion.AI
{
    /// <summary>The result of a move-in reading: a draft for the user to preview, or why there is none.</summary>
    public sealed class HomeReadResult
    {
        public HomeReading Reading;
        public string Failure = string.Empty;
        public bool Ok => Reading != null && Reading.HasText;
    }

    /// <summary>
    /// JUH-279 phase 2: asks a model for the move-in reading (<see cref="HomeReadingPrompt"/>) and parses it
    /// (<see cref="HomeReading.Parse"/>). The request is built gate-closed. In private mode or with the 18+ gate
    /// open (<paramref name="keepsLocal"/>) only the local model may read it: a cloud provider is refused here,
    /// and the request carries <see cref="ChatRequest.BlockCloud"/> as the backstop. The JUH-126 cloud exception
    /// covers only the Pisara description reading, not this one. Nothing is saved here.
    /// </summary>
    public static class HomeReader
    {
        public const float TimeoutSeconds = 240f;
        public const int MaxTokens = 1400;
        public const float Temperature = 0.6f;

        public const string NoModel = "No model is ready to read her new life.";
        public const string CloudRefused = "This must stay on this PC, and only a cloud model is set up. Nothing was sent.";
        public const string Unreadable = "The model's answer couldn't be read. Try again.";

        public static ChatRequest BuildRequest(string name, string description, CharacterSheet sheet, HomePack pack,
            string framingId, bool keepsLocal)
        {
            return new ChatRequest
            {
                SystemPrompt = HomeReadingPrompt.System() + "\n" + IntimateBoundaries.PromptLine(false),
                Messages = new List<ChatMessage>
                {
                    new ChatMessage(ChatRole.User, HomeReadingPrompt.Input(name, description, sheet, pack, framingId)),
                },
                Temperature = Temperature,
                MaxTokens = MaxTokens,
                TimeoutSeconds = TimeoutSeconds,
                BlockCloud = keepsLocal,
                NoMemory = true,
            };
        }

        public static async Task<HomeReadResult> ReadAsync(IChatProvider provider, string name, string description,
            CharacterSheet sheet, HomePack pack, string framingId, bool keepsLocal, CancellationToken cancellation)
        {
            if (provider == null || !provider.IsConfigured || pack == null)
                return new HomeReadResult { Failure = NoModel };
            if (!PisaraReader.MayUse(provider, keepsLocal))
                return new HomeReadResult { Failure = CloudRefused };

            ChatResult reply;
            try
            {
                reply = await provider.StreamChat(BuildRequest(name, description, sheet, pack, framingId, keepsLocal),
                    _ => { }, cancellation);
            }
            catch (OperationCanceledException)
            {
                return new HomeReadResult { Failure = "Cancelled." };
            }
            catch (Exception ex)
            {
                return new HomeReadResult { Failure = "The call failed (" + ex.GetType().Name + ")." };
            }

            if (cancellation.IsCancellationRequested)
                return new HomeReadResult { Failure = "Cancelled." };
            if (!reply.Ok)
                return new HomeReadResult { Failure = string.IsNullOrEmpty(reply.UserMessage) ? "The call failed." : reply.UserMessage };

            var reading = HomeReading.Parse(reply.Text);
            if (reading == null)
                return new HomeReadResult { Failure = Unreadable };
            reading.framing = framingId ?? string.Empty;
            reading.personaHash = CharacterSheet.HashPrompt(description);
            reading.readAtUtc = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            reading.keepsLocal = keepsLocal;
            return new HomeReadResult { Reading = reading };
        }
    }
}
