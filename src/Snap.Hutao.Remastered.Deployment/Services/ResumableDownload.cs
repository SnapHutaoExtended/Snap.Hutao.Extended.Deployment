// Copyright (c) SnapHutaoExtended. All rights reserved.
// Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace Snap.Hutao.Extended.Net;

/// <summary>Resumes interrupted public downloads within this operation, only under a strong ETag.</summary>
internal static class ResumableDownload
{
    private const int MaxAttempts = 7;

    internal static async Task<bool> CopyAsync(
        HttpClient client,
        Func<HttpRequestMessage> createRequest,
        Stream destination,
        Action<long, long, long>? report,
        Func<string?, bool>? acceptType,
        CancellationToken token)
    {
        byte[] buffer = new byte[81920];
        EntityTagHeaderValue? version = null;
        long? length = null;
        TimeSpan delay = TimeSpan.Zero;
        long previous = 0;
        Stopwatch timer = Stopwatch.StartNew();
        for (int attempt = 1; ; attempt++)
        {
            await Task.Delay(delay, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            long offset = version is null || length is null ? 0 : destination.Position;
            using HttpRequestMessage request = createRequest();
            request.Headers.AcceptEncoding.Clear();
            request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
            if (offset > 0)
            {
                request.Headers.Range = new RangeHeaderValue(offset, null);
                request.Headers.IfRange = new RangeConditionHeaderValue(version!);
            }

            delay = TimeSpan.FromMilliseconds(Math.Min(5000, 500 << (attempt - 1)));
            bool network = true;
            try
            {
                using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                if (response.Headers.RetryAfter?.Delta is TimeSpan wait && wait > delay && wait <= TimeSpan.FromSeconds(30))
                {
                    delay = wait;
                }

                response.EnsureSuccessStatusCode();
                HttpContentHeaders headers = response.Content.Headers;
                if (acceptType is not null && !acceptType(headers.ContentType?.MediaType))
                {
                    if (attempt < 3)
                    {
                        continue;
                    }

                    return false;
                }

                if (response.StatusCode == HttpStatusCode.PartialContent)
                {
                    ContentRangeHeaderValue? range = headers.ContentRange;
                    if (offset <= 0 || range is null || !string.Equals(range.Unit, "bytes", StringComparison.OrdinalIgnoreCase)
                        || range.From != offset || range.Length != length || range.To != length - 1
                        || !Equals(response.Headers.ETag, version)
                        || (headers.ContentLength is long count && count != length - offset))
                    {
                        throw new InvalidDataException("The resumed response does not match the original object.");
                    }
                }
                else if (response.StatusCode == HttpStatusCode.OK)
                {
                    // An ignored range or changed object is a complete replacement.
                    network = false;
                    destination.SetLength(0);
                    destination.Position = 0;
                    previous = 0;
                    length = headers.ContentLength;
                    version = response.Headers.ETag is { IsWeak: false } etag && etag.Tag != "*" ? etag : null;
                    network = true;
                }
                else
                {
                    throw new InvalidDataException("Expected a complete file or a matching byte range.");
                }

                using Stream content = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                using CancellationTokenSource readTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                while (true)
                {
                    readTimeout.CancelAfter(TimeSpan.FromSeconds(45));
                    int read = await content.ReadAsync(buffer.AsMemory(), readTimeout.Token).ConfigureAwait(false);
                    readTimeout.CancelAfter(Timeout.InfiniteTimeSpan);
                    token.ThrowIfCancellationRequested();
                    if (read == 0)
                    {
                        if (destination.Position == 0 || (length.HasValue && destination.Position != length.Value))
                        {
                            throw new EndOfStreamException("The server closed the download early.");
                        }

                        network = false;
                        report?.Invoke(destination.Position - previous, destination.Position, length ?? destination.Position);
                        return true;
                    }

                    network = false;
                    if (length.HasValue && read > length.Value - destination.Position)
                    {
                        throw new InvalidDataException("The response exceeded its declared length.");
                    }

                    await destination.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                    if (timer.ElapsedMilliseconds >= 1000)
                    {
                        report?.Invoke(destination.Position - previous, destination.Position, length ?? 0);
                        previous = destination.Position;
                        timer.Restart();
                    }

                    network = true;
                }
            }
            catch (OperationCanceledException e) when (network && !token.IsCancellationRequested)
            {
                if (attempt >= MaxAttempts)
                {
                    throw new TimeoutException("The download stalled.", e);
                }
            }
            catch (Exception e) when (network && attempt < MaxAttempts && !token.IsCancellationRequested && IsTransient(e))
            {
                // Keep the open temporary stream. The next request validates the byte boundary.
            }
        }
    }

    private static bool IsTransient(Exception e)
    {
        return e switch
        {
            HttpRequestException { StatusCode: null or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests } => true,
            HttpRequestException { StatusCode: { } code } => (int)code >= 500,
            IOException => true,
            _ => false,
        };
    }
}
