using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Dynamics.Constraint.Components;
using Wirenook.AdventureTools.Core;
using Wirenook.Assets;
using Wirenook.Assets.Editor;
using Wirenook.SelectiveAnimation.Editor;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>
    /// Generates the invisible switch and presence: their prefabs,
    /// animators and the material a spectre is drawn with on mobile. Everything
    /// under Generated/ and Prefabs/ that they name is rebuilt in place by
    /// <see cref="Rebuild"/>.
    /// </summary>
    public static class PresenceBuild
    {
        private const string Package = AdventureToolsBuild.Package;
        private const string Generated = Package + "/Generated";
        private const string Prefabs = Package + "/Prefabs";

        /// <summary>The invisible switch: one synced bit, and nothing of the avatar is drawn for anyone else.</summary>
        public const string UnseenPrefab = Prefabs + "/Wirenook Unseen.prefab";

        /// <summary>Presence for a tragedian, anyone behind the scenes: it starts out backstage, seen and heard there only.</summary>
        public const string PresencePrefab = Prefabs + "/Wirenook Presence.prefab";

        /// <summary>Presence for the audience: seen and heard by the rest of the audience, and by tragedians who watch it.</summary>
        public const string AudiencePrefab = Prefabs + "/Wirenook Presence (Audience).prefab";

        public const string UnseenController = Generated + "/unseen-fx.controller";
        public const string PresenceController = Generated + "/presence-fx.controller";
        public const string AudienceController = Generated + "/presence-audience-fx.controller";

        /// <summary>
        /// What a spectre is drawn with on Android and iOS: VRChat's
        /// additive particle shader, reading one texel of
        /// <see cref="HueStrip"/>. On PC the avatar's own shader draws it.
        /// </summary>
        public const string SpectreMobileMaterial = Generated + "/spectre-mobile.mat";

        /// <summary>Every signature colour in a row, for a shader that has no colour of its own to set.</summary>
        public const string HueStrip = Generated + "/spectre-hues.asset";

        public const string MobileSpectreShader = "VRChat/Mobile/Particles/Additive";

        public const int HueStripTexels = 64;

        /// <summary>Where along the strip no turn of the hue is: the middle of its first texel.</summary>
        public const float HueStripStart = 0.5f / HueStripTexels;

        /// <summary>How much of the mobile spectre's colour is added to what is behind it.</summary>
        private const float MobileStrength = 0.32f;

        /// <summary>The layer that stops the avatar being drawn; checks look for it.</summary>
        public const string UnseenLayer = "Unseen";

        /// <summary>
        /// Whether somebody who is invisible or has vanished is without a
        /// nameplate too, and so without a voice, which VRChat puts at the
        /// same bone. Set it to false and rebuild to leave both alone:
        /// VRChat's rules on nameplates may ask for that one day.
        /// </summary>
        public const bool HidesNameplate = true;

        /// <summary>The layer that takes the nameplate away.</summary>
        public const string NameplateLayer = "Unseen Nameplate";

        public const string NotDrawnState = "Not drawn";
        public const string DrawnState = "Drawn";
        public const string SpectreState = "Drawn as a spectre";
        public const string ApparitionState = "Drawn as an apparition";
        public const string VanishedState = "Drawn as mist";

        /// <summary>Seconds an avatar with presence stays undrawn after it loads, on every client.</summary>
        public const float LoadingSeconds = 0.1f;

        public const string UnseenLabel = "Invisible";
        public const string UnseenIcon = "unseen";
        public const string UnseenFeature = "unseen";
        public const string PresenceFeatureId = "presence";

        /// <summary>
        /// How a tragedian starts out: seen and heard backstage
        /// only, watching the audience and not seen by it, and never drawn
        /// where its animations do not run.
        /// </summary>
        public static PresenceOptions TragedianOptions() => new PresenceOptions
        {
            Role = PresenceRole.Tragedian, Shown = Reach.Backstage, Heard = Reach.Backstage, SeeAudience = true, ToAudience = false, RestHidden = true,
        };

        /// <summary>How one of the audience starts out: seen and heard by its own side only, and never drawn where its animations do not run.</summary>
        public static PresenceOptions AudienceOptions() => new PresenceOptions
        {
            Role = PresenceRole.Audience, Shown = Reach.Backstage, Heard = Reach.Backstage, RestHidden = true,
        };

        /// <summary>Checks the generated prefabs and animators as far as the editor can; see <see cref="PresenceCheck"/>.</summary>
        [MenuItem("Tools/Wirenook/Adventure Tools/Verify Presence")]
        public static string Verify()
        {
            var report = PresenceCheck.Run();
            Debug.Log("[adventure-tools] " + report);
            return report;
        }

        [MenuItem("Tools/Wirenook/Adventure Tools/Rebuild Presence")]
        public static void Rebuild()
        {
            Circle.Prepare();
            Materials();
            Unseen();
            PresenceFeature(PresencePrefab, PresenceController, Generated + "/presence-reticle.asset",
                Generated + "/presence-signs.asset", TragedianOptions());
            PresenceFeature(AudiencePrefab, AudienceController, null, Generated + "/presence-audience-signs.asset", AudienceOptions());
            AssetDatabase.SaveAssets();
            Debug.Log("[adventure-tools] Rebuilt the invisible switch and presence.");
        }

        /// <summary>A parameter that lives in the animator alone, on every client separately.</summary>
        internal static ParameterConfig Own(string name)
        {
            return new ParameterConfig
            {
                nameOrPrefix = name, syncType = ParameterSyncType.NotSynced, localOnly = true,
                defaultValue = 0f, hasExplicitDefaultValue = true,
            };
        }

        private static void Materials()
        {
            var mobileShader = Shader.Find(MobileSpectreShader);
            if (mobileShader == null) throw new System.InvalidOperationException("The VRChat SDK's shader " + MobileSpectreShader + " is missing.");

            // One row of the signature colour at every turn of its hue. The
            // mobile material reads a single texel of it, whichever its
            // offset names, for every point of the avatar: its tiling is
            // nought.
            var strip = AssetFolders.LoadOrCreate(HueStrip, () => new Texture2D(HueStripTexels, 2, TextureFormat.RGBA32, false));
            if (strip.width != HueStripTexels || strip.height != 2) strip.Reinitialize(HueStripTexels, 2, TextureFormat.RGBA32, false);
            strip.name = "spectre-hues";
            strip.wrapModeU = TextureWrapMode.Repeat;
            strip.wrapModeV = TextureWrapMode.Clamp;
            strip.filterMode = FilterMode.Bilinear;
            for (var x = 0; x < HueStripTexels; x++)
            {
                var colour = WirenookSignature.Colour(x / (float)HueStripTexels);
                colour.a = MobileStrength;
                strip.SetPixel(x, 0, colour);
                strip.SetPixel(x, 1, colour);
            }

            strip.Apply(false, false);
            EditorUtility.SetDirty(strip);

            var mobile = AssetFolders.LoadOrCreate(SpectreMobileMaterial, () => new Material(mobileShader));
            mobile.shader = mobileShader;
            mobile.mainTexture = strip;
            mobile.mainTextureScale = Vector2.zero;
            mobile.mainTextureOffset = new Vector2(HueStripStart, 0.5f);
            EditorUtility.SetDirty(mobile);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// The invisible switch. One layer, which every avatar carries, and
        /// the one place that says how the wearer's figure is drawn on a
        /// client:
        ///
        ///   not at all    where the wearer has switched themself invisible
        ///                 (their own client excepted, and those of the
        ///                 people backstage with them, who are never hidden
        ///                 from), or where a feature that decides viewer by
        ///                 viewer says so (<see cref="WirenookSignals.Hidden"/>);
        ///   as a spectre  on the wearer's own client while the switch is
        ///                 on, which is how they know it is, and wherever a
        ///                 feature raises <see cref="WirenookSignals.Spectral"/>
        ///                 all the way;
        ///   an apparition where a feature raises it half way;
        ///   as mist       on the wearer's own client while a trick has
        ///                 made them vanish (<see cref="WirenookSignals.Vanished"/>),
        ///                 which hides them from everyone else just as the
        ///                 switch does;
        ///   as it is      otherwise.
        ///
        /// Each clip says which, in <see cref="WirenookSignals.Drawn"/>,
        /// switches the stand-in for the avatar's renderers on or off, and
        /// sets the properties the avatar's own shader draws spectres by:
        /// how much of one, and in which look (<see cref="SpectralLook"/>).
        /// The look is the avatar's own, which the build fills in, but for
        /// the mist, which is a spectre in that look on any avatar. The
        /// build turns the switch into materials once the optimiser has
        /// run (<see cref="WirenookRenderers.StayOn"/>): no renderer of a
        /// built avatar is ever switched off, because VRChat stops the
        /// animator of an avatar that has none in view, and it could then
        /// never switch them on again. On Android and iOS, where no shader
        /// has such a property, a spectre is a material in every slot as
        /// well, and an apparition is drawn as the figure is.
        ///
        /// It starts undrawn and stays so for a moment
        /// (<see cref="LoadingSeconds"/>) whatever the parameters say, so
        /// that an avatar which loads hidden from someone is never shown to
        /// them on the way: what says it is hidden there is itself worked
        /// out by an animator, a frame or two after loading. That is for
        /// avatars with presence. The build has every other avatar start
        /// drawn (<see cref="WirenookRenderers"/>, StartDrawn): one that
        /// starts hidden stays so for a viewer whose client stops its
        /// animator in that moment.
        ///
        /// A second layer takes the nameplate away from those who are not
        /// drawn the figure (<see cref="Presence.NamelessHere"/>), by moving
        /// the head bone far overhead. Unlike presence it does that on any
        /// rig: the head goes with the bone, and its hair and ears, but it
        /// only ever goes where nothing of the figure is drawn. On the way
        /// back the constraint first sets the bone down where it rests, so
        /// that no head is left behind if nothing else writes the place of
        /// that bone. An avatar with presence leaves the mover to that.
        /// </summary>
        private static void Unseen()
        {
            var mobile = AssetDatabase.LoadAssetAtPath<Material>(SpectreMobileMaterial);
            FeaturePrefab.Edit(UnseenPrefab, root =>
            {
                var standIn = FeaturePrefab.AvatarRenderers(root);
                standIn.spectre = mobile;
                var path = FeaturePrefab.PathTo(root, standIn.transform);
                var materials = FeaturePrefab.AvatarMaterials(root);

                var fx = ControllerBuilder.Rebuild(UnseenController);
                fx.Bool(WirenookSignals.Unseen).Float(WirenookSignals.Hidden).Float(WirenookSignals.Spectral).Float(WirenookSignals.Drawn)
                    .Float(WirenookSignals.Vanished);
                fx.Declare(Presence.NotDrawnHere).Declare(Presence.SpectralHere).Declare(Presence.ApparentHere).Declare(Presence.VanishedHere);
                AnimationClip Body(string name, int drawn, float light, float seconds = 1f / 60f, int look = SpectralLook.Default) =>
                    fx.Clip(name, clip => clip
                        .Constant(path, typeof(SkinnedMeshRenderer), "m_Enabled", drawn > 0 ? 1f : 0f, seconds)
                        .Material<SkinnedMeshRenderer>(materials, Presence.SpectralProperty, AnimationCurve.Constant(0f, seconds, light))
                        .Material<SkinnedMeshRenderer>(materials, SpectralLook.Property, AnimationCurve.Constant(0f, seconds, look))
                        .Parameter(WirenookSignals.Drawn, AnimationCurve.Constant(0f, seconds, drawn)));

                var layer = fx.Layer(UnseenLayer);
                var loading = layer.State("Loading", Body("not drawn yet", 0, 0f, LoadingSeconds));
                var seen = Presence.DrawnHere.And(Presence.VanishedHere.Not());
                var states = new[]
                {
                    (state: layer.State(NotDrawnState, Body("not drawn", 0, 0f)), audience: Presence.NotDrawnHere),
                    (state: layer.State(DrawnState, Body("drawn", 1, 0f)),
                        audience: seen.And(Presence.SpectralHere.Not()).And(Presence.ApparentHere.Not())),
                    (state: layer.State(SpectreState, Body("drawn as a spectre", 2, 1f)), audience: seen.And(Presence.SpectralHere)),
                    (state: layer.State(ApparitionState, Body("drawn as an apparition", 3, PresenceModel.ApparitionLight)),
                        audience: seen.And(Presence.SpectralHere.Not()).And(Presence.ApparentHere)),
                    // A spectre to everything that asks how the figure is drawn (and on mobile, the one spectre there is).
                    (state: layer.State(VanishedState, Body("drawn as mist", 2, 1f, look: SpectralLook.Mist)),
                        audience: Presence.DrawnHere.And(Presence.VanishedHere)),
                };
                loading.To(states[0].state).AfterTime(1f);
                foreach (var from in states)
                foreach (var to in states)
                    if (from.state != to.state)
                        from.state.To(to.state).For(to.audience);

                if (HidesNameplate)
                {
                    var head = Presence.HeadMover(root, "Nameplate", withWhatItCarries: true);
                    fx.Bool(WirenookSignals.Afk).Bool(WirenookSignals.Away);
                    fx.Declare(Presence.NamelessHere);
                    AnimationClip Plate(string name, bool active, float weight, float seconds = 1f / 60f) => fx.Clip("nameplate " + name, clip => clip
                        .Constant(head, typeof(VRCPositionConstraint), "IsActive", active ? 1f : 0f, seconds)
                        .Constant(head, typeof(VRCPositionConstraint), "GlobalWeight", weight, seconds));
                    var plate = fx.Layer(NameplateLayer);
                    var worn = plate.State("Worn", Plate("worn", false, 1f));
                    var taken = plate.State("Taken away", Plate("taken away", true, 1f));
                    var back = plate.State("Put back", Plate("put back", true, 0f, 0.05f));
                    worn.To(taken).For(Presence.NamelessHere);
                    taken.To(back).For(Presence.NamelessHere.Not());
                    back.To(worn).AfterTime(1f);
                }
                else
                {
                    foreach (var name in new[] { "Out Of Earshot", "Nameplate" })
                    {
                        var stale = root.transform.Find(name);
                        if (stale != null) Object.DestroyImmediate(stale.gameObject);
                    }
                }

                fx.Save();

                FeaturePrefab.Merge(root, fx.Controller);
                FeaturePrefab.Parameters(root, FeaturePrefab.SyncedBool(WirenookSignals.Unseen), Own(WirenookSignals.Hidden),
                    Own(WirenookSignals.Spectral), Own(WirenookSignals.Drawn), Own(WirenookSignals.Vanished));
                FeaturePrefab.InstallMenu(root);
                FeaturePrefab.MenuToggle(root, UnseenLabel, UnseenIcon, WirenookSignals.Unseen);
                FeaturePrefab.Describe(root, UnseenFeature, "Invisible switch", UnseenIcon, tag: "");
            });
        }

        private static void PresenceFeature(string prefabPath, string controllerPath, string reticlePath, string signsPath,
            PresenceOptions options)
        {
            FeaturePrefab.Edit(prefabPath, root =>
            {
                var presence = Presence.Configure(root, options, reticlePath, signsPath);
                var fx = ControllerBuilder.Rebuild(controllerPath);
                presence.AddLayers(fx);
                fx.Save();

                FeaturePrefab.Merge(root, fx.Controller);
                FeaturePrefab.Parameters(root, presence.Parameters().ToArray());
                FeaturePrefab.InstallMenu(root);
                FeaturePrefab.MenuFolder(root, "Presence", "presence");
                presence.AddMenu(root);
                FeaturePrefab.Describe(root, PresenceFeatureId, "Presence", "presence", "presence", 6, joinAvatarMesh: true);
            });
        }
    }
}
