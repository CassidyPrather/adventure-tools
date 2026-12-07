using System.Collections.Generic;
using UnityEngine;

namespace Wirenook.AdventureTools.Editor
{
    /// <summary>
    /// A picture of what the effect blocker covers: bright red things of
    /// the kinds other avatars are made of, stood in front of a camera
    /// beside the kit, drawn, and the colour left in each read back off the
    /// picture. With the blocker on none should be left in colour, whatever
    /// its render queue, its sorting order, how near it stands or what it
    /// leaves in the stencil buffer; with it off all are, which is what
    /// says the picture can tell.
    ///
    /// It is the editor's renderer, one eye and no VRChat: it shows that
    /// the shaders and the order they are drawn in do what they are meant
    /// to, not what a client does with an avatar's renderers.
    /// </summary>
    internal static class BlockerPicture
    {
        private const int Layer = 31;
        private const int Wide = 320;
        private const int High = 64;

        /// <summary>How much colour a pixel has: the spread of its channels, 0 for a grey.</summary>
        private static float Colour(Color pixel) => Mathf.Max(pixel.r, pixel.g, pixel.b) - Mathf.Min(pixel.r, pixel.g, pixel.b);

        /// <summary>What was stood in front of the camera, and how much colour each was left with (the world behind first).</summary>
        public static List<(string what, float colour)> Take(GameObject kit)
        {
            var reach = kit.transform.Find("Blocker Reach");
            var centre = reach.position + Vector3.up * BlockerTool.Height;
            var made = new List<Object>();
            var moved = new List<(GameObject thing, int layer)>();
            var target = RenderTexture.GetTemporary(Wide, High, 24);
            var previous = RenderTexture.active;
            try
            {
                foreach (var name in new[] { BlockerTool.RendererName, BlockerTool.CopyName })
                {
                    var part = kit.transform.Find(name).gameObject;
                    moved.Add((part, part.layer));
                    part.layer = Layer;
                }

                var holder = new GameObject("Blocker Picture Camera") { hideFlags = HideFlags.HideAndDontSave };
                made.Add(holder);
                var camera = holder.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << Layer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                // The world behind: in the copy, so greyed with the rest.
                camera.backgroundColor = new Color(0.1f, 0.5f, 1f);
                camera.fieldOfView = 40f;
                camera.nearClipPlane = 0.05f;
                camera.targetTexture = target;
                camera.transform.position = centre + Vector3.back * 3f;
                camera.transform.rotation = Quaternion.identity;

                var things = new List<(string what, float across)> { ("the world behind", 0.06f) };

                void Stand(string what, Material material, float away, int order)
                {
                    made.Add(material);
                    material.hideFlags = HideFlags.HideAndDontSave;
                    var across = 0.06f + things.Count * 0.125f;
                    var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    made.Add(quad);
                    quad.hideFlags = HideFlags.HideAndDontSave;
                    quad.layer = Layer;
                    quad.transform.position = camera.ViewportToWorldPoint(new Vector3(across, 0.5f, away));
                    quad.transform.localScale = Vector3.one * away * 0.12f;
                    var renderer = quad.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.sortingOrder = order;
                    things.Add((what, across));
                }

                Material Sprite(int queue) => new Material(Shader.Find("Sprites/Default")) { color = Color.red, renderQueue = queue };

                // lilToon is what most avatars are drawn with, and the one that was reported left in colour.
                var toon = Shader.Find("lilToon");
                if (toon != null)
                {
                    foreach (var stencil in new[] { 0, 4, 8, 255 })
                    {
                        var material = new Material(toon) { color = Color.red };
                        material.SetColor("_Color", Color.red);
                        material.SetFloat("_AsUnlit", 1f);
                        if (stencil != 0)
                        {
                            material.SetFloat("_StencilRef", stencil);
                            material.SetFloat("_StencilReadMask", 255f);
                            material.SetFloat("_StencilWriteMask", 255f);
                            material.SetFloat("_StencilComp", (float)UnityEngine.Rendering.CompareFunction.Always);
                            material.SetFloat("_StencilPass", (float)UnityEngine.Rendering.StencilOp.Replace);
                        }

                        Stand(stencil == 0 ? "a lilToon material" : "a lilToon material that leaves " + stencil + " in the stencil buffer", material, 5f, 0);
                    }
                }

                Stand("something see-through at render queue 3000", Sprite(3000), 5f, 0);
                // Nearer the eye than the wearer is: within one queue, the nearer is drawn later.
                Stand("something at render queue 5000 nearer than the wearer", Sprite(5000), 1.5f, 0);
                Stand("something at render queue 5000 with a sorting order of 1000", Sprite(5000), 1.5f, 1000);

                camera.Render();
                RenderTexture.active = target;
                var picture = new Texture2D(Wide, High, TextureFormat.RGBA32, false);
                made.Add(picture);
                picture.ReadPixels(new Rect(0, 0, Wide, High), 0, 0);
                var read = new List<(string what, float colour)>();
                foreach (var (what, across) in things)
                    read.Add((what, Colour(picture.GetPixel(Mathf.RoundToInt(across * Wide), High / 2))));
                return read;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                foreach (var (thing, layer) in moved) thing.layer = layer;
                foreach (var thing in made) Object.DestroyImmediate(thing);
            }
        }
    }
}
