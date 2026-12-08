using System;
using System.Collections.Generic;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-300: a door spot on a place's picture. Fractions, x to the right and y down from the top left,
    /// the same coordinates as <see cref="RoomLayout"/>.
    /// </summary>
    public static class HomeSpots
    {
        /// <summary><c>x, y, width, height</c>, each from 0 to 1, and the rectangle inside the picture.</summary>
        public static bool TryRect(float[] spot, out Rect rect)
        {
            rect = default;
            if (spot == null || spot.Length != 4)
                return false;
            var x = spot[0];
            var y = spot[1];
            var w = spot[2];
            var h = spot[3];
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(w) || float.IsNaN(h))
                return false;
            if (w <= 0f || h <= 0f || x < 0f || y < 0f || x + w > 1.001f || y + h > 1.001f)
                return false;
            rect = new Rect(x, y, w, h);
            return true;
        }

        /// <summary>A step from the middle of the spot toward the middle of the picture, so a figure stands just inside the door.</summary>
        public static Vector2 StandInside(Rect spot)
        {
            var at = spot.center;
            var toward = new Vector2(0.5f - at.x, 0.5f - at.y);
            var length = toward.magnitude;
            if (length < 0.001f)
                return at;
            var step = Mathf.Min(0.06f, length);
            return at + toward * (step / length);
        }
    }

    /// <summary>
    /// JUH-300: where the user and she are while the home is open. The shown place is the user's.
    /// Moving through a door moves one of them to the door's other place. She does not follow
    /// unless something moves her too, so the two can be in different places.
    /// The place whose art is empty, or equal to the pack's room layout, is the room the existing
    /// view draws. Every other place is its own picture.
    /// </summary>
    public sealed class HomeVisit
    {
        public readonly HomePack Pack;
        public string UserPlace { get; private set; }
        public string HerPlace { get; private set; }
        public string UserDoor { get; private set; }
        public string HerDoor { get; private set; }

        HomeVisit(HomePack pack, string start)
        {
            Pack = pack;
            UserPlace = start;
            HerPlace = start;
        }

        /// <summary>
        /// The picture for a place at day. While the 18+ gate is open and <see cref="HomePlace.adultArt"/>
        /// is set, that path. Otherwise a place with <see cref="HomePlace.dayPictures"/> uses its day
        /// picture, and a place without them uses <see cref="HomePlace.art"/>. The gate is
        /// <see cref="IntimateExpressions.Active"/>, the one <see cref="AvatarInteractionDefinition.Adult"/> requires.
        /// </summary>
        public static string Picture(HomePlace place, bool adultGateOpen)
        {
            return Picture(place, adultGateOpen, RoomDayPart.Day);
        }

        /// <summary>
        /// The picture for a place at <paramref name="part"/> of the day. An open 18+ gate with
        /// <see cref="HomePlace.adultArt"/> set still wins. Otherwise a place that names
        /// <see cref="HomePlace.dayPictures"/> uses that part's picture. A place without them
        /// keeps <see cref="HomePlace.art"/>.
        /// </summary>
        public static string Picture(HomePlace place, bool adultGateOpen, RoomDayPart part)
        {
            if (place == null)
                return string.Empty;
            var art = place.art != null ? place.art.Trim() : string.Empty;
            if (adultGateOpen)
            {
                var adult = place.adultArt != null ? place.adultArt.Trim() : string.Empty;
                if (adult.Length > 0)
                    return adult;
            }

            var timed = DayPicture(place.dayPictures, part);
            return timed.Length > 0 ? timed : art;
        }

        /// <summary>
        /// True when the shown picture already has its light, so the clock tint must not multiply it.
        /// An adult picture replaces the time pictures and is tinted like any other single picture.
        /// </summary>
        public static bool KeepsOwnLight(HomePlace place, bool adultGateOpen)
        {
            if (!HasDayPictures(place != null ? place.dayPictures : null))
                return false;
            if (!adultGateOpen)
                return true;
            var adult = place.adultArt != null ? place.adultArt.Trim() : string.Empty;
            return adult.Length == 0;
        }

        static bool HasDayPictures(HomeDayPictures pictures)
        {
            return pictures != null
                && !string.IsNullOrWhiteSpace(pictures.dawn)
                && !string.IsNullOrWhiteSpace(pictures.day)
                && !string.IsNullOrWhiteSpace(pictures.dusk)
                && !string.IsNullOrWhiteSpace(pictures.night);
        }

        static string DayPicture(HomeDayPictures pictures, RoomDayPart part)
        {
            if (!HasDayPictures(pictures))
                return string.Empty;
            var path = part == RoomDayPart.Dawn ? pictures.dawn
                : part == RoomDayPart.Dusk ? pictures.dusk
                : part == RoomDayPart.Night ? pictures.night
                : pictures.day;
            return path != null ? path.Trim() : string.Empty;
        }

        /// <summary>Both start in the room place, or in the first place when the pack has no room place.</summary>
        public static HomeVisit Begin(HomePack pack)
        {
            var start = RoomPlace(pack);
            if (string.IsNullOrEmpty(start))
                start = FirstPlace(pack);
            if (string.IsNullOrEmpty(start))
                return null;
            return new HomeVisit(pack, start);
        }

        /// <summary>The installed pack whose room layout is this picture, or null.</summary>
        public static HomePack PackForRoom(IReadOnlyList<HomePack> packs, string layout)
        {
            if (packs == null || string.IsNullOrEmpty(layout))
                return null;
            foreach (var pack in packs)
            {
                if (pack?.Manifest?.room != null && pack.Manifest.room.layout == layout)
                    return pack;
            }

            return null;
        }

        /// <summary>The place id that uses the pack's room picture, or null.</summary>
        public static string RoomPlace(HomePack pack)
        {
            var places = pack?.Manifest?.places;
            if (places == null)
                return null;
            var layout = pack.Manifest.room != null ? pack.Manifest.room.layout : null;
            foreach (var place in places)
            {
                if (place == null || string.IsNullOrEmpty(place.id))
                    continue;
                var art = place.art != null ? place.art.Trim() : string.Empty;
                if (art.Length == 0 || (!string.IsNullOrEmpty(layout) && art == layout))
                    return place.id;
            }

            return null;
        }

        public bool ShownIsRoom => UserPlace == RoomPlace(Pack);

        public HomePlace Place(string id)
        {
            var places = Pack?.Manifest?.places;
            if (places == null || string.IsNullOrEmpty(id))
                return null;
            foreach (var place in places)
            {
                if (place != null && place.id == id)
                    return place;
            }

            return null;
        }

        public HomeDoor Find(string doorId)
        {
            var doors = Pack?.Manifest?.doors;
            if (doors == null || string.IsNullOrEmpty(doorId))
                return null;
            foreach (var door in doors)
            {
                if (door != null && door.id == doorId)
                    return door;
            }

            return null;
        }

        /// <summary>The door in <paramref name="placeId"/> whose spot contains the point, or null. The first listed wins.</summary>
        public HomeDoor DoorAt(string placeId, Vector2 point)
        {
            var doors = Pack?.Manifest?.doors;
            if (doors == null || string.IsNullOrEmpty(placeId))
                return null;
            foreach (var door in doors)
            {
                Rect spot;
                if (door != null && TrySpot(door, placeId, out spot) && spot.Contains(point))
                    return door;
            }

            return null;
        }

        /// <summary>The spot of <paramref name="door"/> in <paramref name="placeId"/>.</summary>
        public static bool TrySpot(HomeDoor door, string placeId, out Rect spot)
        {
            spot = default;
            if (door == null || string.IsNullOrEmpty(placeId))
                return false;
            if (door.from == placeId)
                return HomeSpots.TryRect(door.fromSpot, out spot);
            if (door.to == placeId)
                return HomeSpots.TryRect(door.toSpot, out spot);
            return false;
        }

        /// <summary>The place on the other side of the door from <paramref name="placeId"/>, or null.</summary>
        public static string Other(HomeDoor door, string placeId)
        {
            if (door == null || string.IsNullOrEmpty(placeId))
                return null;
            if (door.from == placeId && door.to != placeId)
                return door.to;
            if (door.to == placeId && door.from != placeId)
                return door.from;
            return null;
        }

        /// <summary>Moves the user through the door when he is on one side of it. The shown place follows him.</summary>
        public bool MoveUser(string doorId)
        {
            return Move(doorId, true);
        }

        /// <summary>Moves her through the door when she is on one side of it. The shown place stays the user's.</summary>
        public bool MoveHer(string doorId)
        {
            return Move(doorId, false);
        }

        /// <summary>Both back in the room place. A closed visit starts there again.</summary>
        public void Reset()
        {
            var start = RoomPlace(Pack);
            if (string.IsNullOrEmpty(start))
                start = FirstPlace(Pack);
            if (string.IsNullOrEmpty(start))
                return;
            UserPlace = start;
            HerPlace = start;
            UserDoor = null;
            HerDoor = null;
        }

        /// <summary>Where the user stands in the shown place: just inside the door he came through.</summary>
        public Vector2 StandUser()
        {
            return Stand(UserDoor, UserPlace);
        }

        /// <summary>Where she stands when she is in the same place: beside him, or inside her own door.</summary>
        public Vector2 StandHer()
        {
            var feet = HerPlace == UserPlace ? StandUser() : Stand(HerDoor, HerPlace);
            feet.x = Mathf.Clamp(feet.x + 0.08f, 0.08f, 0.92f);
            return feet;
        }

        bool Move(string doorId, bool user)
        {
            var door = Find(doorId);
            var here = user ? UserPlace : HerPlace;
            var there = Other(door, here);
            if (string.IsNullOrEmpty(there))
                return false;
            if (user)
            {
                UserPlace = there;
                UserDoor = door.id;
            }
            else
            {
                HerPlace = there;
                HerDoor = door.id;
            }

            return true;
        }

        Vector2 Stand(string doorId, string placeId)
        {
            Rect spot;
            if (TrySpot(Find(doorId), placeId, out spot))
                return HomeSpots.StandInside(spot);
            return new Vector2(0.5f, 0.62f);
        }

        static string FirstPlace(HomePack pack)
        {
            var places = pack?.Manifest?.places;
            if (places == null)
                return null;
            foreach (var place in places)
            {
                if (place != null && !string.IsNullOrEmpty(place.id))
                    return place.id;
            }

            return null;
        }
    }
}
