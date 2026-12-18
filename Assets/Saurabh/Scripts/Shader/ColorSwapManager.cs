using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// One place to change the colors of props, live, without touching the original textures.
// Group    = things that share the same color change (for example: Wall + DoorWall)
// Target   = one material and its texture
// Swap     = one color to find, and the color to put there
[ExecuteAlways] // also run in the Editor, so you see changes without pressing Play
public class ColorSwapManager : MonoBehaviour
{
    private const int MaxSwaps = 8; // must be the same number as MAX_SWAPS in ColorSwap.shader

    [Serializable] // lets Unity show this class in the Inspector
    public class Target
    {
        public Material material;
        [Tooltip("Filled in from the material if you leave it empty. Only read, never changed")]
        public Texture2D originalTexture;
    }

    [Serializable]
    public class Swap
    {
        [ColorUsage(false)] public Color pickColor = Color.white;
        [ColorUsage(false)] public Color newColor = Color.white;
        [Range(0f, 1f)] public float range = 0.1f;
        [Range(0f, 0.5f)] public float softness = 0.05f;
    }

    [Serializable]
    public class Group
    {
        public string name;
        [Tooltip("Tick to show the normal textures for this group")]
        public bool paused;
        public List<Target> targets = new();
        public List<Swap> swaps = new();
    }

    [Tooltip("Drag ColorSwap.shader here")]
    public Shader swapShader;
    public List<Group> groups = new();

    // The Toon name and the HDRP/Lit name for the Base Map
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int BaseColorMapId = Shader.PropertyToID("_BaseColorMap");

    // For each material: its recolored texture, kept in graphics memory
    private readonly Dictionary<Material, RenderTexture> results = new();
    // Remembers which objects we changed, so we can undo it later
    private readonly List<(Renderer rend, int slot)> changedRenderers = new();

    private Material swapMaterial; // a temporary material that runs ColorSwap.shader
    private bool needsRefresh;

    // ---------- WHEN TO UPDATE ----------

    private void OnEnable() => needsRefresh = true;

    // Runs whenever you change a value in the Inspector
    private void OnValidate()
    {
        FillEmptyTextures();
        needsRefresh = true;
#if UNITY_EDITOR
        // Ask the Editor to run Update soon, because it doesn't run all the time outside Play mode
        UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
#endif
    }

    private void Update()
    {
        if (!needsRefresh) return; // nothing changed, so this costs almost nothing
        needsRefresh = false;
        Refresh();
    }

    private void OnDisable() => ClearAll();

    // Saves you a step: takes the texture from the material if the field is empty
    private void FillEmptyTextures()
    {
        foreach (Group group in groups)
            foreach (Target target in group.targets)
                if (target.material != null && target.originalTexture == null && target.material.HasTexture(MainTexId))
                    target.originalTexture = target.material.GetTexture(MainTexId) as Texture2D;
    }

    // ---------- THE MAIN JOB ----------

    // Call this from other scripts after changing a color or spawning new props
    public void Refresh()
    {
        ClearAll(); // start clean every time
        if (swapShader == null) return;

        swapMaterial = new Material(swapShader) { hideFlags = HideFlags.HideAndDontSave };

        // Step 1: make a recolored texture for every target
        foreach (Group group in groups)
        {
            if (group.paused || group.swaps.Count == 0) continue;
            SendSwapsToShader(group);

            foreach (Target target in group.targets)
            {
                if (target.material == null || target.originalTexture == null) continue;
                if (results.ContainsKey(target.material))
                {
                    Debug.LogWarning($"[ColorSwap] {target.material.name} is listed twice. Only the first one is used.", this);
                    continue;
                }
                results[target.material] = MakeRecoloredCopy(target.originalTexture);
            }
        }

        // Step 2: show those textures on the objects
        ShowOnRenderers();
    }

    private void SendSwapsToShader(Group group)
    {
        // Shader arrays must always have the same length, so we fill all 8 places
        var picks = new Vector4[MaxSwaps];
        var news = new Vector4[MaxSwaps];
        var settings = new Vector4[MaxSwaps];

        int count = Mathf.Min(group.swaps.Count, MaxSwaps);
        for (int i = 0; i < count; i++)
        {
            Swap swap = group.swaps[i];
            picks[i] = swap.pickColor;
            news[i] = swap.newColor;
            settings[i] = new Vector4(swap.range, swap.softness, 0, 0);
        }

        swapMaterial.SetInteger("_SwapCount", count);
        swapMaterial.SetVectorArray("_PickColors", picks);
        swapMaterial.SetVectorArray("_NewColors", news);
        swapMaterial.SetVectorArray("_Settings", settings);
    }

