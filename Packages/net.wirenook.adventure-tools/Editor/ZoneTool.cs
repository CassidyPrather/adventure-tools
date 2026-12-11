using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEngine;
using Wirenook.AdventureTools.Core;
using Wirenook.Assets.Editor;
using Wirenook.SelectiveAnimation.Core;
using Wirenook.SelectiveAnimation.Editor;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>
    /// Zone markers: abstract spheres a game master sets down to say "in
    /// here", in their signature colour. Each is aimed with the pointer and
    /// set down on the stage, has a size from a dial in the menu, and is
    /// shown to everyone or to the people backstage alone.
    ///
    /// Every platform draws a marker as a ring of dashes on the ground and
    /// two dashed arches over it, drifting slowly round. That is plain
    /// geometry in the kit's one mesh, so it also survives a viewer who has
    /// the avatar's shaders blocked.
    ///
    /// PC adds what the request was for: a dashed line that lies on the
    /// meshes the sphere's edge crosses, and a faint tint on everything
    /// inside. Both are stencil volumes (Shaders/WirenookStageVolume): the
    /// tint a ball, the dashes a thin shell cut into slices of which every
    /// other one is kept. They need no depth texture and no light. Zones
    /// that overlap each other leave the overlap untinted; the shader's
    /// header says why.
    ///
    /// Synced, for each zone: on show (the stage's bit) and backstage only
    /// (a bit). The size is the zone's value on the stage, which rides the
    /// bus: a turn of the dial reaches everyone else a second or two later.
    /// </summary>
    public sealed class ZoneTool : IStageTool
    {
        /// <summary>How many zones the kit can have standing at once.</summary>
        public int Count = 3;

        /// <summary>Seconds a marker takes to drift once round.</summary>
        public const float TurnSeconds = 90f;

        /// <summary>How thick the shell the dashes are cut from is, as a share of the radius.</summary>
        public const float Shell = 0.03f;

        public static string Name(int zone) => "Zone " + zone;
        public static string BackstageOnly(string prefix, int zone) => prefix + "/Zone" + zone + "/Backstage";

        private Transform[] _bones;
        private Transform[] _sizes;

        public void Things(StagePlan plan)
        {
            for (var zone = 1; zone <= Count; zone++) plan.Thing(Name(zone), value: ZoneModel.RestingAmount);
        }

        public void Build(GameMaster kit)
        {
            _bones = new Transform[Count];
            _sizes = new Transform[Count];
            for (var zone = 1; zone <= Count; zone++)
            {
                var bone = kit.Stage.Hold(Name(zone), kit.Stage[Name(zone)]);
                var size = GameMasterBuild.Bone(bone.gameObject, "Size", Vector3.zero);
                _bones[zone - 1] = bone;
                _sizes[zone - 1] = size;
                Marker(kit, size);
            }
        }

        /// <summary>
        /// Adds one marker, a metre in radius, to the kit's meshes, carried
        /// by <paramref name="size"/>: scale that bone to the radius wanted.
        /// For any tool that marks a sphere in the world.
        /// </summary>
        public static void Marker(GameMaster kit, Transform size, string swatch = "glow-cyan")
        {
            var solid = kit.Solid.On(size).Colour(swatch);
            const int dashes = 16;
            for (var dash = 0; dash < dashes; dash++)
                solid.Bend(1f - 0.014f, 1f, 0f, 0.014f, dash * 360f / dashes, 180f / dashes, 2);

            // Two arches over the top: the same dashes, stood on edge.
            foreach (var heading in new[] { 0f, 90f })
            {
                solid.At(Vector3.zero, Quaternion.Euler(0f, heading, 0f) * Quaternion.Euler(90f, 0f, 0f));
                const int arch = 9;
                for (var dash = 0; dash < arch; dash++)
                    solid.Bend(1f - 0.012f, 1f, -0.006f, 0.006f, 180f + (dash + 0.25f) * 180f / arch, 90f / arch, 2);
            }

            solid.At(Vector3.zero);

            var tint = kit.Effect(GameMasterBuild.Material(GameMasterBuild.TintMaterial));
            kit.Effects.On(size).Slot(tint).Slice(0f, 1f - Shell, 0f, 360f, 10, 20);
            var line = kit.Effect(GameMasterBuild.Material(GameMasterBuild.DashMaterial));
            const int slices = 24;
            kit.Effects.On(size).Slot(line);
            for (var slice = 0; slice < slices; slice += 2)
                kit.Effects.Slice(1f - Shell, 1f, slice * 360f / slices, 360f / slices, 10, 2);
        }

        public void Layers(GameMaster kit)
        {
            var fx = kit.Fx;
            for (var zone = 1; zone <= Count; zone++)
            {
                var thing = kit.Stage[Name(zone)];
                var backstage = BackstageOnly(kit.Prefix, zone);
                var sizePath = kit.Path(_sizes[zone - 1]);
                GameMasterBuild.Sized(fx, Name(zone) + " Size", sizePath, thing.Value);

                var audience = thing.Mine.Or(thing.Standing.And(Audience.WhenFalse(backstage).Or(GameMaster.Backstage)));
                kit.Stage.Show(fx, Name(zone), new[] { kit.Path(_bones[zone - 1]) }, audience, (clip, phase) =>
                {
                    if (phase != "on") return;
                    clip.Curve(sizePath, typeof(Transform), "localEulerAnglesRaw.y", AnimationCurve.Linear(0f, 0f, TurnSeconds, 360f)).Loop();
                });
            }
        }

        public void Menu(GameMaster kit)
        {
            var folder = kit.Folder("Zones", "zones");
            for (var zone = 1; zone <= Count; zone++)
            {
                var thing = kit.Stage[Name(zone)];
                kit.Parameters.Add(FeaturePrefab.SyncedBool(BackstageOnly(kit.Prefix, zone)));

                var own = FeaturePrefab.Child(folder, "Menu " + Name(zone));
                FeaturePrefab.MenuFolder(own, Name(zone), "zone-" + zone);
                kit.Stage.MenuAim(FeaturePrefab.Child(own, "Menu Aim"), thing, "Aim");
                kit.Stage.MenuShown(FeaturePrefab.Child(own, "Menu Shown"), thing, "Shown");
                FeaturePrefab.MenuToggle(FeaturePrefab.Child(own, "Menu Backstage"), "Backstage only", "backstage-only", BackstageOnly(kit.Prefix, zone));
                kit.Stage.MenuValue(FeaturePrefab.Child(own, "Menu Size"), thing, "Size", "size");
                // A zone is round and turns on its own: nothing to turn it by.
                kit.Stage.MenuSet(FeaturePrefab.Child(own, "Menu Set"), dial: false);
            }
        }
    }

    /// <summary>
    /// The pause: dropped where the tragedian stands, with a radius.
    ///
    /// Everyone, on every platform and with the avatar's shaders blocked,
    /// sees a ring on the ground and a pause sign turning over its middle:
    /// plain geometry. A sound plays from the spot when it begins and when
    /// it ends, and is heard as far as the largest pause reaches.
    ///
    /// On PC the people whose eyes are inside also have the rest of the
    /// world put out: everything beyond the edge of the pause goes dark,
    /// deep enough that only what is inside is left to look at
    /// (Shaders/WirenookStageDark). What is inside stays lit, and so does
    /// anything that marks itself as a wirenook avatar, the tragedian
    /// first, wherever it stands. They also get a card on their screen
    /// that says "paused" (Shaders/WirenookStageNotice), which fades
    /// after a few seconds and stays away until the next pause. The dark
    /// comes on over <see cref="DarkSeconds"/>, so the light never changes
    /// all at once. People outside are shown the same card as a sign
    /// standing over the middle, turned to face each of them and larger
    /// the further off they are, for as long as the pause lasts. All of it
    /// goes by where the viewer's eyes are, worked out in the shader, so
    /// none of it is limited by how far a contact reaches.
    ///
    /// Android and iOS draw the ring and the sign and play the sounds: no
    /// shader they allow can darken one side of a boundary and not the
    /// other.
    ///
    /// With <see cref="Spotlight"/>, a real light hangs over the middle
    /// for as long as the pause lasts. A light takes an avatar to Poor by
    /// itself, so it is for a kit that is Poor already.
    ///
    /// Synced: on show (the stage's bit). The size is the pause's value on
    /// the stage, which rides the bus.
    /// </summary>
    public sealed class PauseTool : IStageTool
    {
        public const string ThingName = "Pause";

        /// <summary>Metres above the ground the sign turns at.</summary>
        public const float SignHeight = 2.4f;

        /// <summary>Metres above the ground the point is that a viewer's eyes are measured from.</summary>
        public const float EyeLevel = 1.2f;

        /// <summary>Seconds the dark takes to come on: slowly, so the light never changes all at once.</summary>
        public const float DarkSeconds = 1.5f;

        /// <summary>Metres above the eye-level point that the sign for those outside stands: over the turning sign.</summary>
        public const float BillboardHeight = SignHeight + 0.9f - EyeLevel;

        /// <summary>The card's width in metres on the screens of the people inside, at 1.6 m from the eyes.</summary>
        public const float CardWidth = 0.75f;

        /// <summary>The sign's width in metres up close, and how much wider it is for each metre further off, so it reads across a room.</summary>
        public const float BillboardWidth = 2.4f;
        public const float BillboardGrowth = 0.12f;

        /// <summary>How far the sounds carry, in metres: as far as the largest pause reaches.</summary>
        public const float Heard = PauseModel.LargestRadius;

        /// <summary>Hang a real light over the middle of the pause. It ranks the avatar Poor.</summary>
        public bool Spotlight;

        /// <summary>Metres above the ground the light hangs, and how wide it opens, in degrees.</summary>
        public const float SpotHeight = 7f;
        public const float SpotAngle = 120f;

        /// <summary>Metres above the ground the band round the edge runs between: about a waist, where it is in view from inside and out.</summary>
        public const float EdgeBottom = 0.95f;
        public const float EdgeTop = 1.1f;

        /// <summary>How many dashes the band is cut into, so it reads as a line drawn round the table and not a wall.</summary>
        public const int EdgeDashes = 24;

        /// <summary>The sounds' boost, in decibels: VRChat's most for an avatar, since everyone in the ring is to hear them.</summary>
        public const float SoundGain = 10f;

        /// <summary>Metres from the middle that the sounds are heard at their full loudness.</summary>
        public const float SoundNear = 8f;

        private Transform _bone;
        private Transform _size;
        private Transform _edge;
        private Transform _sign;
        private Light _light;

        public void Things(StagePlan plan)
        {
            plan.Thing(ThingName, atFeet: true, value: PauseModel.RestingAmount);
        }

        public void Build(GameMaster kit)
        {
            _bone = kit.Stage.Hold(ThingName, kit.Stage[ThingName]);
            _size = GameMasterBuild.Bone(_bone.gameObject, "Size", Vector3.zero);
            _sign = GameMasterBuild.Bone(_bone.gameObject, "Sign", new Vector3(0f, SignHeight, 0f));
            // Scaled to the radius across and not up, so the band keeps its height.
            _edge = GameMasterBuild.Bone(_bone.gameObject, "Edge", Vector3.zero);

            kit.Solid.On(_size).Colour("glow-cyan").Bend(0.975f, 1f, 0f, 0.02f, 0f, 360f, 48)
                .Colour("white").Bend(0.93f, 0.942f, 0f, 0.012f, 0f, 360f, 48);
            // A dashed band round the edge at waist height: where the pause
            // ends, plain to everyone on either side of it and on every
            // platform, without looking down.
            var edge = kit.Solid.On(_edge).Colour("glow-cyan");
            for (var dash = 0; dash < EdgeDashes; dash++)
                edge.Bend(0.996f, 1f, EdgeBottom, EdgeTop, dash * 360f / EdgeDashes, 360f / EdgeDashes * 0.6f, 2);
            kit.Solid.On(_sign).Colour("glow-cyan")
                .Box(new Vector3(-0.11f, 0f, 0f), new Vector3(0.12f, 0.42f, 0.07f))
                .Box(new Vector3(0.11f, 0f, 0f), new Vector3(0.12f, 0.42f, 0.07f));

            // On the mesh drawn after everything: the dark puts out other avatars' effects
            // beyond the edge whatever queue they are in, and it and the card are drawn over
            // the effect blocker's cover, so a pause stays a pause with the blocker on.
            var dark = kit.LateEffect(GameMasterBuild.Material(GameMasterBuild.DarkMaterial));
            kit.Late.On(_size).Slot(dark).Shell(12, 24);
            var card = kit.LateEffect(GameMasterBuild.Material(GameMasterBuild.CardMaterial));
            kit.Late.On(_bone).Slot(card).Corners(new Vector3(0f, EyeLevel, 0f))
                // The same card, as a sign for the people outside: the shader tells the two apart by the normal.
                .Corners(new Vector3(0f, EyeLevel, 0f), Vector3.down);

            // Heard from the spot itself, and from further off than a cue: it is for the whole table.
            var spatial = WirenookSounds.Source(_bone.gameObject, shared: false).GetComponent<VRC.SDK3.Avatars.Components.VRCSpatialAudioSource>();
            spatial.Far = Heard;
            spatial.Near = SoundNear;
            spatial.Gain = SoundGain;

            var lamp = _bone.Find("Spotlight");
            if (Spotlight)
            {
                var holder = GameMasterBuild.Bone(_bone.gameObject, "Spotlight", new Vector3(0f, SpotHeight, 0f));
                holder.localRotation = Quaternion.Euler(90f, 0f, 0f);
                _light = FeaturePrefab.Ensure<Light>(holder.gameObject);
                _light.type = LightType.Spot;
                _light.spotAngle = SpotAngle;
                _light.range = SpotHeight * 3f;
                _light.intensity = 1.6f;
                _light.color = new Color(1f, 0.93f, 0.8f);
                _light.shadows = LightShadows.None;
                _light.renderMode = LightRenderMode.Auto;
                // On for as long as the pause is shown (Layers).
                _light.enabled = false;
            }
            else if (lamp != null)
            {
                UnityEngine.Object.DestroyImmediate(lamp.gameObject);
            }
        }

        public void Layers(GameMaster kit)
        {
            var fx = kit.Fx;
            var thing = kit.Stage[ThingName];
            var effects = GameMaster.LateName;
            var edgePath = kit.Path(_edge);
            GameMasterBuild.Sized(fx, "Pause Size", kit.Path(_size), thing.Value, PauseModel.Radius, PauseModel.RestingAmount, (clip, radius) =>
            {
                clip.Material<SkinnedMeshRenderer>(effects, "_Radius", radius);
                clip.Curve(edgePath, typeof(Transform), "m_LocalScale.x", radius)
                    .Curve(edgePath, typeof(Transform), "m_LocalScale.y", AnimationCurve.Constant(0f, 1f, 1f))
                    .Curve(edgePath, typeof(Transform), "m_LocalScale.z", radius);
            });

            var signPath = kit.Path(_sign);
            var lightPath = _light != null ? kit.Path(_light.transform) : null;
            var states = kit.Stage.Show(fx, "Pause", new[] { kit.Path(_bone) }, thing.Shown, (clip, phase) =>
            {
                var sign = phase == "appear" ? AnimationCurve.EaseInOut(0f, 0f, PopToggle.AppearSeconds, 1f)
                    : phase == "disappear" ? AnimationCurve.EaseInOut(0f, 1f, PopToggle.DisappearSeconds, 0f)
                    : AnimationCurve.Constant(0f, 1f / 60f, phase == "on" ? 1f : 0f);
                clip.Material<SkinnedMeshRenderer>(effects, "_Billboard", sign);
                if (lightPath != null) clip.Constant(lightPath, typeof(Light), "m_Enabled", phase == "off" ? 0f : 1f);
                if (phase != "on") return;
                clip.Curve(signPath, typeof(Transform), "localEulerAnglesRaw.y", AnimationCurve.Linear(0f, 0f, 8f, 360f)).Loop();
            });

            // The card: it comes up as the pause begins, stays a few
            // seconds, fades, and is not shown again until the next pause.
            // The clip does not loop, so the layer rests on its last frame.
            var told = PauseModel.NoticeSeconds;
            var telling = fx.Clip("pause card telling", clip => clip.Material<SkinnedMeshRenderer>(effects, "_Show", new AnimationCurve(
                new Keyframe(0f, 0f, 0f, 0f), new Keyframe(0.3f, 1f, 0f, 0f), new Keyframe(told, 1f, 0f, 0f),
                new Keyframe(told + PauseModel.NoticeFadeSeconds, 0f, 0f, 0f))));
            var silent = fx.Clip("pause card silent", clip => clip.Material<SkinnedMeshRenderer>(effects, "_Show", 0f));
            thing.Shown.Layer(fx, "Pause Card", telling, silent);

            // The dark: it comes on slowly and rests there, as the card's
            // layer does, and goes as quickly as the ring that carries it.
            var darkening = fx.Clip("pause dark coming", clip => clip.Material<SkinnedMeshRenderer>(effects, "_Dark",
                AnimationCurve.EaseInOut(0f, 0f, DarkSeconds, 1f)));
            var lifting = fx.Clip("pause dark going", clip => clip.Material<SkinnedMeshRenderer>(effects, "_Dark",
                AnimationCurve.EaseInOut(0f, 1f, PopToggle.DisappearSeconds, 0f)));
            thing.Shown.Layer(fx, "Pause Dark", darkening, lifting);
            var source = kit.Path(_bone) + "/" + WirenookSounds.SourceName;
            WirenookSounds.PlayOnEnter(states.Appear, source, "pause");
            WirenookSounds.PlayOnEnter(states.Disappear, source, "resume");
        }

        public void Menu(GameMaster kit)
        {
            var thing = kit.Stage[ThingName];
            var folder = kit.Folder("Pause", "pause-zone");
            kit.Stage.MenuNow(FeaturePrefab.Child(folder, "Menu Here"), thing, "Pause here", "pause-here");
            kit.Stage.MenuShown(FeaturePrefab.Child(folder, "Menu Paused"), thing, "Paused", "pause");
            kit.Stage.MenuValue(FeaturePrefab.Child(folder, "Menu Size"), thing, "Size", "size");
        }
    }

    /// <summary>
    /// The pointer's place in the kit's menu. The pointer itself is built
    /// with the kit, because the stage aims with it.
    /// </summary>
    public sealed class PointerTool : IStageTool
    {
        public void Things(StagePlan plan)
        {
        }

        public void Build(GameMaster kit)
        {
        }

        public void Layers(GameMaster kit)
        {
        }

        public void Menu(GameMaster kit)
        {
            kit.Pointer.AddMenu(kit.Folder("Pointer", "pointer"));
        }
    }
}
