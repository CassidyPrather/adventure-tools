using UnityEditor;
using UnityEngine;
using Wirenook.Assets;
using Wirenook.Assets.Editor;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>
    /// Block obnoxious effects: one switch in the kit's menu, for when
    /// something flashy goes off and has to be put out at once. For as long
    /// as it is on, everyone whose eyes are within <see cref="Radius"/> of
    /// the wearer sees the world darkened and greyed, and the particles,
    /// see-through effects and screen-space shaders of other avatars
    /// covered over (Shaders/WirenookEffectBlocker says how and what it
    /// cannot reach). It comes on and goes off over
    /// <see cref="FadeSeconds"/>, the same on every client, so the light
    /// never changes all at once.
    ///
    /// It is a plain tool for staff to cut down distracting effects, not a
    /// safety or medical device: what it can cover depends on how the
    /// effects were made and on each viewer's settings.
    ///
    /// PC only: Android and iOS allow no shader that can take a copy of
    /// the screen, and VRChat's own shaders cannot cover anything nearer
    /// than the surface they are drawn on. Viewers on those platforms see
    /// nothing change.
    ///
    /// It follows the wearer, invisible or not: its two renderers stand apart
    /// from the figure (<see cref="WirenookApart"/>), so hiding the wearer
    /// leaves them be. At rest their bone is next to no size, which keeps the
    /// avatar's bounds small and the renderers off everyone's screen; switched
    /// on, their bounds reach the whole radius, so they are drawn for everyone
    /// inside wherever they look.
    ///
    /// Two renderers, because one takes the copy early and the other has to
    /// be drawn after everything: the cover's has a sorting order one below
    /// the highest there is (<see cref="CoverOrder"/>), which among
    /// see-through things outranks render queue and distance, and it tests
    /// no stencil. What the kit wants seen over the cover (a pause's dark
    /// and sign, the cards) is drawn after it, at
    /// <see cref="GameMaster.LateOrder"/>.
    ///
    /// Synced: one bit.
    /// </summary>
    public sealed class BlockerTool : IStageTool
    {
        /// <summary>How far from the wearer, in metres, eyes are covered.</summary>
        public const float Radius = 25f;

        /// <summary>Seconds it takes to come on, and to go off.</summary>
        public const float FadeSeconds = 1.5f;

        /// <summary>What the menu and the kit's documents call it.</summary>
        public const string Label = "Block obnoxious effects";

        /// <summary>The renderer that draws the cover, and the one the fade is animated on.</summary>
        public const string RendererName = "Effect Blocker";

        /// <summary>The renderer that takes the copy of the screen.</summary>
        public const string CopyName = "Effect Blocker Copy";

        private const string Generated = AdventureToolsBuild.Package + "/Generated";
        public const string GrabMaterial = Generated + "/effect-blocker-grab.mat";
        public const string CoverMaterial = Generated + "/effect-blocker-cover.mat";
        private const string MeshPath = Generated + "/effect-blocker.asset";
        private const string CopyMeshPath = Generated + "/effect-blocker-copy.asset";

        /// <summary>The render queue the copy is taken at: after the opaque world, the sky and the kit's zones (2501), before anything else see-through.</summary>
        public const int GrabQueue = 2510;

        /// <summary>The render queue the cover is drawn at: the last there is.</summary>
        public const int CoverQueue = 5000;

        /// <summary>
        /// The sorting order of the cover's renderer: after every renderer
        /// left at the usual 0 whatever its queue, and one below what the
        /// kit draws over the cover.
        /// </summary>
        public const int CoverOrder = GameMaster.LateOrder - 1;

        /// <summary>Metres above the wearer's feet that "within the radius" is measured from.</summary>
        public const float Height = 1.2f;

        private const float AtRest = 0.0001f;

        public static string On(string prefix) => prefix + "/Block";

        private Transform _reach;

        public void Things(StagePlan plan)
        {
        }

        /// <summary>The two materials, made or brought up to date. Called with the kit's other materials.</summary>
        public static void Materials()
        {
            var shader = Shader.Find("Wirenook/Effect Blocker");
            if (shader == null) throw new System.InvalidOperationException("The shader Wirenook/Effect Blocker is missing from the package.");
            foreach (var (path, cover, queue) in new[] { (GrabMaterial, 0f, GrabQueue), (CoverMaterial, 1f, CoverQueue) })
            {
                var material = AssetFolders.LoadOrCreate(path, () => new Material(shader));
                material.shader = shader;
                material.SetFloat("_Fade", 0f);
                material.SetFloat("_Radius", Radius);
                material.SetFloat("_Cover", cover);
                material.renderQueue = queue;
                EditorUtility.SetDirty(material);
            }
        }

        public void Build(GameMaster kit)
        {
            _reach = GameMasterBuild.Bone(kit.Root, "Blocker Reach", Vector3.zero);
            _reach.localScale = Vector3.one * AtRest;
            var at = new Vector3(0f, Height, 0f);
            foreach (var (name, path, material, order) in new[]
                     {
                         (CopyName, CopyMeshPath, GrabMaterial, 0),
                         (RendererName, MeshPath, CoverMaterial, CoverOrder),
                     })
            {
                // Each also carries a triangle the radius out, for the wearer's
                // own client, which bounds a mesh by its vertices.
                var mesh = new ShapeMesh(_ => Vector2.zero).On(_reach).Slot(0).Corners(at).Reach(at, Radius + 1f);
                var renderer = mesh.Build(kit.Root, name, path, GameMasterBuild.Material(material));
                renderer.rootBone = _reach;
                // A cube round everyone it covers, at full size; next to nothing while the bone rests.
                renderer.localBounds = new Bounds(at, Vector3.one * (2f * Radius + 2f));
                renderer.updateWhenOffscreen = false;
                renderer.sortingOrder = order;
                FeaturePrefab.Ensure<WirenookApart>(renderer.gameObject);
                FeaturePrefab.Ensure<WirenookPcOnly>(renderer.gameObject);
            }
        }

        public void Layers(GameMaster kit)
        {
            var fx = kit.Fx;
            var on = On(kit.Prefix);
            fx.Bool(on);
            var reach = kit.Path(_reach);
            var cover = RendererName;

            var layer = fx.Layer("Effect Blocker");
            var off = layer.State("Off", fx.Clip("blocker off", clip =>
            {
                PopToggle.Scale(clip, reach, AnimationCurve.Constant(0f, 1f / 60f, AtRest));
                clip.Material<SkinnedMeshRenderer>(cover, "_Fade", 0f);
            }));
            // Coming on: the clip does not loop, so the state rests on its last frame, fully on.
            var coming = layer.State("Coming on",fx.Clip("blocker coming on", clip =>
            {
                PopToggle.Scale(clip, reach, AnimationCurve.Constant(0f, FadeSeconds, 1f));
                clip.Material<SkinnedMeshRenderer>(cover, "_Fade", AnimationCurve.EaseInOut(0f, 0f, FadeSeconds, 1f));
            }));
            var going = layer.State("Going off", fx.Clip("blocker going off", clip =>
            {
                PopToggle.Scale(clip, reach, AnimationCurve.Constant(0f, FadeSeconds, 1f));
                clip.Material<SkinnedMeshRenderer>(cover, "_Fade", AnimationCurve.EaseInOut(0f, 1f, FadeSeconds, 0f));
            }));

            var full = layer.State("On", fx.Clip("blocker on", clip =>
            {
                PopToggle.Scale(clip, reach, AnimationCurve.Constant(0f, 1f / 60f, 1f));
                clip.Material<SkinnedMeshRenderer>(cover, "_Fade", 1f);
            }));

            // Each fade runs to its end before the other may start, so a quick
            // flick off and on again never jumps: it is late by at most one fade.
            // The ends of the fades are transitions of their own with no
            // condition, because one with an exit time and a condition is only
            // tried as the state comes round to that time.
            off.To(coming).IfTrue(on);
            coming.To(full).AfterTime(1f);
            full.To(going).IfFalse(on);
            going.To(off).AfterTime(1f);
        }

        public void Menu(GameMaster kit)
        {
            kit.Parameters.Add(FeaturePrefab.SyncedBool(On(kit.Prefix)));
            var holder = kit.Child("Menu Block");
            FeaturePrefab.MenuToggle(holder, Label, "block-effects", On(kit.Prefix));
            // Among the tools' folders, in the order the kit lists the tools.
            holder.transform.SetAsLastSibling();
        }
    }
}
