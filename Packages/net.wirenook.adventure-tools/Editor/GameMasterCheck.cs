using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDK3.Dynamics.Contact.Components;
using Wirenook.AdventureTools.Core;
using Wirenook.Assets;
using Wirenook.Assets.Editor;
using Wirenook.SelectiveAnimation.Core;
using Wirenook.WorldSync.Core;
using Wirenook.WorldSync.Editor;
using Client = Wirenook.WorldSync.Editor.AnchorBusCheck.Client;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>
    /// Runs the game master's kit in the editor, as far as the editor can.
    /// The generated animator is played on copies of the prefab, one for the
    /// wearer's client and one for a viewer's, with what only VRChat does
    /// stood in for as world-sync's <see cref="AnchorBusCheck"/> stands in
    /// for it: parameter drivers are carried out, the bus's contact readings
    /// are worked out, and the synced parameters are copied across ten
    /// times a second.
    ///
    /// What it proves is the state machines, the blend trees and the
    /// shapes: that a thing set down is on show for a viewer only once the
    /// viewer knows where it stands, that the dice boards draw the numbers
    /// they are given, that each kind of viewer is shown what the settings
    /// say, that the key switches on the one sender chosen. It cannot prove
    /// that VRChat's raycasts, contacts, constraints, stations and drivers
    /// behave as stood in for here; nothing in this package has run in a
    /// client.
    /// </summary>
    public static class GameMasterCheck
    {
        private const string Prefix = "GM";
        private const string StagePrefix = Prefix + "/Stage";
        private const string BusPrefix = StagePrefix + "/Bus";
        private const float Step = AnchorBusCheck.Step;
        private const float NetworkSeconds = 0.1f;

        /// <summary>Seconds within which a thing must be on show for everyone after the click that sets it down.</summary>
        public const float ShownWithinSeconds = 3.5f;

        private static string On(string thing) => StagePrefix + "/" + thing.Replace(" ", "");
        private static string Placed(int slot) => BusPrefix + "/" + slot + "/Set";

        /// <returns>A report ending in "ok" or listing what failed.</returns>
        public static string Run()
        {
            var problems = new List<string>();
            var text = new StringBuilder();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameMasterBuild.KitPrefab);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(GameMasterBuild.KitController);
            if (prefab == null || controller == null) return "FAILED\n  missing " + GameMasterBuild.KitPrefab + " or " + GameMasterBuild.KitController;

            var plan = new StagePlan();
            foreach (var tool in GameMasterBuild.Kit()) tool.Things(plan);
            var things = plan.Things.Select((thing, index) => (thing.name, slot: index + 1, thing.atFeet)).ToList();

            var bus = AnchorBusCheck.Run(GameMasterBuild.KitPrefab, GameMasterBuild.KitController, BusPrefix, things.Count,
                StagePrefix + "/Place", StagePrefix + "/Clear", StagePrefix + "/Air",
                wanted: things.Select(thing => StagePrefix + "/" + thing.name.Replace(" ", "")).ToArray());
            text.AppendLine("The bus (" + things.Count + " slots): " + bus.TrimEnd().Split('\n').Last().Trim());
            if (!bus.TrimEnd().EndsWith("ok", StringComparison.Ordinal)) problems.Add("The bus fails its own check:\n" + bus);

            Structure(prefab, text, problems);
            SettingDown(prefab, controller, things, text, problems);
            Turning(prefab, controller, things, text, problems);
            Pausing(prefab, controller, text, problems);
            Blocking(prefab, controller, text, problems);
            AtADesk(prefab, controller, things, text, problems);
            Dice(prefab, controller, text, problems);
            Audiences(prefab, controller, things, text, problems);
            Key(prefab, controller, text, problems);
            ButtonAndPortal(prefab, controller, text, problems);
            return text + (problems.Count == 0 ? "ok" : "FAILED\n  " + string.Join("\n  ", problems.Distinct()));
        }

        private static int Bits(IEnumerable<ParameterConfig> parameters)
        {
            return parameters.Where(parameter => !parameter.localOnly && parameter.syncType != ParameterSyncType.NotSynced)
                .Sum(parameter => parameter.syncType == ParameterSyncType.Bool ? 1 : 8);
        }

        /// <summary>What the prefab carries, counted, and the marks that say what a mobile build and an invisible wearer leave alone.</summary>
        private static void Structure(GameObject prefab, StringBuilder text, List<string> problems)
        {
            var declared = prefab.GetComponentsInChildren<ModularAvatarParameters>(true).SelectMany(component => component.parameters).ToList();
            var contacts = prefab.GetComponentsInChildren<ContactBase>(true);
            var counted = contacts.Count(contact => !contact.localOnly);
            var raycasts = prefab.GetComponentsInChildren<VRCRaycast>(true).Length;
            var stations = prefab.GetComponentsInChildren<VRCStation>(true).Length;
            var sources = prefab.GetComponentsInChildren<AudioSource>(true).Length;
            var constraints = prefab.GetComponentsInChildren<VRCConstraintBase>(true).Length;
            var meshes = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            text.AppendLine("Carries: " + Bits(declared) + " synced bits, " + counted + " contacts that count (" + (contacts.Length - counted) +
                            " local-only), " + raycasts + " raycast, " + stations + " station, " + sources + " audio sources, " + constraints +
                            " constraints, " + meshes.Sum(mesh => mesh.sharedMesh.triangles.Length / 3) + " triangles in " +
                            meshes.Sum(mesh => mesh.sharedMaterials.Length) + " slots of its own meshes");

            // Whose the triangles are, by the bone that carries them.
            foreach (var mesh in meshes)
            {
                var triangles = mesh.sharedMesh.triangles;
                var weights = mesh.sharedMesh.boneWeights;
                var counts = new SortedDictionary<string, int>();
                for (var corner = 0; corner < triangles.Length; corner += 3)
                {
                    var path = AnimationUtility.CalculateTransformPath(mesh.bones[weights[triangles[corner]].boneIndex0], prefab.transform);
                    var tool = path.StartsWith("Pointer/", StringComparison.Ordinal) || path.StartsWith("Dot", StringComparison.Ordinal) ? "pointer"
                        : path.StartsWith("Stage/Zone", StringComparison.Ordinal) ? "zones"
                        : path.StartsWith("Stage/Pause", StringComparison.Ordinal) ? "pause"
                        : path.StartsWith("Stage/Door", StringComparison.Ordinal) || path.StartsWith("Stage/Exit", StringComparison.Ordinal) ? "portal"
                        : path.StartsWith("Dice/", StringComparison.Ordinal) ? "dice"
                        : path.StartsWith("Key/", StringComparison.Ordinal) ? "key"
                        : "stage";
                    counts[tool] = counts.TryGetValue(tool, out var known) ? known + 1 : 1;
                }

                text.AppendLine("  " + mesh.name + ": " + string.Join(", ", counts.Select(pair => pair.Key + " " + pair.Value)) + " triangles");
            }

            if (raycasts != 1) problems.Add("The kit has " + raycasts + " raycasts; the pointer and the stage share one.");
            if (stations != 1) problems.Add("The kit has " + stations + " stations; the portal is one.");
            if (counted != KeyModel.Traits.Count + 1)
                problems.Add("The kit has " + counted + " contacts that count for rank; the key's " + KeyModel.Traits.Count +
                             " senders and one receiver are all there should be.");
            if (prefab.GetComponentsInChildren<WirenookHandClaim>(true).Length > 0)
                problems.Add("Something in the kit still takes a hand's pose for a button: setting down is done with a push now, not a fist.");

            foreach (var name in new[] { GameMaster.SolidName, GameMaster.EffectsName, GameMaster.LateName })
            {
                var holder = prefab.transform.Find(name);
                if (holder == null || holder.GetComponent<WirenookApart>() == null)
                    problems.Add(name + " is not marked as standing apart from the wearer's figure: an invisible game master would take their zones with them.");
            }

            foreach (var name in new[] { GameMaster.EffectsName, GameMaster.LateName })
            {
                var effects = prefab.transform.Find(name);
                if (effects != null && effects.GetComponent<WirenookPcOnly>() == null)
                    problems.Add(name + " is drawn with shaders of this package's own and is not marked PC-only.");
            }
            // Android and iOS allow eight contacts at Medium, and the avatar has others: the kit brings none.
            var everywhere = contacts.Where(contact => !contact.localOnly && contact.GetComponentInParent<WirenookPcOnly>(true) == null).ToList();
            if (everywhere.Count > 0)
                problems.Add(everywhere.Count + " contacts count for rank on Android and iOS (" + string.Join(", ", everywhere.Select(contact => contact.name)) +
                             "); none should.");
            if (prefab.transform.Find("Afflict") != null || prefab.transform.Find("Menu Afflict") != null)
                problems.Add("The afflicting hand, cut on 2026-11-28, is still in the kit.");

            foreach (var mesh in meshes)
            {
                var bones = mesh.bones;
                if (bones.Any(bone => bone == null)) problems.Add(mesh.name + " has a bone that is gone.");
                // A mobile build takes PC-only objects away; a bone of the mesh every platform draws must not be among them.
                if (mesh.name == GameMaster.SolidName)
                    foreach (var bone in bones.Where(bone => bone != null && bone.GetComponentInParent<WirenookPcOnly>(true) != null))
                        problems.Add(GameMaster.SolidName + " is skinned to " + bone.name + ", which mobile builds leave out.");
                var vertices = mesh.sharedMesh.vertices;
                if (vertices.Any(vertex => float.IsNaN(vertex.x) || float.IsInfinity(vertex.x)))
                    problems.Add(mesh.name + " has vertices that are not numbers: it was bound to a bone of no size.");
            }
        }

        private static float Size(Client client, string path)
        {
            var found = client.Instance.transform.Find(path);
            if (found == null) throw new InvalidOperationException("The kit has no object at " + path + ".");
            return found.lossyScale.x / Mathf.Max(client.Instance.transform.lossyScale.x, 1e-6f);
        }

        /// <summary>
        /// The whole of setting something down, with a viewer who is there
        /// throughout, one who arrives late, a second setting-down of the
        /// same thing, a thing put down at the wearer's feet, the switch
        /// that takes a thing away and brings it back, and clearing.
        /// </summary>
        private static void SettingDown(GameObject prefab, AnimatorController controller,
            List<(string name, int slot, bool atFeet)> things, StringBuilder text, List<string> problems)
        {
            var grid = new WorldGrid(512f);
            var allowed = grid.Resolution * Mathf.Sqrt(3f) * 1.05f + 512f * 4e-6f;
            var synced = things.Select(thing => On(thing.name)).ToList();
            string aim = StagePrefix + "/Aim", now = StagePrefix + "/Now", push = StagePrefix + "/Push", clear = StagePrefix + "/Clear";

            var zone = things.First(thing => !thing.atFeet);
            var feet = things.FirstOrDefault(thing => thing.atFeet);
            var zoneBone = "Stage/" + zone.name;

            using (var wearer = new Client(prefab, controller, BusPrefix, true, false))
            using (var viewer = new Client(prefab, controller, BusPrefix, false, false))
            {
                wearer.AlsoSynced.AddRange(synced);
                viewer.AlsoSynced.AddRange(synced);
                var viewers = new List<Client> { viewer };
                var sinceSync = 0f;

                void Frame()
                {
                    wearer.Advance(grid);
                    sinceSync += Step;
                    var arrives = sinceSync >= NetworkSeconds;
                    if (arrives) sinceSync = 0f;
                    foreach (var other in viewers)
                    {
                        if (arrives) other.Receive(wearer);
                        other.Ease(false);
                        other.Advance(grid);
                    }
                }

                void Run(float seconds)
                {
                    for (var elapsed = 0f; elapsed < seconds; elapsed += Step) Frame();
                }

                bool Shown(Client client, string thing) => Size(client, "Stage/" + thing) > 0.5f;
                bool Hidden(Client client, string thing) => Size(client, "Stage/" + thing) < 0.01f;

                // Sets a thing down at a spot and waits for it to be on show.
                // Throughout, a viewer who is shown the thing must be shown it
                // where it stood before, or where it stands now: never anywhere else.
                float SetDown((string name, int slot, bool atFeet) thing, Vector3 spot, Vector3? before, Action click, Action release)
                {
                    wearer.Cursor = spot;
                    click();
                    var elapsed = 0f;
                    var released = false;
                    while (elapsed < 8f && !(wearer.Animator.GetBool(On(thing.name)) && elapsed > 0.3f))
                    {
                        Frame();
                        elapsed += Step;
                        if (!released && elapsed >= 0.2f)
                        {
                            release();
                            released = true;
                        }

                        foreach (var other in viewers)
                        {
                            if (!Shown(other, thing.name)) continue;
                            var at = other.Pose(thing.slot).position;
                            var old = before.HasValue && (at - before.Value).magnitude <= allowed;
                            if (!old && (at - spot).magnitude > allowed)
                                problems.Add("A viewer was shown " + thing.name + " at " + at + " while it was being set down at " + spot + ".");
                        }
                    }

                    if (!wearer.Animator.GetBool(On(thing.name)))
                        problems.Add(thing.name + " was not on show " + elapsed.ToString("0.0") + " s after it was set down.");
                    return elapsed;
                }

                // Aiming: the wearer alone sees the thing, the mark, the button and the beam it is aimed with. It is nobody else's business.
                const string beam = "Pointer/Hand/Grip/Ray/Beam";
                float Beam(Client client) => client.Instance.transform.Find(beam).localScale.z;
                wearer.Animator.SetBool(Prefix + "/Finger/Ray" + VRCRaycast.PARAM_HIT, true);
                wearer.Animator.SetFloat(Prefix + "/Finger/Ray" + VRCRaycast.PARAM_RATIO, 0.2f);
                // A fist is nothing now: a hand that happens to be one sets nothing down.
                wearer.Animator.SetInteger("GestureRight", 1);
                wearer.Animator.SetInteger(aim, zone.slot);
                Run(0.6f);
                if (!Shown(wearer, "Mark") || !Shown(wearer, zone.name) || !Shown(wearer, "Button"))
                    problems.Add("The wearer does not see the mark, the thing or the button while aiming.");
                if (!Hidden(viewer, "Mark") || !Hidden(viewer, zone.name) || !Hidden(viewer, "Button"))
                    problems.Add("A viewer sees the mark, the thing or the button while the wearer is still aiming.");
                if (wearer.State("Stage Hologram") != "Thing " + zone.slot)
                    problems.Add("The thing being aimed is not drawn as a hologram for the wearer (Stage Hologram is in " + wearer.State("Stage Hologram") + ").");
                if (viewer.State("Stage Hologram") != "None") problems.Add("A viewer draws a hologram of the thing being aimed.");
                // At a desk there are no hands to push the button with.
                wearer.Animator.SetInteger("VRMode", 0);
                Run(0.4f);
                if (!Hidden(wearer, "Button")) problems.Add("The button is out for a wearer at a desk.");
                wearer.Animator.SetInteger("VRMode", 1);
                Run(0.4f);
                if (!Shown(wearer, "Button")) problems.Add("The button does not come back when the wearer is in VR again.");
                if (Beam(wearer) < 1f) problems.Add("The wearer has no beam to aim with.");
                if (Beam(viewer) > 0.001f) problems.Add("A viewer is shown the beam the wearer aims with.");
                Run(1f);
                if (wearer.Animator.GetInteger(aim) != zone.slot || wearer.Animator.GetBool(On(zone.name)))
                    problems.Add("A fist set the thing down; only the button should.");
                wearer.Animator.SetInteger("GestureRight", 0);

                var first = new Vector3(3.2f, 1.5f, -7.8f);
                var took = SetDown(zone, first, null, () => wearer.Animator.SetFloat(push, 0.9f), () => wearer.Animator.SetFloat(push, 0f));
                Run(1f);
                text.AppendLine("Set down with the button: on show for everyone " + took.ToString("0.0") + " s after the press");
                if (took > ShownWithinSeconds) problems.Add("A thing took " + took.ToString("0.0") + " s to be on show; " + ShownWithinSeconds + " is the most it should.");
                if (wearer.Animator.GetInteger(aim) != 0) problems.Add("Setting a thing down did not end the aiming.");
                if (Shown(wearer, "Button")) problems.Add("The button is still out after the thing was set down.");
                if (!Shown(viewer, zone.name) || (viewer.Pose(zone.slot).position - first).magnitude > allowed)
                    problems.Add("A viewer who was there does not have " + zone.name + " where it was set down.");
                if (Shown(wearer, "Mark")) problems.Add("The mark is still out after the thing was set down.");

                // A hand that is already in the button when the aiming begins presses nothing until it has been taken out.
                var second = new Vector3(-120.4f, 36.7f, 88.9f);
                wearer.Animator.SetFloat(push, 0.9f);
                wearer.Animator.SetInteger(aim, zone.slot);
                Run(1.2f);
                if (wearer.Animator.GetInteger(aim) != zone.slot || !wearer.Animator.GetBool(On(zone.name)))
                    problems.Add("A hand that was in the button before the aiming began set the thing down.");
                // A graze is not a press either.
                wearer.Animator.SetFloat(push, 0f);
                Run(0.4f);
                wearer.Animator.SetFloat(push, 0.4f);
                Run(0.6f);
                if (wearer.Animator.GetInteger(aim) != zone.slot) problems.Add("A hand that only grazed the button set the thing down.");
                wearer.Animator.SetFloat(push, 0f);
                Run(0.2f);

                // Again, somewhere else: nobody may be shown it anywhere in between.
                took = SetDown(zone, second, first, () => wearer.Animator.SetFloat(push, 0.9f), () => wearer.Animator.SetFloat(push, 0f));
                Run(1f);
                text.AppendLine("Moved with the button: on show again " + took.ToString("0.0") + " s after the press");
                if (!Shown(viewer, zone.name) || (viewer.Pose(zone.slot).position - second).magnitude > allowed)
                    problems.Add("A viewer does not have " + zone.name + " where it was moved to.");

                // At the wearer's feet, at one press.
                var third = new Vector3(12.75f, 0f, 44.1f);
                if (feet.name != null)
                {
                    took = SetDown(feet, third, null, () => wearer.Animator.SetInteger(now, feet.slot), () => wearer.Animator.SetInteger(now, 0));
                    Run(1f);
                    text.AppendLine(feet.name + ", at the wearer's feet: on show " + took.ToString("0.0") + " s after the press");
                    if (took > ShownWithinSeconds) problems.Add(feet.name + " took " + took.ToString("0.0") + " s to be on show.");
                    if (!Shown(viewer, feet.name) || (viewer.Pose(feet.slot).position - third).magnitude > allowed)
                        problems.Add("A viewer does not have " + feet.name + " where the wearer stood.");
                }

                // Someone who arrives now has it all within a round of the bus.
                using (var late = new Client(prefab, controller, BusPrefix, false, false))
                {
                    late.AlsoSynced.AddRange(synced);
                    viewers.Add(late);
                    var round = things.Count * (AnchorBus.LoadSeconds + AnchorBus.AirSeconds + AnchorBus.GapSeconds);
                    var arrived = -1f;
                    for (var elapsed = 0f; elapsed < 2f * round + 2f; elapsed += Step)
                    {
                        Frame();
                        if (Shown(late, zone.name) && (late.Pose(zone.slot).position - second).magnitude > allowed)
                            problems.Add("A late arrival was shown " + zone.name + " in the wrong place.");
                        var whole = Shown(late, zone.name) && (feet.name == null || Shown(late, feet.name));
                        if (arrived < 0f && whole) arrived = elapsed;
                    }

                    text.AppendLine("A late arrival has everything after " + arrived.ToString("0.0") + " s (one round of the bus is " + round.ToString("0.0") + " s)");
                    if (arrived < 0f || arrived > round + 1.5f) problems.Add("A late arrival did not have everything within a round of the bus.");
                    viewers.Remove(late);
                }

                // The switch: off takes it away, on brings it back where it stood.
                wearer.Animator.SetBool(On(zone.name), false);
                Run(0.6f);
                if (!Hidden(viewer, zone.name)) problems.Add("Switching " + zone.name + " off did not take it away for a viewer.");
                wearer.Animator.SetBool(On(zone.name), true);
                Run(0.6f);
                if (!Shown(viewer, zone.name) || (viewer.Pose(zone.slot).position - second).magnitude > allowed)
                    problems.Add("Switching " + zone.name + " back on did not bring it back where it stood.");

                // Clearing.
                wearer.Animator.SetBool(clear, true);
                Run(0.3f);
                wearer.Animator.SetBool(clear, false);
                Run(1f);
                var left = things.Count(thing => viewer.Animator.GetBool(On(thing.name)) || !Hidden(viewer, thing.name));
                text.AppendLine("Cleared: a viewer has " + left + " things left");
                if (left > 0) problems.Add("After a clear, a viewer still has " + left + " things on show.");
            }
        }

        /// <summary>
        /// Which way a thing faces: the turn of the wrist turns the thing
        /// being aimed twice as far, and the heading a thing is set down
        /// with is the one every client turns it to.
        /// </summary>
        private static void Turning(GameObject prefab, AnimatorController controller,
            List<(string name, int slot, bool atFeet)> things, StringBuilder text, List<string> problems)
        {
            var grid = new WorldGrid(512f);
            string aim = StagePrefix + "/Aim", push = StagePrefix + "/Push";
            var zone = things.First(thing => !thing.atFeet);
            var synced = things.Select(thing => On(thing.name)).ToList();
            using (var wearer = new Client(prefab, controller, BusPrefix, true, false))
            using (var viewer = new Client(prefab, controller, BusPrefix, false, false))
            {
                wearer.AlsoSynced.AddRange(synced);
                viewer.AlsoSynced.AddRange(synced);
                var sinceSync = 0f;
                void Run(float seconds)
                {
                    for (var elapsed = 0f; elapsed < seconds; elapsed += Step)
                    {
                        wearer.Advance(grid);
                        sinceSync += Step;
                        if (sinceSync >= NetworkSeconds)
                        {
                            sinceSync = 0f;
                            viewer.Receive(wearer);
                        }

                        viewer.Ease(false);
                        viewer.Advance(grid);
                    }
                }

                // The wrist. What the hand reads is "up" as it lies across the hand, however long: only its direction counts.
                var turn = wearer.Instance.transform.Find(TurnPath);
                var resting = viewer.Instance.transform.Find(TurnPath);
                wearer.Animator.SetInteger(aim, zone.slot);
                var worst = 0f;
                foreach (var degrees in new[] { 0f, 20f, 45f, 90f, 133f, 180f, -90f, -45f, -160f })
                {
                    foreach (var length in new[] { 0.45f, 0.2f })
                    {
                        var x = Mathf.Sin(degrees * Mathf.Deg2Rad) * length;
                        var y = Mathf.Cos(degrees * Mathf.Deg2Rad) * length;
                        wearer.Animator.SetFloat(StagePrefix + "/Roll_SenderLocalPositionX", x);
                        wearer.Animator.SetFloat(StagePrefix + "/Roll_SenderLocalPositionY", y);
                        Run(0.1f);
                        worst = Mathf.Max(worst, Mathf.Abs(Mathf.DeltaAngle(turn.localEulerAngles.y, Stage.TurnFor(x, y))));
                    }
                }

                if (worst > 2f) problems.Add("The turn of the wrist turns the thing being aimed up to " + worst.ToString("0.0") + " degrees off twice its own turn.");
                if (Quaternion.Angle(resting.localRotation, Quaternion.identity) > 0.01f) problems.Add("A viewer's copy of the turn does not rest unturned.");
                // Thumb up, either hand: the thing faces the wearer.
                foreach (var side in new[] { 1f, -1f })
                    if (Mathf.Abs(Mathf.DeltaAngle(Stage.TurnFor(side, 0f), 180f)) > 0.01f)
                        problems.Add("A hand held thumb up should turn the thing to face its wearer.");

                // The heading it is set down with, for everyone.
                var heading = 123f;
                wearer.Cursor = new Vector3(4f, 0f, 9f);
                wearer.CursorYaw = heading;
                wearer.Animator.SetFloat(push, 0.9f);
                Run(0.2f);
                wearer.Animator.SetFloat(push, 0f);
                Run(ShownWithinSeconds + 1f);
                var own = Mathf.Abs(Mathf.DeltaAngle(AnchorBusCheck.Yaw(wearer, zone.slot), heading));
                var seen = Mathf.Abs(Mathf.DeltaAngle(AnchorBusCheck.Yaw(viewer, zone.slot), heading));
                if (own > AnchorBusCheck.HeadingAllowed || seen > AnchorBusCheck.HeadingAllowed)
                    problems.Add("A thing set down facing " + heading + " degrees faces " + own.ToString("0.0") + " off that for the wearer and " +
                                 seen.ToString("0.0") + " for a viewer.");
                text.AppendLine("Facing: the wrist's turn is doubled to within " + worst.ToString("0.0") + " degrees; a thing set down facing " + heading +
                                " degrees is within " + own.ToString("0.0") + " for the wearer and " + seen.ToString("0.0") + " for a viewer");
            }
        }

        /// <summary>
        /// The pause: its dial runs over its own, larger scale; its dark
        /// comes on with it and stays; its notice comes up, and has gone
        /// again a few seconds later without the pause ending.
        /// </summary>
        private static void Pausing(GameObject prefab, AnimatorController controller, StringBuilder text, List<string> problems)
        {
            var grid = new WorldGrid(512f);
            var plan = new StagePlan();
            foreach (var tool in GameMasterBuild.Kit()) tool.Things(plan);
            var slot = plan.Things.ToList().FindIndex(thing => thing.name == PauseTool.ThingName) + 1;
            using (var viewer = new Client(prefab, controller, BusPrefix, false, false))
            {
                var effects = viewer.Instance.transform.Find(GameMaster.LateName).GetComponent<SkinnedMeshRenderer>();
                float Property(string name)
                {
                    var block = new MaterialPropertyBlock();
                    effects.GetPropertyBlock(block);
                    return block.HasFloat(name) ? block.GetFloat(name) : 0f;
                }

                void Run(float seconds)
                {
                    for (var elapsed = 0f; elapsed < seconds; elapsed += Step) viewer.Advance(grid);
                }

                var value = BusPrefix + "/" + slot + "/Value";
                foreach (var (amount, metres) in new[] { (0f, PauseModel.SmallestRadius), (PauseModel.RestingAmount, 12f), (1f, PauseModel.LargestRadius) })
                {
                    viewer.Animator.SetFloat(value, amount);
                    Run(0.1f);
                    // Its own scale: the pause is not on show yet, and what holds it rests at nothing.
                    var size = viewer.Instance.transform.Find("Stage/" + PauseTool.ThingName + "/Size").localScale.x;
                    if (Mathf.Abs(size - metres) > metres * 0.01f)
                        problems.Add("A pause with its dial at " + amount.ToString("0.00") + " is " + size.ToString("0.0") + " m in radius; it should be " + metres + ".");
                }

                viewer.Animator.SetFloat(value, PauseModel.RestingAmount);
                viewer.Animator.SetBool(Placed(slot), true);
                viewer.Animator.SetBool(On(PauseTool.ThingName), true);
                Run(0.6f);
                var coming = Property("_Dark");
                Run(0.4f + PauseTool.DarkSeconds);
                var dark = Property("_Dark");
                var told = Property("_Show");
                var radius = Property("_Radius");
                var sign = Property("_Billboard");
                Run(PauseModel.NoticeSeconds + PauseModel.NoticeFadeSeconds + 0.5f - PauseTool.DarkSeconds);
                var later = Property("_Show");
                var still = Property("_Dark");
                Run(5f);
                if (dark < 0.99f || still < 0.99f) problems.Add("The dark of a pause is at " + dark.ToString("0.00") + " " + (1f + PauseTool.DarkSeconds) + " s in and " + still.ToString("0.00") + " later; it should come on and stay.");
                if (coming > 0.9f) problems.Add("The dark of a pause is at " + coming.ToString("0.00") + " 0.6 s in; it should come on over " + PauseTool.DarkSeconds + " s.");
                if (sign < 0.99f) problems.Add("The sign for those outside a pause is at " + sign.ToString("0.00") + " while it lasts.");
                if (Mathf.Abs(radius - 12f) > 0.2f) problems.Add("The shaders are told a pause of 12 m is " + radius.ToString("0.0") + " m.");
                if (told < 0.99f) problems.Add("The notice of a pause is not up a second after it begins.");
                if (later > 0.01f || Property("_Show") > 0.01f) problems.Add("The notice of a pause is still up " + (PauseModel.NoticeSeconds + PauseModel.NoticeFadeSeconds + 0.5f) + " s after it began.");
                viewer.Animator.SetBool(On(PauseTool.ThingName), false);
                Run(1f);
                if (Property("_Dark") > 0.01f) problems.Add("The dark of a pause outlasts the pause.");
                if (Property("_Billboard") > 0.01f) problems.Add("The sign for those outside a pause outlasts the pause.");
                text.AppendLine("Pause: " + PauseModel.SmallestRadius + " to " + PauseModel.LargestRadius + " m, resting at 12; the dark comes on over " + PauseTool.DarkSeconds +
                                " s (" + coming.ToString("0.00") + " at 0.6 s) and stays for as long as it lasts, the sign for those outside likewise, and the notice has gone after " +
                                (PauseModel.NoticeSeconds + PauseModel.NoticeFadeSeconds) + " s");
            }
        }

        /// <summary>
        /// Block obnoxious effects: switched on, it fades in over its time on
        /// a viewer's client and its bounds open; switched off, it fades out
        /// and they close; flicked off and on, it never jumps.
        /// </summary>
        /// <summary>The most colour (spread between a pixel's channels) the effect blocker may leave in anything: a full red comes to 0.04.</summary>
        private const float ColourLeft = 0.1f;

        private static void Blocking(GameObject prefab, AnimatorController controller, StringBuilder text, List<string> problems)
        {
            var grid = new WorldGrid(512f);
            using (var viewer = new Client(prefab, controller, BusPrefix, false, false))
            {
                var holder = viewer.Instance.transform.Find(BlockerTool.RendererName);
                var cover = holder != null ? holder.GetComponent<SkinnedMeshRenderer>() : null;
                var reach = viewer.Instance.transform.Find("Blocker Reach");
                if (cover == null || reach == null)
                {
                    problems.Add("The kit has no " + BlockerTool.RendererName + ".");
                    return;
                }

                var copyHolder = viewer.Instance.transform.Find(BlockerTool.CopyName);
                var copy = copyHolder != null ? copyHolder.GetComponent<SkinnedMeshRenderer>() : null;
                if (copy == null)
                {
                    problems.Add("The kit has no " + BlockerTool.CopyName + ": the cover would have no copy of the screen from before the effects.");
                    return;
                }

                var restingReach = reach.localScale;
                foreach (var (part, queue, order) in new[] { (copy, BlockerTool.GrabQueue, 0), (cover, BlockerTool.CoverQueue, BlockerTool.CoverOrder) })
                {
                    if (part.GetComponent<WirenookApart>() == null) problems.Add(part.name + " is not marked apart from the figure; hiding the wearer would hide it.");
                    if (part.GetComponent<WirenookPcOnly>() == null) problems.Add(part.name + " uses a shader of this package's own and is not marked PC-only.");
                    var queues = part.sharedMaterials.Select(material => material.renderQueue).ToArray();
                    if (!queues.SequenceEqual(new[] { queue }))
                        problems.Add(part.name + "'s materials are at render queues " + string.Join(", ", queues) + "; it should have one, at " + queue + ".");
                    if (part.sortingOrder != order)
                        problems.Add(part.name + " has sorting order " + part.sortingOrder + "; it should be " + order + ", or the copy is taken late or the cover drawn early.");
                    // The wearer's own client bounds the mesh by its vertices: they have to reach every eye covered.
                    reach.localScale = Vector3.one;
                    var baked = new Mesh();
                    part.BakeMesh(baked, true);
                    var extent = baked.bounds.extents;
                    UnityEngine.Object.DestroyImmediate(baked);
                    reach.localScale = restingReach;
                    if (Mathf.Min(extent.x, extent.y, extent.z) < BlockerTool.Radius)
                        problems.Add(part.name + "'s vertices reach " + extent.ToString("0.0") + " m; the wearer's own client, which bounds the mesh by them, would not draw it.");
                }

                // What stays as it is with the blocker on is drawn after the cover.
                var lateHolder = viewer.Instance.transform.Find(GameMaster.LateName);
                var late = lateHolder != null ? lateHolder.GetComponent<SkinnedMeshRenderer>() : null;
                if (late == null || late.sortingOrder <= BlockerTool.CoverOrder)
                    problems.Add(GameMaster.LateName + " is not drawn after the effect blocker's cover: a pause's dark and its sign would be covered.");
                else if (!late.sharedMaterials.Any(material => material != null && AssetDatabase.GetAssetPath(material) == GameMasterBuild.DarkMaterial))
                    problems.Add("The pause's dark is not on " + GameMaster.LateName + "; the effect blocker would cover it.");
                // Zones and the pause's dark are drawn into the copy or kept out from under the cover.
                var tint = AssetDatabase.LoadAssetAtPath<Material>(GameMasterBuild.TintMaterial);
                if (tint != null && tint.renderQueue >= BlockerTool.GrabQueue)
                    problems.Add("The zones are drawn at render queue " + tint.renderQueue + ", after the effect blocker takes its copy; it would cover them.");

                float Fade()
                {
                    var block = new MaterialPropertyBlock();
                    cover.GetPropertyBlock(block);
                    return block.HasFloat("_Fade") ? block.GetFloat("_Fade") : 0f;
                }

                var previous = 0f;
                var biggest = 0f;
                void Run(float seconds)
                {
                    for (var elapsed = 0f; elapsed < seconds; elapsed += Step)
                    {
                        viewer.Advance(grid);
                        var now = Fade();
                        biggest = Mathf.Max(biggest, Mathf.Abs(now - previous));
                        previous = now;
                    }
                }

                var on = BlockerTool.On(Prefix);
                Run(0.5f);
                var resting = Fade();
                var restingScale = reach.localScale.x;
                var uncovered = BlockerPicture.Take(viewer.Instance);
                viewer.Animator.SetBool(on, true);
                Run(0.6f);
                var coming = Fade();
                Run(BlockerTool.FadeSeconds);
                var full = Fade();
                var openScale = reach.localScale.x;
                var covered = BlockerPicture.Take(viewer.Instance);
                viewer.Animator.SetBool(on, false);
                Run(0.6f);
                var going = Fade();
                // Flicked on again while it is still going: it finishes going first, then comes back.
                viewer.Animator.SetBool(on, true);
                Run(BlockerTool.FadeSeconds * 2f + 0.5f);
                var back = Fade();
                viewer.Animator.SetBool(on, false);
                Run(BlockerTool.FadeSeconds + 0.5f);
                var gone = Fade();
                var closedScale = reach.localScale.x;

                if (resting > 0.001f || restingScale > 0.01f) problems.Add("The effect blocker is not at rest before it is switched on (fade " + resting.ToString("0.00") + ", scale " + restingScale.ToString("0.000") + ").");
                if (coming < 0.05f || coming > 0.95f) problems.Add("The effect blocker is at " + coming.ToString("0.00") + " 0.6 s after it is switched on; it should be on its way in.");
                if (full < 0.99f || Mathf.Abs(openScale - 1f) > 0.01f) problems.Add("The effect blocker is at " + full.ToString("0.00") + " (scale " + openScale.ToString("0.00") + ") once its fade is done.");
                if (going < 0.05f || going > 0.95f) problems.Add("The effect blocker is at " + going.ToString("0.00") + " 0.6 s after it is switched off; it should be on its way out.");
                if (back < 0.99f) problems.Add("The effect blocker, flicked off and on again, is at " + back.ToString("0.00") + "; it should be back on.");
                if (gone > 0.001f || closedScale > 0.01f) problems.Add("The effect blocker is not back at rest after it is switched off (fade " + gone.ToString("0.00") + ", scale " + closedScale.ToString("0.000") + ").");
                // A jump is a change much larger than a fade makes in one step of the check.
                var largestStep = Step / BlockerTool.FadeSeconds * 2.5f;
                if (biggest > largestStep) problems.Add("The effect blocker jumped by " + biggest.ToString("0.00") + " in one step; it should only ever fade.");
                text.AppendLine("Effect blocker: fades in over " + BlockerTool.FadeSeconds + " s (" + coming.ToString("0.00") + " at 0.6 s) and out likewise (" + going.ToString("0.00") +
                                " at 0.6 s), largest step " + biggest.ToString("0.000") + "; flicked off and on, it finishes going first, then comes back");

                // The picture: red things of the kinds other avatars are made of, with it off and with it on.
                for (var thing = 0; thing < covered.Count; thing++)
                {
                    if (uncovered[thing].colour < 0.3f)
                        problems.Add("The effect blocker's picture cannot tell: " + uncovered[thing].what + " has colour " + uncovered[thing].colour.ToString("0.00") + " with the blocker off.");
                    if (covered[thing].colour > ColourLeft)
                        problems.Add("The effect blocker leaves " + covered[thing].what + " in colour (" + covered[thing].colour.ToString("0.00") + " of " + uncovered[thing].colour.ToString("0.00") + ").");
                }

                if (!covered.Any(thing => thing.what.Contains("lilToon")))
                    text.AppendLine("Effect blocker: lilToon is not in this project, so its materials were not in the picture");
                text.AppendLine("Effect blocker, colour left with it on (of what there was with it off): " +
                                string.Join("; ", covered.Select((thing, index) => thing.what + " " + thing.colour.ToString("0.00") + " (" + uncovered[index].colour.ToString("0.00") + ")")));
            }
        }

        /// <summary>The turn the wrist gives, under the twist the dial gives.</summary>
        private const string TwistPath = "Bus/World/Turn Base/Twist";
        private const string TurnPath = TwistPath + "/Turn";
        private const string RayPath = "Pointer/Hand/Grip/Ray";

        /// <summary>
        /// What a kit has to be made of to serve a wearer at a desk as well
        /// as one in VR, for the plain kit and any kit built from it: the
        /// ray's two homes, and "Set down" on every page a thing is aimed
        /// from, last on it, on a page of no more than eight.
        /// </summary>
        /// <returns>The pages, counted, for a report.</returns>
        public static string DeskParts(GameObject prefab, List<string> problems)
        {
            // The ray: on the fingertip, turned as the hand is, with the eyes as the other source of both.
            var ray = prefab.transform.Find(RayPath);
            var eyes = prefab.transform.Find("Pointer/Head/Eyes");
            var tip = prefab.transform.Find("Pointer/Finger/Tip");
            bool Held(VRCConstraintBase constraint, Transform inVr) =>
                constraint != null && constraint.IsActive && constraint.Locked && constraint.Sources.Count == 2 &&
                constraint.Sources[0].SourceTransform == inVr && constraint.Sources[1].SourceTransform == eyes &&
                Mathf.Approximately(constraint.Sources[0].Weight, 1f) && Mathf.Approximately(constraint.Sources[1].Weight, 0f);
            if (ray == null || eyes == null || tip == null)
            {
                problems.Add("The pointer has no ray, no fingertip or no eyes to point from at a desk.");
                return "";
            }

            if (!Held(ray.GetComponent<VRCPositionConstraint>(), tip) || !Held(ray.GetComponent<VRCRotationConstraint>(), ray.parent))
                problems.Add("The ray does not rest on the fingertip, turned as the hand is, with the eyes as what it goes to at a desk.");
            if (ray.localPosition != Vector3.zero || ray.localRotation != Quaternion.identity)
                problems.Add("The ray does not rest unturned on the grip: in VR it has to point exactly as the hand does.");
            var mount = eyes.parent.GetComponent<ModularAvatarBoneProxy>();
            if (mount == null || mount.boneReference != HumanBodyBones.Head || !string.IsNullOrEmpty(mount.subPath))
                problems.Add("The eyes the ray leaves from at a desk are not mounted on the head by a bone proxy, which is what a rig with a free head redirects.");

            // The menu: "Set down" on every page a thing is aimed from, after what was there, and no page over VRChat's eight.
            string aim = StagePrefix + "/Aim", set = StagePrefix + "/Set", dial = StagePrefix + "/Dial";
            var items = prefab.GetComponentsInChildren<ModularAvatarMenuItem>(true);
            bool Sets(ModularAvatarMenuItem item) => item.Control.parameter != null && item.Control.parameter.name == set;
            bool Dials(ModularAvatarMenuItem item) => item.Control.subParameters != null && item.Control.subParameters.Any(sub => sub.name == dial);
            var pages = items.Where(item => item.Control.parameter != null && item.Control.parameter.name == aim)
                .Select(item => item.transform.parent).Distinct().ToList();
            var dials = 0;
            foreach (var page in pages)
            {
                var entries = page.Cast<Transform>().Select(child => child.GetComponent<ModularAvatarMenuItem>()).Where(item => item != null).ToList();
                var at = entries.FindIndex(Sets);
                if (at < 0)
                {
                    problems.Add("The page \"" + page.name + "\" aims a thing and has no \"Set down\": a wearer at a desk could not put it down from there.");
                    continue;
                }

                if (entries.Count(Sets) != 1 || entries.Count(Dials) > 1) problems.Add("The page \"" + page.name + "\" has \"Set down\" or the dial twice.");
                var after = entries.Skip(at + 1).ToList();
                if (after.Count > 1 || (after.Count == 1 && !Dials(after[0])))
                    problems.Add("On the page \"" + page.name + "\", \"Set down\" and its dial are not the last entries: what a wearer in VR had there has moved.");
                if (entries.Count > 8) problems.Add("The page \"" + page.name + "\" has " + entries.Count + " entries; past eight the menu makes a second page of them.");
                dials += entries.Count(Dials);
            }

            if (items.Where(Sets).Any(item => !pages.Contains(item.transform.parent)) || items.Where(Dials).Any(item => !pages.Contains(item.transform.parent)))
                problems.Add("\"Set down\" or its dial is on a page nothing is aimed from.");

            return pages.Count + " pages a thing is aimed from (" + dials + " with the dial), none over eight entries";
        }

        /// <summary>
        /// One kit for a headset and a desk, told apart by VRChat's VRMode,
        /// which every copy of the avatar is told about its wearer.
        ///
        /// At a desk (what the kit built for a desk alone did, until
        /// 2026-12-11): the ray leaves from between the eyes, for the
        /// wearer and for a viewer; there is no button; no hand is read,
        /// neither a wrist for the turn nor one in the button's place for a
        /// press; the thing faces the wearer and the dial turns it once
        /// round from there; "Set down" places it, on the page it is aimed
        /// from.
        ///
        /// In VR: all of it is as it is without a desk in the world (the
        /// rest of this check plays that), the dial turns on top of the
        /// wrist and "Set down" presses too.
        /// </summary>
        private static void AtADesk(GameObject prefab, AnimatorController controller,
            List<(string name, int slot, bool atFeet)> things, StringBuilder text, List<string> problems)
        {
            var parts = DeskParts(prefab, problems);
            if (parts.Length == 0) return;
            string aim = StagePrefix + "/Aim", set = StagePrefix + "/Set", dial = StagePrefix + "/Dial", push = StagePrefix + "/Push";

            var grid = new WorldGrid(512f);
            var free = things.Where(thing => !thing.atFeet).ToList();
            var zone = free[0];
            var other = free[free.Count - 1];
            var synced = things.Select(thing => On(thing.name)).ToList();
            using (var wearer = new Client(prefab, controller, BusPrefix, true, false))
            using (var viewer = new Client(prefab, controller, BusPrefix, false, false))
            {
                wearer.AlsoSynced.AddRange(synced);
                viewer.AlsoSynced.AddRange(synced);
                // VRChat tells every copy of an avatar whether its wearer is in VR.
                viewer.AlsoSynced.Add("VRMode");
                var sinceSync = 0f;
                void Run(float seconds)
                {
                    for (var elapsed = 0f; elapsed < seconds; elapsed += Step)
                    {
                        wearer.Advance(grid);
                        sinceSync += Step;
                        if (sinceSync >= NetworkSeconds)
                        {
                            sinceSync = 0f;
                            viewer.Receive(wearer);
                        }

                        viewer.Ease(false);
                        viewer.Advance(grid);
                    }
                }

                // Where a client's ray is held: 1 on the hand, 0 on the eyes, and anything else is neither.
                float OnHand(Client client)
                {
                    var held = client.Instance.transform.Find(RayPath);
                    var place = held.GetComponent<VRCPositionConstraint>();
                    var turned = held.GetComponent<VRCRotationConstraint>();
                    var hand = place.Sources[0].Weight;
                    var same = Mathf.Approximately(hand, turned.Sources[0].Weight) && Mathf.Approximately(place.Sources[1].Weight, 1f - hand) &&
                               Mathf.Approximately(turned.Sources[1].Weight, 1f - hand);
                    return same ? hand : -1f;
                }

                float Facing(Client client)
                {
                    var twist = client.Instance.transform.Find(TwistPath);
                    var turn = client.Instance.transform.Find(TurnPath);
                    return (twist.localRotation * turn.localRotation).eulerAngles.y;
                }

                bool Shown(Client client, string thing) => Size(client, "Stage/" + thing) > 0.5f;
                bool Hidden(Client client, string thing) => Size(client, "Stage/" + thing) < 0.01f;
                void Wrist(float degrees)
                {
                    wearer.Animator.SetFloat(StagePrefix + "/Roll_SenderLocalPositionX", Mathf.Sin(degrees * Mathf.Deg2Rad) * 0.45f);
                    wearer.Animator.SetFloat(StagePrefix + "/Roll_SenderLocalPositionY", Mathf.Cos(degrees * Mathf.Deg2Rad) * 0.45f);
                }

                // In VR, wearer and viewer: the hand.
                Run(0.3f);
                if (!Mathf.Approximately(OnHand(wearer), 1f) || !Mathf.Approximately(OnHand(viewer), 1f))
                    problems.Add("In VR the ray is not on the hand (the wearer's " + OnHand(wearer) + ", a viewer's " + OnHand(viewer) + ").");

                // At a desk, wearer and viewer: the eyes.
                wearer.Animator.SetInteger("VRMode", 0);
                Run(0.3f);
                if (!Mathf.Approximately(OnHand(wearer), 0f)) problems.Add("At a desk the wearer's ray is not on the eyes (" + OnHand(wearer) + ").");
                if (!Mathf.Approximately(OnHand(viewer), 0f)) problems.Add("A viewer of a wearer at a desk casts the laser from the hand, not the eyes (" + OnHand(viewer) + ").");

                // Aiming. The hand hangs turned any way it likes.
                Wrist(70f);
                wearer.Animator.SetFloat(dial, 0f);
                wearer.Animator.SetBool(Prefix + "/Finger/Ray" + VRCRaycast.PARAM_HIT, true);
                wearer.Animator.SetInteger(aim, zone.slot);
                Run(0.6f);
                var rest = Facing(wearer);
                wearer.Animator.SetFloat(dial, 0.25f);
                Run(0.2f);
                var quarter = Facing(wearer);
                if (Mathf.Abs(Mathf.DeltaAngle(rest, 180f)) > 0.5f || Mathf.Abs(Mathf.DeltaAngle(quarter, 270f)) > 0.5f)
                    problems.Add("At a desk the dial should turn the thing from facing its wearer once round, whatever the hand does; it gives " +
                                 rest.ToString("0") + " and " + quarter.ToString("0") + " degrees.");
                if (!Hidden(wearer, "Button")) problems.Add("The button is out for a wearer at a desk.");
                if (!Shown(wearer, "Mark") || !Shown(wearer, zone.name)) problems.Add("A wearer at a desk does not see the mark or the thing while aiming.");
                if (!Hidden(viewer, "Mark") || !Hidden(viewer, zone.name)) problems.Add("A viewer sees the mark or the thing while a wearer at a desk is still aiming.");
                // An emote brings the other hand to where the button would be, as a push in VR would, and leaves it there.
                wearer.Animator.SetFloat(push, 0.9f);
                Run(1.2f);
                if (wearer.Animator.GetInteger(aim) != zone.slot || wearer.Animator.GetBool(On(zone.name)))
                    problems.Add("At a desk a hand where the button would be set the thing down; only the menu should.");

                // "Set down", with the hand still there.
                var spot = new Vector3(-6f, 0f, 2f);
                wearer.Cursor = spot;
                wearer.Animator.SetBool(set, true);
                Run(0.2f);
                wearer.Animator.SetBool(set, false);
                Run(ShownWithinSeconds + 1f);
                if (!wearer.Animator.GetBool(On(zone.name)) || (wearer.Pose(zone.slot).position - spot).magnitude > 0.05f)
                    problems.Add("At a desk, \"Set down\" in the menu did not set the thing down.");
                if (!Shown(viewer, zone.name) || (viewer.Pose(zone.slot).position - spot).magnitude > 0.05f)
                    problems.Add("A viewer does not have what a wearer at a desk set down where it was set down.");
                if (wearer.Animator.GetInteger(aim) != 0) problems.Add("At a desk, setting a thing down did not end the aiming.");

                // And the next thing, though the hand never left.
                var next = new Vector3(8f, 0f, -3f);
                wearer.Cursor = next;
                wearer.Animator.SetInteger(aim, other.slot);
                Run(0.6f);
                wearer.Animator.SetBool(set, true);
                Run(0.2f);
                wearer.Animator.SetBool(set, false);
                Run(ShownWithinSeconds + 1f);
                if (!wearer.Animator.GetBool(On(other.name)) || (wearer.Pose(other.slot).position - next).magnitude > 0.05f)
                    problems.Add("At a desk, a second thing could not be set down while a hand hung where the button would be.");
                wearer.Animator.SetFloat(push, 0f);

                // Back in VR: the hand again, the wrist's turn with the dial on top of it, the button, and "Set down" as another way to press.
                wearer.Animator.SetInteger("VRMode", 1);
                wearer.Animator.SetInteger(aim, zone.slot);
                Run(0.6f);
                if (!Mathf.Approximately(OnHand(wearer), 1f) || !Mathf.Approximately(OnHand(viewer), 1f))
                    problems.Add("Back in VR the ray is not on the hand again (the wearer's " + OnHand(wearer) + ", a viewer's " + OnHand(viewer) + ").");
                var onTop = Facing(wearer);
                wearer.Animator.SetFloat(dial, 0f);
                Run(0.2f);
                var wristAlone = Facing(wearer);
                if (Mathf.Abs(Mathf.DeltaAngle(wristAlone, Stage.TurnFor(Mathf.Sin(70f * Mathf.Deg2Rad), Mathf.Cos(70f * Mathf.Deg2Rad)))) > 2f)
                    problems.Add("In VR, with the dial at rest, the thing is not turned as the wrist turns it (" + wristAlone.ToString("0") + " degrees).");
                if (Mathf.Abs(Mathf.DeltaAngle(onTop, wristAlone + 90f)) > 2f)
                    problems.Add("In VR the dial should turn the thing on top of the wrist; a quarter of it gives " + Mathf.DeltaAngle(wristAlone, onTop).ToString("0") + " degrees.");
                if (!Shown(wearer, "Button")) problems.Add("The button does not come back when the wearer is in VR again.");
                var third = new Vector3(1f, 0f, 14f);
                wearer.Cursor = third;
                wearer.Animator.SetBool(set, true);
                Run(0.2f);
                wearer.Animator.SetBool(set, false);
                Run(ShownWithinSeconds + 1f);
                if (!wearer.Animator.GetBool(On(zone.name)) || (wearer.Pose(zone.slot).position - third).magnitude > 0.05f)
                    problems.Add("In VR, \"Set down\" in the menu did not set the thing down.");

                text.AppendLine("At a desk (VRMode 0), on the same kit: the ray from the eyes for the wearer and a viewer; no button, and no hand read for a turn or a press; " +
                                "facing the wearer, turned by the dial; set down from the menu on each of the " + parts +
                                ". In VR the dial turns on top of the wrist and \"Set down\" presses too");
            }
        }

        private static float Weight(Client client, string blendshape)
        {
            var mesh = client.Instance.transform.Find(GameMaster.SolidName).GetComponent<SkinnedMeshRenderer>();
            var index = mesh.sharedMesh.GetBlendShapeIndex(blendshape);
            if (index < 0) throw new InvalidOperationException("The kit's mesh has no blendshape " + blendshape + ".");
            return mesh.GetBlendShapeWeight(index);
        }

        /// <summary>
        /// The boards draw the numbers they are given, for every pair of
        /// numbers two dice can show; each roll says what it should and
        /// nothing else; and a throw draws numbers the roll can come to.
        /// </summary>
        private static void Dice(GameObject prefab, AnimatorController controller, StringBuilder text, List<string> problems)
        {
            var grid = new WorldGrid(512f);
            var kind = Enumerable.Range(0, DiceModel.KindBits).Select(bit => DiceTool.Kind(Prefix, bit)).ToArray();
            using (var viewer = new Client(prefab, controller, BusPrefix, false, false))
            {
                void Say(Roll roll, int first, int second)
                {
                    viewer.Animator.SetFloat(DiceTool.First(Prefix), first);
                    viewer.Animator.SetFloat(DiceTool.Second(Prefix), second);
                    for (var bit = 0; bit < kind.Length; bit++) viewer.Animator.SetBool(kind[bit], DiceModel.Bit(roll, bit));
                    // A frame for the sums, a frame for the numerals to be read at them, and one to spare.
                    viewer.Run(4 * Step, grid);
                }

                void Numeral(string number, int value, string what)
                {
                    foreach (var tens in new[] { true, false })
                    foreach (var stroke in DiceModel.Strokes)
                    {
                        var gone = Weight(viewer, DiceTool.Stroke(number, tens, stroke)) > 50f;
                        if (gone == DiceModel.Drawn(value, tens, stroke))
                            problems.Add(what + ": the " + (tens ? "tens" : "ones") + " of " + number + " has stroke " + stroke + (gone ? " missing" : " drawn") + " for " + value + ".");
                    }
                }

                var pairs = 0;
                for (var first = 1; first <= DiceModel.MaxFace; first++)
                {
                    for (var second = 1; second <= DiceModel.MaxFace; second++)
                    {
                        Say(Roll.TwoD20, first, second);
                        var what = "2d20 of " + first + " and " + second;
                        Numeral("big", first + second, what);
                        Numeral("a", first, what);
                        Numeral("b", second, what);
                        pairs++;
                        // One wrong pair is enough to say so.
                        if (problems.Count > 20) break;
                    }
                }

                for (var face = 1; face <= DiceModel.MaxFace; face++)
                {
                    Say(Roll.D20, face, 0);
                    Numeral("big", face, "1d20 of " + face);
                    Numeral("a", 0, "1d20 of " + face);
                    Numeral("b", 0, "1d20 of " + face);
                }

                void Words(Roll roll, int first, int second, params string[] shown)
                {
                    Say(roll, first, second);
                    foreach (var word in new[] { "heads", "tails", "d6", "d20", "plus" })
                    {
                        var gone = Weight(viewer, DiceTool.Word(word)) > 50f;
                        if (gone == shown.Contains(word))
                            problems.Add(DiceModel.Label(roll) + " of " + first + ": \"" + word + "\" is " + (gone ? "missing" : "shown") + ".");
                    }
                }

                Words(Roll.Coin, 1, 0, "heads");
                Numeral("big", 0, "a coin");
                Words(Roll.Coin, 2, 0, "tails");
                Numeral("big", 0, "a coin");
                Words(Roll.D6, 4, 0, "d6");
                Words(Roll.TwoD6, 4, 2, "d6", "plus");
                Words(Roll.D20, 13, 0, "d20");
                Words(Roll.TwoD20, 13, 7, "d20", "plus");
                text.AppendLine("Dice: the boards draw all " + pairs + " pairs of two d20, every d20, and each roll's words");
            }

            using (var wearer = new Client(prefab, controller, BusPrefix, true, false))
            {
                var seen = new Dictionary<Roll, HashSet<int>>();
                foreach (var roll in DiceModel.Rolls)
                {
                    seen[roll] = new HashSet<int>();
                    for (var again = 0; again < 40; again++)
                    {
                        wearer.Animator.SetInteger(DiceTool.Throw(Prefix), (int)roll);
                        wearer.Run(0.2f, grid);
                        wearer.Animator.SetInteger(DiceTool.Throw(Prefix), 0);
                        wearer.Run(DiceTool.BetweenSeconds + 0.3f, grid);
                        var said = DiceModel.FromBits(wearer.Animator.GetBool(kind[0]), wearer.Animator.GetBool(kind[1]), wearer.Animator.GetBool(kind[2]));
                        var first = Mathf.RoundToInt(wearer.Animator.GetFloat(DiceTool.First(Prefix)));
                        var second = Mathf.RoundToInt(wearer.Animator.GetFloat(DiceTool.Second(Prefix)));
                        var faces = DiceModel.Faces(roll);
                        if (said != roll) problems.Add("A throw of " + DiceModel.Label(roll) + " said it was " + DiceModel.Label(said) + ".");
                        if (first < 1 || first > faces) problems.Add(DiceModel.Label(roll) + " came to " + first + ".");
                        if (DiceModel.Dice(roll) == 2 ? second < 1 || second > faces : second != 0)
                            problems.Add(DiceModel.Label(roll) + " gave its second die " + second + ".");
                        seen[roll].Add(first);
                    }

                    // Forty throws that only ever show one face would not be dice.
                    if (seen[roll].Count < 2) problems.Add(DiceModel.Label(roll) + " came up the same forty times running.");
                }

                wearer.Animator.SetInteger(DiceTool.Throw(Prefix), DiceTool.TakeDown);
                wearer.Run(0.3f, grid);
                wearer.Animator.SetInteger(DiceTool.Throw(Prefix), 0);
                wearer.Run(0.3f, grid);
                if (kind.Any(bit => wearer.Animator.GetBool(bit))) problems.Add("\"Take it down\" left a roll up.");
                text.AppendLine("Dice: forty throws of each roll came to numbers the roll can show (" +
                                string.Join(", ", seen.Select(pair => DiceModel.Label(pair.Key) + " showed " + pair.Value.Count + " faces")) + ")");
            }
        }

        /// <summary>Who is shown what: the dice boards, a zone that is for backstage only, the light on the finger.</summary>
        private static void Audiences(GameObject prefab, AnimatorController controller,
            List<(string name, int slot, bool atFeet)> things, StringBuilder text, List<string> problems)
        {
            var grid = new WorldGrid(512f);
            var member = PresenceModel.ViewerWho;
            var kinds = new[] { (name: "the wearer", local: true, backstage: false), (name: "someone backstage", local: false, backstage: true), (name: "a stranger", local: false, backstage: false) };
            var zone = things.First(thing => !thing.atFeet);
            var cases = 0;
            foreach (var who in kinds)
            {
                using (var client = new Client(prefab, controller, BusPrefix, who.local, false))
                {
                    client.Animator.SetFloat(member, who.backstage ? PresenceModel.LevelValue(1) : 0f);
                    void Expect(string path, bool shown, string what)
                    {
                        cases++;
                        var size = Size(client, path);
                        if (shown ? size < 0.5f : size > 0.01f) problems.Add(what + ": " + who.name + (shown ? " is not shown it." : " is shown it."));
                    }

                    foreach (var secret in new[] { false, true })
                    foreach (var share in new[] { false, true })
                    {
                        client.Animator.SetBool(DiceTool.Secret(Prefix), secret);
                        client.Animator.SetBool(DiceTool.Share(Prefix), share);
                        client.Animator.SetBool(DiceTool.Kind(Prefix, 2), true);
                        client.Run(0.6f, grid);
                        var what = "A roll " + (secret ? "in secret" : "for everyone") + (share ? ", shared backstage" : "");
                        Expect("Dice/Public", !who.local && (!secret || (share && who.backstage)), what + ", the board over the head");
                        Expect("Dice/Private", who.local, what + ", the wearer's own board");
                        client.Animator.SetBool(DiceTool.Kind(Prefix, 2), false);
                        client.Run(0.4f, grid);
                    }

                    foreach (var backstageOnly in new[] { false, true })
                    {
                        client.Animator.SetBool(On(zone.name), true);
                        client.Animator.SetBool(Placed(zone.slot), true);
                        client.Animator.SetBool(ZoneTool.BackstageOnly(Prefix, 1), backstageOnly);
                        client.Run(0.6f, grid);
                        Expect("Stage/" + zone.name, !backstageOnly || who.local || who.backstage, "A zone " + (backstageOnly ? "for backstage only" : "for everyone"));
                        client.Animator.SetBool(On(zone.name), false);
                        client.Run(0.4f, grid);
                    }

                    // The light: by the switch, by the gesture where that is on, and not where the wearer is not drawn.
                    const string tip = "Pointer/Finger/Tip";
                    string light = Prefix + "/Finger", gestures = light + "/Gestures";
                    void Light(bool byMenu, bool byGesture, bool pointing, bool hidden, bool lit)
                    {
                        client.Animator.SetBool(light, byMenu);
                        client.Animator.SetBool(gestures, byGesture);
                        client.Animator.SetInteger("GestureRight", pointing ? 3 : 0);
                        client.Animator.SetFloat(WirenookSignals.Hidden, hidden ? 1f : 0f);
                        client.Run(0.6f, grid);
                        Expect(tip, lit, "The finger light" + (byMenu ? ", switched on" : "") + (byGesture ? ", gestures on" : "") +
                                         (pointing ? ", pointing" : "") + (hidden ? ", the wearer not drawn here" : ""));
                    }

                    Light(false, true, false, false, false);
                    Light(true, false, false, false, true);
                    Light(false, true, true, false, true);
                    Light(false, false, true, false, false);
                    Light(true, true, true, true, false);
                    Light(false, false, false, false, false);
                }
            }

            text.AppendLine("Audiences: " + cases + " cases of who is shown what, for the wearer, someone backstage and a stranger");
        }

        /// <summary>
        /// The button floats over the wrist of the pointing hand, and the
        /// portal lets go of its traveller every few seconds.
        /// </summary>
        private static void ButtonAndPortal(GameObject prefab, AnimatorController controller, StringBuilder text, List<string> problems)
        {
            var button = prefab.transform.Find("Stage/Button");
            var ray = prefab.GetComponentsInChildren<VRC.SDK3.Dynamics.Contact.Components.VRCContactReceiver>(true).FirstOrDefault(receiver => receiver.name == "Roll Receiver");
            var follow = button != null ? button.GetComponent<VRC.SDK3.Dynamics.Constraint.Components.VRCPositionConstraint>() : null;
            var wrist = ray != null ? ray.transform.parent.parent.parent : null;
            if (follow == null || follow.Sources.Count != 1 || wrist == null || follow.Sources[0].SourceTransform != wrist)
                problems.Add("The button does not follow the wrist of the pointing hand.");
            else if (button.Find("Face") == null || button.Find("Face/Press") == null)
                problems.Add("The button has no face over the wrist to press.");

            var station = prefab.GetComponentsInChildren<VRCStation>(true).FirstOrDefault();
            var layer = controller.layers.FirstOrDefault(candidate => candidate.name == "Portal Eject");
            var clip = layer?.stateMachine.defaultState?.motion as AnimationClip;
            var binding = clip == null || station == null ? null
                : AnimationUtility.GetCurveBindings(clip).Where(candidate => candidate.propertyName == "m_IsActive" && candidate.path.EndsWith(station.name, StringComparison.Ordinal))
                    .Select(candidate => (EditorCurveBinding?)candidate).FirstOrDefault();
            if (binding == null || !clip.isLooping || clip.length > PortalTool.EjectSeconds + 0.01f)
            {
                problems.Add("The portal never lets go of its traveller: no looping clip switches its station off.");
            }
            else
            {
                var curve = AnimationUtility.GetEditorCurve(clip, binding.Value);
                var off = Enumerable.Range(0, 200).Select(step => step * clip.length / 200f).Count(time => curve.Evaluate(time) < 0.5f) / 200f * clip.length;
                if (off < 0.1f || off > 0.5f) problems.Add("The portal's station is off for " + off.ToString("0.00") + " s of every " + clip.length + "; it should be a moment.");
                text.AppendLine("Button: follows the pointing hand's wrist. Portal: lets go every " + clip.length + " s, the station off for " + off.ToString("0.00") + " s");
            }
        }

        /// <summary>The key: the one sender chosen is on and no other, its family's stone shows, and a pip shows for each trait felt.</summary>
        private static void Key(GameObject prefab, AnimatorController controller, StringBuilder text, List<string> problems)
        {
            var grid = new WorldGrid(512f);
            var traits = KeyModel.Traits;
            using (var client = new Client(prefab, controller, BusPrefix, false, false))
            {
                var senders = client.Instance.GetComponentsInChildren<VRCContactSender>(true).Where(sender => !sender.localOnly).ToList();
                client.Animator.SetBool(KeyTool.Out(Prefix), true);
                for (var chosen = 0; chosen <= traits.Count; chosen++)
                {
                    client.Animator.SetInteger(KeyTool.Trait(Prefix), chosen);
                    client.Run(0.3f, grid);
                    var on = senders.Where(sender => sender.enabled && sender.gameObject.activeInHierarchy).Select(sender => sender.collisionTags.Single()).ToList();
                    var wanted = chosen == 0 ? new List<string>() : new List<string> { traits[chosen - 1].Tag };
                    if (!on.SequenceEqual(wanted))
                        problems.Add("With trait " + chosen + " chosen the key sends [" + string.Join(", ", on) + "], not [" + string.Join(", ", wanted) + "].");
                    foreach (var family in KeyModel.Families)
                    {
                        var gone = Weight(client, KeyTool.Stone(family)) > 50f;
                        if (gone == (chosen != 0 && traits[chosen - 1].Family == family))
                            problems.Add("With trait " + chosen + " chosen the stone of " + family + " is " + (gone ? "missing" : "shown") + ".");
                    }
                }

                var receiver = client.Instance.GetComponentsInChildren<VRCContactReceiver>(true).FirstOrDefault(candidate => candidate.name == "Feel");
                if (receiver == null) problems.Add("The key has no receiver to feel with.");
                else if (!receiver.gameObject.activeInHierarchy) problems.Add("The key does not feel while it is out.");
                // A contact grows and shrinks with what carries it: the key's
                // must not ride its body, which pops in and out and is shrunk
                // to nothing where the wearer is not drawn.
                var body = client.Instance.transform.Find("Key/Mount/Grip/Body");
                if (body != null && senders.Concat<Component>(receiver != null ? new[] { receiver } : new Component[0]).Any(contact => contact.transform.IsChildOf(body)))
                    problems.Add("The key's contacts ride its body, which is scaled as it is shown and hidden.");

                client.Animator.SetBool(KeyTool.Out(Prefix), false);
                client.Run(0.3f, grid);
                if (senders.Any(sender => sender.gameObject.activeInHierarchy)) problems.Add("The key still sends after it is put away.");
                if (receiver != null && receiver.gameObject.activeInHierarchy) problems.Add("The key still feels after it is put away.");

                client.Animator.SetBool(KeyTool.Out(Prefix), true);
                for (var felt = 0; felt < traits.Count; felt++)
                {
                    for (var index = 0; index < traits.Count; index++)
                        client.Animator.SetFloat(KeyTool.Feels(Prefix, traits[index].Tag), index == felt || index == (felt + 7) % traits.Count ? 1f : 0f);
                    client.Run(4 * Step, grid);
                    for (var index = 0; index < traits.Count; index++)
                    {
                        var gone = Weight(client, KeyTool.Pip(traits[index].Tag)) > 50f;
                        var wanted = index == felt || index == (felt + 7) % traits.Count;
                        if (gone == wanted) problems.Add("Feeling " + traits[felt].Tag + ": the pip of " + traits[index].Tag + " is " + (gone ? "missing" : "shown") + ".");
                    }
                }

                text.AppendLine("Key: each of " + traits.Count + " traits switches on its own sender and no other, it feels only while out, its contacts keep their size, and each pip follows its trait");
            }
        }
    }
}
