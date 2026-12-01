using System.Collections.Generic;
using System.Linq;
using Il2CppAlta.QuickAccessActions;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace BackpackLocks;

[HarmonyPatch]
internal static class SummonWheel
{
	private const string IconName = "BackpackLocks Summon Icon";

	private static UnityProfilerSessionQuickAccessAction action;

	private static GameObject displayedIcon;

	internal static bool IsSummonAction(QuickAccessMenuAction candidate) => action != null && candidate == action;

	[HarmonyPrefix]
	[HarmonyPatch(typeof(QuickAccessMenuController), "InitializeControllerExtension")]
	private static void AddAction(QuickAccessMenuController __instance)
	{
		if (ApplicationManager.IsHeadless)
		{
			return;
		}
		QuickAccessMenuAction[] array = __instance.quickAccessMenus;
		if (array == null || array.Any(IsSummonAction))
		{
			return;
		}
		if (action == null)
		{
			action = ScriptableObject.CreateInstance(Il2CppType.Of<UnityProfilerSessionQuickAccessAction>()).Cast<UnityProfilerSessionQuickAccessAction>();
			action.name = "Summon Backpack";
			action.displayName = action.name;
		}
		if (action.prefab == null)
		{
			Material material = FindIconMaterial(array);
			if (material != null)
			{
				action.prefab = CreateIconTemplate(material);
			}
		}
		__instance.quickAccessMenus = array.Append(action).ToArray();
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(QuickAccessMenuBubble), "UpdateContent")]
	private static void BeforeReuse(QuickAccessMenuBubble __instance)
	{
		ClearIcon(__instance);
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(QuickAccessMenuBubble), "Release")]
	private static void BeforeRelease(QuickAccessMenuBubble __instance)
	{
		ClearIcon(__instance);
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(QuickAccessMenuBubble), "UpdateContent")]
	private static void KeepOneIcon(QuickAccessMenuBubble __instance, QuickAccessMenuAction content)
	{
		if (!IsSummonAction(content))
		{
			return;
		}
		GameObject gameObject = __instance.activePrefab;
		if (!(gameObject == null))
		{
			if (displayedIcon != null && displayedIcon != gameObject)
			{
				displayedIcon.SetActive(value: false);
			}
			displayedIcon = gameObject;
			gameObject.layer = __instance.gameObject.layer;
			MeshRenderer component = gameObject.GetComponent<MeshRenderer>();
			SetTint(component, 0, new Color(0.1f, 0.79f, 0.89f));
			SetTint(component, 1, new Color(0.66f, 1f, 1f));
			if (gameObject.GetComponent<MeshFilter>().sharedMesh.subMeshCount == 3)
			{
				SetTint(component, 2, new Color(0.79f, 0.98f, 1f));
			}
		}
	}

	private static void ClearIcon(QuickAccessMenuBubble bubble)
	{
		GameObject gameObject = bubble.activePrefab;
		if (!(gameObject == null) && !(gameObject.name != "BackpackLocks Summon Icon(Clone)"))
		{
			if (displayedIcon == gameObject)
			{
				displayedIcon = null;
			}
			gameObject.SetActive(value: false);
			bubble.activePrefab = null;
			Object.Destroy(gameObject);
		}
	}

	private static GameObject CreateIconTemplate(Material material)
	{
		GameObject gameObject = new GameObject("BackpackLocks Wheel Templates");
		gameObject.SetActive(value: false);
		Object.DontDestroyOnLoad(gameObject);
		GameObject gameObject2 = new GameObject("BackpackLocks Summon Icon");
		gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
		Mesh mesh = QuestSummonIcon.Load() ?? BuildIcon();
		gameObject2.AddComponent<MeshFilter>().sharedMesh = mesh;
		MeshRenderer meshRenderer = gameObject2.AddComponent<MeshRenderer>();
		meshRenderer.sharedMaterials = Enumerable.Repeat(material, mesh.subMeshCount).ToArray();
		meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
		meshRenderer.receiveShadows = false;
		return gameObject2;
	}

	private static Material FindIconMaterial(QuickAccessMenuAction[] actions)
	{
		foreach (QuickAccessMenuAction quickAccessMenuAction in actions)
		{
			if (quickAccessMenuAction == null || quickAccessMenuAction.prefab == null)
			{
				continue;
			}
			MeshRenderer[] componentsInChildren = quickAccessMenuAction.prefab.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
			for (int j = 0; j < componentsInChildren.Length; j++)
			{
				Material[] sharedMaterials = componentsInChildren[j].sharedMaterials;
				foreach (Material material in sharedMaterials)
				{
					if (material != null && material.name == "Quick Access Icons")
					{
						return material;
					}
				}
			}
		}
		Material material2 = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault((Material value) => value.name == "Quick Access Icons");
		if (material2 != null)
		{
			return material2;
		}
		Shader shader = Shader.Find("Unlit/Color");
		if (!(shader != null))
		{
			return null;
		}
		return new Material(shader);
	}

	private static void SetTint(MeshRenderer renderer, int submesh, Color color)
	{
		MaterialPropertyBlock materialPropertyBlock = new MaterialPropertyBlock();
		materialPropertyBlock.SetColor("_Color", color);
		materialPropertyBlock.SetColor("_EmissionColor", color * 0.82f);
		renderer.SetPropertyBlock(materialPropertyBlock, submesh);
	}

	private static Mesh BuildIcon()
	{
		List<Vector3> list = new List<Vector3>();
		List<int> triangles = new List<int>();
		List<int> triangles2 = new List<int>();
		AddFace(list, triangles, 0f, new Vector2(-52f, -48f), new Vector2(52f, -48f), new Vector2(63f, -35f), new Vector2(63f, 27f), new Vector2(47f, 48f), new Vector2(-47f, 48f), new Vector2(-63f, 27f), new Vector2(-63f, -35f));
		AddSquare(list, triangles, -24f, 45f, -14f, 62f, 0f);
		AddSquare(list, triangles, 14f, 45f, 24f, 62f, 0f);
		AddSquare(list, triangles, -24f, 56f, 24f, 65f, 0f);
		AddSquare(list, triangles2, -39f, -17f, -29f, 43f, 0.001f);
		AddSquare(list, triangles2, 29f, -17f, 39f, 43f, 0.001f);
		AddSquare(list, triangles2, -25f, -35f, 25f, -26f, 0.001f);
		Mesh mesh = new Mesh();
		mesh.name = "Summon Backpack silhouette";
		mesh.subMeshCount = 2;
		mesh.vertices = list.ToArray();
		mesh.SetTriangles(triangles.ToArray(), 0);
		mesh.SetTriangles(triangles2.ToArray(), 1);
		mesh.RecalculateNormals();
		return mesh;
	}

	private static void AddSquare(List<Vector3> points, List<int> triangles, float left, float bottom, float right, float top, float depth)
	{
		AddFace(points, triangles, depth, new Vector2(left, bottom), new Vector2(right, bottom), new Vector2(right, top), new Vector2(left, top));
	}

	private static void AddFace(List<Vector3> points, List<int> triangles, float depth, params Vector2[] outline)
	{
		int count = points.Count;
		for (int i = 0; i < outline.Length; i++)
		{
			Vector2 vector = outline[i];
			points.Add(new Vector3(vector.x * 0.00085f, (vector.y - 8.5f) * 0.00085f, depth));
		}
		for (int j = 1; j < outline.Length - 1; j++)
		{
			triangles.Add(count);
			triangles.Add(count + j);
			triangles.Add(count + j + 1);
		}
	}
}
