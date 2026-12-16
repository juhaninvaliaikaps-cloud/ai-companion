using System;
using System.Collections.Generic;
using System.IO;
using AICompanion.Core;
using AICompanion.UI;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    public class ChatHistoryStoreTests
    {
        readonly List<string> _cleanup = new List<string>();

        [TearDown]
        public void TearDown()
        {
            InstallKeyFile.KeyForPath = null;
            for (var i = 0; i < _cleanup.Count; i++)
            {
                try
                {
                    if (Directory.Exists(_cleanup[i]))
                        Directory.Delete(_cleanup[i], true);
                }
                catch (IOException)
                {
                }
            }

            _cleanup.Clear();
        }

        [Test]
        public void ReadInto_ReportsTheEntryWhereItStopped()
        {
            var malformed = "{\"version\":1,\"lines\":[{\"role\":\"user\",\"text\":\"one\"},{\"role\":\"assistant\",\"text\":\"two\"},{\"role\":\"user\",\"text\":\"bad \\q\"}]}";
            var conversation = new ChatConversation();

            var result = ChatHistoryCodec.ReadInto(malformed, conversation);

            Assert.AreEqual(ChatHistoryReadOutcome.Partial, result.Outcome);
            Assert.AreEqual(2, result.EntriesRead);
            Assert.AreEqual(2, result.StoppedAtIndex);
            Assert.AreEqual("text escape", result.Reason);
            Assert.AreEqual(2, conversation.Lines.Count);
        }

        [Test]
        public void PartialRead_ProtectsTheFileAndBlocksSaving()
        {
            var root = NewRoot();
            var path = Path.Combine(root, "chat-history.json");
            var malformed = "{\"version\":1,\"lines\":[{\"role\":\"user\",\"text\":\"one\"},{\"role\":\"user\",\"text\":\"bad \\q\"}]}";
            Assert.IsTrue(ProtectedLocalFile.Write(path, malformed));
            var store = new ChatHistoryStore(path);
            var conversation = new ChatConversation();

            var result = store.Load(conversation);

            Assert.AreEqual(ChatHistoryReadOutcome.Partial, result.Outcome);
            Assert.IsTrue(store.Protected);
            Assert.IsFalse(store.Save(conversation));
            Assert.AreEqual(malformed, ProtectedLocalFile.Read(path).Text);
        }

        [Test]
        public void ShrinkingSave_MakesAnEncryptedBackup()
        {
            var root = NewRoot();
            var path = Path.Combine(root, "chat-history.json");
            var old = new ChatConversation();
            old.ImportLine(ChatLineKind.User, "one");
            old.ImportLine(ChatLineKind.Assistant, "two");
            old.ImportLine(ChatLineKind.User, "three");
            Assert.IsTrue(ProtectedLocalFile.Write(path, ChatHistoryCodec.Write(old.Lines)));

            var store = new ChatHistoryStore(path);
            var smaller = new ChatConversation();
            smaller.ImportLine(ChatLineKind.User, "only");
            Assert.IsTrue(store.Save(smaller));

            Assert.AreEqual(1, ChatHistoryCodec.CountEntries(ProtectedLocalFile.Read(path).Text));
            var backups = Directory.GetFiles(root, "chat-history.json.*.bak");
            Assert.AreEqual(1, backups.Length);
            Assert.AreEqual(3, ChatHistoryCodec.CountEntries(ProtectedLocalFile.Read(backups[0]).Text));
            Assert.IsTrue(LocalAesGcm.IsMagic(File.ReadAllBytes(backups[0])));
        }

        [Test]
        public void Backups_KeepOnlyTheNewestThree()
        {
            var root = NewRoot();
            var path = Path.Combine(root, "chat-history.json");
            var json = "{\"version\":1,\"lines\":[{\"role\":\"user\",\"text\":\"old\"}]}";
            var start = new DateTime(2026, 12, 12, 4, 0, 0, DateTimeKind.Utc);

            for (var i = 0; i < 5; i++)
                Assert.IsTrue(ChatHistoryBackup.Write(path, json, start.AddMinutes(i)));

            Assert.AreEqual(3, Directory.GetFiles(root, "chat-history.json.*.bak").Length);
        }

        [Test]
        public void RoundTrip_PreservesEscapesLinksTagsAndFlags()
        {
            var text = "quote \"slash \\ newline\n tab\t back\b form\f carry\r control \u0001 unicode \u00e4";
            var conversation = new ChatConversation();
            conversation.ImportLine(ChatLineKind.User, text, true);
            conversation.ImportLine(ChatLineKind.Assistant, "I recall the blue harbor.", false,
                ChatLineTag.None, 0, false, new[]
                {
                    new ChatMemoryLink { store = "memory.json", id = "harbor", phrase = "blue harbor" }
                });
            conversation.AddScene("Scene: the harbor is quiet.");
            conversation.AddChange("+1 affection · Thanks", (int)FeedbackKind.Up, true);

            var restored = new ChatConversation();
            var read = ChatHistoryCodec.ReadInto(ChatHistoryCodec.Write(conversation.Lines), restored);

            Assert.AreEqual(ChatHistoryReadOutcome.Complete, read.Outcome);
            Assert.AreEqual(conversation.Lines.Count, restored.Lines.Count);
            Assert.AreEqual(text, restored.Lines[0].Text);
            Assert.IsTrue(restored.Lines[0].LocalOnly);
            Assert.AreEqual(1, restored.Lines[1].MemoryLinks.Count);
            Assert.AreEqual("blue harbor", restored.Lines[1].MemoryLinks[0].phrase);
            Assert.AreEqual(ChatLineTag.Scene, restored.Lines[2].Tag);
            Assert.AreEqual(ChatLineTag.Change, restored.Lines[3].Tag);
            Assert.AreEqual((int)FeedbackKind.Up, restored.Lines[3].Change);
            Assert.IsTrue(restored.Lines[3].Adult);
            Assert.IsTrue(restored.Lines[3].LocalOnly);
        }

        string NewRoot()
        {
            var parent = Path.Combine(Path.GetTempPath(), "leia-history-" + Guid.NewGuid().ToString("N"));
            var root = Path.Combine(parent, "ProjectLeia");
            Directory.CreateDirectory(root);
            _cleanup.Add(parent);
            return root;
        }
    }
}
