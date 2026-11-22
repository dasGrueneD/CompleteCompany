// Skill-Tree, Ast "Firma & Geld" (Team): Gutachter I/II (WIR-1/2), Doppelter Wert (WIR-3), Guter Kurs (WIR-4),
// Stammkunde (WIR-5), Sanfte Quote (WIR-11), Überstunden-Prämie (WIR-12). Kopfgeld/Auftragsbörse (WIR-7/8) stehen in Huntdown/HuntBridge.
// Werte rechnet der Host (Schrott, Quote, Überstunden); Kurs und Shop rechnet jeder PC gleich (Team-Stand ist synchron).

using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Skills
{
    internal static class EconomySkills
    {
        private static bool T(string id) => Skills.Active && Skills.Has(id);

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(RoundManager), nameof(RoundManager.SpawnScrapInLevel)),
                prefix: new HarmonyMethod(typeof(EconomySkills), nameof(ScrapPre)), finalizer: new HarmonyMethod(typeof(EconomySkills), nameof(ScrapFin)));
            h.Patch(AccessTools.Method(typeof(TimeOfDay), nameof(TimeOfDay.SetBuyingRateForDay)), postfix: new HarmonyMethod(typeof(EconomySkills), nameof(Rate)));
            h.Patch(AccessTools.Method(typeof(Terminal), nameof(Terminal.SetItemSales)),
                prefix: new HarmonyMethod(typeof(EconomySkills), nameof(SalesPre)), postfix: new HarmonyMethod(typeof(EconomySkills), nameof(SalesPost)));
            h.Patch(AccessTools.Method(typeof(TimeOfDay), nameof(TimeOfDay.SetNewProfitQuota)),
                prefix: new HarmonyMethod(typeof(EconomySkills), nameof(QuotaPre)), finalizer: new HarmonyMethod(typeof(EconomySkills), nameof(QuotaFin)));
            h.Patch(AccessTools.Method(typeof(TimeOfDay), nameof(TimeOfDay.SyncNewProfitQuotaClientRpc)), prefix: new HarmonyMethod(typeof(EconomySkills), nameof(Overtime)));
            foreach (var id in new[] { "WIR-1", "WIR-2", "WIR-3", "WIR-4", "WIR-5", "WIR-7", "WIR-8", "WIR-11", "WIR-12" })
                SkillLogic.MarkDone(id);
        }

        // ---------- Schrottwert ----------
        private static float savedMult = -1f;

        internal static float ScrapFactor(SelectableLevel lvl)
        {
            float f = T("WIR-2") ? 1.3f : T("WIR-1") ? 1.15f : 1f;
            var tod = TimeOfDay.Instance;
            if (T("WIR-3") && tod != null && tod.timesFulfilledQuota >= 4 && PaidMoon(lvl)) f *= 2f;
            return f;
        }

        public static void ScrapPre(RoundManager __instance)
        {
            savedMult = -1f;
            if (!__instance.IsServer) return;
            float f = ScrapFactor(__instance.currentLevel);
            if (f == 1f) return;
            savedMult = __instance.scrapValueMultiplier;
            __instance.scrapValueMultiplier *= f;
            LethalFlowPlugin.Log.LogInfo($"Skill-Tree: Schrottwert x{f:0.##}");
        }

        public static void ScrapFin(RoundManager __instance)
        {
            if (savedMult >= 0f) __instance.scrapValueMultiplier = savedMult;
            savedMult = -1f;
        }

        // Bezahl-Mond = die Route kostet im Terminal Credits
        internal static bool PaidMoon(SelectableLevel lvl)
        {
            if (lvl == null) return false;
            var t = Object.FindObjectOfType<Terminal>();
            var route = t?.terminalNodes?.allKeywords?.FirstOrDefault(k => k != null && k.word == "route");
            if (route?.compatibleNouns == null) return false;
            foreach (var cn in route.compatibleNouns)
            {
                var n = cn?.result;
                if (n == null || n.itemCost <= 0 || n.terminalOptions == null) continue;
                if (n.terminalOptions.Any(o => o?.result != null && o.result.buyRerouteToMoon == lvl.levelID)) return true;
            }
            return false;
        }

        // ---------- Ankaufskurs ----------
        public static void Rate(TimeOfDay __instance)
        {
            var sor = StartOfRound.Instance;
            if (sor == null || __instance.daysUntilDeadline <= 0 || !T("WIR-4")) return;
            sor.companyBuyingRate = Mathf.Min(1f, sor.companyBuyingRate + 0.15f);
        }

        // ---------- Shop ----------
        private static int[] applied, original;
        internal static bool ShopOn => applied != null;
        internal static int ShopBase => applied != null ? 90 : 100;

        public static void SalesPre(Terminal __instance)
        {
            var a = __instance.itemSalesPercentages;
            if (applied != null && original != null && a != null && a.Length == applied.Length && a.SequenceEqual(applied))
                System.Array.Copy(original, a, a.Length);   // Vanilla soll den echten Stand sehen
            applied = null;
        }

        public static void SalesPost(Terminal __instance)
        {
            var a = __instance.itemSalesPercentages;
            if (a == null || a.Length == 0 || !T("WIR-5")) return;
            original = (int[])a.Clone();
            var items = __instance.buyableItemsList;
            int n = Mathf.Min(items?.Length ?? 0, a.Length);
            bool any = false;
            for (int i = 0; i < n; i++) if (a[i] < 100) { any = true; break; }
            if (!any && n > 0)
            {
                var rnd = new System.Random((StartOfRound.Instance?.randomMapSeed ?? 0) + 91);
                int idx = rnd.Next(0, n);
                int max = Mathf.Clamp(items[idx] != null ? items[idx].highestSalePercentage : 50, 10, 50);
                a[idx] = 100 - rnd.Next(10, max + 1);
            }
            for (int i = 0; i < a.Length; i++) a[i] = Mathf.RoundToInt(a[i] * 0.9f);
            applied = (int[])a.Clone();
        }

        // ---------- Quote & Überstunden ----------
        private static float savedBase = -1f;
        private static bool quotaCall;

        public static void QuotaPre(TimeOfDay __instance)
        {
            savedBase = -1f; quotaCall = false;
            if (!__instance.IsServer) return;
            quotaCall = true;
            if (!T("WIR-11") || __instance.quotaVariables == null) return;
            savedBase = __instance.quotaVariables.baseIncrease;
            __instance.quotaVariables.baseIncrease *= 0.8f;
        }

        public static void QuotaFin(TimeOfDay __instance)
        {
            if (savedBase >= 0f && __instance.quotaVariables != null) __instance.quotaVariables.baseIncrease = savedBase;
            savedBase = -1f; quotaCall = false;
        }

        // Der Host ruft das RPC direkt aus SetNewProfitQuota; nur dieser erste Aufruf wird angepasst (kein doppeltes x1,5).
        public static void Overtime(TimeOfDay __instance, ref int overtimeBonus)
        {
            if (!quotaCall) return;
            quotaCall = false;
            if (T("WIR-12") && overtimeBonus > 0) overtimeBonus = Mathf.RoundToInt(overtimeBonus * 1.5f);
        }
    }
}
