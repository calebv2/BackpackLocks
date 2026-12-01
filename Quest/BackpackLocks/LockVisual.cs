using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppAlta.Inventory;
using Il2CppAlta.Networking;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace BackpackLocks;

internal sealed class LockVisual
{
	private const string Padlock = "network prefabs/environment/housing/Padlock Standard";

	private const float RimGap = 0.035f;

	private const float HeldRowLift = 0.0254f;

	private const float GripClearance = 0.12f;

	private const float OtherBagLift = 0.127f;

	private const int MiddleFinger = 2;

	private const int RingFinger = 3;

	private const float GrabReachSquared = 0.00062500004f;

	private static MeshFilter[] template;

	private static bool lookedUpTemplate;

	private static readonly HashSet<LockVisual> NearbyLocks = new HashSet<LockVisual>();

	private static readonly HashSet<Interactor> GrabbingLock = new HashSet<Interactor>();

	private readonly Pickup bag;

	private readonly BagLock state;

	private Transform display;

	private Transform geometry;

	private Transform heldLayout;

	private Vector3 heldRowEdge;

	private Quaternion heldRowRotation;

	private Transform lockBody;

	private Bounds bodyGrabBounds;

	private Bounds shackleGrabBounds;

	private Renderer[] renderers;

	private Transform shackle;

	private Quaternion closedRotation;

	private MaterialPropertyBlock tint;

	private bool? lastLocked;

	private float shackleAngle;

	private float animationStartAngle;

	private float animationStart;

	private Bounds closedLockBounds;

	private Bounds openLockBounds;

	private Controller feedbackHand;

	private bool expectedLock;

	private float feedbackDeadline;

	internal LockVisual(Pickup bag, BagLock state)
	{
		this.bag = bag;
		this.state = state;
		NearbyLocks.Add(this);
	}

	internal void Remove()
	{
		NearbyLocks.Remove(this);
	}

	internal void Update()
	{
		ConfirmToggle();
		PlayerController current = PlayerController.Current;
		if (current == null || current.Head == null || bag == null || !state.Ready || (bag.IsDocked && !BagLock.IsWornSatchel(bag, current)) || (current.Head.position - bag.transform.position).sqrMagnitude > 9f)
		{
			if (display != null)
			{
				display.gameObject.SetActive(value: false);
			}
		}
		else
		{
			if (display == null && !Build())
			{
				return;
			}
			if (heldLayout != null)
			{
				UpdateHeldLayoutPose();
			}
			display.gameObject.SetActive(value: true);
			if (lastLocked != state.Locked)
			{
				ref float reference = ref animationStartAngle;
				float num;
				if (lastLocked.HasValue)
				{
					num = shackleAngle;
				}
				else
				{
					num = (state.Locked ? 0f : 89f);
				}
				reference = num;
				animationStart = Time.unscaledTime;
				lastLocked = state.Locked;
				Color value = (state.Locked ? new Color(0.78f, 0.07f, 0.06f) : new Color(0.05f, 0.37f, 0.85f));
				tint.SetColor("_Color", value);
				tint.SetColor("_BaseColor", value);
				tint.SetFloat("_Metallic", 0.05f);
				tint.SetFloat("_Glossiness", 0.25f);
				Renderer[] array = renderers;
				for (int i = 0; i < array.Length; i++)
				{
					array[i].SetPropertyBlock(tint);
				}
			}
			float t = Mathf.Clamp01((Time.unscaledTime - animationStart) / 0.16f);
			float num2 = Mathf.SmoothStep(animationStartAngle, state.Locked ? 0f : 89f, t);
			if (num2 != shackleAngle)
			{
				shackleAngle = num2;
				shackle.localRotation = closedRotation * Quaternion.Euler(0f, 0f, num2);
			}
			if (HoldingBag(current) && CanToggle(current))
			{
				Keyboard current2 = Keyboard.current;
				if (current2 != null && current2.lKey.wasPressedThisFrame)
				{
					state.Request(!state.Locked, current);
				}
			}
		}
	}

