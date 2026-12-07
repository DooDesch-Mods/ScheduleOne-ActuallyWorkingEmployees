using System;
using System.Collections.Generic;
using System.Reflection;
using DooDesch.Compat;
using HarmonyLib;
using Il2CppScheduleOne.ObjectScripts;
using ActuallyWorkingEmployees.Config;
using ActuallyWorkingEmployees.Features.Diagnostics;
#if DEBUG
using ActuallyWorkingEmployees.Debugging;
#endif

namespace ActuallyWorkingEmployees.Features.Reliability
{
    /// <summary>
    /// Fix 5: idle chemists and cleaners say which station or bin holds them back.
    ///
    /// Both roles submit the fixed "There's nothing for me to do right now." when no task is startable. A prefix on
    /// Employee.SubmitNoWorkReason swaps that text for the first blocking station (in the order the chemist tries
    /// them) or for the trash level of the assigned cans. When nothing specific is found the vanilla text stays.
    /// </summary>
    internal sealed class Fix5ClearReasons : IFeature
    {
        internal const string FeatureName = "fix5-clear-reasons";
        internal const string VanillaText = "There's nothing for me to do right now.";
        /// <summary>Name of the EWorkIssue that carries the generic idle reason on game 0.4.8.</summary>
        internal const string GenericIssue = "NothingToDo";
        public string Name => FeatureName;

        private static int _rewritten, _kept;

        public void Init()
        {
#if DEBUG
            DevConsole.Register("reasons", "awe reasons [submit]  (idle reason of every chemist and cleaner / send it to the app)", Dev);
#endif
        }

        public void Reset() { }
        public void Tick(float dt) { }

        public string Status => "on=" + (Options.ClearReasons.Value ? 1 : 0) + " rewritten=" + _rewritten + " kept=" + _kept;

        /// <summary>Game 0.4.7 prefix body: the game passes the reason as text. Replaces the text of the generic idle reason when the role has a better one.</summary>
        internal static void Rewrite(Employee emp, ref string reason, ref string fix)
        {
            if (reason != VanillaText) return;   // a specific reason of the game itself
            RewriteGeneric(emp, ref reason, ref fix);
        }

        /// <summary>Swaps a generic idle reason for the specific one of the role. False when the text stays as the game made it.</summary>
        internal static bool RewriteGeneric(Employee emp, ref string reason, ref string fix)
        {
            if (Packaging.PackagerRoutes.Rewrite(emp, ref reason, ref fix)) return true;
            if (!Rel.Gate(FeatureName, Options.ClearReasons.Value)) return false;
            if (!Explain(emp, out string newReason, out string newFix)) { _kept++; return false; }
            reason = newReason;
            fix = newFix;
            _rewritten++;
            Rel.Action("fix5.reason", "[Fix5] " + Rel.Name(emp) + " idle: " + newReason + (newFix.Length > 0 ? " Fix: " + newFix : ""));
            return true;
        }

        /// <summary>
        /// Game 0.4.8 postfix body: the game passes an EWorkIssue and looks the text up itself, so the text can only be
        /// replaced in the entry it has just stored. Remembers which issue produced the entry (for the severity of the
        /// badges and the doctor) and rewrites it when the issue is the generic "nothing to do".
        /// </summary>
        internal static void AfterSubmit(Employee emp, string issueName, int priority)
        {
            var issues = emp.WorkIssues;
            // The game inserts the new entry behind every entry of the same or higher priority, so it is the last one of its priority.
            Employee.NoWorkReason entry = null;
            if (issues != null)
            {
                for (int i = issues.Count - 1; i >= 0; i--)
                {
                    var e = issues[i];
                    if (e != null && e.Priority == priority) { entry = e; break; }
                }
            }
            if (entry == null)
            {
                Core.WarnOnce("fix5:noentry", "[" + FeatureName + "] SubmitNoWorkReason(" + issueName + ") left no work issue of priority " + priority
                    + " on " + Rel.Name(emp) + ", so its reason cannot be classified or rewritten.");
                return;
            }
            WorkIssueInfo.Remember(entry.Reason, issueName);
            if (issueName != GenericIssue) return;
            string reason = entry.Reason ?? "", fix = entry.Fix ?? "";
            if (!RewriteGeneric(emp, ref reason, ref fix)) return;
            entry.Reason = reason;
            entry.Fix = fix;
        }

        /// <summary>
        /// Extension point for other features: a provider explains why an employee of a role it knows has no work, or returns
        /// false to leave the decision to the next provider and the built-in chemist and cleaner reasons.
        /// </summary>
        internal delegate bool ReasonProvider(Employee emp, out string reason, out string fix);

        private static readonly List<ReasonProvider> _providers = new List<ReasonProvider>();

        /// <summary>Registers a provider once; call it from the feature's Init.</summary>
        internal static void AddProvider(ReasonProvider provider)
        {
            if (provider == null || _providers.Contains(provider)) return;
            _providers.Add(provider);
        }

