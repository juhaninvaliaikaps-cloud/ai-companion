using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.AI;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    /// <summary>The native Ollama path exists to keep num_ctx above Ollama's 4096 default.</summary>
    public sealed class OllamaChatProviderTests
    {
        [Test]
        public void StreamChat_BuildsNativeChatAndReadsJsonLines()
        {
            var transport = new FakeTransport
            {
                Chunks = new[]
                {
                    "{\"message\":{\"role\":\"assistant\",\"content\":\"Hel\"},\"done\":false}\n",
                    "{\"message\":{\"role\":\"assistant\",\"content\":\"lo\"},\"done\":true}\n",
                },
            };
            var provider = new OllamaChatProvider(new OllamaProviderConfig
            {
                BaseUrl = () => "http://127.0.0.1:11434/v1",
                Model = () => "demo",
                TimeoutSeconds = () => 30f,
                Transport = transport,
                ContextTokens = 8192,
            });
            var deltas = new List<string>();

            var result = provider.StreamChat(
                new ChatRequest
                {
                    SystemPrompt = "persona",
                    Messages = new List<ChatMessage> { new ChatMessage(ChatRole.User, "hi") },
                    Temperature = 0.7f,
                    MaxTokens = 64,
                },
                deltas.Add,
                CancellationToken.None).GetAwaiter().GetResult();

            Assert.IsTrue(result.Ok);
            Assert.AreEqual("Hello", result.Text);
            CollectionAssert.AreEqual(new[] { "Hel", "lo" }, deltas);
            Assert.AreEqual("http://127.0.0.1:11434/api/chat", transport.Last.Url);
            StringAssert.Contains("\"num_ctx\":8192", transport.Last.Body);
            StringAssert.Contains("\"role\":\"system\"", transport.Last.Body);
            StringAssert.Contains("\"content\":\"persona\"", transport.Last.Body);
            StringAssert.Contains("\"role\":\"user\"", transport.Last.Body);
            StringAssert.Contains("\"think\":false", transport.Last.Body, "JUH-238: the request the provider sends");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Build_TurnsThinkingOff_AtTheTopLevel(bool roleplay)
        {
            // JUH-238: a thinking model otherwise spends the whole reply budget thinking.
            var json = OllamaChatJson.Build("demo", 0.7f, 512, "persona",
                new List<ChatMessage> { new ChatMessage(ChatRole.User, "hi") }, 8192, roleplay);
            StringAssert.Contains("\"stream\":true,\"think\":false,\"messages\":[", json);
            var options = json.IndexOf("\"options\":{", StringComparison.Ordinal);
            Assert.Greater(options, 0);
            StringAssert.DoesNotContain("think", json.Substring(options), "not inside options, where Ollama ignores it");
            Assert.AreEqual(1, json.Split(new[] { "\"think\"" }, StringSplitOptions.None).Length - 1, "sent once");
        }

        [Test]
        public void DefaultContext_Is8192()
        {
            // JUH-268 lowered this to 4096 for speed, but the normal persona prompt (the
            // animation catalog alone is over 3k tokens) then exceeded the local window.
            Assert.AreEqual(8192, OllamaChatProvider.DefaultContextTokens);
        }

        [Test]
        public void ChatUrl_AcceptsBaseAndV1()
        {
            Assert.AreEqual("http://127.0.0.1:11434/api/chat", OllamaChatJson.ChatUrl("http://127.0.0.1:11434"));
            Assert.AreEqual("http://127.0.0.1:11434/api/chat", OllamaChatJson.ChatUrl("http://127.0.0.1:11434/v1"));
        }

        [Test]
        public void StreamChat_SendsTheLiveContextSizeAsNumCtx()
        {
            // JUH-291 review (Bugbot): the request must carry the size chosen now, not the
            // fixed config value, so a change in settings applies on the next message.
            var transport = new FakeTransport();
            var size = 4096;
            var provider = new OllamaChatProvider(new OllamaProviderConfig
            {
                BaseUrl = () => "http://127.0.0.1:11434",
                Model = () => "demo",
                TimeoutSeconds = () => 30f,
                Transport = transport,
                ContextTokens = 8192,
                ContextSize = () => size,
            });
            var request = new ChatRequest
            {
                SystemPrompt = "persona",
                Messages = new List<ChatMessage> { new ChatMessage(ChatRole.User, "hi") },
                MaxTokens = 64,
            };

            provider.StreamChat(request, _ => { }, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.Contains("\"num_ctx\":4096", transport.Last.Body);

            size = 16384;
            provider.StreamChat(request, _ => { }, CancellationToken.None).GetAwaiter().GetResult();
            StringAssert.Contains("\"num_ctx\":16384", transport.Last.Body);
        }

        sealed class FakeTransport : IChatTransport
        {
            public ChatHttpRequest Last;
            public string[] Chunks = Array.Empty<string>();

            public Task<ChatHttpResult> PostAsync(ChatHttpRequest request, Action<string> onBodyChunk, CancellationToken cancellationToken)
            {
                Last = request;
                for (var i = 0; i < Chunks.Length; i++)
                    onBodyChunk?.Invoke(Chunks[i]);
                return Task.FromResult(ChatHttpResult.Ok(200));
            }
        }
    }
}
