using Microsoft.Extensions.Caching.Memory;

namespace CueResolve.Api.Scheduling;

/// <summary>
/// Keeps answers to calendar links for an hour, because phones ask again and again and each question would wake the
/// database. Links that do not work are remembered too: phones go on asking after a link is turned off.
/// </summary>
public sealed class CalendarFeedCache : IDisposable
{
    private static readonly TimeSpan KeptFor = TimeSpan.FromHours(1);
    private readonly MemoryCache _files = new(new MemoryCacheOptions { SizeLimit = 20_000_000 });

    /// <summary>The file is null for a link that does not work.</summary>
    public bool TryGet(string tokenHash, out byte[]? file) => _files.TryGetValue(tokenHash, out file);

    public void Keep(string tokenHash, byte[]? file) =>
        _files.Set(tokenHash, file, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = KeptFor,
            Size = (file?.Length ?? 0) + 500, // Roughly what an entry takes besides the file.
        });

    public void Forget(string tokenHash) => _files.Remove(tokenHash);

    /// <summary>
    /// Runs a change that ends links and then forgets every hash it noted. Afterwards, because a request in between would
    /// bring an old answer back, and even if the change fails or runs twice, because it may have been saved all the same.
    /// </summary>
    public async Task<T> ForgetAfter<T>(Func<ISet<string>, Task<T>> change)
    {
        var ended = new HashSet<string>();
        try
        {
            return await change(ended);
        }
        finally
        {
            foreach (var hash in ended) Forget(hash);
        }
    }

    public void Dispose() => _files.Dispose();
}
