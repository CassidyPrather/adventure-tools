using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;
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
        /// <summary>Who the wearer is shown to when the avatar loads.</summary>
        public Reach Shown = Reach.Everyone;

        /// <summary>Who hears the wearer when the avatar loads.</summary>
        public Reach Heard = Reach.Everyone;

        /// <summary>
        /// Leave the avatar undrawn as it rests (see
        /// <see cref="WirenookAvatarRenderers.restHidden"/>): for one that
        /// starts out hidden from most people, so that nobody sees it for a
        /// frame as it loads, or for good where its animations are blocked.
        /// </summary>
        public bool RestHidden;

        /// <summary>The circle whose members always see and hear each other.</summary>
        public string Circle = PresenceModel.BackstageCircle;

        /// <summary>How the people who are chosen get chosen.</summary>
        public SelectorOptions Selector = new SelectorOptions();
    }

    /// <summary>
    /// Presence: who sees the wearer and who hears them, set from the menu
    /// and decided on each viewer's own client. The rule is
    /// <see cref="PresenceModel"/>; this turns it into contacts, a raycast
    /// and animator layers.
    ///
    ///   Backstage  a circle (net.wirenook.selective-animation): everyone
    ///              who carries it always sees and hears everyone else who
    ///              does, whatever any setting or switch says. Directors
    ///              and tragedians carry it.
    ///   Chosen     the people the wearer has pointed at and marked, with
    ///              the same package's selector.
    ///
    /// Each of the two settings is sent as two synced bits, four in all,
    /// and every client works out the rest for itself, for its own copy of
    /// the avatar:
    ///
    ///   not drawn  the client writes <see cref="WirenookSignals.Hidden"/>,
    ///              and the avatar's invisible switch
    ///              (<see cref="PresenceBuild.UnseenPrefab"/>, which every
    ///              avatar carries) draws nothing there.
    ///   spectral   where the wearer is hidden from the room, by a setting
    ///              or by the invisible switch, those backstage and the
    ///              wearer see a spectre, made of light in the wearer's
    ///              signature colour. The client writes
    ///              <see cref="WirenookSignals.Spectral"/> and the same
    ///              switch draws it.
    ///   apparent   someone chosen, while the wearer is shown to the chosen
    ///              or heard by the chosen, sees the wearer with the
    ///              spectre's light climbing over them: what they see or
    ///              hear just now, the rest of the room does not. Written
    ///              as half a spectre. Not on Android or iOS, which have
    ///              no shader to draw it.
    ///   not heard  the client moves the wearer's humanoid head bone two
    ///              thousand kilometres up. VRChat puts a player's voice,
    ///              and their nameplate, at that bone. Only a rig whose
    ///              head bone carries nothing can do this
    ///              (<see cref="WirenookFreeHead"/>); on any other the
    ///              build leaves the mover out, and "heard by" does
    ///              nothing.
    ///
    /// And one more thing travels, as two synced bits: a cue for the people
    /// backstage (<see cref="PresenceModel.Cues"/>), a shape over the
    /// sender's head and a sound, which nobody else's client shows or plays.
    ///
    /// VRChat runs the animator of somebody else's avatar only while one of
    /// its renderers is in view. So a change of who is shown or heard
    /// reaches a viewer when they next have the wearer's place in view, and
    /// not before: someone looking away goes on hearing a wearer who has
    /// just stopped being heard by them, until they look.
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

        public const string ShownLayer = "Presence Shown";
        public const string SpectralLayer = "Presence Spectral";
        public const string HeardLayer = "Presence Heard";
        public const string CueLayer = "Presence Cue";

        /// <summary>
        /// The one on any avatar: it is not drawn on this client. The
        /// invisible switch and presence both count. The switch hides the
        /// wearer from everyone but themself and the people backstage with
        /// them, who are never hidden from; on an avatar that is not
        /// backstage nobody is.
        /// </summary>
        public static Audience NotDrawnHere =>
            Audience.WhenTrue(WirenookSignals.Unseen).And(Audience.Others)
                .And(Audience.WhenFalse(CircleNames.Seen(PresenceModel.BackstageCircle)))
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
        public Selector Selector { get; }
        public Circle Backstage { get; }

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
        private readonly List<Transform> _cues = new List<Transform>();

        private Presence(GameObject root, PresenceOptions options, string reticleMeshPath, string cueMeshPath)
        {
            _root = root;
            Options = options;

            Selector = Selector.Configure(root, options.Selector, reticleMeshPath);
            Backstage = Circle.Configure(root, options.Circle);

            // The wearer and the people backstage, always; the chosen where the second bit says so.
            Audience Reached(string few, string withChosen) =>
                Audience.WhenFalse(few).Or(Backstage.Members).Or(Audience.WhenTrue(withChosen).And(Selector.Selected));
            Drawn = Reached(PresenceModel.ShownFew, PresenceModel.ShownChosen);
            Heard = Reached(PresenceModel.HeardFew, PresenceModel.HeardChosen);
            // Hidden from the room by the setting, or by the avatar's invisible switch.
            Spectral = Audience.WhenTrue(PresenceModel.ShownFew).Or(Audience.WhenTrue(WirenookSignals.Unseen)).And(Backstage.Members);
            var forTheChosen = Audience.WhenTrue(PresenceModel.ShownFew).And(Audience.WhenTrue(PresenceModel.ShownChosen))
                .Or(Audience.WhenTrue(PresenceModel.HeardFew).And(Audience.WhenTrue(PresenceModel.HeardChosen)));
            Apparent = forTheChosen.And(Selector.Selected).And(Backstage.Outsiders)
                .And(Audience.WhenFalse(WirenookSignals.Unseen)).And(Drawn);

            var standIn = FeaturePrefab.AvatarRenderers(root);
            standIn.swapsAreForMobile = true;
            standIn.restHidden = options.RestHidden;
            _renderers = FeaturePrefab.PathTo(root, standIn.transform);
            // The spectre is the invisible switch's to draw now; this prefab once animated the property itself.
            var old = root.transform.Find("Avatar Materials");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);

            // The mover of the head: a constraint here whose target the build
            // points at the humanoid head bone, towards a place far overhead.
            var far = FeaturePrefab.Child(root, "Out Of Earshot");
            far.transform.localPosition = new Vector3(0f, OutOfEarshot, 0f);
            var voice = FeaturePrefab.Child(root, "Voice");
            FeaturePrefab.Ensure<WirenookBoneTarget>(voice).bone = HumanBodyBones.Head;
            var mover = FeaturePrefab.Ensure<VRCPositionConstraint>(voice);
            mover.ClearSources();
            mover.AddSource(new VRC.Dynamics.VRCConstraintSource { SourceTransform = far.transform, Weight = 1f });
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

            // The cues: a shape each over the head, upright whichever way the
            // head bone's axes point, and seen from every side: two of each,
            // crossed. Drawn like the selector's reticle, with what it is
            // drawn with, and so left out wherever that is.
            var mount = FeaturePrefab.Child(root, "Cues");
            FeaturePrefab.AttachToBone(mount, HumanBodyBones.Head);
            mount.GetComponent<ModularAvatarBoneProxy>().attachmentMode = BoneProxyAttachmentMode.AsChildKeepRotation;
            var shapes = new SkinnedShapes(options.Selector.Paint);
            for (var index = 0; index < PresenceModel.Cues.Count; index++)
            {
                var cue = FeaturePrefab.Child(mount, "Cue " + PresenceModel.Cues[index].Label);
                cue.transform.localPosition = new Vector3(0f, CueHeight, 0f);
                cue.transform.localScale = Vector3.zero;
                var across = FeaturePrefab.Child(cue, "Across");
                across.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                foreach (var bone in new[] { cue.transform, across.transform })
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
            _sound = FeaturePrefab.PathTo(root, WirenookSounds.Source(root).transform);
        }

        /// <summary>Metres above the head bone a cue stands.</summary>
        public const float CueHeight = 0.46f;

        /// <summary>Metres from a cue's middle to its corners.</summary>
        public const float CueSize = 0.1f;

        /// <summary>
        /// Puts presence on <paramref name="root"/>: the selector, the
        /// backstage circle, the mover of the head and the cues. Call
        /// <see cref="Circle.Prepare"/> first.
        /// </summary>
        /// <param name="reticleMeshPath">Where the selector's reticle mesh is saved.</param>
        /// <param name="cueMeshPath">Where the mesh of the cues' shapes is saved.</param>
        public static Presence Configure(GameObject root, PresenceOptions options, string reticleMeshPath, string cueMeshPath)
        {
            return new Presence(root, options, reticleMeshPath, cueMeshPath);
        }

        /// <summary>
        /// Adds the selector's layers and presence's own to a controller
        /// that is merged from the feature's root.
        /// </summary>
        public void AddLayers(ControllerBuilder fx)
        {
            Selector.AddLayers(fx);
            fx.Bool(PresenceModel.ShownFew, PresenceModel.Few(Options.Shown))
                .Bool(PresenceModel.ShownChosen, PresenceModel.WithChosen(Options.Shown))
                .Bool(PresenceModel.HeardFew, PresenceModel.Few(Options.Heard))
                .Bool(PresenceModel.HeardChosen, PresenceModel.WithChosen(Options.Heard))
                .Bool(PresenceModel.CueLow).Bool(PresenceModel.CueHigh)
                .Bool(WirenookSignals.Unseen)
                .Int(PresenceModel.Shown, (int)Options.Shown)
                .Int(PresenceModel.Heard, (int)Options.Heard)
                .Int(PresenceModel.Preset, PresenceModel.PresetFor(Options.Shown, Options.Heard))
                .Int(PresenceModel.Signal)
                .Float(WirenookSignals.Hidden).Float(WirenookSignals.Spectral).Float(WirenookSignals.Muted)
                .Float(WirenookSignature.Parameter);
            fx.Declare(Drawn).Declare(Heard).Declare(Spectral).Declare(Apparent);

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
            var apparition = layer.State("Apparition", fx.Clip("presence apparition", clip => clip.Parameter(WirenookSignals.Spectral, 0.5f)));
            var looks = new[]
            {
                (state: plain, audience: Spectral.Not().And(Apparent.Not())),
                (state: spectre, audience: Spectral),
                (state: apparition, audience: Apparent.And(Spectral.Not())),
            };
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

            Cues(fx);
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

        /// <summary>Whoever is backstage, on their own client, while the cue's two bits say this number.</summary>
        public Audience CueFor(int cue)
        {
            Audience Bit(string name, bool set) => set ? Audience.WhenTrue(name) : Audience.WhenFalse(name);
            return Backstage.Members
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

        /// <summary>
        /// The wearer's own side: the menu sets numbers that are never
        /// synced, and their client turns each of the two settings into its
        /// two synced bits. A preset is a third number: switching one on
        /// sets both settings, and it stays lit for as long as the settings
        /// are the ones it stands for, however they came to be.
        /// </summary>
        private void Controls(ControllerBuilder fx)
        {
            void Setting(string layerName, string choice, string few, string withChosen, Reach start)
            {
                var layer = fx.Layer(layerName);
                var states = new Dictionary<Reach, StateBuilder>();
                // The one the avatar loads with first: it is the layer's default.
                foreach (var reach in new[] { start }.Concat(Reaches.Where(reach => reach != start)))
                {
                    var state = layer.State(reach.ToString());
                    state.Behaviour<VRCAvatarParameterDriver>(driver =>
                    {
                        driver.localOnly = true;
                        driver.parameters = new List<VRC_AvatarParameterDriver.Parameter>
                        {
                            Set(few, PresenceModel.Few(reach) ? 1f : 0f),
                            Set(withChosen, PresenceModel.WithChosen(reach) ? 1f : 0f),
                        };
                    });
                    states[reach] = state;
                }

                foreach (var reach in Reaches)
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

            Setting("Presence Shown Setting", PresenceModel.Shown, PresenceModel.ShownFew, PresenceModel.ShownChosen, Options.Shown);
            Setting("Presence Heard Setting", PresenceModel.Heard, PresenceModel.HeardFew, PresenceModel.HeardChosen, Options.Heard);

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
            foreach (var shown in Reaches)
            foreach (var heard in Reaches)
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

        private static readonly Reach[] Reaches = { Reach.Everyone, Reach.Backstage, Reach.Chosen };

        private static VRC_AvatarParameterDriver.Parameter Set(string name, float value) =>
            new VRC_AvatarParameterDriver.Parameter { type = VRC_AvatarParameterDriver.ChangeType.Set, name = name, value = value };

        /// <summary>
        /// The feature's expression parameters, the selector's and the
        /// circle's included: six synced bits of presence's own (two for
        /// each setting and two for the cue), the menu's four numbers,
        /// which only the wearer's client holds, and what each client works
        /// out for itself.
        /// </summary>
        public IEnumerable<ParameterConfig> Parameters()
        {
            yield return FeaturePrefab.SyncedBool(PresenceModel.ShownFew, PresenceModel.Few(Options.Shown));
            yield return FeaturePrefab.SyncedBool(PresenceModel.ShownChosen, PresenceModel.WithChosen(Options.Shown));
            yield return FeaturePrefab.SyncedBool(PresenceModel.HeardFew, PresenceModel.Few(Options.Heard));
            yield return FeaturePrefab.SyncedBool(PresenceModel.HeardChosen, PresenceModel.WithChosen(Options.Heard));
            yield return FeaturePrefab.SyncedBool(PresenceModel.CueLow);
            yield return FeaturePrefab.SyncedBool(PresenceModel.CueHigh);
            yield return Mine(PresenceModel.Shown, (int)Options.Shown);
            yield return Mine(PresenceModel.Heard, (int)Options.Heard);
            yield return Mine(PresenceModel.Preset, PresenceModel.PresetFor(Options.Shown, Options.Heard));
            yield return Mine(PresenceModel.Signal, 0);
            foreach (var name in new[] { WirenookSignals.Hidden, WirenookSignals.Spectral, WirenookSignals.Muted })
                yield return PresenceBuild.Own(name);
            foreach (var parameter in Selector.Parameters()) yield return parameter;
            foreach (var parameter in Backstage.Parameters()) yield return parameter;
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
        /// which the caller makes a submenu of: the presets asked for, each
        /// a switch that is lit while it is the one in force; "Custom", the
        /// two settings one by one, lit likewise; "Choose"; and "Signal",
        /// the cues. Eight entries with all five presets, which is as many
        /// as a menu holds.
        /// </summary>
        public void AddMenu(GameObject folder, IEnumerable<string> presets = null)
        {
            var wanted = presets != null ? new HashSet<string>(presets) : null;
            for (var index = 0; index < PresenceModel.Presets.Count; index++)
            {
                var preset = PresenceModel.Presets[index];
                var holder = folder.transform.Find("Menu " + preset.Label);
                if (wanted != null && !wanted.Contains(preset.Label))
                {
                    if (holder != null) UnityEngine.Object.DestroyImmediate(holder.gameObject);
                    continue;
                }

                var item = FeaturePrefab.Child(folder, "Menu " + preset.Label);
                FeaturePrefab.MenuToggle(item, preset.Label, PresetIcons[preset.Label], PresenceModel.Preset, index + 1);
                Local(item);
            }

            // Laid out differently once: the two settings each had a submenu here.
            foreach (var gone in new[] { "Menu Shown to", "Menu Heard by" })
            {
                var holder = folder.transform.Find(gone);
                if (holder != null) UnityEngine.Object.DestroyImmediate(holder.gameObject);
            }

            var custom = FeaturePrefab.Child(folder, "Menu Custom");
            FeaturePrefab.MenuFolder(custom, "Custom", "settings");
            void Choices(string says, string parameter, Dictionary<Reach, string> icons)
            {
                foreach (var reach in Reaches)
                {
                    var item = FeaturePrefab.Child(custom, "Menu " + says + " " + reach);
                    FeaturePrefab.MenuToggle(item, says + " " + ReachLabels[reach], icons[reach], parameter, (int)reach);
                    Local(item);
                }
            }

            Choices("Shown to", PresenceModel.Shown, ShownIcons);
            Choices("Heard by", PresenceModel.Heard, HeardIcons);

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

        private static readonly Dictionary<string, string> PresetIcons = new Dictionary<string, string>
        {
            { "Everyone", "seen" }, { "Ghost", "presence" }, { "Narrate", "megaphone" }, { "Whisper", "sound" }, { "Appear", "target" },
        };

        /// <summary>What the menu calls each reach. The people backstage are reached whichever it is, so it does not name them.</summary>
        private static readonly Dictionary<Reach, string> ReachLabels = new Dictionary<Reach, string>
        {
            { Reach.Everyone, "everyone" }, { Reach.Backstage, "no one" }, { Reach.Chosen, "the chosen" },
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
