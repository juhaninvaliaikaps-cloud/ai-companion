using System;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>JUH-250 phase 4: what a pointer event in placing mode did.</summary>
    public enum PlacingResult
    {
        /// <summary>Nothing (not placing, or a click outside every spot).</summary>
        None = 0,

        /// <summary>A click on an allowed spot: place the item there (<see cref="RoomPlacing.Chosen"/>).</summary>
        Placed = 1,

        /// <summary>Esc or right-click: back to the catalogue.</summary>
        Cancelled = 2,
    }

    /// <summary>
    /// JUH-250 phase 4, placing by hand (Jussi, 2026-12-05). "Place in room" (or "Move") starts it for
    /// one item. Every allowed spot of that item (its catalogue <c>spots</c>) is a target, at the rect
    /// the item would draw at there. The pointer hovers a spot, a click on one places it, a click
    /// outside does nothing, and Esc or right-click cancels. Plain logic: the room view feeds it the
    /// pointer (a room fraction, y down) and draws what it says. It works for any piece with spots, so
    /// moving her furniture can use it later. Starting it allocates (once, for the targets); hovering and
    /// clicking don't.
    /// </summary>
    public sealed class RoomPlacing
    {
        /// <summary>A spot's hit area is at least this big (room fraction), so a small item is easy to hit.</summary>
        public const float MinHit = 0.05f;

        RoomPlacingSpot[] _spots = new RoomPlacingSpot[0];

        public bool Active { get; private set; }

        /// <summary>The item being placed (its catalogue id), or null.</summary>
        public string PieceId { get; private set; }

        /// <summary>The spot under the pointer (index into the targets), or -1.</summary>
        public int Hovered { get; private set; } = -1;

        /// <summary>The spot a click chose (its id), after <see cref="PlacingResult.Placed"/>.</summary>
        public string Chosen { get; private set; }

        public int Count => Active ? _spots.Length : 0;
        public RoomPlacingSpot this[int index] => _spots[index];

        /// <summary>
        /// Starts placing <paramref name="item"/>: one target per allowed spot that can be placed
        /// (<see cref="RoomCatalog.PlaceAt"/>). False (and not active) when it has none.
        /// </summary>
        public bool Begin(RoomCatalog catalog, string item)
        {
            End();
            Chosen = null;
            var piece = catalog != null ? catalog.Find(item) : null;
            if (piece == null || piece.spots == null)
                return false;
            var count = 0;
            var spots = new RoomPlacingSpot[piece.spots.Length];
            foreach (var spot in piece.spots)
            {
                var placed = spot != null ? catalog.PlaceAt(item, spot.id) : null;
                if (placed == null)
                    continue;
                var draw = RoomCatalog.RectOf(placed);
                spots[count++] = new RoomPlacingSpot { Id = spot.id, On = spot.on, Draw = draw, Hit = Grow(draw, MinHit), Placed = placed };
            }

            if (count == 0)
                return false;
            Array.Resize(ref spots, count);
            _spots = spots;
            PieceId = item;
            Active = true;
            return true;
        }

        /// <summary>The spot under a room point: the one whose hit area holds it, nearest centre first; -1 for none.</summary>
        public int SpotAt(Vector2 point)
        {
            if (!Active)
                return -1;
            var best = -1;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < _spots.Length; i++)
            {
                if (!_spots[i].Hit.Contains(point))
                    continue;
                var distance = (_spots[i].Draw.center - point).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>The pointer moved. True when the hovered spot changed (the view redraws only then).</summary>
        public bool Hover(Vector2 point)
        {
            var spot = SpotAt(point);
            if (spot == Hovered)
                return false;
            Hovered = spot;
            return true;
        }

        /// <summary>A left click: on a spot it places there and ends the mode; outside every spot it does nothing.</summary>
        public PlacingResult Click(Vector2 point)
        {
            if (!Active)
                return PlacingResult.None;
            var spot = SpotAt(point);
            if (spot < 0)
                return PlacingResult.None;
            Chosen = _spots[spot].Id;
            End();
            return PlacingResult.Placed;
        }

        /// <summary>Esc or right-click: the mode ends, and the view goes back to the catalogue.</summary>
        public PlacingResult Cancel()
        {
            if (!Active)
                return PlacingResult.None;
            End();
            return PlacingResult.Cancelled;
        }

        /// <summary>Ends the mode without placing (the room closed, the window lost focus for good).</summary>
        public void End()
        {
            Active = false;
            Hovered = -1;
        }

        static Rect Grow(Rect rect, float min)
        {
            var w = Mathf.Max(rect.width, min);
            var h = Mathf.Max(rect.height, min);
            return new Rect(rect.center.x - w * 0.5f, rect.center.y - h * 0.5f, w, h);
        }
    }

    /// <summary>JUH-250 phase 4: one target while placing: the spot, the piece it stands on, where the item draws there, and the area that counts as on it.</summary>
    public struct RoomPlacingSpot
    {
        public string Id;
        public string On;
        public Rect Draw;
        public Rect Hit;
        public RoomPiece Placed;
    }
}
