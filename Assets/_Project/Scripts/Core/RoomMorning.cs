using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-250 / JUH-175: the morning payoff. When she falls asleep beside him at night
    /// (<see cref="BedScene.SleptTheNight"/>), one greeting is saved for that persona. The next
    /// morning, the first time the room is open between 06:30 and noon, it is delivered once: the
    /// waking-up POV, her good-morning line and a small bonus. Rules:
    /// <list type="bullet">
    /// <item>One per persona. Sleeping together again before it is due replaces it, so there's never more than one.</item>
    /// <item>Due at the first 06:30 after she fell asleep. Reopening the room the same night gives nothing.</item>
    /// <item>It lapses at noon on that day: a greeting the next afternoon or days later would be odd.</item>
    /// <item>Taken once: after it's delivered (or lapsed) it's gone, so a reopen can't replay it or award the bonus again.</item>
    /// </list>
    /// No chat text is saved, only the times, in an encrypted per-persona file (<see cref="RoomMorningStore"/>).
    /// </summary>
    [Serializable]
    public sealed class MorningGreeting
    {
        public static readonly TimeSpan MorningStart = new TimeSpan(6, 30, 0);
        public static readonly TimeSpan MorningEnd = new TimeSpan(12, 0, 0);

        /// <summary>The bonus: familiarity points, and the mood she wakes in.</summary>
        public const float FamiliarityBonus = 2f;
        public const CompanionMood Mood = CompanionMood.Happy;

        public bool pending;
        public long dueTicks;
        public long lapsesTicks;

        public DateTime Due => new DateTime(dueTicks);
        public DateTime Lapses => new DateTime(lapsesTicks);

        /// <summary>The first morning start strictly after <paramref name="asleepAt"/> (local time).</summary>
        public static DateTime DueAfter(DateTime asleepAt)
        {
            var today = asleepAt.Date + MorningStart;
            return asleepAt < today ? today : today.AddDays(1);
        }

        /// <summary>She fell asleep beside him at night: one greeting, due the next morning.</summary>
        public void Earn(DateTime asleepAt)
        {
            var due = DueAfter(asleepAt);
            pending = true;
            dueTicks = due.Ticks;
            lapsesTicks = (due.Date + MorningEnd).Ticks;
        }

        /// <summary>
        /// The room is open at <paramref name="now"/> (local time). True once, when the greeting is
        /// due and hasn't lapsed; then it's gone. A lapsed one is dropped quietly.
        /// </summary>
        public bool TryTake(DateTime now)
        {
            if (!pending)
                return false;
            if (now >= Lapses)
            {
                pending = false;
                return false;
            }

            if (now < Due)
                return false;
            pending = false;
            return true;
        }

        public string ToJson()
        {
            return JsonUtility.ToJson(this);
        }

        public static MorningGreeting FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new MorningGreeting();
            try
            {
                return JsonUtility.FromJson<MorningGreeting>(json) ?? new MorningGreeting();
            }
            catch (ArgumentException)
            {
                return new MorningGreeting();
            }
        }

        public override string ToString()
        {
            return pending ? "pending, due " + Due.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "none";
        }
    }

    /// <summary>
    /// JUH-250: the morning greeting on disk, one encrypted file per persona (<c>room.json</c> or
    /// <c>room-&lt;persona&gt;.json</c>) through <see cref="ProtectedLocalFile"/>. Wipe and export include
    /// it (<see cref="LocalDataInventory.IsRoomName"/>).
    /// </summary>
    public static class RoomMorningStore
    {
        public const string FileName = "room.json";

        public static string FileFor(string folder, string personaId)
        {
            if (string.IsNullOrEmpty(folder))
                return null;
            var id = CompanionMoodStore.PersonaFileId(personaId);
            return Path.Combine(folder, id.Length == 0 ? FileName : "room-" + id + ".json");
        }

        public static MorningGreeting Load(string path)
        {
            if (string.IsNullOrEmpty(path))
                return new MorningGreeting();
            var read = ProtectedLocalFile.Read(path);
            return read.Status == LocalReadStatus.Ready ? MorningGreeting.FromJson(read.Text) : new MorningGreeting();
        }

        public static bool Save(string path, MorningGreeting greeting)
        {
            if (string.IsNullOrEmpty(path) || greeting == null)
                return false;
            return ProtectedLocalFile.Write(path, greeting.ToJson());
        }
    }
}