	private bool HoldingBag(PlayerController player)
	{
		if (!(player.LeftController?.Interactor?.InteractingWith == bag))
		{
			return player.RightController?.Interactor?.InteractingWith == bag;
		}
		return true;
	}

	private bool CanToggle(PlayerController player)
	{
		int num = BagLock.Account(player.NetworkPlayer);
		if (bag != null && state.Ready && player.IsAlive && !player.IsDowned && !player.IsSpirit && num > 0)
		{
			bool num2;
			if (state.Owner != 0)
			{
				if (state.Owner != num)
				{
					goto IL_00a2;
				}
				if (!bag.IsInteractedWith)
				{
					goto IL_0086;
				}
				num2 = HoldingBag(player);
			}
			else
			{
				num2 = HoldingBag(player);
			}
			if (num2)
			{
				goto IL_0086;
			}
		}
		goto IL_00a2;
		IL_00a2:
		return false;
		IL_0086:
		if (bag.IsDocked)
		{
			return BagLock.IsWornSatchel(bag, player);
		}
		return true;
	}

	internal static bool TryGrab(Interactor hand)
	{
		if (!hand.IsLocal)
		{
			return false;
		}
		if (GrabbingLock.Contains(hand))
		{
			return true;
		}
		if (hand.IsInteracting || hand.IsToggleHolding)
		{
			return false;
		}
		Controller controller = hand.Controller;
		PlayerController playerController = controller?.PlayerController;
		if (playerController == null)
		{
			return false;
		}
		if (!TryGetHandContact(controller, out var palm, out var fingers))
		{
			return false;
		}
		Vector3 grasp = (palm + fingers) * 0.5f;
		LockVisual lockVisual = null;
		float num = 0.00062500004f;
		foreach (LockVisual nearbyLock in NearbyLocks)
		{
			if (!(nearbyLock.display == null) && nearbyLock.display.gameObject.activeInHierarchy && nearbyLock.CanToggle(playerController))
			{
				float a = GrabDistanceSquared(nearbyLock.lockBody, nearbyLock.bodyGrabBounds, palm, grasp, fingers);
				float b = GrabDistanceSquared(nearbyLock.shackle, nearbyLock.shackleGrabBounds, palm, grasp, fingers);
				float num2 = Mathf.Min(a, b);
				if (!(num2 > num))
				{
					lockVisual = nearbyLock;
					num = num2;
				}
			}
		}
		if (lockVisual == null)
		{
			return false;
		}
		GrabbingLock.RemoveWhere((Interactor previous) => previous == null);
		GrabbingLock.Add(hand);
		lockVisual.RequestGrabToggle(controller, playerController);
		return true;
	}

	private static float GrabDistanceSquared(Transform part, Bounds bounds, Vector3 palm, Vector3 grasp, Vector3 fingers)
	{
		return Mathf.Min(DistanceToPartSquared(part, bounds, palm), Mathf.Min(DistanceToPartSquared(part, bounds, grasp), DistanceToPartSquared(part, bounds, fingers)));
	}

	private static float DistanceToPartSquared(Transform part, Bounds bounds, Vector3 point)
	{
		Vector3 position = bounds.ClosestPoint(part.InverseTransformPoint(point));
		return (part.TransformPoint(position) - point).sqrMagnitude;
	}

	private static bool TryGetHandContact(Controller controller, out Vector3 palm, out Vector3 fingers)
	{
		Transform transform = controller.Hand?.MasterHand?.IKHandRoot;
		if (transform != null && transform.childCount > 3)
		{
			Transform child = transform.GetChild(2);
			Transform child2 = transform.GetChild(3);
			Vector3 vector = (child.position + child2.position) * 0.5f;
			palm = Vector3.Lerp(vector, transform.position, 0.25f);
			fingers = ((child.childCount > 0 && child2.childCount > 0) ? ((child.GetChild(0).position + child2.GetChild(0).position) * 0.5f) : vector);
			return true;
		}
		Transform gripPoint = controller.GripPoint;
		palm = ((gripPoint != null) ? gripPoint.position : Vector3.zero);
		fingers = palm;
		return gripPoint != null;
	}

