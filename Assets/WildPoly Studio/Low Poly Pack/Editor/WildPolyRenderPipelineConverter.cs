using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace WildPoly.AnimatedAnimals
{
    /// <summary>
    /// WildPoly Studio uses shared vertex-color materials (not Standard/Lit textures).
    /// This converter never remaps animals to URP/HDRP Lit (that would break vertex colors).
    /// It reassigns pack materials to the WildPoly Studio vertex-color / water shaders.
    /// </summary>
    [InitializeOnLoad]
    public class WildPolyRenderPipelineConverter : EditorWindow
    {
        private const string ROOT_FOLDER =
            "Assets/WildPoly Studio/Animated Animals – Low Poly Pack";

        private const string VERTEX_COLOR_SHADER = "WildPoly Studio/VertexColor";
        private const string VERTEX_COLOR_HDRP_SHADER = "WildPoly Studio/VertexColorHDRP";
        private const string WATER_SHADER = "WildPoly Studio/TransparentWater";

        private const string PREFS_URP_DONE = "WildPolyStudio_RenderPipeline_URP_Done";
        private const string PREFS_HDRP_DONE = "WildPolyStudio_RenderPipeline_HDRP_Done";

        static WildPolyRenderPipelineConverter()
        {
            EditorApplication.delayCall += CheckForAutomaticConversion;
        }

        [MenuItem("Tools/WildPoly Studio/Render Pipeline Converter")]
        public static void Open()
        {
            GetWindow<WildPolyRenderPipelineConverter>("WildPoly Studio Converter");
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(
                "WildPoly Studio - Render Pipeline Converter",
                EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            EditorGUILayout.HelpBox(
                "WildPoly Studio animals use VERTEX COLOR materials.\n\n" +
                "This tool does NOT convert to URP/HDRP Lit (that would destroy vertex colors).\n" +
                "It assigns the pack materials to WildPoly Studio shaders that preserve vertex colors.\n\n" +
                "Scope:\n" + ROOT_FOLDER,
                MessageType.Info);

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(
                "WildPoly Studio materials found:",
                CountMaterials().ToString());

            EditorGUILayout.Space(12);
            EditorGUILayout.LabelField("Assign pipeline shaders:", EditorStyles.boldLabel);

            if (GUILayout.Button(
                    "Assign Built-in / URP Vertex Color Shaders",
                    GUILayout.Height(35)))
            {
                ConvertAll("BuiltInOrURP");
            }

            if (GUILayout.Button(
                    "Assign HDRP Vertex Color Shaders",
                    GUILayout.Height(35)))
            {
                ConvertAll("HDRP");
            }

            EditorGUILayout.Space(12);

            RenderPipeline current = DetectCurrentPipeline();
            EditorGUILayout.LabelField("Current project pipeline:", current.ToString());
            EditorGUILayout.Space(4);

            switch (current)
            {
                case RenderPipeline.BuiltIn:
                    EditorGUILayout.HelpBox(
                        "Built-in detected. Vertex color materials use the Built-in pass of WildPoly Studio/VertexColor.",
                        MessageType.Info);
                    break;
                case RenderPipeline.URP:
                    EditorGUILayout.HelpBox(
                        "URP detected. Vertex color materials use the URP pass of WildPoly Studio/VertexColor (same material).",
                        MessageType.Info);
                    break;
                case RenderPipeline.HDRP:
                    EditorGUILayout.HelpBox(
                        "HDRP detected. Use Assign HDRP Vertex Color Shaders so materials keep vertex colors under HDRP.",
                        MessageType.Info);
                    break;
                default:
                    EditorGUILayout.HelpBox(
                        "Could not determine the current Render Pipeline.",
                        MessageType.Warning);
                    break;
            }
        }

        private enum RenderPipeline
        {
            BuiltIn,
            URP,
            HDRP,
            Unknown
        }

        private static RenderPipeline DetectCurrentPipeline()
        {
            RenderPipelineAsset asset = GraphicsSettings.currentRenderPipeline;
            if (asset == null)
                return RenderPipeline.BuiltIn;

            string typeName = asset.GetType().Name;
            if (typeName.Contains("UniversalRenderPipelineAsset"))
                return RenderPipeline.URP;
            if (typeName.Contains("HDRenderPipelineAsset"))
                return RenderPipeline.HDRP;
            return RenderPipeline.Unknown;
        }

        private static string[] GetPackMaterialGUIDs()
        {
            return AssetDatabase.FindAssets("t:Material", new[] { ROOT_FOLDER });
        }

        private static int CountMaterials()
        {
            return GetPackMaterialGUIDs().Length;
        }

        private static bool IsWaterMaterial(Material material, string path)
        {
            if (material == null)
                return false;

            string name = material.name ?? string.Empty;
            string p = path ?? string.Empty;
            return name.IndexOf("WATER", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   p.IndexOf("WATER", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   (material.shader != null &&
                    material.shader.name.IndexOf("TransparentWater", System.StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool MaterialsNeedFix(string mode)
        {
            string vertexTarget =
                mode == "HDRP" ? VERTEX_COLOR_HDRP_SHADER : VERTEX_COLOR_SHADER;

            foreach (string guid in GetPackMaterialGUIDs())
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null || material.shader == null)
                    return true;

                if (IsWaterMaterial(material, path))
                {
                    if (material.shader.name != WATER_SHADER)
                        return true;
                    continue;
                }

                if (material.shader.name != vertexTarget)
                    return true;
            }

            return false;
        }

        private static void CheckForAutomaticConversion()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;

            if (GetPackMaterialGUIDs().Length == 0)
                return;

            RenderPipeline pipeline = DetectCurrentPipeline();

            if (pipeline == RenderPipeline.URP || pipeline == RenderPipeline.BuiltIn)
            {
                if (!SessionState.GetBool(PREFS_URP_DONE, false) &&
                    MaterialsNeedFix("BuiltInOrURP"))
                {
                    int choice = EditorUtility.DisplayDialogComplex(
                        "WildPoly Studio - Material Setup",
                        "WildPoly Studio animals use VERTEX COLOR materials.\n\n" +
                        "Some pack materials are not assigned to WildPoly Studio/VertexColor " +
                        "(Built-in + URP dual shader).\n\n" +
                        "Fix materials now? Only files inside:\n" + ROOT_FOLDER,
                        "Fix Now",
                        "Later",
                        "Do Not Show Again");

                    if (choice == 0)
                    {
                        ConvertAll("BuiltInOrURP", silentConfirm: true);
                        SessionState.SetBool(PREFS_URP_DONE, true);
                    }
                    else if (choice == 2)
                    {
                        SessionState.SetBool(PREFS_URP_DONE, true);
                    }
                }
            }
            else if (pipeline == RenderPipeline.HDRP)
            {
                if (!SessionState.GetBool(PREFS_HDRP_DONE, false) &&
                    MaterialsNeedFix("HDRP"))
                {
                    int choice = EditorUtility.DisplayDialogComplex(
                        "WildPoly Studio - HDRP Detected",
                        "This project uses HDRP.\n\n" +
                        "WildPoly Studio animals use VERTEX COLOR. " +
                        "Materials should use WildPoly Studio/VertexColorHDRP " +
                        "(not HDRP/Lit).\n\n" +
                        "Assign HDRP vertex-color shaders now?\n" + ROOT_FOLDER,
                        "Assign Now",
                        "Later",
                        "Do Not Show Again");

                    if (choice == 0)
                    {
                        ConvertAll("HDRP", silentConfirm: true);
                        SessionState.SetBool(PREFS_HDRP_DONE, true);
                    }
                    else if (choice == 2)
                    {
                        SessionState.SetBool(PREFS_HDRP_DONE, true);
                    }
                }
            }
        }

        private static void ConvertAll(string mode, bool silentConfirm = false)
        {
            bool hdrp = mode == "HDRP";
            string vertexShaderName = hdrp ? VERTEX_COLOR_HDRP_SHADER : VERTEX_COLOR_SHADER;

            Shader vertexShader = Shader.Find(vertexShaderName);
            Shader waterShader = Shader.Find(WATER_SHADER);

            if (vertexShader == null)
            {
                EditorUtility.DisplayDialog(
                    "WildPoly Studio Converter",
                    "Could not find shader:\n\n" + vertexShaderName +
                    (hdrp
                        ? "\n\nInstall/enable HDRP and make sure WildPoly Studio/VertexColorHDRP imported."
                        : "\n\nMake sure WildPoly Studio/VertexColor is in the project."),
                    "OK");
                return;
            }

            if (waterShader == null)
            {
                EditorUtility.DisplayDialog(
                    "WildPoly Studio Converter",
                    "Could not find shader:\n\n" + WATER_SHADER,
                    "OK");
                return;
            }

            string[] guids = GetPackMaterialGUIDs();
            if (guids.Length == 0)
            {
                EditorUtility.DisplayDialog(
                    "WildPoly Studio Converter",
                    "No materials found inside:\n\n" + ROOT_FOLDER,
                    "OK");
                return;
            }

            if (!silentConfirm)
            {
                bool confirm = EditorUtility.DisplayDialog(
                    "WildPoly Studio Material Setup",
                    "This will reassign ONLY the " + guids.Length +
                    " materials inside:\n\n" + ROOT_FOLDER +
                    "\n\nMode: " + (hdrp ? "HDRP Vertex Color" : "Built-in / URP Vertex Color") +
                    "\n\nVertex colors are preserved. Materials are NOT converted to Lit/Standard.",
                    "Assign",
                    "Cancel");
                if (!confirm)
                    return;
            }

            int converted = 0;
            int skipped = 0;
            var errors = new List<string>();

            try
            {
                AssetDatabase.StartAssetEditing();

                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (EditorUtility.DisplayCancelableProgressBar(
                            "WildPoly Studio Converter",
                            path,
                            (float)i / guids.Length))
                    {
                        break;
                    }

                    Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (material == null)
                    {
                        skipped++;
                        continue;
                    }

                    try
                    {
                        // Preserve material properties while swapping shader.
                        var props = new Dictionary<string, object>();
                        CaptureCommonProps(material, props);

                        if (IsWaterMaterial(material, path))
                            material.shader = waterShader;
                        else
                            material.shader = vertexShader;

                        RestoreCommonProps(material, props);
                        EditorUtility.SetDirty(material);
                        converted++;
                    }
                    catch (System.Exception e)
                    {
                        errors.Add(path + "\n" + e.Message);
                        skipped++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                EditorUtility.ClearProgressBar();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            string message =
                "Assignment finished.\n\n" +
                "Mode: " + (hdrp ? "HDRP Vertex Color" : "Built-in / URP Vertex Color") + "\n" +
                "Updated: " + converted + "\n" +
                "Skipped/Errors: " + skipped;

            if (errors.Count > 0)
                message += "\n\nErrors:\n" + string.Join("\n\n", errors);

            EditorUtility.DisplayDialog("WildPoly Studio Converter", message, "OK");
        }

        private static void CaptureCommonProps(Material material, Dictionary<string, object> props)
        {
            TryCaptureColor(material, "_Color", props);
            TryCaptureColor(material, "_TopColor", props);
            TryCaptureColor(material, "_SideColor", props);
            TryCaptureFloat(material, "_UseVertexColor", props);
            TryCaptureFloat(material, "_Brightness", props);
            TryCaptureFloat(material, "_LightStrength", props);
            TryCaptureFloat(material, "_ShadowStrength", props);
            TryCaptureFloat(material, "_UseTerrainTint", props);
            TryCaptureFloat(material, "_TopBlend", props);
        }

        private static void RestoreCommonProps(Material material, Dictionary<string, object> props)
        {
            foreach (var kvp in props)
            {
                if (!material.HasProperty(kvp.Key))
                    continue;

                if (kvp.Value is Color c)
                    material.SetColor(kvp.Key, c);
                else if (kvp.Value is float f)
                    material.SetFloat(kvp.Key, f);
            }
        }

        private static void TryCaptureColor(Material material, string name, Dictionary<string, object> props)
        {
            if (material.HasProperty(name))
                props[name] = material.GetColor(name);
        }

        private static void TryCaptureFloat(Material material, string name, Dictionary<string, object> props)
        {
            if (material.HasProperty(name))
                props[name] = material.GetFloat(name);
        }
    }
}
