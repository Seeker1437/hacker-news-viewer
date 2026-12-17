using HackerNews.Api.Stories;

namespace HackerNews.Api.Tests.Stories;

public class StorySearchTests
{
    private static readonly IReadOnlyList<Story> Stories =
    [
        NewStory(1, "Show HN: A Rust compiler in Rust"),
        NewStory(2, "Why Angular signals matter"),
        NewStory(3, "Ask HN: Is rust worth learning?"),
    ];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Filter_keeps_everything_for_a_blank_search(string? search)
    {
        Assert.Same(Stories, StorySearch.Filter(Stories, search));
    }

    [Theory]
    [InlineData("rust", new[] { 1, 3 })]
    [InlineData("RUST", new[] { 1, 3 })]
    [InlineData("  angular ", new[] { 2 })]
    [InlineData("hn rust", new[] { 1, 3 })]
    [InlineData("rust show", new[] { 1 })]
    [InlineData("rust angular", new int[0])]
    [InlineData("golang", new int[0])]
    public void Filter_matches_every_term_in_the_title_ignoring_case(string search, int[] expectedIds)
    {
        var matches = StorySearch.Filter(Stories, search);

        Assert.Equal(expectedIds, matches.Select(story => story.Id));
    }

    private static Story NewStory(int id, string title) => new(id, title, null, null, DateTimeOffset.UnixEpoch);
}

public class PagedResultTests
{
    private static readonly int[] TwentyFive = [.. Enumerable.Range(1, 25)];

    [Fact]
    public void Create_returns_the_first_page()
    {
        var page = PagedResult.Create(TwentyFive, page: 1, pageSize: 10);

        Assert.Equal(Enumerable.Range(1, 10), page.Items);
        Assert.Equal((1, 10, 25, 3), (page.Page, page.PageSize, page.TotalCount, page.TotalPages));
    }

    [Fact]
    public void Create_returns_a_short_last_page()
    {
        var page = PagedResult.Create(TwentyFive, page: 3, pageSize: 10);

        Assert.Equal([21, 22, 23, 24, 25], page.Items);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(int.MaxValue)]
    public void Create_returns_an_empty_page_past_the_end(int pageNumber)
    {
        var page = PagedResult.Create(TwentyFive, pageNumber, pageSize: 10);

        Assert.Empty(page.Items);
        Assert.Equal(25, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
    }

    [Fact]
    public void Create_reports_zero_pages_for_an_empty_source()
    {
        var page = PagedResult.Create(Array.Empty<int>(), page: 1, pageSize: 10);

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
        Assert.Equal(0, page.TotalPages);
    }

    [Theory]
    [InlineData(10, 10, 1)]
    [InlineData(11, 10, 2)]
    [InlineData(1, 100, 1)]
    public void TotalPages_rounds_up(int totalCount, int pageSize, int expectedPages)
    {
        var page = PagedResult.Create([.. Enumerable.Range(0, totalCount)], page: 1, pageSize);

        Assert.Equal(expectedPages, page.TotalPages);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    public void Create_rejects_a_page_or_size_below_one(int pageNumber, int pageSize)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PagedResult.Create(TwentyFive, pageNumber, pageSize));
    }
}