	private void RequestGrabToggle(Controller hand, PlayerController player)
	{
		float unscaledTime = Time.unscaledTime;
		if (!(feedbackHand != null) || !(unscaledTime < feedbackDeadline))
		{
			expectedLock = !state.Locked;
			feedbackHand = hand;
			feedbackDeadline = unscaledTime + 1.5f;
			state.Request(expectedLock, player);
		}
	}

	private void ConfirmToggle()
	{
		if (feedbackHand == null)
		{
			return;
		}
		if (Time.unscaledTime >= feedbackDeadline)
		{
			feedbackHand = null;
		}
		else if (state.Locked == expectedLock)
		{
			feedbackHand.TriggerHaptic(expectedLock ? 0.55f : 0.38f, expectedLock ? 0.09f : 0.065f);
			if (display != null)
			{
				(expectedLock ? SoundEffect.KeyInLock : SoundEffect.Unlock).Resolve(null)?.PlayAtPosition(display.position);
			}
			feedbackHand = null;
		}
	}

	internal static void ReleaseGrab(Interactor hand)
	{
		GrabbingLock.Remove(hand);
	}

	internal static bool IsGrabbingLock(Interactor hand)
	{
		return GrabbingLock.Contains(hand);
	}

	internal static void ClearReleasedGrabs()
	{
		GrabbingLock.RemoveWhere((Interactor hand) =>
		{
			if (hand == null || !hand.IsLocal)
			{
				return true;
			}
			ControllerInput controllerInput = hand.Controller?.PlayerInput?.RawInput;
			return controllerInput == null || (!controllerInput.Grab && !controllerInput.HardGrab);
		});
	}

	internal static bool IsGrabPressed(Interactor hand)
	{
		Controller controller = hand.Controller;
		ControllerInput controllerInput = controller?.PlayerInput?.RawInput;
		if (controllerInput != null)
		{
			if (!controllerInput.Grab && !controllerInput.HardGrab && !controller.ActionsManager[ControllerActionType.Interact])
			{
				return controller.ActionsManager[ControllerActionType.HardInteract];
			}
			return true;
		}
		return false;
	}

