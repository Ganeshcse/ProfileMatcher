namespace ProfileMatcher.Core.Services;

/// <summary>Which item to show after some items of a list were moved away.</summary>
public static class ListNavigation
{
    /// <summary>
    /// The first item after the last moved one that was not moved itself; if there is none, the nearest one before the first moved item.
    /// Null when no other item is left. <paramref name="shown"/> is the list as the user sees it (filtered and sorted).
    /// </summary>
    public static T? NextAfter<T>(IReadOnlyList<T> shown, IReadOnlyCollection<T> moved) where T : class
    {
        var last = -1;
        var first = -1;
        for (var i = 0; i < shown.Count; i++)
        {
            if (!moved.Contains(shown[i]))
                continue;
            if (first < 0)
                first = i;
            last = i;
        }
        if (last < 0)
            return null;

        for (var i = last + 1; i < shown.Count; i++)
            if (!moved.Contains(shown[i]))
                return shown[i];

        for (var i = first - 1; i >= 0; i--)
            if (!moved.Contains(shown[i]))
                return shown[i];

        return null;
    }
}
