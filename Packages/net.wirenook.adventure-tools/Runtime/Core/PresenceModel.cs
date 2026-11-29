using System;
using System.Collections.Generic;

namespace Wirenook.AdventureTools.Core
{
    /// <summary>
    /// Who one of the two settings reaches: who the wearer is shown to, or
    /// who hears them. The numbers are the menu's, and start at one: a menu
    /// switch that is turned off sets its number to nought, which is none
    /// of these, and the animator then puts the number back.
    /// </summary>
    public enum Reach
    {
        /// <summary>Anyone in the room.</summary>
        Everyone = 1,

        /// <summary>
        /// Nobody in the room but the wearer's own side: for a tragedian the
        /// people backstage (and the audience, if the wearer lets them in);
        /// for someone in the audience the rest of the audience, and the
        /// tragedians who are watching it.
        /// </summary>
        Backstage = 2,

        /// <summary>The same, and whoever the wearer has pointed at and marked. A tragedian's only.</summary>
        Chosen = 3,
    }

    /// <summary>Which side of the scenes an avatar with presence is on.</summary>
    public enum PresenceRole
    {
        /// <summary>Anyone working behind the scenes: backstage, with the whole kit.</summary>
        Tragedian,

        /// <summary>Someone watching: seen by the rest of the audience, not by the players.</summary>
        Audience,
    }

    /// <summary>What one viewer's client knows about itself, which is all a decision can rest on.</summary>
    public readonly struct Viewer
    {
        /// <summary>The wearer's own client.</summary>
        public bool Wearer { get; }

        /// <summary>Wears a tragedian: is backstage.</summary>
        public bool Backstage { get; }

        /// <summary>A tragedian who has "See the audience" on.</summary>
        public bool SeesAudience { get; }

        /// <summary>Wears one of the audience.</summary>
        public bool Audience { get; }

        /// <summary>Has been pointed at and marked.</summary>
        public bool Chosen { get; }

        public Viewer(bool wearer, bool backstage, bool chosen, bool audience = false, bool seesAudience = false)
        {
            Wearer = wearer;
            Backstage = backstage;
            Chosen = chosen;
            Audience = audience;
            SeesAudience = backstage && seesAudience;
        }

        public static Viewer Self => new Viewer(true, false, false);
        public static Viewer Member => new Viewer(false, true, false, seesAudience: true);
        public static Viewer Looking => Member;
        public static Viewer NotLooking => new Viewer(false, true, false);
        public static Viewer InTheAudience => new Viewer(false, false, false, audience: true);
        public static Viewer Marked => new Viewer(false, false, true);
        public static Viewer Stranger => new Viewer(false, false, false);

        /// <summary>Every kind of viewer the rule tells apart.</summary>
        public static IEnumerable<Viewer> All()
        {
            yield return Self;
            foreach (var chosen in new[] { false, true })
            {
                yield return new Viewer(false, true, chosen, seesAudience: true);
                yield return new Viewer(false, true, chosen, seesAudience: false);
                yield return new Viewer(false, false, chosen, audience: true);
                yield return new Viewer(false, false, chosen);
            }
        }

        public override string ToString() =>
            (Wearer ? "the wearer" : Backstage ? (SeesAudience ? "a tragedian watching the audience" : "a tragedian not watching the audience")
                : Audience ? "one of the audience" : "a player") + (Chosen ? ", chosen" : "");
    }

    /// <summary>Everything a wearer has set: their side, the two settings, the audience switch and the invisible switch.</summary>
    public readonly struct PresenceSettings
    {
        public PresenceRole Role { get; }
        public Reach Shown { get; }
        public Reach Heard { get; }

        /// <summary>A tragedian's "Seen by the audience": the audience sees and hears them as backstage does.</summary>
        public bool ToAudience { get; }

        /// <summary>The avatar's invisible switch.</summary>
        public bool Unseen { get; }

        public PresenceSettings(PresenceRole role, Reach shown, Reach heard, bool toAudience = false, bool unseen = false)
        {
            if (role == PresenceRole.Audience && (shown == Reach.Chosen || heard == Reach.Chosen))
                throw new ArgumentException("The audience has nobody to choose.");
            Role = role;
            Shown = shown;
            Heard = heard;
            ToAudience = role == PresenceRole.Tragedian && toAudience;
            Unseen = unseen;
        }

        public override string ToString() =>
            Role + ", shown to " + Shown + ", heard by " + Heard + (ToAudience ? ", seen by the audience" : "") + (Unseen ? ", invisible" : "");
    }

