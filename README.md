# Hacker News: Newest Stories

A small Angular app that lists the newest Hacker News stories with search and paging, backed by an ASP.NET Core API that caches the [Hacker News API](https://github.com/HackerNews/API).

**Live:** https://nt-hn-code-challenge-bbfag2fngkbxbzea.westus3-01.azurewebsites.net

It runs on a Free Azure Web App, which sleeps when idle, so the first visit can take up to a minute.

The challenge brief this answers is in [ASSIGNMENT.md](ASSIGNMENT.md).

```
api/   ASP.NET Core 10 Web API (C#) and its xUnit tests
web/   Angular 22 app (TypeScript) and its Vitest tests
```

## Run it

Prerequisites:

- **.NET 10 SDK.** A newer SDK also builds it, but the app and its tests target `net10.0`, so the .NET 10 and ASP.NET Core 10 runtimes must be installed to run them.
- **Node.js 22 (22.22.3 or later) or 24 (24.15.0 or later).** These are the LTS lines Angular 22 supports. Node 23 and 25 are not supported.

**Visual Studio.** Open `api/HackerNews.slnx` and press F5. The solution holds the API, its tests and the Angular app (`web/web.esproj`). It needs the "ASP.NET and web development" workload.

**Command line.** One command, from the repository root:

```bash
dotnet run --project api/src/HackerNews.Api --launch-profile http
```

Either way, the build restores the npm packages, the API starts on http://localhost:5080, and the SPA proxy (`Microsoft.AspNetCore.SpaProxy`) starts the Angular dev server with `npm start`. A browser opens on the API address and is sent on to the app at http://localhost:4200 once the dev server is up, which takes a few seconds the first time. Stopping the API stops the dev server. The dev server proxies `/api` back to the API, so there is no CORS setup.

The two halves still run alone when that is useful: `npm start` in `web/`, and the API with the proxy switched off by clearing `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES`.

## Test it

```bash
cd api && dotnet test                  # 423 tests in two projects
cd web && npm test -- --watch=false    # 258 tests
cd web && npm run test:e2e             # 26 browser tests
```

Run `dotnet test` from `api/`, where `global.json` selects the test runner. No suite touches the network. The browser tests need Chromium once: `npx playwright install chromium` in `web/`.

| Where | What it holds |
| --- | --- |
| `api/tests/HackerNews.Api.Tests` | 352 unit tests: the Hacker News client, story mapping, search, paging, anchoring and the cache, plus thumbnails (which addresses may be contacted, reading preview tags, size limits, resizing, caching and the concurrency limit). |
| `api/tests/HackerNews.Api.IntegrationTests` | 71 integration tests. `LiveUpdatesApiTests` stubs Hacker News' change streams and reads the application's own event stream the way a page does. They run the real ASP.NET Core pipeline in memory, retry policy included, with only the outbound HTTP transport stubbed. `HostingTests` covers start-up validation, OpenAPI, HTTPS and serving the Angular app. `StoryImagesApiTests` covers the thumbnail endpoint, including a story that points at this machine. |
| `web/src/app/**/*.spec.ts` | 258 Vitest specs, each beside the file it tests. `a11y.spec.ts` runs axe over the page in its list, empty and error states and checks every text colour against WCAG AA contrast on the glass surfaces. It composites each see-through colour over the lightest and darkest things that can sit behind it and tests the worst case. |
| `web/e2e/*.e2e.ts` | 24 [Playwright](https://playwright.dev/) tests in Chromium against the Angular dev server, with the API stubbed in `e2e/feed.ts`. They cover what jsdom cannot: axe with rendered colour contrast in the light and dark themes (list, new-stories bar, no matches, error), keyboard order and visible focus, one journey through search, paging, reload and Back, and thumbnails that load without moving the text. Playwright starts `npm start` itself, or reuses a dev server already on port 4200. |

Both .NET projects appear in Visual Studio's Test Explorer. The Angular specs do not. Visual Studio's JavaScript test adapter imports `vitest/runners`, which Vitest 5 no longer exports, and Angular 22 needs Vitest 5. Run them with `npm test` in `web/`.

### Mutation testing

[Stryker](https://stryker-mutator.io/) changes the code one small piece at a time and checks that a test fails each time. A change no test notices is a gap.

```bash
cd api && dotnet tool restore && dotnet stryker    # report under api/StrykerOutput/
cd web && npm run test:mutation                    # report under web/reports/mutation/
```

| | Score | Left over |
| --- | --- | --- |
| API (before live updates) | 96.86% (216 of 223) | Seven changes that no test runs, all in thumbnails. Six are in the socket connect of `PublicInternet`, which only a real public site reaches, and tests never touch the network. One is the branch for a decode that fails after the header was accepted. The reserved-address table is static data, which the runner evaluates once per test process, so some of its entries are reported as survivors on some runs. Three of them were removed by hand and the unit tests failed each time. Log calls are excluded in `api/stryker-config.json`. |
| Angular (before live updates and layouts) | 99.58% (238 of 239), with one survivor closed since | One. It cannot alter behaviour: `>` against `>=` in `story-feed.ts`, where the equal case writes the page it already has. |

Stryker drives Vitest directly through `web/vitest.config.mts`, which compiles the same specs with the Analog Angular plugin. `npm test` through the Angular CLI stays the reference run. `app.config.ts` is left out because only a real browser start exercises it. Mutation testing is not part of CI. It takes about two minutes per half locally.

## Deploy it (single Azure Web App)

The API project references the Angular project, so `dotnet publish` runs the Angular production build and ships it in the API's `wwwroot`. One Web App serves both the UI and `/api`.

### From GitHub Actions

The `publish` job in [`.github/workflows/ci.yml`](.github/workflows/ci.yml) builds that artifact on every push. The `deploy` job sends it to the Web App after the API tests, the Angular tests and the browser tests pass. It runs only on `main`, and only when the repository has an `AZURE_WEBAPP_NAME` variable, so a fork stays green without an Azure account.

[`deploy/azure-setup.ps1`](deploy/azure-setup.ps1) does the one-time setup. It needs the Azure CLI and the GitHub CLI, both signed in.

```powershell
./deploy/azure-setup.ps1 -AppName <globally-unique-name> -Repository <owner>/<repo>
```

It is safe to run again, takes `-Location` for when a region has no Free quota, and configures a Web App that already exists when given its name and `-ResourceGroup`. It creates a resource group, a Free (F1) Linux plan and a .NET 10 Web App with HTTPS only. It then creates an Entra application that the workflow signs in as through OpenID Connect, with the Website Contributor role on that one Web App. No password or publish profile is stored. The repository gets three secrets that are ids and not credentials (`AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`) and the `AZURE_WEBAPP_NAME` variable. The next push to `main` deploys.

### By hand

```bash
cd api
dotnet publish src/HackerNews.Api -c Release -o ./publish
cd publish && zip -r ../app.zip . && cd ..
az webapp deploy --resource-group <group> --name <app> --src-path app.zip --type zip
```

### What the Web App needs

- The .NET 10 runtime stack. Image resizing uses SkiaSharp, and the project ships its native library for Windows and for Linux, so either plan type works.
- `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` on a Linux plan. App Service ends TLS before the app, and this setting lets the app see that the request was HTTPS, so it sends its HSTS header. Turn on **HTTPS Only** as well, because the platform is what redirects plain HTTP there. The setup script does both.
- **Always On** if the plan has it. The API holds two long-lived connections to Hacker News, and an app that is unloaded when idle falls back to timed refreshes until the next request wakes it. The Free plan has no Always On, so the first visit after an idle spell is slow. Set `HackerNews__LiveUpdates` to `false` to run without the streams.

## API

A Postman collection for these endpoints and for the Hacker News API behind them is in [`postman/`](postman/hacker-news-viewer.postman_collection.json).

`GET /api/stories?feed={newest|top}&search={text}&page={n}&pageSize={n}&anchor={id}`

| Parameter  | Default | Rules                                                              |
| ---------- | ------- | ------------------------------------------------------------------ |
| `feed`     | newest  | `newest` for every new story, `top` for the front page in Hacker News' ranking. |
| `search`   | none    | Up to 100 characters. Every word must appear in the title, any case. |
| `page`     | 1       | 1 or greater. A page past the end returns an empty `items`.         |
| `pageSize` | 20      | 1 to 100.                                                           |
| `anchor`   | newest  | A story id, 1 or greater. Only stories at or below it are listed. Ignored for `top`. |

```json
{
  "items": [
    { "id": 8863, "title": "My YC app: Dropbox", "url": "http://www.getdropbox.com/", "by": "dhouston", "time": "2007-04-04T19:16:40+00:00", "score": 104, "comments": 71, "summary": null }
  ],
  "page": 1, "pageSize": 20, "totalCount": 500, "totalPages": 25,
  "anchor": 8863, "newerCount": 0
}
```

**Stable paging.** The newest list changes all the time, so paging by position alone repeats stories on page 2 that were on page 1 a moment ago. This is the problem cursor (keyset) pagination solves. Hacker News ids only grow, so the id of the newest story is a natural cursor. A first request omits `anchor` and the response reports the one it used. Later requests send it back, and the API then pages the feed as it stood at that story. Stories that arrived since are not listed. They are counted in `newerCount`, after the search filter, so a client can offer them. Arguments the API does not define are ignored.

The anchor fixes where the list starts, not who is on it. A story that is deleted, or that could not be read a moment ago and now can, still shifts the stories after it by one place. Removing that too would mean keeping a snapshot of the whole list for each reader, which this does not do.

**The front page.** `feed=top` reads Hacker News' `topstories` list through the same cache, so a story on both lists is fetched once. Rank moves all the time and has no "newer than", so the front page is paged as it stands: `anchor` is `null`, `newerCount` is 0, and pages can shift between requests. The page shows live scores there but offers no "new stories" prompt.

`GET /api/stories/{id}/image`

Returns a 640 by 360 WebP preview of the story's article, or `404` when the story has no link, is on neither list, or its article offers no usable image. Both answers carry `Cache-Control: public, max-age=3600`, so a browser does not ask twice.

`GET /api/stories/events`

A [server-sent event](https://developer.mozilla.org/docs/Web/API/Server-sent_events) stream. It stays open until the page leaves or falls more than 256 events behind, in which case it is ended so the page reconnects and reloads instead of silently missing changes. At most `HackerNews:MaxLiveConnections` streams (1000 by default) are open at once, and one more gets `503` with `Retry-After`. The browser's `EventSource` retries a dropped connection by itself but gives up after an error response, so the page opens a new one with a growing delay.

| Event | Data | Sent when |
| --- | --- | --- |
| `newest` | `{ "newest": 8863 }` | A story newer than any before has arrived. |
| `story` | `{ "id": 8863, "score": 105, "comments": 72 }` | A story on either list has a new score or comment count. |
| `summary` | `{ "id": 8863, "summary": "…" }` | An article's own description was read for a story that had no summary. |
| `ping` | `{}` | On connect and every 30 seconds, so proxies keep the connection open. |

`url` is `null` for a story with no link. Invalid parameters return `400` and an unreachable Hacker News returns `503`, both as RFC 7807 problem details. In Development the OpenAPI document is at `/openapi/v1.json`.

`GET /api/stories/{id}/comments?threads=5`

Returns the first comment threads of a story in Hacker News' own ranking, each with its replies nested under it. `threads` is 1 to 30 and defaults to 5. `404` for a story on neither list.

```json
{
  "storyId": 8863,
  "total": 71,
  "threads": 12,
  "items": [
    {
      "id": 9224,
      "by": "BrandonM",
      "time": "2007-04-05T15:16:54+00:00",
      "text": ["First paragraph.", "Second paragraph."],
      "truncated": false,
      "replies": [{ "id": 9272, "by": "dhouston", "time": "…", "text": ["…"], "truncated": false, "replies": [], "moreReplies": 1 }],
      "moreReplies": 0
    }
  ]
}
```

A discussion can hold thousands of comments and Hacker News serves each one as its own request, so the API reads only the top of it: the threads asked for, up to two replies under each comment, three levels deep. That is at most 7 requests per thread. Everything it does not read is counted, not fetched: `moreReplies` on a comment, `threads` and `total` on the page. Top comments were chosen over recent ones because the story already lists its replies in ranked order, so the top costs nothing to find, and it stays still while it is read.

Text is plain paragraphs, cut at 1200 characters with `truncated` set. No markup from a comment reaches the browser, which costs links and code formatting inside comments. A deleted or dead comment is left out unless it has replies to show, and then it has no author and no text. The answer is cached for 30 seconds and forgotten at once when Hacker News' change stream names the story.

## Design

### Back end

| File | Role |
| --- | --- |
| `Client/HackerNewsClient` | Typed `HttpClient` behind `IHackerNewsClient`. Turns transport, timeout and JSON failures into one `HackerNewsUnavailableException`. |
| `Stories/CachedNewestStoriesProvider` | Builds and caches the newest-stories list behind `INewestStoriesProvider`. |
| `Stories/Story` | The domain record, plus `FromItem`, which decides what counts as a readable story. |
| `Stories/StorySearch`, `Stories/PagedResult` | Pure functions for filtering and paging. |
| `Controllers/StoriesController` | One thin action: load, filter, page. |
| `Live/HackerNewsStream` | Typed `HttpClient` that follows a Hacker News path as server-sent events. |
| `Live/FeedWatcher` | Background service. Follows the streams, forgets what changed, reads the feed again and publishes what is different. |
| `Live/FeedDiff` | Pure function: the events between two readings of the feed. |
| `Live/FeedBroadcaster` | Hands each event to every open page. |
| `Controllers/StoryEventsController` | One thin action: the event stream. |
| `Controllers/StoryImagesController` | One thin action: the thumbnail bytes or a 404, with cache headers. |
| `Thumbnails/StoryThumbnails` | Finds, shrinks and caches a story's preview image. |
| `Thumbnails/ArticleImageClient` | Typed `HttpClient` that reads an article and downloads its image, both with size caps. |
| `Thumbnails/PageMetadata` | Pure function that reads `og:image` and `twitter:image` tags. |
| `Thumbnails/ThumbnailRenderer` | Pure function that crops and encodes with SkiaSharp. |
| `Thumbnails/PublicInternet` | The connection rule: public addresses on ports 80 and 443 only. |
| `Thumbnails/ThumbnailThrottle` | Bounds how many articles are loaded at once. |
| `HackerNewsUnavailableExceptionHandler` | Maps the upstream failure to a 503 problem response. |
| `Program.cs` | All dependency injection wiring in one place. |

**Caching.** Hacker News exposes the newest stories as a list of up to 500 ids, and each story is a separate request. Search needs every title, so the API has to hold the full list. It caches at two levels with `HybridCache`:

- The assembled list is cached for 30 seconds. A refresh costs one request for the id list plus one per story not seen before.
- Each story is cached for 15 minutes. When the list expires, only stories that are new or whose own entry has expired are fetched. A typical refresh costs a handful of requests, not 500.

**Live updates.** Waiting for the cache to expire would leave a new story unseen for up to 30 seconds and a score stale for up to 15 minutes. Hacker News is served by Firebase, which answers a request that accepts `text/event-stream` with a stream of changes, so `FeedWatcher` follows two of them: `newstories.json` (the id list changed) and `updates.json` (these items just changed). A change that touches the feed evicts the list and the named stories from the cache. The watcher then reads the feed through the same cached provider every request uses, compares it with its previous reading, and publishes the differences to open pages. Three choices are worth knowing:

- **The cache stays the single source of truth.** The streams only say when to forget. Pages and the event stream read the same data, so they cannot disagree.
- **Events come from comparing readings, not from the notices.** A timer makes the same comparison every 30 seconds. If a stream drops, the watcher reconnects with a backoff of 1 second doubling to 1 minute, and until then news is slower but nothing is lost. A stream that stays silent for 90 seconds is treated as dead, because Firebase sends a keep-alive every 30.
- **Only the feed's own stories count.** Most changes on Hacker News are comments and old stories. A notice that names no story on either list costs nothing.

Server-sent events were chosen over SignalR because the page only listens. It is plain HTTP, the browser retries a dropped connection by itself, and .NET 10 has `TypedResults.ServerSentEvents` built in.

`HybridCache` also gives stampede protection. Concurrent requests on a cold cache share one load instead of each firing 500 requests. A caller that gives up does not cancel the load for the others. Failed and cancelled loads are not cached. Measured locally against the live API, the first request took about 1.6 s and cached requests about 10 ms.

**Thumbnails.** Hacker News supplies no pictures, so the API reads each article's link-preview tags, downloads the image they name, crops it to 16:9 and re-encodes it as a 640 by 360 WebP. The page never loads an image from a third party, so readers' addresses are not shared with the sites and every image arrives at one known size.

Article addresses are written by strangers, which makes this a server-side request forgery risk. These rules contain it:

- The endpoint takes a story id, never an address, and only looks up stories in the current feed. It cannot be used as an open proxy.
- Every outbound connection goes through one callback that resolves the host, refuses private, loopback, link-local and other reserved addresses, and then connects to the address it checked. Redirects and changing DNS answers pass through the same check. Only ports 80 and 443 are allowed.
- An article is read up to 512 KB and an image up to 5 MB. An image over 16 megapixels is refused before it is decoded. One article and its image share an 8 second budget.
- At most four articles are loaded at once across all requests, so twenty thumbnails on one page cannot exhaust memory.
- Both patterns that scan a page use .NET's non-backtracking regex engine, so a hostile page cannot stall a thread.

Results are cached for an hour at two levels with `HybridCache`: by story, so an article is read once, and by image address, so a logo that a site puts on every article is downloaded once. "No image" and failures are cached too. Measured locally against live sites, 28 linked stories took 3.1 s cold and 12 ms warm, and 21 of them had a picture.

**Dependency injection.** There are two interfaces. `IHackerNewsClient` is the seam the provider tests replace with a fake. `INewestStoriesProvider` keeps the controller unaware of caching. The provider is registered scoped, not singleton, because it holds a typed `HttpClient`. A singleton would pin one handler forever and defeat `IHttpClientFactory`'s handler rotation. The cache it uses is a singleton, so cached data outlives the request. Settings bind to `HackerNewsOptions` and are validated at startup.

**Edge cases.** Deleted, dead, missing, untitled and non-story items are skipped, and so is a story whose timestamp no date can hold. A story URL that is missing or not `http(s)` becomes `null`, so the UI never renders an unexpected scheme. Outbound calls use the standard resilience handler (retry, timeout, circuit breaker).

### Front end

The app is split by concern. A folder depends only on folders listed above it.

| Folder | Holds | Files |
| --- | --- | --- |
| `core/` | Code with no UI that is not about stories. | `clock.ts` (the current time as a signal), `time-ago.ts` (pure relative-time formatter) |
| `stories/data/` | The API contract. | `story.ts` (models), `stories-api.ts` (`StoriesApi` over `HttpClient`), `story-events.ts` (`StoryEvents` over `EventSource`) |
| `stories/state/` | What the reader is looking at and what is loaded. No templates. | `list-view.ts` (pure URL parsing), `list-view-store.ts` (term and page, mirrored in the URL), `layout-preference.ts` (list or cards, kept in this browser), `story-feed.ts` (loading, the anchor, the new-story check) |
| `stories/ui/` | Display-only components. Inputs in, events out. | `story-item.*` (one row, owns the no-link case), `pager.ts` |
| `stories/` | The page. | `story-list.*` wires state to ui and owns the search box and the status text |

`ListViewStore` and `StoryFeed` are provided by `StoryList`, so they live and die with the page. The code follows Angular's v22 guidance: `@Service` for services, signals for state, and no explicit `OnPush` because it is the default.

Search and paging are server-side. The search box is debounced by 300 ms and capped at the 100 characters the API accepts. The applied term and the page are one signal, so a new term resets to page 1 in the same update. That signal is mirrored into the URL as `?q=…&page=…` through Angular's `Location` service, so a reload, a bookmark or a shared link reopens the same view. Paging adds a history entry, so Back returns to the previous page. Searching rewrites the current entry, so Back does not replay keystrokes. Only `q`, `page` and `feed` are read from the URL. Unknown arguments are ignored, and an unusable value (`page=abc`, an overlong term) falls back to its default and is cleaned out of the address bar. Loading goes through `rxResource`, which cancels a superseded request, so a slow response cannot overwrite a newer one. The previous page stays on screen (`aria-busy`, with the status line saying it is loading) while the next one loads. It is not dimmed, because dimmed text falls below AA contrast. If the feed shrinks so the current page no longer exists, the list moves to the last page.

The list holds the `anchor` from its first response and sends it with every later page and search, so new stories never shift what the reader is looking at. The page listens to the API's event stream. When a `newest` event arrives it asks for the count of newer stories (a one-story request served from the API cache) and, when there are some, shows a "Show N new stories" button that starts the list again from the newest. The count is asked for, not pushed, because it depends on the reader's search and anchor. While the stream is down the page asks every 15 seconds instead. A failed check is silent. The anchor is kept in memory and deliberately not in the URL: a reload is a request for the current feed, and an anchored link would go stale within hours because the feed holds only the newest 500 stories. If a tab is left open until nothing under its anchor remains, the list starts again by itself.

A story without a URL links to its Hacker News discussion page and carries a "discussion" tag. Every card also shows the story's points and its comment count, and the count links to the discussion. A `story` event updates both figures on the page at once, because a changed number moves nothing. When the stream reopens after a break, the page drops what it heard before and loads the current page again, since it may have missed changes.

**Layouts.** The reader can switch between a list (the default) and a card grid. Both are the same ordered list with the same links in the same order, so only the CSS differs. The choice is kept in `localStorage` and not in the URL, because it is a personal preference and a shared link should not impose it.

**One shape for every story.** A row or card always shows the same parts in the same order: picture, title, an optional summary, then where it is from, who posted it, when, points and comments. Each part has its own slot and is cut short with an ellipsis instead of wrapping, so a long site name never moves the age or the counts. A story with no link shows `news.ycombinator.com` as its source, and a missing author shows a dash, so no slot is ever empty. Titles are clamped (two lines in the list, three on a card) and on a card the details sit on the bottom edge, so they line up across a row. In the list the picture comes first, on the left. The source and the counts sit in capsules. The source capsule wears the colour of its site's tile, and both counts share one capsule, which in the wide list moves to the trailing edge of the row so the figures form one column. The capsules are tinted fills, not more glass, because the card under them is already glass. `a11y.spec.ts` checks their text contrast in both themes.

**Summaries.** When the author wrote text with the story (Ask HN, and many Show HN posts), the API returns the first 280 characters of it as `summary`. Hacker News sends that text as HTML. `StoryExcerpt` removes every tag, decodes the entities and cuts at a word, so what leaves the API is plain text and the page shows it as text. No HTML from another site reaches the browser, which means there is no allowlist to get wrong. About 6% of the newest stories have text (31 of 500 when measured). For the rest, the summary is how the article describes itself (`og:description`, then `twitter:description`, then `description`), where the site lets us read it. When a page of stories is served, the API starts reading the articles of those that still have no summary, in the background, so the list never waits on another site. What an article offers (its picture address and its description) is cached per story, so the article is read once whether it is wanted for its thumbnail or its summary. The description is plain text already, so it is only tidied and cut to 280 characters, remembered for an hour, and sent to open pages as a `summary` event. It is in the list itself on the next load. A first version learned descriptions only while fetching a thumbnail. After an API restart, a browser that still had the pictures cached never asked for them, so the summaries never came back. `Thumbnails:ReadSummariesAhead` turns the background reading off for an operator who wants article sites contacted only when a thumbnail is asked for. The author's own text always wins. The field is a plain string with no stated origin, so one more source (a summarisation model, say) could fill it later without changing the page.

**Motion.** [GSAP](https://gsap.com/) handles the three movements CSS cannot do alone, all in `stories/ui/story-motion.ts`. Stories that arrive together rise in one after another, the same happens when the layout changes, and the offer of new stories eases in. Only opacity and transform are animated, so no frame needs a new layout, and each movement removes its inline styles when it ends so the stylesheet stays the only lasting source of how things look. A first version morphed each row into its card with GSAP's Flip plugin. It animated width and height on twenty blurred glass cards and stalled the first frame for about 300 ms in the test browser, so it was replaced. Nothing moves for a reader who asks for reduced motion. The browser tests run with reduced motion so positions and contrast can be measured, and `motion.e2e.ts` opts back in.

**Look.** The page sits on a soft colour field, with translucent "glass" rows or cards and two floating bars (search, count and layout on top, paging at the bottom). The tokens live in `src/styles.css`. Cards use a clear glass because only the colour field is behind them. The bars and the rank chip use a dense glass, because cards and pictures scroll under them. Glass becomes a solid surface when the browser cannot blur or the reader asks for reduced transparency, and all motion stops under reduced motion. Numbers use tabular figures and the text inks, never the accent. The first page loads behind eight placeholders in the chosen layout, and a later page keeps the current cards on screen until the new ones arrive.

Each card reserves a 16:9 frame for its thumbnail, so a picture arriving or failing never moves the text. A story with no picture, or whose site refuses to share one, gets a tile that looks deliberate: a blend of two page colours with the site's initial on a small raised chip, or a speech mark for a discussion. The colours are chosen from the site name, so a site looks the same between visits. The image uses `NgOptimizedImage`: the first four are fetched with high priority and the rest load lazily as they scroll into view. The picture is decorative (`alt=""`), because the title below it already names the story.

**Comments where the story is.** A plain click on a story's comment count shows its top comments on the page: under the row in the list, and in a sheet over the cards, where a card has no room to open. The count is still a real link, so a middle click or "open in new tab" goes to Hacker News. Replies keep their nesting, with a rule down the side. "Show more comments" reads ten more threads at a time, up to 30, and a link to the whole discussion is always there. When the event stream reports a new comment count for the open story, the comments are read again, and what is on screen stays until the new ones arrive. The sheet is a native `<dialog>`, which brings the focus trap, Escape and the inert page behind it with no script.

### Known limits

- **Found by two independent reviews and fixed.** A notice of one new story used to make the API fetch all 500 again. A page that fell behind lost events silently. A page whose stream reopened did not reload unless it had heard something first. A client that left before the first byte was written stayed registered for ever. A story that was listed before it could be read stayed hidden until the list expired. Each has a test now. They are listed because they show where this design is delicate: the event stream and the two caches have to agree about what is fresh.
- Comments shown in the page are the top of a discussion, not all of it, and an edit to a comment that changes no count shows up only when the comments are next read. Links inside comments are shown as text.
- **Still open from those reviews.** There is no limit on live-update streams per client, only the total. `FeedWatcher` is covered by integration tests with real delays, not by unit tests, and nothing tests that a failing front page leaves newest-story notices working. One stream test (`HackerNewsStreamTests`, the keep-alive case) uses real 150 ms sleeps against a 400 ms deadline and could fail on a very slow machine.

- **A new story could vanish for 15 minutes, and this was a real bug.** Hacker News lists a new id a moment before the item can be read. Once live updates made the API react within milliseconds, it often asked in that gap, got nothing, and cached "no story" for as long as a story is cached. The cache now tells an item that does not exist yet (forgotten at once) from one that is deleted or dead (remembered). It is listed here because the fix depends on Hacker News answering `null` for the gap, which is observed, not documented.

- **Some sites refuse the thumbnail fetch.** Bloomberg, for one, answers anything that is not a real browser with a 403 "Are you a robot?" page, so its preview image is never seen and the card shows the site's initial. The API identifies itself honestly and does not try to pass as a browser.
- Live updates need the API process to stay running, and each API instance holds its own two streams and its own cache. With several instances, pages on different instances can hear of a change a moment apart. How completely `updates.json` reports votes was not measured.
- Thumbnails are held in memory and are rebuilt after a restart. The endpoint has no rate limit of its own. EXIF rotation is ignored and SVG images are not decoded, so those stories show the initial instead. The size of a thumbnail at 640 by 360 has not been measured against live sites.
- The cache is in-process. More than one instance would need a distributed cache behind `HybridCache` (one registration, no code change).
- With live updates on, the watcher loads both lists at start-up, so the first reader rarely waits. With `HackerNews:LiveUpdates` off, the first request after a cold start pays for the full load.
- Search matches titles only.

## AI usage

This solution was built with **Claude Code** (model Claude Fable 5.2) working as an agent: it ran the CLIs, wrote the code and tests, called the API and drove a browser. **OpenAI Codex** reviewed the result twice as an independent second model. I directed the work, chose between the options the agent put forward, and tested the running app myself between rounds.

This section was drafted by the agent from the session transcript. The prompts below are quoted from it, shortened, with spelling tidied.

### How the work was directed

- **The brief came first.** The challenge text was the first prompt, verbatim, and it is kept in [ASSIGNMENT.md](ASSIGNMENT.md) so every later review could be made against it.
- **Options before edits.** For anything that changed behaviour or the look of the page, the agent had to lay out the options with a recommendation and wait. I picked, and often changed the recommendation. Most of the Modified and Rejected entries below come from those exchanges.
- **I used the app, not only the diff.** Several of the bugs listed under Debugging were found by running the page against live Hacker News, not by a test.
- **A second model checked the first.** Codex reviewed the code read-only, and nothing it reported was changed until the agent had confirmed the finding in the code.

### Key prompts

| Stage | Prompt | What came of it |
| --- | --- | --- |
| Planning and first build | The challenge brief, pasted as the only instruction. | Requirements, the API contract and the first working version. The agent fixed the HTTP contract first, then briefed a second agent to build the Angular app against it in parallel. |
| Second-model review | "Place the assignment in one of the readme files, then have a Codex lane do a secondary review." I read the findings before any code changed, then had the accepted ones fixed. | Eleven findings: nine accepted, one rejected, one that was not about the code. See [What the first review changed](#what-the-first-review-changed). |
| UX: reload and paging | "I have some user experience concerns, which is how reloading the page takes us back to page one, and how we handle data shifting when new articles come in." | Search and page moved into the URL, and paging became anchored to the newest story seen. |
| Input handling | "Proper fault handling is expected. Also make sure invalid query arguments are properly ignored, or rather expected arguments are the only ones read from a request." | Unknown arguments are ignored and unusable ones fall back to defaults in the page. The API answers them with a 400. |
| Pushing past a cheaper answer | "I know it's work but I want the stable paging. Also I was expecting new articles to sync on their own." | The `anchor` parameter and the "Show N new stories" bar. |
| Tests | "Missing from what I am able to see: front-end tests, integration tests. Additionally run a Stryker test over it and adjust testing and code as needed." Later: "So wait, we aren't doing the full testing? Is Playwright the proper tool for this?" | The test projects were split and extended, mutation testing was run on both sides, and Playwright browser tests were added. |
| Architecture | "I am concerned we are taking a too face-level approach at this. Firebase makes it possible to subscribe to changes. […] Also I think it's good to have both card and list view, selectable by the user, list view by default." | The API follows Hacker News' change streams and passes changes to open pages. Two layouts, remembered per reader. |
| Transport | "I don't see us needing SignalR in this case, we aren't really going to need to send anything at that level. SSE is best." | Server-sent events. |
| Content | "I think we should consider using the text property to show the short descriptions from the story; we can do validation against its content beforehand to see if it's safe and what level of protection we need to provide." | Plain-text summaries, and later article descriptions. |
| Final checks | "Do a GSAP pass where it is nice and makes sense, then we do a final adversarial pass here and with Codex, then I do my own adversarial pass after both complete." | The motion pass and [the second review](#what-the-second-review-changed). |
| Comments | "I would like to add the ability to view the comments directly while giving the user the ability to see the proper website for all of them." Then: "Can we do it so that it's a hybrid of 1 and 2, 1 for card, 2 for list? We can have a limit and give the user a button to see all the comments; we should properly keep the hierarchy as well." | The comments endpoint and the in-page comments view. |

One prompt was written by the agent, not by me: the brief for the second agent that built the first Angular app. Abridged:

> You own the Angular front end […] API contract (fixed; I am implementing it): `GET /api/stories?search=&page=&pageSize=` […] Some stories have NO url: render those as a link to the HN discussion and mark them visibly; make this an explicit, tested case. […] Stale responses must not overwrite newer ones. […] Angular 22 is newer than your training data may cover: check current docs before using APIs you are unsure about. […] Report any errors you hit and how you fixed them, verbatim; do not invent any.

### Accepted

- **Two-level caching with `HybridCache`.** Kept after measuring it (1.6 s cold, 10 ms warm) and after tests proved a refresh fetches only unseen ids and that ten concurrent callers trigger one load.
- **`rxResource` for loading and `linkedSignal` for resets** in the Angular app. Cancellation and reset are structural there, and both are covered by tests, including a stale-response test.
- **Stubbing only the HTTP transport in integration tests**, so the typed client, JSON parsing, cache, validation, retry policy and controllers all run for real.
- **Proxying thumbnails through the API** with an address filter, size caps and a concurrency limit, so the browser never contacts article sites and the endpoint cannot be pointed at an arbitrary address.
- **Top comments over recent ones.** A story already lists its replies in ranked order, so the top costs nothing to find. Recent comments across a whole thread would mean reading every comment.

### Modified

Changes I asked for after seeing what the agent built or proposed:

- **Stable paging.** The agent laid out options at different costs for a list that shifts as stories arrive. I chose real stable paging over the cheaper ones, and asked for new stories to be announced instead of appearing under the reader.
- **Live updates.** The first version polled on a timer. I pointed at Hacker News' streaming endpoints, and the design changed to one upstream subscription shared by every open page.
- **Timestamps.** "The timestamps should not be frozen in time, they should be accurate with now." Ages were computed once at render. They now follow a shared clock.
- **Layout.** The redesign arrived as a card grid. I asked for a list as well, as the default, and for the metadata to sit in the same place on every story. The counts later became a capsule, and the layout switch moved to the right on phones.
- **Comments.** The agent recommended a sheet for both layouts with a flat list of five comments. I asked for the hybrid (under the row in the list, a sheet for cards), nested replies and a button for more.
- **Summaries after a restart.** I found that descriptions learned before an API restart never came back. The agent gave three fixes. I chose reading articles when the list is served over rechecking every picture or adding storage.

Changes the agent made to its own first output:

- **Package versions.** `dotnet add package` chose 11.x builds for a `net10.0` project, and one failed with `Package 'Microsoft.AspNetCore.Mvc.Testing' is incompatible with 'all' frameworks`. Both were pinned to 10.x.
- **`global.json`.** `rollForward: latestFeature` fails on a machine with only a newer major SDK. Changed to `latestMajor`.
- **Template output.** The WeatherForecast sample and unconditional HTTPS redirection were removed.
- **Provider lifetime.** The first plan registered the cached provider as a singleton, which would hold a typed `HttpClient` for the life of the process. It is scoped.
- **The 503 test.** It first swapped in a failing client, which bypassed the retry policy. It now fails the transport and shortens only the retry delay.

### Rejected

- **SignalR** for live updates. The page never sends anything, so a one-way event stream over plain HTTP is enough.
- **Pretending to be a browser.** Some sites answer an honest client with a bot check, so their stories get no description or picture. The API keeps its own user agent and accepts the gap.
- **A row-to-card morph** with GSAP's Flip plugin. It stalled the first frame for about 300 ms in the test browser, because it animated size on blurred surfaces. Replaced with a transform-only entrance.
- **A separate comments page**, and comments expanding inside a card. The first leaves the list, the second tears a hole in the grid.
- **Comment HTML in the page.** Comments are converted to plain paragraphs on the server. Links inside them show as text. That was the price of sending no outside markup to the browser.
- **One cache entry for the whole list.** Every expiry would refetch all 500 stories.
- **A separate `IStoryService` layer.** Search and paging are pure functions over a list, so they are static functions with direct unit tests.
- **Minimal APIs.** The brief names controllers among the things it expects to see.
- **Client-side search and paging.** It would ship up to 500 stories to the browser and move the logic the brief wants shown in C#.
- **Widening the Node `engines` range** to quiet an `npm ci` warning on Node 25. The range states what Angular 22 supports, so it stayed.
- **Telling a 400 from an outage in the UI.** With the search box capped at the API's limit the page can no longer send an invalid query, so the branch would be dead code.

### Debugging

Found by me while using the app:

- **The new-story count looked stuck.** "It initially showed 2 new stories, 3 more came in since, but the button still only showed 2." The agent could not reproduce a wrong count. It watched the page for six minutes against the API and found the count was right but up to two minutes late, from two one-minute timers stacked. Both were shortened, and the event stream later removed the wait.
- **No prompt for a story that had just been posted.** Hacker News can list a story a moment before its item can be read. The API cached the list without it and never looked again until the list expired. An incomplete list is no longer kept, and the watcher takes a second look after two seconds.
- **Summaries missing after a restart.** Described under Modified.

Found by tests or reviews:

- **Four of eight list specs timed out** under Vitest fake timers, because the helper awaited `fixture.whenStable()` while a debounce was pending. The helper now advances the timers explicitly. The exact internal cause was not traced.
- **One new story made the API fetch all 500 again.** Found in the second review by reading the watcher. The fix was proven by reverting it and watching its test fail.
- **The counts slid behind open comments** in the wide list, and the title's click area covered them. A browser test caught both.
- **A new score alone refetched the comments.** A spec caught it.

### Validating the output

- **Tests.** 423 .NET tests, 258 Angular specs and 26 browser tests pass. The browser tests run axe over the list, cards, empty, error and new-story states in both themes, and over the open comments.
- **Mutation testing** on both sides, described under [Mutation testing](#mutation-testing).
- **Live checks.** After each change to the API the agent ran it on a spare port against real Hacker News and measured the result: list load times, summaries arriving without a picture request, and a 276-comment story answered from 25 item reads in 0.2 s.
- **Looking at it.** Layout changes were checked from screenshots at desktop and phone widths, and I ran the app myself between rounds.
- **Two reviews by a second model**, below.
- **Documentation lookups.** For Angular 22, `HybridCache` and server-sent events the agent read current documentation instead of relying on what it remembered.

The deployed site was checked from outside after the first GitHub Actions deploy: the page, both feeds with search and paging, input validation, comments, thumbnails resized on Linux, the live stream, the HTTPS redirect and the HSTS header.

Not verified: the motion has only been seen in a headless browser, and nobody has yet watched a live comment arrive in the open comments view.

### What the first review changed

Codex could not build or run the Angular tests in its sandbox, so its findings came from reading the code and from the .NET suite. Each finding was checked against the code before anything changed.

| Finding | Outcome |
| --- | --- |
| ".NET SDK 10 or newer" is not enough to run a `net10.0` app | Accepted. Prerequisites now name the .NET 10 runtime. |
| The search box allowed text the API rejects with a 400, and the UI blamed the server | Accepted. The box is capped at the API's limit. |
| One story with an out-of-range timestamp failed the whole feed with a 500 | Accepted. The story is skipped, with unit and integration tests. |
| A shrinking feed could leave the reader on "Page 3 of 1" | Accepted. The list moves to the last page. |
| No test for cancellation of a shared load, or a failure part-way through | Accepted. Three provider tests added. They passed first time, so this was a gap in evidence, not a bug. |
| The 503 test bypassed the resilience pipeline | Accepted, reversing an earlier choice. The first version swapped in a failing client because real retries back off for seconds. The test now fails the transport and shortens only the retry delay, so the real policy runs. |
| CI never built the combined publish | Accepted. A `publish` job checks the output contains the API and `wwwroot/index.html`. |
| Node range stated loosely, strict TypeScript not explicit | Accepted. `engines` declared, `strict` and `strictTemplates` set. The build was already clean under both. |
| README overstated the cache refresh, the test seams and the controllers requirement | Accepted. Those sentences are corrected above. |
| Distinguish a 400 from an outage in the UI error message | Rejected. With the input capped the UI can no longer send an invalid query, so the extra branch would be dead code. |
| "No commits and no remote" reported as a blocker | Not a code finding. It described the working folder before publishing. |

### What the second review changed

Before the comments feature, the agent and Codex each reviewed the whole solution adversarially and independently. Neither found a security hole. Both landed on the live-update stream.

| Finding | Found by | Outcome |
| --- | --- | --- |
| One new story made the API fetch all 500 stories again | Agent | Fixed, with a test proven to fail without the fix. |
| A client that left before the first byte stayed registered for ever | Both | Fixed. |
| No cap on open live-update streams | Codex | Fixed: 1000 by default, then a 503. |
| A page that fell behind lost events silently | Both | Fixed. Its stream ends, so it reconnects and reloads. |
| A page did not reload after a reconnect unless it had heard something first | Codex | Fixed. |
| The browser never reconnected after an error response | Agent | Fixed, with a growing delay. |
| Old live values overrode a fresher page | Both | Fixed. |
| A failing front page silenced newest-story notices | Both | Fixed. No test of its own. |
| A corrupt compressed article gave a 500 on every view | Agent | Fixed. |
| Descriptions were HTML-decoded twice, and non-UTF-8 pages were garbled | Agent | Fixed. |
| Several README claims the code did not back up | Both | Corrected. |
| No limit on streams per client, no unit tests for the watcher, one test with real sleeps | Both | Left open. Listed under [Known limits](#known-limits). |
