using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEngine;
using Wirenook.Assets.Editor;
using Wirenook.SelectiveAnimation.Core;
using Wirenook.SelectiveAnimation.Editor;
using Wirenook.WorldSync.Editor;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>How a stage is built.</summary>
    public sealed class StageOptions
    {
        /// <summary>Prefix for the stage's parameters, unique on an avatar.</summary>
        public string Prefix = "GM/Stage";

        /// <summary>Metres from the world origin a thing can be set down at, on each axis.</summary>
        public float Range = 512f;

        /// <summary>Where a thing goes when the hand points at nothing, from the avatar's feet.</summary>
        public Vector3 InFront = new Vector3(0f, 0f, 1f);

        /// <summary>Metres the button floats above the wrist of the pointing hand, wherever that hand goes.</summary>
        public float ButtonAbove = 0.12f;
    }

    /// <summary>One thing a stage can set down.</summary>
    public sealed class StageThing
    {
        /// <summary>The thing as the placer underneath has it.</summary>
        public PlacerThing Placer { get; internal set; }

        public string Name => Placer.Name;

        /// <summary>Its slot on the bus, from 1.</summary>
        public int Slot => Placer.Slot;

        /// <summary>Set down at the wearer's feet at one press, with no aiming.</summary>
        public bool AtFeet => Placer.AtFeet;

        /// <summary>An object every client moves to where the thing stands, turned the way it faces.</summary>
        public Transform Pose => Placer.Pose;

        /// <summary>Synced bool: the thing is on show.</summary>
        public string On => Placer.On;

        /// <summary>
        /// The thing's value, 0 to 1: a float that every client has under
        /// this name, the wearer's from their menu and everyone else's
        /// from the bus (<see cref="AnchorBus.Value"/>). A size on a dial
        /// is the usual use. It costs no synced bits of its own.
        /// </summary>
        public string Value => Placer.Value;

        /// <summary>
        /// Which way the thing faces, -1 to 1 for half a turn either way
        /// about the vertical: a float every client has under this name
        /// (<see cref="AnchorBus.Heading"/>). <see cref="Pose"/> is already
        /// turned by it; this is for whatever else has to know, a shader
        /// say.
        /// </summary>
        public string Heading => Placer.Heading;

        /// <summary>Part of a course that is laid out before it is shown.</summary>
        public bool Rehearsed { get; internal set; }

        /// <summary>On each client: it knows where the thing stands.</summary>
        public string Placed => Placer.Placed;

        /// <summary>Whoever the thing stands for: it is on show, and their client knows where.</summary>
        public Audience Standing { get; internal set; }

        /// <summary>
        /// Whoever the thing is real for: it stands, and (for one that is
        /// rehearsed) the course is live. What a thing does to people, its
        /// contacts above all, belongs to this audience and no wider one.
        /// </summary>
        public Audience Real { get; internal set; }

        /// <summary>
        /// The people backstage, the wearer among them, while a rehearsed
        /// thing stands and the course is not live yet: they are to see it
        /// as a spectre. Nobody, for a thing that is not rehearsed.
        /// </summary>
        public Audience Rehearsal { get; internal set; }

        /// <summary>
        /// The wearer alone, while they are putting the thing down: it rides
        /// their aim until it stands, drawn as a hologram where it is drawn
        /// with the avatar's toon shader (<see cref="Stage.Reach"/>).
        /// </summary>
        public Audience Mine { get; internal set; }

        /// <summary>The wearer alone, while the thing rides their aim.</summary>
        public Audience Carried { get; internal set; }

        /// <summary>Everyone who is to see the thing, before a tool narrows it further.</summary>
        public Audience Shown => Real.Or(Rehearsal).Or(Mine);
    }

    /// <summary>
    /// The game master's stage: a <see cref="Placer"/> (in
    /// net.wirenook.world-sync, which has the whole of how a thing is aimed,
    /// pressed down and put on show) aimed with the game master's
    /// <see cref="Pointer"/>, and told who sees what in
    /// <see cref="Audience"/>s, so that it plays with presence.
    ///
    /// What the stage adds is the course. A thing can be marked as
    /// rehearsed: set down, it stands for the people backstage alone (who
    /// are to draw it as a spectre, <see cref="StageThing.Rehearsal"/>)
    /// until the wearer raises one synced bit, <see cref="Live"/>, and the
    /// whole course is there for everyone at once.
    ///
    /// One stage serves a wearer in VR and one at a desk, told apart by
    /// VRChat's own VRMode. In VR the pointing hand aims, the button over
    /// its wrist sets the thing down and the turn of that wrist turns it.
    /// At a desk the head aims (<see cref="Pointer"/>), there is no button
    /// and no hand is read: "Set down" in the menu places the thing, it
    /// faces the wearer, and "Turn it" beside that turns it
    /// (<see cref="PlacerOptions.DeskByMenu"/>). Both entries work in VR
    /// too, the dial on top of the wrist.
    ///
    /// Nothing here draws anything but the mark the wearer aims with and
    /// the button. A tool holds its own bones on a thing
    /// (<see cref="Hold"/>) and shows them to <see cref="StageThing.Shown"/>.
    /// </summary>
    public sealed class Stage
    {
        public StageOptions Options { get; }
        public Pointer Pointer { get; }

        /// <summary>What the stage is built on.</summary>
        public Placer Placer { get; private set; }

        public AnchorBus Bus => Placer.Bus;
        public IReadOnlyList<StageThing> Things => _things;

        /// <summary>The menu's: the number of the thing being aimed, 0 for none. The wearer's client only.</summary>
        public string Aim => Placer.Aim;

        /// <summary>The menu's: the number of a thing to set down at once. The wearer's client only.</summary>
        public string Now => Placer.Now;

        /// <summary>The menu's: set the thing being aimed down. All there is at a desk; another way to press in VR.</summary>
        public string Set => Placer.Set;

        /// <summary>The menu's: how far the thing being aimed is turned, as a share of a turn: from facing the wearer at a desk, on top of the wrist in VR.</summary>
        public string Dial => Placer.Dial;

        /// <summary>The menu's: take everything away.</summary>
        public string Clear => Placer.Clear;

        /// <summary>On the wearer's client: how far a hand is into the button, 0 to 1.</summary>
        public string Push => Placer.Push;

        /// <summary>The receiver's parameter for the turn of the wrist; VRChat appends the axis readings.</summary>
        public string RollReading => Placer.RollReading;

        /// <summary>On the wearer's client: straight up, as the pointing hand has it, on one of its own axes.</summary>
        public string RollAxis(string axis) => Placer.RollAxis(axis);

        /// <summary>
        /// Synced bool, on a stage with rehearsed things: the course is
        /// live, and what was laid out is there for everyone.
        /// </summary>
        public string Live => Options.Prefix + "/Live";

        /// <summary>Whether any thing on the stage is rehearsed, and so whether <see cref="Live"/> exists.</summary>
        public bool Rehearses => _things.Any(thing => thing.Rehearsed);

        /// <summary>The wearer alone, while they are aiming something. Nobody else is told: it is not synced.</summary>
        public Audience AimingHere => Audience.Wearer.And(Audience.WhenNotEqual(Aim, 0));

        public const float ShowAfterAirSeconds = Placer.ShowAfterAirSeconds;
        public const float DwellSeconds = Placer.DwellSeconds;
        public const float PressedAbove = Placer.PressedAbove;
        public const float ReleasedBelow = Placer.ReleasedBelow;
        public const float ButtonReach = Placer.ButtonReach;
        public const float RollArm = Placer.RollArm;
        public const int RollGain = Placer.RollGain;
        public const int RollSamples = Placer.RollSamples;
        public const float RollRing = Placer.RollRing;
        public const float AtRest = Placer.AtRest;

        private readonly GameObject _root;
        private readonly List<StageThing> _things = new List<StageThing>();

        private Stage(GameObject root, Pointer pointer, StageOptions options)
        {
            _root = root;
            Pointer = pointer;
            Options = options;
        }

        /// <summary>Call once before editing a prefab that carries a stage.</summary>
        public static void Prepare() => Placer.Prepare();

        /// <param name="things">What can be set down, in the order of their slots.</param>
        public static Stage Configure(GameObject root, Pointer pointer, StageOptions options, params PlannedThing[] things)
        {
            if (things.Length == 0) throw new ArgumentException("A stage with nothing to set down.", nameof(things));
            var stage = new Stage(root, pointer, options ?? new StageOptions());
            stage.Build(things);
            return stage;
        }

        public StageThing this[string name] =>
            _things.FirstOrDefault(thing => thing.Name == name) ?? throw new KeyNotFoundException("The stage has nothing called \"" + name + "\".");

        private void Build(PlannedThing[] things)
        {
            Placer = Placer.Configure(_root, Pointer, new PlacerOptions
            {
                Prefix = Options.Prefix,
                Holder = "Stage",
                Layers = "Stage",
                Range = Options.Range,
                InFront = Options.InFront,
                Hands = true,
                Dial = true,
                MenuSet = true,
                DeskByMenu = true,
                ButtonAbove = Options.ButtonAbove,
                SoundPath = GameMaster.SoundPath,
            }, things.Select(thing => new PlacerPlan(thing.name, thing.atFeet, thing.value)).ToArray());

            for (var index = 0; index < things.Length; index++)
            {
                var placer = Placer.Things[index];
                var slot = placer.Slot;
                var carried = Audience.Wearer.And(Audience.WhenEqual(Aim, slot));
                var standing = Audience.WhenTrue(placer.On).And(Audience.WhenTrue(placer.Placed));
                var rehearsed = things[index].rehearsed;
                _things.Add(new StageThing
                {
                    Placer = placer,
                    Rehearsed = rehearsed,
                    Standing = standing,
                    Real = rehearsed ? standing.And(Audience.WhenTrue(Live)) : standing,
                    Rehearsal = rehearsed ? standing.And(Audience.WhenFalse(Live)).And(GameMaster.Backstage) : Audience.Nobody,
                    Carried = carried,
                    Mine = carried.Or(Audience.Wearer.And(Audience.WhenEqual(Placer.Arming, slot))),
                });
            }
        }

        /// <summary>
        /// Holds a bone on a thing: where the thing stands, turned the way
        /// it faces, and on the wearer's aim while they are putting it
        /// down. The bone is made under the stage's holder if it is not
        /// there.
        /// </summary>
        public Transform Hold(string boneName, StageThing thing) => Placer.Hold(boneName, thing.Placer);

        /// <summary>
        /// The bone a mesh that is drawn through the stage gives its
        /// renderer as its root, with <see cref="Bounds"/> as its bounds.
        /// </summary>
        public Transform Extent => Placer.Extent;

        /// <summary>Bounds that reach everywhere the stage can set a thing down, about <see cref="Extent"/>.</summary>
        public Bounds Bounds => Placer.Bounds;

        /// <summary>
        /// Gives a renderer the stage's root and bounds, so that it is drawn
        /// wherever its bones have gone, and makes the thing being put down
        /// a hologram on it (<see cref="Placer.Reach"/>).
        /// </summary>
        public void Reach(SkinnedMeshRenderer renderer) => Placer.Reach(renderer);

        /// <summary>
        /// Every clip that shows something of the stage's calls this: it
        /// keeps the bounds whole for as long as the clip plays. While no
        /// such clip plays, the bounds are a point and nothing is drawn or
        /// skinned.
        /// </summary>
        public void KeepDrawn(ClipBuilder clip) => Placer.KeepDrawn(clip);

        /// <summary>Adds the mark the wearer aims with, and the button, to a mesh.</summary>
        public void AddShapes(ShapeMesh mesh, string swatch = "glow-cyan", string pale = "white") => Placer.AddShapes(mesh, swatch, pale);

        /// <summary>
        /// Adds a layer that pops some bones in for an audience, with the
        /// stage's bounds kept whole while it does.
        /// </summary>
        /// <param name="extras">Further curves, as <see cref="PopToggle.Layer(ControllerBuilder,string,string,Action{TransitionBuilder},Action{TransitionBuilder},Action{ClipBuilder,string})"/> takes them.</param>
        public PopToggle.States Show(ControllerBuilder fx, string name, IReadOnlyList<string> paths, Audience audience,
            Action<ClipBuilder, string> extras = null)
        {
            fx.Declare(audience);
            return PopToggle.Layer(fx, name, paths[0], on => on.For(audience), off => off.For(audience.Not()), (clip, phase) =>
            {
                // The first bone's curve is the layer's own; the rest follow it.
                var seconds = phase == "appear" ? PopToggle.AppearSeconds : phase == "disappear" ? PopToggle.DisappearSeconds : 1f / 60f;
                var scale = phase == "appear" ? PopToggle.Overshoot(0f, 1f, seconds)
                    : phase == "disappear" ? PopToggle.Overshoot(1f, 0f, seconds)
                    : AnimationCurve.Constant(0f, seconds, phase == "on" ? 1f : 0f);
                foreach (var path in paths.Skip(1)) PopToggle.Scale(clip, path, scale);
                if (phase != "off") KeepDrawn(clip);
                extras?.Invoke(clip, phase);
            });
        }

        /// <summary>
        /// Adds the placer's layers. Call it after every <see cref="Hold"/>
        /// and <see cref="Reach"/>, and before the tools add theirs: the
        /// first layer here is the one that rests the bounds at a point.
        /// </summary>
        public void AddLayers(ControllerBuilder fx)
        {
            if (Rehearses) fx.Bool(Live).Declare(GameMaster.Backstage);
            Placer.AddLayers(fx, Rehearses ? new[] { Live } : new string[0]);
        }

        /// <summary>
        /// The turn a reading of the wrist gives, in degrees clockwise from
        /// above: nought with the back of the hand up, half a turn with
        /// the thumb up (whichever hand), and the thing turning the way the
        /// wrist does.
        /// </summary>
        public static float TurnFor(float x, float y) => Placer.TurnFor(x, y);

        /// <summary>
        /// The stage's expression parameters, the placer's included, and one
        /// synced bit more for a course that can go live.
        /// </summary>
        public IEnumerable<ParameterConfig> Parameters()
        {
            foreach (var parameter in Placer.Parameters()) yield return parameter;
            if (Rehearses) yield return FeaturePrefab.SyncedBool(Live);
        }

        /// <summary>Synced bits the stage costs with this many things on it.</summary>
        public int SyncedBits => Placer.SyncedBits + (Rehearses ? 1 : 0);

        /// <summary>A menu switch that starts and stops aiming a thing.</summary>
        public void MenuAim(GameObject holder, StageThing thing, string label, string icon = "aim") => Placer.MenuAim(holder, thing.Placer, label, icon);

        /// <summary>A menu button that sets a thing down at once: at the wearer's feet for one marked so, otherwise wherever the pointer's dot is.</summary>
        public void MenuNow(GameObject holder, StageThing thing, string label, string icon = "drop") => Placer.MenuNow(holder, thing.Placer, label, icon);

        /// <summary>A menu switch for whether a thing is on show: off takes it away, on brings it back where it last stood.</summary>
        public void MenuShown(GameObject holder, StageThing thing, string label, string icon = "seen") => Placer.MenuShown(holder, thing.Placer, label, icon);

        /// <summary>
        /// The menu button that sets down whatever is being aimed, and
        /// after it the dial that turns it: what a wearer at a desk has in
        /// place of the button over the wrist and the turn of the hand, on
        /// the page they aim from. They go last on that page, so call this
        /// after the page's other entries: a wearer in VR finds what was
        /// there where it was.
        /// </summary>
        /// <param name="dial">False for a page whose things are round, where a turn shows nothing: the button alone.</param>
        public void MenuSet(GameObject holder, string label = "Set down", string icon = "drop", bool dial = true)
        {
            holder.transform.SetAsLastSibling();
            Placer.MenuSet(holder, label, icon, dial);
        }

        /// <summary>A dial in the menu for a thing's value. It is the wearer's own; the bus tells everyone else.</summary>
        public void MenuValue(GameObject holder, StageThing thing, string label, string icon) => Placer.MenuValue(holder, thing.Placer, label, icon);

        /// <summary>The menu switch that makes a rehearsed course live, and takes it back behind the scenes.</summary>
        public void MenuLive(GameObject holder, string label = "Live", string icon = "course-live")
        {
            if (!Rehearses) throw new InvalidOperationException("The stage has nothing that is rehearsed, so nothing to make live.");
            FeaturePrefab.MenuToggle(holder, label, icon, Live);
        }

        /// <summary>The menu button that takes everything away.</summary>
        public void MenuClear(GameObject holder, string label = "Clear all", string icon = "clear-all") => Placer.MenuClear(holder, label, icon);

        /// <summary>The dial for how bright everything set down is, where the world has no light volumes (<see cref="Placer.Light"/>).</summary>
        public void MenuLight(GameObject holder, string label = "Light") => Placer.MenuLight(holder, label);
    }
}
