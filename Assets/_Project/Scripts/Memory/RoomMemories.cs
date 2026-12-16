using System;
using System.Globalization;
using AICompanion.Core;

namespace AICompanion.Memory
{
    /// <summary>JUH-250 phase 5: what recording a room moment did, for the log (kinds and counts only).</summary>
    public enum RoomMemoryChange
    {
        None = 0,
        Added = 1,
        Updated = 2,

        /// <summary>Already remembered today (a shared moment counts once a day), or the same gift given again.</summary>
        Unchanged = 3,
    }

    /// <summary>JUH-250 phase 5: the result of <see cref="RoomMemories.Record"/>, for the log.</summary>
    public struct RoomMemoryResult
    {
        public RoomMemoryChange Change;
        public int Times;
        public int RoomTotal;
        public bool Private;
    }

    /// <summary>
    /// JUH-250 phase 5: notable room moments become her memories, in the existing memory store
    /// (<see cref="MemoryStore"/>), so ordinary chat recalls them the normal way.
    /// <list type="bullet">
    /// <item><b>One memory per thing.</b> The entry id is <c>room-&lt;key&gt;</c> (<see cref="RoomMoments.Key"/>):
    /// one per gift, which a move rewrites in place (where it stands now); one per kind of shared moment,
    /// which counts the days it happened (once a day) and says "N times, most recently on ...".</item>
    /// <item><b>Privacy</b> follows the session. A moment in a private session is a private memory
    /// (<see cref="MemoryEntry.isPrivate"/>): it never reaches a cloud prompt, and public chat only gets
    /// the JUH-177 sentence. A private moment has its own entry (<c>room-&lt;key&gt;-private</c>), so a
    /// public memory never learns a private date or count. A gift's memory keeps the privacy it was given in.</item>
    /// <item><b>A cap.</b> Shared moments are bounded by design (one per kind, public and private: at most eight).
    /// Gifts are capped at <see cref="GiftCap"/>; past it, the gift given longest ago is forgotten.</item>
    /// </list>
    /// The lines are code's (<see cref="RoomMoments"/>): no model text, nothing secret.
    /// </summary>
    public static class RoomMemories
    {
        public const int GiftCap = 12;
        public const string IdPrefix = "room-";
        public const string PrivateSuffix = "-private";

        public static string IdFor(string key, bool privateSession)
        {
            return IdPrefix + key + (privateSession ? PrivateSuffix : string.Empty);
        }

        /// <summary>Records one moment and saves the store. <paramref name="now"/> is local time.</summary>
        public static RoomMemoryResult Record(MemoryStore store, RoomMoment moment, bool privateSession, DateTime now)
        {
            var result = new RoomMemoryResult { Private = privateSession };
            var key = RoomMoments.Key(moment);
            if (store == null || key.Length == 0)
                return result;

            var entry = RoomMoments.IsGift(moment.Kind)
                ? Find(store, IdFor(key, false)) ?? Find(store, IdFor(key, true))
                : Find(store, IdFor(key, privateSession));

            if (RoomMoments.IsGift(moment.Kind))
                result.Change = RecordGift(store, entry, key, moment, privateSession, now);
            else
                result.Change = RecordShared(store, entry, key, moment, privateSession, now, out result.Times);

            if (result.Change == RoomMemoryChange.Added && RoomMoments.IsGift(moment.Kind))
                TrimGifts(store);
            if (result.Change == RoomMemoryChange.Added || result.Change == RoomMemoryChange.Updated)
                store.Save();
            result.RoomTotal = Count(store);
            if (entry != null)
                result.Private = entry.isPrivate;
            return result;
        }