	private bool Build()
	{
		if (!lookedUpTemplate)
		{
			lookedUpTemplate = true;
			GameObject gameObject = Resources.Load<GameObject>("network prefabs/environment/housing/Padlock Standard");
			if (gameObject == null)
			{
				gameObject = PrefabManager.GetPrefab("padlock standard")?.gameObject;
			}
			Transform transform = ((gameObject != null) ? gameObject.transform.Find("Mesh/LOD0") : null);
			template = ((transform != null) ? transform.GetComponentsInChildren<MeshFilter>(includeInactive: true) : Array.Empty<MeshFilter>());
			if (!template.Any((MeshFilter part) => part.name == "padlock_standard_clip" && part.sharedMesh != null) || !template.Any((MeshFilter part) => part.name == "padlock_standard_body" && part.sharedMesh != null))
			{
				template = Array.Empty<MeshFilter>();
				BackpackLocksMod.Log.Warning("Native padlock mesh could not be loaded.");
			}
		}
		if (template.Length == 0)
		{
			return false;
		}
		Transform transform2 = bag.transform.Find("Storage") ?? bag.transform;
		Transform transform3 = transform2.Find("Held Scaler") ?? transform2;
		display = new GameObject("Backpack padlock").transform;
		display.SetParent(transform2, worldPositionStays: false);
		display.gameObject.SetActive(value: false);
		geometry = new GameObject("Padlock mesh").transform;
		geometry.SetParent(display, worldPositionStays: false);
		geometry.localRotation = Quaternion.Euler(0f, 180f, 0f);
		float num = (BagLock.IsSatchel(bag) ? 0.33f : 0.38f);
		geometry.localScale = Vector3.one * num;
		tint = new MaterialPropertyBlock();
		renderers = new Renderer[template.Length];
		for (int num2 = 0; num2 < template.Length; num2++)
		{
			MeshFilter meshFilter = template[num2];
			GameObject gameObject2 = new GameObject(meshFilter.name);
			gameObject2.transform.SetParent(geometry, worldPositionStays: false);
			gameObject2.transform.localPosition = meshFilter.transform.localPosition;
			gameObject2.transform.localRotation = meshFilter.transform.localRotation;
			gameObject2.transform.localScale = meshFilter.transform.localScale;
			MeshFilter meshFilter2 = gameObject2.AddComponent<MeshFilter>();
			meshFilter2.sharedMesh = meshFilter.sharedMesh;
			MeshRenderer meshRenderer = gameObject2.AddComponent<MeshRenderer>();
			meshRenderer.sharedMaterials = meshFilter.GetComponent<MeshRenderer>().sharedMaterials;
			meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
			renderers[num2] = meshRenderer;
			if (meshFilter.name == "padlock_standard_body")
			{
				lockBody = gameObject2.transform;
				bodyGrabBounds = meshFilter2.sharedMesh.bounds;
			}
			if (meshFilter.name == "padlock_standard_clip")
			{
				shackle = gameObject2.transform;
				shackleGrabBounds = meshFilter2.sharedMesh.bounds;
				closedRotation = shackle.localRotation;
			}
		}
		geometry.localPosition = -(geometry.localRotation * bodyGrabBounds.center) * num;
		closedLockBounds = GetLockBounds();
		shackle.localRotation = closedRotation * Quaternion.Euler(0f, 0f, 89f);
		openLockBounds = GetLockBounds();
		shackle.localRotation = closedRotation;
		if (TryPlaceHandleLock())
		{
			return true;
		}
		Quaternion topRowPose = GetTopRowPose(transform3, out var edge);
		bool flag = UsesHeldRowPlacement();
		if (flag && transform3 != transform2)
		{
			heldLayout = transform3;
			heldRowEdge = edge;
			heldRowRotation = topRowPose;
			return true;
		}
		Quaternion quaternion = ((transform3 == transform2) ? Quaternion.identity : transform3.localRotation);
		Quaternion quaternion2 = quaternion * topRowPose;
		Vector3 vector = ((transform3 == transform2) ? Vector3.zero : transform3.localPosition) + quaternion * edge;
		display.localPosition = vector + RowClearance(quaternion2, flag);
		if (!flag)
		{
			display.localPosition += transform2.InverseTransformVector(bag.transform.up * 0.127f);
		}
		display.localRotation = quaternion2;
		return true;
	}

	private bool UsesHeldRowPlacement()
	{
		if (!BagLock.IsSatchel(bag) && !(bag.Item?.name == "Bag"))
		{
			return bag.Item?.name == "Hoarder Bag";
		}
		return true;
	}

	private Vector3 RowClearance(Quaternion rotation, bool followsHeldScale)
	{
		Vector3 vector = rotation * Vector3.up;
		float num = 0.035f - Mathf.Min(closedLockBounds.min.y, openLockBounds.min.y);
		if (followsHeldScale)
		{
			num += 0.0254f / display.parent.TransformVector(vector).magnitude;
		}
		return vector * num;
	}

	private void UpdateHeldLayoutPose()
	{
		Vector3 vector = heldLayout.localPosition + heldLayout.localRotation * Vector3.Scale(heldRowEdge, heldLayout.localScale);
		Quaternion quaternion = heldLayout.localRotation * heldRowRotation;
		display.localPosition = vector + RowClearance(quaternion, followsHeldScale: true);
		display.localRotation = quaternion;
	}