        /// <summary>The first thing that blocks this employee, or false when the role has nothing more specific than vanilla.</summary>
        internal static bool Explain(Employee emp, out string reason, out string fix)
        {
            reason = ""; fix = "";
            for (int i = 0; i < _providers.Count; i++)
            {
                try { if (_providers[i](emp, out reason, out fix)) return true; }
                catch (Exception e) { Core.Caught("fix5: reason provider " + i, e); reason = ""; fix = ""; }
            }
            Chemist chemist = emp.TryCast<Chemist>();
            if (chemist != null) return ExplainChemist(chemist, out reason, out fix);
            Cleaner cleaner = emp.TryCast<Cleaner>();
            if (cleaner != null) return ExplainCleaner(cleaner, out reason, out fix);
            return false;
        }

        /// <summary>True when somebody other than <paramref name="self"/> uses the station; the employee's own use is not a blocker.</summary>
        private static bool UsedByOther(Il2CppScheduleOne.Management.IUsable usable, NPC self)
        {
            if (usable == null || !usable.IsInUse) return false;
            var npcUser = usable.NPCUserObject;
            var mine = self.NetworkObject;
            return !(npcUser != null && mine != null && npcUser.Pointer == mine.Pointer && usable.PlayerUserObject == null);
        }

        private static bool ExplainChemist(Chemist c, out string reason, out string fix)
        {
            reason = ""; fix = "";
            var cfg = c.configuration;
            if (cfg == null) { Rel.MsgOnce("fix5:nocfg:" + c.GetInstanceID(), "[" + FeatureName + "] " + Rel.Name(c) + " has no configuration."); return false; }

            // Same order as Chemist.TryStartNewTask: ovens, chemistry stations, cauldrons, mixing stations.
            var ovens = cfg.LabOvens;
            if (ovens != null)
            {
                for (int i = 0; i < ovens.Count; i++)
                {
                    var o = ovens[i];
                    if (o == null) continue;
                    if (UsedByOther(o.TryCast<Il2CppScheduleOne.Management.IUsable>(), c)) { reason = "A lab oven is in use."; return true; }
                    if (o.CurrentOperation != null)
                    {
                        if (!o.IsReadyForHarvest()) { reason = "A lab oven is still cooking."; return true; }
                        if (!o.CanOutputSpaceFitCurrentOperation()) { reason = "A lab oven's output is full."; fix = "Empty the oven's output."; return true; }
                    }
                    else if (!o.IsReadyToStart()) { reason = "A lab oven is missing ingredients."; fix = "Fill the oven's input."; return true; }
                }
            }
            foreach (var s in cfg.ChemStations)
            {
                if (s == null) continue;
                if (UsedByOther(s.TryCast<Il2CppScheduleOne.Management.IUsable>(), c)) { reason = "A chemistry station is in use."; return true; }
                if (s.CurrentCookOperation != null) { reason = "A chemistry station is still cooking."; return true; }
                var recipe = (s.Configuration?.TryCast<Il2CppScheduleOne.Management.ChemistryStationConfiguration>())?.Recipe?.SelectedRecipe;
                if (recipe == null) { reason = "A chemistry station has no recipe."; fix = "Pick a recipe in the station's settings."; return true; }
                if (!s.HasIngredientsForRecipe(recipe)) { reason = "A chemistry station is missing ingredients."; fix = "Put the recipe's ingredients into the station."; return true; }
            }
            foreach (var s in cfg.Cauldrons)
            {
                if (s == null) continue;
                switch (s.GetState())
                {
                    case Cauldron.EState.MissingIngredients: reason = "A cauldron is missing ingredients."; fix = "Fill the cauldron's input."; return true;
                    case Cauldron.EState.Cooking: reason = "A cauldron is still cooking."; return true;
                    case Cauldron.EState.OutputFull: reason = "A cauldron's output is full."; fix = "Empty the cauldron or give it a destination."; return true;
                }
            }
            foreach (var s in cfg.MixStations)
            {
                if (s == null) continue;
                var mixCfg = s.Configuration?.TryCast<Il2CppScheduleOne.Management.MixingStationConfiguration>();
                if (!s.CanStartMix()) { reason = "A mixing station cannot start a mix."; fix = "Check the station's ingredients and product."; return true; }
                if (mixCfg != null && s.GetMixQuantity() < mixCfg.StartThrehold.Value)
                {
                    reason = "A mixing station has less than its start threshold.";
                    fix = "Add product or lower the threshold.";
                    return true;
                }
            }
            return false;
        }

