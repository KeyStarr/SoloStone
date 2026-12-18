using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>
    /// 0.15: pages for the native hero picker. The client's GuestHeroPickerTrayDisplay creates one button per hero and places
    /// them with a prefab layout for exactly that count (AbsDeckPickerTrayDisplay.m_heroPickerButtonBonesByHeroCount[count];
    /// a count without a layout only logs "unsupported amount of heroes" and leaves the buttons unplaced). So:
    ///  - when the prefab has a layout for the whole roster, everything is on one page;
    ///  - otherwise every page shows exactly PageSize heroes (the largest supported count not above the roster), so the
    ///    button count never changes; the last page is filled from the end of the roster (it may repeat a few heroes of the
    ///    previous page, never a blank or stale button).
    /// Unity-free so the headless suite can test it.
    /// </summary>
    public static class HeroPager
    {
        /// <summary>Counts proven to work in the user's client (2-6 heroes were shown by 0.7-0.14); used when the layout
        /// list cannot be read.</summary>
        public const int KnownGoodPageSize = 6;

        /// <summary>The page size for 'count' heroes: count itself when supported, else the largest supported smaller count
        /// (at least 1). supported == null: KnownGoodPageSize.</summary>
        public static int PageSize(int count, Func<int, bool> supported)
        {
            if (count <= 0) return 0;
            if (supported == null) return Math.Min(count, KnownGoodPageSize);
            if (supported(count)) return count;
            for (int c = count - 1; c >= 1; c--) if (supported(c)) return c;
            return Math.Min(count, KnownGoodPageSize);
        }

        public static int PageCount(int count, int pageSize)
        {
            if (count <= 0 || pageSize <= 0) return 0;
            return (count + pageSize - 1) / pageSize;
        }

        /// <summary>The items of one page (page is clamped to the valid range).</summary>
        public static List<T> Page<T>(IList<T> items, int pageSize, int page)
        {
            if (items == null || items.Count == 0 || pageSize <= 0) return new List<T>();
            int pages = PageCount(items.Count, pageSize);
            page = Math.Max(0, Math.Min(pages - 1, page));
            int start = Math.Min(page * pageSize, Math.Max(0, items.Count - pageSize));
            return items.Skip(start).Take(pageSize).ToList();
        }

        /// <summary>The page that shows item index 'index' first (the last page for the tail).</summary>
        public static int PageOf(int count, int pageSize, int index)
        {
            if (count <= 0 || pageSize <= 0 || index < 0) return 0;
            return Math.Min(PageCount(count, pageSize) - 1, index / pageSize);
        }
    }
}