	private bool TryPlaceHandleLock()
	{
		if (bag.Item == null)
		{
			return false;
		}
		bool flag = bag.Item.Hash == 47602 && bag.Item.name == "Ore Bag";
		bool flag2 = bag.Item.Hash == 24794 && bag.Item.name == "Barrel Bag";
		bool flag3 = bag.Item.Hash == 38366 && bag.Item.name == "Timber Bag";
		if (!flag && !flag2 && !flag3)
		{
			return false;
		}
		Transform transform = bag.transform;
		string[] array;
		if (flag)
		{
			array = new string[2] { "Mesh/standard_bag_handle_body", "Mesh/standard_bag_handle_wraps" };
		}
		else
		{
			array = ((!flag2) ? new string[2] { "Mesh/basket_handle", "Mesh/basket_bag_handle_wraps" } : new string[2] { "Mesh/barrel_bag_handleTop", "Mesh/barrel_bag_handleRod" });
		}
		Transform transform2 = transform.Find(array[0]);
		if (transform2 == null)
		{
			return false;
		}
		Bounds bounds = new Bounds(transform.InverseTransformPoint(transform2.position), Vector3.zero);
		bool flag4 = false;
		string[] array2 = array;
		foreach (string n in array2)
		{
			Transform transform3 = transform.Find(n);
			if (transform3 == null)
			{
				continue;
			}
			MeshFilter[] componentsInChildren = transform3.GetComponentsInChildren<MeshFilter>(includeInactive: true);
			foreach (MeshFilter meshFilter in componentsInChildren)
			{
				if (!(meshFilter.sharedMesh == null))
				{
					Bounds bounds2 = BoundsInSpace(meshFilter, transform);
					if (!flag4)
					{
						bounds = bounds2;
					}
					else
					{
						bounds.Encapsulate(bounds2);
					}
					flag4 = true;
				}
			}
		}
		Quaternion quaternion = Quaternion.Euler(22f, flag ? 0f : 180f, 0f);
		Vector3 axis = Quaternion.Inverse(quaternion) * Vector3.up;
		float num = Mathf.Min(LowestPoint(closedLockBounds, axis), LowestPoint(openLockBounds, axis));
		Vector3 center = bounds.center;
		center.y = bounds.max.y + 0.12f - num;
		display.SetParent(transform, worldPositionStays: false);
		display.localPosition = center + transform.InverseTransformVector(transform.up * 0.127f);
		display.localRotation = quaternion;
		return true;
	}

	private static float LowestPoint(Bounds bounds, Vector3 axis)
	{
		Vector3 extents = bounds.extents;
		return Vector3.Dot(bounds.center, axis) - (Mathf.Abs(axis.x) * extents.x + Mathf.Abs(axis.y) * extents.y + Mathf.Abs(axis.z) * extents.z);
	}

	private Bounds GetLockBounds()
	{
		Bounds result = new Bounds(Vector3.zero, Vector3.zero);
		MeshFilter[] componentsInChildren = geometry.GetComponentsInChildren<MeshFilter>(includeInactive: true);
		foreach (MeshFilter meshFilter in componentsInChildren)
		{
			if (!(meshFilter.sharedMesh == null))
			{
				result.Encapsulate(BoundsInSpace(meshFilter, display));
			}
		}
		return result;
	}

	private static Bounds BoundsInSpace(MeshFilter mesh, Transform space)
	{
		Bounds bounds = mesh.sharedMesh.bounds;
		Matrix4x4 matrix4x = space.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
		Vector3 vector = matrix4x.MultiplyVector(Vector3.right * bounds.extents.x);
		Vector3 vector2 = matrix4x.MultiplyVector(Vector3.up * bounds.extents.y);
		Vector3 vector3 = matrix4x.MultiplyVector(Vector3.forward * bounds.extents.z);
		Vector3 size = new Vector3(Mathf.Abs(vector.x) + Mathf.Abs(vector2.x) + Mathf.Abs(vector3.x), Mathf.Abs(vector.y) + Mathf.Abs(vector2.y) + Mathf.Abs(vector3.y), Mathf.Abs(vector.z) + Mathf.Abs(vector2.z) + Mathf.Abs(vector3.z)) * 2f;
		return new Bounds(matrix4x.MultiplyPoint3x4(bounds.center), size);
	}