        /// <summary>
        /// JUH-279: her memory of living at a home (<c>room-home-&lt;pack&gt;</c>), one per home. Moving in writes
        /// it; moving out rewrites it as her past; moving in again rewrites it to continue the chapter. Like a
        /// gift, it keeps the privacy it was first written in. <paramref name="line"/> is code's, from the pack.
        /// </summary>
        public static RoomMemoryResult RecordHome(MemoryStore store, string packId, string line, bool privateSession, DateTime now)
        {
            var result = new RoomMemoryResult { Private = privateSession };
            if (store == null || string.IsNullOrEmpty(packId) || string.IsNullOrWhiteSpace(line))
                return result;
            var key = HomeKeyPrefix + packId;
            var entry = Find(store, IdFor(key, false)) ?? Find(store, IdFor(key, true));
            var text = line.Trim();
            if (entry == null)
            {
                var added = NewEntry(IdFor(key, privateSession), text, privateSession, now);
                result.Change = store.AddEntry(added) == added ? RoomMemoryChange.Added : RoomMemoryChange.Unchanged;
            }
            else if (entry.text == text)
            {
                result.Change = RoomMemoryChange.Unchanged;
            }
            else
            {
                entry.text = text;
                entry.happenedAtUtc = now.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
                entry.updatedAtUtc = entry.happenedAtUtc;
                result.Change = RoomMemoryChange.Updated;
            }

            if (result.Change == RoomMemoryChange.Added || result.Change == RoomMemoryChange.Updated)
                store.Save();
            result.RoomTotal = Count(store);
            if (entry != null)
                result.Private = entry.isPrivate;
            return result;
        }

        public const string HomeKeyPrefix = "home-";
        public const string StorySuffix = "-story";

        /// <summary>
        /// JUH-279 phase 2: her move-in story (<c>room-home-&lt;pack&gt;-story</c>), her first memory at the home, from
        /// the move-in reading the user saved. Unlike the other room lines it is model text the user approved. A new
        /// reading replaces it; its privacy follows the reading (<paramref name="privateReading"/>), so a story read
        /// or corrected locally is a private memory and never reaches a cloud prompt.
        /// </summary>
        public static RoomMemoryResult RecordHomeStory(MemoryStore store, string packId, string story, bool privateReading, DateTime now)
        {
            var result = new RoomMemoryResult { Private = privateReading };
            if (store == null || string.IsNullOrEmpty(packId))
                return result;
            var key = HomeKeyPrefix + packId + StorySuffix;
            if (string.IsNullOrWhiteSpace(story))
            {
                // The user cleared the story: an earlier one mustn't stay behind as her memory.
                if (store.Delete(IdFor(key, false)) | store.Delete(IdFor(key, true)))
                {
                    result.Change = RoomMemoryChange.Updated;
                    store.Save();
                }

                result.RoomTotal = Count(store);
                return result;
            }

            var text = story.Trim();
            var same = Find(store, IdFor(key, privateReading));
            if (same != null && same.text == text)
            {
                result.Change = RoomMemoryChange.Unchanged;
                result.RoomTotal = Count(store);
                return result;
            }

            var removed = store.Delete(IdFor(key, false)) | store.Delete(IdFor(key, true));
            var added = NewEntry(IdFor(key, privateReading), text, privateReading, now);
            var stored = store.AddEntry(added) == added;
            result.Change = stored ? (removed ? RoomMemoryChange.Updated : RoomMemoryChange.Added) : RoomMemoryChange.Unchanged;
            if (stored || removed)
                store.Save();
            result.RoomTotal = Count(store);
            return result;
        }

        public const string EventInfix = "-event-";
        public const string ThreadInfix = "-thread-";

        /// <summary>
        /// JUH-279 phase 3: her memory of a home event she was there for (<c>room-home-&lt;pack&gt;-event-&lt;id&gt;</c>), written
        /// the first time only, from the pack's line. The privacy follows the session, as with every room moment.
        /// </summary>
        public static RoomMemoryResult RecordHomeEvent(MemoryStore store, string packId, string eventId, string line, bool privateSession, DateTime now)
        {
            var result = new RoomMemoryResult { Private = privateSession };
            if (store == null || string.IsNullOrEmpty(packId) || string.IsNullOrEmpty(eventId) || string.IsNullOrWhiteSpace(line))
                return result;
            var key = HomeKeyPrefix + packId + EventInfix + eventId;
            var entry = Find(store, IdFor(key, false)) ?? Find(store, IdFor(key, true));
            if (entry != null)
            {
                result.Change = RoomMemoryChange.Unchanged;
                result.Private = entry.isPrivate;
            }
            else
            {
                var added = NewEntry(IdFor(key, privateSession), line.Trim(), privateSession, now);
                result.Change = store.AddEntry(added) == added ? RoomMemoryChange.Added : RoomMemoryChange.Unchanged;
                if (result.Change == RoomMemoryChange.Added)
                    store.Save();
            }

            result.RoomTotal = Count(store);
            return result;
        }

