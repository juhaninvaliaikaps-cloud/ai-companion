using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.Core;

namespace AICompanion.AI
{
    /// <summary>
    /// JUH-279 phase 2: asks the judge model which persona wrote a reply, for the blind distinctness test
    /// (<see cref="PersonaDistinctness"/>). The judge runs on the local model only: the request carries
    /// <see cref="ChatRequest.BlockCloud"/>, a cloud provider is refused, and nothing is remembered.
    /// </summary>
    public static class DistinctnessJudge
    {
        public const float TimeoutSeconds = 120f;

        public static ChatRequest BuildRequest(IList<string> cards, IList<int> order, string reply, IList<string> names)
        {
            return new ChatRequest
            {
                SystemPrompt = PersonaDistinctness.JudgeSystem() + "\n" + IntimateBoundaries.PromptLine(false),
                Messages = new List<ChatMessage>
                {
                    new ChatMessage(ChatRole.User, PersonaDistinctness.JudgeInput(cards, order, reply, names)),
                },
                Temperature = 0f,
                MaxTokens = PersonaDistinctness.JudgeMaxTokens,
                TimeoutSeconds = TimeoutSeconds,
                BlockCloud = true,
                NoMemory = true,
            };
        }

        /// <summary>The persona index the judge picked, or -1 when it named none or the call failed.</summary>
        public static async Task<int> GuessAsync(IChatProvider provider, IList<string> cards, IList<int> order, string reply,
            IList<string> names, CancellationToken cancellation)
        {
            if (provider == null || !provider.IsConfigured || !PisaraReader.MayUse(provider, true))
                return -1;
            ChatResult result;
            try
            {
                result = await provider.StreamChat(BuildRequest(cards, order, reply, names), _ => { }, cancellation);
            }
            catch (OperationCanceledException)
            {
                return -1;
            }
            catch (Exception)
            {
                return -1;
            }

            if (!result.Ok)
                return -1;
            var slot = PersonaDistinctness.ParseGuess(result.Text, order.Count);
            return slot < 0 ? -1 : order[slot];
        }
    }
}
