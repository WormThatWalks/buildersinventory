using System;
using Vintagestory.API.Common;

namespace BuildersInventory
{
    // ConfigLib integration via reflection, so there's no compile-time reference and the
    // mod loads without ConfigLib present. Registers the config object with ConfigLib,
    // which builds a settings menu from its attributes and owns the file. onChanged fires
    // on each edit or server sync.
    public static class ConfigLibCompat
    {
        public static bool TryRegister(ICoreAPI api, object config, Action onChanged)
        {
            try
            {
                var configLib = api.ModLoader.GetModSystem("ConfigLib.ConfigLibModSystem");
                var method = configLib?.GetType().GetMethod("RegisterCustomManagedConfig");
                if (method == null) return false;

                Action onSynced = onChanged;
                Action<string> onSettingChanged = _ => onChanged();
                // (domain, configObject, path, onSyncedFromServer, onSettingChanged, onConfigSaved)
                method.Invoke(configLib, new object?[]
                {
                    "buildersinventory", config, "buildersinventory.json",
                    onSynced, onSettingChanged, null
                });
                return true;
            }
            catch (Exception e)
            {
                // Reflection wraps the real cause in TargetInvocationException — unwrap it.
                var cause = e.InnerException ?? e;
                api.Logger.Warning("[buildersinventory] ConfigLib integration failed: {0}: {1}",
                    cause.GetType().Name, cause.Message);
                return false;
            }
        }
    }
}
