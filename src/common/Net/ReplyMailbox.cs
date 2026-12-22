using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace TeamBonk.Common.Net
{
    /// <summary>
    /// Brings a guest's reply code to the host through a public message service (ntfy), so that nobody has to send it by hand.
    /// Only the reply travels this way, never the game. The place it is left at is derived from the invite code: whoever does not
    /// have the code cannot find it.
    /// </summary>
    internal sealed class ReplyMailbox : IDisposable
    {
        private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

        private readonly CancellationTokenSource stop = new();
        private readonly ConcurrentQueue<string> replies = new();

        /// <summary>Host: waits for replies to this invite until disposed.</summary>
        public ReplyMailbox(string service, string invite) => _ = Task.Run(() => Listen($"{Address(service, invite)}/raw"));

        public bool TryTake(out string reply) => replies.TryDequeue(out reply!);

        private async Task Listen(string address)
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    using var response = await Http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, stop.Token);
                    response.EnsureSuccessStatusCode();
                    using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(stop.Token));
                    while (await reader.ReadLineAsync() is { } line && !stop.IsCancellationRequested)
                    {
                        // Empty lines only keep the connection open.
                        if (line.Length is > 0 and < 64 && replies.Count < 64)
                        {
                            replies.Enqueue(line);
                        }
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or ObjectDisposedException)
                {
                    // Tried again below. The reply can still be sent by hand.
                }

                await Task.Delay(5_000);
            }
        }

        /// <summary>Guest. Failing is fine: it is repeated, and the reply can still be sent by hand.</summary>
        public static void Post(string service, string invite, string reply) => _ = Task.Run(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(10_000);
                using var request = new HttpRequestMessage(HttpMethod.Post, Address(service, invite)) { Content = new StringContent(reply) };
                request.Headers.Add("Cache", "no"); // for whoever listens now; nothing is stored
                request.Headers.Add("Firebase", "no");
                using var _ = await Http.SendAsync(request, timeout.Token);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
            }
        });

        private static string Address(string service, string invite) =>
            $"{service.TrimEnd('/')}/teambonk-{Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes("reply " + invite)))[..32].ToLowerInvariant()}";

        /// <summary>The source is not disposed: the listener may still look at it.</summary>
        public void Dispose() => stop.Cancel();
    }
}