        /// <summary>
        /// JUH-279 phase 3: the move-in reading's "Going on here" threads become her open world threads
        /// (<c>room-home-&lt;pack&gt;-thread-&lt;n&gt;</c>, <see cref="MemoryEntry.isThread"/>), so they turn out while the user is
        /// away through the usual path (<see cref="WorldMemory.ResolveThread"/>). Earlier home threads for this pack are
        /// replaced. Private when the reading is local-only. Returns how many were added.
        /// </summary>
        public static int RecordHomeThreads(MemoryStore store, string packId, System.Collections.Generic.IList<SheetThread> threads, bool privateReading, DateTime now)
        {
            if (store == null || string.IsNullOrEmpty(packId))
                return 0;
            var removed = RemoveHomeThreads(store, packId);
            var added = 0;
            if (threads != null)
            {
                for (var i = 0; i < threads.Count; i++)
                {
                    var thread = threads[i];
                    if (thread == null || string.IsNullOrWhiteSpace(thread.text))
                        continue;
                    if (string.IsNullOrWhiteSpace(thread.goodOutcome) && string.IsNullOrWhiteSpace(thread.badOutcome))
                        continue;
                    var entry = NewEntry(IdFor(HomeKeyPrefix + packId + ThreadInfix + (i + 1).ToString(CultureInfo.InvariantCulture), privateReading),
                        thread.text.Trim(), privateReading, now);
                    entry.isThread = true;
                    entry.goodOutcome = (thread.goodOutcome ?? string.Empty).Trim();
                    entry.badOutcome = (thread.badOutcome ?? string.Empty).Trim();
                    if (store.AddEntry(entry) == entry)
                        added++;
                }
            }

            if (added > 0 || removed > 0)
                store.Save();
            return added;
        }

        /// <summary>
        /// The thread's number (1-based) when <paramref name="memoryId"/> is one of this home's threads
        /// (<c>room-home-&lt;pack&gt;-thread-&lt;n&gt;</c>, or <c>-private</c>); otherwise 0.
        /// </summary>
        public static int HomeThreadNumber(string memoryId, string packId)
        {
            if (string.IsNullOrEmpty(memoryId) || string.IsNullOrEmpty(packId))
                return 0;
            var prefix = IdPrefix + HomeKeyPrefix + packId + ThreadInfix;
            if (!memoryId.StartsWith(prefix, StringComparison.Ordinal))
                return 0;
            var rest = memoryId.Substring(prefix.Length);
            if (rest.EndsWith(PrivateSuffix, StringComparison.Ordinal))
                rest = rest.Substring(0, rest.Length - PrivateSuffix.Length);
            int number;
            return int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0 ? number : 0;
        }

        /// <summary>Moving back to her own world closes the home's open threads quietly. Returns how many.</summary>
        public static int ClearHomeThreads(MemoryStore store, string packId)
        {
            if (store == null || string.IsNullOrEmpty(packId))
                return 0;
            var removed = RemoveHomeThreads(store, packId);
            if (removed > 0)
                store.Save();
            return removed;
        }

        static int RemoveHomeThreads(MemoryStore store, string packId)
        {
            var prefix = IdPrefix + HomeKeyPrefix + packId + ThreadInfix;
            return store.RemoveWhere(e => e != null && e.isThread && e.id != null && e.id.StartsWith(prefix, StringComparison.Ordinal));
        }

