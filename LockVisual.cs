using System;
using System.Collections.Generic;
using System.Linq;
using Alta.Inventory;
using Alta.Networking;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BackpackLocks
{
    internal sealed class LockVisual
    {
        private const string Padlock = "network prefabs/environment/housing/Padlock Standard";
        private const float RimGap = 0.035f;
        private const float GripClearance = 0.12f;
        private static MeshFilter[] template;
        private static bool lookedUpTemplate;
        private static readonly HashSet<LockVisual> NearbyLocks = new HashSet<LockVisual>();
        private static readonly HashSet<Interactor> GrabbingLock = new HashSet<Interactor>();

        private readonly Pickup bag;
        private readonly BagLock state;
        private Transform display;
        private Transform geometry;
        private Bounds bodyBounds;
        private Renderer[] renderers;
        private Transform shackle;
        private Quaternion closedRotation;
        private MaterialPropertyBlock tint;
        private bool? lastLocked;
        private float shackleAngle;
        private float animationStartAngle;
        private float animationStart;
        private Bounds closedGrip;
        private Bounds openGrip;
        private Controller feedbackHand;
        private bool expectedLock;
        private float feedbackDeadline;

        internal LockVisual(Pickup bag, BagLock state)
        {
            this.bag = bag;
            this.state = state;
            NearbyLocks.Add(this);
        }

        internal void Remove() => NearbyLocks.Remove(this);

        internal void Update()
        {
            ConfirmToggle();
            PlayerController player = PlayerController.Current;
            if (player == null || player.Head == null || bag == null || !state.Ready ||
                (bag.IsDocked && !BagLock.IsWornSatchel(bag, player)) ||
                (player.Head.position - bag.transform.position).sqrMagnitude > 9f)
            {
                if (display != null) display.gameObject.SetActive(false);
                return;
            }

            if (display == null && !Build()) return;
            display.gameObject.SetActive(true);

            if (lastLocked != state.Locked)
            {
                animationStartAngle = lastLocked.HasValue ? shackleAngle : (state.Locked ? 0f : 89f);
                animationStart = Time.unscaledTime;
                lastLocked = state.Locked;
                var color = state.Locked ? new Color(0.78f, 0.07f, 0.06f) : new Color(0.05f, 0.37f, 0.85f);
                tint.SetColor("_Color", color);
                tint.SetColor("_BaseColor", color);
                tint.SetFloat("_Metallic", 0.05f);
                tint.SetFloat("_Glossiness", 0.25f);
                foreach (Renderer renderer in renderers) renderer.SetPropertyBlock(tint);
            }
            float progress = Mathf.Clamp01((Time.unscaledTime - animationStart) / 0.16f);
            float angle = Mathf.SmoothStep(animationStartAngle, state.Locked ? 0f : 89f, progress);
            if (angle != shackleAngle)
            {
                shackleAngle = angle;
                shackle.localRotation = closedRotation * Quaternion.Euler(0f, 0f, angle);
            }

            if (HoldingBag(player) && CanToggle(player) && Keyboard.current?.lKey.wasPressedThisFrame == true)
                state.Request(!state.Locked, player);
        }

        private bool HoldingBag(PlayerController player) =>
            player.LeftController?.Interactor?.InteractingWith == bag || player.RightController?.Interactor?.InteractingWith == bag;

        private bool CanToggle(PlayerController player)
        {
            int account = BagLock.Account(player.NetworkPlayer);
            return bag != null && state.Ready && player.IsAlive && !player.IsDowned && !player.IsSpirit && account > 0 &&
                (state.Owner == 0 ? HoldingBag(player) : state.Owner == account && (!bag.IsInteractedWith || HoldingBag(player))) &&
                (!bag.IsDocked || BagLock.IsWornSatchel(bag, player));
        }

        internal static bool TryGrab(Interactor hand)
        {
            if (!hand.IsLocal) return false;
            if (GrabbingLock.Contains(hand)) return true;
            if (hand.IsInteracting || hand.IsToggleHolding || hand.InteractionPoint == null) return false;
            PlayerController player = hand.Controller?.PlayerController;
            if (player == null) return false;

            LockVisual closest = null;
            float nearestDistance = float.PositiveInfinity;
            Vector3 palm = hand.InteractionPoint.position;
            foreach (LockVisual candidate in NearbyLocks)
            {
                if (candidate.display == null || !candidate.display.gameObject.activeInHierarchy || !candidate.CanToggle(player)) continue;
                Transform target = candidate.display;
                Bounds bounds = candidate.state.Locked ? candidate.closedGrip : candidate.openGrip;
                Vector3 closestPoint = target.TransformPoint(bounds.ClosestPoint(target.InverseTransformPoint(palm)));
                if ((closestPoint - palm).sqrMagnitude > 0.018f * 0.018f) continue;
                float distance = (target.TransformPoint(bounds.center) - palm).sqrMagnitude;
                if (distance > nearestDistance) continue;
                closest = candidate;
                nearestDistance = distance;
            }

            if (closest == null) return false;
            GrabbingLock.RemoveWhere(previous => previous == null);
            GrabbingLock.Add(hand);
            closest.RequestGrabToggle(hand.Controller, player);
            return true;
        }

        private void RequestGrabToggle(Controller hand, PlayerController player)
        {
            float now = Time.unscaledTime;
            if (feedbackHand != null && now < feedbackDeadline) return;
            expectedLock = !state.Locked;
            feedbackHand = hand;
            feedbackDeadline = now + 1.5f;
            state.Request(expectedLock, player);
        }

        private void ConfirmToggle()
        {
            if (feedbackHand == null) return;
            if (Time.unscaledTime >= feedbackDeadline)
            {
                feedbackHand = null;
                return;
            }
            if (state.Locked != expectedLock) return;
            feedbackHand.TriggerHaptic(expectedLock ? 0.55f : 0.38f, expectedLock ? 0.09f : 0.065f);
            if (display != null)
                (expectedLock ? SoundEffect.KeyInLock : SoundEffect.Unlock).Resolve(null)?.PlayAtPosition(display.position);
            feedbackHand = null;
        }

        internal static void ReleaseGrab(Interactor hand) => GrabbingLock.Remove(hand);

        internal static bool IsGrabbingLock(Interactor hand) => GrabbingLock.Contains(hand);

        internal static void ClearReleasedGrabs()
        {
            GrabbingLock.RemoveWhere(hand =>
            {
                if (hand == null || !hand.IsLocal) return true;
                var input = hand.Controller?.PlayerInput?.RawInput;
                return input == null || (!input.Grab && !input.HardGrab);
            });
        }

        private bool Build()
        {
            if (!lookedUpTemplate)
            {
                lookedUpTemplate = true;
                GameObject prefab = Resources.Load<GameObject>(Padlock);
                if (prefab == null) prefab = PrefabManager.GetPrefab("padlock standard")?.gameObject;
                Transform mesh = prefab != null ? prefab.transform.Find("Mesh/LOD0") : null;
                template = mesh != null ? mesh.GetComponentsInChildren<MeshFilter>(true) : Array.Empty<MeshFilter>();
                if (!template.Any(part => part.name == "padlock_standard_clip") ||
                    !template.Any(part => part.name == "padlock_standard_body" && part.sharedMesh != null))
                {
                    template = Array.Empty<MeshFilter>();
                    BackpackLocksMod.Log.Warning("Native padlock mesh could not be loaded.");
                }
            }

            if (template.Length == 0) return false;
            // Copy only render geometry. The native housing lock's physics, scripts,
            // and network entity are unrelated to the backpack control.
            Transform storage = bag.transform.Find("Storage") ?? bag.transform;
            Transform layout = storage.Find("Held Scaler") ?? storage;
            Quaternion slotRotation = GetTopRowPose(layout, out Vector3 rowEdge);
            display = new GameObject("Backpack padlock").transform;
            display.SetParent(storage, false);
            display.gameObject.SetActive(false);
            geometry = new GameObject("Padlock mesh").transform;
            geometry.SetParent(display, false);
            geometry.localRotation = Quaternion.Euler(0f, 180f, 0f);
            float scale = BagLock.IsSatchel(bag) ? 0.33f : 0.38f;
            geometry.localScale = Vector3.one * scale;
            tint = new MaterialPropertyBlock();
            renderers = new Renderer[template.Length];
            for (int i = 0; i < template.Length; i++)
            {
                MeshFilter part = template[i];
                var instance = new GameObject(part.name);
                instance.transform.SetParent(geometry, false);
                instance.transform.localPosition = part.transform.localPosition;
                instance.transform.localRotation = part.transform.localRotation;
                instance.transform.localScale = part.transform.localScale;
                instance.AddComponent<MeshFilter>().sharedMesh = part.sharedMesh;
                var renderer = instance.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = part.GetComponent<MeshRenderer>().sharedMaterials;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[i] = renderer;
                if (part.name == "padlock_standard_body") bodyBounds = part.sharedMesh.bounds;
                if (part.name == "padlock_standard_clip")
                {
                    shackle = instance.transform;
                    closedRotation = shackle.localRotation;
                }
            }

            geometry.localPosition = -(geometry.localRotation * bodyBounds.center) * scale;
            closedGrip = GetLockBounds();
            shackle.localRotation = closedRotation * Quaternion.Euler(0f, 0f, 89f);
            openGrip = GetLockBounds();
            shackle.localRotation = closedRotation;
            if (TryPlaceHandleLock()) return true;

            float clearance = RimGap - Mathf.Min(closedGrip.min.y, openGrip.min.y);
            Vector3 anchor = rowEdge + slotRotation * Vector3.up * clearance;
            // Keep the lock in the top row's plane, using the same front face as
            // the bubbles. The layout's scale animates when the inventory opens.
            Quaternion layoutRotation = layout == storage ? Quaternion.identity : layout.localRotation;
            display.localPosition = (layout == storage ? Vector3.zero : layout.localPosition) + layoutRotation * anchor;
            display.localRotation = layoutRotation * slotRotation;
            return true;
        }

        private bool TryPlaceHandleLock()
        {
            if (bag.Item == null) return false;
            bool ore = bag.Item.Hash == 47602u && bag.Item.name == "Ore Bag";
            bool barrel = bag.Item.Hash == 24794u && bag.Item.name == "Barrel Bag";
            bool timber = bag.Item.Hash == 38366u && bag.Item.name == "Timber Bag";
            if (!ore && !barrel && !timber) return false;

            Transform root = bag.transform;
            string[] handleParts;
            if (ore) handleParts = new[] { "Mesh/standard_bag_handle_body", "Mesh/standard_bag_handle_wraps" };
            else if (barrel) handleParts = new[] { "Mesh/barrel_bag_handleTop", "Mesh/barrel_bag_handleRod" };
            else handleParts = new[] { "Mesh/basket_handle", "Mesh/basket_bag_handle_wraps" };
            Transform handle = root.Find(handleParts[0]);
            if (handle == null) return false;

            Bounds handleBounds = new Bounds(root.InverseTransformPoint(handle.position), Vector3.zero);
            bool hasHandleMesh = false;
            foreach (string partName in handleParts)
            {
                Transform part = root.Find(partName);
                if (part == null) continue;
                foreach (MeshFilter mesh in part.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mesh.sharedMesh == null) continue;
                    Bounds partBounds = BoundsInSpace(mesh, root);
                    // A handle's authored pivot can be far from its visible grip.
                    if (!hasHandleMesh) handleBounds = partBounds;
                    else handleBounds.Encapsulate(partBounds);
                    hasHandleMesh = true;
                }
            }

            // Anchor to the handle so the lock stays clear of the holding hand
            // while the bag body swings. Keep its face on the inventory side.
            Quaternion tilt = Quaternion.Euler(22f, ore ? 0f : 180f, 0f);
            Vector3 up = Quaternion.Inverse(tilt) * Vector3.up;
            float bottom = Mathf.Min(LowestPoint(closedGrip, up), LowestPoint(openGrip, up));
            Vector3 anchor = handleBounds.center;
            anchor.y = handleBounds.max.y + GripClearance - bottom;
            display.SetParent(root, false);
            display.localPosition = anchor;
            display.localRotation = tilt;
            return true;
        }

        private static float LowestPoint(Bounds bounds, Vector3 axis)
        {
            Vector3 extent = bounds.extents;
            return Vector3.Dot(bounds.center, axis) -
                (Mathf.Abs(axis.x) * extent.x + Mathf.Abs(axis.y) * extent.y + Mathf.Abs(axis.z) * extent.z);
        }

        private Bounds GetLockBounds()
        {
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (MeshFilter mesh in geometry.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mesh.sharedMesh == null) continue;
                bounds.Encapsulate(BoundsInSpace(mesh, display));
            }
            return bounds;
        }

        private static Bounds BoundsInSpace(MeshFilter mesh, Transform space)
        {
            Bounds bounds = mesh.sharedMesh.bounds;
            Matrix4x4 matrix = space.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
            Vector3 x = matrix.MultiplyVector(Vector3.right * bounds.extents.x);
            Vector3 y = matrix.MultiplyVector(Vector3.up * bounds.extents.y);
            Vector3 z = matrix.MultiplyVector(Vector3.forward * bounds.extents.z);
            var size = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z)) * 2f;
            return new Bounds(matrix.MultiplyPoint3x4(bounds.center), size);
        }

        private Quaternion GetTopRowPose(Transform layout, out Vector3 edge)
        {
            var slots = layout.GetComponentsInChildren<PickupDock>(true)
                .Where(dock => dock.Entity != null && dock.Entity.PrefabRoot == bag.Entity)
                .Select(dock => (Position: layout.InverseTransformPoint(dock.transform.position),
                    Bubble: dock.GetComponentInChildren<DockVisual>(true)?.DockBubble)).ToArray();
            if (slots.Length == 0)
            {
                edge = Vector3.up * 0.185f;
                return Quaternion.identity;
            }

            if (slots.Any(slot => slot.Bubble != null)) slots = slots.Where(slot => slot.Bubble != null).ToArray();
            float top = slots.Max(slot => slot.Position.y);
            var row = slots.Where(slot => slot.Position.y >= top - 0.06f).ToArray();
            Quaternion inverseLayoutRotation = Quaternion.Inverse(layout.rotation);
            Vector3 center = Vector3.zero;
            Vector3 forward = Vector3.zero;
            Vector3 up = Vector3.zero;
            foreach (var slot in row)
            {
                Transform bubble = slot.Bubble != null ? slot.Bubble.transform : null;
                center += bubble != null ? layout.InverseTransformPoint(bubble.position) : slot.Position;
                forward += bubble != null ? inverseLayoutRotation * bubble.forward : Vector3.forward;
                up += bubble != null ? inverseLayoutRotation * bubble.up : Vector3.up;
            }
            center /= row.Length;
            Quaternion rotation = forward.sqrMagnitude > 0.001f && up.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(forward, up) : Quaternion.identity;
            up = rotation * Vector3.up;

            float rim = 0f;
            foreach (var slot in row)
            {
                MeshFilter mesh = slot.Bubble != null ? slot.Bubble.GetComponent<MeshFilter>() : null;
                float edgeAboveCenter = Vector3.Dot(slot.Position - center, up) + 0.085f;
                if (mesh != null && mesh.sharedMesh != null)
                {
                    Bounds bounds = mesh.sharedMesh.bounds;
                    Matrix4x4 matrix = layout.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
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
    }

    [HarmonyPatch]
    internal static class LockGrabHooks
    {
        [HarmonyPrefix, HarmonyPatch(typeof(Interactor), nameof(Interactor.CheckHold))]
        private static bool Grab(Interactor __instance) => ApplicationManager.IsHeadless || !LockVisual.TryGrab(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(Interactor), nameof(Interactor.CheckRelease))]
        private static void Release(Interactor __instance) => LockVisual.ReleaseGrab(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(Interactor), "AddOverlap")]
        private static bool AllowOverlapGrab(Interactor __instance) => !LockVisual.IsGrabbingLock(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(Interactor), nameof(Interactor.GetConfirmationOnInteractable))]
        private static bool CheckBeforeInventoryGrab(Interactor __instance) =>
            ApplicationManager.IsHeadless || !LockVisual.TryGrab(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(Interactor), nameof(Interactor.StartInteract))]
        private static bool BlockInventoryDuringLockGrab(Interactor __instance, bool isFromNetwork, bool isForced) =>
            isFromNetwork || isForced || !LockVisual.IsGrabbingLock(__instance);
    }
}
