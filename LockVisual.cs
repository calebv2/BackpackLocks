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
                lastLocked = state.Locked;
                var color = state.Locked ? new Color(0.78f, 0.07f, 0.06f) : new Color(0.05f, 0.37f, 0.85f);
                tint.SetColor("_Color", color);
                tint.SetColor("_BaseColor", color);
                tint.SetFloat("_Metallic", 0.05f);
                tint.SetFloat("_Glossiness", 0.25f);
                foreach (Renderer renderer in renderers) renderer.SetPropertyBlock(tint);
                shackle.localRotation = closedRotation * Quaternion.Euler(0f, 0f, state.Locked ? 0f : 89f);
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
            Vector3 center = GetTopRowCenter(storage, layout);
            float top = GetBagTop(storage, center.y + 0.045f);
            display = new GameObject("Backpack padlock").transform;
            display.SetParent(storage, false);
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
            display.localPosition = new Vector3(center.x, top + 0.025f - Mathf.Min(closedGrip.min.y, openGrip.min.y),
                center.z - 0.018f);
            return true;
        }

        private float GetBagTop(Transform storage, float top)
        {
            foreach (MeshFilter mesh in bag.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mesh.sharedMesh == null) continue;
                NetworkEntity entity = mesh.GetComponentInParent<NetworkEntity>();
                if (entity != bag.Entity && (entity == null || entity.PrefabRoot != bag.Entity)) continue;
                PickupDock dock = mesh.GetComponentInParent<PickupDock>();
                if (dock != null && dock.transform.IsChildOf(bag.transform)) continue;
                top = Mathf.Max(top, BoundsInSpace(mesh, storage).max.y);
            }
            return top;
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

        private Vector3 GetTopRowCenter(Transform storage, Transform layout)
        {
            Vector3[] positions = layout.GetComponentsInChildren<PickupDock>(true)
                .Where(dock => dock.Entity != null && dock.Entity.PrefabRoot == bag.Entity)
                .Select(dock => layout.InverseTransformPoint(dock.transform.position)).ToArray();
            if (positions.Length == 0) return Vector3.up * 0.04f;
            float top = positions.Max(position => position.y);
            Vector3 center = Vector3.zero;
            int count = 0;
            foreach (Vector3 position in positions)
            {
                if (position.y < top - 0.06f) continue;
                center += position;
                count++;
            }
            center /= count;
            // Use the authored slot layout at full size; the scaler animates toward
            // zero when the inventory closes and would otherwise move the lock.
            return layout == storage ? center : layout.localPosition + layout.localRotation * center;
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