        private static bool ExplainCleaner(Cleaner c, out string reason, out string fix)
        {
            reason = ""; fix = "";
            var cfg = c.configuration;
            var bins = cfg?.binItems;
            if (bins == null) { Rel.MsgOnce("fix5:nobins:" + c.GetInstanceID(), "[" + FeatureName + "] " + Rel.Name(c) + " has no bin list."); return false; }
            if (bins.Count == 0) { reason = "No trash cans are assigned to me."; fix = "Assign trash cans with the management clipboard."; return true; }

            float max = 0f;
            for (int i = 0; i < bins.Count; i++)
            {
                var bin = bins[i];
                if (bin?.Container == null) continue;
                max = Math.Max(max, bin.Container.NormalizedTrashLevel);
            }
            reason = "The assigned trash cans are at most " + (int)Math.Round(max * 100f) + "% full.";
            return true;
        }

#if DEBUG
        private static void Dev(string[] args)
        {
            if (!DevConsole.RequireHost("reasons")) return;
            bool submit = args.Length > 0 && args[0].Equals("submit", StringComparison.OrdinalIgnoreCase);
            int n = 0;
            foreach (Employee emp in Rel.Employees())
            {
                if (emp.TryCast<Chemist>() == null && emp.TryCast<Cleaner>() == null) continue;
                n++;
                bool has = Explain(emp, out string r, out string f);
                Core.Log?.Msg("[Dev] [Fix5] " + Rel.Name(emp) + ": " + (has ? r + (f.Length > 0 ? " Fix: " + f : "") : "no specific reason, vanilla text stays"));
                // Goes through the prefix like the game's own idle submit.
                if (submit) SubmitGeneric(emp);
            }
            Core.Log?.Msg("[Dev] [Fix5] " + n + " employee(s). " + new Fix5ClearReasons().Status);
        }

        /// <summary>Submits the generic idle reason in the shape the running game takes (text on 0.4.7, EWorkIssue on 0.4.8).</summary>
        private static void SubmitGeneric(Employee emp)
        {
            MethodInfo m = Awe_Fix5_SubmitNoWorkReason_Patch.FindTarget();
            if (m == null) { Core.Log?.Warning("[Dev] [Fix5] Employee.SubmitNoWorkReason not found in either shape."); return; }
            ParameterInfo[] p = m.GetParameters();
            object issue = p[0].ParameterType == typeof(string) ? VanillaText : Enum.Parse(p[0].ParameterType, GenericIssue);
            object fix = p[1].ParameterType == typeof(string) ? "" : Enum.Parse(p[1].ParameterType, "None");
            m.Invoke(emp, new object[] { issue, fix, 0 });
        }
#endif
    }

    /// <summary>
    /// Employee.SubmitNoWorkReason (Il2CppScheduleOne.Employees/Employee.cs:1663). Game 0.4.7 takes (string reason,
    /// string fix, int priority), 0.4.8 takes (EWorkIssue, EWorkIssueFix, int). The prefix rewrites the text of the first
    /// shape, the postfix rewrites the stored entry of the second.
    /// </summary>
    [HarmonyPatch]
    internal static class Awe_Fix5_SubmitNoWorkReason_Patch
    {
        internal static MethodInfo FindTarget() => GameCompat.FindMethodByShape(typeof(Employee), "SubmitNoWorkReason",
            new[] { "String", "String", "Int32" }, new[] { "EWorkIssue", "EWorkIssueFix", "Int32" });

        private static MethodBase TargetMethod() => FindTarget();

        private static bool Prepare()
        {
            MethodInfo target = FindTarget();
            if (target == null)
            {
                Core.Log?.Warning("[fix5-clear-reasons] Employee.SubmitNoWorkReason has neither the (string, string, int) nor the (EWorkIssue, EWorkIssueFix, int) shape; idle reasons stay as the game words them.");
                return false;
            }
            return ActuallyWorkingEmployees.Compat.NativeMethods.AllowPatch(target);
        }

        // 0.4.7 shape: __args[0] and [1] are the reason and fix text.
        private static void Prefix(Employee __instance, object[] __args)
        {
            if (__args == null || __args.Length < 2 || !(__args[0] is string reason)) return;
            string fix = __args[1] as string;
            if (!Rel.Enter(Fix5ClearReasons.FeatureName)) return;
            try
            {
                Fix5ClearReasons.Rewrite(__instance, ref reason, ref fix);
                __args[0] = reason;
                __args[1] = fix;
            }
            catch (Exception e) { Core.Failed("fix5: SubmitNoWorkReason prefix", e); }
            finally { Rel.Leave(Fix5ClearReasons.FeatureName); }
        }

        // 0.4.8 shape: __args[0] is the EWorkIssue, [2] the priority.
        private static void Postfix(Employee __instance, object[] __args)
        {
            if (__args == null || __args.Length < 3 || __args[0] == null || __args[0] is string) return;
            if (!Rel.Enter(Fix5ClearReasons.FeatureName)) return;
            try { Fix5ClearReasons.AfterSubmit(__instance, __args[0].ToString(), Convert.ToInt32(__args[2])); }
            catch (Exception e) { Core.Failed("fix5: SubmitNoWorkReason postfix", e); }
            finally { Rel.Leave(Fix5ClearReasons.FeatureName); }
        }
    }
}
