// Copyright (c) SnapHutaoExtended. All rights reserved.
// Licensed under the MIT license.

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Snap.Hutao.Extended.Net;

/// <summary>Debug only. Keep canonical URLs for cache keys and package identity checks.</summary>
internal sealed class DevelopmentAssetHandler : DelegatingHandler
{
    private const string Setting = "HUTAO_DEV_ASSET_ORIGIN";
    private readonly Uri? origin;
    private readonly HttpMessageInvoker? mirror;

    public DevelopmentAssetHandler()
        : this(ReadOrigin(), null)
    {
    }

    internal DevelopmentAssetHandler(string? value, HttpMessageHandler? transport)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out Uri? address)
            || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps)
            || address.UserInfo.Length != 0 || address.PathAndQuery != "/" || address.Fragment.Length != 0
            || address.HostNameType != UriHostNameType.IPv4 || address.Port == 0
            || !IPAddress.TryParse(address.Host, out IPAddress? ip) || ip.AddressFamily != AddressFamily.InterNetwork
            || ip.GetAddressBytes() is not ([127, ..] or [10, ..] or [172, >= 16 and <= 31, ..] or [192, 168, ..]))
        {
            throw new ArgumentException(Setting + " requires a loopback or private IPv4 HTTP(S) origin.");
        }

        origin = address;
        mirror = new HttpMessageInvoker(transport ?? new SocketsHttpHandler
        {
            UseProxy = false,
            UseCookies = false,
            AllowAutoRedirect = false,
            ActivityHeadersPropagator = null,
            ConnectTimeout = TimeSpan.FromSeconds(5),
        });
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (mirror is null || origin is null || !IsPublicAsset(request))
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        // No account, device, telemetry, cookies or query strings go to the mirror.
        Uri target = new(origin.GetLeftPart(UriPartial.Authority) + request.RequestUri!.AbsolutePath);
        using HttpRequestMessage anonymous = new(request.Method, target);
        anonymous.Headers.Range = request.Headers.Range;
        anonymous.Headers.IfRange = request.Headers.IfRange;
        anonymous.Headers.IfModifiedSince = request.Headers.IfModifiedSince;
        foreach (var tag in request.Headers.IfNoneMatch)
        {
            anonymous.Headers.IfNoneMatch.Add(tag);
        }

        anonymous.Headers.AcceptEncoding.ParseAdd("identity");
        HttpResponseMessage response = await mirror.SendAsync(anonymous, cancellationToken).ConfigureAwait(false);
        if ((int)response.StatusCode is >= 300 and < 400 && response.StatusCode != HttpStatusCode.NotModified)
        {
            response.Dispose();
            throw new HttpRequestException("Development asset redirects are disabled.");
        }

        response.RequestMessage = request;
        return response;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            mirror?.Dispose();
        }

        base.Dispose(disposing);
    }

    private static string? ReadOrigin()
    {
        string? value = Environment.GetEnvironmentVariable(Setting);
        if (value is not null)
        {
            return value;
        }

        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Snap.Hutao.Extended.Dev", "assets.origin");
        return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
    }

    private static bool IsPublicAsset(HttpRequestMessage request)
    {
        if ((request.Method != HttpMethod.Get && request.Method != HttpMethod.Head) || request.Content is not null
            || request.RequestUri is not { IsAbsoluteUri: true, IsDefaultPort: true } uri
            || uri.Scheme != Uri.UriSchemeHttps || uri.Host != "static-hutao.dakang233.com" || uri.UserInfo.Length != 0)
        {
            return false;
        }

        string path = uri.AbsolutePath;
        return path.StartsWith("/static/", StringComparison.Ordinal)
            || path.StartsWith("/_assets/", StringComparison.Ordinal)
            || path is "/patch/hutao.json" or "/patch/installer.json" or "/git-repository/all.json";
    }
}
