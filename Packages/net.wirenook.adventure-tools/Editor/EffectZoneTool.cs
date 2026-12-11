using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Contact.Components;
using Wirenook.AdventureTools.Core;
using Wirenook.Assets.Editor;
using Wirenook.SelectiveAnimation.Core;
using Wirenook.SelectiveAnimation.Editor;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>
    /// One effect zone: an effect of someone's own (particles, a mesh,
    /// lights: any prefab) that a game master sets down in the world like a
    /// zone marker and sizes with a dial.
    /// </summary>
    [Serializable]
    public sealed class EffectZone
    {
        [Tooltip("What the menu calls it. Also the name of its folder and of its synced bit, so keep it unique in the kit.")]
        public string Name = "Effect";

        [Tooltip("The prefab to set down. Build it for a zone one metre in radius, standing on the ground at its origin: the zone scales it to the radius the dial says. Particle systems in it are switched to scale with it.")]
        public GameObject Effect;

        [Tooltip("The icon in the menu: one of the wirenook icons by name (zone, campfire, trait-fire, trait-ice, trait-wind, ...).")]
        public string Icon = "zone";

        [Tooltip("An icon of your own instead, if you have one.")]
        public Texture2D CustomIcon;

        [Tooltip("The colour of the ring that only you see, as a swatch of the wirenook palette.")]
        public string Swatch = "glow-cyan";

        [Tooltip("The radius in metres at either end of the dial.")]
        public float SmallestRadius = 0.75f;

        public float LargestRadius = 3f;

        [Tooltip("VRChat's standard contact tags (Fire, Cold, Wet, Wind, ...) the zone gives off while it stands, so that whatever reacts to them reacts to standing in it. Each is a contact. A contact reaches 3 m at most, so a zone that sends any is held to 3 m.")]
        public List<string> Traits = new List<string>();

        /// <summary>The name of its thing on the stage.</summary>
        public string ThingName => "Effect " + Name;

        /// <summary>The radius for a dial's amount, 0 to 1: up to 3 m for a zone that sends traits, since its contact can reach no further.</summary>
        public float Radius(float amount)
        {
            var largest = Traits.Count > 0 ? Mathf.Min(LargestRadius, EffectZoneTool.ContactReach) : LargestRadius;
            var smallest = Mathf.Min(SmallestRadius, largest);
            return Mathf.Lerp(smallest, largest, Mathf.Clamp01(amount));
        }

        /// <summary>What is wrong with it, if anything, said for whoever filled it in.</summary>
        public IEnumerable<string> Problems()
        {
            if (string.IsNullOrWhiteSpace(Name)) yield return "An effect zone has no name.";
            if (Effect == null) yield return "\"" + Name + "\" has no effect prefab.";
            if (SmallestRadius <= 0f || LargestRadius < SmallestRadius)
                yield return "\"" + Name + "\" goes from " + SmallestRadius + " m to " + LargestRadius + " m; the smallest has to be above 0 and no more than the largest.";
            foreach (var trait in Traits.Where(trait => KeyModel.Number(trait) == 0))
                yield return "\"" + Name + "\" sends \"" + trait + "\", which is not one of VRChat's standard tags (" +
                             string.Join(", ", KeyModel.Traits.Select(known => known.Tag)) + ").";
            if (!Swatched(Swatch)) yield return "\"" + Name + "\" has its ring in \"" + Swatch + "\", which is not a swatch of the palette.";
        }

        private static bool Swatched(string swatch)
        {
            try
            {
                WirenookPalette.Uv(swatch);
                return true;
            }
            catch (KeyNotFoundException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Effect zones: effects of the kit's owner's own, set down in the world
    /// like zone markers. Each is aimed and set down on the stage, sized
    /// with a dial, and put on show or taken away from the menu.
    ///
    /// Two things are drawn for each, for two audiences:
    ///
    ///   the effect   the prefab, for everyone the zone is shown to: the
    ///                weather and not the diagram of it
    ///   the ring     the zone marker's ring, arches and (on PC) tint, in
    ///                a colour of the palette, for whoever set it down
    ///                alone, so that they can see where it reaches and
    ///                nobody else has a diagram laid over the scene
    ///
    /// A zone may also give off VRChat's standard contact tags while it
    /// stands, a sender as big as the zone, for anything that reacts to
    /// fire, cold, water or wind.
    ///
    /// Without writing code: <see cref="WirenookKitRecipe"/> builds a kit
    /// with any number of these from an asset filled in in the inspector.
    /// In code: add one of these to <see cref="GameMasterOptions.Tools"/>.
    ///
    /// Synced, for each zone: on show (the stage's bit). The size is the
    /// zone's value on the stage, which rides the bus.
    /// </summary>
    public sealed class EffectZoneTool : IStageTool
    {
        /// <summary>The furthest a contact reaches, in metres: VRChat's limit on a contact's radius.</summary>
        public const float ContactReach = 3f;

        /// <summary>The object under a zone's size bone that the prefab is put in.</summary>
        public const string EffectName = "Effect";

        public readonly List<EffectZone> Zones;

        /// <summary>What the kit's menu folder for them is called.</summary>
        public string MenuLabel = "Effects";

        public string MenuIcon = "zone";

        private readonly Dictionary<EffectZone, (Transform bone, Transform size, Transform ring, GameObject effect, GameObject contacts)> _built =
            new Dictionary<EffectZone, (Transform, Transform, Transform, GameObject, GameObject)>();

        public EffectZoneTool(IEnumerable<EffectZone> zones)
        {
            Zones = zones.ToList();
            var problems = Zones.SelectMany(zone => zone.Problems()).ToList();
            var names = Zones.GroupBy(zone => zone.Name).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
            if (names.Count > 0) problems.Add("Two effect zones are called " + string.Join(", ", names) + ".");
            if (problems.Count > 0) throw new ArgumentException(string.Join("\n", problems));
        }

        public void Things(StagePlan plan)
        {
            foreach (var zone in Zones) plan.Thing(zone.ThingName, value: 0.5f);
        }

        public void Build(GameMaster kit)
        {
            foreach (var zone in Zones)
            {
                var bone = kit.Stage.Hold(zone.ThingName, kit.Stage[zone.ThingName]);
                var size = GameMasterBuild.Bone(bone.gameObject, "Size", Vector3.zero);
                var ring = GameMasterBuild.Bone(size.gameObject, "Ring", Vector3.zero);
                ZoneTool.Marker(kit, ring, zone.Swatch);

                var effect = Effect(size, zone.Effect);
                GameObject contacts = null;
                var stale = size.Find("Contacts");
                if (zone.Traits.Count > 0)
                {
                    contacts = GameMasterBuild.Bone(size.gameObject, "Contacts", Vector3.zero).gameObject;
                    // On only while the zone stands for everyone (Layers).
                    contacts.SetActive(false);
                    foreach (var old in contacts.GetComponents<VRCContactSender>()) UnityEngine.Object.DestroyImmediate(old);
                    foreach (var trait in zone.Traits)
                    {
                        var sender = contacts.AddComponent<VRCContactSender>();
                        sender.shapeType = ContactBase.ShapeType.Sphere;
                        // A metre, as big as the size bone makes it.
                        sender.radius = 1f;
                        sender.localOnly = false;
                        sender.collisionTags = new List<string> { trait };
                    }
                }
                else if (stale != null)
                {
                    UnityEngine.Object.DestroyImmediate(stale.gameObject);
                }

                _built[zone] = (bone, size, ring, effect, contacts);
            }
        }

        /// <summary>The prefab, put under the size bone in place of whatever an earlier build put there, scaled with it.</summary>
        private static GameObject Effect(Transform size, GameObject prefab)
        {
            var holder = GameMasterBuild.Bone(size.gameObject, EffectName, Vector3.zero);
            foreach (var old in holder.Cast<Transform>().ToList())
            {
                if (PrefabUtility.GetCorrespondingObjectFromSource(old.gameObject) != prefab) UnityEngine.Object.DestroyImmediate(old.gameObject);
            }

            var instance = holder.Cast<Transform>().Select(child => child.gameObject).FirstOrDefault()
                           ?? (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            // A particle system keeps its own size unless told to take its parents'.
            foreach (var particles in instance.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = particles.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }

            // Off until the zone is shown, so nothing plays at the wearer's feet.
            holder.gameObject.SetActive(false);
            return holder.gameObject;
        }

        public void Layers(GameMaster kit)
        {
            var fx = kit.Fx;
            foreach (var zone in Zones)
            {
                var thing = kit.Stage[zone.ThingName];
                var (bone, size, ring, effect, contacts) = _built[zone];
                GameMasterBuild.Sized(fx, zone.ThingName + " Size", kit.Path(size), thing.Value, zone.Radius, 0.5f);
                RingLayer(fx, zone.ThingName, kit.Path(ring));

                var effectPath = kit.Path(effect.transform);
                kit.Stage.Show(fx, zone.ThingName, new[] { kit.Path(bone) }, thing.Shown, (clip, phase) =>
                    clip.Active(effectPath, phase != "off"));

                if (contacts == null) continue;
                var contactsPath = kit.Path(contacts.transform);
                AnimationClip Switched(bool on) => fx.Clip(zone.ThingName.ToLowerInvariant() + " contacts " + (on ? "on" : "off"),
                    clip => clip.Active(contactsPath, on));
                thing.Real.Layer(fx, zone.ThingName + " Contacts", Switched(true), Switched(false));
            }
        }

        /// <summary>
        /// Adds a layer that shows a zone's outline to the wearer alone: a
        /// bone carrying the ring (and whatever else says where the zone
        /// reaches) is at its size for them and at none for everyone else,
        /// who see the effect and not the diagram of it.
        /// </summary>
        public static void RingLayer(ControllerBuilder fx, string name, string ringPath)
        {
            AnimationClip Ring(bool shown) => fx.Clip(name.ToLowerInvariant() + " ring " + (shown ? "shown" : "hidden"), clip =>
                PopToggle.Scale(clip, ringPath, AnimationCurve.Constant(0f, 1f / 60f, shown ? 1f : 0f)));
            Audience.Wearer.Layer(fx, name + " Ring", Ring(true), Ring(false));
        }

        public void Menu(GameMaster kit)
        {
            if (Zones.Count == 0) return;
            var folder = kit.Folder(MenuLabel, MenuIcon);
            foreach (var zone in Zones)
            {
                var thing = kit.Stage[zone.ThingName];
                var own = FeaturePrefab.Child(folder, "Menu " + zone.ThingName);
                FeaturePrefab.MenuFolder(own, zone.Name, zone.Icon);
                if (zone.CustomIcon != null)
                {
                    var item = own.GetComponent<ModularAvatarMenuItem>();
                    item.Control.icon = zone.CustomIcon;
                }

                kit.Stage.MenuAim(FeaturePrefab.Child(own, "Menu Aim"), thing, "Aim");
                kit.Stage.MenuShown(FeaturePrefab.Child(own, "Menu Shown"), thing, "Shown");
                kit.Stage.MenuValue(FeaturePrefab.Child(own, "Menu Size"), thing, "Size", "size");
                // With the dial: an effect of someone's own may well have a front.
                kit.Stage.MenuSet(FeaturePrefab.Child(own, "Menu Set"));
            }

            // Zones taken off the list since the last build.
            var wanted = new HashSet<string>(Zones.Select(zone => "Menu " + zone.ThingName));
            foreach (var stale in folder.transform.Cast<Transform>().Where(child => !wanted.Contains(child.name)).ToList())
                UnityEngine.Object.DestroyImmediate(stale.gameObject);
        }
    }
}
