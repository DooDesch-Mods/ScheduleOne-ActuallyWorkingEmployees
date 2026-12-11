using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppScheduleOne.Growing;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.Management;
using Il2CppScheduleOne.ObjectScripts;
using Il2CppScheduleOne.NPCs.Behaviour;
#if DEBUG
using ActuallyWorkingEmployees.Debugging;
#endif

namespace ActuallyWorkingEmployees.Features.Reliability
{
    /// <summary>
    /// A botanist's harvest that throws ArgumentOutOfRangeException and leaves the botanist standing at the pot.
    ///
    /// Vanilla HarvestPotBehaviour.OnActionSuccess (HarvestPotBehaviour.cs:49-61) asks the plant for the product of
    /// GetQuantityToHarvest() buds, puts it into the pot's output, then switches off one bud per unit of the product's
    /// quantity from a copy of ActiveHarvestables. The game assumes "units of product == buds cut". A mod that raises
    /// the yield in GetHarvestedProduct breaks that: the loop indexes past the bud list, the PerformAction coroutine dies
    /// after the product went into the pot, and the botanist never starts carrying it to the destination.
    ///
    /// The prefix runs the same steps once, with the bud count taken from GetQuantityToHarvest() and capped at the
    /// buds the plant has. A raised yield stays raised, capped at what the pot's output can hold. Without a yield mod
    /// the result is the vanilla one.
    /// </summary>
    internal sealed class HarvestGuard : IFeature
    {
        internal const string FeatureName = "harvest-guard";
        public string Name => FeatureName;

        private static int _harvests, _yieldRaised, _outputCapped, _noDestination;
        private static bool _ownersLogged;

        public void Init()
        {
#if DEBUG
            DevConsole.Register("harvestyield", "awe harvestyield <extra> [off]  (adds units to every weed/coca harvest like a yield mod; off = vanilla harvest without the guard)", DevYield);
#endif
        }

        public void Reset() { }
        public void Tick(float dt) { }

        public string Status =>
            "harvests=" + _harvests + " yieldRaised=" + _yieldRaised + " outputCapped=" + _outputCapped + " noDestination=" + _noDestination;

        /// <summary>True when the guard did the harvest and vanilla must not run.</summary>
        internal static bool Run(HarvestPotBehaviour b)
        {
            Pot pot = b._pot;
            if (pot == null || pot.Plant == null) { Rel.MsgOnce("harvest:nopot", "[" + FeatureName + "] a harvest has no pot or plant, vanilla handles it."); return false; }
            var botanist = b._botanist;
            if (botanist == null || botanist.MoveItemBehaviour == null) { Rel.MsgOnce("harvest:nobotanist", "[" + FeatureName + "] a harvest has no botanist, vanilla handles it."); return false; }
            ITransitEntity source = pot.TryCast<ITransitEntity>();
            if (source == null) { Rel.MsgOnce("harvest:nosource", "[" + FeatureName + "] a pot is no transit entity, vanilla handles it."); return false; }

            Plant plant = pot.Plant;
            int buds = b.GetQuantityToHarvest();
            ItemInstance product = plant.GetHarvestedProduct(buds);
            if (product == null) { Rel.MsgOnce("harvest:noproduct", "[" + FeatureName + "] " + plant.name + " gave no product, vanilla handles it."); return false; }
            _harvests++;

            List<int> active = new List<int>();
            var list = plant.ActiveHarvestables;
            if (list != null) for (int i = 0; i < list.Count; i++) active.Add(list[i]);
            int cut = Math.Max(0, Math.Min(buds, active.Count));

            if (product.Quantity != cut)
            {
                _yieldRaised++;
                LogOwners();
                Rel.Action("harvest.yield", "[" + FeatureName + "] " + Rel.Name(botanist) + " cut " + cut + " bud(s) of " + plant.name + " and the plant gave "
                    + product.Quantity + "x " + product.Name + "; another mod changes the harvest yield, AWE keeps it and cuts only the buds.");
            }

            int fit = source.GetOutputCapacityForItem(product, null);
            if (product.Quantity > fit)
            {
                _outputCapped++;
                Core.Log?.Warning("[" + FeatureName + "] " + pot.name + " has room for " + fit + " of " + product.Quantity + "x " + product.Name + "; the rest of this harvest is lost.");
                product = product.GetCopy(Math.Max(0, fit));
            }

            if (product.Quantity > 0) source.InsertItemIntoOutput(product, null);
            for (int i = 0; i < cut; i++) pot.SetHarvestableActive_Server(active[i], false);

            PotConfiguration config = pot.Configuration?.TryCast<PotConfiguration>();
            ITransitEntity destination = config?.Destination?.SelectedObject?.TryCast<ITransitEntity>();
            if (destination == null)
            {
                _noDestination++;
                Core.Log?.Warning("[" + FeatureName + "] " + pot.name + " has no destination; " + product.Quantity + "x " + product.Name + " stays in the pot's output.");
                return true;
            }
            botanist.MoveItemBehaviour.Initialize(new TransitRoute(source, destination), product, -1, true);
            botanist.MoveItemBehaviour.Enable_Networked();
            return true;
        }

