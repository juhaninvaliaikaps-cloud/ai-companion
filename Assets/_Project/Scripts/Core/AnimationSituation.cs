using System;

namespace AICompanion.Core
{
    /// <summary>The avatar presentation that is actually visible right now.</summary>
    public enum AnimationAvatarMode
    {
        Portrait2D = 0,
        VideoAvatar = 1,
        Model3D = 2,
    }

    /// <summary>Where the conversation is happening.</summary>
    public enum AnimationLocation
    {
        Desktop = 0,
        HerRoom = 1,
        GameInFront = 2,
    }

    /// <summary>The current scene, for filtering the animation list.</summary>
    public enum AnimationScene
    {
        Normal = 0,
        BedOrAsleep = 1,
        Intimate = 2,
    }

    /// <summary>
    /// JUH-288: the five facts that choose which animation rows go into a local prompt.
    /// Plain data, filled by the view when one of them changes. Never built per frame.
    /// </summary>
    public readonly struct AnimationSituation : IEquatable<AnimationSituation>
    {
        public readonly AnimationAvatarMode AvatarMode;
        public readonly AnimationLocation Location;
        public readonly AnimationScene Scene;
        public readonly CompanionMood Mood;
        public readonly bool GateOpen;

        public AnimationSituation(AnimationAvatarMode avatarMode, AnimationLocation location,
            AnimationScene scene, CompanionMood mood, bool gateOpen)
        {
            AvatarMode = avatarMode;
            Location = location;
            Scene = scene;
            Mood = mood;
            GateOpen = gateOpen;
        }

        /// <summary>The full catalogue: used when no view has filled a situation yet.</summary>
        public static AnimationSituation Full => new AnimationSituation(
            AnimationAvatarMode.Model3D, AnimationLocation.Desktop, AnimationScene.Normal,
            CompanionMood.Content, false);

        public bool Equals(AnimationSituation other)
        {
            return AvatarMode == other.AvatarMode && Location == other.Location &&
                   Scene == other.Scene && Mood == other.Mood && GateOpen == other.GateOpen;
        }

        public override bool Equals(object obj)
        {
            return obj is AnimationSituation other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = (int)AvatarMode;
                hash = (hash * 397) ^ (int)Location;
                hash = (hash * 397) ^ (int)Scene;
                hash = (hash * 397) ^ (int)Mood;
                hash = (hash * 397) ^ (GateOpen ? 1 : 0);
                return hash;
            }
        }

        public static bool operator ==(AnimationSituation left, AnimationSituation right) => left.Equals(right);
        public static bool operator !=(AnimationSituation left, AnimationSituation right) => !left.Equals(right);

        /// <summary>Stable, log-safe name for the set (never contains prompt text).</summary>
        public string SetName
        {
            get
            {
                return AvatarMode + "/" + Location + "/" + Scene + "/" + Mood + (GateOpen ? "+gate" : "");
            }
        }
    }
}
