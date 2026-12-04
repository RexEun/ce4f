using System.IO;
using UnityEditor;
using UnityEngine;

namespace GahyeonCon.Editor
{
    /// <summary>
    /// Generates realistic tile, wall, ceiling, wood door, and brushed metal textures as PNG assets.
    /// </summary>
    public static class ProceduralTextureGenerator
    {
        private const string TexturesDir = "Assets/Textures";

        public static Texture2D GetOrCreateFloorTileTexture()
        {
            string path = $"{TexturesDir}/FloorTile.png";
            if (File.Exists(path)) return AssetDatabase.LoadAssetAtPath<Texture2D>(path);

            int size = 512;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            System.Random rng = new System.Random(101);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isGrout = (x % 128 < 4) || (y % 128 < 4);
                    if (isGrout)
                    {
                        tex.SetPixel(x, y, new Color(0.55f, 0.56f, 0.58f));
                    }
                    else
                    {
                        float noise = ((float)rng.NextDouble() - 0.5f) * 0.06f;
                        float speckle = rng.NextDouble() > 0.96 ? -0.08f : 0f;
                        float v = Mathf.Clamp01(0.84f + noise + speckle);
                        tex.SetPixel(x, y, new Color(v, v * 0.99f, v * 0.97f));
                    }
                }
            }
            return SaveTexture(tex, path);
        }

        public static Texture2D GetOrCreateWallTexture()
        {
            string path = $"{TexturesDir}/WallPlaster.png";
            if (File.Exists(path)) return AssetDatabase.LoadAssetAtPath<Texture2D>(path);

            int size = 512;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            System.Random rng = new System.Random(202);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float grain = ((float)rng.NextDouble() - 0.5f) * 0.03f;
                    // Baseboard at bottom 10%
                    if (y < 42)
                    {
                        float b = 0.24f + grain;
                        tex.SetPixel(x, y, new Color(b, b * 0.98f, b * 0.96f));
                    }
                    else if (y < 46)
                    {
                        tex.SetPixel(x, y, new Color(0.45f, 0.44f, 0.42f));
                    }
                    else
                    {
                        float v = 0.93f + grain;
                        tex.SetPixel(x, y, new Color(v, v * 0.98f, v * 0.94f));
                    }
                }
            }
            return SaveTexture(tex, path);
        }

        public static Texture2D GetOrCreateCeilingGridTexture()
        {
            string path = $"{TexturesDir}/CeilingGrid.png";
            if (File.Exists(path)) return AssetDatabase.LoadAssetAtPath<Texture2D>(path);

            int size = 512;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            System.Random rng = new System.Random(303);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isSeam = (x % 128 < 5) || (y % 128 < 5);
                    if (isSeam)
                    {
                        tex.SetPixel(x, y, new Color(0.68f, 0.69f, 0.71f));
                    }
                    else
                    {
                        float dot = rng.NextDouble() > 0.92 ? -0.07f : 0f;
                        float v = 0.92f + dot;
                        tex.SetPixel(x, y, new Color(v, v, v * 1.01f));
                    }
                }
            }
            return SaveTexture(tex, path);
        }

        public static Texture2D GetOrCreateWoodDoorTexture()
        {
            string path = $"{TexturesDir}/WoodDoor.png";
            if (File.Exists(path)) return AssetDatabase.LoadAssetAtPath<Texture2D>(path);

            int size = 512;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            System.Random rng = new System.Random(404);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float wave = Mathf.Sin(x * 0.14f + Mathf.Sin(y * 0.03f) * 2.5f) * 0.04f;
                    float fine = ((float)rng.NextDouble() - 0.5f) * 0.025f;

                    // Subtle recessed panel border
                    bool border = (x > 55 && x < 70 || x > 442 && x < 457) && (y > 55 && y < 457)
                               || (y > 55 && y < 70 || y > 442 && y < 457) && (x > 55 && x < 457);
                    float panelOffset = border ? -0.08f : 0f;

                    float r = Mathf.Clamp01(0.56f + wave + fine + panelOffset);
                    float g = Mathf.Clamp01(0.36f + wave * 0.7f + fine + panelOffset);
                    float b = Mathf.Clamp01(0.21f + wave * 0.4f + fine + panelOffset);
                    tex.SetPixel(x, y, new Color(r, g, b));
                }
            }
            return SaveTexture(tex, path);
        }

        public static Texture2D GetOrCreateBrushedMetalTexture()
        {
            string path = $"{TexturesDir}/BrushedMetal.png";
            if (File.Exists(path)) return AssetDatabase.LoadAssetAtPath<Texture2D>(path);

            int size = 512;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            System.Random rng = new System.Random(505);

            for (int y = 0; y < size; y++)
            {
                float rowStreak = ((float)rng.NextDouble() - 0.5f) * 0.06f;
                for (int x = 0; x < size; x++)
                {
                    float micro = ((float)rng.NextDouble() - 0.5f) * 0.015f;
                    float v = Mathf.Clamp01(0.68f + rowStreak + micro);
                    tex.SetPixel(x, y, new Color(v * 0.96f, v * 0.98f, v));
                }
            }
            return SaveTexture(tex, path);
        }

        public static Texture2D GetOrCreateVignetteTexture()
        {
            string path = $"{TexturesDir}/SprintSealVignette.png";
            if (File.Exists(path)) return AssetDatabase.LoadAssetAtPath<Texture2D>(path);

            int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    float edge = Mathf.SmoothStep(0.55f, 1.18f, dist);
                    // Icy blue-purple slow/seal tint at edges, fully transparent center
                    tex.SetPixel(x, y, new Color(0.25f, 0.45f, 0.95f, edge * 0.78f));
                }
            }
            return SaveTexture(tex, path);
        }

        private static Texture2D SaveTexture(Texture2D tex, string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.anisoLevel = 4;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
