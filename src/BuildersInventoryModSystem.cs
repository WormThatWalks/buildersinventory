using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace BuildersInventory
{
    // Mod entry point. Loads on both sides; the panel and keybinds are client-only.
    public class BuildersInventoryModSystem : ModSystem
    {
        public const string OpenHotkey = "buildersinventory";
        public const string TagHotkey = "buildersinventory-tag";
        public const string ConfigFilename = "buildersinventory.json";
        public const string ChannelName = "buildersinventory";
        public const string TagsModDataKey = "buildersinventory:tags";

        // Server-authoritative; clients receive a copy on join.
        public BuildersInventoryConfig Config { get; private set; } = new();

        private ICoreClientAPI? capi;
        private ICoreServerAPI? sapi;
        private BuildersInventoryDialog? dialog;
        private IClientNetworkChannel? clientChannel;
        private IServerNetworkChannel? serverChannel;
        // True when ConfigLib owns the config file; we then skip our own load/store.
        private bool configManagedByLib;

        // Timestamp of the last health decrease (client-side damage detection).
        private long lastDamageMs = long.MinValue / 2;
        private float lastHealth = -1f;

        // True while recent damage should block panel access.
        public bool CombatBlocksAccess =>
            Config.RequireOutOfCombat && capi != null
            && capi.ElapsedMilliseconds - lastDamageMs < (long)(Config.CombatCooldownSeconds * 1000);

        // Client mirror of the player's tags; authoritative copy lives in server moddata.
        public readonly List<BlockPos> TaggedContainers = new();

        public override void Start(ICoreAPI api)
        {
            base.Start(api);

            // Register with ConfigLib before it finalizes configs. Must run this early.
            if (api.ModLoader.IsModEnabled("configlib"))
                configManagedByLib = ConfigLibCompat.TryRegister(api, Config, OnConfigChanged);

            api.Logger.Notification("[buildersinventory] loaded (side: {0}).", api.Side);
        }

        // Re-clamp changed settings and, on the server, push them to online clients.
        private void OnConfigChanged()
        {
            Config.Normalize();
            if (sapi != null && serverChannel != null)
                foreach (var player in sapi.World.AllOnlinePlayers)
                    if (player is IServerPlayer serverPlayer)
                        serverChannel.SendPacket(ConfigPacket.FromConfig(Config), serverPlayer);
            RefreshPanelIfOpen();
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            base.StartClientSide(api);
            capi = api;

            // GuiDialog's ToggleKeyCombinationCode binds to this hotkey.
            api.Input.RegisterHotKey(OpenHotkey, "Builder's Inventory panel",
                GlKeys.B, HotkeyType.GUIOrOtherControls);

            api.Input.RegisterHotKey(TagHotkey, "Builder's Inventory: tag container",
                GlKeys.N, HotkeyType.GUIOrOtherControls);
            api.Input.SetHotKeyHandler(TagHotkey, OnTagKey);

            dialog = new BuildersInventoryDialog(api, this);
            api.Gui.RegisterDialog(dialog);

            // Message types must be registered in the same order as the server.
            clientChannel = api.Network.RegisterChannel(ChannelName)
                .RegisterMessageType<TagListPacket>()
                .RegisterMessageType<ConfigPacket>()
                .SetMessageHandler<TagListPacket>(OnServerTags)
                .SetMessageHandler<ConfigPacket>(OnServerConfig);

            // The player entity exists by LevelFinalize.
            api.Event.LevelFinalize += OnLevelFinalize;
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            base.StartServerSide(api);
            sapi = api;

            // ConfigLib loads the file itself when present; this is the standalone path.
            if (!configManagedByLib)
            {
                try
                {
                    Config = api.LoadModConfig<BuildersInventoryConfig>(ConfigFilename) ?? new BuildersInventoryConfig();
                }
                catch (Exception e)
                {
                    api.Logger.Warning("[buildersinventory] config unreadable ({0}); using defaults.", e.Message);
                    Config = new BuildersInventoryConfig();
                }
                Config.Normalize();
                api.StoreModConfig(Config, ConfigFilename);
            }

            serverChannel = api.Network.RegisterChannel(ChannelName)
                .RegisterMessageType<TagListPacket>()
                .RegisterMessageType<ConfigPacket>()
                .SetMessageHandler<TagListPacket>(OnClientTags);

            api.Event.PlayerNowPlaying += OnPlayerNowPlaying;
        }

        // Apply the server's config in place so every reader of mod.Config sees it.
        private void OnServerConfig(ConfigPacket packet) => packet.ApplyTo(Config);

        // Persist a client's tag list to their moddata.
        private void OnClientTags(IServerPlayer fromPlayer, TagListPacket packet)
        {
            fromPlayer.SetModdata(TagsModDataKey, SerializerUtil.Serialize(packet.Coords ?? Array.Empty<int>()));
        }

        // Send the joining player their config, then their saved tags.
        private void OnPlayerNowPlaying(IServerPlayer player)
        {
            serverChannel?.SendPacket(ConfigPacket.FromConfig(Config), player);

            var stored = player.GetModdata(TagsModDataKey);
            int[] coords = stored != null && stored.Length > 0
                ? SerializerUtil.Deserialize<int[]>(stored)
                : Array.Empty<int>();
            serverChannel?.SendPacket(new TagListPacket { Coords = coords }, player);
        }

        // Mirror the server's tag list locally.
        private void OnServerTags(TagListPacket packet)
        {
            TaggedContainers.Clear();
            TaggedContainers.AddRange(packet.ToPositions());
            RefreshPanelIfOpen();
        }

        // Untrack a specific container and sync the change.
        public void RemoveTag(BlockPos pos)
        {
            int index = TaggedContainers.FindIndex(tagged => tagged.Equals(pos));
            if (index < 0) return;
            TaggedContainers.RemoveAt(index);
            SaveTagsToServer();
            RefreshPanelIfOpen();
        }

        // Toggle the looked-at container in the tag list. Any block entity exposing
        // IBlockEntityContainer qualifies (vanilla + modded).
        private bool OnTagKey(KeyCombination _)
        {
            var selection = capi?.World.Player?.CurrentBlockSelection;
            if (capi == null || selection?.Position == null) return false;
            if (capi.World.BlockAccessor.GetBlockEntity(selection.Position) is not IBlockEntityContainer) return false;

            var pos = selection.Position.Copy();
            int existingIndex = TaggedContainers.FindIndex(tagged => tagged.Equals(pos));
            if (existingIndex >= 0)
            {
                TaggedContainers.RemoveAt(existingIndex);
                capi.ShowChatMessage("[Builder's Inventory] untagged container.");
            }
            else
            {
                if (TaggedContainers.Count >= Config.MaxTaggedContainers)
                {
                    capi.ShowChatMessage($"[Builder's Inventory] tag limit reached ({Config.MaxTaggedContainers}). Untrack one first (look + N).");
                    return true;
                }
                TaggedContainers.Add(pos);
                capi.ShowChatMessage($"[Builder's Inventory] tagged container ({TaggedContainers.Count} total).");
            }

            SaveTagsToServer();
            RefreshPanelIfOpen();
            return true;
        }

        private void SaveTagsToServer() =>
            clientChannel?.SendPacket(TagListPacket.FromPositions(TaggedContainers));

        private void RefreshPanelIfOpen()
        {
            if (dialog != null && dialog.IsOpened()) dialog.OnTagsChanged();
        }

        private void OnLevelFinalize()
        {
            var entity = capi?.World.Player?.Entity;
            if (entity == null) return;
            lastHealth = entity.WatchedAttributes.GetTreeAttribute("health")?.GetFloat("currenthealth") ?? -1f;
            entity.WatchedAttributes.RegisterModifiedListener("health", OnHealthModified);
        }

        // A health decrease counts as taking damage; damage taken while open closes the panel.
        private void OnHealthModified()
        {
            var health = capi?.World.Player?.Entity?.WatchedAttributes.GetTreeAttribute("health");
            if (health == null) return;
            float currentHealth = health.GetFloat("currenthealth");
            if (lastHealth >= 0 && currentHealth < lastHealth - 0.001f)
            {
                lastDamageMs = capi!.ElapsedMilliseconds;
                if (Config.RequireOutOfCombat && dialog != null && dialog.IsOpened())
                    dialog.TryClose();
            }
            lastHealth = currentHealth;
        }

        // Distance-only cylinder test; does not require the block entity to be loaded.
        // Scalar math (no Vec3d allocation): called several times per panel refresh.
        public bool IsInRange(BlockPos pos)
        {
            var entity = capi?.World.Player?.Entity;
            if (entity == null) return false;

            var playerPos = entity.Pos;
            var eyeOffset = entity.LocalEyePos;
            double dx = (pos.X + 0.5) - (playerPos.X + eyeOffset.X);
            double dy = (pos.Y + 0.5) - (playerPos.Y + eyeOffset.Y);
            double dz = (pos.Z + 0.5) - (playerPos.Z + eyeOffset.Z);

            int radiusH = Config.RadiusHorizontal, radiusV = Config.RadiusVertical;
            return dx * dx + dz * dz <= radiusH * radiusH && dy <= radiusV && dy >= -radiusV;
        }

        public override void Dispose()
        {
            if (capi != null)
            {
                capi.Event.LevelFinalize -= OnLevelFinalize;
                capi.World.Player?.Entity?.WatchedAttributes.UnregisterListener(OnHealthModified);
            }
            dialog = null;
            capi = null;
            base.Dispose();
        }
    }
}
