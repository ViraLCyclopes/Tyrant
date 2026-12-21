using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace Tyrant.Framework.Core
{
    /// <summary>An animal's persistent id, as an animal holds it (the game's PersistentID struct) or as the game's animal maps do (the number alone).</summary>
    public static class AnimalIds
    {
        private static readonly Dictionary<Type, MemberInfo?> UniqueId = new Dictionary<Type, MemberInfo?>();

        public static ulong? Of(object? id)
        {
            if (id is ulong number) return number;
            if (id == null) return null;
            var type = id.GetType();
            if (!UniqueId.TryGetValue(type, out var member)) UniqueId[type] = member = Members.Find(type, "uniqueID");
            return member != null && Members.Read(member, id) is ulong unique ? unique : (ulong?)null;
        }

        /// <summary>
        /// Adds the ids an animal map is keyed by. False when one cannot be read: the map is then not the same as an empty one,
        /// for which every saved look would be dropped.
        /// </summary>
        public static bool AddKeys(IDictionary map, List<ulong> ids)
        {
            foreach (var key in map.Keys)
            {
                if (!(Of(key) is ulong id)) return false;
                ids.Add(id);
            }
            return true;
        }
    }
}