    /// <summary>What one viewer is to someone wearing presence, as an eye and an ear over that person's head say it.</summary>
    public enum Toward
    {
        /// <summary>Does not see (or hear) the viewer.</summary>
        No = 0,

        /// <summary>Does if the viewer has chosen them, which only the viewer's own copy of the other avatar knows.</summary>
        IfChosen = 1,

        /// <summary>Does.</summary>
        Yes = 2,
    }

    /// <summary>A named pair of settings, for one press in the menu.</summary>
    public readonly struct PresencePreset
    {
        /// <summary>What the menu calls it.</summary>
        public string Label { get; }
        public Reach Shown { get; }
        public Reach Heard { get; }

        public PresencePreset(string label, Reach shown, Reach heard)
        {
            Label = label;
            Shown = shown;
            Heard = heard;
        }
    }

    /// <summary>A cue sent to the people behind the scenes: what the menu calls it, its picture and its sound.</summary>
    public readonly struct PresenceCue
    {
        public string Label { get; }
        public string Icon { get; }
        public string Sound { get; }

        public PresenceCue(string label, string icon, string sound)
        {
            Label = label;
            Icon = icon;
            Sound = sound;
        }
    }

    /// <summary>
    /// Presence: who sees the wearer and who hears them, decided on each
    /// viewer's own client from what that client knows. This is the whole
    /// rule, in plain code; the animator is generated to match it and
    /// checked against it.
    ///
    /// Two sides. Tragedians are backstage: they always see and hear each
    /// other, and choose who else sees and hears them. The audience sees
    /// and hears the rest of the audience; tragedians see and hear the
    /// audience while they have "See the audience" on, and are seen and
    /// heard by the audience while they have "Seen by the audience" on.
    /// Players (anyone without presence) see and hear whoever is shown and
    /// heard by everyone, and tragedians choose some of them as well.
    ///
    /// What a viewer is, each copy of the avatar learns from the viewer's
    /// own beacon (<see cref="WhoLevel"/>, <see cref="HeardLevel"/>): a
    /// contact sender that exists on its wearer's client alone, at a
    /// distance from the world's origin that says what side they are on
    /// and how they have set themselves. A receiver on every avatar with
    /// presence reads how near it is.
    /// </summary>
    public static class PresenceModel
    {
        /// <summary>The wearer's choice of who they are shown to: 1, 2 or 3 (<see cref="Reach"/>). The menu's, never synced.</summary>
        public const string Shown = "Presence/Shown";

        /// <summary>The wearer's choice of who hears them, likewise.</summary>
        public const string Heard = "Presence/Heard";

        /// <summary>The preset being pressed in the menu, from 1; 0 when none is.</summary>
        public const string Preset = "Presence/Preset";

        /// <summary>Synced bool: not shown to everyone.</summary>
        public const string ShownFew = "Presence/ShownFew";

        /// <summary>Synced bool: and, when not, shown to the chosen as well.</summary>
        public const string ShownChosen = "Presence/ShownChosen";

        /// <summary>Synced bool: not heard by everyone.</summary>
        public const string HeardFew = "Presence/HeardFew";

        /// <summary>Synced bool: and, when not, heard by the chosen as well.</summary>
        public const string HeardChosen = "Presence/HeardChosen";

        /// <summary>Synced bool, a tragedian's: sees and hears the audience. On as it loads.</summary>
        public const string SeeAudience = "Presence/SeeAudience";

        /// <summary>Synced bool, a tragedian's: seen and heard by the audience as backstage is. Off as it loads.</summary>
        public const string ToAudience = "Presence/ToAudience";

        /// <summary>The cue being pressed in the menu, from 1; 0 when none is. The menu's, never synced.</summary>
        public const string Signal = "Presence/Signal";

        /// <summary>Two synced bools that together number the cue being sent, from 1; both false when none is.</summary>
        public const string CueLow = "Presence/CueLow";

        /// <summary>The second of them.</summary>
        public const string CueHigh = "Presence/CueHigh";

        /// <summary>
        /// Float, each client's own: how near the viewer's "who" beacon is,
        /// from a contact receiver. 0 where the viewer carries no presence.
        /// </summary>
        public const string ViewerWho = "Presence/Viewer/Who";

