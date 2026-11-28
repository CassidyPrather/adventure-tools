using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDK3.Dynamics.Contact.Components;
using Wirenook.AdventureTools.Core;
using Wirenook.Assets;
using Wirenook.Assets.Editor;
using Wirenook.SelectiveAnimation.Core;
using Wirenook.SelectiveAnimation.Editor;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>
    /// Checks the invisible switch and presence as far as the editor can.
    /// Who is backstage and who is chosen only a VRChat client can work
    /// out, so this plays the client's part: it gives the generated
    /// animators what each kind of viewer's client would hold (it is the
    /// wearer's, its owner carries the circle, its owner has been marked)
    /// and holds what they then do, for every pair of settings, against
    /// <see cref="PresenceModel"/>. It also checks the prefabs are wired as
    /// the design says.
    ///
    /// What it cannot check: what a build makes of the switch (it becomes
    /// materials there; an avatar's own checks look at that), that a voice
    /// goes with the head bone, the drivers behind the menu, and the circle
    /// and the pointer themselves (net.wirenook.selective-animation has a
    /// probe for those).
    /// </summary>
    public static class PresenceCheck
    {
        private const float Frame = 1f / 72f;

        /// <returns>A report ending in "ok" or listing what failed.</returns>
        public static string Run()
        {
            var problems = new List<string>();
            var text = new StringBuilder();

            Switch(problems);
            foreach (var (prefab, controller, options) in new[]
                     {
                         (PresenceBuild.PresencePrefab, PresenceBuild.PresenceController, PresenceBuild.Plain()),
                         (PresenceBuild.GhostPrefab, PresenceBuild.GhostController, PresenceBuild.Ghost()),
                     })
            {
                Wiring(prefab, options, problems, text);
                Loading(prefab, controller, options, problems);
                Settings(prefab, controller, options, problems, text);
            }

            text.Append(problems.Count == 0 ? "ok" : "FAILED\n  " + string.Join("\n  ", problems));
            return text.ToString();
        }

        // -------------------------------------------------------------------- the animators, played

        /// <summary>
        /// A prefab with its generated controller on an animator of its
        /// own, stepped by hand. Its stand-in for every renderer is given a
        /// renderer to animate, so that what the build would spread to the
        /// whole avatar can be read off one object.
        /// </summary>
        private sealed class Rig : IDisposable
        {
            private readonly GameObject _instance;
            private readonly Animator _animator;
            private readonly Material _resting;
            private readonly SkinnedMeshRenderer _materials;

            public SkinnedMeshRenderer Body { get; }

            public Rig(string prefabPath, string controllerPath)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(controllerPath);
                if (prefab == null || controller == null) throw new InvalidOperationException("missing " + prefabPath + " or " + controllerPath);
                _instance = UnityEngine.Object.Instantiate(prefab);
                _instance.hideFlags = HideFlags.HideAndDontSave;

                var standIn = _instance.GetComponentInChildren<WirenookAvatarRenderers>(true);
                if (standIn == null) throw new InvalidOperationException(prefabPath + " has no stand-in for the avatar's renderers");
                _resting = new Material(Shader.Find("Unlit/Color")) { name = "resting", hideFlags = HideFlags.HideAndDontSave };
                Body = standIn.gameObject.AddComponent<SkinnedMeshRenderer>();
                Body.sharedMaterials = new[] { _resting };
                var materials = _instance.GetComponentInChildren<WirenookAvatarMaterials>(true);
                if (materials != null)
                {
                    _materials = materials.gameObject.AddComponent<SkinnedMeshRenderer>();
                    _materials.sharedMaterials = new[] { _resting };
                }

                _animator = _instance.AddComponent<Animator>();
                _animator.runtimeAnimatorController = controller;
                _animator.Rebind();
                _animator.Update(0f);
            }

            public bool Has(string name) => _animator.parameters.Any(parameter => parameter.name == name);
            public void Set(string name, bool value) => _animator.SetBool(name, value);
            public void Set(string name, float value) => _animator.SetFloat(name, value);
            public float Float(string name) => _animator.GetFloat(name);

            public void Run(float seconds)
            {
                for (var time = 0f; time < seconds; time += Frame) _animator.Update(Frame);
            }

            public bool Drawn => Body.enabled;

            /// <summary>A material property as the animator has left it on the stand-in for the avatar's materials.</summary>
            public float Property(string name)
            {
                var block = new MaterialPropertyBlock();
                _materials.GetPropertyBlock(block);
                return block.HasFloat(name) ? block.GetFloat(name) : 0f;
            }

            public T Component<T>() where T : Component => _instance.GetComponentsInChildren<T>(true).First();

            public Transform Named(string name) => _instance.GetComponentsInChildren<Transform>(true).First(candidate => candidate.name == name);

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(_instance);
                UnityEngine.Object.DestroyImmediate(_resting);
            }
        }

        /// <summary>
        /// The invisible switch: gone for the room, there for the wearer as
        /// a spectre and for whoever is backstage with them, obedient to
        /// presence, and the one that draws spectres and apparitions.
        /// </summary>
        private static void Switch(List<string> problems)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PresenceBuild.UnseenPrefab);
            if (prefab == null)
            {
                problems.Add("missing " + PresenceBuild.UnseenPrefab);
                return;
            }

            var declared = prefab.GetComponent<ModularAvatarParameters>()?.parameters ?? new List<ParameterConfig>();
            var synced = declared.Where(parameter => parameter.syncType != ParameterSyncType.NotSynced && !parameter.localOnly).ToList();
            if (synced.Count != 1 || synced[0].nameOrPrefix != WirenookSignals.Unseen || synced[0].syncType != ParameterSyncType.Bool)
                problems.Add("invisible switch: it should sync the one bit " + WirenookSignals.Unseen);
            if (prefab.GetComponentsInChildren<Component>(true).Any(component => component is Renderer || component is VRCContactReceiver || component is VRCContactSender))
                problems.Add("invisible switch: it carries a component that counts for rank");

            var standIn = prefab.GetComponentInChildren<WirenookAvatarRenderers>(true);
            var mobile = AssetDatabase.LoadAssetAtPath<Material>(PresenceBuild.SpectreMobileMaterial);
            if (standIn == null || standIn.spectre == null || standIn.spectre != mobile)
                problems.Add("invisible switch: it does not name the material a spectre is drawn with on Android and iOS");
            if (standIn != null && (standIn.restHidden || standIn.swapsAreForMobile))
                problems.Add("invisible switch: its stand-in is marked for an avatar that rests undrawn, or as swapping materials");
            if (prefab.GetComponentInChildren<WirenookAvatarMaterials>(true) == null)
                problems.Add("invisible switch: no stand-in for the avatar's materials; a PC build would draw no spectre");
            if (Shader.Find("Wirenook/lilToon") == null || Shader.Find("Wirenook/lilToon").FindPropertyIndex(Presence.SpectralProperty) < 0)
                problems.Add("invisible switch: Wirenook/lilToon has no " + Presence.SpectralProperty + " to draw a spectre with");

            var seen = CircleNames.Seen(PresenceModel.BackstageCircle);
            using (var rig = new Rig(PresenceBuild.UnseenPrefab, PresenceBuild.UnseenController))
            {
                if (rig.Drawn) problems.Add("invisible switch: drawn on the first frame; it has to start undrawn");
                if (!rig.Has(seen)) problems.Add("invisible switch: it does not ask whether the viewer is backstage (" + seen + ")");

                // How it is drawn, as the layer says it: 0 not at all, 1 as it is, 2 a spectre, 3 an apparition.
                void Expect(string when, int drawn)
                {
                    rig.Run(0.2f);
                    var says = Mathf.RoundToInt(rig.Float(WirenookSignals.Drawn));
                    var light = rig.Property(Presence.SpectralProperty);
                    var wanted = drawn == 2 ? 1f : drawn == 3 ? PresenceModel.ApparitionLight : 0f;
                    if (says != drawn) problems.Add("invisible switch, " + when + ": it says " + says + " and " + drawn + " was meant");
                    if (rig.Drawn != drawn > 0) problems.Add("invisible switch, " + when + ": " + (rig.Drawn ? "drawn" : "not drawn"));
                    if (drawn > 0 && !Mathf.Approximately(light, wanted))
                        problems.Add("invisible switch, " + when + ": the avatar's shader is given " + light + " of a spectre, not " + wanted);
                }

                rig.Set("IsLocal", false);
                Expect("someone else's client, switch off", 1);
                rig.Set(WirenookSignals.Unseen, true);
                Expect("someone else's client, switch on", 0);
                rig.Set(seen, true);
                Expect("the client of someone backstage with the wearer, switch on", 1);
                rig.Set(WirenookSignals.Spectral, 1f);
                Expect("the same, told by presence that the wearer is a spectre", 2);
                rig.Set(WirenookSignals.Spectral, 0f);
                rig.Set(seen, false);
                rig.Set("IsLocal", true);
                Expect("the wearer's own client, switch on: a spectre, so that they know", 2);
                rig.Set(WirenookSignals.Unseen, false);
                Expect("the wearer's own client, switch off", 1);
                rig.Set(WirenookSignals.Hidden, 1f);
                Expect("the wearer's own client, hidden by presence", 0);
                rig.Set("IsLocal", false);
                Expect("someone else's client, hidden by presence", 0);
                rig.Set(WirenookSignals.Hidden, 0f);
                Expect("someone else's client, hidden no longer", 1);
                rig.Set(WirenookSignals.Spectral, 0.5f);
                Expect("someone else's client, told the wearer is an apparition", 3);
                rig.Set(WirenookSignals.Spectral, 1f);
                Expect("someone else's client, told the wearer is a spectre", 2);
                rig.Set(WirenookSignals.Hidden, 1f);
                Expect("someone else's client, a spectre and hidden: hidden", 0);
            }
        }

        // -------------------------------------------------------------------- wiring

        private static void Wiring(string prefabPath, PresenceOptions options, List<string> problems, StringBuilder text)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                problems.Add("missing " + prefabPath);
                return;
            }

            var label = prefab.name + ": ";
            var declared = prefab.GetComponent<ModularAvatarParameters>()?.parameters ?? new List<ParameterConfig>();
            var synced = declared.Where(parameter => parameter.syncType != ParameterSyncType.NotSynced && !parameter.localOnly).ToList();
            var bits = synced.Sum(parameter => parameter.syncType == ParameterSyncType.Bool ? 1 : 8);
            text.AppendLine(label + bits + " synced bits (" + string.Join(", ", synced.Select(parameter => parameter.nameOrPrefix)) + ")");
            if (bits != 10) problems.Add(label + bits + " synced bits; six of presence's own and the selector's four were meant");

            void Default(string name, float wanted)
            {
                var parameter = declared.FirstOrDefault(candidate => candidate.nameOrPrefix == name);
                if (parameter.nameOrPrefix != name) problems.Add(label + name + " is not declared");
                else if (!Mathf.Approximately(parameter.defaultValue, wanted)) problems.Add(label + name + " loads as " + parameter.defaultValue + ", not " + wanted);
            }

            Default(PresenceModel.ShownFew, PresenceModel.Few(options.Shown) ? 1f : 0f);
            Default(PresenceModel.ShownChosen, PresenceModel.WithChosen(options.Shown) ? 1f : 0f);
            Default(PresenceModel.HeardFew, PresenceModel.Few(options.Heard) ? 1f : 0f);
            Default(PresenceModel.HeardChosen, PresenceModel.WithChosen(options.Heard) ? 1f : 0f);
            Default(PresenceModel.Shown, (int)options.Shown);
            Default(PresenceModel.Heard, (int)options.Heard);
            Default(PresenceModel.Preset, PresenceModel.PresetFor(options.Shown, options.Heard));
            Default(PresenceModel.CueLow, 0f);
            Default(PresenceModel.CueHigh, 0f);

            // The mover of the head.
            var mark = prefab.GetComponentsInChildren<WirenookBoneTarget>(true).FirstOrDefault();
            var mover = mark != null ? mark.GetComponent<VRCPositionConstraint>() : null;
            if (mark == null || mark.bone != HumanBodyBones.Head || mover == null)
            {
                problems.Add(label + "nothing moves the head bone");
            }
            else
            {
                if (mover.IsActive) problems.Add(label + "the head is moved as the avatar rests; a client that plays no animations would not hear the wearer");
                if (!mover.Locked || mover.FreezeToWorld || mover.Sources.Count != 1 || mover.Sources[0].SourceTransform == null)
                    problems.Add(label + "the head's constraint would not move it");
                else if (mover.Sources[0].SourceTransform.localPosition.y < 1_000_000f)
                    problems.Add(label + "the head is moved " + mover.Sources[0].SourceTransform.localPosition.y + " m, which a world can make a voice carry");
            }

            // The spectre: its hue on Android and iOS is this prefab's to set, and only there.
            var standIn = prefab.GetComponentInChildren<WirenookAvatarRenderers>(true);
            if (standIn == null) problems.Add(label + "no stand-in for the avatar's renderers");
            else
            {
                if (standIn.restHidden != options.RestHidden) problems.Add(label + "rests " + (standIn.restHidden ? "undrawn" : "drawn") + ", against its options");
                if (!standIn.swapsAreForMobile) problems.Add(label + "what it animates on the mobile spectre's material would reach PC builds");
                var mobile = AssetDatabase.LoadAssetAtPath<Material>(PresenceBuild.SpectreMobileMaterial);
                if (mobile == null) problems.Add(label + "the spectre has no material for mobile");
                else
                {
                    if (!mobile.shader.name.StartsWith("VRChat/Mobile/", StringComparison.Ordinal))
                        problems.Add(label + "the mobile spectre is drawn with " + mobile.shader.name + ", which VRChat does not allow there");
                    if (mobile.mainTexture == null || mobile.mainTextureScale != Vector2.zero)
                        problems.Add(label + "the mobile spectre does not read one texel of the hue strip");
                }
            }

            // The cues: a shape each, at rest shown to nobody.
            foreach (var cue in PresenceModel.Cues)
            {
                var shape = prefab.GetComponentsInChildren<Transform>(true).FirstOrDefault(candidate => candidate.name == "Cue " + cue.Label);
                if (shape == null) problems.Add(label + "no shape for the cue " + cue.Label);
                else if (shape.localScale != Vector3.zero) problems.Add(label + "the cue " + cue.Label + " is shown as the avatar rests");
                if (WirenookSounds.Get(cue.Sound) == null) problems.Add(label + "no sound " + cue.Sound + " for the cue " + cue.Label);
            }

            if (prefab.GetComponentsInChildren<VRCContactReceiver>(true).All(watch => watch.parameter != CircleNames.Seen(options.Circle)))
                problems.Add(label + "it is not in the circle " + options.Circle);

            // Eight entries is all a menu holds.
            var entries = prefab.transform.Cast<Transform>().Count(child => child.GetComponent<ModularAvatarMenuItem>() != null);
            if (entries != 8) problems.Add(label + entries + " entries in its menu; it was laid out for eight");
        }

        // -------------------------------------------------------------------- behaviour

        /// <summary>
        /// The first frames, before anything has arrived: a stranger's
        /// client must never draw a wearer who loads hidden.
        /// </summary>
        private static void Loading(string prefabPath, string controllerPath, PresenceOptions options, List<string> problems)
        {
            var label = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)?.name + ", loading: ";
            using (var rig = new Rig(prefabPath, controllerPath))
            {
                var hidden = PresenceModel.Few(options.Shown);
                for (var frame = 0; frame < 20; frame++)
                {
                    var says = rig.Float(WirenookSignals.Hidden) > 0.5f;
                    if (says != hidden)
                    {
                        problems.Add(label + "on frame " + frame + " a stranger's client is told the wearer is " + (says ? "hidden" : "drawn"));
                        break;
                    }

                    rig.Run(Frame);
                }
            }
        }

        /// <summary>Every pair of settings, for every kind of viewer, against the model.</summary>
        private static void Settings(string prefabPath, string controllerPath, PresenceOptions options, List<string> problems, StringBuilder text)
        {
            var name = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)?.name;
            var names = new SelectorNames(options.Selector.Prefix);
            var seen = CircleNames.Seen(options.Circle);
            var reaches = new[] { Reach.Everyone, Reach.Backstage, Reach.Chosen };
            var viewers = new[] { Viewer.Self, Viewer.Member, Viewer.Marked, Viewer.Stranger, new Viewer(false, true, true) };
            var cases = 0;

            foreach (var viewer in viewers)
            {
                using (var rig = new Rig(prefabPath, controllerPath))
                {
                    var mover = rig.Component<VRCPositionConstraint>();
                    rig.Set("IsLocal", viewer.Wearer);
                    rig.Set(seen, viewer.Backstage);
                    if (viewer.Chosen)
                    {
                        // What that viewer's client holds while the wearer marks them: the pointer is on them, nothing is in the way.
                        rig.Set(names.Aim, true);
                        rig.Set(names.MeHit, true);
                        rig.Set(names.MeRatio, 0.2f);
                        rig.Set(names.SightRatio, 1f);
                        rig.Set(names.Mark, true);
                        rig.Run(1f);
                        rig.Set(names.Mark, false);
                        rig.Set(names.MeHit, false);
                        rig.Set(names.Aim, false);
                        rig.Run(0.5f);
                        if (rig.Float(names.Selected) < 0.5f) problems.Add(name + ": marking " + viewer + " did not select them");
                    }

                    foreach (var shown in reaches)
                    foreach (var heard in reaches)
                    foreach (var unseen in new[] { false, true })
                    {
                        rig.Set(PresenceModel.ShownFew, PresenceModel.Few(shown));
                        rig.Set(PresenceModel.ShownChosen, PresenceModel.WithChosen(shown));
                        rig.Set(PresenceModel.HeardFew, PresenceModel.Few(heard));
                        rig.Set(PresenceModel.HeardChosen, PresenceModel.WithChosen(heard));
                        rig.Set(WirenookSignals.Unseen, unseen);
                        rig.Set(WirenookSignature.Parameter, 0.25f);
                        rig.Run(0.25f);
                        cases++;

                        var when = name + ", shown to " + shown + ", heard by " + heard + (unseen ? ", invisible" : "") + ", for " + viewer + ": ";
                        // What presence itself says; the invisible switch's layer adds the switch to it.
                        var drawn = rig.Float(WirenookSignals.Hidden) < 0.5f;
                        if (drawn != PresenceModel.Drawn(shown, viewer)) problems.Add(when + (drawn ? "drawn" : "not drawn"));

                        var level = rig.Float(WirenookSignals.Spectral);
                        var wanted = PresenceModel.Spectral(shown, unseen, viewer) ? 1f
                            : PresenceModel.Apparent(shown, heard, unseen, viewer) ? 0.5f
                            : 0f;
                        if (!Mathf.Approximately(level, wanted)) problems.Add(when + level + " of a spectre, and " + wanted + " was meant");

                        var audible = rig.Float(WirenookSignals.Muted) < 0.5f;
                        if (audible != PresenceModel.Audible(heard, viewer)) problems.Add(when + (audible ? "heard" : "not heard"));
                        if (mover.IsActive == audible) problems.Add(when + "the head is " + (mover.IsActive ? "moved" : "left") + ", against what it says");
                        if (viewer.Wearer && mover.IsActive) problems.Add(when + "the wearer's own head is moved");
                    }

                    // A cue: its shape stands for whoever is backstage and for nobody else.
                    for (var cue = 0; cue <= PresenceModel.Cues.Count; cue++)
                    {
                        rig.Set(PresenceModel.CueLow, PresenceModel.CueBitLow(cue));
                        rig.Set(PresenceModel.CueHigh, PresenceModel.CueBitHigh(cue));
                        rig.Run(0.6f);
                        for (var shape = 1; shape <= PresenceModel.Cues.Count; shape++)
                        {
                            var up = rig.Named("Cue " + PresenceModel.Cues[shape - 1].Label).localScale.x > 0.5f;
                            var meant = shape == cue && (viewer.Wearer || viewer.Backstage);
                            if (up != meant)
                                problems.Add(name + ", cue " + cue + ", for " + viewer + ": the shape of " + PresenceModel.Cues[shape - 1].Label + " is " + (up ? "up" : "not up"));
                        }
                    }
                }
            }

            text.AppendLine(name + ": " + cases + " pairs of settings and viewers played against the model");
        }
    }
}
