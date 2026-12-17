using System.Runtime.CompilerServices;

namespace HackerNews.Api.IntegrationTests;

internal static class LiveUpdatesOff
{
    // The application follows Hacker News' change streams from the moment it starts. Tests
    // that are not about that must never open one, so it is off unless a test turns it on.
    [ModuleInitializer]
    internal static void Initialize() => Environment.SetEnvironmentVariable("HackerNews__LiveUpdates", "false");
}