        /// <summary>Float, each client's own: how near the viewer's "heard" beacon is.</summary>
        public const string ViewerHeard = "Presence/Viewer/Heard";

        /// <summary>The contact tag of the "who" beacon.</summary>
        public const string WhoTag = "wirenook.presence.who";

        /// <summary>The contact tag of the "heard" beacon.</summary>
        public const string HeardTag = "wirenook.presence.heard";

        /// <summary>Metres: the receivers' radius. A beacon this far from the origin reads nought.</summary>
        public const float BeaconReach = 1f;

        /// <summary>Seconds a cue stays up once it is sent.</summary>
        public const float CueSeconds = 2.5f;

        /// <summary>
        /// The cues one person behind the scenes can send the others. Only
        /// they see and hear one; on anyone else's client nothing happens.
        /// Three, which is what two bits number.
        /// </summary>
        public static readonly IReadOnlyList<PresenceCue> Cues = new[]
        {
            new PresenceCue("Look here", "ping", "ping"),
            new PresenceCue("Hold", "pause", "click"),
            new PresenceCue("Go", "run", "chime"),
        };

        /// <summary>The first of the two synced bits a cue's number travels as.</summary>
        public static bool CueBitLow(int cue) => (cue & 1) != 0;

        /// <summary>The second.</summary>
        public static bool CueBitHigh(int cue) => (cue & 2) != 0;

        /// <summary>
        /// How much of the spectre's light is laid over someone drawn as an
        /// apparition, out of one. At a half and under, the avatar's shader
        /// leaves the surface whole.
        /// </summary>
        public const float ApparitionLight = 0.42f;

        /// <summary>The five ways of being present that are one press each, in menu order. A tragedian's.</summary>
        public static readonly IReadOnlyList<PresencePreset> Presets = new[]
        {
            new PresencePreset("Everyone", Reach.Everyone, Reach.Everyone),
            new PresencePreset("Ghost", Reach.Backstage, Reach.Backstage),
            new PresencePreset("Narrate", Reach.Backstage, Reach.Everyone),
            new PresencePreset("Whisper", Reach.Backstage, Reach.Chosen),
            new PresencePreset("Appear", Reach.Chosen, Reach.Chosen),
        };

        /// <summary>The first of the two synced bits a setting travels as: it reaches fewer than everyone.</summary>
        public static bool Few(Reach reach) => reach != Reach.Everyone;

        /// <summary>The second: the chosen are among the few.</summary>
        public static bool WithChosen(Reach reach) => reach == Reach.Chosen;

        /// <summary>The setting two synced bits stand for. The second means nothing without the first.</summary>
        public static Reach FromBits(bool few, bool withChosen) => !few ? Reach.Everyone : withChosen ? Reach.Chosen : Reach.Backstage;

        /// <summary>The reaches a side can choose from.</summary>
        public static IReadOnlyList<Reach> Reaches(PresenceRole role) =>
            role == PresenceRole.Tragedian ? new[] { Reach.Everyone, Reach.Backstage, Reach.Chosen } : new[] { Reach.Everyone, Reach.Backstage };

        // ---------------------------------------------------------------- who sees and hears

        /// <summary>
        /// The wearer's own side, who always see and hear them: the wearer;
        /// for a tragedian, backstage, and the audience if let in; for
        /// someone in the audience, the audience, and the tragedians who
        /// watch it.
        /// </summary>
        public static bool Inner(PresenceSettings wearer, Viewer viewer)
        {
            if (viewer.Wearer) return true;
            return wearer.Role == PresenceRole.Tragedian
                ? viewer.Backstage || (wearer.ToAudience && viewer.Audience)
                : viewer.Audience || viewer.SeesAudience;
        }

        /// <summary>Whether a setting reaches a viewer.</summary>
        public static bool Reaches(PresenceSettings wearer, Reach reach, Viewer viewer)
        {
            if (Inner(wearer, viewer)) return true;
            switch (reach)
            {
                case Reach.Everyone: return true;
                case Reach.Backstage: return false;
                case Reach.Chosen: return viewer.Chosen;
                default: throw new ArgumentOutOfRangeException(nameof(reach));
            }
        }

        /// <summary>Presence's own word: the viewer's client draws the wearer. The invisible switch is not counted.</summary>
        public static bool Drawn(PresenceSettings wearer, Viewer viewer) => Reaches(wearer, wearer.Shown, viewer);

