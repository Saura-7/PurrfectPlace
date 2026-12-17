#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Toon preset tools.
//  - Assets > Create > Toon > <Preset>          : creates a new preset material in the selected folder
//  - Assets > Toon > Convert Selected Materials : converts selected material assets to a toon preset (keeps texture + tint)
//  - Assets > Toon > Apply Preset To Selected   : re-applies a preset's look to selected toon materials
//  - GameObject > Toon > Convert Materials On Selected Objects
public static class ToonPresetTools
{
    enum Preset { Default, SoftPastel, HardCartoon, Foliage, Stone }

    // ---------- shader lookup (auto-detects URP vs Built-in) ----------
    static Shader GetToonShader()
    {
        bool urp = GraphicsSettings.currentRenderPipeline != null;
        Shader s = Shader.Find(urp ? "Toon/ToonStyle_URP" : "Toon/ToonStyle_BuiltIn");
        if (s == null)
            Debug.LogError("Toon shader not found. Make sure ToonStyle_URP.shader / ToonStyle_BuiltIn.shader are in your project.");
        return s;
    }

    static bool IsUrp() { return GraphicsSettings.currentRenderPipeline != null; }
    static string TexProp(Material m) { return m.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex"; }
    static string ColProp(Material m) { return m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color"; }

    // ---------- preset values ----------
    static void ApplyPreset(Material m, Preset p)
    {
        // common defaults (the cat look)
        m.SetFloat("_Saturation", 1.25f); m.SetFloat("_Value", 1.08f);
        m.SetColor("_Band0", new Color(0.810f, 0.748f, 0.896f));
        m.SetColor("_Band1", new Color(0.955f, 0.936f, 0.978f));
        m.SetColor("_Band2", Color.white);
        m.SetFloat("_Threshold1", 0.105f); m.SetFloat("_Threshold2", 0.587f);
        m.SetFloat("_LightStrength", 3f); m.SetFloat("_Albedo", 0.8f); m.SetFloat("_Ambient", 0f);
        m.SetColor("_RimColor", new Color(1f, 0.767f, 0.854f));
        m.SetFloat("_RimBlend", 0.35f); m.SetFloat("_RimThreshold", 0.62f); m.SetFloat("_RimStrength", 0.5f);
        m.SetFloat("_OutlineOn", 1f); m.SetColor("_OutlineColor", Color.black); m.SetFloat("_OutlineWidth", 0.0044f);
        m.SetFloat("_Cull", (float)CullMode.Back);

        switch (p)
        {
            case Preset.SoftPastel:
                m.SetFloat("_Saturation", 1.1f); m.SetFloat("_Value", 1.12f);
                m.SetColor("_Band0", new Color(0.88f, 0.84f, 0.94f));
                m.SetColor("_Band1", new Color(0.97f, 0.95f, 0.99f));
                m.SetFloat("_Ambient", 0.15f);
                m.SetFloat("_RimStrength", 0.3f);
                m.SetColor("_OutlineColor", new Color(0.25f, 0.2f, 0.3f));
                m.SetFloat("_OutlineWidth", 0.003f);
                break;

            case Preset.HardCartoon:
                m.SetFloat("_Saturation", 1.4f); m.SetFloat("_Value", 1.05f);
                m.SetColor("_Band0", new Color(0.55f, 0.50f, 0.75f));
                m.SetColor("_Band1", new Color(0.85f, 0.82f, 0.93f));
                m.SetFloat("_RimStrength", 0.6f);
                m.SetFloat("_OutlineWidth", 0.008f);
                break;

            case Preset.Foliage:
                m.SetFloat("_Saturation", 1.3f); m.SetFloat("_Value", 1.05f);
                m.SetColor("_Band0", new Color(0.62f, 0.78f, 0.66f));
                m.SetColor("_Band1", new Color(0.88f, 0.96f, 0.88f));
                m.SetColor("_RimColor", new Color(1f, 0.95f, 0.7f));
                m.SetFloat("_RimStrength", 0.25f);
                m.SetFloat("_OutlineOn", 0f);                 // outlines look noisy on leaves
                m.SetFloat("_Cull", (float)CullMode.Off);      // two-sided
                break;

            case Preset.Stone:
                m.SetFloat("_Saturation", 0.95f); m.SetFloat("_Value", 1.0f);
                m.SetColor("_Band0", new Color(0.66f, 0.66f, 0.78f));
                m.SetColor("_Band1", new Color(0.90f, 0.90f, 0.95f));
                m.SetFloat("_RimStrength", 0.15f);
                m.SetFloat("_OutlineWidth", 0.005f);
                break;
        }
    }

    // ---------- create preset materials ----------
    static void CreatePreset(Preset p, string name)
    {
        Shader s = GetToonShader();
        if (s == null) return;

        string folder = "Assets";
        if (Selection.activeObject != null)
        {
            string sel = AssetDatabase.GetAssetPath(Selection.activeObject);
            if (!string.IsNullOrEmpty(sel))
                folder = AssetDatabase.IsValidFolder(sel) ? sel : System.IO.Path.GetDirectoryName(sel).Replace("\\", "/");
        }

        var mat = new Material(s);
        ApplyPreset(mat, p);
        string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".mat");
        AssetDatabase.CreateAsset(mat, path);
        AssetDatabase.SaveAssets();
        Selection.activeObject = mat;
        EditorGUIUtility.PingObject(mat);
    }

    [MenuItem("Assets/Create/Toon/Default Toon")]     static void CreateDefault()  { CreatePreset(Preset.Default, "Toon_Default"); }
    [MenuItem("Assets/Create/Toon/Soft Pastel")]      static void CreatePastel()   { CreatePreset(Preset.SoftPastel, "Toon_SoftPastel"); }
    [MenuItem("Assets/Create/Toon/Hard Cartoon")]     static void CreateHard()     { CreatePreset(Preset.HardCartoon, "Toon_HardCartoon"); }
    [MenuItem("Assets/Create/Toon/Foliage")]          static void CreateFoliage()  { CreatePreset(Preset.Foliage, "Toon_Foliage"); }
    [MenuItem("Assets/Create/Toon/Stone and Props")]  static void CreateStone()    { CreatePreset(Preset.Stone, "Toon_Stone"); }

    // ---------- convert existing materials ----------
    static void Convert(Material m, Preset p)
    {
        Shader s = GetToonShader();
        if (s == null || m == null || m.shader == s) { if (m != null && m.shader == s) ApplyPreset(m, p); return; }

        // remember what the old material had
        Texture tex = null; Color tint = Color.white;
        if (m.HasProperty("_BaseMap")) tex = m.GetTexture("_BaseMap");
        else if (m.HasProperty("_MainTex")) tex = m.GetTexture("_MainTex");
        if (m.HasProperty("_BaseColor")) tint = m.GetColor("_BaseColor");
        else if (m.HasProperty("_Color")) tint = m.GetColor("_Color");

        Undo.RecordObject(m, "Convert to Toon");
        m.shader = s;
        ApplyPreset(m, p);
        m.SetTexture(TexProp(m), tex);
        m.SetColor(ColProp(m), tint);
        EditorUtility.SetDirty(m);
    }

    static void ConvertSelectedAssets(Preset p)
    {
        var mats = Selection.GetFiltered<Material>(SelectionMode.Assets);
        if (mats.Length == 0) { Debug.LogWarning("Select one or more material assets first."); return; }
        foreach (var m in mats) Convert(m, p);
        AssetDatabase.SaveAssets();
        Debug.Log("Converted " + mats.Length + " material(s) to toon (" + p + ").");
    }

    [MenuItem("Assets/Toon/Convert Selected Materials/Default")]     static void CvDefault()  { ConvertSelectedAssets(Preset.Default); }
    [MenuItem("Assets/Toon/Convert Selected Materials/Soft Pastel")] static void CvPastel()   { ConvertSelectedAssets(Preset.SoftPastel); }
    [MenuItem("Assets/Toon/Convert Selected Materials/Hard Cartoon")]static void CvHard()     { ConvertSelectedAssets(Preset.HardCartoon); }
    [MenuItem("Assets/Toon/Convert Selected Materials/Foliage")]     static void CvFoliage()  { ConvertSelectedAssets(Preset.Foliage); }
    [MenuItem("Assets/Toon/Convert Selected Materials/Stone")]       static void CvStone()    { ConvertSelectedAssets(Preset.Stone); }

    // ---------- convert materials on scene objects / prefabs ----------
    static void ConvertSelectedObjects(Preset p)
    {
        var done = new HashSet<Material>();
        foreach (var go in Selection.gameObjects)
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && done.Add(m)) Convert(m, p);
        AssetDatabase.SaveAssets();
        Debug.Log("Converted " + done.Count + " material(s) to toon (" + p + "). Note: these are shared material assets.");
    }

    [MenuItem("GameObject/Toon/Convert Materials On Selected Objects/Default")]      static void GoDefault()  { ConvertSelectedObjects(Preset.Default); }
    [MenuItem("GameObject/Toon/Convert Materials On Selected Objects/Soft Pastel")]  static void GoPastel()   { ConvertSelectedObjects(Preset.SoftPastel); }
    [MenuItem("GameObject/Toon/Convert Materials On Selected Objects/Hard Cartoon")] static void GoHard()     { ConvertSelectedObjects(Preset.HardCartoon); }
    [MenuItem("GameObject/Toon/Convert Materials On Selected Objects/Foliage")]      static void GoFoliage()  { ConvertSelectedObjects(Preset.Foliage); }
    [MenuItem("GameObject/Toon/Convert Materials On Selected Objects/Stone")]        static void GoStone()    { ConvertSelectedObjects(Preset.Stone); }
}
#endif
