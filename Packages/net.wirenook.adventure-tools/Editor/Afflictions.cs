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
    /// <summary>
    /// The tragedian's half of the affliction tracker: a hand that, while it
    /// is armed from the menu, gives or takes afflictions by touch. It is a
    /// tool of the kit, because whoever directs is the one who works a
    /// character's tracker (<see cref="Afflictions"/>).
    ///
    /// Armed, the pointing hand carries one contact sender and a red bead
    /// on the wrist that everyone sees, so that a character knows the hand
    /// coming toward them is that hand. Where it rests decides what it
    /// does; that is the tracker's side.
    ///
    /// Synced: one bit, armed.
    /// </summary>
    public sealed class AfflictTool : IStageTool
    {
        public static string Armed(string prefix) => prefix + "/Afflict";

        /// <summary>Metres across half of what the hand touches with.</summary>
        public const float Reach = 0.09f;

        private Transform _bead;
        private GameObject _touch;

        public void Things(StagePlan plan)
        {
        }

        public void Build(GameMaster kit)
        {
            var holder = kit.Child("Afflict");
            FeaturePrefab.AttachToBone(holder, kit.Pointer.Options.Hand);
            _bead = GameMasterBuild.Bone(holder, "Bead", Vector3.zero);
            // No axis of the hand bone is known here, so it is a shape with none: a ball about the wrist.
            kit.Solid.On(_bead).Colour("glow-red").Ball(Vector3.zero, 0.052f, 4, 8);

            _touch = GameMasterBuild.Bone(holder, "Touch", Vector3.zero).gameObject;
            var sender = FeaturePrefab.Ensure<VRCContactSender>(_touch);
            sender.shapeType = ContactBase.ShapeType.Sphere;
            sender.radius = Reach;
            sender.localOnly = false;
            sender.collisionTags = new List<string> { Afflictions.TouchTag };
            // On only while armed (Layers).
            _touch.SetActive(false);
        }

        public void Layers(GameMaster kit)
        {
            var fx = kit.Fx;
            var armed = Audience.WhenTrue(Armed(kit.Prefix));
            fx.Bool(Armed(kit.Prefix));
            kit.Stage.Show(fx, "Afflict Bead", new[] { kit.Path(_bead) }, armed.And(Presence.DrawnHere));
            var touchPath = kit.Path(_touch.transform);
            AnimationClip Touching(bool on) => fx.Clip(on ? "afflict armed" : "afflict resting", clip => clip.Active(touchPath, on));
            armed.Layer(fx, "Afflict Touch", Touching(true), Touching(false));
        }

        public void Menu(GameMaster kit)
        {
            kit.Parameters.Add(FeaturePrefab.SyncedBool(Armed(kit.Prefix)));
            var holder = kit.Child("Menu Afflict");
            FeaturePrefab.MenuToggle(holder, "Afflicting hand", "contacts", Armed(kit.Prefix));
            holder.transform.SetAsLastSibling();
        }
    }

    /// <summary>
    /// The affliction tracker: a drop-in for a character's avatar, in a
    /// game where a character can take three afflictions and is then out.
    /// Three marks float in a row over the wearer's head, facing the way
    /// the wearer faces, none to three of them filled; with all three one
    /// stroke is struck through the row. What each
    /// affliction was is not recorded: the marks are marks.
    ///
    /// It is worked by the tragedian, by touch (<see cref="AfflictTool"/>):
    ///
    ///   a hand resting on the character's body   adds one
    ///   a hand resting on the marks              takes one off
    ///   a hand kept on the marks                 takes them all off
    ///
    /// Each wants the hand to stay (<see cref="AfflictionModel.TouchSeconds"/>,
    /// <see cref="AfflictionModel.ClearSeconds"/>): a brush in passing is
    /// nothing. While a hand is on, the marks throb for everyone, so the
    /// tragedian sees the touch has been felt; when the count changes, a
    /// mark pops in or out with a sound heard from the character.
    ///
    /// The wearer's own menu can add, take off and clear as well, to put a
    /// mistake right; the rules of the game are not this package's.
    ///
    /// The two receivers run on the wearer's client alone and so count for
    /// nothing in the avatar's rank. Synced: four bits (shown, the count
    /// in two, a hand is on).
    /// </summary>
    public static class Afflictions
    {
        private const string Package = AdventureToolsBuild.Package;
        public const string Prefab = Package + "/Prefabs/Wirenook Afflictions.prefab";
        public const string Controller = Package + "/Generated/afflictions-fx.controller";
        public const string MeshPath = Package + "/Generated/afflictions.asset";
        public const string FeatureId = "afflictions";

        /// <summary>The tag a tragedian's hand sends and the tracker feels.</summary>
        public const string TouchTag = "Wirenook/Affliction";

        public const string Shown = "WN/Afflictions";
        public static string CountBit(int bit) => "WN/Afflictions/Bit" + bit;
        public const string HandOn = "WN/Afflictions/HandOn";

        // The wearer's client only.
        public const string MenuAdd = "WN/Afflictions/Add";
        public const string MenuTake = "WN/Afflictions/Take";
        public const string MenuClear = "WN/Afflictions/Clear";
        public const string BodyFelt = "WN/Afflictions/Body";
        public const string MarksFelt = "WN/Afflictions/Marks";
        private const string Command = "WN/Afflictions/Command";

        /// <summary>Metres above the head bone the marks float, and how far each is from the middle of them.</summary>
        public const float Height = 0.42f;
        public const float Spread = 0.085f;


        public static int SyncedBits => 2 + AfflictionModel.CountBits;

        [MenuItem("Tools/Wirenook/Adventure Tools/Rebuild Afflictions")]
        public static void Build()
        {
            FeaturePrefab.Edit(Prefab, root =>
            {
                // A component whose script has since moved or gone would stop the prefab saving.
                foreach (var child in root.GetComponentsInChildren<Transform>(true)) GameObjectUtility.RemoveMonoBehavioursWithMissingScript(child.gameObject);
                WirenookSounds.Source(root);

                // The marks follow the head and stay upright: an object of
                // the avatar's own frame is held on the head bone by its
                // position alone, and they float above that.
                var anchor = FeaturePrefab.Child(root, "Head Anchor");
                FeaturePrefab.AttachToBone(anchor, HumanBodyBones.Head);
                var marks = GameMasterBuild.Bone(root, "Marks", new Vector3(0f, 1.6f, 0f));
                var ride = FeaturePrefab.Ensure<VRCPositionConstraint>(marks.gameObject);
                ride.ClearSources();
                ride.AddSource(new VRCConstraintSource { SourceTransform = anchor.transform, Weight = 1f });
                ride.PositionOffset = Vector3.zero;
                ride.IsActive = true;
                ride.Locked = true;
                ride.FreezeToWorld = false;
                ride.RebakeOffsetsWhenUnfrozen = false;

                var ring = GameMasterBuild.Bone(marks.gameObject, "Ring", new Vector3(0f, Height, 0f));
                var outline = GameMasterBuild.Bone(ring.gameObject, "Outline", Vector3.zero);
                var struck = GameMasterBuild.Bone(ring.gameObject, "Out", Vector3.zero);
                var filled = new Transform[AfflictionModel.Most];

                // One flat row of three, facing the way the wearer faces. It
                // fills from the left as someone facing the wearer sees it.
                var mesh = new ShapeMesh(WirenookPalette.Uv);
                for (var mark = 0; mark < AfflictionModel.Most; mark++)
                {
                    var at = new Vector3(((AfflictionModel.Most - 1) * 0.5f - mark) * Spread, 0f, 0f);
                    // An empty mark: a thin square frame round where a full one sits.
                    mesh.On(outline).Colour("grey-light").At(at);
                    foreach (var side in new[] { -1f, 1f })
                    {
                        mesh.Box(new Vector3(side * 0.03f, 0f, 0f), new Vector3(0.007f, 0.067f, 0.007f));
                        mesh.Box(new Vector3(0f, side * 0.03f, 0f), new Vector3(0.067f, 0.007f, 0.007f));
                    }

                    // A full one: a square that fills the frame, a little thicker than it.
                    filled[mark] = GameMasterBuild.Bone(ring.gameObject, "Mark " + (mark + 1), at);
                    mesh.On(filled[mark]).Colour("glow-red").Box(Vector3.zero, new Vector3(0.048f, 0.048f, 0.014f));
                }

                // Out: one stroke through the whole row, thicker than the marks so it lies over them from either side.
                var row = (AfflictionModel.Most - 1) * Spread + 0.1f;
                mesh.On(struck).Colour("ink").At(Vector3.zero, Quaternion.Euler(0f, 0f, 8f))
                    .Box(Vector3.zero, new Vector3(row, 0.016f, 0.024f));

                var material = AssetDatabase.LoadAssetAtPath<Material>(WirenookMaterials.PathFor(WirenookMaterials.Solid));
                if (material == null) throw new System.InvalidOperationException("The shared material is missing; run Tools > Wirenook > Assets > Rebuild Materials.");
                var drawn = mesh.Build(root, "Afflictions Mesh", MeshPath, material);
                // An avatar that has these swatches on its own texture draws the marks from it, in its own material slot.
                FeaturePrefab.Ensure<WirenookPaletteDrawn>(drawn.gameObject);

                // Felt on the wearer's client only: where a tragedian's hand rests.
                var body = FeaturePrefab.Child(root, "Body Feel");
                FeaturePrefab.AttachToBone(body, HumanBodyBones.Chest);
                Receiver(body, 0.26f, BodyFelt);
                Receiver(GameMasterBuild.Bone(marks.gameObject, "Marks Feel", new Vector3(0f, Height, 0f)).gameObject, Spread + 0.07f, MarksFelt);

                var fx = ControllerBuilder.Rebuild(Controller);
                Layers(fx, root, ring, outline, struck, filled);
                fx.Save();

                FeaturePrefab.Merge(root, fx.Controller);
                FeaturePrefab.Parameters(root, Parameters().ToArray());
                FeaturePrefab.InstallMenu(root);
                FeaturePrefab.MenuFolder(root, "Afflictions", "contacts");
                FeaturePrefab.MenuToggle(FeaturePrefab.Child(root, "Menu Shown"), "Shown", "seen", Shown);
                root.transform.Find("Menu Shown").GetComponent<ModularAvatarMenuItem>().isSaved = true;
                foreach (var (name, label, icon, parameter) in new[]
                         {
                             ("Menu Add", "Add one", "drop", MenuAdd), ("Menu Take", "Take one off", "pick-up", MenuTake),
                             ("Menu Clear", "Clear", "reset", MenuClear),
                         })
                {
                    var holder = FeaturePrefab.Child(root, name);
                    FeaturePrefab.MenuButton(holder, label, icon, parameter);
                    GameMasterBuild.Local(holder);
                }

                FeaturePrefab.Describe(root, FeatureId, "Affliction tracker", "contacts", "afflictions", 40, joinAvatarMesh: true);
            });
            AssetDatabase.SaveAssets();
            Debug.Log("[adventure-tools] Rebuilt the affliction tracker.");
        }

        private static void Receiver(GameObject holder, float radius, string parameter)
        {
            var receiver = FeaturePrefab.Ensure<VRCContactReceiver>(holder);
            receiver.shapeType = ContactBase.ShapeType.Sphere;
            receiver.radius = radius;
            receiver.localOnly = true;
            receiver.allowSelf = false;
            receiver.allowOthers = true;
            receiver.collisionTags = new List<string> { TouchTag };
            receiver.receiverType = ContactReceiver.ReceiverType.Constant;
            receiver.parameter = parameter;
        }

        private static IEnumerable<ParameterConfig> Parameters()
        {
            yield return FeaturePrefab.SyncedBool(Shown, saved: true);
            for (var bit = 0; bit < AfflictionModel.CountBits; bit++) yield return FeaturePrefab.SyncedBool(CountBit(bit));
            yield return FeaturePrefab.SyncedBool(HandOn);
            foreach (var name in new[] { MenuAdd, MenuTake, MenuClear }) yield return GameMasterBuild.Mine(name, ParameterSyncType.Bool);
            foreach (var name in new[] { BodyFelt, MarksFelt, Command }) yield return GameMasterBuild.Own(name);
        }

        private static VRC_AvatarParameterDriver.Parameter Set(string name, float value) =>
            new VRC_AvatarParameterDriver.Parameter { type = VRC_AvatarParameterDriver.ChangeType.Set, name = name, value = value };

        private static void Drive(StateBuilder state, params VRC_AvatarParameterDriver.Parameter[] changes)
        {
            state.Behaviour<VRCAvatarParameterDriver>(driver =>
            {
                driver.localOnly = true;
                driver.parameters = changes.ToList();
            });
        }

        private const int Add = 1;
        private const int Take = 2;
        private const int Wipe = 3;

        private static void Layers(ControllerBuilder fx, GameObject root, Transform ring, Transform outline, Transform struck, Transform[] filled)
        {
            fx.Bool(Shown).Bool(HandOn).Bool(MenuAdd).Bool(MenuTake).Bool(MenuClear).Bool(BodyFelt).Bool(MarksFelt).Int(Command).Bool("IsLocal");
            for (var bit = 0; bit < AfflictionModel.CountBits; bit++) fx.Bool(CountBit(bit));

            // The count, kept on the wearer's client: a state for each
            // number, which writes its two bits as it is entered and lets
            // go of the command that brought it there. One command is one step.
            var counting = fx.Layer("Afflictions Count");
            var numbers = new StateBuilder[AfflictionModel.Most + 1];
            for (var count = 0; count <= AfflictionModel.Most; count++)
            {
                numbers[count] = counting.State("Has " + count);
                Drive(numbers[count], Set(CountBit(0), AfflictionModel.Bit(count, 0) ? 1f : 0f),
                    Set(CountBit(1), AfflictionModel.Bit(count, 1) ? 1f : 0f), Set(Command, 0f));
            }

            // The count is not kept across a change of avatar: a wearer who reloads starts from none.
            for (var count = 0; count <= AfflictionModel.Most; count++)
            {
                if (AfflictionModel.Added(count) != count) numbers[count].To(numbers[AfflictionModel.Added(count)]).IfTrue("IsLocal").Equal(Command, Add);
                if (AfflictionModel.Taken(count) != count) numbers[count].To(numbers[AfflictionModel.Taken(count)]).IfTrue("IsLocal").Equal(Command, Take);
                if (count != 0) numbers[count].To(numbers[0]).IfTrue("IsLocal").Equal(Command, Wipe);
            }

            // What asks for a step: the wearer's own menu, or a tragedian's
            // hand that has stayed long enough. Every way in waits for its
            // cause to be let go of before the next is heard.
            var asking = fx.Layer("Afflictions Ask");
            var idle = asking.State("Idle");
            Drive(idle, Set(HandOn, 0f));
            foreach (var (name, parameter, command) in new[] { ("Add", MenuAdd, Add), ("Take", MenuTake, Take), ("Clear", MenuClear, Wipe) })
            {
                var pressed = asking.State("Menu " + name);
                Drive(pressed, Set(Command, command));
                idle.To(pressed).IfTrue("IsLocal").IfTrue(parameter);
                pressed.To(idle).IfFalse(parameter);
            }

            var touch = fx.Clip("afflictions touch dwell", clip => clip.Hold(AfflictionModel.TouchSeconds));
            var longer = fx.Clip("afflictions clear dwell", clip => clip.Hold(AfflictionModel.ClearSeconds - AfflictionModel.TouchSeconds));

            var bodyDwell = asking.State("Body Dwell", touch);
            Drive(bodyDwell, Set(HandOn, 1f));
            var bodyDone = asking.State("Body Done");
            Drive(bodyDone, Set(Command, Add), Set(HandOn, 0f));
            idle.To(bodyDwell).IfTrue("IsLocal").IfTrue(Shown).IfTrue(BodyFelt).IfFalse(MarksFelt);
            bodyDwell.To(idle).IfFalse(BodyFelt);
            bodyDwell.To(bodyDone).AfterTime(1f);
            bodyDone.To(idle).IfFalse(BodyFelt);

            var marksDwell = asking.State("Marks Dwell", touch);
            Drive(marksDwell, Set(HandOn, 1f));
            var marksDone = asking.State("Marks Done", longer);
            Drive(marksDone, Set(Command, Take));
            var marksCleared = asking.State("Marks Cleared");
            Drive(marksCleared, Set(Command, Wipe), Set(HandOn, 0f));
            idle.To(marksDwell).IfTrue("IsLocal").IfTrue(Shown).IfTrue(MarksFelt);
            marksDwell.To(idle).IfFalse(MarksFelt);
            marksDwell.To(marksDone).AfterTime(1f);
            marksDone.To(idle).IfFalse(MarksFelt);
            marksDone.To(marksCleared).AfterTime(1f);
            marksCleared.To(idle).IfFalse(MarksFelt);

            // What everyone sees.
            var shown = Audience.WhenTrue(Shown).And(Presence.DrawnHere);
            fx.Declare(shown);
            var ringPath = FeaturePrefab.PathTo(root, ring);
            var outlinePath = FeaturePrefab.PathTo(root, outline);
            PopToggle.Layer(fx, "Afflictions Shown", outlinePath, on => on.For(shown), off => off.For(shown.Not()));

            // A hand is on: the frames throb.
            var felt = shown.And(Audience.WhenTrue(HandOn));
            var throb = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.2f, 1.35f), new Keyframe(0.4f, 1f));
            for (var key = 0; key < throb.length; key++) throb.SmoothTangents(key, 0f);
            var ringScale = fx.Clip("afflictions throb", clip =>
            {
                PopToggle.Scale(clip, ringPath, throb);
                clip.Loop();
            });
            var ringStill = fx.Clip("afflictions still", clip => PopToggle.Scale(clip, ringPath, AnimationCurve.Constant(0f, 1f / 60f, 1f)));
            felt.Layer(fx, "Afflictions Felt", ringScale, ringStill);

            // Each mark is filled once the count has come to it.
            var one = Audience.WhenTrue(CountBit(0)).Or(Audience.WhenTrue(CountBit(1)));
            var two = Audience.WhenTrue(CountBit(1));
            var three = Audience.WhenTrue(CountBit(0)).And(Audience.WhenTrue(CountBit(1)));
            var reached = new[] { one, two, three };
            var source = WirenookSounds.SourceName;
            for (var mark = 0; mark < AfflictionModel.Most; mark++)
            {
                var has = shown.And(reached[mark]);
                var states = PopToggle.Layer(fx, "Afflictions Mark " + (mark + 1), FeaturePrefab.PathTo(root, filled[mark]),
                    on => on.For(has), off => off.For(has.Not()));
                WirenookSounds.PlayOnEnter(states.Appear, source, "thud");
                WirenookSounds.PlayOnEnter(states.Disappear, source, "pop-out");
            }

            var isOut = shown.And(three);
            PopToggle.Layer(fx, "Afflictions Out", FeaturePrefab.PathTo(root, struck), on => on.For(isOut), off => off.For(isOut.Not()));
        }
    }
}