        /// <summary>Names the Harmony owners on GetHarvestedProduct once, so a report shows which mod raises the yield.</summary>
        private static void LogOwners()
        {
            if (_ownersLogged) return;
            _ownersLogged = true;
            var owners = new SortedSet<string>();
            foreach (Type t in new[] { typeof(Plant), typeof(WeedPlant), typeof(CocaPlant) })
            {
                MethodInfo m = AccessTools.DeclaredMethod(t, nameof(Plant.GetHarvestedProduct));
                if (m == null) continue;
                HarmonyLib.Patches info = HarmonyLib.Harmony.GetPatchInfo(m);
                if (info == null) continue;
                foreach (string o in info.Owners) owners.Add(o);
            }
            Core.Log?.Msg("[" + FeatureName + "] Harmony owners on Plant.GetHarvestedProduct: " + (owners.Count == 0 ? "none" : string.Join(", ", owners)) + ".");
        }

#if DEBUG
        internal static int DevExtra;
        internal static bool DevOff;

        private static void DevYield(string[] args)
        {
            if (!DevConsole.RequireHost("harvestyield")) return;
            if (args.Length > 0 && int.TryParse(args[0], out int n)) DevExtra = Math.Max(0, n);
            if (args.Length > 0) DevOff = args.Length > 1 &&args[1].Equals("off", StringComparison.OrdinalIgnoreCase);
            Core.Log?.Msg("[Dev] [harvest-guard] extra yield per harvest=" + DevExtra + " guard=" + (DevOff ? 0 : 1) + " " + new HarvestGuard().Status);
        }
#endif
    }

    /// <summary>HarvestPotBehaviour.OnActionSuccess (Il2CppScheduleOne.NPCs.Behaviour/HarvestPotBehaviour.cs:197).</summary>
    [HarmonyPatch(typeof(HarvestPotBehaviour), nameof(HarvestPotBehaviour.OnActionSuccess))]
    internal static class Awe_HarvestGuard_OnActionSuccess_Patch
    {
        private static bool Prepare(MethodBase original) => original == null || ActuallyWorkingEmployees.Compat.NativeMethods.AllowPatch(original);

        private static bool Prefix(HarvestPotBehaviour __instance, bool __runOriginal)
        {
            if (!__runOriginal) return false;
#if DEBUG
            if (HarvestGuard.DevOff) return true;
#endif
            try { return !HarvestGuard.Run(__instance); }
            catch (Exception e) { Core.Failed("harvest guard: OnActionSuccess", e); return true; }
        }
    }

#if DEBUG
    /// <summary>Dev only: raises every weed and coca harvest by <see cref="HarvestGuard.DevExtra"/> units, like a yield mod.</summary>
    [HarmonyPatch]
    internal static class Awe_HarvestGuard_DevYield_Patch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(WeedPlant), nameof(WeedPlant.GetHarvestedProduct));
            yield return AccessTools.DeclaredMethod(typeof(CocaPlant), nameof(CocaPlant.GetHarvestedProduct));
        }

        private static void Postfix(ref ItemInstance __result)
        {
            if (HarvestGuard.DevExtra <= 0 || __result == null) return;
            __result = __result.GetCopy(__result.Quantity + HarvestGuard.DevExtra);
        }
    }
#endif
}
