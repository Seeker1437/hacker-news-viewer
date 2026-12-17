using HackerNews.Api.Stories;

namespace HackerNews.Api.Tests.Stories;

public class StoryExcerptTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<p></p>")]
    [InlineData("<p> &#32; <i></i>")]
    public void Is_null_when_there_is_nothing_to_read(string? html)
    {
        Assert.Null(StoryExcerpt.From(html));
    }

    [Fact]
    public void Text_that_is_plain_already_keeps_what_looks_like_markup_or_an_entity()
    {
        Assert.Equal("Why Vec<T> &lt; List", StoryExcerpt.FromText("Why  Vec<T>\n&lt; List "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" \n ")]
    public void Plain_text_with_nothing_in_it_is_null(string? text)
    {
        Assert.Null(StoryExcerpt.FromText(text));
    }

    [Fact]
    public void Plain_text_is_cut_to_the_same_length_as_an_excerpt()
    {
        Assert.Equal(StoryExcerpt.MaxLength, StoryExcerpt.FromText(new string('x', 400))!.Length);
    }

    [Fact]
    public void Keeps_plain_text_as_it_is()
    {
        Assert.Equal("I built a thing.", StoryExcerpt.From("I built a thing."));
    }

    [Fact]
    public void Joins_paragraphs_with_a_space()
    {
        Assert.Equal("First. Second. Third.", StoryExcerpt.From("First.<p>Second.</p><P>Third."));
    }

    [Theory]
    [InlineData("one<br>two", "one two")]
    [InlineData("one<br/>two", "one two")]
    [InlineData("one<pre><code>two</code></pre>three", "one two three")]
    public void Treats_line_breaks_and_code_blocks_as_spaces(string html, string expected)
    {
        Assert.Equal(expected, StoryExcerpt.From(html));
    }

    [Fact]
    public void Drops_a_link_but_keeps_its_words_without_adding_spaces()
    {
        var html = """See <a href="https:&#x2F;&#x2F;example.com&#x2F;x" rel="nofollow">the site</a>, <i>please</i>.""";

        Assert.Equal("See the site, please.", StoryExcerpt.From(html));
    }

    [Fact]
    public void Decodes_the_entities_hacker_news_uses()
    {
        var html = "It&#x27;s &quot;done&quot; &amp; live at https:&#x2F;&#x2F;example.com";

        Assert.Equal("It's \"done\" & live at https://example.com", StoryExcerpt.From(html));
    }

    [Fact]
    public void Leaves_markup_the_author_typed_as_visible_text_not_as_tags()
    {
        var html = "Use &lt;script&gt;alert(1)&lt;&#x2F;script&gt; like this";

        Assert.Equal("Use <script>alert(1)</script> like this", StoryExcerpt.From(html));
    }

    [Theory]
    [InlineData("""<script>alert(1)</script>""", "alert(1)")]
    [InlineData("""<img src=x onerror="alert(1)">hello""", "hello")]
    [InlineData("""<a href="javascript:alert(1)">click</a>""", "click")]
    [InlineData("""<svg/onload=alert(1)>hi""", "hi")]
    public void Removes_every_tag_whatever_it_is(string html, string expected)
    {
        Assert.Equal(expected, StoryExcerpt.From(html));
    }

    [Theory]
    [InlineData("a < b and c > d", "a < b and c > d")]
    [InlineData("1 <2 apples", "1 <2 apples")]
    [InlineData("unfinished <a href=", "unfinished <a href=")]
    public void Keeps_angle_brackets_that_are_not_tags(string html, string expected)
    {
        Assert.Equal(expected, StoryExcerpt.From(html));
    }

    [Fact]
    public void Collapses_runs_of_white_space()
    {
        Assert.Equal("a b c", StoryExcerpt.From("  a \n\t b&#32;&#32;c  "));
    }

    [Fact]
    public void Keeps_text_that_is_exactly_at_the_limit()
    {
        var text = new string('a', StoryExcerpt.MaxLength);

        Assert.Equal(text, StoryExcerpt.From(text));
    }

    [Fact]
    public void Cuts_long_text_at_the_end_of_a_word_and_marks_the_cut()
    {
        var text = string.Join(' ', Enumerable.Repeat("word", 100));

        var excerpt = StoryExcerpt.From(text)!;

        Assert.EndsWith("word…", excerpt);
        Assert.Equal(280, excerpt.Length);
        Assert.StartsWith(excerpt[..^1], text);
    }

    [Fact]
    public void Never_returns_more_than_the_limit()
    {
        var text = new string('a', 250) + " " + new string('b', 100);

        var excerpt = StoryExcerpt.From(text)!;

        Assert.Equal(new string('a', 250) + "…", excerpt);
    }

    [Fact]
    public void Cuts_mid_word_when_there_is_no_break_in_the_second_half()
    {
        var text = "short " + new string('x', 400);

        var excerpt = StoryExcerpt.From(text)!;

        Assert.Equal(StoryExcerpt.MaxLength, excerpt.Length);
        Assert.Equal("short " + new string('x', 273) + "…", excerpt);
    }

    [Fact]
    public void Does_not_leave_punctuation_hanging_before_the_mark()
    {
        var text = new string('a', 270) + ", - " + new string('b', 50);

        Assert.Equal(new string('a', 270) + "…", StoryExcerpt.From(text));
    }

    [Fact]
    public void Does_not_split_an_emoji_in_two()
    {
        var text = new string('x', 278) + "😀" + new string('y', 20);

        var excerpt = StoryExcerpt.From(text)!;

        Assert.Equal(new string('x', 278) + "…", excerpt);
    }

    [Fact]
    public void Measures_the_limit_after_tags_and_entities_are_gone()
    {
        var html = string.Concat(Enumerable.Repeat("<p>it&#x27;s", 50));

        Assert.Equal(string.Join(' ', Enumerable.Repeat("it's", 50)), StoryExcerpt.From(html));
    }
}
