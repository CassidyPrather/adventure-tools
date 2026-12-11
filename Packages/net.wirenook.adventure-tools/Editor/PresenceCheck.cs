using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDKBase;
using Wirenook.AdventureTools.Core;
using Wirenook.Assets;
using Wirenook.Assets.Editor;
using Wirenook.SelectiveAnimation.Core;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>
    /// Checks the invisible switch and presence as far as the editor can.
    /// What a viewer is (their beacon) and who is chosen only a VRChat
    /// client can work out, so this plays the client's part: it gives the
    /// generated animators what each kind of viewer's client would hold (it
    /// is the wearer's; its owner's beacon stands at this level; its owner
    /// has been marked) and holds what they then do, for every way the
    /// settings can stand, against <see cref="PresenceModel"/>. It checks
    /// the model against itself (the eye and the ear say what the rule
    /// says), and that the prefabs are wired as the design says.
    ///
    /// The drivers behind the menu it carries out only where it checks what
    /// a wearer loads with: the rest of the time it sets the synced bits
    /// itself, as the drivers would.
    ///
    /// What it cannot check: what a build makes of the switch (it becomes
    /// materials there; an avatar's own checks look at that), that a voice
    /// goes with the head bone, when VRChat puts back saved numbers, how a receiver
    /// reads a beacon in a client, and the pointer itself
    /// (net.wirenook.selective-animation has a probe for that).
    /// </summary>
    public static class PresenceCheck
    {
        private const float Frame = 1f / 72f;

        /// <returns>A report ending in "ok" or listing what failed.</returns>
        public static string Run()
        {
            var problems = new List<string>();
            var text = new StringBuilder();

            Model(problems, text);
            Switch(problems);
            foreach (var (prefab, controller, options) in new[]
                     {
                         (PresenceBuild.PresencePrefab, PresenceBuild.PresenceController, PresenceBuild.TragedianOptions()),
                         (PresenceBuild.AudiencePrefab, PresenceBuild.AudienceController, PresenceBuild.AudienceOptions()),
                     })
            {
                Wiring(prefab, options, problems, text);
                Loading(prefab, controller, options, problems);
                Keeping(prefab, controller, options, problems, text);
                Settings(prefab, controller, options, problems, text);
                Signs(prefab, controller, options, problems, text);
            }

            text.Append(problems.Count == 0 ? "ok" : "FAILED\n  " + string.Join("\n  ", problems));
            return text.ToString();
        }

        // -------------------------------------------------------------------- the model against itself

        /// <summary>Every way a wearer of either side can have set themself.</summary>
        internal static IEnumerable<PresenceSettings> AllSettings(PresenceRole role)
        {
            foreach (var shown in PresenceModel.Reaches(role))
            foreach (var heard in PresenceModel.Reaches(role))
            foreach (var toAudience in role == PresenceRole.Tragedian ? new[] { false, true } : new[] { false })
            foreach (var unseen in new[] { false, true })
                yield return new PresenceSettings(role, shown, heard, toAudience, unseen);
        }

        private static readonly PresenceRole[] Roles = { PresenceRole.Tragedian, PresenceRole.Audience };

        /// <summary>
        /// The beacons carry what the eye and the ear need: worked out from
        /// a beacon's level, what one wearer is to another is what the rule
        /// says of them, for every pair of sides and settings.
        /// </summary>
        private static void Model(List<string> problems, StringBuilder text)
        {
            var cases = 0;
            foreach (var role in Roles)
            foreach (var settings in AllSettings(role))
            foreach (var sees in role == PresenceRole.Tragedian ? new[] { false, true } : new[] { false })
            {
                var who = PresenceModel.WhoLevel(settings, sees);
                var heard = PresenceModel.HeardLevel(settings);
                if (role == PresenceRole.Tragedian != PresenceModel.IsTragedian(who) || sees != PresenceModel.WatchesAudience(who))
                    problems.Add("model: " + settings + " stands its beacon at " + who + ", which says otherwise");
                foreach (var observer in Roles)
                foreach (var watching in observer == PresenceRole.Tragedian ? new[] { false, true } : new[] { false })
                {
                    cases++;
                    var seen = PresenceModel.Truly(viewer => PresenceModel.Seen(settings, viewer), observer, watching);
                    var sign = PresenceModel.SeesYou(observer, watching, who);
                    if (seen != sign) problems.Add("model: the eye of " + observer + (watching ? " (watching)" : "") + " over " + settings + " says " + sign + ", the rule " + seen);
                    var audible = PresenceModel.Truly(viewer => PresenceModel.Audible(settings, viewer), observer, watching);
                    var ear = PresenceModel.HearsYou(observer, watching, heard);
                    if (audible != ear) problems.Add("model: the ear of " + observer + (watching ? " (watching)" : "") + " over " + settings + " says " + ear + ", the rule " + audible);
                }
            }

            for (var level = 1; level < PresenceModel.WhoLevels; level++)
                if (PresenceModel.LevelValue(level + 1) - PresenceModel.LevelValue(level) < 2f * PresenceModel.LevelSlack - 1e-4f)
                    problems.Add("model: levels " + level + " and " + (level + 1) + " are nearer than their slack");
            if (PresenceModel.LevelValue(1) - PresenceModel.LevelSlack <= PresenceModel.NoBeacon)
                problems.Add("model: the first level is not clear of no beacon at all");
            text.AppendLine("the model: " + cases + " pairs of a wearer's settings and an observer, the eye and the ear against the rule");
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
            private readonly bool _drive;
            private readonly List<Dictionary<int, AnimatorState>> _states = new List<Dictionary<int, AnimatorState>>();
            private readonly int[] _current;

            public SkinnedMeshRenderer Body { get; }

            /// <param name="drive">Carry out the wearer's parameter drivers, as their client would.</param>
            public Rig(string prefabPath, string controllerPath, bool drive = false)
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
                _drive = drive;
                var layers = ((AnimatorController)controller).layers;
                foreach (var layer in layers)
                    _states.Add(layer.stateMachine.states.ToDictionary(
                        state => Animator.StringToHash(layer.name + "." + state.state.name), state => state.state));
                _current = new int[layers.Length];
                _animator.Update(0f);
                Drive();
            }

            /// <summary>The drivers of every state entered since last time, as the wearer's client carries them out.</summary>
            private void Drive()
            {
                if (!_drive) return;
                for (var layer = 0; layer < _current.Length; layer++)
                {
                    var now = _animator.GetCurrentAnimatorStateInfo(layer).fullPathHash;
                    if (now == _current[layer]) continue;
                    _current[layer] = now;
                    if (!_states[layer].TryGetValue(now, out var state)) continue;
                    foreach (var driver in state.behaviours.OfType<VRCAvatarParameterDriver>())
                    foreach (var change in driver.parameters)
                    {
                        var value = change.type == VRC_AvatarParameterDriver.ChangeType.Set ? change.value
                            : change.type == VRC_AvatarParameterDriver.ChangeType.Copy ? Read(change.source)
                            : throw new NotSupportedException("The check does not stand in for a driver's " + change.type + ".");
                        Write(change.name, value);
                    }
                }
            }

            private float Read(string name)
            {
                var parameter = _animator.parameters.First(candidate => candidate.name == name);
                switch (parameter.type)
                {
                    case AnimatorControllerParameterType.Bool: return _animator.GetBool(name) ? 1f : 0f;
                    case AnimatorControllerParameterType.Int: return _animator.GetInteger(name);
                    default: return _animator.GetFloat(name);
                }
            }

            /// <summary>Any parameter, whatever its type, as a driver writes it.</summary>
            public void Write(string name, float value)
            {
                var parameter = _animator.parameters.First(candidate => candidate.name == name);
                switch (parameter.type)
                {
                    case AnimatorControllerParameterType.Bool:
                        _animator.SetBool(name, value != 0f);
                        break;
                    case AnimatorControllerParameterType.Int:
                        _animator.SetInteger(name, Mathf.RoundToInt(value));
                        break;
                    default:
                        _animator.SetFloat(name, value);
                        break;
                }
            }

            /// <summary>Any parameter, whatever its type, as a number.</summary>
            public float Value(string name) => Read(name);

            public bool Has(string name) => _animator.parameters.Any(parameter => parameter.name == name);
            // A parameter the controller does not have is one this side does not use: setting it is no case to make.
            public void Set(string name, bool value)
            {
                if (Has(name)) _animator.SetBool(name, value);
            }

            public void Set(string name, float value)
            {
                if (Has(name)) _animator.SetFloat(name, value);
            }
            public float Float(string name) => _animator.GetFloat(name);

            public void Run(float seconds)
            {
                for (var time = 0f; time < seconds; time += Frame)
                {
                    _animator.Update(Frame);
                    Drive();
                }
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

            /// <summary>What the client of a viewer whose beacons stand at these levels reads (0: no beacon).</summary>
            public void Beacons(int who, int heard)
            {
                Set(PresenceModel.ViewerWho, who == 0 ? 0f : PresenceModel.LevelValue(who));
                Set(PresenceModel.ViewerHeard, heard == 0 ? 0f : PresenceModel.LevelValue(heard));
            }

            public void Settings(PresenceSettings settings, bool seesAudience)
            {
                Set(PresenceModel.ShownFew, PresenceModel.Few(settings.Shown));
                Set(PresenceModel.ShownChosen, PresenceModel.WithChosen(settings.Shown));
                Set(PresenceModel.HeardFew, PresenceModel.Few(settings.Heard));
                Set(PresenceModel.HeardChosen, PresenceModel.WithChosen(settings.Heard));
                Set(PresenceModel.ToAudience, settings.ToAudience);
                Set(PresenceModel.SeeAudience, seesAudience);
                Set(WirenookSignals.Unseen, settings.Unseen);
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(_instance);
                UnityEngine.Object.DestroyImmediate(_resting);
            }
        }

        /// <summary>A beacon level that stands for a kind of viewer: what side they are on is all the drawing asks.</summary>
        private static (int who, int heard) LevelsOf(Viewer viewer)
        {
            if (viewer.Backstage) return (viewer.SeesAudience ? 5 : 2, 2);
            if (viewer.Audience) return (9, 4);
            return (0, 0);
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
            if (Shader.Find("Wirenook/lilToon") != null && Shader.Find("Wirenook/lilToon").FindPropertyIndex(SpectralLook.Property) < 0)
                problems.Add("invisible switch: Wirenook/lilToon has no " + SpectralLook.Property + " to choose a spectre's look with");

            using (var rig = new Rig(PresenceBuild.UnseenPrefab, PresenceBuild.UnseenController))
            {
                if (rig.Drawn) problems.Add("invisible switch: drawn on the first frame; it has to start undrawn");
                if (!rig.Has(PresenceModel.ViewerWho)) problems.Add("invisible switch: it does not ask whether the viewer is backstage (" + PresenceModel.ViewerWho + ")");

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
                for (var level = 1; level <= PresenceModel.WhoLevels; level++)
                {
                    rig.Beacons(level, 1);
                    Expect("the client of someone whose beacon stands at " + level + ", switch on", PresenceModel.IsTragedian(level) ? 1 : 0);
                }

                rig.Beacons(1, 1);
                rig.Set(WirenookSignals.Spectral, 1f);
                Expect("a tragedian's client, told by presence that the wearer is a spectre", 2);
                rig.Set(WirenookSignals.Spectral, 0f);
                rig.Beacons(0, 0);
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

                // A trick that makes the wearer vanish hides them as the switch does, and they see themself as mist.
                void Look(string when, int look)
                {
                    var given = Mathf.RoundToInt(rig.Property(SpectralLook.Property));
                    if (given != look)
                        problems.Add("invisible switch, " + when + ": the spectre is drawn in look " + given + ", not " + look);
                }

                rig.Set(WirenookSignals.Hidden, 0f);
                rig.Set(WirenookSignals.Spectral, 0f);
                rig.Set(WirenookSignals.Vanished, 1f);
                Expect("someone else's client, the wearer vanished by a trick", 0);
                rig.Beacons(1, 1);
                Expect("a tragedian's client, the wearer vanished by a trick: never hidden from", 1);
                rig.Beacons(0, 0);
                rig.Set("IsLocal", true);
                Expect("the wearer's own client, vanished by a trick: a spectre, so that they know", 2);
                Look("the wearer's own client, vanished by a trick", SpectralLook.Mist);
                rig.Set(WirenookSignals.Unseen, true);
                Expect("the wearer's own client, vanished and switched invisible", 2);
                Look("the wearer's own client, vanished and switched invisible", SpectralLook.Mist);
                rig.Set(WirenookSignals.Vanished, 0f);
                Expect("the wearer's own client, back from vanishing and still switched invisible", 2);
                Look("the wearer's own client, switched invisible", SpectralLook.Default);
                rig.Set(WirenookSignals.Unseen, false);
                Expect("the wearer's own client, back from vanishing", 1);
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

            var tragedian = options.Role == PresenceRole.Tragedian;
            var label = prefab.name + ": ";
            var declared = prefab.GetComponent<ModularAvatarParameters>()?.parameters ?? new List<ParameterConfig>();
            var synced = declared.Where(parameter => parameter.syncType != ParameterSyncType.NotSynced && !parameter.localOnly).ToList();
            var bits = synced.Sum(parameter => parameter.syncType == ParameterSyncType.Bool ? 1 : 8);
            text.AppendLine(label + bits + " synced bits (" + string.Join(", ", synced.Select(parameter => parameter.nameOrPrefix)) + ")");
            var meant = tragedian ? 10 : 2;
            if (bits != meant)
                problems.Add(label + bits + " synced bits; " + (tragedian ? "six of presence's own and the selector's four" : "two, one for each setting") + " were meant");

            void Default(string name, float wanted)
            {
                var parameter = declared.FirstOrDefault(candidate => candidate.nameOrPrefix == name);
                if (parameter.nameOrPrefix != name) problems.Add(label + name + " is not declared");
                else if (!Mathf.Approximately(parameter.defaultValue, wanted)) problems.Add(label + name + " loads as " + parameter.defaultValue + ", not " + wanted);
            }

            Default(PresenceModel.ShownFew, PresenceModel.Few(options.Shown) ? 1f : 0f);
            Default(PresenceModel.HeardFew, PresenceModel.Few(options.Heard) ? 1f : 0f);
            Default(PresenceModel.Shown, (int)options.Shown);
            Default(PresenceModel.Heard, (int)options.Heard);
            if (tragedian)
            {
                Default(PresenceModel.ShownChosen, PresenceModel.WithChosen(options.Shown) ? 1f : 0f);
                Default(PresenceModel.HeardChosen, PresenceModel.WithChosen(options.Heard) ? 1f : 0f);
                Default(PresenceModel.SeeAudience, options.SeeAudience ? 1f : 0f);
                Default(PresenceModel.ToAudience, options.ToAudience ? 1f : 0f);
                Default(PresenceModel.Preset, PresenceModel.PresetFor(options.Shown, options.Heard));
            }

            // Saved: the kept settings, and a tragedian's two audience switches. Never a synced bit that says who sees or hears the wearer.
            Default(PresenceModel.KeptShown, (int)options.Shown);
            Default(PresenceModel.KeptHeard, (int)options.Heard);
            foreach (var parameter in declared)
            {
                var name = parameter.nameOrPrefix;
                var keep = name == PresenceModel.KeptShown || name == PresenceModel.KeptHeard;
                var remembered = name == PresenceModel.SeeAudience || name == PresenceModel.ToAudience;
                if (parameter.saved != (keep || remembered) && !name.StartsWith(options.Selector.Prefix + "/", StringComparison.Ordinal))
                    problems.Add(label + name + (parameter.saved ? " is saved" : " is not saved"));
                if (keep && !parameter.localOnly) problems.Add(label + name + " is synced; it is the wearer's client's alone");
            }

            foreach (var item in prefab.GetComponentsInChildren<ModularAvatarMenuItem>(true))
            {
                var parameter = item.Control?.parameter?.name;
                var remembered = parameter == PresenceModel.SeeAudience || parameter == PresenceModel.ToAudience;
                if (!string.IsNullOrEmpty(parameter) && parameter.StartsWith("Presence/", StringComparison.Ordinal) && item.isSaved != remembered)
                    problems.Add(label + "the menu's " + item.name + (item.isSaved ? " is saved" : " is not saved"));
            }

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

            Transform Find(string name) => prefab.GetComponentsInChildren<Transform>(true).FirstOrDefault(candidate => candidate.name == name);

            // Signals were cut on 2026-11-28: no shape of theirs is left behind.
            foreach (var gone in new[] { "Cues", "Cue Shapes", "SFX" })
                if (Find(gone) != null) problems.Add(label + "a " + gone + " is left over from the signals");

            if (prefab.GetComponentsInChildren<AudioSource>(true).Any()) problems.Add(label + "presence carries an audio source, and has nothing to play");
            if (!tragedian && Find("Selector") != null) problems.Add(label + "the audience carries a selector, and has nobody to choose");

            // The beacons and the watches, at the world's origin.
            var senders = prefab.GetComponentsInChildren<VRCContactSender>(true).Where(sender => sender.collisionTags.Any(tag => tag.StartsWith("wirenook.presence.", StringComparison.Ordinal))).ToList();
            var watches = prefab.GetComponentsInChildren<VRCContactReceiver>(true).ToList();
            foreach (var (tag, parameter) in new[] { (PresenceModel.WhoTag, PresenceModel.ViewerWho), (PresenceModel.HeardTag, PresenceModel.ViewerHeard) })
            {
                var beacon = senders.FirstOrDefault(sender => sender.collisionTags.SequenceEqual(new[] { tag }));
                if (beacon == null) problems.Add(label + "no beacon for " + tag);
                else
                {
                    if (!beacon.localOnly) problems.Add(label + "the beacon for " + tag + " is not local only: every client would have it");
                    if (beacon.transform.parent == null || beacon.transform.parent.GetComponent<VRCParentConstraint>() == null)
                        problems.Add(label + "the beacon for " + tag + " is not held at the world's origin");
                }

                var watch = watches.FirstOrDefault(receiver => receiver.parameter == parameter);
                if (watch == null) problems.Add(label + "nothing watches for " + tag);
                else
                {
                    if (watch.localOnly || watch.allowSelf || !watch.allowOthers || watch.receiverType != ContactReceiver.ReceiverType.Proximity ||
                        !watch.collisionTags.SequenceEqual(new[] { tag }) || !Mathf.Approximately(watch.radius, PresenceModel.BeaconReach) ||
                        watch.transform.localPosition != Vector3.zero)
                        problems.Add(label + "the watch for " + tag + " is not a receiver every client runs, for others' beacons, by nearness, " + PresenceModel.BeaconReach + " m about the origin");
                }
            }

            if (watches.Any(receiver => receiver.parameter.StartsWith("Circle/", StringComparison.Ordinal)))
                problems.Add(label + "it still carries the old backstage circle");
            if (!tragedian && watches.Count != 2)
                problems.Add(label + watches.Count + " receivers; the audience was meant to have its two watches alone");

            // The eye and the ear: at rest shown to nobody.
            foreach (var sign in new[] { "Eye", "Ear" })
            foreach (Toward answer in Enum.GetValues(typeof(Toward)))
            {
                var bone = Find(sign + " " + answer);
                if (bone == null) problems.Add(label + "no " + sign.ToLowerInvariant() + " for " + answer);
                else if (bone.localScale != Vector3.zero) problems.Add(label + "the " + sign.ToLowerInvariant() + " for " + answer + " is shown as the avatar rests");
            }

            // Eight entries is all a menu holds.
            var entries = prefab.transform.Cast<Transform>().Count(child => child.GetComponent<ModularAvatarMenuItem>() != null);
            var laid = tragedian ? 7 : 4;
            if (entries != laid) problems.Add(label + entries + " entries in its menu; it was laid out for " + laid);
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

        /// <summary>
        /// What the wearer loads with, their drivers carried out: for every
        /// pair of kept settings, what they are once put back, and that the
        /// wearer is never shown to everyone on the way there (nor told so,
        /// should the avatar be built to load hidden); and, for every pair
        /// of settings, what is kept for next time.
        /// </summary>
        private static void Keeping(string prefabPath, string controllerPath, PresenceOptions options, List<string> problems, StringBuilder text)
        {
            var name = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)?.name;
            var tragedian = options.Role == PresenceRole.Tragedian;
            var reaches = PresenceModel.Reaches(options.Role);
            var cases = 0;

            void Expect(Rig rig, string when, Reach shown, Reach heard)
            {
                if (Mathf.RoundToInt(rig.Value(PresenceModel.Shown)) != (int)shown || Mathf.RoundToInt(rig.Value(PresenceModel.Heard)) != (int)heard)
                    problems.Add(when + "the menu says shown to " + rig.Value(PresenceModel.Shown) + ", heard by " + rig.Value(PresenceModel.Heard) +
                                 "; " + shown + " and " + heard + " were meant");
                foreach (var (bit, meant) in new[]
                         {
                             (PresenceModel.ShownFew, PresenceModel.Few(shown)), (PresenceModel.HeardFew, PresenceModel.Few(heard)),
                             (PresenceModel.ShownChosen, PresenceModel.WithChosen(shown)), (PresenceModel.HeardChosen, PresenceModel.WithChosen(heard)),
                         })
                    if (rig.Has(bit) && rig.Value(bit) > 0.5f != meant)
                        problems.Add(when + bit + " is " + (meant ? "off" : "on"));
                if (tragedian && Mathf.RoundToInt(rig.Value(PresenceModel.Preset)) != PresenceModel.PresetFor(shown, heard))
                    problems.Add(when + "preset " + rig.Value(PresenceModel.Preset) + " is lit, not " + PresenceModel.PresetFor(shown, heard));
            }

            foreach (var keptShown in reaches)
            foreach (var keptHeard in reaches)
            {
                using (var rig = new Rig(prefabPath, controllerPath, drive: true))
                {
                    var when = name + ", loading with " + keptShown + " and " + keptHeard + " kept: ";
                    rig.Set("IsLocal", true);
                    // As VRChat would have put them back.
                    rig.Write(PresenceModel.KeptShown, (int)keptShown);
                    rig.Write(PresenceModel.KeptHeard, (int)keptHeard);
                    var everyone = false;
                    for (var time = 0f; time < Presence.RestoreDelay + 1f; time += Frame)
                    {
                        rig.Run(Frame);
                        if (PresenceModel.Few(options.Shown) && rig.Value(PresenceModel.ShownFew) < 0.5f) everyone = true;
                    }

                    if (everyone) problems.Add(when + "the wearer was shown to everyone on the way");
                    var (shown, heard) = PresenceModel.Kept(keptShown, keptHeard, options.Shown, options.Heard);
                    Expect(rig, when, shown, heard);
                    cases++;
                }
            }

            using (var rig = new Rig(prefabPath, controllerPath, drive: true))
            {
                rig.Set("IsLocal", true);
                rig.Run(Presence.RestoreDelay + 0.5f);
                foreach (var shown in reaches)
                foreach (var heard in reaches)
                {
                    var when = name + ", set shown to " + shown + " and heard by " + heard + ": ";
                    rig.Write(PresenceModel.Shown, (int)shown);
                    rig.Write(PresenceModel.Heard, (int)heard);
                    rig.Run(0.25f);
                    Expect(rig, when, shown, heard);
                    var (keptShown, keptHeard) = PresenceModel.Kept(shown, heard, options.Shown, options.Heard);
                    if (Mathf.RoundToInt(rig.Value(PresenceModel.KeptShown)) != (int)keptShown || Mathf.RoundToInt(rig.Value(PresenceModel.KeptHeard)) != (int)keptHeard)
                        problems.Add(when + "kept " + rig.Value(PresenceModel.KeptShown) + " and " + rig.Value(PresenceModel.KeptHeard) + ", not " + keptShown + " and " + keptHeard);
                    cases++;
                }
            }

            text.AppendLine(name + ": " + cases + " ways of loading with kept settings and of keeping them, drivers carried out");
        }

        /// <summary>Every way the settings can stand, for every kind of viewer, against the model; and where the wearer's own beacons stand.</summary>
        private static void Settings(string prefabPath, string controllerPath, PresenceOptions options, List<string> problems, StringBuilder text)
        {
            var name = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)?.name;
            var tragedian = options.Role == PresenceRole.Tragedian;
            var names = new SelectorNames(options.Selector.Prefix);
            var cases = 0;

            foreach (var viewer in Viewer.All().Where(viewer => tragedian || !viewer.Chosen))
            {
                using (var rig = new Rig(prefabPath, controllerPath))
                {
                    var mover = rig.Component<VRCPositionConstraint>();
                    rig.Set("IsLocal", viewer.Wearer);
                    var (who, heardLevel) = LevelsOf(viewer);
                    rig.Beacons(who, heardLevel);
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

                    foreach (var settings in AllSettings(options.Role))
                    foreach (var sees in viewer.Wearer && tragedian ? new[] { false, true } : new[] { options.SeeAudience })
                    {
                        rig.Settings(settings, sees);
                        rig.Set(WirenookSignature.Parameter, 0.25f);
                        rig.Run(0.25f);
                        cases++;

                        var when = name + ", " + settings + ", for " + viewer + ": ";
                        // What presence itself says; the invisible switch's layer adds the switch to it.
                        var drawn = rig.Float(WirenookSignals.Hidden) < 0.5f;
                        if (drawn != PresenceModel.Drawn(settings, viewer)) problems.Add(when + (drawn ? "drawn" : "not drawn"));

                        var level = rig.Float(WirenookSignals.Spectral);
                        var wanted = PresenceModel.SpectralLevel(settings, viewer);
                        if (!Mathf.Approximately(level, wanted)) problems.Add(when + level + " of a spectre, and " + wanted + " was meant");

                        var audible = rig.Float(WirenookSignals.Muted) < 0.5f;
                        if (audible != PresenceModel.Audible(settings, viewer)) problems.Add(when + (audible ? "heard" : "not heard"));
                        if (mover.IsActive == audible) problems.Add(when + "the head is " + (mover.IsActive ? "moved" : "left") + ", against what it says");
                        if (viewer.Wearer && mover.IsActive) problems.Add(when + "the wearer's own head is moved");

                        // The wearer's own beacons stand where the settings say. (They are local only: elsewhere they are not there at all.)
                        if (viewer.Wearer)
                        {
                            var whoAt = rig.Named("Who Beacon").localPosition.x;
                            var heardAt = rig.Named("Heard Beacon").localPosition.x;
                            var whoMeant = PresenceModel.LevelDistance(PresenceModel.WhoLevel(settings, sees));
                            var heardMeant = PresenceModel.LevelDistance(PresenceModel.HeardLevel(settings));
                            if (!Mathf.Approximately(whoAt, whoMeant)) problems.Add(when + "the who beacon stands at " + whoAt + " m, not " + whoMeant + (sees ? " (watching the audience)" : ""));
                            if (!Mathf.Approximately(heardAt, heardMeant)) problems.Add(when + "the heard beacon stands at " + heardAt + " m, not " + heardMeant);
                        }
                    }
                }
            }

            text.AppendLine(name + ": " + cases + " ways of the settings and viewers played against the model");
        }

        /// <summary>The eye and the ear, for every level a viewer's beacons can stand at, with and without the wearer watching the audience.</summary>
        private static void Signs(string prefabPath, string controllerPath, PresenceOptions options, List<string> problems, StringBuilder text)
        {
            var name = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)?.name;
            var tragedian = options.Role == PresenceRole.Tragedian;
            var cases = 0;
            using (var rig = new Rig(prefabPath, controllerPath))
            {
                Toward? Showing(string sign)
                {
                    Toward? up = null;
                    foreach (Toward answer in Enum.GetValues(typeof(Toward)))
                    {
                        if (rig.Named(sign + " " + answer).localScale.x <= 0.5f) continue;
                        if (up != null) problems.Add(name + ": two of the " + sign.ToLowerInvariant() + "'s answers are up at once");
                        up = answer;
                    }

                    return up;
                }

                foreach (var local in new[] { false, true })
                foreach (var watching in tragedian ? new[] { false, true } : new[] { false })
                for (var who = 0; who <= PresenceModel.WhoLevels; who++)
                {
                    var heard = Math.Min(who, PresenceModel.HeardLevels);
                    rig.Set("IsLocal", local);
                    rig.Set(PresenceModel.SeeAudience, watching);
                    rig.Beacons(who, heard);
                    rig.Run(0.5f);
                    cases++;
                    var when = name + (local ? ", on the wearer's own client" : "") + (watching ? ", watching the audience" : "") + ", a viewer at " + who + "/" + heard + ": ";
                    Toward? eyeMeant = local || who == 0 ? (Toward?)null : PresenceModel.SeesYou(options.Role, watching, who);
                    Toward? earMeant = local || heard == 0 ? (Toward?)null : PresenceModel.HearsYou(options.Role, watching, heard);
                    var eye = Showing("Eye");
                    var ear = Showing("Ear");
                    if (eye != eyeMeant) problems.Add(when + "the eye says " + (eye?.ToString() ?? "nothing") + ", not " + (eyeMeant?.ToString() ?? "nothing"));
                    if (ear != earMeant) problems.Add(when + "the ear says " + (ear?.ToString() ?? "nothing") + ", not " + (earMeant?.ToString() ?? "nothing"));
                }
            }

            text.AppendLine(name + ": the eye and the ear at " + cases + " beacon levels");
        }
    }
}
