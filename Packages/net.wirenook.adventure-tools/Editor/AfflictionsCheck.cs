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
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDKBase;
using Wirenook.AdventureTools.Core;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>
    /// Runs the affliction tracker in the editor, as far as the editor can:
    /// the generated animator on two copies of the prefab, the wearer's and
    /// a viewer's, with the parameter drivers carried out here and the
    /// synced bits copied across. The two receivers are stood in for by
    /// setting what they would say. It proves the counting and the dwell,
    /// not that a tragedian's hand is felt.
    /// </summary>
    public static class AfflictionsCheck
    {
        private const float Step = 0.02f;

        private sealed class Copy : IDisposable
        {
            public readonly GameObject Instance;
            public readonly Animator Animator;
            private readonly bool _local;
            private readonly List<Dictionary<int, AnimatorState>> _states = new List<Dictionary<int, AnimatorState>>();
            private readonly int[] _current;

            public Copy(GameObject prefab, AnimatorController controller, bool local)
            {
                _local = local;
                Instance = UnityEngine.Object.Instantiate(prefab);
                Animator = Instance.AddComponent<Animator>();
                Animator.runtimeAnimatorController = controller;
                Animator.Rebind();
                Animator.SetBool("IsLocal", local);
                foreach (var layer in controller.layers)
                    _states.Add(layer.stateMachine.states.ToDictionary(state => Animator.StringToHash(layer.name + "." + state.state.name), state => state.state));
                _current = new int[controller.layers.Length];
                Animator.Update(0f);
            }

            public void Advance()
            {
                Animator.Update(Step);
                for (var layer = 0; layer < _current.Length; layer++)
                {
                    var now = Animator.GetCurrentAnimatorStateInfo(layer).fullPathHash;
                    if (now == _current[layer]) continue;
                    _current[layer] = now;
                    if (!_states[layer].TryGetValue(now, out var state)) continue;
                    foreach (var driver in state.behaviours.OfType<VRCAvatarParameterDriver>())
                    {
                        if (driver.localOnly && !_local) continue;
                        foreach (var change in driver.parameters)
                        {
                            if (change.type != VRC_AvatarParameterDriver.ChangeType.Set)
                                throw new NotSupportedException("The check does not stand in for a driver's " + change.type + ".");
                            var parameter = Animator.parameters.First(candidate => candidate.name == change.name);
                            if (parameter.type == AnimatorControllerParameterType.Bool) Animator.SetBool(change.name, change.value != 0f);
                            else if (parameter.type == AnimatorControllerParameterType.Int) Animator.SetInteger(change.name, Mathf.RoundToInt(change.value));
                            else Animator.SetFloat(change.name, change.value);
                        }
                    }
                }
            }

            public float Size(string path) => Instance.transform.Find(path).lossyScale.x / Mathf.Max(Instance.transform.lossyScale.x, 1e-6f);

            public void Dispose() => UnityEngine.Object.DestroyImmediate(Instance);
        }

        /// <returns>A report ending in "ok" or listing what failed.</returns>
        [MenuItem("Tools/Wirenook/Adventure Tools/Verify Afflictions")]
        public static string Run()
        {
            var problems = new List<string>();
            var text = new StringBuilder();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Afflictions.Prefab);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Afflictions.Controller);
            if (prefab == null || controller == null) return "FAILED\n  missing " + Afflictions.Prefab + " or " + Afflictions.Controller;

            var declared = prefab.GetComponentsInChildren<ModularAvatarParameters>(true).SelectMany(component => component.parameters).ToList();
            var bits = declared.Where(parameter => !parameter.localOnly && parameter.syncType != ParameterSyncType.NotSynced)
                .Sum(parameter => parameter.syncType == ParameterSyncType.Bool ? 1 : 8);
            var contacts = prefab.GetComponentsInChildren<ContactBase>(true);
            var mesh = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
            text.AppendLine("Carries: " + bits + " synced bits, " + contacts.Count(contact => !contact.localOnly) + " contacts that count (" +
                            contacts.Count(contact => contact.localOnly) + " local-only), " + mesh.sharedMesh.triangles.Length / 3 + " triangles in " +
                            mesh.sharedMaterials.Length + " slot");
            if (bits != Afflictions.SyncedBits) problems.Add("The tracker syncs " + bits + " bits; it should be " + Afflictions.SyncedBits + ".");
            if (contacts.Any(contact => !contact.localOnly)) problems.Add("A contact of the tracker's counts for rank; both receivers should run on the wearer's client alone.");
            var receivers = contacts.OfType<VRCContactReceiver>().ToList();
            if (receivers.Count != 2 || receivers.Any(receiver => receiver.allowSelf || !receiver.allowOthers || !receiver.collisionTags.Contains(Afflictions.TouchTag)))
                problems.Add("The tracker needs two receivers that feel other people's afflicting hands and never its wearer's own.");
            var kit = AssetDatabase.LoadAssetAtPath<GameObject>(GameMasterBuild.KitPrefab);
            if (kit == null || !kit.GetComponentsInChildren<VRCContactSender>(true).Any(sender => !sender.localOnly && sender.collisionTags.Contains(Afflictions.TouchTag)))
                problems.Add("The " + GameMaster.Role.ToLowerInvariant() + "'s kit has no sender for the tag the tracker feels.");

            using (var wearer = new Copy(prefab, controller, true))
            using (var viewer = new Copy(prefab, controller, false))
            {
                var synced = new[] { Afflictions.Shown, Afflictions.CountBit(0), Afflictions.CountBit(1), Afflictions.HandOn };
                void Run(float seconds)
                {
                    for (var elapsed = 0f; elapsed < seconds; elapsed += Step)
                    {
                        wearer.Advance();
                        foreach (var name in synced) viewer.Animator.SetBool(name, wearer.Animator.GetBool(name));
                        viewer.Advance();
                    }
                }

                int Count(Copy copy) => AfflictionModel.FromBits(copy.Animator.GetBool(Afflictions.CountBit(0)), copy.Animator.GetBool(Afflictions.CountBit(1)));
                int Filled(Copy copy) => Enumerable.Range(1, AfflictionModel.Most).Count(mark => copy.Size("Marks/Ring/Mark " + mark) > 0.5f);
                void Expect(int count, string after)
                {
                    foreach (var (copy, who) in new[] { (wearer, "the wearer"), (viewer, "a viewer") })
                    {
                        if (Count(copy) != count || Filled(copy) != count)
                            problems.Add("After " + after + ", " + who + " has a count of " + Count(copy) + " and " + Filled(copy) + " marks filled; it should be " + count + ".");
                        var struck = copy.Size("Marks/Ring/Out") > 0.5f;
                        if (struck != AfflictionModel.Out(count)) problems.Add("After " + after + ", " + who + (struck ? " sees" : " does not see") + " the marks struck through.");
                    }
                }

                void Hand(string where, float seconds)
                {
                    wearer.Animator.SetBool(where, true);
                    Run(seconds);
                    wearer.Animator.SetBool(where, false);
                    Run(0.6f);
                }

                void Press(string button)
                {
                    wearer.Animator.SetBool(button, true);
                    Run(0.3f);
                    wearer.Animator.SetBool(button, false);
                    Run(0.6f);
                }

                // Switched off, nothing is drawn and a hand does nothing.
                Run(0.5f);
                if (viewer.Size("Marks/Ring/Outline") > 0.01f) problems.Add("The marks are drawn while the tracker is switched off.");
                Hand(Afflictions.BodyFelt, AfflictionModel.TouchSeconds + 0.5f);
                if (Count(wearer) != 0) problems.Add("A hand added an affliction while the tracker was switched off.");

                wearer.Animator.SetBool(Afflictions.Shown, true);
                Run(0.6f);
                if (viewer.Size("Marks/Ring/Outline") < 0.5f) problems.Add("Switched on, a viewer is not shown the empty marks.");
                Expect(0, "switching on");

                // A brush in passing is nothing; a hand that stays adds one, and only one however long it stays.
                Hand(Afflictions.BodyFelt, AfflictionModel.TouchSeconds * 0.5f);
                Expect(0, "a brush of a hand");
                wearer.Animator.SetBool(Afflictions.BodyFelt, true);
                Run(AfflictionModel.TouchSeconds * 0.5f);
                if (!viewer.Animator.GetBool(Afflictions.HandOn)) problems.Add("A viewer is not told that a hand is on the character.");
                wearer.Animator.SetBool(Afflictions.BodyFelt, false);
                Run(0.5f);
                if (viewer.Animator.GetBool(Afflictions.HandOn)) problems.Add("A viewer is still told a hand is on after it has gone.");
                Hand(Afflictions.BodyFelt, AfflictionModel.TouchSeconds + 3f);
                Expect(1, "a hand that stayed");
                Hand(Afflictions.BodyFelt, AfflictionModel.TouchSeconds + 0.3f);
                Hand(Afflictions.BodyFelt, AfflictionModel.TouchSeconds + 0.3f);
                Expect(3, "three touches");
                Hand(Afflictions.BodyFelt, AfflictionModel.TouchSeconds + 0.3f);
                Expect(3, "a fourth touch");

                // On the marks: one off; kept there, all off.
                Hand(Afflictions.MarksFelt, AfflictionModel.TouchSeconds + 0.3f);
                Expect(2, "a hand on the marks");
                Hand(Afflictions.MarksFelt, AfflictionModel.ClearSeconds + 0.5f);
                Expect(0, "a hand kept on the marks");
                Hand(Afflictions.MarksFelt, AfflictionModel.TouchSeconds + 0.3f);
                Expect(0, "a hand on the marks of someone with none");

                // The wearer's own menu.
                Press(Afflictions.MenuAdd);
                Press(Afflictions.MenuAdd);
                Expect(2, "two presses of \"Add one\"");
                Press(Afflictions.MenuTake);
                Expect(1, "\"Take one off\"");
                Press(Afflictions.MenuAdd);
                Press(Afflictions.MenuClear);
                Expect(0, "\"Clear\"");
                text.AppendLine("Counting: a hand that stays " + AfflictionModel.TouchSeconds + " s adds one and no more, three is out, the marks take one off and after " +
                                AfflictionModel.ClearSeconds + " s all of them; the menu does the same");
            }

            return text + (problems.Count == 0 ? "ok" : "FAILED\n  " + string.Join("\n  ", problems.Distinct()));
        }
    }
}