        /// <summary>
        /// The viewer's client draws the wearer at all, the invisible switch
        /// counted: that hides the wearer from everyone but themself and the
        /// people backstage, whose clients still ask presence.
        /// </summary>
        public static bool Seen(PresenceSettings wearer, Viewer viewer) =>
            Drawn(wearer, viewer) && (!wearer.Unseen || viewer.Wearer || viewer.Backstage);

        /// <summary>The viewer hears the wearer.</summary>
        public static bool Audible(PresenceSettings wearer, Viewer viewer) => Reaches(wearer, wearer.Heard, viewer);

        /// <summary>
        /// The viewer's client draws the wearer as a spectre: the wearer is
        /// hidden from everyone outside their side, and this viewer is on it.
        /// </summary>
        public static bool Spectral(PresenceSettings wearer, Viewer viewer) =>
            Inner(wearer, viewer) && (wearer.Unseen || wearer.Shown == Reach.Backstage);

        /// <summary>
        /// The viewer's client draws the wearer as an apparition: the
        /// avatar as it is, with the spectre's light over it, whole and not
        /// see-through. Two viewers get it.
        ///
        ///   Their own side, while the wearer is shown to the chosen: the
        ///   wearer is partly there, which is to be plain from a glance
        ///   beside someone who is hidden from everyone (a spectre) or seen
        ///   by all (as they are), so that being seen by mistake is easy to
        ///   spot.
        ///   Someone chosen, while the wearer is shown or heard by the chosen
        ///   alone: what they see or hear now, others in the room do not.
        /// </summary>
        public static bool Apparent(PresenceSettings wearer, Viewer viewer)
        {
            if (wearer.Unseen || wearer.Role != PresenceRole.Tragedian) return false;
            if (Inner(wearer, viewer)) return wearer.Shown == Reach.Chosen;
            return viewer.Chosen && (wearer.Shown == Reach.Chosen || wearer.Heard == Reach.Chosen) && Drawn(wearer, viewer);
        }

        /// <summary>How much of a spectre presence tells the invisible switch: 1 a spectre, a half an apparition, nought neither.</summary>
        public static float SpectralLevel(PresenceSettings wearer, Viewer viewer) =>
            Spectral(wearer, viewer) ? 1f : Apparent(wearer, viewer) ? 0.5f : 0f;

        /// <summary>The preset a pair of settings is, from 1 in menu order; 0 when it is none of them.</summary>
        public static int PresetFor(Reach shown, Reach heard)
        {
            for (var index = 0; index < Presets.Count; index++)
                if (Presets[index].Shown == shown && Presets[index].Heard == heard)
                    return index + 1;
            return 0;
        }

        // ---------------------------------------------------------------- the beacons

        /// <summary>How many places a beacon can stand at; level 0 is no beacon at all.</summary>
        public const int WhoLevels = 10;

        public const int HeardLevels = 5;

        /// <summary>What a receiver reads for a beacon at a level, from 1: a tenth for the first and 0.08 more for each.</summary>
        public static float LevelValue(int level)
        {
            if (level < 1 || level > WhoLevels) throw new ArgumentOutOfRangeException(nameof(level));
            return 0.1f + 0.08f * (level - 1);
        }

        /// <summary>Half the step between two levels: a reading this near a level is that level.</summary>
        public const float LevelSlack = 0.04f;

        /// <summary>Below this a receiver has no beacon in reach: the viewer carries no presence.</summary>
        public const float NoBeacon = 0.05f;

        /// <summary>Metres from the origin a beacon at a level stands, for a receiver of <see cref="BeaconReach"/>.</summary>
        public static float LevelDistance(int level) => BeaconReach * (1f - LevelValue(level));

        /// <summary>Whether a tragedian is seen by someone in the audience, as far as they can say themself.</summary>
        public static Toward SeenByAudience(PresenceSettings tragedian)
        {
            if (tragedian.Unseen) return Toward.No;
            if (tragedian.ToAudience) return Toward.Yes;
            return ReachToward(tragedian.Shown);
        }

        /// <summary>Whether a tragedian is heard by someone in the audience.</summary>
        public static Toward HeardByAudience(PresenceSettings tragedian) =>
            tragedian.ToAudience ? Toward.Yes : ReachToward(tragedian.Heard);

        private static Toward ReachToward(Reach reach) =>
            reach == Reach.Everyone ? Toward.Yes : reach == Reach.Chosen ? Toward.IfChosen : Toward.No;

