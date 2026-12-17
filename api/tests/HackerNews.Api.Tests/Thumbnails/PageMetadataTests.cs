using HackerNews.Api.Thumbnails;

namespace HackerNews.Api.Tests.Thumbnails;

public sealed class PageMetadataTests
{
    private static readonly Uri Page = new("https://news.example.com/2026/article.html");

    private static string? Find(string html) => PageMetadata.FindImageUrl(html, Page)?.AbsoluteUri;

    [Theory]
    [InlineData("""<meta property="og:description" content="About it.">""")]
    [InlineData("""<meta name="twitter:description" content="About it.">""")]
    [InlineData("""<meta name="description" content="About it.">""")]
    [InlineData("""<META CONTENT=' About it. ' NAME='Description'>""")]
    public void Finds_the_description_however_the_tag_is_written(string tag) =>
        Assert.Equal("About it.", PageMetadata.FindDescription($"<html><head>{tag}</head></html>"));

    [Fact]
    public void Prefers_the_link_preview_description_wherever_it_sits_in_the_page()
    {
        var html = """
            <meta name="description" content="For search engines.">
            <meta name="twitter:description" content="For Twitter.">
            <meta property="og:description" content="For previews.">
            """;

        Assert.Equal("For previews.", PageMetadata.FindDescription(html));
    }

    [Fact]
    public void Decodes_entities_in_the_description_and_keeps_its_text_as_written()
    {
        var html = """<meta property="og:description" content="Tom &amp; Jerry&#39;s &lt;b&gt; day">""";

        Assert.Equal("Tom & Jerry's <b> day", PageMetadata.FindDescription(html));
    }

    [Theory]
    [InlineData("<html><head><title>T</title></head></html>")]
    [InlineData("""<meta property="og:description" content="">""")]
    [InlineData("""<meta property="og:image" content="https://cdn.example.com/a.png">""")]
    [InlineData("")]
    public void Has_no_description_when_the_page_gives_none(string html) =>
        Assert.Null(PageMetadata.FindDescription(html));

    [Theory]
    [InlineData("""<meta property="og:image" content="https://cdn.example.com/a.png">""")]
    [InlineData("""<meta content="https://cdn.example.com/a.png" property="og:image">""")]
    [InlineData("""<META PROPERTY='og:image' CONTENT='https://cdn.example.com/a.png' />""")]
    [InlineData("""<meta property=og:image content=https://cdn.example.com/a.png>""")]
    [InlineData("<meta\n  property = \"og:image\"\n  content = \"https://cdn.example.com/a.png\"\n>")]
    [InlineData("""<meta name="og:image" content=" https://cdn.example.com/a.png ">""")]
    [InlineData("""<meta property=" OG:Image " content="https://cdn.example.com/a.png">""")]
    [InlineData("""<meta name="twitter:image" content="https://cdn.example.com/a.png">""")]
    [InlineData("""<meta name="twitter:image:src" content="https://cdn.example.com/a.png">""")]
    [InlineData("""<meta property="og:image:url" content="https://cdn.example.com/a.png">""")]
    [InlineData("""<meta property="og:image:secure_url" content="https://cdn.example.com/a.png">""")]
    [InlineData("""<meta data-rh="true" property="og:image" content="https://cdn.example.com/a.png" class="x">""")]
    public void Finds_the_preview_image_however_the_tag_is_written(string tag) =>
        Assert.Equal("https://cdn.example.com/a.png", Find($"<html><head><title>T</title>{tag}</head><body></body></html>"));

    [Theory]
    [InlineData("/images/a.png", "https://news.example.com/images/a.png")]
    [InlineData("a.png", "https://news.example.com/2026/a.png")]
    [InlineData("//cdn.example.com/a.png", "https://cdn.example.com/a.png")]
    [InlineData("https://cdn.example.com/a.png?w=1200&amp;h=630", "https://cdn.example.com/a.png?w=1200&h=630")]
    public void Resolves_and_decodes_the_address(string content, string expected) =>
        Assert.Equal(expected, Find($"""<meta property="og:image" content="{content}">"""));

    [Fact]
    public void Prefers_open_graph_over_twitter_whatever_the_order()
    {
        const string html = """
            <meta name="twitter:image:src" content="https://x.example/5.png">
            <meta name="twitter:image" content="https://x.example/4.png">
            <meta property="og:image:url" content="https://x.example/3.png">
            <meta property="og:image" content="https://x.example/2.png">
            <meta property="og:image:secure_url" content="https://x.example/1.png">
            """;

        Assert.Equal("https://x.example/1.png", Find(html));
        Assert.Equal("https://x.example/2.png", Find(html.Replace("og:image:secure_url", "other")));
        Assert.Equal("https://x.example/3.png", Find(html.Replace("og:image:secure_url", "other").Replace("\"og:image\"", "\"other\"")));
        Assert.Equal("https://x.example/4.png", Find(html.Replace("og:image", "other")));
        Assert.Equal("https://x.example/5.png", Find(html.Replace("og:image", "other").Replace("\"twitter:image\"", "\"other\"")));
    }

    [Fact]
    public void Takes_the_first_image_when_a_page_lists_several() =>
        Assert.Equal(
            "https://x.example/first.png",
            Find("""<meta property="og:image" content="https://x.example/first.png"><meta property="og:image" content="https://x.example/second.png">"""));

    [Fact]
    public void Falls_back_when_the_preferred_tag_cannot_be_fetched() =>
        Assert.Equal(
            "https://x.example/ok.png",
            Find("""<meta property="og:image" content="data:image/png;base64,AAAA"><meta name="twitter:image" content="https://x.example/ok.png">"""));

    [Theory]
    [InlineData("")]
    [InlineData("<html><head><title>No tags</title></head></html>")]
    [InlineData("""<meta property="og:title" content="https://x.example/a.png">""")]
    [InlineData("""<meta property="og:image">""")]
    [InlineData("""<meta property="og:image" content="">""")]
    [InlineData("""<meta property="og:image" content="   ">""")]
    [InlineData("""<meta content="https://x.example/a.png">""")]
    [InlineData("""<meta property="og:image" content="javascript:alert(1)">""")]
    [InlineData("""<meta property="og:image" content="file:///etc/passwd">""")]
    [InlineData("""<meta property="og:image" content="ftp://x.example/a.png">""")]
    [InlineData("""<metadata property="og:image" content="https://x.example/a.png">""")]
    [InlineData("""<link rel="og:image" href="https://x.example/a.png">""")]
    public void Finds_nothing_when_no_usable_image_is_named(string html) => Assert.Null(Find(html));

    [Fact]
    public void Reads_the_key_from_the_first_of_property_and_name() =>
        Assert.Equal(
            "https://x.example/a.png",
            Find("""<meta property="og:image" name="description" content="https://x.example/a.png">"""));
}