    private RenderTexture MakeRecoloredCopy(Texture2D original)
    {
        var copy = new RenderTexture(original.width, original.height, 0,
                                     RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
        {
            hideFlags = HideFlags.HideAndDontSave,
            useMipMap = true,        // smaller versions for far away, to avoid flickering
            autoGenerateMips = true,
            wrapMode = original.wrapMode,
            filterMode = original.filterMode
        };

        // Copy original -> copy, running ColorSwap.shader on every pixel
        RenderTexture before = RenderTexture.active;
        Graphics.Blit(original, copy, swapMaterial);
        RenderTexture.active = before;
        return copy;
    }

    // Gives the new textures to the objects. The material files are not changed.
    private void ShowOnRenderers()
    {
        if (results.Count == 0) return;
        var block = new MaterialPropertyBlock(); // a "sticky note" of changes for one object

        foreach (Renderer rend in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Material[] materials = rend.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null || !results.TryGetValue(materials[i], out RenderTexture texture)) continue;

                rend.GetPropertyBlock(block, i);
                block.SetTexture(MainTexId, texture);
                block.SetTexture(BaseColorMapId, texture);
                rend.SetPropertyBlock(block, i);
                changedRenderers.Add((rend, i));
            }
        }
    }

    // ---------- CLEANING UP ----------

    private void ClearAll()
    {
        // Remove the sticky notes, so objects show their normal texture again
        foreach (var (rend, slot) in changedRenderers)
            if (rend != null) rend.SetPropertyBlock(null, slot);
        changedRenderers.Clear();

        // Free the graphics memory
        foreach (RenderTexture texture in results.Values)
        {
            if (texture == null) continue;
            texture.Release();
            DestroySafely(texture);
        }
        results.Clear();

        DestroySafely(swapMaterial);
        swapMaterial = null;
    }

    private static void DestroySafely(UnityEngine.Object thing)
    {
        if (thing == null) return;
        if (Application.isPlaying) Destroy(thing);
        else DestroyImmediate(thing); // Destroy doesn't work outside Play mode
    }

#if UNITY_EDITOR
    // ---------- MAKING IT PERMANENT (Editor only) ----------

    // Right-click the component's title to find this.
    // Saves a new PNG for every group that is not paused, puts it in the material, then pauses the group.
    [ContextMenu("Save colors into materials")]
    private void SaveColorsIntoMaterials()
    {
        Refresh();
        if (results.Count == 0)
        {
            Debug.LogWarning("[ColorSwap] Nothing to save. Check the shader, targets and swaps.", this);
            return;
        }

        UnityEditor.Undo.RecordObject(this, "Save colors into materials");

        foreach (Group group in groups)
        {
            if (group.paused) continue;
            bool savedSomething = false;

            foreach (Target target in group.targets)
            {
                if (target.material == null || target.originalTexture == null) continue;
                if (!results.TryGetValue(target.material, out RenderTexture texture)) continue;

                Texture2D saved = SavePng(texture, target, group.name);
                if (saved == null) continue;

                UnityEditor.Undo.RecordObject(target.material, "Save colors into materials");
                if (target.material.HasTexture(MainTexId)) target.material.SetTexture(MainTexId, saved);
                if (target.material.HasTexture(BaseColorMapId)) target.material.SetTexture(BaseColorMapId, saved);
                UnityEditor.EditorUtility.SetDirty(target.material);
                savedSomething = true;
            }

            if (savedSomething) group.paused = true; // the material now has the color itself
        }

        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.AssetDatabase.SaveAssets();
        Refresh();
    }

    private static Texture2D SavePng(RenderTexture texture, Target target, string groupName)
    {
        // Read the picture back from graphics memory
        var picture = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
        RenderTexture before = RenderTexture.active;
        RenderTexture.active = texture;
        picture.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        picture.Apply();
        RenderTexture.active = before;

        // Save it next to the original, with a name that isn't used yet
        string folder = Path.GetDirectoryName(UnityEditor.AssetDatabase.GetAssetPath(target.originalTexture));
        string fileName = $"{target.material.name}_{groupName}.png";
        foreach (char bad in Path.GetInvalidFileNameChars()) fileName = fileName.Replace(bad, '_');
        string path = UnityEditor.AssetDatabase.GenerateUniqueAssetPath($"{folder}/{fileName}".Replace('\\', '/'));

        File.WriteAllBytes(path, picture.EncodeToPNG());
        DestroyImmediate(picture);
        UnityEditor.AssetDatabase.ImportAsset(path);
        Debug.Log($"[ColorSwap] Saved {path}");
        return UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
#endif
}
