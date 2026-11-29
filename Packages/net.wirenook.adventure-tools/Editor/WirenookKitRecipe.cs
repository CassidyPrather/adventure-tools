using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wirenook.AdventureTools.Core;
using Wirenook.Assets.Editor;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>
    /// A game master's kit of one's own, without writing code: the whole
    /// kit, and effect zones of one's own beside it (<see cref="EffectZoneTool"/>).
    ///
    /// Make one with Assets > Create > Wirenook > Game Master Kit Recipe,
    /// list the effects, and press "Build kit" in its inspector. The kit is
    /// written beside the recipe as a prefab; put it on the avatar in place
    /// of the plain Wirenook Game Master. It keeps the plain kit's parameter
    /// names, so an avatar made from one that carries the plain kit takes
    /// it in its place (it says so: WirenookReplaces).
    /// </summary>
    [CreateAssetMenu(menuName = "Wirenook/Game Master Kit Recipe", fileName = "My Game Master Kit")]
    public sealed class WirenookKitRecipe : ScriptableObject
    {
        [Tooltip("Built for someone at a desk: things are aimed with the head and set down from the menu.")]
        public bool Desktop;

        [Tooltip("Effects of your own, each set down and sized like a zone marker. Only you see the ring round one; everyone it is shown to sees the effect.")]
        public List<EffectZone> EffectZones = new List<EffectZone>();

        /// <summary>Where the kit's prefab is written: beside the recipe, named after it.</summary>
        public string PrefabPath => Folder + "/" + name + ".prefab";

        /// <summary>Where what the kit is made of is written: a folder beside the recipe.</summary>
        public string GeneratedFolder => Folder + "/" + name + " (generated)";

        private string Folder => Path.GetDirectoryName(AssetDatabase.GetAssetPath(this))?.Replace('\\', '/');

        /// <summary>What would stop the kit being built, said for whoever filled the recipe in.</summary>
        public List<string> Problems()
        {
            var problems = EffectZones.SelectMany(zone => zone.Problems()).ToList();
            problems.AddRange(EffectZones.GroupBy(zone => zone.Name).Where(group => group.Count() > 1)
                .Select(group => "Two effect zones are called \"" + group.Key + "\"."));
            return problems;
        }

        public GameMasterOptions Options()
        {
            var tools = GameMasterBuild.Kit();
            if (EffectZones.Count > 0) tools.Add(new EffectZoneTool(EffectZones));
            return new GameMasterOptions
            {
                Desktop = Desktop,
                Tools = tools,
                FeatureId = GameMasterBuild.FeatureId + "-" + Slug(name),
                FeatureLabel = GameMaster.Role + "'s kit: " + name,
                Replaces = new[] { GameMasterBuild.FeatureId },
                Carried = { (GameMasterBuild.RoleplayNoticePrefab, true) },
            };
        }

        /// <summary>Builds the kit into <see cref="PrefabPath"/>, making the prefab first if it is not there.</summary>
        public void Build()
        {
            var problems = Problems();
            if (problems.Count > 0) throw new System.InvalidOperationException(string.Join("\n", problems));
            AssetFolders.Ensure(GeneratedFolder);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
            {
                var empty = new GameObject(name);
                try
                {
                    PrefabUtility.SaveAsPrefabAsset(empty, PrefabPath);
                }
                finally
                {
                    DestroyImmediate(empty);
                }
            }

            Stage.Prepare();
            GameMasterBuild.Materials();
            GameMasterBuild.Build(PrefabPath, GeneratedFolder + "/fx.controller", GeneratedFolder + "/kit", Options());
            AssetDatabase.SaveAssets();
            Debug.Log("[adventure-tools] Built " + PrefabPath + " from " + AssetDatabase.GetAssetPath(this) + ".");
        }

        private static string Slug(string text) =>
            new string(text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
    }

    [CustomEditor(typeof(WirenookKitRecipe))]
    public sealed class WirenookKitRecipeEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var recipe = (WirenookKitRecipe)target;
            EditorGUILayout.HelpBox(
                "The whole game master's kit, with effects of your own beside it. Make each effect for a zone one metre in radius, " +
                "standing on the ground at its origin; the dial scales it. Only you see the ring round an effect zone; everyone it is " +
                "shown to sees the effect. Press Build, then put the prefab on your avatar in place of Wirenook Game Master.",
                MessageType.None);
            DrawDefaultInspector();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Standard contact tags", string.Join(", ", KeyModel.Traits.Select(trait => trait.Tag)), EditorStyles.wordWrappedMiniLabel);

            var problems = recipe.Problems();
            foreach (var problem in problems) EditorGUILayout.HelpBox(problem, MessageType.Warning);

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(problems.Count > 0))
            {
                if (GUILayout.Button("Build kit", GUILayout.Height(28))) recipe.Build();
            }

            var built = AssetDatabase.LoadAssetAtPath<GameObject>(recipe.PrefabPath);
            if (built != null) EditorGUILayout.ObjectField("Kit", built, typeof(GameObject), false);
        }
    }
}
