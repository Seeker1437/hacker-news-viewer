using System.Net;
using System.Net.Http.Headers;
using HackerNews.Api.Thumbnails;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Tests.Thumbnails;

public sealed class ArticleImageClientTests
{
    private const string Article = "https://news.example.com/story";
    private const string Image = "https://cdn.example.com/cover.png";
    private const int MaxPageBytes = 2048;
    private const int MaxImageBytes = 4096;

    private readonly StubWebHandler _web = new();
    private readonly ArticleImageClient _client;

    public ArticleImageClientTests() =>
        _client = new ArticleImageClient(
            new HttpClient(_web),
            Options.Create(new ThumbnailOptions { MaxPageBytes = MaxPageBytes, MaxImageBytes = MaxImageBytes }));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<Uri?> FindAsync() => (await _client.ReadPreviewAsync(new Uri(Article), Token)).ImageUrl;

    [Fact]
    public async Task Reads_the_description_along_with_the_image_in_one_request()
    {
        _web.AddPage(Article, $"""<meta property="og:image" content="{Image}"><meta property="og:description" content="About it.">""");

        var preview = await _client.ReadPreviewAsync(new Uri(Article), Token);

        Assert.Equal(new ArticlePreview(new Uri(Image), "About it."), preview);
        Assert.Single(_web.Requests);
    }

    [Fact]
    public async Task Has_neither_part_when_the_site_refuses()
    {
        _web.Add(Article, () => new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden)
        {
            Content = new StringContent("""<meta property="og:description" content="Are you a robot?">""", System.Text.Encoding.UTF8, "text/html"),
        });

        Assert.Equal(ArticlePreview.None, await _client.ReadPreviewAsync(new Uri(Article), Token));
    }

    private Task<byte[]?> GetImageAsync() => _client.GetImageAsync(new Uri(Image), Token);

    private static HttpResponseMessage Response(HttpStatusCode status, HttpContent content, string? mediaType)
    {
        content.Headers.ContentType = mediaType is null ? null : new MediaTypeHeaderValue(mediaType);
        return new HttpResponseMessage(status) { Content = content };
    }

    [Fact]
    public async Task Finds_the_image_an_article_names()
    {
        _web.AddArticle(Article, Image);

        Assert.Equal(new Uri(Image), await FindAsync());
        Assert.Equal("text/html", Assert.Single(_web.Requests).Headers.Accept.Single().MediaType);
    }

    [Fact]
    public async Task Accepts_xhtml()
    {
        _web.AddPage(Article, $"""<meta property="og:image" content="{Image}"/>""", "application/xhtml+xml");

        Assert.Equal(new Uri(Image), await FindAsync());
    }

    [Fact]
    public async Task Resolves_a_relative_image_against_where_the_article_ended_up()
    {
        _web.Add(Article, () =>
        {
            var response = Response(HttpStatusCode.OK, new StringContent("""<meta property="og:image" content="/cover.png">"""), "text/html");
            response.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://www.example.org/moved/story");
            return response;
        });

        Assert.Equal(new Uri("https://www.example.org/cover.png"), await FindAsync());
    }

    [Theory]
    [InlineData("application/pdf")]
    [InlineData("text/plain")]
    [InlineData("image/png")]
    [InlineData(null)]
    public async Task Ignores_an_article_that_is_not_a_web_page(string? mediaType)
    {
        _web.Add(Article, () => Response(HttpStatusCode.OK, new StringContent($"""<meta property="og:image" content="{Image}">"""), mediaType));

        Assert.Null(await FindAsync());
    }

    [Fact]
    public async Task Ignores_an_article_that_answers_with_an_error()
    {
        _web.Add(Article, () => Response(HttpStatusCode.Forbidden, new StringContent($"""<meta property="og:image" content="{Image}">"""), "text/html"));

        Assert.Null(await FindAsync());
    }

    [Fact]
    public async Task Reads_a_long_page_only_up_to_the_limit()
    {
        var tag = $"""<meta property="og:image" content="{Image}">""";

        _web.AddPage(Article, new string(' ', MaxPageBytes - tag.Length) + tag + new string('x', 10_000));
        Assert.Equal(new Uri(Image), await FindAsync());

        _web.AddPage(Article, new string(' ', MaxPageBytes - tag.Length + 1) + tag);
        Assert.Null(await FindAsync());
    }

    [Fact]
    public async Task Downloads_an_image()
    {
        var bytes = TestImages.Png(8, 8);
        _web.AddImage(Image, bytes);

        Assert.Equal(bytes, await GetImageAsync());
        Assert.Equal("image/*", Assert.Single(_web.Requests).Headers.Accept.Single().MediaType);
    }

    [Theory]
    [InlineData("text/html")]
    [InlineData("application/octet-stream")]
    [InlineData(null)]
    public async Task Refuses_a_download_that_is_not_an_image(string? mediaType)
    {
        _web.Add(Image, () => Response(HttpStatusCode.OK, new ByteArrayContent(TestImages.Png(8, 8)), mediaType));

        Assert.Null(await GetImageAsync());
    }

    [Fact]
    public async Task Accepts_an_image_type_in_any_letter_case()
    {
        _web.AddImage(Image, TestImages.Png(8, 8), "IMAGE/PNG");

        Assert.NotNull(await GetImageAsync());
    }

    [Fact]
    public async Task Refuses_an_image_that_answers_with_an_error()
    {
        _web.Add(Image, () => Response(HttpStatusCode.NotFound, new ByteArrayContent(TestImages.Png(8, 8)), "image/png"));

        Assert.Null(await GetImageAsync());
    }

    [Fact]
    public async Task Accepts_an_image_at_the_size_limit_and_refuses_one_past_it()
    {
        _web.AddImage(Image, new byte[MaxImageBytes]);
        Assert.Equal(MaxImageBytes, (await GetImageAsync())?.Length);

        _web.AddImage(Image, new byte[MaxImageBytes + 1]);
        Assert.Null(await GetImageAsync());
    }

    [Theory]
    [InlineData(MaxImageBytes, true)]
    [InlineData(MaxImageBytes + 1, false)]
    public async Task Applies_the_size_limit_to_an_image_that_does_not_declare_its_length(int length, bool accepted)
    {
        _web.Add(Image, () => Response(HttpStatusCode.OK, new StreamContent(new UnknownLengthStream(length)), "image/png"));

        var image = await GetImageAsync();

        Assert.Equal(accepted ? length : null, image?.Length);
    }

    /// <summary>Hands out its bytes a few at a time and cannot report a length, like a chunked response.</summary>
    private sealed class UnknownLengthStream(int length) : Stream
    {
        private int _remaining = length;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = Math.Min(Math.Min(count, 1000), _remaining);
            _remaining -= read;
            return read;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