        /// <summary>
        /// Where a wearer's "who" beacon stands, from 1: what side they are
        /// on, and what that decides about them.
        ///
        ///   1..6   a tragedian. Three for how the audience sees them (no,
        ///          if chosen, yes), and three more the same while they see
        ///          the audience.
        ///   7..10  one of the audience: 7 and 8 invisible, 9 and 10 not;
        ///          8 and 10 shown to everyone.
        /// </summary>
        public static int WhoLevel(PresenceSettings wearer, bool seesAudience)
        {
            if (wearer.Role == PresenceRole.Tragedian)
                return 1 + (seesAudience ? 3 : 0) + (int)SeenByAudience(wearer);
            return 7 + (wearer.Unseen ? 0 : 2) + (wearer.Shown == Reach.Everyone ? 1 : 0);
        }

        /// <summary>
        /// Where a wearer's "heard" beacon stands, from 1. 1..3 a tragedian,
        /// by how the audience hears them; 4..5 one of the audience, 5
        /// heard by everyone.
        /// </summary>
        public static int HeardLevel(PresenceSettings wearer)
        {
            if (wearer.Role == PresenceRole.Tragedian) return 1 + (int)HeardByAudience(wearer);
            return 4 + (wearer.Heard == Reach.Everyone ? 1 : 0);
        }

        /// <summary>The "who" levels of a tragedian.</summary>
        public static bool IsTragedian(int whoLevel) => whoLevel >= 1 && whoLevel <= 6;

        /// <summary>The "who" levels of a tragedian watching the audience.</summary>
        public static bool WatchesAudience(int whoLevel) => whoLevel >= 4 && whoLevel <= 6;

        /// <summary>The "who" levels of the audience.</summary>
        public static bool IsAudience(int whoLevel) => whoLevel >= 7 && whoLevel <= WhoLevels;

        /// <summary>What a copy of an avatar can tell about its viewer from the beacons alone: never whether they are the wearer, nor chosen.</summary>
        public static Viewer FromLevels(int whoLevel, bool chosen = false) =>
            new Viewer(false, IsTragedian(whoLevel), chosen, IsAudience(whoLevel), WatchesAudience(whoLevel));

        // ---------------------------------------------------------------- the eye and the ear

        /// <summary>
        /// Over the head of someone with presence (the observer), whether
        /// they see the viewer, from the viewer's beacon: what the observer's
        /// own client decides about the viewer, worked out on the viewer's.
        /// </summary>
        /// <param name="observer">The observer's side, which their avatar is built with.</param>
        /// <param name="observerSeesAudience">A tragedian observer's "See the audience", which their avatar syncs.</param>
        public static Toward SeesYou(PresenceRole observer, bool observerSeesAudience, int whoLevel)
        {
            if (observer == PresenceRole.Tragedian)
            {
                if (IsTragedian(whoLevel)) return Toward.Yes;
                // Shown to everyone, or seen because the observer watches the audience.
                return whoLevel == 8 || whoLevel == 10 || observerSeesAudience ? Toward.Yes : Toward.No;
            }

            if (IsTragedian(whoLevel)) return (Toward)((whoLevel - 1) % 3);
            return whoLevel >= 9 ? Toward.Yes : Toward.No;
        }

        /// <summary>Over the observer's head, whether they hear the viewer.</summary>
        public static Toward HearsYou(PresenceRole observer, bool observerSeesAudience, int heardLevel)
        {
            if (observer == PresenceRole.Tragedian)
                return heardLevel <= 3 || heardLevel == 5 || observerSeesAudience ? Toward.Yes : Toward.No;
            return heardLevel <= 3 ? (Toward)(heardLevel - 1) : Toward.Yes;
        }

        /// <summary>
        /// The same two answers from the rule itself, with the observer as the
        /// viewer and the wearer of the beacon as the one seen: for the checks.
        /// </summary>
        public static Toward Truly(Func<Viewer, bool> rule, PresenceRole observer, bool observerSeesAudience)
        {
            var tragedian = observer == PresenceRole.Tragedian;
            bool As(bool chosen) => rule(new Viewer(false, tragedian, chosen, !tragedian, observerSeesAudience));
            var plain = As(false);
            var chosenToo = As(true);
            return plain ? Toward.Yes : chosenToo ? Toward.IfChosen : Toward.No;
        }
    }
}
