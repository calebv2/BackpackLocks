using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Alta.Inventory;
using Alta.Trading;
using HarmonyLib;

namespace BackpackLocks
{
    [HarmonyPatch]
    internal static class ShopSales
    {
        private static MethodBase TargetMethod() => typeof(TradeVendor)
            .GetNestedTypes(BindingFlags.NonPublic)
            .SelectMany(AccessTools.GetDeclaredMethods)
            .Single(method => method.Name == "<MoneyEnteredBuyer>b__0");

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            MethodInfo takeStock = AccessTools.DeclaredMethod(typeof(PickupDock), nameof(PickupDock.UndockUnlimitedPouches));
            MethodInfo collectPayment = AccessTools.DeclaredMethod(typeof(Pickup), nameof(Pickup.DockInto));
            int stock = code.FindIndex(instruction => instruction.Calls(takeStock));
            int payment = code.FindIndex(instruction => instruction.Calls(collectPayment));
            if (stock < 1 || payment <= stock || !code[stock - 1].IsLdloc() ||
                !(code[stock - 1].operand is LocalVariableInfo soldItems) || soldItems.LocalType != typeof(List<Pickup>))
                throw new InvalidOperationException("Cannot locate the trade deck payout and stock in MoneyEnteredBuyer.");

            // Pass through the game's result and update only the stock actually delivered by this sale.
            code.InsertRange(payment + 1, new[] {
                new CodeInstruction(OpCodes.Ldloc, soldItems),
                new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(ShopSales), nameof(Complete)))
            });
            return code;
        }

        private static PickupDock.AllowedResult Complete(PickupDock.AllowedResult payment, List<Pickup> soldItems)
        {
            if (payment != PickupDock.AllowedResult.Ok || !NetworkSceneManager.IsServer) return payment;
            foreach (Pickup item in soldItems)
            {
                if (!BagLock.IsBackpack(item)) continue;
                int buyer = item.LastInteractorPlayerId;
                item.GetComponent<BagLock>()?.CompleteSale(buyer > 0 ? buyer : 0);
            }
            return payment;
        }
    }
}
