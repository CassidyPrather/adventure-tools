using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDKBase;
using Wirenook.Assets;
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

        /// <summary>
        /// Built for someone at a desk: a thing is set down from the menu
        /// and turned by a dial there, and there is no button to press,
        /// because there are no hands to press it with. The pointer such a
        /// stage aims with should point from the head
        /// (<see cref="PointerOptions.FromHead"/>).
        /// </summary>
        public bool Desktop;

        /// <summary>Metres the button floats above the wrist of the pointing hand, wherever that hand goes.</summary>
        public float ButtonAbove = 0.12f;
    }

    /// <summary>One thing a stage can set down.</summary>
    public sealed class StageThing
    {
        public string Name { get; internal set; }

        /// <summary>Its slot on the bus, from 1.</summary>
        public int Slot { get; internal set; }

        /// <summary>Set down at the wearer's feet at one press, with no aiming.</summary>
        public bool AtFeet { get; internal set; }

        /// <summary>An object every client moves to where the thing stands, turned the way it faces.</summary>
        public Transform Pose { get; internal set; }

        /// <summary>Synced bool: the thing is on show.</summary>
        public string On { get; internal set; }

        /// <summary>
        /// The thing's value, 0 to 1: a float that every client has under
        /// this name, the wearer's from their menu and everyone else's
        /// from the bus (<see cref="AnchorBus.Value"/>). A size on a dial
        /// is the usual use. It costs no synced bits of its own.
        /// </summary>
        public string Value { get; internal set; }

        /// <summary>
        /// Which way the thing faces, -1 to 1 for half a turn either way
        /// about the vertical: a float every client has under this name
        /// (<see cref="AnchorBus.Heading"/>). <see cref="Pose"/> is already
        /// turned by it; this is for whatever else has to know, a shader
        /// say.
        /// </summary>
        public string Heading { get; internal set; }

        /// <summary>Part of a course that is laid out before it is shown.</summary>
        public bool Rehearsed { get; internal set; }

        /// <summary>On each client: it knows where the thing stands.</summary>
        public string Placed { get; internal set; }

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

        /// <summary>The wearer alone, while they are putting the thing down: it rides their aim until it stands.</summary>
        public Audience Mine { get; internal set; }

        /// <summary>The wearer alone, while the thing rides their aim.</summary>
        public Audience Carried { get; internal set; }

        /// <summary>Everyone who is to see the thing, before a tool narrows it further.</summary>
        public Audience Shown => Real.Or(Rehearsal).Or(Mine);
    }

    /// <summary>
    /// Setting things down in the world: the part every tool that leaves
    /// something standing shares. Any number of things stand on one
    /// <see cref="AnchorBus"/>, so all of them together sync what one
    /// position and one heading cost, and a late arrival has the lot
    /// within one round of the bus.
    ///
    /// A thing is put down with two hands, in four steps, all on the
    /// wearer's client:
    ///
    ///   aim      the menu names the thing; the wearer alone sees it,
    ///            riding the spot their <see cref="Pointer"/> points at (or
    ///            a step in front, when it points at nothing). Turning the
    ///            pointing hand over turns the thing: thumb up it faces the
    ///            wearer, and a quarter turn of the wrist either way is
    ///            half a turn of the thing
    ///   press    a red button floats over the wrist of the pointing hand,
    ///            following it about but not turning with it, drawn for the
    ///            wearer alone. Pushing the other hand into it sets the
    ///            thing down: it goes off
    ///            show for everyone and the bus measures the spot and the
    ///            heading
    ///   air      the bus reads the new spot out ahead of its round
    ///   show     only then is the thing switched on for everyone
    ///
    /// So nobody is ever shown a thing where it used to stand: about two
    /// seconds pass between the press and everyone seeing it. A thing
    /// marked "at feet" skips the aiming and is set down where the wearer
    /// stands, facing the way they face.
    ///
    /// No gesture is read for any of it. The button wants a deliberate
    /// push: a hand has to have been clear of it since the aiming began,
    /// and then come nearly to its middle. It clicks, and turns white
    /// until the thing is stored.
    ///
    /// A stage built for a desk (<see cref="StageOptions.Desktop"/>) has
    /// no button and no reading of a wrist: "Set down" in the menu places
    /// the thing and a dial beside it turns it.
    ///
    /// Each thing has one synced bit of its own, "on show", which the menu
    /// can also switch: off takes the thing away, and on brings it back
    /// where it last stood.
    ///
    /// Each thing also has a value, a float every client reads under one
    /// name (<see cref="StageThing.Value"/>), which rides the bus with the
    /// thing's place: the sizes of all the zones together sync eight bits.
    /// Its heading rides the bus the same way, for eight more.
    ///
    /// A thing can be marked as rehearsed. Such things make up a course:
    /// set down, they stand for the people backstage alone (who are to
    /// draw them as spectres, <see cref="StageThing.Rehearsal"/>) until the
    /// wearer raises one synced bit, <see cref="Live"/>, and the whole
    /// course is there for everyone at once.
    ///
    /// Nothing here draws anything but the mark the wearer aims with and
    /// the button. A tool holds its own bones on a thing
    /// (<see cref="Hold"/>) and shows them to <see cref="StageThing.Shown"/>.
    /// </summary>
    public sealed class Stage
    {
        public StageOptions Options { get; }
        public Pointer Pointer { get; }
        public AnchorBus Bus { get; private set; }
        public IReadOnlyList<StageThing> Things => _things;

        /// <summary>The menu's: the number of the thing being aimed, 0 for none. The wearer's client only.</summary>
        public string Aim => Options.Prefix + "/Aim";

        /// <summary>The menu's: the number of a thing to set down at once. The wearer's client only.</summary>
        public string Now => Options.Prefix + "/Now";

        /// <summary>The menu's, on a stage built for a desk: set the thing being aimed down.</summary>
        public string Set => Options.Prefix + "/Set";

        /// <summary>The menu's, on a stage built for a desk: which way the thing being aimed faces, as a share of a turn.</summary>
        public string Dial => Options.Prefix + "/Dial";

        /// <summary>The menu's: take everything away.</summary>
        public string Clear => Options.Prefix + "/Clear";

        /// <summary>On the wearer's client: how far a hand is into the button, 0 to 1.</summary>
        public string Push => Options.Prefix + "/Push";

        /// <summary>The receiver's parameter for the turn of the wrist; VRChat appends the axis readings.</summary>
        public string RollReading => Options.Prefix + "/Roll";

        /// <summary>On the wearer's client: straight up, as the pointing hand has it, on one of its own axes.</summary>
        public string RollAxis(string axis) => RollReading + "_SenderLocalPosition" + axis;

        /// <summary>
        /// Synced bool, on a stage with rehearsed things: the course is
        /// live, and what was laid out is there for everyone.
        /// </summary>
        public string Live => Options.Prefix + "/Live";

        /// <summary>Whether any thing on the stage is rehearsed, and so whether <see cref="Live"/> exists.</summary>
        public bool Rehearses => _things.Any(thing => thing.Rehearsed);

        /// <summary>The wearer alone, while they are aiming something. Nobody else is told: it is not synced.</summary>
        public Audience AimingHere => Audience.Wearer.And(Audience.WhenNotEqual(Aim, 0));

        private string Place => Options.Prefix + "/Place";
        private string Arming => Options.Prefix + "/Arming";
        private string Stored => Options.Prefix + "/Stored";
        private string Air => Options.Prefix + "/Air";

        /// <summary>Seconds the slot's number stays up before the wearer's client puts the thing on show.</summary>
        public const float ShowAfterAirSeconds = 0.4f;

        /// <summary>Seconds after the aiming begins before the button can be pressed at all.</summary>
        public const float DwellSeconds = 0.3f;

        /// <summary>How far into the button a hand has to come to press it, and how far out again before it counts as let go.</summary>
        public const float PressedAbove = 0.6f;
        public const float ReleasedBelow = 0.2f;

        /// <summary>Metres across the ball round the button that feels for a hand.</summary>
        public const float ButtonReach = 0.07f;

        /// <summary>Metres above the pointing hand the point is that the turn of the wrist is read from.</summary>
        public const float RollArm = 0.5f;

        /// <summary>How many times the thing turns for one turn of the wrist.</summary>
        public const int RollGain = 2;

        /// <summary>
        /// The size the bounds are held at while nothing is shown, as a
        /// share of their whole. Small enough to be a speck at the world's
        /// origin, and not nought: a mesh is skinned in the space of the
        /// object its bounds are measured from, and nothing can be measured
        /// from an object of no size at all.
        /// </summary>
        public const float AtRest = 0.0001f;

        private readonly GameObject _root;
        private readonly List<StageThing> _things = new List<StageThing>();
        private readonly List<(Transform bone, StageThing thing)> _held = new List<(Transform, StageThing)>();
        private Transform _carry;
        private Transform _extent;
        private Transform _mark;
        private Transform _turn;
        private Transform _button;
        private Transform _buttonFace;
        private Transform _cap;
        private Transform _capLit;

        private bool LeftHanded => Pointer.Options.Hand == HumanBodyBones.LeftHand;

        private Stage(GameObject root, Pointer pointer, StageOptions options)
        {
            _root = root;
            Pointer = pointer;
            Options = options;
        }

        /// <summary>Call once before editing a prefab that carries a stage.</summary>
        public static void Prepare() => SyncedAnchor.Prepare();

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
            var holder = FeaturePrefab.Child(_root, "Stage");
            var inFront = FeaturePrefab.Child(holder, "In Front");
            inFront.transform.localPosition = Options.InFront;
            var feet = FeaturePrefab.Child(holder, "Feet");
            feet.transform.localPosition = Vector3.zero;

            // On the pointer's dot while it has met something, a step in
            // front while it has not; and turned the way the thing will face.
            var carry = FeaturePrefab.Child(holder, "Carry");
            _carry = carry.transform;
            // One built before headings followed the spot and the avatar's facing together.
            var whole = carry.GetComponent<VRCParentConstraint>();
            if (whole != null) UnityEngine.Object.DestroyImmediate(whole);
            var follow = Constrain<VRCPositionConstraint>(carry);
            follow.AddSource(new VRCConstraintSource { SourceTransform = Pointer.Dot, Weight = 0f });
            follow.AddSource(new VRCConstraintSource { SourceTransform = inFront.transform, Weight = 1f });

            Bus = AnchorBus.Configure(_root, Options.Prefix + "/Bus", things.Length, new[] { _carry, feet.transform }, Options.Range,
                things.Select(thing => thing.value).ToArray(), headings: true);
            var world = Bus.Pose(1).parent.parent;

            // What the stage draws is drawn wherever its bones are, which
            // can be anywhere in the world, so the bounds of its meshes are
            // the bus's whole range, measured from the world's origin. The
            // object they are measured from rests at next to no size, which
            // makes them a speck until there is something to show (KeepDrawn).
            _extent = FeaturePrefab.Child(world.gameObject, "Extent").transform;
            _extent.localScale = Vector3.one * AtRest;

            // Which way a thing being aimed faces: the way the wearer does,
            // and then turned by the wrist (or, at a desk, by a dial). Kept
            // in the world's frame, so that it is a turn about the vertical
            // and nothing else.
            var facing = FeaturePrefab.Child(holder, "Facing");
            facing.transform.localPosition = Vector3.zero;
            facing.transform.localRotation = Quaternion.identity;
            var turnBase = FeaturePrefab.Child(world.gameObject, "Turn Base");
            Constrain<VRCRotationConstraint>(turnBase).AddSource(new VRCConstraintSource { SourceTransform = facing.transform, Weight = 1f });
            _turn = GameMasterBuild.Bone(turnBase, "Turn", Vector3.zero);
            Constrain<VRCRotationConstraint>(carry).AddSource(new VRCConstraintSource { SourceTransform = _turn, Weight = 1f });

            _mark = GameMasterBuild.Bone(holder, "Mark", Vector3.zero);
            var ride = Constrain<VRCParentConstraint>(_mark.gameObject);
            ride.AddSource(new VRCConstraintSource { SourceTransform = Bus.Cursor, Weight = 1f });

            Hands(holder, world.gameObject);

            for (var index = 0; index < things.Length; index++)
            {
                var slot = index + 1;
                var on = Options.Prefix + "/" + things[index].name.Replace(" ", "");
                var placed = Bus.Placed(slot);
                var carried = Audience.Wearer.And(Audience.WhenEqual(Aim, slot));
                var standing = Audience.WhenTrue(on).And(Audience.WhenTrue(placed));
                var rehearsed = things[index].rehearsed;
                _things.Add(new StageThing
                {
                    Name = things[index].name,
                    Slot = slot,
                    AtFeet = things[index].atFeet,
                    Pose = Bus.Pose(slot),
                    On = on,
                    Value = Bus.Value(slot),
                    Heading = Bus.Heading(slot),
                    Rehearsed = rehearsed,
                    Placed = placed,
                    Standing = standing,
                    Real = rehearsed ? standing.And(Audience.WhenTrue(Live)) : standing,
                    Rehearsal = rehearsed ? standing.And(Audience.WhenFalse(Live)).And(GameMaster.Backstage) : Audience.Nobody,
                    Carried = carried,
                    Mine = carried.Or(Audience.Wearer.And(Audience.WhenEqual(Arming, slot))),
                });
            }

            // A stage built when a fist was the click said so to everyone, and took the hand's pose.
            var claim = holder.GetComponent<WirenookHandClaim>();
            if (claim != null) UnityEngine.Object.DestroyImmediate(claim);
        }

        /// <summary>
        /// What two hands need: a reading of how the pointing hand is
        /// turned over, and the button for the other. A stage built for a
        /// desk has neither, and loses them if it had them.
        /// </summary>
        private void Hands(GameObject holder, GameObject world)
        {
            var frame = world.transform.Find("Hand Frame");
            var feel = Pointer.Ray.Find("Roll Receiver");
            var button = holder.transform.Find("Button");
            if (Options.Desktop)
            {
                foreach (var gone in new[] { frame, feel, button })
                    if (gone != null) UnityEngine.Object.DestroyImmediate(gone.gameObject);
                return;
            }

            // The turn of the wrist. A point straight above the hand, in
            // the world, read by a receiver that turns with the hand: what
            // it reads is "up" as the hand has it, and how that lies across
            // the hand is how far the hand is turned over.
            var above = FeaturePrefab.Child(FeaturePrefab.Child(world, "Hand Frame"), "Above");
            Constrain<VRCPositionConstraint>(above.transform.parent.gameObject)
                .AddSource(new VRCConstraintSource { SourceTransform = Pointer.Ray, Weight = 1f });
            above.transform.localPosition = new Vector3(0f, RollArm, 0f);
            var sender = FeaturePrefab.Ensure<VRCContactSender>(above);
            sender.shapeType = ContactBase.ShapeType.Sphere;
            sender.radius = 0.1f;
            sender.localOnly = true;
            sender.collisionTags = new List<string> { Tag("roll") };

            var receiver = FeaturePrefab.Ensure<VRCContactReceiver>(FeaturePrefab.Child(Pointer.Ray.gameObject, "Roll Receiver"));
            receiver.shapeType = ContactBase.ShapeType.Sphere;
            // The hand is scaled with the avatar and the point above it is not.
            receiver.radius = 2.5f;
            receiver.localOnly = true;
            receiver.allowSelf = true;
            receiver.allowOthers = false;
            receiver.collisionTags = new List<string> { Tag("roll") };
            receiver.receiverType = ContactReceiver.ReceiverType.Constant;
            receiver.parameter = RollReading;
            receiver.advancedParameters = ContactReceiver.AdvancedParameter.SenderLocalPosition;

            // The button: over the wrist of the pointing hand, where the
            // other hand finds it without looking away from what is being
            // aimed. It follows the wrist about and keeps the avatar's own
            // upright, so turning the hand over to turn the thing leaves it
            // where it is; it leans back toward the wearer.
            _button = GameMasterBuild.Bone(holder, "Button", Vector3.zero);
            _button.localRotation = Quaternion.identity;
            // The pointer's hand object stands on the hand bone, at the wrist.
            var wrist = Pointer.Ray.parent.parent;
            Constrain<VRCPositionConstraint>(_button.gameObject).AddSource(new VRCConstraintSource { SourceTransform = wrist, Weight = 1f });
            _buttonFace = GameMasterBuild.Bone(_button.gameObject, "Face", new Vector3(0f, Options.ButtonAbove, 0f));
            _buttonFace.localRotation = Quaternion.Euler(-35f, 0f, 0f);
            // Shapes of a build that had the button in front of the chest.
            foreach (var stale in new[] { "Cap", "Press" })
            {
                var old = _button.Find(stale);
                if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            }

            _cap = GameMasterBuild.Bone(_buttonFace.gameObject, "Cap", new Vector3(0f, CapRest, 0f));
            _capLit = GameMasterBuild.Bone(_cap.gameObject, "Lit", Vector3.zero);

            var press = FeaturePrefab.Ensure<VRCContactReceiver>(GameMasterBuild.Bone(_buttonFace.gameObject, "Press", new Vector3(0f, 0.05f, 0f)).gameObject);
            press.shapeType = ContactBase.ShapeType.Sphere;
            press.radius = ButtonReach;
            press.localOnly = true;
            press.allowSelf = true;
            press.allowOthers = false;
            // VRChat's own senders on the hand that does not point: it cannot be pressed by the hand that aims.
            press.collisionTags = LeftHanded ? new List<string> { "HandR", "FingerR" } : new List<string> { "HandL", "FingerL" };
            press.receiverType = ContactReceiver.ReceiverType.Proximity;
            press.parameter = Push;
        }

        private const float CapRest = 0.02f;
        private const float CapDown = 0.004f;

        /// <summary>Contacts pair up by tag. They are local-only: only the wearer's client reads the hand.</summary>
        private string Tag(string reading) => "Wirenook/Stage/" + Options.Prefix + "/" + reading;

        private static T Constrain<T>(GameObject target) where T : VRCConstraintBase
        {
            var constraint = FeaturePrefab.Ensure<T>(target);
            constraint.ClearSources();
            constraint.IsActive = true;
            // Unlocked constraints re-measure their offset instead of moving the object.
            constraint.Locked = true;
            constraint.FreezeToWorld = false;
            constraint.RebakeOffsetsWhenUnfrozen = false;
            return constraint;
        }

        /// <summary>
        /// Holds a bone on a thing: where the thing stands, turned the way
        /// it faces, and on the wearer's aim while they are putting it
        /// down. The bone is made under the feature's root if it is not
        /// there.
        /// </summary>
        public Transform Hold(string boneName, StageThing thing)
        {
            var bone = GameMasterBuild.Bone(FeaturePrefab.Child(_root, "Stage"), boneName, Vector3.zero);
            var constraint = Constrain<VRCParentConstraint>(bone.gameObject);
            constraint.AddSource(new VRCConstraintSource { SourceTransform = thing.Pose, Weight = 1f });
            constraint.AddSource(new VRCConstraintSource { SourceTransform = Bus.Cursor, Weight = 0f });
            _held.Add((bone, thing));
            return bone;
        }

        /// <summary>
        /// The bone a mesh that is drawn through the stage gives its
        /// renderer as its root, with <see cref="Bounds"/> as its bounds.
        /// </summary>
        public Transform Extent => _extent;

        /// <summary>Bounds that reach everywhere the stage can set a thing down, about <see cref="Extent"/>.</summary>
        public Bounds Bounds => new Bounds(Vector3.zero, Vector3.one * (2f * Bus.Grid.Range));

        /// <summary>Gives a renderer the stage's root and bounds, so that it is drawn wherever its bones have gone.</summary>
        public void Reach(SkinnedMeshRenderer renderer)
        {
            renderer.rootBone = _extent;
            renderer.localBounds = Bounds;
            renderer.updateWhenOffscreen = false;
        }

        /// <summary>
        /// Every clip that shows something of the stage's calls this: it
        /// keeps the bounds whole for as long as the clip plays. While no
        /// such clip plays, the bounds are a point and nothing is drawn or
        /// skinned.
        /// </summary>
        public void KeepDrawn(ClipBuilder clip)
        {
            PopToggle.Scale(clip, FeaturePrefab.PathTo(_root, _extent), AnimationCurve.Constant(0f, 1f / 60f, 1f));
        }

        /// <summary>Adds the mark the wearer aims with, and the button, to a mesh.</summary>
        public void AddShapes(ShapeMesh mesh, string swatch = "glow-cyan", string pale = "white")
        {
            mesh.On(_mark).Colour(swatch)
                .Ring(0.16f, 0.2f, segments: 16, y: 0.01f)
                // Which way the thing will face.
                .Box(new Vector3(0f, 0.012f, 0.3f), new Vector3(0.03f, 0.012f, 0.2f))
                .Box(new Vector3(0f, 0.012f, 0.42f), new Vector3(0.09f, 0.012f, 0.04f))
                .Colour(pale)
                .Box(new Vector3(0f, 0.25f, 0f), new Vector3(0.012f, 0.5f, 0.012f))
                .Colour(swatch)
                .Ball(new Vector3(0f, 0.5f, 0f), 0.03f, 3, 6);

            if (_button == null) return;
            mesh.On(_buttonFace).Colour("soot").Bend(0f, 0.062f, 0f, CapRest, 0f, 360f, 16);
            mesh.On(_cap).Colour("glow-red").Bend(0f, 0.05f, 0f, 0.03f, 0f, 360f, 16);
            // The same cap a little larger, white: over the red one for as long as a press is being taken.
            mesh.On(_capLit).Colour(pale).Bend(0f, 0.052f, 0f, 0.032f, 0f, 360f, 16);
        }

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
        /// Adds the bus's layers and the stage's own. Call it after every
        /// <see cref="Hold"/>, and before the tools add theirs: the first
        /// layer here is the one that rests the bounds at a point.
        /// </summary>
        public void AddLayers(ControllerBuilder fx)
        {
            fx.Int(Aim).Int(Now).Bool(Set).Bool(Clear).Int(Place).Int(Arming).Bool(Stored).Bool(Air)
                .Bool("IsLocal").Bool(Pointer.Hit).Float(Bus.OnAir).Int(Bus.Pending).Int(Bus.Fresh);
            if (Options.Desktop) fx.Float(Dial);
            else fx.Float(Push).Float(RollAxis("X")).Float(RollAxis("Y"));
            foreach (var thing in _things) fx.Bool(thing.On).Bool(thing.Placed);
            if (Rehearses) fx.Bool(Live).Declare(GameMaster.Backstage);

            var extentPath = FeaturePrefab.PathTo(_root, _extent);
            fx.Layer("Stage Extent").State("None", fx.Clip("stage extent none", clip =>
                PopToggle.Scale(clip, extentPath, AnimationCurve.Constant(0f, 1f / 60f, AtRest))));

            Bus.AddLayers(fx, Place, Clear, Air, _things.Select(thing => thing.AtFeet ? 1 : 0).ToArray());

            var aimingNow = AimingHere;
            fx.Declare(aimingNow);

            // Where a thing is carried: on the spot the pointer has met, or a step in front.
            var carryPath = FeaturePrefab.PathTo(_root, _carry);
            AnimationClip Carried(bool aimed) => fx.Clip(aimed ? "stage carry aimed" : "stage carry in front", clip => clip
                .Constant(carryPath, typeof(VRCPositionConstraint), "Sources.source0.Weight", aimed ? 1f : 0f)
                .Constant(carryPath, typeof(VRCPositionConstraint), "Sources.source1.Weight", aimed ? 0f : 1f));
            aimingNow.And(Audience.WhenTrue(Pointer.Hit)).Layer(fx, "Stage Spot", Carried(true), Carried(false));

            TurnLayer(fx);
            ClickLayer(fx);
            PublishLayer(fx);

            // The bus reads the layout out for as long as anything is on show or on its way there.
            var anything = _things.Aggregate(Audience.WhenNotEqual(Arming, 0), (any, thing) => any.Or(Audience.WhenTrue(thing.On)))
                .And(Audience.Wearer);
            var air = fx.Layer("Stage Air");
            var quiet = air.State("Quiet");
            var airing = air.State("Airing");
            quiet.Behaviour<VRCAvatarParameterDriver>(driver => Drive(driver, Change(Air, 0f)));
            airing.Behaviour<VRCAvatarParameterDriver>(driver => Drive(driver, Change(Air, 1f)));
            quiet.To(airing).For(anything);
            airing.To(quiet).For(anything.Not());

            // Clearing takes everything off show at once; the bus forgets where it stood.
            var clear = fx.Layer("Stage Clear");
            var keeping = clear.State("Keeping");
            var clearing = clear.State("Clearing");
            clearing.Behaviour<VRCAvatarParameterDriver>(driver => Drive(driver,
                _things.Select(thing => Change(thing.On, 0f))
                    .Concat(new[] { Change(Arming, 0f), Change(Stored, 0f), Change(Aim, 0f) })
                    .Concat(Rehearses ? new[] { Change(Live, 0f) } : new VRC_AvatarParameterDriver.Parameter[0]).ToArray()));
            keeping.To(clearing).IfTrue("IsLocal").IfTrue(Clear);
            clearing.To(keeping).IfFalse(Clear);

            // The mark: where the thing will stand and which way it will face, for the wearer alone.
            Show(fx, "Stage Mark", new[] { FeaturePrefab.PathTo(_root, _mark) }, aimingNow);

            if (_button != null) ButtonLayers(fx, aimingNow);

            // Each bone the stage holds: on its slot, or on the wearer's aim while they carry it.
            foreach (var (bone, thing) in _held)
            {
                var path = FeaturePrefab.PathTo(_root, bone);
                AnimationClip Where(bool carried) => fx.Clip("stage " + bone.name + (carried ? " carried" : " standing"), clip => clip
                    .Constant(path, typeof(VRCParentConstraint), "Sources.source0.Weight", carried ? 0f : 1f)
                    .Constant(path, typeof(VRCParentConstraint), "Sources.source1.Weight", carried ? 1f : 0f));
                thing.Carried.Layer(fx, "Stage " + bone.name + " Where", Where(true), Where(false));
            }
        }

        private static void Facing(ClipBuilder clip, string path, float degrees)
        {
            // Half the angle, by hand: a quaternion and its negative are the
            // same turn, and this keeps to one sign all the way round.
            var half = degrees * 0.5f * Mathf.Deg2Rad;
            clip.Constant(path, typeof(Transform), "m_LocalRotation.x", 0f)
                .Constant(path, typeof(Transform), "m_LocalRotation.y", Mathf.Sin(half))
                .Constant(path, typeof(Transform), "m_LocalRotation.z", 0f)
                .Constant(path, typeof(Transform), "m_LocalRotation.w", Mathf.Cos(half));
        }

        /// <summary>How many directions the turn of the wrist is worked out between.</summary>
        public const int RollSamples = 16;

        /// <summary>
        /// How far from the middle the directions of that tree stand. Well
        /// inside what the hand reads while it points anywhere but straight
        /// up or down, so that only the direction counts; as the hand comes
        /// to the vertical the reading shrinks inside it and the turn eases
        /// to none instead of spinning.
        /// </summary>
        public const float RollRing = 0.1f;

        /// <summary>
        /// The turn a reading of the wrist gives, in degrees clockwise from
        /// above: nought with the back of the hand up, half a turn with
        /// the thumb up (whichever hand), and the thing turning the way the
        /// wrist does.
        /// </summary>
        public static float TurnFor(float x, float y) => -RollGain * Mathf.Atan2(x, y) * Mathf.Rad2Deg;

        /// <summary>
        /// Turns the thing being aimed, on the wearer's client. With hands:
        /// from how the pointing hand is turned over, twice over, so that
        /// the wrist's half turn is the thing's whole one. An animator has
        /// no arctangent, but a blend tree laid out by direction has: its
        /// clips stand round a ring, each holding the turn for its
        /// direction, and because the turn is doubled the ring closes on
        /// itself with no seam. At a desk: from a dial.
        ///
        /// Everyone else's copy rests unturned. Nothing of theirs rides it.
        /// </summary>
        private void TurnLayer(ControllerBuilder fx)
        {
            var path = FeaturePrefab.PathTo(_root, _turn);
            var layer = fx.Layer("Stage Turn");
            var resting = layer.State("Resting", fx.Clip("stage turn rest", clip => Facing(clip, path, 0f)));
            StateBuilder turning;
            if (Options.Desktop)
            {
                // Facing the wearer with the dial at rest, and once round over its
                // travel: steps an eighth of a turn apart, counted on and never
                // wrapped, so that the tree between them has no seam.
                var steps = new List<(float, Motion)>();
                for (var step = 0; step <= 8; step++)
                {
                    var degrees = 180f + 45f * step;
                    steps.Add((step / 8f, fx.Clip("stage turn dial " + step, clip => Facing(clip, path, degrees))));
                }

                turning = layer.State("Turning", fx.Tree("stage turn dial", Dial, steps.ToArray()));
            }
            else
            {
                var tree = new BlendTree
                {
                    name = "stage turn", blendType = BlendTreeType.FreeformDirectional2D,
                    blendParameter = RollAxis("X"), blendParameterY = RollAxis("Y"), hideFlags = HideFlags.HideInHierarchy,
                };
                AssetDatabase.AddObjectToAsset(tree, fx.Controller);
                tree.AddChild(fx.Clip("stage turn none", clip => Facing(clip, path, 0f)), Vector2.zero);
                for (var sample = 0; sample < RollSamples; sample++)
                {
                    var radians = 2f * Mathf.PI * sample / RollSamples;
                    var x = Mathf.Sin(radians);
                    var y = Mathf.Cos(radians);
                    // Counted on round the ring and never wrapped: twice round is where the signs meet again.
                    var degrees = -RollGain * 360f * sample / RollSamples;
                    tree.AddChild(fx.Clip("stage turn " + sample, clip => Facing(clip, path, degrees)), new Vector2(x, y) * RollRing);
                }

                turning = layer.State("Turning", tree);
            }

            resting.To(turning).IfTrue("IsLocal").NotEqual(Aim, 0);
            turning.To(resting).Equal(Aim, 0);
        }

        /// <summary>The button: shown to the wearer while they aim, sinking under a hand, and white while a press is being taken.</summary>
        private void ButtonLayers(ControllerBuilder fx, Audience aimingNow)
        {
            Show(fx, "Stage Button", new[] { FeaturePrefab.PathTo(_root, _button) }, aimingNow);

            var capPath = FeaturePrefab.PathTo(_root, _cap);
            fx.Layer("Stage Button Cap").State("Cap", fx.Clip("stage button cap", clip => clip
                .Curve(capPath, typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0f, 1f, 0f))
                .Curve(capPath, typeof(Transform), "m_LocalPosition.y", AnimationCurve.Linear(0f, CapRest, 1f, CapDown))
                .Curve(capPath, typeof(Transform), "m_LocalPosition.z", AnimationCurve.Constant(0f, 1f, 0f)))).MotionTime(Push);

            var litPath = FeaturePrefab.PathTo(_root, _capLit);
            AnimationClip Lit(bool lit) => fx.Clip(lit ? "stage button lit" : "stage button unlit", clip =>
            {
                PopToggle.Scale(clip, litPath, AnimationCurve.Constant(0f, 1f / 60f, lit ? 1f : 0f));
                if (lit) KeepDrawn(clip);
            });
            Audience.Wearer.And(Audience.WhenNotEqual(Arming, 0)).Layer(fx, "Stage Button Lit", Lit(true), Lit(false));
        }

        /// <summary>
        /// The press, on the wearer's client. With hands: a push into the
        /// button while aiming, after the aiming has lasted a moment with
        /// no hand in it. At a desk: "Set down" in the menu. Either way,
        /// "at once" from the menu with no aiming at all. One thing at a
        /// time: nothing is taken up while the last one is still on its
        /// way to being shown.
        /// </summary>
        private void ClickLayer(ControllerBuilder fx)
        {
            var layer = fx.Layer("Stage Click");
            var idle = layer.State("Idle");
            var wait = layer.State("Wait", fx.Clip("stage click dwell", clip => clip.Hold(DwellSeconds)));
            var ready = layer.State("Ready");
            var stored = layer.State("Stored");
            stored.Behaviour<VRCAvatarParameterDriver>(driver => Drive(driver, Change(Place, 0f), Change(Aim, 0f), Change(Stored, 1f)));

            idle.To(wait).IfTrue("IsLocal").NotEqual(Aim, 0).Equal(Arming, 0);
            var armed = wait.To(ready).AfterTime(1f);
            if (!Options.Desktop) armed.Less(Push, ReleasedBelow);
            foreach (var state in new[] { wait, ready }) state.To(idle).Equal(Aim, 0);
            // The buttons are let go of before the next thing is taken up.
            var letGo = stored.To(idle).Equal(Now, 0).IfFalse(Set);
            if (!Options.Desktop) letGo.Less(Push, ReleasedBelow);

            // If the bus never takes the number up, let go after a while rather than wait for good.
            var giveUp = fx.Clip("stage click wait", clip => clip.Hold(3f));
            foreach (var thing in _things)
            {
                var slot = thing.Slot;
                var click = layer.State("Click " + thing.Name, giveUp);
                click.Behaviour<VRCAvatarParameterDriver>(driver => Drive(driver,
                    Change(thing.On, 0f), Change(Place, slot), Change(Arming, slot), Change(Stored, 0f)));
                // Heard by the wearer alone: nobody else's copy comes this way.
                if (!Options.Desktop) WirenookSounds.PlayOnEnter(click, GameMaster.SoundPath, "click");
                var measuring = layer.State("Measuring " + thing.Name, giveUp);

                if (Options.Desktop)
                    foreach (var state in new[] { wait, ready }) state.To(click).IfTrue(Set).Equal(Aim, slot);
                else
                    ready.To(click).Greater(Push, PressedAbove).Equal(Aim, slot);
                idle.To(click).IfTrue("IsLocal").Equal(Now, slot).Equal(Arming, 0);
                foreach (var state in new[] { wait, ready }) state.To(click).Equal(Now, slot);

                click.To(measuring).Equal(Bus.Pending, slot);
                click.To(stored).AfterTime(1f);
                measuring.To(stored).Equal(Bus.Pending, 0);
                measuring.To(stored).AfterTime(1f);
            }
        }

        /// <summary>
        /// Putting a thing on show once everyone can know where it stands:
        /// the wearer's client waits until the bus has turned to the new
        /// spot (<see cref="AnchorBus.Fresh"/> back at 0) and the slot's
        /// number is up, then a little longer for the others to have copied
        /// it.
        /// </summary>
        private void PublishLayer(ControllerBuilder fx)
        {
            var layer = fx.Layer("Stage Publish");
            var idle = layer.State("Idle");
            var hold = fx.Clip("stage publish wait", clip => clip.Hold(ShowAfterAirSeconds));
            foreach (var thing in _things)
            {
                var slot = thing.Slot;
                var aired = layer.State("Aired " + thing.Name, hold);
                var show = layer.State("Show " + thing.Name);
                show.Behaviour<VRCAvatarParameterDriver>(driver => Drive(driver, Change(thing.On, 1f), Change(Arming, 0f), Change(Stored, 0f)));
                idle.To(aired).IfTrue("IsLocal").Equal(Arming, slot).IfTrue(Stored).Equal(Bus.Fresh, 0)
                    .Greater(Bus.OnAir, slot - 0.5f).Less(Bus.OnAir, slot + 0.5f);
                // Cleared, or overtaken, meanwhile.
                aired.To(idle).NotEqual(Arming, slot);
                aired.To(show).AfterTime(1f);
                show.To(idle).Equal(Arming, 0);
            }
        }

        private static VRC_AvatarParameterDriver.Parameter Change(string name, float value) =>
            new VRC_AvatarParameterDriver.Parameter { type = VRC_AvatarParameterDriver.ChangeType.Set, name = name, value = value };

        /// <summary>A driver that runs on the wearer's client only.</summary>
        private static void Drive(VRCAvatarParameterDriver driver, params VRC_AvatarParameterDriver.Parameter[] changes)
        {
            driver.localOnly = true;
            driver.parameters = changes.ToList();
        }

        /// <summary>
        /// The stage's expression parameters, the bus's included: one synced
        /// bit for each thing, on top of what the bus syncs
        /// (<see cref="AnchorBus.Bits"/>). That the wearer is aiming is
        /// nobody else's business and is not synced.
        /// </summary>
        public IEnumerable<ParameterConfig> Parameters()
        {
            foreach (var parameter in Bus.Parameters()) yield return parameter;
            foreach (var thing in _things) yield return FeaturePrefab.SyncedBool(thing.On);
            if (Rehearses) yield return FeaturePrefab.SyncedBool(Live);
            yield return Mine(Aim, ParameterSyncType.Int);
            yield return Mine(Now, ParameterSyncType.Int);
            yield return Mine(Set, ParameterSyncType.Bool);
            yield return Mine(Clear, ParameterSyncType.Bool);
            foreach (var name in new[] { Place, Arming, Stored, Air }) yield return GameMasterBuild.Own(name);
            if (Options.Desktop)
            {
                yield return Mine(Dial, ParameterSyncType.Float);
            }
            else
            {
                yield return GameMasterBuild.Own(Push);
                foreach (var axis in new[] { "X", "Y", "Z" }) yield return GameMasterBuild.Own(RollAxis(axis));
            }
        }

        /// <summary>Synced bits the stage costs with this many things on it.</summary>
        public int SyncedBits => Bus.Bits + _things.Count + (Rehearses ? 1 : 0);

        /// <summary>A parameter the menu sets on the wearer's client and nobody else hears of.</summary>
        private static ParameterConfig Mine(string name, ParameterSyncType type)
        {
            return new ParameterConfig
            {
                nameOrPrefix = name, syncType = type, localOnly = true, saved = false,
                defaultValue = 0f, hasExplicitDefaultValue = true,
            };
        }

        /// <summary>A menu switch that starts and stops aiming a thing.</summary>
        public void MenuAim(GameObject holder, StageThing thing, string label, string icon = "drop")
        {
            FeaturePrefab.MenuToggle(holder, label, icon, Aim, thing.Slot);
            Local(holder);
        }

        /// <summary>A menu button that sets a thing down at once: at the wearer's feet for one marked so, otherwise wherever the pointer's dot is.</summary>
        public void MenuNow(GameObject holder, StageThing thing, string label, string icon = "drop")
        {
            FeaturePrefab.MenuButton(holder, label, icon, Now, thing.Slot);
            Local(holder);
        }

        /// <summary>A menu switch for whether a thing is on show: off takes it away, on brings it back where it last stood.</summary>
        public void MenuShown(GameObject holder, StageThing thing, string label, string icon = "seen")
        {
            FeaturePrefab.MenuToggle(holder, label, icon, thing.On);
        }

        /// <summary>
        /// On a stage built for a desk: the menu button that sets down
        /// whatever is being aimed, and beside it the dial that turns it.
        /// On any other stage the button in front of the wearer does that,
        /// and this takes the entry away if an earlier build left one.
        /// </summary>
        public void MenuSet(GameObject holder, string label = "Set down", string icon = "drop")
        {
            var beside = holder.transform.parent.Find("Menu Facing");
            if (!Options.Desktop)
            {
                if (beside != null) UnityEngine.Object.DestroyImmediate(beside.gameObject);
                UnityEngine.Object.DestroyImmediate(holder);
                return;
            }

            FeaturePrefab.MenuButton(holder, label, icon, Set);
            Local(holder);
            var dial = FeaturePrefab.Child(holder.transform.parent.gameObject, "Menu Facing");
            FeaturePrefab.MenuRadial(dial, "Turn it", "reset", Dial);
            Local(dial);
            dial.transform.SetSiblingIndex(holder.transform.GetSiblingIndex() + 1);
        }

        /// <summary>A dial in the menu for a thing's value. It is the wearer's own; the bus tells everyone else.</summary>
        public void MenuValue(GameObject holder, StageThing thing, string label, string icon)
        {
            FeaturePrefab.MenuRadial(holder, label, icon, thing.Value);
            holder.GetComponent<ModularAvatarMenuItem>().isSynced = false;
        }

        /// <summary>The menu switch that makes a rehearsed course live, and takes it back behind the scenes.</summary>
        public void MenuLive(GameObject holder, string label = "Live", string icon = "seen")
        {
            if (!Rehearses) throw new InvalidOperationException("The stage has nothing that is rehearsed, so nothing to make live.");
            FeaturePrefab.MenuToggle(holder, label, icon, Live);
        }

        /// <summary>The menu button that takes everything away.</summary>
        public void MenuClear(GameObject holder, string label = "Clear all", string icon = "pick-up")
        {
            FeaturePrefab.MenuButton(holder, label, icon, Clear);
            Local(holder);
        }

        private static void Local(GameObject holder)
        {
            var item = holder.GetComponent<ModularAvatarMenuItem>();
            item.isSynced = false;
            item.isSaved = false;
        }
    }
}
