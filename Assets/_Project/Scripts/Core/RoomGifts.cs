using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>JUH-250 phase 4: how she feels about a gift, decided once when it's given.</summary>
    public enum GiftFeeling
    {
        Likes = 0,
        Loves = 1,
        Dislikes = 2,
    }

    /// <summary>
    /// JUH-250 phase 4: one gift she remembers: what it was, who gave it, when, and how she felt.
    /// Where it stands is kept apart (<see cref="RoomPlacements"/>), so moving a gift never rewrites
    /// what she remembers.
    /// </summary>
    [Serializable]
    public sealed class GiftMemory
    {
        public const string FromUser = "user";

        public string id;
        public string item;
        public string giver = FromUser;
        public long givenUtcTicks;
        public string feeling = nameof(GiftFeeling.Likes);
        public string reason = string.Empty;

        public DateTime GivenUtc => new DateTime(givenUtcTicks, DateTimeKind.Utc);

        public GiftFeeling Feeling
        {
            get
            {
                GiftFeeling f;
                return Enum.TryParse(feeling, out f) ? f : GiftFeeling.Likes;
            }
        }
    }

    /// <summary>JUH-250 phase 4: what she owns from him, per persona. Saved encrypted (<see cref="RoomGiftStore"/>).</summary>
    [Serializable]
    public sealed class GiftBook
    {
        public int version = 1;
        public List<GiftMemory> gifts = new List<GiftMemory>();

        /// <summary>She receives a gift now: remembered once, with how she feels about it.</summary>
        public GiftMemory Give(string item, DateTime nowUtc, GiftFeeling feeling, string reason)
        {
            var memory = new GiftMemory
            {
                id = item + "-" + (gifts.Count + 1).ToString(CultureInfo.InvariantCulture),
                item = item,
                giver = GiftMemory.FromUser,
                givenUtcTicks = nowUtc.ToUniversalTime().Ticks,
                feeling = feeling.ToString(),
                reason = reason ?? string.Empty,
            };
            gifts.Add(memory);
            return memory;
        }

        public GiftMemory Find(string id)
        {
            foreach (var gift in gifts)
            {
                if (gift != null && gift.id == id)
                    return gift;
            }

            return null;
        }

        /// <summary>The first gift of this item she owns, or null.</summary>
        public GiftMemory FirstOf(string item)
        {
            foreach (var gift in gifts)
            {
                if (gift != null && gift.item == item)
                    return gift;
            }

            return null;
        }

        public string ToJson()
        {
            return JsonUtility.ToJson(this);
        }

        public static GiftBook FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new GiftBook();
            try
            {
                var book = JsonUtility.FromJson<GiftBook>(json) ?? new GiftBook();
                if (book.gifts == null)
                    book.gifts = new List<GiftMemory>();
                return book;
            }
            catch (ArgumentException)
            {
                return new GiftBook();
            }
        }
    }

    /// <summary>JUH-250 phase 4: which allowed spot a gift stands on.</summary>
    [Serializable]
    public sealed class GiftPlacement
    {
        public string giftId;
        public string spot;
    }

    /// <summary>
    /// JUH-250 phase 4: where her gifts stand, per persona, apart from the gift memory. Saved encrypted
    /// (<see cref="RoomPlacementStore"/>). Moving a gift changes only this.
    /// </summary>
    [Serializable]
    public sealed class RoomPlacements
    {
        public int version = 1;
        public List<GiftPlacement> placed = new List<GiftPlacement>();

        public string SpotOf(string giftId)
        {
            foreach (var p in placed)
            {
                if (p != null && p.giftId == giftId)
                    return p.spot;
            }

            return null;
        }

        /// <summary>Puts a gift on a spot (moves it if it stood elsewhere). Another gift on that spot is taken off it.</summary>
        public void Place(string giftId, string spot)
        {
            placed.RemoveAll(p => p == null || p.giftId == giftId || p.spot == spot);
            placed.Add(new GiftPlacement { giftId = giftId, spot = spot });
        }

        public void Remove(string giftId)
        {
            placed.RemoveAll(p => p == null || p.giftId == giftId);
        }

        public string ToJson()
        {
            return JsonUtility.ToJson(this);
        }

        public static RoomPlacements FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new RoomPlacements();
            try
            {
                var placements = JsonUtility.FromJson<RoomPlacements>(json) ?? new RoomPlacements();
                if (placements.placed == null)
                    placements.placed = new List<GiftPlacement>();
                return placements;
            }
            catch (ArgumentException)
            {
                return new RoomPlacements();
            }
        }
    }

    /// <summary>JUH-250 phase 4: where her feeling about a gift came from. Only this is logged, never the phrase (JUH-275).</summary>
    public enum GiftReasonSource
    {
        /// <summary>Nothing named it: the default (she likes it).</summary>
        None = 0,
        WinsHerOver = 1,
        Touchy = 2,
        Description = 3,
        Backstory = 4,
    }

    /// <summary>
    /// JUH-250 phase 4: whether she likes a gift, from her character sheet. The sheet has no list of
    /// likes yet, so this reads what it has:
    /// <list type="bullet">
    /// <item>A touchy phrase that names the gift (or an allergy to it): she dislikes it.</item>
    /// <item>A "wins her over" phrase that names it: she loves it.</item>
    /// <item>Her description or backstory that names it with "love", "like", "adore" or "favourite":
    /// she loves it; with "hate", "dislike" or "allergic": she dislikes it.</item>
    /// <item>Otherwise she likes it: it's a kind gesture.</item>
    /// </list>
    /// The reason is the phrase that decided it (empty for the default).
    /// </summary>
    public static class GiftLikes
    {
        static readonly string[] Warm = { "love", "like", "adore", "favourite", "favorite", "enjoy" };
        static readonly string[] Cold = { "hate", "dislike", "allergic", "allergy", "can't stand" };

        public static GiftFeeling Judge(CharacterSheet sheet, string description, string[] words, out string reason)
        {
            GiftReasonSource source;
            return Judge(sheet, description, words, out reason, out source);
        }

        /// <summary>The same, and where the reason came from (log only that: the reason can be one of her secret phrases).</summary>
        public static GiftFeeling Judge(CharacterSheet sheet, string description, string[] words, out string reason, out GiftReasonSource source)
        {
            reason = string.Empty;
            source = GiftReasonSource.None;
            if (words == null || words.Length == 0)
                return GiftFeeling.Likes;
            if (sheet != null && sheet.landing != null)
            {
                if (Find(sheet.landing.touchy, words, out reason))
                {
                    source = GiftReasonSource.Touchy;
                    return GiftFeeling.Dislikes;
                }

                if (Find(sheet.landing.winsHerOver, words, out reason))
                {
                    source = GiftReasonSource.WinsHerOver;
                    return GiftFeeling.Loves;
                }
            }

            var texts = new List<string>();
            if (!string.IsNullOrEmpty(description))
                texts.AddRange(description.Split('.', '!', '?', '\n'));
            var fromDescription = texts.Count;
            if (sheet != null && sheet.world != null)
            {
                if (sheet.world.backstory != null)
                    texts.AddRange(sheet.world.backstory);
                if (!string.IsNullOrEmpty(sheet.world.rightNow))
                    texts.Add(sheet.world.rightNow);
            }

            for (var i = 0; i < texts.Count; i++)
            {
                var text = texts[i];
                if (string.IsNullOrEmpty(text) || !Names(text, words))
                    continue;
                var lower = text.ToLowerInvariant();
                var cold = Contains(lower, Cold);
                if (!cold && !Contains(lower, Warm))
                    continue;
                reason = text.Trim();
                source = i < fromDescription ? GiftReasonSource.Description : GiftReasonSource.Backstory;
                return cold ? GiftFeeling.Dislikes : GiftFeeling.Loves;
            }

            return GiftFeeling.Likes;
        }

        static bool Find(List<string> phrases, string[] words, out string reason)
        {
            reason = string.Empty;
            if (phrases == null)
                return false;
            foreach (var phrase in phrases)
            {
                if (!string.IsNullOrEmpty(phrase) && Names(phrase, words))
                {
                    reason = phrase.Trim();
                    return true;
                }
            }

            return false;
        }

        static bool Names(string text, string[] words)
        {
            var lower = text.ToLowerInvariant();
            foreach (var word in words)
            {
                if (!string.IsNullOrEmpty(word) && lower.Contains(word))
                    return true;
            }

            return false;
        }

        static bool Contains(string lower, string[] cues)
        {
            foreach (var cue in cues)
            {
                if (lower.Contains(cue))
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// JUH-250 phase 4: how the room speaks of a gift, from its catalogue entry (<c>giftName</c>,
    /// <c>giftPhrase</c>, <c>giftPlural</c>, <c>giftWords</c>), so adding a gift (the bouquet, later)
    /// is data only.
    /// </summary>
    public static class GiftKinds
    {
        /// <summary>The first gift (Jussi, 2026-12-05): a small potted plant, the existing sprite.</summary>
        public const string PottedPlant = "gift_potted_plant";

        public static string[] WordsFor(RoomPiece piece)
        {
            return piece != null && piece.giftWords != null ? piece.giftWords : new string[0];
        }

        /// <summary>"the plant" (with "the"), from the entry, else "the gift".</summary>
        public static string Name(RoomPiece piece)
        {
            return piece != null && !string.IsNullOrEmpty(piece.giftName) ? piece.giftName : "the gift";
        }

        /// <summary>"a small potted plant" (with "a"), from the entry, else "a gift".</summary>
        public static string Phrase(RoomPiece piece)
        {
            return piece != null && !string.IsNullOrEmpty(piece.giftPhrase) ? piece.giftPhrase : "a gift";
        }

        static string It(RoomPiece piece) => piece != null && piece.giftPlural ? "them" : "it";

        /// <summary>The standing line about a gift in her room: "The plant the user gave you 2 days ago stands on your desk; you love it."</summary>
        public static string Line(GiftMemory gift, RoomPiece piece, string spotLabel, DateTime nowUtc)
        {
            if (gift == null)
                return string.Empty;
            var days = (int)Math.Floor((nowUtc - gift.GivenUtc).TotalDays);
            var when = days <= 0 ? "today" : days == 1 ? "yesterday" : days + " days ago";
            var plural = piece != null && piece.giftPlural;
            var place = string.IsNullOrEmpty(spotLabel) ? string.Empty : (plural ? " stand " : " stands ") + spotLabel;
            var feeling = gift.Feeling == GiftFeeling.Loves ? "; you love " + It(piece)
                : gift.Feeling == GiftFeeling.Dislikes ? "; you're not fond of " + It(piece) : string.Empty;
            var name = Name(piece);
            return char.ToUpperInvariant(name[0]) + name.Substring(1) + " the user gave you " + when + place + feeling + ".";
        }

        /// <summary>The moment, for the snapshot's latest event.</summary>
        public static string Event(RoomEvent roomEvent, RoomPiece piece)
        {
            switch (roomEvent)
            {
                case RoomEvent.GiftLoved:
                    return "The user just gave you " + Phrase(piece) + ", and you love " + It(piece) + ".";
                case RoomEvent.GiftLiked:
                    return "The user just gave you " + Phrase(piece) + ".";
                case RoomEvent.GiftDisliked:
                    return "The user just gave you " + Phrase(piece) + "; you're not fond of " + It(piece) + ", but be kind.";
                case RoomEvent.GiftMoved:
                    return "The user just moved " + Name(piece) + " they gave you.";
                default:
                    return string.Empty;
            }
        }

        /// <summary>The chat event line when he gives it: "*User gives you a small potted plant and puts it on your desk.*"</summary>
        public static string ChatLine(RoomPiece piece, string spotLabel)
        {
            var place = string.IsNullOrEmpty(spotLabel) ? string.Empty : " and puts " + It(piece) + " " + spotLabel;
            return "*User gives you " + Phrase(piece) + place + ".*";
        }
    }

    /// <summary>JUH-250 phase 4: the gift memory on disk, one encrypted file per persona (<c>room-gifts-&lt;persona&gt;.json</c>), in wipe and export.</summary>
    public static class RoomGiftStore
    {
        public static string FileFor(string folder, string personaId)
        {
            if (string.IsNullOrEmpty(folder))
                return null;
            var id = CompanionMoodStore.PersonaFileId(personaId);
            return Path.Combine(folder, id.Length == 0 ? "room-gifts.json" : "room-gifts-" + id + ".json");
        }

        public static GiftBook Load(string path)
        {
            if (string.IsNullOrEmpty(path))
                return new GiftBook();
            var read = ProtectedLocalFile.Read(path);
            return read.Status == LocalReadStatus.Ready ? GiftBook.FromJson(read.Text) : new GiftBook();
        }

        public static bool Save(string path, GiftBook book)
        {
            return !string.IsNullOrEmpty(path) && book != null && ProtectedLocalFile.Write(path, book.ToJson());
        }
    }

    /// <summary>JUH-250 phase 4: where gifts stand, one encrypted file per persona (<c>room-places-&lt;persona&gt;.json</c>), in wipe and export.</summary>
    public static class RoomPlacementStore
    {
        public static string FileFor(string folder, string personaId)
        {
            if (string.IsNullOrEmpty(folder))
                return null;
            var id = CompanionMoodStore.PersonaFileId(personaId);
            return Path.Combine(folder, id.Length == 0 ? "room-places.json" : "room-places-" + id + ".json");
        }

        public static RoomPlacements Load(string path)
        {
            if (string.IsNullOrEmpty(path))
                return new RoomPlacements();
            var read = ProtectedLocalFile.Read(path);
            return read.Status == LocalReadStatus.Ready ? RoomPlacements.FromJson(read.Text) : new RoomPlacements();
        }

        public static bool Save(string path, RoomPlacements placements)
        {
            return !string.IsNullOrEmpty(path) && placements != null && ProtectedLocalFile.Write(path, placements.ToJson());
        }
    }
}
