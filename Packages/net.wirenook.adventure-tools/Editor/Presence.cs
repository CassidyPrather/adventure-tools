using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDKBase;
using Wirenook.AdventureTools.Core;
using Wirenook.Assets;
using Wirenook.Assets.Editor;
using Wirenook.SelectiveAnimation.Core;
using Wirenook.SelectiveAnimation.Editor;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>How a presence is built, and how its wearer starts out.</summary>
    public sealed class PresenceOptions
    {
        /// <summary>Which side of the scenes it is for.</summary>
        public PresenceRole Role = PresenceRole.Tragedian;

        /// <summary>Who the wearer is shown to when the avatar loads.</summary>
        public Reach Shown = Reach.Everyone;

        /// <summary>Who hears the wearer when the avatar loads.</summary>
        public Reach Heard = Reach.Everyone;

        /// <summary>A tragedian's "See the audience" as the avatar loads.</summary>
        public bool SeeAudience = true;

        /// <summary>A tragedian's "Seen by the audience" as the avatar loads.</summary>
        public bool ToAudience;

        /// <summary>
        /// Leave the avatar undrawn as it rests (see
        /// <see cref="WirenookAvatarRenderers.restHidden"/>): for one that
        /// starts out hidden from most people, so that nobody sees it for a
        /// frame as it loads, or for good where its animations are blocked.
        /// </summary>
        public bool RestHidden;

        /// <summary>How the people who are chosen get chosen: a tragedian's.</summary>
        public SelectorOptions Selector = new SelectorOptions();
    }

    /// <summary>
    /// Presence: who sees the wearer and who hears them, set from the menu
    /// and decided on each viewer's own client. The rule is
    /// <see cref="PresenceModel"/>; this turns it into contacts, a raycast
    /// and animator layers.
    ///
    /// There are two sides (<see cref="PresenceRole"/>): tragedians, who are
    /// backstage and carry the whole kit, and the audience. Every avatar
    /// with presence carries two beacons and two watches, all held at the
    /// world's origin, the beacons local only:
    ///
    ///   beacons  contact senders that exist on their wearer's own client
    ///            and nowhere else, each at a distance from the origin that
    ///            says what the wearer is (<see cref="PresenceModel.WhoLevel"/>,
    ///            <see cref="PresenceModel.HeardLevel"/>);
    ///   watches  proximity receivers that every client runs for itself. On
    ///            a viewer's client the only beacons there are the viewer's
    ///            own, so each watch reads what the viewer is, or nought for
    ///            a viewer without presence.
    ///
    /// From that each copy of an avatar knows whether its viewer is
    /// backstage, watching the audience or in it, and draws the eye and the
    /// ear over its wearer's head: whether its wearer sees and hears the
    /// viewer. The settings travel as synced bits, and every client works
    /// out the rest for itself, for its own copy of the avatar:
    ///
    ///   not drawn  the client writes <see cref="WirenookSignals.Hidden"/>,
    ///              and the avatar's invisible switch
    ///              (<see cref="PresenceBuild.UnseenPrefab"/>, which every
    ///              avatar carries) draws nothing there.
    ///   spectral   where the wearer is hidden from everyone outside their
    ///              side, their side sees a spectre, made of light in the
    ///              wearer's signature colour.
    ///   apparent   where the wearer is shown to the chosen, their side sees
    ///              an apparition (the avatar whole, the spectre's light over
    ///              it), and so do the chosen, who also get one while the
    ///              wearer is heard by the chosen alone. Written as half a
    ///              spectre. Not on Android or iOS, which have no shader to
    ///              draw it.
    ///   not heard  the client moves the wearer's humanoid head bone two
    ///              thousand kilometres up. VRChat puts a player's voice,
    ///              and their nameplate, at that bone. Only a rig whose
    ///              head bone carries nothing can do this
    ///              (<see cref="WirenookFreeHead"/>).
    ///
    /// A tragedian also sends cues to the people backstage
    /// (<see cref="PresenceModel.Cues"/>), a shape over the sender's head
    /// and a sound, which nobody else's client shows or plays.
    ///
    /// VRChat runs the animator of somebody else's avatar only while one of
    /// its renderers is in view. So a change of who is shown or heard
    /// reaches a viewer when they next have the wearer's place in view.
    ///
    /// That a voice follows the head bone is unintended behaviour that
    /// VRChat may change.
    /// </summary>
    public sealed class Presence
    {
        /// <summary>
        /// Metres the head bone is moved, straight up. VRChat lets a world
        /// raise the distance a voice carries to a million metres at most;
        /// this is twice that.
        /// </summary>
        public const float OutOfEarshot = 2_000_000f;

        /// <summary>The float of Wirenook/lilToon that draws a surface as a spectre.</summary>
        public const string SpectralProperty = "_WirenookSpectral";

        /// <summary>Float, each client's own: the viewer is on the wearer's side (<see cref="PresenceModel.Inner"/>).</summary>
        public const string InnerParameter = "Presence/Inner";

        public const string InnerLayer = "Presence Inner";
        public const string ShownLayer = "Presence Shown";
        public const string SpectralLayer = "Presence Spectral";
        public const string HeardLayer = "Presence Heard";
        public const string CueLayer = "Presence Cue";
        public const string SeesLayer = "Presence Sees You";
        public const string HearsLayer = "Presence Hears You";

        /// <summary>Metres above the head bone a cue stands.</summary>
        public const float CueHeight = 0.62f;

        /// <summary>Metres from a cue's middle to its corners.</summary>
        public const float CueSize = 0.1f;

        /// <summary>Metres above the head bone the eye stands; the ear is under it.</summary>
        public const float EyeHeight = 0.45f;

        public const float EarHeight = 0.34f;

        /// <summary>Metres from the eye's or the ear's middle to its edge.</summary>
        public const float SignSize = 0.044f;

        /// <summary>The three looks of the eye and the ear, by what they say.</summary>
        public static readonly IReadOnlyDictionary<Toward, string> SignColours = new Dictionary<Toward, string>
        {
            { Toward.Yes, "glow-green" }, { Toward.IfChosen, "glow-orange" }, { Toward.No, "glow-red" },
        };

        // ---------------------------------------------------------------- who the viewer is, on each client

        /// <summary>The viewer's "who" beacon is at one of these levels.</summary>
        public static Audience WhoIn(int from, int to) => Levels(PresenceModel.ViewerWho, from, to, PresenceModel.WhoLevels);

        /// <summary>The viewer's "heard" beacon is at one of these levels.</summary>
        public static Audience HeardIn(int from, int to) => Levels(PresenceModel.ViewerHeard, from, to, PresenceModel.HeardLevels);

        private static Audience Levels(string parameter, int from, int to, int top)
        {
            var above = Audience.WhenAbove(parameter, PresenceModel.LevelValue(from) - PresenceModel.LevelSlack);
            return to >= top ? above : above.And(Audience.WhenBelow(parameter, PresenceModel.LevelValue(to) + PresenceModel.LevelSlack));
        }

        /// <summary>The viewer carries no presence at all: no beacon reaches the watch.</summary>
        public static Audience NoBeacon => Audience.WhenBelow(PresenceModel.ViewerWho, PresenceModel.NoBeacon);

        /// <summary>The viewer is a tragedian, on their own client.</summary>
        public static Audience ViewerBackstage => WhoIn(1, 6);

        /// <summary>The viewer is a tragedian with "See the audience" on.</summary>
        public static Audience ViewerWatchesAudience => WhoIn(4, 6);

        /// <summary>The viewer is one of the audience.</summary>
        public static Audience ViewerInAudience => WhoIn(7, PresenceModel.WhoLevels);

        /// <summary>Backstage as its members think of it: the tragedians, and the wearer. For what only backstage should see.</summary>
        public static Audience BackstageHere => ViewerBackstage.Or(Audience.Wearer);

        /// <summary>
        /// The one on any avatar: it is not drawn on this client. The
        /// invisible switch and presence both count. The switch hides the
        /// wearer from everyone but themself and the tragedians, who are
        /// never hidden from; on an avatar without presence nobody is.
        /// </summary>
        public static Audience NotDrawnHere =>
            Audience.WhenTrue(WirenookSignals.Unseen).And(Audience.Others).And(ViewerBackstage.Not())
                .Or(Audience.WhenAbove(WirenookSignals.Hidden));

        /// <summary>The wearer is drawn on this client, in one way or another.</summary>
        public static Audience DrawnHere => NotDrawnHere.Not();

        /// <summary>
        /// The wearer is drawn as a spectre on this client: a feature says
        /// so, or it is the wearer's own and they have switched themself
        /// invisible, which is how they can tell that they have.
        /// </summary>
        public static Audience SpectralHere =>
            Audience.WhenAbove(WirenookSignals.Spectral, 0.75f).Or(Audience.WhenTrue(WirenookSignals.Unseen).And(Audience.Wearer));

        /// <summary>The wearer is drawn as an apparition on this client.</summary>
        public static Audience ApparentHere =>
            Audience.WhenAbove(WirenookSignals.Spectral, 0.25f).And(Audience.WhenBelow(WirenookSignals.Spectral, 0.75f));

        /// <summary>The wearer is heard on this client. True on an avatar without presence.</summary>
        public static Audience HeardHere => Audience.WhenBelow(WirenookSignals.Muted);

        public PresenceOptions Options { get; }
        public PresenceRole Role => Options.Role;

        /// <summary>A tragedian's selector; null in the audience, which has nobody to choose.</summary>
        public Selector Selector { get; }

        /// <summary>The viewer is on the wearer's side, worked out from the beacons (see <see cref="InnerParameter"/>).</summary>
        public Audience InnerFromBeacons { get; }

        /// <summary>The same, as the layer that works it out has written it: what the other layers read.</summary>
        public static Audience Inner => Audience.WhenAbove(InnerParameter);

        /// <summary>Whoever the "shown to" setting reaches, as the synced bits say it on each client.</summary>
        public Audience Drawn { get; }

        /// <summary>Whoever sees the spectre in place of the avatar.</summary>
        public Audience Spectral { get; }

        /// <summary>Whoever sees the wearer as an apparition.</summary>
        public Audience Apparent { get; }

        /// <summary>Whoever the "heard by" setting reaches.</summary>
        public Audience Heard { get; }

        private readonly GameObject _root;
        private readonly string _renderers;
        private readonly string _voice;
        private readonly string _sound;
        private readonly string _whoBeacon;
        private readonly string _heardBeacon;
        private readonly List<Transform> _cues = new List<Transform>();
        private readonly Dictionary<Toward, Transform> _eye = new Dictionary<Toward, Transform>();
        private readonly Dictionary<Toward, Transform> _ear = new Dictionary<Toward, Transform>();

        private bool Tragedian => Options.Role == PresenceRole.Tragedian;

        private Presence(GameObject root, PresenceOptions options, string reticleMeshPath, string cueMeshPath, string signMeshPath)
        {
            _root = root;
            Options = options;

            // Laid out differently once: backstage was a circle of selective-animation's,
            // and the audience (once the ghost) had a selector, cues and the presets.
            Remove(root, "Circles");
            if (!Tragedian)
            {
                foreach (var name in new[] { "Selector", "Cues", "Cue Shapes", "SFX" }) Remove(root, name);
                foreach (var menu in root.transform.Cast<Transform>().Where(child => child.name.StartsWith("Menu ", StringComparison.Ordinal)).ToList())
                    UnityEngine.Object.DestroyImmediate(menu.gameObject);
            }

            if (Tragedian) Selector = Selector.Configure(root, options.Selector, reticleMeshPath);

            var shownFew = Audience.WhenTrue(PresenceModel.ShownFew);
            var heardFew = Audience.WhenTrue(PresenceModel.HeardFew);
            var unseen = Audience.WhenTrue(WirenookSignals.Unseen);
            if (Tragedian)
            {
                var shownChosen = Audience.WhenTrue(PresenceModel.ShownChosen);
                var heardChosen = Audience.WhenTrue(PresenceModel.HeardChosen);
                var selected = Selector.Selected;
                InnerFromBeacons = Audience.Wearer.Or(ViewerBackstage).Or(Audience.WhenTrue(PresenceModel.ToAudience).And(ViewerInAudience));
                Drawn = shownFew.Not().Or(Inner).Or(shownChosen.And(selected));
                Heard = heardFew.Not().Or(Inner).Or(heardChosen.And(selected));
                Spectral = Inner.And(unseen.Or(shownFew.And(shownChosen.Not())));
                var forTheChosen = shownFew.And(shownChosen).Or(heardFew.And(heardChosen));
                Apparent = unseen.Not().And(
                    Inner.And(shownFew).And(shownChosen)
                        .Or(Inner.Not().And(selected).And(forTheChosen).And(shownFew.Not().Or(shownChosen))));
            }
            else
            {
                InnerFromBeacons = Audience.Wearer.Or(ViewerInAudience).Or(ViewerWatchesAudience);
                Drawn = shownFew.Not().Or(Inner);
                Heard = heardFew.Not().Or(Inner);
                Spectral = Inner.And(unseen.Or(shownFew));
                Apparent = Audience.Nobody;
            }

            var standIn = FeaturePrefab.AvatarRenderers(root);
            standIn.swapsAreForMobile = true;
            standIn.restHidden = options.RestHidden;
            _renderers = FeaturePrefab.PathTo(root, standIn.transform);
            // The spectre is the invisible switch's to draw now; this prefab once animated the property itself.
            Remove(root, "Avatar Materials");

            // The mover of the head: a constraint here whose target the build
            // points at the humanoid head bone, towards a place far overhead.
            var far = FeaturePrefab.Child(root, "Out Of Earshot");
            far.transform.localPosition = new Vector3(0f, OutOfEarshot, 0f);
            var voice = FeaturePrefab.Child(root, "Voice");
            FeaturePrefab.Ensure<WirenookBoneTarget>(voice).bone = HumanBodyBones.Head;
            var mover = FeaturePrefab.Ensure<VRCPositionConstraint>(voice);
            mover.ClearSources();
            mover.AddSource(new VRCConstraintSource { SourceTransform = far.transform, Weight = 1f });
            mover.PositionOffset = Vector3.zero;
            mover.PositionAtRest = Vector3.zero;
            mover.GlobalWeight = 1f;
            // Unlocked constraints re-measure their offset instead of moving the object.
            mover.Locked = true;
            mover.FreezeToWorld = false;
            mover.RebakeOffsetsWhenUnfrozen = false;
            // At rest the head is where it is: a client that plays no animations hears the wearer.
            mover.IsActive = false;
            _voice = FeaturePrefab.PathTo(root, voice.transform);

            // The beacons and the watches, at the world's origin.
            var world = FeaturePrefab.Child(FeaturePrefab.Child(root, "Beacons"), "World");
            var origin = AssetDatabase.LoadAssetAtPath<GameObject>(Circle.OriginPrefab);
            if (origin == null) throw new InvalidOperationException("Call Circle.Prepare() before building presence.");
            Follow<VRCParentConstraint>(world, origin.transform);
            // Avatar scaling scales everything under the avatar; the world does not scale.
            Follow<VRCScaleConstraint>(world, origin.transform);
            var loaded = Loaded;
            _whoBeacon = Beacon(world, "Who Beacon", PresenceModel.WhoTag, PresenceModel.WhoLevel(loaded, options.SeeAudience));
            _heardBeacon = Beacon(world, "Heard Beacon", PresenceModel.HeardTag, PresenceModel.HeardLevel(loaded));
            Watch(world, "Who Watch", PresenceModel.WhoTag, PresenceModel.ViewerWho);
            Watch(world, "Heard Watch", PresenceModel.HeardTag, PresenceModel.ViewerHeard);

            // The cues and the eye and ear: shapes over the head, upright
            // whichever way the head bone's axes point, and seen from every
            // side: two of each, crossed. Drawn like the selector's reticle,
            // with what it is drawn with, and so left out wherever that is.
            if (Tragedian)
            {
                var mount = FeaturePrefab.Child(root, "Cues");
                FeaturePrefab.AttachToBone(mount, HumanBodyBones.Head);
                mount.GetComponent<ModularAvatarBoneProxy>().attachmentMode = BoneProxyAttachmentMode.AsChildKeepRotation;
                var shapes = new SkinnedShapes(options.Selector.Paint);
                for (var index = 0; index < PresenceModel.Cues.Count; index++)
                {
                    var cue = FeaturePrefab.Child(mount, "Cue " + PresenceModel.Cues[index].Label);
                    cue.transform.localPosition = new Vector3(0f, CueHeight, 0f);
                    // Whole while the mesh is bound to it: a bone at nought binds every vertex to one point.
                    cue.transform.localScale = Vector3.one;
                    foreach (var bone in Crossed(cue))
                    {
                        switch (index)
                        {
                            // Look here: a ring. Hold: a square. Go: a triangle, point up.
                            case 0: shapes.Arc(bone, "glow-cyan", CueSize * 0.62f, CueSize, segments: 16); break;
                            case 1: shapes.Arc(bone, "glow-orange", 0f, CueSize, 45f, 360f, 4); break;
                            default: shapes.Arc(bone, "glow-green", 0f, CueSize, 90f, 360f, 3); break;
                        }
                    }

                    _cues.Add(cue.transform);
                }

                shapes.Build(root, "Cue Shapes", cueMeshPath);
                foreach (var cue in _cues) cue.localScale = Vector3.zero;
                _sound = FeaturePrefab.PathTo(root, WirenookSounds.Source(root).transform);
            }

            Signs(root, options.Selector.Paint, signMeshPath);
        }

        /// <summary>The settings the avatar loads with.</summary>
        public PresenceSettings Loaded => new PresenceSettings(Options.Role, Options.Shown, Options.Heard, Options.ToAudience);

        private static void Remove(GameObject root, string name)
        {
            var old = root.transform.Find(name);
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
        }

        private static IEnumerable<Transform> Crossed(GameObject holder)
        {
            var across = FeaturePrefab.Child(holder, "Across");
            across.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            return new[] { holder.transform, across.transform };
        }

        private static void Follow<T>(GameObject target, Transform source) where T : VRCConstraintBase
        {
            var constraint = FeaturePrefab.Ensure<T>(target);
            constraint.ClearSources();
            constraint.AddSource(new VRCConstraintSource { SourceTransform = source, Weight = 1f });
            constraint.IsActive = true;
            // Unlocked constraints re-measure their offset instead of moving the object.
            constraint.Locked = true;
            constraint.FreezeToWorld = false;
            constraint.RebakeOffsetsWhenUnfrozen = false;
        }

        private string Beacon(GameObject world, string name, string tag, int level)
        {
            var holder = FeaturePrefab.Child(world, name);
            holder.transform.localPosition = new Vector3(PresenceModel.LevelDistance(level), 0f, 0f);
            var sender = FeaturePrefab.Ensure<VRCContactSender>(holder);
            sender.shapeType = ContactBase.ShapeType.Sphere;
            sender.radius = 0.002f;
            // On its wearer's client and nowhere else: that is the mechanism.
            sender.localOnly = true;
            sender.collisionTags = new List<string> { tag };
            return FeaturePrefab.PathTo(_root, holder.transform);
        }

        private static void Watch(GameObject world, string name, string tag, string parameter)
        {
            var watch = FeaturePrefab.Ensure<VRCContactReceiver>(FeaturePrefab.Child(world, name));
            watch.transform.localPosition = Vector3.zero;
            watch.shapeType = ContactBase.ShapeType.Sphere;
            watch.radius = PresenceModel.BeaconReach;
            // Every client runs this one, for its own answer.
            watch.localOnly = false;
            watch.allowSelf = false;
            watch.allowOthers = true;
            watch.collisionTags = new List<string> { tag };
            watch.receiverType = ContactReceiver.ReceiverType.Proximity;
            watch.parameter = parameter;
        }

        /// <summary>
        /// The eye and the ear over the head: green for yes, orange for "if
        /// you chose them", red and struck through for no. One of each
        /// stands for each answer, and the animator scales up the one that
        /// is so.
        /// </summary>
        private void Signs(GameObject root, ShapePaint paint, string meshPath)
        {
            var mount = FeaturePrefab.Child(root, "Signs");
            FeaturePrefab.AttachToBone(mount, HumanBodyBones.Head);
            mount.GetComponent<ModularAvatarBoneProxy>().attachmentMode = BoneProxyAttachmentMode.AsChildKeepRotation;
            var shapes = new SkinnedShapes(paint);
            var s = SignSize;
            foreach (var answer in new[] { Toward.Yes, Toward.IfChosen, Toward.No })
            {
                var colour = SignColours[answer];
                var eye = FeaturePrefab.Child(mount, "Eye " + answer);
                eye.transform.localPosition = new Vector3(0f, EyeHeight, 0f);
                eye.transform.localScale = Vector3.one;
                var ear = FeaturePrefab.Child(mount, "Ear " + answer);
                ear.transform.localPosition = new Vector3(0f, EarHeight, 0f);
                ear.transform.localScale = Vector3.one;
                foreach (var bone in Crossed(eye))
                {
                    // An eye: a ring and its pupil.
                    shapes.Arc(bone, colour, s * 0.66f, s, segments: 16).Arc(bone, colour, 0f, s * 0.36f, segments: 10);
                    if (answer == Toward.No) shapes.Bar(bone, colour, new Vector2(-s, -s) * 1.05f, new Vector2(s, s) * 1.05f, s * 0.2f);
                }

                foreach (var bone in Crossed(ear))
                {
                    // A sound: a dot, and waves going out from it on both sides.
                    shapes.Arc(bone, colour, 0f, s * 0.3f, segments: 8);
                    foreach (var from in new[] { -45f, 135f })
                        shapes.Arc(bone, colour, s * 0.5f, s * 0.66f, from, 90f, 4).Arc(bone, colour, s * 0.84f, s, from, 90f, 5);
                    if (answer == Toward.No) shapes.Bar(bone, colour, new Vector2(-s, -s) * 1.05f, new Vector2(s, s) * 1.05f, s * 0.2f);
                }

                _eye[answer] = eye.transform;
                _ear[answer] = ear.transform;
            }

            // Bound whole (a bone at nought binds every vertex to one point), then put away until the animator shows one.
            shapes.Build(root, "Sign Shapes", meshPath);
            foreach (var sign in _eye.Values.Concat(_ear.Values)) sign.localScale = Vector3.zero;
        }

        /// <summary>
        /// Puts presence on <paramref name="root"/>: for a tragedian the
        /// selector, the mover of the head, the beacons, the cues and the
        /// eye and ear; for the audience all of that but the selector and
        /// the cues. Call <see cref="Circle.Prepare"/> first.
        /// </summary>
        public static Presence Configure(GameObject root, PresenceOptions options, string reticleMeshPath, string cueMeshPath, string signMeshPath)
        {
            return new Presence(root, options, reticleMeshPath, cueMeshPath, signMeshPath);
        }

        /// <summary>Adds presence's layers, and a tragedian's selector's, to a controller that is merged from the feature's root.</summary>
        public void AddLayers(ControllerBuilder fx)
        {
            Selector?.AddLayers(fx);
            fx.Bool(PresenceModel.ShownFew, PresenceModel.Few(Options.Shown))
                .Bool(PresenceModel.HeardFew, PresenceModel.Few(Options.Heard))
                .Bool(WirenookSignals.Unseen)
                .Int(PresenceModel.Shown, (int)Options.Shown)
                .Int(PresenceModel.Heard, (int)Options.Heard)
                .Float(WirenookSignals.Hidden).Float(WirenookSignals.Spectral).Float(WirenookSignals.Muted)
                .Float(WirenookSignature.Parameter).Float(InnerParameter)
                .Float(PresenceModel.ViewerWho).Float(PresenceModel.ViewerHeard);
            if (Tragedian)
            {
                fx.Bool(PresenceModel.ShownChosen, PresenceModel.WithChosen(Options.Shown))
                    .Bool(PresenceModel.HeardChosen, PresenceModel.WithChosen(Options.Heard))
                    .Bool(PresenceModel.SeeAudience, Options.SeeAudience)
                    .Bool(PresenceModel.ToAudience, Options.ToAudience)
                    .Bool(PresenceModel.CueLow).Bool(PresenceModel.CueHigh)
                    .Int(PresenceModel.Preset, PresenceModel.PresetFor(Options.Shown, Options.Heard))
                    .Int(PresenceModel.Signal);
            }

            fx.Declare(InnerFromBeacons).Declare(Drawn).Declare(Heard).Declare(Spectral);
            if (!Apparent.IsNobody) fx.Declare(Apparent);

            // Who the viewer is. Every other layer reads this one's answer, a
            // frame later, rather than the beacons: it keeps their conditions short.
            TwoStates(fx, InnerLayer, InnerFromBeacons,
                "Inside", fx.Clip("presence inside", clip => clip.Parameter(InnerParameter, 1f)),
                "Outside", fx.Clip("presence outside", clip => clip.Parameter(InnerParameter, 0f)),
                startInFirst: false);

            // Each layer starts in the state a stranger is in under the
            // settings the avatar loads with, so that a wearer who starts
            // out hidden is never shown to anyone for a frame.
            TwoStates(fx, ShownLayer, Drawn.Not(),
                "Not drawn", fx.Clip("presence not drawn", clip => clip.Parameter(WirenookSignals.Hidden, 1f)),
                "Drawn", fx.Clip("presence drawn", clip => clip.Parameter(WirenookSignals.Hidden, 0f)),
                startInFirst: PresenceModel.Few(Options.Shown));

            // How much of a spectre: the invisible switch's layer draws what
            // this says. On Android and iOS a spectre is one additive
            // material in every slot, which the build puts there; it has no
            // colour of its own to set, so the clip is a second long, is
            // read at the signature colour's amount, and moves the material
            // along a strip of every hue. A PC build drops those curves.
            var along = AnimationCurve.Linear(0f, PresenceBuild.HueStripStart, 1f, PresenceBuild.HueStripStart + 1f);
            var layer = fx.Layer(SpectralLayer);
            var plain = layer.State("Plain", fx.Clip("presence plain", clip => clip.Parameter(WirenookSignals.Spectral, 0f)));
            var spectre = layer.State("Spectre", fx.Clip("presence spectre", clip => clip
                .Material<SkinnedMeshRenderer>(_renderers, "_MainTex_ST.x", AnimationCurve.Constant(0f, 1f, 0f))
                .Material<SkinnedMeshRenderer>(_renderers, "_MainTex_ST.y", AnimationCurve.Constant(0f, 1f, 0f))
                .Material<SkinnedMeshRenderer>(_renderers, "_MainTex_ST.z", along)
                .Material<SkinnedMeshRenderer>(_renderers, "_MainTex_ST.w", AnimationCurve.Constant(0f, 1f, 0.5f))
                .Parameter(WirenookSignals.Spectral, AnimationCurve.Constant(0f, 1f, 1f))));
            spectre.MotionTime(WirenookSignature.Parameter);
            var looks = new List<(StateBuilder state, Audience audience)>
            {
                (plain, Spectral.Not().And(Apparent.Not())),
                (spectre, Spectral),
            };
            if (!Apparent.IsNobody)
            {
                var apparition = layer.State("Apparition", fx.Clip("presence apparition", clip => clip.Parameter(WirenookSignals.Spectral, 0.5f)));
                looks.Add((apparition, Apparent.And(Spectral.Not())));
            }

            foreach (var from in looks)
            foreach (var to in looks)
                if (from.state != to.state)
                    from.state.To(to.state).For(to.audience);

            TwoStates(fx, HeardLayer, Heard.Not(),
                "Not heard", fx.Clip("presence not heard", clip => clip
                    .Constant(_voice, typeof(VRCPositionConstraint), "IsActive", 1f).Parameter(WirenookSignals.Muted, 1f)),
                "Heard", fx.Clip("presence heard", clip => clip
                    .Constant(_voice, typeof(VRCPositionConstraint), "IsActive", 0f).Parameter(WirenookSignals.Muted, 0f)),
                startInFirst: false);

            BeaconLayers(fx);
            SignLayers(fx);
            if (Tragedian) Cues(fx);
            Controls(fx);
        }

        private static (StateBuilder first, StateBuilder second) TwoStates(ControllerBuilder fx, string name, Audience forFirst,
            string firstName, Motion firstMotion, string secondName, Motion secondMotion, bool startInFirst)
        {
            var layer = fx.Layer(name);
            StateBuilder first, second;
            if (startInFirst)
            {
                first = layer.State(firstName, firstMotion);
                second = layer.State(secondName, secondMotion);
            }
            else
            {
                second = layer.State(secondName, secondMotion);
                first = layer.State(firstName, firstMotion);
            }

            second.To(first).For(forFirst);
            first.To(second).For(forFirst.Not());
            return (first, second);
        }

        // ---------------------------------------------------------------- the beacons

        private static Audience Bit(string name, bool set) => set ? Audience.WhenTrue(name) : Audience.WhenFalse(name);

        /// <summary>
        /// Every way the wearer's synced bits can stand, with the settings
        /// they mean and the audience of clients on which they stand so.
        /// </summary>
        private IEnumerable<(PresenceSettings settings, bool seesAudience, Audience when)> Ways(bool forHeard)
        {
            var bools = new[] { false, true };
            foreach (var few in bools)
            foreach (var chosen in Tragedian ? bools : new[] { false })
            foreach (var other in Tragedian ? bools : new[] { false })
            foreach (var unseen in forHeard ? new[] { false } : bools)
            foreach (var sees in Tragedian && !forHeard ? bools : new[] { false })
            {
                var reach = PresenceModel.FromBits(few, chosen);
                var settings = forHeard
                    ? new PresenceSettings(Role, Reach.Everyone, reach, other, unseen)
                    : new PresenceSettings(Role, reach, Reach.Everyone, other, unseen);
                var fewName = forHeard ? PresenceModel.HeardFew : PresenceModel.ShownFew;
                var chosenName = forHeard ? PresenceModel.HeardChosen : PresenceModel.ShownChosen;
                var when = Bit(fewName, few);
                if (Tragedian)
                {
                    when = when.And(Bit(chosenName, chosen)).And(Bit(PresenceModel.ToAudience, other));
                    if (!forHeard) when = when.And(Bit(PresenceModel.SeeAudience, sees));
                }

                if (!forHeard) when = when.And(Bit(WirenookSignals.Unseen, unseen));
                yield return (settings, sees, when);
            }
        }

        /// <summary>
        /// Stands each beacon where the wearer's settings say: a state for
        /// each level, entered from any other while the bits say it.
        /// </summary>
        private void BeaconLayers(ControllerBuilder fx)
        {
            void One(string name, string path, bool forHeard, Func<PresenceSettings, bool, int> level, int loaded)
            {
                var byLevel = new SortedDictionary<int, Audience>();
                foreach (var (settings, sees, when) in Ways(forHeard))
                {
                    var at = level(settings, sees);
                    byLevel[at] = byLevel.TryGetValue(at, out var so) ? so.Or(when) : when;
                }

                var layer = fx.Layer(name);
                var states = new Dictionary<int, StateBuilder>();
                foreach (var at in new[] { loaded }.Concat(byLevel.Keys.Where(at => at != loaded)))
                    states[at] = layer.State("Level " + at, fx.Clip(name.ToLowerInvariant() + " " + at, clip =>
                        clip.Constant(path, typeof(Transform), "m_LocalPosition.x", PresenceModel.LevelDistance(at))));
                foreach (var entry in byLevel)
                    layer.Any(states[entry.Key]).For(entry.Value);
            }

            One("Presence Who Beacon", _whoBeacon, false, PresenceModel.WhoLevel, PresenceModel.WhoLevel(Loaded, Options.SeeAudience));
            One("Presence Heard Beacon", _heardBeacon, true, (settings, _) => PresenceModel.HeardLevel(settings), PresenceModel.HeardLevel(Loaded));
        }

        // ---------------------------------------------------------------- the eye and the ear

        /// <summary>
        /// Who sees the eye (or the ear) say a thing: viewers with presence,
        /// on their own client, whose beacon stands at a level for which the
        /// model gives that answer (with this wearer's "See the audience",
        /// where it counts).
        /// </summary>
        public Audience SignFor(Toward answer, bool ear)
        {
            var levels = ear ? PresenceModel.HeardLevels : PresenceModel.WhoLevels;
            Toward Answer(int level, bool sees) => ear
                ? PresenceModel.HearsYou(Role, sees, level)
                : PresenceModel.SeesYou(Role, sees, level);

            var result = Audience.Nobody;
            var level = 1;
            while (level <= levels)
            {
                // A run of levels with the same answers, with and without "See the audience".
                var plain = Answer(level, false);
                var seeing = Answer(level, true);
                var end = level;
                while (end + 1 <= levels && Answer(end + 1, false) == plain && Answer(end + 1, true) == seeing) end++;
                var range = ear ? HeardIn(level, end) : WhoIn(level, end);
                if (!Tragedian || plain == seeing)
                {
                    if (plain == answer) result = result.Or(range);
                }
                else
                {
                    if (plain == answer) result = result.Or(range.And(Audience.WhenFalse(PresenceModel.SeeAudience)));
                    if (seeing == answer) result = result.Or(range.And(Audience.WhenTrue(PresenceModel.SeeAudience)));
                }

                level = end + 1;
            }

            return result.IsNobody ? result : result.And(Audience.Others);
        }

        private void SignLayers(ControllerBuilder fx)
        {
            var hidden = AnimationCurve.Constant(0f, 1f / 60f, 0f);
            var shown = PopToggle.Overshoot(0f, 1f, PopToggle.AppearSeconds);
            void One(string name, bool ear, Dictionary<Toward, Transform> signs)
            {
                var layer = fx.Layer(name);
                var off = layer.State("Off", fx.Clip(name.ToLowerInvariant() + " off", clip =>
                {
                    foreach (var sign in signs.Values) PopToggle.Scale(clip, FeaturePrefab.PathTo(_root, sign), hidden);
                }));
                var offFor = Audience.Wearer.Or(ear ? Audience.WhenBelow(PresenceModel.ViewerHeard, PresenceModel.NoBeacon) : NoBeacon);
                fx.Declare(offFor);
                layer.Any(off).For(offFor);
                foreach (var answer in signs.Keys)
                {
                    var audience = SignFor(answer, ear);
                    if (audience.IsNobody) continue;
                    var mine = answer;
                    var state = layer.State(answer.ToString(), fx.Clip(name.ToLowerInvariant() + " " + answer.ToString().ToLowerInvariant(), clip =>
                    {
                        foreach (var sign in signs) PopToggle.Scale(clip, FeaturePrefab.PathTo(_root, sign.Value), sign.Key == mine ? shown : hidden);
                    }));
                    fx.Declare(audience);
                    layer.Any(state).For(audience);
                }
            }

            One(SeesLayer, false, _eye);
            One(HearsLayer, true, _ear);
        }

        // ---------------------------------------------------------------- the cues

        /// <summary>Whoever is backstage, on their own client, while the cue's two bits say this number.</summary>
        public static Audience CueFor(int cue)
        {
            return BackstageHere
                .And(Bit(PresenceModel.CueLow, PresenceModel.CueBitLow(cue)))
                .And(Bit(PresenceModel.CueHigh, PresenceModel.CueBitHigh(cue)));
        }

        /// <summary>
        /// The cues. On every client, one layer shows the shape of the cue
        /// the two bits number and plays its sound, where that client's
        /// owner is backstage; anywhere else it never leaves its rest. On
        /// the wearer's, another turns a press in the menu into the two
        /// bits, holds them long enough to be seen, and takes them away.
        /// </summary>
        private void Cues(ControllerBuilder fx)
        {
            var hidden = AnimationCurve.Constant(0f, 1f / 60f, 0f);
            var shown = PopToggle.Overshoot(0f, 1f, PopToggle.AppearSeconds);
            var layer = fx.Layer(CueLayer);
            var rest = layer.State("Rest", fx.Clip("presence cue none", clip =>
            {
                foreach (var cue in _cues) PopToggle.Scale(clip, FeaturePrefab.PathTo(_root, cue), hidden);
            }));
            for (var index = 0; index < _cues.Count; index++)
            {
                var number = index + 1;
                var own = index;
                var up = layer.State(PresenceModel.Cues[index].Label, fx.Clip("presence cue " + PresenceModel.Cues[index].Label.ToLowerInvariant(), clip =>
                {
                    for (var other = 0; other < _cues.Count; other++)
                        PopToggle.Scale(clip, FeaturePrefab.PathTo(_root, _cues[other]), other == own ? shown : hidden);
                }));
                WirenookSounds.PlayOnEnter(up, _sound, PresenceModel.Cues[index].Sound);
                fx.Declare(CueFor(number));
                rest.To(up).For(CueFor(number));
                up.To(rest).For(CueFor(number).Not());
            }

            var send = fx.Layer("Presence Cue Send");
            var idle = send.State("Idle");
            var clear = send.State("Clear");
            clear.Behaviour<VRCAvatarParameterDriver>(driver =>
            {
                driver.localOnly = true;
                driver.parameters = new List<VRC_AvatarParameterDriver.Parameter> { Set(PresenceModel.CueLow, 0f), Set(PresenceModel.CueHigh, 0f) };
            });
            clear.To(idle).IfFalse(PresenceModel.CueLow).IfFalse(PresenceModel.CueHigh);
            var held = fx.Clip("presence cue held", clip => clip.Hold(PresenceModel.CueSeconds));
            fx.Bool("IsLocal");
            for (var number = 1; number <= PresenceModel.Cues.Count; number++)
            {
                var cue = number;
                var sending = send.State("Send " + PresenceModel.Cues[cue - 1].Label, held);
                sending.Behaviour<VRCAvatarParameterDriver>(driver =>
                {
                    driver.localOnly = true;
                    driver.parameters = new List<VRC_AvatarParameterDriver.Parameter>
                    {
                        Set(PresenceModel.CueLow, PresenceModel.CueBitLow(cue) ? 1f : 0f),
                        Set(PresenceModel.CueHigh, PresenceModel.CueBitHigh(cue) ? 1f : 0f),
                    };
                });
                idle.To(sending).Equal(PresenceModel.Signal, cue).IfTrue("IsLocal");
                // Up for its time, and then for as long as the button is held.
                sending.To(clear).AfterTime(1f).NotEqual(PresenceModel.Signal, cue);
            }
        }

        // ---------------------------------------------------------------- the menu's side

        /// <summary>
        /// The wearer's own side: the menu sets numbers that are never
        /// synced, and their client turns each of the two settings into its
        /// synced bits. A tragedian's presets are a third number: switching
        /// one on sets both settings, and it stays lit for as long as the
        /// settings are the ones it stands for, however they came to be.
        /// </summary>
        private void Controls(ControllerBuilder fx)
        {
            var reaches = PresenceModel.Reaches(Role);
            void Setting(string layerName, string choice, string few, string withChosen, Reach start)
            {
                var layer = fx.Layer(layerName);
                var states = new Dictionary<Reach, StateBuilder>();
                // The one the avatar loads with first: it is the layer's default.
                foreach (var reach in new[] { start }.Concat(reaches.Where(reach => reach != start)))
                {
                    var state = layer.State(reach.ToString());
                    state.Behaviour<VRCAvatarParameterDriver>(driver =>
                    {
                        driver.localOnly = true;
                        driver.parameters = new List<VRC_AvatarParameterDriver.Parameter> { Set(few, PresenceModel.Few(reach) ? 1f : 0f) };
                        if (withChosen != null) driver.parameters.Add(Set(withChosen, PresenceModel.WithChosen(reach) ? 1f : 0f));
                    });
                    states[reach] = state;
                }

                foreach (var reach in reaches)
                {
                    layer.Any(states[reach]).Equal(choice, (int)reach);

                    // Turning a menu switch off sets its number to nought,
                    // which is no choice at all. Put back the one in force,
                    // so the menu goes on showing it.
                    var restore = layer.State("Keep " + reach);
                    restore.Behaviour<VRCAvatarParameterDriver>(driver =>
                    {
                        driver.localOnly = true;
                        driver.parameters = new List<VRC_AvatarParameterDriver.Parameter> { Set(choice, (int)reach) };
                    });
                    states[reach].To(restore).Equal(choice, 0);
                    restore.To(states[reach]).Equal(choice, (int)reach);
                }
            }

            Setting("Presence Shown Setting", PresenceModel.Shown, PresenceModel.ShownFew, Tragedian ? PresenceModel.ShownChosen : null, Options.Shown);
            Setting("Presence Heard Setting", PresenceModel.Heard, PresenceModel.HeardFew, Tragedian ? PresenceModel.HeardChosen : null, Options.Heard);
            if (!Tragedian) return;

            // The presets. "At" a preset the two settings are its own and
            // its switch is lit; "Custom" is any other pair, with none lit.
            var presets = fx.Layer("Presence Presets");
            var count = PresenceModel.Presets.Count;
            var loaded = PresenceModel.PresetFor(Options.Shown, Options.Heard);
            var at = new StateBuilder[count + 1];
            foreach (var number in new[] { loaded }.Concat(Enumerable.Range(0, count + 1).Where(number => number != loaded)))
                at[number] = presets.State(number == 0 ? "Custom" : "At " + PresenceModel.Presets[number - 1].Label);

            StateBuilder Driving(string name, params VRC_AvatarParameterDriver.Parameter[] sets)
            {
                var state = presets.State(name);
                state.Behaviour<VRCAvatarParameterDriver>(driver =>
                {
                    driver.localOnly = true;
                    driver.parameters = sets.ToList();
                });
                return state;
            }

            var apply = new StateBuilder[count + 1];
            var light = new StateBuilder[count + 1];
            light[0] = Driving("Light none", Set(PresenceModel.Preset, 0f));
            light[0].To(at[0]).Equal(PresenceModel.Preset, 0);
            for (var number = 1; number <= count; number++)
            {
                var preset = PresenceModel.Presets[number - 1];
                // Its switch has been turned on: make the settings its own.
                apply[number] = Driving("Apply " + preset.Label, Set(PresenceModel.Shown, (int)preset.Shown), Set(PresenceModel.Heard, (int)preset.Heard));
                apply[number].To(at[number]).Equal(PresenceModel.Shown, (int)preset.Shown).Equal(PresenceModel.Heard, (int)preset.Heard);
                // The settings have become its own some other way: light its switch.
                light[number] = Driving("Light " + preset.Label, Set(PresenceModel.Preset, number));
                light[number].To(at[number]).Equal(PresenceModel.Preset, number);
            }

            // The settings are no longer the lit preset's: find whose they are.
            var resolve = presets.State("Resolve");
            foreach (var shown in reaches)
            foreach (var heard in reaches)
                resolve.To(light[PresenceModel.PresetFor(shown, heard)]).Equal(PresenceModel.Shown, (int)shown).Equal(PresenceModel.Heard, (int)heard);

            for (var number = 0; number <= count; number++)
            {
                for (var other = 1; other <= count; other++)
                    if (other != number)
                        at[number].To(apply[other]).Equal(PresenceModel.Preset, other);

                if (number == 0)
                {
                    for (var other = 1; other <= count; other++)
                    {
                        var preset = PresenceModel.Presets[other - 1];
                        at[0].To(light[other]).Equal(PresenceModel.Preset, 0)
                            .Equal(PresenceModel.Shown, (int)preset.Shown).Equal(PresenceModel.Heard, (int)preset.Heard);
                    }

                    continue;
                }

                // Its own switch turned off is no choice: light it again.
                var mine = PresenceModel.Presets[number - 1];
                at[number].To(light[number]).Equal(PresenceModel.Preset, 0)
                    .Equal(PresenceModel.Shown, (int)mine.Shown).Equal(PresenceModel.Heard, (int)mine.Heard);
                at[number].To(resolve).Equal(PresenceModel.Preset, number).NotEqual(PresenceModel.Shown, (int)mine.Shown)
                    .Or().Equal(PresenceModel.Preset, number).NotEqual(PresenceModel.Heard, (int)mine.Heard)
                    .Or().Equal(PresenceModel.Preset, 0).NotEqual(PresenceModel.Shown, (int)mine.Shown)
                    .Or().Equal(PresenceModel.Preset, 0).NotEqual(PresenceModel.Heard, (int)mine.Heard);
            }
        }

        private static VRC_AvatarParameterDriver.Parameter Set(string name, float value) =>
            new VRC_AvatarParameterDriver.Parameter { type = VRC_AvatarParameterDriver.ChangeType.Set, name = name, value = value };

        /// <summary>
        /// The feature's expression parameters, a tragedian's selector's
        /// included. A tragedian syncs eight bits of presence's own (two for
        /// each setting, the two audience switches and two for the cue) and
        /// the selector's four; the audience syncs two. The menu's numbers
        /// are the wearer's client's alone, and the rest each client works
        /// out for itself.
        /// </summary>
        public IEnumerable<ParameterConfig> Parameters()
        {
            yield return FeaturePrefab.SyncedBool(PresenceModel.ShownFew, PresenceModel.Few(Options.Shown));
            yield return FeaturePrefab.SyncedBool(PresenceModel.HeardFew, PresenceModel.Few(Options.Heard));
            yield return Mine(PresenceModel.Shown, (int)Options.Shown);
            yield return Mine(PresenceModel.Heard, (int)Options.Heard);
            if (Tragedian)
            {
                yield return FeaturePrefab.SyncedBool(PresenceModel.ShownChosen, PresenceModel.WithChosen(Options.Shown));
                yield return FeaturePrefab.SyncedBool(PresenceModel.HeardChosen, PresenceModel.WithChosen(Options.Heard));
                yield return FeaturePrefab.SyncedBool(PresenceModel.SeeAudience, Options.SeeAudience);
                yield return FeaturePrefab.SyncedBool(PresenceModel.ToAudience, Options.ToAudience);
                yield return FeaturePrefab.SyncedBool(PresenceModel.CueLow);
                yield return FeaturePrefab.SyncedBool(PresenceModel.CueHigh);
                yield return Mine(PresenceModel.Preset, PresenceModel.PresetFor(Options.Shown, Options.Heard));
                yield return Mine(PresenceModel.Signal, 0);
            }

            foreach (var name in new[] { WirenookSignals.Hidden, WirenookSignals.Spectral, WirenookSignals.Muted, InnerParameter,
                         PresenceModel.ViewerWho, PresenceModel.ViewerHeard })
                yield return PresenceBuild.Own(name);
            if (Selector != null)
                foreach (var parameter in Selector.Parameters())
                    yield return parameter;
        }

        /// <summary>A number the menu sets on the wearer's client and nobody else hears of.</summary>
        private static ParameterConfig Mine(string name, int defaultValue)
        {
            return new ParameterConfig
            {
                nameOrPrefix = name, syncType = ParameterSyncType.Int, localOnly = true, saved = false,
                defaultValue = defaultValue, hasExplicitDefaultValue = true,
            };
        }

        /// <summary>
        /// Puts presence on the menu as children of <paramref name="folder"/>,
        /// which the caller makes a submenu of. A tragedian's: the five
        /// presets, each a switch that is lit while it is the one in force;
        /// "Settings", the two settings one by one, lit likewise, and the two
        /// audience switches; "Choose"; and "Signal", the cues. Eight
        /// entries, which is as many as a menu holds. The audience's: the
        /// two settings, two switches each.
        /// </summary>
        public void AddMenu(GameObject folder)
        {
            // Laid out differently once: the settings had a folder of their own, or two.
            foreach (var gone in new[] { "Menu Shown to", "Menu Heard by", "Menu Custom" }) Remove(folder, gone);

            void Choices(GameObject holder, string says, string parameter, Dictionary<Reach, string> icons, Dictionary<Reach, string> labels)
            {
                foreach (var reach in PresenceModel.Reaches(Role))
                {
                    var item = FeaturePrefab.Child(holder, "Menu " + says + " " + reach);
                    FeaturePrefab.MenuToggle(item, says + " " + labels[reach], icons[reach], parameter, (int)reach);
                    Local(item);
                }
            }

            if (!Tragedian)
            {
                Choices(folder, "Shown to", PresenceModel.Shown, ShownIcons, AudienceReachLabels);
                Choices(folder, "Heard by", PresenceModel.Heard, HeardIcons, AudienceReachLabels);
                return;
            }

            for (var index = 0; index < PresenceModel.Presets.Count; index++)
            {
                var preset = PresenceModel.Presets[index];
                var item = FeaturePrefab.Child(folder, "Menu " + preset.Label);
                FeaturePrefab.MenuToggle(item, preset.Label, PresetIcons[preset.Label], PresenceModel.Preset, index + 1);
                Local(item);
            }

            var settings = FeaturePrefab.Child(folder, "Menu Settings");
            FeaturePrefab.MenuFolder(settings, "Settings", "settings");
            Choices(settings, "Shown to", PresenceModel.Shown, ShownIcons, ReachLabels);
            Choices(settings, "Heard by", PresenceModel.Heard, HeardIcons, ReachLabels);
            Saveless(FeaturePrefab.Child(settings, "Menu See the audience"), "See the audience", "seen", PresenceModel.SeeAudience);
            Saveless(FeaturePrefab.Child(settings, "Menu Seen by the audience"), "Seen by the audience", "presence", PresenceModel.ToAudience);

            var choose = FeaturePrefab.Child(folder, "Menu Choose");
            FeaturePrefab.MenuFolder(choose, "Choose", "target");
            Selector.AddMenu(choose);

            var signal = FeaturePrefab.Child(folder, "Menu Signal");
            FeaturePrefab.MenuFolder(signal, "Signal", "ping");
            for (var index = 0; index < PresenceModel.Cues.Count; index++)
            {
                var item = FeaturePrefab.Child(signal, "Menu " + PresenceModel.Cues[index].Label);
                FeaturePrefab.MenuButton(item, PresenceModel.Cues[index].Label, PresenceModel.Cues[index].Icon, PresenceModel.Signal, index + 1);
                Local(item);
            }
        }

        private static void Local(GameObject holder)
        {
            var item = holder.GetComponent<ModularAvatarMenuItem>();
            item.isSynced = false;
            item.isSaved = false;
        }

        /// <summary>A switch for a synced bool that loads as the prefab says, whatever it was last time.</summary>
        private static void Saveless(GameObject holder, string label, string icon, string parameter)
        {
            FeaturePrefab.MenuToggle(holder, label, icon, parameter);
            var item = holder.GetComponent<ModularAvatarMenuItem>();
            item.isSynced = true;
            item.isSaved = false;
        }

        private static readonly Dictionary<string, string> PresetIcons = new Dictionary<string, string>
        {
            { "Everyone", "seen" }, { "Ghost", "presence" }, { "Narrate", "megaphone" }, { "Whisper", "sound" }, { "Appear", "target" },
        };

        /// <summary>What a tragedian's menu calls each reach. Backstage is reached whichever it is, so it does not name it.</summary>
        private static readonly Dictionary<Reach, string> ReachLabels = new Dictionary<Reach, string>
        {
            { Reach.Everyone, "everyone" }, { Reach.Backstage, "no one" }, { Reach.Chosen, "the chosen" },
        };

        /// <summary>What the audience's menu calls each reach.</summary>
        private static readonly Dictionary<Reach, string> AudienceReachLabels = new Dictionary<Reach, string>
        {
            { Reach.Everyone, "everyone" }, { Reach.Backstage, "the audience" },
        };

        private static readonly Dictionary<Reach, string> ShownIcons = new Dictionary<Reach, string>
        {
            { Reach.Everyone, "seen" }, { Reach.Backstage, "unseen" }, { Reach.Chosen, "target" },
        };

        private static readonly Dictionary<Reach, string> HeardIcons = new Dictionary<Reach, string>
        {
            { Reach.Everyone, "sound" }, { Reach.Backstage, "sound-off" }, { Reach.Chosen, "target" },
        };
    }
}
