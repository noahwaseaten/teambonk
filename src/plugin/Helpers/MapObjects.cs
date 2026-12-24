using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using TeamBonk.Services;

namespace TeamBonk.Helpers
{
    /// <summary>Host, while a stage is made: finds what the game has just placed and tells the guests.</summary>
    internal static class MapObjects
    {
        /// <summary>Every name comes over from the game as a new string, and there are thousands: each is asked for once.</summary>
        internal static void SendNew(Func<string, bool> isOneOfThem)
        {
            var synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
            foreach (var obj in Il2CppFindHelper.FindAllGameObjects())
            {
                if (!isOneOfThem(obj.name))
                {
                    continue;
                }

                var dynamic = DynamicData.For(obj);
                if (!dynamic.Get<bool?>("hasBeenSetByServer").HasValue)
                {
                    synchronizationService.OnSpawnedObject(obj);
                    dynamic.Set("hasBeenSetByServer", true);
                }
            }
        }

        internal static bool StartsWithAny(string name, IReadOnlyList<string> prefabs)
        {
            for (var i = 0; i < prefabs.Count; i++)
            {
                if (name.StartsWith(prefabs[i], StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
