#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Reflection;

/// <summary>
/// Creates and assigns the project's URP assets after the package has been resolved.
/// Safe to run again from the WAR ZONE menu if the project settings are changed later.
/// </summary>
[InitializeOnLoad]
public static class WarZoneUrpSetup
{
    const string SettingsFolder = "Assets/Resources";
    const string RenderingFolder = SettingsFolder + "/WarZone_URP";
    const string RendererPath = RenderingFolder + "/WarZone_UniversalRenderer.asset";
    const string PipelinePath = RenderingFolder + "/WarZone_UniversalRenderPipeline.asset";

    static WarZoneUrpSetup()
    {
        EditorApplication.delayCall += ConfigureIfNeeded;
    }

    [MenuItem("WAR ZONE/Configure URP")]
    static void ConfigureFromMenu()
    {
        Configure(true);
    }

    static void ConfigureIfNeeded()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                EditorApplication.delayCall += ConfigureIfNeeded;
            return;
        }

        Configure(false);
    }

    /// Synchronous entry point for CI / batch builds (delayCall is not reliable in batch mode).
    public static void ConfigureForBuild()
    {
        Configure(true);
        EnsureAlwaysIncludedShaders();
        AssetDatabase.SaveAssets();
    }

    // Runtime code creates materials with Shader.Find(). Shaders that no asset references are
    // stripped from player builds, which would turn everything pink / unlit on a device.
    static readonly string[] RuntimeShaders =
    {
        "Universal Render Pipeline/Lit",
        "Universal Render Pipeline/Unlit",
        "Universal Render Pipeline/Particles/Unlit",
        "Sprites/Default",
        "UI/Default",
        "Unlit/Color",
        "Unlit/Texture",
        "WarZone/Lit",
        "WarZone/Weapon",
        "WarZone/ForestFoliage",
        "WarZone/IslandSkyline",
        "WarZone/IslandWater",
        "WarZone/IslandGround",
        "WarZone/SurfaceMarks",
    };

    // Reliable way to force shaders into the player: materials stored under Resources/ are always
    // packed with their shaders, no matter how GraphicsSettings.asset is (or isn't) stored.
    static void EnsureShaderReferenceMaterials()
    {
        const string dir = "Assets/Resources/WarZone_ShaderRefs";
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/Resources", "WarZone_ShaderRefs");
        foreach (var name in RuntimeShaders)
        {
            var shader = Shader.Find(name);
            if (shader == null) { Debug.LogWarning("WAR ZONE: shader not found: " + name); continue; }
            string path = dir + "/" + name.Replace("/", "_").Replace(" ", "") + ".mat";
            var reference = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool create = !reference;
            if (create) reference = new Material(shader);
            // Both are spawned after scene load. Keep the instanced player variants reachable.
            if ((name == "WarZone/ForestFoliage" || name == "WarZone/IslandSkyline") && !reference.enableInstancing)
            {
                reference.enableInstancing = true;
                if (!create) EditorUtility.SetDirty(reference);
            }
            if (create) AssetDatabase.CreateAsset(reference, path);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("WAR ZONE: shader reference materials ready.");
    }

    public static void EnsureAlwaysIncludedShaders()
    {
        EnsureShaderReferenceMaterials();
        var settings = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("ProjectSettings/GraphicsSettings.asset");
        if (settings == null) return;
        var so = new SerializedObject(settings);
        var list = so.FindProperty("m_AlwaysIncludedShaders");
        if (list == null) return;
        bool changed = false;
        foreach (var name in RuntimeShaders)
        {
            var shader = Shader.Find(name);
            if (shader == null) continue;
            bool found = false;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) { found = true; break; }
            if (found) continue;
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
            changed = true;
        }
        if (changed) { so.ApplyModifiedProperties(); AssetDatabase.SaveAssets(); }
    }

    static void Configure(bool reportWhenUnchanged)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        EnsureFolders();
        WarZone.EditorTools.WarZonePbrTextureImporter.PrepareSurfaces(RenderingFolder);
        IslandGridBake.Prepare(RenderingFolder);

        var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        bool createdRenderer = rendererData == null;
        if (createdRenderer)
        {
            rendererData = CreateRendererAsset();
        }

        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
        bool createdPipeline = pipeline == null;
        if (createdPipeline)
        {
            pipeline = UniversalRenderPipelineAsset.Create(rendererData);
            pipeline.name = "WarZone_UniversalRenderPipeline";
            AssetDatabase.CreateAsset(pipeline, PipelinePath);
        }

        // The URP 14 default disables soft shadows and strips their player variants.
        var settings = new SerializedObject(pipeline);
        var soft = settings.FindProperty("m_SoftShadowsSupported");
        if (soft != null && !soft.boolValue)
        {
            soft.boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
        bool changed = createdRenderer || createdPipeline;
        if (GraphicsSettings.defaultRenderPipeline != pipeline)
        {
            GraphicsSettings.defaultRenderPipeline = pipeline;
            changed = true;
        }

        int activeQuality = QualitySettings.GetQualityLevel();
        string[] qualityNames = QualitySettings.names;
        for (int i = 0; i < qualityNames.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            if (QualitySettings.renderPipeline != pipeline)
            {
                QualitySettings.renderPipeline = pipeline;
                changed = true;
            }
        }
        if (qualityNames.Length > 0)
            QualitySettings.SetQualityLevel(Mathf.Clamp(activeQuality, 0, qualityNames.Length - 1), false);

        // Shore water draws just before transparents and samples opaque depth.
        if (rendererData.copyDepthMode != CopyDepthMode.AfterOpaques)
            rendererData.copyDepthMode = CopyDepthMode.AfterOpaques;
        EditorUtility.SetDirty(rendererData);
        EditorUtility.SetDirty(pipeline);
        AssetDatabase.SaveAssets();

        if (changed || reportWhenUnchanged)
            Debug.Log("WAR ZONE: URP is assigned as the default and quality-level render pipeline.");
    }

    static void EnsureFolders()
    {
        if (!AssetDatabase.IsValidFolder(SettingsFolder))
            AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(RenderingFolder))
            AssetDatabase.CreateFolder(SettingsFolder, "WarZone_URP");
    }

    static UniversalRendererData CreateRendererAsset()
    {
        // Use URP's own editor factory so package shader and post-processing
        // resources are initialized exactly as they are for a manually created asset.
        var factory = typeof(UniversalRenderPipelineAsset).GetMethod(
            "CreateRendererAsset", BindingFlags.Static | BindingFlags.NonPublic);
        if (factory == null)
            return CreateRendererAssetFallback();

        var parameters = factory.GetParameters();
        var rendererKind = System.Enum.Parse(parameters[1].ParameterType, "UniversalRenderer");
        object result;
        try { result = factory.Invoke(null, new object[] { RendererPath, rendererKind, false, "Renderer" }); }
        catch (System.Exception) { return CreateRendererAssetFallback(); }
        var rendererData = result as UniversalRendererData;
        if (rendererData == null)
            throw new System.InvalidOperationException("URP did not create a Universal Renderer asset.");

        rendererData.name = "WarZone_UniversalRenderer";
        return rendererData;
    }

    static UniversalRendererData CreateRendererAssetFallback()
    {
        var data = ScriptableObject.CreateInstance<UniversalRendererData>();
        AssetDatabase.CreateAsset(data, RendererPath);
        data.name = "WarZone_UniversalRenderer";
        return data;
    }
}
#endif
