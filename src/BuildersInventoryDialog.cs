using System;
using System.Collections.Generic;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace BuildersInventory
{
    // The builder's panel. Parks right-middle, alongside the vanilla inventory. Every
    // tracked container is a persistent tab; in-range vs out-of-range is a per-tab state,
    // not a filter. The active tab's container is opened/synced only while in range.
    //
    // Transfers reuse the server-side handlers a chest uses:
    //   open  -> SendBlockEntityPacket(pos, 1000) + SendPacketClient(inv.Open(player))
    //   move  -> slot grid packet -> SendBlockEntityPacket(pos, packet)
    //   close -> CloseInventoryAndSync(inv) + SendBlockEntityPacket(pos, 1001)
    public class BuildersInventoryDialog : GuiDialog
    {
        private const int OpenPacketId = 1000;
        private const int ClosePacketId = 1001;
        private const string ComposerName = "buildersinventory-main";

        private readonly BuildersInventoryModSystem mod;

        // Snapshot of the tracked container set (order = tag order). One tab each.
        private List<BlockPos> tabs = new();
        private int activeIndex;

        // The container currently opened/synced; non-null only when the active tab is
        // in range. openInventory drives the slot grid.
        private BlockPos? openPos;
        private IInventory? openInventory;
        // The container's lock flags before we tightened them, restored on close.
        private bool prevPutLocked, prevTakeLocked;

        // Debounced movement recompute + skip-recompose-when-unchanged.
        private double secondsSinceRangeCheck;
        private Vec3d? lastRangeCheckPos;
        private string lastViewSignature = "";

        public override string ToggleKeyCombinationCode => BuildersInventoryModSystem.OpenHotkey;

        // Respect Immersive Mouse Mode: don't release the cursor / steal mouse-look.
        public override bool PrefersUngrabbedMouse => false;

        public BuildersInventoryDialog(ICoreClientAPI capi, BuildersInventoryModSystem mod) : base(capi)
        {
            this.mod = mod;
        }

        // Block opening while in combat; the mod's health watcher closes it if damage
        // is taken while already open.
        public override bool TryOpen(bool withFocus)
        {
            if (mod.CombatBlocksAccess)
            {
                capi.ShowChatMessage("[Builder's Inventory] Can't open the panel while in combat.");
                return false;
            }
            return base.TryOpen(withFocus);
        }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            tabs = new List<BlockPos>();
            activeIndex = 0;
            lastViewSignature = "";
            secondsSinceRangeCheck = 0;
            lastRangeCheckPos = capi.World.Player?.Entity?.Pos.XYZ;
            Reconcile();
        }

        public override void OnGuiClosed()
        {
            CloseActiveContainer();
            SingleComposer?.Dispose();
            base.OnGuiClosed();
        }

        public void OnTagsChanged() => Reconcile();

        // Walking in/out of a container's cylinder flips its tab state. Debounced so
        // it's near-free while standing still.
        public override void OnRenderGUI(float deltaTime)
        {
            base.OnRenderGUI(deltaTime);

            secondsSinceRangeCheck += deltaTime;
            if (secondsSinceRangeCheck < 0.25) return;
            secondsSinceRangeCheck = 0;

            var pos = capi.World.Player?.Entity?.Pos.XYZ;
            if (pos == null) return;
            if (lastRangeCheckPos != null && pos.DistanceTo(lastRangeCheckPos) <= 0.5) return;
            lastRangeCheckPos = pos;
            Reconcile();
        }

        // Reconcile the panel with the current tracked set, active tab, and range states.
        // Opens/closes the active container's sync only when it changes, and recomposes
        // only when the visible state changed.
        private void Reconcile()
        {
            BlockPos? previouslyActive = (activeIndex >= 0 && activeIndex < tabs.Count) ? tabs[activeIndex] : null;
            tabs = new List<BlockPos>(mod.TaggedContainers);

            if (tabs.Count == 0)
            {
                CloseActiveContainer();
                activeIndex = 0;
                RecomposeIfChanged();
                return;
            }

            activeIndex = previouslyActive != null ? tabs.FindIndex(pos => pos.Equals(previouslyActive)) : -1;
            if (activeIndex < 0) activeIndex = 0;

            var activePos = tabs[activeIndex];
            bool shouldSync = mod.IsInRange(activePos)
                && capi.World.BlockAccessor.GetBlockEntity(activePos) is IBlockEntityContainer;

            if (shouldSync)
            {
                if (openPos == null || !openPos.Equals(activePos))
                {
                    CloseActiveContainer();
                    OpenSync(activePos);
                }
            }
            else if (openPos != null)
            {
                CloseActiveContainer();
            }

            RecomposeIfChanged();
        }

        private void OpenSync(BlockPos pos)
        {
            if (capi.World.BlockAccessor.GetBlockEntity(pos) is not IBlockEntityContainer container) return;
            openPos = pos;
            openInventory = container.Inventory;
            capi.Network.SendPacketClient(openInventory.Open(capi.World.Player));
            capi.Network.SendBlockEntityPacket(openPos, OpenPacketId);

            // Only ever tighten the direction locks, so an already-locked container (e.g.
            // a retrieve-only barrel) stays locked. Capture first: the chest's code never
            // resets TakeLocked, so close() must restore it exactly.
            prevPutLocked = openInventory.PutLocked;
            prevTakeLocked = openInventory.TakeLocked;
            // Setters live on InventoryBase, not the IInventory interface.
            if (openInventory is InventoryBase inventory)
            {
                if (!mod.Config.AllowPut) inventory.PutLocked = true;
                if (!mod.Config.AllowTake) inventory.TakeLocked = true;
            }
        }

        private void CloseActiveContainer()
        {
            if (openPos == null) return;
            // Close on our client too: the lid animation is driven by the client-side
            // inventory-closed event (OnInvClosed -> CloseLid), not the server packet.
            if (openInventory != null)
            {
                if (openInventory is InventoryBase inventory)
                {
                    inventory.PutLocked = prevPutLocked;
                    inventory.TakeLocked = prevTakeLocked;
                }
                capi.World.Player.InventoryManager.CloseInventoryAndSync(openInventory);
            }
            capi.Network.SendBlockEntityPacket(openPos, ClosePacketId);
            openPos = null;
            openInventory = null;
        }

        private void OnTabToggled(int index)
        {
            if (index == activeIndex)
            {
                // Re-press: clicking the active tab would otherwise toggle it off.
                SingleComposer?.GetToggleButton(TabKey(index))?.SetValue(true);
                return;
            }
            activeIndex = index;
            Reconcile();
        }

        private static string TabKey(int i) => "tab-" + i;

        // Recompose only when the visible state actually changed.
        private void RecomposeIfChanged()
        {
            var signature = BuildViewSignature();
            if (signature == lastViewSignature) return;
            lastViewSignature = signature;
            Compose();
        }

        private string BuildViewSignature()
        {
            var sb = new StringBuilder();
            sb.Append(activeIndex).Append(openInventory != null ? 'S' : '_').Append('/');
            foreach (var pos in tabs)
                sb.Append(pos).Append(mod.IsInRange(pos) ? '1' : '0').Append('|');
            return sb.ToString();
        }

        // Each tab unit = a fixed-width number toggle with an untrack (x) button on its
        // right edge, same height, spaced apart by UnitGap. Fixed-width toggle buttons
        // (not the built-in horizontal-tabs element, which sizes to text ink width) keep
        // equal width and carry their own font, so out-of-range tabs can be greyed.
        private const double TabW = 34, TabH = 24, TabY = 25;
        private const double XW = 16, InnerGap = 1, UnitGap = 8;
        private const double UnitStride = TabW + InnerGap + XW + UnitGap;
        private const double ContentY = 55;

        private void Compose()
        {
            if (tabs.Count == 0)
            {
                ComposeMessage("No containers tracked.\nLook at a chest and press N to track it.");
                return;
            }

            var whiteFont = CairoFont.WhiteSmallText();
            var greyFont = CairoFont.WhiteSmallText().WithColor(new double[] { 0.55, 0.55, 0.55, 1 });

            var tabBounds = new ElementBounds[tabs.Count];
            var untrackBounds = new ElementBounds[tabs.Count];
            for (int i = 0; i < tabs.Count; i++)
            {
                tabBounds[i] = ElementBounds.Fixed(i * UnitStride, TabY, TabW, TabH);
                untrackBounds[i] = ElementBounds.Fixed(i * UnitStride + TabW + InnerGap, TabY, XW, TabH);
            }

            ElementBounds contentBounds;
            bool synced = openInventory != null;
            int cols = 0;
            if (synced)
            {
                int count = Math.Max(1, openInventory!.Count);
                cols = Math.Min(count, 6);
                int rows = (int)Math.Ceiling(count / (double)cols);
                double pad = GuiElementItemSlotGridBase.unscaledSlotPadding;
                contentBounds = ElementStdBounds.SlotGrid(EnumDialogArea.None, pad, ContentY, cols, rows);
            }
            else
            {
                contentBounds = ElementBounds.Fixed(0, ContentY + 3, 260, 50);
            }

            var children = new List<ElementBounds>(tabBounds);
            children.AddRange(untrackBounds);
            children.Add(contentBounds);

            var composer = NewComposer(FitToChildrenBackground(children));

            for (int i = 0; i < tabs.Count; i++)
            {
                var tabFont = mod.IsInRange(tabs[i]) ? whiteFont : greyFont;
                int index = i;
                var untrackPos = tabs[i]; // capture the position value, not the loop index
                composer.AddToggleButton((i + 1).ToString(), tabFont, _ => OnTabToggled(index), tabBounds[i], TabKey(i));
                composer.AddSmallButton("x", () => { mod.RemoveTag(untrackPos); return true; },
                    untrackBounds[i], EnumButtonStyle.Small, "untrack-" + i);
            }

            if (synced)
                composer.AddItemSlotGrid(openInventory, SendInvPacket, cols, contentBounds, "slotgrid");
            else
                composer.AddStaticText(
                    $"Container {activeIndex + 1} is out of range.\nMove closer to open it.",
                    whiteFont, contentBounds);

            SingleComposer = composer.Compose();
            for (int i = 0; i < tabs.Count; i++)
                SingleComposer.GetToggleButton(TabKey(i))?.SetValue(i == activeIndex);
        }

        private void ComposeMessage(string text)
        {
            openPos = null;
            openInventory = null;
            var textBounds = ElementBounds.Fixed(0, 30, 280, 40);
            SingleComposer = NewComposer(FitToChildrenBackground(new List<ElementBounds> { textBounds }))
                .AddStaticText(text, CairoFont.WhiteSmallText(), textBounds)
                .Compose();
        }

        private GuiComposer NewComposer(ElementBounds bgBounds) =>
            capi.Gui.CreateCompo(ComposerName, DialogBounds())
                .AddShadedDialogBG(bgBounds)
                .AddDialogTitleBar("Builder's Inventory", () => TryClose());

        private static ElementBounds FitToChildrenBackground(List<ElementBounds> children)
        {
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            bg.WithChildren(children.ToArray());
            return bg;
        }

        private static ElementBounds DialogBounds() =>
            ElementStdBounds.AutosizedMainDialog
                .WithAlignment(EnumDialogArea.RightMiddle)
                .WithFixedAlignmentOffset(-GuiStyle.DialogToScreenPadding, 0);

        private void SendInvPacket(object packet)
        {
            if (openPos != null)
                capi.Network.SendBlockEntityPacket(openPos.X, openPos.InternalY, openPos.Z, packet);
        }
    }
}
