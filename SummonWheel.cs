using System.Collections.Generic;
using System.Linq;
using Alta.QuickAccessActions;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace BackpackLocks
{
    internal sealed class SummonBagAction : QuickAccessMenuAction
    {
        public override bool IsValid => BagSummonChannel.Get(PlayerController.Current)?.CanRequest == true;

        public override bool IsIgnored => BagSummonChannel.Get(PlayerController.Current)?.IsAvailable != true;

        public override bool IsActive => false;

        public override void Run(Controller controller) =>
            BagSummonChannel.Get(controller != null ? controller.PlayerController : PlayerController.Current)?.Request();
    }

    [HarmonyPatch]
    internal static class SummonWheel
    {
        private static readonly AccessTools.FieldRef<QuickAccessMenuController, QuickAccessMenuAction[]> Actions =
            AccessTools.FieldRefAccess<QuickAccessMenuController, QuickAccessMenuAction[]>("quickAccessMenus");
        private static readonly AccessTools.FieldRef<QuickAccessMenuAction, string> DisplayName =
            AccessTools.FieldRefAccess<QuickAccessMenuAction, string>("displayName");
        private static readonly AccessTools.FieldRef<QuickAccessMenuAction, GameObject> Prefab =
            AccessTools.FieldRefAccess<QuickAccessMenuAction, GameObject>("prefab");
        private static readonly AccessTools.FieldRef<QuickAccessMenuBubble, GameObject> ActivePrefab =
            AccessTools.FieldRefAccess<QuickAccessMenuBubble, GameObject>("activePrefab");
        private const string IconName = "BackpackLocks Summon Icon";
        private static SummonBagAction action;
        private static GameObject displayedIcon;

        [HarmonyPrefix, HarmonyPatch(typeof(QuickAccessMenuController), nameof(QuickAccessMenuController.InitializeControllerExtension))]
        private static void AddAction(QuickAccessMenuController __instance)
        {
            if (ApplicationManager.IsHeadless) return;
            QuickAccessMenuAction[] current = Actions(__instance);
            if (current == null || current.Any(entry => entry is SummonBagAction)) return;
            if (action == null)
            {
                action = ScriptableObject.CreateInstance<SummonBagAction>();
                action.name = "Summon Backpack";
                DisplayName(action) = action.name;
            }
            if (Prefab(action) == null)
            {
                Material material = FindIconMaterial(current);
                if (material != null) Prefab(action) = CreateIconTemplate(material);
            }
            Actions(__instance) = current.Concat(new[] { action }).ToArray();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(QuickAccessMenuBubble), nameof(QuickAccessMenuBubble.UpdateContent))]
        private static void BeforeReuse(QuickAccessMenuBubble __instance) => ClearIcon(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(QuickAccessMenuBubble), nameof(QuickAccessMenuBubble.Release))]
        private static void BeforeRelease(QuickAccessMenuBubble __instance) => ClearIcon(__instance);

        [HarmonyPostfix, HarmonyPatch(typeof(QuickAccessMenuBubble), nameof(QuickAccessMenuBubble.UpdateContent))]
        private static void KeepOneIcon(QuickAccessMenuBubble __instance, QuickAccessMenuAction content)
        {
            if (!(content is SummonBagAction)) return;
            GameObject icon = ActivePrefab(__instance);
            if (icon == null) return;
            if (displayedIcon != null && displayedIcon != icon) displayedIcon.SetActive(false);
            displayedIcon = icon;
            icon.layer = __instance.gameObject.layer;
            var renderer = icon.GetComponent<MeshRenderer>();
            SetTint(renderer, 0, new Color(0.10f, 0.79f, 0.89f));
            SetTint(renderer, 1, new Color(0.66f, 1f, 1f));
            if (icon.GetComponent<MeshFilter>().sharedMesh.subMeshCount == 3)
                SetTint(renderer, 2, new Color(0.79f, 0.98f, 1f));
        }

        private static void ClearIcon(QuickAccessMenuBubble bubble)
        {
            GameObject icon = ActivePrefab(bubble);
            if (icon == null || icon.name != IconName + "(Clone)") return;
            if (displayedIcon == icon) displayedIcon = null;
            icon.SetActive(false);
            ActivePrefab(bubble) = null;
            Object.Destroy(icon);
        }

        private static GameObject CreateIconTemplate(Material material)
        {
            var templates = new GameObject("BackpackLocks Wheel Templates");
            templates.SetActive(false);
            Object.DontDestroyOnLoad(templates);
            var icon = new GameObject(IconName);
            icon.transform.SetParent(templates.transform, false);
            Mesh mesh = QuestSummonIcon.Load() ?? BuildIcon();
            icon.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = icon.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = Enumerable.Repeat(material, mesh.subMeshCount).ToArray();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return icon;
        }

        private static Material FindIconMaterial(QuickAccessMenuAction[] actions)
        {
            // Use the same emissive material as the game's wheel icons. Its mesh
            // shader supports the wheel's stereo rendering path.
            foreach (QuickAccessMenuAction entry in actions)
            {
                if (entry == null || Prefab(entry) == null) continue;
                foreach (MeshRenderer renderer in Prefab(entry).GetComponentsInChildren<MeshRenderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                    if (material != null && material.name == "Quick Access Icons") return material;
            }

            var loaded = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(value => value.name == "Quick Access Icons");
            if (loaded != null) return loaded;
            Shader unlit = Shader.Find("Unlit/Color");
            return unlit != null ? new Material(unlit) : null;
        }

        private static void SetTint(MeshRenderer renderer, int submesh, Color color)
        {
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_Color", color);
            tint.SetColor("_EmissionColor", color * 0.82f);
            renderer.SetPropertyBlock(tint, submesh);
        }

        private static Mesh BuildIcon()
        {
            var points = new List<Vector3>();
            var baseTriangles = new List<int>();
            var detailTriangles = new List<int>();
            AddFace(points, baseTriangles, 0f,
                new Vector2(-52, -48), new Vector2(52, -48), new Vector2(63, -35), new Vector2(63, 27),
                new Vector2(47, 48), new Vector2(-47, 48), new Vector2(-63, 27), new Vector2(-63, -35));
            AddSquare(points, baseTriangles, -24, 45, -14, 62, 0f);
            AddSquare(points, baseTriangles, 14, 45, 24, 62, 0f);
            AddSquare(points, baseTriangles, -24, 56, 24, 65, 0f);
            AddSquare(points, detailTriangles, -39, -17, -29, 43, 0.001f);
            AddSquare(points, detailTriangles, 29, -17, 39, 43, 0.001f);
            AddSquare(points, detailTriangles, -25, -35, 25, -26, 0.001f);

            var mesh = new Mesh { name = "Summon Backpack silhouette", subMeshCount = 2 };
            mesh.SetVertices(points);
            mesh.SetTriangles(baseTriangles, 0);
            mesh.SetTriangles(detailTriangles, 1);
            mesh.RecalculateNormals();
            return mesh;
        }

        private static void AddSquare(List<Vector3> points, List<int> triangles, float left, float bottom,
            float right, float top, float depth) => AddFace(points, triangles, depth,
                new Vector2(left, bottom), new Vector2(right, bottom), new Vector2(right, top), new Vector2(left, top));

        private static void AddFace(List<Vector3> points, List<int> triangles, float depth, params Vector2[] outline)
        {
            int first = points.Count;
            foreach (Vector2 point in outline)
                points.Add(new Vector3(point.x * 0.00085f, (point.y - 8.5f) * 0.00085f, depth));
            // The wheel places +Z toward the viewer. Use its front-facing winding.
            for (int i = 1; i < outline.Length - 1; i++)
            {
                triangles.Add(first);
                triangles.Add(first + i);
                triangles.Add(first + i + 1);
            }
        }
    }
}