        static RoomMemoryChange RecordGift(MemoryStore store, MemoryEntry entry, string key, RoomMoment moment, bool privateSession, DateTime now)
        {
            if (entry == null)
            {
                // A move of a gift with no memory yet (given before phase 5): remember it now, from today.
                var added = NewEntry(IdFor(key, privateSession), RoomMoments.GiftLine(moment, now), privateSession, now);
                return store.AddEntry(added) == added ? RoomMemoryChange.Added : RoomMemoryChange.Unchanged;
            }

            if (moment.Kind == RoomMomentKind.GiftGiven)
                return RoomMemoryChange.Unchanged;

            // Moved: the same memory, now saying where it stands. The day it was given stays.
            var given = ParseLocal(entry.createdAtUtc, now);
            var text = RoomMoments.GiftLine(moment, given);
            if (text == entry.text)
                return RoomMemoryChange.Unchanged;
            entry.text = text;
            entry.updatedAtUtc = now.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
            return RoomMemoryChange.Updated;
        }

        static RoomMemoryChange RecordShared(MemoryStore store, MemoryEntry entry, string key, RoomMoment moment, bool privateSession,
            DateTime now, out int times)
        {
            if (entry == null)
            {
                times = 1;
                var added = NewEntry(IdFor(key, privateSession), RoomMoments.SharedLine(moment.Kind, 1, now), privateSession, now);
                added.times = 1;
                return store.AddEntry(added) == added ? RoomMemoryChange.Added : RoomMemoryChange.Unchanged;
            }

            times = Math.Max(1, entry.times);
            var last = ParseLocal(entry.happenedAtUtc, now);
            if (!RoomMoments.NewDay(last, now))
                return RoomMemoryChange.Unchanged;
            times++;
            entry.times = times;
            entry.text = RoomMoments.SharedLine(moment.Kind, times, now);
            entry.happenedAtUtc = now.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
            entry.updatedAtUtc = entry.happenedAtUtc;
            return RoomMemoryChange.Updated;
        }

        static MemoryEntry NewEntry(string id, string text, bool privateSession, DateTime now)
        {
            var utc = now.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
            return new MemoryEntry
            {
                id = id,
                text = text,
                kind = MemoryKind.Fact,
                createdAtUtc = utc,
                happenedAtUtc = utc,
                isPrivate = privateSession,
                origin = MemoryOrigins.Room,
                horizon = MemoryHorizons.Long,
            };
        }

        static MemoryEntry Find(MemoryStore store, string id)
        {
            foreach (var entry in store.Entries)
            {
                if (entry != null && entry.id == id)
                    return entry;
            }

            return null;
        }

        /// <summary>How many room memories there are.</summary>
        public static int Count(MemoryStore store)
        {
            var count = 0;
            if (store == null)
                return 0;
            foreach (var entry in store.Entries)
            {
                if (entry != null && entry.origin == MemoryOrigins.Room)
                    count++;
            }

            return count;
        }

        static bool IsGiftEntry(MemoryEntry entry)
        {
            return entry != null && entry.origin == MemoryOrigins.Room && entry.id.StartsWith(IdPrefix + "gift-", StringComparison.Ordinal);
        }

        static void TrimGifts(MemoryStore store)
        {
            while (true)
            {
                var gifts = 0;
                MemoryEntry oldest = null;
                foreach (var entry in store.Entries)
                {
                    if (!IsGiftEntry(entry))
                        continue;
                    gifts++;
                    if (oldest == null || string.CompareOrdinal(entry.happenedAtUtc, oldest.happenedAtUtc) < 0)
                        oldest = entry;
                }

                if (gifts <= GiftCap || oldest == null)
                    return;
                var id = oldest.id;
                store.RemoveWhere(e => e != null && e.id == id);
            }
        }

        static DateTime ParseLocal(string utc, DateTime fallback)
        {
            DateTime parsed;
            return DateTime.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed) ? parsed.ToLocalTime() : fallback;
        }
    }
}
