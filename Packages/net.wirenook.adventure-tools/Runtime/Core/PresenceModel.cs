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
        /// Nobody in the room: only the people behind the scenes, everyone
        /// who carries the backstage circle, and they are never left out of
        /// anything.
        /// </summary>
        Backstage = 2,

        /// <summary>The people behind the scenes, and whoever the wearer has pointed at and marked.</summary>
        Chosen = 3,
    }

    /// <summary>What one viewer's client knows about itself, which is all a decision can rest on.</summary>
    public readonly struct Viewer
    {
        /// <summary>The wearer's own client.</summary>
        public bool Wearer { get; }

        /// <summary>Carries the backstage circle too.</summary>
        public bool Backstage { get; }

        /// <summary>Has been pointed at and marked.</summary>
        public bool Chosen { get; }

        public Viewer(bool wearer, bool backstage, bool chosen)
        {
            Wearer = wearer;
            Backstage = backstage;
            Chosen = chosen;
        }

        public static Viewer Self => new Viewer(true, false, false);
        public static Viewer Member => new Viewer(false, true, false);
        public static Viewer Marked => new Viewer(false, false, true);
        public static Viewer Stranger => new Viewer(false, false, false);

        public override string ToString() =>
            Wearer ? "the wearer" : Backstage ? (Chosen ? "a chosen member" : "a member") : Chosen ? "a chosen person" : "a stranger";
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
    /// The wearer always sees and hears themself. The people behind the
    /// scenes always see and hear each other. Everyone else depends on the
    /// two settings.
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

        /// <summary>Synced bool: and, when not, shown to the chosen as well as backstage.</summary>
        public const string ShownChosen = "Presence/ShownChosen";

        /// <summary>Synced bool: not heard by everyone.</summary>
        public const string HeardFew = "Presence/HeardFew";

        /// <summary>Synced bool: and, when not, heard by the chosen as well as backstage.</summary>
        public const string HeardChosen = "Presence/HeardChosen";

        /// <summary>The cue being pressed in the menu, from 1; 0 when none is. The menu's, never synced.</summary>
        public const string Signal = "Presence/Signal";

        /// <summary>Two synced bools that together number the cue being sent, from 1; both false when none is.</summary>
        public const string CueLow = "Presence/CueLow";

        /// <summary>The second of them.</summary>
        public const string CueHigh = "Presence/CueHigh";

        /// <summary>Seconds a cue stays up once it is sent.</summary>
        public const float CueSeconds = 2.5f;

        /// <summary>The circle that directors and tragedians carry.</summary>
        public const string BackstageCircle = "Backstage";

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

        /// <summary>The five ways of being present that are one press each, in menu order.</summary>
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

        /// <summary>Whether a setting reaches a viewer.</summary>
        public static bool Reaches(Reach reach, Viewer viewer)
        {
            if (viewer.Wearer || viewer.Backstage) return true;
            switch (reach)
            {
                case Reach.Everyone: return true;
                case Reach.Backstage: return false;
                case Reach.Chosen: return viewer.Chosen;
                default: throw new ArgumentOutOfRangeException(nameof(reach));
            }
        }

        /// <summary>The viewer's client draws the wearer, in one way or the other.</summary>
        public static bool Drawn(Reach shown, Viewer viewer) => Reaches(shown, viewer);

        /// <summary>
        /// The viewer's client draws the wearer as a spectre: the wearer is
        /// not shown to everyone, and this viewer sees them only because
        /// they are the wearer or behind the scenes. Someone chosen who is
        /// not behind the scenes sees the wearer as they are; that is what
        /// being chosen is for.
        /// </summary>
        public static bool Spectral(Reach shown, Viewer viewer) => Few(shown) && (viewer.Wearer || viewer.Backstage);

        /// <summary>The viewer hears the wearer.</summary>
        public static bool Audible(Reach heard, Viewer viewer) => Reaches(heard, viewer);

        /// <summary>
        /// What "shown to" comes to while the wearer has the avatar's
        /// invisible switch on: nobody in the room. The people behind the
        /// scenes still see them, as they always do.
        /// </summary>
        public static Reach Effective(Reach shown, bool unseen) => unseen ? Reach.Backstage : shown;

        /// <summary>Drawn, the invisible switch counted.</summary>
        public static bool Drawn(Reach shown, bool unseen, Viewer viewer) => Drawn(Effective(shown, unseen), viewer);

        /// <summary>A spectre, the invisible switch counted: the wearer who has gone invisible sees themself as one, which is how they know.</summary>
        public static bool Spectral(Reach shown, bool unseen, Viewer viewer) => Spectral(Effective(shown, unseen), viewer);

        /// <summary>
        /// The viewer's client draws the wearer as an apparition: as they
        /// are, with the spectre's light climbing over them. It is what
        /// someone who has been chosen sees while the wearer is shown to
        /// the chosen, or heard by the chosen: the sign that what they see
        /// or hear now, others in the room do not.
        /// </summary>
        public static bool Apparent(Reach shown, Reach heard, bool unseen, Viewer viewer) =>
            !unseen && !viewer.Wearer && !viewer.Backstage && viewer.Chosen &&
            (shown == Reach.Chosen || heard == Reach.Chosen) && Drawn(shown, viewer);

        /// <summary>The preset a pair of settings is, from 1 in menu order; 0 when it is none of them.</summary>
        public static int PresetFor(Reach shown, Reach heard)
        {
            for (var index = 0; index < Presets.Count; index++)
                if (Presets[index].Shown == shown && Presets[index].Heard == heard)
                    return index + 1;
            return 0;
        }
    }
}
