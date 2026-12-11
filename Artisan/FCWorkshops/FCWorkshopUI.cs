using Artisan.CraftingLists;
using Artisan.UI;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Artisan.IPC;
using Artisan.RawInformation;
using ECommons.DalamudServices;
using ECommons.ImGuiMethods;
using Dalamud.Bindings.ImGui;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace Artisan.FCWorkshops
{
    internal static class FCWorkshopUI
    {
        internal static uint SelectedProject = 0;
        internal static CompanyCraftSequence CurrentProject => LuminaSheets.WorkshopSequenceSheet[SelectedProject];
        private static string Search = string.Empty;
        private static int NumberOfLoops = 1;

        // Workshop-created lists must be self-sufficient assuming zero owned items (FC submission
        // drains inventory as the project progresses), so SkipIfEnough+SkipLiteral must both be set
        // to enable ResumeFix protection. Save(true) resets SkipIfEnough to DefaultListSkip and never
        // touches SkipLiteral, so flags must always be (re-)applied AFTER Save(true).
        internal static void EnsureResumeFlags(NewCraftingList list)
        {
            list.SkipIfEnough = true;
            list.SkipLiteral = true;
        }

        internal static void Draw()
        {
            try
            {
                if (NumberOfLoops <= 0)
                    NumberOfLoops = 1;

                Widgets.PageHeader(Dalamud.Interface.FontAwesomeIcon.Industry, CommonStrings.FCWorkshops, WorkshopsStrings.WorkshopIntro);
                DrawPicker();

                if (SelectedProject == 0)
                    return;

                var project = LuminaSheets.WorkshopSequenceSheet[SelectedProject];
                var parts = project.CompanyCraftPart.Where(x => x.RowId > 0).Select(x => x.Value).ToList();
                var totals = Totals(parts.SelectMany(x => x.CompanyCraftProcess).Where(x => x.RowId > 0).Select(x => x.Value));

                ImGui.Spacing();
                DrawSummary(project, parts, totals);

                ImGui.Spacing();
                using (Widgets.Card("fcAllMaterials"))
                {
                    Widgets.SectionHeader(FontAwesomeIcon.Boxes, WorkshopsStrings.AllMaterials);
                    foreach (var (itemId, amount) in totals)
                        MaterialRow(itemId, amount * NumberOfLoops);
                }

                foreach (var part in parts)
                {
                    ImGui.Spacing();
                    DrawPart(part);
                }
            }
            catch (Exception ex)
            {
                Svc.Log.Error(ex, "FC Workshops tab");
            }
        }

        /// <summary>What a set of phases needs in total, by item.</summary>
        private static Dictionary<uint, int> Totals(IEnumerable<CompanyCraftProcess> phases)
        {
            var totals = new Dictionary<uint, int>();
            foreach (var supply in phases.SelectMany(x => x.SupplyItems()).Where(x => x.SupplyItem.RowId > 0))
            {
                var itemId = LuminaSheets.WorkshopSupplyItemSheet[supply.SupplyItem.RowId].Item.RowId;
                totals[itemId] = totals.GetValueOrDefault(itemId) + supply.SetQuantity * supply.SetsRequired;
            }
            return totals;
        }

        /// <summary>The intro, the project dropdown (with its own search) and how many times to build it.</summary>
        private static void DrawPicker()
        {
            using var card = Widgets.Card("fcPicker");

            var gap = ImGui.GetStyle().ItemSpacing.X;
            var loopsWidth = Theme.Px(110f);
            var loopsLabel = ImGui.CalcTextSize(WorkshopsStrings.NumberOfTimes2).X;
            var comboWidth = MathF.Max(Theme.Px(200f), ImGui.GetContentRegionAvail().X - loopsWidth - loopsLabel - gap * 2f);

            var preview = SelectedProject != 0
                ? LuminaSheets.WorkshopSequenceSheet[SelectedProject].ResultItem.Localized().Name.ToString()
                : WorkshopsStrings.SelectAProject;

            ImGui.SetNextItemWidth(comboWidth);
            using (ImRaii.PushColor(ImGuiCol.Text, Theme.TextMuted, SelectedProject == 0))
            using (var combo = ImRaii.Combo("###Workshop Project", preview, ImGuiComboFlags.HeightLarge))
            {
                if (combo)
                {
                    using var text = ImRaii.PushColor(ImGuiCol.Text, Theme.Text);
                    Widgets.SearchBox("###ProjectSearch", CommonStrings.Search, ref Search, ImGui.GetContentRegionAvail().X, 100, ImGui.IsWindowAppearing());
                    ImGui.Spacing();

                    foreach (var option in LuminaSheets.WorkshopSequenceSheet.Values
                                 .Where(x => x.RowId > 0 && x.ResultItem.RowId != 0)
                                 .Where(x => x.ResultItem.Localized().Name.ToString().Contains(Search, StringComparison.CurrentCultureIgnoreCase)))
                    {
                        if (ImGui.Selectable($"{option.ResultItem.Localized().Name}###project{option.RowId}", option.RowId == SelectedProject))
                            SelectedProject = option.RowId;
                    }
                }
            }

            ImGui.SameLine(0, gap);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(WorkshopsStrings.NumberOfTimes2);
            ImGui.SameLine(0, gap);
            ImGui.SetNextItemWidth(loopsWidth);
            ImGui.InputInt("###LoopProject", ref NumberOfLoops);
        }

        /// <summary>The project at a glance: what it is, how big it is, how much of it is already covered, and the buttons to make a list of all of it.</summary>
        private static void DrawSummary(CompanyCraftSequence project, List<CompanyCraftPart> parts, Dictionary<uint, int> totals)
        {
            using var card = Widgets.Card("fcSummary");

            var item = project.ResultItem.Localized();
            var iconTask = P.Icons.TryLoadIconAsync(item.Icon);
            var iconSize = Theme.Row(40f, Theme.TextLines(2));
            if (iconTask.IsCompletedSuccessfully && iconTask.Result is { } icon)
            {
                ImGui.Image(icon.Handle, new Vector2(iconSize));
                ImGui.SameLine(0, Theme.Px(Theme.Space.Md));
            }

            using (ImRaii.Group())
            {
                ImGui.TextUnformatted(item.Name.ToString());
                var phases = parts.Sum(x => x.CompanyCraftProcess.Count(p => p.RowId > 0));
                Widgets.Badge($"{WorkshopsStrings.NumberOfParts} {parts.Count}", Theme.Info);
                ImGui.SameLine(0, Theme.Px(Theme.Space.Xs));
                Widgets.Badge($"{WorkshopsStrings.TotalNumberOfPhases} {phases}", Theme.Info);
                if (NumberOfLoops > 1)
                {
                    ImGui.SameLine(0, Theme.Px(Theme.Space.Xs));
                    Widgets.Badge($"×{NumberOfLoops}");
                }
            }

            // How many of the materials are already in hand, split by where they are
            int inInventory = 0, withRetainers = 0;
            foreach (var (itemId, amount) in totals)
            {
                var need = amount * NumberOfLoops;
                var have = CraftingListUI.NumberOfIngredient(itemId);
                if (have >= need) inInventory++;
                else if (RetainerInfo.ATools && have + RetainerInfo.GetRetainerItemCount(itemId) >= need) withRetainers++;
            }

            ImGui.Spacing();
            ImGui.TextUnformatted(string.Format(WorkshopsStrings.XOfYMaterialsReady, inInventory + withRetainers, totals.Count));
            var pos = ImGui.GetCursorScreenPos();
            var size = new Vector2(ImGui.GetContentRegionAvail().X, Theme.Px(8f));
            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(pos, pos + size, Theme.U32(Theme.Input), size.Y / 2f);
            if (totals.Count > 0)
            {
                draw.PushClipRect(pos, pos + size, true);
                var inventoryWidth = size.X * inInventory / totals.Count;
                var retainerWidth = size.X * withRetainers / totals.Count;
                if (inventoryWidth > 0f)
                    draw.AddRectFilled(pos, pos + new Vector2(inventoryWidth, size.Y), Theme.U32(Theme.Success));
                if (retainerWidth > 0f)
                    draw.AddRectFilled(pos + new Vector2(inventoryWidth, 0), pos + new Vector2(inventoryWidth + retainerWidth, size.Y), Theme.U32(Theme.Warning));
                draw.PopClipRect();
            }
            ImGui.Dummy(size);
            ImGui.Spacing();

            CreateButtons("project", WorkshopsStrings.CreateCraftingListForThisProject, WorkshopsStrings.CreateCraftingListForThisProjectIncluding,
                precrafts => CreateProjectList(project, precrafts));
            AppendButtons("project", (target, precrafts) => BuildProjectList(project, NumberOfLoops, precrafts, target));
            ButtonPair("projectPreset", "Save as Workshop Preset", "Save as Workshop Preset (Including pre-crafts)", precrafts =>
            {
                var name = $"{project.ResultItem.Localized().Name} x{NumberOfLoops}{(precrafts ? " (pre-crafts)" : "")}";
                P.WorkshopPresets.Add(new WorkshopPreset { Name = name, SequenceRowId = project.RowId, Loops = NumberOfLoops, IncludePrecraft = precrafts });
                Notify.Info("Workshop preset saved.");
            });
        }

        /// <summary>One part of the project, folded away until opened: what the part needs in total, then each of its phases.</summary>
        private static void DrawPart(CompanyCraftPart part)
        {
            var partName = part.CompanyCraftType.Localized().Name.ToString();
            using var card = Widgets.CollapsibleCard($"fcPart{part.RowId}", FontAwesomeIcon.PuzzlePiece, partName);
            if (!card.Open)
                return;

            using var id = ImRaii.PushId((int)part.RowId);
            var phases = part.CompanyCraftProcess.Where(x => x.RowId > 0).Select(x => x.Value).ToList();

            Widgets.Badge($"{WorkshopsStrings.NumberOfPhases} {phases.Count}", Theme.Info);
            ImGui.Spacing();

            Widgets.GroupLabel(WorkshopsStrings.AllMaterials);
            foreach (var (itemId, amount) in Totals(phases))
                MaterialRow(itemId, amount * NumberOfLoops);

            ImGui.Spacing();
            CreateButtons("part", WorkshopsStrings.CreateCraftingListForThisPart, WorkshopsStrings.CreateCraftingListForThisPartIncluding,
                precrafts => CreatePartList(part, partName, precrafts));
            AppendButtons("part", (target, precrafts) => CreatePartList(part, partName, precrafts, target));

            for (var i = 0; i < phases.Count; i++)
            {
                var phase = phases[i];
                var phaseNumber = i + 1;
                using var phaseId = ImRaii.PushId(i);

                ImGui.Spacing();
                ImGui.Spacing();
                Widgets.GroupLabel(string.Format(WorkshopsStrings.XPhaseX, partName, phaseNumber));
                foreach (var supply in phase.SupplyItems().Where(x => x.SupplyItem.RowId > 0))
                {
                    var itemId = LuminaSheets.WorkshopSupplyItemSheet[supply.SupplyItem.RowId].Item.RowId;
                    MaterialRow(itemId, supply.SetQuantity * supply.SetsRequired * NumberOfLoops, (supply.SetQuantity, supply.SetsRequired * NumberOfLoops));
                }

                ImGui.Spacing();
                CreateButtons("phase", WorkshopsStrings.CreateCraftingListForThisPhase, WorkshopsStrings.CreateCraftingListForThisPhaseIncluding,
                    precrafts => CreatePhaseList(phase, partName, phaseNumber, precrafts));
                AppendButtons("phase", (target, precrafts) => CreatePhaseList(phase, partName, phaseNumber, precrafts, target));
            }
        }

        /// <summary>The pair of "make a list" buttons.</summary>
        private static void CreateButtons(string id, string label, string labelWithPrecrafts, Action<bool> create) =>
            ButtonPair(id, label, labelWithPrecrafts, precrafts =>
            {
                Notify.Info(WorkshopsStrings.CreatingListPleaseWait);
                Task.Run(() => create(precrafts)).ContinueWith(_ => Notify.Success(CommonStrings.FCWorkshopListCreated));
            });

        /// <summary>
        ///     The pair of "append to the selected list" buttons, so several parts or phases (e.g. stern and hull)
        ///     end up in one list. Disabled until a list is selected in the Crafting Lists tab.
        /// </summary>
        private static void AppendButtons(string id, Action<NewCraftingList, bool> append)
        {
            var noList = CraftingListUI.selectedList.ID == 0;
            using (ImRaii.Disabled(noList))
                ButtonPair($"{id}Append", "Append to selected list", "Append to selected list (Including pre-crafts)", precrafts => RunAppend(append, precrafts));
            if (noList && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Right-click a list in the Crafting Lists tab to select it first.");
        }

        private static void RunAppend(Action<NewCraftingList, bool> append, bool includePrecraft)
        {
            var target = CraftingListUI.selectedList;
            var wasEmpty = target.Recipes.Count == 0;
            Notify.Info("Appending to list. Please wait.");
            Task.Run(() =>
            {
                append(target, includePrecraft);
                // A fresh FC list needs SkipIfEnough+SkipLiteral (ResumeFix relies on it);
                // an already-populated list keeps whatever flags the user set.
                if (wasEmpty)
                    EnsureResumeFlags(target);
                P.Config.Save();
            }).ContinueWith(_ => Notify.Success("Appended to selected list"));
        }

        /// <summary>Two buttons, without and with pre-crafts, side by side when there is room and stacked when there isn't.</summary>
        private static void ButtonPair(string id, string label, string labelWithPrecrafts, Action<bool> onClick)
        {
            var gap = ImGui.GetStyle().ItemSpacing.X;
            var avail = ImGui.GetContentRegionAvail().X;
            var pad = ImGui.GetStyle().FramePadding.X * 2f;
            var sideBySide = ImGui.CalcTextSize(label).X + ImGui.CalcTextSize(labelWithPrecrafts).X + pad * 2f + gap <= avail;
            var width = sideBySide ? (avail - gap) / 2f : avail;

            if (ImGui.Button($"{label}###{id}False", new Vector2(width, 0)))
                onClick(false);
            if (sideBySide) ImGui.SameLine(0, gap);
            if (ImGui.Button($"{labelWithPrecrafts}###{id}True", new Vector2(width, 0)))
                onClick(true);
        }

        /// <summary>
        ///     One material on one line: icon and name on the left, how many are held against how many are
        ///     needed on the right, with a bar. The strip down the left edge says where it stands: green when
        ///     the inventory covers it, amber when retainers make up the difference, red when it is short.
        /// </summary>
        /// <param name="sets">For a phase, how the amount is handed in: this many per set, this many sets.</param>
        private static void MaterialRow(uint itemId, int need, (int Quantity, int Sets)? sets = null)
        {
            var item = LuminaSheets.ItemSheet[itemId];
            var have = CraftingListUI.NumberOfIngredient(itemId);
            var retainer = RetainerInfo.ATools ? RetainerInfo.GetRetainerItemCount(itemId) : 0;
            var state = have >= need ? Theme.Success : have + retainer >= need ? Theme.Warning : Theme.Danger;

            var line = ImGui.GetTextLineHeight();
            var size = new Vector2(ImGui.GetContentRegionAvail().X, line + Theme.Px(Theme.Space.Sm) * 2f);
            var pos = ImGui.GetCursorScreenPos();
            ImGui.Dummy(size);
            var hovered = ImGui.IsItemHovered();

            var draw = ImGui.GetWindowDrawList();
            var rounding = Theme.Px(Theme.Radius.Sm);
            if (hovered)
                draw.AddRectFilled(pos, pos + size, Theme.U32(Theme.SurfaceHover), rounding);
            draw.AddRectFilled(pos + new Vector2(0, Theme.Px(4f)), pos + new Vector2(Theme.Px(3f), size.Y - Theme.Px(4f)), Theme.U32(state), Theme.Px(1.5f));

            var textY = pos.Y + (size.Y - line) / 2f;
            var gap = Theme.Px(Theme.Space.Sm);

            // Right: have / need over a bar, with what the retainers hold before it
            var right = pos.X + size.X - gap;
            var barWidth = Theme.Px(90f);
            var counts = $"{have} / {need}";
            var countsWidth = ImGui.CalcTextSize(counts).X;
            var barPos = new Vector2(right - barWidth, pos.Y + size.Y - Theme.Px(5f));
            var barSize = new Vector2(barWidth, Theme.Px(3f));
            draw.AddRectFilled(barPos, barPos + barSize, Theme.U32(Theme.Input), barSize.Y / 2f);
            if (need > 0)
            {
                draw.PushClipRect(barPos, barPos + barSize, true);
                var inventoryWidth = barWidth * Math.Clamp(have / (float)need, 0f, 1f);
                var retainerWidth = barWidth * Math.Clamp(retainer / (float)need, 0f, 1f);
                if (inventoryWidth > 0f)
                    draw.AddRectFilled(barPos, barPos + new Vector2(inventoryWidth, barSize.Y), Theme.U32(Theme.Success));
                if (retainerWidth > 0f)
                    draw.AddRectFilled(barPos + new Vector2(inventoryWidth, 0), barPos + new Vector2(inventoryWidth + retainerWidth, barSize.Y), Theme.U32(Theme.Warning));
                draw.PopClipRect();
            }
            draw.AddText(new Vector2(right - countsWidth, textY - Theme.Px(2f)), Theme.U32(have >= need ? Theme.Success : Theme.Text), counts);

            var leftLimit = right - MathF.Max(barWidth, countsWidth) - gap * 2f;
            if (retainer > 0)
            {
                var extra = $"+{retainer}";
                leftLimit -= ImGui.CalcTextSize(extra).X;
                draw.AddText(new Vector2(leftLimit, textY - Theme.Px(2f)), Theme.U32(Theme.Warning), extra);
                var bell = FontAwesomeIcon.ConciergeBell.ToIconString();
                using (ImRaii.PushFont(UiBuilder.IconFont))
                {
                    var g = ImGui.CalcTextSize(bell);
                    leftLimit -= g.X + Theme.Px(3f);
                    draw.AddText(new Vector2(leftLimit, pos.Y + (size.Y - g.Y) / 2f - Theme.Px(2f)), Theme.U32(Theme.Warning), bell);
                }
                leftLimit -= gap * 2f;
            }

            if (sets is { } s)
            {
                var setText = $"{s.Quantity} × {s.Sets}";
                leftLimit -= ImGui.CalcTextSize(setText).X;
                draw.AddText(new Vector2(leftLimit, textY), Theme.U32(Theme.TextMuted), setText);
                leftLimit -= gap * 2f;
            }

            // Left: icon and name, clipped short of the numbers
            var x = pos.X + Theme.Px(3f) + gap;
            var iconTask = P.Icons.TryLoadIconAsync(item.Icon);
            if (iconTask.IsCompletedSuccessfully && iconTask.Result is { } icon)
                draw.AddImage(icon.Handle, new Vector2(x, textY), new Vector2(x + line, textY + line));
            x += line + gap;
            draw.PushClipRect(new Vector2(x, pos.Y), new Vector2(MathF.Max(x, leftLimit), pos.Y + size.Y), true);
            draw.AddText(new Vector2(x, textY), Theme.U32(Theme.Text), item.Name.ToString());
            draw.PopClipRect();

            if (!hovered)
                return;

            using var tt = ImRaii.Tooltip();
            ImGui.TextUnformatted(item.Name.ToString());
            ImGui.Separator();
            if (sets is { } set)
            {
                ImGui.TextUnformatted($"{WorkshopsStrings.SetQuantity}: {set.Quantity}");
                ImGui.TextUnformatted($"{WorkshopsStrings.SetsRequired}: {set.Sets}");
            }
            ImGui.TextUnformatted($"{WorkshopsStrings.TotalRequired}: {need}");
            ImGui.TextUnformatted($"{CommonStrings.Inventory}: {have}");
            if (RetainerInfo.ATools)
                ImGui.TextUnformatted($"{CommonStrings.Retainers}: {retainer}");
        }

        private static void CreatePartList(CompanyCraftPart value, string partNum, bool includePrecraft, NewCraftingList? existingList = null)
        {
            if (existingList == null)
            {
                existingList = new NewCraftingList();
                existingList.Name = $"{CurrentProject.ResultItem.Localized().Name.ToString()} - Part {partNum} x{NumberOfLoops}";
                existingList.SetID();
                existingList.Save(true);
                EnsureResumeFlags(existingList);
            }

            var phaseNum = 1;
            foreach (var phase in value.CompanyCraftProcess.Where(x => x.RowId > 0))
            {
                CreatePhaseList(phase.Value!, partNum, phaseNum, includePrecraft, existingList);
                phaseNum++;
            }
        }

        private static void CreateProjectList(CompanyCraftSequence value, bool includePrecraft)
        {
            NewCraftingList existingList = new NewCraftingList();
            existingList.Name = $"{CurrentProject.ResultItem.Localized().Name.ToString()} x{NumberOfLoops}";
            existingList.SetID();
            existingList.Save(true);
            EnsureResumeFlags(existingList);

            foreach (var part in value.CompanyCraftPart.Where(x => x.RowId > 0))
            {
                string partNum = part.Value.CompanyCraftType.Localized().Name.ToString();
                var phaseNum = 1;
                foreach (var phase in part.Value.CompanyCraftProcess.Where(x => x.RowId > 0))
                {
                    CreatePhaseList(phase.Value!, partNum, phaseNum, includePrecraft, existingList);
                    phaseNum++;
                }

            }
        }

        public static void CreatePhaseList(CompanyCraftProcess value, string partNum, int phaseNum, bool includePrecraft, NewCraftingList? existingList = null, CompanyCraftSequence? projectOverride = null)
        {
            if (existingList == null)
            {
                existingList = new NewCraftingList();
                if (projectOverride != null)
                {
                    existingList.Name = $"{projectOverride.Value.ResultItem.Localized().Name.ToString()} - {partNum}, Phase {phaseNum} x{NumberOfLoops}";
                }
                else
                {
                    existingList.Name = $"{CurrentProject.ResultItem.Localized().Name.ToString()} - {partNum}, Phase {phaseNum} x{NumberOfLoops}";
                }
                existingList.SetID();
                existingList.Save(true);
                EnsureResumeFlags(existingList);
            }

            AddPhaseRecipesToList(value, NumberOfLoops, includePrecraft, existingList);

            P.Config.Save();
        }

        // Merges `crafts` (CRAFT units, i.e. how many times recipeId must run) into `target.Recipes`,
        // keyed by the recipe's RESULT ITEM rather than its recipe row id. This collapses the
        // multi-job recipe split (root cause #2: the same item resolved to two different recipe
        // rows by different callers) and merges demand across appended parts/phases/projects into
        // a single canonical row per item.
        //
        // Row-matching mirrors WorkshopExplosion.MergeByResultItemPure verbatim (see that method's
        // comment) so the merge-key decision is unit-tested without Lumina.
        private static void AddOrMergeByResultItem(NewCraftingList target, uint recipeId, uint resultItemId, int crafts)
        {
            foreach (var row in target.Recipes)
            {
                if (LuminaSheets.RecipeSheet.TryGetValue(row.ID, out var rowRecipe) && rowRecipe.ItemResult.RowId == resultItemId)
                {
                    row.Quantity += crafts;
                    return;
                }
            }

            target.Recipes.Add(new ListItem()
            {
                ID = recipeId,
                Quantity = crafts,
                ListItemOptions = new ListItemOptions()
            });
        }

        // Builds the FC-workshop list for one phase, assuming ZERO owned inventory (FC submission
        // drains inventory as the project progresses, so the list must be self-sufficient from
        // scratch). Replaces the old per-submit-item AddAllSubcrafts recursion (which could
        // under-list a shared intermediate consumed by multiple submit items, and split a
        // multi-job intermediate across two recipe rows) with WorkshopExplosion.ExplodePure, a
        // single canonical-recipe topological pass over the whole submitted-items demand.
        public static void AddPhaseRecipesToList(CompanyCraftProcess value, int loops, bool includePrecraft, NewCraftingList target)
        {
            // submitItems: itemId -> demand in ITEM units, summed across supply-item rows that
            // resolve to the same item. Only items with a canonical recipe are kept (raw materials
            // are submitted straight to the workshop with no recipe to explode/add).
            var submitItems = new Dictionary<uint, int>();
            foreach (var item in value.SupplyItems().Where(x => x.SupplyItem.RowId > 0))
            {
                var timesToAdd = item.SetsRequired * item.SetQuantity * loops;
                if (!LuminaSheets.WorkshopSupplyItemSheet.TryGetValue(item.SupplyItem.RowId, out var supplyItem))
                {
                    // Genuine data anomaly: a supply-item row that doesn't resolve. The list-level
                    // audit can't see a dropped submit item, so surface it here.
                    Svc.Log.Warning($"AddPhaseRecipesToList: dropping submit of {timesToAdd} — supply item {item.SupplyItem.RowId} not found in WorkshopSupplyItemSheet");
                    continue;
                }

                var supplyItemID = supplyItem.Item.Value.RowId;
                if (CraftingListHelpers.GetIngredientRecipe(supplyItemID) == null)
                {
                    // Normally a raw material submitted straight to the workshop (no recipe to craft).
                    Svc.Log.Debug($"AddPhaseRecipesToList: submit item {supplyItemID} has no recipe — treated as raw, not added to the craft list");
                    continue;
                }

                submitItems[supplyItemID] = (submitItems.TryGetValue(supplyItemID, out var existing) ? existing : 0) + timesToAdd;
            }

            int totalCrafts;
            if (includePrecraft)
            {
                var crafts = WorkshopExplosion.ExplodePure(submitItems, WorkshopExplosion.BuildRecipeGraphDelegate());
                totalCrafts = crafts.Sum(x => x.crafts);
                foreach (var (recipeId, craftCount) in crafts)
                {
                    if (!LuminaSheets.RecipeSheet.TryGetValue(recipeId, out var recipe))
                    {
                        Svc.Log.Warning($"AddPhaseRecipesToList: dropping {craftCount} craft(s) — recipe {recipeId} from ExplodePure not found in RecipeSheet");
                        continue;
                    }

                    AddOrMergeByResultItem(target, recipeId, recipe.ItemResult.RowId, craftCount);
                }
            }
            else
            {
                totalCrafts = 0;
                foreach (var (itemId, itemCount) in submitItems)
                {
                    var recipe = CraftingListHelpers.GetIngredientRecipe(itemId);
                    if (recipe == null)
                        continue;

                    var craftCount = (int)Math.Ceiling((double)itemCount / Math.Max(1, (int)recipe.Value.AmountResult));
                    totalCrafts += craftCount;
                    AddOrMergeByResultItem(target, recipe.Value.RowId, itemId, craftCount);
                }
            }

            Svc.Log.Debug($"AddPhaseRecipesToList: {submitItems.Count} submit item(s), includePrecraft={includePrecraft}, {totalCrafts} craft(s) emitted");
        }

        public static NewCraftingList BuildProjectList(CompanyCraftSequence project, int loops, bool includePrecraft, NewCraftingList? target)
        {
            if (target == null)
            {
                target = new NewCraftingList();
                target.Name = $"{project.ResultItem.Value.Name} x{loops}";
                target.SetID();
            }

            foreach (var part in project.CompanyCraftPart.Where(x => x.RowId > 0).Select(x => x.Value))
            {
                foreach (var phase in part.CompanyCraftProcess.Where(x => x.RowId > 0))
                {
                    AddPhaseRecipesToList(phase.Value!, loops, includePrecraft, target);
                }
            }

            return target;
        }
    }
}
