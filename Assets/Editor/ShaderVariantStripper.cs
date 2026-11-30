#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// URP/Lit has hundreds of thousands of variants when every shader is "always included".
/// This strips everything the game cannot use (lightmaps, SSAO, cookies, decals, deferred, debug...),
/// which cuts CI build time from hours to minutes without changing what is rendered.
/// </summary>
class ShaderVariantStripper : IPreprocessShaders
{
    public int callbackOrder => 0;

    static readonly string[] BadKeywords =
    {
        "LIGHTMAP_ON", "DIRLIGHTMAP_COMBINED", "DYNAMICLIGHTMAP_ON", "LIGHTMAP_SHADOW_MIXING",
        "SHADOWS_SHADOWMASK", "_MIXED_LIGHTING_SUBTRACTIVE", "_ADDITIONAL_LIGHTS_VERTEX",
        "_ADDITIONAL_LIGHT_SHADOWS", "_SCREEN_SPACE_OCCLUSION", "_REFLECTION_PROBE_BLENDING",
        "_REFLECTION_PROBE_BOX_PROJECTION", "_CLUSTERED_RENDERING", "_LIGHT_LAYERS", "_LIGHT_COOKIES",
        "DEBUG_DISPLAY", "_DBUFFER_MRT1", "_DBUFFER_MRT2", "_DBUFFER_MRT3", "_GBUFFER_NORMALS_OCT",
        "LOD_FADE_CROSSFADE", "_FORWARD_PLUS", "EVALUATE_SH_MIXED", "EVALUATE_SH_VERTEX",
        "_SCREEN_SPACE_IRRADIANCE", "USE_LEGACY_LIGHTMAPS", "_RENDER_PASS_ENABLED",
    };

    static readonly string[] BadPassNames = { "GBuffer", "Meta", "Universal2D", "DepthNormals", "MotionVectors", "SceneSelectionPass", "ScenePickingPass" };

    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        if (shader == null) return;
        string n = shader.name;
        if (!n.StartsWith("Universal Render Pipeline/") && !n.StartsWith("Hidden/Universal")) return;

        string pass = snippet.passName ?? "";
        foreach (var p in BadPassNames)
            if (pass == p) { data.Clear(); return; }

        var bad = new ShaderKeyword[BadKeywords.Length];
        for (int i = 0; i < BadKeywords.Length; i++)
            bad[i] = new ShaderKeyword(shader, BadKeywords[i]);

        for (int i = data.Count - 1; i >= 0; i--)
        {
            var ks = data[i].shaderKeywordSet;
            foreach (var k in bad)
                if (k.index >= 0 && ks.IsEnabled(k)) { data.RemoveAt(i); break; }
        }
    }
}
#endif
