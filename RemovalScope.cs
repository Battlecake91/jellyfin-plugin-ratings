using System;
using System.Collections.Generic;
using System.IO;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Ratings
{
    /// <summary>Conservative overlap check for plugin-owned removal operations.</summary>
    internal static class RemovalScope
    {
        public static bool Overlaps(ILibraryManager library, BaseItem target, Guid otherId)
        {
            if (target.Id == otherId) return true;
            var other = library.GetItemById(otherId);
            // Missing protected objects cannot safely be classified.
            if (other == null) return true;
            if (HasAncestor(target, otherId) || HasAncestor(other, target.Id)) return true;
            if (string.IsNullOrWhiteSpace(target.Path) || string.IsNullOrWhiteSpace(other.Path)) return true;
            if (!Path.IsPathFullyQualified(target.Path) || !Path.IsPathFullyQualified(other.Path)) return true;
            var left = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target.Path));
            var right = Path.TrimEndingDirectorySeparator(Path.GetFullPath(other.Path));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return left.Equals(right, comparison)
                || left.StartsWith(right + Path.DirectorySeparatorChar, comparison)
                || right.StartsWith(left + Path.DirectorySeparatorChar, comparison);
        }

        private static bool HasAncestor(BaseItem item, Guid id)
        {
            var seen = new HashSet<Guid> { item.Id };
            for (var parent = item.GetParent(); parent != null; parent = parent.GetParent())
            {
                if (parent.Id == id || !seen.Add(parent.Id)) return true;
            }
            return false;
        }
    }
}