    private Quaternion GetTopRowPose(Transform layout, out Vector3 edge)
    {
        var slots = layout.GetComponentsInChildren<PickupDock>(true)
            .Where(dock => dock.Entity != null && dock.Entity.PrefabRoot == bag.Entity)
            .Select(dock => (Dock: dock, Position: layout.InverseTransformPoint(dock.transform.position),
                Visual: dock.GetComponentInChildren<DockVisual>(true))).ToArray();
        if (slots.Length == 0)
        {
            edge = Vector3.up * 0.185f;
            return Quaternion.identity;
        }

        if (slots.Any(slot => slot.Visual != null)) slots = slots.Where(slot => slot.Visual != null).ToArray();
        float top = slots.Max(slot => slot.Position.y);
        var row = slots.Where(slot => slot.Position.y >= top - 0.06f).ToArray();
        Quaternion inverseLayoutRotation = Quaternion.Inverse(layout.rotation);
        Vector3 center = Vector3.zero;
        Vector3 forward = Vector3.zero;
        Vector3 up = Vector3.zero;
        foreach (var slot in row)
        {
            MeshRenderer bubble = slot.Visual != null ? slot.Visual.DockBubble : null;
            Transform facing = bubble != null && bubble.transform.IsChildOf(slot.Dock.transform)
                ? bubble.transform : slot.Dock.transform;
            center += slot.Position;
            forward += inverseLayoutRotation * facing.forward;
            up += inverseLayoutRotation * facing.up;
        }
        center /= row.Length;
        Quaternion rotation = forward.sqrMagnitude > 0.001f && up.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(forward, up) : Quaternion.identity;
        up = rotation * Vector3.up;

        float rim = 0f;
        foreach (var slot in row)
        {
            MeshRenderer bubble = slot.Visual != null ? slot.Visual.DockBubble : null;
            MeshFilter mesh = bubble != null ? bubble.GetComponent<MeshFilter>() : null;
            float edgeAboveCenter = Vector3.Dot(slot.Position - center, up) + 0.085f;
            if (mesh != null && mesh.sharedMesh != null && mesh.transform.IsChildOf(slot.Dock.transform))
            {
                Bounds bounds = mesh.sharedMesh.bounds;
                Matrix4x4 matrix = RestingBubbleMatrix(layout, slot.Dock, mesh.transform);
                edgeAboveCenter = Vector3.Dot(matrix.MultiplyPoint3x4(bounds.center) - center, up) +
                    Mathf.Abs(Vector3.Dot(matrix.MultiplyVector(Vector3.right * bounds.extents.x), up)) +
                    Mathf.Abs(Vector3.Dot(matrix.MultiplyVector(Vector3.up * bounds.extents.y), up)) +
                    Mathf.Abs(Vector3.Dot(matrix.MultiplyVector(Vector3.forward * bounds.extents.z), up));
            }
            rim = Mathf.Max(rim, edgeAboveCenter);
        }
        edge = center + up * rim;
        return rotation;
    }

    private static Matrix4x4 RestingBubbleMatrix(Transform layout, PickupDock dock, Transform bubble)
    {
        // Both the dock and its bubble can scale on hover while the bag is being taken off.
        Transform dockTransform = dock.transform;
        Matrix4x4 bubbleToDock = Matrix4x4.identity;
        for (Transform part = bubble; part != dockTransform; part = part.parent)
        {
            ScalePulsator pulse = part.GetComponent<ScalePulsator>();
            Vector3 scale = pulse != null ? pulse.StartSize : part.localScale;
            bubbleToDock = Matrix4x4.TRS(part.localPosition, part.localRotation, scale) * bubbleToDock;
        }

        if (dockTransform == layout) return bubbleToDock;
        ScaleAnimator animator = dock.scaleAnimator;
        Vector3 dockScale = animator != null ? animator.startScale : dockTransform.localScale;
        Matrix4x4 restingDock = Matrix4x4.TRS(dockTransform.localPosition, dockTransform.localRotation, dockScale);
        return layout.worldToLocalMatrix * dockTransform.parent.localToWorldMatrix * restingDock * bubbleToDock;
    }
}
