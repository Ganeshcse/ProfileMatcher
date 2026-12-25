using ProfileMatcher.Core.Services;

namespace ProfileMatcher.Tests;

public class ListNavigationTests
{
    private static List<string> Items(params string[] names) => names.ToList();

    // strings from a list are distinct references here, which is what the app has (one row object per profile)
    private static string? Next(List<string> shown, params string[] moved) =>
        ListNavigation.NextAfter(shown, moved.Select(m => shown.Single(s => s == m)).ToList());

    [Fact]
    public void The_next_row_is_shown() => Assert.Equal("c", Next(Items("a", "b", "c", "d"), "b"));

    [Fact]
    public void After_the_last_row_the_previous_one_is_shown() => Assert.Equal("b", Next(Items("a", "b", "c"), "c"));

    [Fact]
    public void After_the_first_row_the_second_is_shown() => Assert.Equal("b", Next(Items("a", "b", "c"), "a"));

    [Fact]
    public void With_several_moved_the_one_after_the_last_moved_is_shown() => Assert.Equal("e", Next(Items("a", "b", "c", "d", "e"), "b", "d"));

    [Fact]
    public void Moved_rows_in_the_middle_are_skipped() => Assert.Equal("d", Next(Items("a", "b", "c", "d"), "b", "c"));

    [Fact]
    public void If_the_moved_rows_are_at_the_end_the_one_before_them_is_shown() => Assert.Equal("a", Next(Items("a", "b", "c"), "b", "c"));

    [Fact]
    public void Nothing_is_returned_when_no_other_row_is_left()
    {
        Assert.Null(Next(Items("a"), "a"));
        Assert.Null(Next(Items("a", "b"), "a", "b"));
        Assert.Null(ListNavigation.NextAfter(new List<string>(), new List<string> { "x" }));
    }

    [Fact]
    public void Nothing_is_returned_when_the_moved_row_is_not_in_the_list() =>
        Assert.Null(ListNavigation.NextAfter(new List<string> { "a", "b" }, new List<string> { "zzz" }));
}
