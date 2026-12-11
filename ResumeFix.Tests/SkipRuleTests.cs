// Standalone regression test for the "skip what the list already has enough of" rule that the run
// (CraftingListFunctions.ProcessList) and the list preflight (ListPlan) share through
// CraftingListFunctions.HoldsEnough. PlannedCraftsPure is copied VERBATIM from
// Artisan/CraftingList/ResumeFix.cs and HoldsEnoughPure from Artisan/CraftingList/CraftingList.cs.
// They must stay byte-identical to the plugin's code; if you change either there, mirror it here.

using System;
using System.Collections.Generic;
using System.Linq;

internal static class SkipRuleTests
{
    // ---- copied verbatim from Artisan/CraftingList/ResumeFix.cs -------------------------------
    internal static int PlannedCraftsPure(IEnumerable<(uint result, int quantity, bool skipping)> rows, uint item)
        => rows.Where(r => !r.skipping && r.result == item).Sum(r => r.quantity);
    // ---- copied verbatim from Artisan/CraftingList/CraftingList.cs ----------------------------
    internal static bool HoldsEnoughPure(int? consumedByList, int plannedCrafts, int amountResult, int held)
        => (consumedByList ?? plannedCrafts * amountResult) <= held;
    // -------------------------------------------------------------------------------------------

    internal static void Run(ref int passed, ref int failed)
    {
        int p = 0, f = 0;

        void Eq(string label, int expected, int actual)
        {
            if (expected == actual) { Console.WriteLine($"[PASS] {label}: expected={expected}, actual={actual}"); p++; }
            else { Console.WriteLine($"[FAIL] {label}: expected={expected}, actual={actual}"); f++; }
        }

        void Is(string label, bool expected, bool actual) => Eq(label, expected ? 1 : 0, actual ? 1 : 0);

        // Two rows make item 50 (two recipes for it), one row makes item 60, and a row marked Skipping
        // makes 50 too. StartList expands only the rows not marked Skipping, so the plan counts 3 + 4.
        var rows = new (uint result, int quantity, bool skipping)[]
        {
            (50, 3, false),
            (50, 4, false),
            (60, 9, false),
            (50, 5, true),
        };
        Eq("SkipRule planned crafts sum every row making the item", 7, PlannedCraftsPure(rows, 50));
        Eq("SkipRule planned crafts leave out rows marked Skipping", 9, PlannedCraftsPure(rows, 60));
        Eq("SkipRule planned crafts are 0 for an item the list does not make", 0, PlannedCraftsPure(rows, 70));

        // An intermediate the list consumes: the target is what the list consumes, whatever is listed.
        Is("SkipRule consumed 12, held 12 -> skip", true, HoldsEnoughPure(12, 7, 3, 12));
        Is("SkipRule consumed 12, held 11 -> craft", false, HoldsEnoughPure(12, 7, 3, 11));
        // A final product nothing consumes: the target is what the list makes, crafts times yield.
        Is("SkipRule 7 crafts x 3 = 21, held 21 -> skip", true, HoldsEnoughPure(null, 7, 3, 21));
        Is("SkipRule 7 crafts x 3 = 21, held 20 -> craft", false, HoldsEnoughPure(null, 7, 3, 20));

        passed += p;
        failed += f;
    }
}
