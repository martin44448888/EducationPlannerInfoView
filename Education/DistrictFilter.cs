using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;

namespace Education
{
    /// <summary>
    /// The districts picked in the view's panel. None picked = the whole city. The panel numbers and
    /// the map colors then count only homes, schools and workplaces inside the picked districts (see
    /// KidLookups.InDistrict). A play session's choice only: never saved, and back to the whole city
    /// whenever a city is loaded.
    /// </summary>
    public static class DistrictFilter
    {
        /// <summary>Used as a district's id by the panel for buildings outside any district.</summary>
        public const int kNoDistrictId = -1;

        // A fixed list is copied into the counting jobs as a plain value, so changing the choice
        // never has to wait for a count that's still running. Room for 511 districts.
        private static FixedList4096Bytes<Entity> s_Picked;

        /// <summary>Buildings outside any district are picked.</summary>
        public static bool NoDistrict { get; private set; }

        /// <summary>Goes up with every change, so the counts know when to start over.</summary>
        public static int Version { get; private set; }

        public static bool Active => NoDistrict || s_Picked.Length > 0;
        public static FixedList4096Bytes<Entity> Picked => s_Picked;

        public static bool IsPicked(Entity district)
        {
            if (district == Entity.Null)
                return NoDistrict;
            return IndexOf(district) >= 0;
        }

        /// <summary>Adds a district to the choice, or takes it out. Entity.Null: outside any district.</summary>
        public static void Toggle(Entity district)
        {
            int at = IndexOf(district);
            if (district == Entity.Null)
                NoDistrict = !NoDistrict;
            else if (at >= 0)
                s_Picked.RemoveAt(at);
            else if (s_Picked.Length < s_Picked.Capacity)
                s_Picked.Add(district);
            Version++;
        }

        /// <summary>Picks only this district; if it already was the only one, back to the whole city.</summary>
        public static void PickOnly(Entity district)
        {
            bool wasOnly = IsPicked(district) && s_Picked.Length + (NoDistrict ? 1 : 0) == 1;
            Clear();
            if (!wasOnly)
                Toggle(district);
        }

        /// <summary>Back to the whole city.</summary>
        public static void Clear()
        {
            s_Picked.Clear();
            NoDistrict = false;
            Version++;
        }

        /// <summary>Drops picked districts that the player has deleted.</summary>
        public static void KeepExisting(List<DistrictRow> rows)
        {
            for (int i = s_Picked.Length - 1; i >= 0; i--)
            {
                bool found = false;
                for (int r = 0; r < rows.Count && !found; r++)
                    found = rows[r].District == s_Picked[i];
                if (found)
                    continue;
                s_Picked.RemoveAt(i);
                Version++;
            }
            // With the last district gone, "outside any district" is the whole city.
            if (rows.Count == 0 && NoDistrict)
                Clear();
        }

        private static int IndexOf(Entity district)
        {
            for (int i = 0; i < s_Picked.Length; i++)
            {
                if (s_Picked[i] == district)
                    return i;
            }
            return -1;
        }
    }

    /// <summary>One line of the panel's district list: the people living there who are at, or could go to, each school level.</summary>
    public struct DistrictRow
    {
        public Entity District;
        public string Name;
        public Unity.Mathematics.int4 Eligible; // elementary, high school, college, university
    }
}
